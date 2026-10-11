using System.Windows;
using System.Windows.Controls;
using GameServerBlocker.App.ViewModels;

namespace GameServerBlocker.App;

/// <summary>
/// Interaction logic for SettingsView.xaml.
/// </summary>
public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is DiagnosticsViewModel vm)
            {
                await vm.LoadDiagnosticsAsync();
            }
        };
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this)?.DataContext is MainViewModel vm)
        {
            vm.CloseSettings();
        }
    }
}
