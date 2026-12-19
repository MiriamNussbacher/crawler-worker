namespace Crawler.Worker.Services.Crawling;

/// <param name="CrawlJobId">The CrawlJobs.Id (bigint) the pages and edges belong to.</param>
/// <param name="StartUrl">The job's start URL, already normalized.</param>
public record CrawlRequest(long CrawlJobId, Uri StartUrl, int MaxDepth);
