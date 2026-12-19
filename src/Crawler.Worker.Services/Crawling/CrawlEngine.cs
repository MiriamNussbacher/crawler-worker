using Crawler.Worker.Domain;
using Crawler.Worker.Repositories;
using Crawler.Worker.Services.Fetching;
using Crawler.Worker.Services.Links;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crawler.Worker.Services.Crawling;

public class CrawlEngine(
    IPageFetcher pageFetcher,
    ILinkExtractor linkExtractor,
    IDomainLinkRatioCalculator ratioCalculator,
    IPageRepository pageRepository,
    IEdgeRepository edgeRepository,
    ICrawlJobRepository crawlJobRepository,
    IOptions<CrawlerOptions> options,
    TimeProvider timeProvider,
    ILogger<CrawlEngine> logger) : ICrawlEngine
{
    private const int StartDepth = 0;

    public async Task<CrawlOutcome> CrawlAsync(CrawlRequest request, CancellationToken cancellationToken)
    {
        var startingDomain = new StartingDomain(request.StartUrl.Host);
        var knownPageIds = new Dictionary<string, long>(StringComparer.Ordinal);
        await AddKnownPagesAsync(request.CrawlJobId, [request.StartUrl], StartDepth, knownPageIds, cancellationToken);

        var queue = new Queue<QueuedPage>();
        queue.Enqueue(new QueuedPage(request.StartUrl, knownPageIds[request.StartUrl.AbsoluteUri], StartDepth));

        var maxPages = options.Value.MaxPagesPerJob;
        var fetchedPages = 0;
        while (queue.Count > 0)
        {
            if (fetchedPages == maxPages)
            {
                logger.LogInformation("Page limit {MaxPagesPerJob} reached; {QueuedPages} queued pages stay uncrawled", maxPages, queue.Count);
                break;
            }

            var page = queue.Dequeue();
            fetchedPages++;
            var fetchResult = await pageFetcher.FetchAsync(page.Url, cancellationToken);
            if (!fetchResult.IsHtml)
            {
                if (page.Depth == StartDepth)
                {
                    return CrawlOutcome.StartPageFailed(fetchResult.FailureReason);
                }

                logger.LogWarning("Page {Url} not crawled: {FailureReason}", page.Url, fetchResult.FailureReason);
                continue;
            }

            var links = linkExtractor.ExtractLinks(fetchResult.Html, fetchResult.FinalUrl)
                .Where(link => link.AbsoluteUri != page.Url.AbsoluteUri)
                .ToList();
            var newLinks = await SaveCrawledPageAsync(request.CrawlJobId, page, links, startingDomain, knownPageIds, cancellationToken);
            EnqueueFollowableLinks(queue, newLinks, page.Depth + 1, request.MaxDepth, startingDomain, knownPageIds);

            if (await crawlJobRepository.GetStatusAsync(request.CrawlJobId, cancellationToken) == JobStatus.Canceled)
            {
                logger.LogInformation("Crawl stopped: job was canceled");
                return CrawlOutcome.Canceled();
            }
        }

        return CrawlOutcome.Completed();
    }

    /// <summary>Saves the page's children, edges, metrics and progress. Returns the links first discovered on this page.</summary>
    private async Task<List<Uri>> SaveCrawledPageAsync(
        long crawlJobId,
        QueuedPage page,
        IReadOnlyCollection<Uri> links,
        StartingDomain startingDomain,
        Dictionary<string, long> knownPageIds,
        CancellationToken cancellationToken)
    {
        var newLinks = links.Where(link => !knownPageIds.ContainsKey(link.AbsoluteUri)).ToList();
        await AddKnownPagesAsync(crawlJobId, newLinks, page.Depth + 1, knownPageIds, cancellationToken);

        var childPageIds = links.Select(link => knownPageIds[link.AbsoluteUri]).ToList();
        await edgeRepository.AddEdgesAsync(crawlJobId, page.PageId, childPageIds, cancellationToken);

        var metrics = ratioCalculator.Calculate(links, startingDomain);
        await pageRepository.MarkCrawledAsync(
            page.PageId,
            metrics.TotalOutgoingLinks,
            metrics.InternalOutgoingLinks,
            metrics.DomainLinkRatio,
            timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken);
        await crawlJobRepository.IncrementPagesCrawledAsync(crawlJobId, cancellationToken);

        logger.LogInformation(
            "Crawled {Url} at depth {Depth}: {TotalOutgoingLinks} links, ratio {DomainLinkRatio}",
            page.Url, page.Depth, metrics.TotalOutgoingLinks, metrics.DomainLinkRatio);

        return newLinks;
    }

    private async Task AddKnownPagesAsync(
        long crawlJobId,
        IReadOnlyCollection<Uri> urls,
        int depth,
        Dictionary<string, long> knownPageIds,
        CancellationToken cancellationToken)
    {
        if (urls.Count == 0)
        {
            return;
        }

        var pageIds = await pageRepository.GetOrAddPagesAsync(
            crawlJobId, urls.Select(url => url.AbsoluteUri).ToList(), depth, cancellationToken);
        foreach (var (url, pageId) in pageIds)
        {
            knownPageIds[url] = pageId;
        }
    }

    private static void EnqueueFollowableLinks(
        Queue<QueuedPage> queue,
        IEnumerable<Uri> newLinks,
        int childDepth,
        int maxDepth,
        StartingDomain startingDomain,
        Dictionary<string, long> knownPageIds)
    {
        if (childDepth > maxDepth)
        {
            return;
        }

        foreach (var link in newLinks.Where(startingDomain.Contains))
        {
            queue.Enqueue(new QueuedPage(link, knownPageIds[link.AbsoluteUri], childDepth));
        }
    }
}
