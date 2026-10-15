using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Locators;

/// <summary>
/// Implements detection chain for locating Dead by Daylight installations
/// (DeadByDaylight-Win64-Shipping.exe / DeadByDaylight.exe).
/// </summary>
public sealed class DeadByDaylightLocator : IGameLocator
{
    private readonly ISettingsService _settingsService;
    private readonly ILogger<DeadByDaylightLocator>? _logger;
    private readonly ConcurrentDictionary<string, byte> _loggedPaths = new(StringComparer.OrdinalIgnoreCase);

    public DeadByDaylightLocator(ISettingsService settingsService, ILogger<DeadByDaylightLocator>? logger = null)
    {
        _settingsService = settingsService;
        _logger = logger;
    }

    /// <summary>
    /// Executes the full detection chain: Custom settings -> Running process -> Steam libraries -> Epic Games -> Default folders.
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
                        _logger?.LogInformation("Found Dead by Daylight installation at {Path}", fullPath);
                    }
                    discovered.Add(new GameInstallation(fullPath, source, displayName, Exists: true));
                }
            }
        }

        // 1. Saved custom path from settings
        var settings = await _settingsService.LoadAsync(cancellationToken);
        var dbdSettings = settings.GetGameSettings("deadbydaylight");
        if (!string.IsNullOrWhiteSpace(dbdSettings.CustomExecutablePath))
        {
            AddIfValid(dbdSettings.CustomExecutablePath, GameInstallSource.CustomBrowse, "Custom Path");
        }

        // 2. Currently running Dead by Daylight process
        var processPath = TryGetRunningProcessPath();
        if (processPath != null)
        {
            AddIfValid(processPath, GameInstallSource.RunningProcess, "Running Process");
        }

        // 3. Steam installation and library folders
        foreach (var steamPath in FindFromSteamLibraries())
        {
            AddIfValid(steamPath, GameInstallSource.SteamLibrary, "Steam");
        }

        // 4. Epic Games library paths
        foreach (var epicPath in FindFromEpicGames())
        {
            AddIfValid(epicPath, GameInstallSource.DefaultDirectory, "Epic Games");
        }

        // 5. Default common installation directories
        foreach (var defaultPath in GetDefaultCommonPaths())
        {
            AddIfValid(defaultPath, GameInstallSource.DefaultDirectory, "Default Location");
        }

        return discovered;
    }

    /// <summary>
    /// Locates the primary executable path for Dead by Daylight.
    /// Prefers the shipping binary DeadByDaylight-Win64-Shipping.exe over the root launcher.
    /// </summary>
    public async Task<string?> LocateExecutableAsync(CancellationToken cancellationToken = default)
    {
        var discovered = await DetectInstallationsAsync(cancellationToken);
        var shipping = discovered.FirstOrDefault(i =>
            i.Exists && Path.GetFileName(i.ExecutablePath).Equals("DeadByDaylight-Win64-Shipping.exe", StringComparison.OrdinalIgnoreCase));

        return shipping?.ExecutablePath ?? discovered.FirstOrDefault(i => i.Exists)?.ExecutablePath;
    }

    /// <summary>
    /// Validates whether the specified path exists and is a valid Dead by Daylight executable.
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
            bool isDbdBinary = fileName.Equals("DeadByDaylight-Win64-Shipping.exe", StringComparison.OrdinalIgnoreCase)
                            || fileName.Equals("DeadByDaylight.exe", StringComparison.OrdinalIgnoreCase);

            if (!isDbdBinary)
                return false;

            if (HasAuthenticodeCertificate(path))
            {
                return IsSignedByBehaviour(path);
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Failed to validate candidate Dead by Daylight path {Path}", path);
            return false;
        }
    }

    private string? TryGetRunningProcessPath()
    {
        try
        {
            string[] targetProcessNames = ["DeadByDaylight-Win64-Shipping", "DeadByDaylight"];
            foreach (var procName in targetProcessNames)
            {
                var processes = Process.GetProcessesByName(procName);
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
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Error checking running Dead by Daylight processes.");
        }

        return null;
    }

    private IEnumerable<string> FindFromSteamLibraries()
    {
        try
        {
            var candidates = new List<string>();

            candidates.AddRange(SteamAppScanner.FindCandidates(
                "Dead by Daylight",
                Path.Combine("DeadByDaylight", "Binaries", "Win64", "DeadByDaylight-Win64-Shipping.exe"),
                Path.Combine("DeadByDaylight", "Binaries", "Win64", "DeadByDaylight.exe"),
                "DeadByDaylight-Win64-Shipping.exe",
                "DeadByDaylight.exe"));

            candidates.AddRange(SteamAppScanner.FindCandidates(
                "DeadByDaylight",
                Path.Combine("DeadByDaylight", "Binaries", "Win64", "DeadByDaylight-Win64-Shipping.exe"),
                Path.Combine("DeadByDaylight", "Binaries", "Win64", "DeadByDaylight.exe"),
                "DeadByDaylight-Win64-Shipping.exe",
                "DeadByDaylight.exe"));

            return candidates;
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Error inspecting Steam library folders for Dead by Daylight.");
            return Enumerable.Empty<string>();
        }
    }

    private static IEnumerable<string> FindFromEpicGames()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        return
        [
            Path.Combine(programFiles, "Epic Games", "DeadByDaylight", "DeadByDaylight", "Binaries", "Win64", "DeadByDaylight-Win64-Shipping.exe"),
            Path.Combine(programFilesX86, "Epic Games", "DeadByDaylight", "DeadByDaylight", "Binaries", "Win64", "DeadByDaylight-Win64-Shipping.exe"),
            Path.Combine(programFiles, "Epic Games", "DeadByDaylight", "DeadByDaylight.exe"),
            Path.Combine(programFilesX86, "Epic Games", "DeadByDaylight", "DeadByDaylight.exe")
        ];
    }

    private static IEnumerable<string> GetDefaultCommonPaths()
    {
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        return
        [
            Path.Combine(programFilesX86, "Steam", "steamapps", "common", "Dead by Daylight", "DeadByDaylight", "Binaries", "Win64", "DeadByDaylight-Win64-Shipping.exe"),
            Path.Combine(programFiles, "Steam", "steamapps", "common", "Dead by Daylight", "DeadByDaylight", "Binaries", "Win64", "DeadByDaylight-Win64-Shipping.exe"),
            Path.Combine(programFilesX86, "Steam", "steamapps", "common", "Dead by Daylight", "DeadByDaylight.exe"),
            Path.Combine(programFiles, "Steam", "steamapps", "common", "Dead by Daylight", "DeadByDaylight.exe")
        ];
    }

#pragma warning disable SYSLIB0057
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

    private static bool IsSignedByBehaviour(string path)
    {
        try
        {
            using var cert = X509Certificate.CreateFromSignedFile(path);
            if (cert == null) return true;

            var subject = cert.Subject ?? string.Empty;
            return subject.Contains("Behaviour", StringComparison.OrdinalIgnoreCase)
                || subject.Contains("Starbreeze", StringComparison.OrdinalIgnoreCase)
                || subject.Contains("EasyAntiCheat", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return true;
        }
    }
#pragma warning restore SYSLIB0057
}
