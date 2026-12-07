// SPDX-License-Identifier: MPL-2.0
using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using OpenNotch.Core;
using OpenNotch.Media;
using OpenNotch.PluginSdk;
using OpenNotch.Productivity;
using OpenNotch.UI;
using Xunit;

namespace OpenNotch.UnitTests;

public sealed class ProductivityMediaAndUiTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "OpenNotch_ProdTests_" + Guid.NewGuid().ToString("N"));

    public ProductivityMediaAndUiTests() => Directory.CreateDirectory(_tempDir);

    [Fact]
    public void LrcParser_ParsesMultiTimestampAndFindsActiveLine()
    {
        const string lrc = """
            [ti:Test Song]
            [00:05.00]First line
            [00:10.50][00:25.00]Chorus line
            [00:18.25]Second verse
            """;

        var lines = LrcParser.Parse(lrc);
        Assert.Equal(4, lines.Count);
        Assert.Equal("First line", lines[0].Text);
        Assert.Equal("Chorus line", lines[1].Text);
        Assert.Equal("Second verse", lines[2].Text);
        Assert.Equal("Chorus line", lines[3].Text);

        Assert.Equal(-1, LrcParser.GetActiveLineIndex(lines, TimeSpan.FromSeconds(2)));
        Assert.Equal(0, LrcParser.GetActiveLineIndex(lines, TimeSpan.FromSeconds(7)));
        Assert.Equal(1, LrcParser.GetActiveLineIndex(lines, TimeSpan.FromSeconds(12)));
        Assert.Equal(3, LrcParser.GetActiveLineIndex(lines, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void QuickMathService_EvaluatesMathAndUnitConversionsOffline()
    {
        var settings = Substitute.For<ISettingsStore>();
        settings.SettingsDirectory.Returns(_tempDir);
        settings.Current.Returns(new AppSettings());
        var net = Substitute.For<INetworkPolicyGateway>();

        var math = new QuickMathService(net, settings, NullLogger<QuickMathService>.Instance);

        Assert.True(math.TryEvaluate("(2 + 3) * 4^2", out string res1, out _));
        Assert.Equal("80", res1);

        Assert.True(math.TryEvaluate("sqrt(81) + 1", out string res2, out _));
        Assert.Equal("10", res2);

        Assert.True(math.TryEvaluate("0 c to f", out string res3, out _));
        Assert.Contains("32", res3, StringComparison.Ordinal);

        Assert.True(math.TryEvaluate("10 km to mi", out string res4, out _));
        Assert.Contains("6.21", res4, StringComparison.Ordinal);
    }

    [Fact]
    public void PrayerTimesService_CalculatesChronologicalSolarTimesOffline()
    {
        var svc = new PrayerTimesService();
        // Madrid, Spain (40.42, -3.70, UTC+1)
        var snap = svc.CalculateForDate(new DateOnly(2026, 6, 21), 40.42, -3.70, TimeSpan.FromHours(2));

        Assert.True(snap.Fajr < snap.Sunrise);
        Assert.True(snap.Sunrise < snap.Dhuhr);
        Assert.True(snap.Dhuhr < snap.Asr);
        Assert.True(snap.Asr < snap.Maghrib);
        Assert.True(snap.Maghrib < snap.Isha);
        Assert.False(string.IsNullOrWhiteSpace(snap.NextPrayerName));
    }

    [Fact]
    public async Task TaskCalendarService_ExportsAndImportsRfc5545Ics()
    {
        var settings = Substitute.For<ISettingsStore>();
        settings.SettingsDirectory.Returns(_tempDir);
        settings.Current.Returns(new AppSettings());

        var svc = new TaskCalendarService(NullLogger<TaskCalendarService>.Instance, _tempDir);
        var created = await svc.AddTaskAsync("Finish Open Notch Hito 1", priority: 2, dueDate: new DateOnly(2026, 12, 15));
        string ics = await svc.ExportIcsAsync();

        Assert.Contains("BEGIN:VCALENDAR", ics, StringComparison.Ordinal);
        Assert.Contains("BEGIN:VTODO", ics, StringComparison.Ordinal);
        Assert.Contains("Finish Open Notch Hito 1", ics, StringComparison.Ordinal);

        await svc.DeleteTaskAsync(created.Id);
        Assert.Empty(await svc.GetTasksAsync());

        int imported = await svc.ImportIcsAsync(ics);
        Assert.Equal(1, imported);
        var tasks = await svc.GetTasksAsync();
        Assert.Single(tasks);
        Assert.Equal("Finish Open Notch Hito 1", tasks[0].Title);
    }

    [Fact]
    public void DesignTokens_MeetWcagAaAndAaaContrastRequirements()
    {
        // OLED mode must meet WCAG AAA (>= 7.0:1) for Primary & Secondary text
        double oledPrimary = NotchDesignTokens.ComputeContrastRatio(
            NotchDesignTokens.OledPalette.TextPrimaryColor,
            NotchDesignTokens.OledPalette.SurfaceColor);
        double oledSecondary = NotchDesignTokens.ComputeContrastRatio(
            NotchDesignTokens.OledPalette.TextSecondaryColor,
            NotchDesignTokens.OledPalette.SurfaceColor);
        double oledTertiary = NotchDesignTokens.ComputeContrastRatio(
            NotchDesignTokens.OledPalette.TextTertiaryColor,
            NotchDesignTokens.OledPalette.SurfaceColor);

        Assert.True(oledPrimary >= 13.0, $"Expected >= 13.0, got {oledPrimary:F2}");
        Assert.True(oledSecondary >= 7.0, $"Expected >= 7.0, got {oledSecondary:F2}");
        Assert.True(oledTertiary >= 4.5, $"Expected >= 4.5, got {oledTertiary:F2}");

        // Concentric radius formula R_inner = max(4, R_outer - padding)
        Assert.Equal(8.0, NotchDesignTokens.ComputeInnerRadius(24.0, 16.0));
        Assert.Equal(4.0, NotchDesignTokens.ComputeInnerRadius(12.0, 10.0));
    }

    [Fact]
    public void Localization_SwitchesCleanlyBetweenSpanishAndEnglish()
    {
        string previous = OpenNotchStrings.CurrentLanguage;
        try
        {
            OpenNotchStrings.SetLanguage("en-US");
            Assert.True(OpenNotchStrings.IsEnglish);
            Assert.Equal("Appearance", UiLocalizer.Translate("Apariencia"));
            Assert.Equal("Today & Tasks", NotchPageKeys.GetBuiltInMetadata(NotchPanelTab.Today).Title);
            Assert.Equal("Water", NotchPageKeys.GetBuiltInMetadata(NotchPanelTab.Water).Title);

            OpenNotchStrings.SetLanguage("es-ES");
            Assert.False(OpenNotchStrings.IsEnglish);
            Assert.Equal("Apariencia", UiLocalizer.Translate("Apariencia"));
            Assert.Equal("Hoy y Tareas", NotchPageKeys.GetBuiltInMetadata(NotchPanelTab.Today).Title);
            Assert.Equal("Agua", NotchPageKeys.GetBuiltInMetadata(NotchPanelTab.Water).Title);
        }
        finally
        {
            OpenNotchStrings.SetLanguage(previous);
        }
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
