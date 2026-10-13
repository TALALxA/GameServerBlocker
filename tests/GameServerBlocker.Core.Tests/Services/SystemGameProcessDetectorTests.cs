using System.Diagnostics;
using GameServerBlocker.Infrastructure.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class SystemGameProcessDetectorTests
{
    [Fact]
    public void IsGameRunning_NullOrWhitespace_ReturnsFalse()
    {
        var detector = new SystemGameProcessDetector();

        Assert.False(detector.IsGameRunning(null!));
        Assert.False(detector.IsGameRunning(""));
        Assert.False(detector.IsGameRunning("   "));
    }

    [Fact]
    public void IsGameRunning_NonExistentProcess_ReturnsFalse()
    {
        var detector = new SystemGameProcessDetector();
        var nonExistentGameId = "Def_Not_Running_Proc_" + Guid.NewGuid().ToString("N");

        Assert.False(detector.IsGameRunning(nonExistentGameId));
    }

    [Fact]
    public void IsGameRunning_CurrentProcessName_ReturnsTrue()
    {
        var detector = new SystemGameProcessDetector();
        var currentProcName = Process.GetCurrentProcess().ProcessName;

        Assert.True(detector.IsGameRunning(currentProcName));
    }

    [Fact]
    public void IsGameRunning_KnownGames_DoesNotThrow()
    {
        var detector = new SystemGameProcessDetector();

        var exception = Record.Exception(() =>
        {
            _ = detector.IsGameRunning("overwatch");
            _ = detector.IsGameRunning("deadlock");
        });

        Assert.Null(exception);
    }
}
