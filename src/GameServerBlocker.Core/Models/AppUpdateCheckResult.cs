namespace GameServerBlocker.Core.Models;

/// <summary>
/// Outcome of an application update check against GitHub Releases.
/// </summary>
public enum AppUpdateStatus
{
    UpToDate,
    UpdateAvailable,
    Unavailable
}

/// <summary>
/// Structured result returned by an application update check. Never requires callers to handle network exceptions.
/// </summary>
public sealed record AppUpdateCheckResult(
    AppUpdateStatus Status,
    string CurrentVersionText,
    string? LatestVersionText = null,
    string? ReleaseUrl = null,
    string? UserMessage = null)
{
    public bool IsUpdateAvailable => Status == AppUpdateStatus.UpdateAvailable
                                  && !string.IsNullOrWhiteSpace(LatestVersionText)
                                  && !string.IsNullOrWhiteSpace(ReleaseUrl);
}
