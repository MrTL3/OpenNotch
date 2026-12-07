// SPDX-License-Identifier: MPL-2.0
using OpenNotch.PluginSdk;

namespace OpenNotch.Core;

/// <summary>
/// Canonical 8-state visual machine aligned 1:1 with UI_UX_SPECIFICATION.md and ARCHITECTURE_PROPOSAL.md.
/// </summary>
public enum NotchVisualState
{
    HiddenFullscreen,
    IdleDocked,
    IdleActiveCompact,
    HudOverlay,
    HoverPreview,
    DragDropTarget,
    ExpandedPanel,
    PinnedExpanded
}

public enum NotchAnchorMode
{
    DockedNotch,
    FloatingPill,
    MinimalPill
}

public enum NotchSurfaceTheme
{
    OledSolid,
    FrostedDark,
    AdaptiveWindows11,
    DynamicAccent
}

public enum MultiMonitorStrategy
{
    PrimaryOnly,
    PinnedMonitor,
    FollowCursor,
    PerMonitorIndependent
}

public enum TabAvoidanceMode
{
    Off,
    AutoMinimal,
    SmartOffset,
    ClickThroughPassive
}

public enum NotchInteractionMode
{
    ClickThrough,
    InteractiveNoActivate,
    InteractiveActivated,
    DragTarget
}

public enum SystemBackdropKind
{
    None,
    Mica,
    AcrylicTransient,
    MicaAlt
}

[Flags]
public enum OverlayWindowFlags
{
    None = 0,
    TopMost = 1,
    ToolWindow = 2,
    NoActivate = 4,
    ClickThrough = 8
}

public sealed record NotchGeometrySnapshot(
    double WidthDip,
    double HeightDip,
    double TopMarginDip,
    double OuterCornerRadiusDip,
    double EarRadiusDip,
    double HorizontalOffsetDip,
    double Opacity,
    NotchAnchorMode AnchorMode);

public enum HudKind
{
    Volume,
    Brightness,
    Battery,
    Bluetooth,
    CapsLock,
    NumLock,
    KeyboardLayout,
    Microphone,
    Notification,
    Custom
}

public sealed record HudPresentationRequest(
    HudKind Kind,
    string Title,
    string? Subtitle = null,
    double? NormalizedValue = null,
    string? ValueLabel = null,
    string? IconGlyph = null,
    bool IsWarning = false,
    int Priority = 100,
    int DwellMs = 1600,
    bool AllowOverFullscreen = false);

public sealed record NotchStateRequest(
    NotchVisualState TargetState,
    string Reason,
    NotchPanelTab? PreferredTab = null,
    bool Force = false);

public sealed record NotchStateTransitionEventArgs(
    string MonitorId,
    NotchVisualState PreviousState,
    NotchVisualState NewState,
    string Reason,
    HudPresentationRequest? ActiveHud = null,
    NotchPanelTab? ActiveTab = null,
    string? ActivePluginWidgetId = null);

public sealed record NotchDockPageDescriptor(
    string PageKey,
    string Title,
    string IconGlyph,
    bool IsPlugin,
    NotchPanelTab? BuiltInTab = null,
    string? PluginWidgetId = null);

public static class NotchPageKeys
{
    public const string PluginPrefix = "plugin:";

    public static IReadOnlyList<NotchPanelTab> DefaultBuiltInOrder { get; } =
    [
        NotchPanelTab.Media,
        NotchPanelTab.Pomodoro,
        NotchPanelTab.Water,
        NotchPanelTab.Shelf,
        NotchPanelTab.Clipboard,
        NotchPanelTab.Today,
        NotchPanelTab.Utilities,
        NotchPanelTab.System
    ];

    public static string ForBuiltIn(NotchPanelTab tab) => tab.ToString();

    public static string ForPluginWidget(string widgetId) => PluginPrefix + widgetId;

    public static bool TryParseBuiltIn(string? key, out NotchPanelTab tab)
    {
        if (!string.IsNullOrWhiteSpace(key) &&
            !key.StartsWith(PluginPrefix, StringComparison.OrdinalIgnoreCase) &&
            Enum.TryParse(key, ignoreCase: true, out tab))
        {
            return true;
        }

        tab = default;
        return false;
    }

    public static bool TryParsePluginWidget(string? key, out string widgetId)
    {
        if (!string.IsNullOrWhiteSpace(key) &&
            key.StartsWith(PluginPrefix, StringComparison.OrdinalIgnoreCase) &&
            key.Length > PluginPrefix.Length)
        {
            widgetId = key[PluginPrefix.Length..];
            return true;
        }

        widgetId = string.Empty;
        return false;
    }

    public static (string Glyph, string Title) GetBuiltInMetadata(NotchPanelTab tab) => tab switch
    {
        NotchPanelTab.Media => ("\uE8D6", "Media"),
        NotchPanelTab.Pomodoro => ("\uE916", "Pomodoro"),
        NotchPanelTab.Water => ("\uEB42", OpenNotchStrings.Pick("Agua", "Water")),
        NotchPanelTab.Shelf => ("\uE8B7", "Shelf"),
        NotchPanelTab.Clipboard => ("\uE77F", OpenNotchStrings.Pick("Portapapeles", "Clipboard")),
        NotchPanelTab.Today => ("\uE787", OpenNotchStrings.Pick("Hoy y Tareas", "Today & Tasks")),
        NotchPanelTab.System => ("\uE9D9", OpenNotchStrings.Pick("Sistema", "System")),
        NotchPanelTab.Utilities => ("\uEC7A", OpenNotchStrings.Pick("Utilidades", "Utilities")),
        _ => ("\uE71D", tab.ToString())
    };
}

public interface INotchStateMachine
{
    string MonitorId { get; }
    NotchVisualState CurrentState { get; }
    NotchPanelTab ActiveTab { get; }
    string? ActivePluginWidgetId { get; }
    HudPresentationRequest? ActiveHud { get; }
    bool HasBackgroundActivity { get; }
    bool IsMonitorFullscreen { get; }

    event EventHandler<NotchStateTransitionEventArgs>? StateChanged;

    bool TryTransition(NotchStateRequest request);
    bool PushTransientHud(HudPresentationRequest hudRequest);
    void ExpireTransientHud();
    void SetBackgroundActivity(string sourceId, bool isActive);
    void SetMonitorFullscreen(bool isFullscreen);
    void SetActiveTab(NotchPanelTab tab);
    void SetActivePluginPage(string pluginWidgetId);
}
