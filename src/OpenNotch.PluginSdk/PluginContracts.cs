// SPDX-License-Identifier: Apache-2.0
using System.ComponentModel;
using Microsoft.Extensions.Logging;

namespace OpenNotch.PluginSdk;

/// <summary>
/// Canonical plugin.json manifest schema shared across OpenNotch.Plugins and security verification.
/// Note: SHA-256 package integrity is verified externally against catalog/install checksums, never self-asserted inside plugin.json.
/// </summary>
public sealed record PluginManifest(
    int SchemaVersion,
    string Id,
    string Name,
    string Version,
    string Author,
    string SourceUrl,
    string License,
    string SdkVersion,
    string EntryAssembly,
    string EntryType,
    string UiMode,
    IReadOnlyList<string> Permissions);

public interface IWidgetDescriptor
{
    string WidgetId { get; }
    string DisplayName { get; }
    string Description { get; }
    Version ContractVersion { get; }
    IReadOnlySet<WidgetRegion> SupportedRegions { get; }
    NotchPanelTab PreferredTab { get; }
    int DefaultPriority { get; }
    IReadOnlySet<string> RequiredPermissions { get; }
    bool IsBuiltIn { get; }

    /// <summary>
    /// Optional Segoe Fluent Icons glyph shown in the notch bottom dock when this plugin opens its own dedicated window.
    /// </summary>
    string TabIconGlyph => "\uEA86";

    /// <summary>
    /// When true, this plugin widget embeds inside the built-in window specified by <see cref="PreferredTab"/>
    /// (intended only for plugins directly related to that specific built-in section).
    /// When false (default), the plugin gets its own dedicated window/page in the notch.
    /// </summary>
    bool EmbedInPreferredTab => false;
}

public interface IWidgetViewModel : INotifyPropertyChanged
{
    string WidgetId { get; }
    WidgetRegion ActiveRegion { get; }
    bool IsActive { get; }
}

public interface IPluginNetworkClient
{
    Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken = default);
}

public interface IPluginStorage
{
    string PluginDataDirectory { get; }
    Task<string?> ReadTextAsync(string relativePath, CancellationToken cancellationToken = default);
    Task WriteTextAsync(string relativePath, string content, CancellationToken cancellationToken = default);
}

/// <summary>
/// Scoped context injected into widgets and plugins. Never exposes ISecretStore or raw clipboard history.
/// </summary>
public interface IOpenNotchPluginContext
{
    string PluginId { get; }
    IEventBus EventBus { get; }
    ILogger Logger { get; }
    IPluginStorage Storage { get; }
    IPluginNetworkClient? NetworkClient { get; }
    IReadOnlySet<string> GrantedPermissions { get; }
}

public interface IWidgetInstance : IAsyncDisposable
{
    IWidgetDescriptor Descriptor { get; }
    IWidgetViewModel CreateViewModel(WidgetRegion region);
    ValueTask ActivateAsync(IOpenNotchPluginContext context, CancellationToken cancellationToken = default);
    ValueTask DeactivateAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Declarative third-party plugin widget contract (framework-independent, serializable over IPC).
/// </summary>
public interface IDeclarativePluginWidget : IWidgetInstance
{
    event EventHandler? PresentationInvalidated;
    WidgetPresentationModel BuildPresentation(WidgetRegion region);
    ValueTask InvokeActionAsync(string actionId, IReadOnlyDictionary<string, string>? args, CancellationToken cancellationToken = default);
}

public interface IOpenNotchPlugin : IAsyncDisposable
{
    string PluginId { get; }
    ValueTask InitializeAsync(IOpenNotchPluginContext context, CancellationToken cancellationToken = default);
    IReadOnlyList<IDeclarativePluginWidget> CreateWidgets();
}
