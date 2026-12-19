namespace Crawler.Worker.Services.Links;

/// <summary>
/// Resolves relative links, strips the fragment, keeps only http(s), lowercases scheme and host
/// and drops the default port. Query string and trailing slash are kept as they are.
/// </summary>
public class UrlNormalizer : IUrlNormalizer
{
    private const int MaxUrlLength = 2048;

    public Uri? Normalize(string href, Uri baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, href.Trim(), out var resolved) || !IsHttp(resolved) || HasCredentials(resolved))
        {
            return null;
        }

        var builder = new UriBuilder(resolved) { Fragment = string.Empty };
        if (resolved.IsDefaultPort)
        {
            builder.Port = -1;
        }

        var normalized = builder.Uri;
        return normalized.AbsoluteUri.Length <= MaxUrlLength ? normalized : null;
    }

    private static bool IsHttp(Uri url) => url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps;

    private static bool HasCredentials(Uri url) => url.UserInfo.Length > 0;
}
