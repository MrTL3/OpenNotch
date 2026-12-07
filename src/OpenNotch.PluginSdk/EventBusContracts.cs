// SPDX-License-Identifier: Apache-2.0
namespace OpenNotch.PluginSdk;

/// <summary>
/// Asynchronous in-process publish/subscribe event bus with per-subscriber fault isolation.
/// </summary>
public interface IEventBus
{
    ValueTask PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
        where TEvent : notnull;

    IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler)
        where TEvent : notnull;
}
