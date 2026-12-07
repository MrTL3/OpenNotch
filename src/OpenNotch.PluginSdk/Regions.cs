// SPDX-License-Identifier: Apache-2.0
namespace OpenNotch.PluginSdk;

/// <summary>
/// Logical visual regions exposed by the Open Notch shell.
/// Widgets declare supported regions without depending on notch rendering internals.
/// </summary>
public enum WidgetRegion
{
    LeftPill,
    RightPill,
    ExpandedPanel,
    HudTransient,
    HoverPreview
}

/// <summary>
/// Standardized panel tab identifiers within the expanded notch.
/// </summary>
public enum NotchPanelTab
{
    Media,
    Shelf,
    Today,
    System,
    Utilities,
    Pomodoro,
    Water,
    Clipboard
}
