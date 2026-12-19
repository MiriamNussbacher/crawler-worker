using Crawler.Worker.Domain;
using Crawler.Worker.Repositories;
using Crawler.Worker.Services.Crawling;
using Crawler.Worker.Services.Fetching;
using Crawler.Worker.Services.Links;
using Crawler.Worker.Tests.Fakes;
using Crawler.Worker.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Crawler.Worker.Tests.Crawling;

/// <summary>
/// Crawls the local HTML fixtures in Fixtures/Site (served by a fake HttpMessageHandler, no internet)
/// and checks what lands in a real SQL Server with the production schema.
/// </summary>
public class CrawlEngineTests(SqlServerFixture database) : IClassFixture<SqlServerFixture>
{
    private const string Home = "http://site.test/";
    private const string PageA = "http://site.test/a";
    private const string PageB = "http://site.test/b";
    private const string PageC = "http://site.test/c";
    private const string PageD = "http://site.test/d";
    private const string Pdf = "http://site.test/files/report.pdf";
    private const string ExternalPage = "https://external.test/page";
    private const string ExternalOther = "https://external.test/other";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Crawl_FixtureSite_SavesPagesEdgesAndRatios()
    {
        var jobId = await CreateJobAsync();
        var handler = FixtureSite();

        var outcome = await CrawlAsync(jobId, handler);

        Assert.Equal(CrawlOutcome.Completed(), outcome);
        Assert.Equal([Home, PageA, PageB, Pdf, PageC], handler.RequestedUrls);

        var snapshot = await ReadSnapshotAsync(jobId);
        Assert.Equal(
            new Dictionary<string, int>
            {
                [Home] = 0, [PageA] = 1, [PageB] = 1, [ExternalPage] = 1, [Pdf] = 1,
                [PageC] = 2, [ExternalOther] = 2, [PageD] = 3
            },
            snapshot.PagesByUrl.ToDictionary(pair => pair.Key, pair => pair.Value.Depth));

        AssertCrawled(snapshot.PagesByUrl[Home], total: 4, internalLinks: 3, ratio: 0.75m);
        AssertCrawled(snapshot.PagesByUrl[PageA], total: 2, internalLinks: 2, ratio: 1m);
        AssertCrawled(snapshot.PagesByUrl[PageB], total: 1, internalLinks: 0, ratio: 0m);
        AssertCrawled(snapshot.PagesByUrl[PageC], total: 1, internalLinks: 1, ratio: 1m);
        foreach (var uncrawled in new[] { ExternalPage, Pdf, ExternalOther, PageD })
        {
            AssertUncrawled(snapshot.PagesByUrl[uncrawled]);
        }

        Assert.Equal(
            new HashSet<(string, string)>
            {
                (Home, PageA), (Home, PageB), (Home, ExternalPage), (Home, Pdf),
                (PageA, Home), (PageA, PageC),
                (PageB, ExternalOther),
                (PageC, PageD)
            },
            snapshot.Edges);
        Assert.Equal(4, snapshot.PagesCrawled);
    }

    [Fact]
    public async Task Crawl_SameJobTwice_CreatesNoDuplicateRows()
    {
        var jobId = await CreateJobAsync();
        await CrawlAsync(jobId, FixtureSite());
        var first = await ReadSnapshotAsync(jobId);

        var outcome = await CrawlAsync(jobId, FixtureSite());

        var second = await ReadSnapshotAsync(jobId);
        Assert.Equal(CrawlOutcome.Completed(), outcome);
        Assert.Equal(8, second.PagesByUrl.Count);
        Assert.Equal(first.PagesByUrl.Keys.Order(), second.PagesByUrl.Keys.Order());
        Assert.Equal(first.Edges, second.Edges);
    }

    [Fact]
    public async Task Crawl_PageLimitReached_StopsFetchingAndKeepsQueuedPagesUncrawled()
    {
        var jobId = await CreateJobAsync();
        var handler = FixtureSite();

        var outcome = await CrawlAsync(jobId, handler, maxPages: 2);

        var snapshot = await ReadSnapshotAsync(jobId);
        Assert.Equal(CrawlOutcome.Completed(), outcome);
        Assert.Equal([Home, PageA], handler.RequestedUrls);
        AssertUncrawled(snapshot.PagesByUrl[PageB]);
        Assert.Equal(2, snapshot.PagesCrawled);
    }

