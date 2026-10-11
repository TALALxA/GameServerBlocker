using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Mock or placeholder implementation of IOverwatchLocator for testing.
/// </summary>
public sealed class PlaceholderOverwatchLocator : IOverwatchLocator
{
    public Task<IReadOnlyList<OverwatchInstallation>> DetectInstallationsAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<OverwatchInstallation> empty = Array.Empty<OverwatchInstallation>();
        return Task.FromResult(empty);
    }

    public bool ValidatePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        return File.Exists(path) && path.EndsWith("Overwatch.exe", StringComparison.OrdinalIgnoreCase);
    }
}
