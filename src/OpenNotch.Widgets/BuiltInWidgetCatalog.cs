// SPDX-License-Identifier: MPL-2.0
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Widgets;

/// <summary>
/// Stable canonical widget IDs for built-in Open Notch widgets.
/// </summary>
public static class BuiltInWidgetIds
{
    public const string CompactStatus = "opennotch.builtin.compact-status";
    public const string MediaLyrics = "opennotch.builtin.media-lyrics";
    public const string PomodoroPage = "opennotch.builtin.pomodoro-page";
    public const string WaterPage = "opennotch.builtin.water-page";
    public const string ShelfClipboard = "opennotch.builtin.shelf-clipboard";
    public const string ClipboardPage = "opennotch.builtin.clipboard-page";
    public const string TodayProductivity = "opennotch.builtin.today-productivity";
    public const string UtilitiesPage = "opennotch.builtin.utilities-page";
    public const string SystemControl = "opennotch.builtin.system-control";
}

/// <summary>
/// Immutable descriptor metadata for a built-in Open Notch widget.
/// </summary>
public sealed record BuiltInWidgetDescriptor(
    string WidgetId,
    string DisplayName,
    string Description,
    Version ContractVersion,
    IReadOnlySet<WidgetRegion> SupportedRegions,
    NotchPanelTab PreferredTab,
    int DefaultPriority,
    IReadOnlySet<string> RequiredPermissions,
    bool IsBuiltIn = true) : IWidgetDescriptor;

/// <summary>
/// Catalog of all built-in Open Notch widgets, ViewModel factories, and <see cref="IWidgetViewRegistry"/> registrations.
/// </summary>
public static class BuiltInWidgetCatalog
{
    private static readonly Version BuiltInContractVersion = new(1, 0, 0);
    private static readonly IReadOnlySet<string> NoPermissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public static IWidgetDescriptor CompactStatusDescriptor { get; } = new BuiltInWidgetDescriptor(
        WidgetId: BuiltInWidgetIds.CompactStatus,
        DisplayName: "Estado compacto (Píldoras)",
        Description: "Carátula mini 20×20 / actividad a la izquierda, ecualizador fluido o Lumen a la derecha y controles multimedia en hover.",
        ContractVersion: BuiltInContractVersion,
        SupportedRegions: new HashSet<WidgetRegion> { WidgetRegion.LeftPill, WidgetRegion.RightPill, WidgetRegion.HoverPreview },
        PreferredTab: NotchPanelTab.Media,
        DefaultPriority: 10,
        RequiredPermissions: NoPermissions);

    public static IWidgetDescriptor MediaLyricsDescriptor { get; } = new BuiltInWidgetDescriptor(
        WidgetId: BuiltInWidgetIds.MediaLyrics,
        DisplayName: "Multimedia y Letras",
        Description: "Control SMTC multi-sesión, progreso interactivo, volumen maestro y letras karaoke sincronizadas.",
        ContractVersion: BuiltInContractVersion,
        SupportedRegions: new HashSet<WidgetRegion> { WidgetRegion.ExpandedPanel },
        PreferredTab: NotchPanelTab.Media,
        DefaultPriority: 20,
        RequiredPermissions: NoPermissions);

    public static IWidgetDescriptor PomodoroPageDescriptor { get; } = new BuiltInWidgetDescriptor(
        WidgetId: BuiltInWidgetIds.PomodoroPage,
        DisplayName: "Pomodoro",
        Description: "Página dedicada de enfoque Pomodoro con rondas visuales.",
        ContractVersion: BuiltInContractVersion,
        SupportedRegions: new HashSet<WidgetRegion> { WidgetRegion.ExpandedPanel },
        PreferredTab: NotchPanelTab.Pomodoro,
        DefaultPriority: 22,
        RequiredPermissions: NoPermissions);

    public static IWidgetDescriptor WaterPageDescriptor { get; } = new BuiltInWidgetDescriptor(
        WidgetId: BuiltInWidgetIds.WaterPage,
        DisplayName: "Hidratación",
        Description: "Página dedicada de seguimiento de agua con anillo circular.",
        ContractVersion: BuiltInContractVersion,
        SupportedRegions: new HashSet<WidgetRegion> { WidgetRegion.ExpandedPanel },
        PreferredTab: NotchPanelTab.Water,
        DefaultPriority: 24,
        RequiredPermissions: NoPermissions);

    public static IWidgetDescriptor ClipboardPageDescriptor { get; } = new BuiltInWidgetDescriptor(
        WidgetId: BuiltInWidgetIds.ClipboardPage,
        DisplayName: "Portapapeles Privado",
        Description: "Página dedicada de historial volátil en RAM con modo incógnito.",
        ContractVersion: BuiltInContractVersion,
        SupportedRegions: new HashSet<WidgetRegion> { WidgetRegion.ExpandedPanel },
        PreferredTab: NotchPanelTab.Clipboard,
        DefaultPriority: 32,
        RequiredPermissions: NoPermissions);

