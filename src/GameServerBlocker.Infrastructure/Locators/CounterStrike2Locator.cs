using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Locators;

/// <summary>
/// Implements detection chain for locating Valve Counter-Strike 2 installations (cs2.exe).
/// Dynamically scans saved paths, running processes, all configured Steam libraries across drives, and default folders.
/// </summary>
public sealed class CounterStrike2Locator : IGameLocator
{
    private static readonly string[] TargetProcessNames = ["cs2"];

    private readonly ISettingsService _settingsService;
    private readonly ILogger<CounterStrike2Locator>? _logger;
    private readonly ConcurrentDictionary<string, byte> _loggedPaths = new(StringComparer.OrdinalIgnoreCase);

    public CounterStrike2Locator(ISettingsService settingsService, ILogger<CounterStrike2Locator>? logger = null)
    {
        _settingsService = settingsService;
        _logger = logger;
    }

    /// <summary>
    /// Executes the full detection chain: Custom settings -> Running process -> Steam libraries -> Default folders.
    /// </summary>
    public async Task<IReadOnlyList<GameInstallation>> DetectInstallationsAsync(CancellationToken cancellationToken = default)
    {
        var discovered = new List<GameInstallation>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddIfValid(string path, GameInstallSource source, string displayName)
        {
            if (!string.IsNullOrWhiteSpace(path) && ValidatePath(path))
            {
                var fullPath = Path.GetFullPath(path);
                if (seenPaths.Add(fullPath))
                {
                    if (_loggedPaths.TryAdd(fullPath, 0))
                    {
                        _logger?.LogInformation("Found Counter-Strike 2 installation at {Path}", fullPath);
                    }
                    discovered.Add(new GameInstallation(fullPath, source, displayName, Exists: true));
                }
            }
        }

        // 1. Saved custom path from settings
        var settings = await _settingsService.LoadAsync(cancellationToken);
        var cs2Settings = settings.GetGameSettings("cs2");
        if (!string.IsNullOrWhiteSpace(cs2Settings.CustomExecutablePath))
        {
            AddIfValid(cs2Settings.CustomExecutablePath, GameInstallSource.CustomBrowse, "Custom Path");
        }

        cancellationToken.ThrowIfCancellationRequested();

        // 2. Currently running Counter-Strike 2 process
        var processPath = TryGetRunningProcessPath();
        if (processPath != null)
        {
            AddIfValid(processPath, GameInstallSource.RunningProcess, "Running Process");
        }

        cancellationToken.ThrowIfCancellationRequested();

        // 3. Steam installation and all configured library folders (via Steam registry + libraryfolders.vdf)
        foreach (var steamPath in FindFromSteamLibraries())
        {
            AddIfValid(steamPath, GameInstallSource.SteamLibrary, "Steam");
        }

        // 4. Default common installation directories
        foreach (var defaultPath in GetDefaultCommonPaths())
        {
            AddIfValid(defaultPath, GameInstallSource.DefaultDirectory, "Default Location");
        }

        return discovered;
    }

    /// <summary>
    /// Locates the primary executable path for Counter-Strike 2.
    /// </summary>
    public async Task<string?> LocateExecutableAsync(CancellationToken cancellationToken = default)
    {
        var discovered = await DetectInstallationsAsync(cancellationToken);
        return discovered.FirstOrDefault(i => i.Exists)?.ExecutablePath;
    }

    /// <summary>
    /// Validates whether the specified path exists and is a valid Counter-Strike 2 executable.
    /// </summary>
    public bool ValidatePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            if (!File.Exists(path))
                return false;

            var fileName = Path.GetFileName(path);
            if (!fileName.Equals("cs2.exe", StringComparison.OrdinalIgnoreCase))
                return false;

            return AuthenticodeVerifier.IsUnsignedOrSignedBy(path, "Valve");
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Failed to validate candidate Counter-Strike 2 path {Path}", path);
            return false;
        }
    }

    private string? TryGetRunningProcessPath()
    {
        try
        {
            return ProcessPathQuery.TryGetRunningProcessPath(TargetProcessNames, ValidatePath);
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Error checking running Counter-Strike 2 processes.");
            return null;
        }
    }

    private IEnumerable<string> FindFromSteamLibraries()
    {
        try
        {
            return SteamAppScanner.FindCandidates(
                "Counter-Strike Global Offensive",
                Path.Combine("game", "bin", "win64", "cs2.exe"),
                "cs2.exe");
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Error inspecting Steam library folders for Counter-Strike 2.");
            return Enumerable.Empty<string>();
        }
    }

    private static IEnumerable<string> GetDefaultCommonPaths()
    {
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        return
        [
            Path.Combine(programFilesX86, "Steam", "steamapps", "common", "Counter-Strike Global Offensive", "game", "bin", "win64", "cs2.exe"),
            Path.Combine(programFiles, "Steam", "steamapps", "common", "Counter-Strike Global Offensive", "game", "bin", "win64", "cs2.exe")
        ];
    }
}
