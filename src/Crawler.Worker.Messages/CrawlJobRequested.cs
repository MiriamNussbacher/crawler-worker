namespace Crawler.Worker.Messages;

/// <summary>
/// This repo's copy of the contract on topic <c>crawl-jobs.requested</c> (key = jobId), published by the API
/// after it saves the job as Pending. JSON in camelCase:
/// <c>{ "jobId": "&lt;guid&gt;", "url": "&lt;absolute http(s) url&gt;", "maxDepth": 2, "requestedAt": "&lt;ISO-8601 UTC&gt;" }</c>
/// </summary>
public record CrawlJobRequested(Guid JobId, string Url, int MaxDepth, DateTimeOffset RequestedAt);
