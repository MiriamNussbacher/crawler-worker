namespace Crawler.Worker.Services.Links;

public interface ILinkExtractor
{
    /// <summary>Returns the page's unique, normalized http(s) links, in document order.</summary>
    IReadOnlyList<Uri> ExtractLinks(string html, Uri pageUrl);
}
