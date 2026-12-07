// SPDX-License-Identifier: MPL-2.0
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.UI;

namespace OpenNotch.Widgets;

/// <summary>
/// ViewModel for <see cref="WidgetRegion.LeftPill"/>, <see cref="WidgetRegion.RightPill"/>,
/// and <see cref="WidgetRegion.HoverPreview"/> (compact media controls on hover + fluid 4-bar equalizer / Lumen mascot).
/// </summary>
public sealed class CompactStatusViewModel : WidgetViewModelBase
{
    private readonly IMediaSessionProvider? _mediaProvider;
    private readonly IPomodoroService? _pomodoroService;
    private readonly ITimerAlarmService? _timerService;
    private readonly ISettingsStore? _settingsStore;
    private readonly IDisposable? _mediaEventSub;

    private string? _lastTrackKey;
    private BitmapSource? _miniArtwork;
    private BitmapSource? _hoverArtwork;
    private string _activityGlyph = "\uE823";
    private string _leftTooltip = "Open Notch";
    private string _rightText = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
    private string _rightAccentHex = "#60CDFF";
    private string _trackTitle = "Sin reproducción activa";
    private string _trackArtist = "Open Notch";
    private bool _hasArtwork;
    private bool _hasMediaActive;
    private bool _isMediaPlaying;
    private bool _hasPomodoroOrTimer;
    private bool _isMascotEnabled;
    private double _mediaProgressPercent;
    private double _waveBar1Height = 4;
    private double _waveBar2Height = 9;
    private double _waveBar3Height = 6;
    private double _waveBar4Height = 8;
    private double _mascotBounceY;
    private double _waveTime;

    public CompactStatusViewModel(
        IMediaSessionProvider? mediaProvider = null,
        IPomodoroService? pomodoroService = null,
        ITimerAlarmService? timerService = null,
        IEventBus? eventBus = null,
        WidgetRegion initialRegion = WidgetRegion.LeftPill,
        ISettingsStore? settingsStore = null)
        : base(BuiltInWidgetIds.CompactStatus, initialRegion)
    {
        _mediaProvider = mediaProvider;
        _pomodoroService = pomodoroService;
        _timerService = timerService;
        _settingsStore = settingsStore;

        TogglePlayPauseCommand = new AsyncRelayCommand(
            () => _mediaProvider?.TogglePlayPauseAsync() ?? Task.CompletedTask,
            () => _mediaProvider is not null);
        SkipPreviousCommand = new AsyncRelayCommand(
            () => _mediaProvider?.SkipPreviousAsync() ?? Task.CompletedTask,
            () => _mediaProvider is not null);
        SkipNextCommand = new AsyncRelayCommand(
            () => _mediaProvider?.SkipNextAsync() ?? Task.CompletedTask,
            () => _mediaProvider is not null);

        if (_settingsStore is not null)
        {
            _isMascotEnabled = _settingsStore.Current.EnableMascotLumen;
            _settingsStore.Changed += OnSettingsChanged;
        }

        if (_mediaProvider is not null)
        {
            _mediaProvider.CurrentChanged += OnMediaCurrentChanged;
        }

        if (_pomodoroService is not null)
        {
            _pomodoroService.Changed += OnPomodoroChanged;
        }

        if (_timerService is not null)
        {
            _timerService.Changed += OnTimersChanged;
        }

        if (eventBus is not null)
        {
            _mediaEventSub = eventBus.Subscribe<MediaTrackChangedEvent>((evt, _) =>
            {
                DispatchToUi(() => ApplyMediaSnapshot(evt.Snapshot));
                return ValueTask.CompletedTask;
            });
        }

        RefreshState();
    }

    public AsyncRelayCommand TogglePlayPauseCommand { get; }
    public AsyncRelayCommand SkipPreviousCommand { get; }
    public AsyncRelayCommand SkipNextCommand { get; }

    public BitmapSource? MiniArtwork
    {
        get => _miniArtwork;
        private set
        {
            if (SetProperty(ref _miniArtwork, value))
            {
                HasArtwork = value is not null;
            }
        }
    }

