// SPDX-License-Identifier: MPL-2.0
using System.Globalization;
using System.Windows.Media;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.UI;

/// <summary>
/// WCAG AA/AAA calibrated color and brush palette for a resolved Open Notch surface mode.
/// </summary>
public sealed record NotchPalette(
    bool IsLightMode,
    Color SurfaceColor,
    Color ElevatedSurfaceColor,
    Color CardSurfaceColor,
    Color TextPrimaryColor,
    Color TextSecondaryColor,
    Color TextTertiaryColor,
    Color AccentInteractiveColor,
    Color ControlBorderColor,
    Color FocusRingOuterColor,
    Color FocusRingInnerColor,
    Color StateSuccessColor,
    Color StateWarningColor,
    Color StateDangerColor,
    Color SpecularTopColor,
    Color SpecularBottomColor,
    Color? LightOuterBorderColor,
    Color? DynamicTintColor)
{
    public SolidColorBrush SurfaceBrush { get; } = CreateFrozenBrush(SurfaceColor);
    public SolidColorBrush ElevatedSurfaceBrush { get; } = CreateFrozenBrush(ElevatedSurfaceColor);
    public SolidColorBrush CardSurfaceBrush { get; } = CreateFrozenBrush(CardSurfaceColor);
    public SolidColorBrush TextPrimaryBrush { get; } = CreateFrozenBrush(TextPrimaryColor);
    public SolidColorBrush TextSecondaryBrush { get; } = CreateFrozenBrush(TextSecondaryColor);
    public SolidColorBrush TextTertiaryBrush { get; } = CreateFrozenBrush(TextTertiaryColor);
    public SolidColorBrush AccentInteractiveBrush { get; } = CreateFrozenBrush(AccentInteractiveColor);
    public SolidColorBrush ControlBorderBrush { get; } = CreateFrozenBrush(ControlBorderColor);
    public SolidColorBrush FocusRingOuterBrush { get; } = CreateFrozenBrush(FocusRingOuterColor);
    public SolidColorBrush FocusRingInnerBrush { get; } = CreateFrozenBrush(FocusRingInnerColor);
    public SolidColorBrush StateSuccessBrush { get; } = CreateFrozenBrush(StateSuccessColor);
    public SolidColorBrush StateWarningBrush { get; } = CreateFrozenBrush(StateWarningColor);
    public SolidColorBrush StateDangerBrush { get; } = CreateFrozenBrush(StateDangerColor);

    public LinearGradientBrush CreateSpecularBorderBrush()
    {
        var brush = new LinearGradientBrush(
            SpecularTopColor,
            SpecularBottomColor,
            new System.Windows.Point(0.5, 0.0),
            new System.Windows.Point(0.5, 1.0));
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>
/// Canonical Open Notch design tokens, concentric corner radius formulas, hairline scaling, and WCAG contrast utilities.
/// </summary>
public static class NotchDesignTokens
{
    // Core Surface Colors (pure OLED black with zero white bevel)
    public static readonly Color OledSurface = Color.FromRgb(0x00, 0x00, 0x00);
    public static readonly Color OledElevatedSurface = Color.FromRgb(0x11, 0x11, 0x14);
    public static readonly Color FrostedDarkSurface = Color.FromArgb(0xF5, 0x0B, 0x0B, 0x0E);
    public static readonly Color FrostedDarkSolidFallback = Color.FromRgb(0x11, 0x11, 0x14);
    public static readonly Color LightSurface = Color.FromArgb(0xF2, 0xF5, 0xF6, 0xF8);
    public static readonly Color LightSolidFallback = Color.FromRgb(0xF3, 0xF4, 0xF6);

    // Semantic Text Tokens
    public static readonly Color OledTextPrimary = Color.FromRgb(0xF8, 0xF9, 0xFA);
    public static readonly Color OledTextSecondary = Color.FromRgb(0xB4, 0xB8, 0xC2);
    public static readonly Color OledTextTertiary = Color.FromRgb(0x84, 0x8A, 0x96);

    public static readonly Color DarkTextPrimary = Color.FromRgb(0xFF, 0xFF, 0xFF);
    public static readonly Color DarkTextSecondary = Color.FromRgb(0xC8, 0xCD, 0xD6);
    public static readonly Color DarkTextTertiary = Color.FromRgb(0x9C, 0xA3, 0xAF);

    public static readonly Color LightTextPrimary = Color.FromRgb(0x11, 0x13, 0x18);
    public static readonly Color LightTextSecondary = Color.FromRgb(0x3B, 0x40, 0x4C);
    public static readonly Color LightTextTertiary = Color.FromRgb(0x52, 0x58, 0x66);

    // Semantic Accent & Status Tokens
    public static readonly Color DarkAccentInteractive = Color.FromRgb(0x60, 0xCD, 0xFF);
    public static readonly Color LightAccentInteractive = Color.FromRgb(0x00, 0x5F, 0xB8);

    public static readonly Color OledSuccess = Color.FromRgb(0x5A, 0xD6, 0x8A);
    public static readonly Color OledWarning = Color.FromRgb(0xF7, 0xC9, 0x48);
    public static readonly Color OledDanger = Color.FromRgb(0xFF, 0x6B, 0x6B);

    public static readonly Color DarkSuccess = Color.FromRgb(0x6C, 0xE0, 0x9A);
    public static readonly Color DarkWarning = Color.FromRgb(0xFF, 0xD1, 0x5C);
    public static readonly Color DarkDanger = Color.FromRgb(0xFF, 0x7B, 0x7B);

    public static readonly Color LightSuccess = Color.FromRgb(0x0F, 0x7B, 0x3F);
    public static readonly Color LightWarning = Color.FromRgb(0x9A, 0x67, 0x00);
    public static readonly Color LightDanger = Color.FromRgb(0xC4, 0x2B, 0x1C);

    public static readonly Color HydrationCyan = Color.FromRgb(0x38, 0xBD, 0xF8);

    // Pre-built static palettes
    public static readonly NotchPalette OledPalette = new(
        IsLightMode: false,
        SurfaceColor: OledSurface,
        ElevatedSurfaceColor: OledElevatedSurface,
        CardSurfaceColor: Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF),
        TextPrimaryColor: OledTextPrimary,
        TextSecondaryColor: OledTextSecondary,
        TextTertiaryColor: OledTextTertiary,
        AccentInteractiveColor: DarkAccentInteractive,
        ControlBorderColor: Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF),
        FocusRingOuterColor: Colors.White,
        FocusRingInnerColor: OledSurface,
        StateSuccessColor: OledSuccess,
        StateWarningColor: OledWarning,
        StateDangerColor: OledDanger,
        SpecularTopColor: Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF),
        SpecularBottomColor: Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF),
        LightOuterBorderColor: null,
        DynamicTintColor: null);

    public static readonly NotchPalette FrostedDarkPalette = new(
        IsLightMode: false,
        SurfaceColor: FrostedDarkSurface,
        ElevatedSurfaceColor: Color.FromArgb(0xF4, 0x1A, 0x1A, 0x20),
        CardSurfaceColor: Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF),
        TextPrimaryColor: DarkTextPrimary,
        TextSecondaryColor: DarkTextSecondary,
        TextTertiaryColor: DarkTextTertiary,
        AccentInteractiveColor: DarkAccentInteractive,
        ControlBorderColor: Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF),
        FocusRingOuterColor: Colors.White,
        FocusRingInnerColor: Color.FromRgb(0x14, 0x14, 0x18),
        StateSuccessColor: DarkSuccess,
        StateWarningColor: DarkWarning,
        StateDangerColor: DarkDanger,
        SpecularTopColor: Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF),
        SpecularBottomColor: Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF),
        LightOuterBorderColor: null,
        DynamicTintColor: null);

    public static readonly NotchPalette LightPalette = new(
        IsLightMode: true,
        SurfaceColor: LightSurface,
        ElevatedSurfaceColor: Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF),
        CardSurfaceColor: Color.FromArgb(0x0D, 0x00, 0x00, 0x00),
        TextPrimaryColor: LightTextPrimary,
        TextSecondaryColor: LightTextSecondary,
        TextTertiaryColor: LightTextTertiary,
        AccentInteractiveColor: LightAccentInteractive,
        ControlBorderColor: Color.FromArgb(0x61, 0x00, 0x00, 0x00),
        FocusRingOuterColor: LightTextPrimary,
        FocusRingInnerColor: Colors.White,
        StateSuccessColor: LightSuccess,
        StateWarningColor: LightWarning,
        StateDangerColor: LightDanger,
        SpecularTopColor: Color.FromArgb(0xA6, 0xFF, 0xFF, 0xFF),
        SpecularBottomColor: Color.FromArgb(0x2E, 0x00, 0x00, 0x00),
        LightOuterBorderColor: Color.FromArgb(0x24, 0x00, 0x00, 0x00),
        DynamicTintColor: null);

    /// <summary>
    /// Concentric corner radius formula from UI_UX_SPECIFICATION.md §2.3:
    /// R_inner = max(4 dip, R_outer - padding).
    /// </summary>
    public static double ComputeInnerRadius(double outerRadius, double padding)
    {
        return Math.Max(4.0, outerRadius - padding);
    }

    /// <summary>
    /// Returns the logical thickness in DIPs that equals exactly 1 physical pixel on the active monitor.
    /// </summary>
    public static double ComputeHairlineThickness(double scaleFactor)
    {
        return 1.0 / Math.Max(1.0, scaleFactor);
    }

    /// <summary>
    /// Aligns a logical DIP coordinate or dimension to the nearest physical pixel boundary.
    /// </summary>
    public static double AlignToPhysicalPixel(double logicalValue, double scaleFactor)
    {
        double clampedScale = Math.Max(1.0, scaleFactor);
        return Math.Round(logicalValue * clampedScale, MidpointRounding.AwayFromZero) / clampedScale;
    }

    /// <summary>
    /// Resolves the active palette respecting Windows Light/Dark mode, Transparency Effects, Energy Saver, and Dynamic Accent.
    /// </summary>
    public static NotchPalette ResolvePalette(
        NotchSurfaceTheme theme,
        bool isSystemLightTheme = false,
        bool transparencyEnabled = true,
        bool energySaverActive = false,
        Color? dynamicTint = null,
        Color? dynamicAccent = null,
        string? customAccentHex = null,
        double surfaceOpacity = 0.96)
    {
        bool degradeToSolid = !transparencyEnabled || energySaverActive;

        NotchPalette resolved = theme switch
        {
            NotchSurfaceTheme.OledSolid => OledPalette,
            NotchSurfaceTheme.FrostedDark => degradeToSolid
                ? FrostedDarkPalette with { SurfaceColor = FrostedDarkSolidFallback }
                : FrostedDarkPalette,
            NotchSurfaceTheme.AdaptiveWindows11 => isSystemLightTheme
                ? (degradeToSolid ? LightPalette with { SurfaceColor = LightSolidFallback } : LightPalette)
                : (degradeToSolid ? FrostedDarkPalette with { SurfaceColor = FrostedDarkSolidFallback } : FrostedDarkPalette),
            NotchSurfaceTheme.DynamicAccent => BuildDynamicAccentPalette(degradeToSolid, dynamicTint, dynamicAccent),
            _ => OledPalette
        };

        if (!string.IsNullOrWhiteSpace(customAccentHex) && TryParseHexColor(customAccentHex, out Color customAccent))
        {
            resolved = resolved with { AccentInteractiveColor = customAccent };
        }

        double clampedOpacity = Math.Clamp(surfaceOpacity, 0.70, 1.0);
        if (!degradeToSolid && clampedOpacity < 0.995)
        {
            byte alpha = (byte)Math.Round(clampedOpacity * 255.0);
            Color baseSurf = resolved.SurfaceColor;
            resolved = resolved with { SurfaceColor = Color.FromArgb(alpha, baseSurf.R, baseSurf.G, baseSurf.B) };
        }

        return resolved;
    }

    private static NotchPalette BuildDynamicAccentPalette(bool degradeToSolid, Color? dynamicTint, Color? dynamicAccent)
    {
        NotchPalette basePalette = degradeToSolid
            ? FrostedDarkPalette with { SurfaceColor = FrostedDarkSolidFallback }
            : OledPalette;

        Color accent = dynamicAccent ?? DarkAccentInteractive;
        if (ComputeContrastRatio(accent, basePalette.SurfaceColor) < 4.5)
        {
            accent = DarkAccentInteractive;
        }

        Color specularTop = dynamicTint.HasValue
            ? Color.FromArgb(0x47, dynamicTint.Value.R, dynamicTint.Value.G, dynamicTint.Value.B)
            : basePalette.SpecularTopColor;

        return basePalette with
        {
            AccentInteractiveColor = accent,
            SpecularTopColor = specularTop,
            DynamicTintColor = dynamicTint
        };
    }

    /// <summary>
    /// Parses #RGB, #RRGGBB, or #AARRGGBB safely without throwing.
    /// </summary>
    public static bool TryParseHexColor(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        ReadOnlySpan<char> span = hex.AsSpan().Trim();
        if (span.StartsWith("#"))
        {
            span = span[1..];
        }

        if (span.Length == 6 && uint.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
        {
            color = Color.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
            return true;
        }

        if (span.Length == 8 && uint.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint argb))
        {
            color = Color.FromArgb(
                (byte)((argb >> 24) & 0xFF),
                (byte)((argb >> 16) & 0xFF),
                (byte)((argb >> 8) & 0xFF),
                (byte)(argb & 0xFF));
            return true;
        }

        return false;
    }

    /// <summary>
    /// Computes WCAG 2.1 contrast ratio between two opaque colors (returns value in [1.0, 21.0]).
    /// </summary>
    public static double ComputeContrastRatio(Color foreground, Color background)
    {
        double l1 = ComputeRelativeLuminance(foreground);
        double l2 = ComputeRelativeLuminance(background);
        double lighter = Math.Max(l1, l2);
        double darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double ComputeRelativeLuminance(Color c)
    {
        static double Linearize(byte channel)
        {
            double s = channel / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Linearize(c.R)) + (0.7152 * Linearize(c.G)) + (0.0722 * Linearize(c.B));
    }
}

