using System.Net;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Firewall;

/// <summary>
/// Executes the verified atomic transaction lifecycle for Windows Firewall rules:
/// Short-circuit check -> Create disabled -> Verify -> Enable -> Verify -> Remove obsolete -> Reconcile.
/// </summary>
public sealed class FirewallTransactionEngine
{
    private readonly IFirewallPolicyAdapter _adapter;
    private readonly ILogger<FirewallTransactionEngine>? _logger;

    public FirewallTransactionEngine(IFirewallPolicyAdapter adapter, ILogger<FirewallTransactionEngine>? logger = null)
    {
        _adapter = adapter;
        _logger = logger;
    }

    /// <summary>
    /// Safely applies the requested blocking profile to Windows Firewall.
    /// </summary>
    public FirewallApplyResult ApplyProfile(
        BlockingProfile profile,
        IReadOnlyList<CloudPrefix> targetPrefixes,
        string programPath)
    {
        if (profile == BlockingProfile.AllowAll)
        {
            return ClearRulesForProgram(programPath);
        }

        if (targetPrefixes.Count == 0)
        {
            return new FirewallApplyResult(
                Success: false,
                ActiveProfile: DetectCurrentProfile(programPath),
                RulesCreated: 0,
                RulesDeleted: 0,
                Message: "No server addresses were provided for the requested profile.");
        }

        if (!_adapter.IsElevated)
        {
            return new FirewallApplyResult(
                Success: false,
                ActiveProfile: DetectCurrentProfile(programPath),
                RulesCreated: 0,
                RulesDeleted: 0,
                Message: "Administrator permission is required to update Windows Firewall.",
                RequiresElevation: true);
        }

        try
        {
            var existingRules = _adapter.GetManagedRules();

            // 1. Short-circuit check: compare target IPNetworks with installed enabled rules
            if (IsAlreadyUpToDate(existingRules, profile, targetPrefixes, programPath))
            {
                _logger?.LogInformation("Server settings for {Profile} are already up to date.", profile);
                return new FirewallApplyResult(
                    Success: true,
                    ActiveProfile: profile,
                    RulesCreated: 0,
                    RulesDeleted: 0,
                    Message: "Server settings are already up to date.");
            }

            // 2. Generate unique generation ID
            var genId = Guid.NewGuid().ToString("N")[..8];

            // 3. Build replacement rule specifications (created disabled initially)
            var newSpecs = FirewallRuleChunker.CreateRuleSpecs(profile, genId, programPath, targetPrefixes);
            _logger?.LogDebug("Prepared {Count} server rules to apply.", newSpecs.Count);

            var createdRuleNames = new List<string>();

            // 4. Execute atomic firewall policy transaction
            try
            {
                // 4.1. Create replacement rules in disabled state
                foreach (var spec in newSpecs)
                {
                    _adapter.AddRule(spec);
                    createdRuleNames.Add(spec.Name);
                }

                // 4.2. Verify all replacement rules exist in policy
                var rulesAfterAdd = _adapter.GetManagedRules().ToDictionary(r => r.Name, StringComparer.OrdinalIgnoreCase);
                foreach (var spec in newSpecs)
                {
                    if (!rulesAfterAdd.TryGetValue(spec.Name, out var added) || added.Enabled)
                    {
                        throw new InvalidOperationException($"Rule {spec.Name} was not verified in policy prior to enablement.");
                    }
                }

                // 4.3. Enable replacement rules
                foreach (var spec in newSpecs)
                {
                    _adapter.SetRuleEnabledState(spec.Name, enabled: true);
                }

                // 4.4. Verify replacement rules are enabled
                var rulesAfterEnable = _adapter.GetManagedRules().ToDictionary(r => r.Name, StringComparer.OrdinalIgnoreCase);
                foreach (var spec in newSpecs)
                {
                    if (!rulesAfterEnable.TryGetValue(spec.Name, out var enabledRule) || !enabledRule.Enabled)
                    {
                        throw new InvalidOperationException($"Rule {spec.Name} failed to enable.");
                    }
                }

                // 4.5. Delete obsolete rules from prior generations for this program
                int deletedCount = 0;
                foreach (var oldRule in existingRules)
                {
                    bool isTargetProgram = string.IsNullOrWhiteSpace(programPath)
                        || string.Equals(oldRule.ProgramPath, programPath, StringComparison.OrdinalIgnoreCase);

                    if (isTargetProgram && oldRule.Metadata?.GenerationId != genId)
                    {
                        _adapter.RemoveRule(oldRule.Name);
                        deletedCount++;
                    }
                }

                _logger?.LogInformation("Server settings applied successfully ({Count} rules active).", newSpecs.Count);

                return new FirewallApplyResult(
                    Success: true,
                    ActiveProfile: profile,
                    RulesCreated: newSpecs.Count,
                    RulesDeleted: deletedCount,
                    Message: $"Successfully updated server settings for {profile}.");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to apply server settings. Restoring previous settings.");

                // Rollback: purge newly created rules
                foreach (var name in createdRuleNames)
                {
                    try { _adapter.RemoveRule(name); }
                    catch { /* ignore cleanup error */ }
                }

                return new FirewallApplyResult(
                    Success: false,
                    ActiveProfile: DetectCurrentProfile(programPath),
                    RulesCreated: 0,
                    RulesDeleted: 0,
                    Message: "Could not apply server settings. Previous settings have been preserved.",
                    ErrorDetails: ex.Message);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to apply server settings.");
            return new FirewallApplyResult(
                Success: false,
                ActiveProfile: DetectCurrentProfile(programPath),
                RulesCreated: 0,
                RulesDeleted: 0,
                Message: "Unexpected error updating server settings.",
                ErrorDetails: ex.Message);
        }
    }

    /// <summary>
    /// Removes rules belonging to GameServer Blocker, optionally filtered by program executable path.
    /// </summary>
    public FirewallApplyResult ClearRulesForProgram(string? programPath = null)
    {
        if (!_adapter.IsElevated)
        {
            return new FirewallApplyResult(
                Success: false,
                ActiveProfile: DetectCurrentProfile(programPath),
                RulesCreated: 0,
                RulesDeleted: 0,
                Message: "Administrator permission is required to update Windows Firewall.",
                RequiresElevation: true);
        }

        try
        {
            var rules = _adapter.GetManagedRules();
            int deleted = 0;
            foreach (var rule in rules)
            {
                bool matchesProgram = string.IsNullOrWhiteSpace(programPath)
                    || string.Equals(rule.ProgramPath, programPath, StringComparison.OrdinalIgnoreCase);

                if (matchesProgram)
                {
                    _adapter.RemoveRule(rule.Name);
                    deleted++;
                }
            }

            _logger?.LogInformation("Removed server blocking rules. All servers are now allowed.");
            return new FirewallApplyResult(
                Success: true,
                ActiveProfile: BlockingProfile.AllowAll,
                RulesCreated: 0,
                RulesDeleted: deleted,
                Message: "All server blocks removed. All servers are allowed.");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to remove server blocking rules.");
            return new FirewallApplyResult(
                Success: false,
                ActiveProfile: DetectCurrentProfile(programPath),
                RulesCreated: 0,
                RulesDeleted: 0,
                Message: "Failed to remove server rules.",
                ErrorDetails: ex.Message);
        }
    }

    /// <summary>
    /// Removes all rules belonging to GameServer Blocker across all games.
    /// </summary>
    public FirewallApplyResult ClearAllRules() => ClearRulesForProgram(null);

    /// <summary>
    /// Scans for and removes orphaned disabled rules or incomplete generations from prior interrupted transactions.
    /// </summary>
    public void ReconcileStartupState()
    {
        if (!_adapter.IsElevated) return;

        try
        {
            var rules = _adapter.GetManagedRules();
            if (rules.Count == 0) return;

            // 1. Delete all disabled rules (incomplete creation)
            foreach (var rule in rules.Where(r => !r.Enabled))
            {
                _logger?.LogDebug("Cleaned up incomplete rule from previous session: {Name}", rule.Name);
                _adapter.RemoveRule(rule.Name);
            }

            // 2. For each program path, if multiple generations are enabled, keep the newest generation
            var remaining = _adapter.GetManagedRules().Where(r => r.Enabled).ToList();
            var byProgram = remaining
                .GroupBy(r => r.ProgramPath ?? string.Empty, StringComparer.OrdinalIgnoreCase);

            foreach (var programGroup in byProgram)
            {
                var generations = programGroup
                    .Where(r => r.Metadata != null)
                    .GroupBy(r => r.Metadata!.GenerationId)
                    .ToList();

                if (generations.Count > 1)
                {
                    // Keep the last generation, remove older
                    var activeGen = generations.Last().Key;
                    foreach (var oldRule in programGroup.Where(r => r.Metadata?.GenerationId != activeGen))
                    {
                        _logger?.LogDebug("Cleaned up outdated rule: {Name}", oldRule.Name);
                        _adapter.RemoveRule(oldRule.Name);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to clean up startup firewall rules.");
        }
    }

    /// <summary>
    /// Determines which profile is currently active in policy, optionally scoped to a program path.
    /// </summary>
    public BlockingProfile DetectCurrentProfile(string? programPath = null)
    {
        var rules = _adapter.GetManagedRules().Where(r => r.Enabled);
        if (!string.IsNullOrWhiteSpace(programPath))
        {
            rules = rules.Where(r => string.Equals(r.ProgramPath, programPath, StringComparison.OrdinalIgnoreCase));
        }

        var activeRules = rules.ToList();
        if (activeRules.Count == 0) return BlockingProfile.AllowAll;

        var profileGroup = activeRules
            .Where(r => r.Metadata != null)
            .GroupBy(r => r.Metadata!.Profile)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();

        return profileGroup?.Key ?? BlockingProfile.AllowAll;
    }

    private static bool IsAlreadyUpToDate(
        IReadOnlyList<InstalledRuleInfo> installedRules,
        BlockingProfile requestedProfile,
        IReadOnlyList<CloudPrefix> targetPrefixes,
        string programPath)
    {
        var enabledRules = installedRules
            .Where(r => r.Enabled && string.Equals(r.ProgramPath, programPath, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (enabledRules.Count == 0)
            return false;

        // Check if all enabled rules belong to the requested profile
        if (enabledRules.Any(r => r.Metadata?.Profile != requestedProfile))
            return false;

        // Check RemoteAddresses network sets
        var installedNetworks = new HashSet<IPNetwork>();
        foreach (var rule in enabledRules)
        {
            foreach (var net in FirewallAddressNormalizer.ParseRemoteAddresses(rule.RemoteAddressesString))
            {
                installedNetworks.Add(net);
            }
        }

        var targetNetworks = targetPrefixes.Select(p => p.Network).ToHashSet();
        return FirewallAddressNormalizer.AreSetsEqual(installedNetworks, targetNetworks);
    }
}
