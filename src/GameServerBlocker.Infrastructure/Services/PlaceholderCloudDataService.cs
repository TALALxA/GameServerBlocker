using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Mock or placeholder implementation of ICloudDataService for testing.
/// </summary>
public sealed class PlaceholderCloudDataService : ICloudDataService
{
    public string FeedName => "Google Cloud Platform";
    public CloudFeed? LatestFeed => null;

    public Task<IReadOnlyList<CloudPrefix>> GetPrefixesAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CloudPrefix> empty = Array.Empty<CloudPrefix>();
        return Task.FromResult(empty);
    }

    public Task<IReadOnlyList<CloudPrefix>> GetPrefixesForProfileAsync(BlockingProfile profile, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CloudPrefix> empty = Array.Empty<CloudPrefix>();
        return Task.FromResult(empty);
    }
}
