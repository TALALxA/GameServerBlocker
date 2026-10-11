namespace GameServerBlocker.Core.Models;

/// <summary>
/// Information about an existing Windows Firewall rule read back via COM enumeration.
/// </summary>
public record InstalledRuleInfo(
    string Name,
    string? Grouping,
    RuleDirection Direction,
    string? ProgramPath,
    string RemoteAddressesString,
    bool Enabled,
    string? Description,
    FirewallRuleMetadata? Metadata);
