// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.FileShelf;
using OpenNotch.Infrastructure;
using OpenNotch.Media;
using OpenNotch.Notch;
using OpenNotch.Plugins;
using OpenNotch.PluginSdk;
using OpenNotch.Productivity;
using OpenNotch.Settings;
using OpenNotch.UI;
using OpenNotch.Widgets;
using OpenNotch.Windows;

namespace OpenNotch.App;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\OpenNotch.SingleInstance.v1";

    private Mutex? _singleInstanceMutex;
    private ServiceProvider? _serviceProvider;
    private ITrayIconService? _trayIcon;
    private SettingsWindow? _openSettingsWindow;
    private ILogger<App>? _logger;
    private bool _isSmokeTest;
    private string? _smokeTestTempDir;
    private HotkeySettings? _activeHotkeys;
    private bool _activeIpcOptIn;
    private bool _activeNotificationsOptIn;

    protected override async void OnStartup(StartupEventArgs e)
    {
        // Use GPU hardware composition by default for silky 60-144 FPS notch deploy/collapse animations.
        // LowResourceMode switches to SoftwareOnly dynamically after settings load if requested by the user.
        RenderOptions.ProcessRenderMode = RenderMode.Default;

        base.OnStartup(e);

        string[] args = e.Args ?? [];

        // CLI mode: OpenNotch.exe notify "Title" "Body" [dwellMs]
        if (args.Length >= 2 && string.Equals(args[0], "notify", StringComparison.OrdinalIgnoreCase))
        {
            string title = args[1];
            string body = args.Length >= 3 ? args[2] : string.Empty;
            int dwell = args.Length >= 4 && int.TryParse(args[3], out int parsed) ? parsed : 3000;
            string? reply = await NamedPipeIpcServer.SendNotifyAsync(title, body, dwell);
            Shutdown(reply is not null ? 0 : 1);
            return;
        }

        // Phase 2 out-of-process plugin host worker mode (ADR-012):
        // OpenNotch.exe --plugin-host <pipeName> <pluginDirectory>
        if (args.Length >= 1 && string.Equals(args[0], "--plugin-host", StringComparison.OrdinalIgnoreCase))
        {
            int workerExitCode = args.Length >= 3
                ? await OutOfProcessPluginHostWorker.RunAsync(args[1], args[2])
                : 2;
            Shutdown(workerExitCode);
            return;
        }

        _isSmokeTest = args.Any(a => string.Equals(a, "--smoke-test", StringComparison.OrdinalIgnoreCase));

        // Single-instance enforcement (skip mutex collision in isolated smoke-test)
        if (!_isSmokeTest)
        {
            _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
            if (!createdNew)
            {
                _ = await NamedPipeIpcServer.SendCommandAsync("""{"cmd":"ping"}""");
                Shutdown(0);
                return;
            }
        }

        DispatcherUnhandledException += (_, exArgs) =>
        {
            _logger?.LogError(exArgs.Exception, "Unhandled WPF dispatcher exception");
            exArgs.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (_, exArgs) =>
        {
            if (exArgs.ExceptionObject is Exception ex)
            {
                _logger?.LogCritical(ex, "Unhandled AppDomain exception");
            }
        };

        try
        {
            if (_isSmokeTest)
            {
                _smokeTestTempDir = Path.Combine(Path.GetTempPath(), "OpenNotch_SmokeTest_" + Guid.NewGuid().ToString("N"));
            }

            _serviceProvider = BuildServiceProvider(_smokeTestTempDir);
            _logger = _serviceProvider.GetRequiredService<ILogger<App>>();
            _logger.LogInformation("Open Notch starting (v{Version}, SmokeTest={SmokeTest})", "1.0.0", _isSmokeTest);

            // Load UI Design System resources
            Resources.MergedDictionaries.Add(OpenNotchThemeLoader.LoadResources());

            // Register built-in widget templates into decoupled IWidgetViewRegistry
            IWidgetViewRegistry viewRegistry = _serviceProvider.GetRequiredService<IWidgetViewRegistry>();
            BuiltInWidgetCatalog.RegisterBuiltInWidgetTemplates(viewRegistry, _serviceProvider);

            // Load local atomic JSON settings immediately (SQLite initializes lazily on first use to save ~6-8 MB RAM at idle)
            ISettingsStore settingsStore = _serviceProvider.GetRequiredService<ISettingsStore>();
            await settingsStore.LoadAsync();
            OpenNotchStrings.SetLanguage(settingsStore.Current.Language);

            if (settingsStore.Current.LowResourceMode)
            {
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            }

            if (_isSmokeTest)
            {
                ISqliteDataStore sqlite = _serviceProvider.GetRequiredService<ISqliteDataStore>();
                await sqlite.InitializeAsync();
            }

            // Start core background & Windows 11 services (all 100% local/offline by default!)
            IFileShelfService fileShelf = _serviceProvider.GetRequiredService<IFileShelfService>();
            await fileShelf.LoadAsync();

            ISystemIntegrationProvider sysIntegration = _serviceProvider.GetRequiredService<ISystemIntegrationProvider>();
            await sysIntegration.StartAsync();

            IMediaSessionProvider mediaSession = _serviceProvider.GetRequiredService<IMediaSessionProvider>();
            await mediaSession.StartAsync();

            IClipboardService clipboard = _serviceProvider.GetRequiredService<IClipboardService>();
            await clipboard.StartAsync();

            ShellLifecycleMonitor shellMonitor = _serviceProvider.GetRequiredService<ShellLifecycleMonitor>();
            await shellMonitor.StartAsync();

            IHotKeyService hotKeys = _serviceProvider.GetRequiredService<IHotKeyService>();
            await hotKeys.StartPassiveMonitoringAsync();
            _activeHotkeys = settingsStore.Current.Hotkeys;
            RegisterConfiguredHotKeys(hotKeys, settingsStore.Current);

            _activeNotificationsOptIn = settingsStore.Current.EnableWindowsNotificationsOptIn;
            if (_activeNotificationsOptIn)
            {
                INotificationProvider notif = _serviceProvider.GetRequiredService<INotificationProvider>();
                _ = await notif.TryStartAsync();
            }

            _activeIpcOptIn = settingsStore.Current.EnableLocalIpcOptIn;
            if (_activeIpcOptIn)
            {
                ILocalIpcServer ipc = _serviceProvider.GetRequiredService<ILocalIpcServer>();
                await ipc.StartAsync();
            }

            settingsStore.Changed += OnRuntimeSettingsChanged;

            // Discover approved local plugins (never auto-executes unapproved code)
            IPluginManager pluginManager = _serviceProvider.GetRequiredService<IPluginManager>();
            await pluginManager.DiscoverAndLoadApprovedAsync();

            // Start Dynamic Notch multi-monitor host
            NotchHost notchHost = _serviceProvider.GetRequiredService<NotchHost>();
            notchHost.SurfaceHandleRegistered += (_, hwnd) => shellMonitor.RegisterOwnWindowHandle(hwnd);
            notchHost.SurfaceHandleUnregistered += (_, hwnd) => shellMonitor.UnregisterOwnWindowHandle(hwnd);
            notchHost.SettingsRequested += (_, _) => OpenSettingsWindow();
            notchHost.ExitRequested += (_, _) => Shutdown();
            notchHost.FilesDropped += async (_, paths) =>
            {
                await fileShelf.AddPathsAsync(paths);
            };
            notchHost.VolumeWheelDelta += async (_, delta) =>
            {
                float current = await sysIntegration.GetMasterVolumeAsync();
                float next = Math.Clamp(current + (delta > 0 ? 0.02f : -0.02f), 0f, 1f);
                await sysIntegration.SetMasterVolumeAsync(next);
            };
            notchHost.MediaToggleRequested += async (_, _) =>
            {
                await mediaSession.TogglePlayPauseAsync();
            };

            await notchHost.StartAsync();
            foreach (nint hwnd in notchHost.GetAllWindowHandles())
            {
                shellMonitor.RegisterOwnWindowHandle(hwnd);
            }

            // Wire interactive Lumen mascot quick actions
            IEventBus eventBus = _serviceProvider.GetRequiredService<IEventBus>();
            eventBus.Subscribe<LumenQuickActionEvent>(async (ev, _) =>
            {
                switch (ev.ActionId)
                {
                    case "media.toggle":
                        await mediaSession.TogglePlayPauseAsync();
                        break;
                    case "hydration.add":
                        IHydrationService hydration = _serviceProvider.GetRequiredService<IHydrationService>();
                        await hydration.AddCupAsync(1);
                        await eventBus.PublishAsync(new LocalCliNotifyEvent("Lumen 💧", $"Hidratación: {hydration.Current.CupsToday}/{hydration.Current.DailyGoalCups} vasos hoy", 2000));
                        break;
                    case "pomodoro.toggle":
                        IPomodoroService pomodoro = _serviceProvider.GetRequiredService<IPomodoroService>();
                        if (pomodoro.Current.IsRunning) pomodoro.Pause(); else pomodoro.StartOrResume();
                        break;
                    case "system.awake":
                        bool nextAwake = !sysIntegration.IsAwakeModeActive;
                        sysIntegration.SetAwakeMode(nextAwake);
                        await eventBus.PublishAsync(new LocalCliNotifyEvent("Lumen ⚡", nextAwake ? "Modo Awake activado (pantalla siempre activa)" : "Modo Awake desactivado", 2200));
                        break;
                    case "system.micMute":
                        bool micMuted = await sysIntegration.ToggleMicrophoneMuteAsync();
                        await eventBus.PublishAsync(new LocalCliNotifyEvent("Lumen 🎙", micMuted ? "Micrófono silenciado" : "Micrófono activado", 2000));
                        break;
                    case "privacy.toggleCapture":
                        await settingsStore.UpdateAsync(s => s with { Privacy = s.Privacy with { ExcludeFromScreenCapture = !s.Privacy.ExcludeFromScreenCapture } });
                        break;
                    case "settings.open":
                        Dispatcher.BeginInvoke(OpenSettingsWindow);
                        break;
                }
            });

            // Setup System Tray Icon
            if (!_isSmokeTest)
            {
                InitializeTrayIcon(notchHost, settingsStore);

                // First-run onboarding
                if (!settingsStore.Current.OnboardingCompleted)
                {
                    ShowOnboardingWindow();
                }

                // Soft post-startup memory compaction + OS working-set trim for low-resource PCs
                IWindowInteropService interopForTrim = _serviceProvider.GetRequiredService<IWindowInteropService>();
                IWeatherService weatherForStartup = _serviceProvider.GetRequiredService<IWeatherService>();
                _ = Task.Run(async () =>
                {
                    await Task.Delay(1800);
                    System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                    interopForTrim.TrimProcessWorkingSet();

                    // Auto-load opt-in weather into notch header/idle badge when user configured a city/coords
                    PrivacyNetworkSettings priv = settingsStore.Current.Privacy;
                    if (!priv.StrictOfflineMode && priv.EnableWeatherOptIn &&
                        (!string.IsNullOrWhiteSpace(priv.WeatherCity) || (priv.WeatherLatitude.HasValue && priv.WeatherLongitude.HasValue)))
                    {
                        await weatherForStartup.RefreshAsync();
                    }
                });
            }
            else
            {
                // Smoke test: verify 0 outbound network calls, measure clean RAM, and exit cleanly
                INetworkPolicyGateway netGate = _serviceProvider.GetRequiredService<INetworkPolicyGateway>();
                int outboundCount = netGate.GetAuditLogSnapshot().Count;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
                using var proc = Process.GetCurrentProcess();
                double privMb = Math.Round(proc.PrivateMemorySize64 / (1024.0 * 1024.0), 2);
                _logger.LogInformation("SMOKE_TEST_PASS | PrivateRamMb={Ram} | OutboundRequests={Net} | Surfaces={Count}",
                    privMb, outboundCount, notchHost.GetAllStateMachines().Count);
                await Task.Delay(300);
                Shutdown(outboundCount == 0 ? 0 : 2);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogCritical(ex, "Fatal startup error in Open Notch");
            if (_isSmokeTest)
            {
                Shutdown(1);
                return;
            }

            System.Windows.MessageBox.Show(
                $"No se pudo iniciar Open Notch:\n{ex.Message}",
                "Open Notch — Error de inicio",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (_trayIcon is not null)
            {
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            if (_serviceProvider is not null)
            {
                if (_serviceProvider.GetService<ISettingsStore>() is { } store)
                {
                    store.Changed -= OnRuntimeSettingsChanged;
                }

                ServiceProvider sp = _serviceProvider;
                _serviceProvider = null;
                try
                {
                    Task.Run(async () => await sp.DisposeAsync()).Wait(TimeSpan.FromSeconds(5));
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Service provider disposal reported an error during shutdown");
                }
            }

            if (_isSmokeTest && !string.IsNullOrWhiteSpace(_smokeTestTempDir) && Directory.Exists(_smokeTestTempDir))
            {
                for (int attempt = 0; attempt < 5 && Directory.Exists(_smokeTestTempDir); attempt++)
                {
                    try
                    {
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        Directory.Delete(_smokeTestTempDir, recursive: true);
                    }
                    catch
                    {
                        Thread.Sleep(150);
                    }
                }

                if (Directory.Exists(_smokeTestTempDir))
                {
                    // Native SQLite handle may outlive disposal until process teardown: schedule a detached,
                    // hidden self-cleanup of our own isolated temp directory (never touches real user data).
                    try
                    {
                        string target = _smokeTestTempDir;
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = "cmd.exe",
                            Arguments = $"/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{target}\"",
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            WindowStyle = ProcessWindowStyle.Hidden
                        });
                    }
                    catch
                    {
                        // Best-effort
                    }
                }
            }

            _singleInstanceMutex?.ReleaseMutex();
            _singleInstanceMutex?.Dispose();
        }
        catch
        {
            // Best-effort clean shutdown
        }

        base.OnExit(e);
    }

    private static ServiceProvider BuildServiceProvider(string? customDir)
    {
        var services = new ServiceCollection();

        // Logging (local sanitized rolling file logger)
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
        });

        // 1. Infrastructure (EventBus, JSON Settings, SQLite WAL, DPAPI, NetworkPolicyGateway, IPC, LocalFileLogger)
        services.AddOpenNotchInfrastructure(customDir);

        // 2. Windows 11 Native Services (CsWin32 & CsWinRT, 100% asInvoker, Zero low-level keyboard hooks, Zero WinForms/GDI+)
        services.AddSingleton<IPackageIdentityService, PackageIdentityService>();
        services.AddSingleton<IWindowInteropService, WindowInteropService>();
        services.AddSingleton<ITrayIconService, Win32TrayIconService>();
        services.AddSingleton<ISystemIntegrationProvider, SystemIntegrationProvider>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<INotificationProvider, NotificationProvider>();
        services.AddSingleton<IHotKeyService, HotKeyService>();
        services.AddSingleton<IOcrService, OcrService>();
        services.AddSingleton<ISystemMetricsProvider, SystemMetricsProvider>();
        services.AddSingleton<IAutoStartService, AutoStartService>();
        services.AddSingleton<ShellLifecycleMonitor>();

        // 3. Headless Domain & Plugins (Media, FileShelf, Productivity, Plugins)
        services.AddSingleton<IMediaSessionProvider, SmtcMediaSessionProvider>();
        services.AddSingleton<ILyricsProvider, LrclibLyricsProvider>();
        services.AddSingleton<IFileShelfService, FileShelfService>();
        services.AddSingleton<IPomodoroService, PomodoroService>();
        services.AddSingleton<IHydrationService, HydrationService>();
        services.AddSingleton<ITaskCalendarService>(sp =>
            new TaskCalendarService(sp.GetRequiredService<ILogger<TaskCalendarService>>(), sp.GetRequiredService<AppPaths>().BaseDirectory));
        services.AddSingleton<IQuickNotesService>(sp =>
            new QuickNotesService(sp.GetRequiredService<ILogger<QuickNotesService>>(), sp.GetRequiredService<AppPaths>().BaseDirectory));
        services.AddSingleton<ITimerAlarmService>(sp =>
            new TimerAlarmService(sp.GetRequiredService<IEventBus>(), sp.GetRequiredService<ILogger<TimerAlarmService>>(), sp.GetRequiredService<AppPaths>().BaseDirectory));
        services.AddSingleton<IQuickMathService, QuickMathService>();
        services.AddSingleton<IWeatherService, WeatherService>();
        services.AddSingleton<IPrayerTimesService, PrayerTimesService>();
        services.AddSingleton<IAiAssistantService, AiAssistantService>();
        services.AddSingleton<IPluginManager, PluginManager>();

        // 4. UI Design System & Decoupled Widget Registry
        services.AddSingleton<IWidgetViewRegistry, WidgetViewRegistry>();

        // 5. Built-in Widget Adapters (keeps OpenNotch.Notch 100% decoupled from OpenNotch.Widgets!)
        services.AddSingleton<IEnumerable<IWidgetInstance>>(sp =>
        [
            new BuiltInWidgetAdapter(BuiltInWidgetCatalog.CompactStatusDescriptor, r => BuiltInWidgetCatalog.CreateCompactStatusViewModel(sp, r)),
            new BuiltInWidgetAdapter(BuiltInWidgetCatalog.MediaLyricsDescriptor, _ => BuiltInWidgetCatalog.CreateMediaLyricsViewModel(sp)),
            new BuiltInWidgetAdapter(BuiltInWidgetCatalog.PomodoroPageDescriptor, _ => new PomodoroPageViewModel(BuiltInWidgetCatalog.CreateTodayProductivityViewModel(sp))),
            new BuiltInWidgetAdapter(BuiltInWidgetCatalog.WaterPageDescriptor, _ => new WaterPageViewModel(BuiltInWidgetCatalog.CreateTodayProductivityViewModel(sp))),
            new BuiltInWidgetAdapter(BuiltInWidgetCatalog.ShelfClipboardDescriptor, _ => BuiltInWidgetCatalog.CreateShelfClipboardViewModel(sp)),
            new BuiltInWidgetAdapter(BuiltInWidgetCatalog.ClipboardPageDescriptor, _ => new ClipboardPageViewModel(BuiltInWidgetCatalog.CreateShelfClipboardViewModel(sp))),
            new BuiltInWidgetAdapter(BuiltInWidgetCatalog.TodayProductivityDescriptor, _ => BuiltInWidgetCatalog.CreateTodayProductivityViewModel(sp)),
            new BuiltInWidgetAdapter(BuiltInWidgetCatalog.UtilitiesPageDescriptor, _ => new UtilitiesPageViewModel(BuiltInWidgetCatalog.CreateTodayProductivityViewModel(sp))),
            new BuiltInWidgetAdapter(BuiltInWidgetCatalog.SystemControlDescriptor, _ => BuiltInWidgetCatalog.CreateSystemControlViewModel(sp))
        ]);

        // 6. Dynamic Notch Shell Host
        services.AddSingleton<NotchHost>();
        services.AddSingleton<INotchHost>(sp => sp.GetRequiredService<NotchHost>());

        return services.BuildServiceProvider();
    }

    private async void OnRuntimeSettingsChanged(object? sender, AppSettings updated)
    {
        if (_serviceProvider is null)
        {
            return;
        }

        try
        {
            RenderMode desiredRenderMode = updated.LowResourceMode ? RenderMode.SoftwareOnly : RenderMode.Default;
            if (RenderOptions.ProcessRenderMode != desiredRenderMode)
            {
                RenderOptions.ProcessRenderMode = desiredRenderMode;
                await Dispatcher.InvokeAsync(() =>
                {
                    foreach (Window w in Windows)
                    {
                        if (System.Windows.PresentationSource.FromVisual(w) is System.Windows.Interop.HwndSource hs &&
                            hs.CompositionTarget is not null)
                        {
                            hs.CompositionTarget.RenderMode = desiredRenderMode;
                        }
                    }
                });

                NotchHost host = _serviceProvider.GetRequiredService<NotchHost>();
                await host.ApplyRenderModeChangeAsync(updated.LowResourceMode);
            }

            if (_activeHotkeys != updated.Hotkeys)
            {
                _activeHotkeys = updated.Hotkeys;
                IHotKeyService hotKeys = _serviceProvider.GetRequiredService<IHotKeyService>();
                hotKeys.UnregisterAll();
                RegisterConfiguredHotKeys(hotKeys, updated);
            }

            if (OpenNotchStrings.SetLanguage(updated.Language))
            {
                _ = Dispatcher.BeginInvoke(() => UiLocalizer.ApplyToApplication(this));
            }

            if (_activeIpcOptIn != updated.EnableLocalIpcOptIn)
            {
                _activeIpcOptIn = updated.EnableLocalIpcOptIn;
                ILocalIpcServer ipc = _serviceProvider.GetRequiredService<ILocalIpcServer>();
                if (_activeIpcOptIn)
                {
                    await ipc.StartAsync();
                }
                else
                {
                    await ipc.StopAsync();
                }
            }

            if (_activeNotificationsOptIn != updated.EnableWindowsNotificationsOptIn)
            {
                _activeNotificationsOptIn = updated.EnableWindowsNotificationsOptIn;
                if (_activeNotificationsOptIn)
                {
                    INotificationProvider notif = _serviceProvider.GetRequiredService<INotificationProvider>();
                    _ = await notif.TryStartAsync();
                }
            }

            // Refresh or clear notch-wide Weather badge when user changes weather opt-in / city
            if (updated.Privacy.StrictOfflineMode || !updated.Privacy.EnableWeatherOptIn)
            {
                IEventBus eb = _serviceProvider.GetRequiredService<IEventBus>();
                await eb.PublishAsync(new WeatherUpdatedEvent(null));
            }
            else if (!string.IsNullOrWhiteSpace(updated.Privacy.WeatherCity) ||
                     (updated.Privacy.WeatherLatitude.HasValue && updated.Privacy.WeatherLongitude.HasValue))
            {
                IWeatherService weatherSvc = _serviceProvider.GetRequiredService<IWeatherService>();
                _ = Task.Run(async () => await weatherSvc.RefreshAsync());
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Error applying live runtime settings update");
        }
    }

    private void RegisterConfiguredHotKeys(IHotKeyService hotKeys, AppSettings settings)
    {
        if (_serviceProvider is null) return;
        NotchHost host = _serviceProvider.GetRequiredService<NotchHost>();
        IEventBus eventBus = _serviceProvider.GetRequiredService<IEventBus>();

        void ToggleNotch(NotchPanelTab? tab = null, string? utilitiesSubSection = null)
        {
            if (!string.IsNullOrWhiteSpace(utilitiesSubSection))
            {
                _ = eventBus.PublishAsync(new UtilitiesSectionRequestedEvent(utilitiesSubSection));
            }

            Dispatcher.BeginInvoke(() =>
            {
                foreach (INotchStateMachine sm in host.GetAllStateMachines())
                {
                    if (tab is { } t)
                    {
                        NotchVisualState targetState = sm.CurrentState == NotchVisualState.PinnedExpanded
                            ? NotchVisualState.PinnedExpanded
                            : NotchVisualState.ExpandedPanel;
                        sm.SetActiveTab(t);
                        sm.TryTransition(new NotchStateRequest(targetState, $"HotKey:{t}", PreferredTab: t, Force: true));
                    }
                    else if (sm.CurrentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded)
                    {
                        sm.TryTransition(new NotchStateRequest(NotchVisualState.IdleDocked, "HotKeyToggleOff", Force: true));
                    }
                    else
                    {
                        sm.TryTransition(new NotchStateRequest(NotchVisualState.ExpandedPanel, "HotKeyToggleOn", Force: true));
                    }
                }
            });
        }

        hotKeys.RegisterHotKey("toggle", settings.Hotkeys.ToggleExpanded, () => ToggleNotch());
        hotKeys.RegisterHotKey("media", settings.Hotkeys.OpenMediaTab, () => ToggleNotch(NotchPanelTab.Media));
        hotKeys.RegisterHotKey("shelf", settings.Hotkeys.OpenShelfTab, () => ToggleNotch(NotchPanelTab.Shelf));
        hotKeys.RegisterHotKey("pin", settings.Hotkeys.TogglePin, () =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                foreach (INotchStateMachine sm in host.GetAllStateMachines())
                {
                    NotchVisualState next = sm.CurrentState == NotchVisualState.PinnedExpanded
                        ? NotchVisualState.ExpandedPanel
                        : NotchVisualState.PinnedExpanded;
                    sm.TryTransition(new NotchStateRequest(next, "HotKeyPin", Force: true));
                }
            });
        });
        hotKeys.RegisterHotKey("ocr", settings.Hotkeys.TriggerSmartOcr, () => ToggleNotch(NotchPanelTab.Utilities, "MathOcr"));
        hotKeys.RegisterHotKey("ai", settings.Hotkeys.TriggerQuickAi, () => ToggleNotch(NotchPanelTab.Utilities, "Ai"));
    }

    private void InitializeTrayIcon(NotchHost notchHost, ISettingsStore settingsStore)
    {
        if (_serviceProvider is null) return;
        _trayIcon = _serviceProvider.GetRequiredService<ITrayIconService>();
        _trayIcon.Initialize(
            tooltip: "Open Notch — Windows 11 Dynamic Notch",
            onToggleNotch: () => Dispatcher.BeginInvoke(() =>
            {
                foreach (INotchStateMachine sm in notchHost.GetAllStateMachines())
                {
                    NotchVisualState target = sm.CurrentState is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded
                        ? NotchVisualState.IdleDocked
                        : NotchVisualState.ExpandedPanel;
                    sm.TryTransition(new NotchStateRequest(target, "TrayToggle", Force: true));
                }
            }),
            onOpenSettings: () => Dispatcher.BeginInvoke(OpenSettingsWindow),
            onToggleCaptureExclusion: () => _ = settingsStore.UpdateAsync(s => s with
            {
                Privacy = s.Privacy with { ExcludeFromScreenCapture = !s.Privacy.ExcludeFromScreenCapture }
            }),
            onExit: () => Dispatcher.BeginInvoke(() => Shutdown()));
    }

    private void OpenSettingsWindow()
    {
        if (_serviceProvider is null) return;

        if (_openSettingsWindow is not null)
        {
            _openSettingsWindow.Activate();
            return;
        }

        ISqliteDataStore sqlite = _serviceProvider.GetRequiredService<ISqliteDataStore>();
        IFileShelfService shelf = _serviceProvider.GetRequiredService<IFileShelfService>();
        IClipboardService clipboard = _serviceProvider.GetRequiredService<IClipboardService>();
        AppPaths appPaths = _serviceProvider.GetRequiredService<AppPaths>();

        var vm = new SettingsViewModel(
            _serviceProvider.GetRequiredService<ISettingsStore>(),
            _serviceProvider.GetRequiredService<ISecretStore>(),
            _serviceProvider.GetRequiredService<INetworkPolicyGateway>(),
            _serviceProvider.GetRequiredService<IPluginManager>(),
            _serviceProvider.GetRequiredService<IAutoStartService>(),
            _serviceProvider.GetRequiredService<INotificationProvider>(),
            _serviceProvider.GetRequiredService<IWindowInteropService>(),
            onClearAllData: async () =>
            {
                await sqlite.ClearAllLocalDataAsync();
                await shelf.ClearAllAsync();
                clipboard.ClearHistory();
                PurgeAuxiliaryLocalDataFiles(appPaths);
            },
            onRelaunchOnboarding: ShowOnboardingWindow,
            logger: _serviceProvider.GetService<ILogger<SettingsViewModel>>());

        _openSettingsWindow = new SettingsWindow(vm, _serviceProvider.GetRequiredService<IWindowInteropService>());
        _openSettingsWindow.Closed += (_, _) =>
        {
            _openSettingsWindow = null;
            // Reclaim SettingsWindow memory after WPF finishes tearing down its visual tree & HWND
            IWindowInteropService interop = _serviceProvider.GetRequiredService<IWindowInteropService>();
            _ = Task.Run(async () =>
            {
                await Task.Delay(300);
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                interop.TrimProcessWorkingSet();
            });
        };
        _openSettingsWindow.Show();
    }

    private static void PurgeAuxiliaryLocalDataFiles(AppPaths appPaths)
    {
        string[] dataFiles =
        [
            "tasks.json",
            "notes.json",
            "alarms.json",
            "hydration.json",
            "file_shelf.json",
            "weather_cache.json",
            "currency_cache.json",
            "lumen-state.json"
        ];

        foreach (string file in dataFiles)
        {
            string fullPath = Path.Combine(appPaths.BaseDirectory, file);
            TryDeleteFile(fullPath);
            TryDeleteFile(fullPath + ".tmp");
            TryDeleteFile(fullPath + ".bak");
        }

        TryPurgeDirectoryContents(Path.Combine(appPaths.BaseDirectory, "lyrics_cache"));
        TryPurgeDirectoryContents(appPaths.TempShelfDirectory);
        TryPurgeDirectoryContents(appPaths.LogsDirectory);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Active log file or locked handle; best-effort cleanup
        }
    }

    private static void TryPurgeDirectoryContents(string dirPath)
    {
        try
        {
            if (!Directory.Exists(dirPath))
            {
                return;
            }

            foreach (string file in Directory.EnumerateFiles(dirPath, "*", SearchOption.AllDirectories))
            {
                TryDeleteFile(file);
            }
        }
        catch
        {
            // Best-effort cleanup
        }
    }

    private void ShowOnboardingWindow()
    {
        if (_serviceProvider is null) return;
        var vm = new OnboardingViewModel(
            _serviceProvider.GetRequiredService<ISettingsStore>(),
            _serviceProvider.GetService<IAutoStartService>());
        var win = new OnboardingWindow(vm, _serviceProvider.GetRequiredService<IWindowInteropService>());
        win.Show();
    }
}
