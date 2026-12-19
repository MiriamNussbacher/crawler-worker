namespace Crawler.Worker.Services.Fetching;

public class BlockedAddressException(string host)
    : Exception($"Blocked: host '{host}' resolves to an internal address");
