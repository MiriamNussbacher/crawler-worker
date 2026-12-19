using System.Net;
using System.Text;

namespace Crawler.Worker.Tests.Fakes;

/// <summary>Serves canned responses by absolute URL, records every request, and returns 404 for anything else.</summary>
public class FixtureHttpMessageHandler : HttpMessageHandler
{
    private readonly Dictionary<string, (string Content, string MediaType)> _responses = new(StringComparer.Ordinal);

    public List<string> RequestedUrls { get; } = [];

    public FixtureHttpMessageHandler Serve(string url, string content, string mediaType = "text/html")
    {
        _responses[url] = (content, mediaType);
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.AbsoluteUri;
        RequestedUrls.Add(url);

        var response = _responses.TryGetValue(url, out var fixture)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(fixture.Content, Encoding.UTF8, fixture.MediaType) }
            : new HttpResponseMessage(HttpStatusCode.NotFound);
        response.RequestMessage = request;

        return Task.FromResult(response);
    }
}
