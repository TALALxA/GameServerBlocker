using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Retrieves and validates Amazon Web Services (AWS) EC2 IP prefixes used by Dead by Daylight dedicated servers (AWS GameLift).
/// Directly processes ranges in memory via HTTPS without writing raw JSON files to disk.
/// </summary>
public sealed class DeadByDaylightAwsDataService : IServerDataSource
{
    public const string AwsIpRangesUrl = "https://ip-ranges.amazonaws.com/ip-ranges.json";
    private const int MaxResponseBytes = 10 * 1024 * 1024; // 10 MB ceiling

    private static readonly HashSet<string> OceanianAwsRegions = new(StringComparer.OrdinalIgnoreCase)
    {
        "ap-southeast-2", // Sydney
        "ap-southeast-4"  // Melbourne
    };

    private readonly HttpClient _httpClient;
    private readonly ILogger<DeadByDaylightAwsDataService>? _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private CloudFeed? _cachedFeed;

    public DeadByDaylightAwsDataService(
        HttpClient? httpClient = null,
        ILogger<DeadByDaylightAwsDataService>? logger = null)
    {
        _httpClient = httpClient ?? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(25)
        };
        _logger = logger;
    }

    /// <summary>
    /// Human-readable data source name.
    /// </summary>
    public string FeedName => "Amazon Web Services";

    /// <summary>
    /// Gets the most recently retrieved and validated feed metadata, if any.
    /// </summary>
    public CloudFeed? LatestFeed => _cachedFeed;

    /// <summary>
    /// Retrieves all validated AWS EC2 prefixes directly in memory.
    /// </summary>
    public async Task<CloudFeed> GetFeedAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        if (!forceRefresh && _cachedFeed != null)
        {
            return _cachedFeed;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh && _cachedFeed != null)
            {
                return _cachedFeed;
            }

            _logger?.LogInformation("Fetching live AWS EC2 IP range configuration from AWS endpoint...");

            try
            {
                using var response = await _httpClient.GetAsync(AwsIpRangesUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();

                if (response.Content.Headers.ContentLength > MaxResponseBytes)
                {
                    throw new InvalidOperationException($"AWS response length {response.Content.Headers.ContentLength} exceeds 10MB ceiling.");
                }

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                var parsed = await ParseAwsIpRangesStreamAsync(stream, cancellationToken);

                _cachedFeed = parsed;
                _logger?.LogInformation("Successfully parsed AWS EC2 feed: {Count} prefixes, syncToken {Token}",
                    parsed.Prefixes.Count, parsed.SyncToken);

                return parsed;
            }
            catch (Exception ex) when (_cachedFeed != null || GetFallbackPrefixes().Count > 0)
            {
                if (_cachedFeed != null)
                {
                    _logger?.LogWarning(ex, "Failed to refresh AWS feed. Returning existing cached feed.");
                    return _cachedFeed;
                }

                _logger?.LogWarning(ex, "Failed to fetch live AWS feed. Using embedded fallback ranges.");
                var fallbackFeed = CreateFallbackFeed();
                _cachedFeed = fallbackFeed;
                return fallbackFeed;
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Resolves target IP prefixes to block for a specific profile.
    /// </summary>
    public async Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(
        BlockingProfile profile,
        CancellationToken cancellationToken = default)
    {
        if (profile == BlockingProfile.AllowAll)
        {
            return Array.Empty<CloudPrefix>();
        }

        var feed = await GetFeedAsync(forceRefresh: false, cancellationToken);

        return profile switch
        {
            BlockingProfile.Asia => feed.Prefixes
                .Where(p => p.Scope.Equals("asia", StringComparison.OrdinalIgnoreCase))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.Europe => feed.Prefixes
                .Where(p => p.Scope.Equals("eu", StringComparison.OrdinalIgnoreCase))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.NorthAmerica => feed.Prefixes
                .Where(p => p.Scope.Equals("na", StringComparison.OrdinalIgnoreCase))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.SouthAmerica => feed.Prefixes
                .Where(p => p.Scope.Equals("sa", StringComparison.OrdinalIgnoreCase))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.Oceania => feed.Prefixes
                .Where(p => p.Scope.Equals("oce", StringComparison.OrdinalIgnoreCase))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.MiddleEast => feed.Prefixes
                .Where(p => p.Scope.Equals("me", StringComparison.OrdinalIgnoreCase))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.OutsideEurope => feed.Prefixes
                .Where(p => !p.Scope.Equals("eu", StringComparison.OrdinalIgnoreCase))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.OutsideAsia => feed.Prefixes
                .Where(p => !p.Scope.Equals("asia", StringComparison.OrdinalIgnoreCase))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.OutsideMiddleEast => feed.Prefixes
                .Where(p => !p.Scope.Equals("me", StringComparison.OrdinalIgnoreCase))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.AllRegions => feed.Prefixes
                .Where(p => p.Scope is "asia" or "eu" or "na" or "sa" or "oce" or "me")
                .DistinctBy(p => p.Network)
                .ToList(),

            _ => GetPrefixesForDynamicProfile(feed, profile)
        };
    }

    private static IReadOnlyList<CloudPrefix> GetPrefixesForDynamicProfile(CloudFeed feed, BlockingProfile profile)
    {
        var result = new List<CloudPrefix>();

        if (profile.HasFlag(BlockingProfile.Asia))
            result.AddRange(feed.Prefixes.Where(p => p.Scope.Equals("asia", StringComparison.OrdinalIgnoreCase)));

        if (profile.HasFlag(BlockingProfile.Europe))
            result.AddRange(feed.Prefixes.Where(p => p.Scope.Equals("eu", StringComparison.OrdinalIgnoreCase)));

        if (profile.HasFlag(BlockingProfile.NorthAmerica))
            result.AddRange(feed.Prefixes.Where(p => p.Scope.Equals("na", StringComparison.OrdinalIgnoreCase)));

        if (profile.HasFlag(BlockingProfile.SouthAmerica))
            result.AddRange(feed.Prefixes.Where(p => p.Scope.Equals("sa", StringComparison.OrdinalIgnoreCase)));

        if (profile.HasFlag(BlockingProfile.Oceania))
            result.AddRange(feed.Prefixes.Where(p => p.Scope.Equals("oce", StringComparison.OrdinalIgnoreCase)));

        if (profile.HasFlag(BlockingProfile.MiddleEast))
            result.AddRange(feed.Prefixes.Where(p => p.Scope.Equals("me", StringComparison.OrdinalIgnoreCase)));

        return result.DistinctBy(p => p.Network).ToList();
    }

    /// <summary>
    /// Parses AWS IP ranges JSON stream into a canonical CloudFeed model filtered for EC2 service.
    /// </summary>
    public static async Task<CloudFeed> ParseAwsIpRangesStreamAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        var dto = await JsonSerializer.DeserializeAsync<AwsIpRangesDto>(stream, options, cancellationToken);
        if (dto == null)
        {
            throw new InvalidOperationException("Failed to deserialize AWS IP ranges JSON.");
        }

        var prefixes = new List<CloudPrefix>();

        if (dto.Prefixes != null)
        {
            foreach (var item in dto.Prefixes)
            {
                if (string.IsNullOrWhiteSpace(item.Service) ||
                    !item.Service.Equals("EC2", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(item.IpPrefix))
                {
                    continue;
                }

                var cidr = item.IpPrefix.Trim();
                if (!IPNetwork.TryParse(cidr, out var network))
                {
                    continue;
                }

                var region = item.Region?.Trim() ?? string.Empty;
                var scope = ClassifyRegionScope(region);

                prefixes.Add(new CloudPrefix(
                    Network: network,
                    Scope: scope,
                    Service: "AWS EC2",
                    IsIpv6: false));
            }
        }

        return new CloudFeed(
            SyncToken: dto.SyncToken ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(),
            CreationTime: dto.CreateDate ?? DateTimeOffset.UtcNow.ToString("O"),
            RetrievedAtUtc: DateTimeOffset.UtcNow,
            Prefixes: prefixes);
    }

    /// <summary>
    /// Maps AWS region identifier to canonical scope: eu, na, sa, oce, asia, me, or other.
    /// </summary>
    public static string ClassifyRegionScope(string region)
    {
        if (string.IsNullOrWhiteSpace(region))
            return "other";

        var r = region.Trim().ToLowerInvariant();

        if (OceanianAwsRegions.Contains(r))
            return "oce";

        if (r.StartsWith("eu-", StringComparison.Ordinal) || r.StartsWith("eusc-", StringComparison.Ordinal))
            return "eu";

        if (r.StartsWith("us-", StringComparison.Ordinal) ||
            r.StartsWith("ca-", StringComparison.Ordinal) ||
            r.StartsWith("mx-", StringComparison.Ordinal))
            return "na";

        if (r.StartsWith("sa-", StringComparison.Ordinal))
            return "sa";

        if (r.StartsWith("ap-", StringComparison.Ordinal) || r.StartsWith("cn-", StringComparison.Ordinal))
            return "asia";

        if (r.StartsWith("me-", StringComparison.Ordinal) || r.StartsWith("il-", StringComparison.Ordinal))
            return "me";

        if (r.StartsWith("af-", StringComparison.Ordinal))
            return "af";

        return "other";
    }

    private static CloudFeed CreateFallbackFeed()
    {
        var prefixes = GetFallbackPrefixes();
        return new CloudFeed(
            SyncToken: "fallback-aws-ec2",
            CreationTime: DateTimeOffset.UtcNow.ToString("O"),
            RetrievedAtUtc: DateTimeOffset.UtcNow,
            Prefixes: prefixes);
    }

    private static IReadOnlyList<CloudPrefix> GetFallbackPrefixes()
    {
        // Representative AWS EC2 ranges across regions for offline fallback
        string[] sampleCidrs =
        [
            // Europe (Frankfurt, Ireland, London, Paris)
            "3.120.0.0/14:eu", "52.28.0.0/15:eu", "34.240.0.0/13:eu", "18.130.0.0/16:eu", "35.180.0.0/16:eu",
            // Asia (Tokyo, Seoul, Singapore, Mumbai)
            "3.112.0.0/14:asia", "13.112.0.0/14:asia", "3.34.0.0/15:asia", "13.228.0.0/15:asia", "13.126.0.0/15:asia",
            // North America (Virginia, Ohio, Oregon, California)
            "3.80.0.0/12:na", "18.204.0.0/14:na", "3.12.0.0/14:na", "34.208.0.0/12:na", "54.183.0.0/16:na",
            // South America (Sao Paulo)
            "18.228.0.0/15:sa", "54.232.0.0/16:sa", "177.71.128.0/17:sa",
            // Oceania (Sydney, Melbourne)
            "13.236.0.0/14:oce", "54.66.0.0/16:oce", "13.54.0.0/15:oce"
        ];

        var list = new List<CloudPrefix>();
        foreach (var entry in sampleCidrs)
        {
            var parts = entry.Split(':');
            if (parts.Length == 2 && IPNetwork.TryParse(parts[0], out var net))
            {
                list.Add(new CloudPrefix(net, parts[1], "AWS EC2", false));
            }
        }
        return list;
    }

    private sealed class AwsIpRangesDto
    {
        [JsonPropertyName("syncToken")]
        public string? SyncToken { get; set; }

        [JsonPropertyName("createDate")]
        public string? CreateDate { get; set; }

        [JsonPropertyName("prefixes")]
        public List<AwsPrefixDto>? Prefixes { get; set; }
    }

    private sealed class AwsPrefixDto
    {
        [JsonPropertyName("ip_prefix")]
        public string? IpPrefix { get; set; }

        [JsonPropertyName("region")]
        public string? Region { get; set; }

        [JsonPropertyName("service")]
        public string? Service { get; set; }

        [JsonPropertyName("network_border_group")]
        public string? NetworkBorderGroup { get; set; }
    }
}
