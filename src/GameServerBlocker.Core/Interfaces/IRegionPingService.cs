using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Measures network round-trip ping latency to regional game server endpoints.
/// </summary>
public interface IRegionPingService
{
    /// <summary>
    /// Measures the round-trip latency in milliseconds to a game region.
    /// Returns null if the target host times out or is unreachable.
    /// </summary>
    Task<int?> MeasurePingAsync(string gameId, string regionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Measures round-trip latency in milliseconds across multiple game regions in parallel.
    /// </summary>
    Task<IReadOnlyDictionary<string, int?>> MeasureAllPingsAsync(string gameId, IEnumerable<string> regionIds, CancellationToken cancellationToken = default);
}