    public BitmapSource? HoverArtwork
    {
        get => _hoverArtwork;
        private set => SetProperty(ref _hoverArtwork, value);
    }

    public bool HasArtwork
    {
        get => _hasArtwork;
        private set => SetProperty(ref _hasArtwork, value);
    }

    public bool HasMediaActive
    {
        get => _hasMediaActive;
        private set => SetProperty(ref _hasMediaActive, value);
    }

    public string TrackTitle
    {
        get => _trackTitle;
        private set => SetProperty(ref _trackTitle, value);
    }

    public string TrackArtist
    {
        get => _trackArtist;
        private set => SetProperty(ref _trackArtist, value);
    }

    public string PlayPauseGlyph => IsMediaPlaying ? "\uE769" : "\uE768";

    public double MediaProgressPercent
    {
        get => _mediaProgressPercent;
        private set => SetProperty(ref _mediaProgressPercent, value);
    }

    public string ActivityGlyph
    {
        get => _activityGlyph;
        private set => SetProperty(ref _activityGlyph, value);
    }

    public string LeftTooltip
    {
        get => _leftTooltip;
        private set => SetProperty(ref _leftTooltip, value);
    }

    public string RightText
    {
        get => _rightText;
        private set => SetProperty(ref _rightText, value);
    }

    public string RightAccentHex
    {
        get => _rightAccentHex;
        private set => SetProperty(ref _rightAccentHex, value);
    }

    public bool IsMediaPlaying
    {
        get => _isMediaPlaying;
        private set
        {
            if (SetProperty(ref _isMediaPlaying, value))
            {
                OnPropertyChanged(nameof(PlayPauseGlyph));
                OnPropertyChanged(nameof(ShowCompactEqualizer));
                OnPropertyChanged(nameof(ShowCompactMascot));
            }
        }
    }

    public bool IsMascotEnabled
    {
        get => _isMascotEnabled;
        private set
        {
            if (SetProperty(ref _isMascotEnabled, value))
            {
                OnPropertyChanged(nameof(ShowCompactEqualizer));
                OnPropertyChanged(nameof(ShowCompactMascot));
            }
        }
    }

    public bool ShowCompactMascot => IsMascotEnabled && IsMediaPlaying;
    public bool ShowCompactEqualizer => IsMediaPlaying && !IsMascotEnabled;

    public bool HasPomodoroOrTimer
    {
        get => _hasPomodoroOrTimer;
        private set => SetProperty(ref _hasPomodoroOrTimer, value);
    }

    public double WaveBar1Height { get => _waveBar1Height; private set => SetProperty(ref _waveBar1Height, value); }
    public double WaveBar2Height { get => _waveBar2Height; private set => SetProperty(ref _waveBar2Height, value); }
    public double WaveBar3Height { get => _waveBar3Height; private set => SetProperty(ref _waveBar3Height, value); }
    public double WaveBar4Height { get => _waveBar4Height; private set => SetProperty(ref _waveBar4Height, value); }
    public double MascotBounceY { get => _mascotBounceY; private set => SetProperty(ref _mascotBounceY, value); }

    /// <summary>
    /// Smoothly advances the 4-bar equalizer / Lumen bounce strictly while visible &amp; playing.
    /// </summary>
    public void TickVisualUpdate(double dtSeconds = 0.06)
    {
        if (IsDisposed)
        {
            return;
        }

        RefreshRightSlot();

        if (IsMediaPlaying)
        {
            _waveTime += Math.Clamp(dtSeconds, 0.02, 0.25) * 6.5;
            WaveBar1Height = 4.0 + (4.5 * (0.5 + 0.5 * Math.Sin(_waveTime * 1.15)));
            WaveBar2Height = 4.0 + (9.0 * (0.5 + 0.5 * Math.Sin((_waveTime * 1.65) + 1.1)));
            WaveBar3Height = 4.0 + (7.5 * (0.5 + 0.5 * Math.Sin((_waveTime * 1.35) + 2.3)));
            WaveBar4Height = 4.0 + (5.5 * (0.5 + 0.5 * Math.Sin((_waveTime * 1.85) + 3.6)));
            MascotBounceY = -1.8 * Math.Abs(Math.Sin(_waveTime * 0.9));

            if (_mediaProvider?.Current is { Duration.TotalSeconds: > 0 } snap)
            {
                TimeSpan pos = _mediaProvider.GetInterpolatedPosition();
                MediaProgressPercent = Math.Clamp((pos.TotalSeconds / snap.Duration.TotalSeconds) * 100.0, 0.0, 100.0);
            }
        }
        else
        {
            WaveBar1Height = 3.5;
            WaveBar2Height = 3.5;
            WaveBar3Height = 3.5;
            WaveBar4Height = 3.5;
            MascotBounceY = 0.0;
        }
    }

