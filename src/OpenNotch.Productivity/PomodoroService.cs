// SPDX-License-Identifier: MPL-2.0
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Productivity;

/// <summary>
/// Customizable Pomodoro timer state machine (Focus / ShortBreak / LongBreak)
/// driven by a 1-second background <see cref="PeriodicTimer"/> with daily focus session tracking.
/// </summary>
public sealed class PomodoroService : IPomodoroService, IAsyncDisposable
{
    private readonly ISettingsStore _settingsStore;
    private readonly IEventBus _eventBus;
    private readonly ILogger<PomodoroService> _logger;
    private readonly Lock _gate = new();

    private readonly CancellationTokenSource _lifecycleCts = new();
    private readonly Task _tickLoopTask;

    private PomodoroPhase _phase = PomodoroPhase.Idle;
    private bool _isRunning;
    private TimeSpan _remaining;
    private TimeSpan _totalDuration;
    private int _completedFocusSessionsToday;
    private int _completedSinceLongBreak;
    private DateOnly _currentDay = DateOnly.FromDateTime(DateTime.Now);
    private bool _disposed;

    public PomodoroService(
        ISettingsStore settingsStore,
        IEventBus eventBus,
        ILogger<PomodoroService> logger)
    {
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var focusDuration = GetFocusDuration();
        _totalDuration = focusDuration;
        _remaining = focusDuration;

        _tickLoopTask = RunTickLoopAsync(_lifecycleCts.Token);
    }

    public PomodoroSnapshot Current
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

    public event EventHandler<PomodoroSnapshot>? Changed;

    public void StartOrResume()
    {
        PomodoroSnapshot snapshot;
        lock (_gate)
        {
            RollDayIfNeededLocked();

            if (_phase == PomodoroPhase.Idle)
            {
                _phase = PomodoroPhase.Focus;
                _totalDuration = GetFocusDuration();
                _remaining = _totalDuration;
            }
            else if (_remaining <= TimeSpan.Zero)
            {
                _totalDuration = GetDurationForPhase(_phase);
                _remaining = _totalDuration;
            }

            _isRunning = true;
            snapshot = BuildSnapshotLocked();
        }

        Changed?.Invoke(this, snapshot);
    }

    public void Pause()
    {
        PomodoroSnapshot? snapshot = null;
        lock (_gate)
        {
            if (!_isRunning)
            {
                return;
            }

            _isRunning = false;
            snapshot = BuildSnapshotLocked();
        }

        Changed?.Invoke(this, snapshot);
    }

    public void Reset()
    {
        PomodoroSnapshot snapshot;
        lock (_gate)
        {
            RollDayIfNeededLocked();
            _isRunning = false;
            _phase = PomodoroPhase.Idle;
            _totalDuration = GetFocusDuration();
            _remaining = _totalDuration;
            snapshot = BuildSnapshotLocked();
        }

        Changed?.Invoke(this, snapshot);
    }

    public void SkipPhase()
    {
        PomodoroSnapshot snapshot;
        lock (_gate)
        {
            RollDayIfNeededLocked();
            AdvancePhaseLocked(countAsCompleted: false);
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
            await _tickLoopTask;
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
            PomodoroSnapshot? snapshotToPublish = null;
            LocalCliNotifyEvent? completionNotification = null;

            lock (_gate)
            {
                RollDayIfNeededLocked();

                if (!_isRunning || _phase == PomodoroPhase.Idle)
                {
                    continue;
                }

                _remaining -= TimeSpan.FromSeconds(1);
                if (_remaining <= TimeSpan.Zero)
                {
                    var finishedPhase = _phase;
                    AdvancePhaseLocked(countAsCompleted: true);
                    completionNotification = BuildCompletionNotification(finishedPhase, _phase, _totalDuration);
                }

                snapshotToPublish = BuildSnapshotLocked();
            }

            if (snapshotToPublish is not null)
            {
                Changed?.Invoke(this, snapshotToPublish);
            }

            if (completionNotification is not null)
            {
                try
                {
                    await _eventBus.PublishAsync(completionNotification, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogDebug(ex, "Failed to publish Pomodoro completion notification.");
                }
            }
        }
    }

    private void AdvancePhaseLocked(bool countAsCompleted)
    {
        var cyclesBeforeLong = Math.Max(1, _settingsStore.Current.Productivity.PomodoroCyclesBeforeLongBreak);

        if (_phase is PomodoroPhase.Idle or PomodoroPhase.ShortBreak or PomodoroPhase.LongBreak)
        {
            _phase = PomodoroPhase.Focus;
            _totalDuration = GetFocusDuration();
            _remaining = _totalDuration;
            return;
        }

        // Finishing Focus phase
        if (countAsCompleted)
        {
            _completedFocusSessionsToday++;
            _completedSinceLongBreak++;
        }

        if (_completedSinceLongBreak >= cyclesBeforeLong)
        {
            _completedSinceLongBreak = 0;
            _phase = PomodoroPhase.LongBreak;
        }
        else
        {
            _phase = PomodoroPhase.ShortBreak;
        }

        _totalDuration = GetDurationForPhase(_phase);
        _remaining = _totalDuration;
    }

    private void RollDayIfNeededLocked()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (today != _currentDay)
        {
            _currentDay = today;
            _completedFocusSessionsToday = 0;
            _completedSinceLongBreak = 0;
        }
    }

    private TimeSpan GetFocusDuration() =>
        TimeSpan.FromMinutes(Math.Clamp(_settingsStore.Current.Productivity.PomodoroFocusMinutes, 1, 180));

    private TimeSpan GetDurationForPhase(PomodoroPhase phase)
    {
        var settings = _settingsStore.Current.Productivity;
        return phase switch
        {
            PomodoroPhase.ShortBreak => TimeSpan.FromMinutes(Math.Clamp(settings.PomodoroShortBreakMinutes, 1, 60)),
            PomodoroPhase.LongBreak => TimeSpan.FromMinutes(Math.Clamp(settings.PomodoroLongBreakMinutes, 1, 120)),
            _ => GetFocusDuration()
        };
    }

    private PomodoroSnapshot BuildSnapshotLocked() =>
        new(_phase, _isRunning, _remaining < TimeSpan.Zero ? TimeSpan.Zero : _remaining, _totalDuration, _completedFocusSessionsToday);

    private static LocalCliNotifyEvent BuildCompletionNotification(PomodoroPhase finished, PomodoroPhase next, TimeSpan nextDuration)
    {
        var minutes = (int)Math.Round(nextDuration.TotalMinutes);
        return finished switch
        {
            PomodoroPhase.Focus when next == PomodoroPhase.LongBreak =>
                new LocalCliNotifyEvent("Pomodoro completado", $"Sesión de enfoque terminada. Descanso largo: {minutes} min.", 4500),
            PomodoroPhase.Focus =>
                new LocalCliNotifyEvent("Pomodoro completado", $"Sesión de enfoque terminada. Descanso corto: {minutes} min.", 4500),
            _ =>
                new LocalCliNotifyEvent("Descanso terminado", $"Volviendo al bloque de enfoque ({minutes} min).", 4000)
        };
    }
}
