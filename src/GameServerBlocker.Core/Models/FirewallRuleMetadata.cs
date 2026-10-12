using System.Text.RegularExpressions;

namespace GameServerBlocker.Core.Models;

/// <summary>
/// Encapsulates structured metadata stored in the description of every Windows Firewall rule managed by GameServer Blocker.
/// Format: [gsb:v1;profile=&lt;Profile&gt;;gen=&lt;GenId&gt;;chunk=&lt;Index&gt;/&lt;Total&gt;;dir=&lt;Direction&gt;]
/// </summary>
public partial record FirewallRuleMetadata(
    BlockingProfile Profile,
    string GenerationId,
    int ChunkIndex,
    int TotalChunks,
    RuleDirection Direction)
{
    public const string MarkerPrefix = "[gsb:v1;";
    public const string MarkerSuffix = "]";

    private static readonly Regex MetadataRegex = new(
        @"\[gsb:v1;profile=(?<profile>[a-zA-Z0-9_, -]+);gen=(?<gen>[a-zA-Z0-9_-]+);chunk=(?<chunk>\d+)/(?<total>\d+);dir=(?<dir>Inbound|Outbound)\]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Serializes metadata into the canonical GSB description marker string.
    /// </summary>
    public string Format() =>
        $"[gsb:v1;profile={Profile};gen={GenerationId};chunk={ChunkIndex}/{TotalChunks};dir={Direction}]";

    /// <summary>
    /// Attempts to parse a GameServer Blocker description marker from a rule description string.
    /// </summary>
    public static bool TryParse(string? description, out FirewallRuleMetadata? metadata)
    {
        metadata = null;
        if (string.IsNullOrWhiteSpace(description))
            return false;

        var match = MetadataRegex.Match(description);
        if (!match.Success)
            return false;

        if (!Enum.TryParse<BlockingProfile>(match.Groups["profile"].Value, ignoreCase: true, out var profile))
            return false;

        var gen = match.Groups["gen"].Value;
        if (!int.TryParse(match.Groups["chunk"].Value, out var chunk))
            return false;

        if (!int.TryParse(match.Groups["total"].Value, out var total))
            return false;

        if (!Enum.TryParse<RuleDirection>(match.Groups["dir"].Value, ignoreCase: true, out var dir))
            return false;

        metadata = new FirewallRuleMetadata(profile, gen, chunk, total, dir);
        return true;
    }
}
