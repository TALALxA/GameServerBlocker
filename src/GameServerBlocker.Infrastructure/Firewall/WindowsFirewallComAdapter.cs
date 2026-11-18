using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Firewall;

/// <summary>
/// Native Windows Firewall COM adapter communicating with INetFwPolicy2 and HNetCfg.FWRule.
/// </summary>
public sealed class WindowsFirewallComAdapter : IFirewallPolicyAdapter
{
    public const string ManagedGrouping = "GameServerBlocker";
    private readonly ILogger<WindowsFirewallComAdapter>? _logger;

    public WindowsFirewallComAdapter(ILogger<WindowsFirewallComAdapter>? logger = null)
    {
        _logger = logger;
    }

    public bool IsElevated
    {
        get
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }
    }

    private static readonly Type PolicyType = Type.GetTypeFromCLSID(new Guid("E2B3C97F-6AE1-41AC-817A-F6F92166D7DD"), throwOnError: true)!;
    private static readonly Type RuleType = Type.GetTypeFromProgID("HNetCfg.FWRule")
        ?? Type.GetTypeFromCLSID(new Guid("2C3E7713-0707-4DC5-B684-1B6E6F396F7A"), throwOnError: true)!;

    private static INetFwPolicy2 GetPolicy() => (INetFwPolicy2)Activator.CreateInstance(PolicyType)!;

    private static INetFwRule CreateRuleInstance() => (INetFwRule)Activator.CreateInstance(RuleType)!;

    public IReadOnlyList<InstalledRuleInfo> GetManagedRules()
    {
        var list = new List<InstalledRuleInfo>();
        var policy = GetPolicy();

        foreach (var item in policy.Rules)
        {
            try
            {
                if (item is INetFwRule rule)
                {
                    bool isManagedRule = string.Equals(rule.Grouping, ManagedGrouping, StringComparison.OrdinalIgnoreCase)
                                  || (rule.Name?.StartsWith("GameServerBlocker", StringComparison.OrdinalIgnoreCase) ?? false)
                                  || (rule.Description?.Contains(FirewallRuleMetadata.MarkerPrefix, StringComparison.OrdinalIgnoreCase) ?? false);

                    if (isManagedRule)
                    {
                        FirewallRuleMetadata.TryParse(rule.Description, out var metadata);

                        var direction = rule.Direction == NET_FW_RULE_DIRECTION.NET_FW_RULE_DIR_IN
                            ? RuleDirection.Inbound
                            : RuleDirection.Outbound;

                        list.Add(new InstalledRuleInfo(
                            Name: rule.Name ?? string.Empty,
                            Grouping: rule.Grouping,
                            Direction: direction,
                            ProgramPath: rule.ApplicationName,
                            RemoteAddressesString: rule.RemoteAddresses ?? string.Empty,
                            Enabled: rule.Enabled,
                            Description: rule.Description,
                            Metadata: metadata));
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogTrace(ex, "Failed to inspect firewall rule.");
            }
        }

        return list;
    }

    public void AddRule(FirewallRuleSpec spec)
    {
        var policy = GetPolicy();
        var comRule = CreateRuleInstance();

        comRule.Name = spec.Name;
        comRule.Grouping = spec.Grouping;
        comRule.Description = spec.Description;
        comRule.ApplicationName = spec.ProgramPath;
        comRule.Action = NET_FW_ACTION.NET_FW_ACTION_BLOCK;
        comRule.Direction = spec.Direction == RuleDirection.Inbound
            ? NET_FW_RULE_DIRECTION.NET_FW_RULE_DIR_IN
            : NET_FW_RULE_DIRECTION.NET_FW_RULE_DIR_OUT;
        comRule.Profiles = (int)NET_FW_PROFILE_TYPE2.NET_FW_PROFILE2_ALL;
        comRule.RemoteAddresses = string.Join(",", spec.RemoteAddresses);
        comRule.Enabled = spec.Enabled;

        policy.Rules.Add(comRule);
        _logger?.LogDebug("Added firewall rule {Name} (Enabled={Enabled})", spec.Name, spec.Enabled);
    }

    public void SetRuleEnabledState(string ruleName, bool enabled)
    {
        var policy = GetPolicy();
        try
        {
            var rule = policy.Rules.Item(ruleName);
            if (rule != null)
            {
                rule.Enabled = enabled;
                _logger?.LogDebug("Updated rule {Name} Enabled={Enabled}", ruleName, enabled);
            }
        }
        catch (COMException ex) when ((uint)ex.HResult == 0x80070002 || (uint)ex.HResult == 0x80020009)
        {
            _logger?.LogWarning("Rule {Name} was not found when setting enabled state.", ruleName);
        }
    }

    public void RemoveRule(string ruleName)
    {
        var policy = GetPolicy();
        try
        {
            policy.Rules.Remove(ruleName);
            _logger?.LogDebug("Removed firewall rule {Name}", ruleName);
        }
        catch (COMException ex) when ((uint)ex.HResult == 0x80070002 || (uint)ex.HResult == 0x80020009)
        {
            // Already gone
        }
    }
}
