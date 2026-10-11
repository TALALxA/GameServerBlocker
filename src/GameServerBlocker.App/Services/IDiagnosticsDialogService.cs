namespace GameServerBlocker.App.Services;

/// <summary>
/// Service abstraction to display the Diagnostics / Advanced status dialog.
/// </summary>
public interface IDiagnosticsDialogService
{
    /// <summary>
    /// Displays the Diagnostics dialog as a modal window.
    /// </summary>
    void ShowDiagnosticsDialog();
}
