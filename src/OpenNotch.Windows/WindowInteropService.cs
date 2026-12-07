// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace OpenNotch.Windows;

/// <summary>
/// Headless Win32/DWM window interop, multi-monitor DPI enumeration, fullscreen detection,
/// and maximized browser detection service.
/// </summary>
public sealed unsafe class WindowInteropService : IWindowInteropService
{
    private const uint MonitorInfoPrimaryFlag = 0x00000001;
    private const uint DwmwaUseImmersiveDarkMode = 20;
    private const uint DwmwaSystemBackdropType = 38;
    private const int DwmsbtNone = 1;
    private const int DwmsbtMainWindow = 2;
    private const int DwmsbtTransientWindow = 3;
    private const int DwmsbtTabbedWindow = 4;

    private static readonly HWND HwndTopMost = new((nint)(-1));
    private static readonly HWND HwndNoTopMost = new((nint)(-2));

    private static readonly HashSet<string> ShellWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow"
    };

    private static readonly HashSet<string> KnownBrowserProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome",
        "msedge",
        "firefox",
        "brave",
        "vivaldi",
        "opera",
        "arc",
        "zen"
    };

    private readonly ILogger<WindowInteropService>? _logger;

    public WindowInteropService(ILogger<WindowInteropService>? logger = null)
    {
        _logger = logger;
    }

    public void ConfigureOverlayWindow(nint hwnd, OverlayWindowFlags flags)
    {
        if (hwnd == 0)
        {
            return;
        }

        var h = new HWND(hwnd);
        nint currentExStyle = PInvoke.GetWindowLongPtr(h, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        long exStyle = currentExStyle;

        exStyle = SetFlag(exStyle, (long)WINDOW_EX_STYLE.WS_EX_TOPMOST, flags.HasFlag(OverlayWindowFlags.TopMost));
        exStyle = SetFlag(exStyle, (long)WINDOW_EX_STYLE.WS_EX_TOOLWINDOW, flags.HasFlag(OverlayWindowFlags.ToolWindow));
        exStyle = SetFlag(exStyle, (long)WINDOW_EX_STYLE.WS_EX_NOACTIVATE, flags.HasFlag(OverlayWindowFlags.NoActivate));
        exStyle = SetFlag(exStyle, (long)WINDOW_EX_STYLE.WS_EX_TRANSPARENT, flags.HasFlag(OverlayWindowFlags.ClickThrough));

        PInvoke.SetWindowLongPtr(h, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, (nint)exStyle);

        HWND insertAfter = flags.HasFlag(OverlayWindowFlags.TopMost) ? HwndTopMost : HwndNoTopMost;
        PInvoke.SetWindowPos(
            h,
            insertAfter,
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE |
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE |
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE |
            SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
    }

    public void SetCaptureExclusion(nint hwnd, bool excludeFromCapture)
    {
        if (hwnd == 0)
        {
            return;
        }

        var h = new HWND(hwnd);
        uint affinity = excludeFromCapture
            ? (uint)WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE
            : (uint)WINDOW_DISPLAY_AFFINITY.WDA_NONE;

        if (!PInvoke.SetWindowDisplayAffinity(h, (WINDOW_DISPLAY_AFFINITY)affinity))
        {
            _logger?.LogWarning(
                "SetWindowDisplayAffinity failed for HWND 0x{Hwnd:X} with Win32 error {Error}",
                hwnd,
                Marshal.GetLastWin32Error());
        }
    }

    public void ApplySystemBackdrop(nint hwnd, SystemBackdropKind backdrop, bool darkMode)
    {
        if (hwnd == 0)
        {
            return;
        }

        var h = new HWND(hwnd);
        int darkModeValue = darkMode ? 1 : 0;
        PInvoke.DwmSetWindowAttribute(
            h,
            (DWMWINDOWATTRIBUTE)DwmwaUseImmersiveDarkMode,
            &darkModeValue,
            (uint)sizeof(int));

        int backdropType = backdrop switch
        {
            SystemBackdropKind.None => DwmsbtNone,
            SystemBackdropKind.Mica => DwmsbtMainWindow,
            SystemBackdropKind.AcrylicTransient => DwmsbtTransientWindow,
            SystemBackdropKind.MicaAlt => DwmsbtTabbedWindow,
            _ => DwmsbtNone
        };

        PInvoke.DwmSetWindowAttribute(
            h,
            (DWMWINDOWATTRIBUTE)DwmwaSystemBackdropType,
            &backdropType,
            (uint)sizeof(int));
    }

    public void ReassertTopMostNoActivate(nint hwnd)
    {
        if (hwnd == 0)
        {
            return;
        }

        PInvoke.SetWindowPos(
            new HWND(hwnd),
            HwndTopMost,
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE |
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE |
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    public nint GetForegroundWindowHandle()
    {
        return (nint)PInvoke.GetForegroundWindow().Value;
    }

    public void RestoreForegroundWindow(nint hwnd)
    {
        if (hwnd == 0)
        {
            return;
        }

        var h = new HWND(hwnd);
        if (PInvoke.IsWindow(h) && PInvoke.IsWindowVisible(h))
        {
            PInvoke.SetForegroundWindow(h);
        }
    }

    public IReadOnlyList<MonitorDescriptor> EnumerateMonitors()
    {
        var monitors = new List<MonitorDescriptor>();
        int index = 0;

        BOOL Callback(HMONITOR hMonitor, HDC hdc, RECT* lprcMonitor, LPARAM dwData)
        {
            var infoEx = new MONITORINFOEXW();
            infoEx.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);

            if (!PInvoke.GetMonitorInfo(hMonitor, (MONITORINFO*)&infoEx))
            {
                return true;
            }

            index++;
            string deviceId = infoEx.szDevice.ToString().TrimEnd('\0');
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                deviceId = $"MONITOR_{index}";
            }

            bool isPrimary = (infoEx.monitorInfo.dwFlags & MonitorInfoPrimaryFlag) != 0;
            RECT rcMon = infoEx.monitorInfo.rcMonitor;
            RECT rcWork = infoEx.monitorInfo.rcWork;

            double scaleFactor = 1.0;
            HRESULT dpiHr = PInvoke.GetDpiForMonitor(
                hMonitor,
                MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI,
                out uint dpiX,
                out _);

            if (dpiHr.Succeeded && dpiX > 0)
            {
                scaleFactor = dpiX / 96.0;
            }

            string friendlyName = isPrimary ? $"Primary Display ({deviceId})" : $"Display {index} ({deviceId})";

            monitors.Add(new MonitorDescriptor(
                DeviceId: deviceId,
                FriendlyName: friendlyName,
                HMonitor: (nint)hMonitor.Value,
                IsPrimary: isPrimary,
                PhysicalLeft: rcMon.left,
                PhysicalTop: rcMon.top,
                PhysicalWidth: rcMon.right - rcMon.left,
                PhysicalHeight: rcMon.bottom - rcMon.top,
                WorkLeft: rcWork.left,
                WorkTop: rcWork.top,
                WorkWidth: rcWork.right - rcWork.left,
                WorkHeight: rcWork.bottom - rcWork.top,
                ScaleFactor: scaleFactor));

            return true;
        }

        PInvoke.EnumDisplayMonitors(HDC.Null, (RECT*)null, Callback, default);
        return monitors;
    }

    public bool IsMonitorFullscreen(nint hMonitor, nint ignoreOwnHwnd)
    {
        if (hMonitor == 0)
        {
            return false;
        }

        HWND fg = PInvoke.GetForegroundWindow();
        if (fg == HWND.Null || (nint)fg.Value == ignoreOwnHwnd)
        {
            return false;
        }

        if (!PInvoke.IsWindowVisible(fg) || PInvoke.IsIconic(fg))
        {
            return false;
        }

        uint cloaked = 0;
        HRESULT cloakHr = PInvoke.DwmGetWindowAttribute(
            fg,
            DWMWINDOWATTRIBUTE.DWMWA_CLOAKED,
            &cloaked,
            (uint)sizeof(uint));

        if (cloakHr.Succeeded && cloaked != 0)
        {
            return false;
        }

        string className = GetWindowClassName(fg);
        if (ShellWindowClasses.Contains(className))
        {
            return false;
        }

        HMONITOR fgMonitor = PInvoke.MonitorFromWindow(fg, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if ((nint)fgMonitor.Value != hMonitor)
        {
            return false;
        }

        var monInfo = new MONITORINFO
        {
            cbSize = (uint)sizeof(MONITORINFO)
        };

        if (!PInvoke.GetMonitorInfo(fgMonitor, ref monInfo))
        {
            return false;
        }

        if (!PInvoke.GetWindowRect(fg, out RECT winRect))
        {
            return false;
        }

        RECT rcMon = monInfo.rcMonitor;
        double monWidth = Math.Max(1, rcMon.right - rcMon.left);
        double monHeight = Math.Max(1, rcMon.bottom - rcMon.top);

        int overlapLeft = Math.Max(winRect.left, rcMon.left);
        int overlapTop = Math.Max(winRect.top, rcMon.top);
        int overlapRight = Math.Min(winRect.right, rcMon.right);
        int overlapBottom = Math.Min(winRect.bottom, rcMon.bottom);

        double overlapWidth = Math.Max(0, overlapRight - overlapLeft);
        double overlapHeight = Math.Max(0, overlapBottom - overlapTop);

        double widthRatio = overlapWidth / monWidth;
        double heightRatio = overlapHeight / monHeight;
        bool coversNearlyEntireMonitor = widthRatio >= 0.99 && heightRatio >= 0.99;

        long style = PInvoke.GetWindowLongPtr(fg, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        long captionMask = (long)WINDOW_STYLE.WS_CAPTION;
        bool hasStandardCaption = (style & captionMask) == captionMask;

        if (coversNearlyEntireMonitor && !hasStandardCaption)
        {
            return true;
        }

        // Auxiliary confirmation via Shell notification state (scoped to the foreground window's monitor).
        if (PInvoke.SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE notificationState).Succeeded)
        {
            if (notificationState is QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                or QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE)
            {
                return true;
            }

            if (notificationState == QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY && coversNearlyEntireMonitor)
            {
                return true;
            }
        }

        return false;
    }

    public bool IsForegroundWindowMaximizedBrowser(nint hMonitor)
    {
        if (hMonitor == 0)
        {
            return false;
        }

        HWND fg = PInvoke.GetForegroundWindow();
        if (fg == HWND.Null || !PInvoke.IsWindowVisible(fg) || !PInvoke.IsZoomed(fg))
        {
            return false;
        }

        HMONITOR fgMonitor = PInvoke.MonitorFromWindow(fg, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if ((nint)fgMonitor.Value != hMonitor)
        {
            return false;
        }

        uint pid = 0;
        _ = PInvoke.GetWindowThreadProcessId(fg, &pid);
        if (pid == 0)
        {
            return false;
        }

        try
        {
            using Process proc = Process.GetProcessById((int)pid);
            return KnownBrowserProcesses.Contains(proc.ProcessName);
        }
        catch
        {
            return false;
        }
    }

    public void TrimProcessWorkingSet()
    {
        try
        {
            var proc = PInvoke.GetCurrentProcess();
            PInvoke.SetProcessWorkingSetSize(proc, unchecked((nuint)(-1)), unchecked((nuint)(-1)));
            PInvoke.K32EmptyWorkingSet(proc);
        }
        catch
        {
            // Best-effort OS working-set trim
        }
    }

    public void PlayGentleChime(GentleChimeKind kind)
    {
        GentleSoundSynthesizer.Play(kind);
    }

    private static string GetWindowClassName(HWND hwnd)
    {
        Span<char> buffer = stackalloc char[256];
        fixed (char* pBuf = buffer)
        {
            int len = PInvoke.GetClassName(hwnd, new PWSTR(pBuf), buffer.Length);
            return len > 0 ? new string(buffer[..len]) : string.Empty;
        }
    }

    private static long SetFlag(long current, long mask, bool enabled)
    {
        return enabled ? (current | mask) : (current & ~mask);
    }
}
