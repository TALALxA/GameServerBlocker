using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Shared Valve Steam Datagram Relay (SDR) data service used by Valve titles (Deadlock, Counter-Strike 2).
/// </summary>
public abstract class ValveSdrDataServiceBase : IServerDataSource, IDisposable
{
    private const int MaxResponseBytes = 5 * 1024 * 1024; // 5 MB ceiling

    private static readonly HashSet<string> MiddleEastPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "dxb",  // Dubai (UAE)
        "dfjr"  // Fujairah (UAE)
    };

    private static readonly HashSet<string> AsianPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "tyo",  // Tokyo (Japan)
        "seo",  // Seoul (South Korea)
        "sgp",  // Singapore
        "hkg",  // Hong Kong
        "bom",  // Mumbai (India)
        "bom2", // Mumbai (India)
        "maa",  // Chennai (India)
        "maa2", // Chennai (India)
        "can",  // Guangzhou (China)
        "pwg",  // Hangzhou (China)
        "pwx",  // Shanghai (China)
        "pww",  // Beijing (China)
        "tsn",  // Tianjin (China)
        "sha",  // Shanghai (China)
        "she",  // Shenyang (China)
        "wuh",  // Wuhan (China)
        "ctum", // Chengdu - Mobile (China)
        "ctut", // Chengdu - Telecom (China)
        "ctuu", // Chengdu - Unicom (China)
        "pekm", // Beijing - Mobile (China)
        "pekt", // Beijing - Telecom (China)
        "peku", // Beijing - Unicom (China)
        "pvgm", // Shanghai - Mobile (China)
        "pvgt", // Shanghai - Telecom (China)
        "pvgu", // Shanghai - Unicom (China)
        "tgdm", // Guangzhou - Mobile (China)
        "tgdt", // Guangzhou - Telecom (China)
        "tgdu", // Guangzhou - Unicom (China)
        "gum"   // Guam
    };

    private static readonly HashSet<string> EuropeanPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "ams",  // Amsterdam (Netherlands)
        "fra",  // Frankfurt (Germany)
        "dfra", // Frankfurt (Germany)
        "lhr",  // London (England)
        "dlhr", // London (England)
        "par",  // Paris (France)
        "mad",  // Madrid (Spain)
        "hel",  // Helsinki (Finland)
        "dhel", // Helsinki (Finland)
        "sto",  // Stockholm - Kista (Sweden)
        "sto2", // Stockholm - Bromma (Sweden)
        "vie",  // Vienna (Austria)
        "dvie", // Vienna (Austria)
        "waw",  // Warsaw (Poland)
        "fsn"   // Falkenstein (Germany)
    };

    private static readonly HashSet<string> NorthAmericanPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "iad",  // Sterling (Virginia)
        "ord",  // Chicago (Illinois)
        "atl",  // Atlanta (Georgia)
        "dfw",  // Dallas (Texas)
        "lax",  // Los Angeles (California)
        "sea",  // Seattle (Washington)
        "eat"   // Wenatchee (Washington)
    };

    private static readonly HashSet<string> SouthAmericanPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "gru",  // Sao Paulo (Brazil)
        "scl",  // Santiago (Chile)
        "eze",  // Buenos Aires (Argentina)
        "lim"   // Lima (Peru)
    };

    private static readonly HashSet<string> OceanianPops = new(StringComparer.OrdinalIgnoreCase)
    {
        "syd"   // Sydney (Australia)
    };

    private readonly string _endpointUrl;
    private readonly string _gameDisplayName;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly ILogger? _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private CloudFeed? _cachedFeed;
    private bool _disposed;

    protected ValveSdrDataServiceBase(
        string endpointUrl,
        string gameDisplayName,
        HttpClient? httpClient = null,
        ILogger? logger = null)
    {
        _endpointUrl = endpointUrl;
        _gameDisplayName = gameDisplayName;
        _ownsHttpClient = httpClient == null;
        _httpClient = httpClient ?? HttpFeedReader.CreateDefaultHttpClient();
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

            _logger?.LogInformation("Reading latest {Game} server data...", _gameDisplayName);
            try
            {
                var jsonBytes = await HttpFeedReader.FetchBoundedBytesAsync(
                    _httpClient,
                    _endpointUrl,
                    MaxResponseBytes,
                    cancellationToken);

                await using var stream = new MemoryStream(jsonBytes, writable: false);
                var parsed = await ParseSdrConfigStreamAsync(stream, cancellationToken);

                _cachedFeed = parsed;
                _logger?.LogInformation("{Game} server data updated ({Count} server relays loaded).", _gameDisplayName, parsed.Prefixes.Count);

                return parsed;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && (_cachedFeed != null || GetFallbackPrefixes().Count > 0))
            {
                if (_cachedFeed != null)
                {
                    _logger?.LogWarning(ex, "Could not update {Game} server data. Using saved server data.", _gameDisplayName);
                    return _cachedFeed;
                }

                _logger?.LogWarning(ex, "Could not reach {Game} server data endpoint. Using offline backup data.", _gameDisplayName);
                return CreateFallbackFeed();
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Resolves target IP prefixes to block for a specific profile using cached data when available.
    /// </summary>
    public Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(
        BlockingProfile profile,
        CancellationToken cancellationToken = default) =>
        GetPrefixesForProfileAsync(profile, forceRefresh: false, cancellationToken);

    /// <summary>
    /// Resolves target IP prefixes to block for a specific profile, optionally bypassing cache.
    /// </summary>
    public async Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(
        BlockingProfile profile,
        bool forceRefresh,
        CancellationToken cancellationToken = default)
    {
        if (profile == BlockingProfile.AllowAll)
        {
            return Array.Empty<CloudPrefix>();
        }

        var feed = await GetFeedAsync(forceRefresh, cancellationToken);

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
            // Middle East (Dubai, Fujairah)
            "185.25.182.0/24:dxb", "155.133.242.0/24:dxb", "185.25.183.0/24:dxb",
            // Asia (Tokyo, Seoul, Singapore, Hong Kong, Mumbai)
            "155.133.239.0/24:tyo", "155.133.233.0/24:seo", "155.133.243.0/24:sgp", "153.254.86.0/24:hkg", "155.133.232.0/24:bom",
            // Europe (Frankfurt, Amsterdam, London, Paris, Madrid, Stockholm, Vienna, Warsaw)
            "155.133.226.0/24:fra", "155.133.248.0/24:ams", "162.254.196.0/24:lhr", "155.133.246.0/24:par", "155.133.247.0/24:mad",
            "162.254.198.0/24:sto", "155.133.252.0/24:sto2", "146.66.155.0/24:vie", "155.133.230.0/24:waw",
            // North America (Virginia, Chicago, Los Angeles, Dallas, Seattle, Atlanta)
            "162.254.192.0/24:iad", "162.254.193.0/24:ord", "162.254.195.0/24:lax", "162.254.194.0/24:dfw", "205.196.6.0/24:sea", "162.254.199.0/24:atl",
            // South America (Sao Paulo, Santiago, Buenos Aires, Lima)
            "205.185.194.0/24:gru", "155.133.227.0/24:gru", "155.133.249.0/24:scl", "155.133.250.0/24:eze", "190.217.33.0/24:lim",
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
        [JsonPropertyName("relays")]
        public List<SdrRelayDto>? Relays { get; set; }
    }

    private sealed class SdrRelayDto
    {
        [JsonPropertyName("ipv4")]
        public string? Ipv4 { get; set; }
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
