using GameServerBlocker.Core.Interfaces;

namespace GameServerBlocker.Core.Models;

/// <summary>
/// Encapsulates all identity, profiles, data source, and locator strategies for a supported video game.
/// </summary>
public record GameDefinition(
    string Id,
    string DisplayName,
    string ExecutableName,
    uint? SteamAppId,
    IReadOnlyList<ProfileDefinition> SupportedProfiles,
    IServerDataSource DataSource,
    IGameLocator Locator);
