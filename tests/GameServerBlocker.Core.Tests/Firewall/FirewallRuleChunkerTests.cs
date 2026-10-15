using System.Net;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Firewall;
using Xunit;

namespace GameServerBlocker.Core.Tests.Firewall;

public class FirewallRuleChunkerTests
{
    private const string DummyExe = @"C:\Program Files (x86)\Overwatch\_retail_\Overwatch.exe";

    [Fact]
    public void CreateRuleSpecs_AllowAllOrEmpty_ReturnsEmptyList()
    {
        var specs = FirewallRuleChunker.CreateRuleSpecs(
            BlockingProfile.AllowAll,
            "gen1",
            DummyExe,
            Array.Empty<CloudPrefix>());

        Assert.Empty(specs);
    }

    [Fact]
    public void CreateRuleSpecs_Exact500Prefixes_CreatesOneChunkPair()
    {
        var prefixes = Enumerable.Range(1, 500)
            .Select(i => new CloudPrefix(IPNetwork.Parse($"34.{(i / 254) + 1}.{(i % 254) + 1}.0/24"), "me-central2", "Google", false))
            .ToList();

        var specs = FirewallRuleChunker.CreateRuleSpecs(BlockingProfile.MiddleEast, "gen500", DummyExe, prefixes);

        // 1 chunk * 2 directions (Inbound + Outbound) = 2 rules
        Assert.Equal(2, specs.Count);
        Assert.Contains(specs, s => s.Direction == RuleDirection.Inbound);
        Assert.Contains(specs, s => s.Direction == RuleDirection.Outbound);

        var first = specs[0];
        Assert.Equal(FirewallRuleChunker.GroupingName, first.Grouping);
        Assert.Equal(DummyExe, first.ProgramPath);
        Assert.False(first.Enabled); // Initially disabled
        Assert.Equal(500, first.RemoteAddresses.Count);
        Assert.Equal(1, first.Metadata.ChunkIndex);
        Assert.Equal(1, first.Metadata.TotalChunks);
    }

    [Fact]
    public void CreateRuleSpecs_501Prefixes_CreatesTwoChunkPairs()
    {
        var prefixes = Enumerable.Range(1, 501)
            .Select(i => new CloudPrefix(IPNetwork.Parse($"34.{(i / 254) + 1}.{(i % 254) + 1}.0/24"), "asia-east1", "Google", false))
            .ToList();

        var specs = FirewallRuleChunker.CreateRuleSpecs(BlockingProfile.Asia, "gen501", DummyExe, prefixes);

        // 2 chunks * 2 directions = 4 rules
        Assert.Equal(4, specs.Count);

        var chunk1 = specs.Where(s => s.Metadata.ChunkIndex == 1).ToList();
        var chunk2 = specs.Where(s => s.Metadata.ChunkIndex == 2).ToList();

        Assert.Equal(2, chunk1.Count);
        Assert.Equal(2, chunk2.Count);
        Assert.All(chunk1, s => Assert.Equal(500, s.RemoteAddresses.Count));
        Assert.All(chunk2, s => Assert.Single(s.RemoteAddresses));
        Assert.All(specs, s => Assert.Equal(2, s.Metadata.TotalChunks));
    }

    [Fact]
    public void CreateRuleSpecs_2000Prefixes_CreatesFourChunkPairs()
    {
        var prefixes = Enumerable.Range(1, 2000)
            .Select(i => new CloudPrefix(IPNetwork.Parse($"34.{(i / 254) + 1}.{(i % 254) + 1}.0/24"), "us-central1", "Google", false))
            .ToList();

        var specs = FirewallRuleChunker.CreateRuleSpecs(BlockingProfile.OutsideEurope, "gen2000", DummyExe, prefixes);

        // 4 chunks * 2 directions = 8 rules
        Assert.Equal(8, specs.Count);
        Assert.All(specs, s => Assert.Equal(4, s.Metadata.TotalChunks));
        Assert.All(specs, s => Assert.Equal(500, s.RemoteAddresses.Count));
    }

    [Fact]
    public void CreateRuleSpecs_MixedV4AndV6_PartitionsIntoSeparateRules()
    {
        var prefixes = new List<CloudPrefix>
        {
            new(IPNetwork.Parse("34.166.0.0/16"), "me-central2", "Google", IsIpv6: false),
            new(IPNetwork.Parse("34.166.32.0/20"), "me-central2", "Google", IsIpv6: false),
            new(IPNetwork.Parse("2600:1900::/32"), "me-central2", "Google", IsIpv6: true),
            new(IPNetwork.Parse("2600:1900:1::/48"), "me-central2", "Google", IsIpv6: true)
        };

        var specs = FirewallRuleChunker.CreateRuleSpecs(BlockingProfile.MiddleEast, "gen_mix", DummyExe, prefixes);

        // 1 v4 chunk (pair) + 1 v6 chunk (pair) = 4 rules
        Assert.Equal(4, specs.Count);
        Assert.All(specs, s => Assert.Equal(2, s.Metadata.TotalChunks));

        var v4Specs = specs.Where(s => s.Metadata.ChunkIndex == 1).ToList();
        var v6Specs = specs.Where(s => s.Metadata.ChunkIndex == 2).ToList();

        Assert.Equal(2, v4Specs.Count);
        Assert.Equal(2, v6Specs.Count);

        Assert.All(v4Specs, s => Assert.All(s.RemoteAddresses, a => Assert.DoesNotContain(":", a)));
        Assert.All(v6Specs, s => Assert.All(s.RemoteAddresses, a => Assert.Contains(":", a)));
    }

