// SPDX-License-Identifier: MPL-2.0
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.Windows.Internal;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace OpenNotch.Windows;

/// <summary>
/// 100% offline Windows 11 OCR service powered by <see cref="OcrEngine.TryCreateFromUserProfileLanguages"/>
/// over GDI <c>BitBlt</c> physical screen region captures.
/// </summary>
public sealed class OcrService : IOcrService
{
    private readonly ILogger<OcrService>? _logger;
    private readonly Lazy<OcrEngine?> _engine;

    public OcrService(ILogger<OcrService>? logger = null)
    {
        _logger = logger;
        _engine = new Lazy<OcrEngine?>(() =>
        {
            try
            {
                return OcrEngine.TryCreateFromUserProfileLanguages();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Windows.Media.Ocr engine is unavailable.");
                return null;
            }
        });
    }

    public bool IsAvailable => _engine.Value is not null;

    public async Task<string?> RecognizeScreenRegionAsync(
        int physicalX,
        int physicalY,
        int physicalWidth,
        int physicalHeight,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        OcrEngine? engine = _engine.Value;
        if (engine is null || physicalWidth <= 0 || physicalHeight <= 0)
        {
            return null;
        }

        byte[]? bgraBytes = await Task.Run(
            () => GdiBitmapHelper.CaptureScreenRegionBgra32(physicalX, physicalY, physicalWidth, physicalHeight),
            cancellationToken);

        if (bgraBytes is null || bgraBytes.Length == 0)
        {
            return null;
        }

        try
        {
            using SoftwareBitmap bitmap = SoftwareBitmap.CreateCopyFromBuffer(
                bgraBytes.AsBuffer(),
                BitmapPixelFormat.Bgra8,
                physicalWidth,
                physicalHeight,
                BitmapAlphaMode.Premultiplied);

            OcrResult result = await engine.RecognizeAsync(bitmap);
            if (result.Lines is { Count: > 0 })
            {
                return string.Join(Environment.NewLine, result.Lines.Select(l => l.Text));
            }

            return string.IsNullOrWhiteSpace(result.Text) ? null : result.Text;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Offline OCR recognition failed for region ({X},{Y},{W}x{H}).",
                physicalX, physicalY, physicalWidth, physicalHeight);
            return null;
        }
    }
}
