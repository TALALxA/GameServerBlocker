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

            using (var key = Registry.CurrentUser.OpenSubKey(WindowsStartupService.RunRegistryKey))
            {
                var val = key?.GetValue(WindowsStartupService.RunValueName) as string;
                Assert.NotNull(val);
                Assert.Contains("--minimized", val);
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

            using (var key = Registry.CurrentUser.OpenSubKey(WindowsStartupService.RunRegistryKey))
            {
                var val = key?.GetValue(WindowsStartupService.RunValueName);
                Assert.Null(val);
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
