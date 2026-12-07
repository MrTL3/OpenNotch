// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace OpenNotch.Media;

/// <summary>
/// Windows Global System Media Transport Controls (SMTC) provider with multi-session switching,
/// Chromium/YouTube Music artwork 150ms retry backoff, defensive local Stopwatch timeline interpolation,
/// and 300ms debounced seeking.
/// </summary>
public sealed class SmtcMediaSessionProvider : IMediaSessionProvider
{
    private const int ThumbnailRetryBackoffMs = 150;
    private const int SeekDebounceMs = 300;
    private const int MaxThumbnailBytes = 8 * 1024 * 1024;

    private readonly IEventBus _eventBus;
    private readonly ILogger<SmtcMediaSessionProvider> _logger;
    private readonly Lock _stateGate = new();
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _activeSession;
    private string? _activeSessionId;
    private string? _pinnedSessionId;
    private readonly Dictionary<string, GlobalSystemMediaTransportControlsSession> _sessionMap = new(StringComparer.OrdinalIgnoreCase);

    private MediaPlaybackSnapshot? _current;
    private IReadOnlyList<MediaSessionSummary> _activeSessions = [];

    // Local defensive interpolation anchor (ignores corrupt WinRT LastUpdatedTime)
    private TimeSpan _anchorPosition = TimeSpan.Zero;
    private TimeSpan _anchorDuration = TimeSpan.Zero;
    private long _anchorStopwatchTicks;
    private MediaPlaybackStatus _anchorStatus = MediaPlaybackStatus.Stopped;
    private TimeSpan _timelineStartOffset = TimeSpan.Zero;

    // Seek debounce state
    private readonly Lock _seekGate = new();
    private CancellationTokenSource? _seekDebounceCts;
    private CancellationTokenSource? _lifecycleCts;

    private bool _started;
    private bool _disposed;

    public SmtcMediaSessionProvider(
        IEventBus eventBus,
        ILogger<SmtcMediaSessionProvider> logger)
    {
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public MediaPlaybackSnapshot? Current
    {
        get { lock (_stateGate) { return _current; } }
    }

    public IReadOnlyList<MediaSessionSummary> ActiveSessions
    {
        get { lock (_stateGate) { return _activeSessions; } }
    }

    public event EventHandler<MediaPlaybackSnapshot?>? CurrentChanged;

    public IReadOnlyList<MediaSessionSummary> GetSessions() => ActiveSessions;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_started)
        {
            return;
        }

        _lifecycleCts = new CancellationTokenSource();

        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(cancellationToken);
            _manager.CurrentSessionChanged += OnCurrentSessionChanged;
            _manager.SessionsChanged += OnSessionsChanged;
            _started = true;

