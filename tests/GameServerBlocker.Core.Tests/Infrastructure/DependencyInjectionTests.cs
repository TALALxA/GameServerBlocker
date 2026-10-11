using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Infrastructure;
using Xunit;

namespace GameServerBlocker.Core.Tests.Infrastructure;

public class DependencyInjectionTests
{
    [Fact]
    public void AddGameServerBlockerInfrastructure_RegistersAllCoreContracts()
    {
        var services = new ServiceCollection();
        services.AddGameServerBlockerInfrastructure();

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetService<ISettingsService>());
        Assert.NotNull(provider.GetService<ICloudDataService>());
        Assert.NotNull(provider.GetService<IOverwatchLocator>());
        Assert.NotNull(provider.GetService<IFirewallService>());
        Assert.NotNull(provider.GetService<IElevatedWorkerClient>());
        Assert.NotNull(provider.GetService<ILoggerFactory>());
    }

    [Fact]
    public void SettingsService_ResolvesAsSingleton()
    {
        var services = new ServiceCollection();
        services.AddGameServerBlockerInfrastructure();

        using var provider = services.BuildServiceProvider();

        var instance1 = provider.GetRequiredService<ISettingsService>();
        var instance2 = provider.GetRequiredService<ISettingsService>();

        Assert.Same(instance1, instance2);
    }
}
