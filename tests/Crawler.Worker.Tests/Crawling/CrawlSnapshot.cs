using Crawler.Worker.Domain;

namespace Crawler.Worker.Tests.Crawling;

/// <summary>What one job left in the database: its pages by URL, its edges as (parent URL, child URL), and its progress.</summary>
public record CrawlSnapshot(
    IReadOnlyDictionary<string, Page> PagesByUrl,
    IReadOnlySet<(string Parent, string Child)> Edges,
    int PagesCrawled);
