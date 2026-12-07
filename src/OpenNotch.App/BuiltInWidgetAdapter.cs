// SPDX-License-Identifier: MPL-2.0
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.Widgets;

namespace OpenNotch.App;

/// <summary>
/// Composition-root adapter bridging built-in widgets into <see cref="INotchHost"/>
/// while maintaining zero compile-time coupling between OpenNotch.Notch and OpenNotch.Widgets.
/// </summary>
internal sealed class BuiltInWidgetAdapter : IWidgetInstance
{
    private readonly Func<WidgetRegion, IWidgetViewModel> _factory;

    public BuiltInWidgetAdapter(IWidgetDescriptor descriptor, Func<WidgetRegion, IWidgetViewModel> factory)
    {
        Descriptor = descriptor;
        _factory = factory;
    }

    public IWidgetDescriptor Descriptor { get; }

    public IWidgetViewModel CreateViewModel(WidgetRegion region) => _factory(region);

    public ValueTask ActivateAsync(IOpenNotchPluginContext context, CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;

    public ValueTask DeactivateAsync(CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
