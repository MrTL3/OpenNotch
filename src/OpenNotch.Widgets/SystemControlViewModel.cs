// SPDX-License-Identifier: MPL-2.0
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Widgets;

/// <summary>
/// Clean 2-page sub-navigation inside the System Control Center so telemetry and controls never crowd each other.
/// </summary>
public enum SystemControlSubSection
{
    Monitor,
    Controls
}

/// <summary>
/// Observable wrapper for an active per-application audio mixer session.
/// </summary>
public sealed class AppAudioSessionRowViewModel : ViewModelBase
{
    private readonly Func<string, float, Task> _setVolumeAsync;
    private readonly Func<string, Task> _toggleMuteAsync;
    private bool _suppressWrite;
    private double _volumePercent;
    private bool _isMuted;

    public AppAudioSessionRowViewModel(
        AudioSessionInfo info,
        Func<string, float, Task> setVolumeAsync,
        Func<string, Task> toggleMuteAsync)
    {
        SessionId = info.SessionId;
        ProcessId = info.ProcessId;
        DisplayName = string.IsNullOrWhiteSpace(info.DisplayName) ? $"Proceso {info.ProcessId}" : info.DisplayName;
        _setVolumeAsync = setVolumeAsync;
        _toggleMuteAsync = toggleMuteAsync;
        _volumePercent = Math.Clamp(info.VolumeScalar * 100.0, 0.0, 100.0);
        _isMuted = info.IsMuted;

        ToggleMuteCommand = new AsyncRelayCommand(ToggleMuteInternalAsync);
    }

    public string SessionId { get; }
    public int ProcessId { get; }
    public string DisplayName { get; }
    public AsyncRelayCommand ToggleMuteCommand { get; }

    public double VolumePercent
    {
        get => _volumePercent;
        set
        {
            double clamped = Math.Clamp(value, 0.0, 100.0);
            if (SetProperty(ref _volumePercent, clamped))
            {
                OnPropertyChanged(nameof(VolumeLabel));
                if (!_suppressWrite)
                {
                    _ = _setVolumeAsync(SessionId, (float)(clamped / 100.0));
                }
            }
        }
    }

    public string VolumeLabel => $"{Math.Round(VolumePercent):0}%";

    public bool IsMuted
    {
        get => _isMuted;
        private set
        {
            if (SetProperty(ref _isMuted, value))
            {
                OnPropertyChanged(nameof(MuteGlyph));
            }
        }
    }

    public string MuteGlyph => IsMuted ? "\uE74F" : "\uE994";

    public void UpdateFromProvider(AudioSessionInfo info)
    {
        _suppressWrite = true;
        try
        {
            VolumePercent = Math.Clamp(info.VolumeScalar * 100.0, 0.0, 100.0);
            IsMuted = info.IsMuted;
        }
        finally
        {
            _suppressWrite = false;
        }
    }

    private async Task ToggleMuteInternalAsync()
    {
        await _toggleMuteAsync(SessionId);
        IsMuted = !IsMuted;
    }
}

/// <summary>
/// ViewModel for the System Control Center (<see cref="NotchPanelTab.System"/>):
/// on-demand 1 s performance telemetry (0% idle overhead), per-app audio mixer &amp; brightness,
/// Quick Actions, and recent Windows notifications.
/// </summary>
public sealed class SystemControlViewModel : WidgetViewModelBase
{
    private const int SparklineCapacity = 30;
    private const double SparklineWidth = 120.0;
    private const double SparklineHeight = 28.0;

    private readonly ISystemMetricsProvider? _metricsProvider;
    private readonly ISystemIntegrationProvider? _systemIntegration;
    private readonly INotificationProvider? _notificationProvider;
    private readonly ISettingsStore? _settingsStore;
    private readonly IOcrService? _ocrService;
    private readonly IWindowInteropService? _windowInterop;
    private readonly IDisposable? _brightnessSub;

    private readonly Queue<double> _cpuHistory = new(SparklineCapacity);
    private bool _isSamplingMetrics;
    private bool _suppressBrightnessWrite;
    private long _lastLocalBrightnessWriteTick;

