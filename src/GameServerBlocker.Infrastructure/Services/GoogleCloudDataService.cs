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
public sealed class GoogleCloudDataService : ICloudDataService, IDisposable
{
    public const string CloudFeedUrl = "https://www.gstatic.com/ipranges/cloud.json";
    private const int MaxResponseBytes = 5 * 1024 * 1024; // 5 MB safety ceiling

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly ILogger<GoogleCloudDataService>? _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private CloudFeed? _cachedFeed;
    private bool _disposed;

    public GoogleCloudDataService(HttpClient? httpClient = null, ILogger<GoogleCloudDataService>? logger = null)
    {
        _ownsHttpClient = httpClient == null;
        _httpClient = httpClient ?? HttpFeedReader.CreateDefaultHttpClient();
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
        if (!forceRefresh && _cachedFeed != null)
        {
            _logger?.LogDebug("Using cached Overwatch 2 server data ({Count} server ranges).", _cachedFeed.Prefixes.Count);
            return _cachedFeed.Prefixes;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh && _cachedFeed != null)
            {
                _logger?.LogDebug("Using cached Overwatch 2 server data ({Count} server ranges).", _cachedFeed.Prefixes.Count);
                return _cachedFeed.Prefixes;
            }

            _logger?.LogInformation("Reading latest Overwatch 2 server data...");

            var jsonBytes = await HttpFeedReader.FetchBoundedBytesAsync(
                _httpClient,
                CloudFeedUrl,
                MaxResponseBytes,
                cancellationToken);

            var parsedFeed = CloudFeedParser.ParseAndValidate(jsonBytes, DateTimeOffset.UtcNow);

            _cachedFeed = parsedFeed;
            _logger?.LogInformation("Overwatch 2 server data updated ({Count} server ranges loaded).", parsedFeed.Prefixes.Count);

            return parsedFeed.Prefixes;
        }
        catch (Exception ex) when (ex is not CloudFeedValidationException && ex is not OperationCanceledException)
        {
            _logger?.LogError(ex, "Failed to read Overwatch 2 server data.");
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
    public Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(
        BlockingProfile profile,
        CancellationToken cancellationToken = default) =>
        GetPrefixesForProfileAsync(profile, forceRefresh: false, cancellationToken);

    /// <summary>
    /// Resolves and filters prefixes matching the requested blocking profile, optionally bypassing cache.
    /// </summary>
    public async Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(
        BlockingProfile profile,
        bool forceRefresh,
        CancellationToken cancellationToken = default)
    {
        var allPrefixes = await GetPrefixesAsync(forceRefresh, cancellationToken);
        var filtered = ScopeClassifier.FilterPrefixes(allPrefixes, profile);

        _logger?.LogInformation("Selected {MatchCount} servers to block for {Profile}.", filtered.Count, profile);

        return filtered;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
        _lock.Dispose();
    }
}
