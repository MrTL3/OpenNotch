// SPDX-License-Identifier: MPL-2.0
using OpenNotch.PluginSdk;

namespace OpenNotch.Core;

/// <summary>
/// Deterministic, thread-safe 8-state machine governing a single monitor's notch instance.
/// </summary>
public sealed class NotchStateMachine : INotchStateMachine
{
    private readonly Lock _gate = new();
    private readonly HashSet<string> _activeBackgroundSources = new(StringComparer.OrdinalIgnoreCase);

    private NotchVisualState _currentState = NotchVisualState.IdleDocked;
    private NotchPanelTab _activeTab = NotchPanelTab.Media;
    private string? _activePluginWidgetId;
    private HudPresentationRequest? _activeHud;
    private bool _isMonitorFullscreen;

    public NotchStateMachine(string monitorId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(monitorId);
        MonitorId = monitorId;
    }

    public string MonitorId { get; }

    public NotchVisualState CurrentState
    {
        get { lock (_gate) { return _currentState; } }
    }

    public NotchPanelTab ActiveTab
    {
        get { lock (_gate) { return _activeTab; } }
    }

    public string? ActivePluginWidgetId
    {
        get { lock (_gate) { return _activePluginWidgetId; } }
    }

    public HudPresentationRequest? ActiveHud
    {
        get { lock (_gate) { return _activeHud; } }
    }

    public bool HasBackgroundActivity
    {
        get { lock (_gate) { return _activeBackgroundSources.Count > 0; } }
    }

    public bool IsMonitorFullscreen
    {
        get { lock (_gate) { return _isMonitorFullscreen; } }
    }

    public event EventHandler<NotchStateTransitionEventArgs>? StateChanged;

    public bool TryTransition(NotchStateRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        NotchStateTransitionEventArgs? args = null;
        lock (_gate)
        {
            if (_isMonitorFullscreen && request.TargetState != NotchVisualState.HiddenFullscreen && !request.Force)
            {
                return false;
            }

            // PinnedExpanded only exits on explicit unpin/escape/fullscreen/force, never passive hover-out
            if (_currentState == NotchVisualState.PinnedExpanded &&
                request.TargetState is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact or NotchVisualState.HoverPreview &&
                !request.Force)
            {
                return false;
            }

            NotchVisualState target = request.TargetState;
            // Normalize collapse target based on active background activities
            if (target is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact)
            {
                target = _activeBackgroundSources.Count > 0
                    ? NotchVisualState.IdleActiveCompact
                    : NotchVisualState.IdleDocked;
            }

            if (request.PreferredTab is { } tab)
            {
                _activeTab = tab;
                _activePluginWidgetId = null;
            }

            if (target == _currentState && request.PreferredTab is null)
            {
                return false;
            }

            if (target != NotchVisualState.HudOverlay)
            {
                _activeHud = null;
            }

            NotchVisualState previous = _currentState;
            _currentState = target;
            args = new NotchStateTransitionEventArgs(MonitorId, previous, _currentState, request.Reason, _activeHud, _activeTab, _activePluginWidgetId);
        }

        StateChanged?.Invoke(this, args);
        return true;
    }

    public bool PushTransientHud(HudPresentationRequest hudRequest)
    {
        ArgumentNullException.ThrowIfNull(hudRequest);

        NotchStateTransitionEventArgs? args = null;
        lock (_gate)
        {
            if (_isMonitorFullscreen && !hudRequest.AllowOverFullscreen)
            {
                return false;
            }

            // Do not hijack DragDropTarget or PinnedExpanded for low-priority HUDs
            if (_currentState is NotchVisualState.DragDropTarget or NotchVisualState.PinnedExpanded or NotchVisualState.ExpandedPanel &&
                hudRequest.Priority < 200)
            {
                return false;
            }

            // Respect HUD priority arbitration if another HUD is active
            if (_currentState == NotchVisualState.HudOverlay &&
                _activeHud is not null &&
                hudRequest.Priority < _activeHud.Priority)
            {
                return false;
            }

            NotchVisualState previous = _currentState;
            _activeHud = hudRequest;
            _currentState = NotchVisualState.HudOverlay;
            args = new NotchStateTransitionEventArgs(MonitorId, previous, _currentState, $"Hud:{hudRequest.Kind}", _activeHud, _activeTab);
        }

        StateChanged?.Invoke(this, args);
        return true;
    }

