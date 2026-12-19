namespace Crawler.Worker.Domain;

public enum JobStatus
{
    Pending,
    Running,
    Completed,
    Failed,
    Canceled
}
