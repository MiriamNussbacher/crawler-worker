using Crawler.Worker.Domain;

namespace Crawler.Worker.Services.Links;

public interface IDomainLinkRatioCalculator
{
    /// <param name="links">The page's unique, normalized http(s) outgoing links.</param>
    LinkMetrics Calculate(IReadOnlyCollection<Uri> links, StartingDomain startingDomain);
}
