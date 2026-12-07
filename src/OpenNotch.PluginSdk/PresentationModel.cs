// SPDX-License-Identifier: Apache-2.0
namespace OpenNotch.PluginSdk;

public enum PluginNodeKind
{
    Container,
    Text,
    TabularMetric,
    Icon,
    ProgressBar,
    Sparkline,
    Button,
    Badge,
    Divider
}

public enum PluginNodeLayout
{
    Vertical,
    Horizontal,
    Wrap
}

/// <summary>
/// Serializable declarative UI node rendered natively by OpenNotch.UI.
/// Works identically in Phase 1 (in-process ALC) and Phase 2 (out-of-process JSON-RPC IPC).
/// </summary>
public sealed record PluginCardNode(
    PluginNodeKind Kind,
    string? Id = null,
    string? Text = null,
    string? SecondaryText = null,
    string? IconGlyph = null,
    double? ProgressValue = null,
    double? ProgressMax = null,
    string? AccentHex = null,
    string? ActionId = null,
    IReadOnlyList<double>? SparklinePoints = null,
    PluginNodeLayout Layout = PluginNodeLayout.Vertical,
    IReadOnlyList<PluginCardNode>? Children = null);

/// <summary>
/// Declarative presentation snapshot returned by third-party plugins for a given widget region.
/// </summary>
public sealed record WidgetPresentationModel(
    string WidgetId,
    WidgetRegion Region,
    string Title,
    bool IsActive,
    IReadOnlyList<PluginCardNode> Nodes,
    string? StatusAccentHex = null,
    DateTimeOffset? UpdatedAtUtc = null);
