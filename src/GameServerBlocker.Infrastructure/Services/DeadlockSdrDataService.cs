using Microsoft.Extensions.Logging;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Retrieves and validates Valve Steam Datagram Relay (SDR) endpoints for Deadlock directly in memory.
/// </summary>
public sealed class DeadlockSdrDataService : ValveSdrDataServiceBase
{
    public const string SdrConfigUrl = "https://api.steampowered.com/ISteamApps/GetSDRConfig/v1?appid=1422450";

    public DeadlockSdrDataService(HttpClient? httpClient = null, ILogger<DeadlockSdrDataService>? logger = null)
        : base(SdrConfigUrl, "Deadlock", httpClient, logger)
    {
    }
}
