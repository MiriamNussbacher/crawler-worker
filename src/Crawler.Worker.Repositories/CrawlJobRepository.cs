using Crawler.Worker.Domain;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Worker.Repositories;

public class CrawlJobRepository(CrawlerDbContext dbContext) : ICrawlJobRepository
{
    private const int MaxFailureReasonLength = 1000;

    public Task<CrawlJob?> FindByJobIdAsync(Guid jobId, CancellationToken cancellationToken) =>
        dbContext.CrawlJobs
            .AsNoTracking()
            .SingleOrDefaultAsync(job => job.JobId == jobId, cancellationToken);

    public async Task<bool> TryStartAsync(Guid jobId, DateTime startedAt, CancellationToken cancellationToken)
    {
        var updated = await dbContext.CrawlJobs
            .Where(job => job.JobId == jobId && (job.Status == JobStatus.Pending || job.Status == JobStatus.Running))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.Status, JobStatus.Running)
                .SetProperty(job => job.StartedAt, job => job.StartedAt ?? startedAt)
                .SetProperty(job => job.PagesCrawled, 0),
                cancellationToken);
        return updated == 1;
    }

    public async Task<bool> TryCompleteAsync(Guid jobId, DateTime completedAt, CancellationToken cancellationToken)
    {
        var updated = await dbContext.CrawlJobs
            .Where(job => job.JobId == jobId && job.Status == JobStatus.Running)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.Status, JobStatus.Completed)
                .SetProperty(job => job.CompletedAt, completedAt),
                cancellationToken);
        return updated == 1;
    }

    public async Task<bool> TryFailAsync(Guid jobId, string failureReason, DateTime completedAt, CancellationToken cancellationToken)
    {
        var reason = failureReason.Length <= MaxFailureReasonLength ? failureReason : failureReason[..MaxFailureReasonLength];
        var updated = await dbContext.CrawlJobs
            .Where(job => job.JobId == jobId && (job.Status == JobStatus.Pending || job.Status == JobStatus.Running))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.Status, JobStatus.Failed)
                .SetProperty(job => job.FailureReason, reason)
                .SetProperty(job => job.CompletedAt, completedAt),
                cancellationToken);
        return updated == 1;
    }

    public Task IncrementPagesCrawledAsync(long crawlJobId, CancellationToken cancellationToken) =>
        dbContext.CrawlJobs
            .Where(job => job.Id == crawlJobId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(job => job.PagesCrawled, job => job.PagesCrawled + 1), cancellationToken);

    public Task<JobStatus> GetStatusAsync(long crawlJobId, CancellationToken cancellationToken) =>
        dbContext.CrawlJobs
            .Where(job => job.Id == crawlJobId)
            .Select(job => job.Status)
            .SingleAsync(cancellationToken);
}
