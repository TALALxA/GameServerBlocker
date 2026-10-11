using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Firewall;

/// <summary>
/// Abstraction over Windows Firewall COM policy operations, enabling both real Windows COM execution
/// and deterministic unit testing of the transactional state machine.
/// </summary>
public interface IFirewallPolicyAdapter
{
    /// <summary>
    /// Checks whether the current process possesses administrator privileges required to modify firewall policy.
    /// </summary>
    bool IsElevated { get; }

    /// <summary>
    /// Enumerates all rules in Windows Firewall owned by GameServer Blocker.
    /// </summary>
    IReadOnlyList<InstalledRuleInfo> GetManagedRules();

    /// <summary>
    /// Adds a rule into Windows Firewall policy using the provided specification.
    /// </summary>
    void AddRule(FirewallRuleSpec spec);

    /// <summary>
    /// Updates the Enabled state of specified rules in Windows Firewall policy.
    /// </summary>
    void SetRuleEnabledState(string ruleName, bool enabled);

    /// <summary>
    /// Removes a rule by exact name from Windows Firewall policy.
    /// </summary>
    void RemoveRule(string ruleName);
}
