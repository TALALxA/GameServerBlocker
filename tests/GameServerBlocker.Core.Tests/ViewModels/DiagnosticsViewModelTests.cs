using System.Net;
using Microsoft.Extensions.Logging;
using GameServerBlocker.App.Services;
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

        public Task<FirewallApplyResult> ApplyProfileAsync(BlockingProfile profile, IReadOnlyList<CloudPrefix> targetPrefixes, string gameExecutablePath, CancellationToken cancellationToken = default)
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

    private class TestLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }

    [Fact]
    public void ChangingTrayAndStartMinimizedToggles_LogsPlainMessages()
    {
        var logger = new TestLogger<DiagnosticsViewModel>();
        var settings = new FakeSettingsService();
        var vm = new DiagnosticsViewModel(
            new FakeFirewallService(), new FakeCloudDataService(), new FakeOverwatchLocator(), null, null, settings, logger);

        vm.MinimizeToTrayOnClose = false;
        vm.StartMinimized = false;
        vm.MinimizeToTrayOnClose = true;

        Assert.Equal(
            new[] { "Minimize to tray turned off.", "Start minimized turned off.", "Minimize to tray turned on." },
            logger.Messages);
        Assert.True(settings.Current.MinimizeToTrayOnClose);
        Assert.False(settings.Current.StartMinimized);
    }

    private class FakeClipboardService : IClipboardService
    {
        public string? CopiedText { get; private set; }
        public void SetText(string text) => CopiedText = text;
    }

    [Fact]
    public async Task CopyLogsAsync_WhenLogFileExists_CopiesContentToClipboard()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "gsb_diag_log_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var logFile = Path.Combine(tempDir, "gsb-2026-10-16.log");
            await File.WriteAllTextAsync(logFile, "[INFO] Application started.\n[INFO] Switched to Deadlock.");

            var clipboard = new FakeClipboardService();
            var vm = new DiagnosticsViewModel(
                new FakeFirewallService(),
                new FakeCloudDataService(),
                new FakeOverwatchLocator(),
                null, null, null, clipboard)
            {
                LogsDirectory = tempDir
            };

            await vm.CopyLogsAsync();

            Assert.Equal("[INFO] Application started.\n[INFO] Switched to Deadlock.", clipboard.CopiedText);
            Assert.Equal("Copy", vm.CopyLogsButtonText);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [Fact]
    public async Task CopyLogsAsync_WhenNoLogsExist_HandlesGracefullyWithoutThrowing()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "gsb_diag_empty_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var clipboard = new FakeClipboardService();
            var vm = new DiagnosticsViewModel(
                new FakeFirewallService(),
                new FakeCloudDataService(),
                new FakeOverwatchLocator(),
                null, null, null, clipboard)
            {
                LogsDirectory = tempDir
            };

            await vm.CopyLogsAsync();

            Assert.Null(clipboard.CopiedText);
            Assert.Equal("Copy", vm.CopyLogsButtonText);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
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

    [Fact]
    public async Task LoadDiagnosticsAsync_PopulatesPerGameStatus_WithIndependentFirewallRulesAndLists()
    {
        var firewall = new FakeFirewallService();
        var cloud = new FakeCloudDataService
        {
            LatestFeed = new CloudFeed("ow1", "2026-10-10", DateTimeOffset.UtcNow, new List<CloudPrefix>
            {
                new(IPNetwork.Parse("34.166.0.0/16"), "me-central1", "Google", false),
                new(IPNetwork.Parse("2600:1900::/32"), "me-central1", "Google", true)
            })
        };
        var owLocator = new FakeOverwatchLocator();

        // Add 2 Overwatch rules
        var owMeta = new FirewallRuleMetadata(BlockingProfile.MiddleEast, "gen_ow", 1, 1, RuleDirection.Outbound);
        firewall.ManagedRules.Add(new InstalledRuleInfo(
            Name: "GameServerBlocker - Overwatch - Block Middle East - Outbound - gen_ow - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"C:\Games\Overwatch\_retail_\Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16",
            Enabled: true,
            Description: owMeta.Format(),
            Metadata: owMeta));

        var deadlockFeed = new CloudFeed("dl1", "2026-10-10", DateTimeOffset.UtcNow, new List<CloudPrefix>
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

        Assert.Equal(2, vm.GameStatuses.Count);

        var owStatus = vm.GameStatuses.First(g => g.GameId == "overwatch");
        Assert.Equal("Overwatch 2", owStatus.DisplayName);
        Assert.Equal("Block Middle East", owStatus.FilterText);
        Assert.Equal("1 Active", owStatus.FirewallRulesText);
        Assert.Equal(1, owStatus.ActiveRuleCount);
        Assert.True(owStatus.HasActiveRules);
        Assert.Equal("Up to date (2 servers)", owStatus.ServerListText);

        var dlStatus = vm.GameStatuses.First(g => g.GameId == "deadlock");
        Assert.Equal("Deadlock", dlStatus.DisplayName);
        Assert.Equal("Allow All Servers", dlStatus.FilterText);
        Assert.Equal("None", dlStatus.FirewallRulesText);
        Assert.Equal(0, dlStatus.ActiveRuleCount);
        Assert.False(dlStatus.HasActiveRules);
        Assert.Equal("Up to date (1 server)", dlStatus.ServerListText);

        // Verify SelectedGameStatus defaults to selected game and switches dynamically
        Assert.NotNull(vm.SelectedGameStatus);
        Assert.Equal("Overwatch 2", vm.SelectedGameStatus.DisplayName);
        Assert.Equal("Block Middle East", vm.SelectedGameStatus.FilterText);

        vm.SetSelectedGame("deadlock");
        Assert.NotNull(vm.SelectedGameStatus);
        Assert.Equal("Deadlock", vm.SelectedGameStatus.DisplayName);
        Assert.Equal("Allow All Servers", vm.SelectedGameStatus.FilterText);
        Assert.Equal("None", vm.SelectedGameStatus.FirewallRulesText);
    }

    [Fact]
    public async Task LoadDiagnosticsAsync_PopulatesPerGameStatus_WhenBothGamesHaveActiveRules()
    {
        var firewall = new FakeFirewallService();
        var cloud = new FakeCloudDataService
        {
            LatestFeed = new CloudFeed("ow1", "2026-10-10", DateTimeOffset.UtcNow, new List<CloudPrefix>
            {
                new(IPNetwork.Parse("34.166.0.0/16"), "me-central1", "Google", false)
            })
        };
        var owLocator = new FakeOverwatchLocator();

        // Overwatch rule: Asia
        var owMeta = new FirewallRuleMetadata(BlockingProfile.Asia, "gen_ow2", 1, 1, RuleDirection.Outbound);
        firewall.ManagedRules.Add(new InstalledRuleInfo(
            Name: "GameServerBlocker - Overwatch - Block Asia - Outbound - gen_ow2 - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"C:\Games\Overwatch\_retail_\Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16",
            Enabled: true,
            Description: owMeta.Format(),
            Metadata: owMeta));

        // Deadlock rule: Europe Only
        var dlMeta = new FirewallRuleMetadata(BlockingProfile.OutsideEurope, "gen_dl", 1, 1, RuleDirection.Outbound);
        firewall.ManagedRules.Add(new InstalledRuleInfo(
            Name: "GameServerBlocker - Deadlock - Europe Only - Outbound - gen_dl - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"D:\Steam\steamapps\common\Deadlock\game\bin\win64\project8.exe",
            RemoteAddressesString: "155.133.248.0/24",
            Enabled: true,
            Description: dlMeta.Format(),
            Metadata: dlMeta));

        var deadlockFeed = new CloudFeed("dl1", "2026-10-10", DateTimeOffset.UtcNow, new List<CloudPrefix>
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

        var owStatus = vm.GameStatuses.First(g => g.GameId == "overwatch");
        Assert.Equal("Block Asia", owStatus.FilterText);
        Assert.Equal("1 Active", owStatus.FirewallRulesText);
        Assert.True(owStatus.HasActiveRules);

        var dlStatus = vm.GameStatuses.First(g => g.GameId == "deadlock");
        Assert.Equal("Europe Only", dlStatus.FilterText);
        Assert.Equal("1 Active", dlStatus.FirewallRulesText);
        Assert.True(dlStatus.HasActiveRules);
    }

    [Fact]
    public void RuleBelongsToGame_MatchesDeadByDaylightShippingBinaryAndLauncher()
    {
        var meta = new FirewallRuleMetadata(BlockingProfile.Europe, "gen1", 1, 1, RuleDirection.Outbound);
        var ruleShipping = new InstalledRuleInfo(
            Name: "GameServerBlocker - Dead by Daylight - Block Europe - Outbound - gen1 - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"C:\Games\DeadByDaylight\DeadByDaylight\Binaries\Win64\DeadByDaylight-Win64-Shipping.exe",
            RemoteAddressesString: "52.0.0.0/16",
            Enabled: true,
            Description: meta.Format(),
            Metadata: meta);

        var ruleLauncher = new InstalledRuleInfo(
            Name: "GameServerBlocker - Dead by Daylight - Block Europe - Outbound - gen1 - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"C:\Games\DeadByDaylight\DeadByDaylight.exe",
            RemoteAddressesString: "52.0.0.0/16",
            Enabled: true,
            Description: meta.Format(),
            Metadata: meta);

        // When game definition expects DeadByDaylight-Win64-Shipping.exe
        Assert.True(DiagnosticsViewModel.RuleBelongsToGame(ruleShipping, "deadbydaylight", "Dead by Daylight", "DeadByDaylight-Win64-Shipping.exe", null));
        Assert.True(DiagnosticsViewModel.RuleBelongsToGame(ruleLauncher, "deadbydaylight", "Dead by Daylight", "DeadByDaylight-Win64-Shipping.exe", null));

        var ruleEpic = new InstalledRuleInfo(
            Name: "GameServerBlocker - Dead by Daylight - Block Europe - Outbound - gen1 - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"E:\Epic Games\DeadByDaylight\DeadByDaylight\Binaries\EGS\DeadByDaylight-EGS-Shipping.exe",
            RemoteAddressesString: "52.0.0.0/16",
            Enabled: true,
            Description: meta.Format(),
            Metadata: meta);
        Assert.True(DiagnosticsViewModel.RuleBelongsToGame(ruleEpic, "deadbydaylight", "Dead by Daylight", "DeadByDaylight-Win64-Shipping.exe", null));
    }

    [Fact]
    public void StartWithWindows_WhenStartupServiceFails_RevertsToggleAndDoesNotPersist()
    {
        var firewall = new FakeFirewallService();
        var cloud = new FakeCloudDataService();
        var owLocator = new FakeOverwatchLocator();
        var startup = new FailingStartupService();
        var settings = new FakeSettingsService();

        var vm = new DiagnosticsViewModel(
            firewall,
            cloud,
            owLocator,
            gameRegistry: null,
            startupService: startup,
            settingsService: settings);

        vm.StartWithWindows = true;

        Assert.False(vm.StartWithWindows);
        Assert.False(settings.Current.StartWithWindows);
    }

    private sealed class FailingStartupService : IStartupService
    {
        public bool IsStartWithWindowsEnabled() => false;
        public bool SetStartWithWindows(bool enabled, bool startMinimized = true) => false;
    }

    private sealed class FakeAppUpdateService : IAppUpdateService
    {
        public Func<Version, Task<AppUpdateCheckResult>>? Handler { get; set; }

        public Task<AppUpdateCheckResult> CheckForUpdateAsync(Version currentVersion, CancellationToken cancellationToken = default) =>
            Handler != null
                ? Handler(currentVersion)
                : Task.FromResult(new AppUpdateCheckResult(AppUpdateStatus.UpToDate, "v1.1.0", "v1.1.0", UserMessage: "You're up to date (v1.1.0)."));
    }

    [Fact]
    public void RuleBelongsToGame_MatchesCounterStrike2Executable()
    {
        var meta = new FirewallRuleMetadata(BlockingProfile.MiddleEast, "gen1", 1, 1, RuleDirection.Outbound);
        var rule = new InstalledRuleInfo(
            Name: "GameServerBlocker - Counter-Strike 2 - Block ME - Outbound - gen1 - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe",
            RemoteAddressesString: "185.25.183.163/32",
            Enabled: true,
            Description: meta.Format(),
            Metadata: meta);

        Assert.True(DiagnosticsViewModel.RuleBelongsToGame(rule, "cs2", "Counter-Strike 2", "cs2.exe", null));
        Assert.False(DiagnosticsViewModel.RuleBelongsToGame(rule, "deadlock", "Deadlock", "project8.exe", null));
    }

    [Fact]
    public async Task CheckForUpdatesAsync_WhenServiceThrowsUnexpectedException_HandlesSafelyWithoutCrashing()
    {
        var updateService = new FakeAppUpdateService
        {
            Handler = _ => throw new InvalidOperationException("Simulated network stack failure")
        };

        var vm = new DiagnosticsViewModel(
            new FakeFirewallService(),
            new FakeCloudDataService(),
            new FakeOverwatchLocator(),
            appUpdateService: updateService,
            gameRegistry: null,
            startupService: null,
            settingsService: null,
            clipboardService: null);

        await vm.CheckForUpdatesAsync();

        Assert.False(vm.IsCheckingForUpdates);
        Assert.False(vm.IsUpdateAvailable);
        Assert.Contains("Couldn't check for updates", vm.UpdateStatusText);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_WhenUpdateAvailable_ExposesDownloadLinkAndMessage()
    {
        var updateService = new FakeAppUpdateService
        {
            Handler = _ => Task.FromResult(new AppUpdateCheckResult(
                AppUpdateStatus.UpdateAvailable,
                "v1.1.0",
                "v1.3.0",
                "https://github.com/TALALxA/GameServerBlocker/releases/tag/v1.3.0",
                "Update available: v1.3.0"))
        };

        var vm = new DiagnosticsViewModel(
            new FakeFirewallService(),
            new FakeCloudDataService(),
            new FakeOverwatchLocator(),
            gameRegistry: null,
            startupService: null,
            settingsService: null,
            clipboardService: null,
            logger: null,
            appUpdateService: updateService);

        await vm.CheckForUpdatesAsync();

        Assert.True(vm.IsUpdateAvailable);
        Assert.Equal("Update available: v1.3.0", vm.UpdateStatusText);
        Assert.Equal("https://github.com/TALALxA/GameServerBlocker/releases/tag/v1.3.0", vm.UpdateReleaseUrl);
    }

    private sealed class EnabledThenFailingStartupService : IStartupService
    {
        public bool IsStartWithWindowsEnabled() => true;
        public bool SetStartWithWindows(bool enabled, bool startMinimized = true) => false;
    }

    [Fact]
    public void StartMinimized_WhenStartupServiceFails_RevertsToggleAndDoesNotPersist()
    {
        var settings = new FakeSettingsService { Current = new AppSettings { StartWithWindows = true, StartMinimized = true } };
        var vm = new DiagnosticsViewModel(
            new FakeFirewallService(),
            new FakeCloudDataService(),
            new FakeOverwatchLocator(),
            gameRegistry: null,
            startupService: new EnabledThenFailingStartupService(),
            settingsService: settings);

        vm.StartMinimized = false;

        Assert.True(vm.StartMinimized);
        Assert.True(settings.Current.StartMinimized);
    }
}

