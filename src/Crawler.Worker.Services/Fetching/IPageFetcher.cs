namespace Crawler.Worker.Services.Fetching;

public interface IPageFetcher
{
    Task<PageFetchResult> FetchAsync(Uri url, CancellationToken cancellationToken);
}
