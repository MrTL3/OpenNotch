// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.Windows.Internal;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.Memory;
using Windows.Win32.UI.Shell;

namespace OpenNotch.Windows;

/// <summary>
/// Privacy-first Win32 clipboard history service running on a dedicated <c>HWND_MESSAGE</c> thread
/// via <c>AddClipboardFormatListener</c> (<c>WM_CLIPBOARDUPDATE</c>).
/// Enforces invariant V-03: checks sensitive clipboard formats and excluded owner processes BEFORE reading content.
/// </summary>
public sealed unsafe partial class ClipboardService : IClipboardService
{
    private const uint WmClipboardUpdate = 0x031D;
    private const uint CfUnicodeText = 13;
    private const uint CfHDrop = 15;
    private const uint CfDib = 8;
    private const int MaxClipboardImageBytes = 12 * 1024 * 1024;
    private const int MaxClipboardTextChars = 256 * 1024;

    private readonly ISettingsStore _settingsStore;
    private readonly ILogger<ClipboardService>? _logger;
    private readonly Lock _gate = new();
    private readonly List<ClipboardEntry> _entries = [];

    private HiddenMessageWindow? _messageWindow;
    private uint _fmtExcludeMonitor;
    private uint _fmtViewerIgnore;
    private uint _fmtCanIncludeInHistory;
    private uint _fmtCanUploadToCloud;

    private volatile bool _isIncognitoPaused;
    private volatile bool _suppressNextUpdate;
    private volatile bool _disposed;

    public ClipboardService(
        ISettingsStore settingsStore,
        ILogger<ClipboardService>? logger = null)
    {
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _logger = logger;
        _isIncognitoPaused = _settingsStore.Current.Clipboard.IncognitoPaused;
    }

