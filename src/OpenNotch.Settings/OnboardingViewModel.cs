// SPDX-License-Identifier: MPL-2.0
using OpenNotch.Core;

namespace OpenNotch.Settings;

/// <summary>
/// ViewModel for the 4-step Open Notch first-run Onboarding wizard.
/// Applies user choices cleanly to <see cref="ISettingsStore"/> and sets <see cref="AppSettings.OnboardingCompleted"/> = true.
/// </summary>
public sealed class OnboardingViewModel : ObservableObject
{
    public const int TotalSteps = 4;

    private readonly ISettingsStore _settingsStore;
    private readonly IAutoStartService? _autoStartService;

    private int _currentStep = 1;
    private NotchAnchorMode _selectedAnchorMode;
    private NotchSurfaceTheme _selectedSurfaceTheme;
    private bool _startWithWindows;
    private bool _enableSyncedLyricsOptIn;
    private bool _enableWeatherOptIn;
    private bool _enableLocalAiOptIn;
    private bool _excludeFromScreenCapture;
    private string _errorMessage = string.Empty;

    public OnboardingViewModel(
        ISettingsStore settingsStore,
        IAutoStartService? autoStartService = null)
    {
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _autoStartService = autoStartService;

        AppSettings current = _settingsStore.Current;
        _selectedAnchorMode = current.AnchorMode;
        _selectedSurfaceTheme = current.SurfaceTheme;
        _startWithWindows = current.StartWithWindows;
        _enableSyncedLyricsOptIn = current.Privacy.EnableSyncedLyricsOptIn;
        _enableWeatherOptIn = current.Privacy.EnableWeatherOptIn;
        _enableLocalAiOptIn = current.Privacy.EnableLocalAiOptIn;
        _excludeFromScreenCapture = current.Privacy.ExcludeFromScreenCapture;

        HotkeyToggleExpanded = current.Hotkeys.ToggleExpanded;
        HotkeyOpenMediaTab = current.Hotkeys.OpenMediaTab;
        HotkeyOpenShelfTab = current.Hotkeys.OpenShelfTab;
        HotkeyTogglePin = current.Hotkeys.TogglePin;
        HotkeyTriggerSmartOcr = current.Hotkeys.TriggerSmartOcr;
        HotkeyTriggerQuickAi = current.Hotkeys.TriggerQuickAi;

        BackCommand = new RelayCommand(GoBack, () => CurrentStep > 1);
        NextCommand = new RelayCommand(GoNext, () => CurrentStep < TotalSteps);
        FinishCommand = new AsyncRelayCommand(FinishAsync, () => CurrentStep == TotalSteps, OnError);
        SkipCommand = new AsyncRelayCommand(SkipAsync, onException: OnError);
    }

    public event EventHandler? OnboardingFinished;

    public RelayCommand BackCommand { get; }
    public RelayCommand NextCommand { get; }
    public AsyncRelayCommand FinishCommand { get; }
    public AsyncRelayCommand SkipCommand { get; }

    public string HotkeyToggleExpanded { get; }
    public string HotkeyOpenMediaTab { get; }
    public string HotkeyOpenShelfTab { get; }
    public string HotkeyTogglePin { get; }
    public string HotkeyTriggerSmartOcr { get; }
    public string HotkeyTriggerQuickAi { get; }

