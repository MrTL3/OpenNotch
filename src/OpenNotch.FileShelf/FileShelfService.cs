// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.FileShelf;

/// <summary>
/// Headless File Shelf service supporting ReferenceOnly (default) and optional TempCopy modes,
/// enforcing V-08 path validation (no UNC/Net-NTLMv2 leaks, no traversal, no reparse points),
/// TempShelf quota/TTL enforcement, atomic metadata persistence, and non-blocking thumbnail loading.
/// </summary>
public sealed class FileShelfService : IFileShelfService
{
    private const int ThumbnailTargetPx = 96;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private static readonly char[] PathSeparators = ['\\', '/'];

    private readonly ISettingsStore _settingsStore;
    private readonly ISystemIntegrationProvider? _systemIntegration;
    private readonly ILogger<FileShelfService> _logger;
    private readonly string _baseDataDirectory;
    private readonly string _tempShelfDirectory;
    private readonly string _metadataFilePath;

    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private readonly Lock _itemsGate = new();
    private readonly List<ShelfItem> _items = [];
    private readonly CancellationTokenSource _lifecycleCts = new();
    private bool _disposed;

    public FileShelfService(
        ISettingsStore settingsStore,
        ILogger<FileShelfService> logger,
        ISystemIntegrationProvider? systemIntegration = null,
        string? baseDataDirectory = null)
    {
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _systemIntegration = systemIntegration;

        _baseDataDirectory = string.IsNullOrWhiteSpace(baseDataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenNotch")
            : Path.GetFullPath(baseDataDirectory);

        _tempShelfDirectory = Path.Combine(_baseDataDirectory, "TempShelf");
        _metadataFilePath = Path.Combine(_baseDataDirectory, "file_shelf.json");
    }

    public string TempShelfDirectory => _tempShelfDirectory;

    public IReadOnlyList<ShelfItem> Items
    {
        get
        {
            lock (_itemsGate)
            {
                return _items.ToList();
            }
        }
    }

    public event EventHandler? ItemsChanged;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _ioLock.WaitAsync(cancellationToken);
        List<ShelfItem> loadedItems = [];
        try
        {
            if (File.Exists(_metadataFilePath))
            {
                await using var stream = new FileStream(_metadataFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
                var dtos = await JsonSerializer.DeserializeAsync<List<PersistedShelfItemDto>>(stream, JsonOptions, cancellationToken);
                if (dtos is not null)
                {
                    foreach (var dto in dtos)
                    {
                        if (!ValidateSafePath(dto.FilePath, out var reason))
                        {
                            _logger.LogWarning("Skipped persisted shelf item '{Path}': {Reason}", dto.FilePath, reason);
                            continue;
                        }

                        if (dto.StorageMode == ShelfStorageMode.TempCopy && !IsStrictlyInsideTempShelf(dto.FilePath))
                        {
                            _logger.LogWarning("Skipped TempCopy shelf item outside TempShelf directory: '{Path}'", dto.FilePath);
                            continue;
                        }

                        var exists = File.Exists(dto.FilePath) || Directory.Exists(dto.FilePath);
                        loadedItems.Add(new ShelfItem(
                            Id: dto.Id,
                            DisplayName: dto.DisplayName,
                            FilePath: dto.FilePath,
                            Extension: dto.Extension,
                            SizeBytes: dto.SizeBytes,
                            StorageMode: dto.StorageMode,
                            AddedUtc: dto.AddedUtc,
                            ExpiresUtc: dto.ExpiresUtc,
                            ExistsOnDisk: exists,
                            Thumbnail: null));
                    }
                }
            }

            lock (_itemsGate)
            {
                _items.Clear();
                _items.AddRange(loadedItems);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to load persisted file shelf metadata.");
        }
        finally
        {
            _ioLock.Release();
        }

        await CleanupExpiredAsync(cancellationToken);
        RaiseItemsChanged();

        foreach (var item in Items)
        {
            if (item.ExistsOnDisk)
            {
                QueueThumbnailLoad(item.Id, item.FilePath);
            }
        }
    }

    public async Task<IReadOnlyList<ShelfItem>> AddPathsAsync(
        IEnumerable<string> paths,
        ShelfStorageMode? overrideMode = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(paths);

        var settings = _settingsStore.Current.FileShelf;
        var mode = overrideMode ?? (settings.DefaultCopyToTempShelf ? ShelfStorageMode.TempCopy : ShelfStorageMode.ReferenceOnly);
        var added = new List<ShelfItem>();

        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            var maxQuotaBytes = Math.Max(1, settings.TempShelfMaxMegabytes) * 1024L * 1024L;
            var ttl = TimeSpan.FromHours(Math.Max(1, settings.TempShelfTtlHours));

            foreach (var rawPath in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!ValidateSafePath(rawPath, out var rejectionReason))
                {
                    _logger.LogWarning("Rejected unsafe shelf path '{Path}': {Reason}", rawPath, rejectionReason);
                    continue;
                }

                var fullSourcePath = Path.GetFullPath(rawPath.Trim());
                var isFile = File.Exists(fullSourcePath);
                var isDirectory = !isFile && Directory.Exists(fullSourcePath);

                if (!isFile && !isDirectory)
                {
                    _logger.LogDebug("Skipped non-existent shelf path '{Path}'.", fullSourcePath);
                    continue;
                }

                var itemId = Guid.NewGuid();
                var displayName = Path.GetFileName(fullSourcePath.TrimEnd(PathSeparators));
                if (string.IsNullOrWhiteSpace(displayName))
                {
                    displayName = fullSourcePath;
                }

                var extension = isFile ? Path.GetExtension(fullSourcePath) : string.Empty;
                var sizeBytes = isFile ? new FileInfo(fullSourcePath).Length : 0L;
                var targetPath = fullSourcePath;
                var effectiveMode = mode;
                var now = DateTimeOffset.UtcNow;
                DateTimeOffset? expiresUtc = null;

                if (mode == ShelfStorageMode.TempCopy)
                {
                    if (!isFile)
                    {
                        // Directories are never copied recursively into TempShelf; fall back to ReferenceOnly
                        effectiveMode = ShelfStorageMode.ReferenceOnly;
                    }
                    else
                    {
                        Directory.CreateDirectory(_tempShelfDirectory);
                        if (HasReparsePointInPath(_tempShelfDirectory))
                        {
                            _logger.LogWarning("Refused TempCopy because TempShelf directory contains a reparse point.");
                            continue;
                        }

                        var currentTempBytes = CalculateTempShelfBytes();
                        if (currentTempBytes + sizeBytes > maxQuotaBytes)
                        {
                            // Try reclaiming expired entries first
                            RemoveExpiredCore(now);
                            currentTempBytes = CalculateTempShelfBytes();
                        }

                        if (currentTempBytes + sizeBytes > maxQuotaBytes)
                        {
                            _logger.LogWarning(
                                "Skipping TempCopy for '{File}' ({Size} bytes): exceeds TempShelf quota ({QuotaMb} MB).",
                                displayName,
                                sizeBytes,
                                settings.TempShelfMaxMegabytes);
                            continue;
                        }

                        var safeFileName = SanitizeFileName(displayName);
                        var candidatePath = Path.Combine(_tempShelfDirectory, $"{itemId:N}_{safeFileName}");

                        if (!IsStrictlyInsideTempShelf(candidatePath))
                        {
                            _logger.LogWarning("Blocked TempCopy destination outside TempShelf: '{Target}'.", candidatePath);
                            continue;
                        }

                        // Copy using async FileStream to avoid blocking thread pool threads on large files
                        await using (var src = new FileStream(fullSourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
                        await using (var dst = new FileStream(candidatePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                        {
                            await src.CopyToAsync(dst, cancellationToken);
                            await dst.FlushAsync(cancellationToken);
                        }

                        targetPath = candidatePath;
                        expiresUtc = now + ttl;
                    }
                }

                var item = new ShelfItem(
                    Id: itemId,
                    DisplayName: displayName,
                    FilePath: targetPath,
                    Extension: extension,
                    SizeBytes: sizeBytes,
                    StorageMode: effectiveMode,
                    AddedUtc: now,
                    ExpiresUtc: expiresUtc,
                    ExistsOnDisk: true,
                    Thumbnail: null);

                lock (_itemsGate)
                {
                    // Avoid duplicate reference entries for the exact same file path in ReferenceOnly mode
                    if (effectiveMode == ShelfStorageMode.ReferenceOnly)
                    {
                        _items.RemoveAll(existing =>
                            existing.StorageMode == ShelfStorageMode.ReferenceOnly &&
                            string.Equals(existing.FilePath, targetPath, StringComparison.OrdinalIgnoreCase));
                    }

                    _items.Insert(0, item);
                }

                added.Add(item);
            }

            if (added.Count > 0)
            {
                await PersistMetadataCoreAsync(cancellationToken);
            }
        }
        finally
        {
            _ioLock.Release();
        }

        if (added.Count > 0)
        {
            RaiseItemsChanged();
            foreach (var item in added)
            {
                QueueThumbnailLoad(item.Id, item.FilePath);
            }
        }

        return added;
    }

    public async Task RemoveAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        ShelfItem? removed = null;
        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            lock (_itemsGate)
            {
                var idx = _items.FindIndex(i => i.Id == itemId);
                if (idx >= 0)
                {
                    removed = _items[idx];
                    _items.RemoveAt(idx);
                }
            }

            if (removed is not null)
            {
                TryDeleteOwnedTempCopy(removed);
                await PersistMetadataCoreAsync(cancellationToken);
            }
        }
        finally
        {
            _ioLock.Release();
        }

        if (removed is not null)
        {
            RaiseItemsChanged();
        }
    }

    public async Task ClearAllAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        List<ShelfItem> removedItems;
        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            lock (_itemsGate)
            {
                removedItems = _items.ToList();
                _items.Clear();
            }

            foreach (var item in removedItems)
            {
                TryDeleteOwnedTempCopy(item);
            }

            await PersistMetadataCoreAsync(cancellationToken);
        }
        finally
        {
            _ioLock.Release();
        }

        if (removedItems.Count > 0)
        {
            RaiseItemsChanged();
        }
    }

