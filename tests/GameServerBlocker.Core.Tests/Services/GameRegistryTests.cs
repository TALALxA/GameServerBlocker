using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Locators;
using GameServerBlocker.Infrastructure.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class GameRegistryTests
{
    private class FakeCloudData : ICloudDataService
    {
        public string FeedName => "Google Cloud Platform";
        public CloudFeed? LatestFeed => null;
        public Task<IReadOnlyList<CloudPrefix>> GetPrefixesAsync(bool forceRefresh = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CloudPrefix>>(Array.Empty<CloudPrefix>());
        public Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(BlockingProfile profile, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CloudPrefix>>(Array.Empty<CloudPrefix>());
    }

    private class FakeOverwatchLocator : IOverwatchLocator, IGameLocator
    {
        public Task<IReadOnlyList<OverwatchInstallation>> DetectInstallationsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<OverwatchInstallation>>(Array.Empty<OverwatchInstallation>());
        public bool ValidatePath(string? path) => true;
        Task<IReadOnlyList<GameInstallation>> IGameLocator.DetectInstallationsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<GameInstallation>>(Array.Empty<GameInstallation>());
        public Task<string?> LocateExecutableAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);
    }

    private class FakeSettings : ISettingsService
    {
        public AppSettings Current { get; set; } = new();
        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);
        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }

        public Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> updateAction, CancellationToken cancellationToken = default)
        {
            Current = updateAction(Current);
            return Task.FromResult(Current);
        }
    }

    [Fact]
    public void GameRegistry_ContainsAllFourSupportedGames()
    {
        var registry = CreateRegistry();

        Assert.Equal(4, registry.Games.Count);
        Assert.NotNull(registry.GetGame("overwatch"));
        Assert.NotNull(registry.GetGame("deadlock"));
        Assert.NotNull(registry.GetGame("deadbydaylight"));
        Assert.NotNull(registry.GetGame("cs2"));
    }

    [Fact]
    public void DefaultGame_IsOverwatch()
    {
        var registry = CreateRegistry();

        Assert.Equal("overwatch", registry.DefaultGame.Id);
        Assert.Equal("Overwatch 2", registry.DefaultGame.DisplayName);
    }

    [Fact]
    public void GetGame_CaseInsensitiveLookup()
    {
        var registry = CreateRegistry();

        var overwatch = registry.GetGame("OVERWATCH");
        var deadlock = registry.GetGame("DeadLock");
        var dbd = registry.GetGame("DeadByDaylight");
        var cs2 = registry.GetGame("CS2");

        Assert.NotNull(overwatch);
        Assert.NotNull(deadlock);
        Assert.NotNull(dbd);
        Assert.NotNull(cs2);
        Assert.Equal("project8.exe", deadlock.ExecutableName);
        Assert.Equal(1422450u, deadlock.SteamAppId);
        Assert.Equal("DeadByDaylight-Win64-Shipping.exe", dbd.ExecutableName);
        Assert.Equal(381210u, dbd.SteamAppId);
        Assert.Equal("cs2.exe", cs2.ExecutableName);
        Assert.Equal(730u, cs2.SteamAppId);
    }

    [Fact]
    public void GetGame_UnknownGame_ReturnsNull()
    {
        var registry = CreateRegistry();

        Assert.Null(registry.GetGame("valorant"));
        Assert.Null(registry.GetGame(string.Empty));
    }

    [Fact]
    public void GameRegistry_SupportedProfiles_DeadByDaylightHasNoMiddleEast()
    {
        var registry = CreateRegistry();

        var dbd = registry.GetGame("deadbydaylight");
        Assert.NotNull(dbd);
        Assert.Equal(8, dbd.SupportedProfiles.Count);
        Assert.DoesNotContain(dbd.SupportedProfiles, p => p.Profile == BlockingProfile.MiddleEast);
        Assert.DoesNotContain(dbd.SupportedProfiles, p => p.Profile == BlockingProfile.OutsideMiddleEast);
        Assert.Contains(dbd.SupportedProfiles, p => p.Profile == BlockingProfile.Asia);
        Assert.Contains(dbd.SupportedProfiles, p => p.Profile == BlockingProfile.Europe);
        Assert.Contains(dbd.SupportedProfiles, p => p.Profile == BlockingProfile.NorthAmerica);
        Assert.Contains(dbd.SupportedProfiles, p => p.Profile == BlockingProfile.SouthAmerica);
        Assert.Contains(dbd.SupportedProfiles, p => p.Profile == BlockingProfile.Oceania);
    }

    [Fact]
    public void GameRegistry_SupportedProfiles_ContainsEuropeBelowAsia()
    {
        var registry = CreateRegistry();

        foreach (var game in registry.Games.Where(g => g.Id != "deadbydaylight"))
        {
            Assert.Equal(10, game.SupportedProfiles.Count);
            Assert.Equal(BlockingProfile.AllowAll, game.SupportedProfiles[0].Profile);
            Assert.Equal(BlockingProfile.MiddleEast, game.SupportedProfiles[1].Profile);
            Assert.Equal(BlockingProfile.Asia, game.SupportedProfiles[2].Profile);
            Assert.Equal(BlockingProfile.Europe, game.SupportedProfiles[3].Profile);
            Assert.Equal(BlockingProfile.NorthAmerica, game.SupportedProfiles[4].Profile);
            Assert.Equal(BlockingProfile.SouthAmerica, game.SupportedProfiles[5].Profile);
            Assert.Equal(BlockingProfile.Oceania, game.SupportedProfiles[6].Profile);
            Assert.Equal(BlockingProfile.OutsideEurope, game.SupportedProfiles[7].Profile);
            Assert.Equal(BlockingProfile.OutsideMiddleEast, game.SupportedProfiles[8].Profile);
            Assert.Equal(BlockingProfile.OutsideAsia, game.SupportedProfiles[9].Profile);

            Assert.Equal("Block Europe", game.SupportedProfiles[3].Title);
            Assert.Equal("Prevents matchmaking on Europe servers", game.SupportedProfiles[3].Subtitle);
            Assert.Equal("Block North America", game.SupportedProfiles[4].Title);
            Assert.Equal("Block South America", game.SupportedProfiles[5].Title);
            Assert.Equal("Block Oceania", game.SupportedProfiles[6].Title);
        }
    }

    [Fact]
    public void AllGames_FirstProfileIsAllowAll_NotMiddleEast()
    {
        var registry = CreateRegistry();
        foreach (var game in registry.Games)
        {
            Assert.Equal(BlockingProfile.AllowAll, game.SupportedProfiles[0].Profile);
            Assert.NotEqual(BlockingProfile.MiddleEast, game.SupportedProfiles[0].Profile);
        }
    }

    private static GameRegistry CreateRegistry()
    {
        var settings = new FakeSettings();
        var deadlockData = new DeadlockSdrDataService();
        var deadlockLocator = new DeadlockLocator(settings);
        var dbdData = new DeadByDaylightAwsDataService();
        var dbdLocator = new DeadByDaylightLocator(settings);
        var cs2Data = new CounterStrike2SdrDataService();
        var cs2Locator = new CounterStrike2Locator(settings);

        return new GameRegistry(
            new FakeCloudData(),
            new FakeOverwatchLocator(),
            deadlockData,
            deadlockLocator,
            dbdData,
            dbdLocator,
            cs2Data,
            cs2Locator);
    }
}
