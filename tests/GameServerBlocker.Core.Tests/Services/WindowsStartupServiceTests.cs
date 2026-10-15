using Microsoft.Win32;
using GameServerBlocker.Infrastructure.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class WindowsStartupServiceTests : IDisposable
{
    private readonly WindowsStartupService _service = new();

    public WindowsStartupServiceTests()
    {
        _service.SetStartWithWindows(false);
    }

    [Fact]
    public void IsStartWithWindowsEnabled_ReturnsFalse_WhenNotRegistered()
    {
        _service.SetStartWithWindows(false);
        Assert.False(_service.IsStartWithWindowsEnabled());
        Assert.False(_service.IsRegisteredInRunKey());
        Assert.False(_service.IsDisabledByTaskManager());
    }

    [Fact]
    public void SetStartWithWindows_EnablesAndDisablesCorrectly()
    {
        try
        {
            // Enable with startMinimized = true
            bool enabledResult = _service.SetStartWithWindows(true, startMinimized: true);
            Assert.True(enabledResult);
            Assert.True(_service.IsStartWithWindowsEnabled());
            Assert.True(_service.IsRegisteredInRunKey());
            Assert.False(_service.IsDisabledByTaskManager());

            using (var key = Registry.CurrentUser.OpenSubKey(WindowsStartupService.RunRegistryKey))
            {
                var val = key?.GetValue(WindowsStartupService.RunValueName) as string;
                Assert.NotNull(val);
                Assert.Contains("--minimized", val);
            }

            // Verify StartupApproved entry is set to Enabled (byte 0 == 0x02)
            using (var approvedKey = Registry.CurrentUser.OpenSubKey(WindowsStartupService.StartupApprovedRegistryKey))
            {
                var approvedVal = approvedKey?.GetValue(WindowsStartupService.RunValueName) as byte[];
                Assert.NotNull(approvedVal);
                Assert.True(approvedVal.Length >= 1);
                Assert.Equal(0x02, approvedVal[0]);
            }

            // Enable with startMinimized = false
            _service.SetStartWithWindows(true, startMinimized: false);
            using (var key = Registry.CurrentUser.OpenSubKey(WindowsStartupService.RunRegistryKey))
            {
                var val = key?.GetValue(WindowsStartupService.RunValueName) as string;
                Assert.NotNull(val);
                Assert.DoesNotContain("--minimized", val);
            }

            // Disable
            bool disabledResult = _service.SetStartWithWindows(false);
            Assert.True(disabledResult);
            Assert.False(_service.IsStartWithWindowsEnabled());
            Assert.False(_service.IsRegisteredInRunKey());

            using (var key = Registry.CurrentUser.OpenSubKey(WindowsStartupService.RunRegistryKey))
            {
                var val = key?.GetValue(WindowsStartupService.RunValueName);
                Assert.Null(val);
            }

            // Verify StartupApproved entry is also cleaned up
            using (var approvedKey = Registry.CurrentUser.OpenSubKey(WindowsStartupService.StartupApprovedRegistryKey))
            {
                var approvedVal = approvedKey?.GetValue(WindowsStartupService.RunValueName);
                Assert.Null(approvedVal);
            }
        }
        finally
        {
            _service.SetStartWithWindows(false);
        }
    }

    [Fact]
    public void IsStartWithWindowsEnabled_ReturnsFalse_WhenDisabledInTaskManager()
    {
        try
        {
            // First enable it normally
            _service.SetStartWithWindows(true, startMinimized: true);
            Assert.True(_service.IsStartWithWindowsEnabled());

            // Simulate Task Manager disabling the application (0x03)
            using (var approvedKey = Registry.CurrentUser.CreateSubKey(WindowsStartupService.StartupApprovedRegistryKey, writable: true))
            {
                byte[] disabledBytes = [0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
                approvedKey.SetValue(WindowsStartupService.RunValueName, disabledBytes, RegistryValueKind.Binary);
            }

            // Run key still exists, but StartupApproved marks it as disabled
            Assert.True(_service.IsRegisteredInRunKey());
            Assert.True(_service.IsDisabledByTaskManager());
            Assert.False(_service.IsStartWithWindowsEnabled());
        }
        finally
        {
            _service.SetStartWithWindows(false);
        }
    }

    [Fact]
    public void SetStartWithWindows_ReEnables_WhenPreviouslyDisabledInTaskManager()
    {
        try
        {
            // Setup disabled state
            _service.SetStartWithWindows(true);
            using (var approvedKey = Registry.CurrentUser.CreateSubKey(WindowsStartupService.StartupApprovedRegistryKey, writable: true))
            {
                byte[] disabledBytes = [0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
                approvedKey.SetValue(WindowsStartupService.RunValueName, disabledBytes, RegistryValueKind.Binary);
            }
            Assert.False(_service.IsStartWithWindowsEnabled());
            Assert.True(_service.IsDisabledByTaskManager());

            // Re-enable from application
            bool result = _service.SetStartWithWindows(true, startMinimized: true);
            Assert.True(result);
            Assert.True(_service.IsStartWithWindowsEnabled());
            Assert.False(_service.IsDisabledByTaskManager());

            using (var approvedKey = Registry.CurrentUser.OpenSubKey(WindowsStartupService.StartupApprovedRegistryKey))
            {
                var approvedVal = approvedKey?.GetValue(WindowsStartupService.RunValueName) as byte[];
                Assert.NotNull(approvedVal);
                Assert.Equal(0x02, approvedVal[0]);
            }
        }
        finally
        {
            _service.SetStartWithWindows(false);
        }
    }

    public void Dispose()
    {
        _service.SetStartWithWindows(false);
    }
}