    public void RefreshState()
    {
        ApplyMediaSnapshot(_mediaProvider?.Current);
        RefreshRightSlot();
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        DispatchToUi(() => IsMascotEnabled = settings.EnableMascotLumen);
    }

    private void OnMediaCurrentChanged(object? sender, MediaPlaybackSnapshot? snapshot)
    {
        DispatchToUi(() =>
        {
            ApplyMediaSnapshot(snapshot);
            RefreshRightSlot();
        });
    }

    private void OnPomodoroChanged(object? sender, PomodoroSnapshot snapshot) => DispatchToUi(RefreshRightSlot);
    private void OnTimersChanged(object? sender, EventArgs e) => DispatchToUi(RefreshRightSlot);

    private void ApplyMediaSnapshot(MediaPlaybackSnapshot? snapshot)
    {
        if (snapshot is not null && snapshot.Status != MediaPlaybackStatus.Stopped)
        {
            HasMediaActive = true;
            IsMediaPlaying = snapshot.Status == MediaPlaybackStatus.Playing;
            TrackTitle = string.IsNullOrWhiteSpace(snapshot.Title) ? "Reproduciendo..." : snapshot.Title;
            TrackArtist = !string.IsNullOrWhiteSpace(snapshot.Artist)
                ? snapshot.Artist
                : (!string.IsNullOrWhiteSpace(snapshot.Album) ? snapshot.Album : "Reproductor activo");

            string trackKey = $"{snapshot.Artist}|{snapshot.Title}|{snapshot.Album}";
            if (!string.Equals(trackKey, _lastTrackKey, StringComparison.OrdinalIgnoreCase) || _miniArtwork is null)
            {
                _lastTrackKey = trackKey;
                MiniArtwork = RawImageConverter.ToBitmapSource(snapshot.Thumbnail, decodePixelWidth: 36);
                HoverArtwork = RawImageConverter.ToBitmapSource(snapshot.Thumbnail, decodePixelWidth: 96);
            }

            if (snapshot.Duration.TotalSeconds > 0)
            {
                TimeSpan pos = _mediaProvider?.GetInterpolatedPosition() ?? snapshot.Position;
                MediaProgressPercent = Math.Clamp((pos.TotalSeconds / snapshot.Duration.TotalSeconds) * 100.0, 0.0, 100.0);
            }
            else
            {
                MediaProgressPercent = 0;
            }

            ActivityGlyph = "\uE8D6";
            LeftTooltip = string.IsNullOrWhiteSpace(snapshot.Artist)
                ? snapshot.Title
                : $"{snapshot.Title} — {snapshot.Artist}";
            IsActive = true;
            return;
        }

        HasMediaActive = false;
        IsMediaPlaying = false;
        _lastTrackKey = null;
        MiniArtwork = null;
        HoverArtwork = null;
        TrackTitle = "Sin reproducción activa";
        TrackArtist = "Open Notch";
        MediaProgressPercent = 0;

        PomodoroSnapshot? pom = _pomodoroService?.Current;
        if (pom is not null && pom.Phase != PomodoroPhase.Idle && pom.IsRunning)
        {
            ActivityGlyph = "\uE916";
            LeftTooltip = $"Pomodoro · {FormatPhase(pom.Phase)}";
            IsActive = true;
            return;
        }

        ActiveTimerItem? runningTimer = _timerService?.Items.FirstOrDefault(t => t.IsRunning);
        if (runningTimer is not null)
        {
            ActivityGlyph = "\uED5A";
            LeftTooltip = runningTimer.Label;
            IsActive = true;
            return;
        }

        ActivityGlyph = "\uE823";
        LeftTooltip = "Open Notch";
        IsActive = true;
    }

