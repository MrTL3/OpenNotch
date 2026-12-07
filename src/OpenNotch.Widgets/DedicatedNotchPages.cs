// SPDX-License-Identifier: MPL-2.0
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.UI;

namespace OpenNotch.Widgets;

/// <summary>
/// Dedicated single-purpose Pomodoro page modeled after clean OLED carousel UX:
/// giant tabular countdown on the left, vibrant Start pill + dynamic round progress segments on the right.
/// </summary>
public sealed class PomodoroPageView : UserControl
{
    private static readonly Brush ActiveRoundBrush = CreateFrozenBrush(Color.FromRgb(0xA7, 0x8B, 0xFA));
    private static readonly Brush InactiveRoundBrush = CreateFrozenBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));

    private readonly TodayProductivityViewModel _vm;
    private readonly DispatcherTimer _tickTimer;
    private readonly Border[] _roundBars = new Border[5];

    public PomodoroPageView(TodayProductivityViewModel vm)
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        DataContext = _vm;

        var root = new Grid { Margin = new Thickness(4, 2, 4, 2) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(47, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(17) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(53, GridUnitType.Star) });

        // Left: Phase + Giant 25:00 + Sessions count + Progress Bar
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };

        var phaseTxt = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = 13,
            FontWeight = FontWeights.Medium,
            Foreground = NotchDesignTokens.OledPalette.TextSecondaryBrush
        };
        phaseTxt.SetBinding(TextBlock.TextProperty, new Binding(nameof(TodayProductivityViewModel.PomodoroPhaseLabel)));

        var timerTxt = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = 38,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 0, 2)
        };
        Typography.SetNumeralAlignment(timerTxt, FontNumeralAlignment.Tabular);
        timerTxt.SetBinding(TextBlock.TextProperty, new Binding(nameof(TodayProductivityViewModel.PomodoroTimeFormatted)));

        var sessionsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) };
        sessionsRow.Children.Add(new TextBlock
        {
            Text = "Sesiones hoy: ",
            FontSize = 12.5,
            Foreground = NotchDesignTokens.OledPalette.TextSecondaryBrush
        });
        var sessionsCount = new TextBlock
        {
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ActiveRoundBrush
        };
        Typography.SetNumeralAlignment(sessionsCount, FontNumeralAlignment.Tabular);
        sessionsCount.SetBinding(TextBlock.TextProperty, new Binding(nameof(TodayProductivityViewModel.PomodoroCompletedToday)));
        sessionsRow.Children.Add(sessionsCount);

        var progress = new ProgressBar
        {
            Height = 4,
            Minimum = 0,
            Maximum = 100,
            Background = InactiveRoundBrush,
            Foreground = ActiveRoundBrush,
            BorderThickness = new Thickness(0)
        };
        progress.SetBinding(ProgressBar.ValueProperty, new Binding(nameof(TodayProductivityViewModel.PomodoroProgressPercent)) { Mode = BindingMode.OneWay });

        left.Children.Add(phaseTxt);
        left.Children.Add(timerTxt);
        left.Children.Add(sessionsRow);
        left.Children.Add(progress);
        Grid.SetColumn(left, 0);
        root.Children.Add(left);

        // Subtle OLED vertical divider (#1CFFFFFF)
        var divider = new Border
        {
            Width = 1,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = CreateFrozenBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)),
            Margin = new Thickness(0, 10, 0, 10)
        };
        Grid.SetColumn(divider, 1);
        root.Children.Add(divider);

        // Right: Action controls row on top + "Esta ronda" + 5 dynamic progress indicators below (zero overflow!)
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };

        var btns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 14)
        };
        var startBtn = CreatePillButton(
            null,
            nameof(TodayProductivityViewModel.PomodoroToggleLabel),
            nameof(TodayProductivityViewModel.PomodoroToggleCommand),
            new LinearGradientBrush(Color.FromRgb(0x63, 0x66, 0xF1), Color.FromRgb(0xA8, 0x55, 0xF7), 0),
            Brushes.White,
            padding: new Thickness(18, 6, 18, 6));
        var resetBtn = CreateCircleIconButton("\uE72C", nameof(TodayProductivityViewModel.PomodoroResetCommand), "Reiniciar");
        var skipBtn = CreateCircleIconButton("\uE893", nameof(TodayProductivityViewModel.PomodoroSkipCommand), "Saltar fase");
        btns.Children.Add(startBtn);
        btns.Children.Add(resetBtn);
        btns.Children.Add(skipBtn);

        var roundLabel = new TextBlock
        {
            Text = "Progreso de ronda",
            FontSize = 10.5,
            Foreground = NotchDesignTokens.OledPalette.TextSecondaryBrush,
            Margin = new Thickness(2, 0, 0, 6)
        };

        // 4 focus rounds + Long break indicator
        var roundsGrid = new UniformGrid { Columns = 5 };
        string[] labels = ["1", "2", "3", "4", "Largo"];
        for (int i = 0; i < labels.Length; i++)
        {
            var col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var seg = new Border
            {
                Width = i == 4 ? 26 : 30,
                Height = 5,
                CornerRadius = new CornerRadius(2.5),
                Background = InactiveRoundBrush,
                Margin = new Thickness(0, 0, 0, 4)
            };
            _roundBars[i] = seg;
            col.Children.Add(seg);
            col.Children.Add(new TextBlock
            {
                Text = labels[i],
                FontSize = 10,
                Foreground = NotchDesignTokens.OledPalette.TextTertiaryBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            roundsGrid.Children.Add(col);
        }

        right.Children.Add(btns);
        right.Children.Add(roundLabel);
        right.Children.Add(roundsGrid);
        Grid.SetColumn(right, 2);
        root.Children.Add(right);

        Content = root;
        UpdateRoundIndicators();
        UiLocalizer.AttachAutoLocalize(this);

        _tickTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _tickTimer.Tick += (_, _) => _vm.TickLiveTimers();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm.PropertyChanged += OnVmPropertyChanged;
        UpdateRoundIndicators();
        _tickTimer.Start();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _tickTimer.Stop();
        _vm.PropertyChanged -= OnVmPropertyChanged;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TodayProductivityViewModel.PomodoroCompletedToday)
            or nameof(TodayProductivityViewModel.PomodoroPhaseLabel))
        {
            UpdateRoundIndicators();
        }
    }

    private void UpdateRoundIndicators()
    {
        int completed = Math.Max(0, _vm.PomodoroCompletedToday);
        int inCycle = completed % 4;
        bool isLongBreak = string.Equals(_vm.PomodoroPhaseLabel, "Descanso largo", StringComparison.OrdinalIgnoreCase);

        for (int i = 0; i < 4; i++)
        {
            bool filled = isLongBreak || i < inCycle;
            _roundBars[i].Background = filled ? ActiveRoundBrush : InactiveRoundBrush;
        }

        _roundBars[4].Background = isLongBreak ? ActiveRoundBrush : InactiveRoundBrush;
    }

    private static SolidColorBrush CreateFrozenBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Button CreatePillButton(string? fixedText, string? textBinding, string commandProp, Brush bg, Brush fg, Thickness padding)
    {
        var txt = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = fg, VerticalAlignment = VerticalAlignment.Center };
        if (fixedText is not null) txt.Text = fixedText;
        else if (textBinding is not null) txt.SetBinding(TextBlock.TextProperty, new Binding(textBinding));

        var btn = new Button { Content = txt, Background = bg, Cursor = Cursors.Hand, BorderThickness = new Thickness(0), Margin = new Thickness(0, 0, 8, 0) };
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
        border.SetValue(Border.PaddingProperty, padding);
        border.SetBinding(Border.BackgroundProperty, new Binding(nameof(Button.Background)) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        btn.SetBinding(Button.CommandProperty, new Binding(commandProp));
        return btn;
    }

    private static Button CreateCircleIconButton(string glyph, string commandProp, string tooltip)
    {
        var txt = new TextBlock
        {
            Text = glyph,
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 12,
            Foreground = NotchDesignTokens.OledPalette.TextPrimaryBrush
        };
        var btn = new Button
        {
            Width = 30,
            Height = 30,
            Content = txt,
            ToolTip = tooltip,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, 6, 0),
            Background = CreateFrozenBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0)
        };
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
        border.SetBinding(Border.BackgroundProperty, new Binding(nameof(Button.Background)) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        btn.SetBinding(Button.CommandProperty, new Binding(commandProp));
        return btn;
    }
}

