// SPDX-License-Identifier: MPL-2.0
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenNotch.PluginSdk;

namespace OpenNotch.UI;

/// <summary>
/// Thread-safe, leak-free converter from headless <see cref="RawImageBuffer"/> payloads to frozen WPF <see cref="BitmapSource"/>.
/// </summary>
public static class RawImageConverter
{
    public static BitmapSource? ToBitmapSource(RawImageBuffer? buffer, int? decodePixelWidth = null)
    {
        if (buffer is null || buffer.IsEmpty)
        {
            return null;
        }

        try
        {
            return buffer.Format switch
            {
                RawImagePixelFormat.Bgra32 => CreateFromBgra32(buffer),
                RawImagePixelFormat.EncodedBytes => CreateFromEncodedBytes(buffer, decodePixelWidth),
                _ => null
            };
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Extracts BGRA32 pixel bytes (downsampled to at most <paramref name="maxDimension"/> px wide) for color analysis.
    /// </summary>
    public static (byte[] Pixels, int Width, int Height, int Stride)? ExtractBgra32Pixels(
        RawImageBuffer? buffer,
        int maxDimension = 48)
    {
        if (buffer is null || buffer.IsEmpty)
        {
            return null;
        }

        if (buffer.Format == RawImagePixelFormat.Bgra32 &&
            buffer.Width > 0 &&
            buffer.Height > 0 &&
            buffer.Stride >= buffer.Width * 4 &&
            buffer.Data.Length >= buffer.Stride * buffer.Height)
        {
            return (buffer.Data, buffer.Width, buffer.Height, buffer.Stride);
        }

        BitmapSource? decoded = ToBitmapSource(buffer, Math.Clamp(maxDimension, 16, 128));
        if (decoded is null || decoded.PixelWidth <= 0 || decoded.PixelHeight <= 0)
        {
            return null;
        }

        BitmapSource bgra = decoded.Format == PixelFormats.Bgra32
            ? decoded
            : new FormatConvertedBitmap(decoded, PixelFormats.Bgra32, null, 0.0);

        if (bgra.CanFreeze && !bgra.IsFrozen)
        {
            bgra.Freeze();
        }

        int width = bgra.PixelWidth;
        int height = bgra.PixelHeight;
        int stride = width * 4;
        byte[] pixels = new byte[stride * height];
        bgra.CopyPixels(pixels, stride, 0);
        return (pixels, width, height, stride);
    }

    private static BitmapSource? CreateFromBgra32(RawImageBuffer buffer)
    {
        if (buffer.Width <= 0 || buffer.Height <= 0)
        {
            return null;
        }

        int minStride = checked(buffer.Width * 4);
        int stride = buffer.Stride >= minStride ? buffer.Stride : minStride;
        int requiredBytes = checked(stride * buffer.Height);
        if (buffer.Data.Length < requiredBytes)
        {
            return null;
        }

        BitmapSource bitmap = BitmapSource.Create(
            buffer.Width,
            buffer.Height,
            96.0,
            96.0,
            PixelFormats.Bgra32,
            palette: null,
            pixels: buffer.Data,
            stride: stride);

        if (bitmap.CanFreeze && !bitmap.IsFrozen)
        {
            bitmap.Freeze();
        }

        return bitmap;
    }

    private static BitmapImage CreateFromEncodedBytes(RawImageBuffer buffer, int? decodePixelWidth)
    {
        using var stream = new MemoryStream(buffer.Data, writable: false);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (decodePixelWidth is > 0)
        {
            image.DecodePixelWidth = decodePixelWidth.Value;
        }
        image.StreamSource = stream;
        image.EndInit();

        if (image.CanFreeze && !image.IsFrozen)
        {
            image.Freeze();
        }

        return image;
    }
}

/// <summary>
/// XAML value converter binding <see cref="RawImageBuffer"/> directly to WPF <see cref="ImageSource"/>.
/// </summary>
public sealed class RawImageToBitmapSourceConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not RawImageBuffer buffer)
        {
            return null;
        }

        int? decodeWidth = null;
        if (parameter is string text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed > 0)
        {
            decodeWidth = parsed;
        }

        return RawImageConverter.ToBitmapSource(buffer, decodeWidth);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }
}
