namespace GameServerBlocker.Core.Models;

/// <summary>
/// Status returned by firewall mutation operations.
/// </summary>
public record FirewallApplyResult(
    bool Success,
    BlockingProfile ActiveProfile,
    int RulesCreated,
    int RulesDeleted,
    string Message,
    bool RequiresElevation = false,
    string? ErrorDetails = null);
