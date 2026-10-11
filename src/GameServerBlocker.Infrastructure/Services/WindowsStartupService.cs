using System.Diagnostics;
using Microsoft.Win32;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Manages Windows startup registration via HKCU Run registry key.
/// </summary>
public sealed class WindowsStartupService : IStartupService
{
    public const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string RunValueName = "GameServerBlocker";

    private readonly ILogger<WindowsStartupService>? _logger;

    public WindowsStartupService(ILogger<WindowsStartupService>? logger = null)
    {
        _logger = logger;
    }

    /// <summary>
    /// Checks whether the application is configured to run at Windows startup.
    /// </summary>
    public bool IsStartWithWindowsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, writable: false);
            return key?.GetValue(RunValueName) != null;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to read Windows startup registry key.");
            return false;
        }
    }

    /// <summary>
    /// Configures or removes the Windows startup registration in HKCU.
    /// </summary>
    public bool SetStartWithWindows(bool enabled, bool startMinimized = true)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, writable: true);
            if (key == null)
            {
                _logger?.LogWarning("Unable to open HKCU Run registry key for writing.");
                return false;
            }

            if (enabled)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    try
                    {
                        exePath = Process.GetCurrentProcess().MainModule?.FileName;
                    }
                    catch
                    {
                        // Fall back
                    }
                }

                if (string.IsNullOrWhiteSpace(exePath))
                {
                    _logger?.LogError("Unable to resolve process executable path for startup registration.");
                    return false;
                }

                var command = startMinimized
                    ? $"\"{exePath}\" --minimized"
                    : $"\"{exePath}\"";

                key.SetValue(RunValueName, command, RegistryValueKind.String);
                _logger?.LogInformation("Registered GameServerBlocker in HKCU Run: {Command}", command);
            }
            else
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
                _logger?.LogInformation("Removed GameServerBlocker from HKCU Run.");
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to update Windows startup registry key.");
            return false;
        }
    }
}
