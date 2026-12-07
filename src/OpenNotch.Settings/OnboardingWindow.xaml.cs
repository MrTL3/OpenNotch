// SPDX-License-Identifier: MPL-2.0
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using OpenNotch.Core;
using OpenNotch.UI;

namespace OpenNotch.Settings;

public partial class OnboardingWindow : Window
{
    private readonly OnboardingViewModel _viewModel;
    private readonly IWindowInteropService _windowInteropService;

    public OnboardingWindow(
        ISettingsStore settingsStore,
        IWindowInteropService windowInteropService,
        IAutoStartService? autoStartService = null)
        : this(new OnboardingViewModel(settingsStore, autoStartService), windowInteropService)
    {
    }

    public OnboardingWindow(
        OnboardingViewModel viewModel,
        IWindowInteropService windowInteropService)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _windowInteropService = windowInteropService ?? throw new ArgumentNullException(nameof(windowInteropService));

        InitializeComponent();
        DataContext = _viewModel;
        UiLocalizer.AttachAutoLocalize(this);
        _viewModel.OnboardingFinished += OnOnboardingFinished;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != 0)
        {
            _windowInteropService.ApplySystemBackdrop(hwnd, SystemBackdropKind.Mica, darkMode: true);
            Background = Brushes.Transparent;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.OnboardingFinished -= OnOnboardingFinished;
        base.OnClosed(e);
    }

    private void OnOnboardingFinished(object? sender, EventArgs e)
    {
        if (ComponentDispatcher.IsThreadModal)
        {
            try
            {
                DialogResult = true;
                return;
            }
            catch (InvalidOperationException)
            {
                // Window was shown non-modally; fall through to Close().
            }
        }

        Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
