using Crawler.Worker.Domain;

namespace Crawler.Worker.Repositories;

public interface ICrawlJobRepository
{
    Task IncrementPagesCrawledAsync(long crawlJobId, CancellationToken cancellationToken);

    Task<JobStatus> GetStatusAsync(long crawlJobId, CancellationToken cancellationToken);
}
