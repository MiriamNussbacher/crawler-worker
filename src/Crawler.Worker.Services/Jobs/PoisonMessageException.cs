namespace Crawler.Worker.Services.Jobs;

/// <summary>A message that can never succeed, however often it is retried. It goes straight to the dead-letter topic.</summary>
public class PoisonMessageException(string message) : Exception(message);
