using System.Net;
using GameServerBlocker.App.ViewModels;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using Xunit;

namespace GameServerBlocker.Core.Tests.ViewModels;

public class DiagnosticsViewModelTests
{
    private class FakeFirewallService : IFirewallService
    {
        public BlockingProfile ActiveProfile { get; set; } = BlockingProfile.AllowAll;
        public List<InstalledRuleInfo> ManagedRules { get; set; } = new();

        public Task<IReadOnlyList<InstalledRuleInfo>> GetManagedRulesAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<InstalledRuleInfo>>(ManagedRules);
        }

        public Task<BlockingProfile> GetActiveProfileAsync(CancellationToken cancellationToken = default) =>
            GetActiveProfileAsync(null, cancellationToken);

        public Task<BlockingProfile> GetActiveProfileAsync(string? programPath, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(ActiveProfile);
        }

        public Task<FirewallApplyResult> ApplyProfileAsync(BlockingProfile profile, IReadOnlyList<CloudPrefix> targetPrefixes, string overwatchExecutablePath, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new FirewallApplyResult(true, profile, 2, 0, "OK"));
        }

        public Task<FirewallApplyResult> AllowAllServersAsync(CancellationToken cancellationToken = default) =>
            AllowAllServersAsync(null, cancellationToken);

        public Task<FirewallApplyResult> AllowAllServersAsync(string? programPath, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new FirewallApplyResult(true, BlockingProfile.AllowAll, 0, 2, "OK"));
        }

        public Task ReconcileStartupStateAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private class FakeCloudDataService : ICloudDataService
    {
        public string FeedName => "Google Cloud Platform";
        public CloudFeed? LatestFeed { get; set; }

        public Task<IReadOnlyList<CloudPrefix>> GetPrefixesAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(LatestFeed?.Prefixes ?? (IReadOnlyList<CloudPrefix>)Array.Empty<CloudPrefix>());
        }

        public Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(BlockingProfile profile, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<CloudPrefix>>(Array.Empty<CloudPrefix>());
        }
    }

    private class FakeOverwatchLocator : IOverwatchLocator
    {
        public List<OverwatchInstallation> Installations { get; set; } = new();

        public Task<IReadOnlyList<OverwatchInstallation>> DetectInstallationsAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<OverwatchInstallation>>(Installations);
        }

        public bool ValidatePath(string? path) => true;
    }

    [Fact]
    public async Task LoadDiagnosticsAsync_PopulatesMetricsCorrectly_WhenRulesAndFeedExist()
    {
        var firewall = new FakeFirewallService
        {
            ActiveProfile = BlockingProfile.MiddleEast
        };

        // Outbound rule with 1 IPv4 and 1 IPv6
        var meta = new FirewallRuleMetadata(BlockingProfile.MiddleEast, "g1234567", 1, 1, RuleDirection.Outbound);
        firewall.ManagedRules.Add(new InstalledRuleInfo(
            Name: "GameServerBlocker - MiddleEast - Outbound - g1234567 - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"C:\Games\Overwatch\_retail_\Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16,2600:1900::/32",
            Enabled: true,
            Description: meta.Format(),
            Metadata: meta));

        var cloud = new FakeCloudDataService
        {
            LatestFeed = new CloudFeed(
                SyncToken: "1728472900000",
                CreationTime: "2026-10-09T18:00:00Z",
                RetrievedAtUtc: DateTimeOffset.UtcNow,
                Prefixes: new List<CloudPrefix>
                {
                    new(IPNetwork.Parse("34.166.0.0/16"), "me-central1", "Google", false),
                    new(IPNetwork.Parse("2600:1900::/32"), "me-central1", "Google", true)
                })
        };

        var locator = new FakeOverwatchLocator
        {
            Installations = new List<OverwatchInstallation>
            {
                new(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry),
                new(@"D:\Steam\steamapps\common\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.SteamLibrary)
            }
        };

        var vm = new DiagnosticsViewModel(firewall, cloud, locator);

        await vm.LoadDiagnosticsAsync();

        Assert.Equal("Block Middle East", vm.ActiveProfileText);
        Assert.Equal("g1234567", vm.ActiveGenerationId);
        Assert.Equal(1, vm.ActiveRuleCount);
        Assert.Equal(1, vm.BlockedIpv4SubnetCount);
        Assert.Equal(1, vm.BlockedIpv6SubnetCount);
        Assert.Equal("1728472900000", vm.CloudSyncToken);
        Assert.Equal("2026-10-09T18:00:00Z", vm.CloudFeedTimestamp);
        Assert.Equal(2, vm.CloudTotalPrefixes);
        Assert.Equal(2, vm.Installations.Count);
        Assert.Equal("Battle.net Registry", vm.Installations[0].SourceDescription);
        Assert.Equal("Steam Library", vm.Installations[1].SourceDescription);
    }

    [Fact]
    public async Task LoadDiagnosticsAsync_HandlesNullFeedGracefully()
    {
        var firewall = new FakeFirewallService();
        var cloud = new FakeCloudDataService { LatestFeed = null };
        var locator = new FakeOverwatchLocator();

        var vm = new DiagnosticsViewModel(firewall, cloud, locator);

        await vm.LoadDiagnosticsAsync();

        Assert.Equal("Allow All Servers", vm.ActiveProfileText);
        Assert.Equal("None (Allow All Servers)", vm.ActiveGenerationId);
        Assert.Equal(0, vm.ActiveRuleCount);
        Assert.Equal(0, vm.BlockedIpv4SubnetCount);
        Assert.Equal(0, vm.BlockedIpv6SubnetCount);
        Assert.Equal("Not fetched yet", vm.CloudSyncToken);
        Assert.Equal(0, vm.CloudTotalPrefixes);
        Assert.Empty(vm.Installations);
    }

    private class FakeServerDataSource : IServerDataSource
    {
        public string FeedName { get; }
        public CloudFeed? LatestFeed { get; }

        public FakeServerDataSource(string feedName, CloudFeed? latestFeed)
        {
            FeedName = feedName;
            LatestFeed = latestFeed;
        }

        public Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(BlockingProfile profile, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(LatestFeed?.Prefixes ?? (IReadOnlyList<CloudPrefix>)Array.Empty<CloudPrefix>());
        }
    }

    private class FakeGameLocator : IGameLocator
    {
        private readonly IReadOnlyList<GameInstallation> _installations;

        public FakeGameLocator(IReadOnlyList<GameInstallation> installations)
        {
            _installations = installations;
        }

        public Task<IReadOnlyList<GameInstallation>> DetectInstallationsAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_installations);
        }

        public Task<string?> LocateExecutableAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_installations.FirstOrDefault()?.ExecutablePath);
        }

        public bool ValidatePath(string? path) => true;
    }

    private class FakeGameRegistry : IGameRegistry
    {
        public IReadOnlyList<GameDefinition> Games { get; }
        public GameDefinition DefaultGame => Games[0];

        public FakeGameRegistry(IReadOnlyList<GameDefinition> games)
        {
            Games = games;
        }

        public GameDefinition? GetGame(string id) =>
            Games.FirstOrDefault(g => string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task LoadDiagnosticsAsync_WithGameRegistry_PopulatesDeadlockAndMultiGameInstallations()
    {
        var firewall = new FakeFirewallService();
        var cloud = new FakeCloudDataService();
        var owLocator = new FakeOverwatchLocator();

        var deadlockFeed = new CloudFeed(
            SyncToken: "450",
            CreationTime: "2026-10-10T12:00:00Z",
            RetrievedAtUtc: DateTimeOffset.UtcNow,
            Prefixes: new List<CloudPrefix>
            {
                new(IPNetwork.Parse("155.133.248.0/24"), "dxb", "Valve SDR", false)
            });

        var fakeDeadlockSource = new FakeServerDataSource("Steam Datagram Relay", deadlockFeed);
        var fakeDeadlockLocator = new FakeGameLocator(new List<GameInstallation>
        {
            new(@"D:\Steam\steamapps\common\Deadlock\game\bin\win64\project8.exe", GameInstallSource.SteamLibrary, Exists: true)
        });

        var owGame = new GameDefinition(
            Id: "overwatch",
            DisplayName: "Overwatch 2",
            ExecutableName: "Overwatch.exe",
            SteamAppId: 2357570,
            SupportedProfiles: Array.Empty<ProfileDefinition>(),
            DataSource: cloud,
            Locator: new FakeGameLocator(new List<GameInstallation>
            {
                new(@"C:\Games\Overwatch\_retail_\Overwatch.exe", GameInstallSource.BattleNetRegistry, Exists: true)
            }));

        var dlGame = new GameDefinition(
            Id: "deadlock",
            DisplayName: "Deadlock",
            ExecutableName: "project8.exe",
            SteamAppId: 1422450,
            SupportedProfiles: Array.Empty<ProfileDefinition>(),
            DataSource: fakeDeadlockSource,
            Locator: fakeDeadlockLocator);

        var registry = new FakeGameRegistry(new[] { owGame, dlGame });

        var vm = new DiagnosticsViewModel(firewall, cloud, owLocator, registry);

        await vm.LoadDiagnosticsAsync();

        Assert.Equal("450", vm.DeadlockSyncToken);
        Assert.Equal(1, vm.DeadlockTotalPrefixes);
        Assert.Equal(2, vm.Installations.Count);
        Assert.Contains(vm.Installations, i => i.SourceDescription.Contains("Overwatch 2 (Battle.net)"));
        Assert.Contains(vm.Installations, i => i.SourceDescription.Contains("Deadlock (Steam)"));

        Assert.Equal(2, vm.GameGroups.Count);
        var owGroup = vm.GameGroups.First(g => g.GameId == "overwatch");
        Assert.Equal("Overwatch 2", owGroup.DisplayName);
        Assert.True(owGroup.IsDetected);
        Assert.Equal(@"C:\Games\Overwatch\_retail_\Overwatch.exe", owGroup.ActiveExecutablePath);

        var dlGroup = vm.GameGroups.First(g => g.GameId == "deadlock");
        Assert.Equal("Deadlock", dlGroup.DisplayName);
        Assert.True(dlGroup.IsDetected);
        Assert.Equal(@"D:\Steam\steamapps\common\Deadlock\game\bin\win64\project8.exe", dlGroup.ActiveExecutablePath);
    }

    private class FakeStartupService : IStartupService
    {
        public bool IsEnabled { get; set; }
        public bool LastStartMinimized { get; set; } = true;

        public bool IsStartWithWindowsEnabled() => IsEnabled;

        public bool SetStartWithWindows(bool enabled, bool startMinimized = true)
        {
            IsEnabled = enabled;
            LastStartMinimized = startMinimized;
            return true;
        }
    }

    private class FakeSettingsService : ISettingsService
    {
        public AppSettings Current { get; set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Current);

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
    public async Task StartupAndTrayPreferences_UpdateServicesAndSettings()
    {
        var firewall = new FakeFirewallService();
        var cloud = new FakeCloudDataService();
        var owLocator = new FakeOverwatchLocator();
        var startup = new FakeStartupService();
        var settings = new FakeSettingsService();

        var vm = new DiagnosticsViewModel(
            firewall,
            cloud,
            owLocator,
            gameRegistry: null,
            startupService: startup,
            settingsService: settings);

        Assert.False(vm.StartWithWindows);
        Assert.True(vm.MinimizeToTrayOnClose);
        Assert.True(vm.StartMinimized);

        // Toggle StartWithWindows
        vm.StartWithWindows = true;
        Assert.True(startup.IsEnabled);
        Assert.True(settings.Current.StartWithWindows);

        // Toggle MinimizeToTrayOnClose
        vm.MinimizeToTrayOnClose = false;
        Assert.False(settings.Current.MinimizeToTrayOnClose);

        // Toggle StartMinimized
        vm.StartMinimized = false;
        Assert.False(settings.Current.StartMinimized);
        Assert.False(startup.LastStartMinimized);

        // Test LoadDiagnosticsAsync synchronizes state from external changes
        startup.IsEnabled = false;
        await vm.LoadDiagnosticsAsync();
        Assert.False(vm.StartWithWindows);
    }
}
