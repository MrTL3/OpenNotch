// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;

namespace OpenNotch.Windows.Internal;

/// <summary>
/// Dedicated single-thread COM apartment worker (MTA or STA) for safe, deterministic Win32/COM operations.
/// </summary>
internal sealed class DedicatedComWorker : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;
    private volatile bool _disposed;

    public DedicatedComWorker(string name, ApartmentState apartmentState)
    {
        _thread = new Thread(RunLoop)
        {
            Name = name,
            IsBackground = true
        };
        _thread.SetApartmentState(apartmentState);
        _thread.Start();
    }

    public bool IsOnWorkerThread => Environment.CurrentManagedThreadId == _thread.ManagedThreadId;

    public Task<T> RunAsync<T>(Func<T> func, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return Task.FromException<T>(new ObjectDisposedException(nameof(DedicatedComWorker)));
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<T>(cancellationToken);
        }

        if (IsOnWorkerThread)
        {
            try
            {
                return Task.FromResult(func());
            }
            catch (Exception ex)
            {
                return Task.FromException<T>(ex);
            }
        }

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            _queue.Add(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    tcs.TrySetCanceled(cancellationToken);
                    return;
                }

                try
                {
                    tcs.TrySetResult(func());
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            }, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            tcs.TrySetException(new ObjectDisposedException(nameof(DedicatedComWorker)));
        }
        catch (OperationCanceledException)
        {
            tcs.TrySetCanceled(cancellationToken);
        }

        return tcs.Task;
    }

    public Task RunAsync(Action action, CancellationToken cancellationToken = default)
    {
        return RunAsync(() =>
        {
            action();
            return true;
        }, cancellationToken);
    }

    private void RunLoop()
    {
        foreach (Action work in _queue.GetConsumingEnumerable())
        {
            try
            {
                work();
            }
            catch
            {
                // Work items manage their own exceptions via TaskCompletionSource.
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _queue.CompleteAdding();

        if (_thread.IsAlive && !IsOnWorkerThread)
        {
            _thread.Join(TimeSpan.FromSeconds(2));
        }

        _queue.Dispose();
    }
}
