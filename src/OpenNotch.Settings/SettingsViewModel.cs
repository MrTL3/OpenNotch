// SPDX-License-Identifier: MPL-2.0
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Settings;

public enum SettingsSection
{
    General,
    Appearance,
    NotchAndMonitors,
    WidgetsAndProductivity,
    Integrations,
    PrivacyAndNetwork,
    Hotkeys,
    PluginsAndAbout
}

public sealed record OptionItem<T>(T Value, string Title, string Description);

public sealed record MonitorItemViewModel(
    string DeviceId,
    string DisplayLabel,
    bool IsPrimary,
    int PhysicalWidth,
    int PhysicalHeight,
    double ScaleFactor);

public sealed class NetworkAuditEntryViewModel
{
    public NetworkAuditEntryViewModel(NetworkAuditEntry entry)
    {
        Entry = entry;
        TimestampText = entry.TimestampUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        TimestampUtcIso = entry.TimestampUtc.ToString("O", CultureInfo.InvariantCulture);
        FeatureId = entry.FeatureId;
        Capability = entry.Capability.ToString();
        Host = entry.Port is 80 or 443 ? entry.Host : $"{entry.Host}:{entry.Port}";
        Method = entry.Method;
        SanitizedPath = entry.SanitizedPath;
        Decision = entry.Decision.ToString();
        IsBlocked = entry.Decision != NetworkAuditDecision.Allowed;
        StatusCodeText = entry.StatusCode?.ToString(CultureInfo.InvariantCulture) ?? "—";
        BytesText = $"{entry.BytesSent} B / {entry.BytesReceived} B";
        DurationText = $"{entry.DurationMs} ms";
        Reason = entry.Reason ?? string.Empty;
    }

    public NetworkAuditEntry Entry { get; }
    public string TimestampText { get; }
    public string TimestampUtcIso { get; }
    public string FeatureId { get; }
    public string Capability { get; }
    public string Host { get; }
    public string Method { get; }
    public string SanitizedPath { get; }
    public string Decision { get; }
    public bool IsBlocked { get; }
    public string StatusCodeText { get; }
    public string BytesText { get; }
    public string DurationText { get; }
    public string Reason { get; }
}

public sealed class NotchPageOrderItemViewModel : ObservableObject
{
    private readonly Action<NotchPageOrderItemViewModel, bool> _onVisibilityChanged;
    private bool _isEnabled;
    private int _positionNumber;

    public NotchPageOrderItemViewModel(
        string pageKey,
        string title,
        string iconGlyph,
        bool isPlugin,
        NotchPanelTab? builtInTab,
        bool isEnabled,
        int positionNumber,
        Action<NotchPageOrderItemViewModel, bool> onVisibilityChanged)
    {
        PageKey = pageKey;
        Title = title;
        IconGlyph = string.IsNullOrWhiteSpace(iconGlyph) ? "\uEA86" : iconGlyph;
        IsPlugin = isPlugin;
        BuiltInTab = builtInTab;
        _isEnabled = isEnabled;
        _positionNumber = positionNumber;
        _onVisibilityChanged = onVisibilityChanged;
    }

    public string PageKey { get; }
    public string Title { get; }
    public string IconGlyph { get; }
    public bool IsPlugin { get; }
    public NotchPanelTab? BuiltInTab { get; }
    public bool CanToggleVisibility => !IsPlugin;
    public string KindLabel => IsPlugin
        ? OpenNotchStrings.Pick("Plugin independiente", "Standalone plugin")
        : OpenNotchStrings.Pick("Ventana integrada", "Built-in window");

    public int PositionNumber
    {
        get => _positionNumber;
        set
        {
            if (SetProperty(ref _positionNumber, value))
            {
                OnPropertyChanged(nameof(PositionLabel));
            }
        }
    }

    public string PositionLabel => PositionNumber.ToString(CultureInfo.InvariantCulture);

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value)
            {
                return;
            }

            _isEnabled = value;
            OnPropertyChanged();
            _onVisibilityChanged(this, value);
        }
    }

    internal void SetEnabledSilently(bool value)
    {
        if (_isEnabled == value)
        {
            return;
        }

        _isEnabled = value;
        OnPropertyChanged(nameof(IsEnabled));
    }
}

public sealed class PluginItemViewModel : ObservableObject
{
    private readonly Func<PluginItemViewModel, bool, Task> _toggleCallback;
    private bool _isEnabled;
    private bool _isBusy;

    public PluginItemViewModel(LoadedPluginInfo info, Func<PluginItemViewModel, bool, Task> toggleCallback)
    {
        Info = info;
        _toggleCallback = toggleCallback;
        _isEnabled = info.IsEnabled;
    }

    public LoadedPluginInfo Info { get; }
    public string Id => Info.Manifest.Id;
    public string Name => Info.Manifest.Name;
    public string Version => Info.Manifest.Version;
    public string Author => Info.Manifest.Author;
    public string License => Info.Manifest.License;
    public string SourceUrl => Info.Manifest.SourceUrl;
    public string SdkVersion => Info.Manifest.SdkVersion;
    public string UiMode => Info.Manifest.UiMode;
    public string ExecutionMode => Info.ExecutionMode;
    public bool IsFaulted => Info.IsFaulted;
    public string? FaultMessage => Info.FaultMessage;
    public IReadOnlyList<string> Permissions => Info.Manifest.Permissions;
    public string PermissionsSummary => Permissions.Count == 0
        ? OpenNotchStrings.Pick("Ninguno (solo lectura visual)", "None (visual display only)")
        : string.Join(", ", Permissions);
    public string ExecutionModeLabel => OpenNotchStrings.Format("Modo de ejecución: {0}", "Execution mode: {0}", ExecutionMode);
    public string PermissionsSummaryLabel => OpenNotchStrings.Format("Permisos solicitados: {0}", "Requested permissions: {0}", PermissionsSummary);
    public string FaultMessageLabel => OpenNotchStrings.Format("Fallo de carga: {0}", "Load failure: {0}", FaultMessage);
    public string AuthorLicenseSummary => OpenNotchStrings.Format(
        "{0}  •  Autor: {1}  •  Licencia: {2}",
        "{0}  •  Author: {1}  •  License: {2}",
        Id, Author, License);
    public IReadOnlyList<string> StaticScanWarnings => Info.StaticScanWarnings;
    public bool HasStaticScanWarnings => StaticScanWarnings.Count > 0;
    public string StaticScanSummary => HasStaticScanWarnings
        ? OpenNotchStrings.Format("{0} advertencia(s) del escaneo estático", "{0} static scan warning(s)", StaticScanWarnings.Count)
        : OpenNotchStrings.Pick("Sin advertencias de escaneo estático", "No static scan warnings");

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value)
            {
                return;
            }

            _isEnabled = value;
            OnPropertyChanged();
            _ = _toggleCallback(this, value);
        }
    }

    internal void SetEnabledSilently(bool value)
    {
        if (_isEnabled == value)
        {
            return;
        }

        _isEnabled = value;
        OnPropertyChanged(nameof(IsEnabled));
    }
}

/// <summary>
/// Full strongly-typed ViewModel for Open Notch Settings, wired to ISettingsStore, ISecretStore (DPAPI),
/// INetworkPolicyGateway, IPluginManager, IAutoStartService, INotificationProvider, and IWindowInteropService.
/// </summary>
public sealed class SettingsViewModel : ObservableObject, IDisposable
{
    public const string RemoteAiApiKeySecretName = "ai.remote.apikey";

    private static readonly JsonSerializerOptions ExportJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly ISettingsStore _settingsStore;
    private readonly ISecretStore _secretStore;
    private readonly INetworkPolicyGateway _networkPolicyGateway;
    private readonly IPluginManager _pluginManager;
    private readonly IAutoStartService _autoStartService;
    private readonly INotificationProvider _notificationProvider;
    private readonly IWindowInteropService _windowInteropService;
    private readonly Func<Task>? _onClearAllData;
    private readonly Action? _onRelaunchOnboarding;
    private readonly ILogger<SettingsViewModel>? _logger;
    private readonly Dispatcher? _dispatcher;

    private AppSettings _current;
    private bool _isSyncingFromStore;
    private int _inFlightMutations;
    private CancellationTokenSource? _sliderDebounceCts;
    private bool _disposed;
    private SettingsSection _selectedSection = SettingsSection.General;
    private string _statusMessage = string.Empty;
    private bool _isStatusError;
    private bool _hasSavedRemoteAiApiKey;
    private string _remoteAiApiKeyStatus = "Comprobando almacén cifrado Windows DPAPI...";
    private string _checksumFilePath = string.Empty;
    private string _checksumExpectedHex = string.Empty;
    private string _checksumVerificationResult = string.Empty;
    private bool _checksumVerificationSucceeded;
    private string _notificationStatusMessage;
    private bool _notificationsSupported;

