// SPDX-License-Identifier: MPL-2.0
using OpenNotch.PluginSdk;

namespace OpenNotch.Core;

public sealed record MonitorProfile
{
    public string MonitorDeviceId { get; init; } = string.Empty;
    public bool Enabled { get; init; } = true;
    public NotchAnchorMode AnchorMode { get; init; } = NotchAnchorMode.DockedNotch;
    public double ScaleMultiplier { get; init; } = 1.0;
    public double HorizontalOffsetDip { get; init; } = 0.0;
    public double FloatingTopMarginDip { get; init; } = 8.0;
}

public sealed record PrivacyNetworkSettings
{
    /// <summary>
    /// Strict Offline-by-Default invariant (V-01): 0 outbound packets on clean install.
    /// </summary>
    public bool StrictOfflineMode { get; init; } = true;
    public bool EnableSyncedLyricsOptIn { get; init; } = false;
    public string LyricsBaseUrl { get; init; } = "https://lrclib.net";
    public bool EnableWeatherOptIn { get; init; } = false;
    public string WeatherCity { get; init; } = string.Empty;
    public double? WeatherLatitude { get; init; }
    public double? WeatherLongitude { get; init; }
    public bool EnableCurrencyRatesOptIn { get; init; } = false;
    public bool EnableUpdateCheckOptIn { get; init; } = false;
    public bool EnableLocalAiOptIn { get; init; } = false;
    public string LocalAiEndpoint { get; init; } = "http://127.0.0.1:11434";
    public string LocalAiModel { get; init; } = "llama3.2";
    public bool EnableRemoteAiByokOptIn { get; init; } = false;
    public string RemoteAiEndpoint { get; init; } = string.Empty;
    public string RemoteAiModel { get; init; } = string.Empty;
    public bool ExcludeFromScreenCapture { get; init; } = false;
    public bool MaskNotificationSensitiveContent { get; init; } = true;
}

public sealed record ClipboardSettings
{
    public bool Enabled { get; init; } = true;
    /// <summary>
    /// Volatile RAM by default; disk persistence in SQLite is strictly opt-in.
    /// </summary>
    public bool PersistToDiskOptIn { get; init; } = false;
    public int MaxItems { get; init; } = 100;
    public int AutoExpireMinutes { get; init; } = 60;
    public bool IncognitoPaused { get; init; } = false;
    public List<string> ExcludedProcesses { get; init; } =
    [
        "KeePass", "KeePassXC", "Bitwarden", "1Password", "Enpass", "ProtonPass"
    ];
}

public sealed record FileShelfSettings
{
    public bool DefaultCopyToTempShelf { get; init; } = false;
    public int TempShelfMaxMegabytes { get; init; } = 256;
    public int TempShelfTtlHours { get; init; } = 24;
    public bool ClearTempShelfOnExit { get; init; } = true;
}

public sealed record ProductivitySettings
{
    public int PomodoroFocusMinutes { get; init; } = 25;
    public int PomodoroShortBreakMinutes { get; init; } = 5;
    public int PomodoroLongBreakMinutes { get; init; } = 15;
    public int PomodoroCyclesBeforeLongBreak { get; init; } = 4;
    public bool HydrationReminderEnabled { get; init; } = false;
    public int HydrationIntervalMinutes { get; init; } = 60;
    public int HydrationDailyGoalCups { get; init; } = 8;
    public bool PrayerTimesEnabled { get; init; } = false;
    public double PrayerLatitude { get; init; } = 0.0;
    public double PrayerLongitude { get; init; } = 0.0;
    public bool PauseMediaDuringPrayer { get; init; } = false;
}

public sealed record HotkeySettings
{
    public string ToggleExpanded { get; init; } = "Ctrl+Alt+N";
    public string OpenMediaTab { get; init; } = "Ctrl+Alt+M";
    public string OpenShelfTab { get; init; } = "Ctrl+Alt+F";
    public string TogglePin { get; init; } = "Ctrl+Alt+P";
    public string TriggerSmartOcr { get; init; } = "Ctrl+Alt+T";
    public string TriggerQuickAi { get; init; } = "Ctrl+Alt+Space";
}

/// <summary>
/// Root strongly-typed local settings stored in %LocalAppData%\OpenNotch\settings.json.
/// INVARIANT: Must NEVER contain plaintext API keys, passwords, or OAuth tokens.
/// </summary>
public sealed record AppSettings
{
    public const int CurrentSchemaVersion = 2;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public string ProfileName { get; init; } = "Default";
    public bool OnboardingCompleted { get; init; } = false;
    public bool StartWithWindows { get; init; } = false;
    public string Language { get; init; } = "es-ES";

