using System.Text.Json;
using Crawler.Worker.Messages;
using Crawler.Worker.Services.Jobs;

namespace Crawler.Worker.Host.Messaging;

/// <summary>Turns the raw JSON into a <see cref="CrawlJobRequested"/>, or throws <see cref="PoisonMessageException"/>.</summary>
public class CrawlJobMessageDeserializer
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    public CrawlJobRequested Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new PoisonMessageException("Message value is empty");
        }

        CrawlJobRequested? message;
        try
        {
            message = JsonSerializer.Deserialize<CrawlJobRequested>(json, SerializerOptions);
        }
        catch (JsonException exception)
        {
            throw new PoisonMessageException($"Message is not valid JSON for the contract: {exception.Message}");
        }

        if (message is null || message.JobId == Guid.Empty)
        {
            throw new PoisonMessageException("Message has no jobId");
        }

        return message;
    }
}
