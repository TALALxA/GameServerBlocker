using System.Diagnostics;
using GameServerBlocker.Core.Interfaces;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Detects running game processes using the Windows system process list.
/// </summary>
public sealed class SystemGameProcessDetector : IGameProcessDetector
{
    private static readonly Dictionary<string, string[]> GameProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["overwatch"] = ["Overwatch"],
        ["deadlock"] = ["project8", "deadlock"],
        ["deadbydaylight"] = ["DeadByDaylight-Win64-Shipping", "DeadByDaylight-EGS-Shipping", "DeadByDaylight"],
        ["cs2"] = ["cs2"]
    };

    public bool IsGameRunning(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
            return false;

        if (!GameProcessNames.TryGetValue(gameId, out var targetNames))
        {
            targetNames = [gameId];
        }

        foreach (var processName in targetNames)
        {
            try
            {
                var processes = Process.GetProcessesByName(processName);
                if (processes.Length > 0)
                {
                    foreach (var proc in processes)
                    {
                        proc.Dispose();
                    }
                    return true;
                }
            }
            catch
            {
                // Gracefully ignore access or enumeration errors
            }
        }

        return false;
    }
}
