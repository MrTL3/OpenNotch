// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.UI;

namespace OpenNotch.Notch;

/// <summary>
/// Primary transparent WPF overlay surface implementing <see cref="INotchSurface"/>.
/// Strictly zero P/Invoke: all Win32/DWM operations delegate to injected <see cref="IWindowInteropService"/>.
/// </summary>
public partial class NotchWindow : Window, INotchSurface
{
    private const int WmMouseActivate = 0x0021;
    private const int WmDpiChanged = 0x02E0;
    private const nint MaNoActivate = 3;

    private const double ShadowPaddingX = 20.0;
    private const double ShadowPaddingBottom = 24.0;
    private const double VelocitySuppressThresholdDipPerSec = 600.0;
    private const double VelocityResumeThresholdDipPerSec = 250.0;

    private const string ChannelWidth = "w";
    private const string ChannelHeight = "h";
    private const string ChannelTopMargin = "top";
    private const string ChannelOuterRadius = "r";
    private const string ChannelEarRadius = "ear";
    private const string ChannelHorizontalOffset = "offsetX";
    private const string ChannelOpacity = "opacity";
    private const string ChannelHudProgress = "hudProgress";

    private readonly IWindowInteropService _windowInterop;
    private readonly INotchStateMachine _stateMachine;
    private readonly SpringAnimator _springAnimator;
    private readonly DispatcherTimer _hoverDwellTimer;
    private readonly DispatcherTimer _exitGraceTimer;
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _lumenBlinkTimer;
    private string? _lastExpandedPageKey;
    private int _pendingSlideDirection;
    private IReadOnlyList<NotchDockPageDescriptor> _dockPages = [];

    private MonitorDescriptor _monitor;
    private AppSettings _settings;
    private NotchPalette _palette = NotchDesignTokens.OledPalette;
    private NotchGeometrySnapshot _targetGeometry;
    private NotchVisualState _currentState = NotchVisualState.IdleDocked;
    private NotchInteractionMode _interactionMode = NotchInteractionMode.InteractiveNoActivate;

    private HwndSource? _hwndSource;
    private nint _hwnd;
    private nint _previousForegroundHwnd;
    private double _dpiScale = 1.0;
    private double _canvasCenterX;
    private double _statusRingProgress;
    private Color? _statusRingColor;
    private bool _statusRingActive;
    private Color? _dynamicTintColor;
    private Color? _dynamicAccentColor;
    private bool _isContextMenuOpen;
    private bool _isDraggingOver;
    private bool _isSystemLightTheme;
    private bool _isSystemEnergySaverActive;
    private bool _isTransparencyEnabled = true;
    private double _lastBoundsScale = -1.0;
    private bool _lastBoundsLowResource;
    private bool _isMediaPlayingHint;
    private double _lastHudTargetValue;
    private readonly LumenCompanionState _lumen = new();
    private int _lumenVitalityCounter;
    private bool _isDisposed;

    // Velocity filter state for anti-accidental hover
    private Point? _lastPointerPos;
    private long _lastPointerTimestamp;
    private bool _velocitySuppressed;

    public NotchWindow(
        MonitorDescriptor monitor,
        INotchStateMachine stateMachine,
        IWindowInteropService windowInterop,
        AppSettings initialSettings)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(stateMachine);
        ArgumentNullException.ThrowIfNull(windowInterop);
        ArgumentNullException.ThrowIfNull(initialSettings);

        _monitor = monitor;
        _stateMachine = stateMachine;
        _windowInterop = windowInterop;
        _settings = initialSettings;
        _dpiScale = Math.Max(1.0, monitor.ScaleFactor);

        InitializeComponent();

        _springAnimator = new SpringAnimator();
        _springAnimator.FrameUpdated += OnSpringFrameUpdated;
        _springAnimator.Settled += OnSpringSettled;