/// <summary>
/// Dedicated single-purpose Hydration / Water page modeled after clean OLED carousel UX:
/// cups + liters + Drink/Snooze pills on the left, REAL dynamic circular progress arc on the right.
/// </summary>
public sealed class WaterPageView : UserControl
{
    private const double RingSize = 92.0;
    private const double RingStroke = 7.0;

    private readonly TodayProductivityViewModel _vm;
    private readonly System.Windows.Shapes.Path _progressArcPath;

    public WaterPageView(TodayProductivityViewModel vm)
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        DataContext = _vm;

        var notEmptyToVis = new NotNullOrEmptyToVisibilityConverter();

        var root = new Grid { Margin = new Thickness(4, 2, 4, 2) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(17) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40, GridUnitType.Star) });

        // Left: Cups + Liters reading + progress bar + Drink / Snooze pills
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };

        var reading = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = 27,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White
        };
        Typography.SetNumeralAlignment(reading, FontNumeralAlignment.Tabular);
        reading.SetBinding(TextBlock.TextProperty, new Binding(nameof(TodayProductivityViewModel.HydrationProgressLabel)));

        var subRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 8) };
        var litersTxt = new TextBlock
        {
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = CreateFrozenBrush(Color.FromRgb(0x38, 0xBD, 0xF8))
        };
        Typography.SetNumeralAlignment(litersTxt, FontNumeralAlignment.Tabular);
        litersTxt.SetBinding(TextBlock.TextProperty, new Binding(nameof(TodayProductivityViewModel.HydrationLitersLabel)));

        var subLabel = new TextBlock
        {
            Text = " · Meta diaria",
            FontSize = 12,
            Foreground = NotchDesignTokens.OledPalette.TextSecondaryBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        subRow.Children.Add(litersTxt);
        subRow.Children.Add(subLabel);

        var bar = new ProgressBar
        {
            Height = 5,
            Minimum = 0,
            Maximum = 100,
            Background = CreateFrozenBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            Foreground = CreateFrozenBrush(Color.FromRgb(0x38, 0xBD, 0xF8)),
            BorderThickness = new Thickness(0),
            Margin = new Thickness(0, 0, 0, 12)
        };
        bar.SetBinding(ProgressBar.ValueProperty, new Binding(nameof(TodayProductivityViewModel.HydrationProgressPercent)) { Mode = BindingMode.OneWay });

        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(CreateWaterButton(
            "+1 vaso",
            nameof(TodayProductivityViewModel.AddHydrationCupCommand),
            CreateFrozenBrush(Color.FromArgb(0x45, 0x0E, 0xA5, 0xE9)),
            CreateFrozenBrush(Color.FromRgb(0x93, 0xE5, 0xFF))));
        actions.Children.Add(CreateWaterButton(
            "Posponer 1h",
            nameof(TodayProductivityViewModel.SnoozeHydrationCommand),
            CreateFrozenBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)),
            NotchDesignTokens.OledPalette.TextPrimaryBrush));

        var snoozeNote = new TextBlock
        {
            FontSize = 10,
            Foreground = NotchDesignTokens.OledPalette.TextTertiaryBrush,
            Margin = new Thickness(2, 6, 0, 0)
        };
        snoozeNote.SetBinding(TextBlock.TextProperty, new Binding(nameof(TodayProductivityViewModel.HydrationSnoozeNote)));
        snoozeNote.SetBinding(VisibilityProperty, new Binding(nameof(TodayProductivityViewModel.HydrationSnoozeNote)) { Converter = notEmptyToVis });

        left.Children.Add(reading);
        left.Children.Add(subRow);
        left.Children.Add(bar);
        left.Children.Add(actions);
        left.Children.Add(snoozeNote);
        Grid.SetColumn(left, 0);
        root.Children.Add(left);

        // Subtle OLED vertical divider (#1CFFFFFF)
        var divider = new Border
        {
            Width = 1,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = CreateFrozenBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)),
            Margin = new Thickness(0, 10, 0, 10)
        };
        Grid.SetColumn(divider, 1);
        root.Children.Add(divider);

        // Right: Real dynamic circular progress ring gauge
        var gauge = new Grid
        {
            Width = RingSize,
            Height = RingSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        // Background ring track (WPF Ellipse strokes inside its bounds, so Width=RingSize gives centerline radius=(RingSize-RingStroke)/2)
        gauge.Children.Add(new Ellipse
        {
            Width = RingSize,
            Height = RingSize,
            Stroke = CreateFrozenBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
            StrokeThickness = RingStroke,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });

        // Foreground dynamic arc proportional to HydrationProgressPercent
        _progressArcPath = new System.Windows.Shapes.Path
        {
            Width = RingSize,
            Height = RingSize,
            Stroke = CreateFrozenBrush(Color.FromRgb(0x38, 0xBD, 0xF8)),
            StrokeThickness = RingStroke,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Fill = Brushes.Transparent
        };
        gauge.Children.Add(_progressArcPath);

        var centerStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var pctTxt = new TextBlock
        {
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Typography.SetNumeralAlignment(pctTxt, FontNumeralAlignment.Tabular);
        pctTxt.SetBinding(TextBlock.TextProperty, new Binding(nameof(TodayProductivityViewModel.HydrationProgressPercent)) { StringFormat = "{0:0}%" });

        var drop = new TextBlock
        {
            Text = "\uEB42",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 13,
            Foreground = CreateFrozenBrush(Color.FromRgb(0x38, 0xBD, 0xF8)),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 1, 0, 0)
        };
        centerStack.Children.Add(pctTxt);
        centerStack.Children.Add(drop);
        gauge.Children.Add(centerStack);

        Grid.SetColumn(gauge, 2);
        root.Children.Add(gauge);

        Content = root;
        UpdateProgressArc();
        UiLocalizer.AttachAutoLocalize(this);

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm.PropertyChanged += OnVmPropertyChanged;
        UpdateProgressArc();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _vm.PropertyChanged -= OnVmPropertyChanged;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TodayProductivityViewModel.HydrationProgressPercent))
        {
            UpdateProgressArc();
        }
    }

    private void UpdateProgressArc()
    {
        double percent = Math.Clamp(_vm.HydrationProgressPercent, 0.0, 100.0);
        if (percent <= 0.1)
        {
            _progressArcPath.Data = Geometry.Empty;
            return;
        }

        double center = RingSize * 0.5;
        double radius = (RingSize - RingStroke) * 0.5;
        // Cap at 359.9° so start and end points remain distinct for a complete ring
        double sweepDegrees = percent >= 99.9 ? 359.9 : (percent / 100.0) * 360.0;
        double startRad = -Math.PI * 0.5; // 12 o'clock
        double endRad = startRad + (sweepDegrees * Math.PI / 180.0);

        var startPoint = new Point(center + (radius * Math.Cos(startRad)), center + (radius * Math.Sin(startRad)));
        var endPoint = new Point(center + (radius * Math.Cos(endRad)), center + (radius * Math.Sin(endRad)));
        bool isLargeArc = sweepDegrees > 180.0;

        var geom = new StreamGeometry();
        using (StreamGeometryContext ctx = geom.Open())
        {
            ctx.BeginFigure(startPoint, isFilled: false, isClosed: false);
            ctx.ArcTo(
                endPoint,
                new Size(radius, radius),
                rotationAngle: 0.0,
                isLargeArc: isLargeArc,
                sweepDirection: SweepDirection.Clockwise,
                isStroked: true,
                isSmoothJoin: true);
        }

        geom.Freeze();
        _progressArcPath.Data = geom;
    }

    private static SolidColorBrush CreateFrozenBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Button CreateWaterButton(string label, string commandProp, Brush bg, Brush fg)
    {
        var btn = new Button
        {
            Content = new TextBlock { Text = label, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = fg },
            Background = bg,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(0),
            Margin = new Thickness(0, 0, 8, 0)
        };
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
        border.SetValue(Border.PaddingProperty, new Thickness(12, 6, 12, 6));
        border.SetBinding(Border.BackgroundProperty, new Binding(nameof(Button.Background)) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        btn.SetBinding(Button.CommandProperty, new Binding(commandProp));
        return btn;
    }
}

