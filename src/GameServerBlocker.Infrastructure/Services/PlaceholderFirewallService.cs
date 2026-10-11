using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Mock or placeholder implementation of IFirewallService for testing.
/// </summary>
public sealed class PlaceholderFirewallService : IFirewallService
{
    public Task<IReadOnlyList<InstalledRuleInfo>> GetManagedRulesAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<InstalledRuleInfo> empty = Array.Empty<InstalledRuleInfo>();
        return Task.FromResult(empty);
    }

    public Task<BlockingProfile> GetActiveProfileAsync(CancellationToken cancellationToken = default) =>
        GetActiveProfileAsync(null, cancellationToken);

    public Task<BlockingProfile> GetActiveProfileAsync(string? programPath, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(BlockingProfile.AllowAll);
    }

    public Task<FirewallApplyResult> ApplyProfileAsync(
        BlockingProfile profile,
        IReadOnlyList<CloudPrefix> targetPrefixes,
        string overwatchExecutablePath,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new FirewallApplyResult(
            Success: true,
            ActiveProfile: profile,
            RulesCreated: 0,
            RulesDeleted: 0,
            Message: "Firewall rules applied successfully."));
    }

    public Task<FirewallApplyResult> AllowAllServersAsync(CancellationToken cancellationToken = default) =>
        AllowAllServersAsync(null, cancellationToken);

    public Task<FirewallApplyResult> AllowAllServersAsync(string? programPath, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new FirewallApplyResult(
            Success: true,
            ActiveProfile: BlockingProfile.AllowAll,
            RulesCreated: 0,
            RulesDeleted: 0,
            Message: "All server blocks cleared."));
    }

    public Task ReconcileStartupStateAsync(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }
}
