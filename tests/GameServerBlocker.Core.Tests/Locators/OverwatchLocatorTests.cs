using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Locators;
using Xunit;

namespace GameServerBlocker.Core.Tests.Locators;

public class OverwatchLocatorTests : IDisposable
{
    private readonly string _tempDir;
    private readonly MockSettingsService _mockSettingsService;

    public OverwatchLocatorTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "gsb_loc_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _mockSettingsService = new MockSettingsService();
    }

    private class MockSettingsService : ISettingsService
    {
        public AppSettings Current { get; set; } = new();
        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);
        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) { Current = settings; return Task.CompletedTask; }
        public Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> updateAction, CancellationToken cancellationToken = default)
        {
            Current = updateAction(Current);
            return Task.FromResult(Current);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidatePath_NullOrEmpty_ReturnsFalse(string? path)
    {
        var locator = new OverwatchLocator(_mockSettingsService);
        Assert.False(locator.ValidatePath(path));
    }

    [Fact]
    public void ValidatePath_NonExistentFile_ReturnsFalse()
    {
        var locator = new OverwatchLocator(_mockSettingsService);
        var missingPath = Path.Combine(_tempDir, "Overwatch.exe");

        Assert.False(locator.ValidatePath(missingPath));
    }

    [Fact]
    public void ValidatePath_WrongFileName_ReturnsFalse()
    {
        var locator = new OverwatchLocator(_mockSettingsService);
        var wrongFile = Path.Combine(_tempDir, "NotOverwatch.exe");
        File.WriteAllText(wrongFile, "dummy");

        Assert.False(locator.ValidatePath(wrongFile));
    }

    [Fact]
    public void ValidatePath_ValidOverwatchFileName_ReturnsTrue()
    {
        var locator = new OverwatchLocator(_mockSettingsService);
        var dummyOverwatch = Path.Combine(_tempDir, "Overwatch.exe");
        File.WriteAllText(dummyOverwatch, "dummy binary content");

        Assert.True(locator.ValidatePath(dummyOverwatch));
    }

    [Fact]
    public async Task DetectInstallationsAsync_CustomPathConfigured_DiscoversCustomInstallation()
    {
        var customPath = Path.Combine(_tempDir, "Overwatch.exe");
        File.WriteAllText(customPath, "dummy binary content");

        _mockSettingsService.Current = new AppSettings().WithGameSettings("overwatch", gs => gs with { CustomExecutablePath = customPath });
        var locator = new OverwatchLocator(_mockSettingsService);

        var detected = await locator.DetectInstallationsAsync();

        Assert.Contains(detected, i => i.ExecutablePath.Equals(customPath, StringComparison.OrdinalIgnoreCase)
                                       && i.Source == OverwatchInstallSource.CustomBrowse);
    }

    [Fact]
    public async Task DetectInstallationsAsync_RealHostInspection_DiscoversInstalledOverwatchIfPresent()
    {
        var locator = new OverwatchLocator(_mockSettingsService);
        var detected = await locator.DetectInstallationsAsync();

        if (File.Exists(@"C:\Program Files (x86)\Overwatch\_retail_\Overwatch.exe"))
        {
            Assert.NotEmpty(detected);
            Assert.Contains(detected, i => i.ExecutablePath.EndsWith("Overwatch.exe", StringComparison.OrdinalIgnoreCase));
        }
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup errors
        }
    }
}