    private void RefreshRightSlot()
    {
        PomodoroSnapshot? pom = _pomodoroService?.Current;
        if (pom is not null && pom.Phase != PomodoroPhase.Idle && pom.IsRunning)
        {
            HasPomodoroOrTimer = true;
            RightText = FormatMinutesSeconds(pom.Remaining);
            RightAccentHex = pom.Phase == PomodoroPhase.Focus ? "#60CDFF" : "#5AD68A";
            return;
        }

        ActiveTimerItem? activeTimer = _timerService?.Items.FirstOrDefault(t => t.IsRunning);
        if (activeTimer is not null)
        {
            HasPomodoroOrTimer = true;
            RightText = FormatMinutesSeconds(activeTimer.ElapsedOrRemaining);
            RightAccentHex = "#F7C948";
            return;
        }

        HasPomodoroOrTimer = false;
        RightText = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
        RightAccentHex = IsMediaPlaying ? "#60CDFF" : "#B4B8C2";
    }

    private static string FormatMinutesSeconds(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        return span.TotalHours >= 1.0
            ? $"{(int)span.TotalHours:D2}:{span.Minutes:D2}:{span.Seconds:D2}"
            : $"{(int)span.TotalMinutes:D2}:{span.Seconds:D2}";
    }

    private static string FormatPhase(PomodoroPhase phase) => phase switch
    {
        PomodoroPhase.Focus => "Enfoque",
        PomodoroPhase.ShortBreak => "Descanso",
        PomodoroPhase.LongBreak => "Descanso largo",
        _ => "En espera"
    };

    protected override void DisposeManagedResources()
    {
        if (_settingsStore is not null) _settingsStore.Changed -= OnSettingsChanged;
        if (_mediaProvider is not null) _mediaProvider.CurrentChanged -= OnMediaCurrentChanged;
        if (_pomodoroService is not null) _pomodoroService.Changed -= OnPomodoroChanged;
        if (_timerService is not null) _timerService.Changed -= OnTimersChanged;
        _mediaEventSub?.Dispose();
    }
}

/// <summary>
/// Compact left-pill WPF control rendering a 20×20 dip rounded mini album art or activity glyph.
/// </summary>
public sealed class CompactLeftPillView : UserControl
{
    public CompactLeftPillView(CompactStatusViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Left;

        var boolToVis = new BoolToVisibilityConverter();
        var invBoolToVis = new BoolToVisibilityConverter { Invert = true };

        var root = new Grid { Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center };
        root.SetBinding(ToolTipProperty, new Binding(nameof(CompactStatusViewModel.LeftTooltip)));
        root.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(CompactStatusViewModel.LeftTooltip)));

        var artworkFrame = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(5),
            ClipToBounds = true,
            Background = NotchDesignTokens.OledPalette.ElevatedSurfaceBrush
        };
        artworkFrame.SetBinding(VisibilityProperty, new Binding(nameof(CompactStatusViewModel.HasArtwork)) { Converter = boolToVis });

        var image = new Image { Width = 20, Height = 20, Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        image.SetBinding(Image.SourceProperty, new Binding(nameof(CompactStatusViewModel.MiniArtwork)));
        artworkFrame.Child = image;

        var glyphBadge = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(5),
            Background = NotchDesignTokens.OledPalette.CardSurfaceBrush
        };
        glyphBadge.SetBinding(VisibilityProperty, new Binding(nameof(CompactStatusViewModel.HasArtwork)) { Converter = invBoolToVis });

        var glyph = new TextBlock
        {
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 11,
            Foreground = NotchDesignTokens.OledPalette.AccentInteractiveBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        glyph.SetBinding(TextBlock.TextProperty, new Binding(nameof(CompactStatusViewModel.ActivityGlyph)));
        glyphBadge.Child = glyph;

        root.Children.Add(artworkFrame);
        root.Children.Add(glyphBadge);
        Content = root;
    }
}

