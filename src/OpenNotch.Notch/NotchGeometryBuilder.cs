// SPDX-License-Identifier: MPL-2.0
using System.Windows;
using System.Windows.Media;
using OpenNotch.Core;
using OpenNotch.PluginSdk;
using OpenNotch.UI;

namespace OpenNotch.Notch;

/// <summary>
/// Builds frozen parametric WPF <see cref="StreamGeometry"/> silhouettes for all three anchor modes
/// (DockedNotch with concave G2-smoothed inverse shoulder fillets, FloatingPill, MinimalPill),
/// computes hairline physical-pixel stroke widths, and applies per-monitor proportional clamping.
/// </summary>
public static class NotchGeometryBuilder
{
    /// <summary>
    /// Extended cubic Bezier handle factor for silky liquid-droplet concave ears.
    /// </summary>
    private const double EarBezierFactor = 0.70;

    /// <summary>
    /// Superelliptical (G2 squircle) cubic Bezier handle factor (UI_UX_SPECIFICATION.md §2.3).
    /// </summary>
    private const double SquircleBezierFactor = 0.60;

    /// <summary>
    /// Threshold below which ExpandedPanel reflows into a single-column stacked layout.
    /// </summary>
    public const double SingleColumnThresholdDip = 440.0;

    public static double ComputeHairlineThickness(double scaleFactor)
    {
        return NotchDesignTokens.ComputeHairlineThickness(scaleFactor);
    }

    public static bool IsSingleColumnLayout(double expandedWidthDip)
    {
        return expandedWidthDip < SingleColumnThresholdDip;
    }

    /// <summary>
    /// Computes clamped canonical dimensions and corner radii for a target visual state on a specific monitor.
    /// </summary>
    public const double ExpandedBaseWidthDip = 604.0;
    public const double ExpandedBaseHeightDip = 316.0;

    public static NotchGeometrySnapshot ComputeTargetGeometry(
        NotchVisualState state,
        NotchAnchorMode anchorMode,
        MonitorDescriptor monitor,
        AppSettings settings,
        bool isMaximizedBrowserDetected = false,
        bool isLyricsExpanded = false,
        NotchPanelTab activeTab = NotchPanelTab.Media)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(settings);

        MonitorProfile? profile = settings.MonitorProfiles.TryGetValue(monitor.DeviceId, out MonitorProfile? found)
            ? found
            : null;

        NotchAnchorMode effectiveAnchor = profile?.AnchorMode ?? anchorMode;
        double scaleMultiplier = Math.Clamp(profile?.ScaleMultiplier ?? settings.ScaleMultiplier, 0.75, 1.35);
        double horizontalOffset = profile?.HorizontalOffsetDip ?? settings.HorizontalOffsetDip;
        double floatingTopMargin = Math.Clamp(profile?.FloatingTopMarginDip ?? settings.FloatingTopMarginDip, 0.0, 48.0);

        double logicalW = Math.Max(320.0, monitor.LogicalWidthDip);
        double logicalH = Math.Max(240.0, monitor.LogicalHeightDip);
        double dpiScale = Math.Max(1.0, monitor.ScaleFactor);

        // Tab-Safe defenses when a maximized browser is active on this monitor
        bool autoMinimalOverride = isMaximizedBrowserDetected &&
                                   settings.TabAvoidance == TabAvoidanceMode.AutoMinimal &&
                                   state is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact;

        if (isMaximizedBrowserDetected && settings.TabAvoidance == TabAvoidanceMode.SmartOffset && Math.Abs(horizontalOffset) < 1.0)
        {
            // Shift slightly right while keeping >= 180 dip safe margin from window caption buttons
            double safeRightShift = Math.Min(logicalW * 0.12, Math.Max(0.0, (logicalW * 0.5) - 260.0));
            horizontalOffset += safeRightShift;
        }

        double opacity = 1.0;
        if (isMaximizedBrowserDetected &&
            settings.TabAvoidance == TabAvoidanceMode.ClickThroughPassive &&
            state is NotchVisualState.IdleDocked or NotchVisualState.IdleActiveCompact)
        {
            opacity = 0.75;
        }

        if (state == NotchVisualState.HiddenFullscreen)
        {
            return new NotchGeometrySnapshot(
                WidthDip: 0.0,
                HeightDip: 0.0,
                TopMarginDip: 0.0,
                OuterCornerRadiusDip: 0.0,
                EarRadiusDip: 0.0,
                HorizontalOffsetDip: horizontalOffset,
                Opacity: 0.0,
                AnchorMode: effectiveAnchor);
        }

