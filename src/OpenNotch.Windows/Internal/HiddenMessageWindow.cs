// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace OpenNotch.Windows.Internal;

/// <summary>
/// Dedicated Win32 message-loop window host (either <c>HWND_MESSAGE</c> or hidden broadcast-capable top-level window).
/// Allows marshaling calls onto the window-owning thread and cleanly tearing down on disposal.
/// </summary>
internal sealed unsafe class HiddenMessageWindow : IDisposable
{
    private const uint WmRunWork = 0x8001; // WM_APP + 1
    private const uint WmClose = 0x0010;
    private const uint WmDestroy = 0x0002;
    private static readonly HWND HwndMessage = new((nint)(-3));

    private readonly string _className;
    private readonly bool _receiveBroadcasts;
    private readonly Func<HWND, uint, WPARAM, LPARAM, LRESULT?> _messageHandler;
    private readonly Action<HWND>? _onCreated;
    private readonly Action<HWND>? _onDestroying;
    private readonly ConcurrentQueue<Action> _pendingWork = new();
    private readonly ManualResetEventSlim _readyEvent = new(false);
    private readonly Thread _thread;
    private readonly WNDPROC _wndProcDelegate;

    private HWND _hwnd;
    private Exception? _startupException;
    private volatile bool _disposed;

    public HiddenMessageWindow(
        string namePrefix,
        bool receiveBroadcasts,
        Func<HWND, uint, WPARAM, LPARAM, LRESULT?> messageHandler,
        Action<HWND>? onCreated = null,
        Action<HWND>? onDestroying = null,
        ApartmentState apartmentState = ApartmentState.STA)
    {
        _className = $"OpenNotch_{namePrefix}_{Guid.NewGuid():N}";
        _receiveBroadcasts = receiveBroadcasts;
        _messageHandler = messageHandler;
        _onCreated = onCreated;
        _onDestroying = onDestroying;
        _wndProcDelegate = WindowProc;

        _thread = new Thread(ThreadMain)
        {
            Name = $"OpenNotch.{namePrefix}",
            IsBackground = true
        };
        _thread.SetApartmentState(apartmentState);
        _thread.Start();

        _readyEvent.Wait();
        if (_startupException is not null)
        {
            throw new InvalidOperationException($"Failed to initialize hidden window '{namePrefix}'.", _startupException);
        }
    }

    public HWND Handle => _hwnd;

    public bool IsOnWindowThread => Environment.CurrentManagedThreadId == _thread.ManagedThreadId;

    public T Invoke<T>(Func<HWND, T> action)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsOnWindowThread)
        {
            return action(_hwnd);
        }

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingWork.Enqueue(() =>
        {
            try
            {
                tcs.SetResult(action(_hwnd));
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });

        PInvoke.PostMessage(_hwnd, WmRunWork, default, default);
        return tcs.Task.GetAwaiter().GetResult();
    }

    public void Invoke(Action<HWND> action)
    {
        Invoke(hwnd =>
        {
            action(hwnd);
            return true;
        });
    }

    public void Post(Action<HWND> action)
    {
        if (_disposed || _hwnd == HWND.Null)
        {
            return;
        }

        _pendingWork.Enqueue(() => action(_hwnd));
        PInvoke.PostMessage(_hwnd, WmRunWork, default, default);
    }

    private void ThreadMain()
    {
        HMODULE hModule = default;
        ushort atom = 0;

        try
        {
            hModule = PInvoke.GetModuleHandle((PCWSTR)null);
            HINSTANCE hInstance = new(hModule.Value);
            fixed (char* pClassName = _className)
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                    lpfnWndProc = _wndProcDelegate,
                    hInstance = hInstance,
                    lpszClassName = pClassName
                };

                atom = PInvoke.RegisterClassEx(wc);
                if (atom == 0)
                {
                    throw new InvalidOperationException($"RegisterClassEx failed with Win32 error {Marshal.GetLastWin32Error()}.");
                }

                HWND parent = _receiveBroadcasts ? HWND.Null : HwndMessage;
                WINDOW_EX_STYLE exStyle = _receiveBroadcasts
                    ? WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE
                    : default;
                WINDOW_STYLE style = _receiveBroadcasts ? WINDOW_STYLE.WS_POPUP : default;

                _hwnd = PInvoke.CreateWindowEx(
                    exStyle,
                    pClassName,
                    pClassName,
                    style,
                    0, 0, 0, 0,
                    parent,
                    HMENU.Null,
                    hInstance,
                    null);

                if (_hwnd == HWND.Null)
                {
                    throw new InvalidOperationException($"CreateWindowEx failed with Win32 error {Marshal.GetLastWin32Error()}.");
                }
            }

            _onCreated?.Invoke(_hwnd);
        }
        catch (Exception ex)
        {
            _startupException = ex;
            _readyEvent.Set();
            return;
        }

        _readyEvent.Set();

        while (PInvoke.GetMessage(out MSG msg, HWND.Null, 0, 0) > 0)
        {
            PInvoke.TranslateMessage(msg);
            PInvoke.DispatchMessage(msg);
        }

        if (atom != 0)
        {
            fixed (char* pClassName = _className)
            {
                PInvoke.UnregisterClass(pClassName, new HINSTANCE(hModule.Value));
            }
        }
    }

    private LRESULT WindowProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == WmRunWork)
        {
            while (_pendingWork.TryDequeue(out Action? work))
            {
                try
                {
                    work();
                }
                catch
                {
                    // Handled by caller TCS or swallowed for fire-and-forget posts.
                }
            }

            return default;
        }

        if (msg == WmClose)
        {
            try
            {
                _onDestroying?.Invoke(hwnd);
            }
            catch
            {
                // Best-effort teardown.
            }

            PInvoke.DestroyWindow(hwnd);
            return default;
        }

        if (msg == WmDestroy)
        {
            PInvoke.PostQuitMessage(0);
            return default;
        }

        LRESULT? handled = _messageHandler(hwnd, msg, wParam, lParam);
        return handled ?? PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_hwnd != HWND.Null)
        {
            PInvoke.PostMessage(_hwnd, WmClose, default, default);
        }

        if (_thread.IsAlive && !IsOnWindowThread)
        {
            _thread.Join(TimeSpan.FromSeconds(2));
        }

        _readyEvent.Dispose();
    }
}
