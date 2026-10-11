namespace GameServerBlocker.Core.Models;

/// <summary>
/// Defines a selectable server filter profile card for a game.
/// </summary>
public record ProfileDefinition(
    BlockingProfile Profile,
    string Title,
    string Subtitle,
    string? Icon = null);
