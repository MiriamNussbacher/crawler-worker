using Crawler.Worker.Domain;
using Crawler.Worker.Services.Links;

namespace Crawler.Worker.Tests.Links;

public class DomainLinkRatioCalculatorTests
{
    private static readonly StartingDomain SiteDomain = new("site.test");

    private readonly DomainLinkRatioCalculator _calculator = new();

    [Fact]
    public void Calculate_MixedInternalAndExternalLinks_ReturnsInternalShare()
    {
        var links = Urls("http://site.test/a", "http://site.test/b", "https://site.test/c", "https://other.test/x");

        var metrics = _calculator.Calculate(links, SiteDomain);

        Assert.Equal(new LinkMetrics(4, 3, 0.75m), metrics);
    }

    [Fact]
    public void Calculate_AllInternalLinks_ReturnsOne()
    {
        var links = Urls("http://site.test/a", "http://site.test/b");

        var metrics = _calculator.Calculate(links, SiteDomain);

        Assert.Equal(new LinkMetrics(2, 2, 1m), metrics);
    }

    [Fact]
    public void Calculate_AllExternalLinks_ReturnsZero()
    {
        var links = Urls("https://other.test/a", "https://another.test/b");

        var metrics = _calculator.Calculate(links, SiteDomain);

        Assert.Equal(new LinkMetrics(2, 0, 0m), metrics);
    }

    [Fact]
    public void Calculate_NoLinks_ReturnsZero()
    {
        var metrics = _calculator.Calculate([], SiteDomain);

        Assert.Equal(new LinkMetrics(0, 0, 0m), metrics);
    }

    [Theory]
    [InlineData(1, 3, 0.3333)]
    [InlineData(2, 3, 0.6667)]
    [InlineData(1, 7, 0.1429)]
    public void Calculate_RoundsToFourDecimals(int internalCount, int total, decimal expected)
    {
        var internalLinks = Enumerable.Range(0, internalCount).Select(i => $"http://site.test/{i}");
        var externalLinks = Enumerable.Range(0, total - internalCount).Select(i => $"http://other.test/{i}");

        var metrics = _calculator.Calculate(Urls([.. internalLinks, .. externalLinks]), SiteDomain);

        Assert.Equal(expected, metrics.DomainLinkRatio);
    }

    [Fact]
    public void Calculate_WwwHostIsInternal_SubdomainIsExternal()
    {
        var links = Urls("http://www.site.test/a", "http://blog.site.test/b");

        var metrics = _calculator.Calculate(links, SiteDomain);

        Assert.Equal(new LinkMetrics(2, 1, 0.5m), metrics);
    }

    [Fact]
    public void Calculate_StartingDomainWithWww_TreatsBareHostAsInternal()
    {
        var links = Urls("http://site.test/a");

        var metrics = _calculator.Calculate(links, new StartingDomain("www.site.test"));

        Assert.Equal(1, metrics.InternalOutgoingLinks);
    }

    private static List<Uri> Urls(params string[] urls) => urls.Select(url => new Uri(url)).ToList();
}
