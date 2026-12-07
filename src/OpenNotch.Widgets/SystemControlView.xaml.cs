// SPDX-License-Identifier: MPL-2.0
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace OpenNotch.Widgets;

public partial class SystemControlView : UserControl
{
    private readonly DispatcherTimer _metricsTimer;
    private SystemControlViewModel? _attachedVm;

    public SystemControlView()
    {
        InitializeComponent();

        // Strictly 1-second sampling ONLY while this control is loaded & visible (0% idle overhead).
        _metricsTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _metricsTimer.Tick += (_, _) => _ = _attachedVm?.SampleMetricsOnceAsync();

        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => UpdateSamplingState();
        Unloaded += (_, _) => StopSampling();
        IsVisibleChanged += (_, _) => UpdateSamplingState();
    }

    public SystemControlView(SystemControlViewModel viewModel) : this()
    {
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _attachedVm = e.NewValue as SystemControlViewModel;
        UpdateSamplingState();
    }

    private void UpdateSamplingState()
    {
        if (IsLoaded && IsVisible && _attachedVm is not null)
        {
            _ = _attachedVm.OnViewActivatedAsync();
            if (!_metricsTimer.IsEnabled)
            {
                _metricsTimer.Start();
            }
        }
        else
        {
            StopSampling();
        }
    }

    private void StopSampling()
    {
        if (_metricsTimer.IsEnabled)
        {
            _metricsTimer.Stop();
        }
    }
}
