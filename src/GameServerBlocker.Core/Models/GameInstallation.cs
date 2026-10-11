namespace GameServerBlocker.Core.Models;

/// <summary>
/// Represents a detected or configured installation of a game executable.
/// </summary>
public record GameInstallation(
    string ExecutablePath,
    GameInstallSource Source,
    string? DisplayName = null,
    bool Exists = true);
