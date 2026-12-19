namespace Crawler.Worker.Repositories;

public interface IEdgeRepository
{
    /// <summary>Adds parent → child edges that do not exist yet. Safe to call again for the same edges.</summary>
    Task AddEdgesAsync(long crawlJobId, long parentPageId, IReadOnlyCollection<long> childPageIds, CancellationToken cancellationToken);
}
