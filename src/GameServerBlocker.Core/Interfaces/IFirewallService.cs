using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Core.Interfaces;

/// <summary>
/// Service providing high-level Windows Firewall operations for GameServer Blocker.
/// </summary>
public interface IFirewallService
{
    /// <summary>
    /// Enumerates currently installed firewall rules owned by GameServer Blocker (Grouping = GameServerBlocker).
    /// </summary>
    Task<IReadOnlyList<InstalledRuleInfo>> GetManagedRulesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Detects which profile (if any) is currently active based on installed firewall rules.
    /// </summary>
    Task<BlockingProfile> GetActiveProfileAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Detects which profile (if any) is currently active based on installed firewall rules, filtered by program path.
    /// </summary>
    Task<BlockingProfile> GetActiveProfileAsync(string? programPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Safely applies the requested blocking profile using transactional generation swapping.
    /// </summary>
    Task<FirewallApplyResult> ApplyProfileAsync(
        BlockingProfile profile,
        IReadOnlyList<CloudPrefix> targetPrefixes,
        string overwatchExecutablePath,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes all firewall rules managed by GameServer Blocker, allowing all game servers.
    /// </summary>
    Task<FirewallApplyResult> AllowAllServersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes firewall rules managed by GameServer Blocker for the specified program path, allowing all game servers for that program.
    /// </summary>
    Task<FirewallApplyResult> AllowAllServersAsync(string? programPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reconciles firewall state on startup (removes orphaned disabled rules or stale interrupted generations).
    /// </summary>
    Task ReconcileStartupStateAsync(CancellationToken cancellationToken = default);
}
