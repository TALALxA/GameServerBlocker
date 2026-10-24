using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Firewall;

namespace GameServerBlocker.App.ViewModels;

public record DiagnosticsInstallationItem(
    string Path,
    string SourceDescription,
    bool Exists);

public record GameDiagnosticsGroup(
    string GameId,
    string DisplayName,
    string ExecutableName,
    bool IsDetected,
    string ActiveExecutablePath,
    IReadOnlyList<DiagnosticsInstallationItem> Installations);

public record GameStatusItem(
    string GameId,
    string DisplayName,
    string FilterText,
    string FirewallRulesText,
    int ActiveRuleCount,
    string ServerListText,
    bool HasActiveRules);

/// <summary>
/// ViewModel driving the Diagnostics & Advanced technical view.
/// </summary>
public partial class DiagnosticsViewModel : ObservableObject
{
    private readonly IFirewallService _firewallService;
    private readonly ICloudDataService _cloudDataService;
    private readonly IOverwatchLocator _overwatchLocator;
    private readonly IGameRegistry? _gameRegistry;
    private readonly ILogger<DiagnosticsViewModel>? _logger;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private int _selectedTabIndex = 0;

    [ObservableProperty]
    private string _activeProfileText = "Detecting...";

    [ObservableProperty]
    private string _activeGenerationId = "None";

    [ObservableProperty]
    private int _activeRuleCount;

    [ObservableProperty]
    private string _activeRuleCountText = "None";

    [ObservableProperty]
    private string _overwatchStatusText = "Up to date";

    [ObservableProperty]
    private string _deadlockStatusText = "Up to date";

    [ObservableProperty]
    private int _blockedIpv4SubnetCount;

    [ObservableProperty]
    private int _blockedIpv6SubnetCount;

    [ObservableProperty]
    private string _cloudSyncToken = "Not fetched yet";

    [ObservableProperty]
    private string _cloudFeedTimestamp = "Not yet fetched";

    [ObservableProperty]
    private string _cloudRetrievalTime = "Not yet fetched";

    [ObservableProperty]
    private int _cloudTotalPrefixes;

    [ObservableProperty]
    private string _deadlockSyncToken = "Not fetched yet";

    [ObservableProperty]
    private int _deadlockTotalPrefixes;

    [ObservableProperty]
    private string _logsDirectory = string.Empty;

    [ObservableProperty]
    private string _copyLogsButtonText = "Copy";

    [ObservableProperty]
    private bool _startWithWindows;

    [ObservableProperty]
    private bool _minimizeToTrayOnClose = true;

    [ObservableProperty]
    private bool _startMinimized = true;

    [ObservableProperty]
    private string _selectedGameId = "overwatch";

    [ObservableProperty]
    private GameStatusItem? _selectedGameStatus;

    public ObservableCollection<DiagnosticsInstallationItem> Installations { get; } = new();
    public ObservableCollection<GameDiagnosticsGroup> GameGroups { get; } = new();
    public ObservableCollection<GameStatusItem> GameStatuses { get; } = new();

    private readonly IStartupService? _startupService;
    private readonly ISettingsService? _settingsService;
    private readonly Services.IClipboardService? _clipboardService;
    private bool _isSynchronizingPreferences;

    public DiagnosticsViewModel(
        IFirewallService firewallService,
        ICloudDataService cloudDataService,
        IOverwatchLocator overwatchLocator,
        ILogger<DiagnosticsViewModel>? logger = null)
        : this(firewallService, cloudDataService, overwatchLocator, null, null, null, null, logger)
    {
    }

    public DiagnosticsViewModel(
        IFirewallService firewallService,
        ICloudDataService cloudDataService,
        IOverwatchLocator overwatchLocator,
        IGameRegistry? gameRegistry,
        ILogger<DiagnosticsViewModel>? logger = null)
        : this(firewallService, cloudDataService, overwatchLocator, gameRegistry, null, null, null, logger)
    {
    }

