// SPDX-License-Identifier: MPL-2.0
using OpenNotch.PluginSdk;

namespace OpenNotch.Core;

public interface IWidgetViewRegistry
{
    void RegisterTemplate<TViewModel>(WidgetRegion region, Func<TViewModel, object> viewFactory)
        where TViewModel : IWidgetViewModel;

    object? ResolveView(IWidgetViewModel viewModel, WidgetRegion region);
    object ResolveDeclarativeView(WidgetPresentationModel model, WidgetRegion region);
}

public interface INotchSurface : IAsyncDisposable
{
    string MonitorId { get; }
    nint WindowHandle { get; }
    void ApplyGeometry(NotchGeometrySnapshot geometry);
    void SetInteractionMode(NotchInteractionMode mode);
    void SetCaptureExclusion(bool excludeFromCapture);
    void ReassertZOrder();
    void ShowSurface();
    void HideSurface();
}

public interface INotchHost : IAsyncDisposable
{
    Task StartAsync(CancellationToken cancellationToken = default);
    Task RebuildSurfacesForTopologyAsync(IReadOnlyList<MonitorDescriptor> monitors, CancellationToken cancellationToken = default);
    INotchStateMachine? GetStateMachine(string monitorId);
    IReadOnlyList<INotchStateMachine> GetAllStateMachines();
}

public enum GentleChimeKind
{
    PomodoroComplete,
    TimerComplete,
    GentleAlert
}

public interface IWindowInteropService
{
    void ConfigureOverlayWindow(nint hwnd, OverlayWindowFlags flags);
    void SetCaptureExclusion(nint hwnd, bool excludeFromCapture);
    void ApplySystemBackdrop(nint hwnd, SystemBackdropKind backdrop, bool darkMode);
    void ReassertTopMostNoActivate(nint hwnd);
    nint GetForegroundWindowHandle();
    void RestoreForegroundWindow(nint hwnd);
    IReadOnlyList<MonitorDescriptor> EnumerateMonitors();
    bool IsMonitorFullscreen(nint hMonitor, nint ignoreOwnHwnd);
    bool IsForegroundWindowMaximizedBrowser(nint hMonitor);
    void TrimProcessWorkingSet();
    void PlayGentleChime(GentleChimeKind kind) { }
}

public interface ITrayIconService : IDisposable
{
    void Initialize(
        string tooltip,
        Action onToggleNotch,
        Action onOpenSettings,
        Action onToggleCaptureExclusion,
        Action onExit);
}

public interface IPackageIdentityService
{
    bool HasPackageIdentity { get; }
    string? PackageFullName { get; }
}

public interface IMediaSessionProvider : IAsyncDisposable
{
    MediaPlaybackSnapshot? Current { get; }
    IReadOnlyList<MediaSessionSummary> ActiveSessions { get; }
    event EventHandler<MediaPlaybackSnapshot?>? CurrentChanged;

    Task StartAsync(CancellationToken cancellationToken = default);
    TimeSpan GetInterpolatedPosition();
    Task TogglePlayPauseAsync(CancellationToken cancellationToken = default);
    Task SkipNextAsync(CancellationToken cancellationToken = default);
    Task SkipPreviousAsync(CancellationToken cancellationToken = default);
    Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default);
    Task SelectSessionAsync(string sessionId, CancellationToken cancellationToken = default);
}

public interface ILyricsProvider
{
    Task<SyncedLyrics?> GetLyricsAsync(string title, string artist, string? album, TimeSpan duration, CancellationToken cancellationToken = default);
}

public interface ISystemIntegrationProvider : IAsyncDisposable
{
    Task StartAsync(CancellationToken cancellationToken = default);

