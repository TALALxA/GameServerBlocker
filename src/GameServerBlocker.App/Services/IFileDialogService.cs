namespace GameServerBlocker.App.Services;

/// <summary>
/// Service providing file dialog interactions for the user interface.
/// Abstraction enables clean unit testing of ViewModels without modal popups.
/// </summary>
public interface IFileDialogService
{
    /// <summary>
    /// Displays a file picker dialog prompting the user to locate a game executable.
    /// </summary>
    string? BrowseForGameExecutable(string gameDisplayName, string primaryExecutableName);

    /// <summary>
    /// Displays a file picker dialog prompting the user to locate one of several valid game executables.
    /// </summary>
    string? BrowseForGameExecutable(string gameDisplayName, IReadOnlyList<string> executableNames) =>
        BrowseForGameExecutable(gameDisplayName, executableNames.FirstOrDefault() ?? "*.exe");
}

