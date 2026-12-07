// SPDX-License-Identifier: MPL-2.0
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;

namespace OpenNotch.Infrastructure;

/// <summary>
/// Atomic JSON persistence for <see cref="AppSettings"/> with corrupt-file backup recovery.
/// Privacy invariant: serializes only <see cref="AppSettings"/> and never touches secrets.
/// </summary>
public sealed class JsonSettingsStore : ISettingsStore, IDisposable
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly AppPaths _paths;
    private readonly ILogger<JsonSettingsStore>? _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile AppSettings _current = new();

    public JsonSettingsStore(AppPaths paths, ILogger<JsonSettingsStore>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _paths = paths;
        _logger = logger;
    }

    public string SettingsDirectory => _paths.BaseDirectory;
    public string SettingsFilePath => _paths.SettingsFilePath;
    public AppSettings Current => _current;

    public event EventHandler<AppSettings>? Changed;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        AppSettings loaded;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            _paths.EnsureDirectoriesExist();

            if (!File.Exists(SettingsFilePath))
            {
                loaded = new AppSettings();
                await WriteAtomicAsync(SettingsFilePath, loaded, cancellationToken);
                _current = loaded;
            }
            else
            {
                try
                {
                    var json = await File.ReadAllTextAsync(SettingsFilePath, Utf8NoBom, cancellationToken);
                    var deserialized = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
                    if (deserialized is null)
                    {
                        throw new JsonException("Deserialized settings payload was null.");
                    }

                    loaded = Normalize(deserialized);
                    if (loaded.SchemaVersion < AppSettings.CurrentSchemaVersion)
                    {
                        var defaults = new AppSettings();
                        loaded = Normalize(loaded with
                        {
                            SchemaVersion = AppSettings.CurrentSchemaVersion,
                            EnabledTabs = defaults.EnabledTabs,
                            EnableStatusRing = false,
                            HoverDwellMs = Math.Min(loaded.HoverDwellMs, 160)
                        });
                        await WriteAtomicAsync(SettingsFilePath, loaded, cancellationToken);
                    }
                    _current = loaded;
                }
                catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidDataException)
                {
                    var backupPath = BackupCorruptSettingsFile();
                    _logger?.LogWarning(
                        ex,
                        "Corrupt settings file detected at {SettingsPath}. Backed up to {BackupPath} and restored defaults.",
                        SettingsFilePath,
                        backupPath);

                    loaded = new AppSettings();
                    await WriteAtomicAsync(SettingsFilePath, loaded, cancellationToken);
                    _current = loaded;
                }
            }
        }
        finally
        {
            _gate.Release();
        }

        RaiseChanged(loaded);
    }

    public async Task UpdateAsync(Func<AppSettings, AppSettings> mutator, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mutator);

        AppSettings updated;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var candidate = mutator(_current) ?? throw new InvalidOperationException("Settings mutator returned null.");
            updated = Normalize(candidate);
            await WriteAtomicAsync(SettingsFilePath, updated, cancellationToken);
            _current = updated;
        }
        finally
        {
            _gate.Release();
        }

        RaiseChanged(updated);
    }

    public async Task ExportProfileAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        AppSettings snapshot;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            snapshot = _current;
        }
        finally
        {
            _gate.Release();
        }

        var fullDestination = Path.GetFullPath(destinationPath);
        await WriteAtomicAsync(fullDestination, snapshot, cancellationToken);
    }

    public async Task ImportProfileAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        var fullSource = Path.GetFullPath(sourcePath);
        if (!File.Exists(fullSource))
        {
            throw new FileNotFoundException("Settings profile file not found.", fullSource);
        }

        var json = await File.ReadAllTextAsync(fullSource, Utf8NoBom, cancellationToken);
        AppSettings? deserialized;
        try
        {
            deserialized = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Imported profile contains invalid JSON.", ex);
        }

        if (deserialized is null)
        {
            throw new InvalidDataException("Imported profile payload was empty or null.");
        }

        // Security hardening (QA-108): imported profiles NEVER silently auto-approve untrusted plugins
        // and preserve StrictOfflineMode=true until the user explicitly opts in.
        var normalized = Normalize(deserialized);
        var imported = normalized with
        {
            ApprovedPluginIds = [],
            Privacy = normalized.Privacy with { StrictOfflineMode = true }
        };

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await WriteAtomicAsync(SettingsFilePath, imported, cancellationToken);
            _current = imported;
        }
        finally
        {
            _gate.Release();
        }

        RaiseChanged(imported);
    }

    public async Task ResetToDefaultsAsync(CancellationToken cancellationToken = default)
    {
        var defaults = new AppSettings();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await WriteAtomicAsync(SettingsFilePath, defaults, cancellationToken);
            _current = defaults;
        }
        finally
        {
            _gate.Release();
        }

        RaiseChanged(defaults);
    }

    private string BackupCorruptSettingsFile()
    {
        var timestamp = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        var backupPath = $"{SettingsFilePath}.corrupt.{timestamp}.bak";

        try
        {
            if (File.Exists(SettingsFilePath))
            {
                File.Move(SettingsFilePath, backupPath, overwrite: true);
            }
        }
        catch (IOException ex)
        {
            _logger?.LogError(ex, "Failed to move corrupt settings file to backup path {BackupPath}.", backupPath);
        }

        return backupPath;
    }

    private static async Task WriteAtomicAsync(string targetPath, AppSettings settings, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = targetPath + ".tmp";
        var payload = JsonSerializer.SerializeToUtf8Bytes(settings, SerializerOptions);

        await using (var stream = new FileStream(
            tempPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 16384,
            useAsync: true))
        {
            await stream.WriteAsync(payload, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }

        if (File.Exists(targetPath))
        {
            try
            {
                File.Replace(tempPath, targetPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            catch (Exception ex) when (ex is IOException or PlatformNotSupportedException or UnauthorizedAccessException)
            {
                File.Move(tempPath, targetPath, overwrite: true);
            }
        }
        else
        {
            File.Move(tempPath, targetPath, overwrite: true);
        }
    }

    private static AppSettings Normalize(AppSettings candidate)
    {
        var defaults = new AppSettings();
        return candidate with
        {
            ProfileName = string.IsNullOrWhiteSpace(candidate.ProfileName) ? defaults.ProfileName : candidate.ProfileName,
            Language = string.IsNullOrWhiteSpace(candidate.Language) ? defaults.Language : candidate.Language,
            MonitorProfiles = candidate.MonitorProfiles is null
                ? new Dictionary<string, MonitorProfile>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, MonitorProfile>(candidate.MonitorProfiles, StringComparer.OrdinalIgnoreCase),
            EnabledTabs = candidate.EnabledTabs is { Count: > 0 } ? [.. candidate.EnabledTabs] : [.. defaults.EnabledTabs],
            DisabledWidgets = candidate.DisabledWidgets is null ? [] : [.. candidate.DisabledWidgets],
            ApprovedPluginIds = candidate.ApprovedPluginIds is null ? [] : [.. candidate.ApprovedPluginIds],
            Privacy = candidate.Privacy ?? new PrivacyNetworkSettings(),
            Clipboard = candidate.Clipboard is null
                ? new ClipboardSettings()
                : candidate.Clipboard with
                {
                    ExcludedProcesses = candidate.Clipboard.ExcludedProcesses is null
                        ? [.. new ClipboardSettings().ExcludedProcesses]
                        : [.. candidate.Clipboard.ExcludedProcesses]
                },
            FileShelf = candidate.FileShelf ?? new FileShelfSettings(),
            Productivity = candidate.Productivity ?? new ProductivitySettings(),
            Hotkeys = candidate.Hotkeys ?? new HotkeySettings()
        };
    }

    private void RaiseChanged(AppSettings settings)
    {
        try
        {
            Changed?.Invoke(this, settings);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Subscriber faulted while handling settings Changed event.");
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
    }
}
