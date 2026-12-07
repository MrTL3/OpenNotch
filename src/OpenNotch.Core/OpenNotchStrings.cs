// SPDX-License-Identifier: MPL-2.0
using System.Globalization;

namespace OpenNotch.Core;

/// <summary>
/// Centralized runtime localization service supporting instant zero-restart switching between
/// Spanish (es-ES) and English (en-US) across all headless, ViewModel, and WPF layers.
/// </summary>
public static class OpenNotchStrings
{
    private static readonly CultureInfo SpanishCulture = CultureInfo.GetCultureInfo("es-ES");
    private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");

    private static string _currentLanguage = "es-ES";

    public static string CurrentLanguage => Volatile.Read(ref _currentLanguage);

    public static bool IsEnglish => CurrentLanguage.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    public static CultureInfo CurrentCulture => IsEnglish ? EnglishCulture : SpanishCulture;

    public static event EventHandler<string>? LanguageChanged;

    public static string NormalizeLanguage(string? languageTag)
    {
        return !string.IsNullOrWhiteSpace(languageTag) &&
               languageTag.Trim().StartsWith("en", StringComparison.OrdinalIgnoreCase)
            ? "en-US"
            : "es-ES";
    }

    public static bool SetLanguage(string? languageTag)
    {
        string normalized = NormalizeLanguage(languageTag);
        CultureInfo culture = normalized.StartsWith("en", StringComparison.OrdinalIgnoreCase)
            ? EnglishCulture
            : SpanishCulture;

        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;

        string previous = Interlocked.Exchange(ref _currentLanguage, normalized);
        if (string.Equals(previous, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        LanguageChanged?.Invoke(null, normalized);
        return true;
    }

    public static string Pick(string spanish, string english) => IsEnglish ? english : spanish;

    public static string Format(string spanishFormat, string englishFormat, params object?[] args)
    {
        return string.Format(CurrentCulture, IsEnglish ? englishFormat : spanishFormat, args);
    }
}
