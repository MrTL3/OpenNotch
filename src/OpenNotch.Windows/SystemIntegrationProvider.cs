// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.Windows.Internal;
using Windows.Devices.Enumeration.Pnp;
using Windows.Networking.Connectivity;
using Windows.System.Power;
using Windows.Win32;
using Windows.Win32.Devices.Display;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.Media.Audio;
using Windows.Win32.Media.Audio.Endpoints;
using Windows.Win32.System.Com;
using Windows.Win32.System.Com.StructuredStorage;
using Windows.Win32.System.Power;
using Windows.Win32.System.Variant;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.PropertiesSystem;

namespace OpenNotch.Windows;

/// <summary>
/// Unified Windows 11 system integration provider implementing Core Audio (WASAPI) on a dedicated MTA worker,
/// hybrid WMI eDP + DDC/CI brightness with latest-wins debouncing, power/battery, passive Wi-Fi/connectivity,
/// WinRT PnP Bluetooth battery queries, two-phase STA Shell thumbnails, and Awake Mode.
/// </summary>
public sealed class SystemIntegrationProvider : ISystemIntegrationProvider
{
    private const string PnpBatteryPropertyKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private const string PnpDisplayNameKey = "System.ItemNameDisplay";
    private const string PnpIsConnectedKey = "System.Devices.Aep.IsConnected";
    private const string PnpContainerIdKey = "System.Devices.ContainerId";

    private const uint MonitorInfoPrimaryFlag = 0x00000001;
    private static readonly TimeSpan BrightnessDebounce = TimeSpan.FromMilliseconds(70);
    private static readonly TimeSpan BrightnessHardwareTimeout = TimeSpan.FromMilliseconds(500);

    private readonly IEventBus _eventBus;
    private readonly ILogger<SystemIntegrationProvider>? _logger;

    private readonly DedicatedComWorker _audioWorker = new("OpenNotch.WasapiMta", ApartmentState.MTA);
    private readonly DedicatedComWorker _shellStaWorker = new("OpenNotch.ShellThumbSta", ApartmentState.STA);

    // Core Audio COM objects (owned exclusively by _audioWorker MTA thread)
    private IMMDeviceEnumerator? _deviceEnumerator;
    private IMMDevice? _defaultRenderDevice;
    private IAudioEndpointVolume? _defaultEndpointVolume;
    private AudioEndpointVolumeCallback? _volumeCallback;
    private AudioDeviceNotificationClient? _deviceNotificationClient;

    // Hybrid brightness state (latest-wins queue + debouncing + unsupported cache)
    private readonly ConcurrentDictionary<nint, bool> _ddcUnsupportedMonitors = new();
    private readonly ConcurrentDictionary<nint, PendingBrightnessRequest> _pendingBrightness = new();
    private readonly SemaphoreSlim _brightnessSignal = new(0);
    private readonly CancellationTokenSource _lifecycleCts = new();
    private Task? _brightnessWorkerTask;

    private volatile bool _started;
    private volatile bool _disposed;
    private volatile bool _isAwakeModeActive;

    public SystemIntegrationProvider(
        IEventBus eventBus,
        ILogger<SystemIntegrationProvider>? logger = null)
    {
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        _logger = logger;
    }

