using Microsoft.Win32;

namespace GameServerBlocker.Infrastructure.Locators;

/// <summary>
/// Scans configured Steam libraries across all storage drives for installed games.
/// </summary>
public static class SteamAppScanner
{
    /// <summary>
    /// Enumerates all configured Steam library root directories on the machine.
    /// </summary>
    public static IReadOnlyList<string> GetSteamLibraryPaths()
    {
        var libraryPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            string? steamDir = null;
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
            {
                steamDir = key?.GetValue("SteamPath") as string;
            }

            if (string.IsNullOrWhiteSpace(steamDir))
            {
                steamDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    "Steam");
            }

            steamDir = SanitizePath(steamDir);
            if (Directory.Exists(steamDir))
            {
                libraryPaths.Add(steamDir);
            }

            var libraryFoldersVdf = Path.Combine(steamDir, "steamapps", "libraryfolders.vdf");
            if (File.Exists(libraryFoldersVdf))
            {
                var content = File.ReadAllText(libraryFoldersVdf);
                foreach (var path in SteamLibraryParser.ParseLibraryPaths(content))
                {
                    var normalizedPath = SanitizePath(path);
                    if (Directory.Exists(normalizedPath))
                    {
                        libraryPaths.Add(normalizedPath);
                    }
                }
            }
        }
        catch
        {
            // Best effort registry and file system inspection
        }

        return libraryPaths.ToList();
    }

    /// <summary>
    /// Sanitizes a path string from Steam registry or configuration files into a canonical Windows format.
    /// Standardizes backslashes, capitalizes drive letters, and maps default Program Files (x86) casing.
    /// </summary>
    public static string SanitizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        var cleaned = path.Trim().Replace('/', '\\');

        var standardProgramFilesX86Steam = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "Steam");

        if (string.Equals(cleaned, standardProgramFilesX86Steam, StringComparison.OrdinalIgnoreCase))
        {
            return standardProgramFilesX86Steam;
        }

        var standardProgramFilesSteam = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Steam");

        if (string.Equals(cleaned, standardProgramFilesSteam, StringComparison.OrdinalIgnoreCase))
        {
            return standardProgramFilesSteam;
        }

        if (cleaned.Length >= 2 && char.IsLetter(cleaned[0]) && cleaned[1] == ':')
        {
            cleaned = char.ToUpperInvariant(cleaned[0]) + cleaned.Substring(1);
        }

        return cleaned;
    }

    /// <summary>
    /// Generates potential absolute paths for a game within all discovered Steam libraries.
    /// </summary>
    public static IEnumerable<string> FindCandidates(
        string gameFolderName,
        params string[] relativeExecutablePaths)
    {
        var candidates = new List<string>();
        var libs = GetSteamLibraryPaths();

        foreach (var lib in libs)
        {
            var commonDir = Path.Combine(lib, "steamapps", "common", gameFolderName);
            foreach (var relPath in relativeExecutablePaths)
            {
                candidates.Add(Path.Combine(commonDir, relPath));
            }
        }

        return candidates;
    }
}
