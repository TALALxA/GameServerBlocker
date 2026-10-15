using System;
using System.Threading;
using System.Threading.Tasks;
using GameServerBlocker.Infrastructure.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class RegionPingServiceTests
{
    [Fact]
    public async Task MeasurePingAsync_UnknownGame_ReturnsNull()
    {
        var service = new RegionPingService();
        var result = await service.MeasurePingAsync("nonexistent_game", "Europe");
        Assert.Null(result);
    }

    [Fact]
    public async Task MeasurePingAsync_UnknownRegion_ReturnsNull()
    {
        var service = new RegionPingService();
        var result = await service.MeasurePingAsync("overwatch", "Antarctica");
        Assert.Null(result);
    }

    [Fact]
    public async Task MeasurePingAsync_EmptyInputs_ReturnsNull()
    {
        var service = new RegionPingService();
        Assert.Null(await service.MeasurePingAsync("", "Europe"));
        Assert.Null(await service.MeasurePingAsync("overwatch", ""));
    }

    [Fact]
    public async Task MeasurePingAsync_CancelledToken_ReturnsNullImmediately()
    {
        var service = new RegionPingService();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await service.MeasurePingAsync("deadlock", "Europe", cts.Token);
        Assert.Null(result);
    }

    [Fact]
    public async Task MeasureAllPingsAsync_CancelledToken_ReturnsEmptyOrNullResults()
    {
        var service = new RegionPingService();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var results = await service.MeasureAllPingsAsync("deadlock", ["Europe", "Asia"], cts.Token);
        Assert.NotNull(results);
        Assert.Null(results["Europe"]);
        Assert.Null(results["Asia"]);
    }
}
