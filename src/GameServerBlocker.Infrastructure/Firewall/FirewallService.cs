using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Ipc;

namespace GameServerBlocker.Infrastructure.Firewall;

/// <summary>
/// Implements IFirewallService coordinating read-only COM queries and elevated mutations.
/// </summary>
public sealed class FirewallService : IFirewallService
{
    private readonly IFirewallPolicyAdapter _adapter;
    private readonly FirewallTransactionEngine _engine;
    private readonly IElevatedWorkerClient _workerClient;
    private readonly ILogger<FirewallService>? _logger;

    public FirewallService(
        IFirewallPolicyAdapter adapter,
        IElevatedWorkerClient workerClient,
        ILogger<FirewallService>? logger = null)
    {
        _adapter = adapter;
        _workerClient = workerClient;
        _logger = logger;
        _engine = new FirewallTransactionEngine(adapter);
    }

    /// <summary>
    /// Reads managed GameServer Blocker rules directly from Windows Firewall COM (works unelevated).
    /// </summary>
    public Task<IReadOnlyList<InstalledRuleInfo>> GetManagedRulesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var rules = _adapter.GetManagedRules();
            return Task.FromResult(rules);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Could not check firewall rules.");
            IReadOnlyList<InstalledRuleInfo> empty = Array.Empty<InstalledRuleInfo>();
            return Task.FromResult(empty);
        }
    }

    /// <summary>
    /// Detects currently active profile directly from firewall policy.
    /// </summary>
    public Task<BlockingProfile> GetActiveProfileAsync(CancellationToken cancellationToken = default) =>
        GetActiveProfileAsync(null, cancellationToken);

    public Task<BlockingProfile> GetActiveProfileAsync(string? programPath, CancellationToken cancellationToken = default)
    {
        try
        {
            var profile = _engine.DetectCurrentProfile(programPath);
            return Task.FromResult(profile);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Could not detect active server rules.");
            return Task.FromResult(BlockingProfile.AllowAll);
        }
    }

    /// <summary>
    /// Applies profile either directly (if already elevated) or via the elevated worker process.
    /// </summary>
    public async Task<FirewallApplyResult> ApplyProfileAsync(
        BlockingProfile profile,
        IReadOnlyList<CloudPrefix> targetPrefixes,
        string overwatchExecutablePath,
        CancellationToken cancellationToken = default)
    {
        if (_adapter.IsElevated)
        {
            _logger?.LogInformation("Applying server settings ({Profile})...", profile);
            return _engine.ApplyProfile(profile, targetPrefixes, overwatchExecutablePath);
        }

        _logger?.LogInformation("Requesting permission to apply server settings ({Profile})...", profile);
        var ruleSpecs = FirewallRuleChunker.CreateRuleSpecs(profile, "ipc", overwatchExecutablePath, targetPrefixes);
        return await _workerClient.ExecuteFirewallTransactionAsync(profile, ruleSpecs, string.Empty, cancellationToken);
    }

    /// <summary>
    /// Clears all rules either directly or via the elevated worker.
    /// </summary>
    public Task<FirewallApplyResult> AllowAllServersAsync(CancellationToken cancellationToken = default) =>
        AllowAllServersAsync(null, cancellationToken);

    /// <summary>
    /// Clears rules (for the specified program or all games) either directly or via the elevated worker.
    /// </summary>
    public async Task<FirewallApplyResult> AllowAllServersAsync(string? programPath, CancellationToken cancellationToken = default)
    {
        if (_adapter.IsElevated)
        {
            _logger?.LogInformation("Allowing all servers...");
            return _engine.ClearRulesForProgram(programPath);
        }

        _logger?.LogInformation("Requesting permission to allow all servers...");
        return await _workerClient.ExecuteCleanupAsync(programPath, cancellationToken);
    }

    /// <summary>
    /// Startup reconciliation cleans orphaned or interrupted rules.
    /// </summary>
    public async Task ReconcileStartupStateAsync(CancellationToken cancellationToken = default)
    {
        if (_adapter.IsElevated)
        {
            _engine.ReconcileStartupState();
            return;
        }

        try
        {
            var rules = _adapter.GetManagedRules();
            bool hasDisabledRules = rules.Any(r => !r.Enabled);
            bool hasMultipleGenerations = rules
                .Where(r => r.Enabled && r.Metadata != null)
                .GroupBy(r => r.ProgramPath ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .Any(g => g.Select(r => r.Metadata!.GenerationId).Distinct().Count() > 1);

            if (hasDisabledRules || hasMultipleGenerations)
            {
                _logger?.LogInformation("Detected outdated rules from previous session. Cleaning up...");
                await _workerClient.ExecuteReconcileAsync(cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Could not clean up previous session rules.");
        }
    }
}