/// <summary>
/// Compact right-pill WPF control rendering a fluid 4-bar equalizer (or bouncing mini Lumen mascot)
/// plus tabular clock/Pomodoro timer. Runs at ~16 FPS strictly while visible &amp; playing (1 Hz otherwise).
/// </summary>
public sealed class CompactRightPillView : UserControl
{
    private readonly CompactStatusViewModel _viewModel;
    private readonly DispatcherTimer _timer;

    public CompactRightPillView(CompactStatusViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Right;

        var boolToVis = new BoolToVisibilityConverter();
        var hexToBrush = new HexColorToBrushConverter();

        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        // Fluid 4-bar music equalizer (visible when playing and Lumen mascot is off)
        var wavePanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Height = 14,
            Margin = new Thickness(0, 0, 6, 0)
        };
        wavePanel.SetBinding(VisibilityProperty, new Binding(nameof(CompactStatusViewModel.ShowCompactEqualizer)) { Converter = boolToVis });
        wavePanel.Children.Add(CreateWaveBar(nameof(CompactStatusViewModel.WaveBar1Height)));
        wavePanel.Children.Add(CreateWaveBar(nameof(CompactStatusViewModel.WaveBar2Height)));
        wavePanel.Children.Add(CreateWaveBar(nameof(CompactStatusViewModel.WaveBar3Height)));
        wavePanel.Children.Add(CreateWaveBar(nameof(CompactStatusViewModel.WaveBar4Height)));

        // Mini bouncing Lumen mascot (visible when playing and Lumen mascot is enabled!)
        var miniLumen = new Canvas { Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        var bounceTransform = new TranslateTransform();
        BindingOperations.SetBinding(bounceTransform, TranslateTransform.YProperty, new Binding(nameof(CompactStatusViewModel.MascotBounceY)));
        miniLumen.RenderTransform = bounceTransform;
        miniLumen.SetBinding(VisibilityProperty, new Binding(nameof(CompactStatusViewModel.ShowCompactMascot)) { Converter = boolToVis });

        var orb = new Ellipse { Width = 12, Height = 12, Fill = NotchDesignTokens.OledPalette.AccentInteractiveBrush };
        Canvas.SetLeft(orb, 2);
        Canvas.SetTop(orb, 2);
        var leftEye = new Ellipse { Width = 2, Height = 2.6, Fill = Brushes.Black };
        Canvas.SetLeft(leftEye, 5.2);
        Canvas.SetTop(leftEye, 6.2);
        var rightEye = new Ellipse { Width = 2, Height = 2.6, Fill = Brushes.Black };
        Canvas.SetLeft(rightEye, 8.8);
        Canvas.SetTop(rightEye, 6.2);
        miniLumen.Children.Add(orb);
        miniLumen.Children.Add(leftEye);
        miniLumen.Children.Add(rightEye);

        var textBlock = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI, sans-serif"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        Typography.SetNumeralAlignment(textBlock, FontNumeralAlignment.Tabular);
        textBlock.SetBinding(TextBlock.TextProperty, new Binding(nameof(CompactStatusViewModel.RightText)));
        textBlock.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(CompactStatusViewModel.RightAccentHex)) { Converter = hexToBrush });

        panel.Children.Add(wavePanel);
        panel.Children.Add(miniLumen);
        panel.Children.Add(textBlock);
        Content = panel;

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += (_, _) =>
        {
            TimeSpan desired = _viewModel.IsMediaPlaying ? TimeSpan.FromMilliseconds(100) : TimeSpan.FromSeconds(1);
            if (_timer.Interval != desired)
            {
                _timer.Interval = desired;
            }
            _viewModel.TickVisualUpdate(desired.TotalSeconds);
        };

        Loaded += (_, _) => UpdateTimerState();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) => UpdateTimerState();
    }

    private static Rectangle CreateWaveBar(string heightProperty)
    {
        var scale = new ScaleTransform(1.0, 0.4);
        BindingOperations.SetBinding(scale, ScaleTransform.ScaleYProperty, new Binding(heightProperty)
        {
            Converter = new WaveHeightToScaleConverter()
        });

        return new Rectangle
        {
            Width = 2.2,
            Height = 13.0,
            RadiusX = 1.1,
            RadiusY = 1.1,
            Fill = NotchDesignTokens.OledPalette.AccentInteractiveBrush,
            VerticalAlignment = VerticalAlignment.Bottom,
            RenderTransformOrigin = new Point(0.5, 1.0),
            RenderTransform = scale,
            Margin = new Thickness(0, 0, 1.5, 0)
        };
    }

    private sealed class WaveHeightToScaleConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is double d ? Math.Clamp(d / 13.0, 0.2, 1.0) : 0.35;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;
    }

    private void UpdateTimerState()
    {
        if (IsLoaded && IsVisible)
        {
            _timer.Interval = _viewModel.IsMediaPlaying ? TimeSpan.FromMilliseconds(60) : TimeSpan.FromSeconds(1);
            _viewModel.TickVisualUpdate(0.06);
            if (!_timer.IsEnabled) _timer.Start();
        }
        else if (_timer.IsEnabled)
        {
            _timer.Stop();
        }
    }
}

