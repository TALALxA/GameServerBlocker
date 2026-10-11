namespace GameServerBlocker.Core.Models;

/// <summary>
/// Specification describing a Windows Firewall rule to be created or inspected.
/// </summary>
public record FirewallRuleSpec(
    string Name,
    string Grouping,
    RuleDirection Direction,
    string ProgramPath,
    IReadOnlyList<string> RemoteAddresses,
    bool Enabled,
    string Description,
    FirewallRuleMetadata Metadata);