    // Audio & Mixer
    Task<float> GetMasterVolumeAsync(CancellationToken cancellationToken = default);
    Task<bool> GetMasterMuteAsync(CancellationToken cancellationToken = default);
    Task SetMasterVolumeAsync(float scalarVolume, CancellationToken cancellationToken = default);
    Task ToggleMasterMuteAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AudioDeviceInfo>> GetAudioOutputDevicesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AudioSessionInfo>> GetAudioSessionsAsync(CancellationToken cancellationToken = default);
    Task SetAppSessionVolumeAsync(string sessionId, float scalarVolume, CancellationToken cancellationToken = default);
    Task ToggleAppSessionMuteAsync(string sessionId, CancellationToken cancellationToken = default);
    Task<bool> ToggleMicrophoneMuteAsync(CancellationToken cancellationToken = default);

    // Brightness (WMI eDP + DDC/CI external)
    Task<int?> GetBrightnessAsync(nint hMonitor, CancellationToken cancellationToken = default);
    Task<bool> SetBrightnessAsync(nint hMonitor, int percentage, CancellationToken cancellationToken = default);

    // Power, Network, Bluetooth, Shell Thumbnails, Quick Actions
    PowerStatusSnapshot GetPowerStatus();
    NetworkStatusSnapshot GetNetworkStatus();
    Task<IReadOnlyList<BluetoothDeviceBatteryInfo>> GetBluetoothDevicesAsync(CancellationToken cancellationToken = default);
    Task<RawImageBuffer?> ExtractShellThumbnailAsync(string filePath, int targetPx, CancellationToken cancellationToken = default);
    void SetAwakeMode(bool keepScreenAwake);
    bool IsAwakeModeActive { get; }
}

public interface IClipboardService : IAsyncDisposable
{
    IReadOnlyList<ClipboardEntry> Entries { get; }
    bool IsIncognitoPaused { get; set; }
    event EventHandler? EntriesChanged;

    Task StartAsync(CancellationToken cancellationToken = default);
    void CopyEntryToClipboard(Guid entryId);
    void TogglePin(Guid entryId);
    void RemoveEntry(Guid entryId);
    void ClearHistory();
    IReadOnlyList<ClipboardEntry> Search(string query, ClipboardCategory? categoryFilter = null);
}

public interface INotificationProvider : IAsyncDisposable
{
    bool IsSupportedInCurrentPackaging { get; }
    string StatusMessage { get; }
    IReadOnlyList<SystemNotificationItem> RecentNotifications { get; }
    event EventHandler<SystemNotificationItem>? NotificationReceived;

    Task<bool> TryStartAsync(CancellationToken cancellationToken = default);
    void ClearHistory();
}

public interface IHotKeyService : IAsyncDisposable
{
    bool RegisterHotKey(string actionId, string gesture, Action callback);
    void UnregisterAll();
    bool IsCapsLockOn();
    bool IsNumLockOn();
    string GetActiveKeyboardLayoutTag();
    Task StartPassiveMonitoringAsync(CancellationToken cancellationToken = default);
}

public interface IOcrService
{
    bool IsAvailable { get; }
    Task<string?> RecognizeScreenRegionAsync(int physicalX, int physicalY, int physicalWidth, int physicalHeight, CancellationToken cancellationToken = default);
}

public interface ISystemMetricsProvider : IAsyncDisposable
{
    Task<SystemMetricsSnapshot> SampleAsync(CancellationToken cancellationToken = default);
}

public interface IFileShelfService : IAsyncDisposable
{
    IReadOnlyList<ShelfItem> Items { get; }
    event EventHandler? ItemsChanged;

    Task LoadAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ShelfItem>> AddPathsAsync(IEnumerable<string> paths, ShelfStorageMode? overrideMode = null, CancellationToken cancellationToken = default);
    Task RemoveAsync(Guid itemId, CancellationToken cancellationToken = default);
    Task ClearAllAsync(CancellationToken cancellationToken = default);
    Task CleanupExpiredAsync(CancellationToken cancellationToken = default);
    bool ValidateSafePath(string path, out string? rejectionReason);
}

public interface IAutoStartService
{
    bool IsEnabled { get; }
    Task<bool> SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default);
}

