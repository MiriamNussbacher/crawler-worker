using Crawler.Worker.Domain;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Worker.Repositories;

public class PageRepository(CrawlerDbContext dbContext) : IPageRepository
{
    public async Task<IReadOnlyDictionary<string, long>> GetOrAddPagesAsync(
        long crawlJobId, IReadOnlyCollection<string> urls, int depth, CancellationToken cancellationToken)
    {
        var pageIds = await FindPageIdsAsync(crawlJobId, urls, cancellationToken);
        var missingUrls = urls.Where(url => !pageIds.ContainsKey(url)).ToList();
        if (missingUrls.Count == 0)
        {
            return pageIds;
        }

        var newPages = missingUrls.Select(url => NewPage(crawlJobId, url, depth)).ToList();
        if (await dbContext.TryInsertAsync(newPages, cancellationToken))
        {
            foreach (var page in newPages)
            {
                pageIds[page.Url] = page.Id;
            }

            return pageIds;
        }

        foreach (var url in missingUrls)
        {
            pageIds[url] = await GetOrAddPageAsync(crawlJobId, url, depth, cancellationToken);
        }

        return pageIds;
    }

    public Task MarkCrawledAsync(
        long pageId,
        int totalOutgoingLinks,
        int internalOutgoingLinks,
        decimal domainLinkRatio,
        DateTime crawledAt,
        CancellationToken cancellationToken) =>
        dbContext.Pages
            .Where(page => page.Id == pageId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(page => page.TotalOutgoingLinks, totalOutgoingLinks)
                .SetProperty(page => page.InternalOutgoingLinks, internalOutgoingLinks)
                .SetProperty(page => page.DomainLinkRatio, domainLinkRatio)
                .SetProperty(page => page.CrawledAt, crawledAt),
                cancellationToken);

    private async Task<long> GetOrAddPageAsync(long crawlJobId, string url, int depth, CancellationToken cancellationToken)
    {
        var page = NewPage(crawlJobId, url, depth);
        if (await dbContext.TryInsertAsync([page], cancellationToken))
        {
            return page.Id;
        }

        var existing = await FindPageIdsAsync(crawlJobId, [url], cancellationToken);
        return existing[url];
    }

    // The Url column uses a case-insensitive collation, so SQL may return rows that differ only in case;
    // keying the dictionary by the exact stored Url keeps only the exact matches.
    private async Task<Dictionary<string, long>> FindPageIdsAsync(
        long crawlJobId, IReadOnlyCollection<string> urls, CancellationToken cancellationToken)
    {
        var rows = await dbContext.Pages
            .Where(page => page.CrawlJobId == crawlJobId && urls.Contains(page.Url))
            .Select(page => new { page.Id, page.Url })
            .ToListAsync(cancellationToken);

        return rows
            .Where(row => urls.Contains(row.Url, StringComparer.Ordinal))
            .ToDictionary(row => row.Url, row => row.Id, StringComparer.Ordinal);
    }

    private static Page NewPage(long crawlJobId, string url, int depth) =>
        new() { CrawlJobId = crawlJobId, Url = url, Depth = depth };
}
