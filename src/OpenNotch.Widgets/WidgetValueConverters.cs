// SPDX-License-Identifier: MPL-2.0
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using OpenNotch.UI;

namespace OpenNotch.Widgets;

/// <summary>
/// Converts a boolean to <see cref="Visibility.Visible"/> or <see cref="Visibility.Collapsed"/>,
/// supporting "Invert" as converter parameter.
/// </summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool flag = value is bool b && b;
        bool shouldInvert = Invert || string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase);
        if (shouldInvert)
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool visible = value is Visibility v && v == Visibility.Visible;
        bool shouldInvert = Invert || string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase);
        return shouldInvert ? !visible : visible;
    }
}

/// <summary>
/// Converts a non-null / non-empty string or object into <see cref="Visibility.Visible"/>.
/// </summary>
public sealed class NotNullOrEmptyToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool hasValue = value switch
        {
            null => false,
            string s => !string.IsNullOrWhiteSpace(s),
            int count => count > 0,
            _ => true
        };

        bool shouldInvert = Invert || string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase);
        if (shouldInvert)
        {
            hasValue = !hasValue;
        }

        return hasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }
}

/// <summary>
/// Parses a hex color string (#RRGGBB or #AARRGGBB) into a frozen <see cref="SolidColorBrush"/>.
/// </summary>
public sealed class HexColorToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush FallbackBrush = CreateFrozen(Color.FromRgb(0x60, 0xCD, 0xFF));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string hex && NotchDesignTokens.TryParseHexColor(hex, out Color color))
        {
            return CreateFrozen(color);
        }

        return FallbackBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }

    private static SolidColorBrush CreateFrozen(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }
}

/// <summary>
/// Compares an enum/object value to a string converter parameter for segmented tab visibility or highlighting.
/// </summary>
public sealed class EqualsToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null || parameter is null)
        {
            return Visibility.Collapsed;
        }

        return string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }
}

/// <summary>
/// Compares an enum/object value to a string converter parameter and returns a boolean.
/// </summary>
public sealed class EqualsToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null || parameter is null)
        {
            return false;
        }

        return string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }
}
