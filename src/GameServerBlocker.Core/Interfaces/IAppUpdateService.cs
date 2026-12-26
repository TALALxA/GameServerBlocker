using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Checks whether a newer release of GameServer Blocker is available on GitHub Releases.
/// Implementations must handle offline/network/parsing errors gracefully without throwing.
/// </summary>
public interface IAppUpdateService
{
    /// <summary>
    /// Checks for a newer application version compared to <paramref name="currentVersion"/>.
    /// Never throws on network, timeout, HTTP, or parsing failures.
    /// </summary>
    Task<AppUpdateCheckResult> CheckForUpdateAsync(Version currentVersion, CancellationToken cancellationToken = default);
}
