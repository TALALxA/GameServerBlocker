using System.Net;
using System.Text;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class CounterStrike2SdrDataServiceTests
{
    private const string SampleCs2SdrJson = """
    {
      "revision": 4201,
      "pops": {
        "dxb": { "desc": "Dubai", "relays": [ { "ipv4": "185.25.183.163" } ] },
        "dfjr": { "desc": "Fujairah", "relays": [ { "ipv4": "89.222.117.194" } ] },
        "bom2": { "desc": "Mumbai", "relays": [ { "ipv4": "155.133.224.20" } ] },
        "tyo": { "desc": "Tokyo", "relays": [ { "ipv4": "45.121.184.5" } ] },
        "fra": { "desc": "Frankfurt", "relays": [ { "ipv4": "155.133.226.68" } ] },
        "sto2": { "desc": "Stockholm Bromma", "relays": [ { "ipv4": "155.133.252.37" } ] },
        "dfra": { "desc": "Datapacket Frankfurt", "relays": [ { "ipv4": "89.222.108.161" } ] },
        "iad": { "desc": "Sterling", "relays": [ { "ipv4": "162.254.192.88" } ] },
        "gru": { "desc": "Sao Paulo", "relays": [ { "ipv4": "155.133.227.35" } ] },
        "syd": { "desc": "Sydney", "relays": [ { "ipv4": "103.10.125.20" } ] }
      }
    }
    """;

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;
        public int CallCount { get; private set; }
        public Uri? LastRequestUri { get; private set; }

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequestUri = request.RequestUri;
            return _handler(request, cancellationToken);
        }
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_MiddleEast_IncludesDubaiAndFujairah()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(SampleCs2SdrJson, Encoding.UTF8, "application/json")
            }));
        using var client = new HttpClient(handler);
        using var service = new CounterStrike2SdrDataService(client);

        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.MiddleEast);

        Assert.Equal(CounterStrike2SdrDataService.SdrConfigUrl, handler.LastRequestUri?.ToString());
        Assert.Equal(2, prefixes.Count);
        Assert.Contains(prefixes, p => p.Scope == "dxb");
        Assert.Contains(prefixes, p => p.Scope == "dfjr");
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_Europe_IncludesStockholm2AndDatapacketRelays()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(SampleCs2SdrJson, Encoding.UTF8, "application/json")
            }));
        using var client = new HttpClient(handler);
        using var service = new CounterStrike2SdrDataService(client);

        var prefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.Europe);

        Assert.Equal(3, prefixes.Count);
        Assert.Contains(prefixes, p => p.Scope == "fra");
        Assert.Contains(prefixes, p => p.Scope == "sto2");
        Assert.Contains(prefixes, p => p.Scope == "dfra");
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_ForceRefresh_BypassesInMemoryCache()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(SampleCs2SdrJson, Encoding.UTF8, "application/json")
            }));
        using var client = new HttpClient(handler);
        using var service = new CounterStrike2SdrDataService(client);

        await service.GetPrefixesForProfileAsync(BlockingProfile.Asia, forceRefresh: false);
        await service.GetPrefixesForProfileAsync(BlockingProfile.Asia, forceRefresh: false);
        Assert.Equal(1, handler.CallCount);

        await service.GetPrefixesForProfileAsync(BlockingProfile.Asia, forceRefresh: true);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task GetFeedAsync_WhenOffline_UsesFallbackWithoutCachingIt()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("No internet connection"));
        using var client = new HttpClient(handler);
        using var service = new CounterStrike2SdrDataService(client);

        var feed = await service.GetFeedAsync();

        Assert.Equal("fallback-valve-sdr", feed.SyncToken);
        Assert.NotEmpty(feed.Prefixes);
        Assert.Null(service.LatestFeed);
    }
}
