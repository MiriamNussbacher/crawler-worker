using Crawler.Worker.Domain;
using Crawler.Worker.Messages;
using Crawler.Worker.Repositories;
using Crawler.Worker.Services.Crawling;
using Crawler.Worker.Services.Jobs;
using Crawler.Worker.Services.Links;
using Crawler.Worker.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Crawler.Worker.Tests.Jobs;

/// <summary>
/// The job lifecycle against a real SQL Server; the crawl engine is mocked so each test picks the crawl outcome.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CrawlJobProcessorTests(SqlServerFixture database)
{
    private const string JobUrl = "https://site.test/docs";

    private readonly Mock<ICrawlEngine> _crawlEngine = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Process_UnknownJob_ThrowsPoisonMessageException()
    {
        var message = new CrawlJobRequested(Guid.NewGuid(), JobUrl, 2, DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<PoisonMessageException>(() => ProcessAsync(message));
        _crawlEngine.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Process_PendingJob_CrawlsFromJobRowAndCompletes()
    {
        var job = await database.CreateJobAsync(JobStatus.Pending, JobUrl, maxDepth: 1);
        EngineReturns(CrawlOutcome.Completed());
        var messageWithOtherValues = new CrawlJobRequested(job.JobId, "https://forged.test/", 9, DateTimeOffset.UtcNow);

        await ProcessAsync(messageWithOtherValues);

        _crawlEngine.Verify(engine => engine.CrawlAsync(
            new CrawlRequest(job.Id, new Uri(JobUrl), 1), It.IsAny<CancellationToken>()), Times.Once);
        var saved = await database.ReadJobAsync(job.JobId);
        Assert.Equal(JobStatus.Completed, saved.Status);
        Assert.NotNull(saved.StartedAt);
        Assert.NotNull(saved.CompletedAt);
        Assert.Null(saved.FailureReason);
    }

    [Fact]
    public async Task Process_StartPageFailed_MarksJobFailedWithReason()
    {
        var job = await database.CreateJobAsync(JobStatus.Pending, JobUrl);
        EngineReturns(CrawlOutcome.StartPageFailed("HTTP 404"));

        await ProcessAsync(MessageFor(job));

        var saved = await database.ReadJobAsync(job.JobId);
        Assert.Equal(JobStatus.Failed, saved.Status);
        Assert.Equal("Start page could not be crawled: HTTP 404", saved.FailureReason);
        Assert.NotNull(saved.CompletedAt);
    }

    [Theory]
    [InlineData(JobStatus.Completed)]
    [InlineData(JobStatus.Failed)]
    [InlineData(JobStatus.Canceled)]
    public async Task Process_JobWithFinalStatus_IsSkipped(JobStatus status)
    {
        var job = await database.CreateJobAsync(status, JobUrl);

        await ProcessAsync(MessageFor(job));

        _crawlEngine.VerifyNoOtherCalls();
        Assert.Equal(status, (await database.ReadJobAsync(job.JobId)).Status);
    }

    [Fact]
    public async Task Process_RunningJob_CrawlsAgainKeepingStartedAtAndResettingProgress()
    {
        var originalStart = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var job = await database.CreateJobAsync(JobStatus.Running, JobUrl, startedAt: originalStart, pagesCrawled: 5);
        EngineReturns(CrawlOutcome.Completed());

        await ProcessAsync(MessageFor(job));

        var saved = await database.ReadJobAsync(job.JobId);
        Assert.Equal(JobStatus.Completed, saved.Status);
        Assert.Equal(originalStart, saved.StartedAt);
        Assert.Equal(0, saved.PagesCrawled);
    }

    [Fact]
    public async Task Process_JobCanceledWhileCrawling_StaysCanceled()
    {
        var job = await database.CreateJobAsync(JobStatus.Pending, JobUrl);
        _crawlEngine
            .Setup(engine => engine.CrawlAsync(It.IsAny<CrawlRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await CancelJobAsync(job.JobId);
                return CrawlOutcome.Completed();
            });

        await ProcessAsync(MessageFor(job));

        var saved = await database.ReadJobAsync(job.JobId);
        Assert.Equal(JobStatus.Canceled, saved.Status);
        Assert.Null(saved.CompletedAt);
    }

    [Fact]
    public async Task Process_InvalidStartUrl_MarksJobFailed()
    {
        var job = await database.CreateJobAsync(JobStatus.Pending, "ftp://site.test/file");

        await ProcessAsync(MessageFor(job));

        _crawlEngine.VerifyNoOtherCalls();
        var saved = await database.ReadJobAsync(job.JobId);
        Assert.Equal(JobStatus.Failed, saved.Status);
        Assert.Equal("Invalid start URL", saved.FailureReason);
    }

    private void EngineReturns(CrawlOutcome outcome) =>
        _crawlEngine
            .Setup(engine => engine.CrawlAsync(It.IsAny<CrawlRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome);

    private static CrawlJobRequested MessageFor(CrawlJob job) =>
        new(job.JobId, job.Url, job.MaxDepth, DateTimeOffset.UtcNow);

    private async Task ProcessAsync(CrawlJobRequested message)
    {
        await using var dbContext = database.CreateDbContext();
        var processor = new CrawlJobProcessor(
            new CrawlJobRepository(dbContext),
            _crawlEngine.Object,
            new UrlNormalizer(),
            TimeProvider.System,
            NullLogger<CrawlJobProcessor>.Instance);

        await processor.ProcessAsync(message, CancellationToken);
    }

    private async Task CancelJobAsync(Guid jobId)
    {
        await using var dbContext = database.CreateDbContext();
        await dbContext.CrawlJobs
            .Where(job => job.JobId == jobId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(job => job.Status, JobStatus.Canceled), CancellationToken);
    }
}
