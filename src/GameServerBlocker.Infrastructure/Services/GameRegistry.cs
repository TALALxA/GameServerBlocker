using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Locators;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Registry managing all supported video games and their configurations in GameServer Blocker.
/// </summary>
public sealed class GameRegistry : IGameRegistry
{
    private readonly List<GameDefinition> _games;

    public GameRegistry(
        ICloudDataService overwatchDataService,
        IOverwatchLocator overwatchLocator,
        DeadlockSdrDataService deadlockDataService,
        DeadlockLocator deadlockLocator,
        DeadByDaylightAwsDataService dbdDataService,
        DeadByDaylightLocator dbdLocator,
        CounterStrike2SdrDataService? cs2DataService = null,
        CounterStrike2Locator? cs2Locator = null)
    {
        var overwatchGameLocator = overwatchLocator is IGameLocator gl
            ? gl
            : new OverwatchLocatorAdapter(overwatchLocator);

        var allRegionProfiles = new List<ProfileDefinition>
        {
            new(BlockingProfile.AllowAll, "Allow All Servers", "No regions blocked (default matchmaking)"),
            new(BlockingProfile.MiddleEast, "Block Middle East", "Prevents matchmaking on Middle East servers"),
            new(BlockingProfile.Asia, "Block Asia", "Prevents matchmaking on Asia servers"),
            new(BlockingProfile.Europe, "Block Europe", "Prevents matchmaking on Europe servers"),
            new(BlockingProfile.NorthAmerica, "Block North America", "Prevents matchmaking on North America servers"),
            new(BlockingProfile.SouthAmerica, "Block South America", "Prevents matchmaking on South America servers"),
            new(BlockingProfile.Oceania, "Block Oceania", "Prevents matchmaking on Oceania servers"),
            new(BlockingProfile.OutsideEurope, "Europe Only", "Blocks other regions to force EU matches"),
            new(BlockingProfile.OutsideMiddleEast, "Middle East Only", "Blocks other regions to force ME matches"),
            new(BlockingProfile.OutsideAsia, "Asia Only", "Blocks other regions to force Asia matches")
        };

        var dbdProfiles = new List<ProfileDefinition>
        {
            new(BlockingProfile.AllowAll, "Allow All Servers", "No regions blocked (default matchmaking)"),
            new(BlockingProfile.Asia, "Block Asia", "Prevents matchmaking on Asia servers"),
            new(BlockingProfile.Europe, "Block Europe", "Prevents matchmaking on Europe servers"),
            new(BlockingProfile.NorthAmerica, "Block North America", "Prevents matchmaking on North America servers"),
            new(BlockingProfile.SouthAmerica, "Block South America", "Prevents matchmaking on South America servers"),
            new(BlockingProfile.Oceania, "Block Oceania", "Prevents matchmaking on Oceania servers"),
            new(BlockingProfile.OutsideEurope, "Europe Only", "Blocks other regions to force EU matches"),
            new(BlockingProfile.OutsideAsia, "Asia Only", "Blocks other regions to force Asia matches")
        };

        _games = new List<GameDefinition>
        {
            new(
                Id: "overwatch",
                DisplayName: "Overwatch 2",
                ExecutableName: "Overwatch.exe",
                SteamAppId: 2357570,
                SupportedProfiles: allRegionProfiles,
                DataSource: overwatchDataService,
                Locator: overwatchGameLocator),

            new(
                Id: "deadlock",
                DisplayName: "Deadlock",
                ExecutableName: "project8.exe",
                SteamAppId: 1422450,
                SupportedProfiles: allRegionProfiles,
                DataSource: deadlockDataService,
                Locator: deadlockLocator,
                AdditionalExecutableNames: ["deadlock.exe"]),

            new(
                Id: "deadbydaylight",
                DisplayName: "Dead by Daylight",
                ExecutableName: "DeadByDaylight-Win64-Shipping.exe",
                SteamAppId: 381210,
                SupportedProfiles: dbdProfiles,
                DataSource: dbdDataService,
                Locator: dbdLocator,
                AdditionalExecutableNames: ["DeadByDaylight-EGS-Shipping.exe", "DeadByDaylight.exe"])
        };

        if (cs2DataService != null && cs2Locator != null)
        {
            _games.Add(new GameDefinition(
                Id: "cs2",
                DisplayName: "Counter-Strike 2",
                ExecutableName: "cs2.exe",
                SteamAppId: 730,
                SupportedProfiles: allRegionProfiles,
                DataSource: cs2DataService,
                Locator: cs2Locator));
        }
    }

    /// <summary>
    /// Gets all registered games supported by the application.
    /// </summary>
    public IReadOnlyList<GameDefinition> Games => _games;

    /// <summary>
    /// Gets the default fallback game (Overwatch 2).
    /// </summary>
    public GameDefinition DefaultGame => _games[0];

    /// <summary>
    /// Retrieves a game definition by its unique identifier (e.g., "overwatch", "deadlock").
    /// </summary>
    public GameDefinition? GetGame(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return null;
        return _games.FirstOrDefault(g => g.Id.Equals(gameId, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class OverwatchLocatorAdapter : IGameLocator
    {
        private readonly IOverwatchLocator _inner;

        public OverwatchLocatorAdapter(IOverwatchLocator inner)
        {
            _inner = inner;
        }

        public async Task<IReadOnlyList<GameInstallation>> DetectInstallationsAsync(CancellationToken cancellationToken = default)
        {
            var list = await _inner.DetectInstallationsAsync(cancellationToken);
            return list.Select(i => new GameInstallation(
                i.ExecutablePath,
                (GameInstallSource)i.Source,
                i.DisplayName,
                i.Exists)).ToList();
        }

        public async Task<string?> LocateExecutableAsync(CancellationToken cancellationToken = default)
        {
            var list = await DetectInstallationsAsync(cancellationToken);
            return list.FirstOrDefault(i => i.Exists)?.ExecutablePath;
        }

        public bool ValidatePath(string? path) => _inner.ValidatePath(path);
    }
}
