using System.Net;

namespace Crawler.Worker.Services.Fetching;

public interface IInternalAddressFilter
{
    /// <summary>True for loopback, private, link-local, CGNAT, unspecified, multicast and reserved addresses.</summary>
    bool IsInternal(IPAddress address);
}
