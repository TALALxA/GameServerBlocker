using GameServerBlocker.Core.Models;
using Xunit;

namespace GameServerBlocker.Core.Tests.Models;

public class FirewallRuleMetadataTests
{
    [Fact]
    public void Format_ProducesExpectedMarkerString()
    {
        var metadata = new FirewallRuleMetadata(
            Profile: BlockingProfile.MiddleEast,
            GenerationId: "gen123",
            ChunkIndex: 1,
            TotalChunks: 2,
            Direction: RuleDirection.Outbound);

        var formatted = metadata.Format();

        Assert.Equal("[gsb:v1;profile=MiddleEast;gen=gen123;chunk=1/2;dir=Outbound]", formatted);
    }

    [Theory]
    [InlineData("[gsb:v1;profile=Asia;gen=g49x;chunk=2/5;dir=Inbound]", BlockingProfile.Asia, "g49x", 2, 5, RuleDirection.Inbound)]
    [InlineData("[gsb:v1;profile=NorthAmerica;gen=na1;chunk=1/2;dir=Outbound]", BlockingProfile.NorthAmerica, "na1", 1, 2, RuleDirection.Outbound)]
    [InlineData("[gsb:v1;profile=SouthAmerica;gen=sa1;chunk=1/1;dir=Inbound]", BlockingProfile.SouthAmerica, "sa1", 1, 1, RuleDirection.Inbound)]
    [InlineData("[gsb:v1;profile=Oceania;gen=oce1;chunk=1/1;dir=Outbound]", BlockingProfile.Oceania, "oce1", 1, 1, RuleDirection.Outbound)]
    [InlineData("[gsb:v1;profile=OutsideEurope;gen=test_gen;chunk=1/1;dir=Outbound]", BlockingProfile.OutsideEurope, "test_gen", 1, 1, RuleDirection.Outbound)]
    [InlineData("[gsb:v1;profile=AllowAll;gen=0;chunk=1/1;dir=Inbound]", BlockingProfile.AllowAll, "0", 1, 1, RuleDirection.Inbound)]
    public void TryParse_ValidMarker_ReturnsTrueAndCorrectFields(
        string description,
        BlockingProfile expectedProfile,
        string expectedGen,
        int expectedChunk,
        int expectedTotal,
        RuleDirection expectedDir)
    {
        var result = FirewallRuleMetadata.TryParse(description, out var metadata);

        Assert.True(result);
        Assert.NotNull(metadata);
        Assert.Equal(expectedProfile, metadata.Profile);
        Assert.Equal(expectedGen, metadata.GenerationId);
        Assert.Equal(expectedChunk, metadata.ChunkIndex);
        Assert.Equal(expectedTotal, metadata.TotalChunks);
        Assert.Equal(expectedDir, metadata.Direction);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Some random firewall description")]
    [InlineData("[gsb:v2;profile=Asia;gen=g1;chunk=1/1;dir=Inbound]")] // Wrong version
    [InlineData("[gsb:v1;profile=InvalidProfile;gen=g1;chunk=1/1;dir=Inbound]")] // Invalid profile
    [InlineData("[invalid:v1;profile=Asia;gen=g1;chunk=1/1;dir=Inbound]")] // Non-gsb prefix rejected
    public void TryParse_InvalidMarker_ReturnsFalse(string? description)
    {
        var result = FirewallRuleMetadata.TryParse(description, out var metadata);

        Assert.False(result);
        Assert.Null(metadata);
    }

    [Fact]
    public void RoundTrip_FormatAndParse_PreservesAllProperties()
    {
        var original = new FirewallRuleMetadata(
            Profile: BlockingProfile.OutsideEurope,
            GenerationId: "alpha-beta-99",
            ChunkIndex: 3,
            TotalChunks: 4,
            Direction: RuleDirection.Outbound);

        var formatted = original.Format();
        var parsedSuccess = FirewallRuleMetadata.TryParse(formatted, out var parsed);

        Assert.True(parsedSuccess);
        Assert.NotNull(parsed);
        Assert.Equal(original, parsed);
    }

    [Theory]
    [InlineData(BlockingProfile.NorthAmerica)]
    [InlineData(BlockingProfile.SouthAmerica)]
    [InlineData(BlockingProfile.Oceania)]
    [InlineData(BlockingProfile.NorthAmerica | BlockingProfile.SouthAmerica)]
    [InlineData(BlockingProfile.AllRegions)]
    public void RoundTrip_NewRegionsAndDynamicFlags_PreservesAllProperties(BlockingProfile profile)
    {
        var original = new FirewallRuleMetadata(
            Profile: profile,
            GenerationId: "dyn-gen-123",
            ChunkIndex: 1,
            TotalChunks: 2,
            Direction: RuleDirection.Outbound);

        var formatted = original.Format();
        var parsedSuccess = FirewallRuleMetadata.TryParse(formatted, out var parsed);

        Assert.True(parsedSuccess);
        Assert.NotNull(parsed);
        Assert.Equal(original, parsed);
    }
}