    // Sub-section navigation (Monitor | Controles)
    private SystemControlSubSection _activeSubSection = SystemControlSubSection.Monitor;

    // Performance metrics
    private string _cpuLabel = "0.0%";
    private double _cpuPercent;
    private PointCollection _cpuSparklinePoints = new();
    private string _ramLabel = "0.0 / 0.0 GB";
    private string _ramUsedLabel = "0.0 GB usados";
    private string _ramDetailLabel = "de 0.0 GB · 0%";
    private string _ramAvailableLabel = "0.0 GB libres";
    private double _ramPercent;
    private bool _isRamWarning;
    private bool _isRamCritical;
    private string _gpuLabel = "N/D";
    private string _gpuVramLabel = "VRAM N/D";
    private string _networkLabel = "↓ 0 KB/s · ↑ 0 KB/s";
    private string _networkDownLabel = "0 KB/s";
    private string _networkUpLabel = "0 KB/s";
    private string _processCountLabel = "0";

    // Audio & Brightness
    private AudioDeviceInfo? _selectedOutputDevice;
    private double _brightnessPercent = 70.0;
    private bool _isBrightnessSupported = true;
    private string _brightnessLabel = "70%";

    // Quick Actions
    private bool _isAwakeActive;
    private bool _isMicMuted;
    private bool _isCaptureExcluded;
    private string? _statusToast;
    private int _toastVersion;

    // Notifications
    private bool _notificationsSupported;
    private string _notificationStatusMessage = "Notificaciones de Windows no inicializadas.";

    public SystemControlViewModel(
        ISystemMetricsProvider? metricsProvider = null,
        ISystemIntegrationProvider? systemIntegration = null,
        INotificationProvider? notificationProvider = null,
        ISettingsStore? settingsStore = null,
        IOcrService? ocrService = null,
        IEventBus? eventBus = null,
        IWindowInteropService? windowInterop = null)
        : base(BuiltInWidgetIds.SystemControl, WidgetRegion.ExpandedPanel)
    {
        _metricsProvider = metricsProvider;
        _systemIntegration = systemIntegration;
        _notificationProvider = notificationProvider;
        _settingsStore = settingsStore;
        _ocrService = ocrService;
        _windowInterop = windowInterop;

        AudioOutputDevices = new ObservableCollection<AudioDeviceInfo>();
        AudioSessions = new ObservableCollection<AppAudioSessionRowViewModel>();
        RecentNotifications = new ObservableCollection<SystemNotificationItem>();

        SelectSubSectionCommand = new RelayCommand<string>(SelectSubSection);
        RefreshAudioCommand = new AsyncRelayCommand(RefreshAudioAndBrightnessAsync, () => _systemIntegration is not null, HandleError);
        ToggleAwakeCommand = new RelayCommand(ToggleAwake, () => _systemIntegration is not null);
        ToggleMicMuteCommand = new AsyncRelayCommand(ToggleMicMuteAsync, () => _systemIntegration is not null, HandleError);
        ToggleCaptureExclusionCommand = new AsyncRelayCommand(ToggleCaptureExclusionAsync, () => _settingsStore is not null, HandleError);
        TriggerSmartOcrCommand = new AsyncRelayCommand(TriggerSmartOcrAsync, () => _ocrService is { IsAvailable: true }, HandleError);
        ClearNotificationsCommand = new RelayCommand(ClearNotifications, () => _notificationProvider is not null && RecentNotifications.Count > 0);

        if (_systemIntegration is not null)
        {
            _isAwakeActive = _systemIntegration.IsAwakeModeActive;
        }

        if (_settingsStore is not null)
        {
            _isCaptureExcluded = _settingsStore.Current.Privacy.ExcludeFromScreenCapture;
            _settingsStore.Changed += OnSettingsChanged;
        }

        if (_notificationProvider is not null)
        {
            _notificationsSupported = _notificationProvider.IsSupportedInCurrentPackaging;
            _notificationStatusMessage = _notificationProvider.StatusMessage;
            _notificationProvider.NotificationReceived += OnNotificationReceived;
            SyncNotifications();
        }
        else
        {
            _notificationsSupported = false;
            _notificationStatusMessage = "Notificaciones no disponibles en esta compilación portable/unpackaged.";
        }

        if (eventBus is not null)
        {
            _brightnessSub = eventBus.Subscribe<BrightnessChangedEvent>((evt, _) =>
            {
                DispatchToUi(() => ApplyExternalBrightness(evt.Percentage));
                return ValueTask.CompletedTask;
            });
        }

        // Seed flat sparkline baseline
        for (int i = 0; i < SparklineCapacity; i++)
        {
            _cpuHistory.Enqueue(0.0);
        }

        RebuildSparkline();
        OpenNotchStrings.LanguageChanged += OnLanguageChanged;
    }

