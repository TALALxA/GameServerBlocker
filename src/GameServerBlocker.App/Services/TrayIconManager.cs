using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Extensions.Logging;
using GameServerBlocker.App.ViewModels;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.App.Services;

/// <summary>
/// Manages the native Windows system tray icon and custom WPF dark-theme context menu.
/// </summary>
public sealed class TrayIconManager : IDisposable
{
    private const int WM_USER = 0x0400;
    private const int WM_TRAYICON = WM_USER + 101;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_MODIFY = 0x00000001;
    private const uint NIM_DELETE = 0x00000002;
    private const uint NIM_SETVERSION = 0x00000004;

    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;
    private const uint NIF_INFO = 0x00000010;

    private const uint NIIF_INFO = 0x00000001;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(uint dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ExtractIconW(IntPtr hInst, string lpszExeFileName, int nIconIndex);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);

    private readonly IStartupService _startupService;
    private readonly ISettingsService _settingsService;
    private readonly ILogger<TrayIconManager>? _logger;

    private Window? _mainWindow;
    private MainViewModel? _viewModel;
    private IntPtr _hwnd;
    private HwndSource? _hwndSource;
    private IntPtr _hIcon = IntPtr.Zero;
    private uint _taskbarCreatedMsg;
    private bool _isIconAdded;
    private bool _disposed;

    public TrayIconManager(
        IStartupService startupService,
        ISettingsService settingsService,
        ILogger<TrayIconManager>? logger = null)
    {
        _startupService = startupService;
        _settingsService = settingsService;
        _logger = logger;
    }

