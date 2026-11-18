using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Ipc;

/// <summary>
/// IPC request sent from unelevated application to elevated worker.
/// </summary>
public record IpcRequest
{
    public required string Command { get; init; } // Ping, ApplyProfile, AllowAll, Reconcile
    public BlockingProfile Profile { get; init; }
    public string? ProgramPath { get; init; }
    public IReadOnlyList<string> Prefixes { get; init; } = Array.Empty<string>();
}

/// <summary>
/// IPC response returned from elevated worker to unelevated application.
/// </summary>
public record IpcResponse
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public BlockingProfile ActiveProfile { get; init; }
    public int RulesCreated { get; init; }
    public int RulesDeleted { get; init; }
    public bool RequiresElevation { get; init; }
    public string? ErrorDetails { get; init; }

    public FirewallApplyResult ToApplyResult() => new(
        Success: Success,
        ActiveProfile: ActiveProfile,
        RulesCreated: RulesCreated,
        RulesDeleted: RulesDeleted,
        Message: Message,
        RequiresElevation: RequiresElevation,
        ErrorDetails: ErrorDetails);

    public static IpcResponse FromApplyResult(FirewallApplyResult result) => new()
    {
        Success = result.Success,
        Message = result.Message,
        ActiveProfile = result.ActiveProfile,
        RulesCreated = result.RulesCreated,
        RulesDeleted = result.RulesDeleted,
        RequiresElevation = result.RequiresElevation,
        ErrorDetails = result.ErrorDetails
    };
}
