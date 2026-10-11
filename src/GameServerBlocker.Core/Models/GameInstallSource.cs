namespace GameServerBlocker.Core.Models;

/// <summary>
/// Method or origin through which a game installation was discovered on the machine.
/// </summary>
public enum GameInstallSource
{
    RunningProcess,
    BattleNetRegistry,
    SteamLibrary,
    DefaultDirectory,
    CustomBrowse
}