    /// <summary>
    /// Initializes the tray icon associated with the main window.
    /// </summary>
    public void Initialize(Window mainWindow, MainViewModel viewModel)
    {
        _mainWindow = mainWindow;
        _viewModel = viewModel;

        _hwnd = new WindowInteropHelper(mainWindow).Handle;
        if (_hwnd == IntPtr.Zero)
        {
            _logger?.LogWarning("MainWindow HWND not yet created; tray icon initialization deferred.");
            return;
        }

        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(HwndMessageHook);

        _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");

        CreateIconHandle();
        AddTrayIcon();

        // Listen for profile changes to update tooltip
        if (_viewModel != null)
        {
            _viewModel.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(MainViewModel.ActiveProfile) or nameof(MainViewModel.SelectedGame))
                {
                    UpdateTooltip();
                }
            };
        }
    }

    private void CreateIconHandle()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
            {
                _hIcon = ExtractIconW(IntPtr.Zero, exePath, 0);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to extract application icon for system tray.");
        }
    }

    private void AddTrayIcon()
    {
        if (_hwnd == IntPtr.Zero || _isIconAdded)
            return;

        var data = new NOTIFYICONDATA
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = 1001,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = WM_TRAYICON,
            hIcon = _hIcon,
            szTip = BuildTooltipText()
        };

        if (Shell_NotifyIcon(NIM_ADD, ref data))
        {
            _isIconAdded = true;
            _logger?.LogInformation("System tray icon registered successfully.");
        }
        else
        {
            _logger?.LogWarning("Shell_NotifyIcon NIM_ADD returned false.");
        }
    }

    /// <summary>
    /// Updates the text shown when hovering over the tray icon.
    /// </summary>
    public void UpdateTooltip()
    {
        if (!_isIconAdded || _hwnd == IntPtr.Zero)
            return;

        var data = new NOTIFYICONDATA
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = 1001,
            uFlags = NIF_TIP,
            szTip = BuildTooltipText()
        };

        Shell_NotifyIcon(NIM_MODIFY, ref data);
    }

    private string BuildTooltipText()
    {
        if (_viewModel == null)
            return "GameServer Blocker";

        var game = _viewModel.GameDisplayName;
        var profile = _viewModel.ActiveProfile switch
        {
            BlockingProfile.AllowAll => "All Servers Allowed",
            BlockingProfile.MiddleEast => "Middle East Blocked",
            BlockingProfile.Asia => "Asia Blocked",
            BlockingProfile.OutsideEurope => "Outside Europe Blocked",
            _ => _viewModel.ActiveProfile.ToString()
        };

        var text = $"GameServer Blocker\n{game}: {profile}";
        if (text.Length >= 128)
            text = text[..127];

        return text;
    }

    /// <summary>
    /// Displays a Windows system tray balloon notification.
    /// </summary>
    public void ShowBalloonTip(string title, string message, int timeoutMs = 3000)
    {
        if (!_isIconAdded || _hwnd == IntPtr.Zero)
            return;

        var data = new NOTIFYICONDATA
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = 1001,
            uFlags = NIF_INFO,
            szInfoTitle = title.Length >= 64 ? title[..63] : title,
            szInfo = message.Length >= 256 ? message[..255] : message,
            dwInfoFlags = NIIF_INFO,
            uTimeoutOrVersion = (uint)timeoutMs
        };

        Shell_NotifyIcon(NIM_MODIFY, ref data);
    }

    private IntPtr HwndMessageHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_TRAYICON)
        {
            int mouseMsg = lParam.ToInt32();
            if (mouseMsg is WM_LBUTTONUP or WM_LBUTTONDBLCLK)
            {
                RestoreMainWindow();
                handled = true;
            }
            else if (mouseMsg == WM_RBUTTONUP)
            {
                ShowContextMenu();
                handled = true;
            }
        }
        else if (_taskbarCreatedMsg != 0 && msg == _taskbarCreatedMsg)
        {
            _isIconAdded = false;
            AddTrayIcon();
        }

        return IntPtr.Zero;
    }

    public void RestoreMainWindow()
    {
        if (_mainWindow is MainWindow mw)
        {
            mw.RestoreAndActivate();
            return;
        }

        if (_mainWindow == null)
            return;

        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }

        _mainWindow.Show();
        _mainWindow.ShowInTaskbar = true;
        _mainWindow.Activate();
        SetForegroundWindow(_hwnd);
    }

    private void ShowContextMenu()
    {
        if (_mainWindow == null || _viewModel == null)
            return;

        SetForegroundWindow(_hwnd);

        var menu = new ContextMenu
        {
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x22)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x28, 0x2D, 0x3F)),
            BorderThickness = new Thickness(1),
            Foreground = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9)),
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, sans-serif"),
            FontSize = 12,
            Padding = new Thickness(4)
        };

        // 1. Header item
        var headerItem = new MenuItem
        {
            Header = $"GameServer Blocker ({_viewModel.GameDisplayName})",
            FontWeight = FontWeights.SemiBold,
            IsEnabled = false,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0x64, 0x14))
        };
        menu.Items.Add(headerItem);

        // 2. Status subtitle
        var statusItem = new MenuItem
        {
            Header = $"Status: {(_viewModel.ActiveProfile == BlockingProfile.AllowAll ? "All Allowed" : "Blocked")}",
            IsEnabled = false,
            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
            FontSize = 11
        };
        menu.Items.Add(statusItem);

        menu.Items.Add(new Separator { Background = new SolidColorBrush(Color.FromRgb(0x28, 0x2D, 0x3F)), Margin = new Thickness(4, 2, 4, 2) });

        // 3. Quick Profile Switching
        AddProfileMenuItem(menu, "Allow All Servers", BlockingProfile.AllowAll);
        AddProfileMenuItem(menu, "Block Middle East", BlockingProfile.MiddleEast);
        AddProfileMenuItem(menu, "Block Asia", BlockingProfile.Asia);
        AddProfileMenuItem(menu, "Block Outside Europe", BlockingProfile.OutsideEurope);

        menu.Items.Add(new Separator { Background = new SolidColorBrush(Color.FromRgb(0x28, 0x2D, 0x3F)), Margin = new Thickness(4, 2, 4, 2) });

        // 4. Open Application
        var openItem = new MenuItem
        {
            Header = "Open GameServer Blocker",
            FontWeight = FontWeights.SemiBold
        };
        openItem.Click += (_, _) =>
        {
            RestoreMainWindow();
            _viewModel.CloseSettingsCommand.Execute(null);
        };
        menu.Items.Add(openItem);

        // 5. Settings
        var diagItem = new MenuItem { Header = "Settings..." };
        diagItem.Click += (_, _) =>
        {
            RestoreMainWindow();
            _viewModel.OpenDiagnosticsCommand.Execute(null);
        };
        menu.Items.Add(diagItem);

        menu.Items.Add(new Separator { Background = new SolidColorBrush(Color.FromRgb(0x28, 0x2D, 0x3F)), Margin = new Thickness(4, 2, 4, 2) });

        // 6. Start with Windows Toggle
        bool isStartup = _startupService.IsStartWithWindowsEnabled();
        var startupItem = new MenuItem
        {
            Header = "Start with Windows",
            IsCheckable = true,
            IsChecked = isStartup
        };
        startupItem.Click += async (_, _) =>
        {
            bool newState = !isStartup;
            _startupService.SetStartWithWindows(newState, startMinimized: true);
            await _settingsService.UpdateAsync(s => s with { StartWithWindows = newState });
        };
        menu.Items.Add(startupItem);

        // 7. Minimize to Tray on Close Toggle
        var settings = _settingsService.Current;
        var minimizeOnCloseItem = new MenuItem
        {
            Header = "Minimize to Tray on Close",
            IsCheckable = true,
            IsChecked = settings.MinimizeToTrayOnClose
        };
        minimizeOnCloseItem.Click += async (_, _) =>
        {
            bool newState = !settings.MinimizeToTrayOnClose;
            await _settingsService.UpdateAsync(s => s with { MinimizeToTrayOnClose = newState });
        };
        menu.Items.Add(minimizeOnCloseItem);

        menu.Items.Add(new Separator { Background = new SolidColorBrush(Color.FromRgb(0x28, 0x2D, 0x3F)), Margin = new Thickness(4, 2, 4, 2) });

        // 8. Exit Item
        var exitItem = new MenuItem { Header = "Exit GameServer Blocker" };
        exitItem.Click += (_, _) =>
        {
            if (_mainWindow is MainWindow mw)
            {
                mw.ExitApplication();
            }
            else
            {
                Application.Current.Shutdown();
            }
        };
        menu.Items.Add(exitItem);

        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    private void AddProfileMenuItem(ContextMenu menu, string text, BlockingProfile profile)
    {
        if (_viewModel == null)
            return;

        bool isActive = _viewModel.ActiveProfile == profile;
        var item = new MenuItem
        {
            Header = isActive ? $"[Active]  {text}" : $"           {text}",
            FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = isActive
                ? new SolidColorBrush(Color.FromRgb(0xF0, 0x64, 0x14))
                : new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9))
        };

        item.Click += async (_, _) =>
        {
            _viewModel.SelectedProfile = profile;
            if (_viewModel.ApplySettingsCommand.CanExecute(null))
            {
                await _viewModel.ApplySettingsCommand.ExecuteAsync(null);
                UpdateTooltip();
                ShowBalloonTip("GameServer Blocker", $"Applied profile: {text}", 2500);
            }
        };

        menu.Items.Add(item);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_isIconAdded && _hwnd != IntPtr.Zero)
        {
            var data = new NOTIFYICONDATA
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = _hwnd,
                uID = 1001
            };
            Shell_NotifyIcon(NIM_DELETE, ref data);
            _isIconAdded = false;
        }

        if (_hIcon != IntPtr.Zero)
        {
            DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
        }

        if (_hwndSource != null)
        {
            _hwndSource.RemoveHook(HwndMessageHook);
            _hwndSource = null;
        }
    }
}
