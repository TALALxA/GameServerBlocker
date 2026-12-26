using System.Net;
using Microsoft.Extensions.Logging;
using GameServerBlocker.App.Services;
using GameServerBlocker.App.ViewModels;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Firewall;
using Xunit;

namespace GameServerBlocker.Core.Tests.ViewModels;

public class MainViewModelTests
{
    private class FakeFirewallService : IFirewallService
    {
        public BlockingProfile ActiveProfile { get; set; } = BlockingProfile.AllowAll;
        public List<InstalledRuleInfo> ManagedRules { get; set; } = new();
        public FirewallApplyResult? ApplyResultToReturn { get; set; }
        public bool ReconcileCalled { get; private set; }

        public BlockingProfile? LastAppliedProfile { get; private set; }
        public IReadOnlyList<CloudPrefix>? LastAppliedPrefixes { get; private set; }
        public string? LastAppliedExePath { get; private set; }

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

        public Task<FirewallApplyResult> ApplyProfileAsync(
            BlockingProfile profile,
            IReadOnlyList<CloudPrefix> targetPrefixes,
            string gameExecutablePath,
            CancellationToken cancellationToken = default)
        {
            LastAppliedProfile = profile;
            LastAppliedPrefixes = targetPrefixes;
            LastAppliedExePath = gameExecutablePath;

            if (ApplyResultToReturn != null)
                return Task.FromResult(ApplyResultToReturn);

            ActiveProfile = profile;
            return Task.FromResult(new FirewallApplyResult(true, profile, 2, 0, "Rules applied successfully."));
        }

        public Task<FirewallApplyResult> AllowAllServersAsync(CancellationToken cancellationToken = default) =>
            AllowAllServersAsync(null, cancellationToken);

        public Task<FirewallApplyResult> AllowAllServersAsync(string? programPath, CancellationToken cancellationToken = default)
        {
            LastAppliedProfile = BlockingProfile.AllowAll;

            if (ApplyResultToReturn != null)
                return Task.FromResult(ApplyResultToReturn);

            ActiveProfile = BlockingProfile.AllowAll;
            return Task.FromResult(new FirewallApplyResult(true, BlockingProfile.AllowAll, 0, 2, "All rules removed."));
        }

        public Task ReconcileStartupStateAsync(CancellationToken cancellationToken = default)
        {
            ReconcileCalled = true;
            return Task.CompletedTask;
        }
    }

    private class FakeOverwatchLocator : IOverwatchLocator
    {
        public List<OverwatchInstallation> Installations { get; set; } = new();
        public Func<string?, bool>? ValidateFunc { get; set; }

        public Task<IReadOnlyList<OverwatchInstallation>> DetectInstallationsAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<OverwatchInstallation>>(Installations);
        }

