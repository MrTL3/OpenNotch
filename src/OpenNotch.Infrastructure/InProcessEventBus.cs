// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using OpenNotch.PluginSdk;

namespace OpenNotch.Infrastructure;

/// <summary>
/// Thread-safe in-process publish/subscribe event bus with immutable subscriber snapshots
/// and strict per-subscriber fault isolation.
/// </summary>
public sealed class InProcessEventBus : IEventBus
{
    private readonly ConcurrentDictionary<Type, ConcurrentDictionary<long, Delegate>> _subscriptions = new();
    private readonly ILogger<InProcessEventBus>? _logger;
    private long _nextSubscriptionId;

    public InProcessEventBus(ILogger<InProcessEventBus>? logger = null)
    {
        _logger = logger;
    }

    public IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler)
        where TEvent : notnull
    {
        ArgumentNullException.ThrowIfNull(handler);

        var eventType = typeof(TEvent);
        var bucket = _subscriptions.GetOrAdd(eventType, static _ => new ConcurrentDictionary<long, Delegate>());
        var subscriptionId = Interlocked.Increment(ref _nextSubscriptionId);
        bucket[subscriptionId] = handler;

        return new Subscription(bucket, subscriptionId);
    }

    public async ValueTask PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
        where TEvent : notnull
    {
        ArgumentNullException.ThrowIfNull(@event);

        if (!_subscriptions.TryGetValue(typeof(TEvent), out var bucket) || bucket.IsEmpty)
        {
            return;
        }

        // Snapshot current subscribers so concurrent subscribe/unsubscribe during dispatch is safe.
        var snapshot = bucket.Values.ToArray();

        foreach (var rawHandler in snapshot)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (rawHandler is not Func<TEvent, CancellationToken, ValueTask> typedHandler)
            {
                continue;
            }

            try
            {
                await typedHandler(@event, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "EventBus subscriber faulted while handling {EventType}.", typeof(TEvent).Name);
            }
        }
    }

    private sealed class Subscription : IDisposable
    {
        private ConcurrentDictionary<long, Delegate>? _bucket;
        private readonly long _subscriptionId;

        public Subscription(ConcurrentDictionary<long, Delegate> bucket, long subscriptionId)
        {
            _bucket = bucket;
            _subscriptionId = subscriptionId;
        }

        public void Dispose()
        {
            var bucket = Interlocked.Exchange(ref _bucket, null);
            bucket?.TryRemove(_subscriptionId, out _);
        }
    }
}
