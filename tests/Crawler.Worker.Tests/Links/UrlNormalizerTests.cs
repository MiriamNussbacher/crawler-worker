using Crawler.Worker.Services.Links;

namespace Crawler.Worker.Tests.Links;

public class UrlNormalizerTests
{
    private static readonly Uri PageUrl = new("http://site.test/docs/guide/intro");

    private readonly UrlNormalizer _normalizer = new();

    [Theory]
    [InlineData("/about", "http://site.test/about")]
    [InlineData("setup", "http://site.test/docs/guide/setup")]
    [InlineData("../api", "http://site.test/docs/api")]
    [InlineData("//cdn.test/lib.js", "http://cdn.test/lib.js")]
    [InlineData("https://other.test/page", "https://other.test/page")]
    public void Normalize_ResolvesRelativeLinksAgainstPageUrl(string href, string expected)
    {
        var result = _normalizer.Normalize(href, PageUrl);

        Assert.Equal(expected, result?.AbsoluteUri);
    }

    [Theory]
    [InlineData("/about#team", "http://site.test/about")]
    [InlineData("#top", "http://site.test/docs/guide/intro")]
    [InlineData("https://other.test/page?x=1#section", "https://other.test/page?x=1")]
    public void Normalize_StripsFragment(string href, string expected)
    {
        var result = _normalizer.Normalize(href, PageUrl);

        Assert.Equal(expected, result?.AbsoluteUri);
    }

    [Theory]
    [InlineData("mailto:team@site.test")]
    [InlineData("tel:+123456789")]
    [InlineData("javascript:void(0)")]
    [InlineData("ftp://site.test/file.txt")]
    [InlineData("data:text/html,hello")]
    [InlineData("http://user:secret@site.test/")]
    public void Normalize_IgnoresNonHttpAndCredentialLinks(string href)
    {
        var result = _normalizer.Normalize(href, PageUrl);

        Assert.Null(result);
    }

    [Theory]
    [InlineData("HTTP://Site.TEST/Path", "http://site.test/Path")]
    [InlineData("http://site.test:80/a", "http://site.test/a")]
    [InlineData("https://site.test:443/a", "https://site.test/a")]
    [InlineData("http://site.test:8080/a", "http://site.test:8080/a")]
    [InlineData("http://site.test", "http://site.test/")]
    [InlineData("/a/", "http://site.test/a/")]
    [InlineData("/search?q=1&page=2", "http://site.test/search?q=1&page=2")]
    public void Normalize_LowercasesSchemeAndHostAndDropsDefaultPort(string href, string expected)
    {
        var result = _normalizer.Normalize(href, PageUrl);

        Assert.Equal(expected, result?.AbsoluteUri);
    }

    [Fact]
    public void Normalize_DifferentSpellingsOfSameUrl_GiveSameResult()
    {
        string[] spellings = ["/about", "/about#team", "HTTP://SITE.test/about", "http://site.test:80/about", "../../about"];

        var results = spellings.Select(href => _normalizer.Normalize(href, PageUrl)?.AbsoluteUri).Distinct().ToList();

        Assert.Equal(["http://site.test/about"], results);
    }

    [Fact]
    public void Normalize_UrlLongerThan2048Characters_ReturnsNull()
    {
        var href = "/" + new string('a', 2048);

        var result = _normalizer.Normalize(href, PageUrl);

        Assert.Null(result);
    }
}