    public SettingsViewModel(
        ISettingsStore settingsStore,
        ISecretStore secretStore,
        INetworkPolicyGateway networkPolicyGateway,
        IPluginManager pluginManager,
        IAutoStartService autoStartService,
        INotificationProvider notificationProvider,
        IWindowInteropService windowInteropService,
        Func<Task>? onClearAllData = null,
        Action? onRelaunchOnboarding = null,
        ILogger<SettingsViewModel>? logger = null)
    {
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        _networkPolicyGateway = networkPolicyGateway ?? throw new ArgumentNullException(nameof(networkPolicyGateway));
        _pluginManager = pluginManager ?? throw new ArgumentNullException(nameof(pluginManager));
        _autoStartService = autoStartService ?? throw new ArgumentNullException(nameof(autoStartService));
        _notificationProvider = notificationProvider ?? throw new ArgumentNullException(nameof(notificationProvider));
        _windowInteropService = windowInteropService ?? throw new ArgumentNullException(nameof(windowInteropService));
        _onClearAllData = onClearAllData;
        _onRelaunchOnboarding = onRelaunchOnboarding;
        _logger = logger;
        _dispatcher = Application.Current?.Dispatcher;

        _current = _settingsStore.Current;
        _notificationsSupported = _notificationProvider.IsSupportedInCurrentPackaging;
        _notificationStatusMessage = _notificationProvider.StatusMessage;

        // Static lookup catalogs
        LanguageOptions =
        [
            new OptionItem<string>("es-ES", "Español (España)", "Interfaz en español"),
            new OptionItem<string>("en-US", "English (United States)", "English interface")
        ];

        SurfaceThemeOptions = BuildSurfaceThemeOptions();
        AnchorModeOptions = BuildAnchorModeOptions();
        TabAvoidanceOptions = BuildTabAvoidanceOptions();
        MultiMonitorStrategyOptions = BuildMultiMonitorStrategyOptions();

        // Commands
        RefreshMonitorsCommand = new RelayCommand(RefreshMonitors);
        RefreshAuditLogCommand = new RelayCommand(RefreshAuditLog);
        ClearAuditLogCommand = new RelayCommand(ClearAuditLog);
        ResetHotkeysCommand = new AsyncRelayCommand(ResetHotkeysAsync, onException: HandleCommandError);
        RefreshPluginsCommand = new AsyncRelayCommand(RefreshPluginsAsync, onException: HandleCommandError);
        OpenPluginsFolderCommand = new RelayCommand(OpenPluginsFolder);
        VerifyChecksumCommand = new AsyncRelayCommand(VerifyConfiguredChecksumAsync, () => !string.IsNullOrWhiteSpace(ChecksumFilePath) && !string.IsNullOrWhiteSpace(ChecksumExpectedHex), HandleCommandError);
        VerifyNotificationsCommand = new AsyncRelayCommand(VerifyNotificationsAsync, onException: HandleCommandError);
        RelaunchOnboardingCommand = new AsyncRelayCommand(RelaunchOnboardingAsync, onException: HandleCommandError);
        DeleteRemoteAiApiKeyCommand = new AsyncRelayCommand(DeleteRemoteAiApiKeyAsync, () => HasSavedRemoteAiApiKey, HandleCommandError);
        ClearStatusCommand = new RelayCommand(() => StatusMessage = string.Empty);
        ResetNotchPageOrderCommand = new RelayCommand(ResetNotchPageOrder);

        // Initial hydration
        RefreshMonitors();
        RefreshAuditLog();
        RefreshPluginsCollection();
        RefreshNotchPagesCollection();

        // Subscriptions
        _settingsStore.Changed += OnSettingsStoreChanged;
        _networkPolicyGateway.AuditEntryRecorded += OnAuditEntryRecorded;
        _pluginManager.PluginsChanged += OnPluginsChanged;
        OpenNotchStrings.LanguageChanged += OnLanguageChanged;

        _ = RefreshSecretStateAsync();
    }

    public event EventHandler? RelaunchOnboardingRequested;

    public IReadOnlyList<OptionItem<string>> LanguageOptions { get; }
    public IReadOnlyList<OptionItem<NotchSurfaceTheme>> SurfaceThemeOptions { get; private set; }
    public IReadOnlyList<OptionItem<NotchAnchorMode>> AnchorModeOptions { get; private set; }
    public IReadOnlyList<OptionItem<TabAvoidanceMode>> TabAvoidanceOptions { get; private set; }
    public IReadOnlyList<OptionItem<MultiMonitorStrategy>> MultiMonitorStrategyOptions { get; private set; }

    public ObservableCollection<MonitorItemViewModel> AvailableMonitors { get; } = [];
    public ObservableCollection<NetworkAuditEntryViewModel> NetworkAuditEntries { get; } = [];
    public ObservableCollection<PluginItemViewModel> DiscoveredPlugins { get; } = [];
    public ObservableCollection<NotchPageOrderItemViewModel> NotchPages { get; } = [];

    public RelayCommand RefreshMonitorsCommand { get; }
    public RelayCommand RefreshAuditLogCommand { get; }
    public RelayCommand ClearAuditLogCommand { get; }
    public AsyncRelayCommand ResetHotkeysCommand { get; }
    public AsyncRelayCommand RefreshPluginsCommand { get; }
    public RelayCommand OpenPluginsFolderCommand { get; }
    public AsyncRelayCommand VerifyChecksumCommand { get; }
    public AsyncRelayCommand VerifyNotificationsCommand { get; }
    public AsyncRelayCommand RelaunchOnboardingCommand { get; }
    public AsyncRelayCommand DeleteRemoteAiApiKeyCommand { get; }
    public RelayCommand ClearStatusCommand { get; }
    public RelayCommand ResetNotchPageOrderCommand { get; }

    public string SettingsFilePath => _settingsStore.SettingsFilePath;
    public string SettingsFilePathLabel => OpenNotchStrings.Format("Archivo local: {0}", "Local file: {0}", SettingsFilePath);
    public string PluginsDirectory => _pluginManager.PluginsDirectory;
    public string PluginsDirectoryLabel => OpenNotchStrings.Format(
        "Coloca carpetas de plugins con plugin.json válido dentro de: {0}",
        "Place plugin folders with a valid plugin.json inside: {0}",
        PluginsDirectory);
    public string AuditLogSummaryLabel => OpenNotchStrings.Format(
        "Eventos registrados en vivo en este equipo: {0} (nunca enviados fuera)",
        "Live events recorded locally on this PC: {0} (never sent externally)",
        AuditLogCount);
    public string AppVersionDisplay { get; } = "Open Notch 1.0";
    public string LicenseSummary => OpenNotchStrings.Pick(
        "Aplicación y núcleo: Mozilla Public License 2.0 (MPL-2.0)  •  OpenNotch.PluginSdk: Apache-2.0",
        "Application & core: Mozilla Public License 2.0 (MPL-2.0)  •  OpenNotch.PluginSdk: Apache-2.0");
    public string PrivacySummary => OpenNotchStrings.Pick(
        "Arquitectura 100% local-first con invariante Offline-by-Default: cero telemetría, cero analíticas, cero cuentas obligatorias y cero tráfico saliente sin tu consentimiento explícito. Todas las claves BYOK se cifran con Windows DPAPI (CurrentUser) fuera de settings.json.",
        "100% local-first architecture with Offline-by-Default invariant: zero telemetry, zero analytics, zero accounts, and zero outbound traffic without explicit consent. All BYOK API keys are encrypted via Windows DPAPI (CurrentUser) outside settings.json.");
    public string PluginTrustBoundaryWarning => OpenNotchStrings.Pick(
        "Frontera de confianza (AssemblyLoadContext): en v1 los plugins de terceros se ejecutan dentro del proceso anfitrión en un AssemblyLoadContext aislado (sin sandbox de sistema operativo / AppContainer). Activa únicamente plugins de autores en los que confíes, verifica su hash SHA-256 y revisa los permisos y advertencias de escaneo estático antes de habilitarlos.",
        "Trust boundary (AssemblyLoadContext): in v1, third-party plugins run in-process inside an isolated AssemblyLoadContext (without OS AppContainer sandboxing). Only enable plugins from authors you trust, verify their SHA-256 hash, and review permissions and static scan warnings before enabling.");

