// SPDX-License-Identifier: MPL-2.0
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using OpenNotch.Core;
using OpenNotch.UI;

namespace OpenNotch.Settings;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;
    private readonly IWindowInteropService _windowInteropService;
    private readonly bool _disposeViewModelOnClose;
    private Point _pageDragStartPoint;
    private NotchPageOrderItemViewModel? _draggingPageItem;
    private ListBoxItem? _highlightedDropItem;

    public SettingsWindow(
        SettingsViewModel viewModel,
        IWindowInteropService windowInteropService,
        bool disposeViewModelOnClose = true)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _windowInteropService = windowInteropService ?? throw new ArgumentNullException(nameof(windowInteropService));
        _disposeViewModelOnClose = disposeViewModelOnClose;

        InitializeComponent();
        DataContext = _viewModel;
        UiLocalizer.AttachAutoLocalize(this);
        StateChanged += OnWindowStateChanged;
        _viewModel.RelaunchOnboardingRequested += OnRelaunchOnboardingRequested;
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
        StateChanged -= OnWindowStateChanged;
        _viewModel.RelaunchOnboardingRequested -= OnRelaunchOnboardingRequested;
        if (_disposeViewModelOnClose)
        {
            _viewModel.Dispose();
        }

        base.OnClosed(e);
    }

    private void OnRelaunchOnboardingRequested(object? sender, EventArgs e)
    {
        var onboarding = new OnboardingWindow(_viewModel.CreateOnboardingViewModel(), _windowInteropService)
        {
            Owner = this
        };
        onboarding.ShowDialog();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (MaximizeRestoreButton is not null)
        {
            MaximizeRestoreButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private async void OnExportProfileClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Exportar perfil de Open Notch",
            Filter = "Perfil JSON (*.json)|*.json|Todos los archivos (*.*)|*.*",
            DefaultExt = ".json",
            FileName = $"open-notch-profile-{DateTime.Now:yyyyMMdd}.json"
        };

        if (dialog.ShowDialog(this) == true)
        {
            await _viewModel.ExportProfileAsync(dialog.FileName);
        }
    }

    private async void OnImportProfileClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Importar perfil de Open Notch",
            Filter = "Perfil JSON (*.json)|*.json|Todos los archivos (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            await _viewModel.ImportProfileAsync(dialog.FileName);
        }
    }

    private async void OnResetDefaultsClick(object sender, RoutedEventArgs e)
    {
        MessageBoxResult confirmation = MessageBox.Show(
            this,
            "¿Deseas restaurar toda la configuración a los valores predeterminados seguros (incluyendo Modo Offline Estricto)?",
            "Restaurar configuración",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirmation == MessageBoxResult.Yes)
        {
            await _viewModel.ResetToDefaultsAsync();
        }
    }

    private async void OnSaveApiKeyClick(object sender, RoutedEventArgs e)
    {
        string plaintextKey = RemoteAiApiKeyBox.Password;
        if (string.IsNullOrWhiteSpace(plaintextKey))
        {
            await _viewModel.SaveRemoteAiApiKeyAsync(string.Empty);
            return;
        }

        await _viewModel.SaveRemoteAiApiKeyAsync(plaintextKey);
        RemoteAiApiKeyBox.Clear();
    }

    private async void OnExportAuditLogClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Exportar Registro Local de Conexiones",
            Filter = "Registro JSON (*.json)|*.json|Todos los archivos (*.*)|*.*",
            DefaultExt = ".json",
            FileName = $"open-notch-network-audit-{DateTime.Now:yyyyMMdd-HHmm}.json"
        };

        if (dialog.ShowDialog(this) == true)
        {
            await _viewModel.ExportAuditLogAsync(dialog.FileName);
        }
    }

    private async void OnClearAllDataClick(object sender, RoutedEventArgs e)
    {
        MessageBoxResult confirmation = MessageBox.Show(
            this,
            "Esta acción eliminará TODOS tus datos locales: secretos cifrados DPAPI, historial del portapapeles, copias temporales de File Shelf, registro de red y configuración local.\n\n¿Deseas continuar?",
            "Borrar todos mis datos locales",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirmation == MessageBoxResult.Yes)
        {
            RemoteAiApiKeyBox.Clear();
            await _viewModel.ClearAllLocalDataAsync();
        }
    }

    private void OnMovePageUpClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: NotchPageOrderItemViewModel item })
        {
            _viewModel.MoveNotchPageByDelta(item, -1);
        }
    }

    private void OnMovePageDownClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: NotchPageOrderItemViewModel item })
        {
            _viewModel.MoveNotchPageByDelta(item, +1);
        }
    }

    private void OnNotchPagePreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Do not initiate drag when user clicks toggle switches or arrow buttons inside the row
        if (FindVisualAncestor<Button>(e.OriginalSource as DependencyObject) is not null ||
            FindVisualAncestor<CheckBox>(e.OriginalSource as DependencyObject) is not null)
        {
            _draggingPageItem = null;
            return;
        }

        _pageDragStartPoint = e.GetPosition(NotchPageOrderListBox);
        ListBoxItem? row = FindVisualAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        _draggingPageItem = row?.DataContext as NotchPageOrderItemViewModel;
    }

    private void OnNotchPagePreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _draggingPageItem is null)
        {
            return;
        }

        Point currentPos = e.GetPosition(NotchPageOrderListBox);
        Vector diff = _pageDragStartPoint - currentPos;
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        NotchPageOrderItemViewModel itemToDrag = _draggingPageItem;
        _draggingPageItem = null;

        var data = new DataObject(typeof(NotchPageOrderItemViewModel), itemToDrag);
        try
        {
            DragDrop.DoDragDrop(NotchPageOrderListBox, data, DragDropEffects.Move);
        }
        finally
        {
            ClearDropHighlight();
        }
    }

    private void OnNotchPageDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(NotchPageOrderItemViewModel)))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.Effects = DragDropEffects.Move;
        e.Handled = true;

        ListBoxItem? targetRow = FindVisualAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        if (!ReferenceEquals(_highlightedDropItem, targetRow))
        {
            ClearDropHighlight();
            _highlightedDropItem = targetRow;
            if (_highlightedDropItem is not null)
            {
                _highlightedDropItem.Tag = "DropTarget";
            }
        }
    }

    private void OnNotchPageDragLeave(object sender, DragEventArgs e)
    {
        ClearDropHighlight();
    }

    private void OnNotchPageDrop(object sender, DragEventArgs e)
    {
        ClearDropHighlight();

        if (!e.Data.GetDataPresent(typeof(NotchPageOrderItemViewModel)) ||
            e.Data.GetData(typeof(NotchPageOrderItemViewModel)) is not NotchPageOrderItemViewModel sourceItem)
        {
            return;
        }

        int oldIndex = _viewModel.NotchPages.IndexOf(sourceItem);
        if (oldIndex < 0)
        {
            return;
        }

        ListBoxItem? targetRow = FindVisualAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        int newIndex = targetRow?.DataContext is NotchPageOrderItemViewModel targetItem
            ? _viewModel.NotchPages.IndexOf(targetItem)
            : _viewModel.NotchPages.Count - 1;

        if (newIndex >= 0 && newIndex != oldIndex)
        {
            _viewModel.MoveNotchPage(oldIndex, newIndex);
        }

        e.Handled = true;
    }

    private void ClearDropHighlight()
    {
        if (_highlightedDropItem is not null)
        {
            _highlightedDropItem.Tag = null;
            _highlightedDropItem = null;
        }
    }

    private static T? FindVisualAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private async void OnInstallPluginPackageClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = OpenNotchStrings.Pick("Instalar paquete de plugin (.onpkg / .zip)", "Install plugin package (.onpkg / .zip)"),
            Filter = "Open Notch Plugin (*.onpkg;*.zip)|*.onpkg;*.zip|All files (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            await _viewModel.InstallPluginPackageAsync(dialog.FileName);
        }
    }

    private void OnBrowsePluginFileClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Seleccionar archivo o paquete de plugin",
            Filter = "Ensamblados y paquetes (*.dll;*.zip;*.onpkg)|*.dll;*.zip;*.onpkg|Todos los archivos (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            _viewModel.ChecksumFilePath = dialog.FileName;
        }
    }

    private void OnHotkeyBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox textBox)
        {
            return;
        }

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Tab or Key.Escape or Key.Enter)
        {
            return;
        }

        // Ignore bare modifier presses until a primary key is pressed
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        ModifierKeys modifiers = Keyboard.Modifiers;
        bool hasWin = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);
        if (modifiers == ModifierKeys.None && !hasWin)
        {
            // Allow normal manual editing when no modifier key is pressed
            return;
        }

        var builder = new StringBuilder();
        if (hasWin)
        {
            builder.Append("Win+");
        }

        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            builder.Append("Ctrl+");
        }

        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            builder.Append("Alt+");
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            builder.Append("Shift+");
        }

        builder.Append(FormatKeyName(key));
        textBox.Text = builder.ToString();
        textBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        e.Handled = true;
    }

    private static string FormatKeyName(Key key)
    {
        return key switch
        {
            >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
            Key.Space => "Space",
            Key.OemPlus => "Plus",
            Key.OemMinus => "Minus",
            _ => key.ToString()
        };
    }
}
