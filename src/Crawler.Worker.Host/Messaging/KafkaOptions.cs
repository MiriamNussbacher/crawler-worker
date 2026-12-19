using System.ComponentModel.DataAnnotations;

namespace Crawler.Worker.Host.Messaging;

public class KafkaOptions
{
    public const string SectionName = "Kafka";

    [Required]
    public string BootstrapServers { get; set; } = string.Empty;

    [Required]
    public string GroupId { get; set; } = "crawler-worker";

    [Required]
    public string Topic { get; set; } = "crawl-jobs.requested";

    [Required]
    public string DeadLetterTopic { get; set; } = "crawl-jobs.requested.dlt";

    /// <summary>Attempts per message (first try included) before it goes to the dead-letter topic.</summary>
    [Range(1, 10)]
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Delay before the first retry; doubles on every further retry (2s, 4s, ...).</summary>
    public TimeSpan InitialRetryDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Must exceed the longest crawl, or Kafka drops the consumer from the group and redelivers the job.</summary>
    [Range(60_000, int.MaxValue)]
    public int MaxPollIntervalMs { get; set; } = 1_800_000;
}
