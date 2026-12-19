using Crawler.Worker.Domain;

namespace Crawler.Worker.Services.Links;

public class DomainLinkRatioCalculator : IDomainLinkRatioCalculator
{
    private const int RatioDecimals = 4;

    public LinkMetrics Calculate(IReadOnlyCollection<Uri> links, StartingDomain startingDomain)
    {
        var total = links.Count;
        var internalCount = links.Count(startingDomain.Contains);
        var ratio = total == 0
            ? 0m
            : Math.Round((decimal)internalCount / total, RatioDecimals, MidpointRounding.AwayFromZero);

        return new LinkMetrics(total, internalCount, ratio);
    }
}
