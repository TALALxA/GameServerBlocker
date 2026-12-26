using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Infrastructure.Logging;
using GameServerBlocker.Infrastructure.Services;

namespace GameServerBlocker.Infrastructure;

/// <summary>
/// Composition root extension methods registering GameServer Blocker infrastructure and core services.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers all GameServer Blocker infrastructure services, file logging, and settings management into the DI container.
    /// </summary>
    public static IServiceCollection AddGameServerBlockerInfrastructure(
        this IServiceCollection services,
        string? logDirectory = null,
        string? settingsPath = null)
    {
        // Settings persistence
        services.AddSingleton<ISettingsService>(sp =>
        {
            var logger = sp.GetService<ILogger<JsonSettingsService>>();
            return new JsonSettingsService(settingsPath, logger);
        });

        // Structured file logging to %LOCALAPPDATA%\GameServerBlocker\Logs\
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
            builder.AddGameServerBlockerFileLogger(logDirectory);
        });

        // Game locators, data feeds, and multi-game registry
        services.AddSingleton<ICloudDataService, GoogleCloudDataService>();
        services.AddSingleton<IOverwatchLocator, Locators.OverwatchLocator>();
        services.AddSingleton<DeadlockSdrDataService>();
        services.AddSingleton<Locators.DeadlockLocator>();
        services.AddSingleton<DeadByDaylightAwsDataService>();
        services.AddSingleton<Locators.DeadByDaylightLocator>();
        services.AddSingleton<CounterStrike2SdrDataService>();
        services.AddSingleton<Locators.CounterStrike2Locator>();
        services.AddSingleton<IGameRegistry, GameRegistry>();

        // Windows Firewall COM and elevated IPC worker services
        services.AddSingleton<Firewall.IFirewallPolicyAdapter, Firewall.WindowsFirewallComAdapter>();
        services.AddSingleton<IElevatedWorkerClient, Ipc.ElevatedWorkerClient>();
        services.AddSingleton<IFirewallService, Firewall.FirewallService>();

        // System startup service
        services.AddSingleton<IStartupService, Services.WindowsStartupService>();

        // Running game process monitor
        services.AddSingleton<IGameProcessDetector, SystemGameProcessDetector>();

        // GitHub Releases update checker
        services.AddSingleton<IAppUpdateService, GitHubAppUpdateService>();

        return services;
    }
}
