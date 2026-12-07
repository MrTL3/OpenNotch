// SPDX-License-Identifier: MPL-2.0
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media.Imaging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.UI;

namespace OpenNotch.Widgets;

/// <summary>
/// Observable wrapper for a synchronized <see cref="LyricLine"/> displayed in the karaoke view.
/// </summary>
public sealed class LyricLineItemViewModel : ViewModelBase
{
    private bool _isActive;
    private bool _isPast;

    public LyricLineItemViewModel(LyricLine line)
    {
        Line = line ?? throw new ArgumentNullException(nameof(line));
        TimestampFormatted = FormatTime(line.Timestamp);
    }

    public LyricLine Line { get; }
    public TimeSpan Timestamp => Line.Timestamp;
    public string Text => Line.Text;
    public string TimestampFormatted { get; }

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    public bool IsPast
    {
        get => _isPast;
        set => SetProperty(ref _isPast, value);
    }

    private static string FormatTime(TimeSpan ts)
    {
        if (ts < TimeSpan.Zero)
        {
            ts = TimeSpan.Zero;
        }

        return $"{(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}";
    }
}

/// <summary>
/// ViewModel for the Media &amp; Synchronized Lyrics tab (<see cref="NotchPanelTab.Media"/>).
/// </summary>
public sealed class MediaLyricsViewModel : WidgetViewModelBase
{
    private readonly IMediaSessionProvider? _mediaProvider;
    private readonly ILyricsProvider? _lyricsProvider;
    private readonly ISystemIntegrationProvider? _systemIntegration;
    private readonly ISettingsStore? _settingsStore;
    private readonly IEventBus? _eventBus;
    private readonly IDisposable? _volumeSub;
    private readonly IDisposable? _lyricsEventSub;

    private CancellationTokenSource? _lyricsFetchCts;
    private string? _lastTrackKey;
    private bool _suppressVolumeWrite;
    private long _lastLocalVolumeWriteTick;

    private BitmapSource? _albumArt;
    private string _title = "Sin reproducción activa";
    private string _artistAlbum = "Inicia tu reproductor favorito";
    private string _sourceLabel = string.Empty;
    private bool _hasActiveMedia;
    private bool _isPlaying;
    private bool _canSeek;
    private bool _hasMultipleSessions;
    private int _sessionCount;
    private double _positionSeconds;
    private double _durationSeconds;
    private bool _isUserSeeking;
    private double _volumePercent = 50.0;
    private bool _isMuted;
    private bool _showLyrics = true;
    private bool _isLoadingLyrics;
    private string? _lyricsStatusMessage;
    private string? _lyricsSourceBadge;
    private string? _plainTextFallback;
    private LyricLineItemViewModel? _activeLyricLine;
    private string? _errorMessage;
    private bool _isLumenEnabled = true;

