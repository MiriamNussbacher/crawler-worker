using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace Crawler.Worker.Services.Fetching;

/// <summary>
/// Used as <see cref="SocketsHttpHandler.ConnectCallback"/>: runs for every TCP connection HttpClient opens,
/// including after redirects. It resolves the host, refuses internal addresses, and connects to the exact
/// addresses it checked, so a DNS answer that changes between check and connect (DNS rebinding) cannot slip through.
/// </summary>
public class SafeSocketConnector(IInternalAddressFilter addressFilter)
{
    public async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
        if (addresses.Length == 0 || addresses.Any(addressFilter.IsInternal))
        {
            throw new BlockedAddressException(host);
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
