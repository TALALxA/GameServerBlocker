using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Pluggable data provider supplying validated server prefix ranges for a specific game and profile.
/// </summary>
public interface IServerDataSource
{
    /// <summary>
    /// Human-readable name of the server data source (e.g., Google Cloud Platform, Steam Datagram Relay).
    /// </summary>
    string FeedName { get; }

    /// <summary>
    /// Fetches all validated prefixes/relays to be blocked for the specified profile.
    /// </summary>
    Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(BlockingProfile profile, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the most recently retrieved feed metadata, if any.
    /// </summary>
    CloudFeed? LatestFeed { get; }
}