    public ObservableCollection<AudioDeviceInfo> AudioOutputDevices { get; }
    public ObservableCollection<AppAudioSessionRowViewModel> AudioSessions { get; }
    public ObservableCollection<SystemNotificationItem> RecentNotifications { get; }

    public RelayCommand<string> SelectSubSectionCommand { get; }
    public AsyncRelayCommand RefreshAudioCommand { get; }
    public RelayCommand ToggleAwakeCommand { get; }
    public AsyncRelayCommand ToggleMicMuteCommand { get; }
    public AsyncRelayCommand ToggleCaptureExclusionCommand { get; }
    public AsyncRelayCommand TriggerSmartOcrCommand { get; }
    public RelayCommand ClearNotificationsCommand { get; }

    public SystemControlSubSection ActiveSubSection
    {
        get => _activeSubSection;
        set => SetProperty(ref _activeSubSection, value);
    }

    // Metrics Properties
    public string CpuLabel { get => _cpuLabel; private set => SetProperty(ref _cpuLabel, value); }
    public double CpuPercent { get => _cpuPercent; private set => SetProperty(ref _cpuPercent, value); }
    public PointCollection CpuSparklinePoints { get => _cpuSparklinePoints; private set => SetProperty(ref _cpuSparklinePoints, value); }
    public string RamLabel { get => _ramLabel; private set => SetProperty(ref _ramLabel, value); }
    public string RamUsedLabel { get => _ramUsedLabel; private set => SetProperty(ref _ramUsedLabel, value); }
    public string RamDetailLabel { get => _ramDetailLabel; private set => SetProperty(ref _ramDetailLabel, value); }
    public string RamAvailableLabel { get => _ramAvailableLabel; private set => SetProperty(ref _ramAvailableLabel, value); }
    public double RamPercent { get => _ramPercent; private set => SetProperty(ref _ramPercent, value); }
    public bool IsRamWarning { get => _isRamWarning; private set => SetProperty(ref _isRamWarning, value); }
    public bool IsRamCritical { get => _isRamCritical; private set => SetProperty(ref _isRamCritical, value); }
    public string GpuLabel { get => _gpuLabel; private set => SetProperty(ref _gpuLabel, value); }
    public string GpuVramLabel { get => _gpuVramLabel; private set => SetProperty(ref _gpuVramLabel, value); }
    public string NetworkLabel { get => _networkLabel; private set => SetProperty(ref _networkLabel, value); }
    public string NetworkDownLabel { get => _networkDownLabel; private set => SetProperty(ref _networkDownLabel, value); }
    public string NetworkUpLabel { get => _networkUpLabel; private set => SetProperty(ref _networkUpLabel, value); }
    public string ProcessCountLabel { get => _processCountLabel; private set => SetProperty(ref _processCountLabel, value); }
    public bool HasOutputDevices => AudioOutputDevices.Count > 0;

    // Audio & Brightness
    public AudioDeviceInfo? SelectedOutputDevice
    {
        get => _selectedOutputDevice;
        set => SetProperty(ref _selectedOutputDevice, value);
    }

    public bool HasAudioSessions => AudioSessions.Count > 0;

