using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using GameServerBlocker.App.Services;
using GameServerBlocker.App.ViewModels;
using GameServerBlocker.Infrastructure;

namespace GameServerBlocker.App;

/// <summary>
/// Interaction logic and composition root for App.xaml.
/// </summary>
public partial class App : Application
{
    private const string MutexName = "Local\\GameServerBlocker_SingleInstance_Mutex_9D423F8B";
    public const string RestoreWindowMessageName = "GameServerBlocker_RestoreWindow_Message";
    public const string ExitApplicationMessageName = "GameServerBlocker_Exit_Message";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private static readonly IntPtr HWND_BROADCAST = (IntPtr)0xffff;

    private static Mutex? _instanceMutex;

    public static IServiceProvider Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Enforce single instance: only one instance of GameServer Blocker may run at any time
        _instanceMutex = new Mutex(true, MutexName, out bool isNewInstance);
        if (!isNewInstance)
        {
            // Another instance is already running. Signal the existing instance to restore its window
            bool isMinimizedLaunch = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase) ||
                                                    a.Equals("-minimized", StringComparison.OrdinalIgnoreCase) ||
                                                    a.Equals("/minimized", StringComparison.OrdinalIgnoreCase));

            if (!isMinimizedLaunch)
            {
                uint restoreMsg = RegisterWindowMessage(RestoreWindowMessageName);
                if (restoreMsg != 0)
                {
                    PostMessage(HWND_BROADCAST, restoreMsg, IntPtr.Zero, IntPtr.Zero);
                }
            }

            _instanceMutex.Dispose();
            _instanceMutex = null;
            Shutdown();
            return;
        }

        base.OnStartup(e);

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddGameServerBlockerInfrastructure();

        // UI abstractions and ViewModels
        serviceCollection.AddSingleton<IFileDialogService, WpfFileDialogService>();
        serviceCollection.AddSingleton<IDiagnosticsDialogService, WpfDiagnosticsDialogService>();
        serviceCollection.AddSingleton<IClipboardService, WpfClipboardService>();
        serviceCollection.AddSingleton<TrayIconManager>();
        serviceCollection.AddSingleton<DiagnosticsViewModel>();
        serviceCollection.AddSingleton<MainViewModel>();
        serviceCollection.AddSingleton<MainWindow>();

        Services = serviceCollection.BuildServiceProvider();

        var logger = Services.GetRequiredService<ILoggerFactory>().CreateLogger<App>();

        DispatcherUnhandledException += (_, args) =>
        {
            logger.LogCritical(args.Exception, "Unhandled UI dispatcher exception.");
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            logger.LogCritical(args.ExceptionObject as Exception, "Unhandled domain exception.");
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            logger.LogError(args.Exception, "Unobserved task exception.");
            args.SetObserved();
        };

        logger.LogInformation("Application started.");

        bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase) ||
                                             a.Equals("-minimized", StringComparison.OrdinalIgnoreCase) ||
                                             a.Equals("/minimized", StringComparison.OrdinalIgnoreCase));

        var mainWindow = Services.GetRequiredService<MainWindow>();
        if (startMinimized)
        {
            mainWindow.WindowState = WindowState.Minimized;
            mainWindow.ShowInTaskbar = false;
            mainWindow.Visibility = Visibility.Hidden;
            mainWindow.InitializeForTrayStartup();
            logger.LogInformation("Application started in the system tray.");
        }
        else
        {
            mainWindow.Show();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_instanceMutex != null)
        {
            try
            {
                _instanceMutex.ReleaseMutex();
            }
            catch
            {
                // Ignore if mutex was already released
            }
            _instanceMutex.Dispose();
            _instanceMutex = null;
        }

        if (Services is IDisposable disposable)
        {
            disposable.Dispose();
        }

        base.OnExit(e);
    }
}
