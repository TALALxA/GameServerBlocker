using System.Text;
using System.Text.Json;
using GameServerBlocker.Core.Exceptions;
using GameServerBlocker.Core.Services;
using Xunit;

namespace GameServerBlocker.Core.Tests.Services;

public class CloudFeedParserTests
{
    private static string GenerateValidFeedJson(int prefixCount = 105, string syncToken = "1728400000")
    {
        var prefixes = new List<object>();

        // Generate valid non-reserved IPv4 and IPv6 prefixes
        for (int i = 0; i < prefixCount; i++)
        {
            if (i % 2 == 0)
            {
                // Public IP ranges in 34.x / 35.x
                int secondOctet = (i / 2) % 200 + 10;
                prefixes.Add(new
                {
                    ipv4Prefix = $"34.{secondOctet}.0.0/16",
                    scope = ((i / 2) % 4) switch
                    {
                        0 => "europe-west1",
                        1 => "me-central2",
                        2 => "asia-east1",
                        _ => "us-central1"
                    },
                    service = "Google Cloud"
                });
            }
            else
            {
                prefixes.Add(new
                {
                    ipv6Prefix = $"2600:1900:{i:x}::/48",
                    scope = "europe-west4",
                    service = "Google Cloud"
                });
            }
        }

        var feedObj = new
        {
            syncToken = syncToken,
            creationTime = DateTime.UtcNow.AddHours(-1).ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            prefixes = prefixes
        };

        return JsonSerializer.Serialize(feedObj);
    }

    [Fact]
    public void ParseAndValidate_ValidPayload_ParsesSuccessfully()
    {
        var json = GenerateValidFeedJson(120, "1728500000");
        var bytes = Encoding.UTF8.GetBytes(json);

        var feed = CloudFeedParser.ParseAndValidate(bytes);

        Assert.NotNull(feed);
        Assert.Equal("1728500000", feed.SyncToken);
        Assert.Equal(120, feed.Prefixes.Count);
        Assert.Contains(feed.Prefixes, p => p.Scope == "me-central2" && !p.IsIpv6);
        Assert.Contains(feed.Prefixes, p => p.Scope == "europe-west4" && p.IsIpv6);
    }

    [Fact]
    public void ParseAndValidate_MalformedJson_ThrowsCloudFeedValidationException()
    {
        var bytes = Encoding.UTF8.GetBytes("{ not valid json at all");

        Assert.Throws<CloudFeedValidationException>(() => CloudFeedParser.ParseAndValidate(bytes));
    }

    [Fact]
    public void ParseAndValidate_MissingSyncToken_ThrowsCloudFeedValidationException()
    {
        var json = """
        {
            "creationTime": "2026-10-09T12:00:00Z",
            "prefixes": []
        }
        """;
        var bytes = Encoding.UTF8.GetBytes(json);

        var ex = Assert.Throws<CloudFeedValidationException>(() => CloudFeedParser.ParseAndValidate(bytes));
        Assert.Contains("syncToken", ex.Message);
    }

    [Fact]
    public void ParseAndValidate_NonNumericSyncToken_ThrowsCloudFeedValidationException()
    {
        var json = """
        {
            "syncToken": "not-a-number",
            "creationTime": "2026-10-09T12:00:00Z",
            "prefixes": []
        }
        """;
        var bytes = Encoding.UTF8.GetBytes(json);

        var ex = Assert.Throws<CloudFeedValidationException>(() => CloudFeedParser.ParseAndValidate(bytes));
        Assert.Contains("not numeric", ex.Message);
    }

    [Fact]
    public void ParseAndValidate_FutureCreationTime_ThrowsCloudFeedValidationException()
    {
        var futureDate = DateTime.UtcNow.AddDays(5).ToString("yyyy-MM-ddTHH:mm:ssZ");
        var json = $$"""
        {
            "syncToken": "12345678",
            "creationTime": "{{futureDate}}",
            "prefixes": []
        }
        """;
        var bytes = Encoding.UTF8.GetBytes(json);

        var ex = Assert.Throws<CloudFeedValidationException>(() => CloudFeedParser.ParseAndValidate(bytes));
        Assert.Contains("future", ex.Message);
    }

    [Fact]
    public void ParseAndValidate_PrefixCountBelowFloor_ThrowsCloudFeedValidationException()
    {
        var json = GenerateValidFeedJson(prefixCount: 15); // Floor is 100
        var bytes = Encoding.UTF8.GetBytes(json);

        var ex = Assert.Throws<CloudFeedValidationException>(() => CloudFeedParser.ParseAndValidate(bytes));
        Assert.Contains("minimum sanity threshold", ex.Message);
    }

    [Fact]
    public void ParseAndValidate_OverlappingReservedRange_ThrowsCloudFeedValidationException()
    {
        var prefixes = new List<object>();
        for (int i = 0; i < 110; i++)
        {
            prefixes.Add(new { ipv4Prefix = $"34.{i + 1}.0.0/16", scope = "us-east1" });
        }
        // Poison with private RFC1918 range
        prefixes.Add(new { ipv4Prefix = "192.168.1.0/24", scope = "us-east1" });

        var feedObj = new
        {
            syncToken = "1728500000",
            creationTime = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            prefixes = prefixes
        };

        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(feedObj));

        var ex = Assert.Throws<CloudFeedValidationException>(() => CloudFeedParser.ParseAndValidate(bytes));
        Assert.Contains("overlaps reserved", ex.Message);
    }

    [Fact]
    public void ParseAndValidate_BothV4AndV6PropertiesPresent_ThrowsCloudFeedValidationException()
    {
        var prefixes = new List<object>();
        for (int i = 0; i < 110; i++)
        {
            prefixes.Add(new { ipv4Prefix = $"34.{i + 1}.0.0/16", scope = "us-east1" });
        }
        // Poison with both properties
        prefixes.Add(new
        {
            ipv4Prefix = "34.200.0.0/16",
            ipv6Prefix = "2600:1900::/32",
            scope = "us-east1"
        });

        var feedObj = new
        {
            syncToken = "1728500000",
            creationTime = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            prefixes = prefixes
        };

        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(feedObj));

        var ex = Assert.Throws<CloudFeedValidationException>(() => CloudFeedParser.ParseAndValidate(bytes));
        Assert.Contains("must contain exactly one", ex.Message);
    }
}