    public bool IsBrightnessSupported
    {
        get => _isBrightnessSupported;
        private set => SetProperty(ref _isBrightnessSupported, value);
    }

    public string BrightnessLabel
    {
        get => _brightnessLabel;
        private set => SetProperty(ref _brightnessLabel, value);
    }

    public double BrightnessPercent
    {
        get => _brightnessPercent;
        set
        {
            double clamped = Math.Clamp(value, 0.0, 100.0);
            if (SetProperty(ref _brightnessPercent, clamped))
            {
                BrightnessLabel = IsBrightnessSupported ? $"{Math.Round(clamped):0}%" : "N/D";
                if (!_suppressBrightnessWrite && IsBrightnessSupported && _systemIntegration is not null)
                {
                    _lastLocalBrightnessWriteTick = Environment.TickCount64;
                    _ = SetBrightnessSafeAsync((int)Math.Round(clamped));
                }
            }
        }
    }

    // Quick Actions
    public bool IsAwakeActive { get => _isAwakeActive; private set => SetProperty(ref _isAwakeActive, value); }
    public bool IsMicMuted
    {
        get => _isMicMuted;
        private set
        {
            if (SetProperty(ref _isMicMuted, value))
            {
                OnPropertyChanged(nameof(MicMuteButtonLabel));
            }
        }
    }

    public bool IsCaptureExcluded
    {
        get => _isCaptureExcluded;
        private set
        {
            if (SetProperty(ref _isCaptureExcluded, value))
            {
                OnPropertyChanged(nameof(CaptureExclusionButtonLabel));
            }
        }
    }

    public string MicMuteButtonLabel => IsMicMuted
        ? OpenNotchStrings.Pick("Mic · Mudo", "Mic · Muted")
        : "Mute Mic";

    public string CaptureExclusionButtonLabel => IsCaptureExcluded
        ? OpenNotchStrings.Pick("Oculto · ON", "Hidden · ON")
        : OpenNotchStrings.Pick("Ocultar captura", "Hide capture");

    public string? StatusToast { get => _statusToast; private set => SetProperty(ref _statusToast, value); }

    // Notifications
    public bool NotificationsSupported { get => _notificationsSupported; private set => SetProperty(ref _notificationsSupported, value); }
    public string NotificationStatusMessage { get => _notificationStatusMessage; private set => SetProperty(ref _notificationStatusMessage, value); }
    public bool HasNotifications => RecentNotifications.Count > 0;

    /// <summary>
    /// Invoked once when the view becomes visible to populate audio mixer &amp; brightness immediately.
    /// </summary>
    public async Task OnViewActivatedAsync()
    {
        await SampleMetricsOnceAsync();
        await RefreshAudioAndBrightnessAsync();
        SyncNotifications();
    }

    /// <summary>
    /// Samples system performance counters once. Called strictly on a 1 s timer ONLY while view is visible.
    /// </summary>
    public async Task SampleMetricsOnceAsync()
    {
        if (IsDisposed || _metricsProvider is null || _isSamplingMetrics)
        {
            return;
        }

        _isSamplingMetrics = true;
        try
        {
            SystemMetricsSnapshot snap = await _metricsProvider.SampleAsync();
            DispatchToUi(() => ApplyMetricsSnapshot(snap));
        }
        catch
        {
            // Transient PDH counter hiccups should never disrupt the UI.
        }
        finally
        {
            _isSamplingMetrics = false;
        }
    }

