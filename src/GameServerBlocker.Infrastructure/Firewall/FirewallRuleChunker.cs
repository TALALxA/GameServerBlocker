using System.Net.Sockets;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Core.Services;

namespace GameServerBlocker.Infrastructure.Firewall;

/// <summary>
/// Partitions target prefixes into chunks of &lt;= 500 entries per rule,
/// separating IPv4 and IPv6, and generates symmetrical Inbound/Outbound FirewallRuleSpecs.
/// </summary>
public static class FirewallRuleChunker
{
    public const int MaxAddressesPerChunk = 500;
    public const string GroupingName = "GameServerBlocker";

    /// <summary>
    /// Generates the complete set of FirewallRuleSpecs for the requested profile, generation, and target prefixes.
    /// </summary>
    public static IReadOnlyList<FirewallRuleSpec> CreateRuleSpecs(
        BlockingProfile profile,
        string generationId,
        string programPath,
        IReadOnlyList<CloudPrefix> targetPrefixes)
    {
        if (profile == BlockingProfile.AllowAll || targetPrefixes.Count == 0)
        {
            return Array.Empty<FirewallRuleSpec>();
        }

        // 1. Separate by IP address family
        ScopeClassifier.SeparateByFamily(targetPrefixes, out var v4Prefixes, out var v6Prefixes);

        var v4Chunks = ChunkList(v4Prefixes, MaxAddressesPerChunk);
        var v6Chunks = ChunkList(v6Prefixes, MaxAddressesPerChunk);

        int totalChunks = v4Chunks.Count + v6Chunks.Count;
        var ruleSpecs = new List<FirewallRuleSpec>();

        int currentChunkIndex = 1;

        // Process IPv4 chunks
        foreach (var chunk in v4Chunks)
        {
            AddDirectionPairs(ruleSpecs, profile, generationId, programPath, chunk, currentChunkIndex++, totalChunks);
        }

        // Process IPv6 chunks
        foreach (var chunk in v6Chunks)
        {
            AddDirectionPairs(ruleSpecs, profile, generationId, programPath, chunk, currentChunkIndex++, totalChunks);
        }

        return ruleSpecs;
    }

    private static void AddDirectionPairs(
        List<FirewallRuleSpec> destination,
        BlockingProfile profile,
        string genId,
        string programPath,
        IReadOnlyList<CloudPrefix> chunk,
        int chunkIndex,
        int totalChunks)
    {
        var addressStrings = chunk.Select(c => c.Prefix).ToList();
        var gameName = ResolveGameDisplayName(programPath);
        var profileName = FormatProfileDisplayName(profile);

        // 1. Outbound Rule
        var outMetadata = new FirewallRuleMetadata(profile, genId, chunkIndex, totalChunks, RuleDirection.Outbound);
        var outRuleName = $"GameServerBlocker - {gameName} - {profileName} - Outbound - {genId} - {chunkIndex:D2}";
        destination.Add(new FirewallRuleSpec(
            Name: outRuleName,
            Grouping: GroupingName,
            Direction: RuleDirection.Outbound,
            ProgramPath: programPath,
            RemoteAddresses: addressStrings,
            Enabled: false, // Created disabled initially
            Description: outMetadata.Format(),
            Metadata: outMetadata));

        // 2. Inbound Rule
        var inMetadata = new FirewallRuleMetadata(profile, genId, chunkIndex, totalChunks, RuleDirection.Inbound);
        var inRuleName = $"GameServerBlocker - {gameName} - {profileName} - Inbound - {genId} - {chunkIndex:D2}";
        destination.Add(new FirewallRuleSpec(
            Name: inRuleName,
            Grouping: GroupingName,
            Direction: RuleDirection.Inbound,
            ProgramPath: programPath,
            RemoteAddresses: addressStrings,
            Enabled: false, // Created disabled initially
            Description: inMetadata.Format(),
            Metadata: inMetadata));
    }

    /// <summary>
    /// Resolves the human-readable game name for firewall rule display based on the program executable.
    /// </summary>
    public static string ResolveGameDisplayName(string? programPath)
    {
        if (string.IsNullOrWhiteSpace(programPath))
            return "General";

        var fileName = Path.GetFileName(programPath);
        if (fileName.Equals("Overwatch.exe", StringComparison.OrdinalIgnoreCase))
            return "Overwatch";

        if (fileName.Equals("deadlock.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("project8.exe", StringComparison.OrdinalIgnoreCase))
            return "Deadlock";

        if (fileName.Equals("DeadByDaylight-Win64-Shipping.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("DeadByDaylight.exe", StringComparison.OrdinalIgnoreCase))
            return "Dead by Daylight";

        var nameWithoutExt = Path.GetFileNameWithoutExtension(programPath);
        return string.IsNullOrWhiteSpace(nameWithoutExt) ? "General" : nameWithoutExt;
    }

    /// <summary>
    /// Formats the profile into a clean, human-readable display name for firewall rule labeling using short region codes.
    /// </summary>
    public static string FormatProfileDisplayName(BlockingProfile profile)
    {
        if (profile == BlockingProfile.AllowAll)
            return "Allow All";

        if (profile == BlockingProfile.AllRegions)
            return "All Blocked";

        var blockedCodes = new List<string>();
        if (profile.HasFlag(BlockingProfile.MiddleEast)) blockedCodes.Add("ME");
        if (profile.HasFlag(BlockingProfile.Asia)) blockedCodes.Add("Asia");
        if (profile.HasFlag(BlockingProfile.Europe)) blockedCodes.Add("EU");
        if (profile.HasFlag(BlockingProfile.NorthAmerica)) blockedCodes.Add("NA");
        if (profile.HasFlag(BlockingProfile.SouthAmerica)) blockedCodes.Add("SA");
        if (profile.HasFlag(BlockingProfile.Oceania)) blockedCodes.Add("OCE");

        if (blockedCodes.Count == 0)
        {
            if (profile.HasFlag(BlockingProfile.OutsideEurope)) return "Europe Only";
            if (profile.HasFlag(BlockingProfile.OutsideMiddleEast)) return "Middle East Only";
            if (profile.HasFlag(BlockingProfile.OutsideAsia)) return "Asia Only";
            return profile.ToString();
        }

        return "Block " + string.Join(", ", blockedCodes);
    }

    private static List<List<T>> ChunkList<T>(IReadOnlyList<T> source, int chunkSize)
    {
        var chunks = new List<List<T>>();
        for (int i = 0; i < source.Count; i += chunkSize)
        {
            var count = Math.Min(chunkSize, source.Count - i);
            var chunk = new List<T>(count);
            for (int j = 0; j < count; j++)
            {
                chunk.Add(source[i + j]);
            }
            chunks.Add(chunk);
        }
        return chunks;
    }
}
