namespace GameServerBlocker.Core.Models;

/// <summary>
/// User settings and preferences for an individual video game.
/// </summary>
public record GameSettings
{
    /// <summary>
    /// User-specified custom path to the game executable, if manually browsed.
    /// </summary>
    public string? CustomExecutablePath { get; init; }

    /// <summary>
    /// Whether to check if active firewall ranges have drifted on application launch.
    /// </summary>
    public bool CheckStalenessOnStartup { get; init; } = true;
}
