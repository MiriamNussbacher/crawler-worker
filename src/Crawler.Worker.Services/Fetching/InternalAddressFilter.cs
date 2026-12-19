using System.Net;
using System.Net.Sockets;

namespace Crawler.Worker.Services.Fetching;

public class InternalAddressFilter : IInternalAddressFilter
{
    public bool IsInternal(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily == AddressFamily.InterNetwork
            ? IsInternalIPv4(address)
            : IsInternalIPv6(address);
    }

    private static bool IsInternalIPv4(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] switch
        {
            0 or 10 or 127 => true,                  // "this network", private, loopback
            100 => bytes[1] is >= 64 and <= 127,     // CGNAT 100.64.0.0/10
            169 => bytes[1] == 254,                  // link-local (incl. cloud metadata 169.254.169.254)
            172 => bytes[1] is >= 16 and <= 31,      // private 172.16.0.0/12
            192 => bytes[1] == 168,                  // private 192.168.0.0/16
            >= 224 => true,                          // multicast, reserved, broadcast
            _ => false
        };
    }

    private static bool IsInternalIPv6(IPAddress address) =>
        IPAddress.IsLoopback(address)
        || address.Equals(IPAddress.IPv6Any)
        || address.IsIPv6LinkLocal
        || address.IsIPv6SiteLocal
        || address.IsIPv6UniqueLocal
        || address.IsIPv6Multicast;
}
