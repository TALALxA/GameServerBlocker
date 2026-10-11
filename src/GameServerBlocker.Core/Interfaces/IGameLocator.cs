using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Contract for locating game installations across registries, platforms, and disks.
/// </summary>
public interface IGameLocator
{
    /// <summary>
    /// Enumerates all detected installations of the game.
    /// </summary>
    Task<IReadOnlyList<GameInstallation>> DetectInstallationsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Locates the primary executable path for the game.
    /// </summary>
    Task<string?> LocateExecutableAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates whether a given executable path points to a valid executable for the game.
    /// </summary>
    bool ValidatePath(string? path);
}