/// <summary>
/// Dedicated single-purpose File Shelf page (no clipboard clutter) with native Move | Copy drag-out
/// that moves files on the same drive without creating duplicate copies and removes moved items automatically.
/// </summary>
public sealed class ShelfOnlyPageView : UserControl
{
    private readonly ShelfClipboardViewModel _vm;
    private Point _dragStart;
    private ShelfCardViewModel? _dragCandidate;

    public ShelfOnlyPageView(ShelfClipboardViewModel vm)
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        DataContext = _vm;
        AllowDrop = true;
        DragOver += OnDragOver;
        Drop += OnDrop;

        var boolToVis = new BoolToVisibilityConverter();
        var invBoolToVis = new BoolToVisibilityConverter { Invert = true };

        var root = new Grid { Margin = new Thickness(4, 2, 4, 2) };

        // Empty dashed drop zone
        var emptyZone = new Grid();
        emptyZone.SetBinding(VisibilityProperty, new Binding(nameof(ShelfClipboardViewModel.HasShelfItems)) { Converter = invBoolToVis });
        emptyZone.Children.Add(new Rectangle
        {
            RadiusX = 12,
            RadiusY = 12,
            Stroke = new SolidColorBrush(Color.FromArgb(0x32, 0xFF, 0xFF, 0xFF)),
            StrokeThickness = 1.15,
            StrokeDashArray = [5, 4],
            Fill = new SolidColorBrush(Color.FromArgb(0x09, 0xFF, 0xFF, 0xFF))
        });

