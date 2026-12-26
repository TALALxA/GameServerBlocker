using System.Text.Json;
using Microsoft.Win32;

namespace GameServerBlocker.Infrastructure.Locators;

/// <summary>
/// Dynamically discovers Epic Games Launcher game installations across drives,
/// including games moved to another disk via the Epic Games Launcher.
/// </summary>
public static class EpicGamesAppScanner
{
    /// <summary>
    /// Generates candidate executable paths for a game installed via Epic Games Launcher.
    /// Scans Epic manifests (.item), LauncherInstalled.dat, Epic Launcher config, and fixed drives.
    /// </summary>
    public static IEnumerable<string> FindCandidates(
        IReadOnlyList<string> folderNames,
        params string[] relativeExecutablePaths)
    {
        var installRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Epic Games manifests (.item JSON files) - updated automatically when games are moved
        foreach (var root in ReadManifestInstallLocations(folderNames))
        {
            installRoots.Add(root);
        }

        // 2. LauncherInstalled.dat - Epic's installed-app index
        foreach (var root in ReadLauncherInstalledDat(folderNames))
        {
            installRoots.Add(root);
        }

        // 3. Epic Launcher DefaultAppInstallLocation + common Epic Games library folders across all ready fixed drives
        var libraryDirs = GetEpicLibraryRootDirectories();
        foreach (var libDir in libraryDirs)
        {
            foreach (var folderName in folderNames)
            {
                var candidateRoot = Path.Combine(libDir, folderName);
                if (Directory.Exists(candidateRoot))
                {
                    installRoots.Add(candidateRoot);
                }
            }
        }

        var candidates = new List<string>();
        foreach (var root in installRoots)
        {
            foreach (var relPath in relativeExecutablePaths)
            {
                candidates.Add(Path.Combine(root, relPath));
            }
        }

        return candidates;
    }

    public static IReadOnlyList<string> ParseManifestInstallLocationsFromJson(
        string jsonContent,
        IReadOnlyList<string> folderNames)
    {
        var results = new List<string>();
        if (string.IsNullOrWhiteSpace(jsonContent))
            return results;

        try
        {
            using var doc = JsonDocument.Parse(jsonContent);
            var root = doc.RootElement;

            // Format A: Single .item manifest file
            if (root.ValueKind == JsonValueKind.Object)
            {
                TryExtractMatchingLocation(root, folderNames, results);

                // Format B: LauncherInstalled.dat ("InstallationList": [ { "InstallLocation": "...", ... } ])
                if (root.TryGetProperty("InstallationList", out var listProp) &&
                    listProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var entry in listProp.EnumerateArray())
                    {
                        if (entry.ValueKind == JsonValueKind.Object)
                        {
                            TryExtractMatchingLocation(entry, folderNames, results);
                        }
                    }
                }
            }
        }
        catch
        {
            // Ignore malformed manifest JSON
        }