    public SettingsSection SelectedSection
    {
        get => _selectedSection;
        set => SetProperty(ref _selectedSection, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsStatusError
    {
        get => _isStatusError;
        set => SetProperty(ref _isStatusError, value);
    }

    public bool HasSavedRemoteAiApiKey
    {
        get => _hasSavedRemoteAiApiKey;
        private set
        {
            if (SetProperty(ref _hasSavedRemoteAiApiKey, value))
            {
                DeleteRemoteAiApiKeyCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string RemoteAiApiKeyStatus
    {
        get => _remoteAiApiKeyStatus;
        private set => SetProperty(ref _remoteAiApiKeyStatus, value);
    }

    public bool NotificationsSupported
    {
        get => _notificationsSupported;
        private set => SetProperty(ref _notificationsSupported, value);
    }

    public string NotificationStatusMessage
    {
        get => _notificationStatusMessage;
        private set => SetProperty(ref _notificationStatusMessage, value);
    }

    public string NotificationPackagingBadge => NotificationsSupported
        ? "Package Identity (MSIX) disponible"
        : "Modo portable (sin Package Identity)";

    public string NetworkModeBadge => StrictOfflineMode
        ? "Offline Estricto (0 paquetes salientes)"
        : "Online Opt-In (solo capacidades autorizadas)";

    public bool HasDiscoveredPlugins => DiscoveredPlugins.Count > 0;
    public int AuditLogCount => NetworkAuditEntries.Count;

    public string ChecksumFilePath
    {
        get => _checksumFilePath;
        set
        {
            if (SetProperty(ref _checksumFilePath, value))
            {
                VerifyChecksumCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string ChecksumExpectedHex
    {
        get => _checksumExpectedHex;
        set
        {
            if (SetProperty(ref _checksumExpectedHex, value))
            {
                VerifyChecksumCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string ChecksumVerificationResult
    {
        get => _checksumVerificationResult;
        private set => SetProperty(ref _checksumVerificationResult, value);
    }

    public bool ChecksumVerificationSucceeded
    {
        get => _checksumVerificationSucceeded;
        private set => SetProperty(ref _checksumVerificationSucceeded, value);
    }

    // =========================================================================
    // 1. GENERAL
    // =========================================================================

    public string ProfileName
    {
        get => _current.ProfileName;
        set => MutateSettings(s => s with { ProfileName = string.IsNullOrWhiteSpace(value) ? "Default" : value.Trim() });
    }

    public bool StartWithWindows
    {
        get => _current.StartWithWindows;
        set
        {
            if (_current.StartWithWindows == value)
            {
                return;
            }

            _ = SetAutoStartAsync(value);
        }
    }

    public string Language
    {
        get => _current.Language;
        set
        {
            string normalized = OpenNotchStrings.NormalizeLanguage(value);
            MutateSettings(s => s with { Language = normalized });
            OpenNotchStrings.SetLanguage(normalized);
        }
    }

    // =========================================================================
    // 2. APARIENCIA
    // =========================================================================

    public NotchSurfaceTheme SurfaceTheme
    {
        get => _current.SurfaceTheme;
        set => MutateSettings(s => s with { SurfaceTheme = value });
    }

    public double ScaleMultiplier
    {
        get => _current.ScaleMultiplier;
        set
        {
            double clamped = Math.Round(Math.Clamp(value, 0.75, 1.35), 2);
            if (Math.Abs(_current.ScaleMultiplier - clamped) < 0.001)
            {
                return;
            }

            MutateSettingsDebounced(s => s with { ScaleMultiplier = clamped });
            OnPropertyChanged(nameof(ScaleMultiplierLabel));
        }
    }

    public string ScaleMultiplierLabel => string.Format(CultureInfo.InvariantCulture, "{0:0.00}×", ScaleMultiplier);

    public double SurfaceOpacity
    {
        get => _current.SurfaceOpacity;
        set
        {
            double clamped = Math.Round(Math.Clamp(value, 0.70, 1.00), 2);
            if (Math.Abs(_current.SurfaceOpacity - clamped) < 0.005) return;
            MutateSettingsDebounced(s => s with { SurfaceOpacity = clamped });
            OnPropertyChanged(nameof(SurfaceOpacityLabel));
        }
    }

    public string SurfaceOpacityLabel => $"{Math.Round(SurfaceOpacity * 100.0):0}%";

    public bool LowResourceMode
    {
        get => _current.LowResourceMode;
        set => MutateSettings(s => s with { LowResourceMode = value });
    }

    public string? CustomAccentHex
    {
        get => _current.CustomAccentHex;
        set => MutateSettings(s => s with { CustomAccentHex = string.IsNullOrWhiteSpace(value) ? null : value.Trim() });
    }

    public RelayCommand SetCustomAccentCommand => new(param => CustomAccentHex = param as string);

    public bool EnableStatusRing
    {
        get => _current.EnableStatusRing;
        set => MutateSettings(s => s with { EnableStatusRing = value });
    }

    public bool EnableMascotLumen
    {
        get => _current.EnableMascotLumen;
        set => MutateSettings(s => s with { EnableMascotLumen = value });
    }

    // =========================================================================
    // 3. NOTCH Y MONITORES
    // =========================================================================

    public NotchAnchorMode AnchorMode
    {
        get => _current.AnchorMode;
        set => MutateSettings(s => s with { AnchorMode = value });
    }

    public double FloatingTopMarginDip
    {
        get => _current.FloatingTopMarginDip;
        set
        {
            double clamped = Math.Round(Math.Clamp(value, 0.0, 48.0), 1);
            if (Math.Abs(_current.FloatingTopMarginDip - clamped) < 0.05) return;
            MutateSettingsDebounced(s => s with { FloatingTopMarginDip = clamped });
            OnPropertyChanged(nameof(FloatingTopMarginLabel));
        }
    }

    public string FloatingTopMarginLabel => string.Format(CultureInfo.InvariantCulture, "{0:0.#} dip", FloatingTopMarginDip);

    public double HorizontalOffsetDip
    {
        get => _current.HorizontalOffsetDip;
        set
        {
            double clamped = Math.Round(Math.Clamp(value, -400.0, 400.0), 1);
            if (Math.Abs(_current.HorizontalOffsetDip - clamped) < 0.05) return;
            MutateSettingsDebounced(s => s with { HorizontalOffsetDip = clamped });
            OnPropertyChanged(nameof(HorizontalOffsetLabel));
        }
    }

    public string HorizontalOffsetLabel => string.Format(CultureInfo.InvariantCulture, "{0:+0.#;-0.#;0} dip", HorizontalOffsetDip);

    public bool EnableHoverExpand
    {
        get => _current.EnableHoverExpand;
        set => MutateSettings(s => s with { EnableHoverExpand = value });
    }

    public int HoverDwellMs
    {
        get => _current.HoverDwellMs;
        set
        {
            int clamped = Math.Clamp(value, 50, 1000);
            MutateSettings(s => s with { HoverDwellMs = clamped });
            OnPropertyChanged(nameof(HoverDwellLabel));
        }
    }

    public string HoverDwellLabel => $"{HoverDwellMs} ms";

    public int ExitGraceMs
    {
        get => _current.ExitGraceMs;
        set
        {
            int clamped = Math.Clamp(value, 100, 1500);
            MutateSettings(s => s with { ExitGraceMs = clamped });
            OnPropertyChanged(nameof(ExitGraceLabel));
        }
    }

    public string ExitGraceLabel => $"{ExitGraceMs} ms";

    public bool HideInFullscreen
    {
        get => _current.HideInFullscreen;
        set => MutateSettings(s => s with { HideInFullscreen = value });
    }

    public bool AllowCriticalHudOverFullscreen
    {
        get => _current.AllowCriticalHudOverFullscreen;
        set => MutateSettings(s => s with { AllowCriticalHudOverFullscreen = value });
    }

    public TabAvoidanceMode TabAvoidance
    {
        get => _current.TabAvoidance;
        set => MutateSettings(s => s with { TabAvoidance = value });
    }

    public MultiMonitorStrategy MultiMonitorStrategy
    {
        get => _current.MultiMonitorStrategy;
        set
        {
            MutateSettings(s => s with { MultiMonitorStrategy = value });
            OnPropertyChanged(nameof(IsPinnedMonitorStrategy));
        }
    }

    public bool IsPinnedMonitorStrategy => MultiMonitorStrategy == MultiMonitorStrategy.PinnedMonitor;

    public string? PinnedMonitorId
    {
        get => _current.PinnedMonitorId;
        set => MutateSettings(s => s with { PinnedMonitorId = string.IsNullOrWhiteSpace(value) ? null : value });
    }

    // =========================================================================
    // 4. WIDGETS Y PRODUCTIVIDAD
    // =========================================================================

    public bool IsMediaTabEnabled
    {
        get => _current.EnabledTabs.Contains(NotchPanelTab.Media);
        set => SetTabEnabled(NotchPanelTab.Media, value);
    }

    public bool IsShelfTabEnabled
    {
        get => _current.EnabledTabs.Contains(NotchPanelTab.Shelf);
        set => SetTabEnabled(NotchPanelTab.Shelf, value);
    }

    public bool IsTodayTabEnabled
    {
        get => _current.EnabledTabs.Contains(NotchPanelTab.Today);
        set => SetTabEnabled(NotchPanelTab.Today, value);
    }

    public bool IsSystemTabEnabled
    {
        get => _current.EnabledTabs.Contains(NotchPanelTab.System);
        set => SetTabEnabled(NotchPanelTab.System, value);
    }

    public bool IsUtilitiesTabEnabled
    {
        get => _current.EnabledTabs.Contains(NotchPanelTab.Utilities);
        set => SetTabEnabled(NotchPanelTab.Utilities, value);
    }

    public int PomodoroFocusMinutes
    {
        get => _current.Productivity.PomodoroFocusMinutes;
        set => MutateSettings(s => s with
        {
            Productivity = s.Productivity with { PomodoroFocusMinutes = Math.Clamp(value, 5, 120) }
        });
    }

    public int PomodoroShortBreakMinutes
    {
        get => _current.Productivity.PomodoroShortBreakMinutes;
        set => MutateSettings(s => s with
        {
            Productivity = s.Productivity with { PomodoroShortBreakMinutes = Math.Clamp(value, 1, 45) }
        });
    }

    public int PomodoroLongBreakMinutes
    {
        get => _current.Productivity.PomodoroLongBreakMinutes;
        set => MutateSettings(s => s with
        {
            Productivity = s.Productivity with { PomodoroLongBreakMinutes = Math.Clamp(value, 5, 60) }
        });
    }

    public int PomodoroCyclesBeforeLongBreak
    {
        get => _current.Productivity.PomodoroCyclesBeforeLongBreak;
        set => MutateSettings(s => s with
        {
            Productivity = s.Productivity with { PomodoroCyclesBeforeLongBreak = Math.Clamp(value, 1, 10) }
        });
    }

    public bool HydrationReminderEnabled
    {
        get => _current.Productivity.HydrationReminderEnabled;
        set => MutateSettings(s => s with
        {
            Productivity = s.Productivity with { HydrationReminderEnabled = value }
        });
    }

    public int HydrationIntervalMinutes
    {
        get => _current.Productivity.HydrationIntervalMinutes;
        set => MutateSettings(s => s with
        {
            Productivity = s.Productivity with { HydrationIntervalMinutes = Math.Clamp(value, 15, 240) }
        });
    }

    public int HydrationDailyGoalCups
    {
        get => _current.Productivity.HydrationDailyGoalCups;
        set => MutateSettings(s => s with
        {
            Productivity = s.Productivity with { HydrationDailyGoalCups = Math.Clamp(value, 1, 24) }
        });
    }

    public bool PrayerTimesEnabled
    {
        get => _current.Productivity.PrayerTimesEnabled;
        set => MutateSettings(s => s with
        {
            Productivity = s.Productivity with { PrayerTimesEnabled = value }
        });
    }

    public string PrayerLatitudeText
    {
        get => _current.Productivity.PrayerLatitude.ToString("0.####", CultureInfo.InvariantCulture);
        set
        {
            if (TryParseCoordinate(value, -90.0, 90.0, out double parsed))
            {
                MutateSettings(s => s with
                {
                    Productivity = s.Productivity with { PrayerLatitude = parsed }
                });
            }
        }
    }

    public string PrayerLongitudeText
    {
        get => _current.Productivity.PrayerLongitude.ToString("0.####", CultureInfo.InvariantCulture);
        set
        {
            if (TryParseCoordinate(value, -180.0, 180.0, out double parsed))
            {
                MutateSettings(s => s with
                {
                    Productivity = s.Productivity with { PrayerLongitude = parsed }
                });
            }
        }
    }

    public bool PauseMediaDuringPrayer
    {
        get => _current.Productivity.PauseMediaDuringPrayer;
        set => MutateSettings(s => s with
        {
            Productivity = s.Productivity with { PauseMediaDuringPrayer = value }
        });
    }

    // =========================================================================
    // 5. INTEGRACIONES
    // =========================================================================

    public int HudDwellMs
    {
        get => _current.HudDwellMs;
        set
        {
            int clamped = Math.Clamp(value, 600, 5000);
            MutateSettingsDebounced(s => s with { HudDwellMs = clamped });
            OnPropertyChanged(nameof(HudDwellMsLabel));
        }
    }

    public string HudDwellMsLabel => $"{HudDwellMs} ms";

    public bool EnableVolumeHud
    {
        get => _current.EnableVolumeHud;
        set => MutateSettings(s => s with { EnableVolumeHud = value });
    }

    public bool EnableBrightnessHud
    {
        get => _current.EnableBrightnessHud;
        set => MutateSettings(s => s with { EnableBrightnessHud = value });
    }

    public bool EnableBatteryHud
    {
        get => _current.EnableBatteryHud;
        set => MutateSettings(s => s with { EnableBatteryHud = value });
    }

    public bool EnableBluetoothHud
    {
        get => _current.EnableBluetoothHud;
        set => MutateSettings(s => s with { EnableBluetoothHud = value });
    }

    public bool EnableCapsLockHud
    {
        get => _current.EnableCapsLockHud;
        set => MutateSettings(s => s with { EnableCapsLockHud = value });
    }

    public bool EnableKeyboardLayoutHud
    {
        get => _current.EnableKeyboardLayoutHud;
        set => MutateSettings(s => s with { EnableKeyboardLayoutHud = value });
    }

    public bool EnableWindowsNotificationsOptIn
    {
        get => _current.EnableWindowsNotificationsOptIn;
        set => MutateSettings(s => s with { EnableWindowsNotificationsOptIn = value });
    }

    public bool EnableLocalIpcOptIn
    {
        get => _current.EnableLocalIpcOptIn;
        set => MutateSettings(s => s with { EnableLocalIpcOptIn = value });
    }

    // File Shelf
    public bool DefaultCopyToTempShelf
    {
        get => _current.FileShelf.DefaultCopyToTempShelf;
        set => MutateSettings(s => s with
        {
            FileShelf = s.FileShelf with { DefaultCopyToTempShelf = value }
        });
    }

    public int TempShelfMaxMegabytes
    {
        get => _current.FileShelf.TempShelfMaxMegabytes;
        set => MutateSettings(s => s with
        {
            FileShelf = s.FileShelf with { TempShelfMaxMegabytes = Math.Clamp(value, 32, 4096) }
        });
    }

    public int TempShelfTtlHours
    {
        get => _current.FileShelf.TempShelfTtlHours;
        set => MutateSettings(s => s with
        {
            FileShelf = s.FileShelf with { TempShelfTtlHours = Math.Clamp(value, 1, 720) }
        });
    }

    public bool ClearTempShelfOnExit
    {
        get => _current.FileShelf.ClearTempShelfOnExit;
        set => MutateSettings(s => s with
        {
            FileShelf = s.FileShelf with { ClearTempShelfOnExit = value }
        });
    }

    // Clipboard
    public bool ClipboardEnabled
    {
        get => _current.Clipboard.Enabled;
        set => MutateSettings(s => s with
        {
            Clipboard = s.Clipboard with { Enabled = value }
        });
    }

    public bool ClipboardPersistToDiskOptIn
    {
        get => _current.Clipboard.PersistToDiskOptIn;
        set => MutateSettings(s => s with
        {
            Clipboard = s.Clipboard with { PersistToDiskOptIn = value }
        });
    }

    public int ClipboardMaxItems
    {
        get => _current.Clipboard.MaxItems;
        set => MutateSettings(s => s with
        {
            Clipboard = s.Clipboard with { MaxItems = Math.Clamp(value, 10, 500) }
        });
    }

    public int ClipboardAutoExpireMinutes
    {
        get => _current.Clipboard.AutoExpireMinutes;
        set => MutateSettings(s => s with
        {
            Clipboard = s.Clipboard with { AutoExpireMinutes = Math.Clamp(value, 5, 1440) }
        });
    }

    public bool ClipboardIncognitoPaused
    {
        get => _current.Clipboard.IncognitoPaused;
        set => MutateSettings(s => s with
        {
            Clipboard = s.Clipboard with { IncognitoPaused = value }
        });
    }

    public string ClipboardExcludedProcessesText
    {
        get => string.Join(", ", _current.Clipboard.ExcludedProcesses);
        set
        {
            List<string> parsed = (value ?? string.Empty)
                .Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            MutateSettings(s => s with
            {
                Clipboard = s.Clipboard with { ExcludedProcesses = parsed }
            });
        }
    }

    // =========================================================================
    // 6. PRIVACIDAD Y RED
    // =========================================================================

    public bool StrictOfflineMode
    {
        get => _current.Privacy.StrictOfflineMode;
        set
        {
            MutateSettings(s => s with
            {
                Privacy = s.Privacy with { StrictOfflineMode = value }
            });
            OnPropertyChanged(nameof(NetworkModeBadge));
            OnPropertyChanged(nameof(AreOutboundOptInsEditable));
        }
    }

    public bool AreOutboundOptInsEditable => !StrictOfflineMode;

    public bool EnableSyncedLyricsOptIn
    {
        get => _current.Privacy.EnableSyncedLyricsOptIn;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { EnableSyncedLyricsOptIn = value }
        });
    }

    public string LyricsBaseUrl
    {
        get => _current.Privacy.LyricsBaseUrl;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { LyricsBaseUrl = string.IsNullOrWhiteSpace(value) ? "https://lrclib.net" : value.Trim() }
        });
    }

    public bool EnableWeatherOptIn
    {
        get => _current.Privacy.EnableWeatherOptIn;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { EnableWeatherOptIn = value }
        });
    }

    public string WeatherCity
    {
        get => _current.Privacy.WeatherCity;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { WeatherCity = value?.Trim() ?? string.Empty }
        });
    }

    public string WeatherLatitudeText
    {
        get => _current.Privacy.WeatherLatitude?.ToString("0.00", CultureInfo.InvariantCulture) ?? string.Empty;
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                MutateSettings(s => s with { Privacy = s.Privacy with { WeatherLatitude = null } });
                return;
            }

            if (TryParseCoordinate(value, -90.0, 90.0, out double parsed))
            {
                double rounded = Math.Round(parsed, 2);
                MutateSettings(s => s with { Privacy = s.Privacy with { WeatherLatitude = rounded } });
            }
        }
    }

    public string WeatherLongitudeText
    {
        get => _current.Privacy.WeatherLongitude?.ToString("0.00", CultureInfo.InvariantCulture) ?? string.Empty;
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                MutateSettings(s => s with { Privacy = s.Privacy with { WeatherLongitude = null } });
                return;
            }

            if (TryParseCoordinate(value, -180.0, 180.0, out double parsed))
            {
                double rounded = Math.Round(parsed, 2);
                MutateSettings(s => s with { Privacy = s.Privacy with { WeatherLongitude = rounded } });
            }
        }
    }

    public bool EnableCurrencyRatesOptIn
    {
        get => _current.Privacy.EnableCurrencyRatesOptIn;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { EnableCurrencyRatesOptIn = value }
        });
    }

    public bool EnableUpdateCheckOptIn
    {
        get => _current.Privacy.EnableUpdateCheckOptIn;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { EnableUpdateCheckOptIn = value }
        });
    }

    public bool EnableLocalAiOptIn
    {
        get => _current.Privacy.EnableLocalAiOptIn;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { EnableLocalAiOptIn = value }
        });
    }

    public string LocalAiEndpoint
    {
        get => _current.Privacy.LocalAiEndpoint;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { LocalAiEndpoint = string.IsNullOrWhiteSpace(value) ? "http://127.0.0.1:11434" : value.Trim() }
        });
    }

    public string LocalAiModel
    {
        get => _current.Privacy.LocalAiModel;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { LocalAiModel = string.IsNullOrWhiteSpace(value) ? "llama3.2" : value.Trim() }
        });
    }

    public bool EnableRemoteAiByokOptIn
    {
        get => _current.Privacy.EnableRemoteAiByokOptIn;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { EnableRemoteAiByokOptIn = value }
        });
    }

    public string RemoteAiEndpoint
    {
        get => _current.Privacy.RemoteAiEndpoint;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { RemoteAiEndpoint = value?.Trim() ?? string.Empty }
        });
    }

    public string RemoteAiModel
    {
        get => _current.Privacy.RemoteAiModel;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { RemoteAiModel = value?.Trim() ?? string.Empty }
        });
    }

    public bool ExcludeFromScreenCapture
    {
        get => _current.Privacy.ExcludeFromScreenCapture;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { ExcludeFromScreenCapture = value }
        });
    }

    public bool MaskNotificationSensitiveContent
    {
        get => _current.Privacy.MaskNotificationSensitiveContent;
        set => MutateSettings(s => s with
        {
            Privacy = s.Privacy with { MaskNotificationSensitiveContent = value }
        });
    }

    // =========================================================================
    // 7. ATAJOS GLOBALES (RegisterHotKey)
    // =========================================================================

    public string HotkeyToggleExpanded
    {
        get => _current.Hotkeys.ToggleExpanded;
        set => MutateSettings(s => s with { Hotkeys = s.Hotkeys with { ToggleExpanded = NormalizeHotkey(value, "Win+Alt+N") } });
    }

    public string HotkeyOpenMediaTab
    {
        get => _current.Hotkeys.OpenMediaTab;
        set => MutateSettings(s => s with { Hotkeys = s.Hotkeys with { OpenMediaTab = NormalizeHotkey(value, "Win+Alt+M") } });
    }

    public string HotkeyOpenShelfTab
    {
        get => _current.Hotkeys.OpenShelfTab;
        set => MutateSettings(s => s with { Hotkeys = s.Hotkeys with { OpenShelfTab = NormalizeHotkey(value, "Win+Alt+F") } });
    }

    public string HotkeyTogglePin
    {
        get => _current.Hotkeys.TogglePin;
        set => MutateSettings(s => s with { Hotkeys = s.Hotkeys with { TogglePin = NormalizeHotkey(value, "Win+Alt+P") } });
    }

    public string HotkeyTriggerSmartOcr
    {
        get => _current.Hotkeys.TriggerSmartOcr;
        set => MutateSettings(s => s with { Hotkeys = s.Hotkeys with { TriggerSmartOcr = NormalizeHotkey(value, "Ctrl+Alt+T") } });
    }

    public string HotkeyTriggerQuickAi
    {
        get => _current.Hotkeys.TriggerQuickAi;
        set => MutateSettings(s => s with { Hotkeys = s.Hotkeys with { TriggerQuickAi = NormalizeHotkey(value, "Ctrl+Alt+Space") } });
    }

    // =========================================================================
    // PUBLIC ASYNC ACTIONS (DPAPI, Profiles, Transparency Log, Plugins, Reset)
    // =========================================================================

    public async Task SaveRemoteAiApiKeyAsync(string plaintextApiKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(plaintextApiKey))
        {
            SetStatus("Introduce una clave API válida antes de guardar.", isError: true);
            return;
        }

        try
        {
            await _secretStore.SaveSecretAsync(RemoteAiApiKeySecretName, plaintextApiKey.Trim(), cancellationToken);
            HasSavedRemoteAiApiKey = true;
            RemoteAiApiKeyStatus = "Clave guardada y cifrada con Windows DPAPI (CurrentUser). Nunca se escribe en settings.json.";
            SetStatus("API Key BYOK guardada en el almacén cifrado DPAPI.", isError: false);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to store BYOK API key in DPAPI secret store.");
            SetStatus($"No se pudo guardar la clave en DPAPI: {ex.Message}", isError: true);
        }
    }

    public async Task DeleteRemoteAiApiKeyAsync()
    {
        try
        {
            await _secretStore.DeleteSecretAsync(RemoteAiApiKeySecretName);
            HasSavedRemoteAiApiKey = false;
            RemoteAiApiKeyStatus = "Sin clave guardada en Windows DPAPI.";
            SetStatus("API Key BYOK eliminada del almacén cifrado DPAPI.", isError: false);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to delete BYOK API key from DPAPI secret store.");
            SetStatus($"No se pudo eliminar la clave: {ex.Message}", isError: true);
        }
    }

    public async Task ExportProfileAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        try
        {
            await _settingsStore.ExportProfileAsync(destinationPath, cancellationToken);
            SetStatus($"Perfil exportado correctamente a {Path.GetFileName(destinationPath)} (sin secretos DPAPI).", isError: false);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to export settings profile.");
            SetStatus($"Error al exportar el perfil: {ex.Message}", isError: true);
        }
    }

    public async Task ImportProfileAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        try
        {
            await _settingsStore.ImportProfileAsync(sourcePath, cancellationToken);
            SyncFromStore(_settingsStore.Current);
            SetStatus($"Perfil importado correctamente desde {Path.GetFileName(sourcePath)}.", isError: false);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to import settings profile.");
            SetStatus($"Error al importar el perfil: {ex.Message}", isError: true);
        }
    }

    public async Task ResetToDefaultsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await _settingsStore.ResetToDefaultsAsync(cancellationToken);
            await _autoStartService.SetEnabledAsync(false, cancellationToken);
            SyncFromStore(_settingsStore.Current);
            SetStatus("Configuración restaurada a los valores predeterminados seguros (Offline Estricto).", isError: false);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to reset settings to defaults.");
            SetStatus($"Error al restaurar la configuración: {ex.Message}", isError: true);
        }
    }

    public async Task ExportAuditLogAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        try
        {
            IReadOnlyList<NetworkAuditEntry> snapshot = _networkPolicyGateway.GetAuditLogSnapshot();
            string json = JsonSerializer.Serialize(snapshot, ExportJsonOptions);
            await File.WriteAllTextAsync(destinationPath, json, cancellationToken);
            SetStatus($"Registro de transparencia exportado ({snapshot.Count} eventos) a {Path.GetFileName(destinationPath)}.", isError: false);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to export network audit log.");
            SetStatus($"Error al exportar el registro de red: {ex.Message}", isError: true);
        }
    }

    public void ClearAuditLog()
    {
        _networkPolicyGateway.ClearAuditLog();
        RunOnUiThread(() =>
        {
            NetworkAuditEntries.Clear();
            OnPropertyChanged(nameof(AuditLogCount));
        });
        SetStatus("Registro local de conexiones vaciado.", isError: false);
    }

    public async Task ClearAllLocalDataAsync()
    {
        try
        {
            if (_onClearAllData is not null)
            {
                await _onClearAllData();
            }

            await _secretStore.ClearAllSecretsAsync();
            _networkPolicyGateway.ClearAuditLog();
            await _autoStartService.SetEnabledAsync(false);
            await _settingsStore.ResetToDefaultsAsync();

            RunOnUiThread(() =>
            {
                NetworkAuditEntries.Clear();
                OnPropertyChanged(nameof(AuditLogCount));
            });

            HasSavedRemoteAiApiKey = false;
            RemoteAiApiKeyStatus = "Sin clave guardada en Windows DPAPI.";
            SyncFromStore(_settingsStore.Current);
            SetStatus("Todos los datos locales, secretos DPAPI, registros y preferencias han sido borrados.", isError: false);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to clear all local data.");
            SetStatus($"Error al borrar los datos locales: {ex.Message}", isError: true);
        }
    }

    public async Task<bool> VerifyPackageChecksumAsync(string filePath, string expectedSha256Hex, CancellationToken cancellationToken = default)
    {
        ChecksumFilePath = filePath;
        ChecksumExpectedHex = expectedSha256Hex;
        return await VerifyConfiguredChecksumInternalAsync(cancellationToken);
    }

    public void RefreshMonitors()
    {
        IReadOnlyList<MonitorDescriptor> monitors = _windowInteropService.EnumerateMonitors();
        RunOnUiThread(() =>
        {
            AvailableMonitors.Clear();
            foreach (MonitorDescriptor monitor in monitors)
            {
                string primaryTag = monitor.IsPrimary ? " (Principal)" : string.Empty;
                int scalePercent = (int)Math.Round(monitor.ScaleFactor * 100);
                string label = $"{monitor.FriendlyName}{primaryTag} — {monitor.PhysicalWidth}×{monitor.PhysicalHeight} @ {scalePercent}% [{monitor.DeviceId}]";
                AvailableMonitors.Add(new MonitorItemViewModel(
                    monitor.DeviceId,
                    label,
                    monitor.IsPrimary,
                    monitor.PhysicalWidth,
                    monitor.PhysicalHeight,
                    monitor.ScaleFactor));
            }
        });
    }

    public async Task InstallPluginPackageAsync(string packagePath)
    {
        if (string.IsNullOrWhiteSpace(packagePath) || !File.Exists(packagePath))
        {
            SetStatus(OpenNotchStrings.Pick("Archivo de plugin no encontrado.", "Plugin package file not found."), isError: true);
            return;
        }

        try
        {
            using ZipArchive archive = ZipFile.OpenRead(packagePath);
            ZipArchiveEntry? manifestEntry = archive.Entries.FirstOrDefault(e =>
                string.Equals(Path.GetFileName(e.FullName), "plugin.json", StringComparison.OrdinalIgnoreCase));

            if (manifestEntry is null)
            {
                SetStatus(OpenNotchStrings.Pick("El paquete no contiene un archivo plugin.json válido.", "Package does not contain a valid plugin.json manifest."), isError: true);
                return;
            }

            PluginManifest? manifest;
            await using (Stream ms = manifestEntry.Open())
            {
                manifest = await JsonSerializer.DeserializeAsync<PluginManifest>(ms, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }

            if (manifest is null || string.IsNullOrWhiteSpace(manifest.Id) ||
                manifest.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                manifest.Id.Contains("..", StringComparison.Ordinal))
            {
                SetStatus(OpenNotchStrings.Pick("El identificador del plugin en plugin.json no es válido.", "Invalid plugin identifier in plugin.json."), isError: true);
                return;
            }

            string targetDir = Path.GetFullPath(Path.Combine(_pluginManager.PluginsDirectory, manifest.Id));
            string rootPluginsDir = Path.GetFullPath(_pluginManager.PluginsDirectory);
            if (!targetDir.StartsWith(rootPluginsDir, StringComparison.OrdinalIgnoreCase))
            {
                SetStatus(OpenNotchStrings.Pick("Ruta de destino rechazada por seguridad.", "Destination path rejected for security."), isError: true);
                return;
            }

            Directory.CreateDirectory(targetDir);

            // Safe extraction with strict zip-slip path traversal guard
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name))
                {
                    continue;
                }

                string safeRelative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                string destPath = Path.GetFullPath(Path.Combine(targetDir, safeRelative));
                if (!destPath.StartsWith(targetDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    SetStatus(OpenNotchStrings.Pick("Paquete rechazado: intento de path traversal detectado.", "Package rejected: path traversal attempt detected."), isError: true);
                    return;
                }

                string? destParent = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(destParent))
                {
                    Directory.CreateDirectory(destParent);
                }

                entry.ExtractToFile(destPath, overwrite: true);
            }

            await _pluginManager.DiscoverAndLoadApprovedAsync();
            RefreshPluginsCollection();
            SetStatus(OpenNotchStrings.Format(
                "Plugin «{0}» instalado (desactivado por defecto). Revisa sus permisos y actívalo debajo.",
                "Plugin \"{0}\" installed (disabled by default). Review permissions and enable it below.",
                manifest.Name), isError: false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed installing plugin package.");
            SetStatus(OpenNotchStrings.Format("Error instalando paquete de plugin: {0}", "Failed installing plugin package: {0}", ex.Message), isError: true);
        }
    }

    public void RefreshAuditLog()
    {
        IReadOnlyList<NetworkAuditEntry> snapshot = _networkPolicyGateway.GetAuditLogSnapshot();
        RunOnUiThread(() =>
        {
            NetworkAuditEntries.Clear();
            for (int i = snapshot.Count - 1; i >= 0; i--)
            {
                NetworkAuditEntries.Add(new NetworkAuditEntryViewModel(snapshot[i]));
            }

            OnPropertyChanged(nameof(AuditLogCount));
        });
    }

    public OnboardingViewModel CreateOnboardingViewModel()
    {
        return new OnboardingViewModel(_settingsStore, _autoStartService);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settingsStore.Changed -= OnSettingsStoreChanged;
        _networkPolicyGateway.AuditEntryRecorded -= OnAuditEntryRecorded;
        _pluginManager.PluginsChanged -= OnPluginsChanged;
        OpenNotchStrings.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged(object? sender, string _)
    {
        RunOnUiThread(() =>
        {
            SurfaceThemeOptions = BuildSurfaceThemeOptions();
            AnchorModeOptions = BuildAnchorModeOptions();
            TabAvoidanceOptions = BuildTabAvoidanceOptions();
            MultiMonitorStrategyOptions = BuildMultiMonitorStrategyOptions();
            RefreshPluginsCollection();
            RefreshNotchPagesCollection();
            OnPropertyChanged(string.Empty);
        });
    }

    private static IReadOnlyList<OptionItem<NotchSurfaceTheme>> BuildSurfaceThemeOptions() =>
    [
        new OptionItem<NotchSurfaceTheme>(NotchSurfaceTheme.OledSolid, OpenNotchStrings.Pick("OLED Sólido", "OLED Solid"), OpenNotchStrings.Pick("Negro profundo #0A0A0C de máximo contraste y mínimo consumo.", "Pure black #0A0A0C with maximum contrast and minimum power.")),
        new OptionItem<NotchSurfaceTheme>(NotchSurfaceTheme.FrostedDark, "Frosted Dark", OpenNotchStrings.Pick("Superficie oscura translúcida con borde especular sutil.", "Translucent dark glass with a subtle specular edge.")),
        new OptionItem<NotchSurfaceTheme>(NotchSurfaceTheme.AdaptiveWindows11, OpenNotchStrings.Pick("Adaptativo Windows 11", "Adaptive Windows 11"), OpenNotchStrings.Pick("Sigue automáticamente el tema claro/oscuro y transparencia del sistema.", "Automatically follows Windows 11 light/dark theme and transparency.")),
        new OptionItem<NotchSurfaceTheme>(NotchSurfaceTheme.DynamicAccent, OpenNotchStrings.Pick("Acento Dinámico (OKLCH)", "Dynamic Accent (OKLCH)"), OpenNotchStrings.Pick("Extrae tinte acotado y acento accesible WCAG AA desde la carátula activa.", "Extracts bounded tint and WCAG AA accent from active album art."))
    ];

    private static IReadOnlyList<OptionItem<NotchAnchorMode>> BuildAnchorModeOptions() =>
    [
        new OptionItem<NotchAnchorMode>(NotchAnchorMode.DockedNotch, OpenNotchStrings.Pick("Docked (Anclado al borde)", "Docked (Top edge)"), OpenNotchStrings.Pick("Integrado en el borde superior con orejas cóncavas suaves.", "Integrated into the top screen edge with smooth concave ears.")),
        new OptionItem<NotchAnchorMode>(NotchAnchorMode.FloatingPill, OpenNotchStrings.Pick("Floating (Píldora flotante)", "Floating (Detached pill)"), OpenNotchStrings.Pick("Píldora flotante despegada del borde superior con margen configurable.", "Floating pill detached from the top edge with configurable margin.")),
        new OptionItem<NotchAnchorMode>(NotchAnchorMode.MinimalPill, OpenNotchStrings.Pick("Barra superior mínima (Solo línea fina)", "Minimal Top Bar (Thin line)"), OpenNotchStrings.Pick("Muestra únicamente una barra delgada en el borde superior en reposo y se despliega al acercar el cursor o hacer clic.", "Shows only a slim top-edge bar at rest and expands on hover or click."))
    ];

    private static IReadOnlyList<OptionItem<TabAvoidanceMode>> BuildTabAvoidanceOptions() =>
    [
        new OptionItem<TabAvoidanceMode>(TabAvoidanceMode.Off, OpenNotchStrings.Pick("Desactivado", "Off"), OpenNotchStrings.Pick("Mantiene el tamaño normal incluso con navegadores maximizados.", "Keeps normal size even with maximized browsers.")),
        new OptionItem<TabAvoidanceMode>(TabAvoidanceMode.AutoMinimal, OpenNotchStrings.Pick("Auto-Minimal (Recomendado)", "Auto-Minimal (Recommended)"), OpenNotchStrings.Pick("Reduce automáticamente a modo Minimal al detectar un navegador maximizado.", "Automatically shrinks to Minimal mode over maximized browsers.")),
        new OptionItem<TabAvoidanceMode>(TabAvoidanceMode.SmartOffset, OpenNotchStrings.Pick("Desplazamiento inteligente", "Smart Offset"), OpenNotchStrings.Pick("Aplica desplazamiento lateral para evitar la barra de pestañas.", "Shifts laterally to avoid the browser tab strip.")),
        new OptionItem<TabAvoidanceMode>(TabAvoidanceMode.ClickThroughPassive, OpenNotchStrings.Pick("Click-Through pasivo", "Passive Click-Through"), OpenNotchStrings.Pick("Deja pasar los clics a las pestañas del navegador debajo del Notch.", "Passes clicks through to browser tabs behind the Notch."))
    ];

    private static IReadOnlyList<OptionItem<MultiMonitorStrategy>> BuildMultiMonitorStrategyOptions() =>
    [
        new OptionItem<MultiMonitorStrategy>(MultiMonitorStrategy.PrimaryOnly, OpenNotchStrings.Pick("Solo monitor principal", "Primary monitor only"), OpenNotchStrings.Pick("Muestra Open Notch únicamente en el monitor principal de Windows.", "Displays Open Notch only on your primary Windows monitor.")),
        new OptionItem<MultiMonitorStrategy>(MultiMonitorStrategy.PinnedMonitor, OpenNotchStrings.Pick("Monitor fijado (DeviceId)", "Pinned monitor (DeviceId)"), OpenNotchStrings.Pick("Ancla Open Notch a un monitor específico seleccionado debajo.", "Anchors Open Notch to the specific monitor chosen below.")),
        new OptionItem<MultiMonitorStrategy>(MultiMonitorStrategy.FollowCursor, OpenNotchStrings.Pick("Seguir al cursor", "Follow cursor"), OpenNotchStrings.Pick("Mueve el Notch al monitor donde se encuentra el puntero.", "Moves the Notch to whichever monitor holds the mouse pointer.")),
        new OptionItem<MultiMonitorStrategy>(MultiMonitorStrategy.PerMonitorIndependent, OpenNotchStrings.Pick("Independiente por monitor", "Independent per monitor"), OpenNotchStrings.Pick("Mantiene una superficie independiente en cada monitor activo.", "Maintains an independent Notch surface on every active monitor."))
    ];

    // =========================================================================
    // PRIVATE HELPERS
    // =========================================================================

    private async Task RefreshSecretStateAsync()
    {
        try
        {
            string? existing = await _secretStore.ReadSecretAsync(RemoteAiApiKeySecretName);
            bool hasKey = !string.IsNullOrWhiteSpace(existing);
            RunOnUiThread(() =>
            {
                HasSavedRemoteAiApiKey = hasKey;
                RemoteAiApiKeyStatus = hasKey
                    ? "Clave guardada y cifrada con Windows DPAPI (CurrentUser). Nunca se escribe en settings.json."
                    : "Sin clave guardada en Windows DPAPI.";
            });
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Unable to inspect DPAPI secret store status.");
            RunOnUiThread(() =>
            {
                HasSavedRemoteAiApiKey = false;
                RemoteAiApiKeyStatus = "No se pudo verificar el almacén DPAPI.";
            });
        }
    }

    private async Task SetAutoStartAsync(bool enabled)
    {
        try
        {
            bool applied = await _autoStartService.SetEnabledAsync(enabled);
            bool actualState = applied ? enabled : _autoStartService.IsEnabled;
            MutateSettings(s => s with { StartWithWindows = actualState });

            if (!applied)
            {
                SetStatus("Windows no permitió cambiar el inicio automático. Comprueba los permisos de inicio.", isError: true);
            }
            else
            {
                SetStatus(actualState
                    ? "Inicio automático con Windows activado."
                    : "Inicio automático con Windows desactivado.", isError: false);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to update Windows auto-start state.");
            SetStatus($"Error al actualizar inicio automático: {ex.Message}", isError: true);
            OnPropertyChanged(nameof(StartWithWindows));
        }
    }

    private async Task VerifyNotificationsAsync()
    {
        bool started = await _notificationProvider.TryStartAsync();
        NotificationsSupported = _notificationProvider.IsSupportedInCurrentPackaging;
        NotificationStatusMessage = _notificationProvider.StatusMessage;
        OnPropertyChanged(nameof(NotificationPackagingBadge));

        SetStatus(started
            ? "Listener de notificaciones de Windows activo."
            : $"Notificaciones no activas: {NotificationStatusMessage}", isError: !started);
    }

    private async Task RelaunchOnboardingAsync()
    {
        await _settingsStore.UpdateAsync(s => s with { OnboardingCompleted = false });
        if (_onRelaunchOnboarding is not null)
        {
            _onRelaunchOnboarding();
        }
        else
        {
            RelaunchOnboardingRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task ResetHotkeysAsync()
    {
        await _settingsStore.UpdateAsync(s => s with { Hotkeys = new HotkeySettings() });
        SyncFromStore(_settingsStore.Current);
        SetStatus("Atajos globales restaurados a los valores predeterminados.", isError: false);
    }

    private async Task RefreshPluginsAsync()
    {
        await _pluginManager.DiscoverAndLoadApprovedAsync();
        RefreshPluginsCollection();
        SetStatus($"Escaneo de plugins completado ({DiscoveredPlugins.Count} encontrados).", isError: false);
    }

    private void RefreshPluginsCollection()
    {
        IReadOnlyList<LoadedPluginInfo> discovered = _pluginManager.DiscoveredPlugins;
        RunOnUiThread(() =>
        {
            DiscoveredPlugins.Clear();
            foreach (LoadedPluginInfo info in discovered)
            {
                DiscoveredPlugins.Add(new PluginItemViewModel(info, TogglePluginAsync));
            }

            OnPropertyChanged(nameof(HasDiscoveredPlugins));
        });
    }

    private async Task TogglePluginAsync(PluginItemViewModel item, bool enable)
    {
        item.IsBusy = true;
        try
        {
            if (enable)
            {
                bool ok = await _pluginManager.EnablePluginAsync(item.Id);
                if (!ok)
                {
                    item.SetEnabledSilently(false);
                    SetStatus($"No se pudo activar el plugin '{item.Name}'. Revisa el manifiesto o advertencias.", isError: true);
                }
                else
                {
                    SetStatus($"Plugin '{item.Name}' activado en AssemblyLoadContext aislado.", isError: false);
                }
            }
            else
            {
                await _pluginManager.DisablePluginAsync(item.Id);
                SetStatus($"Plugin '{item.Name}' desactivado.", isError: false);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed toggling plugin {PluginId}.", item.Id);
            item.SetEnabledSilently(!enable);
            SetStatus($"Error cambiando el estado del plugin '{item.Name}': {ex.Message}", isError: true);
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    private async Task VerifyConfiguredChecksumAsync()
    {
        await VerifyConfiguredChecksumInternalAsync(CancellationToken.None);
    }

    private async Task<bool> VerifyConfiguredChecksumInternalAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(ChecksumFilePath) || !File.Exists(ChecksumFilePath))
        {
            ChecksumVerificationSucceeded = false;
            ChecksumVerificationResult = "El archivo seleccionado no existe.";
            SetStatus(ChecksumVerificationResult, isError: true);
            return false;
        }

        if (string.IsNullOrWhiteSpace(ChecksumExpectedHex))
        {
            ChecksumVerificationSucceeded = false;
            ChecksumVerificationResult = "Introduce el hash SHA-256 esperado (64 caracteres hex).";
            SetStatus(ChecksumVerificationResult, isError: true);
            return false;
        }

        bool valid = await _pluginManager.VerifyPackageChecksumAsync(
            ChecksumFilePath.Trim(),
            ChecksumExpectedHex.Trim(),
            cancellationToken);

        ChecksumVerificationSucceeded = valid;
        ChecksumVerificationResult = valid
            ? $"SHA-256 verificado correctamente para {Path.GetFileName(ChecksumFilePath)}."
            : $"¡ALERTA! El hash SHA-256 de {Path.GetFileName(ChecksumFilePath)} NO coincide con el valor esperado.";

        SetStatus(ChecksumVerificationResult, isError: !valid);
        return valid;
    }

    private void OpenPluginsFolder()
    {
        try
        {
            string dir = _pluginManager.PluginsDirectory;
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = dir,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed opening plugins directory.");
            SetStatus($"No se pudo abrir la carpeta de plugins: {ex.Message}", isError: true);
        }
    }

    public void MoveNotchPage(int oldIndex, int newIndex)
    {
        if (oldIndex < 0 || oldIndex >= NotchPages.Count ||
            newIndex < 0 || newIndex >= NotchPages.Count ||
            oldIndex == newIndex)
        {
            return;
        }

        NotchPages.Move(oldIndex, newIndex);
        RenumberNotchPages();
        PersistNotchPageOrderFromCollection();
    }

    public void MoveNotchPageByDelta(NotchPageOrderItemViewModel? item, int delta)
    {
        if (item is null)
        {
            return;
        }

        int currentIndex = NotchPages.IndexOf(item);
        if (currentIndex < 0)
        {
            return;
        }

        int targetIndex = Math.Clamp(currentIndex + delta, 0, NotchPages.Count - 1);
        MoveNotchPage(currentIndex, targetIndex);
    }

    private void ResetNotchPageOrder()
    {
        List<NotchPanelTab> defaultTabs = [.. NotchPageKeys.DefaultBuiltInOrder];
        MutateSettings(s => s with
        {
            EnabledTabs = defaultTabs,
            NotchPageOrder = []
        });
        RefreshNotchPagesCollection();
        SetStatus("Orden predeterminado de ventanas del Notch restablecido.", isError: false);
    }

    private void RefreshNotchPagesCollection()
    {
        RunOnUiThread(() =>
        {
            HashSet<NotchPanelTab> enabledBuiltIn = _current.EnabledTabs.Count > 0
                ? [.. _current.EnabledTabs]
                : [.. NotchPageKeys.DefaultBuiltInOrder];

            var candidates = new Dictionary<string, (string Title, string Glyph, bool IsPlugin, NotchPanelTab? Tab, bool IsEnabled)>(StringComparer.OrdinalIgnoreCase);
            var fallbackOrder = new List<string>();

            // 1. Add enabled tabs in current order first, then any disabled built-in tabs so the user can re-enable or reorder all 8
            foreach (NotchPanelTab tab in _current.EnabledTabs)
            {
                string key = NotchPageKeys.ForBuiltIn(tab);
                if (!candidates.ContainsKey(key))
                {
                    (string glyph, string title) = NotchPageKeys.GetBuiltInMetadata(tab);
                    candidates[key] = (title, glyph, false, tab, enabledBuiltIn.Contains(tab));
                    fallbackOrder.Add(key);
                }
            }

            foreach (NotchPanelTab tab in NotchPageKeys.DefaultBuiltInOrder)
            {
                string key = NotchPageKeys.ForBuiltIn(tab);
                if (!candidates.ContainsKey(key))
                {
                    (string glyph, string title) = NotchPageKeys.GetBuiltInMetadata(tab);
                    candidates[key] = (title, glyph, false, tab, enabledBuiltIn.Contains(tab));
                    fallbackOrder.Add(key);
                }
            }

            // 2. Add active standalone third-party plugin windows (EmbedInPreferredTab == false)
            foreach (IDeclarativePluginWidget pluginWidget in _pluginManager.ActivePluginWidgets)
            {
                IWidgetDescriptor desc = pluginWidget.Descriptor;
                if (desc.SupportedRegions.Contains(WidgetRegion.ExpandedPanel) && !desc.EmbedInPreferredTab)
                {
                    string key = NotchPageKeys.ForPluginWidget(desc.WidgetId);
                    if (!candidates.ContainsKey(key))
                    {
                        string title = string.IsNullOrWhiteSpace(desc.DisplayName) ? desc.WidgetId : desc.DisplayName;
                        string glyph = string.IsNullOrWhiteSpace(desc.TabIconGlyph) ? "\uEA86" : desc.TabIconGlyph;
                        candidates[key] = (title, glyph, true, null, true);
                        fallbackOrder.Add(key);
                    }
                }
            }

            var orderedKeys = new List<string>(candidates.Count);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (_current.NotchPageOrder is { Count: > 0 })
            {
                foreach (string key in _current.NotchPageOrder)
                {
                    if (candidates.ContainsKey(key) && seen.Add(key))
                    {
                        orderedKeys.Add(key);
                    }
                }
            }

            foreach (string key in fallbackOrder)
            {
                if (seen.Add(key))
                {
                    orderedKeys.Add(key);
                }
            }

            NotchPages.Clear();
            for (int i = 0; i < orderedKeys.Count; i++)
            {
                string key = orderedKeys[i];
                var meta = candidates[key];
                NotchPages.Add(new NotchPageOrderItemViewModel(
                    pageKey: key,
                    title: meta.Title,
                    iconGlyph: meta.Glyph,
                    isPlugin: meta.IsPlugin,
                    builtInTab: meta.Tab,
                    isEnabled: meta.IsEnabled,
                    positionNumber: i + 1,
                    onVisibilityChanged: OnNotchPageItemVisibilityChanged));
            }
        });
    }

    private void OnNotchPageItemVisibilityChanged(NotchPageOrderItemViewModel item, bool isEnabled)
    {
        if (item.BuiltInTab is null)
        {
            return;
        }

        if (!isEnabled && NotchPages.Count(p => !p.IsPlugin && p.IsEnabled) == 0)
        {
            item.SetEnabledSilently(true);
            SetStatus("Debe permanecer habilitada al menos una ventana integrada en el Notch.", isError: true);
            return;
        }

        PersistNotchPageOrderFromCollection();
    }

    private void RenumberNotchPages()
    {
        for (int i = 0; i < NotchPages.Count; i++)
        {
            NotchPages[i].PositionNumber = i + 1;
        }
    }

    private void PersistNotchPageOrderFromCollection()
    {
        List<string> pageOrder = NotchPages.Select(p => p.PageKey).ToList();
        List<NotchPanelTab> enabledTabs = NotchPages
            .Where(p => !p.IsPlugin && p.IsEnabled && p.BuiltInTab.HasValue)
            .Select(p => p.BuiltInTab!.Value)
            .ToList();

        if (enabledTabs.Count == 0)
        {
            enabledTabs.Add(NotchPanelTab.Media);
        }

        MutateSettings(s => s with
        {
            NotchPageOrder = pageOrder,
            EnabledTabs = enabledTabs
        });
        OnPropertyChanged(nameof(IsMediaTabEnabled));
        OnPropertyChanged(nameof(IsShelfTabEnabled));
        OnPropertyChanged(nameof(IsTodayTabEnabled));
        OnPropertyChanged(nameof(IsSystemTabEnabled));
        OnPropertyChanged(nameof(IsUtilitiesTabEnabled));
    }

    private void SetTabEnabled(NotchPanelTab tab, bool enabled)
    {
        List<NotchPanelTab> updated = [.. _current.EnabledTabs];
        if (enabled && !updated.Contains(tab))
        {
            updated.Add(tab);
        }
        else if (!enabled)
        {
            updated.Remove(tab);
        }

        // Guarantee at least one tab remains enabled
        if (updated.Count == 0)
        {
            SetStatus("Debe permanecer habilitada al menos una pestaña en el Notch.", isError: true);
            OnPropertyChanged(string.Empty);
            return;
        }

        // Preserve user's custom drag-and-drop order when available
        if (_current.NotchPageOrder is { Count: > 0 })
        {
            updated = updated
                .OrderBy(t =>
                {
                    int idx = _current.NotchPageOrder.FindIndex(k =>
                        string.Equals(k, NotchPageKeys.ForBuiltIn(t), StringComparison.OrdinalIgnoreCase));
                    return idx >= 0 ? idx : int.MaxValue;
                })
                .ToList();
        }

        MutateSettings(s => s with { EnabledTabs = updated });
        RefreshNotchPagesCollection();
    }

    private void MutateSettings(Func<AppSettings, AppSettings> mutator, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (_isSyncingFromStore)
        {
            return;
        }

        _current = mutator(_current);
        OnPropertyChanged(propertyName);
        _ = PersistMutationAsync(mutator);
    }

    private void MutateSettingsDebounced(Func<AppSettings, AppSettings> mutator, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (_isSyncingFromStore)
        {
            return;
        }

        _current = mutator(_current);
        OnPropertyChanged(propertyName);

        AppSettings snapshot = _current;
        _sliderDebounceCts?.Cancel();
        _sliderDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _sliderDebounceCts = cts;

        _ = PersistDebouncedSnapshotAsync(snapshot, cts.Token);
    }

    private async Task PersistDebouncedSnapshotAsync(AppSettings snapshot, CancellationToken ct)
    {
        try
        {
            await Task.Delay(90, ct);
            await PersistMutationAsync(_ => snapshot);
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer slider position
        }
    }

    private async Task PersistMutationAsync(Func<AppSettings, AppSettings> mutator)
    {
        Interlocked.Increment(ref _inFlightMutations);
        try
        {
            await _settingsStore.UpdateAsync(mutator);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed persisting settings update.");
            RunOnUiThread(() => SetStatus($"Error guardando cambios en settings.json: {ex.Message}", isError: true));
        }
        finally
        {
            Interlocked.Decrement(ref _inFlightMutations);
        }
    }

    private void OnSettingsStoreChanged(object? sender, AppSettings updated)
    {
        if (Volatile.Read(ref _inFlightMutations) > 0)
        {
            return;
        }

        RunOnUiThread(() => SyncFromStore(updated));
    }

    private void SyncFromStore(AppSettings updated)
    {
        _isSyncingFromStore = true;
        try
        {
            _current = updated;
            RefreshNotchPagesCollection();
            OnPropertyChanged(string.Empty);
        }
        finally
        {
            _isSyncingFromStore = false;
        }
    }

    private void OnAuditEntryRecorded(object? sender, NetworkAuditEntry entry)
    {
        RunOnUiThread(() =>
        {
            NetworkAuditEntries.Insert(0, new NetworkAuditEntryViewModel(entry));
            while (NetworkAuditEntries.Count > 500)
            {
                NetworkAuditEntries.RemoveAt(NetworkAuditEntries.Count - 1);
            }

            OnPropertyChanged(nameof(AuditLogCount));
        });
    }

    private void OnPluginsChanged(object? sender, EventArgs e)
    {
        RefreshPluginsCollection();
        RefreshNotchPagesCollection();
    }

    private void HandleCommandError(Exception ex)
    {
        _logger?.LogError(ex, "Settings command failed.");
        RunOnUiThread(() => SetStatus($"Error: {ex.Message}", isError: true));
    }

    private void SetStatus(string message, bool isError)
    {
        RunOnUiThread(() =>
        {
            IsStatusError = isError;
            StatusMessage = message;
        });
    }

    private void RunOnUiThread(Action action)
    {
        if (_dispatcher is null || _dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            _dispatcher.BeginInvoke(action);
        }
    }

    private static bool TryParseCoordinate(string? input, double min, double max, out double value)
    {
        value = 0.0;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string normalized = input.Trim().Replace(',', '.');
        if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
        {
            return false;
        }

        if (double.IsNaN(parsed) || double.IsInfinity(parsed))
        {
            return false;
        }

        value = Math.Clamp(parsed, min, max);
        return true;
    }

    private static string NormalizeHotkey(string? gesture, string fallback)
    {
        return string.IsNullOrWhiteSpace(gesture) ? fallback : gesture.Trim();
    }
}