            await RefreshSessionsAndSnapshotAsync(retryMissingThumbnail: true, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to initialize Windows SMTC session manager.");
        }
    }

    public TimeSpan GetInterpolatedPosition()
    {
        lock (_stateGate)
        {
            if (_current is null)
            {
                return TimeSpan.Zero;
            }

            var position = _anchorPosition;
            if (_anchorStatus == MediaPlaybackStatus.Playing && _anchorStopwatchTicks > 0)
            {
                position += Stopwatch.GetElapsedTime(_anchorStopwatchTicks);
            }

            if (position < TimeSpan.Zero)
            {
                position = TimeSpan.Zero;
            }

            if (_anchorDuration > TimeSpan.Zero && position > _anchorDuration)
            {
                position = _anchorDuration;
            }

            return position;
        }
    }

    public async Task TogglePlayPauseAsync(CancellationToken cancellationToken = default)
    {
        var session = GetActiveWinRtSession();
        if (session is null)
        {
            return;
        }

        try
        {
            await session.TryTogglePlayPauseAsync().AsTask(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "SMTC TryTogglePlayPauseAsync failed.");
        }
    }

    public async Task SkipNextAsync(CancellationToken cancellationToken = default)
    {
        var session = GetActiveWinRtSession();
        if (session is null)
        {
            return;
        }

        try
        {
            await session.TrySkipNextAsync().AsTask(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "SMTC TrySkipNextAsync failed.");
        }
    }

    public async Task SkipPreviousAsync(CancellationToken cancellationToken = default)
    {
        var session = GetActiveWinRtSession();
        if (session is null)
        {
            return;
        }

        try
        {
            await session.TrySkipPreviousAsync().AsTask(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "SMTC TrySkipPreviousAsync failed.");
        }
    }

    public async Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default)
    {
        if (position < TimeSpan.Zero)
        {
            position = TimeSpan.Zero;
        }

        CancellationTokenSource debounceCts;
        TimeSpan startOffset;

        lock (_stateGate)
        {
            if (_anchorDuration > TimeSpan.Zero && position > _anchorDuration)
            {
                position = _anchorDuration;
            }

            // Optimistically update local anchor for responsive scrubbing
            _anchorPosition = position;
            _anchorStopwatchTicks = Stopwatch.GetTimestamp();
            startOffset = _timelineStartOffset;
        }

        lock (_seekGate)
        {
            _seekDebounceCts?.Cancel();
            _seekDebounceCts?.Dispose();
            debounceCts = new CancellationTokenSource();
            _seekDebounceCts = debounceCts;
        }

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(debounceCts.Token, cancellationToken);

        try
        {
            await Task.Delay(SeekDebounceMs, linkedCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Superseded by a newer seek request within the 300ms debounce window
            return;
        }

        var session = GetActiveWinRtSession();
        if (session is null)
        {
            return;
        }

        try
        {
            var rawPositionTicks = (position + startOffset).Ticks;
            await session.TryChangePlaybackPositionAsync(rawPositionTicks).AsTask(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "SMTC TryChangePlaybackPositionAsync failed.");
        }
    }

    public async Task SelectSessionAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);

        lock (_stateGate)
        {
            _pinnedSessionId = sessionId;
        }

        await RefreshSessionsAndSnapshotAsync(retryMissingThumbnail: true, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        lock (_seekGate)
        {
            _seekDebounceCts?.Cancel();
            _seekDebounceCts?.Dispose();
            _seekDebounceCts = null;
        }

        if (_lifecycleCts is not null)
        {
            await _lifecycleCts.CancelAsync();
            _lifecycleCts.Dispose();
            _lifecycleCts = null;
        }

        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            _manager.SessionsChanged -= OnSessionsChanged;
            _manager = null;
        }

        DetachActiveSession();
        _refreshLock.Dispose();
    }

    private GlobalSystemMediaTransportControlsSession? GetActiveWinRtSession()
    {
        lock (_stateGate)
        {
            return _activeSession;
        }
    }

    private void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        TriggerBackgroundRefresh(retryMissingThumbnail: true);
    }

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
    {
        TriggerBackgroundRefresh(retryMissingThumbnail: false);
    }

    private void OnMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args)
    {
        TriggerBackgroundRefresh(retryMissingThumbnail: true);
    }

    private void OnPlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
    {
        TriggerBackgroundRefresh(retryMissingThumbnail: false);
    }

    private void OnTimelinePropertiesChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args)
    {
        TriggerBackgroundRefresh(retryMissingThumbnail: false);
    }

    private void TriggerBackgroundRefresh(bool retryMissingThumbnail)
    {
        if (_disposed)
        {
            return;
        }

        var token = _lifecycleCts?.Token ?? CancellationToken.None;
        _ = Task.Run(async () =>
        {
            try
            {
                await RefreshSessionsAndSnapshotAsync(retryMissingThumbnail, token);
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Background SMTC refresh failed.");
            }
        }, token);
    }

    private async Task RefreshSessionsAndSnapshotAsync(bool retryMissingThumbnail, CancellationToken cancellationToken)
    {
        if (_disposed || _manager is null)
        {
            return;
        }

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (_disposed || _manager is null)
            {
                return;
            }

            var winRtSessions = _manager.GetSessions();
            var systemCurrent = _manager.GetCurrentSession();

            var mappedSessions = new List<(string Id, GlobalSystemMediaTransportControlsSession Session)>(winRtSessions.Count);
            var aumidCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var session in winRtSessions)
            {
                var aumid = string.IsNullOrWhiteSpace(session.SourceAppUserModelId)
                    ? "unknown"
                    : session.SourceAppUserModelId;

                aumidCounts.TryGetValue(aumid, out var count);
                count++;
                aumidCounts[aumid] = count;

                var sessionId = count == 1 ? aumid : $"{aumid}#{count}";
                mappedSessions.Add((sessionId, session));
            }

            string? targetSessionId = null;
            GlobalSystemMediaTransportControlsSession? targetSession = null;

            string? pinnedId;
            lock (_stateGate)
            {
                pinnedId = _pinnedSessionId;
            }

            // 1. Respect pinned session if still alive
            if (!string.IsNullOrWhiteSpace(pinnedId))
            {
                var pinnedMatch = mappedSessions.FirstOrDefault(x => string.Equals(x.Id, pinnedId, StringComparison.OrdinalIgnoreCase));
                if (pinnedMatch.Session is not null)
                {
                    targetSessionId = pinnedMatch.Id;
                    targetSession = pinnedMatch.Session;
                }
                else
                {
                    lock (_stateGate)
                    {
                        _pinnedSessionId = null;
                    }
                }
            }

            // 2. Fall back to Windows current session
            if (targetSession is null && systemCurrent is not null)
            {
                var currentMatch = mappedSessions.FirstOrDefault(x => ReferenceEquals(x.Session, systemCurrent))
                    is { Session: not null } refMatch
                    ? refMatch
                    : mappedSessions.FirstOrDefault(x => string.Equals(x.Session.SourceAppUserModelId, systemCurrent.SourceAppUserModelId, StringComparison.OrdinalIgnoreCase));

                if (currentMatch.Session is not null)
                {
                    targetSessionId = currentMatch.Id;
                    targetSession = currentMatch.Session;
                }
                else
                {
                    targetSessionId = string.IsNullOrWhiteSpace(systemCurrent.SourceAppUserModelId) ? "current" : systemCurrent.SourceAppUserModelId;
                    targetSession = systemCurrent;
                }
            }

            // 3. Fall back to first available session
            if (targetSession is null && mappedSessions.Count > 0)
            {
                targetSessionId = mappedSessions[0].Id;
                targetSession = mappedSessions[0].Session;
            }

            // Build summaries for all sessions
            var summaries = new List<MediaSessionSummary>(mappedSessions.Count);
            foreach (var (id, session) in mappedSessions)
            {
                var summary = await BuildSessionSummaryAsync(id, session, string.Equals(id, targetSessionId, StringComparison.OrdinalIgnoreCase), cancellationToken);
                summaries.Add(summary);
            }

            AttachActiveSession(targetSessionId, targetSession, mappedSessions);

            MediaPlaybackSnapshot? snapshot = null;
            if (targetSession is not null && targetSessionId is not null)
            {
                snapshot = await ReadSnapshotAsync(targetSessionId, targetSession, retryMissingThumbnail, cancellationToken);
            }

            lock (_stateGate)
            {
                _activeSessions = summaries;
                _current = snapshot;

                if (snapshot is not null)
                {
                    _anchorPosition = snapshot.Position;
                    _anchorDuration = snapshot.Duration;
                    _anchorStatus = snapshot.Status;
                    _anchorStopwatchTicks = Stopwatch.GetTimestamp();
                }
                else
                {
                    _anchorPosition = TimeSpan.Zero;
                    _anchorDuration = TimeSpan.Zero;
                    _anchorStatus = MediaPlaybackStatus.Stopped;
                    _anchorStopwatchTicks = 0;
                    _timelineStartOffset = TimeSpan.Zero;
                }
            }

            CurrentChanged?.Invoke(this, snapshot);
            await _eventBus.PublishAsync(new MediaTrackChangedEvent(snapshot), cancellationToken);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private void AttachActiveSession(
        string? newSessionId,
        GlobalSystemMediaTransportControlsSession? newSession,
        List<(string Id, GlobalSystemMediaTransportControlsSession Session)> mappedSessions)
    {
        lock (_stateGate)
        {
            _sessionMap.Clear();
            foreach (var (id, session) in mappedSessions)
            {
                _sessionMap[id] = session;
            }

            if (ReferenceEquals(_activeSession, newSession) &&
                string.Equals(_activeSessionId, newSessionId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (_activeSession is not null)
            {
                _activeSession.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                _activeSession.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                _activeSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
            }

            _activeSession = newSession;
            _activeSessionId = newSessionId;

            if (_activeSession is not null)
            {
                _activeSession.MediaPropertiesChanged += OnMediaPropertiesChanged;
                _activeSession.PlaybackInfoChanged += OnPlaybackInfoChanged;
                _activeSession.TimelinePropertiesChanged += OnTimelinePropertiesChanged;
            }
        }
    }

    private void DetachActiveSession()
    {
        lock (_stateGate)
        {
            if (_activeSession is not null)
            {
                _activeSession.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                _activeSession.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                _activeSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
                _activeSession = null;
            }

            _activeSessionId = null;
            _sessionMap.Clear();
        }
    }

    private async Task<MediaSessionSummary> BuildSessionSummaryAsync(
        string sessionId,
        GlobalSystemMediaTransportControlsSession session,
        bool isCurrent,
        CancellationToken cancellationToken)
    {
        var title = string.Empty;
        var artist = string.Empty;
        var status = MediaPlaybackStatus.Stopped;

        try
        {
            var playback = session.GetPlaybackInfo();
            if (playback is not null)
            {
                status = MapStatus(playback.PlaybackStatus);
            }
        }
        catch (Exception ex)
        {
            _logger.LogTrace(ex, "Failed reading playback info for session {SessionId}.", sessionId);
        }

        try
        {
            var props = await session.TryGetMediaPropertiesAsync().AsTask(cancellationToken);
            if (props is not null)
            {
                title = props.Title ?? string.Empty;
                artist = props.Artist ?? string.Empty;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogTrace(ex, "Failed reading media properties for session {SessionId}.", sessionId);
        }

        return new MediaSessionSummary(
            SessionId: sessionId,
            SourceAppId: session.SourceAppUserModelId ?? string.Empty,
            Title: title,
            Artist: artist,
            Status: status,
            IsCurrent: isCurrent);
    }

    private async Task<MediaPlaybackSnapshot?> ReadSnapshotAsync(
        string sessionId,
        GlobalSystemMediaTransportControlsSession session,
        bool retryMissingThumbnail,
        CancellationToken cancellationToken)
    {
        GlobalSystemMediaTransportControlsSessionMediaProperties? mediaProps = null;
        try
        {
            mediaProps = await session.TryGetMediaPropertiesAsync().AsTask(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "TryGetMediaPropertiesAsync failed for session {SessionId}.", sessionId);
        }

        // Chromium / YouTube Music fix: thumbnail often arrives null on the initial MediaPropertiesChanged event
        if (retryMissingThumbnail && mediaProps is not null && mediaProps.Thumbnail is null)
        {
            await Task.Delay(ThumbnailRetryBackoffMs, cancellationToken);
            try
            {
                var retriedProps = await session.TryGetMediaPropertiesAsync().AsTask(cancellationToken);
                if (retriedProps is not null)
                {
                    mediaProps = retriedProps;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogTrace(ex, "Thumbnail retry TryGetMediaPropertiesAsync failed for session {SessionId}.", sessionId);
            }
        }

        var playbackInfo = session.GetPlaybackInfo();
        var timeline = session.GetTimelineProperties();

        var status = playbackInfo is not null
            ? MapStatus(playbackInfo.PlaybackStatus)
            : MediaPlaybackStatus.Stopped;

        var canSeek = playbackInfo?.Controls?.IsPlaybackPositionEnabled ?? false;

        var startTime = timeline?.StartTime ?? TimeSpan.Zero;
        var endTime = timeline?.EndTime ?? TimeSpan.Zero;
        var rawPosition = timeline?.Position ?? TimeSpan.Zero;

        var duration = endTime > startTime ? endTime - startTime : (endTime > TimeSpan.Zero ? endTime : TimeSpan.Zero);
        var position = rawPosition >= startTime ? rawPosition - startTime : rawPosition;
        if (position < TimeSpan.Zero)
        {
            position = TimeSpan.Zero;
        }

        if (duration > TimeSpan.Zero && position > duration)
        {
            position = duration;
        }

        lock (_stateGate)
        {
            _timelineStartOffset = startTime > TimeSpan.Zero ? startTime : TimeSpan.Zero;
        }

        RawImageBuffer? thumbnail = null;
        if (mediaProps?.Thumbnail is not null)
        {
            thumbnail = await ExtractThumbnailAsync(mediaProps.Thumbnail, cancellationToken);
        }

        return new MediaPlaybackSnapshot(
            SessionId: sessionId,
            SourceAppId: session.SourceAppUserModelId ?? string.Empty,
            Title: mediaProps?.Title ?? string.Empty,
            Artist: mediaProps?.Artist ?? string.Empty,
            Album: mediaProps?.AlbumTitle ?? string.Empty,
            Status: status,
            Position: position,
            Duration: duration,
            TimelineAnchorUtc: DateTimeOffset.UtcNow,
            CanSeek: canSeek,
            Thumbnail: thumbnail);
    }

    private async Task<RawImageBuffer?> ExtractThumbnailAsync(
        IRandomAccessStreamReference thumbnailRef,
        CancellationToken cancellationToken)
    {
        try
        {
            using var randomAccessStream = await thumbnailRef.OpenReadAsync().AsTask(cancellationToken);
            if (randomAccessStream is null || randomAccessStream.Size == 0 || randomAccessStream.Size > MaxThumbnailBytes)
            {
                return null;
            }

            await using var netStream = randomAccessStream.AsStreamForRead();
            using var ms = new MemoryStream((int)randomAccessStream.Size);
            await netStream.CopyToAsync(ms, cancellationToken);

            var bytes = ms.ToArray();
            if (bytes.Length == 0)
            {
                return null;
            }

            var contentType = string.IsNullOrWhiteSpace(randomAccessStream.ContentType)
                ? "image/png"
                : randomAccessStream.ContentType;

            return new RawImageBuffer(
                Data: bytes,
                Width: 0,
                Height: 0,
                Stride: 0,
                Format: RawImagePixelFormat.EncodedBytes,
                ContentType: contentType);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Failed to extract SMTC thumbnail stream.");
            return null;
        }
    }

    private static MediaPlaybackStatus MapStatus(GlobalSystemMediaTransportControlsSessionPlaybackStatus status) =>
        status switch
        {
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => MediaPlaybackStatus.Playing,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => MediaPlaybackStatus.Paused,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing => MediaPlaybackStatus.Changing,
            _ => MediaPlaybackStatus.Stopped
        };
}
