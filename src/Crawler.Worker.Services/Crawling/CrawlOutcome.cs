namespace Crawler.Worker.Services.Crawling;

public record CrawlOutcome(CrawlOutcomeStatus Status, string? FailureReason)
{
    public static CrawlOutcome Completed() => new(CrawlOutcomeStatus.Completed, null);

    public static CrawlOutcome Canceled() => new(CrawlOutcomeStatus.Canceled, null);

    public static CrawlOutcome StartPageFailed(string reason) => new(CrawlOutcomeStatus.StartPageFailed, reason);
}
