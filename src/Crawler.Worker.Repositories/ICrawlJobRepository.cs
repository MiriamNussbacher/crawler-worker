using Crawler.Worker.Domain;

namespace Crawler.Worker.Repositories;

public interface ICrawlJobRepository
{
    Task<CrawlJob?> FindByJobIdAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>
    /// Pending or Running → Running: sets StartedAt only if it is still NULL and resets PagesCrawled to 0.
    /// Returns false if the job is in any other status.
    /// </summary>
    Task<bool> TryStartAsync(Guid jobId, DateTime startedAt, CancellationToken cancellationToken);

    /// <summary>Running → Completed. Returns false if the job is no longer Running (e.g. it was canceled).</summary>
    Task<bool> TryCompleteAsync(Guid jobId, DateTime completedAt, CancellationToken cancellationToken);

    /// <summary>Pending or Running → Failed with a reason. Returns false if the job already has a final status.</summary>
    Task<bool> TryFailAsync(Guid jobId, string failureReason, DateTime completedAt, CancellationToken cancellationToken);

    Task IncrementPagesCrawledAsync(long crawlJobId, CancellationToken cancellationToken);

    Task<JobStatus> GetStatusAsync(long crawlJobId, CancellationToken cancellationToken);
}
