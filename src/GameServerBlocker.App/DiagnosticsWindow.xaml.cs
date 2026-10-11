using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Extensions.DependencyInjection;
using GameServerBlocker.App.ViewModels;

namespace GameServerBlocker.App;

/// <summary>
/// Interaction logic for DiagnosticsWindow.xaml.
/// </summary>
public partial class DiagnosticsWindow : Window
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    public DiagnosticsWindow(DiagnosticsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.LoadDiagnosticsAsync();
    }

    public DiagnosticsWindow() : this(App.Services?.GetService<DiagnosticsViewModel>()!)
    {
    }

    /// <summary>
    /// Restores the window from minimized state, brings it to foreground, and activates it.
    /// </summary>
    public void RestoreAndActivate()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Show();
        Activate();

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            SetForegroundWindow(hwnd);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int useImmersiveDarkMode = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useImmersiveDarkMode, sizeof(int));
            }
        }
        catch
        {
            // Gracefully ignore if OS does not support dark mode attribute
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = (WindowState == WindowState.Maximized) ? WindowState.Normal : WindowState.Maximized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Maximized)
        {
            if (MaximizeIcon != null) MaximizeIcon.Visibility = Visibility.Collapsed;
            if (RestoreIcon != null) RestoreIcon.Visibility = Visibility.Visible;
            if (MaximizeButton != null) MaximizeButton.ToolTip = "Restore";
            if (RootBorder != null) RootBorder.Padding = new Thickness(7);
        }
        else
        {
            if (MaximizeIcon != null) MaximizeIcon.Visibility = Visibility.Visible;
            if (RestoreIcon != null) RestoreIcon.Visibility = Visibility.Collapsed;
            if (MaximizeButton != null) MaximizeButton.ToolTip = "Maximize";
            if (RootBorder != null) RootBorder.Padding = new Thickness(0);
        }
    }
}