        public bool ValidatePath(string? path)
        {
            return ValidateFunc?.Invoke(path) ?? !string.IsNullOrWhiteSpace(path);
        }
    }

    private class FakeCloudDataService : ICloudDataService
    {
        public string FeedName { get; set; } = "Google Cloud Platform";
        public Dictionary<BlockingProfile, IReadOnlyList<CloudPrefix>> ProfilePrefixes { get; set; } = new();
        public Exception? ExceptionToThrow { get; set; }
        public CloudFeed? LatestFeed { get; set; }

        public Task<IReadOnlyList<CloudPrefix>> GetPrefixesAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
        {
            if (ExceptionToThrow != null) throw ExceptionToThrow;
            return Task.FromResult<IReadOnlyList<CloudPrefix>>(Array.Empty<CloudPrefix>());
        }

        public Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(BlockingProfile profile, CancellationToken cancellationToken = default)
        {
            if (ExceptionToThrow != null) throw ExceptionToThrow;
            return Task.FromResult(ProfilePrefixes.GetValueOrDefault(profile, Array.Empty<CloudPrefix>()));
        }
    }

    private class FakeSettingsService : ISettingsService
    {
        public AppSettings Current { get; set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Current);
        }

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

    private class FakeFileDialogService : IFileDialogService
    {
        public string? PathToReturn { get; set; }

        public string? BrowseForGameExecutable(string gameDisplayName, string primaryExecutableName) => PathToReturn;
    }

    private class FakeDiagnosticsDialogService : IDiagnosticsDialogService
    {
        public bool ShowCalled { get; private set; }
        public void ShowDiagnosticsDialog() => ShowCalled = true;
    }

    private class FakeGameProcessDetector : IGameProcessDetector
    {
        public bool IsRunning { get; set; }
        public Func<string, bool>? IsRunningFunc { get; set; }

        public bool IsGameRunning(string gameId)
        {
            return IsRunningFunc?.Invoke(gameId) ?? IsRunning;
        }
    }

    private (MainViewModel Vm, FakeFirewallService Firewall, FakeOverwatchLocator Locator, FakeCloudDataService Cloud, FakeSettingsService Settings, FakeFileDialogService Dialog) CreateSut(
        FakeDiagnosticsDialogService? diagnostics = null,
        FakeGameProcessDetector? processDetector = null,
        ILogger<MainViewModel>? logger = null,
        IAppUpdateService? appUpdateService = null)
    {
        var firewall = new FakeFirewallService();
        var locator = new FakeOverwatchLocator();
        var cloud = new FakeCloudDataService();
        var settings = new FakeSettingsService();
        var dialog = new FakeFileDialogService();
        diagnostics ??= new FakeDiagnosticsDialogService();

        var deadlockData = new GameServerBlocker.Infrastructure.Services.DeadlockSdrDataService();
        var deadlockLocator = new GameServerBlocker.Infrastructure.Locators.DeadlockLocator(settings);
        var dbdData = new GameServerBlocker.Infrastructure.Services.DeadByDaylightAwsDataService();
        var dbdLocator = new GameServerBlocker.Infrastructure.Locators.DeadByDaylightLocator(settings);
        var cs2Data = new GameServerBlocker.Infrastructure.Services.CounterStrike2SdrDataService();
        var cs2Locator = new GameServerBlocker.Infrastructure.Locators.CounterStrike2Locator(settings);
        var registry = new GameServerBlocker.Infrastructure.Services.GameRegistry(cloud, locator, deadlockData, deadlockLocator, dbdData, dbdLocator, cs2Data, cs2Locator);

        var diagVm = new DiagnosticsViewModel(firewall, cloud, locator, registry, null, settings, null, null, appUpdateService);
        var vm = new MainViewModel(firewall, registry, settings, dialog, diagnostics, diagVm, processDetector, logger, appUpdateService);
        return (vm, firewall, locator, cloud, settings, dialog);
    }

    [Fact]
    public async Task SelectGameAsync_SwitchingGame_DoesNotLogSwitchNoise()
    {
        var logger = new TestLogger<MainViewModel>();
        var (vm, _, _, _, settings, _) = CreateSut(logger: logger);
        await vm.InitializeAsync();

        await vm.SelectGameAsync("deadlock");
        await vm.SelectGameAsync("deadlock");

        Assert.Equal("deadlock", settings.Current.SelectedGameId);
        Assert.DoesNotContain(logger.Messages, m => m.Contains("Switched to"));
        Assert.DoesNotContain(logger.Messages, m => m.Contains("Settings updated"));
    }

    [Fact]
    public async Task BrowseGameExecutableAsync_ValidPath_LogsGameLocationChange()
    {
        var logger = new TestLogger<MainViewModel>();
        var (vm, _, _, _, _, dialog) = CreateSut(logger: logger);
        dialog.PathToReturn = @"C:\Games\Overwatch\_retail_\Overwatch.exe";

        await vm.BrowseGameExecutableAsync();

        Assert.Contains(logger.Messages, m => m == @"Game location for Overwatch 2 set to C:\Games\Overwatch\_retail_\Overwatch.exe.");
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
    public async Task InitializeAsync_DetectsActiveProfileFromFirewall_UpdatesCardsAndSelection()
    {
        var (vm, firewall, locator, _, _, _) = CreateSut();
        firewall.ActiveProfile = BlockingProfile.MiddleEast;
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));

        await vm.InitializeAsync();

        Assert.True(firewall.ReconcileCalled);
        Assert.Equal(BlockingProfile.MiddleEast, vm.ActiveProfile);
        Assert.Equal(BlockingProfile.MiddleEast, vm.SelectedProfile);
        Assert.True(vm.IsGameReady);
        Assert.Equal(@"C:\Games\Overwatch\_retail_\Overwatch.exe", vm.GameExecutablePath);

        // Verify card states
        var meCard = vm.ProfileCards.First(c => c.Profile == BlockingProfile.MiddleEast);
        Assert.True(meCard.IsActive);
        Assert.True(meCard.IsSelected);

        var allowAllCard = vm.ProfileCards.First(c => c.Profile == BlockingProfile.AllowAll);
        Assert.False(allowAllCard.IsActive);
        Assert.False(allowAllCard.IsSelected);

        // Apply button must be disabled since Selected == Active
        Assert.False(vm.CanApplySettings());
    }

    [Fact]
    public void CanApplySettings_SelectedEqualsActive_ReturnsFalse()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        vm.ActiveProfile = BlockingProfile.AllowAll;
        vm.SelectedProfile = BlockingProfile.AllowAll;
        vm.IsGameReady = true;

        Assert.False(vm.CanApplySettings());
    }

    [Fact]
    public void CanApplySettings_SelectedDiffersFromActive_OverwatchReady_ReturnsTrue()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        vm.ActiveProfile = BlockingProfile.AllowAll;
        vm.SelectedProfile = BlockingProfile.MiddleEast;
        vm.IsGameReady = true;

        Assert.True(vm.CanApplySettings());
    }

    [Fact]
    public void CanApplySettings_SelectedDiffersFromActive_OverwatchNotReady_AllowsAllowAllOnly()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        vm.ActiveProfile = BlockingProfile.MiddleEast;
        vm.IsGameReady = false;

        // Target is AllowAll (clearing rules) -> allowed even if Overwatch not found
        vm.SelectedProfile = BlockingProfile.AllowAll;
        Assert.True(vm.CanApplySettings());

        // Target is Asia (blocking) -> disallowed when Overwatch not ready
        vm.SelectedProfile = BlockingProfile.Asia;
        Assert.False(vm.CanApplySettings());
    }

    [Fact]
    public void CanApplySettings_WhenBusy_ReturnsFalse()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        vm.ActiveProfile = BlockingProfile.AllowAll;
        vm.SelectedProfile = BlockingProfile.MiddleEast;
        vm.IsGameReady = true;
        vm.IsBusy = true;

        Assert.False(vm.CanApplySettings());
    }

    [Fact]
    public async Task ApplySettingsAsync_ToBlockingProfile_Success_UpdatesActiveProfileAndShowsStatusMessage()
    {
        var (vm, firewall, locator, cloud, settings, _) = CreateSut();
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        var samplePrefix = new CloudPrefix(IPNetwork.Parse("34.166.0.0/16"), "me-central1", "Google Cloud", false);
        cloud.ProfilePrefixes[BlockingProfile.MiddleEast] = new[] { samplePrefix };

        // Select Middle East card
        var meCard = vm.ProfileCards.First(c => c.Profile == BlockingProfile.MiddleEast);
        vm.SelectProfile(meCard);

        Assert.True(vm.CanApplySettings());
        await vm.ApplySettingsAsync();

        Assert.Equal(BlockingProfile.MiddleEast, vm.ActiveProfile);
        Assert.Equal(BlockingProfile.MiddleEast, firewall.LastAppliedProfile);
        Assert.Equal(@"C:\Games\Overwatch\_retail_\Overwatch.exe", firewall.LastAppliedExePath);
        Assert.True(meCard.IsActive);
        Assert.True(vm.HasStatusMessage);
        Assert.Contains("Middle East", vm.StatusMessage);
        Assert.False(vm.HasErrorMessage);
        Assert.False(vm.IsBusy);
        Assert.False(vm.CanApplySettings()); // now disabled because active == selected
    }

    [Fact]
    public async Task ApplySettingsAsync_ToAllowAll_Success_ClearsActiveBlocks()
    {
        var (vm, firewall, locator, _, _, _) = CreateSut();
        firewall.ActiveProfile = BlockingProfile.MiddleEast;
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        // Select Allow All
        var allowAllCard = vm.ProfileCards.First(c => c.Profile == BlockingProfile.AllowAll);
        vm.SelectProfile(allowAllCard);

        await vm.ApplySettingsAsync();

        Assert.Equal(BlockingProfile.AllowAll, vm.ActiveProfile);
        Assert.True(allowAllCard.IsActive);
        Assert.True(vm.HasStatusMessage);
        Assert.Contains("All servers are allowed", vm.StatusMessage);
    }

    [Fact]
    public async Task ApplySettingsAsync_WhenUacDenied_DisplaysUserFriendlyErrorMessageAndPreservesActiveState()
    {
        var (vm, firewall, locator, cloud, _, _) = CreateSut();
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        var samplePrefix = new CloudPrefix(IPNetwork.Parse("34.166.0.0/16"), "me-central1", "Google Cloud", false);
        cloud.ProfilePrefixes[BlockingProfile.MiddleEast] = new[] { samplePrefix };

        // Configure UAC denial result
        firewall.ApplyResultToReturn = new FirewallApplyResult(
            Success: false,
            ActiveProfile: BlockingProfile.AllowAll,
            RulesCreated: 0,
            RulesDeleted: 0,
            Message: "Permission was not granted. No changes were made.",
            RequiresElevation: true);

        var meCard = vm.ProfileCards.First(c => c.Profile == BlockingProfile.MiddleEast);
        vm.SelectProfile(meCard);

        await vm.ApplySettingsAsync();

        Assert.True(vm.HasErrorMessage);
        Assert.Equal("Permission was not granted. No changes were made.", vm.ErrorMessage);
        Assert.Equal(BlockingProfile.AllowAll, vm.ActiveProfile); // Preserved previous state
        Assert.False(meCard.IsActive);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task ApplySettingsAsync_WhenCloudDataFails_DisplaysNetworkErrorMessage()
    {
        var (vm, _, locator, cloud, _, _) = CreateSut();
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        cloud.ExceptionToThrow = new HttpRequestException("Network unreachable");

        var asiaCard = vm.ProfileCards.First(c => c.Profile == BlockingProfile.Asia);
        vm.SelectProfile(asiaCard);

        await vm.ApplySettingsAsync();

        Assert.True(vm.HasErrorMessage);
        Assert.Contains("Couldn't update server information", vm.ErrorMessage);
        Assert.Equal(BlockingProfile.AllowAll, vm.ActiveProfile);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task CheckStalenessAsync_WhenActiveIsAllowAll_ReturnsNotStale()
    {
        var (vm, firewall, _, _, _, _) = CreateSut();
        firewall.ActiveProfile = BlockingProfile.AllowAll;
        await vm.InitializeAsync();

        await vm.CheckStalenessAsync();

        Assert.False(vm.IsStale);
        Assert.Null(vm.StalenessBannerText);
    }

    [Fact]
    public async Task CheckStalenessAsync_WhenFeedHasNewAddresses_TriggersStalenessBanner()
    {
        var (vm, firewall, locator, cloud, _, _) = CreateSut();
        firewall.ActiveProfile = BlockingProfile.MiddleEast;
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));

        // Current active rule in firewall has 34.166.0.0/16
        firewall.ManagedRules.Add(new InstalledRuleInfo(
            Name: "GameServerBlocker - MiddleEast - Outbound - g1 - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"C:\Games\Overwatch\_retail_\Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16",
            Enabled: true,
            Description: "[gsb:v1;profile=MiddleEast;gen=g1;chunk=1/1;dir=Out]",
            Metadata: new FirewallRuleMetadata(BlockingProfile.MiddleEast, "g1", 1, 1, RuleDirection.Outbound)));

        // Cloud feed has updated and published an additional prefix
        cloud.ProfilePrefixes[BlockingProfile.MiddleEast] = new[]
        {
            new CloudPrefix(IPNetwork.Parse("34.166.0.0/16"), "me-central1", "Google Cloud", false),
            new CloudPrefix(IPNetwork.Parse("35.200.0.0/16"), "me-west1", "Google Cloud", false)
        };

        await vm.InitializeAsync();
        await vm.CheckStalenessAsync();

        Assert.True(vm.IsStale);
        Assert.Equal("Server information has updated.", vm.StalenessBannerText);

        // Updating stale settings should re-apply and clear staleness
        await vm.UpdateStaleSettingsAsync();
        Assert.False(vm.IsStale);
        Assert.Null(vm.StalenessBannerText);
    }

    [Fact]
    public async Task CheckStalenessAsync_WhenRulesMatchFeedExactly_ReturnsNotStale()
    {
        var (vm, firewall, locator, cloud, _, _) = CreateSut();
        firewall.ActiveProfile = BlockingProfile.MiddleEast;
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));

        firewall.ManagedRules.Add(new InstalledRuleInfo(
            Name: "GameServerBlocker - MiddleEast - Outbound - g1 - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"C:\Games\Overwatch\_retail_\Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16",
            Enabled: true,
            Description: "[gsb:v1;profile=MiddleEast;gen=g1;chunk=1/1;dir=Out]",
            Metadata: new FirewallRuleMetadata(BlockingProfile.MiddleEast, "g1", 1, 1, RuleDirection.Outbound)));

        cloud.ProfilePrefixes[BlockingProfile.MiddleEast] = new[]
        {
            new CloudPrefix(IPNetwork.Parse("34.166.0.0/16"), "me-central1", "Google Cloud", false)
        };

        await vm.InitializeAsync();
        await vm.CheckStalenessAsync();

        Assert.False(vm.IsStale);
        Assert.Null(vm.StalenessBannerText);
    }

    [Fact]
    public async Task BrowseGameExecutableAsync_WithValidPath_UpdatesReadyStatusAndPath()
    {
        var (vm, _, locator, _, _, dialog) = CreateSut();
        dialog.PathToReturn = @"D:\Blizzard\Overwatch\_retail_\Overwatch.exe";
        locator.ValidateFunc = path => path == @"D:\Blizzard\Overwatch\_retail_\Overwatch.exe";

        await vm.BrowseGameExecutableAsync();

        Assert.True(vm.IsGameReady);
        Assert.Equal(@"D:\Blizzard\Overwatch\_retail_\Overwatch.exe", vm.GameExecutablePath);
        Assert.Equal("Overwatch: Ready", vm.GameStatusText);
        Assert.False(vm.HasErrorMessage);
    }

    [Fact]
    public async Task BrowseGameExecutableAsync_WithInvalidPath_ShowsErrorMessage()
    {
        var (vm, _, locator, _, _, dialog) = CreateSut();
        dialog.PathToReturn = @"C:\Windows\notepad.exe";
        locator.ValidateFunc = path => false;

        await vm.BrowseGameExecutableAsync();

        Assert.False(vm.IsGameReady);
        Assert.True(vm.HasErrorMessage);
        Assert.Equal("The selected file is not a valid Overwatch executable.", vm.ErrorMessage);
    }

    [Fact]
    public async Task BrowseGameExecutableAsync_WhenCancelled_LeavesStateUnchanged()
    {
        var (vm, _, _, _, _, dialog) = CreateSut();
        dialog.PathToReturn = null; // User clicked Cancel

        await vm.BrowseGameExecutableAsync();

        Assert.False(vm.IsGameReady);
        Assert.False(vm.HasErrorMessage);
    }

    [Fact]
    public void OpenDiagnostics_InvokesDiagnosticsDialogService()
    {
        var diagnostics = new FakeDiagnosticsDialogService();
        var (vm, _, _, _, _, _) = CreateSut(diagnostics);

        vm.OpenDiagnostics();

        Assert.True(diagnostics.ShowCalled);
        Assert.True(vm.IsSettingsViewActive);
    }

    [Fact]
    public void CloseSettings_DeactivatesSettingsView()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        vm.OpenDiagnostics();
        Assert.True(vm.IsSettingsViewActive);

        vm.CloseSettings();

        Assert.False(vm.IsSettingsViewActive);
    }

    [Fact]
    public void ToggleSettings_SwitchesBetweenViews()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        Assert.False(vm.IsSettingsViewActive);

        vm.ToggleSettings();
        Assert.True(vm.IsSettingsViewActive);

        vm.ToggleSettings();
        Assert.False(vm.IsSettingsViewActive);
    }

    [Fact]
    public async Task SelectGame_WhenInSettings_KeepsSettingsActiveAndUpdatesDiagnostics()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        vm.OpenDiagnostics();
        Assert.True(vm.IsSettingsViewActive);

        await vm.SelectGameAsync("deadlock");

        Assert.True(vm.IsSettingsViewActive);
        Assert.Equal("deadlock", vm.SelectedGameId);
        Assert.Equal("deadlock", vm.Diagnostics?.SelectedGameId);
    }

    [Fact]
    public void ProfileCards_ContainsNoTechnicalJargon_AndHasCorrectDescriptions()
    {
        var (vm, _, _, _, _, _) = CreateSut();

        Assert.Equal(10, vm.ProfileCards.Count);

        var allowAll = vm.ProfileCards.First(c => c.Profile == BlockingProfile.AllowAll);
        Assert.Equal("Allow All Servers", allowAll.Title);
        Assert.Equal("No regions blocked (default matchmaking)", allowAll.Subtitle);

        var me = vm.ProfileCards.First(c => c.Profile == BlockingProfile.MiddleEast);
        Assert.Equal("Block Middle East", me.Title);
        Assert.Equal("Prevents matchmaking on Middle East servers", me.Subtitle);
        Assert.DoesNotContain("me-*", me.Subtitle);

        var asia = vm.ProfileCards.First(c => c.Profile == BlockingProfile.Asia);
        Assert.Equal("Block Asia", asia.Title);
        Assert.Equal("Prevents matchmaking on Asia servers", asia.Subtitle);
        Assert.DoesNotContain("asia-*", asia.Subtitle);
        Assert.DoesNotContain("Australia", asia.Subtitle, StringComparison.OrdinalIgnoreCase);

        var eu = vm.ProfileCards.First(c => c.Profile == BlockingProfile.Europe);
        Assert.Equal("Block Europe", eu.Title);
        Assert.Equal("Prevents matchmaking on Europe servers", eu.Subtitle);

        var na = vm.ProfileCards.First(c => c.Profile == BlockingProfile.NorthAmerica);
        Assert.Equal("Block North America", na.Title);
        Assert.Equal("Prevents matchmaking on North America servers", na.Subtitle);

        var sa = vm.ProfileCards.First(c => c.Profile == BlockingProfile.SouthAmerica);
        Assert.Equal("Block South America", sa.Title);
        Assert.Equal("Prevents matchmaking on South America servers", sa.Subtitle);

        var oce = vm.ProfileCards.First(c => c.Profile == BlockingProfile.Oceania);
        Assert.Equal("Block Oceania", oce.Title);
        Assert.Equal("Prevents matchmaking on Oceania servers", oce.Subtitle);

        var outsideEu = vm.ProfileCards.First(c => c.Profile == BlockingProfile.OutsideEurope);
        Assert.Equal("Europe Only", outsideEu.Title);
        Assert.Equal("Blocks other regions to force EU matches", outsideEu.Subtitle);
        Assert.DoesNotContain("regex", outsideEu.Subtitle, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("europe-*", outsideEu.Subtitle, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SelectGameAsync_SwitchesFromOverwatchToDeadlock_UpdatesStateAndCards()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        Assert.Equal("overwatch", vm.SelectedGameId);
        Assert.True(vm.IsOverwatchSelected);
        Assert.False(vm.IsDeadlockSelected);

        await vm.SelectGameAsync("deadlock");

        Assert.Equal("deadlock", vm.SelectedGameId);
        Assert.False(vm.IsOverwatchSelected);
        Assert.True(vm.IsDeadlockSelected);
        Assert.Equal("Deadlock", vm.GameDisplayName);
        Assert.Equal(10, vm.ProfileCards.Count);

        foreach (var card in vm.ProfileCards)
        {
            Assert.DoesNotContain("SDR", card.Title, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SDR", card.Subtitle, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TitleBarFirewallStatus_UpdatesWhenActiveProfileChanges()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        Assert.False(vm.IsFirewallActive);
        Assert.Equal("All Allowed", vm.FirewallStatusText);
        Assert.Contains("All server regions allowed", vm.FirewallStatusTooltip);

        vm.ActiveProfile = BlockingProfile.MiddleEast;
        Assert.True(vm.IsFirewallActive);
        Assert.Equal("Middle East Blocked", vm.FirewallStatusText);
        Assert.Contains("Middle East servers blocked", vm.FirewallStatusTooltip);

        vm.ActiveProfile = BlockingProfile.Asia;
        Assert.True(vm.IsFirewallActive);
        Assert.Equal("Asia Blocked", vm.FirewallStatusText);

        vm.ActiveProfile = BlockingProfile.Europe;
        Assert.True(vm.IsFirewallActive);
        Assert.Equal("Europe Blocked", vm.FirewallStatusText);
        Assert.Contains("Europe servers blocked", vm.FirewallStatusTooltip);

        vm.ActiveProfile = BlockingProfile.OutsideEurope;
        Assert.True(vm.IsFirewallActive);
        Assert.Equal("Europe Only", vm.FirewallStatusText);

        vm.ActiveProfile = BlockingProfile.OutsideMiddleEast;
        Assert.True(vm.IsFirewallActive);
        Assert.Equal("Middle East Only", vm.FirewallStatusText);

        vm.ActiveProfile = BlockingProfile.OutsideAsia;
        Assert.True(vm.IsFirewallActive);
        Assert.Equal("Asia Only", vm.FirewallStatusText);
    }

    [Fact]
    public void SelectFilterMode_AndDropdownChanges_UpdatesSelectedProfileCorrectly()
    {
        var (vm, _, _, _, _, _) = CreateSut();

        // Mode 1: AllowAll
        vm.SelectFilterMode("AllowAll");
        Assert.Equal(ServerFilterMode.AllowAll, vm.SelectedFilterMode);
        Assert.Equal(BlockingProfile.AllowAll, vm.SelectedProfile);
        Assert.True(vm.IsAllowAllSelected);
        Assert.False(vm.IsBlockRegionSelected);
        Assert.False(vm.IsAllowOnlyRegionSelected);

        // Mode 2: BlockRegion with Middle East
        vm.SelectFilterMode("BlockRegion");
        vm.SelectedBlockRegion = "Middle East";
        Assert.Equal(ServerFilterMode.BlockRegion, vm.SelectedFilterMode);
        Assert.Equal(BlockingProfile.MiddleEast, vm.SelectedProfile);
        Assert.False(vm.IsAllowAllSelected);
        Assert.True(vm.IsBlockRegionSelected);
        Assert.False(vm.IsAllowOnlyRegionSelected);

        // Mode 2: BlockRegion with Asia
        vm.SelectedBlockRegion = "Asia";
        Assert.Equal(BlockingProfile.Asia, vm.SelectedProfile);

        // Mode 2: BlockRegion with Europe
        vm.SelectedBlockRegion = "Europe";
        Assert.Equal(BlockingProfile.Europe, vm.SelectedProfile);

        // Mode 3: AllowOnlyRegion with Europe
        vm.SelectFilterMode("AllowOnlyRegion");
        vm.SelectedAllowOnlyRegion = "Europe";
        Assert.Equal(ServerFilterMode.AllowOnlyRegion, vm.SelectedFilterMode);
        Assert.Equal(BlockingProfile.OutsideEurope, vm.SelectedProfile);
        Assert.False(vm.IsAllowAllSelected);
        Assert.False(vm.IsBlockRegionSelected);
        Assert.True(vm.IsAllowOnlyRegionSelected);

        // Mode 3: AllowOnlyRegion with Middle East
        vm.SelectedAllowOnlyRegion = "Middle East";
        Assert.Equal(BlockingProfile.OutsideMiddleEast, vm.SelectedProfile);

        // Mode 3: AllowOnlyRegion with Asia
        vm.SelectedAllowOnlyRegion = "Asia";
        Assert.Equal(BlockingProfile.OutsideAsia, vm.SelectedProfile);
    }

    [Fact]
    public void ActiveProfile_UpdatesActiveFilterModeAndDropdownRegions()
    {
        var (vm, _, _, _, _, _) = CreateSut();

        vm.ActiveProfile = BlockingProfile.AllowAll;
        Assert.Equal(ServerFilterMode.AllowAll, vm.ActiveFilterMode);
        Assert.True(vm.IsAllowAllActive);
        Assert.False(vm.IsBlockRegionActive);
        Assert.False(vm.IsAllowOnlyRegionActive);

        vm.ActiveProfile = BlockingProfile.MiddleEast;
        Assert.Equal(ServerFilterMode.BlockRegion, vm.ActiveFilterMode);
        Assert.Equal("Middle East", vm.SelectedBlockRegion);
        Assert.True(vm.IsBlockRegionActive);

        vm.ActiveProfile = BlockingProfile.Asia;
        Assert.Equal(ServerFilterMode.BlockRegion, vm.ActiveFilterMode);
        Assert.Equal("Asia", vm.SelectedBlockRegion);
        Assert.True(vm.IsBlockRegionActive);

        vm.ActiveProfile = BlockingProfile.Europe;
        Assert.Equal(ServerFilterMode.BlockRegion, vm.ActiveFilterMode);
        Assert.Equal("Europe", vm.SelectedBlockRegion);
        Assert.True(vm.IsBlockRegionActive);

        vm.ActiveProfile = BlockingProfile.OutsideEurope;
        Assert.Equal(ServerFilterMode.AllowOnlyRegion, vm.ActiveFilterMode);
        Assert.Equal("Europe", vm.SelectedAllowOnlyRegion);
        Assert.True(vm.IsAllowOnlyRegionActive);

        vm.ActiveProfile = BlockingProfile.OutsideMiddleEast;
        Assert.Equal(ServerFilterMode.AllowOnlyRegion, vm.ActiveFilterMode);
        Assert.Equal("Middle East", vm.SelectedAllowOnlyRegion);
        Assert.True(vm.IsAllowOnlyRegionActive);

        vm.ActiveProfile = BlockingProfile.OutsideAsia;
        Assert.Equal(ServerFilterMode.AllowOnlyRegion, vm.ActiveFilterMode);
        Assert.Equal("Asia", vm.SelectedAllowOnlyRegion);
        Assert.True(vm.IsAllowOnlyRegionActive);
    }

    [Fact]
    public void ServerRegions_PopulatesRegionsForOverwatchAndDeadlock()
    {
        var (vm, _, _, _, _, _) = CreateSut();

        Assert.Equal(6, vm.ServerRegions.Count);
        Assert.Equal("Middle East", vm.ServerRegions[0].Name);
        Assert.Equal("Dubai, Doha, Dammam", vm.ServerRegions[0].Locations);
        Assert.Equal("Asia", vm.ServerRegions[1].Name);
        Assert.Contains("Taiwan", vm.ServerRegions[1].Locations);
        Assert.Contains("Hong Kong", vm.ServerRegions[1].Locations);
        Assert.Equal("Europe", vm.ServerRegions[2].Name);
        Assert.Contains("Madrid", vm.ServerRegions[2].Locations);
        Assert.Equal("North America", vm.ServerRegions[3].Name);
        Assert.Contains("Chicago", vm.ServerRegions[3].Locations);
        Assert.Equal("South America", vm.ServerRegions[4].Name);
        Assert.Contains("Sao Paulo", vm.ServerRegions[4].Locations);
        Assert.Equal("Oceania", vm.ServerRegions[5].Name);
        Assert.Contains("Sydney", vm.ServerRegions[5].Locations);

        vm.PopulateServerRegions("deadlock");
        Assert.Equal(6, vm.ServerRegions.Count);
        Assert.Equal("Dubai", vm.ServerRegions[0].Locations);
        Assert.Contains("Hong Kong", vm.ServerRegions[1].Locations);
        Assert.Contains("Mumbai", vm.ServerRegions[1].Locations);
        Assert.Contains("Madrid", vm.ServerRegions[2].Locations);
        Assert.Equal("North America", vm.ServerRegions[3].Name);
        Assert.Contains("Chicago", vm.ServerRegions[3].Locations);
        Assert.Equal("South America", vm.ServerRegions[4].Name);
        Assert.Contains("Sao Paulo", vm.ServerRegions[4].Locations);
        Assert.Equal("Oceania", vm.ServerRegions[5].Name);
        Assert.Equal("Sydney", vm.ServerRegions[5].Locations);
    }

    [Fact]
    public void ServerRegions_TogglingCheckboxes_UpdatesSelectedProfileAndSummaryTexts()
    {
        var (vm, _, _, _, _, _) = CreateSut();

        var me = vm.ServerRegions.First(r => r.Id == "MiddleEast");
        var asia = vm.ServerRegions.First(r => r.Id == "Asia");
        var eu = vm.ServerRegions.First(r => r.Id == "Europe");
        var na = vm.ServerRegions.First(r => r.Id == "NorthAmerica");
        var sa = vm.ServerRegions.First(r => r.Id == "SouthAmerica");
        var oce = vm.ServerRegions.First(r => r.Id == "Oceania");

        Assert.Equal(BlockingProfile.AllowAll, vm.SelectedProfile);
        Assert.Equal("Blocked: None", vm.BlockedRegionsSummaryText);
        Assert.Equal("Matchmaking on: All servers", vm.MatchmakingSummaryText);

        vm.ToggleRegion(me);
        Assert.True(me.IsBlocked);
        Assert.Equal(BlockingProfile.MiddleEast, vm.SelectedProfile);
        Assert.Equal("Blocked: Middle East", vm.BlockedRegionsSummaryText);
        Assert.Equal("Matchmaking on: Asia, Europe, North America, South America, Oceania", vm.MatchmakingSummaryText);

        vm.ToggleRegion(asia);
        Assert.True(asia.IsBlocked);
        Assert.Equal(BlockingProfile.MiddleEast | BlockingProfile.Asia, vm.SelectedProfile);
        Assert.Equal("Blocked: Middle East, Asia", vm.BlockedRegionsSummaryText);
        Assert.Equal("Matchmaking on: Europe, North America, South America, Oceania", vm.MatchmakingSummaryText);

        vm.BlockAllRegions();
        Assert.True(me.IsBlocked);
        Assert.True(asia.IsBlocked);
        Assert.True(eu.IsBlocked);
        Assert.True(na.IsBlocked);
        Assert.True(sa.IsBlocked);
        Assert.True(oce.IsBlocked);
        Assert.Equal(BlockingProfile.AllRegions, vm.SelectedProfile);
        Assert.Equal("Blocked: All regions", vm.BlockedRegionsSummaryText);
        Assert.Equal("Matchmaking on: No servers (all blocked)", vm.MatchmakingSummaryText);

        vm.AllowAllRegions();
        Assert.False(me.IsBlocked);
        Assert.False(asia.IsBlocked);
        Assert.False(eu.IsBlocked);
        Assert.False(na.IsBlocked);
        Assert.False(sa.IsBlocked);
        Assert.False(oce.IsBlocked);
        Assert.Equal(BlockingProfile.AllowAll, vm.SelectedProfile);
        Assert.Equal("Blocked: None", vm.BlockedRegionsSummaryText);
        Assert.Equal("Matchmaking on: All servers", vm.MatchmakingSummaryText);
    }

    [Fact]
    public void ServerRegions_ActiveProfileChanges_SynchronizesRegionStates()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        var me = vm.ServerRegions.First(r => r.Id == "MiddleEast");
        var asia = vm.ServerRegions.First(r => r.Id == "Asia");
        var eu = vm.ServerRegions.First(r => r.Id == "Europe");
        var na = vm.ServerRegions.First(r => r.Id == "NorthAmerica");
        var sa = vm.ServerRegions.First(r => r.Id == "SouthAmerica");
        var oce = vm.ServerRegions.First(r => r.Id == "Oceania");

        vm.ActiveProfile = BlockingProfile.Europe;
        Assert.False(me.IsActive);
        Assert.False(asia.IsActive);
        Assert.True(eu.IsActive);
        Assert.False(na.IsActive);
        Assert.False(sa.IsActive);
        Assert.False(oce.IsActive);

        vm.ActiveProfile = BlockingProfile.NorthAmerica;
        Assert.False(me.IsActive);
        Assert.False(asia.IsActive);
        Assert.False(eu.IsActive);
        Assert.True(na.IsActive);
        Assert.False(sa.IsActive);
        Assert.False(oce.IsActive);

        vm.ActiveProfile = BlockingProfile.SouthAmerica;
        Assert.False(me.IsActive);
        Assert.False(asia.IsActive);
        Assert.False(eu.IsActive);
        Assert.False(na.IsActive);
        Assert.True(sa.IsActive);
        Assert.False(oce.IsActive);

        vm.ActiveProfile = BlockingProfile.Oceania;
        Assert.False(me.IsActive);
        Assert.False(asia.IsActive);
        Assert.False(eu.IsActive);
        Assert.False(na.IsActive);
        Assert.False(sa.IsActive);
        Assert.True(oce.IsActive);

        vm.ActiveProfile = BlockingProfile.OutsideEurope;
        Assert.True(me.IsActive);
        Assert.True(asia.IsActive);
        Assert.False(eu.IsActive);
        Assert.False(na.IsActive);
        Assert.False(sa.IsActive);
        Assert.False(oce.IsActive);

        vm.ActiveProfile = BlockingProfile.AllRegions;
        Assert.True(me.IsActive);
        Assert.True(asia.IsActive);
        Assert.True(eu.IsActive);
        Assert.True(na.IsActive);
        Assert.True(sa.IsActive);
        Assert.True(oce.IsActive);
    }

    [Fact]
    public async Task SelectGameAsync_AtomicallyUpdatesProfileAndRegions_WithoutLeakingPreviousGameState()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        await vm.InitializeAsync();

        // Simulate Overwatch having OutsideEurope active (Asia and Europe blocked, or ME active)
        vm.ActiveProfile = BlockingProfile.OutsideEurope;
        vm.PopulateServerRegions("overwatch");
        Assert.True(vm.ServerRegions.First(r => r.Id == "MiddleEast").IsBlocked);

        // Switch to Deadlock
        await vm.SelectGameAsync("deadlock");

        Assert.Equal("deadlock", vm.SelectedGameId);
        Assert.Equal(BlockingProfile.AllowAll, vm.ActiveProfile);
        Assert.All(vm.ServerRegions, r => Assert.False(r.IsBlocked));
        Assert.Equal("Blocked: None", vm.BlockedRegionsSummaryText);
        Assert.Equal("Matchmaking on: All servers", vm.MatchmakingSummaryText);
    }

    [Fact]
    public async Task CheckGameRunningState_WhenGameRunning_SetsIsGameRunningTrue_AndDisablesCanApplySettings()
    {
        var detector = new FakeGameProcessDetector { IsRunning = true };
        var (vm, _, locator, _, _, _) = CreateSut(processDetector: detector);
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        // When no region change is pending, warning banner should not show
        Assert.True(vm.IsGameRunning);
        Assert.False(vm.ShowGameRunningWarning);

        // Select a different profile so changes are detected
        vm.SelectedProfile = BlockingProfile.MiddleEast;

        Assert.True(vm.IsGameRunning);
        Assert.True(vm.ShowGameRunningWarning);
        Assert.False(vm.CanApplySettings());
        Assert.False(vm.ApplySettingsCommand.CanExecute(null));
        Assert.Equal("Close Overwatch 2 to apply changes.", vm.GameRunningWarningMessage);
        Assert.Equal("Close Overwatch 2 to apply changes.", vm.ApplyButtonTooltip);
    }

    [Fact]
    public async Task ShowGameRunningWarning_OnlyShowsWhenRegionChangeDetected_HidesWhenReverted()
    {
        var detector = new FakeGameProcessDetector { IsRunning = true };
        var (vm, _, locator, _, _, _) = CreateSut(processDetector: detector);
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        // 1. Initial state (no changes): hidden
        Assert.False(vm.ShowGameRunningWarning);

        // 2. Change detected: visible
        vm.SelectedProfile = BlockingProfile.Europe;
        Assert.True(vm.ShowGameRunningWarning);

        // 3. User reverts selection back to active profile: hidden
        vm.SelectedProfile = vm.ActiveProfile;
        Assert.False(vm.ShowGameRunningWarning);
    }

    [Fact]
    public async Task ApplySettingsCommand_WhenGameRunning_AbortsAndDisplaysWarning()
    {
        var detector = new FakeGameProcessDetector { IsRunning = true };
        var (vm, firewall, locator, _, _, _) = CreateSut(processDetector: detector);
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        vm.SelectedProfile = BlockingProfile.MiddleEast;

        // Force execution if invoked directly
        await vm.ApplySettingsCommand.ExecuteAsync(null);

        // Rules must not have been applied
        Assert.Null(firewall.LastAppliedProfile);
        Assert.True(vm.HasErrorMessage);
        Assert.Equal("Close Overwatch 2 to apply changes.", vm.ErrorMessage);
    }

    [Fact]
    public async Task CheckGameRunningState_WhenGameStops_ReenablesCanApplySettings()
    {
        var detector = new FakeGameProcessDetector { IsRunning = true };
        var (vm, _, locator, _, _, _) = CreateSut(processDetector: detector);
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        vm.SelectedProfile = BlockingProfile.MiddleEast;
        Assert.True(vm.IsGameRunning);
        Assert.False(vm.CanApplySettings());

        // Game exits
        detector.IsRunning = false;
        var isStillRunning = vm.CheckGameRunningState();

        Assert.False(isStillRunning);
        Assert.False(vm.IsGameRunning);
        Assert.False(vm.ShowGameRunningWarning);
        Assert.True(vm.CanApplySettings());
        Assert.True(vm.ApplySettingsCommand.CanExecute(null));
        Assert.Equal("Apply firewall rules for selected regions", vm.ApplyButtonTooltip);
    }

    [Fact]
    public async Task CheckGameRunningState_WhenSwitchingGames_QueriesDetectorForNewGame()
    {
        var detector = new FakeGameProcessDetector
        {
            IsRunningFunc = gameId => gameId == "deadlock"
        };
        var (vm, _, locator, _, _, _) = CreateSut(processDetector: detector);
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        // Overwatch is not running
        Assert.False(vm.IsGameRunning);

        // Switch to Deadlock (which is running)
        await vm.SelectGameAsync("deadlock");

        Assert.True(vm.IsGameRunning);
        Assert.Equal("Close Deadlock to apply changes.", vm.GameRunningWarningMessage);
    }

    [Fact]
    public async Task SelectGameAsync_DeadByDaylight_SetsIsDeadByDaylightSelectedAndPopulatesFiveRegionsWithoutMiddleEast()
    {
        var (vm, _, locator, _, _, _) = CreateSut();
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        Assert.True(vm.IsOverwatchSelected);
        Assert.False(vm.IsDeadByDaylightSelected);

        await vm.SelectGameAsync("deadbydaylight");

        Assert.False(vm.IsOverwatchSelected);
        Assert.False(vm.IsDeadlockSelected);
        Assert.True(vm.IsDeadByDaylightSelected);
        Assert.Equal("Dead by Daylight", vm.GameDisplayName);

        // Dead by Daylight shows all 6 continent regions; Middle East is unavailable (N/A)
        Assert.Equal(6, vm.ServerRegions.Count);
        var meRegion = vm.ServerRegions.First(r => r.Id == "MiddleEast");
        Assert.False(meRegion.IsAvailable);
        Assert.Equal("No servers in this region", meRegion.Locations);
        Assert.Equal("N/A", meRegion.StatusText);
        Assert.Equal("Dead by Daylight doesn't have servers in this region.", meRegion.TooltipText);
        Assert.Equal("Dead by Daylight doesn't have servers in this region.", meRegion.EffectiveLocationsTooltip);
        Assert.True(meRegion.ShowNotAvailableBadge);
        Assert.False(meRegion.ShowAllowedBadge);
        Assert.False(meRegion.ShowBlockedBadge);
        Assert.False(meRegion.IsBlocked);

        Assert.Contains(vm.ServerRegions, r => r.Id == "Asia" && r.IsAvailable);
        Assert.Contains(vm.ServerRegions, r => r.Id == "Europe" && r.IsAvailable);
        Assert.Contains(vm.ServerRegions, r => r.Id == "NorthAmerica" && r.IsAvailable);
        Assert.Contains(vm.ServerRegions, r => r.Id == "SouthAmerica" && r.IsAvailable);
        Assert.Contains(vm.ServerRegions, r => r.Id == "Oceania" && r.IsAvailable);

        // Dead by Daylight has 8 supported profile cards (no ME profiles)
        Assert.Equal(8, vm.ProfileCards.Count);
        Assert.DoesNotContain(vm.ProfileCards, c => c.Profile == BlockingProfile.MiddleEast);
        Assert.DoesNotContain(vm.ProfileCards, c => c.Profile == BlockingProfile.OutsideMiddleEast);
    }

    [Fact]
    public async Task DeadByDaylight_UnavailableRegion_CannotBeToggledOrBlocked()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        await vm.InitializeAsync();
        await vm.SelectGameAsync("deadbydaylight");

        var meRegion = vm.ServerRegions.First(r => r.Id == "MiddleEast");
        Assert.False(meRegion.IsAvailable);
        Assert.False(meRegion.IsBlocked);

        vm.ToggleRegion(meRegion);

        Assert.False(meRegion.IsBlocked);
        Assert.Equal(BlockingProfile.AllowAll, vm.SelectedProfile);
    }

    [Fact]
    public async Task DeadByDaylight_BlockAll_OnlyBlocksAvailableRegions_AndRecomputesToAllRegions()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        await vm.InitializeAsync();
        await vm.SelectGameAsync("deadbydaylight");

        vm.BlockAllRegions();

        var meRegion = vm.ServerRegions.First(r => r.Id == "MiddleEast");
        Assert.False(meRegion.IsBlocked);
        Assert.All(vm.ServerRegions.Where(r => r.IsAvailable), r => Assert.True(r.IsBlocked));
        Assert.Equal(BlockingProfile.AllRegions, vm.SelectedProfile);
        Assert.Equal("Blocked: All regions", vm.BlockedRegionsSummaryText);
        Assert.Equal("Matchmaking on: No servers (all blocked)", vm.MatchmakingSummaryText);
    }

    [Fact]
    public async Task DeadByDaylight_MatchmakingSummary_DoesNotIncludeUnavailableRegions()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        await vm.InitializeAsync();
        await vm.SelectGameAsync("deadbydaylight");

        // When AllowAll, matchmaking is on all available servers
        Assert.Equal("Blocked: None", vm.BlockedRegionsSummaryText);
        Assert.Equal("Matchmaking on: All servers", vm.MatchmakingSummaryText);

        // Block Europe
        var eu = vm.ServerRegions.First(r => r.Id == "Europe");
        eu.IsBlocked = true;

        Assert.Equal("Blocked: Europe", vm.BlockedRegionsSummaryText);
        Assert.Equal("Matchmaking on: Asia, North America, South America, Oceania", vm.MatchmakingSummaryText);
        Assert.DoesNotContain("Middle East", vm.MatchmakingSummaryText);
    }

    [Fact]
    public async Task DeadByDaylight_BlockingAsia_RecomputesProfileToAsia()
    {
        var (vm, _, locator, _, _, _) = CreateSut();
        await vm.InitializeAsync();
        await vm.SelectGameAsync("deadbydaylight");

        var asiaRegion = vm.ServerRegions.First(r => r.Id == "Asia");
        asiaRegion.IsBlocked = true;

        Assert.Equal(BlockingProfile.Asia, vm.SelectedProfile);
    }

    [Fact]
    public void DefaultState_HasNoBlockedServers_AndMiddleEastIsNotDefault()
    {
        var (vm, _, _, _, _, _) = CreateSut();

        Assert.Equal(BlockingProfile.AllowAll, vm.SelectedProfile);
        Assert.Equal(BlockingProfile.AllowAll, vm.ActiveProfile);
        Assert.Equal(ServerFilterMode.AllowAll, vm.SelectedFilterMode);
        Assert.Equal(ServerFilterMode.AllowAll, vm.ActiveFilterMode);
        Assert.NotEqual(BlockingProfile.MiddleEast, vm.SelectedProfile);
        Assert.NotEqual(BlockingProfile.MiddleEast, vm.ActiveProfile);
        Assert.Empty(vm.SelectedBlockRegion);
        Assert.Empty(vm.SelectedAllowOnlyRegion);
    }

    [Fact]
    public async Task ToggleRegion_WhenLastAllowedRegion_DoesNotBlock_AndShowsBottomWarning()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        await vm.InitializeAsync();

        // Overwatch has 6 regions. Block 5 of them.
        var regions = vm.ServerRegions.Where(r => r.IsAvailable).ToList();
        for (int i = 0; i < 5; i++)
        {
            vm.ToggleRegion(regions[i]);
            Assert.True(regions[i].IsBlocked);
        }

        // 1 region remains allowed
        var lastAllowed = regions[5];
        Assert.False(lastAllowed.IsBlocked);
        Assert.False(vm.ShowRegionWarning);

        // Attempting to toggle the last allowed region must fail
        vm.ToggleRegion(lastAllowed);

        Assert.False(lastAllowed.IsBlocked);
        Assert.True(vm.ShowRegionWarning);
        Assert.Equal("At least one server region must remain allowed for Overwatch 2.", vm.RegionWarningMessage);

        // Toggling an already blocked region unblocks it and clears the warning
        vm.ToggleRegion(regions[0]);
        Assert.False(regions[0].IsBlocked);
        Assert.False(vm.ShowRegionWarning);
        Assert.Empty(vm.RegionWarningMessage);
    }

    [Fact]
    public async Task DeadByDaylight_ToggleRegion_WhenLastAllowedRegion_EnforcesSafeguard()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        await vm.InitializeAsync();
        await vm.SelectGameAsync("deadbydaylight");

        // Dead by Daylight has 5 available regions
        var availableRegions = vm.ServerRegions.Where(r => r.IsAvailable).ToList();
        Assert.Equal(5, availableRegions.Count);

        for (int i = 0; i < 4; i++)
        {
            vm.ToggleRegion(availableRegions[i]);
            Assert.True(availableRegions[i].IsBlocked);
        }

        var lastAllowed = availableRegions[4];
        Assert.False(lastAllowed.IsBlocked);
        Assert.False(vm.ShowRegionWarning);

        vm.ToggleRegion(lastAllowed);

        Assert.False(lastAllowed.IsBlocked);
        Assert.True(vm.ShowRegionWarning);
        Assert.Equal("At least one server region must remain allowed for Dead by Daylight.", vm.RegionWarningMessage);

        vm.DismissRegionWarning();
        Assert.False(vm.ShowRegionWarning);
        Assert.Empty(vm.RegionWarningMessage);
    }

    [Fact]
    public void CanApplySettings_WhenAllRegionsBlocked_ReturnsFalse()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        vm.IsGameReady = true;
        vm.BlockAllRegions();

        Assert.Equal(BlockingProfile.AllRegions, vm.SelectedProfile);
        Assert.False(vm.CanApplySettings());
        Assert.Equal("At least one server region must remain allowed", vm.ApplyButtonTooltip);
    }

    [Fact]
    public async Task Deadlock_WhenMiddleEastAndAsiaBlocked_SelectedProfileIsDynamicFlags_NotOutsideEurope()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        await vm.InitializeAsync();
        await vm.SelectGameAsync("deadlock");

        var me = vm.ServerRegions.First(r => r.Id == "MiddleEast");
        var asia = vm.ServerRegions.First(r => r.Id == "Asia");

        vm.ToggleRegion(me);
        vm.ToggleRegion(asia);

        Assert.True(me.IsBlocked);
        Assert.True(asia.IsBlocked);
        Assert.False(vm.ServerRegions.First(r => r.Id == "Europe").IsBlocked);
        Assert.False(vm.ServerRegions.First(r => r.Id == "NorthAmerica").IsBlocked);
        Assert.False(vm.ServerRegions.First(r => r.Id == "SouthAmerica").IsBlocked);
        Assert.False(vm.ServerRegions.First(r => r.Id == "Oceania").IsBlocked);

        Assert.Equal(BlockingProfile.MiddleEast | BlockingProfile.Asia, vm.SelectedProfile);
        Assert.NotEqual(BlockingProfile.OutsideEurope, vm.SelectedProfile);
        Assert.Equal("Blocked: Middle East, Asia", vm.BlockedRegionsSummaryText);
        Assert.Equal("Matchmaking on: Europe, North America, South America, Oceania", vm.MatchmakingSummaryText);

        var ruleNamePart = FirewallRuleChunker.FormatProfileDisplayName(vm.SelectedProfile);
        Assert.Equal("Block ME, Asia", ruleNamePart);
    }

    [Fact]
    public async Task SelectGame_PreservesStalenessStatePerGame()
    {
        var (vm, firewall, _, _, _, _) = CreateSut();
        await vm.InitializeAsync();

        // 1. Set Overwatch staleness by running CheckStalenessAsync when feed differs from firewall
        vm.ActiveProfile = BlockingProfile.MiddleEast;
        firewall.ActiveProfile = BlockingProfile.MiddleEast;
        firewall.ManagedRules.Clear();

        await vm.CheckStalenessAsync();
        Assert.True(vm.IsStale);

        // 2. Switch to Deadlock (which has AllowAll)
        firewall.ActiveProfile = BlockingProfile.AllowAll;
        await vm.SelectGameAsync("deadlock");

        // Deadlock should not show stale banner
        Assert.False(vm.IsStale);

        // 3. Switch back to Overwatch
        firewall.ActiveProfile = BlockingProfile.MiddleEast;
        await vm.SelectGameAsync("overwatch");

        // Overwatch's stale state should be preserved
        Assert.True(vm.IsStale);
    }

    [Theory]
    [InlineData(BlockingProfile.NorthAmerica, ServerFilterMode.BlockRegion, "North America")]
    [InlineData(BlockingProfile.SouthAmerica, ServerFilterMode.BlockRegion, "South America")]
    [InlineData(BlockingProfile.Oceania, ServerFilterMode.BlockRegion, "Oceania")]
    [InlineData(BlockingProfile.Europe, ServerFilterMode.BlockRegion, "Europe")]
    [InlineData(BlockingProfile.Asia, ServerFilterMode.BlockRegion, "Asia")]
    [InlineData(BlockingProfile.MiddleEast, ServerFilterMode.BlockRegion, "Middle East")]
    [InlineData(BlockingProfile.AllowAll, ServerFilterMode.AllowAll, "")]
    public void SyncModeFromProfile_MapsAllSupportedSingleProfilesCorrectly(
        BlockingProfile profile,
        ServerFilterMode expectedMode,
        string expectedRegion)
    {
        var (vm, _, _, _, _, _) = CreateSut();

        vm.SyncModeFromProfile(profile, updateSelection: true);

        Assert.Equal(expectedMode, vm.ActiveFilterMode);
        Assert.Equal(expectedMode, vm.SelectedFilterMode);
        Assert.Equal(expectedRegion, vm.SelectedBlockRegion);
    }

    [Fact]
    public void SyncModeFromProfile_CompositeProfile_SetsBlockRegionFilterMode()
    {
        var (vm, _, _, _, _, _) = CreateSut();

        vm.SyncModeFromProfile(BlockingProfile.MiddleEast | BlockingProfile.Asia, updateSelection: true);

        Assert.Equal(ServerFilterMode.BlockRegion, vm.ActiveFilterMode);
        Assert.Equal(ServerFilterMode.BlockRegion, vm.SelectedFilterMode);
    }

    [Fact]
    public async Task ApplySettingsAsync_EmptyPrefixes_ShowsErrorAndDoesNotCallFirewallService()
    {
        var (vm, firewall, locator, cloud, _, _) = CreateSut();
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry, "Battle.net"));
        await vm.InitializeAsync();

        // Configure cloud to return 0 prefixes for MiddleEast
        cloud.ProfilePrefixes[BlockingProfile.MiddleEast] = Array.Empty<CloudPrefix>();

        vm.SelectedProfile = BlockingProfile.MiddleEast;
        await vm.ApplySettingsAsync();

        Assert.True(vm.HasErrorMessage);
        Assert.Contains("No server ranges were found", vm.ErrorMessage);
        Assert.Null(firewall.LastAppliedProfile); // Firewall service was not invoked with 0 prefixes!
    }

    [Fact]
    public async Task SelectGameAsync_RapidSwitchBackToOriginalGame_LastSelectionWins()
    {
        var (vm, _, locator, _, settings, _) = CreateSut();
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        var task1 = vm.SelectGameAsync("deadlock");
        var task2 = vm.SelectGameAsync("overwatch");
        await Task.WhenAll(task1, task2);

        Assert.Equal("overwatch", vm.SelectedGameId);
        Assert.True(vm.IsOverwatchSelected);
        Assert.False(vm.IsDeadlockSelected);
        Assert.Equal("overwatch", settings.Current.SelectedGameId);
    }

    [Fact]
    public void UpdateStaleSettingsCommand_CanExecute_ReflectsBusyAndActiveProfile()
    {
        var (vm, _, _, _, _, _) = CreateSut();

        Assert.False(vm.UpdateStaleSettingsCommand.CanExecute(null));

        vm.ActiveProfile = BlockingProfile.MiddleEast;
        Assert.True(vm.UpdateStaleSettingsCommand.CanExecute(null));

        vm.IsBusy = true;
        Assert.False(vm.UpdateStaleSettingsCommand.CanExecute(null));
    }

    [Fact]
    public void AppVersionText_ReadsAssemblyVersionDynamically()
    {
        var (vm, _, _, _, _, _) = CreateSut();

        Assert.StartsWith("v", vm.AppVersionText);
        Assert.Matches(@"^v\d+\.\d+\.\d+$", vm.AppVersionText);
    }

    [Fact]
    public async Task DiscardChangesCommand_RevertsPendingRegionEditsBackToActiveProfile()
    {
        var (vm, _, locator, _, _, _) = CreateSut();
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        Assert.False(vm.HasPendingChanges);
        Assert.False(vm.DiscardChangesCommand.CanExecute(null));

        var eu = vm.ServerRegions.First(r => r.Id == "Europe");
        vm.ToggleRegion(eu);

        Assert.True(vm.HasPendingChanges);
        Assert.True(vm.DiscardChangesCommand.CanExecute(null));
        Assert.Equal(BlockingProfile.Europe, vm.SelectedProfile);

        vm.DiscardChanges();

        Assert.False(vm.HasPendingChanges);
        Assert.False(eu.IsBlocked);
        Assert.Equal(BlockingProfile.AllowAll, vm.SelectedProfile);
    }

    [Fact]
    public async Task SelectGameAsync_CounterStrike2_SetsSelectedFlagAndPopulatesSixRegions()
    {
        var (vm, _, locator, _, _, _) = CreateSut();
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        await vm.InitializeAsync();

        await vm.SelectGameAsync("cs2");

        Assert.True(vm.IsCounterStrike2Selected);
        Assert.False(vm.IsOverwatchSelected);
        Assert.Equal("Counter-Strike 2", vm.GameDisplayName);
        Assert.Equal(6, vm.ServerRegions.Count);
        Assert.All(vm.ServerRegions, r => Assert.True(r.IsAvailable));
    }

    [Fact]
    public async Task RefreshAllGameActiveStatesAsync_PopulatesSidebarDotsAcrossAllGames()
    {
        var (vm, firewall, locator, _, _, _) = CreateSut();
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));

        var cs2Meta = new FirewallRuleMetadata(BlockingProfile.MiddleEast, "gen_cs2", 1, 1, RuleDirection.Outbound);
        firewall.ManagedRules.Add(new InstalledRuleInfo(
            Name: "GameServerBlocker - Counter-Strike 2 - Block ME - Outbound - gen_cs2 - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"C:\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe",
            RemoteAddressesString: "185.25.183.163/32",
            Enabled: true,
            Description: cs2Meta.Format(),
            Metadata: cs2Meta));

        await vm.InitializeAsync();

        Assert.False(vm.OverwatchHasActiveBlock);
        Assert.True(vm.CounterStrike2HasActiveBlock);
        Assert.Equal(1, vm.ActiveBlockedGameCount);
        Assert.Contains("Block Middle East", vm.CounterStrike2SidebarTooltip);
    }

    [Fact]
    public async Task CheckAllActiveGamesStalenessAsync_SkipsInactiveGamesAndChecksActiveOnes()
    {
        var (vm, firewall, locator, cloud, _, _) = CreateSut();
        locator.Installations.Add(new OverwatchInstallation(@"C:\Games\Overwatch\_retail_\Overwatch.exe", OverwatchInstallSource.BattleNetRegistry));
        cloud.ProfilePrefixes[BlockingProfile.MiddleEast] = new List<CloudPrefix>
        {
            new(System.Net.IPNetwork.Parse("34.166.0.0/16"), "me-central1", "Google", false)
        };

        await vm.InitializeAsync();

        // Overwatch is AllowAll (inactive), so CheckAllActiveGamesStalenessAsync must not mark it stale
        await vm.CheckAllActiveGamesStalenessAsync(forceRefresh: true);
        Assert.False(vm.OverwatchIsStale);
        Assert.False(vm.AnyGameStale);
    }

    private sealed class StubAppUpdateService : IAppUpdateService
    {
        private readonly AppUpdateCheckResult _result;
        public StubAppUpdateService(AppUpdateCheckResult result) => _result = result;
        public Task<AppUpdateCheckResult> CheckForUpdateAsync(Version currentVersion, CancellationToken cancellationToken = default) =>
            Task.FromResult(_result);
    }

    [Fact]
    public async Task CheckForAppUpdateAsync_WhenUpdateAvailable_ShowsBannerAndSyncsDiagnostics()
    {
        var updateService = new StubAppUpdateService(new AppUpdateCheckResult(
            AppUpdateStatus.UpdateAvailable,
            "v1.1.0",
            "v1.2.0",
            "https://github.com/TALALxA/GameServerBlocker/releases/tag/v1.2.0",
            "Update available: v1.2.0"));

        var (vm, _, _, _, _, _) = CreateSut(appUpdateService: updateService);
        await vm.CheckForAppUpdateAsync();

        Assert.True(vm.HasAppUpdate);
        Assert.Equal("GameServer Blocker v1.2.0 is available.", vm.AppUpdateBannerText);
        Assert.Equal("https://github.com/TALALxA/GameServerBlocker/releases/tag/v1.2.0", vm.AppUpdateReleaseUrl);
        Assert.True(vm.Diagnostics?.IsUpdateAvailable);

        vm.DismissAppUpdate();
        Assert.False(vm.HasAppUpdate);
    }

    [Fact]
    public async Task CheckForAppUpdateAsync_WhenOfflineUnavailable_StaysSilentWithNoBannerOrError()
    {
        var updateService = new StubAppUpdateService(new AppUpdateCheckResult(
            AppUpdateStatus.Unavailable,
            "v1.1.0",
            UserMessage: "Couldn't check for updates."));

        var (vm, _, _, _, _, _) = CreateSut(appUpdateService: updateService);
        await vm.CheckForAppUpdateAsync();

        Assert.False(vm.HasAppUpdate);
        Assert.False(vm.HasErrorMessage);
    }

    [Fact]
    public void TrayIconManager_FormatTooltipText_ReflectsOptionBStaleNoticeWithinLimit()
    {
        var normal = TrayIconManager.FormatTooltipText("Counter-Strike 2", BlockingProfile.MiddleEast, anyGameStale: false);
        Assert.Equal("GameServer Blocker\nCounter-Strike 2: Block Middle East", normal);

        var stale = TrayIconManager.FormatTooltipText("Counter-Strike 2", BlockingProfile.MiddleEast, anyGameStale: true);
        Assert.Contains("Server update available", stale);
        Assert.True(stale.Length < 128);
    }

    [Fact]
    public async Task CheckStalenessAsync_WhenTargetPathIsNull_DoesNotMixRulesFromOtherGames()
    {
        var (vm, firewall, _, cloud, _, _) = CreateSut();
        cloud.ProfilePrefixes[BlockingProfile.MiddleEast] = new List<CloudPrefix>
        {
            new(System.Net.IPNetwork.Parse("34.166.0.0/16"), "me-central1", "Google", false)
        };

        var owMeta = new FirewallRuleMetadata(BlockingProfile.MiddleEast, "gen_ow", 1, 1, RuleDirection.Outbound);
        firewall.ManagedRules.Add(new InstalledRuleInfo(
            Name: "GameServerBlocker - Overwatch - Block ME - Outbound - gen_ow - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"C:\Games\Overwatch\_retail_\Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16",
            Enabled: true,
            Description: owMeta.Format(),
            Metadata: owMeta));

        var cs2Meta = new FirewallRuleMetadata(BlockingProfile.MiddleEast, "gen_cs2", 1, 1, RuleDirection.Outbound);
        firewall.ManagedRules.Add(new InstalledRuleInfo(
            Name: "GameServerBlocker - Counter-Strike 2 - Block ME - Outbound - gen_cs2 - 01",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: @"D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe",
            RemoteAddressesString: "185.25.183.163/32",
            Enabled: true,
            Description: cs2Meta.Format(),
            Metadata: cs2Meta));

        firewall.ActiveProfile = BlockingProfile.MiddleEast;
        await vm.InitializeAsync();

        // Even with GameExecutablePath == null, Overwatch must only compare against Overwatch rules (not CS2 rules)
        vm.GameExecutablePath = null;
        await vm.CheckStalenessAsync();

        Assert.False(vm.IsStale);
    }

    [Fact]
    public async Task ResolveGameExecutablePathAsync_InvalidSavedCustomPath_FallsBackToLocator()
    {
        var (vm, _, locator, _, settings, _) = CreateSut();
        locator.ValidateFunc = _ => false;
        var tempFile = Path.GetTempFileName();
        try
        {
            settings.Current = settings.Current.WithGameSettings("overwatch", g => g with { CustomExecutablePath = tempFile });
            var resolved = await vm.ResolveGameExecutablePathAsync(vm.SelectedGame);
            Assert.NotEqual(tempFile, resolved);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task BrowseGameExecutableAsync_InvalidFileForDeadByDaylight_UsesDisplayNameInError()
    {
        var (vm, _, _, _, _, dialog) = CreateSut();
        await vm.InitializeAsync();
        await vm.SelectGameAsync("deadbydaylight");

        dialog.PathToReturn = @"C:\Windows\System32\notepad.exe";
        await vm.BrowseGameExecutableAsync();

        Assert.True(vm.HasErrorMessage);
        Assert.Equal("The selected file is not a valid Dead by Daylight executable.", vm.ErrorMessage);
    }

    [Fact]
    public void UpdateStaleSettingsCommand_WhenGameRunning_IsDisabledWithRunningTooltip()
    {
        var (vm, _, _, _, _, _) = CreateSut();
        vm.ActiveProfile = BlockingProfile.MiddleEast;
        Assert.True(vm.UpdateStaleSettingsCommand.CanExecute(null));

        vm.IsGameRunning = true;

        Assert.False(vm.UpdateStaleSettingsCommand.CanExecute(null));
        Assert.Equal("Close Overwatch 2 to apply changes.", vm.UpdateStaleButtonTooltip);
    }

    [Fact]
    public void NavigationAndBrowseCommands_WhenBusy_CannotExecute()
    {
        var (vm, _, _, _, _, _) = CreateSut();

        Assert.True(vm.SelectGameCommand.CanExecute("cs2"));
        Assert.True(vm.BrowseGameExecutableCommand.CanExecute(null));

        vm.IsBusy = true;

        Assert.False(vm.SelectGameCommand.CanExecute("cs2"));
        Assert.False(vm.BrowseGameExecutableCommand.CanExecute(null));
    }
}


