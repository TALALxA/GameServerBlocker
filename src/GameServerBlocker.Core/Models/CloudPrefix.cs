using System.Net;

namespace GameServerBlocker.Core.Models;

/// <summary>
/// Represents a validated IP prefix entry published by Google Cloud.
/// </summary>
public record CloudPrefix(
    IPNetwork Network,
    string Scope,
    string Service,
    bool IsIpv6)
{
    /// <summary>
    /// String CIDR representation of the prefix (e.g., 34.166.0.0/16 or 2600:1900::/32).
    /// </summary>
    public string Prefix => Network.ToString();
}