    public static IWidgetDescriptor ShelfClipboardDescriptor { get; } = new BuiltInWidgetDescriptor(
        WidgetId: BuiltInWidgetIds.ShelfClipboard,
        DisplayName: "File Shelf y Portapapeles Privado",
        Description: "Estantería temporal con drag-out nativo sin pérdida y portapapeles volátil en RAM con modo incógnito.",
        ContractVersion: BuiltInContractVersion,
        SupportedRegions: new HashSet<WidgetRegion> { WidgetRegion.ExpandedPanel },
        PreferredTab: NotchPanelTab.Shelf,
        DefaultPriority: 30,
        RequiredPermissions: NoPermissions);

    public static IWidgetDescriptor TodayProductivityDescriptor { get; } = new BuiltInWidgetDescriptor(
        WidgetId: BuiltInWidgetIds.TodayProductivity,
        DisplayName: "Hoy y Tareas",
        Description: "Lista de tareas de hoy (.ics), temporizadores, cronómetros, alarmas y notas Markdown rápidas.",
        ContractVersion: BuiltInContractVersion,
        SupportedRegions: new HashSet<WidgetRegion> { WidgetRegion.ExpandedPanel },
        PreferredTab: NotchPanelTab.Today,
        DefaultPriority: 40,
        RequiredPermissions: NoPermissions);

    public static IWidgetDescriptor UtilitiesPageDescriptor { get; } = new BuiltInWidgetDescriptor(
        WidgetId: BuiltInWidgetIds.UtilitiesPage,
        DisplayName: "Utilidades e IA",
        Description: "Calculadora Quick Math y conversor, Smart OCR local offline, clima, horarios de oración e IA opcional.",
        ContractVersion: BuiltInContractVersion,
        SupportedRegions: new HashSet<WidgetRegion> { WidgetRegion.ExpandedPanel },
        PreferredTab: NotchPanelTab.Utilities,
        DefaultPriority: 45,
        RequiredPermissions: NoPermissions);

    public static IWidgetDescriptor SystemControlDescriptor { get; } = new BuiltInWidgetDescriptor(
        WidgetId: BuiltInWidgetIds.SystemControl,
        DisplayName: "Centro de Control del Sistema",
        Description: "Telemetría bajo demanda (CPU sparkline, RAM, GPU, red), mezclador por app, brillo, accesos rápidos y notificaciones.",
        ContractVersion: BuiltInContractVersion,
        SupportedRegions: new HashSet<WidgetRegion> { WidgetRegion.ExpandedPanel },
        PreferredTab: NotchPanelTab.System,
        DefaultPriority: 50,
        RequiredPermissions: NoPermissions);

    public static IReadOnlyList<IWidgetDescriptor> AllDescriptors { get; } =
    [
        CompactStatusDescriptor,
        MediaLyricsDescriptor,
        PomodoroPageDescriptor,
        WaterPageDescriptor,
        ShelfClipboardDescriptor,
        ClipboardPageDescriptor,
        TodayProductivityDescriptor,
        UtilitiesPageDescriptor,
        SystemControlDescriptor
    ];

