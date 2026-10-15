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
    public void CleanupOldLogs_PurgesFilesOlderThanThreeDaysByDefault()
    {
        var fileOld5Days = Path.Combine(_tempLogDir, "gameserverblocker-2026-10-01.log");
        var fileOld4Days = Path.Combine(_tempLogDir, "gameserverblocker-2026-10-02.log");
        var fileRecent2Days = Path.Combine(_tempLogDir, "gameserverblocker-2026-10-13.log");
        var fileRecent1Day = Path.Combine(_tempLogDir, "gameserverblocker-2026-10-14.log");
        var fileToday = Path.Combine(_tempLogDir, "gameserverblocker-2026-10-15.log");

        File.WriteAllText(fileOld5Days, "old 5 days");
        File.SetLastWriteTimeUtc(fileOld5Days, DateTime.UtcNow.AddDays(-5));

        File.WriteAllText(fileOld4Days, "old 4 days");
        File.SetLastWriteTimeUtc(fileOld4Days, DateTime.UtcNow.AddDays(-4));

        File.WriteAllText(fileRecent2Days, "recent 2 days");
        File.SetLastWriteTimeUtc(fileRecent2Days, DateTime.UtcNow.AddDays(-2));

        File.WriteAllText(fileRecent1Day, "recent 1 day");
        File.SetLastWriteTimeUtc(fileRecent1Day, DateTime.UtcNow.AddDays(-1));

        File.WriteAllText(fileToday, "today");
        File.SetLastWriteTimeUtc(fileToday, DateTime.UtcNow);

        using (var provider = new FileLoggerProvider(_tempLogDir))
        {
            provider.CleanupOldLogs();
        }

        Assert.False(File.Exists(fileOld5Days));
        Assert.False(File.Exists(fileOld4Days));
        Assert.True(File.Exists(fileRecent2Days));
        Assert.True(File.Exists(fileRecent1Day));
        Assert.True(File.Exists(fileToday));
    }

    [Fact]
    public void CleanupOldLogs_EnforcesMaximumThreeFilesLimit()
    {
        var file1 = Path.Combine(_tempLogDir, "gameserverblocker-file1.log");
        var file2 = Path.Combine(_tempLogDir, "gameserverblocker-file2.log");
        var file3 = Path.Combine(_tempLogDir, "gameserverblocker-file3.log");
        var file4 = Path.Combine(_tempLogDir, "gameserverblocker-file4.log");
        var file5 = Path.Combine(_tempLogDir, "gameserverblocker-file5.log");

        File.WriteAllText(file1, "file1");
        File.SetLastWriteTimeUtc(file1, DateTime.UtcNow.AddHours(-10));

        File.WriteAllText(file2, "file2");
        File.SetLastWriteTimeUtc(file2, DateTime.UtcNow.AddHours(-8));

        File.WriteAllText(file3, "file3");
        File.SetLastWriteTimeUtc(file3, DateTime.UtcNow.AddHours(-6));

        File.WriteAllText(file4, "file4");
        File.SetLastWriteTimeUtc(file4, DateTime.UtcNow.AddHours(-4));

        File.WriteAllText(file5, "file5");
        File.SetLastWriteTimeUtc(file5, DateTime.UtcNow.AddHours(-2));

        using (var provider = new FileLoggerProvider(_tempLogDir))
        {
            provider.CleanupOldLogs();
        }

        var remainingFiles = Directory.GetFiles(_tempLogDir, "*.log");
        Assert.Equal(3, remainingFiles.Length);
        Assert.False(File.Exists(file1));
        Assert.False(File.Exists(file2));
        Assert.True(File.Exists(file3));
        Assert.True(File.Exists(file4));
        Assert.True(File.Exists(file5));
    }

    [Fact]
    public void FileLoggerProvider_CleansUpOldLogsOnStartup()
    {
        var oldFile = Path.Combine(_tempLogDir, "gameserverblocker-archive-2025-01-01.log");
        File.WriteAllText(oldFile, "stale log from previous session");
        File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddDays(-10));

        Assert.True(File.Exists(oldFile));

        using (var provider = new FileLoggerProvider(_tempLogDir))
        {
            // Constructor automatically runs CleanupOldLogs()
        }

        Assert.False(File.Exists(oldFile));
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
