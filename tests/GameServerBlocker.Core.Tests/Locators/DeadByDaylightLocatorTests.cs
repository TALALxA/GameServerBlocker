using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Locators;
using Xunit;

namespace GameServerBlocker.Core.Tests.Locators;

public class DeadByDaylightLocatorTests : IDisposable
{
    private readonly string _tempDir;

    public DeadByDaylightLocatorTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "GSB_DbdLocatorTests_" + Guid.NewGuid().ToString("N"));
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

    [Theory]
    [InlineData("DeadByDaylight-Win64-Shipping.exe")]
    [InlineData("DeadByDaylight-EGS-Shipping.exe")]
    [InlineData("DeadByDaylight.exe")]
    public void ValidatePath_ValidSteamEpicAndLauncherBinaries_ReturnsTrue(string exeName)
    {
        var fakeExe = Path.Combine(_tempDir, exeName);
        File.WriteAllText(fakeExe, "mock-pe");

        var locator = new DeadByDaylightLocator(new FakeSettingsService());

        Assert.True(locator.ValidatePath(fakeExe));
    }

    [Fact]
    public void ValidatePath_UnrelatedExecutable_ReturnsFalse()
    {
        var wrongExe = Path.Combine(_tempDir, "notepad.exe");
        File.WriteAllText(wrongExe, "mock-pe");

        var locator = new DeadByDaylightLocator(new FakeSettingsService());

        Assert.False(locator.ValidatePath(wrongExe));
    }

    [Fact]
    public void EpicGamesAppScanner_ParsesSingleItemManifestMovedToAnotherDrive()
    {
        const string itemJson = """
        {
          "DisplayName": "Dead by Daylight",
          "AppName": "Brill",
          "InstallLocation": "E:/MovedGames/Epic Games/DeadByDaylight"
        }
        """;

        var locations = EpicGamesAppScanner.ParseManifestInstallLocationsFromJson(
            itemJson,
            ["DeadByDaylight", "Dead by Daylight"]);

        Assert.Single(locations);
        Assert.Equal(@"E:\MovedGames\Epic Games\DeadByDaylight", locations[0]);
    }

    [Fact]
    public void EpicGamesAppScanner_ParsesLauncherInstalledDat()
    {
        const string datJson = """
        {
          "InstallationList": [
            {
              "InstallLocation": "C:\\Program Files\\Epic Games\\Fortnite",
              "AppName": "Fortnite"
            },
            {
              "InstallLocation": "G:\\Games\\DeadByDaylight",
              "AppName": "DeadByDaylight"
            }
          ]
        }
        """;

        var locations = EpicGamesAppScanner.ParseManifestInstallLocationsFromJson(
            datJson,
            ["DeadByDaylight", "Dead by Daylight"]);

        Assert.Single(locations);
        Assert.Equal(@"G:\Games\DeadByDaylight", locations[0]);
    }
}
