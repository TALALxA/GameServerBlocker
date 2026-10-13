namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Detects whether supported game processes are currently running on the system.
/// </summary>
public interface IGameProcessDetector
{
    /// <summary>
    /// Checks whether the specified game is currently running.
    /// </summary>
    bool IsGameRunning(string gameId);
}
