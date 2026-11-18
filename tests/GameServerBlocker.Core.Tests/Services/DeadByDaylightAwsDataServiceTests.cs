using System.Text;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class DeadByDaylightAwsDataServiceTests
{
    private const string SampleAwsJson = """
    {
      "syncToken": "1791895626",
      "createDate": "2026-10-13-11-27-06",
      "prefixes": [
        {
          "ip_prefix": "3.5.140.0/22",
          "region": "ap-northeast-2",
          "service": "EC2",
          "network_border_group": "ap-northeast-2"
        },
        {
          "ip_prefix": "23.254.120.0/21",
          "region": "sa-west-1",
          "service": "EC2",
          "network_border_group": "sa-west-1"
        },
        {
          "ip_prefix": "35.180.0.0/16",
          "region": "eu-west-3",
          "service": "EC2",
          "network_border_group": "eu-west-3"
        },
        {
          "ip_prefix": "3.80.0.0/12",
          "region": "us-east-1",
          "service": "EC2",
          "network_border_group": "us-east-1"
        },
        {
          "ip_prefix": "13.236.0.0/14",
          "region": "ap-southeast-2",
          "service": "EC2",
          "network_border_group": "ap-southeast-2"
        },
        {
          "ip_prefix": "52.95.110.0/24",
          "region": "eu-west-1",
          "service": "S3",
          "network_border_group": "eu-west-1"
        },
        {
          "ip_prefix": "13.248.118.0/24",
          "region": "GLOBAL",
          "service": "CLOUDFRONT",
          "network_border_group": "GLOBAL"
        }
      ]
    }
    """;

    [Fact]
    public async Task ParseAwsIpRangesStreamAsync_ParsesSyncTokenAndFiltersEc2Correctly()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(SampleAwsJson));
        var feed = await DeadByDaylightAwsDataService.ParseAwsIpRangesStreamAsync(stream);

        Assert.Equal("1791895626", feed.SyncToken);
        // Only 5 EC2 prefixes should be parsed, S3 and CLOUDFRONT must be ignored
        Assert.Equal(5, feed.Prefixes.Count);
        Assert.All(feed.Prefixes, p => Assert.Equal("AWS EC2", p.Service));
        Assert.All(feed.Prefixes, p => Assert.False(p.IsIpv6));
    }

    [Theory]
    [InlineData("eu-central-1", "eu")]
    [InlineData("eu-west-3", "eu")]
    [InlineData("eusc-de-east-1", "eu")]
    [InlineData("us-east-1", "na")]
    [InlineData("ca-central-1", "na")]
    [InlineData("mx-central-1", "na")]
    [InlineData("sa-east-1", "sa")]
    [InlineData("ap-southeast-2", "oce")]
    [InlineData("ap-southeast-4", "oce")]
    [InlineData("ap-northeast-1", "asia")]
    [InlineData("ap-south-1", "asia")]
    [InlineData("cn-north-1", "asia")]
    [InlineData("me-central-1", "other")]
    [InlineData("il-central-1", "other")]
    [InlineData("af-south-1", "other")]
    [InlineData("", "other")]
    [InlineData(null, "other")]
    public void ClassifyRegionScope_MapsRegionsToScopesCorrectly(string? region, string expectedScope)
    {
        var scope = DeadByDaylightAwsDataService.ClassifyRegionScope(region!);
        Assert.Equal(expectedScope, scope);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_Asia_ReturnsOnlyAsianPrefixes()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.Asia);

        Assert.Single(prefixes);
        Assert.Equal("asia", prefixes[0].Scope);
        Assert.Equal("3.5.140.0/22", prefixes[0].Prefix);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_Europe_ReturnsOnlyEuropeanPrefixes()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.Europe);

        Assert.Single(prefixes);
        Assert.Equal("eu", prefixes[0].Scope);
        Assert.Equal("35.180.0.0/16", prefixes[0].Prefix);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_NorthAmerica_ReturnsOnlyNorthAmericanPrefixes()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.NorthAmerica);

        Assert.Single(prefixes);
        Assert.Equal("na", prefixes[0].Scope);
        Assert.Equal("3.80.0.0/12", prefixes[0].Prefix);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_SouthAmerica_ReturnsOnlySouthAmericanPrefixes()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.SouthAmerica);

        Assert.Single(prefixes);
        Assert.Equal("sa", prefixes[0].Scope);
        Assert.Equal("23.254.120.0/21", prefixes[0].Prefix);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_Oceania_ReturnsOnlyOceanianPrefixes()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.Oceania);

        Assert.Single(prefixes);
        Assert.Equal("oce", prefixes[0].Scope);
        Assert.Equal("13.236.0.0/14", prefixes[0].Prefix);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_OutsideEurope_ExcludesEurope()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.OutsideEurope);

        Assert.Equal(4, prefixes.Count);
        Assert.DoesNotContain(prefixes, p => p.Scope == "eu");
        Assert.Contains(prefixes, p => p.Scope == "asia");
        Assert.Contains(prefixes, p => p.Scope == "na");
        Assert.Contains(prefixes, p => p.Scope == "sa");
        Assert.Contains(prefixes, p => p.Scope == "oce");
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_OutsideAsia_ExcludesAsia()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.OutsideAsia);

        Assert.Equal(4, prefixes.Count);
        Assert.DoesNotContain(prefixes, p => p.Scope == "asia");
        Assert.Contains(prefixes, p => p.Scope == "eu");
        Assert.Contains(prefixes, p => p.Scope == "na");
        Assert.Contains(prefixes, p => p.Scope == "sa");
        Assert.Contains(prefixes, p => p.Scope == "oce");
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_AllowAll_ReturnsEmpty()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.AllowAll);

        Assert.Empty(prefixes);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_DynamicCombination_ReturnsCombinedPrefixes()
    {
        var service = CreateServiceWithSampleJson();
        var profile = BlockingProfile.Asia | BlockingProfile.NorthAmerica;
        var prefixes = await service.GetPrefixesForProfileAsync(profile);

        Assert.Equal(2, prefixes.Count);
        Assert.Contains(prefixes, p => p.Scope == "asia");
        Assert.Contains(prefixes, p => p.Scope == "na");
        Assert.DoesNotContain(prefixes, p => p.Scope == "eu");
    }

    [Fact]
    public async Task GetFeedAsync_CancellationRequested_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var handler = new CancellableHttpMessageHandler();
        using var httpClient = new HttpClient(handler);
        using var service = new DeadByDaylightAwsDataService(httpClient);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetFeedAsync(cancellationToken: cts.Token));
    }

    [Fact]
    public async Task GetFeedAsync_TransientFailureThenRecovery_DoesNotPoisonCacheWithFallback()
    {
        var handler = new FlakyHttpMessageHandler(SampleAwsJson);
        using var httpClient = new HttpClient(handler);
        using var service = new DeadByDaylightAwsDataService(httpClient);

        var firstFeed = await service.GetFeedAsync();
        Assert.Equal("fallback-aws-ec2", firstFeed.SyncToken);
        Assert.Null(service.LatestFeed);

        handler.ShouldFail = false;
        var recoveredFeed = await service.GetFeedAsync();
        Assert.Equal("1791895626", recoveredFeed.SyncToken);
        Assert.NotNull(service.LatestFeed);
    }

    private sealed class CancellableHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Expected cancellation.");
        }
    }

    private sealed class FlakyHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _responseContent;
        public bool ShouldFail { get; set; } = true;

        public FlakyHttpMessageHandler(string responseContent)
        {
            _responseContent = responseContent;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (ShouldFail)
            {
                throw new HttpRequestException("Temporary outage.");
            }

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(_responseContent, Encoding.UTF8, "application/json")
            });
        }
    }

    private static DeadByDaylightAwsDataService CreateServiceWithSampleJson()
    {
        var handler = new TestHttpMessageHandler(SampleAwsJson);
        var httpClient = new HttpClient(handler);
        return new DeadByDaylightAwsDataService(httpClient);
    }

    private sealed class TestHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _responseContent;

        public TestHttpMessageHandler(string responseContent)
        {
            _responseContent = responseContent;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(_responseContent, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
    }
}
