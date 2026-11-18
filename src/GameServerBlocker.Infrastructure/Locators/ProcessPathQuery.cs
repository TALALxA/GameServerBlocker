using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace GameServerBlocker.Infrastructure.Locators;

/// <summary>
/// Helper for retrieving full image path of a running process across architectures and security boundaries.
/// </summary>
public static class ProcessPathQuery
{
    /// <summary>
    /// Searches running processes matching any of the given names and returns the first validated executable path,
    /// ensuring all enumerated Process handles are disposed.
    /// </summary>
    public static string? TryGetRunningProcessPath(
        IEnumerable<string> processNames,
        Func<string, bool> validatePath)
    {
        foreach (var procName in processNames)
        {
            var processes = Process.GetProcessesByName(procName);
            string? matchedPath = null;

            foreach (var proc in processes)
            {
                using (proc)
                {
                    if (matchedPath != null)
                        continue;

                    var path = TryGetProcessPath(proc);
                    if (path != null && validatePath(path))
                    {
                        matchedPath = path;
                    }
                }
            }

            if (matchedPath != null)
            {
                return matchedPath;
            }
        }

        return null;
    }

    /// <summary>
    /// Attempts to read the executable image path for a process via .NET MainModule or Win32 QueryFullProcessImageName.
    /// </summary>
    public static string? TryGetProcessPath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch
        {
            return QueryFullProcessImageNameNative(process);
        }
    }

    private static string? QueryFullProcessImageNameNative(Process process)
    {
        IntPtr hProcess = IntPtr.Zero;
        try
        {
            hProcess = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, process.Id);
            if (hProcess == IntPtr.Zero)
                return null;

            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            if (QueryFullProcessImageName(hProcess, 0, sb, ref size))
            {
                return sb.ToString();
            }
        }
        catch
        {
            // Ignore native query exceptions
        }
        finally
        {
            if (hProcess != IntPtr.Zero)
            {
                CloseHandle(hProcess);
            }
        }

        return null;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int processAccess, bool bInheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, int flags, StringBuilder text, ref int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);
}
