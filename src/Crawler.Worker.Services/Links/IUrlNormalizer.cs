namespace Crawler.Worker.Services.Links;

public interface IUrlNormalizer
{
    /// <summary>
    /// Resolves <paramref name="href"/> against <paramref name="baseUrl"/> and normalizes it.
    /// Returns null for links that are not crawlable http(s) URLs.
    /// </summary>
    Uri? Normalize(string href, Uri baseUrl);
}
