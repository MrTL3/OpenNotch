// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenNotch.UI;

/// <summary>
/// Attached behavior that upgrades any WPF <see cref="ScrollViewer"/> from choppy discrete wheel jumps
/// to silky exponential-damping smooth scrolling, unsubscribing from <see cref="CompositionTarget.Rendering"/>
/// automatically the instant scroll velocity settles (0% idle CPU).
/// </summary>
public static class SmoothScrollBehavior
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(SmoothScrollBehavior),
        new PropertyMetadata(false, OnIsEnabledChanged));

    private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
        "State",
        typeof(ScrollAnimatorState),
        typeof(SmoothScrollBehavior),
        new PropertyMetadata(null));

    public static bool GetIsEnabled(DependencyObject obj) => (bool)obj.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject obj, bool value) => obj.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer sv)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            sv.CanContentScroll = false;
            sv.PreviewMouseWheel += OnPreviewMouseWheel;
            sv.Unloaded += OnUnloaded;
        }
        else
        {
            sv.PreviewMouseWheel -= OnPreviewMouseWheel;
            sv.Unloaded -= OnUnloaded;
            if (sv.GetValue(StateProperty) is ScrollAnimatorState state)
            {
                state.Stop();
                sv.ClearValue(StateProperty);
            }
        }
    }

    private static void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ScrollViewer sv && sv.GetValue(StateProperty) is ScrollAnimatorState state)
        {
            state.Stop();
        }
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer sv || sv.ScrollableHeight <= 0.5)
        {
            return;
        }

        if (sv.GetValue(StateProperty) is not ScrollAnimatorState state)
        {
            state = new ScrollAnimatorState(sv);
            sv.SetValue(StateProperty, state);
        }

        // Smooth wheel impulse (~56 dip per standard 120-delta notch)
        double impulse = -(e.Delta / 120.0) * 56.0;
        state.AddDelta(impulse);
        e.Handled = true;
    }

    private sealed class ScrollAnimatorState
    {
        private const double DampingRate = 14.0;
        private const double SettleEpsilon = 0.35;

        private readonly ScrollViewer _sv;
        private double _targetOffset;
        private double _currentOffset;
        private long _lastTimestamp;
        private bool _isRunning;

        public ScrollAnimatorState(ScrollViewer sv)
        {
            _sv = sv;
            _currentOffset = sv.VerticalOffset;
            _targetOffset = _currentOffset;
        }

        public void AddDelta(double delta)
        {
            if (!_isRunning)
            {
                _currentOffset = _sv.VerticalOffset;
                _targetOffset = _currentOffset;
            }

            _targetOffset = Math.Clamp(_targetOffset + delta, 0.0, _sv.ScrollableHeight);

            if (!SystemParameters.ClientAreaAnimation)
            {
                _currentOffset = _targetOffset;
                _sv.ScrollToVerticalOffset(_currentOffset);
                return;
            }

            if (!_isRunning)
            {
                _isRunning = true;
                _lastTimestamp = Stopwatch.GetTimestamp();
                CompositionTarget.Rendering += OnRendering;
            }
        }

        public void Stop()
        {
            if (_isRunning)
            {
                _isRunning = false;
                CompositionTarget.Rendering -= OnRendering;
            }
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            if (!_isRunning || !_sv.IsLoaded)
            {
                Stop();
                return;
            }

            long now = Stopwatch.GetTimestamp();
            double dt = Math.Clamp((now - _lastTimestamp) / (double)Stopwatch.Frequency, 0.001, 0.05);
            _lastTimestamp = now;

            _targetOffset = Math.Clamp(_targetOffset, 0.0, _sv.ScrollableHeight);
            double diff = _targetOffset - _currentOffset;

            if (Math.Abs(diff) <= SettleEpsilon)
            {
                _currentOffset = _targetOffset;
                _sv.ScrollToVerticalOffset(_currentOffset);
                Stop();
                return;
            }

            double factor = 1.0 - Math.Exp(-DampingRate * dt);
            _currentOffset += diff * factor;
            _sv.ScrollToVerticalOffset(_currentOffset);
        }
    }
}
