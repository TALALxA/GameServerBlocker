using System.Text.Json;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Persists application settings to %LOCALAPPDATA%\GameServerBlocker\settings.json using System.Text.Json.
/// </summary>
public sealed class JsonSettingsService : ISettingsService
{
    private readonly string _settingsFilePath;
    private readonly ILogger<JsonSettingsService>? _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private AppSettings _currentSettings = new();
    private bool _hasLoggedDefaults;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public JsonSettingsService(string? customSettingsPath = null, ILogger<JsonSettingsService>? logger = null)
    {
        _logger = logger;
        _settingsFilePath = customSettingsPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameServerBlocker",
            "settings.json");
    }

    public string SettingsFilePath => _settingsFilePath;

    public AppSettings Current => _currentSettings;

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(_settingsFilePath))
            {
                if (!_hasLoggedDefaults)
                {
                    _hasLoggedDefaults = true;
                    _logger?.LogInformation("No saved settings found. Loading defaults.");
                }
                _currentSettings = new AppSettings();
                return _currentSettings;
            }

            var json = await File.ReadAllTextAsync(_settingsFilePath, cancellationToken);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);

            _currentSettings = loaded ?? new AppSettings();
            _logger?.LogDebug("Settings loaded successfully.");

            return _currentSettings;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Could not load settings. Reverting to defaults.");
            _currentSettings = new AppSettings();
            return _currentSettings;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var dir = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var tempPath = _settingsFilePath + ".tmp";
            await File.WriteAllTextAsync(tempPath, json, cancellationToken);
            File.Move(tempPath, _settingsFilePath, overwrite: true);

            _currentSettings = settings;
            _logger?.LogDebug("Settings saved.");
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> updateAction, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var updated = updateAction(_currentSettings);
            var dir = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(updated, JsonOptions);
            var tempPath = _settingsFilePath + ".tmp";
            await File.WriteAllTextAsync(tempPath, json, cancellationToken);
            File.Move(tempPath, _settingsFilePath, overwrite: true);

            _currentSettings = updated;
            _logger?.LogDebug("Settings updated.");
            return _currentSettings;
        }
        finally
        {
            _lock.Release();
        }
    }
}
