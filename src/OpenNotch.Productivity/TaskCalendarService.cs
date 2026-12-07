// SPDX-License-Identifier: MPL-2.0
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;

namespace OpenNotch.Productivity;

/// <summary>
/// Local task manager with atomic JSON persistence (%LocalAppData%\OpenNotch\tasks.json)
/// and RFC 5545 iCalendar (.ics) VTODO export and import.
/// </summary>
public sealed class TaskCalendarService : ITaskCalendarService, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly ILogger<TaskCalendarService> _logger;
    private readonly string _tasksFilePath;
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private List<TodoTaskItem>? _cache;

    public TaskCalendarService(
        ILogger<TaskCalendarService> logger,
        string? baseDataDirectory = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        var dataDir = string.IsNullOrWhiteSpace(baseDataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenNotch")
            : Path.GetFullPath(baseDataDirectory);
        _tasksFilePath = Path.Combine(dataDir, "tasks.json");
    }

    public void Dispose() => _ioLock.Dispose();

    public async Task<IReadOnlyList<TodoTaskItem>> GetTasksAsync(DateOnly? filterDate = null, CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            var tasks = await EnsureLoadedLockedAsync(cancellationToken);
            IEnumerable<TodoTaskItem> query = tasks;
            if (filterDate is { } date)
            {
                query = query.Where(t => t.DueDate == date);
            }

            return query
                .OrderBy(t => t.IsCompleted)
                .ThenBy(t => t.Priority)
                .ThenBy(t => t.DueDate ?? DateOnly.MaxValue)
                .ThenByDescending(t => t.CreatedUtc)
                .ToList();
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task<TodoTaskItem> AddTaskAsync(
        string title,
        int priority = 1,
        DateOnly? dueDate = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var clampedPriority = Math.Clamp(priority, 1, 9);
        var item = new TodoTaskItem(
            Id: Guid.NewGuid(),
            Title: title.Trim(),
            IsCompleted: false,
            Priority: clampedPriority,
            DueDate: dueDate,
            CreatedUtc: DateTimeOffset.UtcNow,
            CompletedUtc: null);

        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            var tasks = await EnsureLoadedLockedAsync(cancellationToken);
            tasks.Add(item);
            await PersistLockedAsync(tasks, cancellationToken);
        }
        finally
        {
            _ioLock.Release();
        }

        return item;
    }

    public async Task ToggleCompletedAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            var tasks = await EnsureLoadedLockedAsync(cancellationToken);
            var idx = tasks.FindIndex(t => t.Id == id);
            if (idx < 0)
            {
                return;
            }

            var current = tasks[idx];
            var nextCompleted = !current.IsCompleted;
            tasks[idx] = current with
            {
                IsCompleted = nextCompleted,
                CompletedUtc = nextCompleted ? DateTimeOffset.UtcNow : null
            };

            await PersistLockedAsync(tasks, cancellationToken);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task DeleteTaskAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            var tasks = await EnsureLoadedLockedAsync(cancellationToken);
            var removed = tasks.RemoveAll(t => t.Id == id);
            if (removed > 0)
            {
                await PersistLockedAsync(tasks, cancellationToken);
            }
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task<string> ExportIcsAsync(CancellationToken cancellationToken = default)
    {
        List<TodoTaskItem> snapshot;
        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            snapshot = (await EnsureLoadedLockedAsync(cancellationToken)).ToList();
        }
        finally
        {
            _ioLock.Release();
        }

        var nowStamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var sb = new StringBuilder();
        sb.Append("BEGIN:VCALENDAR\r\n");
        sb.Append("VERSION:2.0\r\n");
        sb.Append("PRODID:-//Open Notch//TaskCalendar//EN\r\n");
        sb.Append("CALSCALE:GREGORIAN\r\n");

        foreach (var task in snapshot)
        {
            sb.Append("BEGIN:VTODO\r\n");
            sb.Append("UID:").Append(task.Id.ToString("D")).Append("@opennotch.local\r\n");
            sb.Append("DTSTAMP:").Append(nowStamp).Append("\r\n");
            sb.Append("CREATED:").Append(task.CreatedUtc.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append("SUMMARY:").Append(EscapeIcsText(task.Title)).Append("\r\n");
            if (task.DueDate is { } due)
            {
                sb.Append("DUE;VALUE=DATE:").Append(due.ToString("yyyyMMdd", CultureInfo.InvariantCulture)).Append("\r\n");
            }

            sb.Append("STATUS:").Append(task.IsCompleted ? "COMPLETED" : "NEEDS-ACTION").Append("\r\n");
            if (task.IsCompleted && task.CompletedUtc is { } completed)
            {
                sb.Append("COMPLETED:").Append(completed.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)).Append("\r\n");
            }

            sb.Append("PRIORITY:").Append(Math.Clamp(task.Priority, 1, 9).ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append("END:VTODO\r\n");
        }

        sb.Append("END:VCALENDAR\r\n");
        return sb.ToString();
    }

    public async Task<int> ImportIcsAsync(string icsContent, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(icsContent))
        {
            return 0;
        }

        var parsedItems = ParseVTodos(icsContent);
        if (parsedItems.Count == 0)
        {
            return 0;
        }

        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            var tasks = await EnsureLoadedLockedAsync(cancellationToken);
            var importedCount = 0;

            foreach (var item in parsedItems)
            {
                var existingIdx = tasks.FindIndex(t => t.Id == item.Id);
                if (existingIdx >= 0)
                {
                    tasks[existingIdx] = item;
                }
                else
                {
                    tasks.Add(item);
                }

                importedCount++;
            }

            if (importedCount > 0)
            {
                await PersistLockedAsync(tasks, cancellationToken);
            }

            return importedCount;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private async Task<List<TodoTaskItem>> EnsureLoadedLockedAsync(CancellationToken cancellationToken)
    {
        if (_cache is not null)
        {
            return _cache;
        }

        _cache = [];
        if (!File.Exists(_tasksFilePath))
        {
            return _cache;
        }

        try
        {
            await using var stream = new FileStream(_tasksFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            var loaded = await JsonSerializer.DeserializeAsync<List<TodoTaskItem>>(stream, JsonOptions, cancellationToken);
            if (loaded is not null)
            {
                _cache = loaded;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to load persisted tasks from '{Path}'.", _tasksFilePath);
        }

        return _cache;
    }

    private async Task PersistLockedAsync(List<TodoTaskItem> tasks, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(_tasksFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = $"{_tasksFilePath}.{Guid.NewGuid():N}.tmp";
        await using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
        {
            await JsonSerializer.SerializeAsync(stream, tasks, JsonOptions, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }

        File.Move(tempPath, _tasksFilePath, overwrite: true);
    }

    private static List<TodoTaskItem> ParseVTodos(string icsContent)
    {
        var unfoldedLines = UnfoldIcsLines(icsContent);
        var results = new List<TodoTaskItem>();

        var inVTodo = false;
        Guid? uid = null;
        string? summary = null;
        bool isCompleted = false;
        int priority = 1;
        DateOnly? dueDate = null;
        DateTimeOffset createdUtc = DateTimeOffset.UtcNow;
        DateTimeOffset? completedUtc = null;

        foreach (var line in unfoldedLines)
        {
            if (line.Equals("BEGIN:VTODO", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                inVTodo = true;
                uid = null;
                summary = null;
                isCompleted = false;
                priority = 1;
                dueDate = null;
                createdUtc = DateTimeOffset.UtcNow;
                completedUtc = null;
                continue;
            }

            if (line.Equals("END:VTODO", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                if (inVTodo && !string.IsNullOrWhiteSpace(summary))
                {
                    results.Add(new TodoTaskItem(
                        Id: uid ?? Guid.NewGuid(),
                        Title: summary.Trim(),
                        IsCompleted: isCompleted,
                        Priority: Math.Clamp(priority, 1, 9),
                        DueDate: dueDate,
                        CreatedUtc: createdUtc,
                        CompletedUtc: isCompleted ? (completedUtc ?? DateTimeOffset.UtcNow) : null));
                }

                inVTodo = false;
                continue;
            }

            if (!inVTodo)
            {
                continue;
            }

            var colonIdx = line.IndexOf(':');
            if (colonIdx <= 0)
            {
                continue;
            }

            var rawProp = line[..colonIdx];
            var value = line[(colonIdx + 1)..];
            var semiIdx = rawProp.IndexOf(';');
            var propName = (semiIdx >= 0 ? rawProp[..semiIdx] : rawProp).Trim().ToUpperInvariant();

            switch (propName)
            {
                case "UID":
                    uid = TryParseUid(value);
                    break;
                case "SUMMARY":
                    summary = UnescapeIcsText(value);
                    break;
                case "STATUS":
                    isCompleted = value.Trim().Equals("COMPLETED", StringComparison.OrdinalIgnoreCase);
                    break;
                case "PRIORITY":
                    if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedPrio) && parsedPrio > 0)
                    {
                        priority = Math.Clamp(parsedPrio, 1, 9);
                    }
                    break;
                case "DUE":
                    dueDate = TryParseIcsDateOnly(value);
                    break;
                case "DTSTART":
                    dueDate ??= TryParseIcsDateOnly(value);
                    break;
                case "CREATED":
                    if (TryParseIcsDateTime(value, out var parsedCreated))
                    {
                        createdUtc = parsedCreated;
                    }
                    break;
                case "COMPLETED":
                    if (TryParseIcsDateTime(value, out var parsedCompleted))
                    {
                        completedUtc = parsedCompleted;
                    }
                    break;
            }
        }

        return results;
    }

    private static List<string> UnfoldIcsLines(string icsContent)
    {
        var normalized = icsContent.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var rawLines = normalized.Split('\n');
        var unfolded = new List<string>(rawLines.Length);

        foreach (var raw in rawLines)
        {
            if (raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t') && unfolded.Count > 0)
            {
                unfolded[^1] += raw[1..];
            }
            else if (raw.Length > 0)
            {
                unfolded.Add(raw);
            }
        }

        return unfolded;
    }

    private static Guid? TryParseUid(string rawUid)
    {
        var trimmed = rawUid.Trim();
        var atIdx = trimmed.IndexOf('@');
        var candidate = atIdx > 0 ? trimmed[..atIdx] : trimmed;
        return Guid.TryParse(candidate, out var guid) ? guid : null;
    }

    private static DateOnly? TryParseIcsDateOnly(string rawValue)
    {
        var v = rawValue.Trim();
        if (v.Length >= 8 && DateOnly.TryParseExact(v[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateOnly))
        {
            return dateOnly;
        }

        return null;
    }

    private static bool TryParseIcsDateTime(string rawValue, out DateTimeOffset result)
    {
        var v = rawValue.Trim();
        string[] formats =
        [
            "yyyyMMdd'T'HHmmss'Z'",
            "yyyyMMdd'T'HHmmss",
            "yyyyMMdd"
        ];

        if (DateTimeOffset.TryParseExact(v, formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out result))
        {
            return true;
        }

        result = default;
        return false;
    }

    private static string EscapeIcsText(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(";", "\\;", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal)
            .Replace("\r\n", "\\n", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    private static string UnescapeIcsText(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length)
            {
                var next = text[++i];
                sb.Append(next switch
                {
                    'n' or 'N' => '\n',
                    '\\' => '\\',
                    ';' => ';',
                    ',' => ',',
                    _ => next
                });
            }
            else
            {
                sb.Append(text[i]);
            }
        }

        return sb.ToString();
    }
}
