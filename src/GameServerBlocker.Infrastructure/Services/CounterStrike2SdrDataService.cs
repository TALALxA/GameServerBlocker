using Microsoft.Extensions.Logging;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Retrieves and validates Valve Steam Datagram Relay (SDR) endpoints for Counter-Strike 2 directly in memory.
/// </summary>
public sealed class CounterStrike2SdrDataService : ValveSdrDataServiceBase
{
    public const string SdrConfigUrl = "https://api.steampowered.com/ISteamApps/GetSDRConfig/v1?appid=730";

    public CounterStrike2SdrDataService(HttpClient? httpClient = null, ILogger<CounterStrike2SdrDataService>? logger = null)
        : base(SdrConfigUrl, "Counter-Strike 2", httpClient, logger)
    {
    }
}