        return results;
    }

    private static void TryExtractMatchingLocation(
        JsonElement obj,
        IReadOnlyList<string> folderNames,
        List<string> destination)
    {
        string? installLocation = TryGetStringProperty(obj, "InstallLocation");
        if (string.IsNullOrWhiteSpace(installLocation))
            return;

        string? displayName = TryGetStringProperty(obj, "DisplayName");
        string? appName = TryGetStringProperty(obj, "AppName");

        bool matches = folderNames.Any(name =>
            (!string.IsNullOrWhiteSpace(displayName) && displayName.Contains(name, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(appName) && appName.Contains(name, StringComparison.OrdinalIgnoreCase)) ||
            installLocation.Contains(name, StringComparison.OrdinalIgnoreCase));

        if (matches)
        {
            destination.Add(installLocation.Trim().Replace('/', '\\'));
        }
    }

    private static string? TryGetStringProperty(JsonElement obj, string propertyName)
    {
        if (obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString();
        }
        return null;
    }

    private static IEnumerable<string> ReadManifestInstallLocations(IReadOnlyList<string> folderNames)
    {
        var manifestDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (!string.IsNullOrWhiteSpace(programData))
            {
                manifestDirs.Add(Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests"));
            }

            foreach (var regPath in new[]
                     {
                         @"SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher",
                         @"SOFTWARE\Epic Games\EpicGamesLauncher"
                     })
            {
                using var key = Registry.LocalMachine.OpenSubKey(regPath);
                var appDataPath = key?.GetValue("AppDataPath") as string;
                if (!string.IsNullOrWhiteSpace(appDataPath))
                {
                    manifestDirs.Add(Path.Combine(appDataPath.Trim().Replace('/', '\\'), "Manifests"));
                }
            }

            using (var eosKey = Registry.CurrentUser.OpenSubKey(@"Software\Epic Games\EOS"))
            {
                var modDir = eosKey?.GetValue("ModSdkMetadataDir") as string;
                if (!string.IsNullOrWhiteSpace(modDir))
                {
                    manifestDirs.Add(modDir.Trim().Replace('/', '\\'));
                }
            }
        }
        catch
        {
            // Best-effort registry inspection
        }

        var results = new List<string>();
        foreach (var dir in manifestDirs)
        {
            try
            {
                if (!Directory.Exists(dir))
                    continue;

                foreach (var itemFile in Directory.EnumerateFiles(dir, "*.item"))
                {
                    try
                    {
                        var json = File.ReadAllText(itemFile);
                        foreach (var loc in ParseManifestInstallLocationsFromJson(json, folderNames))
                        {
                            if (Directory.Exists(loc))
                                results.Add(loc);
                        }
                    }
                    catch
                    {
                        // Ignore unreadable individual manifest files
                    }
                }
            }
            catch
            {
                // Ignore inaccessible manifest directories
            }
        }

        return results;
    }

    private static IEnumerable<string> ReadLauncherInstalledDat(IReadOnlyList<string> folderNames)
    {
        var results = new List<string>();
        try
        {
            var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (string.IsNullOrWhiteSpace(programData))
                return results;

            var datPath = Path.Combine(programData, "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat");
            if (!File.Exists(datPath))
                return results;

            var json = File.ReadAllText(datPath);
            foreach (var loc in ParseManifestInstallLocationsFromJson(json, folderNames))
            {
                if (Directory.Exists(loc))
                    results.Add(loc);
            }
        }
        catch
        {
            // Best-effort file read
        }

        return results;
    }

    private static IReadOnlyList<string> GetEpicLibraryRootDirectories()
    {
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Check Epic Launcher configured DefaultAppInstallLocation in GameUserSettings.ini
        try
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var configBase = Path.Combine(localAppData, "EpicGamesLauncher", "Saved", "Config");
            if (Directory.Exists(configBase))
            {
                foreach (var iniFile in Directory.EnumerateFiles(configBase, "GameUserSettings.ini", SearchOption.AllDirectories))
                {
                    try
                    {
                        foreach (var line in File.ReadLines(iniFile))
                        {
                            const string prefix = "DefaultAppInstallLocation=";
                            if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                            {
                                var customDir = line[prefix.Length..].Trim().Trim('"').Replace('/', '\\');
                                if (!string.IsNullOrWhiteSpace(customDir) && Directory.Exists(customDir))
                                {
                                    dirs.Add(customDir);
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Ignore unreadable ini
                    }
                }
            }
        }
        catch
        {
            // Best-effort Epic config read
        }

        // Standard Program Files locations
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        foreach (var standard in new[]
                 {
                     Path.Combine(programFiles, "Epic Games"),
                     Path.Combine(programFilesX86, "Epic Games")
                 })
        {
            if (Directory.Exists(standard))
                dirs.Add(standard);
        }

        // Dynamically scan all ready fixed drives for moved Epic Games folders (no hardcoded drive letters)
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                    continue;

                var root = drive.RootDirectory.FullName;
                foreach (var relative in new[]
                         {
                             "Epic Games",
                             Path.Combine("Games", "Epic Games"),
                             Path.Combine("Program Files", "Epic Games"),
                             Path.Combine("Program Files (x86)", "Epic Games")
                         })
                {
                    var candidate = Path.Combine(root, relative);
                    if (Directory.Exists(candidate))
                    {
                        dirs.Add(candidate);
                    }
                }
            }
        }
        catch
        {
            // Best-effort drive enumeration
        }

        return dirs.ToList();
    }
}