public interface IPomodoroService
{
    PomodoroSnapshot Current { get; }
    event EventHandler<PomodoroSnapshot>? Changed;
    void StartOrResume();
    void Pause();
    void Reset();
    void SkipPhase();
}

public interface IHydrationService
{
    HydrationSnapshot Current { get; }
    event EventHandler<HydrationSnapshot>? Changed;
    Task AddCupAsync(int delta = 1, CancellationToken cancellationToken = default);
    void Snooze(TimeSpan duration);
}

public interface ITaskCalendarService
{
    Task<IReadOnlyList<TodoTaskItem>> GetTasksAsync(DateOnly? filterDate = null, CancellationToken cancellationToken = default);
    Task<TodoTaskItem> AddTaskAsync(string title, int priority = 1, DateOnly? dueDate = null, CancellationToken cancellationToken = default);
    Task ToggleCompletedAsync(Guid id, CancellationToken cancellationToken = default);
    Task DeleteTaskAsync(Guid id, CancellationToken cancellationToken = default);
    Task<string> ExportIcsAsync(CancellationToken cancellationToken = default);
    Task<int> ImportIcsAsync(string icsContent, CancellationToken cancellationToken = default);
}

public interface IQuickNotesService
{
    Task<IReadOnlyList<QuickNoteItem>> GetNotesAsync(string? search = null, CancellationToken cancellationToken = default);
    Task<QuickNoteItem> SaveNoteAsync(QuickNoteItem note, CancellationToken cancellationToken = default);
    Task DeleteNoteAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface ITimerAlarmService
{
    IReadOnlyList<ActiveTimerItem> Items { get; }
    event EventHandler? Changed;
    ActiveTimerItem AddCountdown(string label, TimeSpan duration);
    ActiveTimerItem AddStopwatch(string label);
    ActiveTimerItem AddAlarm(string label, TimeOnly time);
    void ToggleRunning(Guid id);
    void Remove(Guid id);
}

public interface IQuickMathService
{
    bool TryEvaluate(string expression, out string formattedResult, out string? explanation);
    Task<(decimal? Result, DateTimeOffset? RatesUpdatedUtc, string? Error)> ConvertCurrencyAsync(decimal amount, string fromCurrency, string toCurrency, CancellationToken cancellationToken = default);
}

public interface IWeatherService
{
    WeatherSnapshot? LastSnapshot { get; }
    Task<WeatherSnapshot?> RefreshAsync(CancellationToken cancellationToken = default);
}

public interface IPrayerTimesService
{
    PrayerTimesSnapshot CalculateForDate(DateOnly date, double latitude, double longitude, TimeSpan utcOffset);
}

public interface IAiAssistantService
{
    Task<(string? Response, string? Error)> AskAsync(string prompt, bool useRemoteByok = false, CancellationToken cancellationToken = default);
    Task<(string? TranslatedText, string? Error)> TranslateAsync(string text, string targetLanguage, bool useRemoteByok = false, CancellationToken cancellationToken = default);
}

public interface ILocalIpcServer : IAsyncDisposable
{
    bool IsRunning { get; }
    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
}

public sealed record LoadedPluginInfo(
    PluginManifest Manifest,
    bool IsEnabled,
    bool IsFaulted,
    string? FaultMessage,
    string ExecutionMode,
    IReadOnlyList<string> StaticScanWarnings);

public interface IPluginManager : IAsyncDisposable
{
    string PluginsDirectory { get; }
    IReadOnlyList<LoadedPluginInfo> DiscoveredPlugins { get; }
    IReadOnlyList<IDeclarativePluginWidget> ActivePluginWidgets { get; }
    event EventHandler? PluginsChanged;

    Task DiscoverAndLoadApprovedAsync(CancellationToken cancellationToken = default);
    Task<bool> EnablePluginAsync(string pluginId, CancellationToken cancellationToken = default);
    Task DisablePluginAsync(string pluginId, CancellationToken cancellationToken = default);
    Task<bool> VerifyPackageChecksumAsync(string filePath, string expectedSha256Hex, CancellationToken cancellationToken = default);
}