    public bool IsAwakeModeActive => _isAwakeModeActive;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_started)
        {
            return;
        }

        _started = true;

        await _audioWorker.RunAsync(InitializeAudioOnMtaThread, cancellationToken);

        _brightnessWorkerTask = Task.Run(() => RunBrightnessWorkerLoopAsync(_lifecycleCts.Token), CancellationToken.None);

        try
        {
            PowerManager.EnergySaverStatusChanged += OnPowerManagerChanged;
            PowerManager.PowerSupplyStatusChanged += OnPowerManagerChanged;
            PowerManager.RemainingChargePercentChanged += OnPowerManagerChanged;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Unable to subscribe to Windows.System.Power.PowerManager events.");
        }

        try
        {
            NetworkInformation.NetworkStatusChanged += OnNetworkStatusChanged;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Unable to subscribe to NetworkInformation.NetworkStatusChanged.");
        }
    }

    // =========================================================================
    // Core Audio (WASAPI)
    // =========================================================================

    public Task<float> GetMasterVolumeAsync(CancellationToken cancellationToken = default)
    {
        return _audioWorker.RunAsync(() =>
        {
            EnsureAudioInitializedOnMta();
            if (_defaultEndpointVolume is null)
            {
                return 0f;
            }

            _defaultEndpointVolume.GetMasterVolumeLevelScalar(out float level);
            return Math.Clamp(level, 0f, 1f);
        }, cancellationToken);
    }

    public Task<bool> GetMasterMuteAsync(CancellationToken cancellationToken = default)
    {
        return _audioWorker.RunAsync(() =>
        {
            EnsureAudioInitializedOnMta();
            if (_defaultEndpointVolume is null)
            {
                return false;
            }

            _defaultEndpointVolume.GetMute(out BOOL muted);
            return (bool)muted;
        }, cancellationToken);
    }

    public Task SetMasterVolumeAsync(float scalarVolume, CancellationToken cancellationToken = default)
    {
        float clamped = Math.Clamp(scalarVolume, 0f, 1f);
        return _audioWorker.RunAsync(() => SetMasterVolumeOnMta(clamped), cancellationToken);
    }

    private unsafe void SetMasterVolumeOnMta(float clamped)
    {
        EnsureAudioInitializedOnMta();
        if (_defaultEndpointVolume is null)
        {
            return;
        }

        Guid ctx = Guid.Empty;
        _defaultEndpointVolume.SetMasterVolumeLevelScalar(clamped, &ctx);
    }

    public Task ToggleMasterMuteAsync(CancellationToken cancellationToken = default)
    {
        return _audioWorker.RunAsync(ToggleMasterMuteOnMta, cancellationToken);
    }

    private unsafe void ToggleMasterMuteOnMta()
    {
        EnsureAudioInitializedOnMta();
        if (_defaultEndpointVolume is null)
        {
            return;
        }

        _defaultEndpointVolume.GetMute(out BOOL muted);
        Guid ctx = Guid.Empty;
        _defaultEndpointVolume.SetMute(!(bool)muted, &ctx);
    }

    public Task<IReadOnlyList<AudioDeviceInfo>> GetAudioOutputDevicesAsync(CancellationToken cancellationToken = default)
    {
        return _audioWorker.RunAsync<IReadOnlyList<AudioDeviceInfo>>(GetAudioOutputDevicesOnMta, cancellationToken);
    }

    private unsafe IReadOnlyList<AudioDeviceInfo> GetAudioOutputDevicesOnMta()
    {
        EnsureAudioInitializedOnMta();
        var list = new List<AudioDeviceInfo>();
        if (_deviceEnumerator is null)
        {
            return list;
        }

        string? defaultId = null;
        if (_defaultRenderDevice is not null)
        {
            defaultId = GetDeviceIdString(_defaultRenderDevice);
        }

        _deviceEnumerator.EnumAudioEndpoints(EDataFlow.eRender, DEVICE_STATE.DEVICE_STATE_ACTIVE, out IMMDeviceCollection collection);
        try
        {
            collection.GetCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                collection.Item(i, out IMMDevice device);
                try
                {
                    string id = GetDeviceIdString(device);
                    string name = GetDeviceFriendlyName(device, id);
                    float volume = 0f;
                    bool muted = false;

                    try
                    {
                        Guid iidVol = typeof(IAudioEndpointVolume).GUID;
                        device.Activate(iidVol, CLSCTX.CLSCTX_ALL, null, out object volObj);
                        if (volObj is IAudioEndpointVolume epVol)
                        {
                            try
                            {
                                epVol.GetMasterVolumeLevelScalar(out volume);
                                epVol.GetMute(out BOOL m);
                                muted = (bool)m;
                            }
                            finally
                            {
                                Marshal.ReleaseComObject(epVol);
                            }
                        }
                    }
                    catch
                    {
                        // Best-effort endpoint volume query.
                    }

                    list.Add(new AudioDeviceInfo(
                        Id: id,
                        Name: name,
                        IsDefault: string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase),
                        IsMuted: muted,
                        VolumeScalar: Math.Clamp(volume, 0f, 1f)));
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(collection);
        }

        return list;
    }

    public Task<IReadOnlyList<AudioSessionInfo>> GetAudioSessionsAsync(CancellationToken cancellationToken = default)
    {
        return _audioWorker.RunAsync<IReadOnlyList<AudioSessionInfo>>(GetAudioSessionsOnMta, cancellationToken);
    }

    private unsafe IReadOnlyList<AudioSessionInfo> GetAudioSessionsOnMta()
    {
        EnsureAudioInitializedOnMta();
        var sessions = new List<AudioSessionInfo>();
        if (_defaultRenderDevice is null)
        {
            return sessions;
        }

        Guid iidSessionMgr = typeof(IAudioSessionManager2).GUID;
        _defaultRenderDevice.Activate(iidSessionMgr, CLSCTX.CLSCTX_ALL, null, out object mgrObj);
        if (mgrObj is not IAudioSessionManager2 manager)
        {
            return sessions;
        }

        try
        {
            IAudioSessionEnumerator enumerator = manager.GetSessionEnumerator();
            try
            {
                enumerator.GetCount(out int count);
                for (int i = 0; i < count; i++)
                {
                    enumerator.GetSession(i, out IAudioSessionControl control);
                    try
                    {
                        if (control is not IAudioSessionControl2 control2)
                        {
                            continue;
                        }

                        control2.GetProcessId(out uint pid);
                        string sessionId = GetSessionInstanceId(control2, pid, i);
                        string displayName = GetSessionDisplayName(control, control2, pid);

                        float volume = 1.0f;
                        bool muted = false;
                        if (control is ISimpleAudioVolume simpleVol)
                        {
                            simpleVol.GetMasterVolume(out volume);
                            simpleVol.GetMute(out BOOL m);
                            muted = (bool)m;
                        }

                        float peak = 0f;
                        if (control is IAudioMeterInformation meter)
                        {
                            try
                            {
                                meter.GetPeakValue(out peak);
                            }
                            catch
                            {
                                peak = 0f;
                            }
                        }

                        sessions.Add(new AudioSessionInfo(
                            SessionId: sessionId,
                            ProcessId: (int)pid,
                            DisplayName: displayName,
                            VolumeScalar: Math.Clamp(volume, 0f, 1f),
                            IsMuted: muted,
                            PeakLevel: Math.Clamp(peak, 0f, 1f)));
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(control);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(enumerator);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }

        return sessions;
    }

    public Task SetAppSessionVolumeAsync(string sessionId, float scalarVolume, CancellationToken cancellationToken = default)
    {
        float clamped = Math.Clamp(scalarVolume, 0f, 1f);
        return _audioWorker.RunAsync(() => SetAppSessionVolumeOnMta(sessionId, clamped), cancellationToken);
    }

    private unsafe void SetAppSessionVolumeOnMta(string sessionId, float clamped)
    {
        ModifyAudioSessionOnMta(sessionId, simpleVol =>
        {
            Guid ctx = Guid.Empty;
            simpleVol.SetMasterVolume(clamped, &ctx);
        });
    }

    public Task ToggleAppSessionMuteAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        return _audioWorker.RunAsync(() => ToggleAppSessionMuteOnMta(sessionId), cancellationToken);
    }

    private unsafe void ToggleAppSessionMuteOnMta(string sessionId)
    {
        ModifyAudioSessionOnMta(sessionId, simpleVol =>
        {
            simpleVol.GetMute(out BOOL muted);
            Guid ctx = Guid.Empty;
            simpleVol.SetMute(!(bool)muted, &ctx);
        });
    }

    public Task<bool> ToggleMicrophoneMuteAsync(CancellationToken cancellationToken = default)
    {
        return _audioWorker.RunAsync(ToggleMicrophoneMuteOnMta, cancellationToken);
    }

    private unsafe bool ToggleMicrophoneMuteOnMta()
    {
        EnsureAudioInitializedOnMta();
        if (_deviceEnumerator is null)
        {
            return false;
        }

        IMMDevice? captureDevice = null;
        try
        {
            _deviceEnumerator.GetDefaultAudioEndpoint(EDataFlow.eCapture, ERole.eCommunications, out captureDevice);
        }
        catch
        {
            try
            {
                _deviceEnumerator.GetDefaultAudioEndpoint(EDataFlow.eCapture, ERole.eConsole, out captureDevice);
            }
            catch
            {
                return false;
            }
        }

        if (captureDevice is null)
        {
            return false;
        }

        try
        {
            Guid iidVol = typeof(IAudioEndpointVolume).GUID;
            captureDevice.Activate(iidVol, CLSCTX.CLSCTX_ALL, null, out object volObj);
            if (volObj is not IAudioEndpointVolume micVol)
            {
                return false;
            }

            try
            {
                micVol.GetMute(out BOOL muted);
                bool nextMuted = !(bool)muted;
                Guid ctx = Guid.Empty;
                micVol.SetMute(nextMuted, &ctx);
                return nextMuted;
            }
            finally
            {
                Marshal.ReleaseComObject(micVol);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(captureDevice);
        }
    }

    private void InitializeAudioOnMtaThread()
    {
        if (_deviceEnumerator is not null)
        {
            return;
        }

        try
        {
            _deviceEnumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            _deviceNotificationClient = new AudioDeviceNotificationClient(this);
            _deviceEnumerator.RegisterEndpointNotificationCallback(_deviceNotificationClient);
            BindDefaultRenderEndpointOnMta();
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Core Audio (WASAPI) initialization failed.");
        }
    }

    private void EnsureAudioInitializedOnMta()
    {
        if (_deviceEnumerator is null)
        {
            InitializeAudioOnMtaThread();
        }
    }

    private unsafe void BindDefaultRenderEndpointOnMta()
    {
        ReleaseDefaultRenderEndpointOnMta();

        if (_deviceEnumerator is null)
        {
            return;
        }

        try
        {
            _deviceEnumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out _defaultRenderDevice);
            if (_defaultRenderDevice is null)
            {
                return;
            }

            Guid iidVol = typeof(IAudioEndpointVolume).GUID;
            _defaultRenderDevice.Activate(iidVol, CLSCTX.CLSCTX_ALL, null, out object volObj);
            _defaultEndpointVolume = volObj as IAudioEndpointVolume;

            if (_defaultEndpointVolume is not null)
            {
                _volumeCallback = new AudioEndpointVolumeCallback(this);
                _defaultEndpointVolume.RegisterControlChangeNotify(_volumeCallback);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "No active default render audio endpoint available.");
            ReleaseDefaultRenderEndpointOnMta();
        }
    }

    private void ReleaseDefaultRenderEndpointOnMta()
    {
        if (_defaultEndpointVolume is not null)
        {
            if (_volumeCallback is not null)
            {
                try
                {
                    _defaultEndpointVolume.UnregisterControlChangeNotify(_volumeCallback);
                }
                catch
                {
                    // Endpoint may already be disconnected.
                }

                _volumeCallback = null;
            }

            Marshal.ReleaseComObject(_defaultEndpointVolume);
            _defaultEndpointVolume = null;
        }

        if (_defaultRenderDevice is not null)
        {
            Marshal.ReleaseComObject(_defaultRenderDevice);
            _defaultRenderDevice = null;
        }
    }

    private unsafe void ModifyAudioSessionOnMta(string sessionId, Action<ISimpleAudioVolume> action)
    {
        EnsureAudioInitializedOnMta();
        if (_defaultRenderDevice is null || string.IsNullOrWhiteSpace(sessionId))
        {
            return;
        }

        Guid iidSessionMgr = typeof(IAudioSessionManager2).GUID;
        _defaultRenderDevice.Activate(iidSessionMgr, CLSCTX.CLSCTX_ALL, null, out object mgrObj);
        if (mgrObj is not IAudioSessionManager2 manager)
        {
            return;
        }

        try
        {
            IAudioSessionEnumerator enumerator = manager.GetSessionEnumerator();
            try
            {
                enumerator.GetCount(out int count);
                for (int i = 0; i < count; i++)
                {
                    enumerator.GetSession(i, out IAudioSessionControl control);
                    try
                    {
                        if (control is not IAudioSessionControl2 control2)
                        {
                            continue;
                        }

                        control2.GetProcessId(out uint pid);
                        string id = GetSessionInstanceId(control2, pid, i);
                        if (string.Equals(id, sessionId, StringComparison.OrdinalIgnoreCase) &&
                            control is ISimpleAudioVolume simpleVol)
                        {
                            action(simpleVol);
                            break;
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(control);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(enumerator);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }
    }

    private void OnWasapiVolumeChanged(float volumeScalar, bool isMuted)
    {
        var evt = new VolumeChangedEvent(Math.Clamp(volumeScalar, 0f, 1f), isMuted);
        _ = Task.Run(async () =>
        {
            try
            {
                await _eventBus.PublishAsync(evt);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Error publishing VolumeChangedEvent.");
            }
        });
    }

    private void OnDefaultAudioDeviceChanged()
    {
        if (_disposed)
        {
            return;
        }

        _ = _audioWorker.RunAsync(BindDefaultRenderEndpointOnMta);
    }

    private static unsafe string GetDeviceIdString(IMMDevice device)
    {
        device.GetId(out PWSTR idPtr);
        try
        {
            return idPtr.ToString();
        }
        finally
        {
            Marshal.FreeCoTaskMem((nint)idPtr.Value);
        }
    }

    private static unsafe string GetDeviceFriendlyName(IMMDevice device, string fallback)
    {
        try
        {
            device.OpenPropertyStore(STGM.STGM_READ, out IPropertyStore store);
            try
            {
                PROPERTYKEY key = PInvoke.PKEY_Device_FriendlyName;
                store.GetValue(key, out PROPVARIANT prop);
                try
                {
                    if (prop.Anonymous.Anonymous.vt == VARENUM.VT_LPWSTR)
                    {
                        string? name = prop.Anonymous.Anonymous.Anonymous.pwszVal.ToString();
                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            return name;
                        }
                    }
                }
                finally
                {
                    PInvoke.PropVariantClear(ref prop);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(store);
            }
        }
        catch
        {
            // Fallback to device ID.
        }

        return fallback;
    }

    private static unsafe string GetSessionInstanceId(IAudioSessionControl2 control2, uint pid, int fallbackIndex)
    {
        try
        {
            control2.GetSessionInstanceIdentifier(out PWSTR ptr);
            try
            {
                string id = ptr.ToString();
                if (!string.IsNullOrWhiteSpace(id))
                {
                    return id;
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem((nint)ptr.Value);
            }
        }
        catch
        {
            // Ignore and use fallback.
        }

        return $"pid:{pid}:idx:{fallbackIndex}";
    }

    private static unsafe string GetSessionDisplayName(IAudioSessionControl control, IAudioSessionControl2 control2, uint pid)
    {
        try
        {
            if (control2.IsSystemSoundsSession() == 0)
            {
                return "System Sounds";
            }
        }
        catch
        {
            // Ignore.
        }

        try
        {
            control.GetDisplayName(out PWSTR ptr);
            try
            {
                string name = ptr.ToString();
                if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith('@'))
                {
                    return name;
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem((nint)ptr.Value);
            }
        }
        catch
        {
            // Ignore.
        }

        if (pid > 0)
        {
            try
            {
                using Process p = Process.GetProcessById((int)pid);
                if (!string.IsNullOrWhiteSpace(p.ProcessName))
                {
                    return p.ProcessName;
                }
            }
            catch
            {
                // Process may have exited or require higher privilege.
            }
        }

        return $"App ({pid})";
    }

    // =========================================================================
    // Hybrid Brightness (WMI eDP + DDC/CI external, latest-wins + 70ms debounce + 500ms timeout)
    // =========================================================================

    public async Task<int?> GetBrightnessAsync(nint hMonitor, CancellationToken cancellationToken = default)
    {
        if (hMonitor == 0)
        {
            int? wmi = await RunWithTimeoutAsync(() => TryGetWmiBrightness(), BrightnessHardwareTimeout, cancellationToken);
            if (wmi.HasValue)
            {
                return wmi.Value;
            }

            // Desktop / external monitor fallback: resolve primary HMONITOR and try DDC/CI
            hMonitor = GetPrimaryMonitorHandle();
            if (hMonitor == 0)
            {
                return null;
            }
        }

        if (!_ddcUnsupportedMonitors.ContainsKey(hMonitor))
        {
            int? ddc = await RunWithTimeoutAsync(() => TryGetDdcBrightness(hMonitor), BrightnessHardwareTimeout, cancellationToken);
            if (ddc.HasValue)
            {
                return ddc.Value;
            }
        }

        if (IsPrimaryOrSingleMonitor(hMonitor))
        {
            return await RunWithTimeoutAsync(() => TryGetWmiBrightness(), BrightnessHardwareTimeout, cancellationToken);
        }

        return null;
    }

    public Task<bool> SetBrightnessAsync(nint hMonitor, int percentage, CancellationToken cancellationToken = default)
    {
        int clamped = Math.Clamp(percentage, 0, 100);

        // Ensure background brightness worker is running even if StartAsync wasn't called yet.
        if (_brightnessWorkerTask is null)
        {
            _brightnessWorkerTask = Task.Run(() => RunBrightnessWorkerLoopAsync(_lifecycleCts.Token), CancellationToken.None);
        }

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var nextReq = new PendingBrightnessRequest(hMonitor, clamped, DateTime.UtcNow, tcs);

        _pendingBrightness.AddOrUpdate(
            hMonitor,
            nextReq,
            (_, existing) =>
            {
                // Latest-wins: supersede earlier debounced write cleanly without reporting a hardware error.
                existing.Completion.TrySetResult(true);
                return nextReq;
            });

        _brightnessSignal.Release();

        if (cancellationToken.CanBeCanceled)
        {
            cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
        }

        return tcs.Task;
    }

    private async Task RunBrightnessWorkerLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _brightnessSignal.WaitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            // 70 ms debounce window to coalesce rapid slider / wheel drags (latest-wins).
            try
            {
                await Task.Delay(BrightnessDebounce, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            // Drain any extra signal tokens accumulated during the debounce window.
            while (_brightnessSignal.CurrentCount > 0)
            {
                _brightnessSignal.Wait(0, ct);
            }

            foreach (nint key in _pendingBrightness.Keys)
            {
                if (!_pendingBrightness.TryRemove(key, out PendingBrightnessRequest? req))
                {
                    continue;
                }

                bool ok = await ApplyBrightnessHardwareAsync(req.HMonitor, req.Percentage, ct);
                req.Completion.TrySetResult(ok);

                if (ok)
                {
                    try
                    {
                        await _eventBus.PublishAsync(new BrightnessChangedEvent(req.HMonitor, req.Percentage), ct);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogDebug(ex, "Error publishing BrightnessChangedEvent.");
                    }
                }
            }
        }
    }

    private async Task<bool> ApplyBrightnessHardwareAsync(nint hMonitor, int percentage, CancellationToken ct)
    {
        if (hMonitor == 0)
        {
            bool? wmiDirect = await RunWithTimeoutAsync<bool>(() => TrySetWmiBrightness(percentage), BrightnessHardwareTimeout, ct);
            if (wmiDirect == true)
            {
                return true;
            }

            hMonitor = GetPrimaryMonitorHandle();
        }

        if (hMonitor != 0 && !_ddcUnsupportedMonitors.ContainsKey(hMonitor))
        {
            bool? ddcResult = await RunWithTimeoutAsync<bool>(() => TrySetDdcBrightness(hMonitor, percentage), BrightnessHardwareTimeout, ct);
            if (ddcResult == true)
            {
                return true;
            }
        }

        if (hMonitor != 0 && IsPrimaryOrSingleMonitor(hMonitor))
        {
            bool? wmiResult = await RunWithTimeoutAsync<bool>(() => TrySetWmiBrightness(percentage), BrightnessHardwareTimeout, ct);
            return wmiResult == true;
        }

        return false;
    }

    private unsafe int? TryGetDdcBrightness(nint hMonitor)
    {
        var hm = new HMONITOR(hMonitor);
        if (!PInvoke.GetNumberOfPhysicalMonitorsFromHMONITOR(hm, out uint count) || count == 0)
        {
            _ddcUnsupportedMonitors[hMonitor] = true;
            return null;
        }

        var physicalMonitors = new PHYSICAL_MONITOR[count];
        fixed (PHYSICAL_MONITOR* pMonitors = physicalMonitors)
        {
            if (!PInvoke.GetPhysicalMonitorsFromHMONITOR(hm, count, pMonitors))
            {
                _ddcUnsupportedMonitors[hMonitor] = true;
                return null;
            }

            try
            {
                uint min = 0, current = 0, max = 0;
                if (PInvoke.GetMonitorBrightness(pMonitors[0].hPhysicalMonitor, &min, &current, &max) != 0 && max > min)
                {
                    double pct = (current - min) * 100.0 / (max - min);
                    return Math.Clamp((int)Math.Round(pct), 0, 100);
                }

                // Unsupported DDC/CI or HDR-locked monitor: disable gracefully.
                _ddcUnsupportedMonitors[hMonitor] = true;
                return null;
            }
            finally
            {
                PInvoke.DestroyPhysicalMonitors(count, pMonitors);
            }
        }
    }

    private unsafe bool TrySetDdcBrightness(nint hMonitor, int percentage)
    {
        var hm = new HMONITOR(hMonitor);
        if (!PInvoke.GetNumberOfPhysicalMonitorsFromHMONITOR(hm, out uint count) || count == 0)
        {
            _ddcUnsupportedMonitors[hMonitor] = true;
            return false;
        }

        var physicalMonitors = new PHYSICAL_MONITOR[count];
        fixed (PHYSICAL_MONITOR* pMonitors = physicalMonitors)
        {
            if (!PInvoke.GetPhysicalMonitorsFromHMONITOR(hm, count, pMonitors))
            {
                _ddcUnsupportedMonitors[hMonitor] = true;
                return false;
            }

            try
            {
                uint min = 0, current = 0, max = 0;
                if (PInvoke.GetMonitorBrightness(pMonitors[0].hPhysicalMonitor, &min, &current, &max) == 0 || max <= min)
                {
                    _ddcUnsupportedMonitors[hMonitor] = true;
                    return false;
                }

                uint target = min + (uint)Math.Round((max - min) * (percentage / 100.0));
                if (PInvoke.SetMonitorBrightness(pMonitors[0].hPhysicalMonitor, target) != 0)
                {
                    return true;
                }

                _ddcUnsupportedMonitors[hMonitor] = true;
                return false;
            }
            finally
            {
                PInvoke.DestroyPhysicalMonitors(count, pMonitors);
            }
        }
    }

    private static int? TryGetWmiBrightness()
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\wmi");
            var query = new ObjectQuery("SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active = TRUE");
            using var searcher = new ManagementObjectSearcher(scope, query);
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    if (obj["CurrentBrightness"] is not null)
                    {
                        return Math.Clamp(Convert.ToInt32(obj["CurrentBrightness"], CultureInfo.InvariantCulture), 0, 100);
                    }
                }
            }
        }
        catch
        {
            // Desktop PCs without internal eDP panels do not expose WmiMonitorBrightness.
        }

        return null;
    }

    private static bool TrySetWmiBrightness(int percentage)
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\wmi");
            var query = new ObjectQuery("SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE");
            using var searcher = new ManagementObjectSearcher(scope, query);
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    obj.InvokeMethod("WmiSetBrightness", [1u, (byte)percentage]);
                    return true;
                }
            }
        }
        catch
        {
            // WMI brightness unavailable.
        }

        return false;
    }

    private static unsafe nint GetPrimaryMonitorHandle()
    {
        return (nint)PInvoke.MonitorFromWindow(HWND.Null, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY).Value;
    }

    private static unsafe bool IsPrimaryOrSingleMonitor(nint hMonitor)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (PInvoke.GetMonitorInfo(new HMONITOR(hMonitor), ref info))
        {
            return (info.dwFlags & MonitorInfoPrimaryFlag) != 0;
        }

        return false;
    }

    private static async Task<T?> RunWithTimeoutAsync<T>(Func<T?> work, TimeSpan timeout, CancellationToken ct)
        where T : struct
    {
        Task<T?> task = Task.Run(work, CancellationToken.None);
        Task delayTask = Task.Delay(timeout, ct);
        Task completed = await Task.WhenAny(task, delayTask);
        if (completed == task)
        {
            return await task;
        }

        return null;
    }

    // =========================================================================
    // Power & Battery
    // =========================================================================

    public PowerStatusSnapshot GetPowerStatus()
    {
        bool hasBattery = false;
        bool isOnAc = true;
        bool isCharging = false;
        int percent = 100;
        TimeSpan? remaining = null;

        if (PInvoke.GetSystemPowerStatus(out SYSTEM_POWER_STATUS status))
        {
            isOnAc = status.ACLineStatus == 1;
            hasBattery = status.BatteryFlag != 128 && status.BatteryFlag != 255;
            isCharging = hasBattery && (status.BatteryFlag & 8) != 0;
            percent = status.BatteryLifePercent <= 100 ? status.BatteryLifePercent : (hasBattery ? 0 : 100);
            if (status.BatteryLifeTime != uint.MaxValue && status.BatteryLifeTime > 0)
            {
                remaining = TimeSpan.FromSeconds(status.BatteryLifeTime);
            }
        }

        bool energySaver = false;
        try
        {
            energySaver = PowerManager.EnergySaverStatus == EnergySaverStatus.On;
        }
        catch
        {
            // Ignore if unavailable.
        }

        return new PowerStatusSnapshot(
            HasBattery: hasBattery,
            IsOnAcPower: isOnAc,
            IsCharging: isCharging,
            BatteryPercent: percent,
            EstimatedRemaining: remaining,
            IsEnergySaverActive: energySaver);
    }

    private void OnPowerManagerChanged(object? sender, object e)
    {
        if (_disposed)
        {
            return;
        }

        PowerStatusSnapshot snapshot = GetPowerStatus();
        _ = Task.Run(async () =>
        {
            try
            {
                await _eventBus.PublishAsync(new PowerStatusChangedEvent(snapshot));
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Error publishing PowerStatusChangedEvent.");
            }
        });
    }

    // =========================================================================
    // Wi-Fi / Connectivity (Passive, Win11 24H2+ Location-safe)
    // =========================================================================

    public NetworkStatusSnapshot GetNetworkStatus()
    {
        try
        {
            ConnectionProfile? profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile is null)
            {
                return new NetworkStatusSnapshot(
                    IsConnected: false,
                    HasInternet: false,
                    ConnectionType: "Offline",
                    SignalBars: null,
                    SsidOrNull: null,
                    LocationPermissionRequiredForSsid: false);
            }

            NetworkConnectivityLevel level = profile.GetNetworkConnectivityLevel();
            bool isConnected = level != NetworkConnectivityLevel.None;
            bool hasInternet = level == NetworkConnectivityLevel.InternetAccess;

            uint ianaType = profile.NetworkAdapter?.IanaInterfaceType ?? 0;
            bool isWifi = profile.IsWlanConnectionProfile || ianaType == 71;
            string connectionType = ianaType switch
            {
                71 => "Wi-Fi",
                6 => "Ethernet",
                243 or 244 => "Cellular",
                _ => isWifi ? "Wi-Fi" : (profile.IsWwanConnectionProfile ? "Cellular" : "Network")
            };

            byte? signalBars = profile.GetSignalBars();
            string? ssid = null;
            bool locationRequired = false;

            if (isWifi)
            {
                try
                {
                    ssid = profile.WlanConnectionProfileDetails?.GetConnectedSsid();
                    if (string.IsNullOrWhiteSpace(ssid))
                    {
                        ssid = null;
                        locationRequired = true;
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    ssid = null;
                    locationRequired = true;
                }
                catch
                {
                    ssid = null;
                    locationRequired = true;
                }
            }

            return new NetworkStatusSnapshot(
                IsConnected: isConnected,
                HasInternet: hasInternet,
                ConnectionType: connectionType,
                SignalBars: signalBars,
                SsidOrNull: ssid,
                LocationPermissionRequiredForSsid: locationRequired);
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Failed to query NetworkInformation.GetInternetConnectionProfile.");
            return new NetworkStatusSnapshot(false, false, "Unknown", null, null, false);
        }
    }

    private void OnNetworkStatusChanged(object? sender)
    {
        if (_disposed)
        {
            return;
        }

        NetworkStatusSnapshot snapshot = GetNetworkStatus();
        _ = Task.Run(async () =>
        {
            try
            {
                await _eventBus.PublishAsync(new NetworkStatusChangedEvent(snapshot));
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Error publishing NetworkStatusChangedEvent.");
            }
        });
    }

    // =========================================================================
    // Bluetooth & Headset Battery (WinRT PnP, zero UAC)
    // =========================================================================

    public async Task<IReadOnlyList<BluetoothDeviceBatteryInfo>> GetBluetoothDevicesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var results = new List<BluetoothDeviceBatteryInfo>();

        try
        {
            string[] properties =
            [
                PnpBatteryPropertyKey,
                PnpDisplayNameKey,
                PnpIsConnectedKey,
                PnpContainerIdKey
            ];

            PnpObjectCollection objects = await PnpObject.FindAllAsync(PnpObjectType.Device, properties);
            var seenContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (PnpObject pnp in objects)
            {
                cancellationToken.ThrowIfCancellationRequested();

                bool hasBatteryProp = pnp.Properties.TryGetValue(PnpBatteryPropertyKey, out object? batteryObj) && batteryObj is not null;
                bool isBluetoothId = pnp.Id.Contains("BTH", StringComparison.OrdinalIgnoreCase);

                if (!hasBatteryProp && !isBluetoothId)
                {
                    continue;
                }

                byte? batteryPercent = null;
                if (hasBatteryProp)
                {
                    try
                    {
                        int raw = Convert.ToInt32(batteryObj, CultureInfo.InvariantCulture);
                        if (raw is >= 0 and <= 100)
                        {
                            batteryPercent = (byte)raw;
                        }
                    }
                    catch
                    {
                        // Ignore malformed battery values.
                    }
                }

                string name = pnp.Properties.TryGetValue(PnpDisplayNameKey, out object? nameObj) && nameObj is string s && !string.IsNullOrWhiteSpace(s)
                    ? s
                    : pnp.Id;

                bool isConnected = pnp.Properties.TryGetValue(PnpIsConnectedKey, out object? connObj) && connObj is bool b && b;

                // Deduplicate sibling PnP nodes sharing the same container when a battery reading is already captured.
                string dedupKey = pnp.Properties.TryGetValue(PnpContainerIdKey, out object? cidObj) && cidObj is not null
                    ? $"{cidObj}:{hasBatteryProp}"
                    : pnp.Id;

                if (!hasBatteryProp && !isConnected)
                {
                    continue;
                }

                if (!seenContainers.Add(dedupKey))
                {
                    continue;
                }

                results.Add(new BluetoothDeviceBatteryInfo(
                    DeviceId: pnp.Id,
                    Name: name,
                    BatteryPercent: batteryPercent,
                    IsConnected: isConnected || hasBatteryProp,
                    Source: hasBatteryProp ? "WinRT.Pnp.Battery" : "WinRT.Pnp"));
            }
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Bluetooth PnP battery enumeration failed.");
        }

        return results;
    }

    // =========================================================================
    // Shell Thumbnails (IShellItemImageFactory::GetImage, 2-phase STA, UNC blocked)
    // =========================================================================

    public Task<RawImageBuffer?> ExtractShellThumbnailAsync(string filePath, int targetPx, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || targetPx <= 0)
        {
            return Task.FromResult<RawImageBuffer?>(null);
        }

        // Security invariant: block UNC network paths to prevent SMB/NTLM leaks and stalls.
        if (filePath.StartsWith(@"\\", StringComparison.Ordinal) ||
            filePath.StartsWith("//", StringComparison.Ordinal))
        {
            return Task.FromResult<RawImageBuffer?>(null);
        }

        if (!File.Exists(filePath) && !Directory.Exists(filePath))
        {
            return Task.FromResult<RawImageBuffer?>(null);
        }

        int clampedPx = Math.Clamp(targetPx, 16, 512);

        return _shellStaWorker.RunAsync<RawImageBuffer?>(() => ExtractShellThumbnailOnSta(filePath, clampedPx), cancellationToken);
    }

    private static unsafe RawImageBuffer? ExtractShellThumbnailOnSta(string filePath, int clampedPx)
    {
        Guid iidFactory = typeof(IShellItemImageFactory).GUID;
        HRESULT hr = PInvoke.SHCreateItemFromParsingName(filePath, null, iidFactory, out object? factoryObj);
        if (hr.Failed || factoryObj is not IShellItemImageFactory factory)
        {
            return null;
        }

        try
        {
            var size = new SIZE { cx = clampedPx, cy = clampedPx };
            HBITMAP hBitmap = HBITMAP.Null;

            try
            {
                // Phase 1: fast cache-only lookup.
                try
                {
                    factory.GetImage(size, SIIGBF.SIIGBF_INCACHEONLY | SIIGBF.SIIGBF_BIGGERSIZEOK, &hBitmap);
                }
                catch (COMException)
                {
                    hBitmap = HBITMAP.Null;
                }

                // Phase 2: async fallback generation on dedicated STA thread.
                if (hBitmap == HBITMAP.Null)
                {
                    try
                    {
                        factory.GetImage(size, SIIGBF.SIIGBF_RESIZETOFIT, &hBitmap);
                    }
                    catch (COMException)
                    {
                        hBitmap = HBITMAP.Null;
                    }
                }

                if (hBitmap == HBITMAP.Null)
                {
                    return null;
                }

                return GdiBitmapHelper.ExtractBgra32FromHBitmap(hBitmap);
            }
            finally
            {
                if (hBitmap != HBITMAP.Null)
                {
                    PInvoke.DeleteObject(hBitmap);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    // =========================================================================
    // Awake Mode (SetThreadExecutionState on persistent thread)
    // =========================================================================

    public void SetAwakeMode(bool keepScreenAwake)
    {
        if (_disposed)
        {
            return;
        }

        _isAwakeModeActive = keepScreenAwake;

        // Execute on our persistent STA worker thread so ES_CONTINUOUS remains anchored to a live thread.
        _shellStaWorker.RunAsync(() =>
        {
            EXECUTION_STATE flags = keepScreenAwake
                ? EXECUTION_STATE.ES_CONTINUOUS | EXECUTION_STATE.ES_DISPLAY_REQUIRED | EXECUTION_STATE.ES_SYSTEM_REQUIRED
                : EXECUTION_STATE.ES_CONTINUOUS;

            PInvoke.SetThreadExecutionState(flags);
        }).GetAwaiter().GetResult();
    }

    // =========================================================================
    // Disposal
    // =========================================================================

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            PowerManager.EnergySaverStatusChanged -= OnPowerManagerChanged;
            PowerManager.PowerSupplyStatusChanged -= OnPowerManagerChanged;
            PowerManager.RemainingChargePercentChanged -= OnPowerManagerChanged;
        }
        catch
        {
            // Ignore during shutdown.
        }

        try
        {
            NetworkInformation.NetworkStatusChanged -= OnNetworkStatusChanged;
        }
        catch
        {
            // Ignore during shutdown.
        }

        if (_isAwakeModeActive)
        {
            try
            {
                await _shellStaWorker.RunAsync(() => PInvoke.SetThreadExecutionState(EXECUTION_STATE.ES_CONTINUOUS));
            }
            catch
            {
                // Ignore during shutdown.
            }

            _isAwakeModeActive = false;
        }

        _lifecycleCts.Cancel();
        if (_brightnessWorkerTask is not null)
        {
            try
            {
                await _brightnessWorkerTask.WaitAsync(TimeSpan.FromSeconds(1));
            }
            catch
            {
                // Ignore shutdown timeout/cancellation.
            }
        }

        foreach (PendingBrightnessRequest pending in _pendingBrightness.Values)
        {
            pending.Completion.TrySetResult(false);
        }
        _pendingBrightness.Clear();

        try
        {
            await _audioWorker.RunAsync(() =>
            {
                ReleaseDefaultRenderEndpointOnMta();
                if (_deviceEnumerator is not null)
                {
                    if (_deviceNotificationClient is not null)
                    {
                        try
                        {
                            _deviceEnumerator.UnregisterEndpointNotificationCallback(_deviceNotificationClient);
                        }
                        catch
                        {
                            // Ignore.
                        }

                        _deviceNotificationClient = null;
                    }

                    Marshal.ReleaseComObject(_deviceEnumerator);
                    _deviceEnumerator = null;
                }
            });
        }
        catch
        {
            // Ignore during shutdown.
        }

        _audioWorker.Dispose();
        _shellStaWorker.Dispose();
        _brightnessSignal.Dispose();
        _lifecycleCts.Dispose();
    }

    private sealed record PendingBrightnessRequest(
        nint HMonitor,
        int Percentage,
        DateTime EnqueuedUtc,
        TaskCompletionSource<bool> Completion);

    [ComVisible(true)]
    private sealed class AudioEndpointVolumeCallback : IAudioEndpointVolumeCallback
    {
        private readonly SystemIntegrationProvider _owner;

        public AudioEndpointVolumeCallback(SystemIntegrationProvider owner)
        {
            _owner = owner;
        }

        public unsafe void OnNotify(AUDIO_VOLUME_NOTIFICATION_DATA* pNotify)
        {
            if (pNotify is null)
            {
                return;
            }

            _owner.OnWasapiVolumeChanged(pNotify->fMasterVolume, (bool)pNotify->bMuted);
        }
    }

    [ComVisible(true)]
    private sealed class AudioDeviceNotificationClient : IMMNotificationClient
    {
        private readonly SystemIntegrationProvider _owner;

        public AudioDeviceNotificationClient(SystemIntegrationProvider owner)
        {
            _owner = owner;
        }

        public void OnDeviceStateChanged(PCWSTR pwstrDeviceId, DEVICE_STATE dwNewState) { }
        public void OnDeviceAdded(PCWSTR pwstrDeviceId) { }
        public void OnDeviceRemoved(PCWSTR pwstrDeviceId) { }
        public void OnPropertyValueChanged(PCWSTR pwstrDeviceId, PROPERTYKEY key) { }

        public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, PCWSTR pwstrDefaultDeviceId)
        {
            if (flow == EDataFlow.eRender && role == ERole.eConsole)
            {
                _owner.OnDefaultAudioDeviceChanged();
            }
        }
    }
}
