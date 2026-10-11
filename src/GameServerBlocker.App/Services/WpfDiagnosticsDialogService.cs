using System.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace GameServerBlocker.App.Services;

/// <summary>
/// WPF implementation of IDiagnosticsDialogService that instantiates and shows DiagnosticsWindow modally.
/// </summary>
public class WpfDiagnosticsDialogService : IDiagnosticsDialogService
{
    private readonly IServiceProvider _serviceProvider;

    public WpfDiagnosticsDialogService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public void ShowDiagnosticsDialog()
    {
        var window = _serviceProvider.GetRequiredService<DiagnosticsWindow>();
        if (Application.Current?.MainWindow != null && Application.Current.MainWindow != window)
        {
            window.Owner = Application.Current.MainWindow;
        }

        window.ShowDialog();
    }
}
