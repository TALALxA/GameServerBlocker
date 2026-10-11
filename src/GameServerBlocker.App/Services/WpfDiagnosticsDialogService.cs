using System.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace GameServerBlocker.App.Services;

/// <summary>
/// WPF implementation of IDiagnosticsDialogService that enforces single-instance window semantics,
/// activating and bringing to the foreground any existing DiagnosticsWindow instead of creating duplicates.
/// </summary>
public class WpfDiagnosticsDialogService : IDiagnosticsDialogService
{
    private readonly IServiceProvider _serviceProvider;
    private DiagnosticsWindow? _activeDialog;

    public WpfDiagnosticsDialogService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public void ShowDiagnosticsDialog()
    {
        // 1. If an existing DiagnosticsWindow is already tracked and alive, restore and activate it
        if (_activeDialog != null && _activeDialog.IsLoaded)
        {
            _activeDialog.RestoreAndActivate();
            return;
        }

        // 2. Fallback check across all open application windows
        var existing = Application.Current?.Windows.OfType<DiagnosticsWindow>().FirstOrDefault();
        if (existing != null && existing.IsLoaded)
        {
            _activeDialog = existing;
            existing.RestoreAndActivate();
            return;
        }

        // 3. Create a new window instance
        var window = _serviceProvider.GetRequiredService<DiagnosticsWindow>();
        _activeDialog = window;

        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activeDialog, window))
            {
                _activeDialog = null;
            }
        };

        var mainWindow = Application.Current?.MainWindow;
        if (mainWindow != null && mainWindow != window && mainWindow.IsVisible)
        {
            window.Owner = mainWindow;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        window.ShowDialog();
    }
}
