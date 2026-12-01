using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using SpinGCS.Spc;

namespace SpinGCS.App.Controls;

public class RangeChartControl : FrameworkElement
{
    public static readonly DependencyProperty XBarDataProperty =
        DependencyProperty.Register(
            nameof(XBarData),
            typeof(XBarRChartData),
            typeof(RangeChartControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IMrDataProperty =
        DependencyProperty.Register(
            nameof(IMrData),
            typeof(IMrChartData),
            typeof(RangeChartControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(
            nameof(Title),
            typeof(string),
            typeof(RangeChartControl),
            new FrameworkPropertyMetadata("R (Range) Chart", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitsProperty =
        DependencyProperty.Register(
            nameof(Units),
            typeof(string),
            typeof(RangeChartControl),
            new FrameworkPropertyMetadata("mm", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DecimalPlacesProperty =
        DependencyProperty.Register(
            nameof(DecimalPlaces),
            typeof(int),
            typeof(RangeChartControl),
            new FrameworkPropertyMetadata(3, FrameworkPropertyMetadataOptions.AffectsRender));

    public XBarRChartData? XBarData
    {
        get => (XBarRChartData?)GetValue(XBarDataProperty);
        set => SetValue(XBarDataProperty, value);
    }

    public IMrChartData? IMrData
    {
        get => (IMrChartData?)GetValue(IMrDataProperty);
        set => SetValue(IMrDataProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Units
    {
        get => (string)GetValue(UnitsProperty);
        set => SetValue(UnitsProperty, value);
    }

    public int DecimalPlaces
    {
        get => (int)GetValue(DecimalPlacesProperty);
        set => SetValue(DecimalPlacesProperty, value);
    }

    private static readonly Typeface DefaultTypeface = new("Segoe UI");
    private static readonly Typeface BoldTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface MonoTypeface = new("Consolas");
    private static readonly Typeface MonoBoldTypeface = new(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private static readonly SolidColorBrush BgBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(250, 250, 250)));
    private static readonly Pen BorderPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(224, 224, 224)), 1.0));
    private static readonly SolidColorBrush PlotBgBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(255, 255, 255)));
    private static readonly Pen PlotBorderPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(200, 200, 200)), 1.0));
    private static readonly Pen UclPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(229, 57, 53)), 2.0) { DashStyle = new DashStyle(new double[] { 4, 2 }, 0) });
    private static readonly Pen ClPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(46, 125, 50)), 2.0));
    private static readonly Pen LinePen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(0, 137, 123)), 2.0));
    private static readonly SolidColorBrush NodeBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(0, 137, 123)));
    private static readonly Pen NodeBorderPen = FreezePen(new Pen(Brushes.White, 1.5));
    private static readonly SolidColorBrush TextDarkBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(33, 33, 33)));
    private static readonly SolidColorBrush TextUclBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(198, 40, 40)));
    private static readonly SolidColorBrush TextClBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(46, 125, 50)));

    private static SolidColorBrush FreezeBrush(SolidColorBrush b) { b.Freeze(); return b; }
    private static Pen FreezePen(Pen p) { p.Freeze(); return p; }

    private readonly List<(Point ScreenPos, int Index, double Value)> _cachedPoints = new();
    private int _hoveredIndex = -1;
    private double _lastLeftMargin;
    private double _lastTopMargin;
    private double _lastPlotW;
    private double _lastPlotH;

    public RangeChartControl()
    {
        ClipToBounds = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point mousePos = e.GetPosition(this);
        UpdateHover(mousePos);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoveredIndex != -1)
        {
            _hoveredIndex = -1;
            InvalidateVisual();
        }
    }

    private void UpdateHover(Point mousePos)
    {
        if (_cachedPoints.Count == 0)
        {
            if (_hoveredIndex != -1)
            {
                _hoveredIndex = -1;
                InvalidateVisual();
            }
            return;
        }

        bool insidePlot = mousePos.X >= _lastLeftMargin - 6 &&
                          mousePos.X <= _lastLeftMargin + _lastPlotW + 6 &&
                          mousePos.Y >= _lastTopMargin - 6 &&
                          mousePos.Y <= _lastTopMargin + _lastPlotH + 6;

        int newIdx = -1;
        if (insidePlot)
        {
            double minDx = double.MaxValue;
            for (int i = 0; i < _cachedPoints.Count; i++)
            {
                double dx = Math.Abs(mousePos.X - _cachedPoints[i].ScreenPos.X);
                if (dx < minDx)
                {
                    minDx = dx;
                    newIdx = _cachedPoints[i].Index;
                }
            }
        }

        if (newIdx != _hoveredIndex)
        {
            _hoveredIndex = newIdx;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 80 || h < 60) return;

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Background
        drawingContext.DrawRoundedRectangle(BgBrush, BorderPen, new Rect(0, 0, w, h), 4, 4);

        // Determine points and limits
        IReadOnlyList<double> points;
        double rucl;
        double rbar;
        double rlcl;
        string chartSubtitle;

        if (XBarData != null && XBarData.SubgroupRanges.Count > 0)
        {
            points = XBarData.SubgroupRanges;
            rucl = XBarData.RUcl;
            rbar = XBarData.RBar;
            rlcl = XBarData.RLcl;
            chartSubtitle = $"R (Subgroup Ranges, n={points.Count})";
        }
        else if (IMrData != null && IMrData.MovingRanges.Count > 0)
        {
            points = IMrData.MovingRanges;
            rucl = IMrData.MrUcl;
            rbar = IMrData.MrBar;
            rlcl = IMrData.MrLcl;
            chartSubtitle = $"MR (Moving Range, n={points.Count})";
        }
        else
        {
            _cachedPoints.Clear();
            _hoveredIndex = -1;
            DrawEmptyState(drawingContext, w, h, dpi, Title);
            return;
        }

        double leftMargin = 65.0;
        double rightMargin = 110.0;
        double topMargin = 32.0;
        double bottomMargin = 32.0;

        double plotW = Math.Max(20, w - leftMargin - rightMargin);
        double plotH = Math.Max(20, h - topMargin - bottomMargin);

        _lastLeftMargin = leftMargin;
        _lastTopMargin = topMargin;
        _lastPlotW = plotW;
        _lastPlotH = plotH;
        _cachedPoints.Clear();

        double minY = Math.Min(0.0, rlcl);
        double maxY = Math.Max(rucl * 1.15, points.Max() * 1.15);
        if (maxY <= minY) maxY = minY + 0.01;
        double range = maxY - minY;

        double MapY(double val) => topMargin + plotH - ((val - minY) / range * plotH);
        double MapX(int index, int count) => leftMargin + (count <= 1 ? plotW / 2.0 : ((double)index / (count - 1)) * plotW);

        // Plot Area Background
        drawingContext.DrawRectangle(PlotBgBrush, PlotBorderPen, new Rect(leftMargin, topMargin, plotW, plotH));

        // Title
        var titleText = new FormattedText(
            $"{Title} - {chartSubtitle}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            BoldTypeface,
            12.0,
            TextDarkBrush,
            dpi);
        drawingContext.DrawText(titleText, new Point(leftMargin, 8));

        string numFmt = $"F{Math.Clamp(DecimalPlaces, 2, 5)}";

        // Draw Limits: RUCL, RBar, RLCL
        // 1. RUCL
        double ruclY = MapY(rucl);
        drawingContext.DrawLine(UclPen, new Point(leftMargin, ruclY), new Point(leftMargin + plotW, ruclY));

        var uclLabel = new FormattedText(
            $"UCL_R: {rucl.ToString(numFmt, CultureInfo.InvariantCulture)}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MonoTypeface,
            9.5,
            TextUclBrush,
            dpi);
        drawingContext.DrawText(uclLabel, new Point(leftMargin + plotW + 6, ruclY - 6));

        // 2. R-Bar
        double rbarY = MapY(rbar);
        drawingContext.DrawLine(ClPen, new Point(leftMargin, rbarY), new Point(leftMargin + plotW, rbarY));

        var rbarLabel = new FormattedText(
            $"R̄:     {rbar.ToString(numFmt, CultureInfo.InvariantCulture)}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MonoTypeface,
            9.5,
            TextClBrush,
            dpi);
        drawingContext.DrawText(rbarLabel, new Point(leftMargin + plotW + 6, rbarY - 6));

        // 3. RLCL (if > 0)
        if (rlcl > 0)
        {
            double rlclY = MapY(rlcl);
            drawingContext.DrawLine(UclPen, new Point(leftMargin, rlclY), new Point(leftMargin + plotW, rlclY));

            var lclLabel = new FormattedText(
                $"LCL_R: {rlcl.ToString(numFmt, CultureInfo.InvariantCulture)}",
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                MonoTypeface,
                9.5,
                TextUclBrush,
                dpi);
            drawingContext.DrawText(lclLabel, new Point(leftMargin + plotW + 6, rlclY - 6));
        }

        // Draw Connected Polyline
        Point? prevPoint = null;
        for (int i = 0; i < points.Count; i++)
        {
            double px = MapX(i, points.Count);
            double py = MapY(points[i]);
            var curPoint = new Point(px, py);

            if (prevPoint.HasValue)
            {
                drawingContext.DrawLine(LinePen, prevPoint.Value, curPoint);
            }
            prevPoint = curPoint;
        }

        // Draw Nodes
        for (int i = 0; i < points.Count; i++)
        {
            double px = MapX(i, points.Count);
            double py = MapY(points[i]);
            _cachedPoints.Add((new Point(px, py), i, points[i]));
            drawingContext.DrawEllipse(NodeBrush, NodeBorderPen, new Point(px, py), 4.0, 4.0);

            // X-Axis Subgroup Number Labels
            int stepInterval = Math.Max(1, points.Count / 15);
            if (i % stepInterval == 0 || i == points.Count - 1)
            {
                var xLabel = new FormattedText(
                    (i + 1).ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    DefaultTypeface,
                    9.0,
                    new SolidColorBrush(Color.FromRgb(100, 100, 100)),
                    dpi);
                drawingContext.DrawText(xLabel, new Point(px - (xLabel.Width / 2.0), topMargin + plotH + 5));

                drawingContext.DrawLine(PlotBorderPen, new Point(px, topMargin + plotH), new Point(px, topMargin + plotH + 3));
            }
        }

        // ---------------------------------------------------------
        // Draw Interactive Hover Overlay (Exact Value Tooltip)
        // ---------------------------------------------------------
        if (_hoveredIndex >= 0 && _hoveredIndex < points.Count)
        {
            int idx = _hoveredIndex;
            double hx = MapX(idx, points.Count);
            double hy = MapY(points[idx]);
            double val = points[idx];
            bool isViol = val > rucl;

            // 1. Vertical Guideline (Tracking Crosshair)
            var guidePen = new Pen(new SolidColorBrush(Color.FromArgb(120, 0, 137, 123)), 1.2)
            {
                DashStyle = new DashStyle(new double[] { 3, 3 }, 0)
            };
            guidePen.Freeze();
            drawingContext.DrawLine(guidePen, new Point(hx, topMargin), new Point(hx, topMargin + plotH));

            // 2. Highlight Halo on Hovered Data Node
            var haloBrush = new SolidColorBrush(isViol ? Color.FromArgb(70, 229, 57, 53) : Color.FromArgb(70, 0, 137, 123));
            haloBrush.Freeze();
            var haloPen = new Pen(isViol ? new SolidColorBrush(Color.FromRgb(229, 57, 53)) : new SolidColorBrush(Color.FromRgb(0, 137, 123)), 2.5);
            haloPen.Freeze();
            drawingContext.DrawEllipse(haloBrush, haloPen, new Point(hx, hy), 9.0, 9.0);
            drawingContext.DrawEllipse(Brushes.White, new Pen(haloPen.Brush, 2.5), new Point(hx, hy), 4.5, 4.5);

            // 3. Tooltip Card Content
            string pointLabel = (XBarData != null) ? $"Subgroup #{idx + 1}" : $"Point #{idx + 1}";
            string valString = $"Range: {val.ToString(numFmt, CultureInfo.InvariantCulture)} {Units}";
            double deltaRbar = val - rbar;
            string deltaString = $"Δ from R̄: {(deltaRbar >= 0 ? "+" : "")}{deltaRbar.ToString(numFmt, CultureInfo.InvariantCulture)} {Units}";

            string statusText = isViol
                ? "⚠ EXCEEDS RANGE LIMIT (UCL_R)"
                : "✔ Within Dispersion Limits";

            var headerFormatted = new FormattedText(
                pointLabel,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                BoldTypeface,
                11.0,
                new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                dpi);

            var valFormatted = new FormattedText(
                valString,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                MonoBoldTypeface,
                12.5,
                isViol ? new SolidColorBrush(Color.FromRgb(248, 113, 113)) : new SolidColorBrush(Color.FromRgb(45, 212, 191)),
                dpi);

            var deltaFormatted = new FormattedText(
                deltaString,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                MonoTypeface,
                9.5,
                new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                dpi);

            var statusFormatted = new FormattedText(
                statusText,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                BoldTypeface,
                9.5,
                isViol ? new SolidColorBrush(Color.FromRgb(239, 68, 68)) : new SolidColorBrush(Color.FromRgb(74, 222, 128)),
                dpi);

            double cardPadding = 10.0;
            double contentW = Math.Max(headerFormatted.Width, Math.Max(valFormatted.Width, Math.Max(deltaFormatted.Width, statusFormatted.Width)));
            double cardW = contentW + (cardPadding * 2) + 12;
            double cardH = headerFormatted.Height + valFormatted.Height + deltaFormatted.Height + statusFormatted.Height + (cardPadding * 2) + 8;

            // Positioning: flip horizontally if close to right edge
            double cardX = (hx + 14 + cardW <= leftMargin + plotW + 15) ? (hx + 14) : (hx - 14 - cardW);
            double cardY = Math.Clamp(hy - (cardH / 2.0), topMargin + 4, topMargin + plotH - cardH - 4);

            var cardRect = new Rect(cardX, cardY, cardW, cardH);

            // Card Shadow
            var shadowBrush = new SolidColorBrush(Color.FromArgb(45, 0, 0, 0));
            shadowBrush.Freeze();
            drawingContext.DrawRoundedRectangle(shadowBrush, null, new Rect(cardX + 2, cardY + 2, cardW, cardH), 5, 5);

            // Card Background & Border
            var cardBg = new SolidColorBrush(Color.FromRgb(30, 41, 59)); // Slate-800
            cardBg.Freeze();
            var cardBorder = new Pen(new SolidColorBrush(isViol ? Color.FromRgb(239, 68, 68) : Color.FromRgb(45, 212, 191)), 1.2);
            cardBorder.Freeze();
            drawingContext.DrawRoundedRectangle(cardBg, cardBorder, cardRect, 5, 5);

            // Draw Texts
            double textY = cardY + cardPadding;
            drawingContext.DrawText(headerFormatted, new Point(cardX + cardPadding, textY));
            textY += headerFormatted.Height + 2;

            drawingContext.DrawText(valFormatted, new Point(cardX + cardPadding, textY));
            textY += valFormatted.Height + 2;

            drawingContext.DrawText(deltaFormatted, new Point(cardX + cardPadding, textY));
            textY += deltaFormatted.Height + 4;

            drawingContext.DrawText(statusFormatted, new Point(cardX + cardPadding, textY));
        }
    }

    private static void DrawEmptyState(DrawingContext drawingContext, double w, double h, double dpi, string chartTitle)
    {
        var text = new FormattedText(
            $"{chartTitle}\nNo range / dispersion samples recorded yet.\nCapture live measurements on the Measure screen to view Range chart.",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            DefaultTypeface,
            12.0,
            new SolidColorBrush(Color.FromRgb(120, 120, 120)),
            dpi)
        {
            TextAlignment = TextAlignment.Center
        };
        drawingContext.DrawText(text, new Point((w - text.Width) / 2.0, (h - text.Height) / 2.0));
    }
}
