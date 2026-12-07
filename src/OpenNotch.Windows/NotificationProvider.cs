// SPDX-License-Identifier: MPL-2.0
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace OpenNotch.Windows;

/// <summary>
/// Windows 11 notification listener with explicit Package Identity gating and optional OTP/2FA code masking.
/// Gracefully degrades in unpackaged/portable mode without throwing exceptions.
/// </summary>
public sealed partial class NotificationProvider : INotificationProvider
{
    private const int MaxRecentNotifications = 50;

    private readonly IPackageIdentityService _packageIdentity;
    private readonly ISettingsStore _settingsStore;
    private readonly IEventBus _eventBus;
    private readonly ILogger<NotificationProvider>? _logger;
    private readonly Lock _gate = new();
    private readonly List<SystemNotificationItem> _recent = [];
    private readonly HashSet<uint> _seenIds = [];

    private UserNotificationListener? _listener;
    private volatile bool _disposed;

    public NotificationProvider(
        IPackageIdentityService packageIdentity,
        ISettingsStore settingsStore,
        IEventBus eventBus,
        ILogger<NotificationProvider>? logger = null)
    {
        _packageIdentity = packageIdentity ?? throw new ArgumentNullException(nameof(packageIdentity));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        _logger = logger;

        if (!_packageIdentity.HasPackageIdentity)
        {
            IsSupportedInCurrentPackaging = false;
            StatusMessage = "Windows notification mirroring requires MSIX or Sparse Package Identity. Running in unpackaged portable mode — notifications are disabled cleanly.";
        }
        else
        {
            IsSupportedInCurrentPackaging = true;
            StatusMessage = "Ready to request Windows Notification Listener permission.";
        }
    }

    public bool IsSupportedInCurrentPackaging { get; private set; }

    public string StatusMessage { get; private set; }

    public IReadOnlyList<SystemNotificationItem> RecentNotifications
    {
        get
        {
            lock (_gate)
            {
                return _recent.ToArray();
            }
        }
    }

    public event EventHandler<SystemNotificationItem>? NotificationReceived;

    public async Task<bool> TryStartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (!_packageIdentity.HasPackageIdentity)
        {
            IsSupportedInCurrentPackaging = false;
            StatusMessage = "Windows notification mirroring requires MSIX or Sparse Package Identity. Install the packaged build to enable notification access.";
            return false;
        }

        try
        {
            UserNotificationListener listener = UserNotificationListener.Current;
            UserNotificationListenerAccessStatus access = await listener.RequestAccessAsync();

            switch (access)
            {
                case UserNotificationListenerAccessStatus.Allowed:
                    _listener = listener;
                    _listener.NotificationChanged += OnListenerNotificationChanged;
                    IsSupportedInCurrentPackaging = true;
                    StatusMessage = "Connected to Windows Notification Listener.";
                    await RefreshNotificationsAsync(cancellationToken);
                    return true;

                case UserNotificationListenerAccessStatus.Denied:
                    StatusMessage = "Notification access was denied in Windows Privacy Settings.";
                    return false;

                default:
                    StatusMessage = "Notification access status is unspecified; waiting for user approval.";
                    return false;
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Unable to start Windows UserNotificationListener.");
            StatusMessage = $"Unable to initialize Windows Notification Listener: {ex.Message}";
            return false;
        }
    }

    public void ClearHistory()
    {
        lock (_gate)
        {
            _recent.Clear();
            _seenIds.Clear();
        }
    }

    private void OnListenerNotificationChanged(UserNotificationListener sender, UserNotificationChangedEventArgs args)
    {
        if (_disposed)
        {
            return;
        }

        if (args.ChangeKind == UserNotificationChangedKind.Removed)
        {
            lock (_gate)
            {
                _seenIds.Remove(args.UserNotificationId);
            }

            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await RefreshNotificationsAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Error processing UserNotificationListener change.");
            }
        });
    }

    private async Task RefreshNotificationsAsync(CancellationToken ct)
    {
        UserNotificationListener? listener = _listener;
        if (listener is null || _disposed)
        {
            return;
        }

        IReadOnlyList<UserNotification> toasts = await listener.GetNotificationsAsync(NotificationKinds.Toast);
        bool maskSensitive = _settingsStore.Current.Privacy.MaskNotificationSensitiveContent;

        foreach (UserNotification toast in toasts)
        {
            ct.ThrowIfCancellationRequested();

            bool isNew;
            lock (_gate)
            {
                isNew = _seenIds.Add(toast.Id);
            }

            if (!isNew)
            {
                continue;
            }

            string appName = toast.AppInfo?.DisplayInfo?.DisplayName ?? "Windows";
            NotificationBinding? binding = toast.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
            IReadOnlyList<AdaptiveNotificationText>? texts = binding?.GetTextElements();

            string title = texts is { Count: > 0 } ? texts[0].Text ?? string.Empty : string.Empty;
            string body = texts is { Count: > 1 }
                ? string.Join(" ", texts.Skip(1).Select(t => t.Text).Where(s => !string.IsNullOrWhiteSpace(s)))
                : string.Empty;

            bool masked = false;
            if (maskSensitive)
            {
                (title, bool titleMasked) = MaskOtpCodes(title);
                (body, bool bodyMasked) = MaskOtpCodes(body);
                masked = titleMasked || bodyMasked;
            }

            var item = new SystemNotificationItem(
                NotificationId: toast.Id,
                AppDisplayName: appName,
                Title: title,
                Body: body,
                TimestampUtc: toast.CreationTime.ToUniversalTime(),
                IsMasked: masked);

            lock (_gate)
            {
                _recent.Insert(0, item);
                if (_recent.Count > MaxRecentNotifications)
                {
                    _recent.RemoveRange(MaxRecentNotifications, _recent.Count - MaxRecentNotifications);
                }
            }

            NotificationReceived?.Invoke(this, item);
            await _eventBus.PublishAsync(new SystemNotificationReceivedEvent(item), ct);
        }
    }

    private static (string Text, bool WasMasked) MaskOtpCodes(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return (input, false);
        }

        bool masked = false;
        string output = OtpCodeRegex().Replace(input, match =>
        {
            masked = true;
            return new string('•', match.Value.Length);
        });

        return (output, masked);
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;
        if (_listener is not null)
        {
            try
            {
                _listener.NotificationChanged -= OnListenerNotificationChanged;
            }
            catch
            {
                // Ignore during shutdown.
            }

            _listener = null;
        }

        return ValueTask.CompletedTask;
    }

    [GeneratedRegex(@"(?<!\d)\d{4,8}(?!\d)", RegexOptions.Compiled)]
    private static partial Regex OtpCodeRegex();
}
