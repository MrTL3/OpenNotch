// SPDX-License-Identifier: MPL-2.0
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Widgets;

public enum TodaySection
{
    FocusToday,
    Calendar,
    TimersNotes,
    UtilitiesAi
}

public sealed class CalendarDayCellViewModel
{
    public CalendarDayCellViewModel(DateOnly date, bool isCurrentMonth, bool isToday, bool isSelected, bool hasTasks)
    {
        Date = date;
        IsCurrentMonth = isCurrentMonth;
        IsToday = isToday;
        IsSelected = isSelected;
        HasTasks = hasTasks;
    }

    public DateOnly Date { get; }
    public string DayText => Date.Day.ToString(CultureInfo.InvariantCulture);
    public bool IsCurrentMonth { get; }
    public bool IsToday { get; }
    public bool IsSelected { get; }
    public bool HasTasks { get; }
}

public enum UtilitiesSubSection
{
    MathOcr,
    Weather,
    Ai
}

public sealed class ActiveTimerRowViewModel : ViewModelBase
{
    public ActiveTimerRowViewModel(ActiveTimerItem item)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        KindLabel = item.Kind switch
        {
            TimerKind.Countdown => "Cuenta atrás",
            TimerKind.Stopwatch => "Cronómetro",
            TimerKind.Alarm => "Alarma",
            _ => "Timer"
        };
        DisplayTime = item.Kind == TimerKind.Alarm && item.AlarmTime.HasValue
            ? item.AlarmTime.Value.ToString("HH:mm", CultureInfo.InvariantCulture)
            : FormatSpan(item.ElapsedOrRemaining);
        ToggleGlyph = item.IsRunning ? "\uE769" : "\uE768";
    }

    public ActiveTimerItem Item { get; }
    public Guid Id => Item.Id;
    public string Label => Item.Label;
    public string KindLabel { get; }
    public string DisplayTime { get; }
    public bool IsRunning => Item.IsRunning;
    public string ToggleGlyph { get; }

    private static string FormatSpan(TimeSpan ts)
    {
        if (ts < TimeSpan.Zero)
        {
            ts = TimeSpan.Zero;
        }

        return ts.TotalHours >= 1.0
            ? $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}";
    }
}

/// <summary>
/// ViewModel for the Today &amp; Productivity hub (<see cref="NotchPanelTab.Today"/>) with three compact sub-views:
/// Enfoque &amp; Hoy, Timers &amp; Notas, and Utilidades &amp; IA.
/// </summary>
public sealed partial class TodayProductivityViewModel : WidgetViewModelBase
{
    private static readonly Regex CurrencyExpressionRegex = CreateCurrencyRegex();

    private readonly IPomodoroService? _pomodoroService;
    private readonly ITaskCalendarService? _taskService;
    private readonly IHydrationService? _hydrationService;
    private readonly ITimerAlarmService? _timerService;
    private readonly IQuickNotesService? _notesService;
    private readonly IQuickMathService? _mathService;
    private readonly IOcrService? _ocrService;
    private readonly IWeatherService? _weatherService;
    private readonly IPrayerTimesService? _prayerService;
    private readonly IAiAssistantService? _aiService;
    private readonly ISettingsStore? _settingsStore;
    private readonly IWindowInteropService? _windowInterop;
    private readonly IDisposable? _utilitiesSectionSub;

    private TodaySection _activeSection = TodaySection.FocusToday;
    private UtilitiesSubSection _activeUtilitiesSection = UtilitiesSubSection.MathOcr;
    private string? _statusToast;
    private int _toastVersion;

    // Pomodoro state
    private string _pomodoroTimeFormatted = "25:00";
    private string _pomodoroPhaseLabel = "En espera";
    private bool _isPomodoroRunning;
    private double _pomodoroProgressPercent;
    private int _pomodoroCompletedToday;

    // Tasks state
    private string _newTaskTitle = string.Empty;

    // Hydration state
    private int _hydrationCups;
    private int _hydrationGoal = 8;
    private double _hydrationProgressPercent;
    private string? _hydrationSnoozeNote;

    // Timers state
    private string _newTimerLabel = string.Empty;
    private string _newTimerMinutesText = "5";
    private string _newAlarmTimeText = "09:00";

    // Notes state
    private string _noteSearchQuery = string.Empty;
    private QuickNoteItem? _selectedNote;
    private string _editorNoteTitle = string.Empty;
    private string _editorNoteMarkdown = string.Empty;
    private bool _editorNotePinned;

    // Quick Math state
    private string _mathExpression = string.Empty;
    private string _mathResult = string.Empty;
    private string? _mathExplanation;
    private bool _canConvertCurrency;

    // OCR state
    private string? _ocrResultText;
    private string _ocrStatusMessage = string.Empty;

    // Weather state
    private WeatherSnapshot? _weather;
    private string _weatherStatusMessage = string.Empty;

    // Prayer state
    private bool _isPrayerEnabled;
    private PrayerTimesSnapshot? _prayerTimes;

    // AI state
    private string _aiPrompt = string.Empty;
    private string _aiResponse = string.Empty;
    private string? _aiError;
    private string _aiTargetLanguage = "ES";
    private bool _useRemoteByok;
    private bool _canUseRemoteByok;
    private string _aiModeNotice = "IA local (Ollama) · Envío solo al pulsar botón";