/// <summary>
/// Dedicated HoverPreview widget: shows interactive media controls (Artwork, Title/Artist, Prev/Play-Pause/Next,
/// progress bar) when media is active, or a clean clock/status summary when idle.
/// </summary>
public sealed class HoverMediaPreviewView : UserControl
{
    private readonly CompactStatusViewModel _viewModel;
    private readonly DispatcherTimer _progressTimer;

    public HoverMediaPreviewView(CompactStatusViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;

        var boolToVis = new BoolToVisibilityConverter();
        var invBoolToVis = new BoolToVisibilityConverter { Invert = true };

        var root = new Grid();

        // 1. Active Media Hover Card (quick controls)
        var mediaRoot = new Grid();
        mediaRoot.SetBinding(VisibilityProperty, new Binding(nameof(CompactStatusViewModel.HasMediaActive)) { Converter = boolToVis });
        mediaRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        mediaRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var topRow = new Grid();
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // 56x56 Album Art
        var artBorder = new Border
        {
            Width = 56,
            Height = 56,
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
            VerticalAlignment = VerticalAlignment.Center
        };
        var artGrid = new Grid();
        var artImg = new Image { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(artImg, BitmapScalingMode.HighQuality);
        artImg.SetBinding(Image.SourceProperty, new Binding(nameof(CompactStatusViewModel.HoverArtwork)));
        artImg.SetBinding(VisibilityProperty, new Binding(nameof(CompactStatusViewModel.HasArtwork)) { Converter = boolToVis });
        var artFallback = new TextBlock
        {
            Text = "\uE8D6",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 24,
            Foreground = NotchDesignTokens.OledPalette.TextTertiaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        artFallback.SetBinding(VisibilityProperty, new Binding(nameof(CompactStatusViewModel.HasArtwork)) { Converter = invBoolToVis });
        artGrid.Children.Add(artImg);
        artGrid.Children.Add(artFallback);
        artBorder.Child = artGrid;
        Grid.SetColumn(artBorder, 0);
        topRow.Children.Add(artBorder);

        // Title + Artist (large, crystal-clear hover typography)
        var textStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 10, 0)
        };
        var titleBlock = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI, sans-serif"),
            FontSize = 15.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = NotchDesignTokens.OledPalette.TextPrimaryBrush,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        titleBlock.SetBinding(TextBlock.TextProperty, new Binding(nameof(CompactStatusViewModel.TrackTitle)));

        var artistBlock = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI, sans-serif"),
            FontSize = 13,
            Foreground = NotchDesignTokens.OledPalette.TextSecondaryBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 2, 0, 0)
        };
        artistBlock.SetBinding(TextBlock.TextProperty, new Binding(nameof(CompactStatusViewModel.TrackArtist)));
        textStack.Children.Add(titleBlock);
        textStack.Children.Add(artistBlock);
        Grid.SetColumn(textStack, 1);
        topRow.Children.Add(textStack);

        // Transport Buttons (Prev / Play-Pause / Next)
        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        controls.Children.Add(CreateTransportButton("\uE892", nameof(CompactStatusViewModel.SkipPreviousCommand), "Anterior", primary: false));
        controls.Children.Add(CreateTransportButton(null, nameof(CompactStatusViewModel.TogglePlayPauseCommand), "Reproducir / Pausar", primary: true));
        controls.Children.Add(CreateTransportButton("\uE893", nameof(CompactStatusViewModel.SkipNextCommand), "Siguiente", primary: false));
        Grid.SetColumn(controls, 2);
        topRow.Children.Add(controls);

        Grid.SetRow(topRow, 0);
        mediaRoot.Children.Add(topRow);

        // Crisp Progress Bar
        var progressBar = new ProgressBar
        {
            Height = 4.5,
            Minimum = 0,
            Maximum = 100,
            Margin = new Thickness(0, 8, 0, 2),
            Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
            Foreground = NotchDesignTokens.OledPalette.AccentInteractiveBrush,
            BorderThickness = new Thickness(0)
        };
        progressBar.SetBinding(ProgressBar.ValueProperty, new Binding(nameof(CompactStatusViewModel.MediaProgressPercent)) { Mode = BindingMode.OneWay });
        Grid.SetRow(progressBar, 1);
        mediaRoot.Children.Add(progressBar);

        // 2. Idle Hover Card (no media playing)
        var idleRoot = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        idleRoot.SetBinding(VisibilityProperty, new Binding(nameof(CompactStatusViewModel.HasMediaActive)) { Converter = invBoolToVis });
        var idleTime = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI, sans-serif"),
            FontSize = 26,
            FontWeight = FontWeights.SemiBold,
            Foreground = NotchDesignTokens.OledPalette.TextPrimaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Typography.SetNumeralAlignment(idleTime, FontNumeralAlignment.Tabular);
        idleTime.SetBinding(TextBlock.TextProperty, new Binding(nameof(CompactStatusViewModel.RightText)));

        var idleHint = new TextBlock
        {
            Text = "Clic para abrir panel · Rueda para volumen",
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI, sans-serif"),
            FontSize = 12.5,
            Foreground = NotchDesignTokens.OledPalette.TextTertiaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        };
        idleRoot.Children.Add(idleTime);
        idleRoot.Children.Add(idleHint);

        root.Children.Add(mediaRoot);
        root.Children.Add(idleRoot);
        Content = root;

        _progressTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
        _progressTimer.Tick += (_, _) => _viewModel.TickVisualUpdate(0.5);
        Loaded += (_, _) => UpdateTimer();
        Unloaded += (_, _) => _progressTimer.Stop();
        IsVisibleChanged += (_, _) => UpdateTimer();
    }

    private void UpdateTimer()
    {
        if (IsLoaded && IsVisible)
        {
            _viewModel.RefreshState();
            if (!_progressTimer.IsEnabled) _progressTimer.Start();
        }
        else if (_progressTimer.IsEnabled)
        {
            _progressTimer.Stop();
        }
    }

    private static Button CreateTransportButton(string? fixedGlyph, string commandProperty, string tooltip, bool primary)
    {
        var glyph = new TextBlock
        {
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = primary ? 16 : 15,
            Foreground = primary ? Brushes.Black : NotchDesignTokens.OledPalette.TextPrimaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (fixedGlyph is not null)
        {
            glyph.Text = fixedGlyph;
        }
        else
        {
            glyph.SetBinding(TextBlock.TextProperty, new Binding(nameof(CompactStatusViewModel.PlayPauseGlyph)));
        }

        var btn = new Button
        {
            Width = primary ? 38 : 32,
            Height = primary ? 38 : 32,
            Margin = new Thickness(3, 0, 3, 0),
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Content = glyph,
            BorderThickness = new Thickness(0),
            Background = primary
                ? NotchDesignTokens.OledPalette.AccentInteractiveBrush
                : new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF))
        };

        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(primary ? 19 : 9));
        borderFactory.SetBinding(Border.BackgroundProperty, new Binding(nameof(Button.Background)) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        borderFactory.AppendChild(presenter);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };

        btn.SetBinding(Button.CommandProperty, new Binding(commandProperty));
        return btn;
    }
}
