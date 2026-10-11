using System.Text.RegularExpressions;

namespace GameServerBlocker.Infrastructure.Locators;

/// <summary>
/// Parser for Steam library configuration files (libraryfolders.vdf).
/// </summary>
public static partial class SteamLibraryParser
{
    // Matches newer VDF syntax: "path" "D:\\SteamLibrary"
    [GeneratedRegex(@"""path""\s+""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NewFormatRegex();

    // Matches older VDF syntax: "1" "D:\\SteamLibrary"
    [GeneratedRegex(@"""\d+""\s+""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OldFormatRegex();

    /// <summary>
    /// Parses all configured Steam library folder paths from the contents of a libraryfolders.vdf file.
    /// </summary>
    public static IReadOnlyList<string> ParseLibraryPaths(string vdfContent)
    {
        if (string.IsNullOrWhiteSpace(vdfContent))
            return Array.Empty<string>();

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Try new format
        foreach (Match match in NewFormatRegex().Matches(vdfContent))
        {
            if (match.Success && match.Groups[1].Success)
            {
                var rawPath = match.Groups[1].Value.Replace(@"\\", @"\");
                if (LooksLikeDirectoryPath(rawPath))
                {
                    paths.Add(rawPath);
                }
            }
        }

        // 2. Try old format
        foreach (Match match in OldFormatRegex().Matches(vdfContent))
        {
            if (match.Success && match.Groups[1].Success)
            {
                var rawPath = match.Groups[1].Value.Replace(@"\\", @"\");
                if (LooksLikeDirectoryPath(rawPath))
                {
                    paths.Add(rawPath);
                }
            }
        }

        return paths.ToList();
    }

    private static bool LooksLikeDirectoryPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        // Must look like an absolute Windows path (e.g. C:\... or \\server\...)
        return (path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/'))
               || path.StartsWith(@"\\", StringComparison.Ordinal);
    }
}
