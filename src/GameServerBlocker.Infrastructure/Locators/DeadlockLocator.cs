using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Locators;

/// <summary>
/// Implements detection chain for locating Valve Deadlock installations (project8.exe / deadlock.exe).
/// </summary>
public sealed class DeadlockLocator : IGameLocator
{
    private readonly ISettingsService _settingsService;
    private readonly ILogger<DeadlockLocator>? _logger;
    private readonly ConcurrentDictionary<string, byte> _loggedPaths = new(StringComparer.OrdinalIgnoreCase);

    public DeadlockLocator(ISettingsService settingsService, ILogger<DeadlockLocator>? logger = null)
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
                        _logger?.LogInformation("Found Deadlock installation at {Path}", fullPath);
                    }
                    discovered.Add(new GameInstallation(fullPath, source, displayName, Exists: true));
                }
            }
        }

        // 1. Saved custom path from settings
        var settings = await _settingsService.LoadAsync(cancellationToken);
        var deadlockSettings = settings.GetGameSettings("deadlock");
        if (!string.IsNullOrWhiteSpace(deadlockSettings.CustomExecutablePath))
        {
            AddIfValid(deadlockSettings.CustomExecutablePath, GameInstallSource.CustomBrowse, "Custom Path");
        }

        // 2. Currently running Deadlock process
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

        // 4. Default common installation directories
        foreach (var defaultPath in GetDefaultCommonPaths())
        {
            AddIfValid(defaultPath, GameInstallSource.DefaultDirectory, "Default Location");
        }

        return discovered;
    }

    /// <summary>
    /// Locates the primary executable path for Deadlock.
    /// </summary>
    public async Task<string?> LocateExecutableAsync(CancellationToken cancellationToken = default)
    {
        var discovered = await DetectInstallationsAsync(cancellationToken);
        return discovered.FirstOrDefault(i => i.Exists)?.ExecutablePath;
    }

    /// <summary>
    /// Validates whether the specified path exists and is a valid Deadlock executable.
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
            bool isDeadlockBinary = fileName.Equals("project8.exe", StringComparison.OrdinalIgnoreCase)
                                 || fileName.Equals("deadlock.exe", StringComparison.OrdinalIgnoreCase);

            if (!isDeadlockBinary)
                return false;

            if (HasAuthenticodeCertificate(path))
            {
                return IsSignedByValve(path);
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Failed to validate candidate Deadlock path {Path}", path);
            return false;
        }
    }

    private string? TryGetRunningProcessPath()
    {
        try
        {
            string[] targetProcessNames = ["project8", "deadlock"];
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
            _logger?.LogDebug(ex, "Error checking running Deadlock processes.");
        }

        return null;
    }

    private IEnumerable<string> FindFromSteamLibraries()
    {
        try
        {
            return SteamAppScanner.FindCandidates(
                "Deadlock",
                Path.Combine("game", "bin", "win64", "project8.exe"),
                Path.Combine("game", "bin", "win64", "deadlock.exe"),
                "project8.exe",
                "deadlock.exe");
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Error inspecting Steam library folders for Deadlock.");
            return Enumerable.Empty<string>();
        }
    }

    private static IEnumerable<string> GetDefaultCommonPaths()
    {
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        return
        [
            Path.Combine(programFilesX86, "Steam", "steamapps", "common", "Deadlock", "game", "bin", "win64", "project8.exe"),
            Path.Combine(programFiles, "Steam", "steamapps", "common", "Deadlock", "game", "bin", "win64", "project8.exe"),
            Path.Combine(programFilesX86, "Steam", "steamapps", "common", "Deadlock", "game", "bin", "win64", "deadlock.exe"),
            Path.Combine(programFiles, "Steam", "steamapps", "common", "Deadlock", "game", "bin", "win64", "deadlock.exe")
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

    private static bool IsSignedByValve(string path)
    {
        try
        {
            using var cert = X509Certificate.CreateFromSignedFile(path);
            return cert.Subject.Contains("Valve", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return true;
        }
    }
#pragma warning restore SYSLIB0057
}