    public TodayProductivityViewModel(
        IPomodoroService? pomodoroService = null,
        ITaskCalendarService? taskService = null,
        IHydrationService? hydrationService = null,
        ITimerAlarmService? timerService = null,
        IQuickNotesService? notesService = null,
        IQuickMathService? mathService = null,
        IOcrService? ocrService = null,
        IWeatherService? weatherService = null,
        IPrayerTimesService? prayerService = null,
        IAiAssistantService? aiService = null,
        ISettingsStore? settingsStore = null,
        IWindowInteropService? windowInterop = null,
        IEventBus? eventBus = null)
        : base(BuiltInWidgetIds.TodayProductivity, WidgetRegion.ExpandedPanel)
    {
        _pomodoroService = pomodoroService;
        _taskService = taskService;
        _hydrationService = hydrationService;
        _timerService = timerService;
        _notesService = notesService;
        _mathService = mathService;
        _ocrService = ocrService;
        _weatherService = weatherService;
        _prayerService = prayerService;
        _aiService = aiService;
        _settingsStore = settingsStore;
        _windowInterop = windowInterop;

        if (eventBus is not null)
        {
            _utilitiesSectionSub = eventBus.Subscribe<UtilitiesSectionRequestedEvent>((ev, _) =>
            {
                DispatchToUi(() => SelectUtilitiesSection(ev.SectionName));
                return ValueTask.CompletedTask;
            });
        }

        Tasks = new ObservableCollection<TodoTaskItem>();
        SelectedDateTasks = new ObservableCollection<TodoTaskItem>();
        CalendarDays = new ObservableCollection<CalendarDayCellViewModel>();
        ActiveTimers = new ObservableCollection<ActiveTimerRowViewModel>();
        Notes = new ObservableCollection<QuickNoteItem>();
        TranslationLanguages = ["ES", "EN", "FR", "DE", "PT", "IT", "JA"];

        SelectSectionCommand = new RelayCommand<string>(SelectSection);
        SelectUtilitiesSectionCommand = new RelayCommand<string>(SelectUtilitiesSection);
        SelectNoteCommand = new RelayCommand<QuickNoteItem>(note => SelectedNote = note);

        // Pomodoro commands
        PomodoroToggleCommand = new RelayCommand(TogglePomodoro, () => _pomodoroService is not null);
        PomodoroResetCommand = new RelayCommand(() => _pomodoroService?.Reset(), () => _pomodoroService is not null);
        PomodoroSkipCommand = new RelayCommand(() => _pomodoroService?.SkipPhase(), () => _pomodoroService is not null);

        // Task & Calendar commands
        AddTaskCommand = new AsyncRelayCommand(AddTaskAsync, () => _taskService is not null && !string.IsNullOrWhiteSpace(NewTaskTitle), HandleError);
        AddCalendarTaskCommand = new AsyncRelayCommand(AddCalendarTaskAsync, () => _taskService is not null && !string.IsNullOrWhiteSpace(NewCalendarTaskTitle), HandleError);
        ToggleTaskCommand = new AsyncRelayCommand<TodoTaskItem>(ToggleTaskAsync, t => t is not null && _taskService is not null, HandleError);
        DeleteTaskCommand = new AsyncRelayCommand<TodoTaskItem>(DeleteTaskAsync, t => t is not null && _taskService is not null, HandleError);
        ExportIcsCommand = new AsyncRelayCommand(ExportIcsAsync, () => _taskService is not null, HandleError);
        ImportIcsCommand = new AsyncRelayCommand(ImportIcsAsync, () => _taskService is not null, HandleError);
        PrevCalendarMonthCommand = new RelayCommand(() => ShiftCalendarMonth(-1));
        NextCalendarMonthCommand = new RelayCommand(() => ShiftCalendarMonth(+1));
        SelectCalendarDayCommand = new RelayCommand<CalendarDayCellViewModel>(SelectCalendarDay);

        // Hydration commands
        AddHydrationCupCommand = new AsyncRelayCommand(AddHydrationCupAsync, () => _hydrationService is not null, HandleError);
        SnoozeHydrationCommand = new RelayCommand(SnoozeHydration, () => _hydrationService is not null);

        // Timer commands
        AddCountdownCommand = new RelayCommand(AddCountdown, () => _timerService is not null);
        AddStopwatchCommand = new RelayCommand(AddStopwatch, () => _timerService is not null);
        AddAlarmCommand = new RelayCommand(AddAlarm, () => _timerService is not null);
        ToggleTimerCommand = new RelayCommand<ActiveTimerRowViewModel>(t => { if (t is not null) _timerService?.ToggleRunning(t.Id); });
        RemoveTimerCommand = new RelayCommand<ActiveTimerRowViewModel>(t => { if (t is not null) _timerService?.Remove(t.Id); });

        // Notes commands
        NewNoteCommand = new RelayCommand(StartNewNote);
        SaveNoteCommand = new AsyncRelayCommand(SaveSelectedNoteAsync, () => _notesService is not null && (!string.IsNullOrWhiteSpace(EditorNoteTitle) || !string.IsNullOrWhiteSpace(EditorNoteMarkdown)), HandleError);
        DeleteNoteCommand = new AsyncRelayCommand<QuickNoteItem>(DeleteNoteAsync, n => n is not null && _notesService is not null, HandleError);

        // Utilities & AI commands
        CopyMathResultCommand = new RelayCommand(CopyMathResult, () => !string.IsNullOrWhiteSpace(MathResult));
        ConvertCurrencyCommand = new AsyncRelayCommand(ConvertCurrencyAsync, () => _mathService is not null && CanConvertCurrency, HandleError);
        RunSmartOcrCommand = new AsyncRelayCommand(RunSmartOcrAsync, () => _ocrService is { IsAvailable: true }, HandleError);
        CopyOcrResultCommand = new RelayCommand(CopyOcrResult, () => !string.IsNullOrWhiteSpace(OcrResultText));
        RefreshWeatherCommand = new AsyncRelayCommand(RefreshWeatherAsync, () => _weatherService is not null, HandleError);
        ApplyWeatherCityCommand = new AsyncRelayCommand(ApplyWeatherCityAsync, () => _weatherService is not null, HandleError);
        AskAiCommand = new AsyncRelayCommand(AskAiAsync, () => _aiService is not null && !string.IsNullOrWhiteSpace(AiPrompt), HandleError);
        TranslateAiCommand = new AsyncRelayCommand(TranslateAiAsync, () => _aiService is not null && !string.IsNullOrWhiteSpace(AiPrompt), HandleError);
        CopyAiResponseCommand = new RelayCommand(CopyAiResponse, () => !string.IsNullOrWhiteSpace(AiResponse));

        if (_pomodoroService is not null)
        {
            _pomodoroService.Changed += OnPomodoroChanged;
            ApplyPomodoro(_pomodoroService.Current);
        }

        if (_hydrationService is not null)
        {
            _hydrationService.Changed += OnHydrationChanged;
            ApplyHydration(_hydrationService.Current);
        }

        if (_timerService is not null)
        {
            _timerService.Changed += OnTimersChanged;
            RefreshTimers();
        }

        if (_settingsStore is not null)
        {
            _settingsStore.Changed += OnSettingsChanged;
        }

        OpenNotchStrings.LanguageChanged += OnLanguageChanged;

        ApplySettingsState();
        ApplyWeather(_weatherService?.LastSnapshot);
        _ocrStatusMessage = _ocrService is { IsAvailable: true }
            ? "OCR local de Windows listo (sin conexión)"
            : "Windows.Media.Ocr no disponible en este sistema";

        _ = LoadTasksAsync();
        _ = LoadNotesAsync();
        RebuildCalendarGrid();
    }

    private DateOnly _calendarMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateOnly _selectedCalendarDate = DateOnly.FromDateTime(DateTime.Today);
    private string _newCalendarTaskTitle = string.Empty;

    public ObservableCollection<TodoTaskItem> Tasks { get; }
    public ObservableCollection<TodoTaskItem> SelectedDateTasks { get; }
    public ObservableCollection<CalendarDayCellViewModel> CalendarDays { get; }
    public ObservableCollection<ActiveTimerRowViewModel> ActiveTimers { get; }
    public ObservableCollection<QuickNoteItem> Notes { get; }
    public IReadOnlyList<string> TranslationLanguages { get; }

    public RelayCommand<string> SelectSectionCommand { get; }
    public RelayCommand<string> SelectUtilitiesSectionCommand { get; }
    public RelayCommand<QuickNoteItem> SelectNoteCommand { get; }
    public RelayCommand PomodoroToggleCommand { get; }
    public RelayCommand PomodoroResetCommand { get; }
    public RelayCommand PomodoroSkipCommand { get; }
    public AsyncRelayCommand AddTaskCommand { get; }
    public AsyncRelayCommand AddCalendarTaskCommand { get; }
    public AsyncRelayCommand<TodoTaskItem> ToggleTaskCommand { get; }
    public AsyncRelayCommand<TodoTaskItem> DeleteTaskCommand { get; }
    public AsyncRelayCommand ExportIcsCommand { get; }
    public AsyncRelayCommand ImportIcsCommand { get; }
    public RelayCommand PrevCalendarMonthCommand { get; }
    public RelayCommand NextCalendarMonthCommand { get; }
    public RelayCommand<CalendarDayCellViewModel> SelectCalendarDayCommand { get; }

