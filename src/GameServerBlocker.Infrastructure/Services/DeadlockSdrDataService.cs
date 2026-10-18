using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Retrieves and validates Valve Steam Datagram Relay (SDR) endpoints for Deadlock directly in memory.
/// </summary>
public sealed class DeadlockSdrDataService : IServerDataSource
{
    public const string SdrConfigUrl = "https://api.steampowered.com/ISteamApps/GetSDRConfig/v1?appid=1422450";
    private const int MaxResponseBytes = 5 * 1024 * 1024; // 5 MB ceiling

    private static readonly HashSet<string> MiddleEastPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "dxb" // Dubai
    };

    private static readonly HashSet<string> AsianPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "tyo", // Tokyo
        "seo", // Seoul
        "sgp", // Singapore
        "hkg", // Hong Kong
        "bom", // Mumbai
        "maa", // Chennai
        "can", // Guangzhou
        "pwg", // Hangzhou
        "pwx", // Shanghai
        "pww", // Beijing
        "tsn", // Tianjin
        "sha", // Shanghai
        "she", // Shenyang
        "wuh", // Wuhan
        "gum"  // Guam
    };

    private static readonly HashSet<string> EuropeanPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "ams", // Amsterdam
        "fra", // Frankfurt
        "lhr", // London
        "par", // Paris
        "mad", // Madrid
        "hel", // Helsinki
        "sto", // Stockholm
        "vie", // Vienna
        "waw", // Warsaw
        "fsn"  // Falkenstein
    };

    private static readonly HashSet<string> NorthAmericanPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "iad", // Sterling (Virginia)
        "ord", // Chicago
        "atl", // Atlanta
        "dfw", // Dallas
        "lax", // Los Angeles
        "sea", // Seattle
        "eat"  // Wenatchee
    };

    private static readonly HashSet<string> SouthAmericanPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "gru", // Sao Paulo (Brazil)
        "scl", // Santiago (Chile)
        "eze", // Buenos Aires (Argentina)
        "lim"  // Lima (Peru)
    };

    private static readonly HashSet<string> OceanianPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "syd"  // Sydney (Australia)
    };

    private readonly HttpClient _httpClient;
    private readonly ILogger<DeadlockSdrDataService>? _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private CloudFeed? _cachedFeed;

    public DeadlockSdrDataService(HttpClient? httpClient = null, ILogger<DeadlockSdrDataService>? logger = null)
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
    public string FeedName => "Steam Datagram Relay";

    /// <summary>
    /// Gets the most recently retrieved and validated feed metadata, if any.
    /// </summary>
    public CloudFeed? LatestFeed => _cachedFeed;

    /// <summary>
    /// Retrieves all validated SDR relay prefixes directly in memory.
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

            _logger?.LogInformation("Reading latest Deadlock server data...");
            try
            {
                using var response = await _httpClient.GetAsync(SdrConfigUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();

                if (response.Content.Headers.ContentLength > MaxResponseBytes)
                {
                    throw new InvalidOperationException($"SDR response length {response.Content.Headers.ContentLength} exceeds 5MB ceiling.");
                }

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                var parsed = await ParseSdrConfigStreamAsync(stream, cancellationToken);

                _cachedFeed = parsed;
                _logger?.LogInformation("Deadlock server data updated ({Count} server relays loaded).", parsed.Prefixes.Count);

                return parsed;
            }
            catch (Exception ex) when (_cachedFeed != null || GetFallbackPrefixes().Count > 0)
            {
                if (_cachedFeed != null)
                {
                    _logger?.LogWarning(ex, "Could not update server data. Using saved server data.");
                    return _cachedFeed;
                }

                _logger?.LogWarning(ex, "Could not reach server data endpoint. Using offline backup data.");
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
            BlockingProfile.MiddleEast => feed.Prefixes
                .Where(p => MiddleEastPops.Contains(p.Scope))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.Asia => feed.Prefixes
                .Where(p => AsianPops.Contains(p.Scope))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.Europe => feed.Prefixes
                .Where(p => EuropeanPops.Contains(p.Scope))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.NorthAmerica => feed.Prefixes
                .Where(p => NorthAmericanPops.Contains(p.Scope))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.SouthAmerica => feed.Prefixes
                .Where(p => SouthAmericanPops.Contains(p.Scope))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.Oceania => feed.Prefixes
                .Where(p => OceanianPops.Contains(p.Scope))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.OutsideEurope => feed.Prefixes
                .Where(p => !EuropeanPops.Contains(p.Scope))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.OutsideMiddleEast => feed.Prefixes
                .Where(p => !MiddleEastPops.Contains(p.Scope))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.OutsideAsia => feed.Prefixes
                .Where(p => !AsianPops.Contains(p.Scope))
                .DistinctBy(p => p.Network)
                .ToList(),

            BlockingProfile.AllRegions => feed.Prefixes
                .Where(p => MiddleEastPops.Contains(p.Scope) || AsianPops.Contains(p.Scope) || EuropeanPops.Contains(p.Scope) || NorthAmericanPops.Contains(p.Scope) || SouthAmericanPops.Contains(p.Scope) || OceanianPops.Contains(p.Scope))
                .DistinctBy(p => p.Network)
                .ToList(),

            _ => GetPrefixesForDynamicProfile(feed, profile)
        };
    }

    private static IReadOnlyList<CloudPrefix> GetPrefixesForDynamicProfile(CloudFeed feed, BlockingProfile profile)
    {
        var result = new List<CloudPrefix>();
        if (profile.HasFlag(BlockingProfile.MiddleEast))
            result.AddRange(feed.Prefixes.Where(p => MiddleEastPops.Contains(p.Scope)));
        if (profile.HasFlag(BlockingProfile.Asia))
            result.AddRange(feed.Prefixes.Where(p => AsianPops.Contains(p.Scope)));
        if (profile.HasFlag(BlockingProfile.Europe))
            result.AddRange(feed.Prefixes.Where(p => EuropeanPops.Contains(p.Scope)));
        if (profile.HasFlag(BlockingProfile.NorthAmerica))
            result.AddRange(feed.Prefixes.Where(p => NorthAmericanPops.Contains(p.Scope)));
        if (profile.HasFlag(BlockingProfile.SouthAmerica))
            result.AddRange(feed.Prefixes.Where(p => SouthAmericanPops.Contains(p.Scope)));
        if (profile.HasFlag(BlockingProfile.Oceania))
            result.AddRange(feed.Prefixes.Where(p => OceanianPops.Contains(p.Scope)));

        return result.DistinctBy(p => p.Network).ToList();
    }

    /// <summary>
    /// Parses SDR configuration JSON stream into a canonical CloudFeed model.
    /// </summary>
    public static async Task<CloudFeed> ParseSdrConfigStreamAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        var dto = await JsonSerializer.DeserializeAsync<SdrConfigDto>(stream, options, cancellationToken);
        if (dto == null)
        {
            throw new InvalidOperationException("Failed to deserialize SDR configuration JSON.");
        }

        var prefixes = new List<CloudPrefix>();

        if (dto.Pops != null)
        {
            foreach (var (popCode, pop) in dto.Pops)
            {
                if (pop.Relays == null) continue;

                var normalizedScope = popCode.ToLowerInvariant().Trim();

                foreach (var relay in pop.Relays)
                {
                    if (string.IsNullOrWhiteSpace(relay.Ipv4)) continue;

                    var ipString = relay.Ipv4.Trim();
                    var cidr = ipString.Contains('/') ? ipString : $"{ipString}/32";

                    if (IPNetwork.TryParse(cidr, out var network))
                    {
                        prefixes.Add(new CloudPrefix(
                            Network: network,
                            Scope: normalizedScope,
                            Service: "Steam Datagram Relay",
                            IsIpv6: false));
                    }
                }
            }
        }

        return new CloudFeed(
            SyncToken: dto.Revision.ToString(),
            CreationTime: DateTimeOffset.UtcNow.ToString("O"),
            RetrievedAtUtc: DateTimeOffset.UtcNow,
            Prefixes: prefixes);
    }

    private static CloudFeed CreateFallbackFeed()
    {
        var prefixes = GetFallbackPrefixes();
        return new CloudFeed(
            SyncToken: "fallback-valve-sdr",
            CreationTime: DateTimeOffset.UtcNow.ToString("O"),
            RetrievedAtUtc: DateTimeOffset.UtcNow,
            Prefixes: prefixes);
    }

    private static IReadOnlyList<CloudPrefix> GetFallbackPrefixes()
    {
        string[] sampleCidrs =
        [
            // Middle East (Dubai)
            "185.25.182.0/24:dxb", "155.133.242.0/24:dxb",
            // Asia (Tokyo, Seoul, Singapore, Hong Kong, Mumbai)
            "155.133.239.0/24:tyo", "155.133.233.0/24:seo", "155.133.243.0/24:sgp", "153.254.86.0/24:hkg", "155.133.232.0/24:bom",
            // Europe (Frankfurt, Amsterdam, London, Paris, Madrid)
            "155.133.226.0/24:fra", "155.133.248.0/24:ams", "162.254.196.0/24:lhr", "155.133.246.0/24:par", "155.133.247.0/24:mad",
            // North America (Virginia, Chicago, Los Angeles, Dallas, Seattle)
            "162.254.192.0/24:iad", "162.254.193.0/24:ord", "162.254.195.0/24:lax", "162.254.194.0/24:dfw", "205.196.6.0/24:sea",
            // South America (Sao Paulo, Santiago, Buenos Aires, Lima)
            "205.185.194.0/24:gru", "155.133.249.0/24:scl", "155.133.250.0/24:eze", "190.217.33.0/24:lim",
            // Oceania (Sydney)
            "103.10.125.0/24:syd", "205.185.195.0/24:syd"
        ];

        var list = new List<CloudPrefix>();
        foreach (var entry in sampleCidrs)
        {
            var parts = entry.Split(':');
            if (parts.Length == 2 && IPNetwork.TryParse(parts[0], out var net))
            {
                list.Add(new CloudPrefix(net, parts[1], "Steam Datagram Relay", false));
            }
        }
        return list;
    }

    private sealed class SdrConfigDto
    {
        [JsonPropertyName("revision")]
        public long Revision { get; set; }

        [JsonPropertyName("pops")]
        public Dictionary<string, SdrPopDto>? Pops { get; set; }
    }

    private sealed class SdrPopDto
    {
        [JsonPropertyName("desc")]
        public string? Desc { get; set; }

        [JsonPropertyName("relays")]
        public List<SdrRelayDto>? Relays { get; set; }
    }

    private sealed class SdrRelayDto
    {
        [JsonPropertyName("ipv4")]
        public string? Ipv4 { get; set; }
    }
}
