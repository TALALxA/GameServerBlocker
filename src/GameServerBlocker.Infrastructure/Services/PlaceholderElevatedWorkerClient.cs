using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Mock or placeholder implementation of IElevatedWorkerClient for testing.
/// </summary>
public sealed class PlaceholderElevatedWorkerClient : IElevatedWorkerClient
{
    public bool IsElevatedProcessAvailable => true;

    public Task<FirewallApplyResult> ExecuteFirewallTransactionAsync(
        BlockingProfile profile,
        IReadOnlyList<FirewallRuleSpec> newRules,
        string oldGenerationToRetainOrClean,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new FirewallApplyResult(
            Success: true,
            ActiveProfile: profile,
            RulesCreated: newRules.Count,
            RulesDeleted: 0,
            Message: "Placeholder transaction completed."));
    }

    public Task<FirewallApplyResult> ExecuteCleanupAsync(CancellationToken cancellationToken = default) =>
        ExecuteCleanupAsync(null, cancellationToken);

    public Task<FirewallApplyResult> ExecuteCleanupAsync(string? programPath, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new FirewallApplyResult(
            Success: true,
            ActiveProfile: BlockingProfile.AllowAll,
            RulesCreated: 0,
            RulesDeleted: 0,
            Message: "Placeholder cleanup completed."));
    }

    public Task<FirewallApplyResult> ExecuteReconcileAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new FirewallApplyResult(
            Success: true,
            ActiveProfile: BlockingProfile.AllowAll,
            RulesCreated: 0,
            RulesDeleted: 0,
            Message: "Placeholder reconcile completed."));
    }
}
