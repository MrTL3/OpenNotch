// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Productivity;

/// <summary>
/// Concurrent multi-countdown (>=5 simultaneous), stopwatch, and persistent daily alarm service
/// with 1-second background tick loop and <see cref="IEventBus"/> notifications.
/// </summary>
public sealed class TimerAlarmService : ITimerAlarmService, IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly IEventBus _eventBus;
    private readonly ILogger<TimerAlarmService> _logger;
    private readonly string _alarmsFilePath;
    private readonly Lock _gate = new();
    private readonly List<TimerState> _entries = [];
    private readonly CancellationTokenSource _lifecycleCts = new();
    private readonly Task _tickTask;
    private bool _disposed;

    public TimerAlarmService(
        IEventBus eventBus,
        ILogger<TimerAlarmService> logger,
        string? baseDataDirectory = null)
    {
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var dataDir = string.IsNullOrWhiteSpace(baseDataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenNotch")
            : Path.GetFullPath(baseDataDirectory);
        _alarmsFilePath = Path.Combine(dataDir, "alarms.json");

        LoadPersistedAlarmsSafe();
        _tickTask = RunTickLoopAsync(_lifecycleCts.Token);
    }

    public IReadOnlyList<ActiveTimerItem> Items
    {
        get
        {
            lock (_gate)
            {
                return _entries.Select(ToModel).ToList();
            }
        }
    }

    public event EventHandler? Changed;

    public ActiveTimerItem AddCountdown(string label, TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration), "Countdown duration must be positive.");
        }

        var state = new TimerState(
            Guid.NewGuid(),
            string.IsNullOrWhiteSpace(label) ? "Cuenta atrás" : label.Trim(),
            TimerKind.Countdown,
            duration,
            duration,
            isRunning: true,
            alarmTime: null);

        lock (_gate)
        {
            _entries.Add(state);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return ToModel(state);
    }

    public ActiveTimerItem AddStopwatch(string label)
    {
        var state = new TimerState(
            Guid.NewGuid(),
            string.IsNullOrWhiteSpace(label) ? "Cronómetro" : label.Trim(),
            TimerKind.Stopwatch,
            TimeSpan.Zero,
            TimeSpan.Zero,
            isRunning: true,
            alarmTime: null);

        lock (_gate)
        {
            _entries.Add(state);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return ToModel(state);
    }

    public ActiveTimerItem AddAlarm(string label, TimeOnly time)
    {
        var state = new TimerState(
            Guid.NewGuid(),
            string.IsNullOrWhiteSpace(label) ? $"Alarma {time:HH:mm}" : label.Trim(),
            TimerKind.Alarm,
            TimeSpan.Zero,
            TimeUntilAlarm(time, DateTime.Now),
            isRunning: true,
            alarmTime: time);

        lock (_gate)
        {
            _entries.Add(state);
        }

        PersistAlarmsSafe();
        Changed?.Invoke(this, EventArgs.Empty);
        return ToModel(state);
    }

    public void ToggleRunning(Guid id)
    {
        var isAlarm = false;
        var found = false;

        lock (_gate)
        {
            var entry = _entries.FirstOrDefault(e => e.Id == id);
            if (entry is null)
            {
                return;
            }

            found = true;
            isAlarm = entry.Kind == TimerKind.Alarm;

            if (entry.Kind == TimerKind.Countdown && !entry.IsRunning && entry.ElapsedOrRemaining <= TimeSpan.Zero)
            {
                entry.ElapsedOrRemaining = entry.Duration;
            }

            entry.IsRunning = !entry.IsRunning;
        }

        if (found)
        {
            if (isAlarm)
            {
                PersistAlarmsSafe();
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Remove(Guid id)
    {
        var removedAlarm = false;
        var removedAny = false;

        lock (_gate)
        {
            var idx = _entries.FindIndex(e => e.Id == id);
            if (idx >= 0)
            {
                removedAlarm = _entries[idx].Kind == TimerKind.Alarm;
                _entries.RemoveAt(idx);
                removedAny = true;
            }
        }

        if (removedAny)
        {
            if (removedAlarm)
            {
                PersistAlarmsSafe();
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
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
            await _tickTask;
        }
        catch (OperationCanceledException)
        {
            // Expected on disposal
        }
        finally
        {
            _lifecycleCts.Dispose();
        }
    }

    private async Task RunTickLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var notifications = new List<LocalCliNotifyEvent>();
            var anyChanged = false;
            var nowLocal = DateTime.Now;
            var today = DateOnly.FromDateTime(nowLocal);
            var nowTime = TimeOnly.FromDateTime(nowLocal);

            lock (_gate)
            {
                foreach (var entry in _entries)
                {
                    if (!entry.IsRunning)
                    {
                        continue;
                    }

                    switch (entry.Kind)
                    {
                        case TimerKind.Countdown:
                            entry.ElapsedOrRemaining -= TimeSpan.FromSeconds(1);
                            anyChanged = true;
                            if (entry.ElapsedOrRemaining <= TimeSpan.Zero)
                            {
                                entry.ElapsedOrRemaining = TimeSpan.Zero;
                                entry.IsRunning = false;
                                notifications.Add(new LocalCliNotifyEvent(
                                    "Temporizador finalizado",
                                    $"{entry.Label} completado.",
                                    5000));
                            }
                            break;

                        case TimerKind.Stopwatch:
                            entry.ElapsedOrRemaining += TimeSpan.FromSeconds(1);
                            anyChanged = true;
                            break;

                        case TimerKind.Alarm when entry.AlarmTime is { } alarmTime:
                            entry.ElapsedOrRemaining = TimeUntilAlarm(alarmTime, nowLocal);
                            anyChanged = true;

                            if (entry.LastAlarmFiredDate != today &&
                                nowTime.Hour == alarmTime.Hour &&
                                nowTime.Minute == alarmTime.Minute)
                            {
                                entry.LastAlarmFiredDate = today;
                                notifications.Add(new LocalCliNotifyEvent(
                                    "Alarma",
                                    $"{entry.Label} ({alarmTime:HH:mm})",
                                    6000));
                            }
                            break;
                    }
                }
            }

            if (anyChanged)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }

            foreach (var notification in notifications)
            {
                try
                {
                    await _eventBus.PublishAsync(notification, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogDebug(ex, "Failed to publish timer/alarm notification.");
                }
            }
        }
    }

    private static TimeSpan TimeUntilAlarm(TimeOnly alarmTime, DateTime nowLocal)
    {
        var todayAlarm = nowLocal.Date + alarmTime.ToTimeSpan();
        if (todayAlarm <= nowLocal)
        {
            todayAlarm = todayAlarm.AddDays(1);
        }

        return todayAlarm - nowLocal;
    }

    private void LoadPersistedAlarmsSafe()
    {
        try
        {
            if (!File.Exists(_alarmsFilePath))
            {
                return;
            }

            var json = File.ReadAllText(_alarmsFilePath);
            var alarms = JsonSerializer.Deserialize<List<PersistedAlarmDto>>(json, JsonOptions);
            if (alarms is null)
            {
                return;
            }

            var now = DateTime.Now;
            lock (_gate)
            {
                foreach (var dto in alarms)
                {
                    _entries.Add(new TimerState(
                        dto.Id,
                        dto.Label,
                        TimerKind.Alarm,
                        TimeSpan.Zero,
                        TimeUntilAlarm(dto.AlarmTime, now),
                        dto.IsRunning,
                        dto.AlarmTime));
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to load persisted daily alarms.");
        }
    }

    private void PersistAlarmsSafe()
    {
        try
        {
            List<PersistedAlarmDto> snapshot;
            lock (_gate)
            {
                snapshot = _entries
                    .Where(e => e.Kind == TimerKind.Alarm && e.AlarmTime is not null)
                    .Select(e => new PersistedAlarmDto(e.Id, e.Label, e.AlarmTime!.Value, e.IsRunning))
                    .ToList();
            }

            var dir = Path.GetDirectoryName(_alarmsFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tempPath = $"{_alarmsFilePath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(snapshot, JsonOptions));
            File.Move(tempPath, _alarmsFilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to persist daily alarms.");
        }
    }

    private static ActiveTimerItem ToModel(TimerState s) =>
        new(s.Id, s.Label, s.Kind, s.Duration, s.ElapsedOrRemaining, s.IsRunning, s.AlarmTime);

    private sealed class TimerState(
        Guid id,
        string label,
        TimerKind kind,
        TimeSpan duration,
        TimeSpan elapsedOrRemaining,
        bool isRunning,
        TimeOnly? alarmTime)
    {
        public Guid Id { get; } = id;
        public string Label { get; } = label;
        public TimerKind Kind { get; } = kind;
        public TimeSpan Duration { get; } = duration;
        public TimeSpan ElapsedOrRemaining { get; set; } = elapsedOrRemaining;
        public bool IsRunning { get; set; } = isRunning;
        public TimeOnly? AlarmTime { get; } = alarmTime;
        public DateOnly? LastAlarmFiredDate { get; set; }
    }

    private sealed record PersistedAlarmDto(Guid Id, string Label, TimeOnly AlarmTime, bool IsRunning);
}
