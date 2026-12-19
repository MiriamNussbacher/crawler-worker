using Confluent.Kafka;

namespace Crawler.Worker.Host.Messaging;

public interface IDeadLetterPublisher
{
    /// <summary>Copies the original key and value to the dead-letter topic, with the error and origin as headers. Throws if Kafka does not accept it.</summary>
    Task PublishAsync(ConsumeResult<string, string> original, Exception error, int attempts, CancellationToken cancellationToken);
}
