// SPDX-License-Identifier: MPL-2.0
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Plugins;

/// <summary>
/// Discovers, statically scans, loads, isolates, and supervises third-party plugins under
/// <c>%LocalAppData%\OpenNotch\Plugins\*\plugin.json</c> with constant-time SHA-256 package verification,
/// host-allowlisted network proxy, traversal-safe storage, collectible ALC unloading, and a 3-faults/60s circuit breaker.
/// </summary>
public sealed partial class PluginManager : IPluginManager
{
    private const int SupportedSchemaVersion = 1;
    private const int CircuitBreakerFailureThreshold = 3;
    private static readonly TimeSpan CircuitBreakerWindow = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PluginCallTimeout = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly ISettingsStore _settingsStore;
    private readonly IEventBus _eventBus;
    private readonly INetworkPolicyGateway _networkGateway;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<PluginManager> _logger;

    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private readonly Lock _stateGate = new();
    private readonly Dictionary<string, ManagedPluginRecord> _plugins = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public PluginManager(
        ISettingsStore settingsStore,
        IEventBus eventBus,
        INetworkPolicyGateway networkGateway,
        ILoggerFactory loggerFactory,
        string? pluginsDirectory = null)
    {
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        _networkGateway = networkGateway ?? throw new ArgumentNullException(nameof(networkGateway));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = loggerFactory.CreateLogger<PluginManager>();

        PluginsDirectory = string.IsNullOrWhiteSpace(pluginsDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenNotch", "Plugins")
            : Path.GetFullPath(pluginsDirectory);
    }

    public string PluginsDirectory { get; }

    public IReadOnlyList<LoadedPluginInfo> DiscoveredPlugins
    {
        get
        {
            lock (_stateGate)
            {
                return _plugins.Values
                    .Select(p => p.ToInfo())
                    .OrderBy(p => p.Manifest.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }
    }

    public IReadOnlyList<IDeclarativePluginWidget> ActivePluginWidgets
    {
        get
        {
            lock (_stateGate)
            {
                return _plugins.Values
                    .Where(p => p.IsEnabled && !p.IsFaulted)
                    .SelectMany(p => p.GuardedWidgets)
                    .ToList();
            }
        }
    }

    public event EventHandler? PluginsChanged;

    public async Task DiscoverAndLoadApprovedAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _lifecycleLock.WaitAsync(cancellationToken);
        try
        {
            if (!Directory.Exists(PluginsDirectory))
            {
                return;
            }

            var approved = _settingsStore.Current.ApprovedPluginIds
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var pluginDir in Directory.EnumerateDirectories(PluginsDirectory))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var manifestPath = Path.Combine(pluginDir, "plugin.json");
                if (!File.Exists(manifestPath))
                {
                    continue;
                }

                var discovered = await TryDiscoverPluginAsync(pluginDir, manifestPath, cancellationToken);
                if (discovered is null)
                {
                    continue;
                }

                lock (_stateGate)
                {
                    if (!_plugins.ContainsKey(discovered.Manifest.Id))
                    {
                        _plugins[discovered.Manifest.Id] = discovered;
                    }
                }

                if (approved.Contains(discovered.Manifest.Id))
                {
                    await LoadPluginLockedAsync(discovered, cancellationToken);
                }
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }

        PluginsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<bool> EnablePluginAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);

        bool loaded;
        await _lifecycleLock.WaitAsync(cancellationToken);
        try
        {
            ManagedPluginRecord? record;
            lock (_stateGate)
            {
                _plugins.TryGetValue(pluginId, out record);
            }

            if (record is null)
            {
                return false;
            }

            // Reset fault state on explicit user re-enable
            record.ResetFaultState();
            loaded = await LoadPluginLockedAsync(record, cancellationToken);
        }
        finally
        {
            _lifecycleLock.Release();
        }

        if (loaded)
        {
            await _settingsStore.UpdateAsync(settings =>
            {
                if (settings.ApprovedPluginIds.Contains(pluginId, StringComparer.OrdinalIgnoreCase))
                {
                    return settings;
                }

                var updated = settings.ApprovedPluginIds.ToList();
                updated.Add(pluginId);
                return settings with { ApprovedPluginIds = updated };
            }, cancellationToken);
        }

        PluginsChanged?.Invoke(this, EventArgs.Empty);
        return loaded;
    }

