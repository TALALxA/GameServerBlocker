using System.Net;
using System.Net.Http.Headers;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Shared helper for bounded in-memory HTTPS retrieval of server IP range feeds.
/// </summary>
internal static class HttpFeedReader
{
    public static HttpClient CreateDefaultHttpClient() =>
        new(new SocketsHttpHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(25)
        };

    /// <summary>
    /// Downloads an HTTPS feed into memory while enforcing cache-busting headers and a strict byte ceiling,
    /// protecting against both oversized Content-Length headers and unbounded chunked responses.
    /// </summary>
    public static async Task<byte[]> FetchBoundedBytesAsync(
        HttpClient httpClient,
        string url,
        int maxResponseBytes,
        CancellationToken cancellationToken,
        Action<HttpRequestMessage>? configureRequest = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        configureRequest?.Invoke(request);

        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new HttpRequestException(
                $"Server data endpoint returned unexpected HTTP status {(int)response.StatusCode} ({response.ReasonPhrase}).",
                inner: null,
                statusCode: response.StatusCode);
        }

        if (response.Content.Headers.ContentLength > maxResponseBytes)
        {
            throw new InvalidOperationException(
                $"Server data response length {response.Content.Headers.ContentLength} exceeds {maxResponseBytes / (1024 * 1024)} MB ceiling.");
        }

        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var memoryBuffer = new MemoryStream();
        var buffer = new byte[81920];
        int bytesRead;

        while ((bytesRead = await responseStream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            memoryBuffer.Write(buffer, 0, bytesRead);
            if (memoryBuffer.Length > maxResponseBytes)
            {
                throw new InvalidOperationException(
                    $"Server data response exceeded maximum safety threshold of {maxResponseBytes / (1024 * 1024)} MB.");
            }
        }

        return memoryBuffer.ToArray();
    }
}
