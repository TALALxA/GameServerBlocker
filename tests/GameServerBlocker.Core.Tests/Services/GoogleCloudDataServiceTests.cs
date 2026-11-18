using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using GameServerBlocker.Core.Exceptions;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class GoogleCloudDataServiceTests
{
    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly string _content;

        public MockHttpMessageHandler(HttpStatusCode statusCode, string content)
        {
            _statusCode = statusCode;
            _content = content;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(_statusCode)
            {
                Content = new StringContent(_content, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
    }

    private static string CreateValidFeedPayload()
    {
        var prefixes = new List<object>();
        for (int i = 0; i < 110; i++)
        {
            prefixes.Add(new
            {
                ipv4Prefix = $"34.{i + 10}.0.0/16",
                scope = (i % 3) switch
                {
                    0 => "me-central2",
                    1 => "asia-east1",
                    _ => "europe-west1"
                },
                service = "Google Cloud"
            });
        }

        var feed = new
        {
            syncToken = "1728500000",
            creationTime = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            prefixes = prefixes
        };

        return JsonSerializer.Serialize(feed);
    }

    [Fact]
    public async Task GetPrefixesAsync_SuccessResponse_ParsesInMemoryAndCaches()
    {
        var payload = CreateValidFeedPayload();
        var handler = new MockHttpMessageHandler(HttpStatusCode.OK, payload);
        using var client = new HttpClient(handler);

        var service = new GoogleCloudDataService(client);

        var prefixes1 = await service.GetPrefixesAsync();
        Assert.Equal(110, prefixes1.Count);

        // Call again without forceRefresh - returns cached result
        var prefixes2 = await service.GetPrefixesAsync(forceRefresh: false);
        Assert.Same(prefixes1, prefixes2);
    }

    [Fact]
    public async Task GetPrefixesForProfileAsync_FiltersCorrectly()
    {
        var payload = CreateValidFeedPayload();
        var handler = new MockHttpMessageHandler(HttpStatusCode.OK, payload);
        using var client = new HttpClient(handler);

        var service = new GoogleCloudDataService(client);

        var mePrefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.MiddleEast);
        Assert.NotEmpty(mePrefixes);
        Assert.All(mePrefixes, p => Assert.StartsWith("me-", p.Scope));

        var asiaPrefixes = await service.GetPrefixesForProfileAsync(BlockingProfile.Asia);
        Assert.NotEmpty(asiaPrefixes);
        Assert.All(asiaPrefixes, p => Assert.StartsWith("asia-", p.Scope));

        var allowAll = await service.GetPrefixesForProfileAsync(BlockingProfile.AllowAll);
        Assert.Empty(allowAll);
    }

    [Fact]
    public async Task GetPrefixesAsync_ServerError_ThrowsCloudFeedValidationException()
    {
        var handler = new MockHttpMessageHandler(HttpStatusCode.InternalServerError, "Error");
        using var client = new HttpClient(handler);

        var service = new GoogleCloudDataService(client);

        await Assert.ThrowsAsync<CloudFeedValidationException>(() => service.GetPrefixesAsync());
    }

    [Fact]
    public async Task LiveEndpoint_FetchAndValidateRealGoogleCloudFeed_Succeeds()
    {
        var service = new GoogleCloudDataService(); // Real HttpClient targeting live Google Cloud endpoint
        var prefixes = await service.GetPrefixesAsync(forceRefresh: true);

        Assert.NotEmpty(prefixes);
        Assert.True(prefixes.Count >= 500, $"Expected >= 500 prefixes from live feed, got {prefixes.Count}");

        var me = await service.GetPrefixesForProfileAsync(BlockingProfile.MiddleEast);
        Assert.NotEmpty(me);
        Assert.All(me, p => Assert.StartsWith("me-", p.Scope));

        var asia = await service.GetPrefixesForProfileAsync(BlockingProfile.Asia);
        Assert.NotEmpty(asia);
        Assert.All(asia, p => Assert.StartsWith("asia-", p.Scope));
        Assert.DoesNotContain(asia, p => p.Scope.StartsWith("australia-"));

        var europe = await service.GetPrefixesForProfileAsync(BlockingProfile.Europe);
        Assert.NotEmpty(europe);
        Assert.All(europe, p => Assert.StartsWith("europe-", p.Scope));

        var outsideEurope = await service.GetPrefixesForProfileAsync(BlockingProfile.OutsideEurope);
        Assert.NotEmpty(outsideEurope);
        Assert.DoesNotContain(outsideEurope, p => p.Scope.StartsWith("europe-"));
        Assert.DoesNotContain(outsideEurope, p => p.Scope == "global");
    }

    [Fact]
    public async Task GetPrefixesAsync_ChunkedResponseExceedingCeilingWithoutContentLength_ThrowsCloudFeedValidationException()
    {
        var handler = new OversizedNoContentLengthHandler(6 * 1024 * 1024);
        using var client = new HttpClient(handler);
        using var service = new GoogleCloudDataService(client);

        await Assert.ThrowsAsync<CloudFeedValidationException>(() => service.GetPrefixesAsync());
    }

    [Fact]
    public async Task GetPrefixesAsync_CancellationRequested_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var handler = new MockHttpMessageHandler(HttpStatusCode.OK, CreateValidFeedPayload());
        using var client = new HttpClient(handler);
        using var service = new GoogleCloudDataService(client);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetPrefixesAsync(cancellationToken: cts.Token));
    }

    private sealed class OversizedNoContentLengthHandler : HttpMessageHandler
    {
        private readonly int _sizeBytes;

        public OversizedNoContentLengthHandler(int sizeBytes)
        {
            _sizeBytes = sizeBytes;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var stream = new MemoryStream(new byte[_sizeBytes]);
            var content = new StreamContent(stream);
            content.Headers.ContentLength = null;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = content
            });
        }
    }
}
