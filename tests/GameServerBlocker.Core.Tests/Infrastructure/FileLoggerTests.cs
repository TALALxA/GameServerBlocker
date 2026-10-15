using Microsoft.Extensions.Logging;
using GameServerBlocker.Infrastructure.Logging;
using Xunit;

namespace GameServerBlocker.Core.Tests.Infrastructure;

public class FileLoggerTests : IDisposable
{
    private readonly string _tempLogDir;

    public FileLoggerTests()
    {
        _tempLogDir = Path.Combine(Path.GetTempPath(), "gsb_log_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempLogDir);
    }

    [Fact]
    public void FileLogger_WritesFormattedEntriesToDisk()
    {
        using (var provider = new FileLoggerProvider(_tempLogDir))
        {
            var logger = provider.CreateLogger("TestCategory");
            logger.LogInformation("Test information message {Code}", 42);
            logger.LogWarning("Test warning message");

            // Give logger worker thread a moment to process the queue
            Thread.Sleep(300);
        }

        var expectedDate = DateTimeOffset.Now.ToString("yyyy-MM-dd");
        var expectedFile = Path.Combine(_tempLogDir, $"gameserverblocker-{expectedDate}.log");
        Assert.True(File.Exists(expectedFile));

        var content = File.ReadAllText(expectedFile);
        Assert.Contains("[INFO] Test information message 42", content);
        Assert.Contains("[WARNING] Test warning message", content);
        Assert.DoesNotContain("TestCategory", content);
    }

    [Fact]
    public void FileLogger_OmitsCategoryAndTimestampFromLogOutput()
    {
        using (var provider = new FileLoggerProvider(_tempLogDir))
        {
            var logger = provider.CreateLogger("GameServerBlocker.Infrastructure.Services.JsonSettingsService");
            logger.LogInformation("Configuration loaded");
            logger.LogError("An error occurred");

            Thread.Sleep(300);
        }

        var expectedDate = DateTimeOffset.Now.ToString("yyyy-MM-dd");
        var expectedFile = Path.Combine(_tempLogDir, $"gameserverblocker-{expectedDate}.log");
        Assert.True(File.Exists(expectedFile));

        var content = File.ReadAllText(expectedFile);
        Assert.Contains("[INFO] Configuration loaded", content);
        Assert.Contains("[ERROR] An error occurred", content);
        Assert.DoesNotContain("JsonSettingsService", content);
        Assert.DoesNotContain(expectedDate, content);
    }

    [Fact]
    public void CleanupOldLogs_PurgesFilesOlderThanRetentionCutoff()
    {
        var legacyOldFile = Path.Combine(_tempLogDir, "gameserverblocker-archive-2025-01-01.log");
        var newOldFile = Path.Combine(_tempLogDir, "gameserverblocker-2025-01-01.log");
        var recentFile = Path.Combine(_tempLogDir, $"gameserverblocker-{DateTimeOffset.Now:yyyy-MM-dd}.log");

        File.WriteAllText(legacyOldFile, "legacy old log content");
        File.SetLastWriteTimeUtc(legacyOldFile, DateTime.UtcNow.AddDays(-10));

        File.WriteAllText(newOldFile, "new old log content");
        File.SetLastWriteTimeUtc(newOldFile, DateTime.UtcNow.AddDays(-10));

        File.WriteAllText(recentFile, "recent log content");
        File.SetLastWriteTimeUtc(recentFile, DateTime.UtcNow.AddDays(-1));

        using (var provider = new FileLoggerProvider(_tempLogDir))
        {
            provider.CleanupOldLogs(maxRetentionDays: 7);
        }

        Assert.False(File.Exists(legacyOldFile));
        Assert.False(File.Exists(newOldFile));
        Assert.True(File.Exists(recentFile));
    }

    [Fact]
    public void CleanupOldLogs_PurgesOldestFilesWhenExceedingQuota()
    {
        var file1 = Path.Combine(_tempLogDir, "gameserverblocker-2026-10-01.log");
        var file2 = Path.Combine(_tempLogDir, "gameserverblocker-2026-10-02.log");

        File.WriteAllBytes(file1, new byte[1024]);
        File.SetLastWriteTimeUtc(file1, DateTime.UtcNow.AddDays(-2));

        File.WriteAllBytes(file2, new byte[1024]);
        File.SetLastWriteTimeUtc(file2, DateTime.UtcNow.AddDays(-1));

        using (var provider = new FileLoggerProvider(_tempLogDir))
        {
            provider.CleanupOldLogs(maxRetentionDays: 30, maxDirectorySizeBytes: 1500);
        }

        Assert.False(File.Exists(file1));
        Assert.True(File.Exists(file2));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempLogDir))
            {
                Directory.Delete(_tempLogDir, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup errors
        }
    }
}