    [Fact]
    public async Task Crawl_MaxDepthZero_FetchesOnlyStartPageButStoresItsLinks()
    {
        var jobId = await CreateJobAsync();
        var handler = FixtureSite();

        await CrawlAsync(jobId, handler, maxDepth: 0);

        var snapshot = await ReadSnapshotAsync(jobId);
        Assert.Equal([Home], handler.RequestedUrls);
        Assert.Equal(5, snapshot.PagesByUrl.Count);
        Assert.Equal(4, snapshot.Edges.Count);
    }

    [Fact]
    public async Task Crawl_StartPageNotFound_ReturnsStartPageFailed()
    {
        var jobId = await CreateJobAsync();

        var outcome = await CrawlAsync(jobId, new FixtureHttpMessageHandler());

        Assert.Equal(CrawlOutcome.StartPageFailed("HTTP 404"), outcome);
    }

    [Fact]
    public async Task Crawl_JobCanceled_StopsAfterCurrentPage()
    {
        var jobId = await CreateJobAsync(JobStatus.Canceled);
        var handler = FixtureSite();

        var outcome = await CrawlAsync(jobId, handler);

        Assert.Equal(CrawlOutcome.Canceled(), outcome);
        Assert.Equal([Home], handler.RequestedUrls);
    }

    private static FixtureHttpMessageHandler FixtureSite() =>
        new FixtureHttpMessageHandler()
            .Serve(Home, ReadFixture("index.html"))
            .Serve(PageA, ReadFixture("a.html"))
            .Serve(PageB, ReadFixture("b.html"))
            .Serve(PageC, ReadFixture("c.html"))
            .Serve(Pdf, "%PDF-1.7", "application/pdf");

    private static string ReadFixture(string fileName) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Site", fileName));

    private async Task<long> CreateJobAsync(JobStatus status = JobStatus.Running)
    {
        await using var dbContext = database.CreateDbContext();
        var job = new CrawlJob
        {
            JobId = Guid.NewGuid(),
            Url = Home,
            StartingDomain = "site.test",
            MaxDepth = 2,
            Status = status,
            CreatedAt = DateTime.UtcNow
        };
        dbContext.CrawlJobs.Add(job);
        await dbContext.SaveChangesAsync(CancellationToken);
        return job.Id;
    }

    private async Task<CrawlOutcome> CrawlAsync(long crawlJobId, FixtureHttpMessageHandler handler, int maxDepth = 2, int maxPages = 200)
    {
        await using var dbContext = database.CreateDbContext();
        using var httpClient = new HttpClient(handler, disposeHandler: false);
        var engine = new CrawlEngine(
            new PageFetcher(httpClient),
            new LinkExtractor(new UrlNormalizer()),
            new DomainLinkRatioCalculator(),
            new PageRepository(dbContext),
            new EdgeRepository(dbContext),
            new CrawlJobRepository(dbContext),
            Options.Create(new CrawlerOptions { MaxPagesPerJob = maxPages }),
            TimeProvider.System,
            NullLogger<CrawlEngine>.Instance);

        return await engine.CrawlAsync(new CrawlRequest(crawlJobId, new Uri(Home), maxDepth), CancellationToken);
    }

    private async Task<CrawlSnapshot> ReadSnapshotAsync(long crawlJobId)
    {
        await using var dbContext = database.CreateDbContext();
        var pages = await dbContext.Pages.Where(page => page.CrawlJobId == crawlJobId).ToListAsync(CancellationToken);
        var edges = await dbContext.Edges.Where(edge => edge.CrawlJobId == crawlJobId).ToListAsync(CancellationToken);
        var pagesCrawled = await dbContext.CrawlJobs
            .Where(job => job.Id == crawlJobId)
            .Select(job => job.PagesCrawled)
            .SingleAsync(CancellationToken);

        var urlById = pages.ToDictionary(page => page.Id, page => page.Url);
        return new CrawlSnapshot(
            pages.ToDictionary(page => page.Url),
            edges.Select(edge => (urlById[edge.ParentPageId], urlById[edge.ChildPageId])).ToHashSet(),
            pagesCrawled);
    }

    private static void AssertCrawled(Page page, int total, int internalLinks, decimal ratio)
    {
        Assert.NotNull(page.CrawledAt);
        Assert.Equal(total, page.TotalOutgoingLinks);
        Assert.Equal(internalLinks, page.InternalOutgoingLinks);
        Assert.Equal(ratio, page.DomainLinkRatio);
    }

    private static void AssertUncrawled(Page page)
    {
        Assert.Null(page.CrawledAt);
        Assert.Null(page.TotalOutgoingLinks);
        Assert.Null(page.DomainLinkRatio);
    }
}
