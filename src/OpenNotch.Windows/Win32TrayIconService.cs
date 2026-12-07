// SPDX-License-Identifier: MPL-2.0
using System.Drawing;
using OpenNotch.Core;
using OpenNotch.Windows.Internal;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace OpenNotch.Windows;

/// <summary>
/// Pure Win32 system tray icon (<c>Shell_NotifyIconW</c> + native popup menu) with zero
/// <c>System.Windows.Forms</c> and zero <c>GDI+</c> assemblies loaded (saves ~10-14 MB RAM).
/// </summary>
public sealed class Win32TrayIconService : ITrayIconService
{
    private const uint WmTrayCallback = 0x8000 + 42; // WM_APP + 42
    private const uint WmLButtonDblClk = 0x0203;
    private const uint WmRButtonUp = 0x0205;
    private const uint WmContextMenu = 0x007B;
    private const uint TrayIconId = 1001;

    private const uint CmdToggleNotch = 1;
    private const uint CmdOpenSettings = 2;
    private const uint CmdToggleCapture = 3;
    private const uint CmdExit = 4;

    private HiddenMessageWindow? _window;
    private Action? _onToggleNotch;
    private Action? _onOpenSettings;
    private Action? _onToggleCaptureExclusion;
    private Action? _onExit;
    private string _tooltip = "Open Notch";
    private uint _wmTaskbarCreated;
    private bool _iconAdded;
    private bool _disposed;

    public void Initialize(
        string tooltip,
        Action onToggleNotch,
        Action onOpenSettings,
        Action onToggleCaptureExclusion,
        Action onExit)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_window is not null)
        {
            return;
        }

        _tooltip = string.IsNullOrWhiteSpace(tooltip) ? "Open Notch" : tooltip.Trim();
        _onToggleNotch = onToggleNotch;
        _onOpenSettings = onOpenSettings;
        _onToggleCaptureExclusion = onToggleCaptureExclusion;
        _onExit = onExit;
        _wmTaskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");

        _window = new HiddenMessageWindow(
            namePrefix: "TrayIcon",
            receiveBroadcasts: true,
            messageHandler: HandleWindowMessage,
            onCreated: OnWindowCreated,
            onDestroying: OnWindowDestroying,
            apartmentState: ApartmentState.STA);
    }

    private void OnWindowCreated(HWND hwnd)
    {
        AddTrayIcon(hwnd);
    }

    private void OnWindowDestroying(HWND hwnd)
    {
        RemoveTrayIcon(hwnd);
    }

    private unsafe void AddTrayIcon(HWND hwnd)
    {
        HICON hIcon = PInvoke.LoadIcon(HINSTANCE.Null, PInvoke.IDI_APPLICATION);

        var nid = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = hwnd,
            uID = TrayIconId,
            uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP,
            uCallbackMessage = WmTrayCallback,
            hIcon = hIcon
        };

        string tip = _tooltip.Length > 120 ? _tooltip[..120] : _tooltip;
        for (int i = 0; i < tip.Length; i++)
        {
            nid.szTip[i] = tip[i];
        }
        nid.szTip[tip.Length] = '\0';

        _iconAdded = PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, in nid);
    }

    private unsafe void RemoveTrayIcon(HWND hwnd)
    {
        if (!_iconAdded)
        {
            return;
        }

        var nid = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = hwnd,
            uID = TrayIconId
        };

        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in nid);
        _iconAdded = false;
    }

    private LRESULT? HandleWindowMessage(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (_disposed)
        {
            return null;
        }

        if (_wmTaskbarCreated != 0 && msg == _wmTaskbarCreated)
        {
            AddTrayIcon(hwnd);
            return default;
        }

        if (msg == WmTrayCallback)
        {
            uint mouseMsg = (uint)(lParam.Value & 0xFFFF);
            if (mouseMsg == WmLButtonDblClk)
            {
                _onOpenSettings?.Invoke();
                return default;
            }

            if (mouseMsg is WmRButtonUp or WmContextMenu)
            {
                ShowNativeContextMenu(hwnd);
                return default;
            }
        }

        return null;
    }

    private unsafe void ShowNativeContextMenu(HWND hwnd)
    {
        HMENU menu = PInvoke.CreatePopupMenu();
        if (menu.IsNull)
        {
            return;
        }

        try
        {
            AppendStringItem(menu, CmdToggleNotch, OpenNotchStrings.Pick("Expandir / Colapsar Notch", "Expand / Collapse Notch"));
            AppendStringItem(menu, CmdOpenSettings, OpenNotchStrings.Pick("Configuración...", "Settings..."));
            AppendStringItem(menu, CmdToggleCapture, OpenNotchStrings.Pick("Alternar Ocultar en Pantalla Compartida", "Toggle Hide from Screen Sharing"));
            PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, default(PCWSTR));
            AppendStringItem(menu, CmdExit, OpenNotchStrings.Pick("Salir de Open Notch", "Exit Open Notch"));

            PInvoke.GetCursorPos(out Point pt);
            PInvoke.SetForegroundWindow(hwnd);

            const uint tpmReturnCmd = 0x0100;
            const uint tpmRightButton = 0x0002;
            BOOL cmd = PInvoke.TrackPopupMenu(
                menu,
                (TRACK_POPUP_MENU_FLAGS)(tpmReturnCmd | tpmRightButton),
                pt.X,
                pt.Y,
                0,
                hwnd,
                (RECT*)null);

            switch ((uint)cmd.Value)
            {
                case CmdToggleNotch:
                    _onToggleNotch?.Invoke();
                    break;
                case CmdOpenSettings:
                    _onOpenSettings?.Invoke();
                    break;
                case CmdToggleCapture:
                    _onToggleCaptureExclusion?.Invoke();
                    break;
                case CmdExit:
                    _onExit?.Invoke();
                    break;
            }
        }
        finally
        {
            PInvoke.DestroyMenu(menu);
        }
    }

    private static unsafe void AppendStringItem(HMENU menu, uint id, string text)
    {
        fixed (char* pText = text)
        {
            PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, id, new PCWSTR(pText));
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window?.Dispose();
        _window = null;
    }
}
