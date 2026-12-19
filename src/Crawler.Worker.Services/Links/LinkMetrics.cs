namespace Crawler.Worker.Services.Links;

public record LinkMetrics(int TotalOutgoingLinks, int InternalOutgoingLinks, decimal DomainLinkRatio);
