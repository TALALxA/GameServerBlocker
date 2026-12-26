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
    IGameLocator Locator,
    IReadOnlyList<string>? AdditionalExecutableNames = null)
{
    /// <summary>
    /// Returns the primary executable name followed by any additional valid executable names (deduplicated).
    /// </summary>
    public IReadOnlyList<string> GetAllExecutableNames()
    {
        if (AdditionalExecutableNames == null || AdditionalExecutableNames.Count == 0)
            return [ExecutableName];

        var list = new List<string> { ExecutableName };
        foreach (var extra in AdditionalExecutableNames)
        {
            if (!string.IsNullOrWhiteSpace(extra) &&
                !list.Any(existing => existing.Equals(extra, StringComparison.OrdinalIgnoreCase)))
            {
                list.Add(extra);
            }
        }

        return list;
    }
}
