// SPDX-License-Identifier: MPL-2.0
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace OpenNotch.Widgets;

public partial class MediaLyricsView : UserControl
{
    private readonly DispatcherTimer _progressTimer;
    private readonly DispatcherTimer _lumenDanceTimer;
    private MediaLyricsViewModel? _attachedVm;
    private int _dancePhase;

    public MediaLyricsView()
    {
        InitializeComponent();

        _progressTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _progressTimer.Tick += (_, _) =>
        {
            _attachedVm?.TickPlaybackPosition();
            UpdateLumenTrackPosition();
        };

        _lumenDanceTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(580)
        };
        _lumenDanceTimer.Tick += (_, _) => StepLumenMusicDance();

        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) =>
        {
            UpdateTimerState();
            UpdateLumenTrackPosition();
        };
        Unloaded += (_, _) =>
        {
            _progressTimer.Stop();
            _lumenDanceTimer.Stop();
        };
        IsVisibleChanged += (_, _) =>
        {
            UpdateTimerState();
            UpdateLumenTrackPosition();
        };
    }

    public MediaLyricsView(MediaLyricsViewModel viewModel) : this()
    {
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_attachedVm is not null)
        {
            _attachedVm.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _attachedVm = e.NewValue as MediaLyricsViewModel;
        if (_attachedVm is not null)
        {
            _attachedVm.PropertyChanged += OnViewModelPropertyChanged;
        }

        UpdateTimerState();
        UpdateLumenTrackPosition();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MediaLyricsViewModel.IsPlaying)
            or nameof(MediaLyricsViewModel.HasActiveMedia)
            or nameof(MediaLyricsViewModel.IsLumenEnabled))
        {
            UpdateTimerState();
            UpdateLumenTrackPosition();
        }
        else if (e.PropertyName is nameof(MediaLyricsViewModel.ProgressRatio) or nameof(MediaLyricsViewModel.ShowLyrics))
        {
            UpdateLumenTrackPosition();
        }
        else if (e.PropertyName == nameof(MediaLyricsViewModel.ActiveLyricLine) && _attachedVm?.ActiveLyricLine is not null)
        {
            LyricsListBox.ScrollIntoView(_attachedVm.ActiveLyricLine);
        }
    }

    private void UpdateTimerState()
    {
        bool shouldTick = IsLoaded && IsVisible && _attachedVm is { HasActiveMedia: true, IsPlaying: true };
        if (shouldTick)
        {
            _attachedVm?.TickPlaybackPosition();
            if (!_progressTimer.IsEnabled)
            {
                _progressTimer.Start();
            }

            if (_attachedVm is { IsLumenEnabled: true } && !_lumenDanceTimer.IsEnabled)
            {
                _lumenDanceTimer.Start();
            }
        }
        else
        {
            if (_progressTimer.IsEnabled)
            {
                _progressTimer.Stop();
            }

            if (_lumenDanceTimer.IsEnabled)
            {
                _lumenDanceTimer.Stop();
                MediaLumenMoveTransform.BeginAnimation(TranslateTransform.YProperty, null);
                MediaLumenMoveTransform.Y = 0.0;
                MediaLumenNote.Opacity = 0.0;
            }
        }
    }

    private void LumenTrackCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateLumenTrackPosition();
    }

    private void UpdateLumenTrackPosition()
    {
        if (_attachedVm is null || !_attachedVm.IsLumenEnabled || LumenTrackCanvas.ActualWidth <= 20.0)
        {
            return;
        }

        double maxTravel = Math.Max(0.0, LumenTrackCanvas.ActualWidth - 20.0);
        double targetX = Math.Clamp(_attachedVm.ProgressRatio, 0.0, 1.0) * maxTravel;
        MediaLumenMoveTransform.X = targetX;
    }

    private void StepLumenMusicDance()
    {
        if (!IsLoaded || !IsVisible || _attachedVm is not { IsPlaying: true, IsLumenEnabled: true })
        {
            return;
        }

        _dancePhase = (_dancePhase + 1) % 4;
        var hop = new DoubleAnimationUsingKeyFrames();
        hop.KeyFrames.Add(new EasingDoubleKeyFrame(-3.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        hop.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        MediaLumenMoveTransform.BeginAnimation(TranslateTransform.YProperty, hop);

        // Gently float musical note every other beat
        if (_dancePhase % 2 == 0)
        {
            MediaLumenNote.BeginAnimation(OpacityProperty, new DoubleAnimation(0.95, 0.0, new Duration(TimeSpan.FromMilliseconds(520))));
            MediaLumenNoteTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, -7.0, new Duration(TimeSpan.FromMilliseconds(520))));
        }

        // Occasional wink while dancing
        MediaLumenLeftEye.Height = _dancePhase == 3 ? 1.4 : 2.6;
        MediaLumenRightEye.Height = 2.6;
    }

    private void MediaLumenSprite_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        MediaLumenLeftCheek.Opacity = 0.9;
        MediaLumenRightCheek.Opacity = 0.9;
        var jump = new DoubleAnimationUsingKeyFrames();
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(-5.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320)), new BounceEase { Bounces = 1, Bounciness = 2 }));
        MediaLumenMoveTransform.BeginAnimation(TranslateTransform.YProperty, jump);

        var calm = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(950) };
        calm.Tick += (_, _) =>
        {
            calm.Stop();
            MediaLumenLeftCheek.Opacity = 0.0;
            MediaLumenRightCheek.Opacity = 0.0;
        };
        calm.Start();
    }

    private void SeekSlider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_attachedVm is not null)
        {
            _attachedVm.IsUserSeeking = true;
        }
    }

    private void SeekSlider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_attachedVm is not null && _attachedVm.IsUserSeeking)
        {
            _ = _attachedVm.CommitSeekAsync(SeekSlider.Value);
        }
    }

    private void SeekSlider_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (_attachedVm is not null)
        {
            _attachedVm.IsUserSeeking = true;
        }
    }

    private void SeekSlider_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (_attachedVm is not null)
        {
            _ = _attachedVm.CommitSeekAsync(SeekSlider.Value);
        }
    }
}
