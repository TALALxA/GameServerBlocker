using System.Net;
using GameServerBlocker.Infrastructure.Firewall;
using Xunit;

namespace GameServerBlocker.Core.Tests.Firewall;

public class FirewallAddressNormalizerTests
{
    [Theory]
    [InlineData("192.0.2.0/24", "192.0.2.0", 24)]
    [InlineData("10.0.0.0/8", "10.0.0.0", 8)]
    [InlineData("2600:1900::/32", "2600:1900::", 32)]
    public void TryParseAddressOrNetwork_StandardCidr_ParsesCorrectly(string token, string expectedBase, int expectedPrefix)
    {
        var success = FirewallAddressNormalizer.TryParseAddressOrNetwork(token, out var network);

        Assert.True(success);
        Assert.Equal(IPAddress.Parse(expectedBase), network.BaseAddress);
        Assert.Equal(expectedPrefix, network.PrefixLength);
    }

    [Theory]
    [InlineData("192.0.2.0/255.255.255.0", "192.0.2.0", 24)]
    [InlineData("34.166.0.0/255.255.0.0", "34.166.0.0", 16)]
    [InlineData("10.0.0.0/255.0.0.0", "10.0.0.0", 8)]
    [InlineData("198.51.100.1/255.255.255.255", "198.51.100.1", 32)]
    public void TryParseAddressOrNetwork_WindowsFirewallSubnetMaskFormat_ParsesCorrectly(string token, string expectedBase, int expectedPrefix)
    {
        var success = FirewallAddressNormalizer.TryParseAddressOrNetwork(token, out var network);

        Assert.True(success);
        Assert.Equal(IPAddress.Parse(expectedBase), network.BaseAddress);
        Assert.Equal(expectedPrefix, network.PrefixLength);
    }

    [Fact]
    public void TryParseAddressOrNetwork_SingleIpWithoutSlash_AssumesFullBits()
    {
        var successV4 = FirewallAddressNormalizer.TryParseAddressOrNetwork("198.51.100.1", out var netV4);
        Assert.True(successV4);
        Assert.Equal(32, netV4.PrefixLength);

        var successV6 = FirewallAddressNormalizer.TryParseAddressOrNetwork("2001:db8::1", out var netV6);
        Assert.True(successV6);
        Assert.Equal(128, netV6.PrefixLength);
    }

    [Fact]
    public void ParseRemoteAddresses_CommaSeparatedWindowsString_NormalizesAll()
    {
        var windowsRemoteAddresses = "192.0.2.0/255.255.255.0, 198.51.100.1/255.255.255.255, 2600:1900::/32";

        var networks = FirewallAddressNormalizer.ParseRemoteAddresses(windowsRemoteAddresses);

        Assert.Equal(3, networks.Count);
        Assert.Contains(IPNetwork.Parse("192.0.2.0/24"), networks);
        Assert.Contains(IPNetwork.Parse("198.51.100.1/32"), networks);
        Assert.Contains(IPNetwork.Parse("2600:1900::/32"), networks);
    }

    [Fact]
    public void AreSetsEqual_MatchesCidrAgainstWindowsReadBackFormat()
    {
        var rawCidrSet = new HashSet<IPNetwork>
        {
            IPNetwork.Parse("192.0.2.0/24"),
            IPNetwork.Parse("198.51.100.1/32")
        };

        var readBackString = "198.51.100.1/255.255.255.255,192.0.2.0/255.255.255.0";
        var parsedFromWindows = FirewallAddressNormalizer.ParseRemoteAddresses(readBackString);

        Assert.True(FirewallAddressNormalizer.AreSetsEqual(rawCidrSet, parsedFromWindows));
    }

    [Theory]
    [InlineData("255.0.0.0", 8)]
    [InlineData("255.255.0.0", 16)]
    [InlineData("255.255.240.0", 20)]
    [InlineData("255.255.255.0", 24)]
    [InlineData("255.255.255.255", 32)]
    [InlineData("255.255.0.255", -1)] // Non-contiguous mask is invalid
    public void ConvertMaskToPrefixLength_ValidatesContiguousBits(string maskString, int expectedPrefix)
    {
        var mask = IPAddress.Parse(maskString);
        var prefix = FirewallAddressNormalizer.ConvertMaskToPrefixLength(mask);

        Assert.Equal(expectedPrefix, prefix);
    }
}
