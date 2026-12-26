using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Checks public GitHub Releases for newer versions of GameServer Blocker.
/// Designed to never throw on offline, timeout, rate-limit, HTTP, or malformed payload errors.
/// </summary>
public sealed class GitHubAppUpdateService : IAppUpdateService, IDisposable
{
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/TALALxA/GameServerBlocker/releases/latest";
    public const string ReleasesBaseUrl = "https://github.com/TALALxA/GameServerBlocker/releases/";
    private const int MaxResponseBytes = 512 * 1024; // 512 KB ceiling
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly ILogger<GitHubAppUpdateService>? _logger;
    private bool _disposed;

    public GitHubAppUpdateService(HttpClient? httpClient = null, ILogger<GitHubAppUpdateService>? logger = null)
    {
        _ownsHttpClient = httpClient == null;
        _httpClient = httpClient ?? CreateUpdateHttpClient();
        _logger = logger;
    }

    /// <summary>
    /// Checks GitHub Releases for a newer stable version. Never throws on network or parsing errors.
    /// </summary>
    public async Task<AppUpdateCheckResult> CheckForUpdateAsync(
        Version currentVersion,
        CancellationToken cancellationToken = default)
    {
        var normalizedCurrent = NormalizeVersion(currentVersion);
        var currentText = FormatVersionTag(normalizedCurrent);

        try
        {
            var jsonBytes = await HttpFeedReader.FetchBoundedBytesAsync(
                _httpClient,
                LatestReleaseApiUrl,
                MaxResponseBytes,
                cancellationToken,
                request =>
                {
                    request.Headers.UserAgent.Add(new ProductInfoHeaderValue("GameServerBlocker", $"{normalizedCurrent.Major}.{normalizedCurrent.Minor}.{normalizedCurrent.Build}"));
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
                });

            await using var buffer = new MemoryStream(jsonBytes, writable: false);
            var release = await JsonSerializer.DeserializeAsync<GitHubReleaseDto>(
                buffer,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true },
                cancellationToken);

            if (release == null || release.Draft || release.Prerelease || string.IsNullOrWhiteSpace(release.TagName))
            {
                return new AppUpdateCheckResult(
                    AppUpdateStatus.UpToDate,
                    currentText,
                    currentText,
                    UserMessage: $"You're up to date ({currentText}).");
            }

            if (!TryParseReleaseVersion(release.TagName, out var latestVersion))
            {
                _logger?.LogDebug("Could not parse release tag '{TagName}'.", release.TagName);
                return new AppUpdateCheckResult(
                    AppUpdateStatus.Unavailable,
                    currentText,
                    UserMessage: "Couldn't check for updates. Please try again later.");
            }

            var latestText = FormatVersionTag(latestVersion);
            if (latestVersion > normalizedCurrent)
            {
                var releaseUrl = string.IsNullOrWhiteSpace(release.HtmlUrl)
                    ? $"{ReleasesBaseUrl}latest"
                    : release.HtmlUrl.Trim();

                if (!IsTrustedReleaseUrl(releaseUrl))
                {
                    _logger?.LogWarning("Rejected untrusted release URL returned by update check.");
                    return new AppUpdateCheckResult(
                        AppUpdateStatus.Unavailable,
                        currentText,
                        UserMessage: "Couldn't verify the update link. Please check GitHub Releases manually.");
                }

                return new AppUpdateCheckResult(
                    AppUpdateStatus.UpdateAvailable,
                    currentText,
                    latestText,
                    releaseUrl,
                    UserMessage: $"Update available: {latestText}");
            }

            return new AppUpdateCheckResult(
                AppUpdateStatus.UpToDate,
                currentText,
                latestText,
                UserMessage: $"You're up to date ({currentText}).");
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Update check skipped or failed safely.");
            return new AppUpdateCheckResult(
                AppUpdateStatus.Unavailable,
                currentText,
                UserMessage: "Couldn't check for updates. Check your internet connection and try again.");
        }
    }

    public static bool TryParseReleaseVersion(string? tagName, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tagName))
            return false;

        var trimmed = tagName.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
        {
            trimmed = trimmed[1..];
        }

        // Ignore prerelease or build-metadata tags (e.g. 1.2.0-beta.1)
        if (trimmed.Contains('-') || trimmed.Contains('+'))
            return false;

        if (!Version.TryParse(trimmed, out var parsed) || parsed == null)
            return false;

        version = NormalizeVersion(parsed);
        return true;
    }

    public static bool IsTrustedReleaseUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;

        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            return false;

        return uri.AbsolutePath.StartsWith("/TALALxA/GameServerBlocker/releases/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Validates and opens a GitHub Release URL in the system default browser without throwing.
    /// </summary>
    public static bool TryOpenReleaseUrl(string? url, ILogger? logger = null)
    {
        if (!IsTrustedReleaseUrl(url))
            return false;

        try
        {
            using var _ = Process.Start(new ProcessStartInfo
            {
                FileName = url!,
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Could not open release download page.");
            return false;
        }
    }

    public static Version NormalizeVersion(Version? version)
    {
        if (version == null)
            return new Version(0, 0, 0);

        int major = Math.Max(0, version.Major);
        int minor = Math.Max(0, version.Minor);
        int build = Math.Max(0, version.Build);
        return new Version(major, minor, build);
    }

    public static string FormatVersionTag(Version version)
    {
        var normalized = NormalizeVersion(version);
        return $"v{normalized.Major}.{normalized.Minor}.{normalized.Build}";
    }

    private static HttpClient CreateUpdateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };

        return new HttpClient(handler, disposeHandler: true)
        {
            Timeout = RequestTimeout
        };
    }

    private sealed class GitHubReleaseDto
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("draft")]
        public bool Draft { get; set; }

        [JsonPropertyName("prerelease")]
        public bool Prerelease { get; set; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
