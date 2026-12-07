// SPDX-License-Identifier: MPL-2.0
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenNotch.Core;

namespace OpenNotch.Notch;

/// <summary>
/// Renders a lightweight, click-through dual-layer shadow (Key + Ambient) using a pre-baked,
/// frozen 9-slice Gaussian bitmap. Avoids WPF live DropShadowEffect / UpdateLayeredWindow shader
/// bottlenecks during high-refresh-rate spring morphing (QA-006).
/// </summary>
public sealed class PreBakedShadowVisual : FrameworkElement
{
    private const int TileSize = 64;
    private const int BlurPad = 18;

    private static readonly Lazy<BitmapSource> SharedShadowTile = new(BakeGaussianShadowTile, isThreadSafe: true);

    private double _centerX;
    private double _topY;
    private double _bodyWidth;
    private double _bodyHeight;
    private double _cornerRadius;
    private NotchAnchorMode _anchorMode = NotchAnchorMode.DockedNotch;
    private NotchVisualState _visualState = NotchVisualState.IdleDocked;
    private bool _isLightMode;

    public PreBakedShadowVisual()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.LowQuality);
    }

    public void UpdateShadow(
        double centerX,
        double topY,
        double bodyWidth,
        double bodyHeight,
        double cornerRadius,
        NotchAnchorMode anchorMode,
        NotchVisualState visualState,
        bool isLightMode)
    {
        if (Math.Abs(_centerX - centerX) < 0.25 &&
            Math.Abs(_topY - topY) < 0.25 &&
            Math.Abs(_bodyWidth - bodyWidth) < 0.25 &&
            Math.Abs(_bodyHeight - bodyHeight) < 0.25 &&
            _anchorMode == anchorMode &&
            _visualState == visualState &&
            _isLightMode == isLightMode)
        {
            return;
        }

        _centerX = centerX;
        _topY = topY;
        _bodyWidth = bodyWidth;
        _bodyHeight = bodyHeight;
        _cornerRadius = cornerRadius;
        _anchorMode = anchorMode;
        _visualState = visualState;
        _isLightMode = isLightMode;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_bodyWidth <= 2.0 || _bodyHeight <= 2.0 || _visualState == NotchVisualState.HiddenFullscreen)
        {
            return;
        }

        BitmapSource tile = SharedShadowTile.Value;

        // Elevation parameters calibrated to UI_UX_SPECIFICATION.md §3.3
        (double keyY, double keySpread, double keyAlpha, double ambY, double ambSpread, double ambAlpha) = _visualState switch
        {
            NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact => (4.0, 10.0, 0.22, 1.0, 3.0, 0.14),
            NotchVisualState.HudOverlay or NotchVisualState.HoverPreview => (8.0, 18.0, 0.30, 2.0, 6.0, 0.16),
            _ => (12.0, 24.0, 0.38, 3.0, 10.0, 0.18)
        };

        if (_isLightMode)
        {
            keyAlpha *= 0.65;
            ambAlpha *= 0.65;
        }

        double left = _centerX - (_bodyWidth * 0.5);
        bool clipTop = _anchorMode == NotchAnchorMode.DockedNotch || (_anchorMode == NotchAnchorMode.MinimalPill && _topY <= 0.5);

        if (clipTop)
        {
            drawingContext.PushClip(new RectangleGeometry(new Rect(0, 0, Math.Max(1.0, ActualWidth), Math.Max(1.0, ActualHeight))));
        }

        // Draw directional Key Shadow (pre-baked Gaussian stretched cleanly around body bounds)
        Rect keyRect = new(
            left - keySpread,
            _topY + keyY - (keySpread * 0.65),
            _bodyWidth + (keySpread * 2.0),
            _bodyHeight + (keySpread * 1.65));

        drawingContext.PushOpacity(keyAlpha);
        drawingContext.DrawImage(tile, keyRect);
        drawingContext.Pop();

        // Draw closer diffuse Ambient Shadow
        Rect ambRect = new(
            left - ambSpread,
            _topY + ambY - (ambSpread * 0.5),
            _bodyWidth + (ambSpread * 2.0),
            _bodyHeight + (ambSpread * 1.5));

        drawingContext.PushOpacity(ambAlpha);
        drawingContext.DrawImage(tile, ambRect);
        drawingContext.Pop();

        if (clipTop)
        {
            drawingContext.Pop();
        }
    }

    /// <summary>
    /// Generates a single pre-baked, frozen BGRA32 soft Gaussian shadow tile once per process.
    /// </summary>
    private static BitmapSource BakeGaussianShadowTile()
    {
        float[] alpha = new float[TileSize * TileSize];
        const double innerCorner = 9.0;
        const double halfInner = (TileSize * 0.5) - BlurPad;
        const double center = (TileSize - 1) * 0.5;

        // 1. Seed a crisp rounded rectangle mask in the center of the tile
        for (int y = 0; y < TileSize; y++)
        {
            double dy = Math.Abs(y - center);
            for (int x = 0; x < TileSize; x++)
            {
                double dx = Math.Abs(x - center);
                double qx = dx - (halfInner - innerCorner);
                double qy = dy - (halfInner - innerCorner);
                double dist = Math.Sqrt((Math.Max(qx, 0.0) * Math.Max(qx, 0.0)) + (Math.Max(qy, 0.0) * Math.Max(qy, 0.0)))
                              + Math.Min(Math.Max(qx, qy), 0.0) - innerCorner;
                alpha[(y * TileSize) + x] = dist <= 0.0 ? 1.0f : 0.0f;
            }
        }

        // 2. Apply 3-pass separable box blur (converges accurately to a smooth Gaussian kernel)
        float[] temp = new float[TileSize * TileSize];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxBlurHorizontal(alpha, temp, TileSize, radius: 5);
            BoxBlurVertical(temp, alpha, TileSize, radius: 5);
        }

        // 3. Encode premultiplied black BGRA32 pixels (R=G=B=0, A=blurred)
        byte[] bgra = new byte[TileSize * TileSize * 4];
        for (int i = 0; i < alpha.Length; i++)
        {
            byte a = (byte)Math.Round(Math.Clamp(alpha[i], 0.0f, 1.0f) * 255.0f);
            bgra[(i * 4) + 3] = a;
        }

        BitmapSource bitmap = BitmapSource.Create(
            TileSize,
            TileSize,
            96.0,
            96.0,
            PixelFormats.Pbgra32,
            palette: null,
            pixels: bgra,
            stride: TileSize * 4);

        bitmap.Freeze();
        return bitmap;
    }

    private static void BoxBlurHorizontal(float[] src, float[] dst, int size, int radius)
    {
        float invWindow = 1.0f / ((radius * 2) + 1);
        for (int y = 0; y < size; y++)
        {
            int row = y * size;
            float sum = 0.0f;
            for (int i = -radius; i <= radius; i++)
            {
                sum += src[row + Math.Clamp(i, 0, size - 1)];
            }

            for (int x = 0; x < size; x++)
            {
                dst[row + x] = sum * invWindow;
                int removeIdx = Math.Clamp(x - radius, 0, size - 1);
                int addIdx = Math.Clamp(x + radius + 1, 0, size - 1);
                sum += src[row + addIdx] - src[row + removeIdx];
            }
        }
    }

    private static void BoxBlurVertical(float[] src, float[] dst, int size, int radius)
    {
        float invWindow = 1.0f / ((radius * 2) + 1);
        for (int x = 0; x < size; x++)
        {
            float sum = 0.0f;
            for (int i = -radius; i <= radius; i++)
            {
                sum += src[(Math.Clamp(i, 0, size - 1) * size) + x];
            }

            for (int y = 0; y < size; y++)
            {
                dst[(y * size) + x] = sum * invWindow;
                int removeRow = Math.Clamp(y - radius, 0, size - 1);
                int addRow = Math.Clamp(y + radius + 1, 0, size - 1);
                sum += src[(addRow * size) + x] - src[(removeRow * size) + x];
            }
        }
    }
}
