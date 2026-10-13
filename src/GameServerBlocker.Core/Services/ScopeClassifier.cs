using System.Net.Sockets;
using System.Text.RegularExpressions;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Core.Services;

/// <summary>
/// Categorizes Google Cloud scopes and filters regional IP ranges for Overwatch profiles.
/// </summary>
public static partial class ScopeClassifier
{
    [GeneratedRegex(@"^[a-z]+-[a-z]+[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex RegionalPatternRegex();

    /// <summary>
    /// Checks whether a given scope string represents a recognized geographic region (e.g., europe-west1, me-central2, asia-east1).
    /// Returns false for "global", empty strings, or unclassified scopes.
    /// </summary>
    public static bool IsRegional(string? scope)
    {
        if (string.IsNullOrWhiteSpace(scope))
            return false;

        return RegionalPatternRegex().IsMatch(scope.Trim().ToLowerInvariant());
    }

    /// <summary>
    /// Determines whether a specific scope is targeted by the given blocking profile.
    /// </summary>
    public static bool MatchesProfile(BlockingProfile profile, string? scope)
    {
        if (!IsRegional(scope))
            return false;

        var normalizedScope = scope!.Trim().ToLowerInvariant();

        return profile switch
        {
            BlockingProfile.MiddleEast => normalizedScope.StartsWith("me-", StringComparison.Ordinal),
            BlockingProfile.Asia => normalizedScope.StartsWith("asia-", StringComparison.Ordinal)
                                    && !normalizedScope.StartsWith("australia-", StringComparison.Ordinal),
            BlockingProfile.Europe => normalizedScope.StartsWith("europe-", StringComparison.Ordinal),
            BlockingProfile.NorthAmerica => normalizedScope.StartsWith("us-", StringComparison.Ordinal)
                                            || normalizedScope.StartsWith("northamerica-", StringComparison.Ordinal),
            BlockingProfile.SouthAmerica => normalizedScope.StartsWith("southamerica-", StringComparison.Ordinal),
            BlockingProfile.Oceania => normalizedScope.StartsWith("australia-", StringComparison.Ordinal),
            BlockingProfile.OutsideEurope => !normalizedScope.StartsWith("europe-", StringComparison.Ordinal),
            BlockingProfile.OutsideMiddleEast => !normalizedScope.StartsWith("me-", StringComparison.Ordinal),
            BlockingProfile.OutsideAsia => !(normalizedScope.StartsWith("asia-", StringComparison.Ordinal)
                                            && !normalizedScope.StartsWith("australia-", StringComparison.Ordinal)),
            BlockingProfile.AllRegions => true,
            _ => MatchesDynamicProfile(profile, normalizedScope)
        };
    }

    private static bool MatchesDynamicProfile(BlockingProfile profile, string normalizedScope)
    {
        if (profile.HasFlag(BlockingProfile.MiddleEast) && normalizedScope.StartsWith("me-", StringComparison.Ordinal))
            return true;

        if (profile.HasFlag(BlockingProfile.Asia) && normalizedScope.StartsWith("asia-", StringComparison.Ordinal)
            && !normalizedScope.StartsWith("australia-", StringComparison.Ordinal))
            return true;

        if (profile.HasFlag(BlockingProfile.Europe) && normalizedScope.StartsWith("europe-", StringComparison.Ordinal))
            return true;

        if (profile.HasFlag(BlockingProfile.NorthAmerica) && (normalizedScope.StartsWith("us-", StringComparison.Ordinal)
            || normalizedScope.StartsWith("northamerica-", StringComparison.Ordinal)))
            return true;

        if (profile.HasFlag(BlockingProfile.SouthAmerica) && normalizedScope.StartsWith("southamerica-", StringComparison.Ordinal))
            return true;

        if (profile.HasFlag(BlockingProfile.Oceania) && normalizedScope.StartsWith("australia-", StringComparison.Ordinal))
            return true;

        return false;
    }

    /// <summary>
    /// Filters and deduplicates prefixes from a cloud feed matching the specified blocking profile.
    /// </summary>
    public static IReadOnlyList<CloudPrefix> FilterPrefixes(
        IEnumerable<CloudPrefix> prefixes,
        BlockingProfile profile)
    {
        if (profile == BlockingProfile.AllowAll)
            return Array.Empty<CloudPrefix>();

        return prefixes
            .Where(p => MatchesProfile(profile, p.Scope))
            .DistinctBy(p => p.Network)
            .ToList();
    }

    /// <summary>
    /// Splits a collection of CloudPrefix into separate IPv4 and IPv6 collections.
    /// </summary>
    public static void SeparateByFamily(
        IEnumerable<CloudPrefix> prefixes,
        out IReadOnlyList<CloudPrefix> ipv4Prefixes,
        out IReadOnlyList<CloudPrefix> ipv6Prefixes)
    {
        var v4 = new List<CloudPrefix>();
        var v6 = new List<CloudPrefix>();

        foreach (var p in prefixes)
        {
            if (p.Network.BaseAddress.AddressFamily == AddressFamily.InterNetwork)
            {
                v4.Add(p);
            }
            else if (p.Network.BaseAddress.AddressFamily == AddressFamily.InterNetworkV6)
            {
                v6.Add(p);
            }
        }

        ipv4Prefixes = v4;
        ipv6Prefixes = v6;
    }
}
