// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.Windows;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.UI;

/// <summary>
/// Thread-safe registry mapping built-in widget ViewModels to WPF view factories and rendering
/// declarative third-party <see cref="WidgetPresentationModel"/> trees via <see cref="DeclarativePluginRenderer"/>.
/// </summary>
public sealed class WidgetViewRegistry : IWidgetViewRegistry
{
    private readonly ConcurrentDictionary<(Type ViewModelType, WidgetRegion Region), Func<IWidgetViewModel, object>> _factories = new();
    private readonly ConcurrentDictionary<string, IDeclarativePluginWidget> _declarativeWidgets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Optional active palette used when rendering declarative plugin views.
    /// </summary>
    public NotchPalette ActivePalette { get; set; } = NotchDesignTokens.OledPalette;

    public void RegisterTemplate<TViewModel>(WidgetRegion region, Func<TViewModel, object> viewFactory)
        where TViewModel : IWidgetViewModel
    {
        ArgumentNullException.ThrowIfNull(viewFactory);
        _factories[(typeof(TViewModel), region)] = vm => viewFactory((TViewModel)vm);
    }

    /// <summary>
    /// Associates a declarative plugin widget instance with its WidgetId so button actions invoke its handler.
    /// </summary>
    public void RegisterDeclarativeWidget(IDeclarativePluginWidget widget)
    {
        ArgumentNullException.ThrowIfNull(widget);
        _declarativeWidgets[widget.Descriptor.WidgetId] = widget;
    }

    public void UnregisterDeclarativeWidget(string widgetId)
    {
        if (!string.IsNullOrWhiteSpace(widgetId))
        {
            _declarativeWidgets.TryRemove(widgetId, out _);
        }
    }

    public object? ResolveView(IWidgetViewModel viewModel, WidgetRegion region)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        Type vmType = viewModel.GetType();
        if (_factories.TryGetValue((vmType, region), out Func<IWidgetViewModel, object>? exactFactory))
        {
            return exactFactory(viewModel);
        }

        // Walk base classes and implemented interfaces to support polymorphic registrations
        Type? baseType = vmType.BaseType;
        while (baseType is not null && baseType != typeof(object))
        {
            if (_factories.TryGetValue((baseType, region), out Func<IWidgetViewModel, object>? baseFactory))
            {
                return baseFactory(viewModel);
            }
            baseType = baseType.BaseType;
        }

        foreach (Type iface in vmType.GetInterfaces())
        {
            if (_factories.TryGetValue((iface, region), out Func<IWidgetViewModel, object>? ifaceFactory))
            {
                return ifaceFactory(viewModel);
            }
        }

        return null;
    }

    public object ResolveDeclarativeView(WidgetPresentationModel model, WidgetRegion region)
    {
        ArgumentNullException.ThrowIfNull(model);
        _declarativeWidgets.TryGetValue(model.WidgetId, out IDeclarativePluginWidget? widget);
        return ResolveDeclarativeView(model, region, widget);
    }

    public object ResolveDeclarativeView(
        WidgetPresentationModel model,
        WidgetRegion region,
        IDeclarativePluginWidget? pluginWidget)
    {
        ArgumentNullException.ThrowIfNull(model);
        return DeclarativePluginRenderer.Render(model, region, pluginWidget, ActivePalette);
    }
}

/// <summary>
/// Utility loader for the shared Open Notch WPF ResourceDictionary.
/// </summary>
public static class OpenNotchThemeLoader
{
    public static readonly Uri ResourceDictionaryUri =
        new("pack://application:,,,/OpenNotch.UI;component/Themes/OpenNotchResources.xaml", UriKind.Absolute);

    public static ResourceDictionary LoadResources()
    {
        return new ResourceDictionary { Source = ResourceDictionaryUri };
    }
}
