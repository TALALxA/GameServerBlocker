using System.Diagnostics;
using Microsoft.Win32;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Manages Windows startup registration via HKCU Run registry key
/// and synchronizes with Windows Task Manager via StartupApproved\Run.
/// </summary>
public sealed class WindowsStartupService : IStartupService
{
    public const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string StartupApprovedRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    public const string RunValueName = "GameServerBlocker";

    private static readonly byte[] CanonicalEnabledBytes = [0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

    private readonly ILogger<WindowsStartupService>? _logger;

    public WindowsStartupService(ILogger<WindowsStartupService>? logger = null)
    {
        _logger = logger;
    }

    /// <summary>
    /// Checks whether the application is configured to run at Windows startup,
    /// verifying both the HKCU Run key and the Task Manager StartupApproved state.
    /// </summary>
    public bool IsStartWithWindowsEnabled()
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunRegistryKey, writable: false);
            var runValue = runKey?.GetValue(RunValueName);
            if (runValue == null)
            {
                return false;
            }

            // Check if Task Manager or Windows Settings disabled the startup item
            using var approvedKey = Registry.CurrentUser.OpenSubKey(StartupApprovedRegistryKey, writable: false);
            if (approvedKey?.GetValue(RunValueName) is byte[] approvedBytes && approvedBytes.Length > 0)
            {
                // Bit 0 being 1 indicates disabled (0x01, 0x03, 0x07, etc.).
                // 0x02 indicates enabled.
                if ((approvedBytes[0] & 1) != 0)
                {
                    _logger?.LogDebug("GameServerBlocker is registered in HKCU Run but disabled in Task Manager (StartupApproved byte: 0x{Byte:X2}).", approvedBytes[0]);
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to read Windows startup registry key.");
            return false;
        }
    }

    /// <summary>
    /// Checks whether the application is registered in HKCU Run, regardless of whether
    /// Task Manager has disabled it.
    /// </summary>
    public bool IsRegisteredInRunKey()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, writable: false);
            return key?.GetValue(RunValueName) != null;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to read HKCU Run registry key.");
            return false;
        }
    }

    /// <summary>
    /// Checks whether the application has been explicitly disabled in Windows Task Manager.
    /// </summary>
    public bool IsDisabledByTaskManager()
    {
        try
        {
            if (!IsRegisteredInRunKey())
            {
                return false;
            }

            using var approvedKey = Registry.CurrentUser.OpenSubKey(StartupApprovedRegistryKey, writable: false);
            if (approvedKey?.GetValue(RunValueName) is byte[] approvedBytes && approvedBytes.Length > 0)
            {
                return (approvedBytes[0] & 1) != 0;
            }

            return false;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to read StartupApproved registry key.");
            return false;
        }
    }

    /// <summary>
    /// Configures or removes the Windows startup registration in HKCU,
    /// synchronizing with Windows Task Manager StartupApproved state.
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

                // Update Task Manager StartupApproved entry to Enabled (0x02)
                try
                {
                    using var approvedKey = Registry.CurrentUser.CreateSubKey(StartupApprovedRegistryKey, writable: true);
                    if (approvedKey != null)
                    {
                        if (approvedKey.GetValue(RunValueName) is byte[] existing && existing.Length >= 1)
                        {
                            existing[0] = 0x02;
                            approvedKey.SetValue(RunValueName, existing, RegistryValueKind.Binary);
                        }
                        else
                        {
                            approvedKey.SetValue(RunValueName, CanonicalEnabledBytes, RegistryValueKind.Binary);
                        }
                        _logger?.LogInformation("Synchronized Task Manager StartupApproved entry to Enabled.");
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Failed to update StartupApproved registry entry.");
                }
            }
            else
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
                _logger?.LogInformation("Removed GameServerBlocker from HKCU Run.");

                // Clean up StartupApproved entry to prevent orphaned Task Manager entries
                try
                {
                    using var approvedKey = Registry.CurrentUser.OpenSubKey(StartupApprovedRegistryKey, writable: true);
                    approvedKey?.DeleteValue(RunValueName, throwOnMissingValue: false);
                    _logger?.LogInformation("Cleaned up Task Manager StartupApproved entry.");
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Failed to clean up StartupApproved registry entry.");
                }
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
