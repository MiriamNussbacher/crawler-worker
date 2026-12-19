using Crawler.Worker.Domain;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Worker.Repositories;

public class CrawlJobRepository(CrawlerDbContext dbContext) : ICrawlJobRepository
{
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
