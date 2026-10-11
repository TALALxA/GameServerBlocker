namespace GameServerBlocker.Core.Models;

/// <summary>
/// Encapsulates a parsed, validated Google Cloud IP range feed retrieved into memory.
/// </summary>
public record CloudFeed(
    string SyncToken,
    string CreationTime,
    DateTimeOffset RetrievedAtUtc,
    IReadOnlyList<CloudPrefix> Prefixes);
