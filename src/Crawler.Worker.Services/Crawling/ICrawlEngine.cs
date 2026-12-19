namespace Crawler.Worker.Services.Crawling;

public interface ICrawlEngine
{
    /// <summary>
    /// Crawls breadth-first from the start URL and saves every page, edge and metric as it goes.
    /// Safe to run again for the same job: existing rows are reused, never duplicated.
    /// </summary>
    Task<CrawlOutcome> CrawlAsync(CrawlRequest request, CancellationToken cancellationToken);
}
