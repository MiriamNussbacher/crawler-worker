using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Crawler.Worker.Services.Links;

public class LinkExtractor(IUrlNormalizer urlNormalizer) : ILinkExtractor
{
    public IReadOnlyList<Uri> ExtractLinks(string html, Uri pageUrl)
    {
        var document = new HtmlParser().ParseDocument(html);
        var baseUrl = ResolveBaseUrl(document, pageUrl);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var links = new List<Uri>();
        foreach (var anchor in document.QuerySelectorAll("a[href]"))
        {
            if (anchor.GetAttribute("href") is not { } href)
            {
                continue;
            }

            var link = urlNormalizer.Normalize(href, baseUrl);
            if (link is not null && seen.Add(link.AbsoluteUri))
            {
                links.Add(link);
            }
        }

        return links;
    }

    private Uri ResolveBaseUrl(IDocument document, Uri pageUrl)
    {
        var baseHref = document.QuerySelector("base[href]")?.GetAttribute("href");
        return baseHref is null ? pageUrl : urlNormalizer.Normalize(baseHref, pageUrl) ?? pageUrl;
    }
}
