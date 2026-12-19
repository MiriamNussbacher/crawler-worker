using System.ComponentModel.DataAnnotations;

namespace Crawler.Worker.Services.Crawling;

public class CrawlerOptions
{
    public const string SectionName = "Crawler";

    /// <summary>Safety limit: the most pages fetched over HTTP for one job.</summary>
    [Range(1, 10_000)]
    public int MaxPagesPerJob { get; set; } = 200;
}
