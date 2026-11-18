using System.Text.Json;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Services;

/// <summary>
/// Persists application settings to %LOCALAPPDATA%\GameServerBlocker\settings.json using System.Text.Json.
/// </summary>
public sealed class JsonSettingsService : ISettingsService, IDisposable
{
    private readonly string _settingsFilePath;
    private readonly ILogger<JsonSettingsService>? _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private AppSettings _currentSettings = new();
    private bool _hasLoggedDefaults;
    private bool _isLoaded;
    private bool _disposed;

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

    public AppSettings Current => _currentSettings;

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            return await LoadInternalAsync(cancellationToken);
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
            await WriteSettingsInternalAsync(settings, cancellationToken);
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
            if (!_isLoaded)
            {
                await LoadInternalAsync(cancellationToken);
            }

            var updated = updateAction(_currentSettings);
            await WriteSettingsInternalAsync(updated, cancellationToken);
            _logger?.LogDebug("Settings updated.");
            return _currentSettings;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<AppSettings> LoadInternalAsync(CancellationToken cancellationToken)
    {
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
                _isLoaded = true;
                return _currentSettings;
            }

            var json = await File.ReadAllTextAsync(_settingsFilePath, cancellationToken);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);

            _currentSettings = loaded ?? new AppSettings();
            _isLoaded = true;
            _logger?.LogDebug("Settings loaded successfully.");

            return _currentSettings;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Could not load settings. Reverting to defaults.");
            _currentSettings = new AppSettings();
            _isLoaded = true;
            return _currentSettings;
        }
    }

    private async Task WriteSettingsInternalAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(_settingsFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var tempPath = _settingsFilePath + ".tmp";

        try
        {
            await File.WriteAllTextAsync(tempPath, json, cancellationToken);
            File.Move(tempPath, _settingsFilePath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Best-effort temp cleanup
            }
            throw;
        }

        _currentSettings = settings;
        _isLoaded = true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lock.Dispose();
    }
}