    public DiagnosticsViewModel(
        IFirewallService firewallService,
        ICloudDataService cloudDataService,
        IOverwatchLocator overwatchLocator,
        IGameRegistry? gameRegistry,
        IStartupService? startupService,
        ISettingsService? settingsService,
        ILogger<DiagnosticsViewModel>? logger = null)
        : this(firewallService, cloudDataService, overwatchLocator, gameRegistry, startupService, settingsService, null, logger)
    {
    }

    public DiagnosticsViewModel(
        IFirewallService firewallService,
        ICloudDataService cloudDataService,
        IOverwatchLocator overwatchLocator,
        IGameRegistry? gameRegistry,
        IStartupService? startupService,
        ISettingsService? settingsService,
        Services.IClipboardService? clipboardService,
        ILogger<DiagnosticsViewModel>? logger = null)
    {
        _firewallService = firewallService;
        _cloudDataService = cloudDataService;
        _overwatchLocator = overwatchLocator;
        _gameRegistry = gameRegistry;
        _startupService = startupService;
        _settingsService = settingsService;
        _clipboardService = clipboardService;
        _logger = logger;

        LogsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameServerBlocker",
            "Logs");

        if (_settingsService != null)
        {
            var s = _settingsService.Current;
            _startWithWindows = _startupService?.IsStartWithWindowsEnabled() ?? s.StartWithWindows;
            _minimizeToTrayOnClose = s.MinimizeToTrayOnClose;
            _startMinimized = s.StartMinimized;
        }

        if (_gameRegistry != null)
        {
            foreach (var game in _gameRegistry.Games)
            {
                GameStatuses.Add(new GameStatusItem(
                    game.Id,
                    game.DisplayName,
                    "Allow All Servers",
                    "None",
                    0,
                    "Ready",
                    false));
            }
        }
        else
        {
            GameStatuses.Add(new GameStatusItem(
                "overwatch",
                "Overwatch 2",
                "Allow All Servers",
                "None",
                0,
                "Ready",
                false));
        }

