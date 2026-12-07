// SPDX-License-Identifier: MPL-2.0
using OpenNotch.PluginSdk;

namespace OpenNotch.Core;

public sealed record VolumeChangedEvent(float VolumeScalar, bool IsMuted);
public sealed record BrightnessChangedEvent(nint HMonitor, int Percentage);
public sealed record PowerStatusChangedEvent(PowerStatusSnapshot Status);
public sealed record BluetoothBatteryEvent(BluetoothDeviceBatteryInfo Device);
public sealed record NetworkStatusChangedEvent(NetworkStatusSnapshot Status);
public sealed record LockKeyStateChangedEvent(HudKind KeyKind, bool IsOn);
public sealed record KeyboardLayoutChangedEvent(string LayoutTag);
public sealed record MediaTrackChangedEvent(MediaPlaybackSnapshot? Snapshot);
public sealed record LyricsUpdatedEvent(SyncedLyrics? Lyrics);
public sealed record SystemNotificationReceivedEvent(SystemNotificationItem Notification);
public sealed record FullscreenStateChangedEvent(string MonitorId, bool IsFullscreen);
public sealed record ExplorerRestartedEvent(DateTimeOffset TimestampUtc);
public sealed record DisplayTopologyChangedEvent(IReadOnlyList<MonitorDescriptor> Monitors);
public sealed record SessionLockChangedEvent(bool IsLocked);
public sealed record LocalCliNotifyEvent(string Title, string Body, int DwellMs = 3000);
public sealed record NotchLayoutPreferenceChangedEvent(NotchPanelTab Tab, bool IsLyricsExpanded);
public sealed record LumenQuickActionEvent(string ActionId);
public sealed record WeatherUpdatedEvent(WeatherSnapshot? Snapshot);
public sealed record UtilitiesSectionRequestedEvent(string SectionName);
