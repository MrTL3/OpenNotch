// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Productivity;

/// <summary>
/// Daily hydration tracker with configurable cup goal, snooze support, atomic local daily persistence,
/// and periodic local reminders published through <see cref="IEventBus"/>.
/// </summary>
public sealed class HydrationService : IHydrationService, IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly ISettingsStore _settingsStore;
    private readonly IEventBus _eventBus;
    private readonly ILogger<HydrationService> _logger;
    private readonly string _storageFilePath;

    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private readonly CancellationTokenSource _lifecycleCts = new();
    private readonly Task _reminderLoopTask;

    private DateOnly _currentDay = DateOnly.FromDateTime(DateTime.Now);
    private int _cupsToday;
    private DateTimeOffset? _nextReminderUtc;
    private DateTimeOffset? _snoozedUntilUtc;
    private bool _disposed;

    public HydrationService(
        ISettingsStore settingsStore,
        IEventBus eventBus,
        ILogger<HydrationService> logger,
        string? baseDataDirectory = null)
    {
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var dataDir = string.IsNullOrWhiteSpace(baseDataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenNotch")
            : Path.GetFullPath(baseDataDirectory);
        _storageFilePath = Path.Combine(dataDir, "hydration.json");

        LoadInitialStateSafe();
        ScheduleNextReminderLocked(DateTimeOffset.UtcNow);
        _reminderLoopTask = RunReminderLoopAsync(_lifecycleCts.Token);
    }

    public HydrationSnapshot Current
    {
        get
        {
            lock (_gate)
            {
                RollDayIfNeededLocked();
                return BuildSnapshotLocked();
            }
        }
    }

    public event EventHandler<HydrationSnapshot>? Changed;

    public async Task AddCupAsync(int delta = 1, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        HydrationSnapshot snapshot;
        DateOnly day;
        int cups;

        lock (_gate)
        {
            RollDayIfNeededLocked();
            _cupsToday = Math.Max(0, _cupsToday + delta);
            if (delta > 0)
            {
                _snoozedUntilUtc = null;
                ScheduleNextReminderLocked(DateTimeOffset.UtcNow);
            }

            day = _currentDay;
            cups = _cupsToday;
            snapshot = BuildSnapshotLocked();
        }

        await PersistStateAsync(day, cups, cancellationToken);
        Changed?.Invoke(this, snapshot);
    }

    public void Snooze(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            return;
        }

        HydrationSnapshot snapshot;
        lock (_gate)
        {
            RollDayIfNeededLocked();
            var until = DateTimeOffset.UtcNow + duration;
            _snoozedUntilUtc = until;
            if (_nextReminderUtc is null || _nextReminderUtc < until)
            {
                _nextReminderUtc = until;
            }

            snapshot = BuildSnapshotLocked();
        }

        Changed?.Invoke(this, snapshot);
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
            await _reminderLoopTask;
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown
        }
        finally
        {
            _lifecycleCts.Dispose();
            _ioLock.Dispose();
        }
    }

    private async Task RunReminderLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var settings = _settingsStore.Current.Productivity;
            if (!settings.HydrationReminderEnabled)
            {
                continue;
            }

            HydrationSnapshot? updatedSnapshot = null;
            LocalCliNotifyEvent? notify = null;
            var now = DateTimeOffset.UtcNow;

            lock (_gate)
            {
                RollDayIfNeededLocked();
                var goal = Math.Max(1, settings.HydrationDailyGoalCups);

                if (_nextReminderUtc is null)
                {
                    ScheduleNextReminderLocked(now);
                }

                var snoozed = _snoozedUntilUtc is { } snoozeUntil && now < snoozeUntil;
                if (!snoozed && _cupsToday < goal && _nextReminderUtc is { } due && now >= due)
                {
                    _snoozedUntilUtc = null;
                    ScheduleNextReminderLocked(now);
                    updatedSnapshot = BuildSnapshotLocked();
                    notify = new LocalCliNotifyEvent(
                        "Hora de hidratarse",
                        $"Llevas {_cupsToday}/{goal} vasos hoy. Bebe un vaso de agua.",
                        4000);
                }
            }

            if (updatedSnapshot is not null)
            {
                Changed?.Invoke(this, updatedSnapshot);
            }

            if (notify is not null)
            {
                try
                {
                    await _eventBus.PublishAsync(notify, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogDebug(ex, "Failed to publish hydration reminder.");
                }
            }
        }
    }

    private void ScheduleNextReminderLocked(DateTimeOffset fromUtc)
    {
        var settings = _settingsStore.Current.Productivity;
        if (!settings.HydrationReminderEnabled)
        {
            _nextReminderUtc = null;
            return;
        }

        var intervalMinutes = Math.Clamp(settings.HydrationIntervalMinutes, 5, 480);
        _nextReminderUtc = fromUtc + TimeSpan.FromMinutes(intervalMinutes);
    }

    private void RollDayIfNeededLocked()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (today != _currentDay)
        {
            _currentDay = today;
            _cupsToday = 0;
            _snoozedUntilUtc = null;
            ScheduleNextReminderLocked(DateTimeOffset.UtcNow);
        }
    }

    private HydrationSnapshot BuildSnapshotLocked()
    {
        var goal = Math.Max(1, _settingsStore.Current.Productivity.HydrationDailyGoalCups);
        return new HydrationSnapshot(_cupsToday, goal, _nextReminderUtc, _snoozedUntilUtc);
    }

    private void LoadInitialStateSafe()
    {
        try
        {
            if (!File.Exists(_storageFilePath))
            {
                return;
            }

            var json = File.ReadAllText(_storageFilePath);
            var dto = JsonSerializer.Deserialize<HydrationStateDto>(json, JsonOptions);
            if (dto is not null && dto.Day == _currentDay)
            {
                _cupsToday = Math.Max(0, dto.CupsToday);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to load persisted hydration state.");
        }
    }

    private async Task PersistStateAsync(DateOnly day, int cups, CancellationToken cancellationToken)
    {
        await _ioLock.WaitAsync(cancellationToken);
        try
        {
            var dir = Path.GetDirectoryName(_storageFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tempPath = $"{_storageFilePath}.{Guid.NewGuid():N}.tmp";
            var dto = new HydrationStateDto(day, cups);

            await using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, dto, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, _storageFilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Failed to persist hydration state.");
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private sealed record HydrationStateDto(DateOnly Day, int CupsToday);
}
