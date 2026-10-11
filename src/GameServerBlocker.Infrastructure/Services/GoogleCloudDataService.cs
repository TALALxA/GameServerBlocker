using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Exceptions;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Core.Services;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Retrieves and validates Google Cloud IP range data directly in memory via HTTPS.
/// Never persists raw JSON to disk.
/// </summary>
public sealed class GoogleCloudDataService : ICloudDataService
{
    public const string CloudFeedUrl = "https://www.gstatic.com/ipranges/cloud.json";
    private const int MaxResponseBytes = 5 * 1024 * 1024; // 5 MB safety ceiling

    private readonly HttpClient _httpClient;
    private readonly ILogger<GoogleCloudDataService>? _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private CloudFeed? _cachedFeed;

    public GoogleCloudDataService(HttpClient? httpClient = null, ILogger<GoogleCloudDataService>? logger = null)
    {
        _httpClient = httpClient ?? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(25)
        };
        _logger = logger;
    }

    /// <summary>
    /// Human-readable feed name.
    /// </summary>
    public string FeedName => "Google Cloud Platform";

    /// <summary>
    /// Gets the most recently retrieved and validated Google Cloud feed metadata.
    /// </summary>
    public CloudFeed? LatestFeed => _cachedFeed;

    /// <summary>
    /// Retrieves all validated prefixes from the Google Cloud feed. Caches in memory during application runtime.
    /// </summary>
    public async Task<IReadOnlyList<CloudPrefix>> GetPrefixesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh && _cachedFeed != null)
            {
                _logger?.LogDebug("Returning cached Google Cloud prefixes ({Count} prefixes, token {Token}).",
                    _cachedFeed.Prefixes.Count, _cachedFeed.SyncToken);
                return _cachedFeed.Prefixes;
            }

            _logger?.LogInformation("Fetching fresh Google Cloud server data from {Url} directly into memory...", CloudFeedUrl);

            using var request = new HttpRequestMessage(HttpMethod.Get, CloudFeedUrl);
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };

            using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new CloudFeedValidationException(
                    $"Google Cloud server data endpoint returned unexpected HTTP status {(int)response.StatusCode} ({response.ReasonPhrase}).");
            }

            await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var memoryBuffer = new MemoryStream();
            var buffer = new byte[81920];
            int bytesRead;

            while ((bytesRead = await responseStream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                memoryBuffer.Write(buffer, 0, bytesRead);
                if (memoryBuffer.Length > MaxResponseBytes)
                {
                    throw new CloudFeedValidationException(
                        $"Google Cloud response exceeded maximum safety threshold of {MaxResponseBytes / (1024 * 1024)} MB.");
                }
            }

            var jsonBytes = memoryBuffer.ToArray();
            var parsedFeed = CloudFeedParser.ParseAndValidate(jsonBytes, DateTimeOffset.UtcNow);

            _cachedFeed = parsedFeed;
            _logger?.LogInformation(
                "Successfully validated Google Cloud feed. SyncToken: {Token}, Created: {Created}, Prefixes: {Count}",
                parsedFeed.SyncToken, parsedFeed.CreationTime, parsedFeed.Prefixes.Count);

            return parsedFeed.Prefixes;
        }
        catch (Exception ex) when (ex is not CloudFeedValidationException && ex is not OperationCanceledException)
        {
            _logger?.LogError(ex, "Failed to download Google Cloud server range data from {Url}.", CloudFeedUrl);
            throw new CloudFeedValidationException($"Network failure retrieving Google Cloud server data: {ex.Message}", ex);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Resolves and filters prefixes matching the requested blocking profile.
    /// </summary>
    public async Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(
        BlockingProfile profile,
        CancellationToken cancellationToken = default)
    {
        var allPrefixes = await GetPrefixesAsync(forceRefresh: false, cancellationToken);
        var filtered = ScopeClassifier.FilterPrefixes(allPrefixes, profile);

        _logger?.LogInformation(
            "Profile {Profile} matched {MatchCount} prefixes (from {TotalCount} total Google Cloud prefixes).",
            profile, filtered.Count, allPrefixes.Count);

        return filtered;
    }
}
