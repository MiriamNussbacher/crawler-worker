using System.Globalization;
using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Options;

namespace Crawler.Worker.Host.Messaging;

public class DeadLetterPublisher(IProducer<string, string> producer, IOptions<KafkaOptions> options, TimeProvider timeProvider)
    : IDeadLetterPublisher
{
    private const int MaxErrorHeaderLength = 1000;

    public async Task PublishAsync(
        ConsumeResult<string, string> original, Exception error, int attempts, CancellationToken cancellationToken)
    {
        var errorMessage = error.Message.Length <= MaxErrorHeaderLength ? error.Message : error.Message[..MaxErrorHeaderLength];
        var headers = new Headers
        {
            { "dlt-error", Encode(errorMessage) },
            { "dlt-exception-type", Encode(error.GetType().FullName ?? error.GetType().Name) },
            { "dlt-attempts", Encode(attempts.ToString(CultureInfo.InvariantCulture)) },
            { "dlt-original-topic", Encode(original.Topic) },
            { "dlt-original-partition", Encode(original.Partition.Value.ToString(CultureInfo.InvariantCulture)) },
            { "dlt-original-offset", Encode(original.Offset.Value.ToString(CultureInfo.InvariantCulture)) },
            { "dlt-failed-at", Encode(timeProvider.GetUtcNow().ToString("O", CultureInfo.InvariantCulture)) }
        };

        var deadLetter = new Message<string, string>
        {
            Key = original.Message.Key,
            Value = original.Message.Value,
            Headers = headers
        };

        await producer.ProduceAsync(options.Value.DeadLetterTopic, deadLetter, cancellationToken);
    }

    private static byte[] Encode(string value) => Encoding.UTF8.GetBytes(value);
}
