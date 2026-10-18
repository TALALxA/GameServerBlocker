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
}
