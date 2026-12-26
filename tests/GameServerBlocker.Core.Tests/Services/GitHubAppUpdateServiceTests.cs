using System.Net;
using System.Text;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class GitHubAppUpdateServiceTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _handler(request, cancellationToken);
    }

    [Fact]
    public async Task CheckForUpdateAsync_WhenNewerVersionPublished_ReturnsUpdateAvailable()
    {
        const string json = """
        {
          "tag_name": "v1.2.0",
          "html_url": "https://github.com/TALALxA/GameServerBlocker/releases/tag/v1.2.0",
          "draft": false,
          "prerelease": false
        }
        """;

        using var client = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            })));
        using var service = new GitHubAppUpdateService(client);

        var result = await service.CheckForUpdateAsync(new Version(1, 1, 0));

        Assert.Equal(AppUpdateStatus.UpdateAvailable, result.Status);
        Assert.True(result.IsUpdateAvailable);
        Assert.Equal("v1.1.0", result.CurrentVersionText);
        Assert.Equal("v1.2.0", result.LatestVersionText);
        Assert.Equal("https://github.com/TALALxA/GameServerBlocker/releases/tag/v1.2.0", result.ReleaseUrl);
    }

    [Theory]
    [InlineData("v1.1.0")]
    [InlineData("v1.0.3")]
    public async Task CheckForUpdateAsync_WhenCurrentOrOlderVersion_ReturnsUpToDate(string tagName)
    {
        var json = $$"""
        {
          "tag_name": "{{tagName}}",
          "html_url": "https://github.com/TALALxA/GameServerBlocker/releases/tag/{{tagName}}",
          "draft": false,
          "prerelease": false
        }
        """;

        using var client = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            })));
        using var service = new GitHubAppUpdateService(client);

        var result = await service.CheckForUpdateAsync(new Version(1, 1, 0));

        Assert.Equal(AppUpdateStatus.UpToDate, result.Status);
        Assert.False(result.IsUpdateAvailable);
    }

    [Fact]
    public async Task CheckForUpdateAsync_WhenOfflineOrNetworkThrows_ReturnsUnavailableWithoutThrowing()
    {
        using var client = new HttpClient(new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("No such host is known.")));
        using var service = new GitHubAppUpdateService(client);

        var result = await service.CheckForUpdateAsync(new Version(1, 1, 0));

        Assert.Equal(AppUpdateStatus.Unavailable, result.Status);
        Assert.False(result.IsUpdateAvailable);
        Assert.False(string.IsNullOrWhiteSpace(result.UserMessage));
    }

    [Fact]
    public async Task CheckForUpdateAsync_WhenTimedOut_ReturnsUnavailableWithoutThrowing()
    {
        using var client = new HttpClient(new StubHttpMessageHandler((_, _) =>
            throw new TaskCanceledException("Request timed out")));
        using var service = new GitHubAppUpdateService(client);

        var result = await service.CheckForUpdateAsync(new Version(1, 1, 0));

        Assert.Equal(AppUpdateStatus.Unavailable, result.Status);
        Assert.False(result.IsUpdateAvailable);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task CheckForUpdateAsync_NonOkHttpStatus_ReturnsUnavailableWithoutThrowing(HttpStatusCode statusCode)
    {
        using var client = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(statusCode))));
        using var service = new GitHubAppUpdateService(client);

        var result = await service.CheckForUpdateAsync(new Version(1, 1, 0));

        Assert.Equal(AppUpdateStatus.Unavailable, result.Status);
        Assert.False(result.IsUpdateAvailable);
    }

    [Fact]
    public async Task CheckForUpdateAsync_MalformedJson_ReturnsUnavailableWithoutThrowing()
    {
        using var client = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{not valid json", Encoding.UTF8, "application/json")
            })));
        using var service = new GitHubAppUpdateService(client);

        var result = await service.CheckForUpdateAsync(new Version(1, 1, 0));

        Assert.Equal(AppUpdateStatus.Unavailable, result.Status);
        Assert.False(result.IsUpdateAvailable);
    }

    [Fact]
    public async Task CheckForUpdateAsync_UntrustedReleaseUrl_RejectsAndReturnsUnavailable()
    {
        const string json = """
        {
          "tag_name": "v2.0.0",
          "html_url": "https://evil.example.com/download.exe",
          "draft": false,
          "prerelease": false
        }
        """;

        using var client = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            })));
        using var service = new GitHubAppUpdateService(client);

        var result = await service.CheckForUpdateAsync(new Version(1, 1, 0));

        Assert.Equal(AppUpdateStatus.Unavailable, result.Status);
        Assert.False(result.IsUpdateAvailable);
        Assert.Null(result.ReleaseUrl);
    }
}
