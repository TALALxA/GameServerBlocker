using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _settingsFile;

    public SettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "gsb_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _settingsFile = Path.Combine(_tempDir, "settings.json");
    }

    [Fact]
    public async Task LoadAsync_FileDoesNotExist_ReturnsDefaultSettings()
    {
        var service = new JsonSettingsService(_settingsFile);

        var settings = await service.LoadAsync();

        Assert.NotNull(settings);
        Assert.Equal("overwatch", settings.SelectedGameId);
        Assert.Null(settings.GetGameSettings("overwatch").CustomExecutablePath);
        Assert.True(settings.CheckStalenessOnStartup);
        Assert.False(settings.StartWithWindows);
        Assert.True(settings.MinimizeToTrayOnClose);
        Assert.True(settings.StartMinimized);
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTripsCorrectly()
    {
        var service = new JsonSettingsService(_settingsFile);
        var expected = new AppSettings
        {
            SelectedGameId = "deadlock",
            Games = new Dictionary<string, GameSettings>(StringComparer.OrdinalIgnoreCase)
            {
                ["overwatch"] = new GameSettings { CustomExecutablePath = @"C:\Games\Overwatch\_retail_\Overwatch.exe" },
                ["deadlock"] = new GameSettings { CustomExecutablePath = @"D:\Steam\deadlock.exe" }
            },
            CheckStalenessOnStartup = false,
            StartWithWindows = true,
            MinimizeToTrayOnClose = false,
            StartMinimized = false
        };

        await service.SaveAsync(expected);

        var service2 = new JsonSettingsService(_settingsFile);
        var actual = await service2.LoadAsync();

        Assert.NotNull(actual);
        Assert.Equal(expected.SelectedGameId, actual.SelectedGameId);
        Assert.Equal(expected.GetGameSettings("overwatch").CustomExecutablePath, actual.GetGameSettings("overwatch").CustomExecutablePath);
        Assert.Equal(expected.GetGameSettings("deadlock").CustomExecutablePath, actual.GetGameSettings("deadlock").CustomExecutablePath);
        Assert.Equal(expected.CheckStalenessOnStartup, actual.CheckStalenessOnStartup);
        Assert.True(actual.StartWithWindows);
        Assert.False(actual.MinimizeToTrayOnClose);
        Assert.False(actual.StartMinimized);
    }

    [Fact]
    public async Task UpdateAsync_MutatesAndPersists()
    {
        var service = new JsonSettingsService(_settingsFile);
        await service.LoadAsync();

        var updated = await service.UpdateAsync(s => s.WithGameSettings("overwatch", gs => gs with
        {
            CustomExecutablePath = @"C:\Custom\Overwatch.exe"
        }) with
        {
            StartWithWindows = true
        });

        Assert.Equal(@"C:\Custom\Overwatch.exe", updated.GetGameSettings("overwatch").CustomExecutablePath);
        Assert.True(updated.StartWithWindows);
        Assert.Equal(@"C:\Custom\Overwatch.exe", service.Current.GetGameSettings("overwatch").CustomExecutablePath);

        // Verify persisted to disk
        var reloadedService = new JsonSettingsService(_settingsFile);
        var onDisk = await reloadedService.LoadAsync();
        Assert.Equal(@"C:\Custom\Overwatch.exe", onDisk.GetGameSettings("overwatch").CustomExecutablePath);
        Assert.True(onDisk.StartWithWindows);
    }

    [Fact]
    public async Task LoadAsync_CorruptedFile_RecoversWithDefaults()
    {
        await File.WriteAllTextAsync(_settingsFile, "{ this is not valid json : [");

        var service = new JsonSettingsService(_settingsFile);
        var settings = await service.LoadAsync();

        Assert.NotNull(settings);
        Assert.Equal("overwatch", settings.SelectedGameId);
        Assert.Null(settings.GetGameSettings("overwatch").CustomExecutablePath);
        Assert.True(settings.CheckStalenessOnStartup);
    }

    [Fact]
    public async Task LoadAsync_ExistingFileWithLegacyProperties_DeserializesGracefully()
    {
        // Simulates existing settings.json from earlier versions containing legacy DiagnosticsEnabled and Theme
        var legacyJson = """
        {
          "SelectedGameId": "deadlock",
          "CheckStalenessOnStartup": false,
          "DiagnosticsEnabled": true,
          "Theme": "Dark",
          "StartWithWindows": true,
          "MinimizeToTrayOnClose": true,
          "StartMinimized": false
        }
        """;
        await File.WriteAllTextAsync(_settingsFile, legacyJson);

        var service = new JsonSettingsService(_settingsFile);
        var settings = await service.LoadAsync();

        Assert.NotNull(settings);
        Assert.Equal("deadlock", settings.SelectedGameId);
        Assert.False(settings.CheckStalenessOnStartup);
        Assert.True(settings.StartWithWindows);
        Assert.True(settings.MinimizeToTrayOnClose);
        Assert.False(settings.StartMinimized);
    }

    [Fact]
    public async Task LoadAsync_FileDoesNotExist_LogsDefaultsOnlyOnceAcrossMultipleCalls()
    {
        var testLogger = new TestLogger<JsonSettingsService>();
        var service = new JsonSettingsService(_settingsFile, testLogger);

        await service.LoadAsync();
        await service.LoadAsync();
        await service.LoadAsync();

        var defaultsLogs = testLogger.Messages.Where(m => m.Contains("No saved settings found")).ToList();
        Assert.Single(defaultsLogs);
    }

    [Fact]
    public async Task SaveAsync_AndUpdateAsync_DoNotLogAtInformationLevel()
    {
        var testLogger = new TestLogger<JsonSettingsService>();
        var service = new JsonSettingsService(_settingsFile, testLogger);

        await service.SaveAsync(new AppSettings());
        await service.UpdateAsync(s => s with { CheckStalenessOnStartup = false });

        Assert.DoesNotContain(testLogger.Entries, e => e.Level >= LogLevel.Information);
        Assert.Contains(testLogger.Entries, e => e.Level == LogLevel.Debug && e.Message == "Settings updated.");
    }

    [Fact]
    public async Task SaveAsync_LeavesNoTemporaryFilesBehind()
    {
        var service = new JsonSettingsService(_settingsFile);
        await service.SaveAsync(new AppSettings { CheckStalenessOnStartup = false });

        var tempFiles = Directory.GetFiles(_tempDir, "*.tmp");
        Assert.Empty(tempFiles);
        Assert.True(File.Exists(_settingsFile));
    }


    private class TestLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = new();
        public List<(LogLevel Level, string Message)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            Messages.Add(message);
            Entries.Add((logLevel, message));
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
