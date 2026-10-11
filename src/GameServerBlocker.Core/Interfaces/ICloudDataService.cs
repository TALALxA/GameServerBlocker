using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Service responsible for retrieving and validating Google Cloud regional IP prefixes from the live feed.
/// </summary>
public interface ICloudDataService : IServerDataSource
{
    /// <summary>
    /// Retrieves Google Cloud IP prefix data in memory and returns validated prefixes.
    /// </summary>
    Task<IReadOnlyList<CloudPrefix>> GetPrefixesAsync(bool forceRefresh = false, CancellationToken cancellationToken = default);
}

