// SPDX-License-Identifier: MPL-2.0
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.UI;

namespace OpenNotch.Widgets;

/// <summary>
/// Observable presentation item for a <see cref="ShelfItem"/> card with lazy thumbnail decoding.
/// </summary>
public sealed class ShelfCardViewModel : ViewModelBase
{
    private BitmapSource? _thumbnail;

    public ShelfCardViewModel(ShelfItem item)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        _thumbnail = RawImageConverter.ToBitmapSource(item.Thumbnail, decodePixelWidth: 64);
        ExtensionBadge = string.IsNullOrWhiteSpace(item.Extension)
            ? (Directory.Exists(item.FilePath) ? "DIR" : "FILE")
            : item.Extension.TrimStart('.').ToUpperInvariant();
        SizeFormatted = FormatFileSize(item.SizeBytes);
        StorageModeLabel = item.StorageMode == ShelfStorageMode.TempCopy
            ? OpenNotchStrings.Pick("Copia temp", "Temp copy")
            : "Ref";
    }

    public ShelfItem Item { get; }
    public Guid Id => Item.Id;
    public string DisplayName => Item.DisplayName;
    public string FilePath => Item.FilePath;
    public string ExtensionBadge { get; }
    public string SizeFormatted { get; }
    public string StorageModeLabel { get; }
    public bool ExistsOnDisk => Item.ExistsOnDisk;

    public BitmapSource? Thumbnail
    {
        get => _thumbnail;
        set
        {
            if (SetProperty(ref _thumbnail, value))
            {
                OnPropertyChanged(nameof(HasThumbnail));
            }
        }
    }

    public bool HasThumbnail => _thumbnail is not null;

    private static string FormatFileSize(long bytes)
    {
        if (bytes < 0)
        {
            return "0 B";
        }

        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unitIdx = 0;
        while (value >= 1024.0 && unitIdx < units.Length - 1)
        {
            value /= 1024.0;
            unitIdx++;
        }

        return unitIdx == 0
            ? $"{(long)value} B"
            : string.Format(CultureInfo.InvariantCulture, "{0:0.#} {1}", value, units[unitIdx]);
    }
}

/// <summary>
/// Observable presentation item for a private <see cref="ClipboardEntry"/>.
/// </summary>
public sealed class ClipboardEntryViewModel : ViewModelBase
{
    private bool _justCopied;

    public ClipboardEntryViewModel(ClipboardEntry entry)
    {
        Entry = entry ?? throw new ArgumentNullException(nameof(entry));
        ImagePreview = RawImageConverter.ToBitmapSource(entry.ImageData, decodePixelWidth: 160);
        CategoryLabel = entry.Category switch
        {
            ClipboardCategory.Code => OpenNotchStrings.Pick("Código", "Code"),
            ClipboardCategory.Url => "URL",
            ClipboardCategory.ColorHex => "Color",
            ClipboardCategory.Image => OpenNotchStrings.Pick("Imagen", "Image"),
            ClipboardCategory.FileList => OpenNotchStrings.Pick("Archivos", "Files"),
            _ => OpenNotchStrings.Pick("Texto", "Text")
        };
        TimeLabel = entry.CapturedUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    public ClipboardEntry Entry { get; }
    public Guid Id => Entry.Id;
    public ClipboardCategory Category => Entry.Category;
    public string CategoryLabel { get; }
    public string PreviewText => Entry.PreviewText;
    public string? SourceProcessName => Entry.SourceProcessName;
    public bool IsPinned => Entry.IsPinned;
    public string TimeLabel { get; }
    public BitmapSource? ImagePreview { get; }

    public bool IsImage => Category == ClipboardCategory.Image && ImagePreview is not null;
    public bool IsColorHex => Category == ClipboardCategory.ColorHex;
    public bool IsCode => Category == ClipboardCategory.Code;
    public bool IsUrl => Category == ClipboardCategory.Url;
    public string? ColorSwatchHex => IsColorHex ? (Entry.FullText ?? Entry.PreviewText).Trim() : null;

    public bool JustCopied
    {
        get => _justCopied;
        set => SetProperty(ref _justCopied, value);
    }
}

/// <summary>
/// ViewModel for the File Shelf (62%) + Private Volatile Clipboard (38%) tab (<see cref="NotchPanelTab.Shelf"/>).
/// </summary>
public sealed class ShelfClipboardViewModel : WidgetViewModelBase
{
    private readonly IFileShelfService? _fileShelfService;
    private readonly IClipboardService? _clipboardService;
    private readonly ISystemIntegrationProvider? _systemIntegration;

