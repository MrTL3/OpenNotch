// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.UI;

namespace OpenNotch.Notch;

/// <summary>
/// Orchestrates one or more <see cref="NotchWindow"/> + <see cref="NotchStateMachine"/> instances across monitors
/// according to <see cref="MultiMonitorStrategy"/>, wiring system events, HUD expiration timers,
/// Tab-Safe browser defenses, and dynamic widget projection via <see cref="IWidgetViewRegistry"/>.
/// </summary>
public sealed class NotchHost : INotchHost
{
    private const int DefaultHudDwellMs = 1600;
    private const int FollowCursorHysteresisMs = 400;
    private const int TabSafePollIntervalMs = 750;

    private sealed class SurfaceEntry
    {
        public required MonitorDescriptor Monitor { get; set; }
        public required NotchStateMachine StateMachine { get; init; }
        public required NotchWindow Window { get; init; }
        public required DispatcherTimer HudExpireTimer { get; init; }
        public bool IsMaximizedBrowserActive { get; set; }
    }

    private readonly IWindowInteropService _windowInterop;
    private readonly IEventBus _eventBus;
    private readonly ISettingsStore _settingsStore;
    private readonly IWidgetViewRegistry _widgetViewRegistry;
    private readonly ILogger<NotchHost>? _logger;
    private readonly IReadOnlyList<IWidgetInstance> _builtInWidgets;
    private readonly IPluginManager? _pluginManager;
    private readonly ISystemIntegrationProvider? _systemIntegration;
    private readonly IMediaSessionProvider? _mediaSession;
    private readonly IFileShelfService? _fileShelf;
    private readonly Dispatcher _dispatcher;

