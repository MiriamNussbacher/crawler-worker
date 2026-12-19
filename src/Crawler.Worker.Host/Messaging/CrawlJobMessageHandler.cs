using Confluent.Kafka;
using Crawler.Worker.Messages;
using Crawler.Worker.Repositories;
using Crawler.Worker.Services.Jobs;
using Microsoft.Extensions.Options;

namespace Crawler.Worker.Host.Messaging;

/// <summary>
/// Handles one Kafka message: deserialize, process with retries, and dead-letter it when it is poison or keeps failing.
/// When this returns, the message is done (processed or dead-lettered) and its offset may be committed.
/// </summary>
public class CrawlJobMessageHandler(
    CrawlJobMessageDeserializer deserializer,
    IServiceScopeFactory scopeFactory,
    IDeadLetterPublisher deadLetterPublisher,
    IOptions<KafkaOptions> options,
    TimeProvider timeProvider,
    ILogger<CrawlJobMessageHandler> logger)
{
    public async Task HandleAsync(ConsumeResult<string, string> result, CancellationToken cancellationToken)
    {
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["JobId"] = result.Message.Key ?? string.Empty,
            ["KafkaPartition"] = result.Partition.Value,
            ["KafkaOffset"] = result.Offset.Value
        });

        CrawlJobRequested message;
        try
        {
            message = deserializer.Deserialize(result.Message.Value);
        }
        catch (PoisonMessageException exception)
        {
            await DeadLetterAsync(result, exception, attempts: 1, cancellationToken);
            return;
        }

        await ProcessWithRetriesAsync(result, message, cancellationToken);
    }

    private async Task ProcessWithRetriesAsync(
        ConsumeResult<string, string> result, CrawlJobRequested message, CancellationToken cancellationToken)
    {
        var maxAttempts = options.Value.MaxAttempts;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ProcessOnceAsync(message, cancellationToken);
                return;
            }
            catch (PoisonMessageException exception)
            {
                await DeadLetterAsync(result, exception, attempt, cancellationToken);
                return;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested && attempt < maxAttempts)
            {
                var delay = options.Value.InitialRetryDelay * Math.Pow(2, attempt - 1);
                logger.LogWarning(
                    exception,
                    "Attempt {Attempt} of {MaxAttempts} for job {JobId} failed; retrying in {RetryDelay}",
                    attempt, maxAttempts, message.JobId, delay);
                await Task.Delay(delay, timeProvider, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                await DeadLetterAsync(result, exception, attempt, cancellationToken);
                return;
            }
        }
    }

    private async Task ProcessOnceAsync(CrawlJobRequested message, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var processor = scope.ServiceProvider.GetRequiredService<ICrawlJobProcessor>();
        await processor.ProcessAsync(message, cancellationToken);
    }

    private async Task DeadLetterAsync(
        ConsumeResult<string, string> result, Exception error, int attempts, CancellationToken cancellationToken)
    {
        await deadLetterPublisher.PublishAsync(result, error, attempts, cancellationToken);
        logger.LogError(
            error,
            "Message sent to dead-letter topic {DeadLetterTopic} after {Attempts} attempt(s)",
            options.Value.DeadLetterTopic, attempts);

        if (Guid.TryParse(result.Message.Key, out var jobId))
        {
            await MarkJobFailedAsync(jobId, $"Message could not be processed: {error.Message}", cancellationToken);
        }
    }

    // Best effort: the message is already safe in the dead-letter topic, so a DB failure here is only logged.
    private async Task MarkJobFailedAsync(Guid jobId, string reason, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<ICrawlJobRepository>();
            if (await repository.TryFailAsync(jobId, reason, timeProvider.GetUtcNow().UtcDateTime, cancellationToken))
            {
                logger.LogWarning("Job {JobId} marked Failed: {FailureReason}", jobId, reason);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Could not mark job {JobId} as Failed after dead-lettering", jobId);
        }
    }
}
