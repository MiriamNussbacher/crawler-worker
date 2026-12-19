using Crawler.Worker.Domain;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Worker.Repositories;

public class EdgeRepository(CrawlerDbContext dbContext) : IEdgeRepository
{
    public async Task AddEdgesAsync(
        long crawlJobId, long parentPageId, IReadOnlyCollection<long> childPageIds, CancellationToken cancellationToken)
    {
        var existingChildIds = await dbContext.Edges
            .Where(edge => edge.CrawlJobId == crawlJobId && edge.ParentPageId == parentPageId)
            .Select(edge => edge.ChildPageId)
            .ToListAsync(cancellationToken);

        var newChildIds = childPageIds.Except(existingChildIds).ToList();
        if (newChildIds.Count == 0)
        {
            return;
        }

        var newEdges = newChildIds.Select(childId => NewEdge(crawlJobId, parentPageId, childId)).ToList();
        if (await dbContext.TryInsertAsync(newEdges, cancellationToken))
        {
            return;
        }

        foreach (var childId in newChildIds)
        {
            await dbContext.TryInsertAsync([NewEdge(crawlJobId, parentPageId, childId)], cancellationToken);
        }
    }

    private static Edge NewEdge(long crawlJobId, long parentPageId, long childPageId) =>
        new() { CrawlJobId = crawlJobId, ParentPageId = parentPageId, ChildPageId = childPageId };
}
