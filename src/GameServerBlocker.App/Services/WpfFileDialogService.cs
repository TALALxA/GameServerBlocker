using Microsoft.Win32;

namespace GameServerBlocker.App.Services;

/// <summary>
/// WPF implementation of IFileDialogService using OpenFileDialog.
/// </summary>
public class WpfFileDialogService : IFileDialogService
{
    public string? BrowseForGameExecutable(string gameDisplayName, string primaryExecutableName)
    {
        var dialog = new OpenFileDialog
        {
            Title = $"Locate {gameDisplayName} Executable",
            Filter = $"{gameDisplayName} ({primaryExecutableName})|{primaryExecutableName}|All Executable Files (*.exe)|*.exe",
            CheckFileExists = true,
            CheckPathExists = true,
            Multiselect = false
        };

        var result = dialog.ShowDialog();
        return result == true ? dialog.FileName : null;
    }
}