    public static IWidgetDescriptor? FindById(string widgetId)
    {
        if (string.IsNullOrWhiteSpace(widgetId))
        {
            return null;
        }

        return AllDescriptors.FirstOrDefault(d => string.Equals(d.WidgetId, widgetId, StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<IWidgetDescriptor> GetByTab(NotchPanelTab tab)
    {
        return AllDescriptors
            .Where(d => d.PreferredTab == tab && d.SupportedRegions.Contains(WidgetRegion.ExpandedPanel))
            .OrderBy(d => d.DefaultPriority)
            .ToArray();
    }

    /// <summary>
    /// Registers WPF view templates for all built-in Open Notch widgets into <paramref name="registry"/>.
    /// </summary>
    public static void RegisterBuiltInWidgetTemplates(IWidgetViewRegistry registry, IServiceProvider sp)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(sp);

        registry.RegisterTemplate<CompactStatusViewModel>(
            WidgetRegion.LeftPill,
            vm => new CompactLeftPillView(vm));

        registry.RegisterTemplate<CompactStatusViewModel>(
            WidgetRegion.RightPill,
            vm => new CompactRightPillView(vm));

        registry.RegisterTemplate<CompactStatusViewModel>(
            WidgetRegion.HoverPreview,
            vm => new HoverMediaPreviewView(vm));

        registry.RegisterTemplate<MediaLyricsViewModel>(
            WidgetRegion.ExpandedPanel,
            vm => new MediaLyricsView(vm));

        registry.RegisterTemplate<PomodoroPageViewModel>(
            WidgetRegion.ExpandedPanel,
            vm => new PomodoroPageView(vm.Inner));

        registry.RegisterTemplate<WaterPageViewModel>(
            WidgetRegion.ExpandedPanel,
            vm => new WaterPageView(vm.Inner));

        registry.RegisterTemplate<ShelfClipboardViewModel>(
            WidgetRegion.ExpandedPanel,
            vm => new ShelfOnlyPageView(vm));

        registry.RegisterTemplate<ClipboardPageViewModel>(
            WidgetRegion.ExpandedPanel,
            vm => new ClipboardOnlyPageView(vm.Inner));

        registry.RegisterTemplate<TodayProductivityViewModel>(
            WidgetRegion.ExpandedPanel,
            vm => new TodayProductivityView(vm));

        registry.RegisterTemplate<UtilitiesPageViewModel>(
            WidgetRegion.ExpandedPanel,
            vm => new UtilitiesAiPageView(vm.Inner));

        registry.RegisterTemplate<SystemControlViewModel>(
            WidgetRegion.ExpandedPanel,
            vm => new SystemControlView(vm));
    }

    public static CompactStatusViewModel CreateCompactStatusViewModel(
        IServiceProvider sp,
        WidgetRegion initialRegion = WidgetRegion.LeftPill)
    {
        ArgumentNullException.ThrowIfNull(sp);
        return new CompactStatusViewModel(
            GetOptional<IMediaSessionProvider>(sp),
            GetOptional<IPomodoroService>(sp),
            GetOptional<ITimerAlarmService>(sp),
            GetOptional<IEventBus>(sp),
            initialRegion,
            GetOptional<ISettingsStore>(sp));
    }

    public static MediaLyricsViewModel CreateMediaLyricsViewModel(IServiceProvider sp)
    {
        ArgumentNullException.ThrowIfNull(sp);
        return new MediaLyricsViewModel(
            GetOptional<IMediaSessionProvider>(sp),
            GetOptional<ILyricsProvider>(sp),
            GetOptional<ISystemIntegrationProvider>(sp),
            GetOptional<ISettingsStore>(sp),
            GetOptional<IEventBus>(sp));
    }

    public static ShelfClipboardViewModel CreateShelfClipboardViewModel(IServiceProvider sp)
    {
        ArgumentNullException.ThrowIfNull(sp);
        return new ShelfClipboardViewModel(
            GetOptional<IFileShelfService>(sp),
            GetOptional<IClipboardService>(sp),
            GetOptional<ISystemIntegrationProvider>(sp));
    }

    public static TodayProductivityViewModel CreateTodayProductivityViewModel(IServiceProvider sp)
    {
        ArgumentNullException.ThrowIfNull(sp);
        return new TodayProductivityViewModel(
            GetOptional<IPomodoroService>(sp),
            GetOptional<ITaskCalendarService>(sp),
            GetOptional<IHydrationService>(sp),
            GetOptional<ITimerAlarmService>(sp),
            GetOptional<IQuickNotesService>(sp),
            GetOptional<IQuickMathService>(sp),
            GetOptional<IOcrService>(sp),
            GetOptional<IWeatherService>(sp),
            GetOptional<IPrayerTimesService>(sp),
            GetOptional<IAiAssistantService>(sp),
            GetOptional<ISettingsStore>(sp),
            GetOptional<IWindowInteropService>(sp),
            GetOptional<IEventBus>(sp));
    }

    public static SystemControlViewModel CreateSystemControlViewModel(IServiceProvider sp)
    {
        ArgumentNullException.ThrowIfNull(sp);
        return new SystemControlViewModel(
            GetOptional<ISystemMetricsProvider>(sp),
            GetOptional<ISystemIntegrationProvider>(sp),
            GetOptional<INotificationProvider>(sp),
            GetOptional<ISettingsStore>(sp),
            GetOptional<IOcrService>(sp),
            GetOptional<IEventBus>(sp),
            GetOptional<IWindowInteropService>(sp));
    }

    /// <summary>
    /// Creates the default expanded-panel ViewModel corresponding to a given <see cref="NotchPanelTab"/>.
    /// </summary>
    public static IWidgetViewModel CreateExpandedTabViewModel(NotchPanelTab tab, IServiceProvider sp)
    {
        ArgumentNullException.ThrowIfNull(sp);
        return tab switch
        {
            NotchPanelTab.Media => CreateMediaLyricsViewModel(sp),
            NotchPanelTab.Pomodoro => new PomodoroPageViewModel(CreateTodayProductivityViewModel(sp)),
            NotchPanelTab.Water => new WaterPageViewModel(CreateTodayProductivityViewModel(sp)),
            NotchPanelTab.Shelf => CreateShelfClipboardViewModel(sp),
            NotchPanelTab.Clipboard => new ClipboardPageViewModel(CreateShelfClipboardViewModel(sp)),
            NotchPanelTab.Today => CreateTodayProductivityViewModel(sp),
            NotchPanelTab.Utilities => new UtilitiesPageViewModel(CreateTodayProductivityViewModel(sp)),
            NotchPanelTab.System => CreateSystemControlViewModel(sp),
            _ => CreateMediaLyricsViewModel(sp)
        };
    }

    private static T? GetOptional<T>(IServiceProvider sp) where T : class
    {
        return sp.GetService(typeof(T)) as T;
    }
}
