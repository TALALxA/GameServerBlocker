using System.Net;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Core.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class ScopeClassifierTests
{
    [Theory]
    [InlineData("europe-west1", true)]
    [InlineData("europe-north1", true)]
    [InlineData("me-central2", true)]
    [InlineData("me-west1", true)]
    [InlineData("asia-east1", true)]
    [InlineData("asia-southeast1", true)]
    [InlineData("us-central1", true)]
    [InlineData("southamerica-east1", true)]
    [InlineData("australia-southeast1", true)]
    [InlineData("africa-south1", true)]
    [InlineData("global", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("europe", false)]
    [InlineData("europe-west", false)]
    [InlineData("unclassified", false)]
    [InlineData("me", false)]
    public void IsRegional_ValidatesCorrectly(string? scope, bool expectedRegional)
    {
        Assert.Equal(expectedRegional, ScopeClassifier.IsRegional(scope));
    }

    [Theory]
    [InlineData("me-central1", true)]
    [InlineData("me-central2", true)]
    [InlineData("me-west1", true)]
    [InlineData("europe-west1", false)]
    [InlineData("asia-east1", false)]
    [InlineData("global", false)]
    [InlineData("", false)]
    public void MatchesProfile_MiddleEast_OnlyMatchesMePrefixes(string scope, bool expected)
    {
        Assert.Equal(expected, ScopeClassifier.MatchesProfile(BlockingProfile.MiddleEast, scope));
    }

    [Theory]
    [InlineData("asia-east1", true)]
    [InlineData("asia-northeast1", true)]
    [InlineData("asia-south1", true)]
    [InlineData("asia-southeast1", true)]
    [InlineData("australia-southeast1", false)] // Critical: Australia explicitly excluded
    [InlineData("australia-southeast2", false)]
    [InlineData("europe-west1", false)]
    [InlineData("me-central2", false)]
    [InlineData("global", false)]
    public void MatchesProfile_Asia_MatchesAsiaAndExcludesAustralia(string scope, bool expected)
    {
        Assert.Equal(expected, ScopeClassifier.MatchesProfile(BlockingProfile.Asia, scope));
    }

    [Theory]
    [InlineData("europe-west1", true)]
    [InlineData("europe-west3", true)]
    [InlineData("europe-north1", true)]
    [InlineData("me-central2", false)]
    [InlineData("asia-east1", false)]
    [InlineData("us-central1", false)]
    [InlineData("southamerica-east1", false)]
    [InlineData("australia-southeast1", false)]
    [InlineData("africa-south1", false)]
    [InlineData("global", false)]
    [InlineData("", false)]
    public void MatchesProfile_Europe_BlocksRegionalEuropeAndExcludesOthers(string scope, bool expected)
    {
        Assert.Equal(expected, ScopeClassifier.MatchesProfile(BlockingProfile.Europe, scope));
    }

    [Theory]
    [InlineData("us-central1", true)]
    [InlineData("us-east1", true)]
    [InlineData("us-west2", true)]
    [InlineData("northamerica-northeast1", true)]
    [InlineData("europe-west1", false)]
    [InlineData("me-central2", false)]
    [InlineData("asia-east1", false)]
    [InlineData("global", false)]
    [InlineData("", false)]
    public void MatchesProfile_NorthAmerica_MatchesUsAndNorthAmericaPrefixes(string scope, bool expected)
    {
        Assert.Equal(expected, ScopeClassifier.MatchesProfile(BlockingProfile.NorthAmerica, scope));
    }

    [Theory]
    [InlineData("southamerica-east1", true)]
    [InlineData("southamerica-west1", true)]
    [InlineData("us-central1", false)]
    [InlineData("europe-west1", false)]
    [InlineData("global", false)]
    [InlineData("", false)]
    public void MatchesProfile_SouthAmerica_MatchesSouthAmericaPrefixes(string scope, bool expected)
    {
        Assert.Equal(expected, ScopeClassifier.MatchesProfile(BlockingProfile.SouthAmerica, scope));
    }

    [Theory]
    [InlineData("australia-southeast1", true)]
    [InlineData("australia-southeast2", true)]
    [InlineData("asia-east1", false)]
    [InlineData("europe-west1", false)]
    [InlineData("global", false)]
    [InlineData("", false)]
    public void MatchesProfile_Oceania_MatchesAustraliaPrefixes(string scope, bool expected)
    {
        Assert.Equal(expected, ScopeClassifier.MatchesProfile(BlockingProfile.Oceania, scope));
    }

    [Theory]
    [InlineData("europe-west1", false)] // EU scopes NOT blocked
    [InlineData("europe-west3", false)]
    [InlineData("europe-north1", false)]
    [InlineData("me-central2", true)]   // Non-EU scopes blocked
    [InlineData("asia-east1", true)]
    [InlineData("us-central1", true)]
    [InlineData("southamerica-east1", true)]
    [InlineData("australia-southeast1", true)]
    [InlineData("africa-south1", true)]
    [InlineData("global", false)]       // Global/unclassified NEVER blocked
    [InlineData("", false)]
    public void MatchesProfile_OutsideEurope_BlocksRegionalOutsideEUdExcludesGlobal(string scope, bool expected)
    {
        Assert.Equal(expected, ScopeClassifier.MatchesProfile(BlockingProfile.OutsideEurope, scope));
    }

    [Theory]
    [InlineData("me-central1", false)]  // ME scopes NOT blocked
    [InlineData("me-central2", false)]
    [InlineData("me-west1", false)]
    [InlineData("europe-west1", true)]  // Non-ME scopes blocked
    [InlineData("asia-east1", true)]
    [InlineData("us-central1", true)]
    [InlineData("global", false)]
    [InlineData("", false)]
    public void MatchesProfile_OutsideMiddleEast_BlocksRegionalOutsideMiddleEast(string scope, bool expected)
    {
        Assert.Equal(expected, ScopeClassifier.MatchesProfile(BlockingProfile.OutsideMiddleEast, scope));
    }

    [Theory]
    [InlineData("asia-east1", false)]      // Asia scopes NOT blocked
    [InlineData("asia-northeast1", false)]
    [InlineData("asia-south1", false)]
    [InlineData("australia-southeast1", true)] // Australia is excluded from Asia, so it IS blocked outside Asia
    [InlineData("europe-west1", true)]
    [InlineData("me-central2", true)]
    [InlineData("us-central1", true)]
    [InlineData("global", false)]
    [InlineData("", false)]
    public void MatchesProfile_OutsideAsia_BlocksRegionalOutsideAsia(string scope, bool expected)
    {
        Assert.Equal(expected, ScopeClassifier.MatchesProfile(BlockingProfile.OutsideAsia, scope));
    }

    [Theory]
    [InlineData("europe-west1")]
    [InlineData("me-central2")]
    [InlineData("asia-east1")]
    [InlineData("us-central1")]
    public void MatchesProfile_AllowAll_MatchesNothing(string scope)
    {
        Assert.False(ScopeClassifier.MatchesProfile(BlockingProfile.AllowAll, scope));
    }

    [Fact]
    public void FilterPrefixes_DeduplicatesIdenticalNetworks()
    {
        var net = IPNetwork.Parse("34.166.0.0/16");
        var prefixes = new List<CloudPrefix>
        {
            new(net, "me-central2", "Google Cloud", IsIpv6: false),
            new(net, "me-central2", "Compute Engine", IsIpv6: false) // Duplicate network
        };

        var filtered = ScopeClassifier.FilterPrefixes(prefixes, BlockingProfile.MiddleEast);

        Assert.Single(filtered);
    }

    [Fact]
    public void SeparateByFamily_CorrectlyPartitionsV4AndV6()
    {
        var prefixes = new List<CloudPrefix>
        {
            new(IPNetwork.Parse("34.166.0.0/16"), "me-central2", "Google Cloud", IsIpv6: false),
            new(IPNetwork.Parse("35.187.0.0/16"), "asia-east1", "Google Cloud", IsIpv6: false),
            new(IPNetwork.Parse("2600:1900::/32"), "us-east1", "Google Cloud", IsIpv6: true),
            new(IPNetwork.Parse("2a00:1450::/32"), "europe-west1", "Google Cloud", IsIpv6: true)
        };

        ScopeClassifier.SeparateByFamily(prefixes, out var v4, out var v6);

        Assert.Equal(2, v4.Count);
        Assert.All(v4, p => Assert.False(p.IsIpv6));

        Assert.Equal(2, v6.Count);
        Assert.All(v6, p => Assert.True(p.IsIpv6));
    }

    [Theory]
    [InlineData("us-central1", true)]
    [InlineData("southamerica-east1", true)]
    [InlineData("europe-west1", false)]
    [InlineData("global", false)]
    public void MatchesProfile_DynamicCombination_MatchesAllSelectedRegions(string scope, bool expected)
    {
        var combined = BlockingProfile.NorthAmerica | BlockingProfile.SouthAmerica;
        Assert.Equal(expected, ScopeClassifier.MatchesProfile(combined, scope));
    }
}
