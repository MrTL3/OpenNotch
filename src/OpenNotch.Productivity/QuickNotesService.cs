// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;

namespace OpenNotch.Productivity;

/// <summary>
/// Markdown quick-notes service persisted atomically to %LocalAppData%\OpenNotch\notes.json
/// with instant search and pin ordering.
/// </summary>
public sealed class QuickNotesService : IQuickNotesService, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly ILogger<QuickNotesService> _logger;
    private readonly string _notesFilePath;
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private List<QuickNoteItem>? _cache;

    public QuickNotesService(
        ILogger<QuickNotesService> logger,
        string? baseDataDirectory = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        var dataDir = string.IsNullOrWhiteSpace(baseDataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenNotch")
            : Path.GetFullPath(baseDataDirectory);
        _notesFilePath = Path.Combine(dataDir, "notes.json");
    }

    public void Dispose() => _ioLock.Dispose();

    public async Task<IReadOnlyList<QuickNoteItem>> GetNotesAsync(string? search = null, CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            var notes = await EnsureLoadedLockedAsync(cancellationToken);
            IEnumerable<QuickNoteItem> query = notes;

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(n =>
                    n.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    n.MarkdownContent.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            return query
                .OrderByDescending(n => n.IsPinned)
                .ThenByDescending(n => n.UpdatedUtc)
                .ToList();
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task<QuickNoteItem> SaveNoteAsync(QuickNoteItem note, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(note);

        var normalized = note with
        {
            Id = note.Id == Guid.Empty ? Guid.NewGuid() : note.Id,
            Title = string.IsNullOrWhiteSpace(note.Title) ? "Sin título" : note.Title.Trim(),
            MarkdownContent = note.MarkdownContent ?? string.Empty,
            UpdatedUtc = DateTimeOffset.UtcNow
        };

        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            var notes = await EnsureLoadedLockedAsync(cancellationToken);
            var idx = notes.FindIndex(n => n.Id == normalized.Id);
            if (idx >= 0)
            {
                notes[idx] = normalized;
            }
            else
            {
                notes.Add(normalized);
            }

            await PersistLockedAsync(notes, cancellationToken);
        }
        finally
        {
            _ioLock.Release();
        }

        return normalized;
    }

    public async Task DeleteNoteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            var notes = await EnsureLoadedLockedAsync(cancellationToken);
            var removed = notes.RemoveAll(n => n.Id == id);
            if (removed > 0)
            {
                await PersistLockedAsync(notes, cancellationToken);
            }
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private async Task<List<QuickNoteItem>> EnsureLoadedLockedAsync(CancellationToken cancellationToken)
    {
        if (_cache is not null)
        {
            return _cache;
        }

        _cache = [];
        if (!File.Exists(_notesFilePath))
        {
            return _cache;
        }

        try
        {
            await using var stream = new FileStream(_notesFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            var loaded = await JsonSerializer.DeserializeAsync<List<QuickNoteItem>>(stream, JsonOptions, cancellationToken);
            if (loaded is not null)
            {
                _cache = loaded;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to load quick notes from '{Path}'.", _notesFilePath);
        }

        return _cache;
    }

    private async Task PersistLockedAsync(List<QuickNoteItem> notes, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(_notesFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = $"{_notesFilePath}.{Guid.NewGuid():N}.tmp";
        await using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
        {
            await JsonSerializer.SerializeAsync(stream, notes, JsonOptions, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }

        File.Move(tempPath, _notesFilePath, overwrite: true);
    }
}