/// <summary>
/// Extracts a perceptually bounded dominant color in OKLCH space from a <see cref="RawImageBuffer"/>
/// for Dynamic Accent mode without breaking WCAG AA contrast constraints.
/// </summary>
public static class OklchColorExtractor
{
    public const double MaxTintChroma = 0.14;
    public const double MinTintLightness = 0.22;
    public const double MaxTintLightness = 0.34;

    public readonly record struct ExtractedDynamicColors(Color SurfaceTint, Color AccessibleAccent);

    /// <summary>
    /// Extracts bounded dominant tint (L in [0.22, 0.34], C &lt;= 0.14) and WCAG AA interactive accent from album art.
    /// </summary>
    public static ExtractedDynamicColors? Extract(RawImageBuffer? buffer)
    {
        var extracted = RawImageConverter.ExtractBgra32Pixels(buffer, maxDimension: 48);
        if (extracted is null)
        {
            return null;
        }

        (byte[] pixels, int width, int height, int stride) = extracted.Value;
        int stepX = Math.Max(1, width / 16);
        int stepY = Math.Max(1, height / 16);

        double weightedL = 0.0;
        double weightedA = 0.0;
        double weightedB = 0.0;
        double totalWeight = 0.0;

        for (int y = 0; y < height; y += stepY)
        {
            int rowOffset = y * stride;
            for (int x = 0; x < width; x += stepX)
            {
                int idx = rowOffset + (x * 4);
                if (idx + 3 >= pixels.Length)
                {
                    continue;
                }

                byte alpha = pixels[idx + 3];
                if (alpha < 128)
                {
                    continue;
                }

                byte b = pixels[idx];
                byte g = pixels[idx + 1];
                byte r = pixels[idx + 2];

                (double l, double okA, double okB) = SrgbToOklab(r, g, b);
                double chroma = Math.Sqrt((okA * okA) + (okB * okB));

                // Prefer mid-tone colorful pixels while never discarding monochrome covers completely
                double lightnessWeight = 1.0 - Math.Abs(l - 0.52);
                double weight = Math.Max(0.05, (chroma * 4.5) + (lightnessWeight * 0.35));

                weightedL += l * weight;
                weightedA += okA * weight;
                weightedB += okB * weight;
                totalWeight += weight;
            }
        }

        if (totalWeight <= 1e-6)
        {
            return null;
        }

        double avgL = weightedL / totalWeight;
        double avgA = weightedA / totalWeight;
        double avgB = weightedB / totalWeight;

        double avgC = Math.Sqrt((avgA * avgA) + (avgB * avgB));
        double hue = Math.Atan2(avgB, avgA);

        // 1. Bounded subtle surface tint per UI_UX_SPECIFICATION.md §3.1 (C <= 0.14, L in [0.22, 0.34])
        double tintL = Math.Clamp(avgL, MinTintLightness, MaxTintLightness);
        double tintC = Math.Min(avgC, MaxTintChroma);
        Color surfaceTint = OklchToSrgb(tintL, tintC, hue);

        // 2. High-contrast interactive accent guaranteed WCAG AA (>= 4.5:1 against OLED & Frosted Dark)
        double accentC = Math.Clamp(avgC * 1.15, 0.08, 0.15);
        double accentL = 0.76;
        Color accessibleAccent = OklchToSrgb(accentL, accentC, hue);
        while (accentL < 0.94 &&
               NotchDesignTokens.ComputeContrastRatio(accessibleAccent, NotchDesignTokens.FrostedDarkSolidFallback) < 5.0)
        {
            accentL += 0.04;
            accessibleAccent = OklchToSrgb(accentL, Math.Min(accentC, 0.12), hue);
        }

        return new ExtractedDynamicColors(surfaceTint, accessibleAccent);
    }

