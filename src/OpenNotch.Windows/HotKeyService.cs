// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.Windows.Internal;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace OpenNotch.Windows;

/// <summary>
/// Global hotkey manager using exclusively Win32 <c>RegisterHotKey</c>/<c>UnregisterHotKey</c> on a hidden
/// <c>HWND_MESSAGE</c> window (ZERO low-level keyboard hooks), plus lightweight passive monitoring of
/// CapsLock, NumLock, and active foreground keyboard layout.
/// </summary>
public sealed class HotKeyService : IHotKeyService
{
    private const uint WmHotKey = 0x0312;
    private const int VkCapital = 0x14;
    private const int VkNumLock = 0x90;

    private readonly IEventBus _eventBus;
    private readonly ILogger<HotKeyService>? _logger;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, int> _actionToId = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<int, Action> _idToCallback = new();

    private HiddenMessageWindow? _messageWindow;
    private int _nextHotKeyId = 100;
    private CancellationTokenSource? _monitorCts;
    private Task? _monitorTask;
    private volatile bool _disposed;

    public HotKeyService(
        IEventBus eventBus,
        ILogger<HotKeyService>? logger = null)
    {
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        _logger = logger;
    }

    public bool RegisterHotKey(string actionId, string gesture, Action callback)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
        ArgumentNullException.ThrowIfNull(callback);

        if (!TryParseGesture(gesture, out HOT_KEY_MODIFIERS modifiers, out uint vk))
        {
            _logger?.LogWarning("Invalid hotkey gesture '{Gesture}' for action '{ActionId}'.", gesture, actionId);
            return false;
        }

        HiddenMessageWindow window = EnsureMessageWindow();

        int? previousId = null;
        int newId;
        lock (_gate)
        {
            if (_actionToId.TryGetValue(actionId, out int existing))
            {
                previousId = existing;
            }

            newId = Interlocked.Increment(ref _nextHotKeyId);
        }

        (bool registered, int win32Error) = window.Invoke(hwnd =>
        {
            if (previousId.HasValue)
            {
                PInvoke.UnregisterHotKey(hwnd, previousId.Value);
                _idToCallback.TryRemove(previousId.Value, out _);
            }

            bool ok = (bool)PInvoke.RegisterHotKey(hwnd, newId, modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT, vk);
            return (ok, ok ? 0 : Marshal.GetLastWin32Error());
        });

        if (!registered)
        {
            _logger?.LogWarning(
                "RegisterHotKey failed for action '{ActionId}' ({Gesture}), Win32 error {Error}.",
                actionId,
                gesture,
                win32Error);
            return false;
        }

        lock (_gate)
        {
            _actionToId[actionId] = newId;
            _idToCallback[newId] = callback;
        }

