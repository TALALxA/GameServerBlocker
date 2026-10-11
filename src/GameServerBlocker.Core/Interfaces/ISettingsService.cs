using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Service managing application settings persistence in %LOCALAPPDATA%\GameServerBlocker\settings.json.
/// </summary>
public interface ISettingsService
{
    /// <summary>
    /// Gets the current in-memory cached settings.
    /// </summary>
    AppSettings Current { get; }

    /// <summary>
    /// Loads settings asynchronously from the disk.
    /// </summary>
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves modified settings asynchronously to the disk.
    /// </summary>
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);

    /// <summary>
    /// Mutates the current settings using an updater function and saves immediately.
    /// </summary>
    Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> updateAction, CancellationToken cancellationToken = default);
}
