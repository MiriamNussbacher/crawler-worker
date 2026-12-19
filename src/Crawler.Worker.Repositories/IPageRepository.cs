namespace Crawler.Worker.Repositories;

public interface IPageRepository
{
    /// <summary>
    /// Returns the page id for every URL, inserting the URLs that have no row yet with the given depth.
    /// Existing rows keep their depth. Safe to call again for the same URLs.
    /// </summary>
    Task<IReadOnlyDictionary<string, long>> GetOrAddPagesAsync(
        long crawlJobId, IReadOnlyCollection<string> urls, int depth, CancellationToken cancellationToken);

    Task MarkCrawledAsync(
        long pageId,
        int totalOutgoingLinks,
        int internalOutgoingLinks,
        decimal domainLinkRatio,
        DateTime crawledAt,
        CancellationToken cancellationToken);
}