    private string _searchQuery = string.Empty;
    private ClipboardCategory? _selectedCategory;
    private bool _isIncognitoPaused;
    private string? _statusToast;
    private bool _isDragOverShelf;
    private int _toastVersion;

    public ShelfClipboardViewModel(
        IFileShelfService? fileShelfService = null,
        IClipboardService? clipboardService = null,
        ISystemIntegrationProvider? systemIntegration = null)
        : base(BuiltInWidgetIds.ShelfClipboard, WidgetRegion.ExpandedPanel)
    {
        _fileShelfService = fileShelfService;
        _clipboardService = clipboardService;
        _systemIntegration = systemIntegration;

        ShelfItems = new ObservableCollection<ShelfCardViewModel>();
        ClipboardEntries = new ObservableCollection<ClipboardEntryViewModel>();

        OpenShelfItemCommand = new RelayCommand<ShelfCardViewModel>(OpenShelfItem, item => item is not null);
        RevealInExplorerCommand = new RelayCommand<ShelfCardViewModel>(RevealInExplorer, item => item is not null);
        CopyShelfPathCommand = new RelayCommand<ShelfCardViewModel>(CopyShelfPath, item => item is not null);
        RemoveShelfItemCommand = new AsyncRelayCommand<ShelfCardViewModel>(RemoveShelfItemAsync, item => item is not null);
        ClearShelfCommand = new AsyncRelayCommand(ClearShelfAsync, () => ShelfItems.Count > 0);

        CopyClipboardEntryCommand = new RelayCommand<ClipboardEntryViewModel>(CopyClipboardEntry, entry => entry is not null);
        TogglePinClipboardCommand = new RelayCommand<ClipboardEntryViewModel>(TogglePinClipboard, entry => entry is not null);
        RemoveClipboardEntryCommand = new RelayCommand<ClipboardEntryViewModel>(RemoveClipboardEntry, entry => entry is not null);
        ClearClipboardCommand = new RelayCommand(ClearClipboard, () => _clipboardService is not null && ClipboardEntries.Count > 0);
        SetCategoryFilterCommand = new RelayCommand<string>(SetCategoryFilter);

        if (_fileShelfService is not null)
        {
            _fileShelfService.ItemsChanged += OnShelfItemsChanged;
        }

        if (_clipboardService is not null)
        {
            _isIncognitoPaused = _clipboardService.IsIncognitoPaused;
            _clipboardService.EntriesChanged += OnClipboardEntriesChanged;
        }

        RefreshShelfItems();
        RefreshClipboardEntries();
    }

    public ObservableCollection<ShelfCardViewModel> ShelfItems { get; }
    public ObservableCollection<ClipboardEntryViewModel> ClipboardEntries { get; }

    public RelayCommand<ShelfCardViewModel> OpenShelfItemCommand { get; }
    public RelayCommand<ShelfCardViewModel> RevealInExplorerCommand { get; }
    public RelayCommand<ShelfCardViewModel> CopyShelfPathCommand { get; }
    public AsyncRelayCommand<ShelfCardViewModel> RemoveShelfItemCommand { get; }
    public AsyncRelayCommand ClearShelfCommand { get; }

    public RelayCommand<ClipboardEntryViewModel> CopyClipboardEntryCommand { get; }
    public RelayCommand<ClipboardEntryViewModel> TogglePinClipboardCommand { get; }
    public RelayCommand<ClipboardEntryViewModel> RemoveClipboardEntryCommand { get; }
    public RelayCommand ClearClipboardCommand { get; }
    public RelayCommand<string> SetCategoryFilterCommand { get; }