        bool isDocked = effectiveAnchor == NotchAnchorMode.DockedNotch;
        bool isMinimal = effectiveAnchor == NotchAnchorMode.MinimalPill;
        bool dockToTopEdge = isDocked || isMinimal;

        double targetW;
        double targetH;
        double topMargin;
        double outerRadius;
        double earRadius;

        switch (state)
        {
            case NotchVisualState.IdleDocked:
                if (autoMinimalOverride)
                {
                    targetW = 124.0;
                    targetH = 10.0;
                    topMargin = dockToTopEdge ? 0.0 : 4.0;
                    outerRadius = 5.0;
                    earRadius = dockToTopEdge ? 5.0 : 0.0;
                }
                else if (isMinimal)
                {
                    // Ultra-minimal top bar mode: sleek thin handle docked flush at top edge (zero bulky notch!)
                    targetW = 136.0;
                    targetH = 8.0;
                    topMargin = 0.0;
                    outerRadius = 4.0;
                    earRadius = 4.0;
                }
                else
                {
                    targetW = isDocked ? 164.0 : 156.0;
                    targetH = 28.0;
                    topMargin = isDocked ? 0.0 : floatingTopMargin;
                    outerRadius = 14.0;
                    earRadius = isDocked ? 10.0 : 0.0;
                }
                break;

            case NotchVisualState.IdleActiveCompact:
                if (autoMinimalOverride)
                {
                    targetW = 160.0;
                    targetH = 14.0;
                    topMargin = dockToTopEdge ? 0.0 : 4.0;
                    outerRadius = 7.0;
                    earRadius = dockToTopEdge ? 6.0 : 0.0;
                }
                else if (isMinimal)
                {
                    // Keep minimal top bar slim & unobtrusive even when media is playing until hovered/clicked
                    targetW = 156.0;
                    targetH = 10.0;
                    topMargin = 0.0;
                    outerRadius = 5.0;
                    earRadius = 5.0;
                }
                else
                {
                    targetW = isDocked ? 248.0 : 240.0;
                    targetH = 32.0;
                    topMargin = isDocked ? 0.0 : floatingTopMargin;
                    outerRadius = 16.0;
                    earRadius = isDocked ? 10.0 : 0.0;
                }
                break;

            case NotchVisualState.HudOverlay:
                targetW = dockToTopEdge ? 288.0 : 280.0;
                targetH = 44.0;
                topMargin = dockToTopEdge ? 0.0 : floatingTopMargin;
                outerRadius = 20.0;
                earRadius = dockToTopEdge ? 12.0 : 0.0;
                break;

            case NotchVisualState.HoverPreview:
                targetW = dockToTopEdge ? 436.0 : 428.0;
                targetH = 114.0;
                topMargin = dockToTopEdge ? 0.0 : floatingTopMargin;
                outerRadius = 22.0;
                earRadius = dockToTopEdge ? 13.0 : 0.0;
                break;

            case NotchVisualState.DragDropTarget:
                targetW = dockToTopEdge ? 420.0 : 412.0;
                targetH = 132.0;
                topMargin = dockToTopEdge ? 0.0 : floatingTopMargin;
                outerRadius = 24.0;
                earRadius = dockToTopEdge ? 14.0 : 0.0;
                break;

            case NotchVisualState.ExpandedPanel:
            case NotchVisualState.PinnedExpanded:
                // Unified, constant expanded canvas across ALL 8 pages (and Lumen overlay) so switching
                // tabs never causes jarring height/width jumps or clips content. Inner content scales
                // proportionally via LayoutTransform so 0.75x..1.35x and any DPI render cleanly.
                targetW = ExpandedBaseWidthDip;
                targetH = ExpandedBaseHeightDip;
                topMargin = dockToTopEdge ? 0.0 : floatingTopMargin;
                outerRadius = 26.0;
                earRadius = dockToTopEdge ? 15.0 : 0.0;
                break;

            default:
                targetW = 164.0;
                targetH = 28.0;
                topMargin = 0.0;
                outerRadius = 14.0;
                earRadius = 10.0;
                break;
        }

        // Apply user scale multiplier
        targetW *= scaleMultiplier;
        targetH *= scaleMultiplier;
        outerRadius *= scaleMultiplier;
        earRadius *= scaleMultiplier;

        // Per-monitor proportional clamping (UI_UX_SPECIFICATION.md §7.1)
        if (state is NotchVisualState.ExpandedPanel or NotchVisualState.PinnedExpanded)
        {
            double maxW = logicalW * 0.70;
            double maxH = logicalH * 0.56;
            double minSafeW = Math.Min(360.0, logicalW * 0.90);
            targetW = Math.Clamp(targetW, minSafeW, Math.Max(minSafeW, maxW));
            targetH = Math.Min(targetH, Math.Max(200.0, maxH));
        }
        else if (state is NotchVisualState.IdleActiveCompact or NotchVisualState.IdleDocked)
        {
            targetW = Math.Min(targetW, logicalW * 0.28);
        }
        else
        {
            targetW = Math.Min(targetW, logicalW * 0.58);
            targetH = Math.Min(targetH, logicalH * 0.42);
        }

