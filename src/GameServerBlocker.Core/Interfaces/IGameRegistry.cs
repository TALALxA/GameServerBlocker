using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Registry providing access to all supported games in GameServer Blocker.
/// </summary>
public interface IGameRegistry
{
    /// <summary>
    /// Gets all registered games supported by the application.
    /// </summary>
    IReadOnlyList<GameDefinition> Games { get; }

    /// <summary>
    /// Retrieves a game definition by its unique identifier (e.g., "overwatch", "deadlock").
    /// </summary>
    GameDefinition? GetGame(string gameId);

    /// <summary>
    /// Gets the default fallback game (Overwatch 2).
    /// </summary>
    GameDefinition DefaultGame { get; }
}
