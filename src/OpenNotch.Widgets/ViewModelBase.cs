// SPDX-License-Identifier: MPL-2.0
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using OpenNotch.PluginSdk;

namespace OpenNotch.Widgets;

/// <summary>
/// Lightweight, zero-external-dependency observable base class for Open Notch widget ViewModels.
/// </summary>
public abstract class ViewModelBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>
    /// Safely dispatches a UI mutation onto the WPF UI thread when running under a WPF Application,
    /// or executes inline when invoked from headless unit tests.
    /// </summary>
    protected static void DispatchToUi(Action action, DispatcherPriority priority = DispatcherPriority.Normal)
    {
        ArgumentNullException.ThrowIfNull(action);

        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return;
        }

        if (!dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
        {
            _ = dispatcher.BeginInvoke(priority, action);
        }
    }
}

/// <summary>
/// Base class for all built-in Open Notch widget ViewModels implementing <see cref="IWidgetViewModel"/>.
/// </summary>
public abstract class WidgetViewModelBase : ViewModelBase, IWidgetViewModel, IDisposable
{
    private WidgetRegion _activeRegion;
    private bool _isActive = true;
    private bool _disposed;

    protected WidgetViewModelBase(string widgetId, WidgetRegion activeRegion = WidgetRegion.ExpandedPanel)
    {
        WidgetId = widgetId;
        _activeRegion = activeRegion;
    }

    public string WidgetId { get; }

    public WidgetRegion ActiveRegion
    {
        get => _activeRegion;
        set => SetProperty(ref _activeRegion, value);
    }

    public bool IsActive
    {
        get => _isActive;
        protected set => SetProperty(ref _isActive, value);
    }

    protected bool IsDisposed => _disposed;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisposeManagedResources();
        GC.SuppressFinalize(this);
    }

    protected virtual void DisposeManagedResources()
    {
    }
}

/// <summary>
/// Synchronous <see cref="ICommand"/> with safe exception containment so UI bindings never crash the shell.
/// </summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;
    private readonly Action<Exception>? _onException;

    public RelayCommand(Action execute, Func<bool>? canExecute = null, Action<Exception>? onException = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
        _onException = onException;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

    public void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        try
        {
            _execute();
        }
        catch (Exception ex)
        {
            _onException?.Invoke(ex);
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// Typed synchronous <see cref="ICommand"/> with safe exception containment.
/// </summary>
public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    private readonly Func<T?, bool>? _canExecute;
    private readonly Action<Exception>? _onException;

    public RelayCommand(Action<T?> execute, Func<T?, bool>? canExecute = null, Action<Exception>? onException = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
        _onException = onException;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter)
    {
        T? typed = ConvertParameter(parameter);
        return _canExecute?.Invoke(typed) ?? true;
    }

    public void Execute(object? parameter)
    {
        T? typed = ConvertParameter(parameter);
        if (!(_canExecute?.Invoke(typed) ?? true))
        {
            return;
        }

        try
        {
            _execute(typed);
        }
        catch (Exception ex)
        {
            _onException?.Invoke(ex);
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    private static T? ConvertParameter(object? parameter)
    {
        if (parameter is T value)
        {
            return value;
        }

        return default;
    }
}

/// <summary>
/// Asynchronous <see cref="ICommand"/> that never blocks the WPF UI thread, guards against unintended
/// reentrancy, and catches/reports exceptions safely.
/// </summary>
public sealed class AsyncRelayCommand : ICommand, INotifyPropertyChanged
{
    private readonly Func<Task> _executeAsync;
    private readonly Func<bool>? _canExecute;
    private readonly Action<Exception>? _onException;
    private readonly bool _allowConcurrentExecution;
    private int _runningCount;

    public AsyncRelayCommand(
        Func<Task> executeAsync,
        Func<bool>? canExecute = null,
        Action<Exception>? onException = null,
        bool allowConcurrentExecution = false)
    {
        _executeAsync = executeAsync ?? throw new ArgumentNullException(nameof(executeAsync));
        _canExecute = canExecute;
        _onException = onException;
        _allowConcurrentExecution = allowConcurrentExecution;
    }

    public event EventHandler? CanExecuteChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsRunning => Volatile.Read(ref _runningCount) > 0;

    public bool CanExecute(object? parameter)
    {
        if (!_allowConcurrentExecution && IsRunning)
        {
            return false;
        }

        return _canExecute?.Invoke() ?? true;
    }

    public void Execute(object? parameter)
    {
        _ = ExecuteAsync();
    }

    public async Task ExecuteAsync()
    {
        if (!CanExecute(null))
        {
            return;
        }

        Interlocked.Increment(ref _runningCount);
        NotifyExecutionStateChanged();

        try
        {
            await _executeAsync();
        }
        catch (OperationCanceledException)
        {
            // Expected cancellation path.
        }
        catch (Exception ex)
        {
            _onException?.Invoke(ex);
        }
        finally
        {
            Interlocked.Decrement(ref _runningCount);
            NotifyExecutionStateChanged();
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    private void NotifyExecutionStateChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRunning)));
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// Parameterized asynchronous <see cref="ICommand"/> with reentrancy protection and safe exception containment.
/// </summary>
public sealed class AsyncRelayCommand<T> : ICommand, INotifyPropertyChanged
{
    private readonly Func<T?, Task> _executeAsync;
    private readonly Func<T?, bool>? _canExecute;
    private readonly Action<Exception>? _onException;
    private readonly bool _allowConcurrentExecution;
    private int _runningCount;

    public AsyncRelayCommand(
        Func<T?, Task> executeAsync,
        Func<T?, bool>? canExecute = null,
        Action<Exception>? onException = null,
        bool allowConcurrentExecution = false)
    {
        _executeAsync = executeAsync ?? throw new ArgumentNullException(nameof(executeAsync));
        _canExecute = canExecute;
        _onException = onException;
        _allowConcurrentExecution = allowConcurrentExecution;
    }

    public event EventHandler? CanExecuteChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsRunning => Volatile.Read(ref _runningCount) > 0;

    public bool CanExecute(object? parameter)
    {
        if (!_allowConcurrentExecution && IsRunning)
        {
            return false;
        }

        T? typed = parameter is T v ? v : default;
        return _canExecute?.Invoke(typed) ?? true;
    }

    public void Execute(object? parameter)
    {
        T? typed = parameter is T v ? v : default;
        _ = ExecuteAsync(typed);
    }

    public async Task ExecuteAsync(T? parameter)
    {
        if (!_allowConcurrentExecution && IsRunning)
        {
            return;
        }

        if (_canExecute is not null && !_canExecute(parameter))
        {
            return;
        }

        Interlocked.Increment(ref _runningCount);
        NotifyExecutionStateChanged();

        try
        {
            await _executeAsync(parameter);
        }
        catch (OperationCanceledException)
        {
            // Expected cancellation path.
        }
        catch (Exception ex)
        {
            _onException?.Invoke(ex);
        }
        finally
        {
            Interlocked.Decrement(ref _runningCount);
            NotifyExecutionStateChanged();
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    private void NotifyExecutionStateChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRunning)));
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