    public int CurrentStep
    {
        get => _currentStep;
        private set
        {
            if (SetProperty(ref _currentStep, value))
            {
                OnPropertyChanged(nameof(StepProgressLabel));
                OnPropertyChanged(nameof(CanGoBack));
                OnPropertyChanged(nameof(IsNotLastStep));
                OnPropertyChanged(nameof(IsLastStep));
                BackCommand.RaiseCanExecuteChanged();
                NextCommand.RaiseCanExecuteChanged();
                FinishCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string StepProgressLabel => $"Paso {CurrentStep} de {TotalSteps}";
    public bool CanGoBack => CurrentStep > 1;
    public bool IsNotLastStep => CurrentStep < TotalSteps;
    public bool IsLastStep => CurrentStep == TotalSteps;

    public NotchAnchorMode SelectedAnchorMode
    {
        get => _selectedAnchorMode;
        set => SetProperty(ref _selectedAnchorMode, value);
    }

    public NotchSurfaceTheme SelectedSurfaceTheme
    {
        get => _selectedSurfaceTheme;
        set => SetProperty(ref _selectedSurfaceTheme, value);
    }

    public bool StartWithWindows
    {
        get => _startWithWindows;
        set => SetProperty(ref _startWithWindows, value);
    }

    public bool EnableSyncedLyricsOptIn
    {
        get => _enableSyncedLyricsOptIn;
        set
        {
            if (SetProperty(ref _enableSyncedLyricsOptIn, value))
            {
                OnPropertyChanged(nameof(WillStayStrictOffline));
                OnPropertyChanged(nameof(NetworkPolicyNotice));
            }
        }
    }

    public bool EnableWeatherOptIn
    {
        get => _enableWeatherOptIn;
        set
        {
            if (SetProperty(ref _enableWeatherOptIn, value))
            {
                OnPropertyChanged(nameof(WillStayStrictOffline));
                OnPropertyChanged(nameof(NetworkPolicyNotice));
            }
        }
    }

    public bool EnableLocalAiOptIn
    {
        get => _enableLocalAiOptIn;
        set => SetProperty(ref _enableLocalAiOptIn, value);
    }

    public bool ExcludeFromScreenCapture
    {
        get => _excludeFromScreenCapture;
        set => SetProperty(ref _excludeFromScreenCapture, value);
    }

    public bool WillStayStrictOffline => !EnableSyncedLyricsOptIn && !EnableWeatherOptIn;

    public string NetworkPolicyNotice => WillStayStrictOffline
        ? "Modo Offline Estricto permanecerá ACTIVADO (0 paquetes salientes hacia internet)."
        : "Al activar funciones en línea opcionales, se habilitarán únicamente los dominios autorizados seleccionados y todo quedará visible en el Registro Local de Conexiones.";

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public async Task CompleteAsync(CancellationToken cancellationToken = default)
    {
        bool stayStrictOffline = WillStayStrictOffline;
        bool autoStartApplied = StartWithWindows;

        if (_autoStartService is not null)
        {
            bool changed = await _autoStartService.SetEnabledAsync(StartWithWindows, cancellationToken);
            autoStartApplied = changed ? StartWithWindows : _autoStartService.IsEnabled;
        }

        await _settingsStore.UpdateAsync(
            s => s with
            {
                OnboardingCompleted = true,
                StartWithWindows = autoStartApplied,
                AnchorMode = SelectedAnchorMode,
                SurfaceTheme = SelectedSurfaceTheme,
                Privacy = s.Privacy with
                {
                    StrictOfflineMode = stayStrictOffline,
                    EnableSyncedLyricsOptIn = EnableSyncedLyricsOptIn,
                    EnableWeatherOptIn = EnableWeatherOptIn,
                    EnableLocalAiOptIn = EnableLocalAiOptIn,
                    ExcludeFromScreenCapture = ExcludeFromScreenCapture
                }
            },
            cancellationToken);

        OnboardingFinished?.Invoke(this, EventArgs.Empty);
    }

    private void GoBack()
    {
        if (CurrentStep > 1)
        {
            CurrentStep--;
        }
    }

    private void GoNext()
    {
        if (CurrentStep < TotalSteps)
        {
            CurrentStep++;
        }
    }

    private Task FinishAsync() => CompleteAsync();

    private async Task SkipAsync()
    {
        await _settingsStore.UpdateAsync(s => s with { OnboardingCompleted = true });
        OnboardingFinished?.Invoke(this, EventArgs.Empty);
    }

    private void OnError(Exception ex)
    {
        ErrorMessage = $"No se pudieron guardar las preferencias: {ex.Message}";
    }
}
