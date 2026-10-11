namespace GameServerBlocker.Core.Models;

/// <summary>
/// Method or origin through which Overwatch was discovered on the machine.
/// </summary>
public enum OverwatchInstallSource
{
    RunningProcess,
    BattleNetRegistry,
    SteamLibrary,
    DefaultDirectory,
    CustomBrowse
}

/// <summary>
/// Represents a detected or configured installation of the Overwatch executable.
/// </summary>
public record OverwatchInstallation(
    string ExecutablePath,
    OverwatchInstallSource Source,
    string? DisplayName = null,
    bool Exists = true);
