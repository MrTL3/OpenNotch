// SPDX-License-Identifier: MPL-2.0
using OpenNotch.PluginSdk;

namespace OpenNotch.Core;

public sealed record ScreenRectDip(double Left, double Top, double Width, double Height);

public sealed record MonitorDescriptor(
    string DeviceId,
    string FriendlyName,
    nint HMonitor,
    bool IsPrimary,
    int PhysicalLeft,
    int PhysicalTop,
    int PhysicalWidth,
    int PhysicalHeight,
    int WorkLeft,
    int WorkTop,
    int WorkWidth,
    int WorkHeight,
    double ScaleFactor)
{
    public double LogicalWidthDip => PhysicalWidth / Math.Max(0.5, ScaleFactor);
    public double LogicalHeightDip => PhysicalHeight / Math.Max(0.5, ScaleFactor);
}

public enum MediaPlaybackStatus
{
    Stopped,
    Playing,
    Paused,
    Changing
}

public sealed record MediaSessionSummary(
    string SessionId,
    string SourceAppId,
    string Title,
    string Artist,
    MediaPlaybackStatus Status,
    bool IsCurrent);

public sealed record MediaPlaybackSnapshot(
    string SessionId,
    string SourceAppId,
    string Title,
    string Artist,
    string Album,
    MediaPlaybackStatus Status,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset TimelineAnchorUtc,
    bool CanSeek,
    RawImageBuffer? Thumbnail);

public sealed record LyricLine(TimeSpan Timestamp, string Text);

public sealed record SyncedLyrics(
    string TrackKey,
    string Source,
    IReadOnlyList<LyricLine> Lines,
    string? PlainTextFallback = null);

public enum ShelfStorageMode
{
    ReferenceOnly,
    TempCopy
}

public sealed record ShelfItem(
    Guid Id,
    string DisplayName,
    string FilePath,
    string Extension,
    long SizeBytes,
    ShelfStorageMode StorageMode,
    DateTimeOffset AddedUtc,
    DateTimeOffset? ExpiresUtc,
    bool ExistsOnDisk,
    RawImageBuffer? Thumbnail = null);

public enum ClipboardCategory
{
    Text,
    Code,
    Url,
    ColorHex,
    Image,
    FileList
}

public sealed record ClipboardEntry(
    Guid Id,
    ClipboardCategory Category,
    string PreviewText,
    string? FullText,
    RawImageBuffer? ImageData,
    IReadOnlyList<string>? FilePaths,
    string? SourceProcessName,
    DateTimeOffset CapturedUtc,
    bool IsPinned);

public sealed record SystemNotificationItem(
    uint NotificationId,
    string AppDisplayName,
    string Title,
    string Body,
    DateTimeOffset TimestampUtc,
    bool IsMasked);

public sealed record AudioDeviceInfo(string Id, string Name, bool IsDefault, bool IsMuted, float VolumeScalar);

public sealed record AudioSessionInfo(
    string SessionId,
    int ProcessId,
    string DisplayName,
    float VolumeScalar,
    bool IsMuted,
    float PeakLevel);

public sealed record BluetoothDeviceBatteryInfo(
    string DeviceId,
    string Name,
    byte? BatteryPercent,
    bool IsConnected,
    string Source);

public sealed record NetworkStatusSnapshot(
    bool IsConnected,
    bool HasInternet,
    string ConnectionType,
    byte? SignalBars,
    string? SsidOrNull,
    bool LocationPermissionRequiredForSsid);

public sealed record PowerStatusSnapshot(
    bool HasBattery,
    bool IsOnAcPower,
    bool IsCharging,
    int BatteryPercent,
    TimeSpan? EstimatedRemaining,
    bool IsEnergySaverActive);

public sealed record SystemMetricsSnapshot(
    double CpuUsagePercent,
    double RamUsedGb,
    double RamTotalGb,
    double? GpuUsagePercent,
    double? GpuVramUsedGb,
    double? GpuVramTotalGb,
    double NetworkRxBytesPerSec,
    double NetworkTxBytesPerSec,
    int ProcessCount,
    DateTimeOffset SampledUtc);

public enum PomodoroPhase
{
    Idle,
    Focus,
    ShortBreak,
    LongBreak
}

public sealed record PomodoroSnapshot(
    PomodoroPhase Phase,
    bool IsRunning,
    TimeSpan Remaining,
    TimeSpan TotalDuration,
    int CompletedFocusSessionsToday);

public sealed record HydrationSnapshot(
    int CupsToday,
    int DailyGoalCups,
    DateTimeOffset? NextReminderUtc,
    DateTimeOffset? SnoozedUntilUtc);

public sealed record TodoTaskItem(
    Guid Id,
    string Title,
    bool IsCompleted,
    int Priority,
    DateOnly? DueDate,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? CompletedUtc = null);

public sealed record QuickNoteItem(
    Guid Id,
    string Title,
    string MarkdownContent,
    bool IsPinned,
    DateTimeOffset UpdatedUtc);

public enum TimerKind
{
    Countdown,
    Stopwatch,
    Alarm
}

public sealed record ActiveTimerItem(
    Guid Id,
    string Label,
    TimerKind Kind,
    TimeSpan Duration,
    TimeSpan ElapsedOrRemaining,
    bool IsRunning,
    TimeOnly? AlarmTime = null);

public sealed record WeatherSnapshot(
    string LocationLabel,
    double TemperatureCelsius,
    double FeelsLikeCelsius,
    int WeatherCode,
    string ConditionSummary,
    double WindSpeedKmh,
    DateTimeOffset FetchedUtc,
    string Attribution);

public sealed record PrayerTimesSnapshot(
    DateOnly Date,
    TimeOnly Fajr,
    TimeOnly Sunrise,
    TimeOnly Dhuhr,
    TimeOnly Asr,
    TimeOnly Maghrib,
    TimeOnly Isha,
    string NextPrayerName,
    TimeSpan TimeUntilNext);
