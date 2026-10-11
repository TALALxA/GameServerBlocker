using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Client interface for communicating with the elevated worker helper (GameServerBlocker.Elevated) via IPC.
/// </summary>
public interface IElevatedWorkerClient
{
    /// <summary>
    /// Checks whether the elevated worker is available or can be spawned.
    /// </summary>
    bool IsElevatedProcessAvailable { get; }

    /// <summary>
    /// Executes a transaction on Windows Firewall through the elevated helper process.
    /// </summary>
    Task<FirewallApplyResult> ExecuteFirewallTransactionAsync(
        BlockingProfile profile,
        IReadOnlyList<FirewallRuleSpec> newRules,
        string oldGenerationToRetainOrClean,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes all GameServerBlocker rules through the elevated helper process.
    /// </summary>
    Task<FirewallApplyResult> ExecuteCleanupAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes GameServerBlocker rules through the elevated helper process, filtered by program path.
    /// </summary>
    Task<FirewallApplyResult> ExecuteCleanupAsync(string? programPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reconciles startup firewall state (removes orphaned disabled rules and stale generations) via the elevated helper.
    /// </summary>
    Task<FirewallApplyResult> ExecuteReconcileAsync(CancellationToken cancellationToken = default);
}
