namespace Crawler.Worker.Services.Crawling;

internal record QueuedPage(Uri Url, long PageId, int Depth);
