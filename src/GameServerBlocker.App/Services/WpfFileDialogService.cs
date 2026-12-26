using Microsoft.Win32;

namespace GameServerBlocker.App.Services;

/// <summary>
/// WPF implementation of IFileDialogService using OpenFileDialog.
/// </summary>
public class WpfFileDialogService : IFileDialogService
{
    public string? BrowseForGameExecutable(string gameDisplayName, string primaryExecutableName) =>
        BrowseForGameExecutable(gameDisplayName, [primaryExecutableName]);

    public string? BrowseForGameExecutable(string gameDisplayName, IReadOnlyList<string> executableNames)
    {
        var validNames = executableNames
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (validNames.Count == 0)
        {
            validNames.Add("*.exe");
        }

        var filterPattern = string.Join(";", validNames);
        var filterLabel = string.Join("; ", validNames);

        var dialog = new OpenFileDialog
        {
            Title = $"Locate {gameDisplayName} Executable",
            Filter = $"{gameDisplayName} ({filterLabel})|{filterPattern}|All Executable Files (*.exe)|*.exe",
            CheckFileExists = true,
            CheckPathExists = true,
            Multiselect = false
        };

        var result = dialog.ShowDialog();
        return result == true ? dialog.FileName : null;
    }
}