    public static (double L, double A, double B) SrgbToOklab(byte r8, byte g8, byte b8)
    {
        double r = SrgbChannelToLinear(r8 / 255.0);
        double g = SrgbChannelToLinear(g8 / 255.0);
        double b = SrgbChannelToLinear(b8 / 255.0);

        double l = Math.Cbrt((0.4122214708 * r) + (0.5363325363 * g) + (0.0514459929 * b));
        double m = Math.Cbrt((0.2119034982 * r) + (0.6806995451 * g) + (0.1073969566 * b));
        double s = Math.Cbrt((0.0883024619 * r) + (0.2817188376 * g) + (0.6299787005 * b));

        double okL = (0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s);
        double okA = (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s);
        double okB = (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s);

        return (okL, okA, okB);
    }

    public static Color OklchToSrgb(double l, double c, double hueRadians)
    {
        double okA = c * Math.Cos(hueRadians);
        double okB = c * Math.Sin(hueRadians);

        double l_ = l + (0.3963377774 * okA) + (0.2158037573 * okB);
        double m_ = l - (0.1055613458 * okA) - (0.0638541728 * okB);
        double s_ = l - (0.0894841775 * okA) - (1.2914855480 * okB);

        double l3 = l_ * l_ * l_;
        double m3 = m_ * m_ * m_;
        double s3 = s_ * s_ * s_;

        double linR = (+4.0767416621 * l3) - (3.3077115913 * m3) + (0.2309699292 * s3);
        double linG = (-1.2684380046 * l3) + (2.6097574011 * m3) - (0.3413193965 * s3);
        double linB = (-0.0041960863 * l3) - (0.7034186147 * m3) + (1.7076147010 * s3);

        byte r = (byte)Math.Round(Math.Clamp(LinearToSrgbChannel(linR), 0.0, 1.0) * 255.0);
        byte g = (byte)Math.Round(Math.Clamp(LinearToSrgbChannel(linG), 0.0, 1.0) * 255.0);
        byte b = (byte)Math.Round(Math.Clamp(LinearToSrgbChannel(linB), 0.0, 1.0) * 255.0);

        return Color.FromRgb(r, g, b);
    }

    private static double SrgbChannelToLinear(double c)
    {
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static double LinearToSrgbChannel(double c)
    {
        if (c <= 0.0)
        {
            return 0.0;
        }

        return c <= 0.0031308 ? 12.92 * c : (1.055 * Math.Pow(c, 1.0 / 2.4)) - 0.055;
    }
}
