// SPDX-License-Identifier: MPL-2.0
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenNotch.Widgets;

public partial class TodayProductivityView : UserControl
{
    private readonly DispatcherTimer _clockTimer;
    private TodayProductivityViewModel? _attachedVm;

    public TodayProductivityView()
    {
        InitializeComponent();

        _clockTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _clockTimer.Tick += (_, _) => _attachedVm?.TickLiveTimers();

        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => UpdateTimerState();
        Unloaded += (_, _) => _clockTimer.Stop();
        IsVisibleChanged += (_, _) => UpdateTimerState();
    }

    public TodayProductivityView(TodayProductivityViewModel viewModel) : this()
    {
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_attachedVm is not null)
        {
            _attachedVm.PropertyChanged -= OnVmPropertyChanged;
        }

        _attachedVm = e.NewValue as TodayProductivityViewModel;
        if (_attachedVm is not null)
        {
            _attachedVm.PropertyChanged += OnVmPropertyChanged;
        }

        UpdateTimerState();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TodayProductivityViewModel.HasRunningClock))
        {
            UpdateTimerState();
        }
    }

    private void UpdateTimerState()
    {
        bool shouldTick = IsLoaded && IsVisible && _attachedVm is { HasRunningClock: true };
        if (shouldTick)
        {
            _attachedVm?.TickLiveTimers();
            if (!_clockTimer.IsEnabled)
            {
                _clockTimer.Start();
            }
        }
        else if (_clockTimer.IsEnabled)
        {
            _clockTimer.Stop();
        }
    }

    private void NewTaskTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _attachedVm is not null && _attachedVm.AddTaskCommand.CanExecute(null))
        {
            _attachedVm.AddTaskCommand.Execute(null);
            e.Handled = true;
        }
    }
}
