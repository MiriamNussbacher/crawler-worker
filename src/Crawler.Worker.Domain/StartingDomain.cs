namespace Crawler.Worker.Domain;

/// <summary>
/// The site a job crawls: the host of the job's start URL, where a leading "www." is ignored
/// (example.com and www.example.com are the same site; blog.example.com is not).
/// </summary>
public sealed class StartingDomain
{
    private const string WwwPrefix = "www.";

    private readonly string _host;

    public StartingDomain(string host)
    {
        _host = WithoutWww(host);
    }

    public bool Contains(Uri url) => WithoutWww(url.Host) == _host;

    private static string WithoutWww(string host)
    {
        var lowerHost = host.ToLowerInvariant();
        return lowerHost.StartsWith(WwwPrefix, StringComparison.Ordinal) ? lowerHost[WwwPrefix.Length..] : lowerHost;
    }
}