        _hoverDwellTimer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher);
        _hoverDwellTimer.Tick += OnHoverDwellElapsed;

        _exitGraceTimer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher);
        _exitGraceTimer.Tick += OnExitGraceElapsed;

        _clockTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(15)
        };
        _clockTimer.Tick += (_, _) => UpdateIdleClock();

        _lumenBlinkTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(4.2)
        };
        _lumenBlinkTimer.Tick += (_, _) => TriggerLumenBlink();

        PreviewMouseWheel += OnNotchPreviewMouseWheel;
        PreviewKeyDown += OnNotchPreviewKeyDown;
        PreviewDragEnter += OnNotchDragEnter;
        PreviewDragOver += OnNotchDragOver;
        PreviewDragLeave += OnNotchDragLeave;
        Drop += OnNotchDrop;
        Deactivated += OnWindowDeactivated;

        _targetGeometry = NotchGeometryBuilder.ComputeTargetGeometry(
            _stateMachine.CurrentState,
            _settings.AnchorMode,
            _monitor,
            _settings);

        ConfigureWindowBoundsForMonitor(_monitor);
        SnapSpringsToGeometry(_targetGeometry);
        ApplySettings(_settings);
        RebuildSegmentedTabs(GetActivePageKey(_stateMachine.ActiveTab, _stateMachine.ActivePluginWidgetId));
        UpdateIdleClock();
        RenderCurrentSpringFrame();
        UiLocalizer.AttachAutoLocalize(this);
        OpenNotchStrings.LanguageChanged += OnNotchLanguageChanged;
    }

    private void OnNotchLanguageChanged(object? sender, string lang)
    {
        if (Dispatcher.CheckAccess())
        {
            ApplyLanguageRefresh();
        }
        else
        {
            _ = Dispatcher.BeginInvoke(ApplyLanguageRefresh);
        }
    }

    private void ApplyLanguageRefresh()
    {
        if (_isDisposed)
        {
            return;
        }

        UpdateIdleClock();
        RebuildSegmentedTabs(GetActivePageKey(_stateMachine.ActiveTab, _stateMachine.ActivePluginWidgetId));
        UiLocalizer.ApplyToTree(this);
        if (TryFindResource("NotchContextMenu") is ContextMenu ctxMenu)
        {
            UiLocalizer.ApplyToTree(ctxMenu);
            if (ctxMenu.Items.Count > 0 && ctxMenu.Items[0] is MenuItem pinItem)
            {
                bool isPinned = _currentState == NotchVisualState.PinnedExpanded;
                pinItem.Header = isPinned
                    ? OpenNotchStrings.Pick("Desfijar panel", "Unpin panel")
                    : OpenNotchStrings.Pick("Fijar panel", "Pin panel");
            }
        }
    }

    public string MonitorId => _monitor.DeviceId;
    public nint WindowHandle => _hwnd;
    public MonitorDescriptor Monitor => _monitor;
    public NotchPalette ActivePalette => _palette;

    // Clean decoupled UI events consumed by NotchHost / OpenNotch.App
    public event EventHandler? SettingsRequested;
    public event EventHandler? ExitRequested;
    public event EventHandler<IReadOnlyList<string>>? FilesDropped;
    public event EventHandler<int>? VolumeWheelDelta;
    public event EventHandler? MediaToggleRequested;
    public event EventHandler<NotchAnchorMode>? AnchorModeSwitchRequested;
    public event EventHandler<TimeSpan>? SnoozeHideRequested;
    public event EventHandler<NotchPanelTab>? TabSelected;
    public event EventHandler<string>? LumenActionRequested;
    public event EventHandler? SettledIdle;
    public event EventHandler? WeatherBadgeClicked;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _hwndSource = HwndSource.FromVisual(this) as HwndSource;
        if (_hwndSource is not null)
        {
            _hwnd = _hwndSource.Handle;
            _hwndSource.AddHook(WndProcHook);

            if (_hwndSource.CompositionTarget is not null)
            {
                _hwndSource.CompositionTarget.RenderMode = _settings.LowResourceMode
                    ? RenderMode.SoftwareOnly
                    : RenderMode.Default;
            }

            ApplyOverlayWindowFlags();
            _windowInterop.SetCaptureExclusion(_hwnd, _settings.Privacy.ExcludeFromScreenCapture);
        }
    }

    private nint WndProcHook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmMouseActivate)
        {
            // Zero Focus-Steal policy: return MA_NOACTIVATE unless clicking an editable text input.
            // When clicking a TextBox/PasswordBox, strip WS_EX_NOACTIVATE and activate so Windows routes keyboard input!
            if (FindEditableInputAtPoint(Mouse.GetPosition(this)) is { } editable)
            {
                ActivateForTextInput(editable);
                handled = true;
                return 1; // MA_ACTIVATE
            }

            handled = true;
            return MaNoActivate;
        }

        if (msg == WmDpiChanged)
        {
            int newDpiX = (int)(wParam.ToInt64() & 0xFFFF);
            if (newDpiX >= 96)
            {
                _dpiScale = newDpiX / 96.0;
                UpdateHairlineStrokeThickness();
                RenderCurrentSpringFrame();
            }
        }

        return nint.Zero;
    }

    private UIElement? FindEditableInputAtPoint(Point pt)
    {
        try
        {
            DependencyObject? hit = VisualTreeHelper.HitTest(this, pt)?.VisualHit;
            return FindEditableInputAncestor(hit);
        }
        catch
        {
            return null;
        }
    }

    private static UIElement? FindEditableInputAncestor(DependencyObject? hit)
    {
        while (hit is not null)
        {
            if (hit is TextBoxBase or PasswordBox)
            {
                return (UIElement)hit;
            }

            if (hit is ComboBox { IsEditable: true } editableCombo)
            {
                return editableCombo;
            }

            hit = hit is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(hit)
                : LogicalTreeHelper.GetParent(hit);
        }

        return null;
    }

    private void ActivateForTextInput(UIElement editable)
    {
        _exitGraceTimer.Stop();

        nint currentFg = _windowInterop.GetForegroundWindowHandle();
        if (currentFg != nint.Zero && currentFg != _hwnd)
        {
            _previousForegroundHwnd = currentFg;
        }

        if (_interactionMode != NotchInteractionMode.InteractiveActivated)
        {
            SetInteractionMode(NotchInteractionMode.InteractiveActivated);
        }

        if (_hwnd != nint.Zero)
        {
            _windowInterop.RestoreForegroundWindow(_hwnd);
        }

        Activate();
        editable.Focus();
        Keyboard.Focus(editable);
    }

    private bool IsTypingInEditableInput()
    {
        return Keyboard.FocusedElement is TextBoxBase or PasswordBox;
    }

    private void OnNotchPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && FindEditableInputAncestor(dep) is { } editable)
        {
            ActivateForTextInput(editable);
        }
        else if (_interactionMode == NotchInteractionMode.InteractiveActivated)
        {
            Keyboard.ClearFocus();
            SetInteractionMode(NotchInteractionMode.InteractiveNoActivate);
        }
    }

    public void UpdateMonitor(MonitorDescriptor monitor)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        _monitor = monitor;
        _dpiScale = Math.Max(1.0, monitor.ScaleFactor);
        ConfigureWindowBoundsForMonitor(monitor);
        UpdateHairlineStrokeThickness();
        RenderCurrentSpringFrame();
    }

    public void ApplySettings(AppSettings settings, bool? isSystemLightTheme = null, bool? transparencyEnabled = null, bool? energySaverActive = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;

        if (isSystemLightTheme.HasValue)
        {
            _isSystemLightTheme = isSystemLightTheme.Value;
        }

        if (transparencyEnabled.HasValue)
        {
            _isTransparencyEnabled = transparencyEnabled.Value;
        }

        if (energySaverActive.HasValue)
        {
            _isSystemEnergySaverActive = energySaverActive.Value;
        }

        bool effectiveEnergySaver = _isSystemEnergySaverActive || settings.LowResourceMode;

        _palette = NotchDesignTokens.ResolvePalette(
            settings.SurfaceTheme,
            _isSystemLightTheme,
            _isTransparencyEnabled,
            effectiveEnergySaver,
            _dynamicTintColor,
            _dynamicAccentColor,
            settings.CustomAccentHex,
            settings.SurfaceOpacity);

        _springAnimator.EnergySaverActive = effectiveEnergySaver;
        ShadowVisual.Visibility = settings.LowResourceMode ? Visibility.Collapsed : Visibility.Visible;

        // Re-fit transparent layered window bounds tightly when ScaleMultiplier or LowResourceMode changes
        // (cuts WPF backbuffer RAM by ~65% while preserving zero hover bounce).
        if (Math.Abs(_lastBoundsScale - settings.ScaleMultiplier) > 0.01 || _lastBoundsLowResource != settings.LowResourceMode)
        {
            ConfigureWindowBoundsForMonitor(_monitor);
        }

        ApplyPaletteToVisuals(_palette);
        LumenMascotButton.Visibility = settings.EnableMascotLumen ? Visibility.Visible : Visibility.Collapsed;
        bool showIdleLumen = settings.EnableMascotLumen && settings.AnchorMode != NotchAnchorMode.MinimalPill;
        IdleLumenCanvas.Visibility = showIdleLumen ? Visibility.Visible : Visibility.Collapsed;
        IdleStatusDot.Visibility = (!showIdleLumen && settings.AnchorMode != NotchAnchorMode.MinimalPill)
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (!settings.EnableStatusRing)
        {
            _statusRingActive = false;
            StatusRingPath.Opacity = 0.0;
            StatusRingPath.Data = Geometry.Empty;
        }
        RebuildSegmentedTabs(GetActivePageKey(_stateMachine.ActiveTab, _stateMachine.ActivePluginWidgetId));

        if (_hwnd != nint.Zero)
        {
            _windowInterop.SetCaptureExclusion(_hwnd, settings.Privacy.ExcludeFromScreenCapture);
        }

        UpdateHairlineStrokeThickness();
        RenderCurrentSpringFrame();
    }

    public void SetDynamicAlbumColors(Color? surfaceTint, Color? accessibleAccent)
    {
        _dynamicTintColor = surfaceTint;
        _dynamicAccentColor = accessibleAccent;
        if (_settings.SurfaceTheme == NotchSurfaceTheme.DynamicAccent)
        {
            ApplySettings(_settings);
        }
    }

    public void SetMediaPlayingHint(bool isPlaying)
    {
        _isMediaPlayingHint = isPlaying;
        UpdateLumenExpression(_currentState);
    }

    public void SetEnergySaverActive(bool isEnergySaverActive)
    {
        if (_isSystemEnergySaverActive == isEnergySaverActive)
        {
            return;
        }

        _isSystemEnergySaverActive = isEnergySaverActive;
        ApplySettings(_settings, energySaverActive: isEnergySaverActive);
    }

    public void UpdateStatusRing(bool isActive, double normalizedProgress, Color? color = null)
    {
        _statusRingActive = isActive && _settings.EnableStatusRing;
        _statusRingProgress = Math.Clamp(normalizedProgress, 0.0, 1.0);
        _statusRingColor = color;

        if (_statusRingActive)
        {
            var brush = new SolidColorBrush(color ?? _palette.AccentInteractiveColor);
            brush.Freeze();
            StatusRingPath.Stroke = brush;
            StatusRingPath.Opacity = 0.85;
        }
        else
        {
            StatusRingPath.Opacity = 0.0;
        }

        RenderCurrentSpringFrame();
    }

    public void ApplyStateTransition(
        NotchStateTransitionEventArgs transition,
        NotchGeometrySnapshot targetGeometry,
        object? leftPillContent,
        object? rightPillContent,
        object? hoverPreviewContent,
        object? expandedContent)
    {
        ArgumentNullException.ThrowIfNull(transition);
        ArgumentNullException.ThrowIfNull(targetGeometry);

        _currentState = transition.NewState;
        _targetGeometry = targetGeometry;

        // Assign projected widget views without any coupling to concrete widgets
        if (leftPillContent is not null || transition.NewState == NotchVisualState.IdleActiveCompact)
        {
            SetSlotContentSafe(LeftPillHost, leftPillContent);
        }

        if (rightPillContent is not null || transition.NewState == NotchVisualState.IdleActiveCompact)
        {
            SetSlotContentSafe(RightPillHost, rightPillContent);
        }

        if (hoverPreviewContent is not null || transition.NewState == NotchVisualState.HoverPreview)
        {
            bool changed = SetSlotContentSafe(HoverPreviewHost, hoverPreviewContent);
            if (transition.NewState == NotchVisualState.HoverPreview && (changed || transition.PreviousState != NotchVisualState.HoverPreview))
            {
                PlayContentEntranceAnimation(HoverPreviewHost, HoverPreviewSlideTransform, fromY: 6.0, durationMs: 150);
            }
        }

        string resolvedPageKey = GetActivePageKey(
            transition.ActiveTab ?? _stateMachine.ActiveTab,
            transition.ActivePluginWidgetId);

        if (expandedContent is not null || transition.NewState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded)
        {
            bool isExpandingNow = transition.PreviousState is not (NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded);
            bool pageChanged = !string.Equals(_lastExpandedPageKey, resolvedPageKey, StringComparison.OrdinalIgnoreCase);
            SetSlotContentSafe(ExpandedContentHost, expandedContent);
            if (transition.NewState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded && (isExpandingNow || pageChanged))
            {
                int dir = _pendingSlideDirection;
                _pendingSlideDirection = 0;
                _lastExpandedPageKey = resolvedPageKey;
                if (pageChanged && !isExpandingNow && dir != 0)
                {
                    PlayHorizontalPageSlide(ExpandedContentHost, ExpandedContentSlideTransform, fromX: dir * 24.0, durationMs: 170);
                }
                else
                {
                    PlayContentEntranceAnimation(ExpandedContentHost, ExpandedContentSlideTransform, fromY: isExpandingNow ? 8.0 : 4.0, durationMs: 165);
                }
            }
        }

        // Update HUD presentation content when in HudOverlay
        if (transition.NewState == NotchVisualState.HudOverlay && transition.ActiveHud is { } hud)
        {
            ApplyHudContent(hud);
        }

        // Update active segmented tab & Pin glyph
        if (transition.ActiveTab.HasValue || !string.IsNullOrWhiteSpace(transition.ActivePluginWidgetId))
        {
            RebuildSegmentedTabs(resolvedPageKey);
        }

        bool isPinned = transition.NewState == NotchVisualState.PinnedExpanded;
        PinButtonGlyph.Text = isPinned ? "\uE77A" : "\uE718";
        PinButtonGlyph.Foreground = isPinned ? _palette.AccentInteractiveBrush : _palette.TextSecondaryBrush;
        if (TryFindResource("NotchContextMenu") is ContextMenu ctxMenu && ctxMenu.Items.Count > 0 && ctxMenu.Items[0] is MenuItem pinItem)
        {
            pinItem.Header = isPinned
                ? OpenNotchStrings.Pick("Desfijar panel", "Unpin panel")
                : OpenNotchStrings.Pick("Fijar panel", "Pin panel");
        }

        // Update Lumen mascot micro-expression if enabled
        UpdateLumenExpression(transition.NewState);

        // Smooth content fade during deploy/collapse so text never looks clipped mid-shrink
        if (transition.PreviousState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded or NotchVisualState.HoverPreview
            && transition.NewState is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact)
        {
            ExpandedPanelView.BeginAnimation(OpacityProperty, null);
            HoverPreviewView.BeginAnimation(OpacityProperty, null);
        }

        // If opened via global hotkey, close Lumen overlay so the requested tab is shown immediately
        if (transition.Reason.StartsWith("HotKey", StringComparison.OrdinalIgnoreCase))
        {
            LumenPetOverlay.Visibility = Visibility.Collapsed;
        }

        // Toggle state view layers
        UpdateActiveViewVisibility(transition.NewState, targetGeometry);

        if (transition.NewState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded
            && transition.PreviousState is not (NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded))
        {
            PlayOpacityFade(ExpandedPanelView, 0.0, 1.0, 140);
        }
        else if (transition.NewState == NotchVisualState.HoverPreview
                 && transition.PreviousState != NotchVisualState.HoverPreview)
        {
            PlayOpacityFade(HoverPreviewView, 0.0, 1.0, 120);
        }

        // Manage interaction mode & focus restoration on collapse
        if (transition.NewState == NotchVisualState.HiddenFullscreen)
        {
            _hoverDwellTimer.Stop();
            _exitGraceTimer.Stop();
            SetInteractionMode(NotchInteractionMode.ClickThrough);
        }
        else if (transition.NewState == NotchVisualState.DragDropTarget)
        {
            _hoverDwellTimer.Stop();
            _exitGraceTimer.Stop();
            SetInteractionMode(NotchInteractionMode.DragTarget);
        }
        else if (transition.NewState is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact)
        {
            if (transition.PreviousState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded)
            {
                RestorePreviousForegroundIfNeeded();
            }

            SetInteractionMode(targetGeometry.Opacity < 0.99
                ? NotchInteractionMode.ClickThrough
                : NotchInteractionMode.InteractiveNoActivate);
        }
        else
        {
            SetInteractionMode(NotchInteractionMode.InteractiveNoActivate);
        }

        // Select canonical spring preset from UI_UX_SPECIFICATION.md §4.2
        SpringConfig spring = SelectSpringPreset(transition.PreviousState, transition.NewState);
        AnimateGeometry(targetGeometry, spring);
    }

    internal const string CompositeSlotTag = "OpenNotch.CompositeSlot";

    public void UpdateDockPages(IReadOnlyList<NotchDockPageDescriptor> pages, string? activePageKey = null)
    {
        _dockPages = pages ?? [];
        string key = activePageKey ?? GetActivePageKey(_stateMachine.ActiveTab, _stateMachine.ActivePluginWidgetId);
        RebuildSegmentedTabs(key);
    }

    public void UpdateExpandedContent(NotchPanelTab activeTab, object? expandedContent, string? activePluginWidgetId = null)
    {
        RebuildSegmentedTabs(GetActivePageKey(activeTab, activePluginWidgetId));
        SetSlotContentSafe(ExpandedContentHost, expandedContent);
    }

    public void DetachExpandedContent()
    {
        SetSlotContentSafe(ExpandedContentHost, null);
    }

    public void DetachAllSlotContents()
    {
        SetSlotContentSafe(ExpandedContentHost, null);
        SetSlotContentSafe(HoverPreviewHost, null);
        SetSlotContentSafe(LeftPillHost, null);
        SetSlotContentSafe(RightPillHost, null);
    }

    public void UpdateCompactSlots(object? leftPillContent, object? rightPillContent)
    {
        SetSlotContentSafe(LeftPillHost, leftPillContent);
        SetSlotContentSafe(RightPillHost, rightPillContent);
    }

    private static bool SetSlotContentSafe(ContentControl host, object? newContent)
    {
        if (ReferenceEquals(host.Content, newContent))
        {
            return false;
        }

        object? previous = host.Content;
        double? prevScrollOffset = previous is ScrollViewer prevSv && Equals(prevSv.Tag, CompositeSlotTag)
            ? prevSv.VerticalOffset
            : null;

        try
        {
            host.Content = null;
        }
        catch
        {
            // Recover cleanly if a cached child was already detached from the visual tree
        }

        ReleaseCompositeContainer(previous);

        if (newContent is FrameworkElement newElement)
        {
            DetachElementFromAnyParent(newElement);
            UiLocalizer.ApplyToTree(newElement);
        }

        try
        {
            host.Content = newContent;
            if (prevScrollOffset is > 0 && newContent is ScrollViewer nextSv && Equals(nextSv.Tag, CompositeSlotTag))
            {
                nextSv.ScrollToVerticalOffset(prevScrollOffset.Value);
            }
        }
        catch
        {
            // Never allow a slot visual-tree error to abort state transitions or geometry animations
        }

        return true;
    }

    private static void ReleaseCompositeContainer(object? content)
    {
        if (content is ScrollViewer sv && Equals(sv.Tag, CompositeSlotTag))
        {
            if (sv.Content is Panel panel)
            {
                panel.Children.Clear();
            }

            sv.Content = null;
        }
    }

    internal static void DetachElementFromAnyParent(FrameworkElement element)
    {
        switch (element.Parent)
        {
            case Panel panel:
                panel.Children.Remove(element);
                break;
            case ContentControl contentControl when ReferenceEquals(contentControl.Content, element):
                contentControl.Content = null;
                break;
            case Decorator decorator when ReferenceEquals(decorator.Child, element):
                decorator.Child = null;
                break;
            case ContentPresenter presenter when ReferenceEquals(presenter.Content, element):
                if (presenter.TemplatedParent is ContentControl ownerCc && ReferenceEquals(ownerCc.Content, element))
                {
                    ownerCc.Content = null;
                }
                else
                {
                    presenter.Content = null;
                }
                break;
        }

        DependencyObject? visualParent = VisualTreeHelper.GetParent(element);
        switch (visualParent)
        {
            case ContentPresenter visualPresenter:
                if (visualPresenter.TemplatedParent is ContentControl ownerCc && ReferenceEquals(ownerCc.Content, element))
                {
                    ownerCc.Content = null;
                }
                else if (ReferenceEquals(visualPresenter.Content, element))
                {
                    visualPresenter.Content = null;
                }
                break;
            case Panel visualPanel:
                visualPanel.Children.Remove(element);
                break;
            case Decorator visualDecorator when ReferenceEquals(visualDecorator.Child, element):
                visualDecorator.Child = null;
                break;
            case ContentControl visualContentControl when ReferenceEquals(visualContentControl.Content, element):
                visualContentControl.Content = null;
                break;
        }
    }

    public void ApplyGeometry(NotchGeometrySnapshot geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        _targetGeometry = geometry;
        AnimateGeometry(geometry, SpringPresets.MorphCompact);
    }

    public void SetInteractionMode(NotchInteractionMode mode)
    {
        _interactionMode = mode;
        ApplyOverlayWindowFlags();
    }

    public void SetCaptureExclusion(bool excludeFromCapture)
    {
        if (_hwnd != nint.Zero)
        {
            _windowInterop.SetCaptureExclusion(_hwnd, excludeFromCapture);
        }
    }

    public void ReassertZOrder()
    {
        if (_hwnd != nint.Zero)
        {
            _windowInterop.ReassertTopMostNoActivate(_hwnd);
        }
    }

    public void ShowSurface()
    {
        if (_isDisposed)
        {
            return;
        }

        if (!IsVisible)
        {
            Show();
        }

        if (!_clockTimer.IsEnabled)
        {
            _clockTimer.Start();
        }

        if (_settings.EnableMascotLumen && !_lumenBlinkTimer.IsEnabled)
        {
            _lumenBlinkTimer.Start();
        }
        else if (!_settings.EnableMascotLumen && _lumenBlinkTimer.IsEnabled)
        {
            _lumenBlinkTimer.Stop();
        }

        ReassertZOrder();
    }

    public void HideSurface()
    {
        _hoverDwellTimer.Stop();
        _exitGraceTimer.Stop();
        _clockTimer.Stop();
        _lumenBlinkTimer.Stop();

        if (IsVisible)
        {
            Hide();
        }
    }

    private void ApplyOverlayWindowFlags()
    {
        if (_hwnd == nint.Zero)
        {
            return;
        }

        OverlayWindowFlags flags = OverlayWindowFlags.TopMost | OverlayWindowFlags.ToolWindow;
        if (_interactionMode != NotchInteractionMode.InteractiveActivated)
        {
            flags |= OverlayWindowFlags.NoActivate;
        }

        if (_interactionMode == NotchInteractionMode.ClickThrough)
        {
            flags |= OverlayWindowFlags.ClickThrough;
        }

        _windowInterop.ConfigureOverlayWindow(_hwnd, flags);
    }

    private void ConfigureWindowBoundsForMonitor(MonitorDescriptor monitor)
    {
        double logicalW = Math.Max(360.0, monitor.LogicalWidthDip);
        double logicalH = Math.Max(260.0, monitor.LogicalHeightDip);

        double scale = Math.Clamp(_settings.ScaleMultiplier, 0.75, 1.35);
        double padX = _settings.LowResourceMode ? 6.0 : ShadowPaddingX;
        double padBottom = _settings.LowResourceMode ? 8.0 : ShadowPaddingBottom;

        // Size transparent layered window tightly to actual scaled notch bounds (never dynamic on hover!)
        // to slash WPF backbuffer & GPU surface RAM while keeping zero hover bounce.
        double scaledNotchW = Math.Ceiling((NotchGeometryBuilder.ExpandedBaseWidthDip * scale) + (32.0 * scale));
        double scaledNotchH = Math.Ceiling((NotchGeometryBuilder.ExpandedBaseHeightDip * scale) + Math.Clamp(_settings.FloatingTopMarginDip, 0.0, 48.0));

        double maxNotchW = Math.Min(scaledNotchW, logicalW * 0.72);
        double maxNotchH = Math.Min(scaledNotchH, logicalH * 0.60);

        double windowW = Math.Min(logicalW, maxNotchW + (padX * 2.0));
        double windowH = Math.Min(logicalH, maxNotchH + padBottom + 10.0);

        double monitorLeftDip = monitor.PhysicalLeft / _dpiScale;
        double monitorTopDip = monitor.PhysicalTop / _dpiScale;

        Width = windowW;
        Height = windowH;
        Left = monitorLeftDip + ((logicalW - windowW) * 0.5);
        Top = monitorTopDip;

        _canvasCenterX = windowW * 0.5;
        _lastBoundsScale = _settings.ScaleMultiplier;
        _lastBoundsLowResource = _settings.LowResourceMode;
    }

    private void OnSpringSettled()
    {
        // Notify host when settled into idle so LowResourceMode can trim RAM cleanly
        if (_currentState is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact)
        {
            SettledIdle?.Invoke(this, EventArgs.Empty);
        }
    }

    private void SnapSpringsToGeometry(NotchGeometrySnapshot geometry)
    {
        _springAnimator.Snap(ChannelWidth, geometry.WidthDip);
        _springAnimator.Snap(ChannelHeight, geometry.HeightDip);
        _springAnimator.Snap(ChannelTopMargin, geometry.TopMarginDip);
        _springAnimator.Snap(ChannelOuterRadius, geometry.OuterCornerRadiusDip);
        _springAnimator.Snap(ChannelEarRadius, geometry.EarRadiusDip);
        _springAnimator.Snap(ChannelHorizontalOffset, geometry.HorizontalOffsetDip);
        _springAnimator.Snap(ChannelOpacity, geometry.Opacity);
        _springAnimator.Snap(ChannelHudProgress, 0.0);
    }

    private void AnimateGeometry(NotchGeometrySnapshot target, SpringConfig config)
    {
        double currentH = _springAnimator.GetValue(ChannelHeight, _targetGeometry.HeightDip);
        bool isExpanding = target.HeightDip > currentH + 8.0;
        bool isCollapsing = target.HeightDip < currentH - 8.0;

        SpringConfig widthCfg = isExpanding
            ? SpringPresets.DropletExpandWidth
            : (isCollapsing ? SpringPresets.DropletCollapseWidth : config);
        SpringConfig heightCfg = isExpanding
            ? SpringPresets.DropletExpandHeight
            : (isCollapsing ? SpringPresets.DropletCollapseHeight : config);
        SpringConfig liquidCfg = isExpanding
            ? SpringPresets.DropletExpandLiquid
            : (isCollapsing ? SpringPresets.DropletCollapseHeight : config);

        ReadOnlySpan<(string Key, double Target, SpringConfig Config)> channels =
        [
            (ChannelWidth, target.WidthDip, widthCfg),
            (ChannelHeight, target.HeightDip, heightCfg),
            (ChannelTopMargin, target.TopMarginDip, heightCfg),
            (ChannelOuterRadius, target.OuterCornerRadiusDip, liquidCfg),
            (ChannelEarRadius, target.EarRadiusDip, liquidCfg),
            (ChannelHorizontalOffset, target.HorizontalOffsetDip, widthCfg),
            (ChannelOpacity, target.Opacity, config)
        ];

        _springAnimator.SetTargets(channels);
    }

    private static SpringConfig SelectSpringPreset(NotchVisualState previous, NotchVisualState next)
    {
        return next switch
        {
            NotchVisualState.HoverPreview => SpringPresets.HoverExpand,
            NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded => SpringPresets.ClickExpand,
            NotchVisualState.DragDropTarget => SpringPresets.DragDrop,
            NotchVisualState.HudOverlay => SpringPresets.HudIn,
            NotchVisualState.HiddenFullscreen => SpringPresets.Collapse,
            NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact when previous == NotchVisualState.HudOverlay => SpringPresets.HudOut,
            NotchVisualState.IdleDocked when previous == NotchVisualState.IdleActiveCompact => SpringPresets.MorphCompact,
            NotchVisualState.IdleActiveCompact when previous == NotchVisualState.IdleDocked => SpringPresets.MorphCompact,
            _ => SpringPresets.Collapse
        };
    }

    private void OnSpringFrameUpdated()
    {
        RenderCurrentSpringFrame();
    }

    private void RenderCurrentSpringFrame()
    {
        double w = Math.Max(0.0, _springAnimator.GetValue(ChannelWidth, _targetGeometry.WidthDip));
        double h = Math.Max(0.0, _springAnimator.GetValue(ChannelHeight, _targetGeometry.HeightDip));
        double topMargin = Math.Max(0.0, _springAnimator.GetValue(ChannelTopMargin, _targetGeometry.TopMarginDip));
        double outerRadius = Math.Max(0.0, _springAnimator.GetValue(ChannelOuterRadius, _targetGeometry.OuterCornerRadiusDip));
        double earRadius = Math.Max(0.0, _springAnimator.GetValue(ChannelEarRadius, _targetGeometry.EarRadiusDip));
        double offsetX = _springAnimator.GetValue(ChannelHorizontalOffset, _targetGeometry.HorizontalOffsetDip);
        double opacity = Math.Clamp(_springAnimator.GetValue(ChannelOpacity, _targetGeometry.Opacity), 0.0, 1.0);

        RootCanvas.Opacity = opacity;

        if (w <= 1.0 || h <= 1.0 || opacity <= 0.01)
        {
            NotchBodyPath.Data = Geometry.Empty;
            DynamicTintPath.Data = Geometry.Empty;
            SpecularBorderPath.Data = Geometry.Empty;
            LightOuterBorderPath.Data = Geometry.Empty;
            StatusRingPath.Data = Geometry.Empty;
            ShadowVisual.UpdateShadow(_canvasCenterX, topMargin, 0, 0, 0, _targetGeometry.AnchorMode, NotchVisualState.HiddenFullscreen, _palette.IsLightMode);
            return;
        }

        double centerX = Math.Clamp(_canvasCenterX + offsetX, (w * 0.5) + earRadius + 4.0, Math.Max((w * 0.5) + earRadius + 4.0, Width - (w * 0.5) - earRadius - 4.0));

        // Velocity-coupled liquid meniscus deformation: concave ears & bottom corners flow smoothly
        // like a viscous droplet stretching from (or retracting into) the top screen bezel.
        double vy = _springAnimator.GetVelocity(ChannelHeight);
        double maxEar = Math.Max(0.0, Math.Min(h * 0.58, 24.0));
        double dynamicEar = earRadius > 0.5 && maxEar > 0.0
            ? Math.Clamp(earRadius + Math.Clamp(vy * 0.0055, -3.0, 8.0), Math.Min(1.0, maxEar), maxEar)
            : 0.0;
        double maxOuter = Math.Max(0.0, Math.Min(w * 0.5, h * 0.5));
        double dynamicOuterRadius = Math.Clamp(
            outerRadius + Math.Clamp(vy * 0.004, -2.5, 5.5),
            Math.Min(2.0, maxOuter),
            maxOuter);

        StreamGeometry bodyGeometry = NotchGeometryBuilder.BuildBodyGeometry(
            centerX,
            topMargin,
            w,
            h,
            dynamicOuterRadius,
            dynamicEar,
            _targetGeometry.AnchorMode);

        NotchBodyPath.Data = bodyGeometry;
        SpecularBorderPath.Data = bodyGeometry;

        if (_palette.DynamicTintColor.HasValue)
        {
            DynamicTintPath.Data = bodyGeometry;
            DynamicTintPath.Opacity = 0.18;
        }
        else
        {
            DynamicTintPath.Opacity = 0.0;
        }

        if (_palette.LightOuterBorderColor.HasValue)
        {
            LightOuterBorderPath.Data = bodyGeometry;
            LightOuterBorderPath.Visibility = Visibility.Visible;
        }
        else
        {
            LightOuterBorderPath.Visibility = Visibility.Collapsed;
        }

        // Align clipped content surface cleanly over the notch.
        // For ExpandedPanel / HoverPreview, keep content layout at target size and animate only the clip
        // to eliminate per-frame Measure/Arrange thrashing during spring expansion (0 freezes, 60 FPS fluid).
        bool useStableTargetLayout = _currentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded or NotchVisualState.HoverPreview
            && _targetGeometry.WidthDip > 1.0 && _targetGeometry.HeightDip > 1.0;

        if (useStableTargetLayout)
        {
            double hostW = _targetGeometry.WidthDip;
            double hostH = _targetGeometry.HeightDip;
            double hostLeft = centerX - (hostW * 0.5);
            NotchContentClipHost.Margin = new Thickness(hostLeft, topMargin, 0, 0);
            if (Math.Abs(NotchContentClipHost.Width - hostW) > 0.5)
            {
                NotchContentClipHost.Width = hostW;
            }
            if (Math.Abs(NotchContentClipHost.Height - hostH) > 0.5)
            {
                NotchContentClipHost.Height = hostH;
            }

            // Proportional vector LayoutTransform: compact 472x248 logical baseline ensures genuinely
            // large, crisp, effortless-to-read typography even at 0.75x notch scale (~0.96x effective!)
            // and generous bold scaling at 1.0x+, with zero clipping on any tab or Lumen.
            if (_currentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded)
            {
                const double layoutBaselineW = 472.0;
                const double layoutBaselineH = 248.0;
                double expandedScale = Math.Clamp(
                    Math.Min(hostW / layoutBaselineW, hostH / layoutBaselineH),
                    0.82,
                    1.32);
                if (Math.Abs(ExpandedContentScaleTransform.ScaleX - expandedScale) > 0.005)
                {
                    ExpandedContentScaleTransform.ScaleX = expandedScale;
                    ExpandedContentScaleTransform.ScaleY = expandedScale;
                }
            }
            else if (_currentState == NotchVisualState.HoverPreview)
            {
                const double hoverBaselineW = 356.0;
                const double hoverBaselineH = 94.0;
                double hoverScale = Math.Clamp(
                    Math.Min(hostW / hoverBaselineW, hostH / hoverBaselineH),
                    0.88,
                    1.25);
                if (Math.Abs(HoverContentScaleTransform.ScaleX - hoverScale) > 0.005)
                {
                    HoverContentScaleTransform.ScaleX = hoverScale;
                    HoverContentScaleTransform.ScaleY = hoverScale;
                }
            }

            StreamGeometry localClip = NotchGeometryBuilder.BuildBodyGeometry(
                hostW * 0.5,
                0.0,
                w,
                h,
                outerRadius,
                0.0,
                NotchAnchorMode.FloatingPill);
            NotchContentClipHost.Clip = localClip;
        }
        else
        {
            double nonExpandedScale = Math.Clamp(_settings.ScaleMultiplier, 0.75, 1.35);
            if (_currentState == NotchVisualState.HudOverlay && Math.Abs(HudContentScaleTransform.ScaleX - nonExpandedScale) > 0.005)
            {
                HudContentScaleTransform.ScaleX = nonExpandedScale;
                HudContentScaleTransform.ScaleY = nonExpandedScale;
            }
            else if (_currentState == NotchVisualState.DragDropTarget && Math.Abs(DragDropContentScaleTransform.ScaleX - nonExpandedScale) > 0.005)
            {
                DragDropContentScaleTransform.ScaleX = nonExpandedScale;
                DragDropContentScaleTransform.ScaleY = nonExpandedScale;
            }

            double left = centerX - (w * 0.5);
            NotchContentClipHost.Margin = new Thickness(left, topMargin, 0, 0);
            NotchContentClipHost.Width = w;
            NotchContentClipHost.Height = h;

            StreamGeometry localClip = NotchGeometryBuilder.BuildBodyGeometry(
                w * 0.5,
                0.0,
                w,
                h,
                outerRadius,
                0.0,
                NotchAnchorMode.FloatingPill);
            NotchContentClipHost.Clip = localClip;
        }

        // Update Status Ring progress arc ONLY when explicitly enabled in settings (or active drag-drop)
        if ((_statusRingActive && _settings.EnableStatusRing) || _currentState == NotchVisualState.DragDropTarget)
        {
            double progress = _currentState == NotchVisualState.DragDropTarget ? 1.0 : Math.Max(0.12, _statusRingProgress);
            StatusRingPath.Data = NotchGeometryBuilder.BuildStatusRingArc(centerX, topMargin, w, h, outerRadius, progress);
            StatusRingPath.Opacity = _currentState == NotchVisualState.DragDropTarget ? 0.85 : 0.72;
        }
        else
        {
            StatusRingPath.Data = Geometry.Empty;
            StatusRingPath.Opacity = 0.0;
        }

        // Update HUD smooth progress bar fill width
        if (_currentState == NotchVisualState.HudOverlay && HudProgressTrack.Visibility == Visibility.Visible)
        {
            double hudVal = Math.Clamp(_springAnimator.GetValue(ChannelHudProgress, _lastHudTargetValue), 0.0, 1.0);
            double trackW = HudProgressTrack.ActualWidth > 1.0 ? HudProgressTrack.ActualWidth : Math.Max(40.0, w - 110.0);
            HudProgressFill.Width = trackW * hudVal;
        }

        // Update pre-baked dual shadow
        ShadowVisual.UpdateShadow(centerX, topMargin, w, h, outerRadius, _targetGeometry.AnchorMode, _currentState, _palette.IsLightMode);
    }

    private void ApplyPaletteToVisuals(NotchPalette palette)
    {
        Resources["TextPrimary"] = palette.TextPrimaryBrush;
        Resources["TextSecondary"] = palette.TextSecondaryBrush;
        Resources["TextTertiary"] = palette.TextTertiaryBrush;
        Resources["AccentInteractive"] = palette.AccentInteractiveBrush;
        Resources["StateSuccess"] = palette.StateSuccessBrush;
        Resources["StateWarning"] = palette.StateWarningBrush;
        Resources["StateDanger"] = palette.StateDangerBrush;
        Resources["CardSurface"] = palette.CardSurfaceBrush;
        Resources["ControlBorder"] = palette.ControlBorderBrush;
        Resources["FocusRingOuter"] = palette.FocusRingOuterBrush;
        Resources["FocusRingInner"] = palette.FocusRingInnerBrush;

        NotchBodyPath.Fill = palette.SurfaceBrush;
        SpecularBorderPath.Stroke = palette.CreateSpecularBorderBrush();

        if (palette.LightOuterBorderColor is { } outerColor)
        {
            var outerBrush = new SolidColorBrush(outerColor);
            outerBrush.Freeze();
            LightOuterBorderPath.Stroke = outerBrush;
        }

        if (palette.DynamicTintColor is { } tint)
        {
            var radial = new RadialGradientBrush(
                Color.FromArgb(0xFF, tint.R, tint.G, tint.B),
                Color.FromArgb(0x00, tint.R, tint.G, tint.B))
            {
                GradientOrigin = new Point(0.5, 0.0),
                Center = new Point(0.5, 0.0),
                RadiusX = 0.85,
                RadiusY = 0.95
            };
            radial.Freeze();
            DynamicTintPath.Fill = radial;
        }
    }

    private void UpdateHairlineStrokeThickness()
    {
        double hairline = NotchGeometryBuilder.ComputeHairlineThickness(_dpiScale);
        SpecularBorderPath.StrokeThickness = hairline;
        LightOuterBorderPath.StrokeThickness = hairline;
    }

    private void UpdateActiveViewVisibility(NotchVisualState state, NotchGeometrySnapshot geometry)
    {
        IdleDockedView.Visibility = state == NotchVisualState.IdleDocked ? Visibility.Visible : Visibility.Collapsed;
        IdleActiveCompactView.Visibility = state == NotchVisualState.IdleActiveCompact ? Visibility.Visible : Visibility.Collapsed;
        HudOverlayView.Visibility = state == NotchVisualState.HudOverlay ? Visibility.Visible : Visibility.Collapsed;
        HoverPreviewView.Visibility = state == NotchVisualState.HoverPreview ? Visibility.Visible : Visibility.Collapsed;
        DragDropTargetView.Visibility = state == NotchVisualState.DragDropTarget ? Visibility.Visible : Visibility.Collapsed;
        ExpandedPanelView.Visibility = state is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded
            ? Visibility.Visible
            : Visibility.Collapsed;

        // Compact minimal top-bar handle when in MinimalPill or AutoMinimal TabAvoidance
        bool ultraSlim = geometry.HeightDip <= 16.0;
        if (ultraSlim && state == NotchVisualState.IdleActiveCompact)
        {
            IdleDockedView.Visibility = Visibility.Visible;
            IdleActiveCompactView.Visibility = Visibility.Collapsed;
        }
        bool showIdleLumen = !ultraSlim && _settings.EnableMascotLumen;
        bool hasWeather = !ultraSlim && !string.IsNullOrWhiteSpace(IdleWeatherText.Text);
        IdleClockText.Visibility = ultraSlim ? Visibility.Collapsed : Visibility.Visible;
        IdleWeatherText.Visibility = hasWeather ? Visibility.Visible : Visibility.Collapsed;
        IdleLumenCanvas.Visibility = showIdleLumen ? Visibility.Visible : Visibility.Collapsed;
        IdleStatusDot.Visibility = (!ultraSlim && !showIdleLumen) ? Visibility.Visible : Visibility.Collapsed;
        MinimalHandlePill.Visibility = ultraSlim ? Visibility.Visible : Visibility.Collapsed;
    }

    public void UpdateWeatherBadge(string? badgeText, string? tooltip)
    {
        bool hasBadge = !string.IsNullOrWhiteSpace(badgeText);
        HeaderWeatherText.Text = hasBadge ? badgeText! : string.Empty;
        HeaderWeatherButton.ToolTip = tooltip;
        HeaderWeatherButton.Visibility = hasBadge ? Visibility.Visible : Visibility.Collapsed;

        IdleWeatherText.Text = hasBadge ? $"· {badgeText}" : string.Empty;
        bool ultraSlim = _targetGeometry.HeightDip <= 20.0;
        IdleWeatherText.Visibility = (hasBadge && !ultraSlim) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnHeaderWeatherClick(object sender, RoutedEventArgs e)
    {
        LumenPetOverlay.Visibility = Visibility.Collapsed;
        WeatherBadgeClicked?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyHudContent(HudPresentationRequest hud)
    {
        HudTitleText.Text = hud.Title;

        if (!string.IsNullOrWhiteSpace(hud.Subtitle))
        {
            HudSubtitleText.Text = hud.Subtitle;
            HudSubtitleText.Visibility = Visibility.Visible;
        }
        else
        {
            HudSubtitleText.Visibility = Visibility.Collapsed;
        }

        HudIconGlyph.Text = !string.IsNullOrEmpty(hud.IconGlyph)
            ? hud.IconGlyph
            : ResolveDefaultHudGlyph(hud.Kind, hud.NormalizedValue);

        Brush hudAccent = hud.IsWarning ? _palette.StateDangerBrush : _palette.AccentInteractiveBrush;
        HudIconGlyph.Foreground = hudAccent;
        HudProgressFill.Background = hudAccent;

        if (hud.NormalizedValue.HasValue)
        {
            double clampedVal = Math.Clamp(hud.NormalizedValue.Value, 0.0, 1.0);
            _lastHudTargetValue = clampedVal;
            HudProgressTrack.Visibility = Visibility.Visible;
            _springAnimator.SetTarget(
                ChannelHudProgress,
                clampedVal,
                SpringPresets.HudBar,
                positionEpsilon: 0.002,
                velocityEpsilon: 0.002);

            double trackW = HudProgressTrack.ActualWidth > 1.0
                ? HudProgressTrack.ActualWidth
                : Math.Max(40.0, _targetGeometry.WidthDip - 110.0);
            double currentVal = Math.Clamp(_springAnimator.GetValue(ChannelHudProgress, clampedVal), 0.0, 1.0);
            HudProgressFill.Width = trackW * currentVal;
        }
        else
        {
            HudProgressTrack.Visibility = Visibility.Collapsed;
        }

        HudValueText.Text = hud.ValueLabel ?? (hud.NormalizedValue.HasValue
            ? $"{Math.Round(hud.NormalizedValue.Value * 100.0):0}%"
            : string.Empty);

        AutomationProperties.SetName(HudOverlayView, $"{hud.Title} {HudValueText.Text}".Trim());
    }

    private void OnHudProgressTrackSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_currentState == NotchVisualState.HudOverlay && HudProgressTrack.Visibility == Visibility.Visible && e.NewSize.Width > 1.0)
        {
            double hudVal = Math.Clamp(_springAnimator.GetValue(ChannelHudProgress, _lastHudTargetValue), 0.0, 1.0);
            HudProgressFill.Width = e.NewSize.Width * hudVal;
        }
    }

    private static string ResolveDefaultHudGlyph(HudKind kind, double? normalizedValue)
    {
        return kind switch
        {
            HudKind.Volume => normalizedValue switch
            {
                <= 0.001 => "\uE74F",
                < 0.33 => "\uE993",
                < 0.66 => "\uE994",
                _ => "\uE995"
            },
            HudKind.Brightness => "\uE706",
            HudKind.Battery => "\uE83F",
            HudKind.Bluetooth => "\uE702",
            HudKind.CapsLock => "\uE751",
            HudKind.NumLock => "\uE8EF",
            HudKind.KeyboardLayout => "\uE765",
            HudKind.Microphone => "\uE720",
            HudKind.Notification => "\uEA8F",
            _ => "\uE946"
        };
    }

    private static string GetActivePageKey(NotchPanelTab activeTab, string? activePluginWidgetId)
    {
        return !string.IsNullOrWhiteSpace(activePluginWidgetId)
            ? NotchPageKeys.ForPluginWidget(activePluginWidgetId)
            : NotchPageKeys.ForBuiltIn(activeTab);
    }

    private List<NotchDockPageDescriptor> GetEffectiveDockPages()
    {
        if (_dockPages.Count > 0)
        {
            return [.. _dockPages];
        }

        List<NotchPanelTab> tabs = _settings.EnabledTabs.Count > 0
            ? _settings.EnabledTabs
            : [.. NotchPageKeys.DefaultBuiltInOrder];

        List<NotchDockPageDescriptor> fallback = new(tabs.Count);
        foreach (NotchPanelTab tab in tabs)
        {
            (string glyph, string title) = NotchPageKeys.GetBuiltInMetadata(tab);
            fallback.Add(new NotchDockPageDescriptor(
                PageKey: NotchPageKeys.ForBuiltIn(tab),
                Title: title,
                IconGlyph: glyph,
                IsPlugin: false,
                BuiltInTab: tab));
        }

        return fallback;
    }

    private void RebuildSegmentedTabs(string activePageKey)
    {
        SegmentedTabBar.Children.Clear();
        List<NotchDockPageDescriptor> pages = GetEffectiveDockPages();

        NotchDockPageDescriptor? activePage = pages.FirstOrDefault(p => string.Equals(p.PageKey, activePageKey, StringComparison.OrdinalIgnoreCase));
        if (activePage is not null)
        {
            ActivePageTitleText.Text = activePage.Title;
        }
        else if (NotchPageKeys.TryParseBuiltIn(activePageKey, out NotchPanelTab parsedTab))
        {
            (_, string fallbackTitle) = NotchPageKeys.GetBuiltInMetadata(parsedTab);
            ActivePageTitleText.Text = fallbackTitle;
        }
        else
        {
            ActivePageTitleText.Text = "Plugin";
        }

        // Keep bottom dock tidy even when multiple standalone plugins are enabled
        double buttonWidth = pages.Count > 9 ? 24.0 : 28.0;

        foreach (NotchDockPageDescriptor page in pages)
        {
            bool isSelected = string.Equals(page.PageKey, activePageKey, StringComparison.OrdinalIgnoreCase);

            var iconBlock = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(page.IconGlyph) ? "\uEA86" : page.IconGlyph,
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = pages.Count > 9 ? 12 : 13,
                Foreground = isSelected ? _palette.AccentInteractiveBrush : _palette.TextTertiaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            var tabButton = new Button
            {
                Content = iconBlock,
                Style = (Style)FindResource("OpenNotchIconButtonStyle"),
                Width = buttonWidth,
                Height = 22,
                Background = isSelected
                    ? CreateFrozenBrush(_palette.IsLightMode ? Color.FromArgb(0x1C, 0x00, 0x00, 0x00) : Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF))
                    : Brushes.Transparent,
                Margin = new Thickness(1.5, 0, 1.5, 0),
                ToolTip = page.IsPlugin ? $"{page.Title} (Plugin)" : page.Title
            };
            AutomationProperties.SetName(tabButton, $"Ventana {page.Title}");

            NotchDockPageDescriptor captured = page;
            tabButton.Click += (_, _) =>
            {
                string currentKey = GetActivePageKey(_stateMachine.ActiveTab, _stateMachine.ActivePluginWidgetId);
                int oldIdx = pages.FindIndex(p => string.Equals(p.PageKey, currentKey, StringComparison.OrdinalIgnoreCase));
                int newIdx = pages.FindIndex(p => string.Equals(p.PageKey, captured.PageKey, StringComparison.OrdinalIgnoreCase));
                _pendingSlideDirection = newIdx >= oldIdx ? 1 : -1;
                LumenPetOverlay.Visibility = Visibility.Collapsed;
                ActivateDockPage(captured);
            };

            SegmentedTabBar.Children.Add(tabButton);
        }
    }

    private void ActivateDockPage(NotchDockPageDescriptor page)
    {
        if (page.IsPlugin && !string.IsNullOrWhiteSpace(page.PluginWidgetId))
        {
            _stateMachine.SetActivePluginPage(page.PluginWidgetId);
        }
        else if (page.BuiltInTab is { } builtIn)
        {
            _stateMachine.SetActiveTab(builtIn);
            TabSelected?.Invoke(this, builtIn);
        }
    }

    private void OnPrevPageClick(object sender, RoutedEventArgs e)
    {
        List<NotchDockPageDescriptor> pages = GetEffectiveDockPages();
        if (pages.Count == 0)
        {
            return;
        }

        string currentKey = GetActivePageKey(_stateMachine.ActiveTab, _stateMachine.ActivePluginWidgetId);
        int idx = pages.FindIndex(p => string.Equals(p.PageKey, currentKey, StringComparison.OrdinalIgnoreCase));
        if (idx < 0)
        {
            idx = 0;
        }

        NotchDockPageDescriptor prev = pages[(idx - 1 + pages.Count) % pages.Count];
        _pendingSlideDirection = -1;
        LumenPetOverlay.Visibility = Visibility.Collapsed;
        ActivateDockPage(prev);
    }

    private void OnNextPageClick(object sender, RoutedEventArgs e)
    {
        List<NotchDockPageDescriptor> pages = GetEffectiveDockPages();
        if (pages.Count == 0)
        {
            return;
        }

        string currentKey = GetActivePageKey(_stateMachine.ActiveTab, _stateMachine.ActivePluginWidgetId);
        int idx = pages.FindIndex(p => string.Equals(p.PageKey, currentKey, StringComparison.OrdinalIgnoreCase));
        if (idx < 0)
        {
            idx = 0;
        }

        NotchDockPageDescriptor next = pages[(idx + 1) % pages.Count];
        _pendingSlideDirection = 1;
        LumenPetOverlay.Visibility = Visibility.Collapsed;
        ActivateDockPage(next);
    }

    public void NotifyLumenPomodoroCompleted()
    {
        if (!_settings.EnableMascotLumen)
        {
            return;
        }

        var (msg, leveledUp) = _lumen.RecordPomodoroCompletion();
        PlayLumenBounce(LumenBounceTransform);
        PlayLumenBounce(IdleLumenBounceTransform);
        if (LumenPetOverlay.Visibility == Visibility.Visible)
        {
            SyncLumenOverlayUi(msg);
            PlayLumenBounce(LumenBigBounceTransform);
        }

        if (leveledUp)
        {
            _windowInterop.PlayGentleChime(GentleChimeKind.GentleAlert);
        }

        UpdateLumenExpression(_currentState);
    }

    private void UpdateLumenExpression(NotchVisualState state)
    {
        if (!_settings.EnableMascotLumen)
        {
            return;
        }

        // Sync Idle Mini-Lumen in the compact idle notch!
        if (_lumen.IsSleeping)
        {
            IdleLumenLeftEye.Height = 0.8;
            IdleLumenRightEye.Height = 0.8;
            IdleLumenOrb.Fill = _palette.TextTertiaryBrush;
        }
        else if (_isMediaPlayingHint)
        {
            IdleLumenLeftEye.Height = 2.2;
            IdleLumenRightEye.Height = 2.2;
            IdleLumenOrb.Fill = _palette.StateSuccessBrush;
        }
        else
        {
            IdleLumenLeftEye.Height = 2.2;
            IdleLumenRightEye.Height = 2.2;
            IdleLumenOrb.Fill = _palette.AccentInteractiveBrush;
        }

        if (_lumen.IsSleeping)
        {
            LumenLeftEye.Height = 0.7;
            LumenRightEye.Height = 0.7;
            LumenOrb.Fill = _palette.TextTertiaryBrush;
            LumenMouth.Data = Geometry.Parse("M 9.2,13.1 Q 11,13.1 12.8,13.1");
            LumenMascotButton.ToolTip = $"Lumen Nv. {_lumen.Level} ({_lumen.Title}) · Durmiendo 💤";
            return;
        }

        switch (state)
        {
            case NotchVisualState.DragDropTarget:
                LumenLeftEye.Height = 3.6;
                LumenRightEye.Height = 3.6;
                LumenOrb.Fill = _palette.StateSuccessBrush;
                LumenMouth.Data = Geometry.Parse("M 8.0,12.2 Q 11,15.0 14.0,12.2");
                LumenMascotButton.ToolTip = "Lumen: ¡Suelta tus archivos aquí!";
                break;
            case NotchVisualState.PinnedExpanded:
                LumenLeftEye.Height = 2.6;
                LumenRightEye.Height = 2.6;
                LumenOrb.Fill = _palette.AccentInteractiveBrush;
                LumenMouth.Data = Geometry.Parse("M 8.6,13.0 Q 11,14.2 13.4,13.0");
                LumenMascotButton.ToolTip = $"Lumen Nv. {_lumen.Level} ({_lumen.Title}) · Panel fijado";
                break;
            default:
                if (_isMediaPlayingHint)
                {
                    LumenLeftEye.Height = 2.0;
                    LumenRightEye.Height = 3.1;
                    LumenOrb.Fill = _palette.StateSuccessBrush;
                    LumenMouth.Data = Geometry.Parse("M 8.2,12.6 Q 11,14.8 13.8,12.6");
                    LumenMascotButton.ToolTip = $"Lumen Nv. {_lumen.Level} 🎵 disfrutando tu música · Clic para abrir";
                }
                else
                {
                    LumenLeftEye.Height = 2.8;
                    LumenRightEye.Height = 2.8;
                    LumenOrb.Fill = _palette.AccentInteractiveBrush;
                    LumenMouth.Data = Geometry.Parse("M 8.6,13.0 Q 11,14.4 13.4,13.0");
                    LumenMascotButton.ToolTip = $"Lumen Nv. {_lumen.Level} ({_lumen.Title}) · Clic para cuidar y acciones rápidas";
                }
                break;
        }
    }

    private void TriggerLumenBlink()
    {
        if (!_settings.EnableMascotLumen || !IsVisible)
        {
            return;
        }

        _lumenVitalityCounter++;
        if (_lumenVitalityCounter >= 7)
        {
            _lumenVitalityCounter = 0;
            _lumen.TickVitality(_isMediaPlayingHint);
            if (LumenPetOverlay.Visibility == Visibility.Visible)
            {
                SyncLumenOverlayUi(null);
            }
        }

        // Gentle idle notch presence: blink & occasional music hop when docked
        if (_currentState == NotchVisualState.IdleDocked && IdleLumenCanvas.Visibility == Visibility.Visible)
        {
            if (_isMediaPlayingHint && !_lumen.IsSleeping)
            {
                PlayLumenBounce(IdleLumenBounceTransform);
            }
            else if (!_lumen.IsSleeping)
            {
                double prevIdle = IdleLumenLeftEye.Height;
                IdleLumenLeftEye.Height = 0.5;
                IdleLumenRightEye.Height = 0.5;
                var reopenIdle = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(120) };
                reopenIdle.Tick += (_, _) =>
                {
                    reopenIdle.Stop();
                    IdleLumenLeftEye.Height = prevIdle;
                    IdleLumenRightEye.Height = prevIdle;
                };
                reopenIdle.Start();
            }
            return;
        }

        if (_currentState is not (NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded) || _lumen.IsSleeping)
        {
            return;
        }

        double prevLeft = LumenLeftEye.Height;
        double prevRight = LumenRightEye.Height;
        LumenLeftEye.Height = 0.6;
        LumenRightEye.Height = 0.6;

        if (_isMediaPlayingHint)
        {
            PlayLumenBounce(LumenBounceTransform);
        }

        var reopen = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(130) };
        reopen.Tick += (_, _) =>
        {
            reopen.Stop();
            LumenLeftEye.Height = prevLeft;
            LumenRightEye.Height = prevRight;
        };
        reopen.Start();
    }

    private void PlayOpacityFade(UIElement element, double from, double to, int durationMs)
    {
        if (!SystemParameters.ClientAreaAnimation || _springAnimator.IsReducedMotionActive)
        {
            element.Opacity = to;
            return;
        }

        var anim = new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(durationMs)))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        element.BeginAnimation(OpacityProperty, anim);
    }

    private void PlayHorizontalPageSlide(UIElement element, TranslateTransform transform, double fromX, int durationMs)
    {
        if (!SystemParameters.ClientAreaAnimation || _springAnimator.IsReducedMotionActive)
        {
            element.Opacity = 1.0;
            transform.X = 0.0;
            transform.Y = 0.0;
            return;
        }

        transform.Y = 0.0;
        var duration = new Duration(TimeSpan.FromMilliseconds(durationMs));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, duration) { EasingFunction = ease });
        transform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(fromX, 0.0, duration) { EasingFunction = ease });
    }

    private void PlayContentEntranceAnimation(UIElement element, TranslateTransform transform, double fromY, int durationMs)
    {
        if (!SystemParameters.ClientAreaAnimation || _springAnimator.IsReducedMotionActive)
        {
            element.Opacity = 1.0;
            transform.Y = 0.0;
            return;
        }

        var duration = new Duration(TimeSpan.FromMilliseconds(durationMs));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        var fade = new DoubleAnimation(0.0, 1.0, duration) { EasingFunction = ease };
        var slide = new DoubleAnimation(fromY, 0.0, duration) { EasingFunction = ease };

        element.BeginAnimation(OpacityProperty, fade);
        transform.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    private void OnLumenMascotPetClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (LumenPetOverlay.Visibility == Visibility.Visible)
        {
            LumenPetOverlay.Visibility = Visibility.Collapsed;
        }
        else
        {
            LumenPetOverlay.Visibility = Visibility.Visible;
            SyncLumenOverlayUi(_lumen.BuildContextualGreeting(_isMediaPlayingHint));
            PlayLumenBounce(LumenBigBounceTransform);
        }
    }

    private void OnCloseLumenOverlayClick(object sender, RoutedEventArgs e)
    {
        LumenPetOverlay.Visibility = Visibility.Collapsed;
    }

    private void OnLumenOverlayPetClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        PerformLumenPet();
    }

    private void OnLumenOverlayPetButtonClick(object sender, RoutedEventArgs e) => PerformLumenPet();

    private void PerformLumenPet()
    {
        var (msg, _, leveledUp) = _lumen.Pet();

        LumenLeftCheek.Opacity = 0.9;
        LumenRightCheek.Opacity = 0.9;
        LumenBigLeftCheek.Opacity = 0.9;
        LumenBigRightCheek.Opacity = 0.9;
        LumenBigLeftEye.Height = 3.0;
        LumenBigRightEye.Height = 3.0;
        LumenBigMouth.Data = Geometry.Parse("M 22,38 Q 32,47 42,38");

        SyncLumenOverlayUi(msg);
        PlayLumenBounce(LumenBounceTransform);
        PlayLumenBounce(LumenBigBounceTransform);

        if (leveledUp)
        {
            _windowInterop.PlayGentleChime(GentleChimeKind.GentleAlert);
        }

        var calm = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(1250) };
        calm.Tick += (_, _) =>
        {
            calm.Stop();
            LumenLeftCheek.Opacity = 0.0;
            LumenRightCheek.Opacity = 0.0;
            LumenBigLeftCheek.Opacity = 0.0;
            LumenBigRightCheek.Opacity = 0.0;
            SyncLumenOverlayUi(null);
            UpdateLumenExpression(_currentState);
        };
        calm.Start();
    }

    private void OnLumenFeedClick(object sender, RoutedEventArgs e)
    {
        var (msg, xpAwarded, leveledUp) = _lumen.Feed();
        if (xpAwarded)
        {
            LumenBigMouth.Data = Geometry.Parse("M 28,39 A 4,4 0 1 1 36,39 A 4,4 0 1 1 28,39");
            PlayLumenBounce(LumenBigBounceTransform);
        }

        if (leveledUp)
        {
            _windowInterop.PlayGentleChime(GentleChimeKind.GentleAlert);
        }

        SyncLumenOverlayUi(msg);
        UpdateLumenExpression(_currentState);
    }

    private void OnLumenPlayGameClick(object sender, RoutedEventArgs e)
    {
        var (msg, xpAwarded, leveledUp) = _lumen.PlayMiniGame();
        if (xpAwarded)
        {
            PlayLumenBounce(LumenBigBounceTransform);
            PlayLumenBounce(LumenBounceTransform);
        }

        if (leveledUp)
        {
            _windowInterop.PlayGentleChime(GentleChimeKind.GentleAlert);
        }

        SyncLumenOverlayUi(msg);
        UpdateLumenExpression(_currentState);
    }

    private void OnLumenNapToggleClick(object sender, RoutedEventArgs e)
    {
        string msg = _lumen.ToggleNap();
        SyncLumenOverlayUi(msg);
        UpdateLumenExpression(_currentState);
        if (!_lumen.IsSleeping)
        {
            PlayLumenBounce(LumenBigBounceTransform);
        }
    }

    private void OnLumenWaterHabitClick(object sender, RoutedEventArgs e)
    {
        var (msg, leveledUp) = _lumen.RecordHydrationHabit();
        LumenActionRequested?.Invoke(this, "hydration.add");
        SyncLumenOverlayUi(msg);
        PlayLumenBounce(LumenBigBounceTransform);
        if (leveledUp)
        {
            _windowInterop.PlayGentleChime(GentleChimeKind.GentleAlert);
        }
        UpdateLumenExpression(_currentState);
    }

    private void OnLumenPomodoroHabitClick(object sender, RoutedEventArgs e)
    {
        LumenActionRequested?.Invoke(this, "pomodoro.toggle");
        SyncLumenOverlayUi("🍅 ¡Pomodoro en marcha! Al completar la sesión real ganarás +35 XP con aviso suave.");
        PlayLumenBounce(LumenBigBounceTransform);
    }

    private void OnLumenAwakeToggleClick(object sender, RoutedEventArgs e)
    {
        LumenActionRequested?.Invoke(this, "system.awake");
        SyncLumenOverlayUi("⚡ Alternando modo Awake (evita suspensión de pantalla).");
    }

    private void OnLumenMicToggleClick(object sender, RoutedEventArgs e)
    {
        LumenActionRequested?.Invoke(this, "system.micMute");
        SyncLumenOverlayUi("🎙 Alternando silencio del micrófono del sistema.");
    }

    private void SyncLumenOverlayUi(string? speech)
    {
        string mood = _lumen.IsSleeping
            ? "Dormilón 💤"
            : (_isMediaPlayingHint ? "Bailando 🎵" : (_lumen.Happiness >= 75 ? "Feliz ✨" : "Tranquilo"));

        LumenHeaderText.Text = $"Lumen · {mood}";
        LumenHabitsSummaryText.Text = $"🍅 {_lumen.PomodorosCompleted} · 💧 {_lumen.WaterCupsToday}";
        LumenLevelText.Text = $"Nv. {_lumen.Level} · {_lumen.Title}";
        LumenXpBar.Value = _lumen.LevelProgressPercent;
        LumenXpText.Text = $"{_lumen.Xp} / {_lumen.NextLevelXp} XP";
        LumenEnergyBar.Value = _lumen.Energy;
        LumenEnergyText.Text = $"{_lumen.Energy}%";
        LumenHappinessBar.Value = _lumen.Happiness;
        LumenHappinessText.Text = $"{_lumen.Happiness}%";
        LumenNapButton.Content = _lumen.IsSleeping ? "☀ Despertar" : "😴 Siesta";
        LumenBigOrb.Fill = _lumen.IsSleeping
            ? _palette.TextTertiaryBrush
            : (_isMediaPlayingHint ? _palette.StateSuccessBrush : _palette.AccentInteractiveBrush);

        if (_lumen.IsSleeping)
        {
            LumenBigLeftEye.Height = 2.0;
            LumenBigRightEye.Height = 2.0;
            LumenBigMouth.Data = Geometry.Parse("M 28,40 Q 32,40 36,40");
        }
        else
        {
            LumenBigLeftEye.Height = 8.5;
            LumenBigRightEye.Height = 8.5;
            LumenBigMouth.Data = Geometry.Parse("M 24,39 Q 32,45 40,39");
        }

        if (!string.IsNullOrWhiteSpace(speech))
        {
            LumenSpeechText.Text = speech;
        }
    }

    private static void PlayLumenBounce(TranslateTransform target)
    {
        var jump = new DoubleAnimationUsingKeyFrames();
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(-5.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(270)), new BounceEase { Bounces = 1, Bounciness = 2 }));
        target.BeginAnimation(TranslateTransform.YProperty, jump);
    }

    private void OnLumenMascotMenuClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var menu = new ContextMenu
        {
            Background = CreateFrozenBrush(Color.FromArgb(0xF5, 0x16, 0x16, 0x1B)),
            Foreground = _palette.TextPrimaryBrush,
            BorderBrush = CreateFrozenBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4)
        };

        string mood = _lumen.IsSleeping ? "Dormilón 💤" : (_isMediaPlayingHint ? "Bailando 🎵" : (_lumen.Energy >= 70 ? "Feliz ✨" : "Cansado"));
        var statusHeader = new MenuItem
        {
            Header = $"Lumen Nv.{_lumen.Level} ({_lumen.Title}) · {mood} · ⚡{_lumen.Energy}%",
            IsEnabled = false
        };
        menu.Items.Add(statusHeader);
        menu.Items.Add(new Separator());

        var petItem = new MenuItem { Header = OpenNotchStrings.Pick("🐾 Abrir panel de Lumen", "🐾 Open Lumen panel") };
        petItem.Click += (_, _) => OnLumenMascotPetClick(sender, e);
        menu.Items.Add(petItem);

        var napItem = new MenuItem
        {
            Header = _lumen.IsSleeping
                ? OpenNotchStrings.Pick("☀ Despertar a Lumen", "☀ Wake Lumen")
                : OpenNotchStrings.Pick("😴 Modo siesta", "😴 Nap mode")
        };
        napItem.Click += (_, _) =>
        {
            _lumen.ToggleNap();
            UpdateLumenExpression(_currentState);
            if (LumenPetOverlay.Visibility == Visibility.Visible)
            {
                SyncLumenOverlayUi(null);
            }
        };
        menu.Items.Add(napItem);

        menu.Items.Add(new Separator());

        void AddAction(string header, string actionId)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => LumenActionRequested?.Invoke(this, actionId);
            menu.Items.Add(item);
        }

        AddAction(_isMediaPlayingHint
            ? OpenNotchStrings.Pick("⏯ Pausar música", "⏯ Pause music")
            : OpenNotchStrings.Pick("▶ Reanudar música", "▶ Resume music"), "media.toggle");
        AddAction(OpenNotchStrings.Pick("💧 Beber agua juntos (+1 vaso)", "💧 Drink water together (+1 glass)"), "hydration.add");
        AddAction(OpenNotchStrings.Pick("🍅 Enfocar juntos (Pomodoro)", "🍅 Focus together (Pomodoro)"), "pomodoro.toggle");
        AddAction(OpenNotchStrings.Pick("⚡ Alternar Awake", "⚡ Toggle Awake"), "system.awake");
        AddAction(OpenNotchStrings.Pick("🎙 Silenciar / Activar Mic", "🎙 Mute / Unmute Mic"), "system.micMute");
        AddAction(OpenNotchStrings.Pick("🔒 Ocultar en pantalla compartida", "🔒 Hide from screen sharing"), "privacy.toggleCapture");
        AddAction(OpenNotchStrings.Pick("⚙ Abrir Ajustes", "⚙ Open Settings"), "settings.open");

        _isContextMenuOpen = true;
        menu.Closed += (_, _) => _isContextMenuOpen = false;
        menu.PlacementTarget = LumenMascotButton;
        menu.IsOpen = true;
    }

    private void UpdateIdleClock()
    {
        DateTime now = DateTime.Now;
        IdleClockText.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
        HeaderDateClockText.Text = now.ToString("ddd d MMM · HH:mm", OpenNotchStrings.CurrentCulture);
    }

    // --- Anti-Accidental-Trigger Hover & Pointer Ergonomics ---

    private void OnNotchMouseEnter(object sender, MouseEventArgs e)
    {
        _exitGraceTimer.Stop();
        _lastPointerPos = e.GetPosition(this);
        _lastPointerTimestamp = Stopwatch.GetTimestamp();
        _velocitySuppressed = false;

        if (!_settings.EnableHoverExpand)
        {
            return;
        }

        if (_currentState is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact)
        {
            StartHoverDwellTimer();
        }
    }

    private void OnNotchMouseMove(object sender, MouseEventArgs e)
    {
        if (!_settings.EnableHoverExpand)
        {
            return;
        }

        if (_currentState is not (NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact))
        {
            return;
        }

        Point currentPos = e.GetPosition(this);
        long now = Stopwatch.GetTimestamp();

        if (_lastPointerPos.HasValue)
        {
            double dt = (now - _lastPointerTimestamp) / (double)Stopwatch.Frequency;
            if (dt > 0.002)
            {
                double vx = Math.Abs(currentPos.X - _lastPointerPos.Value.X) / dt;
                if (vx > VelocitySuppressThresholdDipPerSec)
                {
                    _velocitySuppressed = true;
                    _hoverDwellTimer.Stop();
                }
                else if (_velocitySuppressed && vx < VelocityResumeThresholdDipPerSec)
                {
                    _velocitySuppressed = false;
                    StartHoverDwellTimer();
                }
            }
        }

        _lastPointerPos = currentPos;
        _lastPointerTimestamp = now;
    }

    private void OnNotchMouseLeave(object sender, MouseEventArgs e)
    {
        _hoverDwellTimer.Stop();
        _lastPointerPos = null;
        _velocitySuppressed = false;

        if (_isContextMenuOpen || _isDraggingOver || _currentState == NotchVisualState.PinnedExpanded || IsTypingInEditableInput())
        {
            return;
        }

        if (_currentState is NotchVisualState.HoverPreview or NotchVisualState.ExpandedPanel)
        {
            int graceMs = _currentState == NotchVisualState.HoverPreview
                ? 350
                : Math.Clamp(_settings.ExitGraceMs, 150, 1200);

            _exitGraceTimer.Interval = TimeSpan.FromMilliseconds(graceMs);
            _exitGraceTimer.Stop();
            _exitGraceTimer.Start();
        }
    }

    private void StartHoverDwellTimer()
    {
        int dwellMs = Math.Clamp(_settings.HoverDwellMs, 100, 600);
        _hoverDwellTimer.Interval = TimeSpan.FromMilliseconds(dwellMs);
        _hoverDwellTimer.Stop();
        _hoverDwellTimer.Start();
    }

    private void OnHoverDwellElapsed(object? sender, EventArgs e)
    {
        _hoverDwellTimer.Stop();
        if (_velocitySuppressed || _isDraggingOver)
        {
            return;
        }

        if (_currentState is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact)
        {
            _stateMachine.TryTransition(new NotchStateRequest(NotchVisualState.HoverPreview, "HoverDwell"));
        }
    }

    private void OnExitGraceElapsed(object? sender, EventArgs e)
    {
        _exitGraceTimer.Stop();
        if (_isContextMenuOpen || _isDraggingOver || _currentState == NotchVisualState.PinnedExpanded || IsTypingInEditableInput())
        {
            return;
        }

        if (!IsMouseOver && _currentState is NotchVisualState.HoverPreview or NotchVisualState.ExpandedPanel)
        {
            _stateMachine.TryTransition(new NotchStateRequest(NotchVisualState.IdleDocked, "HoverExitGrace"));
        }
    }

    // --- Mouse Buttons, Wheel, Keyboard & Context Menu ---

    private void OnNotchLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && IsInteractiveChildControl(dep))
        {
            return;
        }

        if (_currentState is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact or NotchVisualState.HoverPreview or NotchVisualState.HudOverlay)
        {
            _hoverDwellTimer.Stop();
            _exitGraceTimer.Stop();
            _stateMachine.TryTransition(new NotchStateRequest(NotchVisualState.ExpandedPanel, "LeftClickExpand"));
            e.Handled = true;
        }
    }

    private void OnNotchMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle)
        {
            return;
        }

        if (_currentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded)
        {
            TogglePinState();
        }
        else
        {
            MediaToggleRequested?.Invoke(this, EventArgs.Empty);
        }

        e.Handled = true;
    }

    private void OnNotchRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (FindResource("NotchContextMenu") is ContextMenu menu)
        {
            menu.PlacementTarget = this;
            menu.Closed -= OnContextMenuClosed;
            menu.Closed += OnContextMenuClosed;
            _isContextMenuOpen = true;
            _exitGraceTimer.Stop();
            menu.IsOpen = true;
            e.Handled = true;
        }
    }

    private void OnContextMenuClosed(object sender, RoutedEventArgs e)
    {
        _isContextMenuOpen = false;
    }

    private void OnNotchPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        bool collapsed = _currentState is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact or NotchVisualState.HudOverlay;
        bool overHeader = _currentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded &&
                          ExpandedHeaderBar.IsMouseOver;

        if (collapsed || overHeader)
        {
            int steps = Math.Sign(e.Delta);
            if (steps != 0)
            {
                VolumeWheelDelta?.Invoke(this, steps * 2);
                e.Handled = true;
            }
        }
    }

    private void OnNotchPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_currentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded or NotchVisualState.HoverPreview)
            {
                _stateMachine.TryTransition(new NotchStateRequest(NotchVisualState.IdleDocked, "EscapeKey", Force: true));
                RestorePreviousForegroundIfNeeded();
                e.Handled = true;
            }
            return;
        }

        if (e.Key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control &&
            _currentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded)
        {
            List<NotchPanelTab> tabs = _settings.EnabledTabs.Count > 0
                ? _settings.EnabledTabs
                : [NotchPanelTab.Media, NotchPanelTab.Shelf, NotchPanelTab.Today, NotchPanelTab.System];

            int idx = 0;
            for (int i = 0; i < tabs.Count; i++)
            {
                if (tabs[i] == _stateMachine.ActiveTab)
                {
                    idx = i;
                    break;
                }
            }

            bool reverse = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            int nextIdx = reverse ? (idx - 1 + tabs.Count) % tabs.Count : (idx + 1) % tabs.Count;
            _stateMachine.SetActiveTab(tabs[nextIdx]);
            TabSelected?.Invoke(this, tabs[nextIdx]);
            e.Handled = true;
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_interactionMode == NotchInteractionMode.InteractiveActivated)
        {
            Keyboard.ClearFocus();
            SetInteractionMode(NotchInteractionMode.InteractiveNoActivate);
        }

        if (_currentState == NotchVisualState.ExpandedPanel && !_isContextMenuOpen && !IsMouseOver)
        {
            _stateMachine.TryTransition(new NotchStateRequest(NotchVisualState.IdleDocked, "ClickedOutside"));
        }
    }

    // --- OLE Drag & Drop (CF_HDROP / Text) with 0ms Expansion ---

    private void OnNotchDragEnter(object sender, DragEventArgs e)
    {
        _isDraggingOver = true;
        _hoverDwellTimer.Stop();
        _exitGraceTimer.Stop();
        UpdateDragDropCopy(e.Data);

        if (_currentState != NotchVisualState.DragDropTarget)
        {
            _stateMachine.TryTransition(new NotchStateRequest(NotchVisualState.DragDropTarget, "DragEnterImmediate", Force: true));
        }

        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnNotchDragOver(object sender, DragEventArgs e)
    {
        _isDraggingOver = true;
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnNotchDragLeave(object sender, DragEventArgs e)
    {
        _isDraggingOver = false;
        if (_currentState == NotchVisualState.DragDropTarget)
        {
            _stateMachine.TryTransition(new NotchStateRequest(NotchVisualState.IdleDocked, "DragLeave"));
        }
    }

    private void OnNotchDrop(object sender, DragEventArgs e)
    {
        _isDraggingOver = false;
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            FilesDropped?.Invoke(this, files);
            _stateMachine.TryTransition(new NotchStateRequest(
                NotchVisualState.ExpandedPanel,
                "FilesDropped",
                PreferredTab: NotchPanelTab.Shelf,
                Force: true));
        }
        else if (_currentState == NotchVisualState.DragDropTarget)
        {
            _stateMachine.TryTransition(new NotchStateRequest(NotchVisualState.IdleDocked, "EmptyDrop"));
        }

        e.Handled = true;
    }

    private void UpdateDragDropCopy(IDataObject data)
    {
        if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files)
        {
            DragDropTitleText.Text = files.Length == 1
                ? "Soltar 1 archivo en File Shelf"
                : $"Soltar {files.Length} archivos en File Shelf";
            DragDropSubtitleText.Text = "Se guardará como referencia rápida sin duplicar";
        }
        else if (data.GetDataPresent(DataFormats.Bitmap))
        {
            DragDropTitleText.Text = "Guardar imagen en Shelf";
            DragDropSubtitleText.Text = "Suelta para fijar la captura";
        }
        else
        {
            DragDropTitleText.Text = "Soltar archivos en File Shelf";
            DragDropSubtitleText.Text = "Arrastra archivos desde el Explorador";
        }
    }

    // --- Header & Context Menu Actions ---

    private void OnPinButtonClick(object sender, RoutedEventArgs e)
    {
        TogglePinState();
    }

    private void OnSettingsButtonClick(object sender, RoutedEventArgs e)
    {
        SettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnContextPinClick(object sender, RoutedEventArgs e) => TogglePinState();
    private void OnContextDockedClick(object sender, RoutedEventArgs e) => AnchorModeSwitchRequested?.Invoke(this, NotchAnchorMode.DockedNotch);
    private void OnContextFloatingClick(object sender, RoutedEventArgs e) => AnchorModeSwitchRequested?.Invoke(this, NotchAnchorMode.FloatingPill);
    private void OnContextMinimalClick(object sender, RoutedEventArgs e) => AnchorModeSwitchRequested?.Invoke(this, NotchAnchorMode.MinimalPill);
    private void OnContextHide30MinClick(object sender, RoutedEventArgs e) => SnoozeHideRequested?.Invoke(this, TimeSpan.FromMinutes(30));
    private void OnContextSettingsClick(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke(this, EventArgs.Empty);
    private void OnContextExitClick(object sender, RoutedEventArgs e) => ExitRequested?.Invoke(this, EventArgs.Empty);

    private void TogglePinState()
    {
        if (_currentState == NotchVisualState.PinnedExpanded)
        {
            _stateMachine.TryTransition(new NotchStateRequest(NotchVisualState.ExpandedPanel, "Unpin", Force: true));
        }
        else
        {
            _stateMachine.TryTransition(new NotchStateRequest(NotchVisualState.PinnedExpanded, "Pin", Force: true));
        }
    }

    private void RestorePreviousForegroundIfNeeded()
    {
        if (_previousForegroundHwnd != nint.Zero && _previousForegroundHwnd != _hwnd)
        {
            _windowInterop.RestoreForegroundWindow(_previousForegroundHwnd);
            _previousForegroundHwnd = nint.Zero;
        }
    }

    private static bool IsInteractiveChildControl(DependencyObject dep)
    {
        DependencyObject? current = dep;
        while (current is not null)
        {
            if (current is ButtonBase or Slider or TextBoxBase or PasswordBox or ScrollBar or Selector)
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return ValueTask.CompletedTask;
        }

        _isDisposed = true;
        OpenNotchStrings.LanguageChanged -= OnNotchLanguageChanged;
        _hoverDwellTimer.Stop();
        _exitGraceTimer.Stop();
        _clockTimer.Stop();
        _lumenBlinkTimer.Stop();
        _springAnimator.FrameUpdated -= OnSpringFrameUpdated;
        _springAnimator.Dispose();

        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProcHook);
            _hwndSource = null;
        }

        Close();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}
