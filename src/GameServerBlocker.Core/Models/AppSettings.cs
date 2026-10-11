namespace GameServerBlocker.Core.Models;

/// <summary>
/// User and application settings persisted to %LOCALAPPDATA%\GameServerBlocker\settings.json.
/// </summary>
public record AppSettings
{
    /// <summary>
    /// ID of the game that was last selected by the user (default: "overwatch").
    /// </summary>
    public string SelectedGameId { get; init; } = "overwatch";

    /// <summary>
    /// Per-game configuration settings keyed by game ID.
    /// </summary>
    public Dictionary<string, GameSettings> Games { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether to check if active firewall ranges have drifted on application launch.
    /// </summary>
    public bool CheckStalenessOnStartup { get; init; } = true;

    /// <summary>
    /// Whether the Advanced / Diagnostics section is enabled.
    /// </summary>
    public bool DiagnosticsEnabled { get; init; } = false;

    /// <summary>
    /// Whether the application should automatically launch on Windows startup.
    /// </summary>
    public bool StartWithWindows { get; init; } = false;

    /// <summary>
    /// Whether closing the main window minimizes to the system tray instead of exiting.
    /// </summary>
    public bool MinimizeToTrayOnClose { get; init; } = true;

    /// <summary>
    /// Whether the application starts minimized directly into the system tray when launched at startup.
    /// </summary>
    public bool StartMinimized { get; init; } = true;

    /// <summary>
    /// Application theme preference (default: Dark).
    /// </summary>
    public string Theme { get; init; } = "Dark";

    /// <summary>
    /// Retrieves game settings for the specified game ID, initializing with defaults if absent.
    /// </summary>
    public GameSettings GetGameSettings(string gameId)
    {
        if (Games.TryGetValue(gameId, out var existing))
        {
            return existing;
        }

        return new GameSettings
        {
            CheckStalenessOnStartup = CheckStalenessOnStartup
        };
    }

    /// <summary>
    /// Returns a new AppSettings instance with the specified game settings updated.
    /// </summary>
    public AppSettings WithGameSettings(string gameId, Func<GameSettings, GameSettings> update)
    {
        var current = GetGameSettings(gameId);
        var updated = update(current);
        var newGames = new Dictionary<string, GameSettings>(Games, StringComparer.OrdinalIgnoreCase)
        {
            [gameId] = updated
        };

        return this with
        {
            Games = newGames
        };
    }
}