    private readonly ConcurrentDictionary<string, SurfaceEntry> _surfaces = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string WidgetId, WidgetRegion Region), (IWidgetViewModel ViewModel, object View)> _cachedBuiltInViews = new();
    private readonly List<IDisposable> _eventSubscriptions = [];
    private readonly DispatcherTimer _tabSafeTimer;
    private readonly DispatcherTimer _followCursorTimer;
    private readonly DispatcherTimer _snoozeTimer;
    private readonly DispatcherTimer _idleMemoryTrimTimer;

    private IReadOnlyList<MonitorDescriptor> _lastKnownMonitors = [];
    private string? _pendingCursorMonitorId;
    private bool _isSessionLocked;
    private bool _isSnoozedHidden;
    private bool _lastAcPowerState;
    private bool _hasSeenPowerStatus;
    private bool _isLyricsExpanded = true;
    private MultiMonitorStrategy _lastMultiMonitorStrategy;
    private string? _lastPinnedMonitorId;
    private int _lastMonitorProfilesCount;
    private string? _lastWeatherBadgeText;
    private string? _lastWeatherTooltip;
    private bool _disposed;

    public NotchHost(
        IWindowInteropService windowInterop,
        IEventBus eventBus,
        ISettingsStore settingsStore,
        IWidgetViewRegistry widgetViewRegistry,
        ILogger<NotchHost>? logger = null,
        IEnumerable<IWidgetInstance>? builtInWidgets = null,
        IPluginManager? pluginManager = null,
        ISystemIntegrationProvider? systemIntegration = null,
        IMediaSessionProvider? mediaSession = null,
        IFileShelfService? fileShelf = null)
    {
        ArgumentNullException.ThrowIfNull(windowInterop);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(widgetViewRegistry);

        _windowInterop = windowInterop;
        _eventBus = eventBus;
        _settingsStore = settingsStore;
        _widgetViewRegistry = widgetViewRegistry;
        _logger = logger;
        _builtInWidgets = builtInWidgets?.ToList() ?? [];
        _pluginManager = pluginManager;
        _systemIntegration = systemIntegration;
        _mediaSession = mediaSession;
        _fileShelf = fileShelf;
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

        _tabSafeTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(TabSafePollIntervalMs)
        };
        _tabSafeTimer.Tick += (_, _) => EvaluateTabSafeState();

        _followCursorTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(FollowCursorHysteresisMs)
        };
        _followCursorTimer.Tick += OnFollowCursorHysteresisElapsed;

        _snoozeTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher);
        _snoozeTimer.Tick += OnSnoozeExpired;

        _idleMemoryTrimTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromSeconds(20)
        };
        _idleMemoryTrimTimer.Tick += (_, _) => OnIdleMemoryMaintenanceTick();
    }

    public event EventHandler? SettingsRequested;
    public event EventHandler? ExitRequested;
    public event EventHandler<IReadOnlyList<string>>? FilesDropped;
    public event EventHandler<int>? VolumeWheelDelta;
    public event EventHandler? MediaToggleRequested;
    public event EventHandler<nint>? SurfaceHandleRegistered;
    public event EventHandler<nint>? SurfaceHandleUnregistered;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        SubscribeToEvents();
        _settingsStore.Changed += OnSettingsChanged;
        OpenNotchStrings.LanguageChanged += OnLanguageChanged;

        if (_pluginManager is not null)
        {
            _pluginManager.PluginsChanged += OnPluginsChanged;
            SyncActiveDeclarativePlugins();
        }

        IReadOnlyList<MonitorDescriptor> monitors = _windowInterop.EnumerateMonitors();
        await RebuildSurfacesForTopologyAsync(monitors, cancellationToken).ConfigureAwait(false);

        await RunOnUiThreadAsync(() =>
        {
            _tabSafeTimer.Interval = TimeSpan.FromMilliseconds(_settingsStore.Current.LowResourceMode ? 1500 : TabSafePollIntervalMs);
            _tabSafeTimer.Start();
            _idleMemoryTrimTimer.Start();
        }).ConfigureAwait(false);
    }

    public async Task RebuildSurfacesForTopologyAsync(
        IReadOnlyList<MonitorDescriptor> monitors,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        _lastKnownMonitors = monitors;

        await RunOnUiThreadAsync(async () =>
        {
            AppSettings settings = _settingsStore.Current;
            IReadOnlyList<MonitorDescriptor> targetMonitors = SelectTargetMonitors(monitors, settings);
            HashSet<string> desiredIds = new(targetMonitors.Select(m => m.DeviceId), StringComparer.OrdinalIgnoreCase);

            // Dispose surfaces for removed or disabled monitors
            foreach (string existingId in _surfaces.Keys.ToList())
            {
                if (!desiredIds.Contains(existingId) && _surfaces.TryRemove(existingId, out SurfaceEntry? removed))
                {
                    await DisposeSurfaceEntryAsync(removed).ConfigureAwait(true);
                }
            }

            // Create or update surfaces for desired monitors
            foreach (MonitorDescriptor monitor in targetMonitors)
            {
                if (_surfaces.TryGetValue(monitor.DeviceId, out SurfaceEntry? existing))
                {
                    existing.Monitor = monitor;
                    existing.Window.UpdateMonitor(monitor);
                    RecomputeAndApplySurfaceGeometry(existing);
                }
                else
                {
                    SurfaceEntry created = CreateSurfaceEntry(monitor, settings);
                    _surfaces[monitor.DeviceId] = created;
                    if (!_isSessionLocked && !_isSnoozedHidden)
                    {
                        created.Window.ShowSurface();
                    }

                    if (created.Window.WindowHandle != nint.Zero)
                    {
                        SurfaceHandleRegistered?.Invoke(this, created.Window.WindowHandle);
                    }
                }
            }
        }).ConfigureAwait(false);
    }

    public INotchStateMachine? GetStateMachine(string monitorId)
    {
        if (string.IsNullOrWhiteSpace(monitorId))
        {
            return null;
        }

        return _surfaces.TryGetValue(monitorId, out SurfaceEntry? entry) ? entry.StateMachine : null;
    }

    public IReadOnlyList<INotchStateMachine> GetAllStateMachines()
    {
        return _surfaces.Values.Select(e => (INotchStateMachine)e.StateMachine).ToList();
    }

    public IReadOnlyList<nint> GetAllWindowHandles()
    {
        return _surfaces.Values
            .Select(e => e.Window.WindowHandle)
            .Where(h => h != nint.Zero)
            .ToList();
    }

    /// <summary>
    /// Notifies the host that the cursor moved to <paramref name="monitorDeviceId"/> under <see cref="MultiMonitorStrategy.FollowCursor"/>.
    /// Applies a 400 ms anti-flicker hysteresis and never moves while expanded, pinned, or dragging.
    /// </summary>
    public void NotifyCursorMonitorChanged(string monitorDeviceId)
    {
        if (_settingsStore.Current.MultiMonitorStrategy != MultiMonitorStrategy.FollowCursor ||
            string.IsNullOrWhiteSpace(monitorDeviceId))
        {
            return;
        }

        _ = RunOnUiThreadAsync(() =>
        {
            if (_surfaces.ContainsKey(monitorDeviceId))
            {
                _followCursorTimer.Stop();
                _pendingCursorMonitorId = null;
                return;
            }

            // Never relocate while the user is actively interacting with the expanded panel or dragging
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                if (entry.StateMachine.CurrentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded or NotchVisualState.DragDropTarget)
                {
                    return;
                }
            }

            _pendingCursorMonitorId = monitorDeviceId;
            _followCursorTimer.Stop();
            _followCursorTimer.Start();
        });
    }

    /// <summary>
    /// Toggles or opens the expanded panel on the primary/active surface (used by global hotkeys).
    /// </summary>
    public void ToggleExpanded(NotchPanelTab? preferredTab = null)
    {
        _ = RunOnUiThreadAsync(() =>
        {
            SurfaceEntry? primary = _surfaces.Values.FirstOrDefault(s => s.Monitor.IsPrimary) ?? _surfaces.Values.FirstOrDefault();
            if (primary is null)
            {
                return;
            }

            if (primary.StateMachine.CurrentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded && preferredTab is null)
            {
                primary.StateMachine.TryTransition(new NotchStateRequest(NotchVisualState.IdleDocked, "GlobalHotkeyCollapse", Force: true));
            }
            else
            {
                primary.StateMachine.TryTransition(new NotchStateRequest(
                    NotchVisualState.ExpandedPanel,
                    "GlobalHotkeyExpand",
                    PreferredTab: preferredTab,
                    Force: true));
            }
        });
    }

    public void TogglePin()
    {
        _ = RunOnUiThreadAsync(() =>
        {
            SurfaceEntry? primary = _surfaces.Values.FirstOrDefault(s => s.Monitor.IsPrimary) ?? _surfaces.Values.FirstOrDefault();
            if (primary is null)
            {
                return;
            }

            NotchVisualState next = primary.StateMachine.CurrentState == NotchVisualState.PinnedExpanded
                ? NotchVisualState.ExpandedPanel
                : NotchVisualState.PinnedExpanded;

            primary.StateMachine.TryTransition(new NotchStateRequest(next, "GlobalHotkeyPin", Force: true));
        });
    }

    private List<MonitorDescriptor> SelectTargetMonitors(IReadOnlyList<MonitorDescriptor> monitors, AppSettings settings)
    {
        if (monitors.Count == 0)
        {
            return [];
        }

        MonitorDescriptor primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];

        return settings.MultiMonitorStrategy switch
        {
            MultiMonitorStrategy.PrimaryOnly => [primary],

            MultiMonitorStrategy.PinnedMonitor =>
                !string.IsNullOrWhiteSpace(settings.PinnedMonitorId) &&
                monitors.FirstOrDefault(m => string.Equals(m.DeviceId, settings.PinnedMonitorId, StringComparison.OrdinalIgnoreCase)) is { } pinned
                    ? [pinned]
                    : [primary],

            MultiMonitorStrategy.FollowCursor =>
                !string.IsNullOrWhiteSpace(_pendingCursorMonitorId) &&
                monitors.FirstOrDefault(m => string.Equals(m.DeviceId, _pendingCursorMonitorId, StringComparison.OrdinalIgnoreCase)) is { } cursorMon
                    ? [cursorMon]
                    : (_surfaces.Values.FirstOrDefault() is { } current &&
                       monitors.FirstOrDefault(m => string.Equals(m.DeviceId, current.Monitor.DeviceId, StringComparison.OrdinalIgnoreCase)) is { } currentMatch
                        ? [currentMatch]
                        : [primary]),

            MultiMonitorStrategy.PerMonitorIndependent =>
                monitors.Where(m => !settings.MonitorProfiles.TryGetValue(m.DeviceId, out MonitorProfile? profile) || profile.Enabled).ToList(),

            _ => [primary]
        };
    }

    private SurfaceEntry CreateSurfaceEntry(MonitorDescriptor monitor, AppSettings settings)
    {
        var sm = new NotchStateMachine(monitor.DeviceId);
        var window = new NotchWindow(monitor, sm, _windowInterop, settings);

        var hudTimer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(DefaultHudDwellMs)
        };

        var entry = new SurfaceEntry
        {
            Monitor = monitor,
            StateMachine = sm,
            Window = window,
            HudExpireTimer = hudTimer
        };

        hudTimer.Tick += (_, _) =>
        {
            hudTimer.Stop();
            sm.ExpireTransientHud();
        };

        sm.StateChanged += (_, args) => OnStateMachineChanged(entry, args);

        window.SettingsRequested += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);
        window.ExitRequested += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);
        window.FilesDropped += (_, paths) => HandleFilesDropped(paths);
        window.VolumeWheelDelta += (_, delta) => HandleVolumeWheel(delta);
        window.MediaToggleRequested += (_, _) => HandleMediaToggle();
        window.AnchorModeSwitchRequested += (_, mode) => HandleAnchorModeSwitch(monitor.DeviceId, mode);
        window.SnoozeHideRequested += (_, duration) => HandleSnoozeHide(duration);
        window.LumenActionRequested += (_, actionId) => _ = _eventBus.PublishAsync(new LumenQuickActionEvent(actionId));
        window.SettledIdle += (_, _) => OnSurfaceSettledIdle();
        window.WeatherBadgeClicked += (_, _) =>
        {
            sm.SetActiveTab(NotchPanelTab.Utilities);
            sm.TryTransition(new NotchStateRequest(NotchVisualState.ExpandedPanel, "WeatherBadgeClick", PreferredTab: NotchPanelTab.Utilities, Force: true));
        };

        if (!string.IsNullOrWhiteSpace(_lastWeatherBadgeText))
        {
            window.UpdateWeatherBadge(_lastWeatherBadgeText, _lastWeatherTooltip);
        }

        window.UpdateDockPages(BuildOrderedDockPages(settings), GetActivePageKey(sm));

        return entry;
    }

    private void OnStateMachineChanged(SurfaceEntry entry, NotchStateTransitionEventArgs args)
    {
        _ = RunOnUiThreadAsync(() =>
        {
            AppSettings settings = _settingsStore.Current;
            NotchPanelTab resolvedTab = args.ActiveTab ?? entry.StateMachine.ActiveTab;
            string? activePluginWidgetId = args.ActivePluginWidgetId;
            NotchGeometrySnapshot geometry = NotchGeometryBuilder.ComputeTargetGeometry(
                args.NewState,
                settings.AnchorMode,
                entry.Monitor,
                settings,
                entry.IsMaximizedBrowserActive,
                _isLyricsExpanded,
                resolvedTab);

            object? leftPill = args.NewState == NotchVisualState.IdleActiveCompact
                ? ResolveSlotContent(WidgetRegion.LeftPill, activeTab: null)
                : null;

            object? rightPill = args.NewState == NotchVisualState.IdleActiveCompact
                ? ResolveSlotContent(WidgetRegion.RightPill, activeTab: null)
                : null;

            object? hoverPreview = args.NewState == NotchVisualState.HoverPreview
                ? ResolveSlotContent(WidgetRegion.HoverPreview, activeTab: null)
                : null;

            object? expanded = args.NewState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded
                ? ResolveSlotContent(WidgetRegion.ExpandedPanel, activeTab: resolvedTab, activePluginWidgetId: activePluginWidgetId)
                : null;

            entry.Window.ApplyStateTransition(args, geometry, leftPill, rightPill, hoverPreview, expanded);

            if (args.NewState == NotchVisualState.HudOverlay && args.ActiveHud is { } hud)
            {
                int dwell = Math.Clamp(hud.DwellMs > 0 ? hud.DwellMs : DefaultHudDwellMs, 400, 10000);
                entry.HudExpireTimer.Interval = TimeSpan.FromMilliseconds(dwell);
                entry.HudExpireTimer.Stop();
                entry.HudExpireTimer.Start();
            }
            else
            {
                entry.HudExpireTimer.Stop();
            }
        });
    }

    private void SubscribeToEvents()
    {
        _eventSubscriptions.Add(_eventBus.Subscribe<FullscreenStateChangedEvent>(OnFullscreenChangedAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<ExplorerRestartedEvent>(OnExplorerRestartedAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<DisplayTopologyChangedEvent>(OnDisplayTopologyChangedAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<SessionLockChangedEvent>(OnSessionLockChangedAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<VolumeChangedEvent>(OnVolumeChangedAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<BrightnessChangedEvent>(OnBrightnessChangedAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<PowerStatusChangedEvent>(OnPowerStatusChangedAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<BluetoothBatteryEvent>(OnBluetoothBatteryAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<LockKeyStateChangedEvent>(OnLockKeyChangedAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<KeyboardLayoutChangedEvent>(OnKeyboardLayoutChangedAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<SystemNotificationReceivedEvent>(OnSystemNotificationAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<LocalCliNotifyEvent>(OnLocalCliNotifyAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<MediaTrackChangedEvent>(OnMediaTrackChangedAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<NotchLayoutPreferenceChangedEvent>(OnLayoutPreferenceChangedAsync));
        _eventSubscriptions.Add(_eventBus.Subscribe<WeatherUpdatedEvent>(OnWeatherUpdatedAsync));
    }

    private async ValueTask OnWeatherUpdatedAsync(WeatherUpdatedEvent ev, CancellationToken ct)
    {
        if (ev.Snapshot is { } snap)
        {
            string icon = snap.WeatherCode switch
            {
                0 => "☀",
                1 or 2 => "⛅",
                3 => "☁",
                45 or 48 => "🌫",
                >= 51 and <= 67 or >= 80 and <= 82 => "🌧",
                >= 71 and <= 77 or 85 or 86 => "❄",
                >= 95 => "⛈",
                _ => "🌤"
            };
            _lastWeatherBadgeText = $"{icon} {Math.Round(snap.TemperatureCelsius):0}°";
            _lastWeatherTooltip = OpenNotchStrings.Format(
                "{0} · {1:0.0}°C ({2}) · Clic para abrir Clima",
                "{0} · {1:0.0}°C ({2}) · Click to open Weather",
                snap.LocationLabel, snap.TemperatureCelsius, snap.ConditionSummary);
        }
        else
        {
            _lastWeatherBadgeText = null;
            _lastWeatherTooltip = null;
        }

        await RunOnUiThreadAsync(() =>
        {
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                entry.Window.UpdateWeatherBadge(_lastWeatherBadgeText, _lastWeatherTooltip);
            }
        }).ConfigureAwait(false);
    }

    private async ValueTask OnLayoutPreferenceChangedAsync(NotchLayoutPreferenceChangedEvent ev, CancellationToken ct)
    {
        _isLyricsExpanded = ev.IsLyricsExpanded;
        await RunOnUiThreadAsync(() =>
        {
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                if (entry.StateMachine.CurrentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded)
                {
                    RecomputeAndApplySurfaceGeometry(entry);
                }
            }
        }).ConfigureAwait(false);
    }

    private ValueTask OnFullscreenChangedAsync(FullscreenStateChangedEvent ev, CancellationToken ct)
    {
        if (!_settingsStore.Current.HideInFullscreen)
        {
            return ValueTask.CompletedTask;
        }

        if (_surfaces.TryGetValue(ev.MonitorId, out SurfaceEntry? entry))
        {
            entry.StateMachine.SetMonitorFullscreen(ev.IsFullscreen);
        }

        return ValueTask.CompletedTask;
    }

    private async ValueTask OnExplorerRestartedAsync(ExplorerRestartedEvent ev, CancellationToken ct)
    {
        await RunOnUiThreadAsync(() =>
        {
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                entry.Window.ReassertZOrder();
            }
        }).ConfigureAwait(false);
    }

    private async ValueTask OnDisplayTopologyChangedAsync(DisplayTopologyChangedEvent ev, CancellationToken ct)
    {
        await RebuildSurfacesForTopologyAsync(ev.Monitors, ct).ConfigureAwait(false);
    }

    private async ValueTask OnSessionLockChangedAsync(SessionLockChangedEvent ev, CancellationToken ct)
    {
        _isSessionLocked = ev.IsLocked;
        await RunOnUiThreadAsync(() =>
        {
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                if (ev.IsLocked)
                {
                    entry.Window.HideSurface();
                }
                else if (!_isSnoozedHidden)
                {
                    entry.Window.ShowSurface();
                }
            }
        }).ConfigureAwait(false);
    }

    private ValueTask OnVolumeChangedAsync(VolumeChangedEvent ev, CancellationToken ct)
    {
        AppSettings settings = _settingsStore.Current;
        if (!settings.EnableVolumeHud)
        {
            return ValueTask.CompletedTask;
        }

        int pct = (int)Math.Round(Math.Clamp(ev.VolumeScalar, 0f, 1f) * 100.0);
        var hud = new HudPresentationRequest(
            Kind: HudKind.Volume,
            Title: ev.IsMuted ? OpenNotchStrings.Pick("Silenciado", "Muted") : OpenNotchStrings.Pick("Volumen", "Volume"),
            NormalizedValue: ev.IsMuted ? 0.0 : Math.Clamp(ev.VolumeScalar, 0f, 1f),
            ValueLabel: ev.IsMuted ? "0%" : $"{pct}%",
            IconGlyph: ev.IsMuted ? "\uE74F" : null,
            IsWarning: ev.IsMuted,
            Priority: 150,
            DwellMs: Math.Clamp(settings.HudDwellMs, 600, 5000),
            AllowOverFullscreen: settings.AllowCriticalHudOverFullscreen);

        PushHudToSurfaces(hud);
        return ValueTask.CompletedTask;
    }

    private ValueTask OnBrightnessChangedAsync(BrightnessChangedEvent ev, CancellationToken ct)
    {
        AppSettings settings = _settingsStore.Current;
        if (!settings.EnableBrightnessHud)
        {
            return ValueTask.CompletedTask;
        }

        int pct = Math.Clamp(ev.Percentage, 0, 100);
        var hud = new HudPresentationRequest(
            Kind: HudKind.Brightness,
            Title: OpenNotchStrings.Pick("Brillo", "Brightness"),
            NormalizedValue: pct / 100.0,
            ValueLabel: $"{pct}%",
            IconGlyph: "\uE706",
            Priority: 140,
            DwellMs: Math.Clamp(settings.HudDwellMs, 600, 5000),
            AllowOverFullscreen: settings.AllowCriticalHudOverFullscreen);

        PushHudToSurfaces(hud, targetHMonitor: ev.HMonitor);
        return ValueTask.CompletedTask;
    }

    private async ValueTask OnPowerStatusChangedAsync(PowerStatusChangedEvent ev, CancellationToken ct)
    {
        AppSettings settings = _settingsStore.Current;
        PowerStatusSnapshot power = ev.Status;

        await RunOnUiThreadAsync(() =>
        {
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                entry.Window.SetEnergySaverActive(power.IsEnergySaverActive);

                if (power.HasBattery && !power.IsOnAcPower && power.BatteryPercent < 15)
                {
                    entry.Window.UpdateStatusRing(true, power.BatteryPercent / 100.0, NotchDesignTokens.OledDanger);
                }
            }
        }).ConfigureAwait(false);

        bool acToggled = _hasSeenPowerStatus && _lastAcPowerState != power.IsOnAcPower;
        _lastAcPowerState = power.IsOnAcPower;
        _hasSeenPowerStatus = true;

        if (settings.EnableBatteryHud && power.HasBattery && (acToggled || (!power.IsOnAcPower && power.BatteryPercent <= 15)))
        {
            bool low = !power.IsOnAcPower && power.BatteryPercent <= 15;
            string title = power.IsCharging
                ? "Cargando batería"
                : (low ? "Batería baja" : "En batería");

            var hud = new HudPresentationRequest(
                Kind: HudKind.Battery,
                Title: title,
                NormalizedValue: Math.Clamp(power.BatteryPercent / 100.0, 0.0, 1.0),
                ValueLabel: $"{power.BatteryPercent}%",
                IconGlyph: power.IsCharging ? "\uE83E" : "\uE83F",
                IsWarning: low,
                Priority: low ? 210 : 120,
                DwellMs: DefaultHudDwellMs,
                AllowOverFullscreen: low || settings.AllowCriticalHudOverFullscreen);

            PushHudToSurfaces(hud);
        }
    }

    private ValueTask OnBluetoothBatteryAsync(BluetoothBatteryEvent ev, CancellationToken ct)
    {
        AppSettings settings = _settingsStore.Current;
        if (!settings.EnableBluetoothHud)
        {
            return ValueTask.CompletedTask;
        }

        string subtitle = ev.Device.IsConnected ? "Conectado" : "Desconectado";
        double? normalized = ev.Device.BatteryPercent.HasValue
            ? Math.Clamp(ev.Device.BatteryPercent.Value / 100.0, 0.0, 1.0)
            : null;

        var hud = new HudPresentationRequest(
            Kind: HudKind.Bluetooth,
            Title: ev.Device.Name,
            Subtitle: subtitle,
            NormalizedValue: normalized,
            ValueLabel: ev.Device.BatteryPercent.HasValue ? $"{ev.Device.BatteryPercent.Value}%" : subtitle,
            IconGlyph: "\uE702",
            Priority: 130,
            DwellMs: 2200,
            AllowOverFullscreen: false);

        PushHudToSurfaces(hud);
        return ValueTask.CompletedTask;
    }

    private ValueTask OnLockKeyChangedAsync(LockKeyStateChangedEvent ev, CancellationToken ct)
    {
        AppSettings settings = _settingsStore.Current;
        if (!settings.EnableCapsLockHud)
        {
            return ValueTask.CompletedTask;
        }

        string label = ev.KeyKind == HudKind.NumLock ? "Bloq Num" : "Bloq Mayús";
        var hud = new HudPresentationRequest(
            Kind: ev.KeyKind,
            Title: $"{label} {(ev.IsOn ? "activado" : "desactivado")}",
            ValueLabel: ev.IsOn ? "ON" : "OFF",
            IconGlyph: ev.KeyKind == HudKind.NumLock ? "\uE8EF" : "\uE751",
            Priority: 110,
            DwellMs: 1400);

        PushHudToSurfaces(hud);
        return ValueTask.CompletedTask;
    }

    private ValueTask OnKeyboardLayoutChangedAsync(KeyboardLayoutChangedEvent ev, CancellationToken ct)
    {
        AppSettings settings = _settingsStore.Current;
        if (!settings.EnableKeyboardLayoutHud)
        {
            return ValueTask.CompletedTask;
        }

        var hud = new HudPresentationRequest(
            Kind: HudKind.KeyboardLayout,
            Title: "Distribución de teclado",
            ValueLabel: ev.LayoutTag,
            IconGlyph: "\uE765",
            Priority: 105,
            DwellMs: 1400);

        PushHudToSurfaces(hud);
        return ValueTask.CompletedTask;
    }

    private ValueTask OnSystemNotificationAsync(SystemNotificationReceivedEvent ev, CancellationToken ct)
    {
        AppSettings settings = _settingsStore.Current;
        if (!settings.EnableWindowsNotificationsOptIn)
        {
            return ValueTask.CompletedTask;
        }

        SystemNotificationItem n = ev.Notification;
        string subtitle = n.IsMasked ? "Contenido protegido" : n.Body;

        var hud = new HudPresentationRequest(
            Kind: HudKind.Notification,
            Title: string.IsNullOrWhiteSpace(n.Title) ? n.AppDisplayName : n.Title,
            Subtitle: subtitle,
            ValueLabel: n.AppDisplayName,
            IconGlyph: "\uEA8F",
            Priority: 125,
            DwellMs: 2800);

        PushHudToSurfaces(hud);
        return ValueTask.CompletedTask;
    }

    private ValueTask OnLocalCliNotifyAsync(LocalCliNotifyEvent ev, CancellationToken ct)
    {
        var hud = new HudPresentationRequest(
            Kind: HudKind.Custom,
            Title: ev.Title,
            Subtitle: ev.Body,
            IconGlyph: "\uE946",
            Priority: 135,
            DwellMs: Math.Clamp(ev.DwellMs, 800, 10000));

        PushHudToSurfaces(hud);

        // Play a soft, tranquil chime for notch-exclusive notifications (Pomodoro, timers, hydration, alerts)
        string title = ev.Title ?? string.Empty;
        if (title.Contains("Pomodoro", StringComparison.OrdinalIgnoreCase))
        {
            _windowInterop.PlayGentleChime(GentleChimeKind.PomodoroComplete);
            _ = RunOnUiThreadAsync(() =>
            {
                foreach (SurfaceEntry entry in _surfaces.Values)
                {
                    entry.Window.NotifyLumenPomodoroCompleted();
                }
            });
        }
        else if (title.Contains("Temporizador", StringComparison.OrdinalIgnoreCase) ||
                 title.Contains("Alarma", StringComparison.OrdinalIgnoreCase))
        {
            _windowInterop.PlayGentleChime(GentleChimeKind.TimerComplete);
        }
        else
        {
            _windowInterop.PlayGentleChime(GentleChimeKind.GentleAlert);
        }

        return ValueTask.CompletedTask;
    }

    private async ValueTask OnMediaTrackChangedAsync(MediaTrackChangedEvent ev, CancellationToken ct)
    {
        bool isActive = ev.Snapshot is { Status: MediaPlaybackStatus.Playing or MediaPlaybackStatus.Paused };
        bool isPlaying = ev.Snapshot is { Status: MediaPlaybackStatus.Playing };

        OklchColorExtractor.ExtractedDynamicColors? dynamicColors =
            ev.Snapshot?.Thumbnail is { IsEmpty: false } thumb
                ? OklchColorExtractor.Extract(thumb)
                : null;

        foreach (SurfaceEntry entry in _surfaces.Values)
        {
            entry.StateMachine.SetBackgroundActivity("media", isActive);
        }

        await RunOnUiThreadAsync(() =>
        {
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                entry.Window.SetDynamicAlbumColors(dynamicColors?.SurfaceTint, dynamicColors?.AccessibleAccent);
                entry.Window.SetMediaPlayingHint(isPlaying);

                if (isPlaying && _settingsStore.Current.EnableStatusRing)
                {
                    entry.Window.UpdateStatusRing(true, 1.0, dynamicColors?.AccessibleAccent);
                }
                else
                {
                    entry.Window.UpdateStatusRing(false, 0.0);
                }
            }
        }).ConfigureAwait(false);
    }

    private void PushHudToSurfaces(HudPresentationRequest hud, nint targetHMonitor = default)
    {
        foreach (SurfaceEntry entry in _surfaces.Values)
        {
            if (targetHMonitor != nint.Zero && entry.Monitor.HMonitor != targetHMonitor)
            {
                continue;
            }

            entry.StateMachine.PushTransientHud(hud);
        }
    }

    private void EvaluateTabSafeState()
    {
        AppSettings settings = _settingsStore.Current;
        bool checkTabSafe = settings.TabAvoidance != TabAvoidanceMode.Off;

        foreach (SurfaceEntry entry in _surfaces.Values)
        {
            if (entry.StateMachine.CurrentState == NotchVisualState.HiddenFullscreen)
            {
                continue;
            }

            bool isMaxBrowser = checkTabSafe && _windowInterop.IsForegroundWindowMaximizedBrowser(entry.Monitor.HMonitor);
            if (isMaxBrowser != entry.IsMaximizedBrowserActive)
            {
                entry.IsMaximizedBrowserActive = isMaxBrowser;
                RecomputeAndApplySurfaceGeometry(entry);
            }
        }
    }

    private void RecomputeAndApplySurfaceGeometry(SurfaceEntry entry)
    {
        AppSettings settings = _settingsStore.Current;
        NotchGeometrySnapshot geometry = NotchGeometryBuilder.ComputeTargetGeometry(
            entry.StateMachine.CurrentState,
            settings.AnchorMode,
            entry.Monitor,
            settings,
            entry.IsMaximizedBrowserActive,
            _isLyricsExpanded,
            entry.StateMachine.ActiveTab);

        entry.Window.ApplyGeometry(geometry);
    }

    private void OnLanguageChanged(object? sender, string lang)
    {
        _ = RunOnUiThreadAsync(() =>
        {
            IReadOnlyList<NotchDockPageDescriptor> orderedPages = BuildOrderedDockPages(_settingsStore.Current);
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                entry.Window.UpdateDockPages(orderedPages, GetActivePageKey(entry.StateMachine));
            }
        });
    }

    private void OnSettingsChanged(object? sender, AppSettings updatedSettings)
    {
        _ = RunOnUiThreadAsync(async () =>
        {
            _tabSafeTimer.Interval = TimeSpan.FromMilliseconds(updatedSettings.LowResourceMode ? 1500 : TabSafePollIntervalMs);
            IReadOnlyList<NotchDockPageDescriptor> orderedPages = BuildOrderedDockPages(updatedSettings);
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                entry.Window.ApplySettings(updatedSettings);
                entry.Window.UpdateDockPages(orderedPages, GetActivePageKey(entry.StateMachine));
                RecomputeAndApplySurfaceGeometry(entry);
            }

            bool topologyChanged = updatedSettings.MultiMonitorStrategy != _lastMultiMonitorStrategy ||
                                   !string.Equals(updatedSettings.PinnedMonitorId, _lastPinnedMonitorId, StringComparison.OrdinalIgnoreCase) ||
                                   updatedSettings.MonitorProfiles.Count != _lastMonitorProfilesCount;

            if (topologyChanged && _lastKnownMonitors.Count > 0)
            {
                _lastMultiMonitorStrategy = updatedSettings.MultiMonitorStrategy;
                _lastPinnedMonitorId = updatedSettings.PinnedMonitorId;
                _lastMonitorProfilesCount = updatedSettings.MonitorProfiles.Count;
                await RebuildSurfacesForTopologyAsync(_lastKnownMonitors).ConfigureAwait(true);
            }
        });
    }

    private readonly Dictionary<string, IDeclarativePluginWidget> _subscribedPluginWidgets = new(StringComparer.OrdinalIgnoreCase);

    private void SyncActiveDeclarativePlugins()
    {
        if (_pluginManager is null)
        {
            return;
        }

        IReadOnlyList<IDeclarativePluginWidget> activeWidgets = _pluginManager.ActivePluginWidgets;
        HashSet<string> activeIds = new(activeWidgets.Select(w => w.Descriptor.WidgetId), StringComparer.OrdinalIgnoreCase);

        // Unsubscribe and unregister plugins that were disabled or unloaded
        List<string> removedIds = _subscribedPluginWidgets.Keys
            .Where(id => !activeIds.Contains(id))
            .ToList();

        foreach (string removedId in removedIds)
        {
            if (_subscribedPluginWidgets.Remove(removedId, out IDeclarativePluginWidget? removedWidget))
            {
                removedWidget.PresentationInvalidated -= OnPluginPresentationInvalidated;
            }

            if (_widgetViewRegistry is WidgetViewRegistry registryToClean)
            {
                registryToClean.UnregisterDeclarativeWidget(removedId);
            }
        }

        if (_widgetViewRegistry is WidgetViewRegistry concreteRegistry)
        {
            foreach (IDeclarativePluginWidget pluginWidget in activeWidgets)
            {
                string widgetId = pluginWidget.Descriptor.WidgetId;
                concreteRegistry.RegisterDeclarativeWidget(pluginWidget);

                if (_subscribedPluginWidgets.TryGetValue(widgetId, out IDeclarativePluginWidget? existing))
                {
                    if (!ReferenceEquals(existing, pluginWidget))
                    {
                        existing.PresentationInvalidated -= OnPluginPresentationInvalidated;
                        pluginWidget.PresentationInvalidated += OnPluginPresentationInvalidated;
                        _subscribedPluginWidgets[widgetId] = pluginWidget;
                    }
                }
                else
                {
                    pluginWidget.PresentationInvalidated += OnPluginPresentationInvalidated;
                    _subscribedPluginWidgets[widgetId] = pluginWidget;
                }
            }
        }
    }

    private void OnPluginPresentationInvalidated(object? sender, EventArgs e)
    {
        RefreshExpandedSurfacesForPlugins();
    }

    private void OnPluginsChanged(object? sender, EventArgs e)
    {
        SyncActiveDeclarativePlugins();
        RefreshExpandedSurfacesForPlugins();
    }

    private static string GetActivePageKey(INotchStateMachine stateMachine)
    {
        return !string.IsNullOrWhiteSpace(stateMachine.ActivePluginWidgetId)
            ? NotchPageKeys.ForPluginWidget(stateMachine.ActivePluginWidgetId)
            : NotchPageKeys.ForBuiltIn(stateMachine.ActiveTab);
    }

    private IReadOnlyList<NotchDockPageDescriptor> BuildOrderedDockPages(AppSettings settings)
    {
        HashSet<string> disabled = new(settings.DisabledWidgets, StringComparer.OrdinalIgnoreCase);

        // 1. Collect enabled built-in windows
        List<NotchPanelTab> enabledTabs = settings.EnabledTabs.Count > 0
            ? settings.EnabledTabs
            : [.. NotchPageKeys.DefaultBuiltInOrder];

        var availableByKey = new Dictionary<string, NotchDockPageDescriptor>(StringComparer.OrdinalIgnoreCase);
        var defaultOrderKeys = new List<string>();

        foreach (NotchPanelTab tab in enabledTabs)
        {
            string key = NotchPageKeys.ForBuiltIn(tab);
            if (!availableByKey.ContainsKey(key))
            {
                (string glyph, string title) = NotchPageKeys.GetBuiltInMetadata(tab);
                availableByKey[key] = new NotchDockPageDescriptor(
                    PageKey: key,
                    Title: title,
                    IconGlyph: glyph,
                    IsPlugin: false,
                    BuiltInTab: tab);
                defaultOrderKeys.Add(key);
            }
        }

        // 2. Collect active standalone plugin windows (EmbedInPreferredTab == false)
        if (_pluginManager is not null)
        {
            foreach (IDeclarativePluginWidget pluginWidget in _pluginManager.ActivePluginWidgets)
            {
                IWidgetDescriptor desc = pluginWidget.Descriptor;
                if (!disabled.Contains(desc.WidgetId) &&
                    desc.SupportedRegions.Contains(WidgetRegion.ExpandedPanel) &&
                    !desc.EmbedInPreferredTab)
                {
                    string key = NotchPageKeys.ForPluginWidget(desc.WidgetId);
                    if (!availableByKey.ContainsKey(key))
                    {
                        availableByKey[key] = new NotchDockPageDescriptor(
                            PageKey: key,
                            Title: string.IsNullOrWhiteSpace(desc.DisplayName) ? desc.WidgetId : desc.DisplayName,
                            IconGlyph: string.IsNullOrWhiteSpace(desc.TabIconGlyph) ? "\uEA86" : desc.TabIconGlyph,
                            IsPlugin: true,
                            BuiltInTab: null,
                            PluginWidgetId: desc.WidgetId);
                        defaultOrderKeys.Add(key);
                    }
                }
            }
        }

        // 3. Apply custom user drag-and-drop page order if configured
        var ordered = new List<NotchDockPageDescriptor>(availableByKey.Count);
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (settings.NotchPageOrder is { Count: > 0 })
        {
            foreach (string key in settings.NotchPageOrder)
            {
                if (availableByKey.TryGetValue(key, out NotchDockPageDescriptor? page) && added.Add(key))
                {
                    ordered.Add(page);
                }
            }
        }

        // Append any newly installed standalone plugins or tabs not yet listed in NotchPageOrder
        foreach (string key in defaultOrderKeys)
        {
            if (availableByKey.TryGetValue(key, out NotchDockPageDescriptor? page) && added.Add(key))
            {
                ordered.Add(page);
            }
        }

        return ordered;
    }

    private void RefreshExpandedSurfacesForPlugins()
    {
        _ = RunOnUiThreadAsync(() =>
        {
            AppSettings settings = _settingsStore.Current;
            IReadOnlyList<NotchDockPageDescriptor> orderedPages = BuildOrderedDockPages(settings);
            HashSet<string> activePluginWidgetIds = _pluginManager is not null
                ? new HashSet<string>(_pluginManager.ActivePluginWidgets.Select(w => w.Descriptor.WidgetId), StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                // If user disabled the standalone plugin currently displayed, fall back cleanly to the first built-in tab
                if (!string.IsNullOrWhiteSpace(entry.StateMachine.ActivePluginWidgetId) &&
                    !activePluginWidgetIds.Contains(entry.StateMachine.ActivePluginWidgetId))
                {
                    NotchPanelTab fallbackTab = settings.EnabledTabs.Count > 0 ? settings.EnabledTabs[0] : NotchPanelTab.Media;
                    entry.Window.UpdateDockPages(orderedPages, NotchPageKeys.ForBuiltIn(fallbackTab));
                    entry.StateMachine.SetActiveTab(fallbackTab);
                    continue;
                }

                entry.Window.UpdateDockPages(orderedPages, GetActivePageKey(entry.StateMachine));

                if (entry.StateMachine.CurrentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded)
                {
                    entry.Window.UpdateExpandedContent(
                        entry.StateMachine.ActiveTab,
                        ResolveSlotContent(WidgetRegion.ExpandedPanel, entry.StateMachine.ActiveTab, entry.StateMachine.ActivePluginWidgetId),
                        entry.StateMachine.ActivePluginWidgetId);
                }
                else
                {
                    // Detach stale composite plugin containers on collapsed surfaces so built-in views stay parent-free
                    entry.Window.DetachExpandedContent();
                }
            }
        });
    }

    private object? ResolveSlotContent(WidgetRegion region, NotchPanelTab? activeTab, string? activePluginWidgetId = null)
    {
        AppSettings settings = _settingsStore.Current;
        HashSet<string> disabled = new(settings.DisabledWidgets, StringComparer.OrdinalIgnoreCase);

        // 0. Dedicated standalone plugin window in ExpandedPanel
        if (region == WidgetRegion.ExpandedPanel && !string.IsNullOrWhiteSpace(activePluginWidgetId))
        {
            if (_pluginManager is not null)
            {
                IDeclarativePluginWidget? match = _pluginManager.ActivePluginWidgets.FirstOrDefault(w =>
                    string.Equals(w.Descriptor.WidgetId, activePluginWidgetId, StringComparison.OrdinalIgnoreCase) &&
                    !disabled.Contains(w.Descriptor.WidgetId) &&
                    w.Descriptor.SupportedRegions.Contains(region));

                if (match is not null)
                {
                    WidgetPresentationModel model = match.BuildPresentation(region);
                    object rendered = _widgetViewRegistry.ResolveDeclarativeView(model, region);
                    if (rendered is FrameworkElement element)
                    {
                        element.Margin = new Thickness(4, 2, 4, 2);
                        return new ScrollViewer
                        {
                            Tag = NotchWindow.CompositeSlotTag,
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                            Content = element
                        };
                    }

                    return rendered;
                }
            }

            return BuildEmptyTabPlaceholder(activeTab ?? NotchPanelTab.Media);
        }

        // 1. Resolve matching built-in widgets via IWidgetViewRegistry (zero direct reference to OpenNotch.Widgets)
        var builtInMatches = _builtInWidgets
            .Where(w => !disabled.Contains(w.Descriptor.WidgetId) &&
                        w.Descriptor.SupportedRegions.Contains(region) &&
                        (activeTab is null || w.Descriptor.PreferredTab == activeTab.Value))
            .OrderByDescending(w => w.Descriptor.DefaultPriority)
            .ToList();

        if (region is WidgetRegion.LeftPill or WidgetRegion.RightPill or WidgetRegion.HoverPreview)
        {
            foreach (IWidgetInstance widget in builtInMatches)
            {
                if (GetOrCreateBuiltInView(widget, region) is { } cached && cached.ViewModel.IsActive)
                {
                    return cached.View;
                }
            }

            // Fallback to declarative third-party plugins for compact pill slots
            if (_pluginManager is not null && region is WidgetRegion.LeftPill or WidgetRegion.RightPill)
            {
                foreach (IDeclarativePluginWidget pluginWidget in _pluginManager.ActivePluginWidgets)
                {
                    if (!disabled.Contains(pluginWidget.Descriptor.WidgetId) &&
                        pluginWidget.Descriptor.SupportedRegions.Contains(region))
                    {
                        WidgetPresentationModel model = pluginWidget.BuildPresentation(region);
                        if (model.IsActive)
                        {
                            return _widgetViewRegistry.ResolveDeclarativeView(model, region);
                        }
                    }
                }
            }

            return null;
        }

        // ExpandedPanel: in LowResourceMode keep ONLY the active tab in RAM (dispose other tabs immediately)
        if (settings.LowResourceMode)
        {
            HashSet<string> activeIds = new(builtInMatches.Select(w => w.Descriptor.WidgetId), StringComparer.OrdinalIgnoreCase);
            var staleKeys = _cachedBuiltInViews.Keys
                .Where(k => k.Region == WidgetRegion.ExpandedPanel && !activeIds.Contains(k.WidgetId))
                .ToList();
            foreach (var key in staleKeys)
            {
                if (_cachedBuiltInViews.Remove(key, out var cached) && cached.ViewModel is IDisposable d)
                {
                    try { d.Dispose(); } catch { }
                }
            }
        }

        // ExpandedPanel: reuse cached built-in views (zero memory leak / zero GC spikes on tab switches)
        List<object> builtInViews = [];
        foreach (IWidgetInstance widget in builtInMatches)
        {
            if (GetOrCreateBuiltInView(widget, region) is { } cached)
            {
                builtInViews.Add(cached.View);
            }
        }

        // Only embed third-party plugin cards inside a built-in tab when the plugin explicitly declares EmbedInPreferredTab = true
        List<object> pluginViews = [];
        if (_pluginManager is not null)
        {
            foreach (IDeclarativePluginWidget pluginWidget in _pluginManager.ActivePluginWidgets)
            {
                if (!disabled.Contains(pluginWidget.Descriptor.WidgetId) &&
                    pluginWidget.Descriptor.SupportedRegions.Contains(region) &&
                    pluginWidget.Descriptor.EmbedInPreferredTab &&
                    (activeTab is null || pluginWidget.Descriptor.PreferredTab == activeTab.Value))
                {
                    WidgetPresentationModel model = pluginWidget.BuildPresentation(region);
                    pluginViews.Add(_widgetViewRegistry.ResolveDeclarativeView(model, region));
                }
            }
        }

        int totalViews = builtInViews.Count + pluginViews.Count;
        if (totalViews == 1)
        {
            object single = builtInViews.Count == 1 ? builtInViews[0] : pluginViews[0];
            if (single is FrameworkElement singleElement)
            {
                singleElement.Margin = default;
                singleElement.Height = double.NaN;
                singleElement.MinHeight = 0;

                // If previously hosted inside a composite StackPanel alongside a plugin, detach cleanly first
                if (singleElement.Parent is Panel)
                {
                    NotchWindow.DetachElementFromAnyParent(singleElement);
                }
            }

            return single;
        }

        if (totalViews > 1)
        {
            // Render active plugin cards first so they are immediately visible, followed by built-in views with clean vertical scroll
            var stack = new StackPanel { Orientation = Orientation.Vertical };
            bool isFirst = true;

            foreach (object pluginView in pluginViews)
            {
                AddChildToCompositeStack(stack, pluginView, isBuiltIn: false, isFirst);
                isFirst = false;
            }

            foreach (object builtInView in builtInViews)
            {
                AddChildToCompositeStack(stack, builtInView, isBuiltIn: true, isFirst);
                isFirst = false;
            }

            return new ScrollViewer
            {
                Tag = NotchWindow.CompositeSlotTag,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 4, 0),
                Content = stack
            };
        }

        return BuildEmptyTabPlaceholder(activeTab ?? NotchPanelTab.Media);
    }

    private static void AddChildToCompositeStack(StackPanel stack, object view, bool isBuiltIn, bool isFirst)
    {
        Thickness margin = isFirst ? default : new Thickness(0, 8, 0, 0);

        if (view is FrameworkElement element)
        {
            // CRITICAL: detach cached built-in views from any previous ContentPresenter or StackPanel before reparenting
            NotchWindow.DetachElementFromAnyParent(element);
            element.Margin = margin;
            element.Height = isBuiltIn ? 180.0 : double.NaN;
            element.MinHeight = isBuiltIn ? 172.0 : 0.0;
            stack.Children.Add(element);
        }
        else
        {
            stack.Children.Add(new ContentControl { Content = view, Margin = margin });
        }
    }

    /// <summary>
    /// Rebuilds notch surfaces under the new WPF RenderMode (SoftwareOnly when LowResourceMode=true
    /// to release D3D9 GPU buffers; Default GPU when LowResourceMode=false to restore fluid 60-144 FPS),
    /// purges inactive views, compacts LOH, and trims OS working set immediately.
    /// </summary>
    public async Task ApplyRenderModeChangeAsync(bool isLowResource)
    {
        await RunOnUiThreadAsync(async () =>
        {
            if (isLowResource)
            {
                var keysToRelease = _cachedBuiltInViews.Keys
                    .Where(k => k.Region is WidgetRegion.ExpandedPanel or WidgetRegion.HoverPreview)
                    .ToList();

                foreach (var key in keysToRelease)
                {
                    if (_cachedBuiltInViews.Remove(key, out var cached) && cached.ViewModel is IDisposable d)
                    {
                        try { d.Dispose(); } catch { }
                    }
                }
            }

            if (_lastKnownMonitors.Count > 0)
            {
                foreach (string existingId in _surfaces.Keys.ToList())
                {
                    if (_surfaces.TryRemove(existingId, out SurfaceEntry? removed))
                    {
                        await DisposeSurfaceEntryAsync(removed).ConfigureAwait(true);
                    }
                }

                await RebuildSurfacesForTopologyAsync(_lastKnownMonitors).ConfigureAwait(true);
            }
        }).ConfigureAwait(false);

        await Task.Delay(250).ConfigureAwait(false);
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        _windowInterop.TrimProcessWorkingSet();
    }

    private void OnIdleMemoryMaintenanceTick()
    {
        if (_disposed || _surfaces.IsEmpty)
        {
            return;
        }

        // Only trim while ALL surfaces are peacefully idle so active interaction is never paused
        foreach (SurfaceEntry entry in _surfaces.Values)
        {
            if (entry.StateMachine.CurrentState is not (NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact or NotchVisualState.HiddenFullscreen))
            {
                return;
            }
        }

        if (_settingsStore.Current.LowResourceMode)
        {
            OnSurfaceSettledIdle();
        }
        else
        {
            _windowInterop.TrimProcessWorkingSet();
        }
    }

    private void OnSurfaceSettledIdle()
    {
        if (!_settingsStore.Current.LowResourceMode)
        {
            _windowInterop.TrimProcessWorkingSet();
            return;
        }

        // In LowResourceMode: release heavy expanded-panel & hover views/ViewModels when idle to minimize RAM
        var keysToRelease = _cachedBuiltInViews.Keys
            .Where(k => k.Region is WidgetRegion.ExpandedPanel or WidgetRegion.HoverPreview)
            .ToList();

        foreach (var key in keysToRelease)
        {
            if (_cachedBuiltInViews.Remove(key, out var cached) && cached.ViewModel is IDisposable d)
            {
                try { d.Dispose(); } catch { }
            }
        }

        foreach (SurfaceEntry entry in _surfaces.Values)
        {
            if (entry.StateMachine.CurrentState is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact)
            {
                entry.Window.UpdateExpandedContent(entry.StateMachine.ActiveTab, null);
            }
        }

        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        _windowInterop.TrimProcessWorkingSet();
    }

    private (IWidgetViewModel ViewModel, object View)? GetOrCreateBuiltInView(IWidgetInstance widget, WidgetRegion region)
    {
        var key = (widget.Descriptor.WidgetId, region);
        if (_cachedBuiltInViews.TryGetValue(key, out var existing))
        {
            return existing;
        }

        IWidgetViewModel vm = widget.CreateViewModel(region);
        object? view = _widgetViewRegistry.ResolveView(vm, region);
        if (view is null)
        {
            if (vm is IDisposable disposableVm) disposableVm.Dispose();
            return null;
        }

        var entry = (vm, view);
        _cachedBuiltInViews[key] = entry;
        return entry;
    }

    private static StackPanel BuildEmptyTabPlaceholder(NotchPanelTab tab)
    {
        return new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock
                {
                    Text = OpenNotchStrings.Format("Sin widgets activos en {0}", "No active widgets in {0}", tab),
                    FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
                    FontSize = 13,
                    Foreground = NotchDesignTokens.OledPalette.TextSecondaryBrush,
                    HorizontalAlignment = HorizontalAlignment.Center
                },
                new TextBlock
                {
                    Text = OpenNotchStrings.Pick("Activa módulos o plugins en Configuración", "Enable modules or plugins in Settings"),
                    FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
                    FontSize = 11.5,
                    Foreground = NotchDesignTokens.OledPalette.TextTertiaryBrush,
                    Margin = new Thickness(0, 4, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            }
        };
    }

    private void OnFollowCursorHysteresisElapsed(object? sender, EventArgs e)
    {
        _followCursorTimer.Stop();
        if (_lastKnownMonitors.Count > 0 && !string.IsNullOrWhiteSpace(_pendingCursorMonitorId))
        {
            _ = RebuildSurfacesForTopologyAsync(_lastKnownMonitors);
        }
    }

    private void OnSnoozeExpired(object? sender, EventArgs e)
    {
        _snoozeTimer.Stop();
        _isSnoozedHidden = false;
        if (!_isSessionLocked)
        {
            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                entry.Window.ShowSurface();
            }
        }
    }

    private void HandleSnoozeHide(TimeSpan duration)
    {
        _isSnoozedHidden = true;
        foreach (SurfaceEntry entry in _surfaces.Values)
        {
            entry.Window.HideSurface();
        }

        _snoozeTimer.Interval = duration;
        _snoozeTimer.Stop();
        _snoozeTimer.Start();
    }

    private void HandleAnchorModeSwitch(string monitorId, NotchAnchorMode mode)
    {
        _ = _settingsStore.UpdateAsync(current =>
        {
            if (current.MultiMonitorStrategy == MultiMonitorStrategy.PerMonitorIndependent)
            {
                var updatedProfiles = new Dictionary<string, MonitorProfile>(current.MonitorProfiles, StringComparer.OrdinalIgnoreCase);
                MonitorProfile baseProfile = updatedProfiles.TryGetValue(monitorId, out MonitorProfile? found)
                    ? found
                    : new MonitorProfile { MonitorDeviceId = monitorId };
                updatedProfiles[monitorId] = baseProfile with { AnchorMode = mode };
                return current with { MonitorProfiles = updatedProfiles };
            }

            return current with { AnchorMode = mode };
        });
    }

    private void HandleFilesDropped(IReadOnlyList<string> paths)
    {
        FilesDropped?.Invoke(this, paths);
        if (_fileShelf is not null)
        {
            _ = _fileShelf.AddPathsAsync(paths);
        }
    }

    private void HandleVolumeWheel(int deltaPercent)
    {
        VolumeWheelDelta?.Invoke(this, deltaPercent);
        if (_systemIntegration is not null)
        {
            _ = AdjustVolumeAsync(deltaPercent);
        }
    }

    private async Task AdjustVolumeAsync(int deltaPercent)
    {
        try
        {
            if (_systemIntegration is null)
            {
                return;
            }

            float current = await _systemIntegration.GetMasterVolumeAsync().ConfigureAwait(false);
            float next = Math.Clamp(current + (deltaPercent / 100.0f), 0.0f, 1.0f);
            await _systemIntegration.SetMasterVolumeAsync(next).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to adjust master volume via mouse wheel.");
        }
    }

    private void HandleMediaToggle()
    {
        MediaToggleRequested?.Invoke(this, EventArgs.Empty);
        if (_mediaSession is not null)
        {
            _ = _mediaSession.TogglePlayPauseAsync();
        }
    }

    private async ValueTask DisposeSurfaceEntryAsync(SurfaceEntry entry)
    {
        nint hwnd = entry.Window.WindowHandle;
        entry.HudExpireTimer.Stop();
        entry.Window.DetachAllSlotContents();
        await entry.Window.DisposeAsync().ConfigureAwait(true);
        if (hwnd != nint.Zero)
        {
            SurfaceHandleUnregistered?.Invoke(this, hwnd);
        }
    }

    private Task RunOnUiThreadAsync(Action action)
    {
        if (_dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        return _dispatcher.InvokeAsync(action).Task;
    }

    private Task RunOnUiThreadAsync(Func<Task> asyncAction)
    {
        if (_dispatcher.CheckAccess())
        {
            return asyncAction();
        }

        return _dispatcher.InvokeAsync(asyncAction).Task.Unwrap();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settingsStore.Changed -= OnSettingsChanged;
        OpenNotchStrings.LanguageChanged -= OnLanguageChanged;
        if (_pluginManager is not null)
        {
            _pluginManager.PluginsChanged -= OnPluginsChanged;
        }

        foreach (IDeclarativePluginWidget subscribedWidget in _subscribedPluginWidgets.Values)
        {
            subscribedWidget.PresentationInvalidated -= OnPluginPresentationInvalidated;
        }
        _subscribedPluginWidgets.Clear();

        foreach (IDisposable sub in _eventSubscriptions)
        {
            sub.Dispose();
        }
        _eventSubscriptions.Clear();

        await RunOnUiThreadAsync(async () =>
        {
            _tabSafeTimer.Stop();
            _followCursorTimer.Stop();
            _snoozeTimer.Stop();
            _idleMemoryTrimTimer.Stop();

            foreach (SurfaceEntry entry in _surfaces.Values)
            {
                await DisposeSurfaceEntryAsync(entry).ConfigureAwait(true);
            }

            _surfaces.Clear();

            foreach (var cached in _cachedBuiltInViews.Values)
            {
                try { if (cached.ViewModel is IDisposable disposableVm) disposableVm.Dispose(); } catch { }
            }
            _cachedBuiltInViews.Clear();
        }).ConfigureAwait(false);
    }
}