    public string CalendarMonthLabel =>
        OpenNotchStrings.CurrentCulture.TextInfo.ToTitleCase(_calendarMonth.ToString("MMMM yyyy", OpenNotchStrings.CurrentCulture));

    public string SelectedCalendarDateLabel =>
        _selectedCalendarDate.ToString("ddd d MMM", OpenNotchStrings.CurrentCulture);

    public IReadOnlyList<string> CalendarWeekdayHeaders => OpenNotchStrings.IsEnglish
        ? ["M", "T", "W", "T", "F", "S", "S"]
        : ["L", "M", "X", "J", "V", "S", "D"];

    public bool HasSelectedDateTasks => SelectedDateTasks.Count > 0;

    public string NewCalendarTaskTitle
    {
        get => _newCalendarTaskTitle;
        set
        {
            if (SetProperty(ref _newCalendarTaskTitle, value))
            {
                AddCalendarTaskCommand.RaiseCanExecuteChanged();
            }
        }
    }
    public AsyncRelayCommand AddHydrationCupCommand { get; }
    public RelayCommand SnoozeHydrationCommand { get; }
    public RelayCommand AddCountdownCommand { get; }
    public RelayCommand AddStopwatchCommand { get; }
    public RelayCommand AddAlarmCommand { get; }
    public RelayCommand<ActiveTimerRowViewModel> ToggleTimerCommand { get; }
    public RelayCommand<ActiveTimerRowViewModel> RemoveTimerCommand { get; }
    public RelayCommand NewNoteCommand { get; }
    public AsyncRelayCommand SaveNoteCommand { get; }
    public AsyncRelayCommand<QuickNoteItem> DeleteNoteCommand { get; }
    public RelayCommand CopyMathResultCommand { get; }
    public AsyncRelayCommand ConvertCurrencyCommand { get; }
    public AsyncRelayCommand RunSmartOcrCommand { get; }
    public RelayCommand CopyOcrResultCommand { get; }
    public AsyncRelayCommand RefreshWeatherCommand { get; }
    public AsyncRelayCommand ApplyWeatherCityCommand { get; }
    public AsyncRelayCommand AskAiCommand { get; }
    public AsyncRelayCommand TranslateAiCommand { get; }
    public RelayCommand CopyAiResponseCommand { get; }

    public TodaySection ActiveSection
    {
        get => _activeSection;
        set => SetProperty(ref _activeSection, value);
    }

    public UtilitiesSubSection ActiveUtilitiesSection
    {
        get => _activeUtilitiesSection;
        set => SetProperty(ref _activeUtilitiesSection, value);
    }

    public string? StatusToast
    {
        get => _statusToast;
        private set => SetProperty(ref _statusToast, value);
    }

    public bool HasRunningClock => IsPomodoroRunning || ActiveTimers.Any(t => t.IsRunning);
    public string TodayDateLabel => DateTime.Now.ToString("ddd, d MMM", OpenNotchStrings.CurrentCulture);

    // --- Pomodoro ---
    public string PomodoroTimeFormatted { get => _pomodoroTimeFormatted; private set => SetProperty(ref _pomodoroTimeFormatted, value); }
    public string PomodoroPhaseLabel { get => _pomodoroPhaseLabel; private set => SetProperty(ref _pomodoroPhaseLabel, value); }
    public double PomodoroProgressPercent { get => _pomodoroProgressPercent; private set => SetProperty(ref _pomodoroProgressPercent, value); }
    public int PomodoroCompletedToday { get => _pomodoroCompletedToday; private set => SetProperty(ref _pomodoroCompletedToday, value); }
    public bool IsPomodoroRunning
    {
        get => _isPomodoroRunning;
        private set
        {
            if (SetProperty(ref _isPomodoroRunning, value))
            {
                OnPropertyChanged(nameof(PomodoroToggleLabel));
                OnPropertyChanged(nameof(HasRunningClock));
            }
        }
    }

    public string PomodoroToggleLabel => IsPomodoroRunning
        ? OpenNotchStrings.Pick("Pausar", "Pause")
        : OpenNotchStrings.Pick("Iniciar", "Start");

