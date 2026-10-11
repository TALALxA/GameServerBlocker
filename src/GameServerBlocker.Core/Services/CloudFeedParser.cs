using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using GameServerBlocker.Core.Exceptions;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Core.Services;

/// <summary>
/// Strict in-memory parser and validator for Google Cloud cloud.json range data.
/// </summary>
public static class CloudFeedParser
{
    public const int MinimumPrefixCount = 100;

    private static readonly IPNetwork[] ReservedRanges =
    [
        IPNetwork.Parse("0.0.0.0/8"),
        IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("100.64.0.0/10"),
        IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("169.254.0.0/16"),
        IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("224.0.0.0/4"),
        IPNetwork.Parse("240.0.0.0/4"),
        IPNetwork.Parse("::/128"),
        IPNetwork.Parse("::1/128"),
        IPNetwork.Parse("fc00::/7"),
        IPNetwork.Parse("fe80::/10"),
        IPNetwork.Parse("ff00::/8")
    ];

    /// <summary>
    /// Parses raw JSON bytes directly in memory and validates all required invariants.
    /// </summary>
    public static CloudFeed ParseAndValidate(byte[] jsonBytes, DateTimeOffset? retrievedAtUtc = null)
    {
        var nowUtc = retrievedAtUtc ?? DateTimeOffset.UtcNow;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(jsonBytes);
        }
        catch (JsonException ex)
        {
            throw new CloudFeedValidationException($"Cloud feed payload is not valid JSON: {ex.Message}", ex);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new CloudFeedValidationException("Root element of cloud feed must be a JSON object.");

            // 1. syncToken validation
            var syncToken = RequireString(root, "syncToken");
            if (string.IsNullOrWhiteSpace(syncToken))
                throw new CloudFeedValidationException("syncToken cannot be empty or whitespace.");
            if (!long.TryParse(syncToken, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                throw new CloudFeedValidationException($"syncToken '{syncToken}' is not numeric.");

            // 2. creationTime validation
            var creationTime = RequireString(root, "creationTime");
            if (!DateTime.TryParse(creationTime, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var created))
            {
                throw new CloudFeedValidationException($"creationTime '{creationTime}' is not a valid timestamp.");
            }
            if (created > nowUtc.UtcDateTime.AddDays(1))
            {
                throw new CloudFeedValidationException($"creationTime '{creationTime}' is more than 24 hours in the future.");
            }

            // 3. prefixes array validation
            if (!root.TryGetProperty("prefixes", out var prefixes) || prefixes.ValueKind != JsonValueKind.Array)
                throw new CloudFeedValidationException("The 'prefixes' array property is missing or invalid in cloud feed.");

            var prefixList = new List<CloudPrefix>();
            int index = 0;
            foreach (var item in prefixes.EnumerateArray())
            {
                prefixList.Add(ParsePrefix(item, index++));
            }

            if (prefixList.Count < MinimumPrefixCount)
            {
                throw new CloudFeedValidationException(
                    $"Received only {prefixList.Count} prefixes; minimum sanity threshold is {MinimumPrefixCount}.");
            }

            return new CloudFeed(syncToken, creationTime, nowUtc, prefixList);
        }
    }

    private static CloudPrefix ParsePrefix(JsonElement item, int index)
    {
        if (item.ValueKind != JsonValueKind.Object)
            throw new CloudFeedValidationException($"Prefix at index {index} is not a JSON object.");

        bool hasV4 = item.TryGetProperty("ipv4Prefix", out var v4);
        bool hasV6 = item.TryGetProperty("ipv6Prefix", out var v6);

        if (hasV4 == hasV6)
        {
            throw new CloudFeedValidationException(
                $"Prefix at index {index} must contain exactly one of 'ipv4Prefix' or 'ipv6Prefix'.");
        }

        var raw = hasV4 ? v4 : v6;
        if (raw.ValueKind != JsonValueKind.String)
            throw new CloudFeedValidationException($"Prefix at index {index} network value is not a string.");

        string text = raw.GetString()!;
        if (!IPNetwork.TryParse(text, out var network))
            throw new CloudFeedValidationException($"Prefix at index {index} '{text}' is not a valid CIDR network.");

        var family = network.BaseAddress.AddressFamily;
        if ((hasV4 && family != AddressFamily.InterNetwork) || (hasV6 && family != AddressFamily.InterNetworkV6))
        {
            throw new CloudFeedValidationException(
                $"Prefix at index {index} '{text}' does not match its declared address family.");
        }

        int floor = hasV4 ? 8 : 16;
        if (network.PrefixLength < floor)
        {
            throw new CloudFeedValidationException(
                $"Prefix at index {index} '{text}' is broader than /{floor}.");
        }

        foreach (var reserved in ReservedRanges)
        {
            if (Overlaps(network, reserved))
            {
                throw new CloudFeedValidationException(
                    $"Prefix at index {index} '{text}' overlaps reserved private/special range {reserved}.");
            }
        }

        string scope = item.TryGetProperty("scope", out var s) && s.ValueKind == JsonValueKind.String
            ? s.GetString()!.Trim().ToLowerInvariant()
            : string.Empty;

        string service = item.TryGetProperty("service", out var sv) && sv.ValueKind == JsonValueKind.String
            ? sv.GetString()!.Trim()
            : string.Empty;

        return new CloudPrefix(network, scope, service, hasV6);
    }

    private static string RequireString(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            throw new CloudFeedValidationException($"Required string property '{name}' is missing.");
        return value.GetString()!;
    }

    private static bool Overlaps(IPNetwork a, IPNetwork b) =>
        a.BaseAddress.AddressFamily == b.BaseAddress.AddressFamily &&
        (a.Contains(b.BaseAddress) || b.Contains(a.BaseAddress));
}
