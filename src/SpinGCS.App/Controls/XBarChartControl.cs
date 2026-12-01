using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using SpinGCS.Spc;

namespace SpinGCS.App.Controls;

public class XBarChartControl : FrameworkElement
{
    public static readonly DependencyProperty XBarDataProperty =
        DependencyProperty.Register(
            nameof(XBarData),
            typeof(XBarRChartData),
            typeof(XBarChartControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IMrDataProperty =
        DependencyProperty.Register(
            nameof(IMrData),
            typeof(IMrChartData),
            typeof(XBarChartControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty NominalProperty =
        DependencyProperty.Register(
            nameof(Nominal),
            typeof(double),
            typeof(XBarChartControl),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UslProperty =
        DependencyProperty.Register(
            nameof(Usl),
            typeof(double),
            typeof(XBarChartControl),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LslProperty =
        DependencyProperty.Register(
            nameof(Lsl),
            typeof(double),
            typeof(XBarChartControl),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(
            nameof(Title),
            typeof(string),
            typeof(XBarChartControl),
            new FrameworkPropertyMetadata("X̄ Control Chart", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitsProperty =
        DependencyProperty.Register(
            nameof(Units),
            typeof(string),
            typeof(XBarChartControl),
            new FrameworkPropertyMetadata("mm", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DecimalPlacesProperty =
        DependencyProperty.Register(
            nameof(DecimalPlaces),
            typeof(int),
            typeof(XBarChartControl),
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

    public double Nominal
    {
        get => (double)GetValue(NominalProperty);
        set => SetValue(NominalProperty, value);
    }

    public double Usl
    {
        get => (double)GetValue(UslProperty);
        set => SetValue(UslProperty, value);
    }

    public double Lsl
    {
        get => (double)GetValue(LslProperty);
        set => SetValue(LslProperty, value);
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
    private static readonly Pen SpecPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(30, 136, 229)), 1.5) { DashStyle = new DashStyle(new double[] { 6, 3 }, 0) });
    private static readonly Pen UclPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(229, 57, 53)), 2.0) { DashStyle = new DashStyle(new double[] { 4, 2 }, 0) });
    private static readonly Pen ClPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(46, 125, 50)), 2.0));
    private static readonly Pen LinePen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(25, 118, 210)), 2.0));
    private static readonly SolidColorBrush NormalNodeBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(25, 118, 210)));
    private static readonly SolidColorBrush ViolationNodeBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(229, 57, 53)));
    private static readonly Pen ViolationHaloPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(229, 57, 53)), 2.0));
    private static readonly Pen NodeBorderPen = FreezePen(new Pen(Brushes.White, 1.5));
    private static readonly SolidColorBrush TextDarkBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(33, 33, 33)));
    private static readonly SolidColorBrush TextMutedBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(100, 100, 100)));
    private static readonly SolidColorBrush TextSpecBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(21, 101, 192)));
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

    public XBarChartControl()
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

        // Determine data points and limits
        IReadOnlyList<double> points;
        double ucl;
        double cl;
        double lcl;
        IReadOnlyList<RunRuleViolation> violations;
        string chartSubtitle;

        if (XBarData != null && XBarData.SubgroupMeans.Count > 0)
        {
            points = XBarData.SubgroupMeans;
            ucl = XBarData.XBarUcl;
            cl = XBarData.XDoubleBar;
            lcl = XBarData.XBarLcl;
            violations = XBarData.Violations;
            chartSubtitle = $"X̄ (Subgroup Means, n={points.Count})";
        }
        else if (IMrData != null && IMrData.Individuals.Count > 0)
        {
            points = IMrData.Individuals;
            ucl = IMrData.IndividualUcl;
            cl = IMrData.Mean;
            lcl = IMrData.IndividualLcl;
            violations = IMrData.Violations;
            chartSubtitle = $"Individuals (I-Chart, n={points.Count})";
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

        // Single-pass range calculation with padding
        double minPt = double.MaxValue;
        double maxPt = double.MinValue;
        for (int i = 0; i < points.Count; i++)
        {
            double v = points[i];
            if (v < minPt) minPt = v;
            if (v > maxPt) maxPt = v;
        }
        if (minPt == double.MaxValue) { minPt = 0; maxPt = 0; }
        double minY = Math.Min(lcl, minPt);
        double maxY = Math.Max(ucl, maxPt);

        if (Usl > Lsl)
        {
            minY = Math.Min(minY, Lsl);
            maxY = Math.Max(maxY, Usl);
        }

        double range = maxY - minY;
        if (range < 1e-7) range = 0.01;
        minY -= range * 0.08;
        maxY += range * 0.08;
        range = maxY - minY;

        double MapY(double val) => topMargin + plotH - ((val - minY) / range * plotH);
        double MapX(int index, int count) => leftMargin + (count <= 1 ? plotW / 2.0 : ((double)index / (count - 1)) * plotW);

        // Plot Area Background
        drawingContext.DrawRectangle(PlotBgBrush, PlotBorderPen, new Rect(leftMargin, topMargin, plotW, plotH));

        // Draw Title & Subtitle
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

        // Draw Specification Limits (USL & LSL) if configured
        if (Usl > Lsl)
        {
            double uslY = MapY(Usl);
            if (uslY >= topMargin - 10 && uslY <= topMargin + plotH + 10)
            {
                drawingContext.DrawLine(SpecPen, new Point(leftMargin, uslY), new Point(leftMargin + plotW, uslY));

                var uslLabel = new FormattedText(
                    $"USL: {Usl.ToString(numFmt, CultureInfo.InvariantCulture)}",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    MonoTypeface,
                    9.5,
                    TextSpecBrush,
                    dpi);
                drawingContext.DrawText(uslLabel, new Point(leftMargin + plotW + 6, uslY - 6));
            }

            double lslY = MapY(Lsl);
            if (lslY >= topMargin - 10 && lslY <= topMargin + plotH + 10)
            {
                drawingContext.DrawLine(SpecPen, new Point(leftMargin, lslY), new Point(leftMargin + plotW, lslY));

                var lslLabel = new FormattedText(
                    $"LSL: {Lsl.ToString(numFmt, CultureInfo.InvariantCulture)}",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    MonoTypeface,
                    9.5,
                    TextSpecBrush,
                    dpi);
                drawingContext.DrawText(lslLabel, new Point(leftMargin + plotW + 6, lslY - 6));
            }
        }

        // Draw Control Limits: UCL, CL, LCL
        // 1. UCL
        double uclY = MapY(ucl);
        drawingContext.DrawLine(UclPen, new Point(leftMargin, uclY), new Point(leftMargin + plotW, uclY));

        var uclLabel = new FormattedText(
            $"UCL: {ucl.ToString(numFmt, CultureInfo.InvariantCulture)}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MonoTypeface,
            9.5,
            TextUclBrush,
            dpi);
        drawingContext.DrawText(uclLabel, new Point(leftMargin + plotW + 6, uclY - 6));

        // 2. Center Line (CL)
        double clY = MapY(cl);
        drawingContext.DrawLine(ClPen, new Point(leftMargin, clY), new Point(leftMargin + plotW, clY));

        var clLabel = new FormattedText(
            $"CL:  {cl.ToString(numFmt, CultureInfo.InvariantCulture)}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MonoTypeface,
            9.5,
            TextClBrush,
            dpi);
        drawingContext.DrawText(clLabel, new Point(leftMargin + plotW + 6, clY - 6));

        // 3. LCL
        double lclY = MapY(lcl);
        drawingContext.DrawLine(UclPen, new Point(leftMargin, lclY), new Point(leftMargin + plotW, lclY));

        var lclLabel = new FormattedText(
            $"LCL: {lcl.ToString(numFmt, CultureInfo.InvariantCulture)}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MonoTypeface,
            9.5,
            TextUclBrush,
            dpi);
        drawingContext.DrawText(lclLabel, new Point(leftMargin + plotW + 6, lclY - 6));

        // Map Violation Indices
        var violationIndices = new HashSet<int>();
        foreach (var v in violations)
        {
            violationIndices.Add(v.PointIndex);
        }

        // Draw Connected Data Polyline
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

        // Draw Data Point Nodes
        for (int i = 0; i < points.Count; i++)
        {
            double px = MapX(i, points.Count);
            double py = MapY(points[i]);
            _cachedPoints.Add((new Point(px, py), i, points[i]));
            bool isViolation = violationIndices.Contains(i);

            if (isViolation)
            {
                drawingContext.DrawEllipse(Brushes.Transparent, ViolationHaloPen, new Point(px, py), 7.5, 7.5);
                drawingContext.DrawEllipse(ViolationNodeBrush, NodeBorderPen, new Point(px, py), 4.5, 4.5);

                var alertText = new FormattedText(
                    "!",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    BoldTypeface,
                    9.0,
                    Brushes.Red,
                    dpi);
                drawingContext.DrawText(alertText, new Point(px - 2.5, py - 18));
            }
            else
            {
                drawingContext.DrawEllipse(NormalNodeBrush, NodeBorderPen, new Point(px, py), 4.0, 4.0);
            }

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
                    TextMutedBrush,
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
            bool isViol = violationIndices.Contains(idx);
            var violDetail = violations.FirstOrDefault(v => v.PointIndex == idx);

            // 1. Vertical Guideline (Tracking Crosshair)
            var guidePen = new Pen(new SolidColorBrush(Color.FromArgb(120, 66, 165, 245)), 1.2)
            {
                DashStyle = new DashStyle(new double[] { 3, 3 }, 0)
            };
            guidePen.Freeze();
            drawingContext.DrawLine(guidePen, new Point(hx, topMargin), new Point(hx, topMargin + plotH));

            // 2. Highlight Halo on Hovered Data Node
            var haloBrush = new SolidColorBrush(isViol ? Color.FromArgb(70, 229, 57, 53) : Color.FromArgb(70, 25, 118, 210));
            haloBrush.Freeze();
            var haloPen = new Pen(isViol ? new SolidColorBrush(Color.FromRgb(229, 57, 53)) : new SolidColorBrush(Color.FromRgb(25, 118, 210)), 2.5);
            haloPen.Freeze();
            drawingContext.DrawEllipse(haloBrush, haloPen, new Point(hx, hy), 9.0, 9.0);
            drawingContext.DrawEllipse(Brushes.White, new Pen(haloPen.Brush, 2.5), new Point(hx, hy), 4.5, 4.5);

            // 3. Tooltip Card Content
            string pointLabel = (XBarData != null) ? $"Subgroup #{idx + 1}" : $"Point #{idx + 1}";
            string valString = $"Value: {val.ToString(numFmt, CultureInfo.InvariantCulture)} {Units}";
            double deltaCl = val - cl;
            string deltaString = $"Δ from CL: {(deltaCl >= 0 ? "+" : "")}{deltaCl.ToString(numFmt, CultureInfo.InvariantCulture)} {Units}";

            string statusText = isViol
                ? $"⚠ VIOLATION: {violDetail?.Rule.ToString() ?? "Run Rule Triggered"}"
                : (Usl > Lsl && (val > Usl || val < Lsl))
                    ? "✕ OUT OF SPEC LIMITS"
                    : "✔ In Statistical Control";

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
                isViol ? new SolidColorBrush(Color.FromRgb(248, 113, 113)) : new SolidColorBrush(Color.FromRgb(56, 189, 248)),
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
            var cardBorder = new Pen(new SolidColorBrush(isViol ? Color.FromRgb(239, 68, 68) : Color.FromRgb(56, 189, 248)), 1.2);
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
            $"{chartTitle}\nNo SPC measurement samples recorded yet.\nCapture live measurements on the Measure screen to view control chart.",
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
