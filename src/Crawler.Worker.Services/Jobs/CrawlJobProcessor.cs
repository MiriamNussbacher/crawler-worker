using Crawler.Worker.Domain;
using Crawler.Worker.Messages;
using Crawler.Worker.Repositories;
using Crawler.Worker.Services.Crawling;
using Crawler.Worker.Services.Links;
using Microsoft.Extensions.Logging;

namespace Crawler.Worker.Services.Jobs;

public class CrawlJobProcessor(
    ICrawlJobRepository crawlJobRepository,
    ICrawlEngine crawlEngine,
    IUrlNormalizer urlNormalizer,
    TimeProvider timeProvider,
    ILogger<CrawlJobProcessor> logger) : ICrawlJobProcessor
{
    public async Task ProcessAsync(CrawlJobRequested message, CancellationToken cancellationToken)
    {
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["JobId"] = message.JobId });

        var job = await crawlJobRepository.FindByJobIdAsync(message.JobId, cancellationToken)
            ?? throw new PoisonMessageException($"Job {message.JobId} does not exist");

        if (IsFinal(job.Status))
        {
            logger.LogInformation("Job {JobId} is already {Status}; message skipped", job.JobId, job.Status);
            return;
        }

        var startUrl = NormalizeStartUrl(job.Url);
        if (startUrl is null)
        {
            await FailAsync(job.JobId, "Invalid start URL", cancellationToken);
            return;
        }

        if (!await crawlJobRepository.TryStartAsync(job.JobId, UtcNow(), cancellationToken))
        {
            logger.LogInformation("Job {JobId} changed status before it could start; message skipped", job.JobId);
            return;
        }

        logger.LogInformation("Job {JobId} started: crawling {Url} to depth {MaxDepth}", job.JobId, startUrl, job.MaxDepth);
        var outcome = await crawlEngine.CrawlAsync(new CrawlRequest(job.Id, startUrl, job.MaxDepth), cancellationToken);
        await FinishAsync(job.JobId, outcome, cancellationToken);
    }

    private async Task FinishAsync(Guid jobId, CrawlOutcome outcome, CancellationToken cancellationToken)
    {
        switch (outcome.Status)
        {
            case CrawlOutcomeStatus.Completed:
                await CompleteAsync(jobId, cancellationToken);
                break;
            case CrawlOutcomeStatus.StartPageFailed:
                await FailAsync(jobId, $"Start page could not be crawled: {outcome.FailureReason}", cancellationToken);
                break;
            case CrawlOutcomeStatus.Canceled:
                logger.LogInformation("Job {JobId} canceled", jobId);
                break;
        }
    }

    private async Task CompleteAsync(Guid jobId, CancellationToken cancellationToken)
    {
        if (await crawlJobRepository.TryCompleteAsync(jobId, UtcNow(), cancellationToken))
        {
            logger.LogInformation("Job {JobId} completed", jobId);
            return;
        }

        logger.LogInformation("Job {JobId} crawl finished but the job was no longer Running; status left as is", jobId);
    }

    private async Task FailAsync(Guid jobId, string reason, CancellationToken cancellationToken)
    {
        if (await crawlJobRepository.TryFailAsync(jobId, reason, UtcNow(), cancellationToken))
        {
            logger.LogWarning("Job {JobId} failed: {FailureReason}", jobId, reason);
        }
    }

    private Uri? NormalizeStartUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var absolute) ? urlNormalizer.Normalize(url, absolute) : null;

    private static bool IsFinal(JobStatus status) =>
        status is JobStatus.Completed or JobStatus.Failed or JobStatus.Canceled;

    private DateTime UtcNow() => timeProvider.GetUtcNow().UtcDateTime;
}
