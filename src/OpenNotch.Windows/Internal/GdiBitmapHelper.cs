// SPDX-License-Identifier: MPL-2.0
using OpenNotch.PluginSdk;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace OpenNotch.Windows.Internal;

/// <summary>
/// Deterministic GDI bitmap pixel extraction and screen-region capture helpers with guaranteed handle cleanup.
/// </summary>
internal static unsafe class GdiBitmapHelper
{
    public static RawImageBuffer? ExtractBgra32FromHBitmap(HBITMAP hBitmap, int maxBytes = 16 * 1024 * 1024)
    {
        if (hBitmap == HBITMAP.Null)
        {
            return null;
        }

        BITMAP bmp = default;
        int got = PInvoke.GetObject(hBitmap, sizeof(BITMAP), &bmp);
        if (got == 0 || bmp.bmWidth <= 0 || bmp.bmHeight <= 0)
        {
            return null;
        }

        int width = bmp.bmWidth;
        int height = bmp.bmHeight;
        long totalBytesLong = (long)width * height * 4L;
        if (totalBytesLong <= 0 || totalBytesLong > maxBytes)
        {
            return null;
        }

        int stride = width * 4;
        byte[] pixels = new byte[(int)totalBytesLong];

        HDC screenDc = PInvoke.GetDC(HWND.Null);
        if (screenDc == HDC.Null)
        {
            return null;
        }

        try
        {
            var bmi = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)sizeof(BITMAPINFOHEADER),
                    biWidth = width,
                    biHeight = -height, // Top-down BGRA32
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0 // BI_RGB
                }
            };

            fixed (byte* pPixels = pixels)
            {
                int scanLines = PInvoke.GetDIBits(
                    screenDc,
                    hBitmap,
                    0,
                    (uint)height,
                    pPixels,
                    &bmi,
                    DIB_USAGE.DIB_RGB_COLORS);

                if (scanLines == 0)
                {
                    return null;
                }
            }

            return new RawImageBuffer(pixels, width, height, stride, RawImagePixelFormat.Bgra32);
        }
        finally
        {
            _ = PInvoke.ReleaseDC(HWND.Null, screenDc);
        }
    }

    public static byte[]? CaptureScreenRegionBgra32(int physicalX, int physicalY, int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        long totalBytesLong = (long)width * height * 4L;
        if (totalBytesLong <= 0 || totalBytesLong > 64L * 1024L * 1024L)
        {
            return null;
        }

        HDC screenDc = PInvoke.GetDC(HWND.Null);
        if (screenDc == HDC.Null)
        {
            return null;
        }

        HDC memDc = HDC.Null;
        HBITMAP hBitmap = HBITMAP.Null;
        HGDIOBJ oldObj = HGDIOBJ.Null;

        try
        {
            memDc = PInvoke.CreateCompatibleDC(screenDc);
            if (memDc == HDC.Null)
            {
                return null;
            }

            hBitmap = PInvoke.CreateCompatibleBitmap(screenDc, width, height);
            if (hBitmap == HBITMAP.Null)
            {
                return null;
            }

            oldObj = PInvoke.SelectObject(memDc, hBitmap);
            if (!PInvoke.BitBlt(memDc, 0, 0, width, height, screenDc, physicalX, physicalY, ROP_CODE.SRCCOPY))
            {
                return null;
            }

            byte[] pixels = new byte[(int)totalBytesLong];
            var bmi = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)sizeof(BITMAPINFOHEADER),
                    biWidth = width,
                    biHeight = -height, // Top-down BGRA32
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0 // BI_RGB
                }
            };

            fixed (byte* pPixels = pixels)
            {
                int scanLines = PInvoke.GetDIBits(
                    memDc,
                    hBitmap,
                    0,
                    (uint)height,
                    pPixels,
                    &bmi,
                    DIB_USAGE.DIB_RGB_COLORS);

                if (scanLines == 0)
                {
                    return null;
                }
            }

            // Ensure alpha channel is 255 for opaque desktop captures so WinRT SoftwareBitmap Premultiplied is accurate.
            for (int i = 3; i < pixels.Length; i += 4)
            {
                pixels[i] = 255;
            }

            return pixels;
        }
        finally
        {
            if (memDc != HDC.Null && oldObj != HGDIOBJ.Null)
            {
                PInvoke.SelectObject(memDc, oldObj);
            }

            if (hBitmap != HBITMAP.Null)
            {
                PInvoke.DeleteObject(hBitmap);
            }

            if (memDc != HDC.Null)
            {
                PInvoke.DeleteDC(memDc);
            }

            _ = PInvoke.ReleaseDC(HWND.Null, screenDc);
        }
    }
}