        var emptyStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(16, 8, 16, 8)
        };
        emptyStack.Children.Add(new TextBlock
        {
            Text = "\uE896",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 22,
            Foreground = NotchDesignTokens.OledPalette.TextSecondaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        });
        emptyStack.Children.Add(new TextBlock
        {
            Text = "Suelta archivos aquí",
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        emptyStack.Children.Add(new TextBlock
        {
            Text = "Arrastra fuera para mover sin duplicar · Ctrl para copiar",
            FontSize = 11,
            Foreground = NotchDesignTokens.OledPalette.TextTertiaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0)
        });
        emptyZone.Children.Add(emptyStack);

        // Filled items list
        var listRoot = new Grid();
        listRoot.SetBinding(VisibilityProperty, new Binding(nameof(ShelfClipboardViewModel.HasShelfItems)) { Converter = boolToVis });
        listRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        listRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var itemsControl = new ItemsControl();
        itemsControl.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(ShelfClipboardViewModel.ShelfItems)));
        itemsControl.ItemTemplate = BuildShelfItemTemplate();
        scroll.Content = itemsControl;
        Grid.SetRow(scroll, 0);
        listRoot.Children.Add(scroll);

        var footer = new DockPanel { Margin = new Thickness(2, 6, 2, 0) };
        var hint = new TextBlock
        {
            Text = "Arrastra cualquier archivo fuera para moverlo",
            FontSize = 10.5,
            Foreground = NotchDesignTokens.OledPalette.TextTertiaryBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        var clearBtn = new Button
        {
            Content = "Limpiar todo",
            FontSize = 10.5,
            Padding = new Thickness(9, 2, 9, 2),
            MinHeight = 23,
            HorizontalAlignment = HorizontalAlignment.Right,
            Cursor = Cursors.Hand
        };
        clearBtn.SetResourceReference(StyleProperty, "OpenNotchPillButtonStyle");
        clearBtn.SetBinding(Button.CommandProperty, new Binding(nameof(ShelfClipboardViewModel.ClearShelfCommand)));
        DockPanel.SetDock(clearBtn, Dock.Right);
        footer.Children.Add(clearBtn);
        footer.Children.Add(hint);
        Grid.SetRow(footer, 1);
        listRoot.Children.Add(footer);

        root.Children.Add(emptyZone);
        root.Children.Add(listRoot);
        Content = root;
        UiLocalizer.AttachAutoLocalize(this);
    }

    private DataTemplate BuildShelfItemTemplate()
    {
        var template = new DataTemplate(typeof(ShelfCardViewModel));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.MarginProperty, new Thickness(0, 0, 2, 5));
        border.SetValue(Border.PaddingProperty, new Thickness(10, 6, 8, 6));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        border.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)));
        border.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(0.75));
        border.SetValue(CursorProperty, Cursors.Hand);
        border.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnCardMouseDown));
        border.AddHandler(PreviewMouseMoveEvent, new MouseEventHandler(OnCardMouseMove));

        var dock = new FrameworkElementFactory(typeof(DockPanel));

        var removeBtn = CreateIconActionFactory("✕", NotchDesignTokens.OledPalette.StateDangerBrush, "DataContext.RemoveShelfItemCommand", "Quitar de la estantería");
        var openBtn = CreateIconActionFactory("↗", NotchDesignTokens.OledPalette.TextSecondaryBrush, "DataContext.OpenShelfItemCommand", "Abrir archivo");

        var meta = new FrameworkElementFactory(typeof(StackPanel));
        meta.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);

        var nameTxt = new FrameworkElementFactory(typeof(TextBlock));
        nameTxt.SetValue(TextBlock.FontSizeProperty, 12.0);
        nameTxt.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        nameTxt.SetValue(TextBlock.ForegroundProperty, Brushes.White);
        nameTxt.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        nameTxt.SetBinding(TextBlock.TextProperty, new Binding(nameof(ShelfCardViewModel.DisplayName)));

        var sizeTxt = new FrameworkElementFactory(typeof(TextBlock));
        sizeTxt.SetValue(TextBlock.FontSizeProperty, 10.5);
        sizeTxt.SetValue(TextBlock.ForegroundProperty, NotchDesignTokens.OledPalette.TextTertiaryBrush);
        sizeTxt.SetBinding(TextBlock.TextProperty, new Binding(nameof(ShelfCardViewModel.SizeFormatted)));

        meta.AppendChild(nameTxt);
        meta.AppendChild(sizeTxt);

        dock.AppendChild(removeBtn);
        dock.AppendChild(openBtn);
        dock.AppendChild(meta);
        border.AppendChild(dock);
        template.VisualTree = border;
        return template;
    }

    private static FrameworkElementFactory CreateIconActionFactory(string glyph, Brush fg, string cmdPath, string tooltip)
    {
        var btn = new FrameworkElementFactory(typeof(Button));
        btn.SetValue(DockPanel.DockProperty, Dock.Right);
        btn.SetValue(WidthProperty, 24.0);
        btn.SetValue(HeightProperty, 24.0);
        btn.SetValue(CursorProperty, Cursors.Hand);
        btn.SetValue(Button.ContentProperty, glyph);
        btn.SetValue(ForegroundProperty, fg);
        btn.SetValue(ToolTipProperty, tooltip);
        btn.SetResourceReference(StyleProperty, "OpenNotchIconButtonStyle");
        btn.SetBinding(Button.CommandProperty, new Binding(cmdPath)
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ShelfOnlyPageView), 1)
        });
        btn.SetBinding(Button.CommandParameterProperty, new Binding());
        return btn;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            _ = _vm.AddDroppedFilesAsync(files);
        }
        e.Handled = true;
    }

    private void OnCardMouseDown(object sender, MouseButtonEventArgs e)
    {
        DependencyObject? cur = e.OriginalSource as DependencyObject;
        while (cur is not null)
        {
            if (cur is ButtonBase) { _dragCandidate = null; return; }
            cur = VisualTreeHelper.GetParent(cur);
        }
        _dragStart = e.GetPosition(this);
        _dragCandidate = (sender as FrameworkElement)?.DataContext as ShelfCardViewModel;
    }

    private void OnCardMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidate is null) return;
        Vector delta = e.GetPosition(this) - _dragStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        ShelfCardViewModel item = _dragCandidate;
        _dragCandidate = null;

        if (string.IsNullOrWhiteSpace(item.FilePath) || (!File.Exists(item.FilePath) && !Directory.Exists(item.FilePath))) return;

        var dataObj = new DataObject(DataFormats.FileDrop, new[] { item.FilePath });
        DragDropEffects result = DragDrop.DoDragDrop((DependencyObject)sender, dataObj, DragDropEffects.Move | DragDropEffects.Copy | DragDropEffects.Link);

        bool movedAway = result.HasFlag(DragDropEffects.Move) || (!File.Exists(item.FilePath) && !Directory.Exists(item.FilePath));
        if (movedAway)
        {
            _vm.RemoveShelfItemCommand.Execute(item);
        }
    }
}