        return true;
    }

    public void UnregisterAll()
    {
        if (_disposed || _messageWindow is null)
        {
            return;
        }

        int[] ids;
        lock (_gate)
        {
            ids = _actionToId.Values.ToArray();
            _actionToId.Clear();
            _idToCallback.Clear();
        }

        if (ids.Length == 0)
        {
            return;
        }

        _messageWindow.Invoke(hwnd =>
        {
            foreach (int id in ids)
            {
                PInvoke.UnregisterHotKey(hwnd, id);
            }
        });
    }

    public bool IsCapsLockOn()
    {
        return (PInvoke.GetKeyState(VkCapital) & 0x0001) != 0;
    }

    public bool IsNumLockOn()
    {
        return (PInvoke.GetKeyState(VkNumLock) & 0x0001) != 0;
    }

    public unsafe string GetActiveKeyboardLayoutTag()
    {
        HWND fg = PInvoke.GetForegroundWindow();
        uint threadId = fg != HWND.Null ? PInvoke.GetWindowThreadProcessId(fg, null) : 0;
        HKL hkl = PInvoke.GetKeyboardLayout(threadId);
        int langId = (int)((nint)hkl.Value & 0xFFFF);

        if (langId == 0)
        {
            return CultureInfo.CurrentUICulture.Name;
        }

        try
        {
            return CultureInfo.GetCultureInfo(langId).Name;
        }
        catch
        {
            return $"0x{langId:X4}";
        }
    }

    public Task StartPassiveMonitoringAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (_monitorTask is not null && !_monitorTask.IsCompleted)
            {
                return Task.CompletedTask;
            }

            _monitorCts?.Dispose();
            _monitorCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            CancellationToken ct = _monitorCts.Token;
            _monitorTask = Task.Run(() => RunPassiveMonitorLoopAsync(ct), CancellationToken.None);
        }

        return Task.CompletedTask;
    }

    private async Task RunPassiveMonitorLoopAsync(CancellationToken ct)
    {
        bool lastCaps = IsCapsLockOn();
        bool lastNum = IsNumLockOn();
        string lastLayout = GetActiveKeyboardLayoutTag();

        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                bool caps = IsCapsLockOn();
                if (caps != lastCaps)
                {
                    lastCaps = caps;
                    await _eventBus.PublishAsync(new LockKeyStateChangedEvent(HudKind.CapsLock, caps), ct);
                }

                bool num = IsNumLockOn();
                if (num != lastNum)
                {
                    lastNum = num;
                    await _eventBus.PublishAsync(new LockKeyStateChangedEvent(HudKind.NumLock, num), ct);
                }

                string layout = GetActiveKeyboardLayoutTag();
                if (!string.Equals(layout, lastLayout, StringComparison.OrdinalIgnoreCase))
                {
                    lastLayout = layout;
                    await _eventBus.PublishAsync(new KeyboardLayoutChangedEvent(layout), ct);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Clean shutdown or pause.
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Passive keyboard state monitor stopped with exception.");
        }
    }

    private HiddenMessageWindow EnsureMessageWindow()
    {
        lock (_gate)
        {
            _messageWindow ??= new HiddenMessageWindow(
                namePrefix: "HotKeys",
                receiveBroadcasts: false,
                messageHandler: HandleWindowMessage,
                onDestroying: hwnd =>
                {
                    foreach (int id in _idToCallback.Keys)
                    {
                        PInvoke.UnregisterHotKey(hwnd, id);
                    }
                },
                apartmentState: ApartmentState.STA);

            return _messageWindow;
        }
    }

    private LRESULT? HandleWindowMessage(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == WmHotKey)
        {
            int id = (int)wParam.Value;
            if (_idToCallback.TryGetValue(id, out Action? callback))
            {
                _ = Task.Run(() =>
                {
                    try
                    {
                        callback();
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Hotkey callback threw an unhandled exception for id {Id}.", id);
                    }
                });
            }

            return default;
        }

        return null;
    }

    private static bool TryParseGesture(string gesture, out HOT_KEY_MODIFIERS modifiers, out uint vk)
    {
        modifiers = default;
        vk = 0;

        if (string.IsNullOrWhiteSpace(gesture))
        {
            return false;
        }

        string[] tokens = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            return false;
        }

        foreach (string token in tokens)
        {
            switch (token.ToUpperInvariant())
            {
                case "WIN":
                case "WINDOWS":
                case "META":
                    modifiers |= HOT_KEY_MODIFIERS.MOD_WIN;
                    break;
                case "CTRL":
                case "CONTROL":
                    modifiers |= HOT_KEY_MODIFIERS.MOD_CONTROL;
                    break;
                case "ALT":
                    modifiers |= HOT_KEY_MODIFIERS.MOD_ALT;
                    break;
                case "SHIFT":
                    modifiers |= HOT_KEY_MODIFIERS.MOD_SHIFT;
                    break;
                default:
                    if (!TryParseVirtualKey(token, out vk))
                    {
                        return false;
                    }
                    break;
            }
        }

        return vk != 0;
    }

    private static bool TryParseVirtualKey(string token, out uint vk)
    {
        vk = 0;
        if (token.Length == 1)
        {
            char c = char.ToUpperInvariant(token[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                vk = c;
                return true;
            }
        }

        if (token.Length is 2 or 3 &&
            (token[0] is 'F' or 'f') &&
            int.TryParse(token.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int fNum) &&
            fNum is >= 1 and <= 24)
        {
            vk = (uint)(0x70 + (fNum - 1));
            return true;
        }

        vk = token.ToUpperInvariant() switch
        {
            "SPACE" => 0x20,
            "TAB" => 0x09,
            "ENTER" or "RETURN" => 0x0D,
            "ESC" or "ESCAPE" => 0x1B,
            "BACK" or "BACKSPACE" => 0x08,
            "DELETE" or "DEL" => 0x2E,
            "INSERT" or "INS" => 0x2D,
            "HOME" => 0x24,
            "END" => 0x23,
            "PAGEUP" or "PGUP" => 0x21,
            "PAGEDOWN" or "PGDN" => 0x22,
            "LEFT" => 0x25,
            "UP" => 0x26,
            "RIGHT" => 0x27,
            "DOWN" => 0x28,
            "OEMPLUS" or "PLUS" => 0xBB,
            "OEMMINUS" or "MINUS" => 0xBD,
            _ => 0u
        };

        return vk != 0;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_monitorCts is not null)
        {
            _monitorCts.Cancel();
            if (_monitorTask is not null)
            {
                try
                {
                    await _monitorTask.WaitAsync(TimeSpan.FromSeconds(1));
                }
                catch
                {
                    // Ignore shutdown cancellation/timeout.
                }
            }

            _monitorCts.Dispose();
            _monitorCts = null;
        }

        _messageWindow?.Dispose();
        _messageWindow = null;

        lock (_gate)
        {
            _actionToId.Clear();
            _idToCallback.Clear();
        }
    }
}