    // Notch & Appearance
    public NotchAnchorMode AnchorMode { get; init; } = NotchAnchorMode.DockedNotch;
    public NotchSurfaceTheme SurfaceTheme { get; init; } = NotchSurfaceTheme.OledSolid;
    public string? CustomAccentHex { get; init; }
    public double SurfaceOpacity { get; init; } = 0.96;
    public bool LowResourceMode { get; init; } = false;
    public double ScaleMultiplier { get; init; } = 1.0;
    public double FloatingTopMarginDip { get; init; } = 8.0;
    public double HorizontalOffsetDip { get; init; } = 0.0;
    public bool EnableStatusRing { get; init; } = false;
    public bool EnableMascotLumen { get; init; } = false;
    public bool EnableHoverExpand { get; init; } = true;
    public int HoverDwellMs { get; init; } = 140;
    public int ExitGraceMs { get; init; } = 360;
    public bool HideInFullscreen { get; init; } = true;
    public bool AllowCriticalHudOverFullscreen { get; init; } = false;
    public TabAvoidanceMode TabAvoidance { get; init; } = TabAvoidanceMode.AutoMinimal;
    public MultiMonitorStrategy MultiMonitorStrategy { get; init; } = MultiMonitorStrategy.PrimaryOnly;
    public string? PinnedMonitorId { get; init; }
    public Dictionary<string, MonitorProfile> MonitorProfiles { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    // HUD & Integrations
    public int HudDwellMs { get; init; } = 1600;
    public bool EnableVolumeHud { get; init; } = true;
    public bool EnableBrightnessHud { get; init; } = true;
    public bool EnableBatteryHud { get; init; } = true;
    public bool EnableBluetoothHud { get; init; } = true;
    public bool EnableCapsLockHud { get; init; } = true;
    public bool EnableKeyboardLayoutHud { get; init; } = true;
    public bool EnableWindowsNotificationsOptIn { get; init; } = false;
    public bool EnableLocalIpcOptIn { get; init; } = false;

    // Visible Tabs & Widgets (dedicated single-purpose notch pages)
    public List<NotchPanelTab> EnabledTabs { get; init; } =
    [
        NotchPanelTab.Media,
        NotchPanelTab.Pomodoro,
        NotchPanelTab.Water,
        NotchPanelTab.Shelf,
        NotchPanelTab.Clipboard,
        NotchPanelTab.Today,
        NotchPanelTab.Utilities,
        NotchPanelTab.System
    ];

    /// <summary>
    /// Custom user-defined ordering for all notch windows (built-in tab names and "plugin:{widgetId}" keys).
    /// When empty, defaults to <see cref="EnabledTabs"/> followed by active standalone plugin windows.
    /// </summary>
    public List<string> NotchPageOrder { get; init; } = [];
    public List<string> DisabledWidgets { get; init; } = [];
    public List<string> ApprovedPluginIds { get; init; } = [];

    // Sub-sections
    public PrivacyNetworkSettings Privacy { get; init; } = new();
    public ClipboardSettings Clipboard { get; init; } = new();
    public FileShelfSettings FileShelf { get; init; } = new();
    public ProductivitySettings Productivity { get; init; } = new();
    public HotkeySettings Hotkeys { get; init; } = new();
}

public interface ISettingsStore
{
    string SettingsDirectory { get; }
    string SettingsFilePath { get; }
    AppSettings Current { get; }
    event EventHandler<AppSettings>? Changed;

    Task LoadAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(Func<AppSettings, AppSettings> mutator, CancellationToken cancellationToken = default);
    Task ExportProfileAsync(string destinationPath, CancellationToken cancellationToken = default);
    Task ImportProfileAsync(string sourcePath, CancellationToken cancellationToken = default);
    Task ResetToDefaultsAsync(CancellationToken cancellationToken = default);
}

public interface ISecretStore
{
    Task SaveSecretAsync(string key, string plaintextValue, CancellationToken cancellationToken = default);
    Task<string?> ReadSecretAsync(string key, CancellationToken cancellationToken = default);
    Task DeleteSecretAsync(string key, CancellationToken cancellationToken = default);
    Task ClearAllSecretsAsync(CancellationToken cancellationToken = default);
}