/// <summary>
/// Dedicated full-width Private Clipboard page (separated from File Shelf for clean ergonomics).
/// Zero legacy white/blue WPF controls: custom dark OLED search bar with placeholder, incognito toggle, and cards.
/// </summary>
public sealed class ClipboardOnlyPageView : UserControl
{
    public ClipboardOnlyPageView(ShelfClipboardViewModel vm)
    {
        ArgumentNullException.ThrowIfNull(vm);
        DataContext = vm;

        var boolToVis = new BoolToVisibilityConverter();
        var invBoolToVis = new BoolToVisibilityConverter { Invert = true };
        var invNotEmptyToVis = new NotNullOrEmptyToVisibilityConverter { Invert = true };

        var root = new Grid { Margin = new Thickness(4, 2, 4, 2) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Top search (with placeholder!) + dark OLED Incognito toggle + Clear
        var topBar = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchContainer = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0.75),
            CornerRadius = new CornerRadius(7),
            Height = 28
        };
        var searchGrid = new Grid();
        var searchBox = new TextBox
        {
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            CaretBrush = NotchDesignTokens.OledPalette.AccentInteractiveBrush,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(8, 0, 8, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            FontSize = 11.5
        };
        searchBox.SetBinding(TextBox.TextProperty, new Binding(nameof(ShelfClipboardViewModel.SearchQuery)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });

        var searchPlaceholder = new TextBlock
        {
            Text = "Buscar en el portapapeles...",
            FontSize = 11,
            Foreground = NotchDesignTokens.OledPalette.TextTertiaryBrush,
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        searchPlaceholder.SetBinding(VisibilityProperty, new Binding(nameof(ShelfClipboardViewModel.SearchQuery)) { Converter = invNotEmptyToVis });

        searchGrid.Children.Add(searchBox);
        searchGrid.Children.Add(searchPlaceholder);
        searchContainer.Child = searchGrid;
        Grid.SetColumn(searchContainer, 0);

        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
        var incogBtn = CreateDarkIncognitoToggle();
        incogBtn.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(ShelfClipboardViewModel.IsIncognitoPaused)) { Mode = BindingMode.TwoWay });

