namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Controls automatic application launch on Windows system startup.
/// </summary>
public interface IStartupService
{
    /// <summary>
    /// Checks whether the application is configured to run at Windows startup.
    /// </summary>
    bool IsStartWithWindowsEnabled();

    /// <summary>
    /// Checks whether the application has a startup registration in HKCU Run.
    /// </summary>
    bool IsRegisteredInRunKey() => IsStartWithWindowsEnabled();

    /// <summary>
    /// Checks whether the application has been disabled by the user in Windows Task Manager.
    /// </summary>
    bool IsDisabledByTaskManager() => false;

    /// <summary>
    /// Configures or removes the Windows startup registration.
    /// </summary>
    /// <param name="enabled">True to enable startup, false to remove.</param>
    /// <param name="startMinimized">True to pass the --minimized flag.</param>
    /// <returns>True if the operation succeeded, false otherwise.</returns>
    bool SetStartWithWindows(bool enabled, bool startMinimized = true);
}

