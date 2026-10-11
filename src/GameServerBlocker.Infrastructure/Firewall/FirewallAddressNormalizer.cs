using System.Net;
using System.Net.Sockets;
using System.Numerics;

namespace GameServerBlocker.Infrastructure.Firewall;

/// <summary>
/// Normalizes and parses IP addresses and CIDR networks between Windows Firewall COM format and standard .NET IPNetwork.
/// Handles Windows Firewall's read-back format (e.g. "192.0.2.0/255.255.255.0") seamlessly.
/// </summary>
public static class FirewallAddressNormalizer
{
    /// <summary>
    /// Parses a comma-separated Windows Firewall RemoteAddresses string into a normalized set of IPNetworks.
    /// </summary>
    public static HashSet<IPNetwork> ParseRemoteAddresses(string? remoteAddressesString)
    {
        var result = new HashSet<IPNetwork>();
        if (string.IsNullOrWhiteSpace(remoteAddressesString))
            return result;

        var tokens = remoteAddressesString.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var token in tokens)
        {
            if (TryParseAddressOrNetwork(token, out var network))
            {
                result.Add(network);
            }
        }

        return result;
    }

    /// <summary>
    /// Formats a list of IPNetworks into a comma-separated string accepted by Windows Firewall COM RemoteAddresses.
    /// </summary>
    public static string FormatRemoteAddresses(IEnumerable<IPNetwork> networks)
    {
        return string.Join(",", networks.Select(n => n.ToString()));
    }

    /// <summary>
    /// Attempts to parse a single address token which may be CIDR (192.0.2.0/24),
    /// Subnet Mask format (192.0.2.0/255.255.255.0), or single IP (192.0.2.1).
    /// </summary>
    public static bool TryParseAddressOrNetwork(string token, out IPNetwork network)
    {
        network = default;
        if (string.IsNullOrWhiteSpace(token))
            return false;

        token = token.Trim();

        // 1. Try standard IPNetwork CIDR parse first (e.g., 192.0.2.0/24 or 2600:1900::/32)
        if (IPNetwork.TryParse(token, out network))
        {
            return true;
        }

        // 2. Check for slash separating address and mask
        int slashIndex = token.IndexOf('/');
        if (slashIndex > 0)
        {
            var addressPart = token[..slashIndex].Trim();
            var maskPart = token[(slashIndex + 1)..].Trim();

            if (!IPAddress.TryParse(addressPart, out var baseAddress))
                return false;

            // Check if maskPart is an IP subnet mask (e.g. 255.255.255.0 or ffff:ffff::)
            if (IPAddress.TryParse(maskPart, out var maskAddress))
            {
                int prefixLength = ConvertMaskToPrefixLength(maskAddress);
                if (prefixLength >= 0)
                {
                    network = new IPNetwork(baseAddress, prefixLength);
                    return true;
                }
            }

            // Check if maskPart is numeric prefix length (e.g. 24)
            if (int.TryParse(maskPart, out int numericPrefix) && numericPrefix >= 0)
            {
                int maxBits = baseAddress.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32;
                if (numericPrefix <= maxBits)
                {
                    network = new IPNetwork(baseAddress, numericPrefix);
                    return true;
                }
            }
        }
        else
        {
            // 3. Single IP address without slash (e.g. 192.0.2.1 -> 192.0.2.1/32)
            if (IPAddress.TryParse(token, out var singleIp))
            {
                int fullBits = singleIp.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32;
                network = new IPNetwork(singleIp, fullBits);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Calculates the CIDR prefix length (number of consecutive leading 1 bits) from a subnet mask IPAddress.
    /// </summary>
    public static int ConvertMaskToPrefixLength(IPAddress mask)
    {
        var bytes = mask.GetAddressBytes();
        int prefixLength = 0;
        bool seenZero = false;

        foreach (byte b in bytes)
        {
            for (int i = 7; i >= 0; i--)
            {
                bool bit = ((b >> i) & 1) == 1;
                if (bit)
                {
                    if (seenZero)
                    {
                        // Non-contiguous subnet mask is invalid
                        return -1;
                    }
                    prefixLength++;
                }
                else
                {
                    seenZero = true;
                }
            }
        }

        return prefixLength;
    }

    /// <summary>
    /// Compares two sets of IP networks for semantic equality.
    /// </summary>
    public static bool AreSetsEqual(ISet<IPNetwork> setA, ISet<IPNetwork> setB)
    {
        if (setA.Count != setB.Count)
            return false;

        return setA.SetEquals(setB);
    }
}
