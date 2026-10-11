using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Service responsible for locating and validating Overwatch executable installations on the host system.
/// </summary>
public interface IOverwatchLocator
{
    /// <summary>
    /// Searches for Overwatch installations across running processes, registry, Steam, and default folders.
    /// </summary>
    Task<IReadOnlyList<OverwatchInstallation>> DetectInstallationsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates whether a given executable path points to a valid, existing Overwatch executable.
    /// </summary>
    bool ValidatePath(string? path);
}
