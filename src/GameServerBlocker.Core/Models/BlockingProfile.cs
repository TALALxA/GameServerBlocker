namespace GameServerBlocker.Core.Models;

/// <summary>
/// Predefined blocking profiles supported for Overwatch in GameServer Blocker.
/// </summary>
public enum BlockingProfile
{
    /// <summary>
    /// Default state: No firewall blocking rules active for Overwatch.
    /// </summary>
    AllowAll = 0,

    /// <summary>
    /// Blocks Middle East regional Google Cloud server ranges (me-*).
    /// </summary>
    MiddleEast = 1,

    /// <summary>
    /// Blocks Asia regional Google Cloud server ranges (asia-*), excluding Australia.
    /// </summary>
    Asia = 2,

    /// <summary>
    /// Blocks regional Google Cloud server ranges outside Europe, forcing matchmaking to EU servers.
    /// </summary>
    OutsideEurope = 3,

    /// <summary>
    /// Blocks regional server ranges located in Europe.
    /// </summary>
    Europe = 4,

    /// <summary>
    /// Blocks regional server ranges outside Middle East, forcing matchmaking to ME servers.
    /// </summary>
    OutsideMiddleEast = 5,

    /// <summary>
    /// Blocks regional server ranges outside Asia, forcing matchmaking to Asia servers.
    /// </summary>
    OutsideAsia = 6,

    /// <summary>
    /// Blocks all regional server ranges across supported regions.
    /// </summary>
    AllRegions = 7
}
