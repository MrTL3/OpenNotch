// SPDX-License-Identifier: MPL-2.0
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using OpenNotch.PluginSdk;

namespace OpenNotch.UI;

/// <summary>
/// Renders framework-agnostic <see cref="WidgetPresentationModel"/> declarative node trees into native WPF
/// controls styled with Open Notch Fluent 2 design tokens and wired to <see cref="IDeclarativePluginWidget.InvokeActionAsync"/>.
/// </summary>
public static class DeclarativePluginRenderer
{
    public static FrameworkElement Render(
        WidgetPresentationModel model,
        WidgetRegion region,
        IDeclarativePluginWidget? pluginWidget = null,
        NotchPalette? palette = null)
    {
        ArgumentNullException.ThrowIfNull(model);

        NotchPalette activePalette = palette ?? NotchDesignTokens.OledPalette;
        Func<string, IReadOnlyDictionary<string, string>?, CancellationToken, ValueTask>? invoker =
            pluginWidget is not null ? pluginWidget.InvokeActionAsync : null;

        bool isCompact = region is WidgetRegion.LeftPill or WidgetRegion.RightPill;

        var contentPanel = new StackPanel
        {
            Orientation = isCompact ? Orientation.Horizontal : Orientation.Vertical,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (!isCompact && !string.IsNullOrWhiteSpace(model.Title))
        {
            var headerRow = new DockPanel
            {
                Margin = new Thickness(0, 0, 0, 8),
                LastChildFill = true
            };

            if (NotchDesignTokens.TryParseHexColor(model.StatusAccentHex, out Color statusColor))
            {
                var statusDot = new Ellipse
                {
                    Width = 7,
                    Height = 7,
                    Fill = CreateFrozenBrush(statusColor),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                DockPanel.SetDock(statusDot, Dock.Left);
                headerRow.Children.Add(statusDot);
            }

            var titleBlock = new TextBlock
            {
                Text = model.Title,
                FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = activePalette.TextPrimaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            headerRow.Children.Add(titleBlock);
            contentPanel.Children.Add(headerRow);
        }

        if (model.Nodes is not null)
        {
            for (int i = 0; i < model.Nodes.Count; i++)
            {
                FrameworkElement child = RenderNode(model.Nodes[i], region, invoker, activePalette);
                if (i > 0)
                {
                    child.Margin = isCompact
                        ? CombineMargin(child.Margin, new Thickness(6, 0, 0, 0))
                        : CombineMargin(child.Margin, new Thickness(0, 6, 0, 0));
                }
                contentPanel.Children.Add(child);
            }
        }

        if (isCompact)
        {
            AutomationProperties.SetName(contentPanel, model.Title);
            return contentPanel;
        }

        var card = new Border
        {
            Background = activePalette.CardSurfaceBrush,
            BorderBrush = activePalette.ControlBorderBrush,
            BorderThickness = new Thickness(0.75),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Child = contentPanel
        };

        AutomationProperties.SetName(card, model.Title);
        return card;
    }

    public static FrameworkElement RenderNode(
        PluginCardNode node,
        WidgetRegion region,
        Func<string, IReadOnlyDictionary<string, string>?, CancellationToken, ValueTask>? actionInvoker,
        NotchPalette palette)
    {
        ArgumentNullException.ThrowIfNull(node);

        return node.Kind switch
        {
            PluginNodeKind.Container => RenderContainer(node, region, actionInvoker, palette),
            PluginNodeKind.Text => RenderText(node, region, palette),
            PluginNodeKind.TabularMetric => RenderTabularMetric(node, region, palette),
            PluginNodeKind.Icon => RenderIcon(node, region, palette),
            PluginNodeKind.ProgressBar => RenderProgressBar(node, region, palette),
            PluginNodeKind.Sparkline => RenderSparkline(node, region, palette),
            PluginNodeKind.Button => RenderButton(node, region, actionInvoker, palette),
            PluginNodeKind.Badge => RenderBadge(node, palette),
            PluginNodeKind.Divider => RenderDivider(palette),
            _ => RenderText(node, region, palette)
        };
    }

    private static Panel RenderContainer(
        PluginCardNode node,
        WidgetRegion region,
        Func<string, IReadOnlyDictionary<string, string>?, CancellationToken, ValueTask>? actionInvoker,
        NotchPalette palette)
    {
        Panel panel = node.Layout switch
        {
            PluginNodeLayout.Horizontal => new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center },
            PluginNodeLayout.Wrap => new WrapPanel { Orientation = Orientation.Horizontal },
            _ => new StackPanel { Orientation = Orientation.Vertical }
        };

        if (node.Children is not null)
        {
            for (int i = 0; i < node.Children.Count; i++)
            {
                FrameworkElement child = RenderNode(node.Children[i], region, actionInvoker, palette);
                if (i > 0)
                {
                    Thickness gap = node.Layout switch
                    {
                        PluginNodeLayout.Horizontal => new Thickness(8, 0, 0, 0),
                        PluginNodeLayout.Wrap => new Thickness(6, 4, 0, 0),
                        _ => new Thickness(0, 6, 0, 0)
                    };
                    child.Margin = CombineMargin(child.Margin, gap);
                }
                panel.Children.Add(child);
            }
        }

        return panel;
    }

    private static FrameworkElement RenderText(PluginCardNode node, WidgetRegion region, NotchPalette palette)
    {
        bool isCompact = region is WidgetRegion.LeftPill or WidgetRegion.RightPill;
        Brush foreground = ResolveAccentOrDefault(node.AccentHex, palette.TextPrimaryBrush);

        var primary = new TextBlock
        {
            Text = node.Text ?? string.Empty,
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = isCompact ? 12 : 13,
            FontWeight = isCompact ? FontWeights.Medium : FontWeights.Normal,
            Foreground = foreground,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (string.IsNullOrWhiteSpace(node.SecondaryText) || isCompact)
        {
            return primary;
        }

        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.Children.Add(primary);
        stack.Children.Add(new TextBlock
        {
            Text = node.SecondaryText,
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = 12,
            Foreground = palette.TextSecondaryBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 2, 0, 0)
        });
        return stack;
    }

    private static FrameworkElement RenderTabularMetric(PluginCardNode node, WidgetRegion region, NotchPalette palette)
    {
        bool isCompact = region is WidgetRegion.LeftPill or WidgetRegion.RightPill;
        Brush valueBrush = ResolveAccentOrDefault(node.AccentHex, palette.TextPrimaryBrush);

        var valueBlock = new TextBlock
        {
            Text = node.Text ?? "0",
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = isCompact ? 12 : 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = valueBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        Typography.SetNumeralAlignment(valueBlock, FontNumeralAlignment.Tabular);

        if (string.IsNullOrWhiteSpace(node.SecondaryText) || isCompact)
        {
            return valueBlock;
        }

        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.Children.Add(valueBlock);
        stack.Children.Add(new TextBlock
        {
            Text = node.SecondaryText,
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            Foreground = palette.TextSecondaryBrush,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        return stack;
    }

    private static TextBlock RenderIcon(PluginCardNode node, WidgetRegion region, NotchPalette palette)
    {
        bool isCompact = region is WidgetRegion.LeftPill or WidgetRegion.RightPill;
        return new TextBlock
        {
            Text = string.IsNullOrEmpty(node.IconGlyph) ? "\uE946" : node.IconGlyph,
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = isCompact ? 14 : 18,
            Foreground = ResolveAccentOrDefault(node.AccentHex, palette.AccentInteractiveBrush),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
    }

    private static FrameworkElement RenderProgressBar(PluginCardNode node, WidgetRegion region, NotchPalette palette)
    {
        double max = node.ProgressMax is > 0 ? node.ProgressMax.Value : 100.0;
        double current = Math.Clamp(node.ProgressValue ?? 0.0, 0.0, max);
        double ratio = max > 0 ? current / max : 0.0;

        bool isCompact = region is WidgetRegion.LeftPill or WidgetRegion.RightPill;
        double barHeight = isCompact ? 4.0 : 6.0;
        double corner = barHeight / 2.0;

        Brush fillBrush = ResolveAccentOrDefault(node.AccentHex, palette.AccentInteractiveBrush);
        Brush trackBrush = CreateFrozenBrush(
            palette.IsLightMode
                ? Color.FromArgb(0x26, 0x00, 0x00, 0x00)
                : Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF));

        var track = new Grid
        {
            Height = barHeight,
            MinWidth = isCompact ? 48 : 100,
            VerticalAlignment = VerticalAlignment.Center
        };

        track.Children.Add(new Border
        {
            Background = trackBrush,
            CornerRadius = new CornerRadius(corner)
        });

        var fillBar = new Border
        {
            Background = fillBrush,
            CornerRadius = new CornerRadius(corner),
            HorizontalAlignment = HorizontalAlignment.Left
        };

        track.SizeChanged += (_, args) =>
        {
            fillBar.Width = Math.Max(0.0, args.NewSize.Width * ratio);
        };
        track.Children.Add(fillBar);

        if (string.IsNullOrWhiteSpace(node.Text) || isCompact)
        {
            return track;
        }

        var wrapper = new StackPanel { Orientation = Orientation.Vertical };
        var labelRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        if (!string.IsNullOrWhiteSpace(node.SecondaryText))
        {
            var rightLabel = new TextBlock
            {
                Text = node.SecondaryText,
                FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
                FontSize = 11,
                Foreground = palette.TextSecondaryBrush
            };
            Typography.SetNumeralAlignment(rightLabel, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(rightLabel, Dock.Right);
            labelRow.Children.Add(rightLabel);
        }
        labelRow.Children.Add(new TextBlock
        {
            Text = node.Text,
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = 12,
            Foreground = palette.TextPrimaryBrush,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        wrapper.Children.Add(labelRow);
        wrapper.Children.Add(track);
        return wrapper;
    }

    private static Canvas RenderSparkline(PluginCardNode node, WidgetRegion region, NotchPalette palette)
    {
        bool isCompact = region is WidgetRegion.LeftPill or WidgetRegion.RightPill;
        double width = isCompact ? 42.0 : 120.0;
        double height = isCompact ? 14.0 : 24.0;
        Brush strokeBrush = ResolveAccentOrDefault(node.AccentHex, palette.AccentInteractiveBrush);

        var canvas = new Canvas
        {
            Width = width,
            Height = height,
            ClipToBounds = true,
            VerticalAlignment = VerticalAlignment.Center
        };

        IReadOnlyList<double>? points = node.SparklinePoints;
        if (points is null || points.Count < 2)
        {
            return canvas;
        }

        double min = double.MaxValue;
        double max = double.MinValue;
        for (int i = 0; i < points.Count; i++)
        {
            double p = points[i];
            if (p < min) min = p;
            if (p > max) max = p;
        }

        double range = Math.Max(1e-6, max - min);
        var linePoints = new PointCollection(points.Count);
        var areaPoints = new PointCollection(points.Count + 2)
        {
            new Point(0, height)
        };

        for (int i = 0; i < points.Count; i++)
        {
            double x = i / (double)(points.Count - 1) * width;
            double normalized = (points[i] - min) / range;
            double y = height - 2.0 - (normalized * (height - 4.0));
            var pt = new Point(x, y);
            linePoints.Add(pt);
            areaPoints.Add(pt);
        }
        areaPoints.Add(new Point(width, height));

        Color strokeColor = strokeBrush is SolidColorBrush scb ? scb.Color : palette.AccentInteractiveColor;
        var areaFill = new LinearGradientBrush(
            Color.FromArgb(0x40, strokeColor.R, strokeColor.G, strokeColor.B),
            Color.FromArgb(0x00, strokeColor.R, strokeColor.G, strokeColor.B),
            new Point(0.5, 0.0),
            new Point(0.5, 1.0));
        areaFill.Freeze();

        canvas.Children.Add(new Polygon
        {
            Points = areaPoints,
            Fill = areaFill
        });

        canvas.Children.Add(new Polyline
        {
            Points = linePoints,
            Stroke = strokeBrush,
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });

        return canvas;
    }

    private static Button RenderButton(
        PluginCardNode node,
        WidgetRegion region,
        Func<string, IReadOnlyDictionary<string, string>?, CancellationToken, ValueTask>? actionInvoker,
        NotchPalette palette)
    {
        bool isCompact = region is WidgetRegion.LeftPill or WidgetRegion.RightPill;
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (!string.IsNullOrEmpty(node.IconGlyph))
        {
            content.Children.Add(new TextBlock
            {
                Text = node.IconGlyph,
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = isCompact ? 12 : 14,
                Foreground = ResolveAccentOrDefault(node.AccentHex, palette.TextPrimaryBrush),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = string.IsNullOrEmpty(node.Text) ? new Thickness(0) : new Thickness(0, 0, 6, 0)
            });
        }

        if (!string.IsNullOrEmpty(node.Text))
        {
            content.Children.Add(new TextBlock
            {
                Text = node.Text,
                FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
                FontSize = isCompact ? 11 : 12,
                FontWeight = FontWeights.Medium,
                Foreground = palette.TextPrimaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        var button = new Button
        {
            Content = content,
            Background = palette.CardSurfaceBrush,
            Foreground = palette.TextPrimaryBrush,
            BorderBrush = palette.ControlBorderBrush,
            BorderThickness = new Thickness(0.75),
            Padding = isCompact ? new Thickness(6, 2, 6, 2) : new Thickness(10, 4, 10, 4),
            Cursor = System.Windows.Input.Cursors.Hand,
            Focusable = true
        };

        if (!string.IsNullOrWhiteSpace(node.Text ?? node.ActionId))
        {
            AutomationProperties.SetName(button, node.Text ?? node.ActionId!);
        }

        string? actionId = node.ActionId;
        if (!string.IsNullOrWhiteSpace(actionId) && actionInvoker is not null)
        {
            button.Click += async (_, _) =>
            {
                button.IsEnabled = false;
                try
                {
                    await actionInvoker(actionId, null, CancellationToken.None).ConfigureAwait(true);
                }
                catch
                {
                    // Fault-isolate third-party plugin actions so the notch UI never crashes.
                }
                finally
                {
                    button.IsEnabled = true;
                }
            };
        }

        return button;
    }

    private static Border RenderBadge(PluginCardNode node, NotchPalette palette)
    {
        Color accentColor = NotchDesignTokens.TryParseHexColor(node.AccentHex, out Color parsed)
            ? parsed
            : palette.AccentInteractiveColor;

        var background = CreateFrozenBrush(Color.FromArgb(0x2E, accentColor.R, accentColor.G, accentColor.B));
        var foreground = CreateFrozenBrush(accentColor);

        return new Border
        {
            Background = background,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6, 2, 6, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = node.Text ?? string.Empty,
                FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = foreground
            }
        };
    }

    private static Border RenderDivider(NotchPalette palette)
    {
        return new Border
        {
            Height = 1,
            Background = palette.ControlBorderBrush,
            Opacity = 0.45,
            Margin = new Thickness(0, 4, 0, 4),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
    }

    private static Brush ResolveAccentOrDefault(string? accentHex, Brush fallback)
    {
        if (NotchDesignTokens.TryParseHexColor(accentHex, out Color parsed))
        {
            return CreateFrozenBrush(parsed);
        }

        return fallback;
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Thickness CombineMargin(Thickness a, Thickness b)
    {
        return new Thickness(a.Left + b.Left, a.Top + b.Top, a.Right + b.Right, a.Bottom + b.Bottom);
    }
}
