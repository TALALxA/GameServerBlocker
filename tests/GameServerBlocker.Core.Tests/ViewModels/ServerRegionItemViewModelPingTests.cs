using System.Collections.Generic;
using System.Windows.Media;
using GameServerBlocker.App.ViewModels;
using Xunit;

namespace GameServerBlocker.Core.Tests.ViewModels;

public class ServerRegionItemViewModelPingTests
{
    [Fact]
    public void PingDisplay_DefaultsToPlaceholder()
    {
        var vm = new ServerRegionItemViewModel("Europe", "Europe", "Frankfurt");
        Assert.Equal("-- ms", vm.PingDisplay);
    }

    [Fact]
    public void PingDisplay_UnavailableRegion_ReturnsNA()
    {
        var vm = new ServerRegionItemViewModel("MiddleEast", "Middle East", "No servers", isAvailable: false);
        Assert.Equal("N/A", vm.PingDisplay);
    }

    [Fact]
    public void PingDisplay_WhenPinging_ReturnsEllipsis()
    {
        var vm = new ServerRegionItemViewModel("Europe", "Europe", "Frankfurt");
        vm.IsPinging = true;
        Assert.Equal("...", vm.PingDisplay);
    }

    [Fact]
    public void PingDisplay_WhenPingSet_ReturnsFormattedMilliseconds()
    {
        var vm = new ServerRegionItemViewModel("Europe", "Europe", "Frankfurt");
        vm.PingMs = 42;
        Assert.Equal("42 ms", vm.PingDisplay);
    }

    [Theory]
    [InlineData(25, 0x34, 0xD3, 0x99)]   // Low latency (<60ms) -> Green
    [InlineData(75, 0xFB, 0xBF, 0x24)]   // Medium latency (60-120ms) -> Amber
    [InlineData(140, 0x94, 0xA3, 0xB8)]  // High latency (>120ms) -> Muted Gray
    public void PingForegroundBrush_ReflectsQualityTiers(int pingMs, byte expectedR, byte expectedG, byte expectedB)
    {
        var vm = new ServerRegionItemViewModel("Europe", "Europe", "Frankfurt");
        vm.PingMs = pingMs;

        var solidBrush = Assert.IsType<SolidColorBrush>(vm.PingForegroundBrush);
        Assert.Equal(Color.FromRgb(expectedR, expectedG, expectedB), solidBrush.Color);
    }

    [Fact]
    public void PingForegroundBrush_NullPing_ReturnsNeutralBrush()
    {
        var vm = new ServerRegionItemViewModel("Europe", "Europe", "Frankfurt");
        vm.PingMs = null;

        var solidBrush = Assert.IsType<SolidColorBrush>(vm.PingForegroundBrush);
        Assert.Equal(Color.FromRgb(0x64, 0x74, 0x8B), solidBrush.Color);
    }

    [Fact]
    public void PropertyChangeNotifications_FiredOnPingChanges()
    {
        var vm = new ServerRegionItemViewModel("Europe", "Europe", "Frankfurt");
        var changedProps = new List<string>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != null) changedProps.Add(e.PropertyName);
        };

        vm.PingMs = 50;

        Assert.Contains(nameof(ServerRegionItemViewModel.PingMs), changedProps);
        Assert.Contains(nameof(ServerRegionItemViewModel.PingDisplay), changedProps);
        Assert.Contains(nameof(ServerRegionItemViewModel.PingForegroundBrush), changedProps);
    }
}
