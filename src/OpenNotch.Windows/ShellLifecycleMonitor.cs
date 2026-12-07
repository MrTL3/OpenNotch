// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.Windows.Internal;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace OpenNotch.Windows;

/// <summary>
/// Monitors Windows Shell and session lifecycle events via a hidden Win32 message-loop window
/// and out-of-context <c>SetWinEventHook</c> hooks, publishing <see cref="ExplorerRestartedEvent"/>,
/// <see cref="DisplayTopologyChangedEvent"/>, <see cref="SessionLockChangedEvent"/>, and
/// <see cref="FullscreenStateChangedEvent"/> on <see cref="IEventBus"/>.
/// </summary>
public sealed class ShellLifecycleMonitor : IAsyncDisposable
{
    private const uint WmDisplayChange = 0x007E;
    private const uint WmPowerBroadcast = 0x0218;
    private const uint WmWtsSessionChange = 0x02B1;

    private const nuint WtsSessionLock = 0x7;
    private const nuint WtsSessionUnlock = 0x8;
    private const uint NotifyForThisSession = 0;

    private const uint EventSystemForeground = 0x0003;
    private const uint EventObjectLocationChange = 0x800B;
    private const uint WinEventOutOfContext = 0x0000;
    private const uint WinEventSkipOwnProcess = 0x0002;
    private const int ObjIdWindow = 0;

    private readonly IWindowInteropService _windowInterop;
    private readonly IEventBus _eventBus;
    private readonly ILogger<ShellLifecycleMonitor>? _logger;

    private readonly ConcurrentDictionary<nint, byte> _ownWindowHandles = new();
    private readonly ConcurrentDictionary<string, bool> _monitorFullscreenCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _debounceGate = new();
    private readonly WINEVENTPROC _winEventCallback;

    private HiddenMessageWindow? _window;
    private uint _wmTaskbarCreated;
    private HWINEVENTHOOK _foregroundHook;
    private HWINEVENTHOOK _locationHook;
    private CancellationTokenSource? _fullscreenDebounceCts;
    private volatile bool _disposed;

    public ShellLifecycleMonitor(
        IWindowInteropService windowInterop,
        IEventBus eventBus,
        ILogger<ShellLifecycleMonitor>? logger = null)
    {
        _windowInterop = windowInterop ?? throw new ArgumentNullException(nameof(windowInterop));
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        _logger = logger;
        _winEventCallback = OnWinEvent;
    }

    public void RegisterOwnWindowHandle(nint hwnd)
    {
        if (hwnd != 0)
        {
            _ownWindowHandles[hwnd] = 1;
        }
    }

    public void UnregisterOwnWindowHandle(nint hwnd)
    {
        if (hwnd != 0)
        {
            _ownWindowHandles.TryRemove(hwnd, out _);
        }
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (_window is not null)
        {
            return Task.CompletedTask;
        }

        _wmTaskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");

        // Use broadcast-capable hidden toolwindow so TaskbarCreated, WM_DISPLAYCHANGE,
        // WM_POWERBROADCAST, and WM_WTSSESSION_CHANGE are all delivered reliably.
        _window = new HiddenMessageWindow(
            namePrefix: "ShellLifecycle",
            receiveBroadcasts: true,
            messageHandler: HandleWindowMessage,
            onCreated: OnWindowCreated,
            onDestroying: OnWindowDestroying,
            apartmentState: ApartmentState.STA);

        ScheduleFullscreenEvaluation();
        return Task.CompletedTask;
    }

    private void OnWindowCreated(HWND hwnd)
    {
        PInvoke.WTSRegisterSessionNotification(hwnd, NotifyForThisSession);

        uint flags = WinEventOutOfContext | WinEventSkipOwnProcess;
        _foregroundHook = PInvoke.SetWinEventHook(
            EventSystemForeground,
            EventSystemForeground,
            HMODULE.Null,
            _winEventCallback,
            0,
            0,
            flags);

        _locationHook = PInvoke.SetWinEventHook(
            EventObjectLocationChange,
            EventObjectLocationChange,
            HMODULE.Null,
            _winEventCallback,
            0,
            0,
            flags);
    }

    private void OnWindowDestroying(HWND hwnd)
    {
        if (_foregroundHook != HWINEVENTHOOK.Null)
        {
            PInvoke.UnhookWinEvent(_foregroundHook);
            _foregroundHook = HWINEVENTHOOK.Null;
        }

        if (_locationHook != HWINEVENTHOOK.Null)
        {
            PInvoke.UnhookWinEvent(_locationHook);
            _locationHook = HWINEVENTHOOK.Null;
        }

        PInvoke.WTSUnRegisterSessionNotification(hwnd);
    }