    public MediaLyricsViewModel(
        IMediaSessionProvider? mediaProvider = null,
        ILyricsProvider? lyricsProvider = null,
        ISystemIntegrationProvider? systemIntegration = null,
        ISettingsStore? settingsStore = null,
        IEventBus? eventBus = null)
        : base(BuiltInWidgetIds.MediaLyrics, WidgetRegion.ExpandedPanel)
    {
        _mediaProvider = mediaProvider;
        _lyricsProvider = lyricsProvider;
        _systemIntegration = systemIntegration;
        _settingsStore = settingsStore;
        _eventBus = eventBus;

        LyricLines = new ObservableCollection<LyricLineItemViewModel>();

        TogglePlayPauseCommand = new AsyncRelayCommand(TogglePlayPauseAsync, () => HasActiveMedia, HandleError);
        SkipPreviousCommand = new AsyncRelayCommand(SkipPreviousAsync, () => HasActiveMedia, HandleError);
        SkipNextCommand = new AsyncRelayCommand(SkipNextAsync, () => HasActiveMedia, HandleError);
        CycleSessionCommand = new AsyncRelayCommand(CycleSessionAsync, () => HasMultipleSessions, HandleError);
        ToggleMuteCommand = new AsyncRelayCommand(ToggleMuteAsync, () => _systemIntegration is not null, HandleError);
        ToggleLyricsCommand = new RelayCommand(() => ShowLyrics = !ShowLyrics);
        SeekToLyricLineCommand = new AsyncRelayCommand<LyricLineItemViewModel>(SeekToLyricLineAsync, line => line is not null && CanSeek, HandleError);
        RefreshLyricsCommand = new AsyncRelayCommand(() => FetchLyricsForCurrentTrackAsync(force: true), () => HasActiveMedia, HandleError);

        if (_mediaProvider is not null)
        {
            _mediaProvider.CurrentChanged += OnMediaCurrentChanged;
        }

        if (_settingsStore is not null)
        {
            _isLumenEnabled = _settingsStore.Current.EnableMascotLumen;
            _settingsStore.Changed += OnSettingsChanged;
        }

        if (eventBus is not null)
        {
            _volumeSub = eventBus.Subscribe<VolumeChangedEvent>((evt, _) =>
            {
                DispatchToUi(() => ApplyExternalVolume(evt.VolumeScalar, evt.IsMuted));
                return ValueTask.CompletedTask;
            });

            _lyricsEventSub = eventBus.Subscribe<LyricsUpdatedEvent>((evt, _) =>
            {
                DispatchToUi(() => ApplySyncedLyrics(evt.Lyrics));
                return ValueTask.CompletedTask;
            });
        }

        ApplySnapshot(_mediaProvider?.Current);
        _ = LoadInitialVolumeAsync();
    }

    public ObservableCollection<LyricLineItemViewModel> LyricLines { get; }

    public AsyncRelayCommand TogglePlayPauseCommand { get; }
    public AsyncRelayCommand SkipPreviousCommand { get; }
    public AsyncRelayCommand SkipNextCommand { get; }
    public AsyncRelayCommand CycleSessionCommand { get; }
    public AsyncRelayCommand ToggleMuteCommand { get; }
    public RelayCommand ToggleLyricsCommand { get; }
    public AsyncRelayCommand<LyricLineItemViewModel> SeekToLyricLineCommand { get; }
    public AsyncRelayCommand RefreshLyricsCommand { get; }

    public BitmapSource? AlbumArt
    {
        get => _albumArt;
        private set
        {
            if (SetProperty(ref _albumArt, value))
            {
                OnPropertyChanged(nameof(HasAlbumArt));
            }
        }
    }

    public bool HasAlbumArt => _albumArt is not null;

    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    public string ArtistAlbum
    {
        get => _artistAlbum;
        private set => SetProperty(ref _artistAlbum, value);
    }

    public string SourceLabel
    {
        get => _sourceLabel;
        private set => SetProperty(ref _sourceLabel, value);
    }