    // --- Tasks ---
    public string NewTaskTitle
    {
        get => _newTaskTitle;
        set
        {
            if (SetProperty(ref _newTaskTitle, value))
            {
                AddTaskCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasTasks => Tasks.Count > 0;
    public string TasksSummaryLabel
    {
        get
        {
            int pending = Tasks.Count(t => !t.IsCompleted);
            return pending switch
            {
                0 => OpenNotchStrings.Pick("Todo al día", "All caught up"),
                1 => OpenNotchStrings.Pick("1 pendiente", "1 pending"),
                _ => OpenNotchStrings.Format("{0} pendientes", "{0} pending", pending)
            };
        }
    }

    // --- Hydration ---
    public string HydrationProgressLabel => OpenNotchStrings.Format("{0} / {1} vasos", "{0} / {1} glasses", _hydrationCups, _hydrationGoal);
    public string HydrationLitersLabel => string.Format(
        CultureInfo.InvariantCulture,
        "{0:0.00} / {1:0.00} L",
        _hydrationCups * 0.25,
        _hydrationGoal * 0.25);
    public double HydrationProgressPercent { get => _hydrationProgressPercent; private set => SetProperty(ref _hydrationProgressPercent, value); }
    public string? HydrationSnoozeNote { get => _hydrationSnoozeNote; private set => SetProperty(ref _hydrationSnoozeNote, value); }

    // --- Timers ---
    public string NewTimerLabel { get => _newTimerLabel; set => SetProperty(ref _newTimerLabel, value); }
    public string NewTimerMinutesText { get => _newTimerMinutesText; set => SetProperty(ref _newTimerMinutesText, value); }
    public string NewAlarmTimeText { get => _newAlarmTimeText; set => SetProperty(ref _newAlarmTimeText, value); }
    public bool HasActiveTimers => ActiveTimers.Count > 0;

    // --- Notes ---
    public string NoteSearchQuery
    {
        get => _noteSearchQuery;
        set
        {
            if (SetProperty(ref _noteSearchQuery, value))
            {
                _ = LoadNotesAsync();
            }
        }
    }

    public bool HasNotes => Notes.Count > 0;
    public bool HasSelectedNote => _selectedNote is not null;

    public QuickNoteItem? SelectedNote
    {
        get => _selectedNote;
        set
        {
            if (SetProperty(ref _selectedNote, value))
            {
                OnPropertyChanged(nameof(HasSelectedNote));
                if (value is not null)
                {
                    EditorNoteTitle = value.Title;
                    EditorNoteMarkdown = value.MarkdownContent;
                    EditorNotePinned = value.IsPinned;
                }
            }
        }
    }

    public string EditorNoteTitle
    {
        get => _editorNoteTitle;
        set
        {
            if (SetProperty(ref _editorNoteTitle, value))
            {
                SaveNoteCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string EditorNoteMarkdown
    {
        get => _editorNoteMarkdown;
        set
        {
            if (SetProperty(ref _editorNoteMarkdown, value))
            {
                SaveNoteCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool EditorNotePinned
    {
        get => _editorNotePinned;
        set => SetProperty(ref _editorNotePinned, value);
    }

    // --- Quick Math ---
    public string MathExpression
    {
        get => _mathExpression;
        set
        {
            if (SetProperty(ref _mathExpression, value))
            {
                EvaluateMathLive();
            }
        }
    }

    public string MathResult
    {
        get => _mathResult;
        private set
        {
            if (SetProperty(ref _mathResult, value))
            {
                CopyMathResultCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string? MathExplanation
    {
        get => _mathExplanation;
        private set => SetProperty(ref _mathExplanation, value);
    }

    public bool CanConvertCurrency
    {
        get => _canConvertCurrency;
        private set
        {
            if (SetProperty(ref _canConvertCurrency, value))
            {
                ConvertCurrencyCommand.RaiseCanExecuteChanged();
            }
        }
    }

    // --- OCR ---
    public bool IsOcrAvailable => _ocrService?.IsAvailable ?? false;

    public string? OcrResultText
    {
        get => _ocrResultText;
        private set
        {
            if (SetProperty(ref _ocrResultText, value))
            {
                CopyOcrResultCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string OcrStatusMessage { get => _ocrStatusMessage; private set => SetProperty(ref _ocrStatusMessage, value); }

    // --- Weather ---
    public WeatherSnapshot? Weather { get => _weather; private set => SetProperty(ref _weather, value); }
    public bool HasWeather => _weather is not null;
    public string WeatherTempLabel => _weather is null ? "--°C" : $"{Math.Round(_weather.TemperatureCelsius):0}°C";
    public string WeatherDetailsLabel => _weather is null
        ? string.Empty
        : $"{_weather.ConditionSummary} · Sensación {Math.Round(_weather.FeelsLikeCelsius):0}°C · Viento {_weather.WindSpeedKmh:0} km/h";
    public string WeatherAttribution => _weather?.Attribution ?? string.Empty;
    public string WeatherStatusMessage { get => _weatherStatusMessage; private set => SetProperty(ref _weatherStatusMessage, value); }

    // --- Prayer Times ---
    public bool IsPrayerEnabled { get => _isPrayerEnabled; private set => SetProperty(ref _isPrayerEnabled, value); }
    public PrayerTimesSnapshot? PrayerTimes { get => _prayerTimes; private set => SetProperty(ref _prayerTimes, value); }
    public string PrayerNextLabel => _prayerTimes is null
        ? string.Empty
        : $"Próxima: {_prayerTimes.NextPrayerName} en {(int)_prayerTimes.TimeUntilNext.TotalHours}h {_prayerTimes.TimeUntilNext.Minutes:D2}m";
    public string PrayerScheduleSummary => _prayerTimes is null
        ? string.Empty
        : $"Fajr {_prayerTimes.Fajr:HH:mm} · Dhuhr {_prayerTimes.Dhuhr:HH:mm} · Asr {_prayerTimes.Asr:HH:mm} · Maghrib {_prayerTimes.Maghrib:HH:mm} · Isha {_prayerTimes.Isha:HH:mm}";

    // --- AI ---
    public string AiPrompt
    {
        get => _aiPrompt;
        set
        {
            if (SetProperty(ref _aiPrompt, value))
            {
                AskAiCommand.RaiseCanExecuteChanged();
                TranslateAiCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string AiResponse
    {
        get => _aiResponse;
        private set
        {
            if (SetProperty(ref _aiResponse, value))
            {
                CopyAiResponseCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string? AiError { get => _aiError; private set => SetProperty(ref _aiError, value); }
    public string AiTargetLanguage { get => _aiTargetLanguage; set => SetProperty(ref _aiTargetLanguage, value); }
    public bool UseRemoteByok { get => _useRemoteByok; set => SetProperty(ref _useRemoteByok, value); }
    public bool CanUseRemoteByok { get => _canUseRemoteByok; private set => SetProperty(ref _canUseRemoteByok, value); }
    public string AiModeNotice { get => _aiModeNotice; private set => SetProperty(ref _aiModeNotice, value); }

    /// <summary>
    /// Refreshes active timer readouts once per second strictly while the view is visible.
    /// </summary>
    public void TickLiveTimers()
    {
        if (IsDisposed)
        {
            return;
        }

        if (_pomodoroService is not null)
        {
            ApplyPomodoro(_pomodoroService.Current);
        }

        if (_timerService is not null && _timerService.Items.Any(t => t.IsRunning))
        {
            RefreshTimers();
        }
    }

    private void SelectSection(string? name)
    {
        if (!string.IsNullOrWhiteSpace(name) && Enum.TryParse<TodaySection>(name, ignoreCase: true, out TodaySection parsed))
        {
            ActiveSection = parsed;
        }
    }

    private string _weatherCityInput = string.Empty;
    public string WeatherCityInput
    {
        get => _weatherCityInput;
        set => SetProperty(ref _weatherCityInput, value);
    }

    private void SelectUtilitiesSection(string? name)
    {
        if (!string.IsNullOrWhiteSpace(name) && Enum.TryParse<UtilitiesSubSection>(name, ignoreCase: true, out UtilitiesSubSection parsed))
        {
            ActiveUtilitiesSection = parsed;
            if (parsed == UtilitiesSubSection.Weather && Weather is null)
            {
                PrivacyNetworkSettings? privacy = _settingsStore?.Current.Privacy;
                if (privacy is { StrictOfflineMode: false, EnableWeatherOptIn: true } &&
                    (!string.IsNullOrWhiteSpace(privacy.WeatherCity) || (privacy.WeatherLatitude.HasValue && privacy.WeatherLongitude.HasValue)))
                {
                    _ = RefreshWeatherAsync();
                }
            }
        }
    }

    private void TogglePomodoro()
    {
        if (_pomodoroService is null)
        {
            return;
        }

        if (_pomodoroService.Current.IsRunning)
        {
            _pomodoroService.Pause();
        }
        else
        {
            _pomodoroService.StartOrResume();
        }
    }

    private void OnPomodoroChanged(object? sender, PomodoroSnapshot snapshot)
    {
        DispatchToUi(() => ApplyPomodoro(snapshot));
    }

    private void ApplyPomodoro(PomodoroSnapshot snapshot)
    {
        PomodoroTimeFormatted = $"{(int)Math.Max(0, snapshot.Remaining.TotalMinutes):D2}:{Math.Max(0, snapshot.Remaining.Seconds):D2}";
        IsPomodoroRunning = snapshot.IsRunning;
        PomodoroCompletedToday = snapshot.CompletedFocusSessionsToday;
        PomodoroPhaseLabel = snapshot.Phase switch
        {
            PomodoroPhase.Focus => OpenNotchStrings.Pick("Enfoque", "Focus"),
            PomodoroPhase.ShortBreak => OpenNotchStrings.Pick("Descanso corto", "Short break"),
            PomodoroPhase.LongBreak => OpenNotchStrings.Pick("Descanso largo", "Long break"),
            _ => OpenNotchStrings.Pick("En espera", "Ready")
        };

        double total = snapshot.TotalDuration.TotalSeconds;
        double elapsed = Math.Clamp(total - snapshot.Remaining.TotalSeconds, 0.0, Math.Max(1.0, total));
        PomodoroProgressPercent = total > 0 ? Math.Clamp((elapsed / total) * 100.0, 0.0, 100.0) : 0.0;
    }

    private async Task LoadTasksAsync()
    {
        if (_taskService is null)
        {
            return;
        }

        try
        {
            IReadOnlyList<TodoTaskItem> items = await _taskService.GetTasksAsync();
            DispatchToUi(() =>
            {
                Tasks.Clear();
                foreach (TodoTaskItem item in items)
                {
                    Tasks.Add(item);
                }

                OnPropertyChanged(nameof(HasTasks));
                OnPropertyChanged(nameof(TasksSummaryLabel));
                RebuildCalendarGrid();
            });
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
    }

    private void ShiftCalendarMonth(int deltaMonths)
    {
        _calendarMonth = _calendarMonth.AddMonths(deltaMonths);
        OnPropertyChanged(nameof(CalendarMonthLabel));
        RebuildCalendarGrid();
    }

    private void SelectCalendarDay(CalendarDayCellViewModel? cell)
    {
        if (cell is null)
        {
            return;
        }

        _selectedCalendarDate = cell.Date;
        if (cell.Date.Month != _calendarMonth.Month || cell.Date.Year != _calendarMonth.Year)
        {
            _calendarMonth = new DateOnly(cell.Date.Year, cell.Date.Month, 1);
            OnPropertyChanged(nameof(CalendarMonthLabel));
        }

        OnPropertyChanged(nameof(SelectedCalendarDateLabel));
        RebuildCalendarGrid();
    }

    private void RebuildCalendarGrid()
    {
        DateOnly today = DateOnly.FromDateTime(DateTime.Today);
        HashSet<DateOnly> datesWithTasks = [];
        foreach (TodoTaskItem item in Tasks)
        {
            if (item.DueDate is { } due)
            {
                datesWithTasks.Add(due);
            }
        }

        // Monday-first 6x7 grid (42 cells)
        int firstDow = ((int)_calendarMonth.DayOfWeek + 6) % 7;
        DateOnly gridStart = _calendarMonth.AddDays(-firstDow);

        CalendarDays.Clear();
        for (int i = 0; i < 42; i++)
        {
            DateOnly day = gridStart.AddDays(i);
            CalendarDays.Add(new CalendarDayCellViewModel(
                date: day,
                isCurrentMonth: day.Month == _calendarMonth.Month && day.Year == _calendarMonth.Year,
                isToday: day == today,
                isSelected: day == _selectedCalendarDate,
                hasTasks: datesWithTasks.Contains(day)));
        }

        SelectedDateTasks.Clear();
        foreach (TodoTaskItem item in Tasks)
        {
            if (item.DueDate == _selectedCalendarDate)
            {
                SelectedDateTasks.Add(item);
            }
        }

        OnPropertyChanged(nameof(HasSelectedDateTasks));
    }

    private async Task AddTaskAsync()
    {
        if (_taskService is null || string.IsNullOrWhiteSpace(NewTaskTitle))
        {
            return;
        }

        string title = NewTaskTitle.Trim();
        NewTaskTitle = string.Empty;
        await _taskService.AddTaskAsync(title, dueDate: DateOnly.FromDateTime(DateTime.Today));
        await LoadTasksAsync();
    }

    private async Task AddCalendarTaskAsync()
    {
        if (_taskService is null || string.IsNullOrWhiteSpace(NewCalendarTaskTitle))
        {
            return;
        }

        string title = NewCalendarTaskTitle.Trim();
        NewCalendarTaskTitle = string.Empty;
        await _taskService.AddTaskAsync(title, dueDate: _selectedCalendarDate);
        await LoadTasksAsync();
        ShowToast($"Añadida para {SelectedCalendarDateLabel} ✓");
    }

    private async Task ImportIcsAsync()
    {
        if (_taskService is null)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Importar calendario (.ics — Google Calendar, Outlook, Apple)",
            Filter = "Calendario iCalendar (*.ics)|*.ics|Todos los archivos (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() == true)
        {
            string content = await File.ReadAllTextAsync(dialog.FileName);
            int imported = await _taskService.ImportIcsAsync(content);
            await LoadTasksAsync();
            ShowToast(imported > 0 ? $"Importados {imported} evento(s)/tarea(s) ✓" : "No se encontraron eventos nuevos en el .ics");
        }
    }

    private async Task ToggleTaskAsync(TodoTaskItem? item)
    {
        if (_taskService is null || item is null)
        {
            return;
        }

        await _taskService.ToggleCompletedAsync(item.Id);
        await LoadTasksAsync();
    }

    private async Task DeleteTaskAsync(TodoTaskItem? item)
    {
        if (_taskService is null || item is null)
        {
            return;
        }

        await _taskService.DeleteTaskAsync(item.Id);
        await LoadTasksAsync();
    }

    private async Task ExportIcsAsync()
    {
        if (_taskService is null)
        {
            return;
        }

        string ics = await _taskService.ExportIcsAsync();
        var dialog = new SaveFileDialog
        {
            Title = "Exportar tareas a calendario (.ics)",
            Filter = "Calendario iCalendar (*.ics)|*.ics",
            FileName = $"opennotch-tasks-{DateTime.Now:yyyyMMdd}.ics"
        };

        if (dialog.ShowDialog() == true)
        {
            await File.WriteAllTextAsync(dialog.FileName, ics);
            ShowToast("Exportado a .ics ✓");
        }
    }

    private void OnHydrationChanged(object? sender, HydrationSnapshot snapshot)
    {
        DispatchToUi(() => ApplyHydration(snapshot));
    }

    private void ApplyHydration(HydrationSnapshot snapshot)
    {
        _hydrationCups = snapshot.CupsToday;
        _hydrationGoal = Math.Max(1, snapshot.DailyGoalCups);
        HydrationProgressPercent = Math.Clamp((_hydrationCups / (double)_hydrationGoal) * 100.0, 0.0, 100.0);
        HydrationSnoozeNote = snapshot.SnoozedUntilUtc.HasValue && snapshot.SnoozedUntilUtc.Value > DateTimeOffset.UtcNow
            ? $"Pospuesto hasta {snapshot.SnoozedUntilUtc.Value.ToLocalTime():HH:mm}"
            : null;
        OnPropertyChanged(nameof(HydrationProgressLabel));
        OnPropertyChanged(nameof(HydrationLitersLabel));
    }

    private async Task AddHydrationCupAsync()
    {
        if (_hydrationService is null)
        {
            return;
        }

        await _hydrationService.AddCupAsync(1);
        ApplyHydration(_hydrationService.Current);
    }

    private void SnoozeHydration()
    {
        if (_hydrationService is null)
        {
            return;
        }

        _hydrationService.Snooze(TimeSpan.FromHours(1));
        ApplyHydration(_hydrationService.Current);
        ShowToast("Recordatorio de hidratación pospuesto 1 h");
    }

    private void OnTimersChanged(object? sender, EventArgs e)
    {
        DispatchToUi(RefreshTimers);
    }

    private void RefreshTimers()
    {
        ActiveTimers.Clear();
        if (_timerService is not null)
        {
            foreach (ActiveTimerItem item in _timerService.Items)
            {
                ActiveTimers.Add(new ActiveTimerRowViewModel(item));
            }
        }

        OnPropertyChanged(nameof(HasActiveTimers));
        OnPropertyChanged(nameof(HasRunningClock));
    }

    private void AddCountdown()
    {
        if (_timerService is null)
        {
            return;
        }

        if (!double.TryParse(NewTimerMinutesText, NumberStyles.Float, CultureInfo.InvariantCulture, out double minutes) || minutes <= 0)
        {
            minutes = 5;
        }

        string label = string.IsNullOrWhiteSpace(NewTimerLabel) ? $"Cuenta atrás {minutes:0.#}m" : NewTimerLabel.Trim();
        _timerService.AddCountdown(label, TimeSpan.FromMinutes(Math.Clamp(minutes, 0.1, 1440)));
        NewTimerLabel = string.Empty;
        RefreshTimers();
    }

    private void AddStopwatch()
    {
        if (_timerService is null)
        {
            return;
        }

        string label = string.IsNullOrWhiteSpace(NewTimerLabel) ? "Cronómetro" : NewTimerLabel.Trim();
        _timerService.AddStopwatch(label);
        NewTimerLabel = string.Empty;
        RefreshTimers();
    }

    private void AddAlarm()
    {
        if (_timerService is null)
        {
            return;
        }

        if (!TimeOnly.TryParse(NewAlarmTimeText, CultureInfo.InvariantCulture, DateTimeStyles.None, out TimeOnly alarmTime))
        {
            alarmTime = TimeOnly.FromDateTime(DateTime.Now.AddMinutes(30));
        }

        string label = string.IsNullOrWhiteSpace(NewTimerLabel) ? $"Alarma {alarmTime:HH:mm}" : NewTimerLabel.Trim();
        _timerService.AddAlarm(label, alarmTime);
        NewTimerLabel = string.Empty;
        RefreshTimers();
    }

    private async Task LoadNotesAsync()
    {
        if (_notesService is null)
        {
            return;
        }

        try
        {
            IReadOnlyList<QuickNoteItem> notes = await _notesService.GetNotesAsync(
                string.IsNullOrWhiteSpace(NoteSearchQuery) ? null : NoteSearchQuery.Trim());

            DispatchToUi(() =>
            {
                Guid? prevId = SelectedNote?.Id;
                Notes.Clear();
                foreach (QuickNoteItem note in notes)
                {
                    Notes.Add(note);
                }

                if (prevId.HasValue)
                {
                    SelectedNote = Notes.FirstOrDefault(n => n.Id == prevId.Value);
                }

                OnPropertyChanged(nameof(HasNotes));
            });
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
    }

    private void StartNewNote()
    {
        _selectedNote = null;
        OnPropertyChanged(nameof(SelectedNote));
        OnPropertyChanged(nameof(HasSelectedNote));
        EditorNoteTitle = string.Empty;
        EditorNoteMarkdown = string.Empty;
        EditorNotePinned = false;
    }

    private async Task SaveSelectedNoteAsync()
    {
        if (_notesService is null)
        {
            return;
        }

        string title = string.IsNullOrWhiteSpace(EditorNoteTitle) ? "Nota rápida" : EditorNoteTitle.Trim();
        var item = new QuickNoteItem(
            SelectedNote?.Id ?? Guid.NewGuid(),
            title,
            EditorNoteMarkdown ?? string.Empty,
            EditorNotePinned,
            DateTimeOffset.UtcNow);

        QuickNoteItem saved = await _notesService.SaveNoteAsync(item);
        await LoadNotesAsync();
        DispatchToUi(() => SelectedNote = Notes.FirstOrDefault(n => n.Id == saved.Id) ?? saved);
        ShowToast("Nota guardada ✓");
    }

    private async Task DeleteNoteAsync(QuickNoteItem? note)
    {
        if (_notesService is null || note is null)
        {
            return;
        }

        await _notesService.DeleteNoteAsync(note.Id);
        if (SelectedNote?.Id == note.Id)
        {
            StartNewNote();
        }

        await LoadNotesAsync();
    }

    private void EvaluateMathLive()
    {
        if (string.IsNullOrWhiteSpace(MathExpression))
        {
            MathResult = string.Empty;
            MathExplanation = null;
            CanConvertCurrency = false;
            return;
        }

        CanConvertCurrency = CurrencyExpressionRegex.IsMatch(MathExpression.Trim());

        if (_mathService is not null && _mathService.TryEvaluate(MathExpression, out string result, out string? explanation))
        {
            MathResult = result;
            MathExplanation = explanation;
        }
        else if (CanConvertCurrency)
        {
            MathResult = string.Empty;
            MathExplanation = "Pulsa «Convertir» para consultar divisas (opt-in)";
        }
        else
        {
            MathResult = string.Empty;
            MathExplanation = null;
        }
    }

    private void CopyMathResult()
    {
        if (!string.IsNullOrWhiteSpace(MathResult))
        {
            Clipboard.SetText(MathResult);
            ShowToast("Resultado copiado ✓");
        }
    }

    private async Task ConvertCurrencyAsync()
    {
        if (_mathService is null)
        {
            return;
        }

        Match match = CurrencyExpressionRegex.Match(MathExpression.Trim());
        if (!match.Success)
        {
            return;
        }

        decimal amount = decimal.Parse(match.Groups["amount"].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        string from = match.Groups["from"].Value.ToUpperInvariant();
        string to = match.Groups["to"].Value.ToUpperInvariant();

        (decimal? converted, DateTimeOffset? updatedUtc, string? error) =
            await _mathService.ConvertCurrencyAsync(amount, from, to);

        DispatchToUi(() =>
        {
            if (converted.HasValue)
            {
                MathResult = $"{converted.Value:0.##} {to}";
                MathExplanation = updatedUtc.HasValue
                    ? $"Tipo de cambio · {updatedUtc.Value.ToLocalTime():dd/MM HH:mm}"
                    : $"{amount} {from} → {to}";
            }
            else
            {
                MathExplanation = error ?? "Conversión de divisas no disponible en Modo Offline.";
            }
        });
    }

    private async Task RunSmartOcrAsync()
    {
        if (_ocrService is null || !_ocrService.IsAvailable)
        {
            OcrStatusMessage = "OCR local no disponible.";
            return;
        }

        OcrStatusMessage = "Analizando pantalla localmente (Windows OCR)...";
        (int left, int top, int width, int height) = ResolvePrimaryPhysicalScreenBounds();

        string? text = await _ocrService.RecognizeScreenRegionAsync(left, top, width, height);
        DispatchToUi(() =>
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                OcrResultText = null;
                OcrStatusMessage = "No se detectó texto legible en pantalla.";
            }
            else
            {
                OcrResultText = text.Trim();
                OcrStatusMessage = "Texto reconocido localmente (0 datos enviados).";
            }
        });
    }

    private (int Left, int Top, int Width, int Height) ResolvePrimaryPhysicalScreenBounds()
    {
        MonitorDescriptor? primary = _windowInterop?.EnumerateMonitors().FirstOrDefault(m => m.IsPrimary)
            ?? _windowInterop?.EnumerateMonitors().FirstOrDefault();

        if (primary is { PhysicalWidth: >= 320, PhysicalHeight: >= 200 })
        {
            return (primary.PhysicalLeft, primary.PhysicalTop, primary.PhysicalWidth, primary.PhysicalHeight);
        }

        double dpiScale = 1.0;
        if (Application.Current?.MainWindow is { } win &&
            System.Windows.PresentationSource.FromVisual(win)?.CompositionTarget is { } target)
        {
            dpiScale = Math.Max(1.0, target.TransformToDevice.M11);
        }

        int width = Math.Max(320, (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpiScale));
        int height = Math.Max(200, (int)Math.Round(SystemParameters.PrimaryScreenHeight * dpiScale));
        return (0, 0, width, height);
    }

    private void CopyOcrResult()
    {
        if (!string.IsNullOrWhiteSpace(OcrResultText))
        {
            Clipboard.SetText(OcrResultText);
            ShowToast("Texto OCR copiado ✓");
        }
    }

    private async Task ApplyWeatherCityAsync()
    {
        string city = (WeatherCityInput ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(city))
        {
            WeatherStatusMessage = "Escribe una ciudad (ej: Madrid, Barcelona, México) y pulsa Buscar.";
            return;
        }

        if (_settingsStore is not null)
        {
            await _settingsStore.UpdateAsync(s => s with
            {
                Privacy = s.Privacy with
                {
                    WeatherCity = city,
                    WeatherLatitude = null,
                    WeatherLongitude = null
                }
            });
        }

        await RefreshWeatherAsync();
    }

    private async Task RefreshWeatherAsync()
    {
        if (_weatherService is null)
        {
            return;
        }

        PrivacyNetworkSettings? privacy = _settingsStore?.Current.Privacy;
        if (privacy is not null && (privacy.StrictOfflineMode || !privacy.EnableWeatherOptIn))
        {
            WeatherStatusMessage = "Clima desactivado (activa Clima y desactiva Modo Offline en Ajustes → Privacidad).";
            return;
        }

        if (privacy is not null &&
            string.IsNullOrWhiteSpace(privacy.WeatherCity) &&
            (!privacy.WeatherLatitude.HasValue || !privacy.WeatherLongitude.HasValue))
        {
            if (!string.IsNullOrWhiteSpace(WeatherCityInput))
            {
                await ApplyWeatherCityAsync();
                return;
            }

            WeatherStatusMessage = "Escribe tu ciudad arriba (ej: Madrid) y pulsa Buscar para ver el clima.";
            return;
        }

        WeatherStatusMessage = "Actualizando clima...";
        WeatherSnapshot? snap = await _weatherService.RefreshAsync();
        DispatchToUi(() => ApplyWeather(snap, attemptedLookup: true));
    }

    public Brush WeatherSkyBackgroundBrush => BuildWeatherSkyBackground(_weather);
    public Brush WeatherSkyBorderBrush => BuildWeatherSkyBorder(_weather);

    private static Brush BuildWeatherSkyBackground(WeatherSnapshot? snap)
    {
        if (snap is null)
        {
            var idle = new SolidColorBrush(Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF));
            idle.Freeze();
            return idle;
        }

        bool isNight = DateTime.Now.Hour is < 6 or >= 20;
        (Color top, Color bottom) = snap.WeatherCode switch
        {
            0 when !isNight => (Color.FromArgb(0x2E, 0xF7, 0xC9, 0x48), Color.FromArgb(0x16, 0x38, 0xBD, 0xF8)), // Sunny warm sky
            0 => (Color.FromArgb(0x2E, 0x31, 0x2E, 0x81), Color.FromArgb(0x18, 0x0F, 0x17, 0x2A)),              // Clear starlit night
            1 or 2 when !isNight => (Color.FromArgb(0x28, 0x60, 0xCD, 0xFF), Color.FromArgb(0x14, 0x94, 0xA3, 0xB8)),
            >= 51 and <= 67 or >= 80 and <= 82 => (Color.FromArgb(0x2E, 0x0E, 0x74, 0x90), Color.FromArgb(0x18, 0x1E, 0x3A, 0x8A)), // Rain
            >= 71 and <= 77 or 85 or 86 => (Color.FromArgb(0x2B, 0xBA, 0xE6, 0xFD), Color.FromArgb(0x14, 0x60, 0xCD, 0xFF)),        // Snow
            >= 95 => (Color.FromArgb(0x32, 0x7C, 0x3A, 0xED), Color.FromArgb(0x1A, 0x1E, 0x1B, 0x4B)),                              // Storm
            _ => (Color.FromArgb(0x22, 0x64, 0x74, 0x8B), Color.FromArgb(0x12, 0x1E, 0x29, 0x3B))                                   // Cloudy / Fog
        };

        var grad = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(1, 1));
        grad.Freeze();
        return grad;
    }

    private static Brush BuildWeatherSkyBorder(WeatherSnapshot? snap)
    {
        Color c = snap?.WeatherCode switch
        {
            null => Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF),
            0 when DateTime.Now.Hour is >= 6 and < 20 => Color.FromArgb(0x48, 0xF7, 0xC9, 0x48),
            >= 51 and <= 67 or >= 80 and <= 82 => Color.FromArgb(0x48, 0x38, 0xBD, 0xF8),
            >= 95 => Color.FromArgb(0x52, 0xA7, 0x8B, 0xFA),
            _ => Color.FromArgb(0x36, 0x60, 0xCD, 0xFF)
        };
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private void ApplyWeather(WeatherSnapshot? snap, bool attemptedLookup = false)
    {
        Weather = snap;
        OnPropertyChanged(nameof(HasWeather));
        OnPropertyChanged(nameof(WeatherTempLabel));
        OnPropertyChanged(nameof(WeatherDetailsLabel));
        OnPropertyChanged(nameof(WeatherAttribution));
        OnPropertyChanged(nameof(WeatherSkyBackgroundBrush));
        OnPropertyChanged(nameof(WeatherSkyBorderBrush));

        if (snap is not null)
        {
            WeatherStatusMessage = string.Empty;
            return;
        }

        PrivacyNetworkSettings? privacy = _settingsStore?.Current.Privacy;
        if (privacy is not null && (privacy.StrictOfflineMode || !privacy.EnableWeatherOptIn))
        {
            WeatherStatusMessage = OpenNotchStrings.Pick(
                "Clima desactivado (opt-in en Ajustes → Privacidad).",
                "Weather disabled (opt-in under Settings → Privacy).");
        }
        else if (privacy is not null &&
                 string.IsNullOrWhiteSpace(privacy.WeatherCity) &&
                 (!privacy.WeatherLatitude.HasValue || !privacy.WeatherLongitude.HasValue))
        {
            WeatherStatusMessage = OpenNotchStrings.Pick(
                "Escribe tu ciudad arriba (ej: Madrid) y pulsa Buscar para ver el clima.",
                "Type your city above (e.g. London) and click Search to load weather.");
        }
        else if (attemptedLookup)
        {
            WeatherStatusMessage = OpenNotchStrings.Format(
                "No se encontró el clima para «{0}». Revisa el nombre o tu conexión.",
                "Could not find weather for \"{0}\". Check the city name or connection.",
                privacy?.WeatherCity);
        }
        else
        {
            WeatherStatusMessage = OpenNotchStrings.Pick(
                "Pulsa Actualizar para obtener el clima actual.",
                "Click Refresh to fetch current weather.");
        }
    }

    private void OnLanguageChanged(object? sender, string _)
    {
        DispatchToUi(() =>
        {
            if (_pomodoroService is not null)
            {
                ApplyPomodoro(_pomodoroService.Current);
            }
            ApplySettingsState();
            OnPropertyChanged(nameof(TodayDateLabel));
            OnPropertyChanged(nameof(PomodoroToggleLabel));
            OnPropertyChanged(nameof(TasksSummaryLabel));
            OnPropertyChanged(nameof(HydrationProgressLabel));
            OnPropertyChanged(nameof(CalendarMonthLabel));
            OnPropertyChanged(nameof(SelectedCalendarDateLabel));
            OnPropertyChanged(nameof(CalendarWeekdayHeaders));
        });
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        DispatchToUi(ApplySettingsState);
    }

    private void ApplySettingsState()
    {
        AppSettings? settings = _settingsStore?.Current;
        if (settings is null)
        {
            IsPrayerEnabled = false;
            CanUseRemoteByok = false;
            AiModeNotice = "IA opcional · Envío explícito al pulsar botón";
            return;
        }

        // Prayer times (100% local astronomical calculation)
        IsPrayerEnabled = settings.Productivity.PrayerTimesEnabled && _prayerService is not null;
        if (IsPrayerEnabled && _prayerService is not null)
        {
            DateTime now = DateTime.Now;
            PrayerTimes = _prayerService.CalculateForDate(
                DateOnly.FromDateTime(now),
                settings.Productivity.PrayerLatitude,
                settings.Productivity.PrayerLongitude,
                TimeZoneInfo.Local.GetUtcOffset(now));
            OnPropertyChanged(nameof(PrayerNextLabel));
            OnPropertyChanged(nameof(PrayerScheduleSummary));
        }
        else
        {
            PrayerTimes = null;
        }

        // AI privacy mode
        PrivacyNetworkSettings privacy = settings.Privacy;
        CanUseRemoteByok = !privacy.StrictOfflineMode && privacy.EnableRemoteAiByokOptIn;
        if (!CanUseRemoteByok)
        {
            UseRemoteByok = false;
        }

        AiModeNotice = (privacy.EnableLocalAiOptIn, CanUseRemoteByok) switch
        {
            (false, false) => OpenNotchStrings.Pick(
                "IA desactivada · Activa Ollama local o BYOK en Ajustes → Privacidad",
                "AI disabled · Enable local Ollama or BYOK in Settings → Privacy"),
            (true, true) => OpenNotchStrings.Pick(
                "Ollama local o BYOK remoto opt-in · Solo se envía al pulsar botón",
                "Local Ollama or opt-in BYOK · Only sends when you click a button"),
            (true, false) => OpenNotchStrings.Format(
                "Ollama local ({0}) · Solo se envía al pulsar botón",
                "Local Ollama ({0}) · Only sends when you click a button",
                privacy.LocalAiModel),
            (false, true) => OpenNotchStrings.Pick(
                "BYOK remoto opt-in · Solo se envía al pulsar botón",
                "Remote BYOK opt-in · Only sends when you click a button")
        };

        if (string.IsNullOrWhiteSpace(WeatherCityInput) && !string.IsNullOrWhiteSpace(privacy.WeatherCity))
        {
            WeatherCityInput = privacy.WeatherCity;
        }

        ApplyWeather(_weather ?? _weatherService?.LastSnapshot);
    }

    private async Task AskAiAsync()
    {
        if (_aiService is null || string.IsNullOrWhiteSpace(AiPrompt))
        {
            return;
        }

        AiError = null;
        AiResponse = "Consultando...";
        (string? response, string? error) = await _aiService.AskAsync(AiPrompt.Trim(), UseRemoteByok);
        DispatchToUi(() =>
        {
            AiResponse = response ?? string.Empty;
            AiError = error;
        });
    }

    private async Task TranslateAiAsync()
    {
        if (_aiService is null || string.IsNullOrWhiteSpace(AiPrompt))
        {
            return;
        }

        AiError = null;
        AiResponse = $"Traduciendo a {AiTargetLanguage}...";
        (string? translated, string? error) = await _aiService.TranslateAsync(AiPrompt.Trim(), AiTargetLanguage, UseRemoteByok);
        DispatchToUi(() =>
        {
            AiResponse = translated ?? string.Empty;
            AiError = error;
        });
    }

    private void CopyAiResponse()
    {
        if (!string.IsNullOrWhiteSpace(AiResponse))
        {
            Clipboard.SetText(AiResponse);
            ShowToast("Respuesta IA copiada ✓");
        }
    }

    private void HandleError(Exception ex)
    {
        ShowToast(ex.Message);
    }

    private void ShowToast(string message)
    {
        int version = Interlocked.Increment(ref _toastVersion);
        DispatchToUi(() => StatusToast = message);
        _ = ClearToastLaterAsync(version);
    }

    private async Task ClearToastLaterAsync(int expectedVersion)
    {
        await Task.Delay(2400);
        if (Volatile.Read(ref _toastVersion) == expectedVersion && !IsDisposed)
        {
            DispatchToUi(() => StatusToast = null);
        }
    }

    protected override void DisposeManagedResources()
    {
        if (_pomodoroService is not null)
        {
            _pomodoroService.Changed -= OnPomodoroChanged;
        }

        if (_hydrationService is not null)
        {
            _hydrationService.Changed -= OnHydrationChanged;
        }

        if (_timerService is not null)
        {
            _timerService.Changed -= OnTimersChanged;
        }

        if (_settingsStore is not null)
        {
            _settingsStore.Changed -= OnSettingsChanged;
        }

        OpenNotchStrings.LanguageChanged -= OnLanguageChanged;
        _utilitiesSectionSub?.Dispose();
    }

    [GeneratedRegex(@"^(?<amount>\d+(?:[.,]\d+)?)\s*(?<from>[A-Za-z]{3})\s*(?:to|a|in|en|->)\s*(?<to>[A-Za-z]{3})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateCurrencyRegex();
}