    public async Task DisablePluginAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);

        await _lifecycleLock.WaitAsync(cancellationToken);
        try
        {
            ManagedPluginRecord? record;
            lock (_stateGate)
            {
                _plugins.TryGetValue(pluginId, out record);
            }

            if (record is not null)
            {
                await UnloadPluginLockedAsync(record, markFaulted: false, faultMessage: null);
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }

        await _settingsStore.UpdateAsync(settings =>
        {
            var updated = settings.ApprovedPluginIds
                .Where(id => !string.Equals(id, pluginId, StringComparison.OrdinalIgnoreCase))
                .ToList();
            return settings with { ApprovedPluginIds = updated };
        }, cancellationToken);

        PluginsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Computes the SHA-256 digest of <paramref name="filePath"/> and verifies it in constant time
    /// against <paramref name="expectedSha256Hex"/>.
    /// </summary>
    public async Task<bool> VerifyPackageChecksumAsync(
        string filePath,
        string expectedSha256Hex,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) ||
            string.IsNullOrWhiteSpace(expectedSha256Hex) ||
            !File.Exists(filePath))
        {
            return false;
        }

        var normalizedExpected = expectedSha256Hex.Trim();
        if (normalizedExpected.Length != 64)
        {
            return false;
        }

        byte[] expectedBytes;
        try
        {
            expectedBytes = Convert.FromHexString(normalizedExpected);
        }
        catch (FormatException)
        {
            return false;
        }

        if (expectedBytes.Length != 32)
        {
            return false;
        }

        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var actualBytes = await SHA256.HashDataAsync(stream, cancellationToken);

        return CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _lifecycleLock.WaitAsync();
        try
        {
            List<ManagedPluginRecord> all;
            lock (_stateGate)
            {
                all = _plugins.Values.ToList();
            }

            foreach (var record in all)
            {
                await UnloadPluginLockedAsync(record, markFaulted: false, faultMessage: null);
            }
        }
        finally
        {
            _lifecycleLock.Release();
            _lifecycleLock.Dispose();
        }
    }

    private async Task<ManagedPluginRecord?> TryDiscoverPluginAsync(
        string pluginDir,
        string manifestPath,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(manifestPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            var manifest = await JsonSerializer.DeserializeAsync<PluginManifest>(stream, ManifestJsonOptions, cancellationToken);
            if (manifest is null)
            {
                _logger.LogWarning("Rejected empty plugin manifest at '{Path}'.", manifestPath);
                return null;
            }

            if (!ValidateManifest(manifest, pluginDir, out var entryAssemblyPath, out var validationError))
            {
                _logger.LogWarning("Rejected invalid plugin manifest at '{Path}': {Error}", manifestPath, validationError);
                return null;
            }

            // Static metadata scan BEFORE loading the assembly into any ALC
            var warnings = PluginStaticScanner.ScanAssembly(entryAssemblyPath!, manifest.Permissions);
            // Phase 1 loads in-process via collectible ALC; label execution mode honestly (QA-101)
            const string executionMode = "InProcessAlc";

            return new ManagedPluginRecord(manifest, pluginDir, entryAssemblyPath!, executionMode, warnings);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to parse plugin manifest at '{Path}'.", manifestPath);
            return null;
        }
    }

    private static bool ValidateManifest(
        PluginManifest manifest,
        string pluginDir,
        out string? resolvedEntryAssemblyPath,
        out string? error)
    {
        resolvedEntryAssemblyPath = null;
        error = null;

        if (manifest.SchemaVersion != SupportedSchemaVersion)
        {
            error = $"Unsupported manifest schemaVersion '{manifest.SchemaVersion}'. Expected {SupportedSchemaVersion}.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(manifest.Id) || !SafePluginIdRegex().IsMatch(manifest.Id))
        {
            error = "Invalid plugin id (must match [a-zA-Z0-9._-]{2,64}).";
            return false;
        }

        if (string.IsNullOrWhiteSpace(manifest.Name) ||
            string.IsNullOrWhiteSpace(manifest.Version) ||
            string.IsNullOrWhiteSpace(manifest.EntryAssembly) ||
            string.IsNullOrWhiteSpace(manifest.EntryType) ||
            string.IsNullOrWhiteSpace(manifest.SdkVersion))
        {
            error = "Required manifest fields (name, version, sdkVersion, entryAssembly, entryType) must be populated.";
            return false;
        }

        if (!IsSdkVersionCompatible(manifest.SdkVersion))
        {
            error = $"Incompatible sdkVersion '{manifest.SdkVersion}'.";
            return false;
        }

        // Prevent path traversal via entryAssembly
        var fullPluginDir = Path.GetFullPath(pluginDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        var candidateAssembly = Path.GetFullPath(Path.Combine(pluginDir, manifest.EntryAssembly));
        if (!candidateAssembly.StartsWith(fullPluginDir, StringComparison.OrdinalIgnoreCase) ||
            !candidateAssembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            error = $"entryAssembly '{manifest.EntryAssembly}' escapes plugin directory or is not a .dll.";
            return false;
        }

        if (!File.Exists(candidateAssembly))
        {
            error = $"entryAssembly '{manifest.EntryAssembly}' does not exist.";
            return false;
        }

        resolvedEntryAssemblyPath = candidateAssembly;
        return true;
    }

    private static bool IsSdkVersionCompatible(string declaredSdkVersion)
    {
        var normalized = declaredSdkVersion.Trim().TrimStart('^', '~', 'v', 'V');
        var dashIdx = normalized.IndexOf('-');
        if (dashIdx > 0)
        {
            normalized = normalized[..dashIdx];
        }

        if (!Version.TryParse(normalized, out var declared))
        {
            return false;
        }

        var hostSdkVersion = typeof(IOpenNotchPlugin).Assembly.GetName().Version ?? new Version(0, 1, 0);
        // Same major version and not newer than host minor (for 0.x pre-1.0, require matching major & minor <= host minor)
        if (declared.Major != hostSdkVersion.Major)
        {
            return false;
        }

        if (hostSdkVersion.Major == 0)
        {
            return declared.Minor == hostSdkVersion.Minor;
        }

        return declared.Minor <= hostSdkVersion.Minor;
    }

    private async Task<bool> LoadPluginLockedAsync(ManagedPluginRecord record, CancellationToken cancellationToken)
    {
        if (record.IsEnabled && !record.IsFaulted)
        {
            return true;
        }

        PluginLoadContext? alc = null;
        IOpenNotchPlugin? pluginInstance = null;

        try
        {
            alc = new PluginLoadContext(record.Manifest.Id, record.EntryAssemblyPath);
            var assembly = alc.LoadFromAssemblyPath(record.EntryAssemblyPath);
            var entryType = assembly.GetType(record.Manifest.EntryType, throwOnError: false, ignoreCase: false);

            if (entryType is null || !typeof(IOpenNotchPlugin).IsAssignableFrom(entryType))
            {
                throw new InvalidOperationException(
                    $"EntryType '{record.Manifest.EntryType}' was not found or does not implement IOpenNotchPlugin.");
            }

            pluginInstance = Activator.CreateInstance(entryType) as IOpenNotchPlugin
                ?? throw new InvalidOperationException($"Failed to instantiate plugin type '{record.Manifest.EntryType}'.");

            var context = BuildScopedContext(record);

            // Register declared plugin network hosts with INetworkPolicyGateway (QA-102)
            var declaredHosts = ExtractAllowedHosts(record.Manifest.Permissions);
            if (declaredHosts.Count > 0)
            {
                _networkGateway.RegisterPluginAllowedHosts(record.Manifest.Id, declaredHosts);
            }

            using var initTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            initTimeoutCts.CancelAfter(PluginCallTimeout);
            await pluginInstance.InitializeAsync(context, initTimeoutCts.Token);

            var rawWidgets = pluginInstance.CreateWidgets() ?? [];
            var guardedWidgets = new List<IDeclarativePluginWidget>(rawWidgets.Count);

            foreach (var widget in rawWidgets)
            {
                var guarded = new CircuitBreakerWidgetWrapper(
                    record,
                    widget,
                    PluginCallTimeout,
                    OnPluginCircuitTripped);

                using var actTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                actTimeoutCts.CancelAfter(PluginCallTimeout);
                await guarded.ActivateAsync(context, actTimeoutCts.Token);
                guardedWidgets.Add(guarded);
            }

            lock (_stateGate)
            {
                record.LoadContext = alc;
                record.Instance = pluginInstance;
                record.GuardedWidgets = guardedWidgets;
                record.IsEnabled = true;
                record.IsFaulted = false;
                record.FaultMessage = null;
            }

            _logger.LogInformation("Loaded plugin '{PluginId}' v{Version} ({WidgetCount} widget(s)).",
                record.Manifest.Id, record.Manifest.Version, guardedWidgets.Count);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Failed to load plugin '{PluginId}'.", record.Manifest.Id);

            if (pluginInstance is not null)
            {
                try { await pluginInstance.DisposeAsync(); } catch { /* ignore */ }
            }

            alc?.Unload();

            lock (_stateGate)
            {
                record.IsEnabled = false;
                record.IsFaulted = true;
                record.FaultMessage = ex.Message;
                record.GuardedWidgets = [];
            }

            return false;
        }
    }

    private static List<string> ExtractAllowedHosts(IReadOnlyList<string>? permissions)
    {
        return (permissions ?? [])
            .Where(p => p.StartsWith("network.hosts:", StringComparison.OrdinalIgnoreCase))
            .Select(p => p["network.hosts:".Length..].Trim())
            .Where(h => h.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task UnloadPluginLockedAsync(ManagedPluginRecord record, bool markFaulted, string? faultMessage)
    {
        List<IDeclarativePluginWidget> widgets;
        IOpenNotchPlugin? instance;
        PluginLoadContext? alc;

        _networkGateway.UnregisterPluginAllowedHosts(record.Manifest.Id);

        lock (_stateGate)
        {
            widgets = record.GuardedWidgets.ToList();
            instance = record.Instance;
            alc = record.LoadContext;

            record.GuardedWidgets = [];
            record.Instance = null;
            record.LoadContext = null;
            record.IsEnabled = false;

            if (markFaulted)
            {
                record.IsFaulted = true;
                record.FaultMessage = faultMessage;
            }
        }

        foreach (var widget in widgets)
        {
            try { await widget.DeactivateAsync(CancellationToken.None); } catch { /* isolated */ }
            try { await widget.DisposeAsync(); } catch { /* isolated */ }
        }

        if (instance is not null)
        {
            try { await instance.DisposeAsync(); } catch { /* isolated */ }
        }

        alc?.Unload();
    }

    private void OnPluginCircuitTripped(ManagedPluginRecord record, string reason)
    {
        _logger.LogError(
            "Circuit breaker tripped for plugin '{PluginId}' ({Threshold} faults in {Window}s): {Reason}. Disabling plugin.",
            record.Manifest.Id,
            CircuitBreakerFailureThreshold,
            CircuitBreakerWindow.TotalSeconds,
            reason);

        lock (_stateGate)
        {
            record.IsFaulted = true;
            record.FaultMessage = reason;
            record.IsEnabled = false;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await _lifecycleLock.WaitAsync();
                try
                {
                    await UnloadPluginLockedAsync(record, markFaulted: true, faultMessage: reason);
                }
                finally
                {
                    _lifecycleLock.Release();
                }

                PluginsChanged?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Error while unloading faulted plugin '{PluginId}'.", record.Manifest.Id);
            }
        });
    }

    private ScopedPluginContext BuildScopedContext(ManagedPluginRecord record)
    {
        var grantedPermissions = (record.Manifest.Permissions ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var allowedHosts = grantedPermissions
            .Where(p => p.StartsWith("network.hosts:", StringComparison.OrdinalIgnoreCase))
            .Select(p => p["network.hosts:".Length..].Trim())
            .Where(h => !string.IsNullOrWhiteSpace(h) && !h.Contains('*', StringComparison.Ordinal))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        IPluginNetworkClient? networkClient = allowedHosts.Count > 0
            ? new ScopedPluginNetworkClient(record.Manifest.Id, allowedHosts, _networkGateway)
            : null;

        var dataDirectory = Path.Combine(record.PluginDirectory, "data");
        var storage = new ConfinedPluginStorage(dataDirectory);
        var logger = _loggerFactory.CreateLogger($"Plugin.{record.Manifest.Id}");

        return new ScopedPluginContext(
            record.Manifest.Id,
            _eventBus,
            logger,
            storage,
            networkClient,
            grantedPermissions);
    }

    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9._-]{1,63}$", RegexOptions.Compiled)]
    private static partial Regex SafePluginIdRegex();

    private sealed class ManagedPluginRecord(
        PluginManifest manifest,
        string pluginDirectory,
        string entryAssemblyPath,
        string executionMode,
        IReadOnlyList<string> staticScanWarnings)
    {
        private readonly Lock _faultGate = new();
        private readonly Queue<DateTimeOffset> _recentFaults = new();

        public PluginManifest Manifest { get; } = manifest;
        public string PluginDirectory { get; } = pluginDirectory;
        public string EntryAssemblyPath { get; } = entryAssemblyPath;
        public string ExecutionMode { get; } = executionMode;
        public IReadOnlyList<string> StaticScanWarnings { get; } = staticScanWarnings;

        public bool IsEnabled { get; set; }
        public bool IsFaulted { get; set; }
        public string? FaultMessage { get; set; }
        public PluginLoadContext? LoadContext { get; set; }
        public IOpenNotchPlugin? Instance { get; set; }
        public List<IDeclarativePluginWidget> GuardedWidgets { get; set; } = [];

        public bool RecordFailureAndCheckTripped(DateTimeOffset nowUtc)
        {
            lock (_faultGate)
            {
                while (_recentFaults.Count > 0 && nowUtc - _recentFaults.Peek() > CircuitBreakerWindow)
                {
                    _recentFaults.Dequeue();
                }

                _recentFaults.Enqueue(nowUtc);
                return _recentFaults.Count >= CircuitBreakerFailureThreshold;
            }
        }

        public void ResetFaultState()
        {
            lock (_faultGate)
            {
                _recentFaults.Clear();
            }

            IsFaulted = false;
            FaultMessage = null;
        }

        public LoadedPluginInfo ToInfo() =>
            new(Manifest, IsEnabled, IsFaulted, FaultMessage, ExecutionMode, StaticScanWarnings);
    }

    private sealed class ScopedPluginContext(
        string pluginId,
        IEventBus eventBus,
        ILogger logger,
        IPluginStorage storage,
        IPluginNetworkClient? networkClient,
        IReadOnlySet<string> grantedPermissions) : IOpenNotchPluginContext
    {
        public string PluginId { get; } = pluginId;
        public IEventBus EventBus { get; } = eventBus;
        public ILogger Logger { get; } = logger;
        public IPluginStorage Storage { get; } = storage;
        public IPluginNetworkClient? NetworkClient { get; } = networkClient;
        public IReadOnlySet<string> GrantedPermissions { get; } = grantedPermissions;
    }

    /// <summary>
    /// Plugin network client strictly constrained to declared <c>network.hosts:&lt;host&gt;</c>
    /// permissions and routed exclusively through <see cref="INetworkPolicyGateway"/>.
    /// </summary>
    private sealed class ScopedPluginNetworkClient(
        string pluginId,
        HashSet<string> allowedHosts,
        INetworkPolicyGateway gateway) : IPluginNetworkClient
    {
        public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            if (request.RequestUri is null || !request.RequestUri.IsAbsoluteUri)
            {
                throw new InvalidOperationException("Plugin network requests must use an absolute URI.");
            }

            var uri = request.RequestUri;
            var isHttps = uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
            var isLoopbackHttp = uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && uri.IsLoopback;
            if (!isHttps && !isLoopbackHttp)
            {
                throw new UnauthorizedAccessException($"Plugin '{pluginId}' blocked from using insecure scheme '{uri.Scheme}'.");
            }

            if (!allowedHosts.Contains(uri.Host))
            {
                throw new UnauthorizedAccessException(
                    $"Plugin '{pluginId}' is not permitted to contact host '{uri.Host}'. Declare 'network.hosts:{uri.Host}' in plugin.json.");
            }

            return gateway.SendAsync(NetworkCapability.PluginRequest, $"plugin:{pluginId}", request, cancellationToken);
        }
    }

    /// <summary>
    /// Per-plugin file storage strictly confined to <c>Plugins/&lt;id&gt;/data/</c>
    /// with full path-traversal and reparse-point defenses.
    /// </summary>
    private sealed class ConfinedPluginStorage(string pluginDataDirectory) : IPluginStorage
    {
        private readonly string _rootWithSep =
            Path.GetFullPath(pluginDataDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        public string PluginDataDirectory { get; } = Path.GetFullPath(pluginDataDirectory);

        public async Task<string?> ReadTextAsync(string relativePath, CancellationToken cancellationToken = default)
        {
            var fullPath = ResolveConfinedPath(relativePath);
            if (!File.Exists(fullPath))
            {
                return null;
            }

            EnsureNoReparsePoint(fullPath);
            return await File.ReadAllTextAsync(fullPath, cancellationToken);
        }

        public async Task WriteTextAsync(string relativePath, string content, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(content);

            var fullPath = ResolveConfinedPath(relativePath);
            var dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
                EnsureNoReparsePoint(dir);
            }

            var tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllTextAsync(tempPath, content, cancellationToken);
            File.Move(tempPath, fullPath, overwrite: true);
        }

        private string ResolveConfinedPath(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                throw new ArgumentException("Storage relative path cannot be empty.", nameof(relativePath));
            }

            var trimmed = relativePath.Trim();
            if (trimmed.Contains('\0') ||
                Path.IsPathRooted(trimmed) ||
                trimmed.StartsWith(@"\\", StringComparison.Ordinal) ||
                trimmed.StartsWith("//", StringComparison.Ordinal) ||
                trimmed.Contains(':', StringComparison.Ordinal))
            {
                throw new UnauthorizedAccessException($"Invalid plugin storage path: '{relativePath}'.");
            }

            var segments = trimmed.Split(['\\', '/'], StringSplitOptions.None);
            if (segments.Any(s => s is ".." or "."))
            {
                throw new UnauthorizedAccessException($"Path traversal detected in plugin storage path: '{relativePath}'.");
            }

            var combined = Path.GetFullPath(Path.Combine(PluginDataDirectory, trimmed));
            if (!combined.StartsWith(_rootWithSep, StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException($"Plugin storage path escapes sandbox: '{relativePath}'.");
            }

            return combined;
        }

        private static void EnsureNoReparsePoint(string path)
        {
            if ((File.Exists(path) || Directory.Exists(path)) &&
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                throw new UnauthorizedAccessException("Reparse points are forbidden inside plugin storage.");
            }
        }
    }

    /// <summary>
    /// Fault-isolating widget wrapper enforcing call timeouts and a 3-faults-in-60s circuit breaker.
    /// </summary>
    private sealed class CircuitBreakerWidgetWrapper : IDeclarativePluginWidget
    {
        private readonly ManagedPluginRecord _record;
        private readonly IDeclarativePluginWidget _inner;
        private readonly TimeSpan _timeout;
        private readonly Action<ManagedPluginRecord, string> _onTripped;

        public CircuitBreakerWidgetWrapper(
            ManagedPluginRecord record,
            IDeclarativePluginWidget inner,
            TimeSpan timeout,
            Action<ManagedPluginRecord, string> onTripped)
        {
            _record = record;
            _inner = inner;
            _timeout = timeout;
            _onTripped = onTripped;
            _inner.PresentationInvalidated += OnInnerPresentationInvalidated;
        }

        public IWidgetDescriptor Descriptor => _inner.Descriptor;

        public event EventHandler? PresentationInvalidated;

        public IWidgetViewModel CreateViewModel(WidgetRegion region) =>
            _inner.CreateViewModel(region);

        public async ValueTask ActivateAsync(IOpenNotchPluginContext context, CancellationToken cancellationToken = default)
        {
            if (_record.IsFaulted)
            {
                return;
            }

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(_timeout);
                await _inner.ActivateAsync(context, cts.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                HandleFault("ActivateAsync", ex);
            }
        }

        public async ValueTask DeactivateAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(_timeout);
                await _inner.DeactivateAsync(cts.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                HandleFault("DeactivateAsync", ex);
            }
        }

        public WidgetPresentationModel BuildPresentation(WidgetRegion region)
        {
            if (_record.IsFaulted)
            {
                return BuildFallbackPresentation(region);
            }

            try
            {
                return _inner.BuildPresentation(region);
            }
            catch (Exception ex)
            {
                HandleFault("BuildPresentation", ex);
                return BuildFallbackPresentation(region);
            }
        }

        public async ValueTask InvokeActionAsync(
            string actionId,
            IReadOnlyDictionary<string, string>? args,
            CancellationToken cancellationToken = default)
        {
            if (_record.IsFaulted)
            {
                return;
            }

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(_timeout);
                await _inner.InvokeActionAsync(actionId, args, cts.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                HandleFault($"InvokeActionAsync({actionId})", ex);
            }
        }

        public async ValueTask DisposeAsync()
        {
            _inner.PresentationInvalidated -= OnInnerPresentationInvalidated;
            try
            {
                await _inner.DisposeAsync();
            }
            catch
            {
                // Isolate disposal failures
            }
        }

        private void OnInnerPresentationInvalidated(object? sender, EventArgs e)
        {
            if (!_record.IsFaulted)
            {
                PresentationInvalidated?.Invoke(this, e);
            }
        }

        private void HandleFault(string operation, Exception ex)
        {
            if (_record.RecordFailureAndCheckTripped(DateTimeOffset.UtcNow))
            {
                _onTripped(_record, $"{operation} failed repeatedly: {ex.Message}");
            }
        }

        private WidgetPresentationModel BuildFallbackPresentation(WidgetRegion region) =>
            new(
                WidgetId: Descriptor.WidgetId,
                Region: region,
                Title: Descriptor.DisplayName,
                IsActive: false,
                Nodes:
                [
                    new PluginCardNode(
                        Kind: PluginNodeKind.Badge,
                        Text: "Plugin desactivado por errores",
                        AccentHex: "#EF4444")
                ],
                StatusAccentHex: "#EF4444",
                UpdatedAtUtc: DateTimeOffset.UtcNow);
    }
}