    public bool HasActiveMedia
    {
        get => _hasActiveMedia;
        private set
        {
            if (SetProperty(ref _hasActiveMedia, value))
            {
                TogglePlayPauseCommand.RaiseCanExecuteChanged();
                SkipPreviousCommand.RaiseCanExecuteChanged();
                SkipNextCommand.RaiseCanExecuteChanged();
                RefreshLyricsCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsPlaying
    {
        get => _isPlaying;
        private set
        {
            if (SetProperty(ref _isPlaying, value))
            {
                OnPropertyChanged(nameof(PlayPauseGlyph));
                OnPropertyChanged(nameof(PlayPauseTooltip));
            }
        }
    }

    public string PlayPauseGlyph => IsPlaying ? "\uE769" : "\uE768";
    public string PlayPauseTooltip => IsPlaying
        ? OpenNotchStrings.Pick("Pausar", "Pause")
        : OpenNotchStrings.Pick("Reproducir", "Play");

    public bool CanSeek
    {
        get => _canSeek;
        private set
        {
            if (SetProperty(ref _canSeek, value))
            {
                SeekToLyricLineCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasMultipleSessions
    {
        get => _hasMultipleSessions;
        private set
        {
            if (SetProperty(ref _hasMultipleSessions, value))
            {
                CycleSessionCommand.RaiseCanExecuteChanged();
                OnPropertyChanged(nameof(ArtworkTooltip));
            }
        }
    }

    public int SessionCount
    {
        get => _sessionCount;
        private set => SetProperty(ref _sessionCount, value);
    }

    public string ArtworkTooltip => HasMultipleSessions
        ? $"Clic para cambiar de reproductor ({SessionCount} activos)"
        : "Carátula del álbum";

    public double PositionSeconds
    {
        get => _positionSeconds;
        set
        {
            double clamped = Math.Clamp(value, 0.0, Math.Max(0.0, DurationSeconds));
            if (SetProperty(ref _positionSeconds, clamped))
            {
                OnPropertyChanged(nameof(PositionFormatted));
                OnPropertyChanged(nameof(ProgressRatio));
                UpdateActiveLyricHighlight(TimeSpan.FromSeconds(clamped));
            }
        }
    }

    public double DurationSeconds
    {
        get => _durationSeconds;
        private set
        {
            double safe = Math.Max(0.0, value);
            if (SetProperty(ref _durationSeconds, safe))
            {
                OnPropertyChanged(nameof(DurationFormatted));
                OnPropertyChanged(nameof(HasValidDuration));
                OnPropertyChanged(nameof(ProgressRatio));
            }
        }
    }

    public double ProgressRatio => DurationSeconds > 0.5
        ? Math.Clamp(PositionSeconds / DurationSeconds, 0.0, 1.0)
        : 0.0;

    public bool IsLumenEnabled
    {
        get => _isLumenEnabled;
        private set => SetProperty(ref _isLumenEnabled, value);
    }

    public bool HasValidDuration => DurationSeconds > 0.5;
    public string PositionFormatted => FormatDuration(TimeSpan.FromSeconds(PositionSeconds));
    public string DurationFormatted => FormatDuration(TimeSpan.FromSeconds(DurationSeconds));

    public bool IsUserSeeking
    {
        get => _isUserSeeking;
        set => SetProperty(ref _isUserSeeking, value);
    }

    public double VolumePercent
    {
        get => _volumePercent;
        set
        {
            double clamped = Math.Clamp(value, 0.0, 100.0);
            if (SetProperty(ref _volumePercent, clamped))
            {
                OnPropertyChanged(nameof(VolumeLabel));
                OnPropertyChanged(nameof(VolumeGlyph));
                if (!_suppressVolumeWrite && _systemIntegration is not null)
                {
                    _lastLocalVolumeWriteTick = Environment.TickCount64;
                    _ = SetVolumeSafeAsync((float)(clamped / 100.0));
                }
            }
        }
    }

    public bool IsMuted
    {
        get => _isMuted;
        private set
        {
            if (SetProperty(ref _isMuted, value))
            {
                OnPropertyChanged(nameof(VolumeGlyph));
            }
        }
    }

    public string VolumeLabel => $"{Math.Round(VolumePercent):0}%";

    public string VolumeGlyph
    {
        get
        {
            if (IsMuted || VolumePercent <= 0.5)
            {
                return "\uE74F"; // Mute
            }

            if (VolumePercent < 34)
            {
                return "\uE993"; // Volume1
            }

            if (VolumePercent < 67)
            {
                return "\uE994"; // Volume2
            }

            return "\uE995"; // Volume3
        }
    }

    public bool ShowLyrics
    {
        get => _showLyrics;
        set
        {
            if (SetProperty(ref _showLyrics, value))
            {
                OnPropertyChanged(nameof(LyricsToggleLabel));
                _ = _eventBus?.PublishAsync(new NotchLayoutPreferenceChangedEvent(NotchPanelTab.Media, value));
                if (value && HasActiveMedia && LyricLines.Count == 0 && string.IsNullOrWhiteSpace(PlainTextFallback))
                {
                    _ = FetchLyricsForCurrentTrackAsync(force: false);
                }
            }
        }
    }

    public string LyricsToggleLabel => ShowLyrics ? "Ocultar letras" : "Letras";

    public bool IsLoadingLyrics
    {
        get => _isLoadingLyrics;
        private set => SetProperty(ref _isLoadingLyrics, value);
    }

    public string? LyricsStatusMessage
    {
        get => _lyricsStatusMessage;
        private set => SetProperty(ref _lyricsStatusMessage, value);
    }

    public string? LyricsSourceBadge
    {
        get => _lyricsSourceBadge;
        private set => SetProperty(ref _lyricsSourceBadge, value);
    }

    public string? PlainTextFallback
    {
        get => _plainTextFallback;
        private set
        {
            if (SetProperty(ref _plainTextFallback, value))
            {
                OnPropertyChanged(nameof(HasPlainTextFallback));
            }
        }
    }

    public bool HasPlainTextFallback => !string.IsNullOrWhiteSpace(PlainTextFallback) && LyricLines.Count == 0;
    public bool HasSyncedLines => LyricLines.Count > 0;

    public LyricLineItemViewModel? ActiveLyricLine
    {
        get => _activeLyricLine;
        private set => SetProperty(ref _activeLyricLine, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    /// <summary>
    /// Called by the view's <see cref="System.Windows.Threading.DispatcherTimer"/> strictly while visible &amp; playing.
    /// </summary>
    public void TickPlaybackPosition()
    {
        if (IsDisposed || !HasActiveMedia || !IsPlaying || IsUserSeeking || _mediaProvider is null)
        {
            return;
        }

        TimeSpan interpolated = _mediaProvider.GetInterpolatedPosition();
        double seconds = interpolated.TotalSeconds;
        if (DurationSeconds > 0 && seconds > DurationSeconds)
        {
            seconds = DurationSeconds;
        }

        PositionSeconds = seconds;
    }

    public async Task CommitSeekAsync(double targetSeconds)
    {
        IsUserSeeking = false;
        if (_mediaProvider is null || !CanSeek)
        {
            return;
        }

        double clamped = Math.Clamp(targetSeconds, 0.0, Math.Max(0.0, DurationSeconds));
        PositionSeconds = clamped;
        try
        {
            await _mediaProvider.SeekAsync(TimeSpan.FromSeconds(clamped));
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
    }

    private void OnMediaCurrentChanged(object? sender, MediaPlaybackSnapshot? snapshot)
    {
        DispatchToUi(() => ApplySnapshot(snapshot));
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        DispatchToUi(() =>
        {
            IsLumenEnabled = settings.EnableMascotLumen;
            if (HasActiveMedia && ShowLyrics)
            {
                _ = FetchLyricsForCurrentTrackAsync(force: true);
            }
            else
            {
                UpdateLyricsEmptyState();
            }
        });
    }

    private void ApplySnapshot(MediaPlaybackSnapshot? snapshot)
    {
        IReadOnlyList<MediaSessionSummary> sessions = _mediaProvider?.ActiveSessions ?? Array.Empty<MediaSessionSummary>();
        SessionCount = sessions.Count;
        HasMultipleSessions = sessions.Count > 1;

        if (snapshot is null || (snapshot.Status == MediaPlaybackStatus.Stopped && string.IsNullOrWhiteSpace(snapshot.Title)))
        {
            HasActiveMedia = false;
            IsPlaying = false;
            CanSeek = false;
            AlbumArt = null;
            Title = "Sin reproducción activa";
            ArtistAlbum = "Inicia Spotify, YouTube Music o un reproductor SMTC";
            SourceLabel = string.Empty;
            DurationSeconds = 0;
            PositionSeconds = 0;
            _lastTrackKey = null;
            ClearLyrics();
            UpdateLyricsEmptyState();
            return;
        }

        HasActiveMedia = true;
        IsPlaying = snapshot.Status == MediaPlaybackStatus.Playing;
        CanSeek = snapshot.CanSeek && snapshot.Duration > TimeSpan.Zero;
        Title = string.IsNullOrWhiteSpace(snapshot.Title) ? "Pista desconocida" : snapshot.Title;

        ArtistAlbum = (string.IsNullOrWhiteSpace(snapshot.Artist), string.IsNullOrWhiteSpace(snapshot.Album)) switch
        {
            (false, false) => $"{snapshot.Artist} · {snapshot.Album}",
            (false, true) => snapshot.Artist,
            (true, false) => snapshot.Album,
            _ => FormatAppName(snapshot.SourceAppId)
        };

        string appName = FormatAppName(snapshot.SourceAppId);
        int activeIdx = -1;
        for (int i = 0; i < sessions.Count; i++)
        {
            if (string.Equals(sessions[i].SessionId, snapshot.SessionId, StringComparison.OrdinalIgnoreCase))
            {
                activeIdx = i;
                break;
            }
        }

        SourceLabel = sessions.Count > 1 && activeIdx >= 0
            ? $"{appName} ({activeIdx + 1}/{sessions.Count})"
            : appName;

        string trackKey = BuildTrackKey(snapshot);
        bool trackChanged = !string.Equals(_lastTrackKey, trackKey, StringComparison.OrdinalIgnoreCase);
        if (trackChanged || _albumArt is null)
        {
            AlbumArt = RawImageConverter.ToBitmapSource(snapshot.Thumbnail, decodePixelWidth: 120);
        }

        DurationSeconds = Math.Max(0.0, snapshot.Duration.TotalSeconds);

        if (!IsUserSeeking)
        {
            TimeSpan currentPos = _mediaProvider?.GetInterpolatedPosition() ?? snapshot.Position;
            PositionSeconds = currentPos.TotalSeconds;
        }

        if (trackChanged)
        {
            _lastTrackKey = trackKey;
            ClearLyrics();
            if (ShowLyrics)
            {
                _ = FetchLyricsForCurrentTrackAsync(force: false);
            }
            else
            {
                UpdateLyricsEmptyState();
            }
        }
    }

    private async Task FetchLyricsForCurrentTrackAsync(bool force)
    {
        MediaPlaybackSnapshot? snapshot = _mediaProvider?.Current;
        if (snapshot is null || string.IsNullOrWhiteSpace(snapshot.Title))
        {
            UpdateLyricsEmptyState();
            return;
        }

        PrivacyNetworkSettings? privacy = _settingsStore?.Current.Privacy;
        if (privacy is not null && (privacy.StrictOfflineMode || !privacy.EnableSyncedLyricsOptIn))
        {
            ClearLyrics();
            LyricsStatusMessage = privacy.StrictOfflineMode
                ? "Letras sincronizadas desactivadas en Modo Offline Estricto. Activa LRCLIB en Ajustes → Privacidad."
                : "Letras sincronizadas (LRCLIB) desactivadas por privacidad. Actívalas opcionalmente en Ajustes.";
            return;
        }

        if (_lyricsProvider is null)
        {
            ClearLyrics();
            LyricsStatusMessage = "Proveedor de letras no configurado.";
            return;
        }

        if (!force && LyricLines.Count > 0 && string.Equals(_lastTrackKey, BuildTrackKey(snapshot), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _lyricsFetchCts?.Cancel();
        _lyricsFetchCts?.Dispose();
        _lyricsFetchCts = new CancellationTokenSource();
        CancellationToken ct = _lyricsFetchCts.Token;

        IsLoadingLyrics = true;
        LyricsStatusMessage = "Buscando letras sincronizadas en LRCLIB...";
        LyricsSourceBadge = null;

        try
        {
            SyncedLyrics? lyrics = await _lyricsProvider.GetLyricsAsync(
                snapshot.Title,
                snapshot.Artist,
                snapshot.Album,
                snapshot.Duration,
                ct);

            if (ct.IsCancellationRequested)
            {
                return;
            }

            DispatchToUi(() => ApplySyncedLyrics(lyrics));
        }
        catch (OperationCanceledException)
        {
            // Superseded by track change.
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                DispatchToUi(() =>
                {
                    IsLoadingLyrics = false;
                    LyricsStatusMessage = $"No se pudieron cargar letras: {ex.Message}";
                });
            }
        }
    }

    private void ApplySyncedLyrics(SyncedLyrics? lyrics)
    {
        IsLoadingLyrics = false;
        LyricLines.Clear();
        ActiveLyricLine = null;
        PlainTextFallback = null;

        if (lyrics is null)
        {
            LyricsSourceBadge = null;
            LyricsStatusMessage = "Esta canción no tiene letras disponibles en LRCLIB.";
            OnPropertyChanged(nameof(HasSyncedLines));
            OnPropertyChanged(nameof(HasPlainTextFallback));
            return;
        }

        LyricsSourceBadge = lyrics.Source;

        if (lyrics.Lines.Count > 0)
        {
            foreach (LyricLine line in lyrics.Lines)
            {
                LyricLines.Add(new LyricLineItemViewModel(line));
            }

            LyricsStatusMessage = null;
            UpdateActiveLyricHighlight(TimeSpan.FromSeconds(PositionSeconds));
        }
        else if (!string.IsNullOrWhiteSpace(lyrics.PlainTextFallback))
        {
            PlainTextFallback = lyrics.PlainTextFallback;
            LyricsStatusMessage = null;
        }
        else
        {
            LyricsStatusMessage = "Esta canción es instrumental o no tiene líneas sincronizadas en LRCLIB.";
        }

        OnPropertyChanged(nameof(HasSyncedLines));
        OnPropertyChanged(nameof(HasPlainTextFallback));
    }

    private void UpdateActiveLyricHighlight(TimeSpan currentPosition)
    {
        if (LyricLines.Count == 0)
        {
            return;
        }

        int activeIndex = -1;
        for (int i = 0; i < LyricLines.Count; i++)
        {
            if (LyricLines[i].Timestamp <= currentPosition + TimeSpan.FromMilliseconds(180))
            {
                activeIndex = i;
            }
            else
            {
                break;
            }
        }

        LyricLineItemViewModel? newActive = activeIndex >= 0 ? LyricLines[activeIndex] : null;
        for (int i = 0; i < LyricLines.Count; i++)
        {
            LyricLines[i].IsActive = i == activeIndex;
            LyricLines[i].IsPast = activeIndex >= 0 && i < activeIndex;
        }

        if (!ReferenceEquals(ActiveLyricLine, newActive))
        {
            ActiveLyricLine = newActive;
        }
    }

    private void ClearLyrics()
    {
        LyricLines.Clear();
        ActiveLyricLine = null;
        PlainTextFallback = null;
        LyricsSourceBadge = null;
        IsLoadingLyrics = false;
        OnPropertyChanged(nameof(HasSyncedLines));
        OnPropertyChanged(nameof(HasPlainTextFallback));
    }

    private void UpdateLyricsEmptyState()
    {
        if (!HasActiveMedia)
        {
            LyricsStatusMessage = "Reproduce música para ver letras sincronizadas karaoke.";
            return;
        }

        PrivacyNetworkSettings? privacy = _settingsStore?.Current.Privacy;
        if (privacy is not null && (privacy.StrictOfflineMode || !privacy.EnableSyncedLyricsOptIn))
        {
            LyricsStatusMessage = privacy.StrictOfflineMode
                ? "Letras sincronizadas desactivadas en Modo Offline Estricto. Activa LRCLIB en Ajustes → Privacidad."
                : "Letras sincronizadas (LRCLIB) desactivadas. Actívalas en Ajustes → Privacidad.";
            return;
        }

        if (LyricLines.Count == 0 && string.IsNullOrWhiteSpace(PlainTextFallback))
        {
            LyricsStatusMessage = "Sin letras cargadas para esta pista.";
        }
    }

    private async Task LoadInitialVolumeAsync()
    {
        if (_systemIntegration is null)
        {
            return;
        }

        try
        {
            float vol = await _systemIntegration.GetMasterVolumeAsync();
            bool muted = await _systemIntegration.GetMasterMuteAsync();
            DispatchToUi(() => ApplyExternalVolume(vol, muted));
        }
        catch
        {
            // Audio endpoint may be unavailable in headless sessions.
        }
    }

    private void ApplyExternalVolume(float scalar, bool isMuted)
    {
        if (Environment.TickCount64 - _lastLocalVolumeWriteTick < 250)
        {
            return;
        }

        _suppressVolumeWrite = true;
        try
        {
            VolumePercent = Math.Clamp(scalar * 100.0, 0.0, 100.0);
            IsMuted = isMuted;
        }
        finally
        {
            _suppressVolumeWrite = false;
        }
    }

    private async Task SetVolumeSafeAsync(float scalar)
    {
        if (_systemIntegration is null)
        {
            return;
        }

        try
        {
            await _systemIntegration.SetMasterVolumeAsync(Math.Clamp(scalar, 0f, 1f));
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
    }

    private Task TogglePlayPauseAsync() => _mediaProvider?.TogglePlayPauseAsync() ?? Task.CompletedTask;
    private Task SkipPreviousAsync() => _mediaProvider?.SkipPreviousAsync() ?? Task.CompletedTask;
    private Task SkipNextAsync() => _mediaProvider?.SkipNextAsync() ?? Task.CompletedTask;

    private async Task CycleSessionAsync()
    {
        if (_mediaProvider is null)
        {
            return;
        }

        IReadOnlyList<MediaSessionSummary> sessions = _mediaProvider.ActiveSessions;
        if (sessions.Count <= 1)
        {
            return;
        }

        string? currentId = _mediaProvider.Current?.SessionId;
        int currentIndex = 0;
        for (int i = 0; i < sessions.Count; i++)
        {
            if (string.Equals(sessions[i].SessionId, currentId, StringComparison.OrdinalIgnoreCase))
            {
                currentIndex = i;
                break;
            }
        }

        int nextIndex = (currentIndex + 1) % sessions.Count;
        await _mediaProvider.SelectSessionAsync(sessions[nextIndex].SessionId);
    }

    private async Task ToggleMuteAsync()
    {
        if (_systemIntegration is null)
        {
            return;
        }

        await _systemIntegration.ToggleMasterMuteAsync();
        bool muted = await _systemIntegration.GetMasterMuteAsync();
        DispatchToUi(() => IsMuted = muted);
    }

    private async Task SeekToLyricLineAsync(LyricLineItemViewModel? item)
    {
        if (item is null || !CanSeek || _mediaProvider is null)
        {
            return;
        }

        await CommitSeekAsync(item.Timestamp.TotalSeconds);
    }

    private void HandleError(Exception ex)
    {
        DispatchToUi(() => ErrorMessage = ex.Message);
    }

    private static string BuildTrackKey(MediaPlaybackSnapshot snap) =>
        $"{snap.Title}|{snap.Artist}|{snap.Album}|{(int)snap.Duration.TotalSeconds}";

    private static string FormatDuration(TimeSpan ts)
    {
        if (ts < TimeSpan.Zero)
        {
            ts = TimeSpan.Zero;
        }

        return ts.TotalHours >= 1.0
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}";
    }

    private static string FormatAppName(string? sourceAppId)
    {
        if (string.IsNullOrWhiteSpace(sourceAppId))
        {
            return "Reproductor";
        }

        string trimmed = sourceAppId.Trim();
        int bang = trimmed.IndexOf('!');
        if (bang > 0)
        {
            trimmed = trimmed[..bang];
        }

        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^4];
        }

        int dot = trimmed.LastIndexOf('.');
        if (dot >= 0 && dot < trimmed.Length - 1)
        {
            trimmed = trimmed[(dot + 1)..];
        }

        return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(trimmed.ToLowerInvariant());
    }

    protected override void DisposeManagedResources()
    {
        _lyricsFetchCts?.Cancel();
        _lyricsFetchCts?.Dispose();
        if (_mediaProvider is not null)
        {
            _mediaProvider.CurrentChanged -= OnMediaCurrentChanged;
        }

        if (_settingsStore is not null)
        {
            _settingsStore.Changed -= OnSettingsChanged;
        }

        _volumeSub?.Dispose();
        _lyricsEventSub?.Dispose();
    }
}
