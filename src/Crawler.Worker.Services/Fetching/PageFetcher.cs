using Polly.Timeout;

namespace Crawler.Worker.Services.Fetching;

/// <summary>
/// Fetches one page. Retries and timeouts come from the HttpClient's resilience handler;
/// this class only turns the final response (or error) into a <see cref="PageFetchResult"/>.
/// </summary>
public class PageFetcher(HttpClient httpClient) : IPageFetcher
{
    private const string HtmlMediaType = "text/html";

    public async Task<PageFetchResult> FetchAsync(Uri url, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return PageFetchResult.Failed($"HTTP {(int)response.StatusCode}");
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (!string.Equals(mediaType, HtmlMediaType, StringComparison.OrdinalIgnoreCase))
            {
                return PageFetchResult.Failed($"Not HTML ({mediaType ?? "no content type"})");
            }

            var html = await response.Content.ReadAsStringAsync(cancellationToken);
            return PageFetchResult.HtmlPage(html, response.RequestMessage?.RequestUri ?? url);
        }
        catch (HttpRequestException exception) when (exception.InnerException is BlockedAddressException blocked)
        {
            return PageFetchResult.Failed(blocked.Message);
        }
        catch (HttpRequestException exception)
        {
            return PageFetchResult.Failed($"Request failed: {exception.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PageFetchResult.Failed("Request timed out");
        }
        catch (TimeoutRejectedException)
        {
            return PageFetchResult.Failed("Request timed out after retries");
        }
    }
}
