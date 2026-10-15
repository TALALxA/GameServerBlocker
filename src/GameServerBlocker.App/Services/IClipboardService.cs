namespace GameServerBlocker.App.Services;

/// <summary>
/// Service providing system clipboard interactions.
/// Abstraction enables clean unit testing of ViewModels without COM/STA dependencies.
/// </summary>
public interface IClipboardService
{
    /// <summary>
    /// Copies text to the operating system clipboard.
    /// </summary>
    void SetText(string text);
}
