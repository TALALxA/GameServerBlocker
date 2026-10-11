using GameServerBlocker.App.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class ThemeManagerTests
{
    [Fact]
    public void ThemeConstants_AreWellFormedHexColors()
    {
        Assert.StartsWith("#", ThemeManager.OverwatchPrimaryHex);
        Assert.Equal(7, ThemeManager.OverwatchPrimaryHex.Length);

        Assert.StartsWith("#", ThemeManager.DeadlockPrimaryHex);
        Assert.Equal(7, ThemeManager.DeadlockPrimaryHex.Length);

        Assert.Equal("#F06414", ThemeManager.OverwatchPrimaryHex);
        Assert.Equal("#14B8A6", ThemeManager.DeadlockPrimaryHex);
    }

    [Theory]
    [InlineData("overwatch")]
    [InlineData("deadlock")]
    [InlineData("unknown_game")]
    [InlineData("")]
    public void ApplyGameTheme_DoesNotThrowInHeadlessEnvironment(string gameId)
    {
        // In unit test runner without Application.Current, ApplyGameTheme must safely no-op without exceptions
        var exception = Record.Exception(() => ThemeManager.ApplyGameTheme(gameId));
        Assert.Null(exception);
    }
}
