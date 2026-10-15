using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Measures network ping round-trip latency to regional game server infrastructure
/// using dual-probe ICMP Echo with TCP connect fallback.
/// </summary>
public sealed class RegionPingService : IRegionPingService
{
    private const int DefaultTimeoutMs = 1500;
    private readonly ILogger<RegionPingService>? _logger;

    private static readonly Dictionary<string, Dictionary<string, string[]>> Targets =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["overwatch"] = new(StringComparer.OrdinalIgnoreCase)
            {
                ["MiddleEast"] = ["me-central1-docker.pkg.dev", "me-west1-docker.pkg.dev"],
                ["Asia"] = ["asia-east1-docker.pkg.dev", "asia-northeast1-docker.pkg.dev", "asia-south1-docker.pkg.dev"],
                ["Europe"] = ["europe-west3-docker.pkg.dev", "europe-west1-docker.pkg.dev"],
                ["NorthAmerica"] = ["us-east1-docker.pkg.dev", "us-central1-docker.pkg.dev"],
                ["SouthAmerica"] = ["southamerica-east1-docker.pkg.dev"],
                ["Oceania"] = ["australia-southeast1-docker.pkg.dev"]
            },
            ["deadlock"] = new(StringComparer.OrdinalIgnoreCase)
            {
                ["MiddleEast"] = ["162.254.197.1"],
                ["Asia"] = ["153.254.86.1", "155.133.245.1"],
                ["Europe"] = ["155.133.248.1", "155.133.248.50"],
                ["NorthAmerica"] = ["162.254.192.1", "162.254.193.1"],
                ["SouthAmerica"] = ["205.196.6.1"],
                ["Oceania"] = ["103.10.125.1"]
            },
            ["deadbydaylight"] = new(StringComparer.OrdinalIgnoreCase)
            {
                ["MiddleEast"] = ["dynamodb.me-central-1.amazonaws.com", "dynamodb.me-south-1.amazonaws.com"],
                ["Asia"] = ["dynamodb.ap-northeast-1.amazonaws.com", "dynamodb.ap-southeast-1.amazonaws.com"],
                ["Europe"] = ["dynamodb.eu-central-1.amazonaws.com", "dynamodb.eu-west-1.amazonaws.com"],
                ["NorthAmerica"] = ["dynamodb.us-east-1.amazonaws.com", "dynamodb.us-west-2.amazonaws.com"],
                ["SouthAmerica"] = ["dynamodb.sa-east-1.amazonaws.com"],
                ["Oceania"] = ["dynamodb.ap-southeast-2.amazonaws.com"]
            }
        };

    public RegionPingService(ILogger<RegionPingService>? logger = null)
    {
        _logger = logger;
    }

    public async Task<int?> MeasurePingAsync(
        string gameId,
        string regionId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(gameId) || string.IsNullOrWhiteSpace(regionId))
        {
            return null;
        }

        if (!Targets.TryGetValue(gameId, out var gameTargets) ||
            !gameTargets.TryGetValue(regionId, out var hostList) ||
            hostList.Length == 0)
        {
            return null;
        }

        foreach (var host in hostList)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            try
            {
                int? latency = await ProbeHostAsync(host, DefaultTimeoutMs, cancellationToken).ConfigureAwait(false);
                if (latency.HasValue)
                {
                    return latency.Value;
                }
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Ping probe failed for host {Host} in region {Region}", host, regionId);
            }
        }

        return null;
    }

    public async Task<IReadOnlyDictionary<string, int?>> MeasureAllPingsAsync(
        string gameId,
        IEnumerable<string> regionIds,
        CancellationToken cancellationToken = default)
    {
        var results = new ConcurrentDictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
        var idList = regionIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var tasks = idList.Select(async regionId =>
        {
            try
            {
                int? latency = await MeasurePingAsync(gameId, regionId, cancellationToken).ConfigureAwait(false);
                results[regionId] = latency;
            }
            catch
            {
                results[regionId] = null;
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return results;
    }

    private static async Task<int?> ProbeHostAsync(string host, int timeoutMs, CancellationToken cancellationToken)
    {
        // 1. Try ICMP Echo Ping
        try
        {
            using var pinger = new Ping();
            var reply = await pinger.SendPingAsync(host, timeoutMs).WaitAsync(TimeSpan.FromMilliseconds(timeoutMs), cancellationToken).ConfigureAwait(false);
            if (reply != null && reply.Status == IPStatus.Success && reply.RoundtripTime >= 0)
            {
                return (int)reply.RoundtripTime;
            }
        }
        catch
        {
            // Fall through to TCP fallback
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        // 2. Fallback to TCP SYN/ACK handshake on port 443
        try
        {
            using var tcpClient = new TcpClient();
            var sw = Stopwatch.StartNew();

            using var timeoutCts = new CancellationTokenSource(timeoutMs);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

            await tcpClient.ConnectAsync(host, 443, linkedCts.Token).ConfigureAwait(false);
            sw.Stop();

            if (tcpClient.Connected)
            {
                return (int)sw.ElapsedMilliseconds;
            }
        }
        catch
        {
            // Host unreachable or timed out
        }

        return null;
    }
}
