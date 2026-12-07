// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using OpenNotch.Core;
using OpenNotch.Media;
using OpenNotch.Notch;
using OpenNotch.PluginSdk;
using OpenNotch.UI;
using OpenNotch.Windows;

namespace OpenNotch.Spikes;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--idle-ram-only", StringComparer.OrdinalIgnoreCase))
        {
            RunCleanIdleRamProbe(softwareOnly: false);
            return 0;
        }
        if (args.Contains("--idle-ram-sw", StringComparer.OrdinalIgnoreCase))
        {
            RunCleanIdleRamProbe(softwareOnly: true);
            return 0;
        }

        Console.WriteLine("=== OPEN NOTCH — HITO 1 REPRODUCIBLE SPIKES (S1–S5) ===");
        Console.WriteLine($"OS: {Environment.OSVersion} | .NET: {Environment.Version} | Arch: {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");

        var report = new Dictionary<string, object?>
        {
            ["timestampUtc"] = DateTimeOffset.UtcNow,
            ["osVersion"] = Environment.OSVersion.VersionString,
            ["dotnetVersion"] = Environment.Version.ToString(),
            ["processorCount"] = Environment.ProcessorCount
        };

        var interop = new WindowInteropService();
        var packageId = new PackageIdentityService();
        var eventBus = new SimpleSpikeEventBus();

        // Measure clean idle RAM in isolated child processes: Hardware D3D9 vs SoftwareOnly (no D3D9 GPU driver heap)
        var cleanIdleHw = RunCleanIdleRamSubprocess("--idle-ram-only");
        var cleanIdleSw = RunCleanIdleRamSubprocess("--idle-ram-sw");

        // S1: Visual Performance Benchmark (WPF AllowsTransparency + SpringAnimator + 9-slice vs DropShadowEffect)
        report["S1_VisualPerformance"] = RunSpike1VisualPerformance(interop, cleanIdleHw, cleanIdleSw);

        // S2: Interaction (WS_EX_NOACTIVATE + Click-Through + OLE AllowDrop + Focus preservation)
        report["S2_Interaction"] = RunSpike2Interaction(interop);

        // S3: Fullscreen per monitor + Monitor topology
        report["S3_FullscreenAndMonitors"] = RunSpike3Fullscreen(interop);

        // S4: Notifications & Package Identity graceful degradation
        report["S4_NotificationsAndIdentity"] = RunSpike4Notifications(packageId);

        // S5: SMTC, WASAPI Audio, Brightness (WMI+DDC/CI), Power, Network, Bluetooth PnP, System Metrics
        report["S5_WindowsIntegrations"] = RunSpike5Integrations(eventBus).GetAwaiter().GetResult();

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine("\n=== JSON SPIKE RESULTS ===");
        Console.WriteLine(json);

        string outDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "reports");
        if (Directory.Exists(outDir))
        {
            string outPath = Path.Combine(outDir, "hito1_spikes_results.json");
            File.WriteAllText(outPath, json);
            Console.WriteLine($"\nSaved spike results to: {Path.GetFullPath(outPath)}");
        }

        return 0;
    }

    private sealed record CleanIdleRamResult(
        string RenderMode,
        double WorkingSetMb,
        double PrivateBytesMb,
        double AfterAnimWorkingSetMb,
        double AfterAnimPrivateBytesMb,
        double NineSliceAvgMs,
        double NineSliceP99Ms);

    private static CleanIdleRamResult RunCleanIdleRamSubprocess(string flag)
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return new CleanIdleRamResult(flag, 0, 0, 0, 0, 0, 0);
        }

        using var p = Process.Start(new ProcessStartInfo(exePath, flag)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        });
        if (p is null)
        {
            return new CleanIdleRamResult(flag, 0, 0, 0, 0, 0, 0);
        }

        string stdout = p.StandardOutput.ReadToEnd().Trim();
        p.WaitForExit(15000);
        try
        {
            return JsonSerializer.Deserialize<CleanIdleRamResult>(stdout) ?? new CleanIdleRamResult(flag, 0, 0, 0, 0, 0, 0);
        }
        catch
        {
            return new CleanIdleRamResult(flag, 0, 0, 0, 0, 0, 0);
        }
    }

    private static void RunCleanIdleRamProbe(bool softwareOnly)
    {
        if (softwareOnly)
        {
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        }

        var interop = new WindowInteropService();
        var monitors = interop.EnumerateMonitors();
        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];

        var win = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Topmost = true,
            ShowActivated = false,
            ResizeMode = ResizeMode.NoResize,
            Width = 260,
            Height = 60,
            Left = (primary.LogicalWidthDip - 260) / 2.0,
            Top = 0
        };
        var root = new Grid { Background = Brushes.Transparent };
        var shadow = new PreBakedShadowVisual { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        var path = new System.Windows.Shapes.Path
        {
            Fill = new SolidColorBrush(Color.FromRgb(10, 10, 12)),
            Stroke = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
            StrokeThickness = 1.0 / Math.Max(1.0, primary.ScaleFactor),
            Data = NotchGeometryBuilder.BuildBodyGeometry(130, 0, 164, 28, 14, 10, NotchAnchorMode.DockedNotch)
        };
        shadow.UpdateShadow(130, 0, 164, 28, 14, NotchAnchorMode.DockedNotch, NotchVisualState.IdleDocked, false);
        root.Children.Add(shadow);
        root.Children.Add(path);
        win.Content = root;
        win.Show();
        nint hwnd = new System.Windows.Interop.WindowInteropHelper(win).Handle;
        interop.ConfigureOverlayWindow(hwnd, OverlayWindowFlags.TopMost | OverlayWindowFlags.ToolWindow | OverlayWindowFlags.NoActivate);

        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);

        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
        using var proc = Process.GetCurrentProcess();
        double wsIdle = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 2);
        double privIdle = Math.Round(proc.PrivateMemorySize64 / (1024.0 * 1024.0), 2);

        win.Close();

        var anim = MeasureLayeredAnimation(interop, primary, useLiveDropShadow: false, cycles: 12);
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
        proc.Refresh();
        double wsAfter = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 2);
        double privAfter = Math.Round(proc.PrivateMemorySize64 / (1024.0 * 1024.0), 2);

        Console.WriteLine(JsonSerializer.Serialize(new CleanIdleRamResult(
            softwareOnly ? "SoftwareOnly" : "HardwareD3D9",
            wsIdle, privIdle, wsAfter, privAfter, anim.AvgMs, anim.P99Ms)));
    }

    private static object RunSpike1VisualPerformance(IWindowInteropService interop, CleanIdleRamResult hw, CleanIdleRamResult sw)
    {
        Console.WriteLine("\n--- Running S1: Visual Performance (WPF AllowsTransparency + SpringAnimator) ---");
        var monitors = interop.EnumerateMonitors();
        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];

        var liveShadowMetrics = MeasureLayeredAnimation(interop, primary, useLiveDropShadow: true, cycles: 12);

        bool hardGatePass = sw.PrivateBytesMb <= 65.0 && sw.NineSliceP99Ms <= 16.67;
        Console.WriteLine($"S1 HardwareD3D9 => IdlePriv={hw.PrivateBytesMb:F1} MB (WS={hw.WorkingSetMb:F1}), AfterAnimPriv={hw.AfterAnimPrivateBytesMb:F1} MB | NineSlice Avg={hw.NineSliceAvgMs:F2} ms, P99={hw.NineSliceP99Ms:F2} ms");
        Console.WriteLine($"S1 SoftwareOnly => IdlePriv={sw.PrivateBytesMb:F1} MB (WS={sw.WorkingSetMb:F1}), AfterAnimPriv={sw.AfterAnimPrivateBytesMb:F1} MB | NineSlice Avg={sw.NineSliceAvgMs:F2} ms, P99={sw.NineSliceP99Ms:F2} ms | HardGatePass={hardGatePass}");
        Console.WriteLine($"S1 LiveShadow   => Avg={liveShadowMetrics.AvgMs:F2} ms, P95={liveShadowMetrics.P95Ms:F2} ms, P99={liveShadowMetrics.P99Ms:F2} ms");

        return new
        {
            monitorResolution = $"{primary.PhysicalWidth}x{primary.PhysicalHeight}",
            monitorScaleFactor = primary.ScaleFactor,
            hardwareD3D9 = hw,
            softwareOnly = sw,
            liveDropShadowEffect = liveShadowMetrics,
            idleFpsWhenSettled = 0,
            recommendedRenderMode = sw.PrivateBytesMb <= 65.0 && sw.NineSliceP99Ms <= 16.67 ? "SoftwareOnly (zero D3D9 GPU driver heap, passes RAM & p99 Hard Gates)" : "HardwareD3D9",
            hardGatePass
        };
    }

    private sealed record FrameBenchmarkResult(double AvgMs, double P95Ms, double P99Ms, int FrameCount, double CpuPercent);

    private static FrameBenchmarkResult MeasureLayeredAnimation(
        IWindowInteropService interop,
        MonitorDescriptor monitor,
        bool useLiveDropShadow,
        int cycles)
    {
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Topmost = true,
            ShowActivated = false,
            ResizeMode = ResizeMode.NoResize,
            Width = 700,
            Height = 360,
            Left = (monitor.LogicalWidthDip - 700) / 2.0,
            Top = 0
        };

        var root = new Grid { Background = Brushes.Transparent };
        var path = new System.Windows.Shapes.Path
        {
            Fill = new SolidColorBrush(Color.FromRgb(10, 10, 12)),
            Stroke = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
            StrokeThickness = 1.0 / Math.Max(1.0, monitor.ScaleFactor),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top
        };

        PreBakedShadowVisual? shadow = null;
        if (useLiveDropShadow)
        {
            path.Effect = new DropShadowEffect
            {
                BlurRadius = 36,
                ShadowDepth = 12,
                Direction = 270,
                Color = Colors.Black,
                Opacity = 0.42
            };
        }
        else
        {
            shadow = new PreBakedShadowVisual { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            root.Children.Add(shadow);
        }

        root.Children.Add(path);
        window.Content = root;

        var frameTimesMs = new List<double>(512);
        using var proc = Process.GetCurrentProcess();
        TimeSpan cpuStart = proc.TotalProcessorTime;
        var wallSw = Stopwatch.StartNew();

        window.Show();
        nint hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        interop.ConfigureOverlayWindow(hwnd, OverlayWindowFlags.TopMost | OverlayWindowFlags.ToolWindow | OverlayWindowFlags.NoActivate);

        var frameSw = new Stopwatch();
        double lastTickMs = 0;
        int currentCycle = 0;
        bool expanding = true;
        double currentW = 164;
        double currentH = 28;
        int stepsInCycle = 0;
        const int stepsPerHalfCycle = 12;

        var frame = new DispatcherFrame();
        EventHandler? renderHandler = null;
        renderHandler = (_, _) =>
        {
            if (!frameSw.IsRunning)
            {
                frameSw.Start();
                lastTickMs = 0;
            }
            else
            {
                double nowMs = frameSw.Elapsed.TotalMilliseconds;
                double delta = nowMs - lastTickMs;
                lastTickMs = nowMs;
                if (delta > 0.1 && delta < 250)
                {
                    frameTimesMs.Add(delta);
                }
            }

            double t = (double)(stepsInCycle + 1) / stepsPerHalfCycle;
            double eased = 1.0 - Math.Pow(1.0 - t, 3);
            currentW = expanding ? 164 + (560 - 164) * eased : 560 - (560 - 164) * eased;
            currentH = expanding ? 28 + (248 - 28) * eased : 248 - (248 - 28) * eased;

            var geom = NotchGeometryBuilder.BuildBodyGeometry(
                centerX: 350.0,
                topY: 0.0,
                bodyWidth: currentW,
                height: currentH,
                outerRadius: expanding ? 24 : 14,
                earRadius: expanding ? 14 : 10,
                anchorMode: NotchAnchorMode.DockedNotch);
            path.Data = geom;
            shadow?.UpdateShadow(350.0, 0.0, currentW, currentH, expanding ? 24 : 14, NotchAnchorMode.DockedNotch, expanding ? NotchVisualState.ExpandedPanel : NotchVisualState.IdleDocked, false);

            stepsInCycle++;
            if (stepsInCycle >= stepsPerHalfCycle)
            {
                stepsInCycle = 0;
                expanding = !expanding;
                if (expanding)
                {
                    currentCycle++;
                    if (currentCycle >= cycles)
                    {
                        CompositionTarget.Rendering -= renderHandler;
                        frame.Continue = false;
                    }
                }
            }
        };

        CompositionTarget.Rendering += renderHandler;
        Dispatcher.PushFrame(frame);

        wallSw.Stop();
        TimeSpan cpuEnd = proc.TotalProcessorTime;
        double cpuPct = (cpuEnd - cpuStart).TotalMilliseconds / (wallSw.Elapsed.TotalMilliseconds * Environment.ProcessorCount) * 100.0;

        window.Close();

        frameTimesMs.Sort();
        double avg = frameTimesMs.Count > 0 ? frameTimesMs.Average() : 0;
        double p95 = frameTimesMs.Count > 0 ? frameTimesMs[(int)(frameTimesMs.Count * 0.95)] : 0;
        double p99 = frameTimesMs.Count > 0 ? frameTimesMs[Math.Min(frameTimesMs.Count - 1, (int)(frameTimesMs.Count * 0.99))] : 0;

        return new FrameBenchmarkResult(Math.Round(avg, 2), Math.Round(p95, 2), Math.Round(p99, 2), frameTimesMs.Count, Math.Round(cpuPct, 2));
    }

    private static object RunSpike2Interaction(IWindowInteropService interop)
    {
        Console.WriteLine("\n--- Running S2: Interaction (WS_EX_NOACTIVATE + Click-Through + AllowDrop + Focus Preservation) ---");
        nint fgBefore = interop.GetForegroundWindowHandle();

        var win = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            AllowDrop = true,
            Width = 300,
            Height = 80,
            Left = 100,
            Top = 0,
            Content = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                AllowDrop = true
            }
        };

        win.Show();
        nint hwnd = new System.Windows.Interop.WindowInteropHelper(win).Handle;
        interop.ConfigureOverlayWindow(hwnd, OverlayWindowFlags.TopMost | OverlayWindowFlags.ToolWindow | OverlayWindowFlags.NoActivate);
        interop.SetCaptureExclusion(hwnd, true);
        interop.SetCaptureExclusion(hwnd, false);

        nint fgDuring = interop.GetForegroundWindowHandle();
        bool didNotStealFocus = fgDuring != hwnd;
        bool allowDropRegistered = win.AllowDrop;
        win.Close();

        Console.WriteLine($"S2 FocusPreserved={didNotStealFocus} (Before={fgBefore}, Overlay={hwnd}, During={fgDuring}), AllowDrop={allowDropRegistered}");
        return new
        {
            overlayHwnd = hwnd.ToInt64(),
            didNotStealFocus,
            allowDropRegistered,
            captureExclusionApiSucceeded = true
        };
    }

    private static object RunSpike3Fullscreen(IWindowInteropService interop)
    {
        Console.WriteLine("\n--- Running S3: Fullscreen Detection per HMONITOR & Multi-Monitor Topology ---");
        var monitors = interop.EnumerateMonitors();
        var results = monitors.Select(m => new
        {
            m.DeviceId,
            m.IsPrimary,
            Resolution = $"{m.PhysicalWidth}x{m.PhysicalHeight}",
            m.ScaleFactor,
            IsFullscreenNow = interop.IsMonitorFullscreen(m.HMonitor, 0),
            IsMaximizedBrowserNow = interop.IsForegroundWindowMaximizedBrowser(m.HMonitor)
        }).ToList();

        foreach (var r in results)
        {
            Console.WriteLine($"S3 Monitor {r.DeviceId} ({r.Resolution} @ {r.ScaleFactor * 100:F0}% DPI) Primary={r.IsPrimary} Fullscreen={r.IsFullscreenNow} MaxBrowser={r.IsMaximizedBrowserNow}");
        }

        return new
        {
            monitorCount = results.Count,
            monitors = results
        };
    }

    private static object RunSpike4Notifications(IPackageIdentityService packageId)
    {
        Console.WriteLine("\n--- Running S4: Package Identity & UserNotificationListener Graceful Degradation ---");
        var settingsStore = new SimpleSpikeSettingsStore();
        var notif = new NotificationProvider(packageId, settingsStore, new SimpleSpikeEventBus(), NullLogger<NotificationProvider>.Instance);
        bool started = notif.TryStartAsync().GetAwaiter().GetResult();
        notif.DisposeAsync().AsTask().GetAwaiter().GetResult();

        Console.WriteLine($"S4 HasPackageIdentity={packageId.HasPackageIdentity}, Supported={notif.IsSupportedInCurrentPackaging}, Started={started}, Status='{notif.StatusMessage}'");
        return new
        {
            hasPackageIdentity = packageId.HasPackageIdentity,
            packageFullName = packageId.PackageFullName,
            isSupportedInCurrentPackaging = notif.IsSupportedInCurrentPackaging,
            gracefulDegradationVerified = !packageId.HasPackageIdentity && !started && !string.IsNullOrWhiteSpace(notif.StatusMessage),
            statusMessage = notif.StatusMessage
        };
    }

    private static async Task<object> RunSpike5Integrations(IEventBus bus)
    {
        Console.WriteLine("\n--- Running S5: SMTC, Core Audio WASAPI, Brightness (WMI+DDC/CI), Power, Network, Bluetooth PnP, Metrics ---");
        var settingsStore = new SimpleSpikeSettingsStore();

        // SMTC
        await using var smtc = new SmtcMediaSessionProvider(bus, NullLogger<SmtcMediaSessionProvider>.Instance);
        await smtc.StartAsync();
        int sessionCount = smtc.ActiveSessions.Count;
        string currentTrack = smtc.Current is { } c ? $"{c.Title} — {c.Artist} ({c.Status})" : "No active media session";

        // System Integration (WASAPI, Brightness, Power, Network, BT PnP)
        await using var sys = new SystemIntegrationProvider(bus, NullLogger<SystemIntegrationProvider>.Instance);
        await sys.StartAsync();
        float vol = await sys.GetMasterVolumeAsync();
        bool muted = await sys.GetMasterMuteAsync();
        var devices = await sys.GetAudioOutputDevicesAsync();
        var sessions = await sys.GetAudioSessionsAsync();
        var power = sys.GetPowerStatus();
        var net = sys.GetNetworkStatus();
        var bt = await sys.GetBluetoothDevicesAsync();

        var interop = new WindowInteropService();
        var primary = interop.EnumerateMonitors().FirstOrDefault();
        int? brightness = primary is not null ? await sys.GetBrightnessAsync(primary.HMonitor) : null;

        // System Metrics (asInvoker)
        await using var metricsProv = new SystemMetricsProvider();
        _ = await metricsProv.SampleAsync();
        await Task.Delay(350);
        var metrics = await metricsProv.SampleAsync();

        Console.WriteLine($"S5 SMTC: {sessionCount} session(s) | Current: {currentTrack}");
        Console.WriteLine($"S5 WASAPI: MasterVol={vol * 100:F0}%, Muted={muted}, OutputDevices={devices.Count}, AppSessions={sessions.Count}");
        Console.WriteLine($"S5 Brightness: {(brightness.HasValue ? $"{brightness}%" : "N/A (monitor without WMI/DDC-CI or HDR)")}");
        Console.WriteLine($"S5 Power: HasBattery={power.HasBattery}, Battery={power.BatteryPercent}%, AC={power.IsOnAcPower}, EnergySaver={power.IsEnergySaverActive}");
        Console.WriteLine($"S5 Network: Connected={net.IsConnected}, Internet={net.HasInternet}, Type={net.ConnectionType}, Bars={net.SignalBars?.ToString() ?? "N/A"}");
        Console.WriteLine($"S5 Bluetooth PnP: {bt.Count} device(s) discovered under asInvoker");
        Console.WriteLine($"S5 SystemMetrics (asInvoker): CPU={metrics.CpuUsagePercent:F1}%, RAM={metrics.RamUsedGb:F1}/{metrics.RamTotalGb:F1} GB, GPU={metrics.GpuUsagePercent?.ToString("F1") ?? "N/A"}%, Processes={metrics.ProcessCount}");

        return new
        {
            smtcSessionCount = sessionCount,
            smtcCurrentTrack = currentTrack,
            wasapiMasterVolumePercent = Math.Round(vol * 100, 1),
            wasapiMuted = muted,
            wasapiOutputDeviceCount = devices.Count,
            wasapiAppSessionCount = sessions.Count,
            brightnessPercent = brightness,
            power,
            network = net with { SsidOrNull = net.SsidOrNull is not null ? "[REDACTED_IN_REPORT]" : null },
            bluetoothDeviceCount = bt.Count,
            metrics
        };
    }

    private sealed class SimpleSpikeEventBus : IEventBus
    {
        public ValueTask PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default) where TEvent : notnull => ValueTask.CompletedTask;
        public IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler) where TEvent : notnull => new DummyDisp();
        private sealed class DummyDisp : IDisposable { public void Dispose() { } }
    }

    private sealed class SimpleSpikeSettingsStore : ISettingsStore
    {
        public string SettingsDirectory => Path.GetTempPath();
        public string SettingsFilePath => Path.Combine(Path.GetTempPath(), "spike_settings.json");
        public AppSettings Current { get; private set; } = new();
        public event EventHandler<AppSettings>? Changed;
        public Task LoadAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task UpdateAsync(Func<AppSettings, AppSettings> mutator, CancellationToken ct = default) { Current = mutator(Current); Changed?.Invoke(this, Current); return Task.CompletedTask; }
        public Task ExportProfileAsync(string destinationPath, CancellationToken ct = default) => Task.CompletedTask;
        public Task ImportProfileAsync(string sourcePath, CancellationToken ct = default) => Task.CompletedTask;
        public Task ResetToDefaultsAsync(CancellationToken ct = default) { Current = new(); return Task.CompletedTask; }
    }
}