    private void ApplyMetricsSnapshot(SystemMetricsSnapshot snap)
    {
        CpuPercent = Math.Clamp(snap.CpuUsagePercent, 0.0, 100.0);
        CpuLabel = string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", CpuPercent);

        while (_cpuHistory.Count >= SparklineCapacity)
        {
            _cpuHistory.Dequeue();
        }

        _cpuHistory.Enqueue(CpuPercent);
        RebuildSparkline();

        double ramTotal = Math.Max(0.0, snap.RamTotalGb);
        double ramUsed = Math.Clamp(snap.RamUsedGb, 0.0, ramTotal > 0 ? ramTotal : Math.Max(0.0, snap.RamUsedGb));
        double ramAvailable = Math.Max(0.0, ramTotal - ramUsed);
        double ramPct = ramTotal > 0.01
            ? Math.Clamp((ramUsed / ramTotal) * 100.0, 0.0, 100.0)
            : 0.0;

        RamPercent = ramPct;
        IsRamWarning = ramPct >= 80.0 && ramPct < 90.0;
        IsRamCritical = ramPct >= 90.0;
        RamLabel = string.Format(CultureInfo.InvariantCulture, "{0:0.0} / {1:0.0} GB", ramUsed, ramTotal);
        RamUsedLabel = string.Format(CultureInfo.InvariantCulture, "{0:0.0} / {1:0.0} GB", ramUsed, ramTotal);
        RamDetailLabel = OpenNotchStrings.Format("{0:0}% en uso", "{0:0}% used", Math.Round(ramPct));
        RamAvailableLabel = OpenNotchStrings.Format("{0:0.0} GB libres", "{0:0.0} GB free", ramAvailable);

        GpuLabel = snap.GpuUsagePercent.HasValue
            ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", Math.Clamp(snap.GpuUsagePercent.Value, 0.0, 100.0))
            : "N/D";

        GpuVramLabel = (snap.GpuVramUsedGb, snap.GpuVramTotalGb) switch
        {
            (double used, double total) when total > 0 => string.Format(CultureInfo.InvariantCulture, "VRAM {0:0.0} / {1:0.0} GB", used, total),
            (null, double total) when total > 0 => string.Format(CultureInfo.InvariantCulture, "VRAM {0:0.0} GB", total),
            (double used, _) => string.Format(CultureInfo.InvariantCulture, "VRAM {0:0.0} GB", used),
            _ => "VRAM N/D"
        };

        string down = FormatThroughput(snap.NetworkRxBytesPerSec);
        string up = FormatThroughput(snap.NetworkTxBytesPerSec);
        NetworkDownLabel = down;
        NetworkUpLabel = up;
        NetworkLabel = $"↓ {down} · ↑ {up}";
        ProcessCountLabel = snap.ProcessCount.ToString(CultureInfo.InvariantCulture);
    }

    private void SelectSubSection(string? name)
    {
        if (!string.IsNullOrWhiteSpace(name) && Enum.TryParse<SystemControlSubSection>(name, ignoreCase: true, out SystemControlSubSection parsed))
        {
            ActiveSubSection = parsed;
        }
    }

    private void RebuildSparkline()
    {
        var points = new PointCollection(_cpuHistory.Count);
        int count = _cpuHistory.Count;
        double stepX = count > 1 ? SparklineWidth / (count - 1) : SparklineWidth;
        int idx = 0;

        foreach (double sample in _cpuHistory)
        {
            double x = idx * stepX;
            double normalized = Math.Clamp(sample, 0.0, 100.0) / 100.0;
            double y = SparklineHeight - (normalized * (SparklineHeight - 2.0)) - 1.0;
            points.Add(new Point(x, y));
            idx++;
        }

        points.Freeze();
        CpuSparklinePoints = points;
    }

