using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Extensions.DependencyInjection;
using GameServerBlocker.App.ViewModels;

namespace GameServerBlocker.App;

/// <summary>
/// Interaction logic for MainWindow.xaml.
/// </summary>
public partial class MainWindow : Window
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const string RestoreWindowMessageName = "GameServerBlocker_RestoreWindow_Message";
    private uint _restoreWindowMsg;

    private readonly MainViewModel _viewModel;
    private readonly Services.TrayIconManager? _trayIconManager;
    private readonly Core.Interfaces.ISettingsService? _settingsService;
    private bool _isExplicitExit;
    private bool _hasShownTrayNotice;

    public MainWindow(
        MainViewModel viewModel,
        Services.TrayIconManager? trayIconManager = null,
        Core.Interfaces.ISettingsService? settingsService = null)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _trayIconManager = trayIconManager;
        _settingsService = settingsService;

        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.InitializeAsync();
    }

    /// <summary>
    /// Parameterless constructor supporting WPF design-time preview and XAML tools.
    /// </summary>
    public MainWindow() : this(App.Services?.GetService<MainViewModel>() ?? null!)
    {
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            // Apply dark title bar chrome on Windows 10 (1809+) and Windows 11
            try
            {
                int useImmersiveDarkMode = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useImmersiveDarkMode, sizeof(int));
            }
            catch
            {
                // Gracefully ignore if running on an OS build without immersive dark mode support
            }

            // Hook message loop for single-instance restore broadcasts
            try
            {
                _restoreWindowMsg = RegisterWindowMessage(RestoreWindowMessageName);
                var source = HwndSource.FromHwnd(hwnd);
                source?.AddHook(WndProc);
            }
            catch
            {
                // Gracefully ignore if hook fails
            }
        }

        // Initialize system tray icon
        _trayIconManager?.Initialize(this, _viewModel);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_restoreWindowMsg != 0 && msg == _restoreWindowMsg)
        {
            RestoreAndActivate();
            handled = true;
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Restores the main window from minimized or hidden state and brings it to the foreground.
    /// If an auxiliary window (such as DiagnosticsWindow) is open, also ensures it is restored and brought forward.
    /// </summary>
    public void RestoreAndActivate()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Show();
        ShowInTaskbar = true;
        Activate();

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            SetForegroundWindow(hwnd);
        }

        // If a DiagnosticsWindow instance is currently active, bring it to the foreground as well
        var diagWindow = Application.Current?.Windows.OfType<DiagnosticsWindow>().FirstOrDefault();
        if (diagWindow != null && diagWindow.IsLoaded)
        {
            diagWindow.RestoreAndActivate();
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        bool minimizeToTray = _settingsService?.Current.MinimizeToTrayOnClose ?? true;

        if (!_isExplicitExit && minimizeToTray)
        {
            e.Cancel = true;
            Hide();
            ShowInTaskbar = false;

            if (!_hasShownTrayNotice)
            {
                _hasShownTrayNotice = true;
                _trayIconManager?.ShowBalloonTip(
                    "GameServer Blocker",
                    "Minimized to system tray. Active server block rules remain enforced.",
                    3000);
            }
            return;
        }

        _trayIconManager?.Dispose();
        base.OnClosing(e);
    }

    /// <summary>
    /// Explicitly shuts down the application from the tray or menu.
    /// </summary>
    public void ExitApplication()
    {
        _isExplicitExit = true;
        _trayIconManager?.Dispose();
        Close();
        Application.Current.Shutdown();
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