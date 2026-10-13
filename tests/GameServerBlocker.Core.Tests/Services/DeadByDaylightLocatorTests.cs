using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Locators;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class DeadByDaylightLocatorTests
{
    private class FakeSettingsService : ISettingsService
    {
        public AppSettings Current { get; set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Current);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }

        public Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> updateAction, CancellationToken cancellationToken = default)
        {
            Current = updateAction(Current);
            return Task.FromResult(Current);
        }
    }

    [Fact]
    public void ValidatePath_NullOrEmpty_ReturnsFalse()
    {
        var settings = new FakeSettingsService();
        var locator = new DeadByDaylightLocator(settings);

        Assert.False(locator.ValidatePath(null));
        Assert.False(locator.ValidatePath(string.Empty));
        Assert.False(locator.ValidatePath("   "));
    }

    [Fact]
    public void ValidatePath_NonexistentPath_ReturnsFalse()
    {
        var settings = new FakeSettingsService();
        var locator = new DeadByDaylightLocator(settings);

        Assert.False(locator.ValidatePath(@"C:\FakePath\DeadByDaylight-Win64-Shipping.exe"));
    }

    [Fact]
    public void ValidatePath_InvalidFileName_ReturnsFalse()
    {
        var settings = new FakeSettingsService();
        var locator = new DeadByDaylightLocator(settings);

        var tempFile = Path.GetTempFileName();
        try
        {
            Assert.False(locator.ValidatePath(tempFile));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void ValidatePath_ValidShippingFileName_ReturnsTrue()
    {
        var settings = new FakeSettingsService();
        var locator = new DeadByDaylightLocator(settings);

        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var targetFile = Path.Combine(tempDir, "DeadByDaylight-Win64-Shipping.exe");
        File.WriteAllText(targetFile, "dummy");

        try
        {
            Assert.True(locator.ValidatePath(targetFile));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ValidatePath_ValidLauncherFileName_ReturnsTrue()
    {
        var settings = new FakeSettingsService();
        var locator = new DeadByDaylightLocator(settings);

        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var targetFile = Path.Combine(tempDir, "DeadByDaylight.exe");
        File.WriteAllText(targetFile, "dummy");

        try
        {
            Assert.True(locator.ValidatePath(targetFile));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DetectInstallationsAsync_WithCustomSettingPath_DetectsInstallation()
    {
        var settings = new FakeSettingsService();
        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var targetFile = Path.Combine(tempDir, "DeadByDaylight-Win64-Shipping.exe");
        File.WriteAllText(targetFile, "dummy");

        try
        {
            settings.Current = settings.Current.WithGameSettings("deadbydaylight", gs => gs with { CustomExecutablePath = targetFile });
            var locator = new DeadByDaylightLocator(settings);

            var installations = await locator.DetectInstallationsAsync();

            Assert.Contains(installations, i =>
                i.ExecutablePath.Equals(targetFile, StringComparison.OrdinalIgnoreCase) &&
                i.Source == GameInstallSource.CustomBrowse);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