    private async Task RefreshAudioAndBrightnessAsync()
    {
        if (_systemIntegration is null || IsDisposed)
        {
            return;
        }

        try
        {
            nint primaryHMonitor = _windowInterop?.EnumerateMonitors().FirstOrDefault(m => m.IsPrimary)?.HMonitor ?? nint.Zero;
            IReadOnlyList<AudioDeviceInfo> devices = await _systemIntegration.GetAudioOutputDevicesAsync();
            IReadOnlyList<AudioSessionInfo> sessions = await _systemIntegration.GetAudioSessionsAsync();
            int? brightness = await _systemIntegration.GetBrightnessAsync(primaryHMonitor);

            DispatchToUi(() =>
            {
                AudioOutputDevices.Clear();
                foreach (AudioDeviceInfo dev in devices)
                {
                    AudioOutputDevices.Add(dev);
                }

                SelectedOutputDevice = AudioOutputDevices.FirstOrDefault(d => d.IsDefault) ?? AudioOutputDevices.FirstOrDefault();
                OnPropertyChanged(nameof(HasOutputDevices));

                AudioSessions.Clear();
                foreach (AudioSessionInfo session in sessions)
                {
                    AudioSessions.Add(new AppAudioSessionRowViewModel(
                        session,
                        SetAppSessionVolumeSafeAsync,
                        ToggleAppSessionMuteSafeAsync));
                }

                OnPropertyChanged(nameof(HasAudioSessions));

                if (brightness.HasValue)
                {
                    IsBrightnessSupported = true;
                    ApplyExternalBrightness(brightness.Value);
                }
                else
                {
                    IsBrightnessSupported = false;
                    BrightnessLabel = "N/D";
                }
            });
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
    }

    private async Task SetAppSessionVolumeSafeAsync(string sessionId, float scalar)
    {
        if (_systemIntegration is null)
        {
            return;
        }

        try
        {
            await _systemIntegration.SetAppSessionVolumeAsync(sessionId, Math.Clamp(scalar, 0f, 1f));
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
    }

    private async Task ToggleAppSessionMuteSafeAsync(string sessionId)
    {
        if (_systemIntegration is null)
        {
            return;
        }

        try
        {
            await _systemIntegration.ToggleAppSessionMuteAsync(sessionId);
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
    }

    private void ApplyExternalBrightness(int percentage)
    {
        if (Environment.TickCount64 - _lastLocalBrightnessWriteTick < 260)
        {
            return;
        }

        _suppressBrightnessWrite = true;
        try
        {
            BrightnessPercent = Math.Clamp(percentage, 0, 100);
            BrightnessLabel = $"{Math.Clamp(percentage, 0, 100)}%";
        }
        finally
        {
            _suppressBrightnessWrite = false;
        }
    }

    private async Task SetBrightnessSafeAsync(int percentage)
    {
        if (_systemIntegration is null)
        {
            return;
        }

        try
        {
            nint primaryHMonitor = _windowInterop?.EnumerateMonitors().FirstOrDefault(m => m.IsPrimary)?.HMonitor ?? nint.Zero;
            bool ok = await _systemIntegration.SetBrightnessAsync(primaryHMonitor, Math.Clamp(percentage, 0, 100));
            if (!ok)
            {
                ShowToast("El monitor actual no respondió al cambio de brillo (DDC/CI / WMI).");
            }
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
    }

    private void ToggleAwake()
    {
        if (_systemIntegration is null)
        {
            return;
        }

        bool next = !IsAwakeActive;
        _systemIntegration.SetAwakeMode(next);
        IsAwakeActive = _systemIntegration.IsAwakeModeActive;
        ShowToast(IsAwakeActive ? "Modo Awake activado (pantalla activa)" : "Modo Awake desactivado");
    }

    private async Task ToggleMicMuteAsync()
    {
        if (_systemIntegration is null)
        {
            return;
        }

        bool muted = await _systemIntegration.ToggleMicrophoneMuteAsync();
        DispatchToUi(() =>
        {
            IsMicMuted = muted;
            ShowToast(muted ? "Micrófono silenciado" : "Micrófono activo");
        });
    }

    private async Task ToggleCaptureExclusionAsync()
    {
        if (_settingsStore is null)
        {
            return;
        }

        bool next = !IsCaptureExcluded;
        await _settingsStore.UpdateAsync(s => s with
        {
            Privacy = s.Privacy with { ExcludeFromScreenCapture = next }
        });

        DispatchToUi(() =>
        {
            IsCaptureExcluded = next;
            ShowToast(next
                ? "Open Notch oculto al compartir pantalla"
                : "Open Notch visible al compartir pantalla");
        });
    }

    private async Task TriggerSmartOcrAsync()
    {
        if (_ocrService is null || !_ocrService.IsAvailable)
        {
            ShowToast("Smart OCR no disponible en este sistema");
            return;
        }

        (int left, int top, int width, int height) = ResolvePrimaryPhysicalScreenBounds();
        string? recognized = await _ocrService.RecognizeScreenRegionAsync(left, top, width, height);

        DispatchToUi(() =>
        {
            if (!string.IsNullOrWhiteSpace(recognized))
            {
                Clipboard.SetText(recognized.Trim());
                ShowToast("Texto OCR copiado al portapapeles ✓");
            }
            else
            {
                ShowToast("Smart OCR no detectó texto en pantalla");
            }
        });
    }

    private (int Left, int Top, int Width, int Height) ResolvePrimaryPhysicalScreenBounds()
    {
        MonitorDescriptor? primary = _windowInterop?.EnumerateMonitors().FirstOrDefault(m => m.IsPrimary)
            ?? _windowInterop?.EnumerateMonitors().FirstOrDefault();

        if (primary is { PhysicalWidth: >= 320, PhysicalHeight: >= 200 })
        {
            return (primary.PhysicalLeft, primary.PhysicalTop, primary.PhysicalWidth, primary.PhysicalHeight);
        }

        double dpiScale = 1.0;
        if (Application.Current?.MainWindow is { } win &&
            PresentationSource.FromVisual(win)?.CompositionTarget is { } target)
        {
            dpiScale = Math.Max(1.0, target.TransformToDevice.M11);
        }

        int width = Math.Max(320, (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpiScale));
        int height = Math.Max(200, (int)Math.Round(SystemParameters.PrimaryScreenHeight * dpiScale));
        return (0, 0, width, height);
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        DispatchToUi(() => IsCaptureExcluded = settings.Privacy.ExcludeFromScreenCapture);
    }

    private void OnNotificationReceived(object? sender, SystemNotificationItem item)
    {
        DispatchToUi(SyncNotifications);
    }

    private void SyncNotifications()
    {
        RecentNotifications.Clear();
        if (_notificationProvider is not null)
        {
            NotificationsSupported = _notificationProvider.IsSupportedInCurrentPackaging;
            NotificationStatusMessage = _notificationProvider.StatusMessage;
            foreach (SystemNotificationItem item in _notificationProvider.RecentNotifications)
            {
                RecentNotifications.Add(item);
            }
        }

        OnPropertyChanged(nameof(HasNotifications));
        ClearNotificationsCommand.RaiseCanExecuteChanged();
    }

    private void ClearNotifications()
    {
        _notificationProvider?.ClearHistory();
        SyncNotifications();
    }

    private void HandleError(Exception ex) => ShowToast(ex.Message);

    private void ShowToast(string message)
    {
        int version = Interlocked.Increment(ref _toastVersion);
        DispatchToUi(() => StatusToast = message);
        _ = ClearToastLaterAsync(version);
    }

    private async Task ClearToastLaterAsync(int expectedVersion)
    {
        await Task.Delay(2200);
        if (Volatile.Read(ref _toastVersion) == expectedVersion && !IsDisposed)
        {
            DispatchToUi(() => StatusToast = null);
        }
    }

    private static string FormatThroughput(double bytesPerSec)
    {
        if (bytesPerSec < 0)
        {
            bytesPerSec = 0;
        }

        double kb = bytesPerSec / 1024.0;
        if (kb >= 1024.0)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB/s", kb / 1024.0);
        }

        return string.Format(CultureInfo.InvariantCulture, "{0:0} KB/s", kb);
    }

    private void OnLanguageChanged(object? sender, string _)
    {
        DispatchToUi(() =>
        {
            OnPropertyChanged(nameof(MicMuteButtonLabel));
            OnPropertyChanged(nameof(CaptureExclusionButtonLabel));
        });
    }

    protected override void DisposeManagedResources()
    {
        OpenNotchStrings.LanguageChanged -= OnLanguageChanged;
        if (_settingsStore is not null)
        {
            _settingsStore.Changed -= OnSettingsChanged;
        }

        if (_notificationProvider is not null)
        {
            _notificationProvider.NotificationReceived -= OnNotificationReceived;
        }

        _brightnessSub?.Dispose();
    }
}
