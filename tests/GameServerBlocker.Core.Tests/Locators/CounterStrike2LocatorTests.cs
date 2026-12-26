using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Locators;
using Xunit;

namespace GameServerBlocker.Core.Tests.Locators;

public class CounterStrike2LocatorTests : IDisposable
{
    private readonly string _tempDir;

    public CounterStrike2LocatorTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "GSB_CS2LocatorTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore temp cleanup errors
        }
    }

    private sealed class FakeSettingsService : ISettingsService
    {
        public AppSettings Current { get; set; } = new();
        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);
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
    public void ValidatePath_ValidCs2Binary_ReturnsTrue()
    {
        var fakeExe = Path.Combine(_tempDir, "cs2.exe");
        File.WriteAllText(fakeExe, "mock-pe");

        var locator = new CounterStrike2Locator(new FakeSettingsService());

        Assert.True(locator.ValidatePath(fakeExe));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidatePath_NullOrWhitespace_ReturnsFalse(string? path)
    {
        var locator = new CounterStrike2Locator(new FakeSettingsService());
        Assert.False(locator.ValidatePath(path));
    }

    [Fact]
    public void ValidatePath_WrongExecutableName_ReturnsFalse()
    {
        var wrongExe = Path.Combine(_tempDir, "csgo.exe");
        File.WriteAllText(wrongExe, "mock-pe");

        var locator = new CounterStrike2Locator(new FakeSettingsService());

        Assert.False(locator.ValidatePath(wrongExe));
    }

    [Fact]
    public async Task DetectInstallationsAsync_PrefersSavedCustomExecutablePath()
    {
        var fakeExe = Path.Combine(_tempDir, "cs2.exe");
        File.WriteAllText(fakeExe, "mock-pe");

        var settings = new FakeSettingsService
        {
            Current = new AppSettings().WithGameSettings("cs2", g => g with { CustomExecutablePath = fakeExe })
        };

        var locator = new CounterStrike2Locator(settings);
        var found = await locator.DetectInstallationsAsync();

        Assert.NotEmpty(found);
        Assert.Equal(Path.GetFullPath(fakeExe), found[0].ExecutablePath);
        Assert.Equal(GameInstallSource.CustomBrowse, found[0].Source);
    }
}
