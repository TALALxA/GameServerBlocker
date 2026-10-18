using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using GameServerBlocker.App.Services;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Firewall;
using GameServerBlocker.Infrastructure.Locators;
using GameServerBlocker.Infrastructure.Services;

namespace GameServerBlocker.App.ViewModels;

/// <summary>
/// Main ViewModel driving the user interface, multi-game switching (Overwatch 2, Deadlock),
/// game locator detection, profile selection, transactional firewall updates, and staleness detection.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly IFirewallService _firewallService;
    private readonly IGameRegistry _gameRegistry;
    private readonly ISettingsService _settingsService;
    private readonly IFileDialogService _fileDialogService;
    private readonly IDiagnosticsDialogService? _diagnosticsDialogService;
    private readonly IGameProcessDetector? _processDetector;
    private readonly ILogger<MainViewModel>? _logger;
    private readonly System.Windows.Threading.DispatcherTimer? _processPollingTimer;

    public ObservableCollection<ProfileCardViewModel> ProfileCards { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GameRunningWarningMessage))]
    [NotifyPropertyChangedFor(nameof(ApplyButtonTooltip))]
    [NotifyPropertyChangedFor(nameof(ShowGameRunningWarning))]
    private GameDefinition _selectedGame;

    [ObservableProperty]
    private string _selectedGameId = "overwatch";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FirewallStatusTooltip))]
    private string _gameDisplayName = "Overwatch 2";

    [ObservableProperty]
    private bool _isOverwatchSelected = true;

    [ObservableProperty]
    private bool _isDeadlockSelected;

    [ObservableProperty]
    private bool _isDeadByDaylightSelected;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplySettingsCommand))]
    [NotifyPropertyChangedFor(nameof(ShowGameRunningWarning))]
    [NotifyPropertyChangedFor(nameof(GameRunningWarningMessage))]
    [NotifyPropertyChangedFor(nameof(ApplyButtonTooltip))]
    private bool _isGameRunning;

    public bool ShowGameRunningWarning => IsGameRunning && SelectedProfile != ActiveProfile;

    public string GameRunningWarningMessage =>
        $"Close {SelectedGame.DisplayName} to apply changes.";

    [ObservableProperty]
    private bool _showRegionWarning;

    [ObservableProperty]
    private string _regionWarningMessage = string.Empty;

    [RelayCommand]
    public void DismissRegionWarning()
    {
        ShowRegionWarning = false;
        RegionWarningMessage = string.Empty;
    }

    public string ApplyButtonTooltip =>
        IsGameRunning
            ? $"Close {SelectedGame.DisplayName} to apply changes."
            : (SelectedProfile == ActiveProfile
                ? "Selected profile is already active"
                : (SelectedProfile == BlockingProfile.AllRegions
                    ? "At least one server region must remain allowed"
                    : "Apply firewall rules for selected regions"));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplySettingsCommand))]
    [NotifyPropertyChangedFor(nameof(ShowGameRunningWarning))]
    [NotifyPropertyChangedFor(nameof(ApplyButtonTooltip))]
    private BlockingProfile _selectedProfile = BlockingProfile.AllowAll;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplySettingsCommand))]
    [NotifyPropertyChangedFor(nameof(IsFirewallActive))]
    [NotifyPropertyChangedFor(nameof(FirewallStatusText))]
    [NotifyPropertyChangedFor(nameof(FirewallStatusTooltip))]
    [NotifyPropertyChangedFor(nameof(ShowGameRunningWarning))]
    [NotifyPropertyChangedFor(nameof(ApplyButtonTooltip))]
    private BlockingProfile _activeProfile = BlockingProfile.AllowAll;

    private bool _isSyncingProfile;

    partial void OnActiveProfileChanged(BlockingProfile value)
    {
        if (_isSyncingProfile) return;
        _isSyncingProfile = true;
        try
        {
            SyncModeFromProfile(value, updateSelection: false);
            SyncRegionsFromProfile(value, updateSelection: false);
        }
        finally
        {
            _isSyncingProfile = false;
        }
    }

    partial void OnSelectedProfileChanged(BlockingProfile value)
    {
        if (_isSyncingProfile) return;
        _isSyncingProfile = true;
        try
        {
            SyncModeFromSelectedProfile(value);
            SyncRegionsFromProfile(value, updateSelection: true);
        }
        finally
        {
            _isSyncingProfile = false;
        }
    }

    /// <summary>
    /// Gets whether any blocking firewall rules are active.
    /// </summary>
    public bool IsFirewallActive => ActiveProfile != BlockingProfile.AllowAll;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllowAllSelected))]
    [NotifyPropertyChangedFor(nameof(IsBlockRegionSelected))]
    [NotifyPropertyChangedFor(nameof(IsAllowOnlyRegionSelected))]
    private ServerFilterMode _selectedFilterMode = ServerFilterMode.AllowAll;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllowAllActive))]
    [NotifyPropertyChangedFor(nameof(IsBlockRegionActive))]
    [NotifyPropertyChangedFor(nameof(IsAllowOnlyRegionActive))]
    private ServerFilterMode _activeFilterMode = ServerFilterMode.AllowAll;

    [ObservableProperty]
    private string _selectedBlockRegion = string.Empty;

    [ObservableProperty]
    private string _selectedAllowOnlyRegion = string.Empty;

    public IReadOnlyList<string> AvailableBlockRegions { get; } = new[] { "Asia", "Europe", "North America", "South America", "Oceania", "Middle East" };

    public IReadOnlyList<string> AvailableAllowOnlyRegions { get; } = new[] { "Europe", "Asia", "Middle East" };

    public bool IsAllowAllSelected => SelectedFilterMode == ServerFilterMode.AllowAll;
    public bool IsBlockRegionSelected => SelectedFilterMode == ServerFilterMode.BlockRegion;
    public bool IsAllowOnlyRegionSelected => SelectedFilterMode == ServerFilterMode.AllowOnlyRegion;

    public bool IsAllowAllActive => ActiveProfile == BlockingProfile.AllowAll;
    public bool IsBlockRegionActive => ActiveProfile is BlockingProfile.MiddleEast or BlockingProfile.Asia or BlockingProfile.Europe or BlockingProfile.NorthAmerica or BlockingProfile.SouthAmerica or BlockingProfile.Oceania;
    public bool IsAllowOnlyRegionActive => ActiveProfile is BlockingProfile.OutsideEurope or BlockingProfile.OutsideMiddleEast or BlockingProfile.OutsideAsia;

    partial void OnSelectedBlockRegionChanged(string value)
    {
        if (SelectedFilterMode == ServerFilterMode.BlockRegion)
        {
            SyncSelectedProfileFromMode();
        }
    }

    partial void OnSelectedAllowOnlyRegionChanged(string value)
    {
        if (SelectedFilterMode == ServerFilterMode.AllowOnlyRegion)
        {
            SyncSelectedProfileFromMode();
        }
    }

    /// <summary>
    /// Gets a concise title bar status text for the active firewall profile.
    /// </summary>
    public string FirewallStatusText => ActiveProfile switch
    {
        BlockingProfile.AllowAll => "All Allowed",
        BlockingProfile.MiddleEast => "Middle East Blocked",
        BlockingProfile.Asia => "Asia Blocked",
        BlockingProfile.Europe => "Europe Blocked",
        BlockingProfile.NorthAmerica => "North America Blocked",
        BlockingProfile.SouthAmerica => "South America Blocked",
        BlockingProfile.Oceania => "Oceania Blocked",
        BlockingProfile.OutsideEurope => "Europe Only",
        BlockingProfile.OutsideMiddleEast => "Middle East Only",
        BlockingProfile.OutsideAsia => "Asia Only",
        BlockingProfile.AllRegions => "All Blocked",
        _ => "All Allowed"
    };

    /// <summary>
    /// Gets an informative tooltip describing current firewall state for the selected game.
    /// </summary>
    public string FirewallStatusTooltip => ActiveProfile switch
    {
        BlockingProfile.AllowAll => $"{GameDisplayName}: All server regions allowed (no active blocking)",
        BlockingProfile.MiddleEast => $"{GameDisplayName}: Middle East servers blocked by Windows Firewall",
        BlockingProfile.Asia => $"{GameDisplayName}: Asia servers blocked by Windows Firewall",
        BlockingProfile.Europe => $"{GameDisplayName}: Europe servers blocked by Windows Firewall",
        BlockingProfile.NorthAmerica => $"{GameDisplayName}: North America servers blocked by Windows Firewall",
        BlockingProfile.SouthAmerica => $"{GameDisplayName}: South America servers blocked by Windows Firewall",
        BlockingProfile.Oceania => $"{GameDisplayName}: Oceania servers blocked by Windows Firewall",
        BlockingProfile.OutsideEurope => $"{GameDisplayName}: All servers outside Europe blocked by Windows Firewall",
        BlockingProfile.OutsideMiddleEast => $"{GameDisplayName}: All servers outside Middle East blocked by Windows Firewall",
        BlockingProfile.OutsideAsia => $"{GameDisplayName}: All servers outside Asia blocked by Windows Firewall",
        BlockingProfile.AllRegions => $"{GameDisplayName}: All server regions blocked by Windows Firewall",
        _ => $"{GameDisplayName}: Firewall status normal"
    };

    public ObservableCollection<ServerRegionItemViewModel> ServerRegions { get; } = new();

    [ObservableProperty]
    private string _blockedRegionsSummaryText = "Blocked: None";

    [ObservableProperty]
    private string _matchmakingSummaryText = "Matchmaking on: All servers";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplySettingsCommand))]
    private bool _isGameReady;

    [ObservableProperty]
    private string? _gameExecutablePath;

    [ObservableProperty]
    private string _gameStatusText = "Scanning for game...";

    [ObservableProperty]
    private string _gamePathTooltip = "Scanning system...";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplySettingsCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _progressMessage;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _hasStatusMessage;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _hasErrorMessage;

    private readonly ConcurrentDictionary<string, bool> _gameStaleness = new(StringComparer.OrdinalIgnoreCase);

    [ObservableProperty]
    private bool _isStale;

    [ObservableProperty]
    private string? _stalenessBannerText;

    [ObservableProperty]
    private bool _isSettingsViewActive;

    public DiagnosticsViewModel? Diagnostics { get; }

    public MainViewModel(
        IFirewallService firewallService,
        IGameRegistry gameRegistry,
        ISettingsService settingsService,
        IFileDialogService fileDialogService,
        IDiagnosticsDialogService? diagnosticsDialogService = null,
        DiagnosticsViewModel? diagnosticsViewModel = null,
        IGameProcessDetector? processDetector = null,
        ILogger<MainViewModel>? logger = null)
    {
        _firewallService = firewallService;
        _gameRegistry = gameRegistry;
        _settingsService = settingsService;
        _fileDialogService = fileDialogService;
        _diagnosticsDialogService = diagnosticsDialogService;
        Diagnostics = diagnosticsViewModel;
        _processDetector = processDetector;
        _logger = logger;

        _selectedGame = _gameRegistry.DefaultGame;
        _selectedGameId = _selectedGame.Id;
        _gameDisplayName = _selectedGame.DisplayName;

        ProfileCards = new ObservableCollection<ProfileCardViewModel>();
        foreach (var def in _selectedGame.SupportedProfiles)
        {
            ProfileCards.Add(ProfileCardViewModel.FromDefinition(def));
        }

        PopulateServerRegions(_selectedGameId);
        SyncModeFromProfile(_activeProfile, updateSelection: true);

        if (_processDetector != null)
        {
            try
            {
                _processPollingTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(2)
                };
                _processPollingTimer.Tick += (_, _) => CheckGameRunningState();
                _processPollingTimer.Start();
            }
            catch
            {
                // DispatcherTimer requires a Dispatcher; gracefully ignored in headless test environments
            }
        }
    }

    /// <summary>
    /// Initializes application state on startup.
    /// Performs startup reconciliation, sets initial selected game, and verifies firewall rules.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            _logger?.LogInformation("Initializing application...");

            IsSettingsViewActive = false;

            // 1. Reconcile startup state (clean up orphaned/interrupted rules)
            await _firewallService.ReconcileStartupStateAsync(cancellationToken);

            // 2. Load settings and select preferred game
            var settings = await _settingsService.LoadAsync(cancellationToken);
            var initialGameId = string.IsNullOrWhiteSpace(settings.SelectedGameId) ? "overwatch" : settings.SelectedGameId;
            var targetGame = _gameRegistry.GetGame(initialGameId) ?? _gameRegistry.DefaultGame;

            SelectedGame = targetGame;
            SelectedGameId = targetGame.Id;
            GameDisplayName = targetGame.DisplayName;
            IsOverwatchSelected = targetGame.Id.Equals("overwatch", StringComparison.OrdinalIgnoreCase);
            IsDeadlockSelected = targetGame.Id.Equals("deadlock", StringComparison.OrdinalIgnoreCase);
            IsDeadByDaylightSelected = targetGame.Id.Equals("deadbydaylight", StringComparison.OrdinalIgnoreCase);

            Diagnostics?.SetSelectedGame(targetGame.Id);

            ProfileCards.Clear();
            foreach (var def in targetGame.SupportedProfiles)
            {
                ProfileCards.Add(ProfileCardViewModel.FromDefinition(def));
            }

            // 3. Locate game executable
            await RefreshGameLocationAsync(cancellationToken);

            // 4. Detect active firewall profile for this game
            await RefreshActiveProfileAsync(cancellationToken);

            // 5. Populate server regions with verified active profile
            PopulateServerRegions(targetGame.Id);
            CheckGameRunningState();

            // 6. Staleness check if a blocking profile is active
            if (ActiveProfile != BlockingProfile.AllowAll && settings.CheckStalenessOnStartup)
            {
                var initialGame = targetGame;
                var initialProfile = ActiveProfile;
                var initialPath = GameExecutablePath;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await CheckStalenessAsync(initialGame, initialProfile, initialPath, CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogDebug(ex, "Server update check skipped.");
                    }
                }, CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to initialize application.");
            ShowError("Failed to initialize application state. Please check logs for details.");
        }
    }

    /// <summary>
    /// Switches the currently active game (e.g. Overwatch 2 vs Deadlock).
    /// Resolves target game path and active profile atomically to prevent intermediate/flickering states.
    /// </summary>
    [RelayCommand]
    public async Task SelectGameAsync(string gameId)
    {
        if (IsBusy) return;

        var targetGame = _gameRegistry.GetGame(gameId) ?? _gameRegistry.DefaultGame;
        if (targetGame.Id.Equals(SelectedGameId, StringComparison.OrdinalIgnoreCase) && ProfileCards.Count > 0)
        {
            return;
        }

        DismissError();
        DismissStatus();
        DismissRegionWarning();

        // 1. Resolve path and active firewall profile for target game first
        var targetPath = await ResolveGameExecutablePathAsync(targetGame);
        var detectedProfile = await _firewallService.GetActiveProfileAsync(targetPath);

        // 2. Publish new game and its state atomically in a single pass
        SelectedGame = targetGame;
        SelectedGameId = targetGame.Id;
        GameDisplayName = targetGame.DisplayName;
        IsOverwatchSelected = targetGame.Id.Equals("overwatch", StringComparison.OrdinalIgnoreCase);
        IsDeadlockSelected = targetGame.Id.Equals("deadlock", StringComparison.OrdinalIgnoreCase);
        IsDeadByDaylightSelected = targetGame.Id.Equals("deadbydaylight", StringComparison.OrdinalIgnoreCase);

        ApplyGameExecutableState(targetGame, targetPath);

        ActiveProfile = detectedProfile;
        SelectedProfile = detectedProfile;

        if (detectedProfile == BlockingProfile.AllowAll)
        {
            _gameStaleness[targetGame.Id] = false;
        }
        IsStale = _gameStaleness.TryGetValue(targetGame.Id, out var stale) && stale;
        StalenessBannerText = IsStale ? "Server information has updated." : null;

        Diagnostics?.SetSelectedGame(targetGame.Id);

        ProfileCards.Clear();
        foreach (var def in targetGame.SupportedProfiles)
        {
            ProfileCards.Add(ProfileCardViewModel.FromDefinition(def));
        }

        PopulateServerRegions(targetGame.Id);
        SyncModeFromProfile(detectedProfile, updateSelection: true);
        UpdateCardsActiveState();
        UpdateCardsSelectedState();
        CheckGameRunningState();
        ApplySettingsCommand.NotifyCanExecuteChanged();

        await _settingsService.UpdateAsync(s => s with { SelectedGameId = targetGame.Id });

        if (IsSettingsViewActive && Diagnostics != null)
        {
            _ = Diagnostics.LoadDiagnosticsAsync();
        }

        if (ActiveProfile != BlockingProfile.AllowAll && _settingsService.Current.CheckStalenessOnStartup)
        {
            var currentGame = targetGame;
            var currentProfile = detectedProfile;
            var currentPath = targetPath;
            _ = Task.Run(async () =>
            {
                try
                {
                    await CheckStalenessAsync(currentGame, currentProfile, currentPath, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "Server update check skipped.");
                }
            }, CancellationToken.None);
        }
    }

    /// <summary>
    /// Evaluates whether the Apply button should be enabled.
    /// Enabled only when the selected card differs from the active firewall state,
    /// and game executable is ready (unless selecting Allow All).
    /// </summary>
    public bool CanApplySettings()
    {
        if (IsBusy)
            return false;

        if (IsGameRunning)
            return false;

        if (SelectedProfile == ActiveProfile)
            return false;

        if (SelectedProfile != BlockingProfile.AllowAll && !IsGameReady)
            return false;

        if (SelectedProfile == BlockingProfile.AllRegions)
            return false;

        return true;
    }

    [RelayCommand]
    public void SelectFilterMode(string modeName)
    {
        if (IsBusy) return;

        if (Enum.TryParse<ServerFilterMode>(modeName, ignoreCase: true, out var mode))
        {
            SelectedFilterMode = mode;
            SyncSelectedProfileFromMode();
        }
    }

    [RelayCommand]
    public void SelectProfile(ProfileCardViewModel? card)
    {
        if (card == null || IsBusy)
            return;

        DismissRegionWarning();
        SelectedProfile = card.Profile;
        SyncModeFromSelectedProfile(card.Profile);
        UpdateCardsSelectedState();
        ApplySettingsCommand.NotifyCanExecuteChanged();
    }

    public void SyncSelectedProfileFromMode()
    {
        if (_isSyncingProfile) return;
        _isSyncingProfile = true;
        try
        {
            SelectedProfile = SelectedFilterMode switch
            {
                ServerFilterMode.AllowAll => BlockingProfile.AllowAll,
                ServerFilterMode.BlockRegion => SelectedBlockRegion switch
                {
                    "Middle East" => BlockingProfile.MiddleEast,
                    "Asia" => BlockingProfile.Asia,
                    "Europe" => BlockingProfile.Europe,
                    "North America" => BlockingProfile.NorthAmerica,
                    "South America" => BlockingProfile.SouthAmerica,
                    "Oceania" => BlockingProfile.Oceania,
                    _ => BlockingProfile.AllowAll
                },
                ServerFilterMode.AllowOnlyRegion => SelectedAllowOnlyRegion switch
                {
                    "Middle East" => BlockingProfile.OutsideMiddleEast,
                    "Asia" => BlockingProfile.OutsideAsia,
                    "Europe" => BlockingProfile.OutsideEurope,
                    _ => BlockingProfile.AllowAll
                },
                _ => BlockingProfile.AllowAll
            };

            UpdateCardsSelectedState();
            ApplySettingsCommand.NotifyCanExecuteChanged();
        }
        finally
        {
            _isSyncingProfile = false;
        }
    }

    public void SyncModeFromProfile(BlockingProfile profile, bool updateSelection = true)
    {
        switch (profile)
        {
            case BlockingProfile.AllowAll:
                ActiveFilterMode = ServerFilterMode.AllowAll;
                SelectedBlockRegion = string.Empty;
                SelectedAllowOnlyRegion = string.Empty;
                break;
            case BlockingProfile.MiddleEast:
                ActiveFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "Middle East";
                break;
            case BlockingProfile.Asia:
                ActiveFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "Asia";
                break;
            case BlockingProfile.Europe:
                ActiveFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "Europe";
                break;
            case BlockingProfile.NorthAmerica:
                ActiveFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "North America";
                break;
            case BlockingProfile.SouthAmerica:
                ActiveFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "South America";
                break;
            case BlockingProfile.Oceania:
                ActiveFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "Oceania";
                break;
            case BlockingProfile.OutsideEurope:
                ActiveFilterMode = ServerFilterMode.AllowOnlyRegion;
                SelectedAllowOnlyRegion = "Europe";
                break;
            case BlockingProfile.OutsideMiddleEast:
                ActiveFilterMode = ServerFilterMode.AllowOnlyRegion;
                SelectedAllowOnlyRegion = "Middle East";
                break;
            case BlockingProfile.OutsideAsia:
                ActiveFilterMode = ServerFilterMode.AllowOnlyRegion;
                SelectedAllowOnlyRegion = "Asia";
                break;
            case BlockingProfile.AllRegions:
                ActiveFilterMode = ServerFilterMode.BlockRegion;
                break;
            default:
                if (profile != BlockingProfile.AllowAll)
                {
                    ActiveFilterMode = ServerFilterMode.BlockRegion;
                }
                break;
        }

        if (updateSelection)
        {
            SelectedFilterMode = ActiveFilterMode;
        }

        OnPropertyChanged(nameof(IsAllowAllActive));
        OnPropertyChanged(nameof(IsBlockRegionActive));
        OnPropertyChanged(nameof(IsAllowOnlyRegionActive));
        OnPropertyChanged(nameof(IsAllowAllSelected));
        OnPropertyChanged(nameof(IsBlockRegionSelected));
        OnPropertyChanged(nameof(IsAllowOnlyRegionSelected));
    }

    private void SyncModeFromSelectedProfile(BlockingProfile profile)
    {
        switch (profile)
        {
            case BlockingProfile.AllowAll:
                SelectedFilterMode = ServerFilterMode.AllowAll;
                SelectedBlockRegion = string.Empty;
                SelectedAllowOnlyRegion = string.Empty;
                break;
            case BlockingProfile.MiddleEast:
                SelectedFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "Middle East";
                break;
            case BlockingProfile.Asia:
                SelectedFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "Asia";
                break;
            case BlockingProfile.Europe:
                SelectedFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "Europe";
                break;
            case BlockingProfile.NorthAmerica:
                SelectedFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "North America";
                break;
            case BlockingProfile.SouthAmerica:
                SelectedFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "South America";
                break;
            case BlockingProfile.Oceania:
                SelectedFilterMode = ServerFilterMode.BlockRegion;
                SelectedBlockRegion = "Oceania";
                break;
            case BlockingProfile.OutsideEurope:
                SelectedFilterMode = ServerFilterMode.AllowOnlyRegion;
                SelectedAllowOnlyRegion = "Europe";
                break;
            case BlockingProfile.OutsideMiddleEast:
                SelectedFilterMode = ServerFilterMode.AllowOnlyRegion;
                SelectedAllowOnlyRegion = "Middle East";
                break;
            case BlockingProfile.OutsideAsia:
                SelectedFilterMode = ServerFilterMode.AllowOnlyRegion;
                SelectedAllowOnlyRegion = "Asia";
                break;
            case BlockingProfile.AllRegions:
                SelectedFilterMode = ServerFilterMode.BlockRegion;
                break;
        }

        OnPropertyChanged(nameof(IsAllowAllSelected));
        OnPropertyChanged(nameof(IsBlockRegionSelected));
        OnPropertyChanged(nameof(IsAllowOnlyRegionSelected));
    }

    [RelayCommand(CanExecute = nameof(CanApplySettings))]
    public async Task ApplySettingsAsync()
    {
        await ApplyProfileInternalAsync(SelectedProfile, force: false);
    }

    [RelayCommand]
    public async Task UpdateStaleSettingsAsync()
    {
        if (IsBusy || ActiveProfile == BlockingProfile.AllowAll)
            return;

        SelectedProfile = ActiveProfile;
        UpdateCardsSelectedState();
        await ApplyProfileInternalAsync(ActiveProfile, force: true);
    }

    private async Task ApplyProfileInternalAsync(BlockingProfile targetProfile, bool force, CancellationToken cancellationToken = default)
    {
        if (IsBusy)
            return;

        DismissError();
        DismissStatus();
        DismissRegionWarning();

        if (CheckGameRunningState())
        {
            ShowError(GameRunningWarningMessage);
            return;
        }

        if (targetProfile == BlockingProfile.AllRegions)
        {
            RegionWarningMessage = $"At least one server region must remain allowed for {SelectedGame.DisplayName}.";
            ShowRegionWarning = true;
            return;
        }

        IsBusy = true;

        try
        {
            if (targetProfile == BlockingProfile.AllowAll)
            {
                ProgressMessage = "Applying settings...";
                _logger?.LogInformation("Allowing all servers for {Game}...", SelectedGame.DisplayName);

                var result = await _firewallService.AllowAllServersAsync(GameExecutablePath, cancellationToken);
                HandleApplyResult(result, targetProfile);
            }
            else
            {
                if (!IsGameReady || string.IsNullOrWhiteSpace(GameExecutablePath))
                {
                    ShowError($"{SelectedGame.DisplayName} wasn't found. Please locate your {SelectedGame.DisplayName} installation.");
                    return;
                }

                ProgressMessage = "Retrieving server information...";
                _logger?.LogInformation("Loading server data for {Game} ({Profile})...", SelectedGame.DisplayName, targetProfile);

                IReadOnlyList<CloudPrefix> targetPrefixes;
                try
                {
                    targetPrefixes = await SelectedGame.DataSource.GetPrefixesForProfileAsync(targetProfile, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Failed to load server data for {Game}.", SelectedGame.DisplayName);
                    ShowError("Couldn't update server information. Please check your Internet connection and try again. No changes were made.");
                    return;
                }

                if (targetPrefixes.Count == 0)
                {
                    _logger?.LogWarning("No server ranges found for {Game} ({Profile}).", SelectedGame.DisplayName, targetProfile);
                    ShowError("No server ranges were found for the selected region. No changes were made.");
                    return;
                }

                ProgressMessage = "Preparing server settings...";
                await Task.Delay(50, cancellationToken); // brief visual yield for UI smoothness

                ProgressMessage = "Applying settings...";
                _logger?.LogInformation("Applying server settings for {Game} ({Profile})...", SelectedGame.DisplayName, targetProfile);

                var result = await _firewallService.ApplyProfileAsync(
                    targetProfile,
                    targetPrefixes,
                    GameExecutablePath,
                    cancellationToken);

                HandleApplyResult(result, targetProfile);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to apply server settings for {Game}.", SelectedGame.DisplayName);
            ShowError($"Couldn't update {SelectedGame.DisplayName}'s server settings. Your previous settings have been preserved.");
        }
        finally
        {
            IsBusy = false;
            ProgressMessage = null;
            ApplySettingsCommand.NotifyCanExecuteChanged();
        }
    }

    private void HandleApplyResult(FirewallApplyResult result, BlockingProfile targetProfile)
    {
        if (result.Success)
        {
            ActiveProfile = result.ActiveProfile;
            SelectedProfile = result.ActiveProfile;
            SyncModeFromProfile(result.ActiveProfile, updateSelection: true);
            UpdateCardsActiveState();
            UpdateCardsSelectedState();

            _gameStaleness[SelectedGameId] = false;
            IsStale = false;
            StalenessBannerText = null;

            StatusMessage = GetSuccessMessageForProfile(ActiveProfile);
            HasStatusMessage = true;
        }
        else
        {
            if (result.RequiresElevation || result.Message.Contains("Permission was not granted", StringComparison.OrdinalIgnoreCase))
            {
                ShowError("Permission was not granted. No changes were made.");
            }
            else
            {
                ShowError($"Couldn't update {SelectedGame.DisplayName}'s server settings. Your previous settings have been preserved.");
            }
        }
    }

    [RelayCommand]
    public async Task BrowseGameExecutableAsync()
    {
        if (IsBusy)
            return;

        var selected = _fileDialogService.BrowseForGameExecutable(SelectedGame.DisplayName, SelectedGame.ExecutableName);
        if (string.IsNullOrWhiteSpace(selected))
            return;

        if (SelectedGame.Locator.ValidatePath(selected))
        {
            var gameLabel = SelectedGame.Id.Equals("overwatch", StringComparison.OrdinalIgnoreCase) ? "Overwatch" : SelectedGame.DisplayName;
            GameExecutablePath = selected;
            IsGameReady = true;
            GameStatusText = $"{gameLabel}: Ready";
            GamePathTooltip = selected;
            DismissError();

            await _settingsService.UpdateAsync(s => s.WithGameSettings(SelectedGame.Id, gs => gs with { CustomExecutablePath = selected }));
            _logger?.LogInformation("Game location for {Game} set to {Path}.", SelectedGame.DisplayName, selected);
            ApplySettingsCommand.NotifyCanExecuteChanged();
            await RefreshActiveProfileAsync();
        }
        else
        {
            ShowError($"The selected file is not a valid {Path.GetFileNameWithoutExtension(SelectedGame.ExecutableName)} executable.");
        }
    }

    public async Task<string?> ResolveGameExecutablePathAsync(GameDefinition game, CancellationToken cancellationToken = default)
    {
        var settings = await _settingsService.LoadAsync(cancellationToken);
        var gameSettings = settings.GetGameSettings(game.Id);

        if (!string.IsNullOrWhiteSpace(gameSettings.CustomExecutablePath) && File.Exists(gameSettings.CustomExecutablePath))
        {
            return gameSettings.CustomExecutablePath;
        }

        return await game.Locator.LocateExecutableAsync(cancellationToken);
    }

    public void ApplyGameExecutableState(GameDefinition game, string? detectedPath)
    {
        var gameLabel = game.Id.Equals("overwatch", StringComparison.OrdinalIgnoreCase) ? "Overwatch" : game.DisplayName;
        if (!string.IsNullOrWhiteSpace(detectedPath))
        {
            GameExecutablePath = detectedPath;
            IsGameReady = true;
            GameStatusText = $"{gameLabel}: Ready";
            GamePathTooltip = detectedPath;
        }
        else
        {
            GameExecutablePath = null;
            IsGameReady = false;
            GameStatusText = $"{gameLabel} not found";
            GamePathTooltip = $"Click Browse to locate {game.ExecutableName}";
        }

        ApplySettingsCommand.NotifyCanExecuteChanged();
    }

    public async Task RefreshGameLocationAsync(CancellationToken cancellationToken = default)
    {
        var detectedPath = await ResolveGameExecutablePathAsync(SelectedGame, cancellationToken);
        ApplyGameExecutableState(SelectedGame, detectedPath);
    }

    public async Task RefreshActiveProfileAsync(CancellationToken cancellationToken = default)
    {
        var detectedProfile = await _firewallService.GetActiveProfileAsync(GameExecutablePath, cancellationToken);
        ActiveProfile = detectedProfile;
        SelectedProfile = detectedProfile;
        if (detectedProfile == BlockingProfile.AllowAll)
        {
            _gameStaleness[SelectedGameId] = false;
            IsStale = false;
            StalenessBannerText = null;
        }
        SyncModeFromProfile(detectedProfile, updateSelection: true);
        UpdateCardsActiveState();
        UpdateCardsSelectedState();
        ApplySettingsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Checks whether active firewall rules have drifted from the latest published server ranges for the selected game.
    /// </summary>
    public Task CheckStalenessAsync(CancellationToken cancellationToken = default) =>
        CheckStalenessAsync(null, null, null, cancellationToken);

    /// <summary>
    /// Checks whether active firewall rules have drifted from the latest published server ranges for a specific game and profile.
    /// </summary>
    public async Task CheckStalenessAsync(
        GameDefinition? game,
        BlockingProfile? profile,
        string? exePath,
        CancellationToken cancellationToken = default)
    {
        var targetGame = game ?? SelectedGame;
        var targetProfile = profile ?? ActiveProfile;
        var targetPath = exePath ?? GameExecutablePath;

        if (targetProfile == BlockingProfile.AllowAll)
        {
            _gameStaleness[targetGame.Id] = false;
            UpdateStalenessUiState(targetGame.Id, false);
            return;
        }

        try
        {
            var feedPrefixes = await targetGame.DataSource.GetPrefixesForProfileAsync(targetProfile, cancellationToken);
            var managedRules = await _firewallService.GetManagedRulesAsync(cancellationToken);

            var activeRulesForGame = managedRules
                .Where(r => r.Metadata?.Profile == targetProfile
                         && r.Enabled
                         && (string.IsNullOrWhiteSpace(targetPath) || string.Equals(r.ProgramPath, targetPath, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (activeRulesForGame.Count == 0)
            {
                _gameStaleness[targetGame.Id] = true;
                UpdateStalenessUiState(targetGame.Id, true);
                return;
            }

            var activeAddresses = string.Join(",", activeRulesForGame.Select(r => r.RemoteAddressesString));
            var activeNetworks = FirewallAddressNormalizer.ParseRemoteAddresses(activeAddresses);

            var feedNetworks = feedPrefixes.Select(p => p.Network).ToHashSet();

            bool isStale = !FirewallAddressNormalizer.AreSetsEqual(activeNetworks, feedNetworks);
            _gameStaleness[targetGame.Id] = isStale;
            UpdateStalenessUiState(targetGame.Id, isStale);
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Server update check skipped.");
        }
    }

    private void UpdateStalenessUiState(string gameId, bool isStale)
    {
        void Apply()
        {
            if (SelectedGameId.Equals(gameId, StringComparison.OrdinalIgnoreCase))
            {
                IsStale = isStale;
                StalenessBannerText = isStale ? "Server information has updated." : null;
            }
        }

        var app = System.Windows.Application.Current;
        if (app != null && !app.Dispatcher.CheckAccess())
        {
            app.Dispatcher.InvokeAsync(Apply);
        }
        else
        {
            Apply();
        }
    }

    [RelayCommand]
    public void OpenDiagnostics()
    {
        IsSettingsViewActive = true;
        if (Diagnostics != null)
        {
            Diagnostics.SetSelectedGame(SelectedGameId);
            _ = Diagnostics.LoadDiagnosticsAsync();
        }
        _diagnosticsDialogService?.ShowDiagnosticsDialog();
    }

    [RelayCommand]
    public void OpenSettings() => OpenDiagnostics();

    [RelayCommand]
    public void CloseSettings()
    {
        IsSettingsViewActive = false;
    }

    [RelayCommand]
    public void ToggleSettings()
    {
        if (IsSettingsViewActive)
        {
            CloseSettings();
        }
        else
        {
            OpenDiagnostics();
        }
    }

    [RelayCommand]
    public void OpenLogsFolder()
    {
        try
        {
            var logDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GameServerBlocker",
                "Logs");

            if (!Directory.Exists(logDirectory))
            {
                Directory.CreateDirectory(logDirectory);
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = logDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to open logs folder.");
        }
    }

    [RelayCommand]
    public void DismissError()
    {
        HasErrorMessage = false;
        ErrorMessage = null;
    }

    [RelayCommand]
    public void DismissStatus()
    {
        HasStatusMessage = false;
        StatusMessage = null;
    }

    private void ShowError(string message)
    {
        ErrorMessage = message;
        HasErrorMessage = true;
        HasStatusMessage = false;
        StatusMessage = null;
    }

    private void UpdateCardsActiveState()
    {
        foreach (var card in ProfileCards)
        {
            card.IsActive = (card.Profile == ActiveProfile);
        }
    }

    private void UpdateCardsSelectedState()
    {
        foreach (var card in ProfileCards)
        {
            card.IsSelected = (card.Profile == SelectedProfile);
        }
    }

    private string GetSuccessMessageForProfile(BlockingProfile profile) => profile switch
    {
        BlockingProfile.AllowAll => "All servers are allowed (no active blocks).",
        BlockingProfile.MiddleEast => $"{SelectedGame.DisplayName}: Middle East servers are now blocked.",
        BlockingProfile.Asia => $"{SelectedGame.DisplayName}: Asia servers are now blocked.",
        BlockingProfile.Europe => $"{SelectedGame.DisplayName}: Europe servers are now blocked.",
        BlockingProfile.NorthAmerica => $"{SelectedGame.DisplayName}: North America servers are now blocked.",
        BlockingProfile.SouthAmerica => $"{SelectedGame.DisplayName}: South America servers are now blocked.",
        BlockingProfile.Oceania => $"{SelectedGame.DisplayName}: Oceania servers are now blocked.",
        BlockingProfile.OutsideEurope => $"{SelectedGame.DisplayName}: Europe only (all other regions blocked).",
        BlockingProfile.OutsideMiddleEast => $"{SelectedGame.DisplayName}: Middle East only (all other regions blocked).",
        BlockingProfile.OutsideAsia => $"{SelectedGame.DisplayName}: Asia only (all other regions blocked).",
        BlockingProfile.AllRegions => $"{SelectedGame.DisplayName}: All server regions are now blocked.",
        _ => "Settings applied successfully."
    };

    public void PopulateServerRegions(string gameId)
    {
        _isSyncingProfile = true;
        try
        {
            ServerRegions.Clear();
            if (gameId.Equals("deadlock", StringComparison.OrdinalIgnoreCase))
            {
                ServerRegions.Add(new ServerRegionItemViewModel("MiddleEast", "Middle East", "Dubai", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("Asia", "Asia", "Tokyo, Seoul, Singapore, Hong Kong, Mumbai", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("Europe", "Europe", "Frankfurt, Amsterdam, London, Paris, Madrid", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("NorthAmerica", "North America", "Virginia, Chicago, Los Angeles, Dallas, Seattle", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("SouthAmerica", "South America", "Sao Paulo, Santiago, Buenos Aires, Lima", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("Oceania", "Oceania", "Sydney", onChanged: OnRegionItemChanged));
            }
            else if (gameId.Equals("deadbydaylight", StringComparison.OrdinalIgnoreCase))
            {
                ServerRegions.Add(new ServerRegionItemViewModel(
                    "MiddleEast",
                    "Middle East",
                    "No servers in this region",
                    isAvailable: false,
                    tooltipText: "Dead by Daylight doesn't have servers in this region.",
                    onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("Asia", "Asia", "Tokyo, Seoul, Singapore, Mumbai", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("Europe", "Europe", "Frankfurt, London, Paris, Ireland", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("NorthAmerica", "North America", "Virginia, Ohio, Oregon, California", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("SouthAmerica", "South America", "Sao Paulo", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("Oceania", "Oceania", "Sydney, Melbourne", onChanged: OnRegionItemChanged));
            }
            else
            {
                ServerRegions.Add(new ServerRegionItemViewModel("MiddleEast", "Middle East", "Dubai, Doha, Dammam", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("Asia", "Asia", "Tokyo, Seoul, Singapore, Taiwan, Hong Kong", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("Europe", "Europe", "Frankfurt, Amsterdam, London, Paris, Madrid", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("NorthAmerica", "North America", "Chicago, Los Angeles, Washington, Virginia", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("SouthAmerica", "South America", "Sao Paulo, Santiago", onChanged: OnRegionItemChanged));
                ServerRegions.Add(new ServerRegionItemViewModel("Oceania", "Oceania", "Sydney, Melbourne", onChanged: OnRegionItemChanged));
            }
        }
        finally
        {
            _isSyncingProfile = false;
        }

        SyncRegionsFromProfile(ActiveProfile, updateSelection: true);
    }

    public void SyncRegionsFromProfile(BlockingProfile profile, bool updateSelection = true)
    {
        bool meActive = profile.HasFlag(BlockingProfile.MiddleEast)
                        || profile is BlockingProfile.OutsideEurope or BlockingProfile.OutsideAsia or BlockingProfile.AllRegions;
        bool asiaActive = profile.HasFlag(BlockingProfile.Asia)
                        || profile is BlockingProfile.OutsideEurope or BlockingProfile.OutsideMiddleEast or BlockingProfile.AllRegions;
        bool euActive = profile.HasFlag(BlockingProfile.Europe)
                        || profile is BlockingProfile.OutsideMiddleEast or BlockingProfile.OutsideAsia or BlockingProfile.AllRegions;
        bool naActive = profile.HasFlag(BlockingProfile.NorthAmerica)
                        || profile == BlockingProfile.AllRegions;
        bool saActive = profile.HasFlag(BlockingProfile.SouthAmerica)
                        || profile == BlockingProfile.AllRegions;
        bool oceActive = profile.HasFlag(BlockingProfile.Oceania)
                        || profile == BlockingProfile.AllRegions;

        foreach (var region in ServerRegions)
        {
            if (!region.IsAvailable)
            {
                region.IsActive = false;
                if (updateSelection)
                {
                    region.IsBlocked = false;
                }
                continue;
            }

            bool isBlocked = region.Id switch
            {
                "MiddleEast" => meActive,
                "Asia" => asiaActive,
                "Europe" => euActive,
                "NorthAmerica" => naActive,
                "SouthAmerica" => saActive,
                "Oceania" => oceActive,
                _ => false
            };

            region.IsActive = isBlocked;
            if (updateSelection)
            {
                region.IsBlocked = isBlocked;
            }
        }

        UpdateSummaryTexts();
    }

    /// <summary>
    /// Queries the process monitor to verify if the currently selected game is running.
    /// Updates IsGameRunning and notifies CanApplySettings commands.
    /// </summary>
    public bool CheckGameRunningState()
    {
        var isRunning = _processDetector?.IsGameRunning(SelectedGameId) ?? false;
        if (IsGameRunning != isRunning)
        {
            IsGameRunning = isRunning;
        }
        return isRunning;
    }

    public void Dispose()
    {
        _processPollingTimer?.Stop();
    }

    private void OnRegionItemChanged()
    {
        if (_isSyncingProfile) return;
        _isSyncingProfile = true;
        try
        {
            RecomputeProfileFromRegions();
        }
        finally
        {
            _isSyncingProfile = false;
        }
    }

    private void RecomputeProfileFromRegions()
    {
        bool meBlocked = ServerRegions.FirstOrDefault(r => r.Id == "MiddleEast")?.IsBlocked ?? false;
        bool asiaBlocked = ServerRegions.FirstOrDefault(r => r.Id == "Asia")?.IsBlocked ?? false;
        bool euBlocked = ServerRegions.FirstOrDefault(r => r.Id == "Europe")?.IsBlocked ?? false;
        bool naBlocked = ServerRegions.FirstOrDefault(r => r.Id == "NorthAmerica")?.IsBlocked ?? false;
        bool saBlocked = ServerRegions.FirstOrDefault(r => r.Id == "SouthAmerica")?.IsBlocked ?? false;
        bool oceBlocked = ServerRegions.FirstOrDefault(r => r.Id == "Oceania")?.IsBlocked ?? false;

        int blockedCount = (meBlocked ? 1 : 0) + (asiaBlocked ? 1 : 0) + (euBlocked ? 1 : 0) + (naBlocked ? 1 : 0) + (saBlocked ? 1 : 0) + (oceBlocked ? 1 : 0);
        int availableCount = ServerRegions.Count(r => r.IsAvailable);

        if (blockedCount == availableCount && availableCount > 0)
        {
            SelectedProfile = BlockingProfile.AllRegions;
        }
        else if (blockedCount == 0)
        {
            SelectedProfile = BlockingProfile.AllowAll;
        }
        else if (blockedCount == 1)
        {
            if (meBlocked) SelectedProfile = BlockingProfile.MiddleEast;
            else if (asiaBlocked) SelectedProfile = BlockingProfile.Asia;
            else if (euBlocked) SelectedProfile = BlockingProfile.Europe;
            else if (naBlocked) SelectedProfile = BlockingProfile.NorthAmerica;
            else if (saBlocked) SelectedProfile = BlockingProfile.SouthAmerica;
            else if (oceBlocked) SelectedProfile = BlockingProfile.Oceania;
        }
        else
        {
            BlockingProfile p = BlockingProfile.AllowAll;
            if (meBlocked) p |= BlockingProfile.MiddleEast;
            if (asiaBlocked) p |= BlockingProfile.Asia;
            if (euBlocked) p |= BlockingProfile.Europe;
            if (naBlocked) p |= BlockingProfile.NorthAmerica;
            if (saBlocked) p |= BlockingProfile.SouthAmerica;
            if (oceBlocked) p |= BlockingProfile.Oceania;
            SelectedProfile = p;
        }

        SyncModeFromSelectedProfile(SelectedProfile);
        UpdateSummaryTexts();
        UpdateCardsSelectedState();
        ApplySettingsCommand.NotifyCanExecuteChanged();
    }

    private void UpdateSummaryTexts()
    {
        var availableRegions = ServerRegions.Where(r => r.IsAvailable).ToList();
        var blocked = availableRegions.Where(r => r.IsBlocked).Select(r => r.Name).ToList();
        var allowed = availableRegions.Where(r => !r.IsBlocked).Select(r => r.Name).ToList();

        BlockedRegionsSummaryText = blocked.Count switch
        {
            0 => "Blocked: None",
            _ when availableRegions.Count > 0 && blocked.Count == availableRegions.Count => "Blocked: All regions",
            _ => $"Blocked: {string.Join(", ", blocked)}"
        };

        MatchmakingSummaryText = allowed.Count switch
        {
            0 => "Matchmaking on: No servers (all blocked)",
            _ when availableRegions.Count > 0 && allowed.Count == availableRegions.Count => "Matchmaking on: All servers",
            _ => $"Matchmaking on: {string.Join(", ", allowed)}"
        };
    }

    [RelayCommand]
    public void ToggleRegion(ServerRegionItemViewModel? region)
    {
        if (region == null || !region.IsAvailable || IsBusy) return;

        // Prevent blocking all available server regions (at least one must remain allowed)
        if (!region.IsBlocked)
        {
            var allowedCount = ServerRegions.Count(r => r.IsAvailable && !r.IsBlocked);
            if (allowedCount <= 1)
            {
                RegionWarningMessage = $"At least one server region must remain allowed for {SelectedGame.DisplayName}.";
                ShowRegionWarning = true;
                return;
            }
        }

        DismissRegionWarning();
        region.IsBlocked = !region.IsBlocked;
    }

    [RelayCommand]
    public void AllowAllRegions()
    {
        if (IsBusy) return;
        DismissRegionWarning();
        _isSyncingProfile = true;
        try
        {
            foreach (var region in ServerRegions)
            {
                region.IsBlocked = false;
            }
        }
        finally
        {
            _isSyncingProfile = false;
        }
        RecomputeProfileFromRegions();
    }

    [RelayCommand]
    public void BlockAllRegions()
    {
        if (IsBusy) return;
        _isSyncingProfile = true;
        try
        {
            foreach (var region in ServerRegions)
            {
                if (region.IsAvailable)
                {
                    region.IsBlocked = true;
                }
            }
        }
        finally
        {
            _isSyncingProfile = false;
        }
        RecomputeProfileFromRegions();
    }
}