    private LRESULT? HandleWindowMessage(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (_disposed)
        {
            return null;
        }

        if (_wmTaskbarCreated != 0 && msg == _wmTaskbarCreated)
        {
            PublishAsyncFireAndForget(new ExplorerRestartedEvent(DateTimeOffset.UtcNow));
            return default;
        }

        switch (msg)
        {
            case WmDisplayChange:
                HandleDisplayTopologyChanged();
                return default;

            case WmWtsSessionChange:
                if (wParam.Value == WtsSessionLock)
                {
                    PublishAsyncFireAndForget(new SessionLockChangedEvent(true));
                }
                else if (wParam.Value == WtsSessionUnlock)
                {
                    PublishAsyncFireAndForget(new SessionLockChangedEvent(false));
                    ScheduleFullscreenEvaluation();
                }
                return default;

            case WmPowerBroadcast:
                HandleDisplayTopologyChanged();
                ScheduleFullscreenEvaluation();
                return default;
        }

        return null;
    }

    private void OnWinEvent(
        HWINEVENTHOOK hWinEventHook,
        uint eventType,
        HWND hwnd,
        int idObject,
        int idChild,
        uint idEventThread,
        uint dwmsEventTime)
    {
        if (_disposed)
        {
            return;
        }

        if (eventType == EventObjectLocationChange && (idObject != ObjIdWindow || idChild != 0))
        {
            return;
        }

        if (hwnd != HWND.Null && _ownWindowHandles.ContainsKey(ToNint(hwnd)))
        {
            return;
        }

        ScheduleFullscreenEvaluation();
    }

    private static unsafe nint ToNint(HWND hwnd) => (nint)hwnd.Value;

    private void HandleDisplayTopologyChanged()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                IReadOnlyList<MonitorDescriptor> monitors = _windowInterop.EnumerateMonitors();
                await _eventBus.PublishAsync(new DisplayTopologyChangedEvent(monitors));
                await EvaluateFullscreenAcrossMonitorsAsync(monitors);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Error publishing DisplayTopologyChangedEvent.");
            }
        });
    }

    private void ScheduleFullscreenEvaluation()
    {
        if (_disposed)
        {
            return;
        }

        CancellationTokenSource cts;
        lock (_debounceGate)
        {
            _fullscreenDebounceCts?.Cancel();
            _fullscreenDebounceCts?.Dispose();
            _fullscreenDebounceCts = new CancellationTokenSource();
            cts = _fullscreenDebounceCts;
        }

        CancellationToken ct = cts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(75, ct);
                if (ct.IsCancellationRequested || _disposed)
                {
                    return;
                }

                IReadOnlyList<MonitorDescriptor> monitors = _windowInterop.EnumerateMonitors();
                await EvaluateFullscreenAcrossMonitorsAsync(monitors);
            }
            catch (OperationCanceledException)
            {
                // Coalesced by a newer event.
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Error evaluating fullscreen state.");
            }
        }, CancellationToken.None);
    }

    private async Task EvaluateFullscreenAcrossMonitorsAsync(IReadOnlyList<MonitorDescriptor> monitors)
    {
        nint fg = _windowInterop.GetForegroundWindowHandle();
        nint ignoreHwnd = _ownWindowHandles.ContainsKey(fg) ? fg : 0;

        foreach (MonitorDescriptor monitor in monitors)
        {
            bool isFs = _windowInterop.IsMonitorFullscreen(monitor.HMonitor, ignoreHwnd);
            bool changed = !_monitorFullscreenCache.TryGetValue(monitor.DeviceId, out bool prev) || prev != isFs;
            if (changed)
            {
                _monitorFullscreenCache[monitor.DeviceId] = isFs;
                await _eventBus.PublishAsync(new FullscreenStateChangedEvent(monitor.DeviceId, isFs));
            }
        }
    }

    private void PublishAsyncFireAndForget<TEvent>(TEvent evt)
        where TEvent : notnull
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await _eventBus.PublishAsync(evt);
            }
            catch (Exception ex)
            {
                if (_logger?.IsEnabled(LogLevel.Debug) == true)
                {
                    _logger.LogDebug(ex, "Error publishing {EventType}.", typeof(TEvent).Name);
                }
            }
        });
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;

        lock (_debounceGate)
        {
            _fullscreenDebounceCts?.Cancel();
            _fullscreenDebounceCts?.Dispose();
            _fullscreenDebounceCts = null;
        }

        _window?.Dispose();
        _window = null;
        return ValueTask.CompletedTask;
    }
}
