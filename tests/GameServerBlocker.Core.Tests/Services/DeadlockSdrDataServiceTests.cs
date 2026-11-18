using System.Text;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class DeadlockSdrDataServiceTests
{
    private const string SampleSdrJson = """
    {
      "revision": 1790374330,
      "pops": {
        "ams": {
          "desc": "Amsterdam (Netherlands)",
          "geo": [4.9, 52.37],
          "relays": [
            { "ipv4": "155.133.248.36", "port_range": [27015, 27060] },
            { "ipv4": "155.133.248.37", "port_range": [27015, 27060] }
          ]
        },
        "dxb": {
          "desc": "Dubai (United Arab Emirates)",
          "geo": [55.3, 25.25],
          "relays": [
            { "ipv4": "185.25.183.163", "port_range": [27015, 27060] },
            { "ipv4": "185.25.183.179", "port_range": [27015, 27060] }
          ]
        },
        "fra": {
          "desc": "Frankfurt (Germany)",
          "relays": [
            { "ipv4": "155.133.226.68", "port_range": [27015, 27060] }
          ]
        },
        "tyo": {
          "desc": "Tokyo (Japan)",
          "relays": [
            { "ipv4": "155.133.239.36", "port_range": [27015, 27060] }
          ]
        },
        "ord": {
          "desc": "Chicago (Illinois)",
          "relays": [
            { "ipv4": "162.254.193.71", "port_range": [27015, 27140] }
          ]
        },
        "gru": {
          "desc": "Sao Paulo (Brazil)",
          "relays": [
            { "ipv4": "177.54.148.10", "port_range": [27015, 27060] }
          ]
        },
        "syd": {
          "desc": "Sydney (Australia)",
          "relays": [
            { "ipv4": "103.10.125.10", "port_range": [27015, 27060] }
          ]
        }
      }
    }
    """;

    [Fact]
    public async Task ParseSdrConfigStreamAsync_ParsesRevisionAndPrefixesCorrectly()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(SampleSdrJson));
        var feed = await DeadlockSdrDataService.ParseSdrConfigStreamAsync(stream);

        Assert.Equal("1790374330", feed.SyncToken);
        Assert.Equal(9, feed.Prefixes.Count); // 2 ams + 2 dxb + 1 fra + 1 tyo + 1 ord + 1 gru + 1 syd
        Assert.All(feed.Prefixes, p => Assert.Equal("Steam Datagram Relay", p.Service));
        Assert.All(feed.Prefixes, p => Assert.False(p.IsIpv6));
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_MiddleEast_ReturnsOnlyDubaiRelays()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.MiddleEast);

        Assert.Equal(2, prefixes.Count);
        Assert.All(prefixes, p => Assert.Equal("dxb", p.Scope));
        Assert.Contains(prefixes, p => p.Prefix == "185.25.183.163/32");
        Assert.Contains(prefixes, p => p.Prefix == "185.25.183.179/32");
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_Asia_ReturnsOnlyAsianRelays()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.Asia);

        Assert.Single(prefixes);
        Assert.Equal("tyo", prefixes[0].Scope);
        Assert.Equal("155.133.239.36/32", prefixes[0].Prefix);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_Europe_ReturnsOnlyEuropeanRelays()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.Europe);

        var scopes = prefixes.Select(p => p.Scope).Distinct().ToList();
        Assert.Contains("ams", scopes);
        Assert.Contains("fra", scopes);
        Assert.DoesNotContain("dxb", scopes);
        Assert.DoesNotContain("tyo", scopes);
        Assert.DoesNotContain("ord", scopes);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_NorthAmerica_ReturnsOnlyNorthAmericanRelays()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.NorthAmerica);

        Assert.Single(prefixes);
        Assert.Equal("ord", prefixes[0].Scope);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_SouthAmerica_ReturnsOnlySouthAmericanRelays()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.SouthAmerica);

        Assert.Single(prefixes);
        Assert.Equal("gru", prefixes[0].Scope);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_Oceania_ReturnsOnlyOceanianRelays()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.Oceania);

        Assert.Single(prefixes);
        Assert.Equal("syd", prefixes[0].Scope);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_OutsideEurope_FiltersOutEuropeanRelays()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.OutsideEurope);

        // Should contain dxb, tyo, ord (not ams or fra)
        var scopes = prefixes.Select(p => p.Scope).Distinct().ToList();
        Assert.DoesNotContain("ams", scopes);
        Assert.DoesNotContain("fra", scopes);
        Assert.Contains("dxb", scopes);
        Assert.Contains("tyo", scopes);
        Assert.Contains("ord", scopes);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_OutsideMiddleEast_FiltersOutMiddleEastRelays()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.OutsideMiddleEast);

        var scopes = prefixes.Select(p => p.Scope).Distinct().ToList();
        Assert.DoesNotContain("dxb", scopes);
        Assert.Contains("ams", scopes);
        Assert.Contains("fra", scopes);
        Assert.Contains("tyo", scopes);
        Assert.Contains("ord", scopes);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_OutsideAsia_FiltersOutAsianRelays()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.OutsideAsia);

        var scopes = prefixes.Select(p => p.Scope).Distinct().ToList();
        Assert.DoesNotContain("tyo", scopes);
        Assert.Contains("dxb", scopes);
        Assert.Contains("ams", scopes);
        Assert.Contains("fra", scopes);
        Assert.Contains("ord", scopes);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_AllowAll_ReturnsEmpty()
    {
        var service = CreateServiceWithSampleJson();
        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.AllowAll);

        Assert.Empty(prefixes);
    }

    [Fact]
    public async Task GetFeedAsync_EndpointFails_UsesFallbackRelays()
    {
        var failingHandler = new FailingHttpMessageHandler();
        var httpClient = new HttpClient(failingHandler);
        var service = new DeadlockSdrDataService(httpClient);

        var feed = await service.GetFeedAsync();

        Assert.NotNull(feed);
        Assert.Equal("fallback-valve-sdr", feed.SyncToken);
        Assert.NotEmpty(feed.Prefixes);
        Assert.Contains(feed.Prefixes, p => p.Scope == "dxb");
        Assert.Contains(feed.Prefixes, p => p.Scope == "fra");
        Assert.Contains(feed.Prefixes, p => p.Scope == "iad");
    }

    [Fact]
    public async Task GetFeedAsync_CancellationRequested_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var handler = new CancellableHttpMessageHandler();
        using var httpClient = new HttpClient(handler);
        using var service = new DeadlockSdrDataService(httpClient);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetFeedAsync(cancellationToken: cts.Token));
    }

    [Fact]
    public async Task GetFeedAsync_TransientFailureThenRecovery_DoesNotPoisonCacheWithFallback()
    {
        var handler = new FlakyHttpMessageHandler(SampleSdrJson);
        using var httpClient = new HttpClient(handler);
        using var service = new DeadlockSdrDataService(httpClient);

        var firstFeed = await service.GetFeedAsync();
        Assert.Equal("fallback-valve-sdr", firstFeed.SyncToken);
        Assert.Null(service.LatestFeed);

        handler.ShouldFail = false;
        var recoveredFeed = await service.GetFeedAsync();
        Assert.Equal("1790374330", recoveredFeed.SyncToken);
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

    private sealed class FailingHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new HttpRequestException("Simulated connection failure.");
        }
    }

    private static DeadlockSdrDataService CreateServiceWithSampleJson()
    {
        var handler = new TestHttpMessageHandler(SampleSdrJson);
        var httpClient = new HttpClient(handler);
        return new DeadlockSdrDataService(httpClient);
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
