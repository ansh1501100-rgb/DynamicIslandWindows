using System.Text.Json;
using System.Text.Json.Serialization;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;

namespace DynamicIsland.Storage;

/// <summary>
/// Thread-safe JSON configuration store with atomic writes and corrupt-file recovery.
/// </summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _settingsPath;

    public event EventHandler<AppSettings>? SettingsChanged;
    public AppSettings Current { get; private set; } = new();

    public JsonSettingsStore(string? settingsPath = null)
    {
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DynamicIslandWindows");
        _settingsPath = settingsPath ?? Path.Combine(baseDir, "settings.json");
    }

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            if (!File.Exists(_settingsPath))
            {
                var defaults = new AppSettings();
                defaults.Sanitize();
                Current = defaults;
                await WriteInternalAsync(defaults, cancellationToken).ConfigureAwait(false);
                return Current.Clone();
            }

            try
            {
                var json = await File.ReadAllTextAsync(_settingsPath, cancellationToken).ConfigureAwait(false);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions) ?? new AppSettings();
                loaded.Sanitize();
                Current = loaded;
                return Current.Clone();
            }
            catch (JsonException)
            {
                // Preserve corrupt config for inspection and recover gracefully with defaults.
                var backupPath = _settingsPath + $".corrupt-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.bak";
                File.Copy(_settingsPath, backupPath, overwrite: true);

                var recovered = new AppSettings();
                recovered.Sanitize();
                Current = recovered;
                await WriteInternalAsync(recovered, cancellationToken).ConfigureAwait(false);
                return Current.Clone();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var sanitized = settings.Clone();
        sanitized.Sanitize();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await WriteInternalAsync(sanitized, cancellationToken).ConfigureAwait(false);
            Current = sanitized;
        }
        finally
        {
            _gate.Release();
        }

        SettingsChanged?.Invoke(this, sanitized.Clone());
    }

    public async Task ResetToDefaultsAsync(CancellationToken cancellationToken = default)
    {
        var defaults = new AppSettings();
        defaults.Sanitize();
        await SaveAsync(defaults, cancellationToken).ConfigureAwait(false);
    }

    private async Task WriteInternalAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(_settingsPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = _settingsPath + ".tmp";
        var json = JsonSerializer.Serialize(settings, SerializerOptions);
        await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);
        File.Move(tempPath, _settingsPath, overwrite: true);
    }
}
