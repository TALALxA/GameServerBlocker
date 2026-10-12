namespace GameServerBlocker.Core.Models;

/// <summary>
/// High-level server filtering mode selected in the UI.
/// </summary>
public enum ServerFilterMode
{
    /// <summary>
    /// All servers and regions allowed (no blocking rules).
    /// </summary>
    AllowAll = 0,

    /// <summary>
    /// Prevents matchmaking on a specific selected region.
    /// </summary>
    BlockRegion = 1,

    /// <summary>
    /// Forces matchmaking onto a specific region by blocking outside regions.
    /// </summary>
    AllowOnlyRegion = 2
}