    public IReadOnlyList<ClipboardEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                PruneExpiredLocked();
                return _entries.ToArray();
            }
        }
    }

    public bool IsIncognitoPaused
    {
        get => _isIncognitoPaused;
        set => _isIncognitoPaused = value;
    }

    public event EventHandler? EntriesChanged;

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (_messageWindow is not null)
        {
            return Task.CompletedTask;
        }

        _fmtExcludeMonitor = PInvoke.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
        _fmtViewerIgnore = PInvoke.RegisterClipboardFormat("Clipboard Viewer Ignore");
        _fmtCanIncludeInHistory = PInvoke.RegisterClipboardFormat("CanIncludeInClipboardHistory");
        _fmtCanUploadToCloud = PInvoke.RegisterClipboardFormat("CanUploadToCloudClipboard");

        _messageWindow = new HiddenMessageWindow(
            namePrefix: "Clipboard",
            receiveBroadcasts: false,
            messageHandler: HandleWindowMessage,
            onCreated: hwnd =>
            {
                if (!PInvoke.AddClipboardFormatListener(hwnd))
                {
                    _logger?.LogWarning(
                        "AddClipboardFormatListener failed with Win32 error {Error}",
                        Marshal.GetLastWin32Error());
                }
            },
            onDestroying: hwnd => PInvoke.RemoveClipboardFormatListener(hwnd),
            apartmentState: ApartmentState.STA);

        return Task.CompletedTask;
    }

    public void CopyEntryToClipboard(Guid entryId)
    {
        ClipboardEntry? entry;
        lock (_gate)
        {
            entry = _entries.FirstOrDefault(e => e.Id == entryId);
        }

        if (entry is null || _messageWindow is null || _disposed)
        {
            return;
        }

        _messageWindow.Post(hwnd => WriteEntryToClipboardOnSta(hwnd, entry));
    }

    public void TogglePin(Guid entryId)
    {
        bool changed = false;
        lock (_gate)
        {
            int idx = _entries.FindIndex(e => e.Id == entryId);
            if (idx >= 0)
            {
                ClipboardEntry existing = _entries[idx];
                _entries[idx] = existing with { IsPinned = !existing.IsPinned };
                changed = true;
            }
        }

        if (changed)
        {
            EntriesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void RemoveEntry(Guid entryId)
    {
        bool removed;
        lock (_gate)
        {
            removed = _entries.RemoveAll(e => e.Id == entryId) > 0;
        }

        if (removed)
        {
            EntriesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ClearHistory()
    {
        bool changed;
        lock (_gate)
        {
            int before = _entries.Count;
            _entries.RemoveAll(e => !e.IsPinned);
            changed = _entries.Count != before;
        }

        if (changed)
        {
            EntriesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public IReadOnlyList<ClipboardEntry> Search(string query, ClipboardCategory? categoryFilter = null)
    {
        lock (_gate)
        {
            PruneExpiredLocked();
            IEnumerable<ClipboardEntry> seq = _entries;

            if (categoryFilter is { } cat)
            {
                seq = seq.Where(e => e.Category == cat);
            }

            if (!string.IsNullOrWhiteSpace(query))
            {
                string trimmed = query.Trim();
                seq = seq.Where(e =>
                    e.PreviewText.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                    (e.FullText?.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (e.SourceProcessName?.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            return seq.ToArray();
        }
    }

    private LRESULT? HandleWindowMessage(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == WmClipboardUpdate)
        {
            ProcessClipboardUpdateOnSta(hwnd);
            return default;
        }

        return null;
    }

    private void ProcessClipboardUpdateOnSta(HWND hwnd)
    {
        if (_disposed || _isIncognitoPaused)
        {
            return;
        }

        if (_suppressNextUpdate)
        {
            _suppressNextUpdate = false;
            return;
        }

        ClipboardSettings settings = _settingsStore.Current.Clipboard;
        if (!settings.Enabled)
        {
            return;
        }

        // =====================================================================
        // CRITICAL PRIVACY GATE (V-03):
        // Check sensitive formats and excluded owner process BEFORE reading ANY payload.
        // =====================================================================
        if ((_fmtExcludeMonitor != 0 && PInvoke.IsClipboardFormatAvailable(_fmtExcludeMonitor)) ||
            (_fmtViewerIgnore != 0 && PInvoke.IsClipboardFormatAvailable(_fmtViewerIgnore)))
        {
            return;
        }

        string? ownerProcess = ResolveClipboardOwnerProcessName();
        if (!string.IsNullOrWhiteSpace(ownerProcess) && IsProcessExcluded(ownerProcess, settings.ExcludedProcesses))
        {
            return;
        }

        if (!TryOpenClipboardWithRetry(hwnd))
        {
            return;
        }

        ClipboardEntry? captured = null;
        try
        {
            // Check DWORD==0 signals BEFORE touching text/image/files.
            if (IsClipboardDwordFlagZero(_fmtCanIncludeInHistory) ||
                IsClipboardDwordFlagZero(_fmtCanUploadToCloud))
            {
                return;
            }

            if (PInvoke.IsClipboardFormatAvailable(CfHDrop))
            {
                List<string>? files = TryReadFileListLocked();
                if (files is { Count: > 0 })
                {
                    string preview = files.Count == 1
                        ? Path.GetFileName(files[0])
                        : $"{Path.GetFileName(files[0])} (+{files.Count - 1} files)";

                    captured = new ClipboardEntry(
                        Id: Guid.NewGuid(),
                        Category: ClipboardCategory.FileList,
                        PreviewText: preview,
                        FullText: string.Join(Environment.NewLine, files),
                        ImageData: null,
                        FilePaths: files,
                        SourceProcessName: ownerProcess,
                        CapturedUtc: DateTimeOffset.UtcNow,
                        IsPinned: false);
                }
            }
            else if (PInvoke.IsClipboardFormatAvailable(CfUnicodeText))
            {
                string? text = TryReadUnicodeTextLocked();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    ClipboardCategory category = ClassifyText(text);
                    string preview = BuildPreview(text);
                    captured = new ClipboardEntry(
                        Id: Guid.NewGuid(),
                        Category: category,
                        PreviewText: preview,
                        FullText: text,
                        ImageData: null,
                        FilePaths: null,
                        SourceProcessName: ownerProcess,
                        CapturedUtc: DateTimeOffset.UtcNow,
                        IsPinned: false);
                }
            }
            else if (PInvoke.IsClipboardFormatAvailable(CfDib))
            {
                RawImageBuffer? image = TryReadDibImageLocked();
                if (image is not null && !image.IsEmpty)
                {
                    captured = new ClipboardEntry(
                        Id: Guid.NewGuid(),
                        Category: ClipboardCategory.Image,
                        PreviewText: $"Image ({image.Width}×{image.Height})",
                        FullText: null,
                        ImageData: image,
                        FilePaths: null,
                        SourceProcessName: ownerProcess,
                        CapturedUtc: DateTimeOffset.UtcNow,
                        IsPinned: false);
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Failed to inspect clipboard update.");
        }
        finally
        {
            PInvoke.CloseClipboard();
        }

        if (captured is null)
        {
            return;
        }

        bool inserted = false;
        lock (_gate)
        {
            PruneExpiredLocked();

            // Deduplicate against most recent non-image entry.
            if (captured.FullText is not null &&
                _entries.Count > 0 &&
                string.Equals(_entries[0].FullText, captured.FullText, StringComparison.Ordinal))
            {
                return;
            }

            _entries.Insert(0, captured);
            EnforceMaxItemsLocked(Math.Max(1, settings.MaxItems));
            inserted = true;
        }

        if (inserted)
        {
            EntriesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void WriteEntryToClipboardOnSta(HWND hwnd, ClipboardEntry entry)
    {
        if (string.IsNullOrEmpty(entry.FullText))
        {
            return;
        }

        if (!TryOpenClipboardWithRetry(hwnd))
        {
            return;
        }

        try
        {
            _suppressNextUpdate = true;
            if (!PInvoke.EmptyClipboard())
            {
                _suppressNextUpdate = false;
                return;
            }

            string text = entry.FullText;
            nuint bytes = (nuint)((text.Length + 1) * sizeof(char));
            HGLOBAL hGlobal = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, bytes);
            if (hGlobal == HGLOBAL.Null)
            {
                _suppressNextUpdate = false;
                return;
            }

            void* ptr = PInvoke.GlobalLock(hGlobal);
            if (ptr is null)
            {
                PInvoke.GlobalFree(hGlobal);
                _suppressNextUpdate = false;
                return;
            }

            try
            {
                fixed (char* pSrc = text)
                {
                    Buffer.MemoryCopy(pSrc, ptr, (long)bytes, (long)text.Length * sizeof(char));
                }

                ((char*)ptr)[text.Length] = '\0';
            }
            finally
            {
                PInvoke.GlobalUnlock(hGlobal);
            }

            if (PInvoke.SetClipboardData(CfUnicodeText, new HANDLE((nint)hGlobal.Value)) == HANDLE.Null)
            {
                PInvoke.GlobalFree(hGlobal);
                _suppressNextUpdate = false;
            }
        }
        finally
        {
            PInvoke.CloseClipboard();
        }
    }

    private static bool TryOpenClipboardWithRetry(HWND hwnd)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (PInvoke.OpenClipboard(hwnd))
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return false;
    }

    private static bool IsClipboardDwordFlagZero(uint format)
    {
        if (format == 0 || !PInvoke.IsClipboardFormatAvailable(format))
        {
            return false;
        }

        HANDLE handle = PInvoke.GetClipboardData(format);
        if (handle == HANDLE.Null)
        {
            return false;
        }

        var hGlobal = new HGLOBAL(handle.Value);
        nuint size = PInvoke.GlobalSize(hGlobal);
        if (size < sizeof(uint))
        {
            return false;
        }

        void* ptr = PInvoke.GlobalLock(hGlobal);
        if (ptr is null)
        {
            return false;
        }

        try
        {
            uint val = *(uint*)ptr;
            return val == 0;
        }
        finally
        {
            PInvoke.GlobalUnlock(hGlobal);
        }
    }

    private static string? TryReadUnicodeTextLocked()
    {
        HANDLE handle = PInvoke.GetClipboardData(CfUnicodeText);
        if (handle == HANDLE.Null)
        {
            return null;
        }

        var hGlobal = new HGLOBAL(handle.Value);
        nuint byteSize = PInvoke.GlobalSize(hGlobal);
        if (byteSize < 2)
        {
            return null;
        }

        void* ptr = PInvoke.GlobalLock(hGlobal);
        if (ptr is null)
        {
            return null;
        }

        try
        {
            int maxChars = (int)Math.Min((ulong)byteSize / 2UL, (ulong)MaxClipboardTextChars);
            var span = new ReadOnlySpan<char>((char*)ptr, maxChars);
            int nullIdx = span.IndexOf('\0');
            return nullIdx >= 0 ? new string(span[..nullIdx]) : new string(span);
        }
        finally
        {
            PInvoke.GlobalUnlock(hGlobal);
        }
    }

    private static List<string>? TryReadFileListLocked()
    {
        HANDLE handle = PInvoke.GetClipboardData(CfHDrop);
        if (handle == HANDLE.Null)
        {
            return null;
        }

        var hDrop = new HDROP(handle.Value);
        uint count = PInvoke.DragQueryFile(hDrop, 0xFFFFFFFF, default, 0);
        if (count == 0)
        {
            return null;
        }

        uint capped = Math.Min(count, 64);
        var files = new List<string>((int)capped);
        Span<char> buffer = stackalloc char[1024];

        for (uint i = 0; i < capped; i++)
        {
            fixed (char* pBuf = buffer)
            {
                uint len = PInvoke.DragQueryFile(hDrop, i, new PWSTR(pBuf), (uint)buffer.Length);
                if (len > 0)
                {
                    files.Add(new string(buffer[..(int)len]));
                }
            }
        }

        return files;
    }

    private static RawImageBuffer? TryReadDibImageLocked()
    {
        HANDLE handle = PInvoke.GetClipboardData(CfDib);
        if (handle == HANDLE.Null)
        {
            return null;
        }

        var hGlobal = new HGLOBAL(handle.Value);
        nuint size = PInvoke.GlobalSize(hGlobal);
        if (size < (nuint)sizeof(BITMAPINFOHEADER))
        {
            return null;
        }

        void* ptr = PInvoke.GlobalLock(hGlobal);
        if (ptr is null)
        {
            return null;
        }

        try
        {
            BITMAPINFOHEADER* header = (BITMAPINFOHEADER*)ptr;
            int width = header->biWidth;
            int rawHeight = header->biHeight;
            int height = Math.Abs(rawHeight);
            ushort bpp = header->biBitCount;

            if (width <= 0 || height <= 0 || (bpp != 32 && bpp != 24))
            {
                return null;
            }

            long dstBytesLong = (long)width * height * 4L;
            if (dstBytesLong <= 0 || dstBytesLong > MaxClipboardImageBytes)
            {
                return null;
            }

            int srcStride = ((width * bpp + 31) / 32) * 4;
            long headerOffset = header->biSize + (header->biCompression == 3 ? 12 : 0);
            if (headerOffset + (long)srcStride * height > (long)size)
            {
                return null;
            }

            byte* srcBase = (byte*)ptr + headerOffset;
            byte[] dst = new byte[(int)dstBytesLong];
            int dstStride = width * 4;
            bool bottomUp = rawHeight > 0;

            for (int y = 0; y < height; y++)
            {
                int srcRow = bottomUp ? (height - 1 - y) : y;
                byte* pSrc = srcBase + (long)srcRow * srcStride;
                int dstOffset = y * dstStride;

                if (bpp == 32)
                {
                    Marshal.Copy((nint)pSrc, dst, dstOffset, dstStride);
                }
                else
                {
                    for (int x = 0; x < width; x++)
                    {
                        dst[dstOffset + x * 4 + 0] = pSrc[x * 3 + 0];
                        dst[dstOffset + x * 4 + 1] = pSrc[x * 3 + 1];
                        dst[dstOffset + x * 4 + 2] = pSrc[x * 3 + 2];
                        dst[dstOffset + x * 4 + 3] = 255;
                    }
                }
            }

            return new RawImageBuffer(dst, width, height, dstStride, RawImagePixelFormat.Bgra32);
        }
        finally
        {
            PInvoke.GlobalUnlock(hGlobal);
        }
    }

    private static string? ResolveClipboardOwnerProcessName()
    {
        HWND owner = PInvoke.GetClipboardOwner();
        if (owner == HWND.Null)
        {
            return null;
        }

        uint pid = 0;
        _ = PInvoke.GetWindowThreadProcessId(owner, &pid);
        if (pid == 0)
        {
            return null;
        }

        try
        {
            using Process proc = Process.GetProcessById((int)pid);
            return proc.ProcessName;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsProcessExcluded(string processName, List<string> excluded)
    {
        string normalized = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName[..^4]
            : processName;

        for (int i = 0; i < excluded.Count; i++)
        {
            string entry = excluded[i];
            if (string.IsNullOrWhiteSpace(entry))
            {
                continue;
            }

            string normEntry = entry.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? entry[..^4]
                : entry;

            if (string.Equals(normalized, normEntry, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static ClipboardCategory ClassifyText(string text)
    {
        string trimmed = text.Trim();

        if (ColorHexRegex().IsMatch(trimmed))
        {
            return ClipboardCategory.ColorHex;
        }

        if (!trimmed.Contains('\n') &&
            (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
             trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) &&
            Uri.TryCreate(trimmed, UriKind.Absolute, out _))
        {
            return ClipboardCategory.Url;
        }

        if (LooksLikeCode(trimmed))
        {
            return ClipboardCategory.Code;
        }

        return ClipboardCategory.Text;
    }

    private static bool LooksLikeCode(string text)
    {
        int score = 0;
        if (text.Contains("=>", StringComparison.Ordinal) ||
            text.Contains("===", StringComparison.Ordinal) ||
            text.Contains("!==", StringComparison.Ordinal))
        {
            score += 2;
        }

        if (text.Contains('{') && text.Contains('}'))
        {
            score += 2;
        }

        if (text.Contains(";\n", StringComparison.Ordinal) || text.Contains(";\r\n", StringComparison.Ordinal))
        {
            score += 2;
        }

        if (CodeKeywordRegex().IsMatch(text))
        {
            score += 2;
        }

        return score >= 3;
    }

    private static string BuildPreview(string text)
    {
        string collapsed = WhitespaceCollapseRegex().Replace(text.Trim(), " ");
        return collapsed.Length > 140 ? string.Concat(collapsed.AsSpan(0, 137), "...") : collapsed;
    }

    private void PruneExpiredLocked()
    {
        int expireMinutes = _settingsStore.Current.Clipboard.AutoExpireMinutes;
        if (expireMinutes <= 0)
        {
            return;
        }

        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddMinutes(-expireMinutes);
        _entries.RemoveAll(e => !e.IsPinned && e.CapturedUtc < cutoff);
    }

    private void EnforceMaxItemsLocked(int maxItems)
    {
        while (_entries.Count > maxItems)
        {
            int removeIdx = _entries.FindLastIndex(e => !e.IsPinned);
            if (removeIdx < 0)
            {
                break;
            }

            _entries.RemoveAt(removeIdx);
        }
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;
        _messageWindow?.Dispose();
        _messageWindow = null;

        lock (_gate)
        {
            _entries.Clear();
        }

        return ValueTask.CompletedTask;
    }

    [GeneratedRegex(@"^(?:#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})|(?:rgba?|hsla?)\([^)]{3,40}\))$", RegexOptions.Compiled)]
    private static partial Regex ColorHexRegex();

    [GeneratedRegex(@"\b(?:public|private|internal|sealed|class|struct|interface|record|namespace|using|import|export|function|const|let|var|return|async|await|SELECT|INSERT|UPDATE|DELETE|FROM|WHERE|def|elif|fn|impl)\b", RegexOptions.Compiled)]
    private static partial Regex CodeKeywordRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceCollapseRegex();
}
