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

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, MONITORINFO lpmi);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int WM_GETMINMAXINFO = 0x0024;
    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private class MONITORINFO
    {
        public int cbSize = Marshal.SizeOf(typeof(MONITORINFO));
        public RECT rcMonitor = new RECT();
        public RECT rcWork = new RECT();
        public int dwFlags = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;
    }

    private uint _restoreWindowMsg;
    private uint _exitWindowMsg;

    private readonly MainViewModel _viewModel;
    private readonly Services.TrayIconManager? _trayIconManager;
    private readonly Core.Interfaces.ISettingsService? _settingsService;
    private Task? _initializeTask;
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
        Loaded += async (_, _) => await EnsureViewModelInitializedAsync();
    }

    /// <summary>
    /// Parameterless constructor supporting WPF design-time preview and XAML tools.
    /// </summary>
    public MainWindow() : this(App.Services?.GetService<MainViewModel>() ?? null!)
    {
    }

    /// <summary>
    /// Ensures the Win32 window handle, WndProc hooks, tray icon, and ViewModel initialization run
    /// even when started hidden directly into the system tray (--minimized).
    /// </summary>
    public void InitializeForTrayStartup()
    {
        new WindowInteropHelper(this).EnsureHandle();
        _ = EnsureViewModelInitializedAsync();
    }

    private Task EnsureViewModelInitializedAsync()
    {
        if (_viewModel == null)
            return Task.CompletedTask;

        return _initializeTask ??= _viewModel.InitializeAsync();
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

            // Hook message loop for single-instance restore broadcasts and uninstaller exit signals
            try
            {
                _restoreWindowMsg = RegisterWindowMessage(App.RestoreWindowMessageName);
                _exitWindowMsg = RegisterWindowMessage(App.ExitApplicationMessageName);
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
        else if (_exitWindowMsg != 0 && msg == _exitWindowMsg)
        {
            ExitApplication();
            handled = true;
        }
        else if (msg == 0x0011 /* WM_QUERYENDSESSION */ || msg == 0x0016 /* WM_ENDSESSION */)
        {
            _isExplicitExit = true;
        }
        else if (msg == WM_GETMINMAXINFO)
        {
            WmGetMinMaxInfo(hwnd, lParam);
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void WmGetMinMaxInfo(IntPtr hwnd, IntPtr lParam)
    {
        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);

        IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor != IntPtr.Zero)
        {
            var monitorInfo = new MONITORINFO();
            if (GetMonitorInfo(monitor, monitorInfo))
            {
                RECT rcWorkArea = monitorInfo.rcWork;
                RECT rcMonitorArea = monitorInfo.rcMonitor;

                mmi.ptMaxPosition.x = Math.Abs(rcWorkArea.left - rcMonitorArea.left);
                mmi.ptMaxPosition.y = Math.Abs(rcWorkArea.top - rcMonitorArea.top);
                mmi.ptMaxSize.x = Math.Abs(rcWorkArea.right - rcWorkArea.left);
                mmi.ptMaxSize.y = Math.Abs(rcWorkArea.bottom - rcWorkArea.top);
            }
        }

        // Lock minimum resize tracking size to MinWidth and MinHeight scaled to monitor DPI
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        mmi.ptMinTrackSize.x = (int)Math.Ceiling(MinWidth * dpi.DpiScaleX);
        mmi.ptMinTrackSize.y = (int)Math.Ceiling(MinHeight * dpi.DpiScaleY);

        Marshal.StructureToPtr(mmi, lParam, true);
    }

    /// <summary>
    /// Restores the main window from minimized or hidden state and brings it to the foreground.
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
        Application.Current?.Shutdown();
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