    public bool HasShelfItems => ShelfItems.Count > 0;
    public int ShelfCount => ShelfItems.Count;
    public bool HasClipboardEntries => ClipboardEntries.Count > 0;

    public bool IsDragOverShelf
    {
        get => _isDragOverShelf;
        set => SetProperty(ref _isDragOverShelf, value);
    }

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
            {
                RefreshClipboardEntries();
            }
        }
    }

    public ClipboardCategory? SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (SetProperty(ref _selectedCategory, value))
            {
                OnPropertyChanged(nameof(SelectedCategoryKey));
                RefreshClipboardEntries();
            }
        }
    }

    public string SelectedCategoryKey => SelectedCategory?.ToString() ?? "All";

    public bool IsIncognitoPaused
    {
        get => _isIncognitoPaused;
        set
        {
            if (SetProperty(ref _isIncognitoPaused, value))
            {
                if (_clipboardService is not null)
                {
                    _clipboardService.IsIncognitoPaused = value;
                }

                ShowToast(value
                    ? OpenNotchStrings.Pick("Modo incógnito activado (captura pausada)", "Incognito mode enabled (capture paused)")
                    : OpenNotchStrings.Pick("Captura de portapapeles reanudada", "Clipboard capture resumed"));
            }
        }
    }

    public string? StatusToast
    {
        get => _statusToast;
        private set => SetProperty(ref _statusToast, value);
    }

    public async Task AddDroppedFilesAsync(IEnumerable<string> paths)
    {
        if (_fileShelfService is null)
        {
            return;
        }

        IReadOnlyList<ShelfItem> added = await _fileShelfService.AddPathsAsync(paths);
        if (added.Count > 0)
        {
            ShowToast(added.Count == 1
                ? $"Añadido: {added[0].DisplayName}"
                : $"{added.Count} archivos añadidos al Shelf");
        }
    }

    private void OnShelfItemsChanged(object? sender, EventArgs e)
    {
        DispatchToUi(RefreshShelfItems);
    }

    private void OnClipboardEntriesChanged(object? sender, EventArgs e)
    {
        DispatchToUi(RefreshClipboardEntries);
    }

    private void RefreshShelfItems()
    {
        ShelfItems.Clear();
        if (_fileShelfService is not null)
        {
            foreach (ShelfItem item in _fileShelfService.Items)
            {
                var card = new ShelfCardViewModel(item);
                ShelfItems.Add(card);
                if (!card.HasThumbnail && _systemIntegration is not null && item.ExistsOnDisk)
                {
                    _ = LoadThumbnailAsync(card);
                }
            }
        }

        OnPropertyChanged(nameof(HasShelfItems));
        OnPropertyChanged(nameof(ShelfCount));
        ClearShelfCommand.RaiseCanExecuteChanged();
    }

    private async Task LoadThumbnailAsync(ShelfCardViewModel card)
    {
        if (_systemIntegration is null)
        {
            return;
        }

        try
        {
            RawImageBuffer? raw = await _systemIntegration.ExtractShellThumbnailAsync(card.FilePath, 64);
            BitmapSource? bmp = RawImageConverter.ToBitmapSource(raw, decodePixelWidth: 64);
            if (bmp is not null && !IsDisposed)
            {
                DispatchToUi(() => card.Thumbnail = bmp);
            }
        }
        catch
        {
            // Fallback extension badge remains visible.
        }
    }

    private void RefreshClipboardEntries()
    {
        ClipboardEntries.Clear();
        if (_clipboardService is not null)
        {
            IReadOnlyList<ClipboardEntry> results = string.IsNullOrWhiteSpace(SearchQuery) && SelectedCategory is null
                ? _clipboardService.Entries
                : _clipboardService.Search(SearchQuery, SelectedCategory);

            foreach (ClipboardEntry entry in results)
            {
                ClipboardEntries.Add(new ClipboardEntryViewModel(entry));
            }
        }

        OnPropertyChanged(nameof(HasClipboardEntries));
        ClearClipboardCommand.RaiseCanExecuteChanged();
    }

    private void OpenShelfItem(ShelfCardViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.FilePath))
        {
            return;
        }

        if (!File.Exists(item.FilePath) && !Directory.Exists(item.FilePath))
        {
            ShowToast("El archivo ya no existe en disco");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(item.FilePath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"No se pudo abrir: {ex.Message}");
        }
    }

    private void RevealInExplorer(ShelfCardViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.FilePath))
        {
            return;
        }

        try
        {
            string args = File.Exists(item.FilePath) || Directory.Exists(item.FilePath)
                ? $"/select,\"{item.FilePath}\""
                : $"\"{Path.GetDirectoryName(item.FilePath) ?? item.FilePath}\"";

            Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"No se pudo abrir Explorador: {ex.Message}");
        }
    }

    private void CopyShelfPath(ShelfCardViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.FilePath))
        {
            return;
        }

        try
        {
            Clipboard.SetText(item.FilePath);
            ShowToast("Ruta copiada ✓");
        }
        catch (Exception ex)
        {
            ShowToast($"Error al copiar ruta: {ex.Message}");
        }
    }

    private async Task RemoveShelfItemAsync(ShelfCardViewModel? item)
    {
        if (item is null || _fileShelfService is null)
        {
            return;
        }

        await _fileShelfService.RemoveAsync(item.Id);
    }

    private async Task ClearShelfAsync()
    {
        if (_fileShelfService is null)
        {
            return;
        }

        await _fileShelfService.ClearAllAsync();
        ShowToast("File Shelf vaciado");
    }

    private void CopyClipboardEntry(ClipboardEntryViewModel? entry)
    {
        if (entry is null || _clipboardService is null)
        {
            return;
        }

        _clipboardService.CopyEntryToClipboard(entry.Id);
        entry.JustCopied = true;
        ShowToast("Copiado al portapapeles ✓");

        _ = ResetCopiedBadgeAsync(entry);
    }

    private static async Task ResetCopiedBadgeAsync(ClipboardEntryViewModel entry)
    {
        await Task.Delay(1400);
        DispatchToUi(() => entry.JustCopied = false);
    }

    private void TogglePinClipboard(ClipboardEntryViewModel? entry)
    {
        if (entry is null || _clipboardService is null)
        {
            return;
        }

        _clipboardService.TogglePin(entry.Id);
    }

    private void RemoveClipboardEntry(ClipboardEntryViewModel? entry)
    {
        if (entry is null || _clipboardService is null)
        {
            return;
        }

        _clipboardService.RemoveEntry(entry.Id);
    }

    private void ClearClipboard()
    {
        if (_clipboardService is null)
        {
            return;
        }

        _clipboardService.ClearHistory();
        ShowToast("Historial del portapapeles vaciado");
    }

    private void SetCategoryFilter(string? categoryName)
    {
        if (string.IsNullOrWhiteSpace(categoryName) || string.Equals(categoryName, "All", StringComparison.OrdinalIgnoreCase))
        {
            SelectedCategory = null;
            return;
        }

        if (Enum.TryParse<ClipboardCategory>(categoryName, ignoreCase: true, out ClipboardCategory parsed))
        {
            SelectedCategory = SelectedCategory == parsed ? null : parsed;
        }
    }

    private void ShowToast(string message)
    {
        int version = Interlocked.Increment(ref _toastVersion);
        StatusToast = message;
        _ = ClearToastLaterAsync(version);
    }

    private async Task ClearToastLaterAsync(int expectedVersion)
    {
        await Task.Delay(2200);
        if (Volatile.Read(ref _toastVersion) == expectedVersion && !IsDisposed)
        {
            DispatchToUi(() => StatusToast = null);
        }
    }

    protected override void DisposeManagedResources()
    {
        if (_fileShelfService is not null)
        {
            _fileShelfService.ItemsChanged -= OnShelfItemsChanged;
        }

        if (_clipboardService is not null)
        {
            _clipboardService.EntriesChanged -= OnClipboardEntriesChanged;
        }
    }
}