        UpdateSelectedGameStatus();
    }

    public void SetSelectedGame(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return;
        SelectedGameId = gameId;
        UpdateSelectedGameStatus();
    }

    public void UpdateSelectedGameStatus()
    {
        SelectedGameStatus = GameStatuses.FirstOrDefault(g => g.GameId.Equals(SelectedGameId, StringComparison.OrdinalIgnoreCase))
            ?? GameStatuses.FirstOrDefault();
    }

    async partial void OnStartWithWindowsChanged(bool value)
    {
        if (_isSynchronizingPreferences) return;
        _startupService?.SetStartWithWindows(value, startMinimized: StartMinimized);
        if (_settingsService != null)
        {
            await _settingsService.UpdateAsync(s => s with { StartWithWindows = value });
        }
    }

    async partial void OnMinimizeToTrayOnCloseChanged(bool value)
    {
        if (_isSynchronizingPreferences) return;
        if (_settingsService != null)
        {
            await _settingsService.UpdateAsync(s => s with { MinimizeToTrayOnClose = value });
            _logger?.LogInformation("Minimize to tray turned {State}.", value ? "on" : "off");
        }
    }

    async partial void OnStartMinimizedChanged(bool value)
    {
        if (_isSynchronizingPreferences) return;
        if (StartWithWindows)
        {
            _startupService?.SetStartWithWindows(true, startMinimized: value);
        }
        if (_settingsService != null)
        {
            await _settingsService.UpdateAsync(s => s with { StartMinimized = value });
            _logger?.LogInformation("Start minimized turned {State}.", value ? "on" : "off");
        }
    }

    /// <summary>
    /// Loads or refreshes technical diagnostic metrics.
    /// </summary>
    [RelayCommand]
    public async Task LoadDiagnosticsAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        try
        {
            // 1. Query Firewall State
            var selectedCustomPath = _settingsService?.Current.GetGameSettings(SelectedGameId).CustomExecutablePath;
            string? selectedActivePath = !string.IsNullOrWhiteSpace(selectedCustomPath) ? selectedCustomPath : null;
            var activeProfile = await _firewallService.GetActiveProfileAsync(selectedActivePath);
            ActiveProfileText = activeProfile switch
            {
                BlockingProfile.AllowAll => "Allow All Servers",
                BlockingProfile.MiddleEast => "Block Middle East",
                BlockingProfile.Asia => "Block Asia",
                BlockingProfile.Europe => "Block Europe",
                BlockingProfile.NorthAmerica => "Block North America",
                BlockingProfile.SouthAmerica => "Block South America",
                BlockingProfile.Oceania => "Block Oceania",
                BlockingProfile.OutsideEurope => "Europe Only",
                BlockingProfile.OutsideMiddleEast => "Middle East Only",
                BlockingProfile.OutsideAsia => "Asia Only",
                BlockingProfile.AllRegions => "All Blocked",
                _ => activeProfile.ToString()
            };

            var rules = await _firewallService.GetManagedRulesAsync();
            var activeRules = rules.Where(r => r.Enabled && r.Metadata != null).ToList();

            ActiveRuleCount = activeRules.Count;
            ActiveRuleCountText = activeRules.Count > 0 ? $"{activeRules.Count} Active" : "None";
            ActiveGenerationId = activeRules.FirstOrDefault()?.Metadata?.GenerationId ?? "None (Allow All Servers)";

            // Calculate IPv4 and IPv6 subnet counts from active rules
            var activeAddresses = string.Join(",", activeRules.Select(r => r.RemoteAddressesString));
            var networks = FirewallAddressNormalizer.ParseRemoteAddresses(activeAddresses);

            int v4 = 0, v6 = 0;
            foreach (var net in networks)
            {
                if (net.BaseAddress.AddressFamily == AddressFamily.InterNetwork)
                    v4++;
                else if (net.BaseAddress.AddressFamily == AddressFamily.InterNetworkV6)
                    v6++;
            }
            BlockedIpv4SubnetCount = v4;
            BlockedIpv6SubnetCount = v6;

            // 2. Query Google Cloud feed metadata
            var feed = _cloudDataService.LatestFeed;
            OverwatchStatusText = feed != null ? "Up to date" : "Ready";
            if (feed != null)
            {
                CloudSyncToken = feed.SyncToken;
                CloudFeedTimestamp = feed.CreationTime;
                CloudRetrievalTime = feed.RetrievedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
                CloudTotalPrefixes = feed.Prefixes.Count;
            }
            else
            {
                CloudSyncToken = "Not fetched yet";
                CloudFeedTimestamp = "-";
                CloudRetrievalTime = "-";
                CloudTotalPrefixes = 0;
            }

            // 2b. Query Deadlock SDR feed metadata
            if (_gameRegistry != null)
            {
                var deadlockGame = _gameRegistry.GetGame("deadlock");
                var dlFeed = deadlockGame?.DataSource.LatestFeed;
                DeadlockStatusText = dlFeed != null ? "Up to date" : "Ready";
                if (dlFeed != null)
                {
                    DeadlockSyncToken = dlFeed.SyncToken;
                    DeadlockTotalPrefixes = dlFeed.Prefixes.Count;
                }
                else
                {
                    DeadlockSyncToken = "Not fetched yet";
                    DeadlockTotalPrefixes = 0;
                }
            }
            else
            {
                DeadlockStatusText = "Ready";
            }

            // 2c. Populate per-game status items
            GameStatuses.Clear();
            if (_gameRegistry != null)
            {
                foreach (var game in _gameRegistry.Games)
                {
                    var customPath = _settingsService?.Current.GetGameSettings(game.Id).CustomExecutablePath;
                    string? activePath = !string.IsNullOrWhiteSpace(customPath) ? customPath : null;

                    var gameRules = rules.Where(r => RuleBelongsToGame(r, game.Id, game.DisplayName, game.ExecutableName, activePath)).ToList();
                    var gameActiveRules = gameRules.Where(r => r.Enabled && r.Metadata != null).ToList();

                    int ruleCount = gameActiveRules.Count;
                    string rulesText = ruleCount > 0 ? $"{ruleCount} Active" : "None";

                    BlockingProfile gameProfile = BlockingProfile.AllowAll;
                    if (gameActiveRules.Count > 0)
                    {
                        gameProfile = gameActiveRules
                            .GroupBy(r => r.Metadata!.Profile)
                            .OrderByDescending(g => g.Count())
                            .First()
                            .Key;
                    }
                    else if (!string.IsNullOrWhiteSpace(activePath))
                    {
                        gameProfile = await _firewallService.GetActiveProfileAsync(activePath);
                    }

                    string filterText = FormatProfileDisplayName(gameProfile);

                    CloudFeed? gameFeed = null;
                    if (game.Id.Equals("overwatch", StringComparison.OrdinalIgnoreCase))
                    {
                        gameFeed = _cloudDataService.LatestFeed ?? game.DataSource.LatestFeed;
                    }
                    else
                    {
                        gameFeed = game.DataSource.LatestFeed;
                    }

                    string listText = gameFeed != null
                        ? (gameFeed.Prefixes.Count == 1 ? "Up to date (1 server)" : $"Up to date ({gameFeed.Prefixes.Count} servers)")
                        : "Ready";

                    if (game.Id.Equals("overwatch", StringComparison.OrdinalIgnoreCase))
                    {
                        OverwatchStatusText = listText;
                    }
                    else if (game.Id.Equals("deadlock", StringComparison.OrdinalIgnoreCase))
                    {
                        DeadlockStatusText = listText;
                    }

                    GameStatuses.Add(new GameStatusItem(
                        game.Id,
                        game.DisplayName,
                        filterText,
                        rulesText,
                        ruleCount,
                        listText,
                        ruleCount > 0));
                }
            }
            else
            {
                var customPath = _settingsService?.Current.GetGameSettings("overwatch").CustomExecutablePath;
                string? activePath = !string.IsNullOrWhiteSpace(customPath) ? customPath : null;

                var gameRules = rules.Where(r => RuleBelongsToGame(r, "overwatch", "Overwatch 2", "Overwatch.exe", activePath)).ToList();
                var gameActiveRules = gameRules.Where(r => r.Enabled && r.Metadata != null).ToList();

                int ruleCount = gameActiveRules.Count;
                string rulesText = ruleCount > 0 ? $"{ruleCount} Active" : "None";

                BlockingProfile gameProfile = BlockingProfile.AllowAll;
                if (gameActiveRules.Count > 0)
                {
                    gameProfile = gameActiveRules
                        .GroupBy(r => r.Metadata!.Profile)
                        .OrderByDescending(g => g.Count())
                        .First()
                        .Key;
                }
                else if (!string.IsNullOrWhiteSpace(activePath))
                {
                    gameProfile = await _firewallService.GetActiveProfileAsync(activePath);
                }

                string filterText = FormatProfileDisplayName(gameProfile);
                var owFeed = _cloudDataService.LatestFeed;
                string listText = owFeed != null
                    ? (owFeed.Prefixes.Count == 1 ? "Up to date (1 server)" : $"Up to date ({owFeed.Prefixes.Count} servers)")
                    : "Ready";

                OverwatchStatusText = listText;

                GameStatuses.Add(new GameStatusItem(
                    "overwatch",
                    "Overwatch 2",
                    filterText,
                    rulesText,
                    ruleCount,
                    listText,
                    ruleCount > 0));
            }

            UpdateSelectedGameStatus();

            // 3. Query installations
            Installations.Clear();
            GameGroups.Clear();

            if (_gameRegistry != null)
            {
                foreach (var game in _gameRegistry.Games)
                {
                    var detectedInstalls = await game.Locator.DetectInstallationsAsync();
                    var groupItems = new List<DiagnosticsInstallationItem>();

                    foreach (var inst in detectedInstalls)
                    {
                        var sourceText = inst.Source switch
                        {
                            GameInstallSource.BattleNetRegistry => $"{game.DisplayName} (Battle.net)",
                            GameInstallSource.SteamLibrary => $"{game.DisplayName} (Steam)",
                            GameInstallSource.RunningProcess => $"{game.DisplayName} (Running)",
                            GameInstallSource.DefaultDirectory => $"{game.DisplayName} (Default)",
                            GameInstallSource.CustomBrowse => $"{game.DisplayName} (Custom)",
                            _ => $"{game.DisplayName} ({inst.Source})"
                        };

                        var item = new DiagnosticsInstallationItem(
                            inst.ExecutablePath,
                            sourceText,
                            inst.Exists);

                        Installations.Add(item);
                        groupItems.Add(item);
                    }

                    var customPath = _settingsService?.Current.GetGameSettings(game.Id).CustomExecutablePath;
                    var activePath = !string.IsNullOrWhiteSpace(customPath)
                        ? customPath
                        : (groupItems.FirstOrDefault()?.Path ?? "Not Detected");

                    bool isDetected = groupItems.Count > 0 || !string.IsNullOrWhiteSpace(customPath);

                    GameGroups.Add(new GameDiagnosticsGroup(
                        game.Id,
                        game.DisplayName,
                        game.ExecutableName,
                        isDetected,
                        activePath,
                        groupItems));
                }
            }
            else
            {
                var detected = await _overwatchLocator.DetectInstallationsAsync();
                var groupItems = new List<DiagnosticsInstallationItem>();

                foreach (var inst in detected)
                {
                    var sourceText = inst.Source switch
                    {
                        OverwatchInstallSource.BattleNetRegistry => "Battle.net Registry",
                        OverwatchInstallSource.SteamLibrary => "Steam Library",
                        OverwatchInstallSource.RunningProcess => "Running Process",
                        OverwatchInstallSource.DefaultDirectory => "Default Directory",
                        OverwatchInstallSource.CustomBrowse => "User Browsed",
                        _ => inst.Source.ToString()
                    };

                    var item = new DiagnosticsInstallationItem(
                        inst.ExecutablePath,
                        sourceText,
                        inst.Exists);

                    Installations.Add(item);
                    groupItems.Add(item);
                }

                var customPath = _settingsService?.Current.GetGameSettings("overwatch").CustomExecutablePath;
                var activePath = !string.IsNullOrWhiteSpace(customPath)
                    ? customPath
                    : (groupItems.FirstOrDefault()?.Path ?? "Not Detected");

                bool isDetected = groupItems.Count > 0 || !string.IsNullOrWhiteSpace(customPath);

                GameGroups.Add(new GameDiagnosticsGroup(
                    "overwatch",
                    "Overwatch 2",
                    "Overwatch.exe",
                    isDetected,
                    activePath,
                    groupItems));
            }

            // 4. Synchronize startup & tray preferences
            _isSynchronizingPreferences = true;
            try
            {
                if (_startupService != null)
                {
                    StartWithWindows = _startupService.IsStartWithWindowsEnabled();
                }
                if (_settingsService != null)
                {
                    MinimizeToTrayOnClose = _settingsService.Current.MinimizeToTrayOnClose;
                    StartMinimized = _settingsService.Current.StartMinimized;
                }
            }
            finally
            {
                _isSynchronizingPreferences = false;
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to load settings.");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public void OpenLogsFolder()
    {
        try
        {
            if (!Directory.Exists(LogsDirectory))
            {
                Directory.CreateDirectory(LogsDirectory);
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = LogsDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to open logs folder.");
        }
    }

    [RelayCommand]
    public async Task CopyLogsAsync()
    {
        if (CopyLogsButtonText == "Copied!")
            return;

        try
        {
            if (!Directory.Exists(LogsDirectory))
            {
                CopyLogsButtonText = "No Logs";
                await Task.Delay(2000);
                CopyLogsButtonText = "Copy";
                return;
            }

            var dirInfo = new DirectoryInfo(LogsDirectory);
            var latestLog = dirInfo.GetFiles("*.log")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latestLog == null)
            {
                CopyLogsButtonText = "No Logs";
                await Task.Delay(2000);
                CopyLogsButtonText = "Copy";
                return;
            }

            string logContent;
            using (var stream = new FileStream(latestLog.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                logContent = await reader.ReadToEndAsync();
            }

            if (!string.IsNullOrWhiteSpace(logContent))
            {
                if (_clipboardService != null)
                {
                    _clipboardService.SetText(logContent);
                }
                else
                {
                    System.Windows.Clipboard.SetDataObject(logContent, true);
                }
                CopyLogsButtonText = "Copied!";
            }
            else
            {
                CopyLogsButtonText = "Empty Log";
            }

            await Task.Delay(2000);
            CopyLogsButtonText = "Copy";
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Could not copy application logs to clipboard.");
            CopyLogsButtonText = "Failed";
            await Task.Delay(2000);
            CopyLogsButtonText = "Copy";
        }
    }

    public static string FormatProfileDisplayName(BlockingProfile profile)
    {
        if (profile == BlockingProfile.AllowAll) return "Allow All Servers";
        if (profile == BlockingProfile.AllRegions) return "All Blocked";

        var blockedNames = new List<string>();
        if (profile.HasFlag(BlockingProfile.MiddleEast)) blockedNames.Add("Middle East");
        if (profile.HasFlag(BlockingProfile.Asia)) blockedNames.Add("Asia");
        if (profile.HasFlag(BlockingProfile.Europe)) blockedNames.Add("Europe");
        if (profile.HasFlag(BlockingProfile.NorthAmerica)) blockedNames.Add("North America");
        if (profile.HasFlag(BlockingProfile.SouthAmerica)) blockedNames.Add("South America");
        if (profile.HasFlag(BlockingProfile.Oceania)) blockedNames.Add("Oceania");

        if (blockedNames.Count == 0)
        {
            if (profile.HasFlag(BlockingProfile.OutsideEurope)) return "Europe Only";
            if (profile.HasFlag(BlockingProfile.OutsideMiddleEast)) return "Middle East Only";
            if (profile.HasFlag(BlockingProfile.OutsideAsia)) return "Asia Only";
            return profile.ToString();
        }

        return "Block " + string.Join(", ", blockedNames);
    }

    public static bool RuleBelongsToGame(InstalledRuleInfo rule, string gameId, string displayName, string exeName, string? activePath)
    {
        if (!string.IsNullOrWhiteSpace(activePath) &&
            string.Equals(rule.ProgramPath, activePath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(rule.ProgramPath))
        {
            var ruleExe = Path.GetFileName(rule.ProgramPath);
            if (ruleExe.Equals(exeName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (gameId.Equals("deadlock", StringComparison.OrdinalIgnoreCase) &&
                (ruleExe.Equals("deadlock.exe", StringComparison.OrdinalIgnoreCase) ||
                 ruleExe.Equals("project8.exe", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (gameId.Equals("deadbydaylight", StringComparison.OrdinalIgnoreCase) &&
                (ruleExe.Equals("DeadByDaylight-Win64-Shipping.exe", StringComparison.OrdinalIgnoreCase) ||
                 ruleExe.Equals("DeadByDaylight.exe", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(rule.Name))
        {
            var resolvedName = FirewallRuleChunker.ResolveGameDisplayName(exeName);
            if (rule.Name.IndexOf($" - {resolvedName} - ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rule.Name.IndexOf($" - {displayName} - ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (gameId.Equals("overwatch", StringComparison.OrdinalIgnoreCase) && rule.Name.IndexOf(" - Overwatch", StringComparison.OrdinalIgnoreCase) >= 0) ||
                (gameId.Equals("deadlock", StringComparison.OrdinalIgnoreCase) && rule.Name.IndexOf(" - Deadlock", StringComparison.OrdinalIgnoreCase) >= 0) ||
                (gameId.Equals("deadbydaylight", StringComparison.OrdinalIgnoreCase) && rule.Name.IndexOf(" - Dead by Daylight", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return true;
            }
        }

        return false;
    }
}
