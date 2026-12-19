using System.Diagnostics.CodeAnalysis;

namespace Crawler.Worker.Services.Fetching;

/// <summary>Either the HTML of a page (and the URL it ended up at after redirects) or why it could not be crawled.</summary>
public record PageFetchResult(string? Html, Uri? FinalUrl, string? FailureReason)
{
    [MemberNotNullWhen(true, nameof(Html), nameof(FinalUrl))]
    [MemberNotNullWhen(false, nameof(FailureReason))]
    public bool IsHtml => Html is not null;

    public static PageFetchResult HtmlPage(string html, Uri finalUrl) => new(html, finalUrl, null);

    public static PageFetchResult Failed(string reason) => new(null, null, reason);
}
