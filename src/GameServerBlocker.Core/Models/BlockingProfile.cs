namespace GameServerBlocker.Core.Models;

/// <summary>
/// Predefined blocking profiles supported for Overwatch in GameServer Blocker.
/// </summary>
[Flags]
public enum BlockingProfile
{
    /// <summary>
    /// Default state: No firewall blocking rules active for game.
    /// </summary>
    AllowAll = 0,

    /// <summary>
    /// Blocks Middle East regional server ranges.
    /// </summary>
    MiddleEast = 1 << 0,

    /// <summary>
    /// Blocks Asia regional server ranges.
    /// </summary>
    Asia = 1 << 1,

    /// <summary>
    /// Blocks regional server ranges located in Europe.
    /// </summary>
    Europe = 1 << 2,

    /// <summary>
    /// Blocks North America regional server ranges.
    /// </summary>
    NorthAmerica = 1 << 3,

    /// <summary>
    /// Blocks South America regional server ranges.
    /// </summary>
    SouthAmerica = 1 << 4,

    /// <summary>
    /// Blocks Oceania and Australia regional server ranges.
    /// </summary>
    Oceania = 1 << 5,

    /// <summary>
    /// Legacy profile: Blocks regional server ranges outside Europe (Middle East + Asia).
    /// </summary>
    OutsideEurope = 1 << 6,

    /// <summary>
    /// Legacy profile: Blocks regional server ranges outside Asia (Middle East + Europe).
    /// </summary>
    OutsideAsia = 1 << 7,

    /// <summary>
    /// Legacy profile: Blocks regional server ranges outside Middle East (Asia + Europe).
    /// </summary>
    OutsideMiddleEast = 1 << 8,

    /// <summary>
    /// Blocks all regional server ranges across supported regions.
    /// </summary>
    AllRegions = MiddleEast | Asia | Europe | NorthAmerica | SouthAmerica | Oceania
}
