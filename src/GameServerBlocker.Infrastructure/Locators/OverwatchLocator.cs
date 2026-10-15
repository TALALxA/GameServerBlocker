using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Locators;

/// <summary>
/// Implements the multi-step detection chain for locating Overwatch installations across the system.
/// </summary>
public sealed class OverwatchLocator : IOverwatchLocator, IGameLocator
{
    private readonly ISettingsService _settingsService;
    private readonly ILogger<OverwatchLocator>? _logger;
    private readonly ConcurrentDictionary<string, byte> _loggedPaths = new(StringComparer.OrdinalIgnoreCase);

    public OverwatchLocator(ISettingsService settingsService, ILogger<OverwatchLocator>? logger = null)
    {
        _settingsService = settingsService;
        _logger = logger;
    }

    /// <summary>
    /// Executes the full detection chain: Custom settings -> Running process -> Battle.net Registry -> Steam -> Common paths.
    /// Returns all valid distinct installations found.
    /// </summary>
    public async Task<IReadOnlyList<OverwatchInstallation>> DetectInstallationsAsync(CancellationToken cancellationToken = default)
    {
        var discovered = new List<OverwatchInstallation>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddIfValid(string path, OverwatchInstallSource source, string displayName)
        {
            if (!string.IsNullOrWhiteSpace(path) && ValidatePath(path))
            {
                var fullPath = Path.GetFullPath(path);
                if (seenPaths.Add(fullPath))
                {
                    if (_loggedPaths.TryAdd(fullPath, 0))
                    {
                        _logger?.LogInformation("Found Overwatch 2 installation at {Path}", fullPath);
                    }
                    discovered.Add(new OverwatchInstallation(fullPath, source, displayName, Exists: true));
                }
            }
        }

        // 1. Saved custom path from settings
        var settings = await _settingsService.LoadAsync(cancellationToken);
        var customPath = settings.GetGameSettings("overwatch").CustomExecutablePath;
        if (!string.IsNullOrWhiteSpace(customPath))
        {
            AddIfValid(customPath, OverwatchInstallSource.CustomBrowse, "Custom Path");
        }

        // 2. Currently running Overwatch process
        var processPath = TryGetRunningProcessPath();
        if (processPath != null)
        {
            AddIfValid(processPath, OverwatchInstallSource.RunningProcess, "Running Process");
        }

        // 3. Windows Uninstall Registry (Battle.net)
        foreach (var registryPath in FindBattleNetFromRegistry())
        {
            AddIfValid(registryPath, OverwatchInstallSource.BattleNetRegistry, "Battle.net (Registry)");
        }

        // 4. Steam installation and library folders
        foreach (var steamPath in FindFromSteamLibraries())
        {
            AddIfValid(steamPath, OverwatchInstallSource.SteamLibrary, "Steam");
        }

        // 5. Default common installation directories
        foreach (var defaultPath in GetDefaultCommonPaths())
        {
            AddIfValid(defaultPath, OverwatchInstallSource.DefaultDirectory, "Default Location");
        }

        return discovered;
    }

    /// <summary>
    /// Implements IGameLocator.DetectInstallationsAsync mapping to the unified GameInstallation model.
    /// </summary>
    async Task<IReadOnlyList<GameInstallation>> IGameLocator.DetectInstallationsAsync(CancellationToken cancellationToken)
    {
        var discovered = await DetectInstallationsAsync(cancellationToken);
        return discovered.Select(inst => new GameInstallation(
            inst.ExecutablePath,
            (GameInstallSource)inst.Source,
            inst.DisplayName,
            inst.Exists)).ToList();
    }

    /// <summary>
    /// Locates the primary Overwatch executable path.
    /// </summary>
    public async Task<string?> LocateExecutableAsync(CancellationToken cancellationToken = default)
    {
        var discovered = await DetectInstallationsAsync(cancellationToken);
        return discovered.FirstOrDefault(i => i.Exists)?.ExecutablePath;
    }

    /// <summary>
    /// Validates whether the specified path exists, is an Overwatch.exe executable, and has a Blizzard Authenticode certificate if signed.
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
            if (!fileName.Equals("Overwatch.exe", StringComparison.OrdinalIgnoreCase))
                return false;

            // Optional Authenticode verification if signed
            if (HasAuthenticodeCertificate(path))
            {
                return IsSignedByBlizzard(path);
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Failed to validate candidate path {Path}", path);
            return false;
        }
    }

    private string? TryGetRunningProcessPath()
    {
        try
        {
            var processes = Process.GetProcessesByName("Overwatch");
            foreach (var proc in processes)
            {
                using (proc)
                {
                    var path = ProcessPathQuery.TryGetProcessPath(proc);
                    if (path != null && ValidatePath(path))
                        return path;
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Error checking running Overwatch processes.");
        }

        return null;
    }

    private IEnumerable<string> FindBattleNetFromRegistry()
    {
        var candidates = new List<string>();

        string[] registryRoots =
        [
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Overwatch",
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Overwatch"
        ];

        foreach (var subKey in registryRoots)
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(subKey);
                if (key != null)
                {
                    var installLocation = key.GetValue("InstallLocation") as string;
                    if (!string.IsNullOrWhiteSpace(installLocation))
                    {
                        candidates.Add(Path.Combine(installLocation, "_retail_", "Overwatch.exe"));
                        candidates.Add(Path.Combine(installLocation, "Overwatch.exe"));
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Error reading registry key {Key}", subKey);
            }
        }

        return candidates;
    }

    private IEnumerable<string> FindFromSteamLibraries()
    {
        try
        {
            return SteamAppScanner.FindCandidates("Overwatch", Path.Combine("_retail_", "Overwatch.exe"), "Overwatch.exe");
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Error inspecting Steam library folders.");
            return Enumerable.Empty<string>();
        }
    }

    private static IEnumerable<string> GetDefaultCommonPaths()
    {
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        return
        [
            Path.Combine(programFilesX86, "Overwatch", "_retail_", "Overwatch.exe"),
            Path.Combine(programFiles, "Overwatch", "_retail_", "Overwatch.exe"),
            Path.Combine(programFilesX86, "Overwatch", "Overwatch.exe"),
            Path.Combine(programFiles, "Overwatch", "Overwatch.exe")
        ];
    }

#pragma warning disable SYSLIB0057 // X509Certificate.CreateFromSignedFile is necessary for PE Authenticode signatures
    private static bool HasAuthenticodeCertificate(string path)
    {
        try
        {
            using var cert = X509Certificate.CreateFromSignedFile(path);
            return cert != null;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSignedByBlizzard(string path)
    {
        try
        {
            using var cert = X509Certificate.CreateFromSignedFile(path);
            return cert.Subject.Contains("Blizzard Entertainment", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return true; // Don't block if signature parsing is unsupported in environment
        }
    }
#pragma warning restore SYSLIB0057
}