    public async Task CleanupExpiredAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var changed = false;
        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            var now = DateTimeOffset.UtcNow;
            changed = RemoveExpiredCore(now);
            CleanupOrphanedTempFiles(now);

            if (changed)
            {
                await PersistMetadataCoreAsync(cancellationToken);
            }
        }
        finally
        {
            _ioLock.Release();
        }

        if (changed)
        {
            RaiseItemsChanged();
        }
    }

    /// <summary>
    /// Validates a filesystem path against V-08 security invariants:
    /// rejects UNC/Net-NTLMv2 paths, path traversal (".."), non-canonical/relative paths,
    /// Alternate Data Streams, and symlink/junction reparse points on the target or ancestors.
    /// </summary>
    public bool ValidateSafePath(string path, out string? rejectionReason)
    {
        rejectionReason = null;

        if (string.IsNullOrWhiteSpace(path))
        {
            rejectionReason = "Path is empty.";
            return false;
        }

        var trimmed = path.Trim();

        if (trimmed.Contains('\0'))
        {
            rejectionReason = "Path contains null characters.";
            return false;
        }

        // Reject UNC paths, device namespaces, and file URIs before any OS I/O (blocks Net-NTLMv2 leaks)
        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal) ||
            trimmed.StartsWith("//", StringComparison.Ordinal) ||
            trimmed.Contains(@"\UNC\", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            rejectionReason = "UNC and network paths are blocked to prevent credential leaks.";
            return false;
        }

        // Reject relative / non-fully-qualified paths
        if (!Path.IsPathFullyQualified(trimmed))
        {
            rejectionReason = "Only fully qualified local paths are allowed.";
            return false;
        }

        // Reject Alternate Data Streams (any ':' beyond drive letter position 1)
        if (trimmed.IndexOf(':', 2) >= 0)
        {
            rejectionReason = "Alternate data stream syntax is not allowed.";
            return false;
        }

        // Reject explicit traversal or non-canonical relative segments (".." or ".")
        var segments = trimmed.Split(PathSeparators, StringSplitOptions.None);
        foreach (var segment in segments)
        {
            if (segment is ".." or ".")
            {
                rejectionReason = "Path traversal segments are not allowed.";
                return false;
            }
        }

        string canonical;
        try
        {
            canonical = Path.GetFullPath(trimmed);
        }
        catch (Exception)
        {
            rejectionReason = "Path could not be canonicalized.";
            return false;
        }

        // Double-check canonical form is not UNC and matches normalized input
        if (canonical.StartsWith(@"\\", StringComparison.Ordinal) ||
            canonical.StartsWith("//", StringComparison.Ordinal))
        {
            rejectionReason = "Canonicalized path resolved to a UNC target.";
            return false;
        }

        var normalizedInput = trimmed.Replace('/', Path.DirectorySeparatorChar);
        var trimmedInput = normalizedInput.Length > 3 ? normalizedInput.TrimEnd(Path.DirectorySeparatorChar) : normalizedInput;
        var trimmedCanonical = canonical.Length > 3 ? canonical.TrimEnd(Path.DirectorySeparatorChar) : canonical;

        if (!string.Equals(trimmedInput, trimmedCanonical, StringComparison.OrdinalIgnoreCase))
        {
            rejectionReason = "Path is not in canonical form.";
            return false;
        }

        // Reject reparse points (symlinks/junctions) on the target and ancestor directories
        if (HasReparsePointInPath(canonical))
        {
            rejectionReason = "Symbolic links and directory junctions (ReparsePoint) are not allowed.";
            return false;
        }

        return true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _lifecycleCts.CancelAsync();

        try
        {
            if (_settingsStore.Current.FileShelf.ClearTempShelfOnExit)
            {
                await _ioLock.WaitAsync();
                try
                {
                    List<ShelfItem> tempItems;
                    lock (_itemsGate)
                    {
                        tempItems = _items.Where(i => i.StorageMode == ShelfStorageMode.TempCopy).ToList();
                        _items.RemoveAll(i => i.StorageMode == ShelfStorageMode.TempCopy);
                    }

                    foreach (var item in tempItems)
                    {
                        TryDeleteOwnedTempCopy(item);
                    }

                    if (tempItems.Count > 0)
                    {
                        await PersistMetadataCoreAsync(CancellationToken.None);
                    }
                }
                finally
                {
                    _ioLock.Release();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Error while cleaning up TempShelf on exit.");
        }
        finally
        {
            _lifecycleCts.Dispose();
            _ioLock.Dispose();
        }
    }

    private bool RemoveExpiredCore(DateTimeOffset now)
    {
        List<ShelfItem> expired;
        lock (_itemsGate)
        {
            expired = _items.Where(i => i.ExpiresUtc is { } exp && exp <= now).ToList();
            if (expired.Count == 0)
            {
                return false;
            }

            var expiredIds = expired.Select(i => i.Id).ToHashSet();
            _items.RemoveAll(i => expiredIds.Contains(i.Id));
        }

        foreach (var item in expired)
        {
            TryDeleteOwnedTempCopy(item);
        }

        return true;
    }

    private void CleanupOrphanedTempFiles(DateTimeOffset now)
    {
        try
        {
            if (!Directory.Exists(_tempShelfDirectory) || HasReparsePointInPath(_tempShelfDirectory))
            {
                return;
            }

            var ttl = TimeSpan.FromHours(Math.Max(1, _settingsStore.Current.FileShelf.TempShelfTtlHours));
            HashSet<string> trackedPaths;
            lock (_itemsGate)
            {
                trackedPaths = _items
                    .Where(i => i.StorageMode == ShelfStorageMode.TempCopy)
                    .Select(i => Path.GetFullPath(i.FilePath))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
            }

            foreach (var file in Directory.EnumerateFiles(_tempShelfDirectory))
            {
                var full = Path.GetFullPath(file);
                if (trackedPaths.Contains(full))
                {
                    continue;
                }

                var info = new FileInfo(full);
                if (now - info.LastWriteTimeUtc >= ttl)
                {
                    TryDeleteTempFileStrict(full);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to sweep orphaned TempShelf files.");
        }
    }

    private void TryDeleteOwnedTempCopy(ShelfItem item)
    {
        // CRITICAL INVARIANT: Never delete user's original files (ReferenceOnly)
        if (item.StorageMode != ShelfStorageMode.TempCopy)
        {
            return;
        }

        TryDeleteTempFileStrict(item.FilePath);
    }

    private void TryDeleteTempFileStrict(string filePath)
    {
        try
        {
            if (!IsStrictlyInsideTempShelf(filePath))
            {
                _logger.LogWarning("Blocked deletion attempt outside TempShelf: '{Path}'.", filePath);
                return;
            }

            if (!File.Exists(filePath))
            {
                return;
            }

            if (HasReparsePointInPath(filePath))
            {
                _logger.LogWarning("Blocked deletion of reparse point inside TempShelf: '{Path}'.", filePath);
                return;
            }

            File.Delete(filePath);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to delete TempShelf file '{Path}'.", filePath);
        }
    }

    private bool IsStrictlyInsideTempShelf(string targetPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            return false;
        }

        try
        {
            var tempRoot = Path.GetFullPath(_tempShelfDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            var fullTarget = Path.GetFullPath(targetPath);

            return fullTarget.Length > tempRoot.Length &&
                   fullTarget.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool HasReparsePointInPath(string fullPath)
    {
        try
        {
            if (File.Exists(fullPath) || Directory.Exists(fullPath))
            {
                var attrs = File.GetAttributes(fullPath);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                {
                    return true;
                }
            }

            var root = Path.GetPathRoot(fullPath);
            var current = Path.GetDirectoryName(fullPath);
            while (!string.IsNullOrEmpty(current) &&
                   !string.Equals(current, root, StringComparison.OrdinalIgnoreCase))
            {
                if (Directory.Exists(current))
                {
                    var dirAttrs = File.GetAttributes(current);
                    if ((dirAttrs & FileAttributes.ReparsePoint) != 0)
                    {
                        return true;
                    }
                }

                var parent = Path.GetDirectoryName(current);
                if (string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                current = parent;
            }

            return false;
        }
        catch
        {
            // Fail closed if attributes cannot be inspected safely
            return true;
        }
    }

    private long CalculateTempShelfBytes()
    {
        if (!Directory.Exists(_tempShelfDirectory))
        {
            return 0;
        }

        long total = 0;
        foreach (var file in Directory.EnumerateFiles(_tempShelfDirectory))
        {
            try
            {
                total += new FileInfo(file).Length;
            }
            catch
            {
                // Ignore transient locked/deleted files
            }
        }

        return total;
    }

    private static string SanitizeFileName(string fileName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(fileName.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        cleaned = cleaned.Replace("..", "_", StringComparison.Ordinal).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "file" : cleaned;
    }

    private async Task PersistMetadataCoreAsync(CancellationToken cancellationToken)
    {
        try
        {
            Directory.CreateDirectory(_baseDataDirectory);

            List<PersistedShelfItemDto> snapshot;
            lock (_itemsGate)
            {
                snapshot = _items.Select(i => new PersistedShelfItemDto(
                    i.Id,
                    i.DisplayName,
                    i.FilePath,
                    i.Extension,
                    i.SizeBytes,
                    i.StorageMode,
                    i.AddedUtc,
                    i.ExpiresUtc)).ToList();
            }

            var tempPath = $"{_metadataFilePath}.{Guid.NewGuid():N}.tmp";
            await using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, snapshot, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, _metadataFilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to persist file shelf metadata.");
        }
    }

    private void QueueThumbnailLoad(Guid itemId, string filePath)
    {
        if (_systemIntegration is null || _disposed)
        {
            return;
        }

        var token = _lifecycleCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                var thumb = await _systemIntegration.ExtractShellThumbnailAsync(filePath, ThumbnailTargetPx, token);
                if (thumb is null || thumb.IsEmpty || token.IsCancellationRequested)
                {
                    return;
                }

                var updated = false;
                lock (_itemsGate)
                {
                    var idx = _items.FindIndex(i => i.Id == itemId);
                    if (idx >= 0)
                    {
                        _items[idx] = _items[idx] with { Thumbnail = thumb };
                        updated = true;
                    }
                }

                if (updated)
                {
                    RaiseItemsChanged();
                }
            }
            catch (OperationCanceledException)
            {
                // Expected during disposal
            }
            catch (Exception ex)
            {
                _logger.LogTrace(ex, "Non-blocking shell thumbnail extraction failed for '{Path}'.", filePath);
            }
        }, token);
    }

    private void RaiseItemsChanged() => ItemsChanged?.Invoke(this, EventArgs.Empty);

    private sealed record PersistedShelfItemDto(
        Guid Id,
        string DisplayName,
        string FilePath,
        string Extension,
        long SizeBytes,
        ShelfStorageMode StorageMode,
        DateTimeOffset AddedUtc,
        DateTimeOffset? ExpiresUtc);
}