        var clearBtn = new Button
        {
            Content = "Vaciar",
            FontSize = 10.5,
            Padding = new Thickness(10, 3, 10, 3),
            MinHeight = 28,
            Cursor = Cursors.Hand
        };
        clearBtn.SetResourceReference(StyleProperty, "OpenNotchPillButtonStyle");
        clearBtn.SetBinding(Button.CommandProperty, new Binding(nameof(ShelfClipboardViewModel.ClearClipboardCommand)));
        rightBtns.Children.Add(incogBtn);
        rightBtns.Children.Add(clearBtn);
        Grid.SetColumn(rightBtns, 1);

        topBar.Children.Add(searchContainer);
        topBar.Children.Add(rightBtns);
        Grid.SetRow(topBar, 0);
        root.Children.Add(topBar);

        // Entries list
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        scroll.SetBinding(VisibilityProperty, new Binding(nameof(ShelfClipboardViewModel.HasClipboardEntries)) { Converter = boolToVis });

        var list = new ItemsControl();
        list.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(ShelfClipboardViewModel.ClipboardEntries)));
        list.ItemTemplate = BuildClipTemplate();
        scroll.Content = list;
        Grid.SetRow(scroll, 1);

        var emptyStack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 16, 0)
        };
        emptyStack.SetBinding(VisibilityProperty, new Binding(nameof(ShelfClipboardViewModel.HasClipboardEntries)) { Converter = invBoolToVis });
        emptyStack.Children.Add(new TextBlock
        {
            Text = "Portapapeles privado vacío",
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = NotchDesignTokens.OledPalette.TextSecondaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        emptyStack.Children.Add(new TextBlock
        {
            Text = "Historial volátil en RAM · Contraseñas excluidas automáticamente",
            FontSize = 11,
            Foreground = NotchDesignTokens.OledPalette.TextTertiaryBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0)
        });
        Grid.SetRow(emptyStack, 1);

        root.Children.Add(scroll);
        root.Children.Add(emptyStack);
        Content = root;
        UiLocalizer.AttachAutoLocalize(this);
    }

    private static ToggleButton CreateDarkIncognitoToggle()
    {
        var toggle = new ToggleButton
        {
            Content = "Incógnito",
            FontSize = 10.5,
            FontWeight = FontWeights.Medium,
            Foreground = NotchDesignTokens.OledPalette.TextPrimaryBrush,
            MinHeight = 28,
            Padding = new Thickness(10, 3, 10, 3),
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, 6, 0),
            ToolTip = "Pausar captura del portapapeles (modo incógnito)"
        };

        var border = new FrameworkElementFactory(typeof(Border), "Pill");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)));
        border.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(0.75));
        border.SetValue(Border.PaddingProperty, new Thickness(10, 3, 10, 3));

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);

        var tpl = new ControlTemplate(typeof(ToggleButton)) { VisualTree = border };

        var hoverTrigger = new Trigger { Property = IsMouseOverProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)), "Pill"));
        tpl.Triggers.Add(hoverTrigger);

        var checkedTrigger = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        checkedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x30, 0xF7, 0xC9, 0x48)), "Pill"));
        checkedTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, NotchDesignTokens.OledPalette.StateWarningBrush, "Pill"));
        checkedTrigger.Setters.Add(new Setter(ForegroundProperty, NotchDesignTokens.OledPalette.StateWarningBrush));
        tpl.Triggers.Add(checkedTrigger);

        toggle.Template = tpl;
        return toggle;
    }

    private static DataTemplate BuildClipTemplate()
    {
        var template = new DataTemplate(typeof(ClipboardEntryViewModel));
        var btn = new FrameworkElementFactory(typeof(Button));
        btn.SetValue(MarginProperty, new Thickness(0, 0, 2, 5));
        btn.SetValue(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch);
        btn.SetValue(CursorProperty, Cursors.Hand);
        btn.SetValue(ToolTipProperty, OpenNotchStrings.Pick("Clic para copiar al portapapeles", "Click to copy to clipboard"));
        btn.SetBinding(Button.CommandProperty, new Binding("DataContext.CopyClipboardEntryCommand")
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ClipboardOnlyPageView), 1)
        });
        btn.SetBinding(Button.CommandParameterProperty, new Binding());

        // Custom dark OLED card template (zero legacy WPF hover blue!)
        var card = new FrameworkElementFactory(typeof(Border), "Card");
        card.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        card.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)));
        card.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)));
        card.SetValue(Border.BorderThicknessProperty, new Thickness(0.75));
        card.SetValue(Border.PaddingProperty, new Thickness(10, 7, 10, 7));

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        card.AppendChild(cp);

        var tpl = new ControlTemplate(typeof(Button)) { VisualTree = card };
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)), "Card"));
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x32, 0x60, 0xCD, 0xFF)), "Card"));
        tpl.Triggers.Add(hover);

        btn.SetValue(Control.TemplateProperty, tpl);

        var txt = new FrameworkElementFactory(typeof(TextBlock));
        txt.SetValue(TextBlock.FontSizeProperty, 11.5);
        txt.SetValue(TextBlock.ForegroundProperty, Brushes.White);
        txt.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        txt.SetBinding(TextBlock.TextProperty, new Binding(nameof(ClipboardEntryViewModel.PreviewText)));
        btn.AppendChild(txt);

        template.VisualTree = btn;
        return template;
    }
}

