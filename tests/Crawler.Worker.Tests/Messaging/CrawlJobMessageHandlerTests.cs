using Confluent.Kafka;
using Crawler.Worker.Host.Messaging;
using Crawler.Worker.Messages;
using Crawler.Worker.Repositories;
using Crawler.Worker.Services.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace Crawler.Worker.Tests.Messaging;

public class CrawlJobMessageHandlerTests
{
    private const int MaxAttempts = 3;

    private static readonly Guid JobId = Guid.NewGuid();

    private readonly Mock<ICrawlJobProcessor> _processor = new();
    private readonly Mock<ICrawlJobRepository> _repository = new();
    private readonly Mock<IDeadLetterPublisher> _deadLetterPublisher = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Handle_ValidMessage_ProcessesOnceWithoutDeadLetter()
    {
        await CreateHandler().HandleAsync(Received(ValidJson()), CancellationToken);

        _processor.Verify(processor => processor.ProcessAsync(
            It.Is<CrawlJobRequested>(message => message.JobId == JobId && message.MaxDepth == 2), It.IsAny<CancellationToken>()), Times.Once);
        _deadLetterPublisher.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("""{ "url": "https://site.test/", "maxDepth": 2, "requestedAt": "2026-12-19T21:53:42Z" }""")]
    [InlineData("""{ "jobId": "00000000-0000-0000-0000-000000000000", "url": "https://site.test/", "maxDepth": 2, "requestedAt": "2026-12-19T21:53:42Z" }""")]
    public async Task Handle_MalformedMessage_DeadLettersWithoutProcessingAndFailsJob(string json)
    {
        var result = Received(json);

        await CreateHandler().HandleAsync(result, CancellationToken);

        _processor.VerifyNoOtherCalls();
        VerifyDeadLettered<PoisonMessageException>(result, attempts: 1);
        VerifyJobMarkedFailed();
    }

    [Fact]
    public async Task Handle_ProcessorReportsPoison_DeadLettersWithoutRetrying()
    {
        _processor
            .Setup(processor => processor.ProcessAsync(It.IsAny<CrawlJobRequested>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new PoisonMessageException("Job does not exist"));
        var result = Received(ValidJson());

        await CreateHandler().HandleAsync(result, CancellationToken);

        _processor.Verify(processor => processor.ProcessAsync(It.IsAny<CrawlJobRequested>(), It.IsAny<CancellationToken>()), Times.Once);
        VerifyDeadLettered<PoisonMessageException>(result, attempts: 1);
    }

    [Fact]
    public async Task Handle_TransientFailureThenSuccess_RetriesWithoutDeadLetter()
    {
        _processor
            .SetupSequence(processor => processor.ProcessAsync(It.IsAny<CrawlJobRequested>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("SQL timeout"))
            .ThrowsAsync(new TimeoutException("SQL timeout"))
            .Returns(Task.CompletedTask);

        await CreateHandler().HandleAsync(Received(ValidJson()), CancellationToken);

        _processor.Verify(processor => processor.ProcessAsync(It.IsAny<CrawlJobRequested>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
        _deadLetterPublisher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_FailsOnEveryAttempt_DeadLettersAfterMaxAttemptsAndFailsJob()
    {
        _processor
            .Setup(processor => processor.ProcessAsync(It.IsAny<CrawlJobRequested>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("SQL timeout"));
        var result = Received(ValidJson());

        await CreateHandler().HandleAsync(result, CancellationToken);

        _processor.Verify(processor => processor.ProcessAsync(It.IsAny<CrawlJobRequested>(), It.IsAny<CancellationToken>()), Times.Exactly(MaxAttempts));
        VerifyDeadLettered<TimeoutException>(result, attempts: MaxAttempts);
        VerifyJobMarkedFailed();
    }

    [Fact]
    public async Task Handle_DeadLetterPublishFails_Throws()
    {
        _deadLetterPublisher
            .Setup(publisher => publisher.PublishAsync(
                It.IsAny<ConsumeResult<string, string>>(), It.IsAny<Exception>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KafkaException(ErrorCode.Local_Transport));

        await Assert.ThrowsAsync<KafkaException>(() => CreateHandler().HandleAsync(Received("{ not json"), CancellationToken));
    }

    private CrawlJobMessageHandler CreateHandler()
    {
        _repository
            .Setup(repository => repository.TryFailAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var services = new ServiceCollection()
            .AddScoped(_ => _processor.Object)
            .AddScoped(_ => _repository.Object)
            .BuildServiceProvider();

        return new CrawlJobMessageHandler(
            new CrawlJobMessageDeserializer(),
            services.GetRequiredService<IServiceScopeFactory>(),
            _deadLetterPublisher.Object,
            Options.Create(new KafkaOptions { MaxAttempts = MaxAttempts, InitialRetryDelay = TimeSpan.Zero }),
            TimeProvider.System,
            NullLogger<CrawlJobMessageHandler>.Instance);
    }

    private static string ValidJson() =>
        $$"""{ "jobId": "{{JobId}}", "url": "https://site.test/docs", "maxDepth": 2, "requestedAt": "2026-12-19T21:53:42.48Z" }""";

    private static ConsumeResult<string, string> Received(string value) => new()
    {
        Topic = "crawl-jobs.requested",
        Partition = new Partition(0),
        Offset = new Offset(7),
        Message = new Message<string, string> { Key = JobId.ToString(), Value = value }
    };

    private void VerifyDeadLettered<TException>(ConsumeResult<string, string> result, int attempts) where TException : Exception =>
        _deadLetterPublisher.Verify(publisher => publisher.PublishAsync(
            result, It.IsAny<TException>(), attempts, It.IsAny<CancellationToken>()), Times.Once);

    private void VerifyJobMarkedFailed() =>
        _repository.Verify(repository => repository.TryFailAsync(
            JobId, It.Is<string>(reason => reason.StartsWith("Message could not be processed")), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
}