    [Fact]
    public void CreateRuleSpecs_RuleNames_ContainGameAndProfileDisplayName()
    {
        var prefixes = new List<CloudPrefix>
        {
            new(IPNetwork.Parse("34.166.0.0/16"), "me-central2", "Google", false)
        };

        // 1. Overwatch (Middle East -> ME)
        var owSpecs = FirewallRuleChunker.CreateRuleSpecs(
            BlockingProfile.MiddleEast,
            "genOw",
            @"C:\Program Files (x86)\Overwatch\_retail_\Overwatch.exe",
            prefixes);

        Assert.Equal(2, owSpecs.Count);
        Assert.Equal("GameServerBlocker - Overwatch - Block ME - Outbound - genOw - 01", owSpecs[0].Name);
        Assert.Equal("GameServerBlocker - Overwatch - Block ME - Inbound - genOw - 01", owSpecs[1].Name);

        // 2. Deadlock (Asia)
        var dlSpecs = FirewallRuleChunker.CreateRuleSpecs(
            BlockingProfile.Asia,
            "genDl",
            @"C:\Program Files (x86)\Steam\steamapps\common\Deadlock\game\bin\win64\deadlock.exe",
            prefixes);

        Assert.Equal(2, dlSpecs.Count);
        Assert.Equal("GameServerBlocker - Deadlock - Block Asia - Outbound - genDl - 01", dlSpecs[0].Name);
        Assert.Equal("GameServerBlocker - Deadlock - Block Asia - Inbound - genDl - 01", dlSpecs[1].Name);

        // 3. Deadlock (Middle East + Asia -> Block ME, Asia)
        var dlMultiSpecs = FirewallRuleChunker.CreateRuleSpecs(
            BlockingProfile.MiddleEast | BlockingProfile.Asia,
            "genMulti",
            @"C:\Program Files (x86)\Steam\steamapps\common\Deadlock\game\bin\win64\deadlock.exe",
            prefixes);

        Assert.Equal(2, dlMultiSpecs.Count);
        Assert.Equal("GameServerBlocker - Deadlock - Block ME, Asia - Outbound - genMulti - 01", dlMultiSpecs[0].Name);
        Assert.Equal("GameServerBlocker - Deadlock - Block ME, Asia - Inbound - genMulti - 01", dlMultiSpecs[1].Name);
    }

    [Fact]
    public void CreateRuleSpecs_NewRegionsAndDynamicFlags_CreatesCorrectRuleNamesAndMetadata()
    {
        var prefixes = new List<CloudPrefix>
        {
            new(IPNetwork.Parse("34.95.128.0/17"), "southamerica-east1", "Google", false)
        };

        // South America (SA)
        var saSpecs = FirewallRuleChunker.CreateRuleSpecs(
            BlockingProfile.SouthAmerica,
            "genSa",
            DummyExe,
            prefixes);

        Assert.Equal(2, saSpecs.Count);
        Assert.Equal("GameServerBlocker - Overwatch - Block SA - Outbound - genSa - 01", saSpecs[0].Name);
        Assert.Equal(BlockingProfile.SouthAmerica, saSpecs[0].Metadata.Profile);

        // Oceania (OCE)
        var oceSpecs = FirewallRuleChunker.CreateRuleSpecs(
            BlockingProfile.Oceania,
            "genOce",
            DummyExe,
            prefixes);

        Assert.Equal(2, oceSpecs.Count);
        Assert.Equal("GameServerBlocker - Overwatch - Block OCE - Outbound - genOce - 01", oceSpecs[0].Name);
        Assert.Equal(BlockingProfile.Oceania, oceSpecs[0].Metadata.Profile);

        // Combined dynamic flags (NorthAmerica | SouthAmerica -> Block NA, SA)
        var combinedProfile = BlockingProfile.NorthAmerica | BlockingProfile.SouthAmerica;
        var combinedSpecs = FirewallRuleChunker.CreateRuleSpecs(
            combinedProfile,
            "genComb",
            DummyExe,
            prefixes);

        Assert.Equal(2, combinedSpecs.Count);
        Assert.Equal("GameServerBlocker - Overwatch - Block NA, SA - Outbound - genComb - 01", combinedSpecs[0].Name);
        Assert.Equal(combinedProfile, combinedSpecs[0].Metadata.Profile);
    }
}
