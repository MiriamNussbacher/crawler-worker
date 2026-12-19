using Crawler.Worker.Messages;

namespace Crawler.Worker.Services.Jobs;

public interface ICrawlJobProcessor
{
    /// <summary>
    /// Runs one crawl job: Pending/Running → Running → Completed or Failed. Jobs that already have a final
    /// status are skipped. Throws <see cref="PoisonMessageException"/> if the job does not exist; any other
    /// exception is unexpected and may be transient.
    /// </summary>
    Task ProcessAsync(CrawlJobRequested message, CancellationToken cancellationToken);
}
