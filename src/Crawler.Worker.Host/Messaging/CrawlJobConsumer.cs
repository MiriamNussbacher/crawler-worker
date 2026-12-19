using Confluent.Kafka;
using Microsoft.Extensions.Options;

namespace Crawler.Worker.Host.Messaging;

/// <summary>
/// The consume loop: one message at a time, offset committed only after the message is processed or dead-lettered
/// (at-least-once). An exception that escapes (e.g. the dead-letter topic is unreachable) stops the host without
/// committing, so the message is redelivered after the restart.
/// </summary>
public class CrawlJobConsumer(
    IConsumer<string, string> consumer,
    CrawlJobMessageHandler handler,
    IOptions<KafkaOptions> options,
    ILogger<CrawlJobConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        consumer.Subscribe(options.Value.Topic);
        logger.LogInformation("Consuming {Topic} as group {GroupId}", options.Value.Topic, options.Value.GroupId);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var result = ConsumeNext(stoppingToken);
                if (result is null)
                {
                    continue;
                }

                await handler.HandleAsync(result, stoppingToken);
                consumer.Commit(result);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Consumer stopping");
        }
        finally
        {
            consumer.Close();
        }
    }

    private ConsumeResult<string, string>? ConsumeNext(CancellationToken stoppingToken)
    {
        try
        {
            return consumer.Consume(stoppingToken);
        }
        catch (ConsumeException exception) when (!exception.Error.IsFatal)
        {
            logger.LogWarning(exception, "Kafka consume error {KafkaErrorCode}; continuing", exception.Error.Code);
            return null;
        }
    }
}