        // Clamp horizontal offset so the notch never invades the right-most 180 dip Snap Layouts / caption button zone
        double halfBody = (targetW / 2.0) + earRadius;
        double maxLeftOffset = -Math.Max(0.0, (logicalW / 2.0) - halfBody - 16.0);
        double maxRightOffset = Math.Max(0.0, (logicalW / 2.0) - halfBody - 180.0);
        if (maxRightOffset < maxLeftOffset)
        {
            horizontalOffset = 0.0;
        }
        else
        {
            horizontalOffset = Math.Clamp(horizontalOffset, maxLeftOffset, maxRightOffset);
        }

        // Align dimensions to physical pixel grid for crisp fractional DPI (125%, 150%, 175%)
        targetW = NotchDesignTokens.AlignToPhysicalPixel(targetW, dpiScale);
        targetH = NotchDesignTokens.AlignToPhysicalPixel(targetH, dpiScale);
        topMargin = NotchDesignTokens.AlignToPhysicalPixel(topMargin, dpiScale);
        outerRadius = Math.Min(outerRadius, Math.Min(targetW * 0.5, targetH * 0.5));
        earRadius = Math.Min(earRadius, targetH * 0.55);

        return new NotchGeometrySnapshot(
            WidthDip: targetW,
            HeightDip: targetH,
            TopMarginDip: topMargin,
            OuterCornerRadiusDip: outerRadius,
            EarRadiusDip: earRadius,
            HorizontalOffsetDip: NotchDesignTokens.AlignToPhysicalPixel(horizontalOffset, dpiScale),
            Opacity: opacity,
            AnchorMode: effectiveAnchor);
    }

    /// <summary>
    /// Builds a frozen <see cref="StreamGeometry"/> for the notch silhouette centered around <paramref name="centerX"/>
    /// with top edge at <paramref name="topY"/>.
    /// </summary>
    public static StreamGeometry BuildBodyGeometry(
        double centerX,
        double topY,
        double bodyWidth,
        double height,
        double outerRadius,
        double earRadius,
        NotchAnchorMode anchorMode)
    {
        var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
        if (bodyWidth <= 1.0 || height <= 1.0)
        {
            geometry.Freeze();
            return geometry;
        }

        bool useConcaveEars = (anchorMode == NotchAnchorMode.DockedNotch || (anchorMode == NotchAnchorMode.MinimalPill && topY <= 0.5))
                              && earRadius > 0.5;

        double halfW = bodyWidth * 0.5;
        double left = centerX - halfW;
        double right = centerX + halfW;
        double bottom = topY + height;

        using (StreamGeometryContext ctx = geometry.Open())
        {
            if (useConcaveEars)
            {
                double rEar = Math.Clamp(earRadius, 1.0, Math.Min(height * 0.55, 24.0));
                double rBot = Math.Clamp(outerRadius, 2.0, Math.Min(halfW, Math.Max(2.0, height - rEar)));
                double earHandle = rEar * EarBezierFactor;

                // G2-smoothed squircle lead-in along bottom & vertical sides
                double maxVertLead = Math.Max(0.0, (height - rEar - rBot) * 0.35);
                double maxHorizLead = Math.Max(0.0, (halfW - rBot) * 0.35);
                double leadV = Math.Min(rBot * 0.22, maxVertLead);
                double leadH = Math.Min(rBot * 0.22, maxHorizLead);
                double sqHandle = rBot * SquircleBezierFactor;

                // Start at top-left outer ear tangent point on y = topY
                ctx.BeginFigure(new Point(left - rEar, topY), isFilled: true, isClosed: true);

                // Left concave inverse shoulder fillet: (left - rEar, topY) -> (left, topY + rEar)
                ctx.BezierTo(
                    new Point(left - rEar + earHandle, topY),
                    new Point(left, topY + rEar - earHandle),
                    new Point(left, topY + rEar),
                    isStroked: true,
                    isSmoothJoin: true);

                // Left vertical edge down to bottom-left squircle entry
                ctx.LineTo(new Point(left, bottom - rBot - leadV), isStroked: true, isSmoothJoin: true);

                // Bottom-left G2 squircle corner
                ctx.BezierTo(
                    new Point(left, bottom - rBot + sqHandle),
                    new Point(left + rBot - sqHandle, bottom),
                    new Point(left + rBot + leadH, bottom),
                    isStroked: true,
                    isSmoothJoin: true);

                // Bottom horizontal edge
                ctx.LineTo(new Point(right - rBot - leadH, bottom), isStroked: true, isSmoothJoin: true);

                // Bottom-right G2 squircle corner
                ctx.BezierTo(
                    new Point(right - rBot + sqHandle, bottom),
                    new Point(right, bottom - rBot + sqHandle),
                    new Point(right, bottom - rBot - leadV),
                    isStroked: true,
                    isSmoothJoin: true);

                // Right vertical edge up to right ear base
                ctx.LineTo(new Point(right, topY + rEar), isStroked: true, isSmoothJoin: true);

                // Right concave inverse shoulder fillet: (right, topY + rEar) -> (right + rEar, topY)
                ctx.BezierTo(
                    new Point(right, topY + rEar - earHandle),
                    new Point(right + rEar - earHandle, topY),
                    new Point(right + rEar, topY),
                    isStroked: true,
                    isSmoothJoin: true);

                // Top edge along screen bezel (unstroked for hairline purity)
                ctx.LineTo(new Point(left - rEar, topY), isStroked: false, isSmoothJoin: false);
            }
            else
            {
                // FloatingPill / MinimalPill (floating): continuous 4-corner G2 squircle capsule
                double r = Math.Clamp(outerRadius, 2.0, Math.Min(halfW, height * 0.5));
                double leadH = Math.Min(r * 0.22, Math.Max(0.0, (halfW - r) * 0.35));
                double leadV = Math.Min(r * 0.22, Math.Max(0.0, ((height * 0.5) - r) * 0.35));
                double sqHandle = r * SquircleBezierFactor;

                ctx.BeginFigure(new Point(left + r + leadH, topY), isFilled: true, isClosed: true);

                // Top edge
                ctx.LineTo(new Point(right - r - leadH, topY), isStroked: true, isSmoothJoin: true);

                // Top-right corner
                ctx.BezierTo(
                    new Point(right - r + sqHandle, topY),
                    new Point(right, topY + r - sqHandle),
                    new Point(right, topY + r + leadV),
                    isStroked: true,
                    isSmoothJoin: true);

                // Right edge
                ctx.LineTo(new Point(right, bottom - r - leadV), isStroked: true, isSmoothJoin: true);

                // Bottom-right corner
                ctx.BezierTo(
                    new Point(right, bottom - r + sqHandle),
                    new Point(right - r + sqHandle, bottom),
                    new Point(right - r - leadH, bottom),
                    isStroked: true,
                    isSmoothJoin: true);

                // Bottom edge
                ctx.LineTo(new Point(left + r + leadH, bottom), isStroked: true, isSmoothJoin: true);

                // Bottom-left corner
                ctx.BezierTo(
                    new Point(left + r - sqHandle, bottom),
                    new Point(left, bottom - r + sqHandle),
                    new Point(left, bottom - r - leadV),
                    isStroked: true,
                    isSmoothJoin: true);

                // Left edge
                ctx.LineTo(new Point(left, topY + r + leadV), isStroked: true, isSmoothJoin: true);

                // Top-left corner
                ctx.BezierTo(
                    new Point(left, topY + r - sqHandle),
                    new Point(left + r - sqHandle, topY),
                    new Point(left + r + leadH, topY),
                    isStroked: true,
                    isSmoothJoin: true);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    /// <summary>
    /// Builds a frozen bottom-edge progress arc geometry for the configurable Status Ring (UI_UX_SPECIFICATION.md §3.3).
    /// </summary>
    public static StreamGeometry BuildStatusRingArc(
        double centerX,
        double topY,
        double bodyWidth,
        double height,
        double outerRadius,
        double normalizedProgress)
    {
        var geometry = new StreamGeometry();
        double progress = Math.Clamp(normalizedProgress, 0.0, 1.0);
        if (bodyWidth <= 12.0 || height <= 8.0 || progress <= 0.001)
        {
            geometry.Freeze();
            return geometry;
        }

        double inset = 1.0;
        double y = topY + height - inset;
        double span = Math.Max(8.0, bodyWidth - (Math.Min(outerRadius, bodyWidth * 0.35) * 1.4));
        double activeSpan = span * progress;
        double startX = centerX - (span * 0.5);
        double endX = startX + activeSpan;

        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(startX, y), isFilled: false, isClosed: false);
            ctx.LineTo(new Point(endX, y), isStroked: true, isSmoothJoin: true);
        }

        geometry.Freeze();
        return geometry;
    }
}