public sealed class PomodoroPageViewModel(TodayProductivityViewModel inner)
    : WidgetViewModelBase(BuiltInWidgetIds.PomodoroPage, WidgetRegion.ExpandedPanel)
{
    public TodayProductivityViewModel Inner { get; } = inner;
    protected override void DisposeManagedResources() => Inner.Dispose();
}

public sealed class WaterPageViewModel(TodayProductivityViewModel inner)
    : WidgetViewModelBase(BuiltInWidgetIds.WaterPage, WidgetRegion.ExpandedPanel)
{
    public TodayProductivityViewModel Inner { get; } = inner;
    protected override void DisposeManagedResources() => Inner.Dispose();
}

public sealed class ClipboardPageViewModel(ShelfClipboardViewModel inner)
    : WidgetViewModelBase(BuiltInWidgetIds.ClipboardPage, WidgetRegion.ExpandedPanel)
{
    public ShelfClipboardViewModel Inner { get; } = inner;
    protected override void DisposeManagedResources() => Inner.Dispose();
}

public sealed class UtilitiesPageViewModel(TodayProductivityViewModel inner)
    : WidgetViewModelBase(BuiltInWidgetIds.UtilitiesPage, WidgetRegion.ExpandedPanel)
{
    public TodayProductivityViewModel Inner { get; } = inner;
    protected override void DisposeManagedResources() => Inner.Dispose();
}