    public void ExpireTransientHud()
    {
        NotchStateTransitionEventArgs? args = null;
        lock (_gate)
        {
            if (_currentState != NotchVisualState.HudOverlay)
            {
                return;
            }

            NotchVisualState previous = _currentState;
            _activeHud = null;
            _currentState = _isMonitorFullscreen
                ? NotchVisualState.HiddenFullscreen
                : (_activeBackgroundSources.Count > 0 ? NotchVisualState.IdleActiveCompact : NotchVisualState.IdleDocked);

            args = new NotchStateTransitionEventArgs(MonitorId, previous, _currentState, "HudExpired", null, _activeTab);
        }

        StateChanged?.Invoke(this, args);
    }

    public void SetBackgroundActivity(string sourceId, bool isActive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);

        NotchStateTransitionEventArgs? args = null;
        lock (_gate)
        {
            bool changed = isActive
                ? _activeBackgroundSources.Add(sourceId)
                : _activeBackgroundSources.Remove(sourceId);

            if (!changed)
            {
                return;
            }

            if (_currentState is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact)
            {
                NotchVisualState next = _activeBackgroundSources.Count > 0
                    ? NotchVisualState.IdleActiveCompact
                    : NotchVisualState.IdleDocked;

                if (next != _currentState)
                {
                    NotchVisualState previous = _currentState;
                    _currentState = next;
                    args = new NotchStateTransitionEventArgs(MonitorId, previous, _currentState, $"Activity:{sourceId}={isActive}", null, _activeTab);
                }
            }
        }

        if (args is not null)
        {
            StateChanged?.Invoke(this, args);
        }
    }

    public void SetMonitorFullscreen(bool isFullscreen)
    {
        NotchStateTransitionEventArgs? args = null;
        lock (_gate)
        {
            if (_isMonitorFullscreen == isFullscreen)
            {
                return;
            }

            _isMonitorFullscreen = isFullscreen;
            NotchVisualState previous = _currentState;

            if (isFullscreen)
            {
                _activeHud = null;
                _currentState = NotchVisualState.HiddenFullscreen;
                args = new NotchStateTransitionEventArgs(MonitorId, previous, _currentState, "FullscreenEntered", null, _activeTab);
            }
            else if (_currentState == NotchVisualState.HiddenFullscreen)
            {
                _currentState = _activeBackgroundSources.Count > 0
                    ? NotchVisualState.IdleActiveCompact
                    : NotchVisualState.IdleDocked;
                args = new NotchStateTransitionEventArgs(MonitorId, previous, _currentState, "FullscreenExited", null, _activeTab);
            }
        }

        if (args is not null)
        {
            StateChanged?.Invoke(this, args);
        }
    }

    public void SetActiveTab(NotchPanelTab tab)
    {
        NotchStateTransitionEventArgs? args = null;
        lock (_gate)
        {
            if (_activeTab == tab && _activePluginWidgetId is null)
            {
                return;
            }

            _activeTab = tab;
            _activePluginWidgetId = null;
            args = new NotchStateTransitionEventArgs(MonitorId, _currentState, _currentState, $"TabChanged:{tab}", _activeHud, _activeTab, ActivePluginWidgetId: null);
        }

        StateChanged?.Invoke(this, args);
    }

    public void SetActivePluginPage(string pluginWidgetId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginWidgetId);

        NotchStateTransitionEventArgs? args = null;
        lock (_gate)
        {
            if (string.Equals(_activePluginWidgetId, pluginWidgetId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _activePluginWidgetId = pluginWidgetId;
            args = new NotchStateTransitionEventArgs(MonitorId, _currentState, _currentState, $"PluginPageChanged:{pluginWidgetId}", _activeHud, _activeTab, _activePluginWidgetId);
        }

        StateChanged?.Invoke(this, args);
    }
}
