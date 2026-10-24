using Microsoft.Extensions.DependencyInjection;
using GameServerBlocker.App.ViewModels;

namespace GameServerBlocker.App.Services;

/// <summary>
/// WPF implementation of IDiagnosticsDialogService that switches the in-window view to the Settings screen.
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
        var mainVm = _serviceProvider.GetService<MainViewModel>();
        if (mainVm != null && !mainVm.IsSettingsViewActive)
        {
            mainVm.IsSettingsViewActive = true;
            if (mainVm.Diagnostics != null)
            {
                _ = mainVm.Diagnostics.LoadDiagnosticsAsync();
            }
        }
    }
}

