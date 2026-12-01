using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using SpinGCS.Spc;

namespace SpinGCS.App.Controls;

public class HistogramChartControl : FrameworkElement
{
    public static readonly DependencyProperty CapabilityProperty =
        DependencyProperty.Register(
            nameof(Capability),
            typeof(CapabilityMetrics),
            typeof(HistogramChartControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty NominalProperty =
        DependencyProperty.Register(
            nameof(Nominal),
            typeof(double),
            typeof(HistogramChartControl),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UslProperty =
        DependencyProperty.Register(
            nameof(Usl),
            typeof(double),
            typeof(HistogramChartControl),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LslProperty =
        DependencyProperty.Register(
            nameof(Lsl),
            typeof(double),
            typeof(HistogramChartControl),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(
            nameof(Title),
            typeof(string),
            typeof(HistogramChartControl),
            new FrameworkPropertyMetadata("Process Capability Histogram & Normal Distribution", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitsProperty =
        DependencyProperty.Register(
            nameof(Units),
            typeof(string),
            typeof(HistogramChartControl),
            new FrameworkPropertyMetadata("mm", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DecimalPlacesProperty =
        DependencyProperty.Register(
            nameof(DecimalPlaces),
            typeof(int),
            typeof(HistogramChartControl),
            new FrameworkPropertyMetadata(3, FrameworkPropertyMetadataOptions.AffectsRender));

    public CapabilityMetrics? Capability
    {
        get => (CapabilityMetrics?)GetValue(CapabilityProperty);
        set => SetValue(CapabilityProperty, value);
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
    private static readonly Pen GridPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(240, 240, 240)), 1.0));
    private static readonly SolidColorBrush BarFillBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(66, 165, 245)));
    private static readonly Pen BarStrokePen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(25, 118, 210)), 1.0));
    private static readonly SolidColorBrush BarHighlightBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(33, 150, 243)));
    private static readonly Pen BarHighlightPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(13, 71, 161)), 2.0));
    private static readonly Pen CurvePen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(142, 36, 170)), 2.5));
    private static readonly Pen LslPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(211, 47, 47)), 2.0) { DashStyle = new DashStyle(new double[] { 5, 3 }, 0) });
    private static readonly Pen UslPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(211, 47, 47)), 2.0) { DashStyle = new DashStyle(new double[] { 5, 3 }, 0) });
    private static readonly Pen NomPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(46, 125, 50)), 2.0));
    private static readonly SolidColorBrush BadgeBgBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)));
    private static readonly Pen BadgeBorderPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(200, 200, 200)), 1.0));
    private static readonly SolidColorBrush TextDarkBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(33, 33, 33)));
    private static readonly SolidColorBrush TextMutedBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(150, 150, 150)));
    private static readonly SolidColorBrush TextLabelBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(30, 70, 120)));
    private static readonly SolidColorBrush TextAxisBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(100, 100, 100)));
    private static readonly SolidColorBrush TextLslBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(211, 47, 47)));
    private static readonly SolidColorBrush TextNomBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(46, 125, 50)));

    private static SolidColorBrush FreezeBrush(SolidColorBrush b) { b.Freeze(); return b; }
    private static Pen FreezePen(Pen p) { p.Freeze(); return p; }

    private readonly List<(Rect Bounds, int Index, HistogramBin Bin)> _cachedBins = new();
    private int _hoveredBinIndex = -1;
    private double _lastLeftMargin;
    private double _lastTopMargin;
    private double _lastPlotW;
    private double _lastPlotH;

    public HistogramChartControl()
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
        if (_hoveredBinIndex != -1)
        {
            _hoveredBinIndex = -1;
            InvalidateVisual();
        }
    }

    private void UpdateHover(Point mousePos)
    {
        if (_cachedBins.Count == 0)
        {
            if (_hoveredBinIndex != -1)
            {
                _hoveredBinIndex = -1;
                InvalidateVisual();
            }
            return;
        }

        bool insidePlot = mousePos.X >= _lastLeftMargin - 4 &&
                          mousePos.X <= _lastLeftMargin + _lastPlotW + 4 &&
                          mousePos.Y >= _lastTopMargin - 4 &&
                          mousePos.Y <= _lastTopMargin + _lastPlotH + 4;

        int newIdx = -1;
        if (insidePlot)
        {
            for (int i = 0; i < _cachedBins.Count; i++)
            {
                var (bounds, idx, _) = _cachedBins[i];
                if (mousePos.X >= bounds.Left && mousePos.X <= bounds.Right)
                {
                    newIdx = idx;
                    break;
                }
            }
        }

        if (newIdx != _hoveredBinIndex)
        {
            _hoveredBinIndex = newIdx;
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

        if (Capability == null || Capability.Bins == null || Capability.Bins.Count == 0)
        {
            _cachedBins.Clear();
            _hoveredBinIndex = -1;
            DrawEmptyState(drawingContext, w, h, dpi, Title);
            return;
        }

        var bins = Capability.Bins;
        int totalN = bins.Sum(b => b.Count);
        if (totalN == 0)
        {
            _cachedBins.Clear();
            _hoveredBinIndex = -1;
            DrawEmptyState(drawingContext, w, h, dpi, Title);
            return;
        }

        double leftMargin = 55.0;
        double rightMargin = 55.0;
        double topMargin = 32.0;
        double bottomMargin = 40.0;

        double plotW = Math.Max(20, w - leftMargin - rightMargin);
        double plotH = Math.Max(20, h - topMargin - bottomMargin);

        _lastLeftMargin = leftMargin;
        _lastTopMargin = topMargin;
        _lastPlotW = plotW;
        _lastPlotH = plotH;
        _cachedBins.Clear();

        // Determine X-axis range across bins and spec limits
        double minX = Math.Min(Capability.Lsl, bins.Min(b => b.LowerBound));
        double maxX = Math.Max(Capability.Usl, bins.Max(b => b.UpperBound));
        double rangeX = maxX - minX;
        if (rangeX < 1e-7) rangeX = 0.01;
        minX -= rangeX * 0.05;
        maxX += rangeX * 0.05;
        rangeX = maxX - minX;

        // Determine Y-axis peak (both for bars and normal curve)
        double binWidth = bins.Count > 0 ? (bins[0].UpperBound - bins[0].LowerBound) : (rangeX / 10.0);
        int maxBarCount = bins.Max(b => b.Count);

        double maxNormalY = 0.0;
        if (Capability.FittedNormalY != null && Capability.FittedNormalY.Count > 0)
        {
            maxNormalY = Capability.FittedNormalY.Max() * binWidth * totalN;
        }

        double maxCountY = Math.Max(maxBarCount, maxNormalY) * 1.25;
        if (maxCountY < 1.0) maxCountY = 1.0;

        double MapX(double val) => leftMargin + ((val - minX) / rangeX * plotW);
        double MapY(double countVal) => topMargin + plotH - ((countVal / maxCountY) * plotH);

        // Plot Area Background
        drawingContext.DrawRectangle(PlotBgBrush, PlotBorderPen, new Rect(leftMargin, topMargin, plotW, plotH));

        // Horizontal Gridlines for Counts
        int yTicks = 4;
        for (int i = 1; i <= yTicks; i++)
        {
            double countLevel = (maxCountY / yTicks) * i;
            double gy = MapY(countLevel);
            drawingContext.DrawLine(GridPen, new Point(leftMargin, gy), new Point(leftMargin + plotW, gy));

            var countText = new FormattedText(
                ((int)Math.Round(countLevel)).ToString(CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                MonoTypeface,
                8.5,
                TextMutedBrush,
                dpi);
            drawingContext.DrawText(countText, new Point(leftMargin - countText.Width - 4, gy - 6));
        }

        // Title
        var titleText = new FormattedText(
            $"{Title} (N={totalN})",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            BoldTypeface,
            12.0,
            TextDarkBrush,
            dpi);
        drawingContext.DrawText(titleText, new Point(leftMargin, 8));

        // Draw Histogram Bars
        string numFmt = $"F{Math.Clamp(DecimalPlaces, 2, 5)}";

        for (int i = 0; i < bins.Count; i++)
        {
            var bin = bins[i];
            double bx1 = MapX(bin.LowerBound);
            double bx2 = MapX(bin.UpperBound);
            double barWidth = Math.Max(1.0, bx2 - bx1 - 1.5);
            double barH = (bin.Count / maxCountY) * plotH;
            double by = topMargin + plotH - barH;

            var barRect = new Rect(bx1 + 0.75, by, barWidth, barH);
            _cachedBins.Add((new Rect(bx1 + 0.75, topMargin, barWidth, plotH), i, bin));

            bool isHovered = (_hoveredBinIndex == i);
            drawingContext.DrawRectangle(isHovered ? BarHighlightBrush : BarFillBrush, isHovered ? BarHighlightPen : BarStrokePen, barRect);

            // Count label on top of bar
            if (bin.Count > 0)
            {
                var label = new FormattedText(
                    bin.Count.ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    BoldTypeface,
                    8.5,
                    TextLabelBrush,
                    dpi);
                drawingContext.DrawText(label, new Point(bx1 + (barWidth - label.Width) / 2.0, by - 12));
            }

            // X-axis label on alternate bins
            if (i % 2 == 0 || i == bins.Count - 1)
            {
                var midText = new FormattedText(
                    bin.Midpoint.ToString(numFmt, CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    MonoTypeface,
                    8.0,
                    TextAxisBrush,
                    dpi);
                drawingContext.DrawText(midText, new Point(bx1 + (barWidth - midText.Width) / 2.0, topMargin + plotH + 4));
            }
        }

        // Draw Fitted Gaussian Normal Curve
        if (Capability.FittedNormalX != null && Capability.FittedNormalY != null && Capability.FittedNormalX.Count > 1)
        {
            var curveGeometry = new StreamGeometry();
            using (var ctx = curveGeometry.Open())
            {
                var normX = Capability.FittedNormalX;
                var normY = Capability.FittedNormalY;

                double startPx = MapX(normX[0]);
                double startPy = MapY(normY[0] * binWidth * totalN);
                ctx.BeginFigure(new Point(startPx, startPy), isFilled: false, isClosed: false);

                for (int k = 1; k < normX.Count; k++)
                {
                    double px = MapX(normX[k]);
                    double py = MapY(normY[k] * binWidth * totalN);
                    ctx.LineTo(new Point(px, py), isStroked: true, isSmoothJoin: true);
                }
            }
            curveGeometry.Freeze();
            drawingContext.DrawGeometry(null, CurvePen, curveGeometry);
        }

        // Draw Spec Limit Lines: LSL, Nominal, USL
        // 1. LSL (Red dashed vertical line)
        if (Capability.Lsl < Capability.Usl)
        {
            double lslPx = MapX(Capability.Lsl);
            if (lslPx >= leftMargin && lslPx <= leftMargin + plotW)
            {
                drawingContext.DrawLine(LslPen, new Point(lslPx, topMargin), new Point(lslPx, topMargin + plotH));

                var lslBadge = new FormattedText(
                    $"LSL",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    BoldTypeface,
                    9.0,
                    TextLslBrush,
                    dpi);
                drawingContext.DrawText(lslBadge, new Point(lslPx - (lslBadge.Width / 2.0), topMargin + 2));
            }

            // 2. USL (Red dashed vertical line)
            double uslPx = MapX(Capability.Usl);
            if (uslPx >= leftMargin && uslPx <= leftMargin + plotW)
            {
                drawingContext.DrawLine(UslPen, new Point(uslPx, topMargin), new Point(uslPx, topMargin + plotH));

                var uslBadge = new FormattedText(
                    $"USL",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    BoldTypeface,
                    9.0,
                    TextLslBrush,
                    dpi);
                drawingContext.DrawText(uslBadge, new Point(uslPx - (uslBadge.Width / 2.0), topMargin + 2));
            }
        }

        // 3. Nominal / Target (Green solid vertical line)
        double nomPx = MapX(Capability.Target);
        if (nomPx >= leftMargin && nomPx <= leftMargin + plotW)
        {
            drawingContext.DrawLine(NomPen, new Point(nomPx, topMargin), new Point(nomPx, topMargin + plotH));

            var nomBadge = new FormattedText(
                $"NOM",
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                BoldTypeface,
                9.0,
                TextNomBrush,
                dpi);
            drawingContext.DrawText(nomBadge, new Point(nomPx - (nomBadge.Width / 2.0), topMargin + 2));
        }

        // Capability Overlay Box (Top Right)
        double badgeW = 160.0;
        double badgeH = 50.0;
        double badgeX = leftMargin + plotW - badgeW - 8.0;
        double badgeY = topMargin + 8.0;

        drawingContext.DrawRoundedRectangle(BadgeBgBrush, BadgeBorderPen, new Rect(badgeX, badgeY, badgeW, badgeH), 4, 4);

        var cpkColor = Capability.Cpk >= 1.33 ? Color.FromRgb(46, 125, 50) : (Capability.Cpk >= 1.0 ? Color.FromRgb(245, 124, 0) : Color.FromRgb(211, 47, 47));
        var stat1 = new FormattedText(
            $"Cp:  {Capability.Cp:F2}  |  Cpk: {Capability.Cpk:F2}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MonoBoldTypeface,
            9.5,
            new SolidColorBrush(cpkColor),
            dpi);
        drawingContext.DrawText(stat1, new Point(badgeX + 8, badgeY + 6));

        var stat2 = new FormattedText(
            $"Pp:  {Capability.Pp:F2}  |  Ppk: {Capability.Ppk:F2}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MonoTypeface,
            9.5,
            new SolidColorBrush(Color.FromRgb(50, 50, 50)),
            dpi);
        drawingContext.DrawText(stat2, new Point(badgeX + 8, badgeY + 20));

        var stat3 = new FormattedText(
            $"X̄: {Capability.Mean.ToString(numFmt, CultureInfo.InvariantCulture)}  σ: {Capability.StdDevWithin:F4}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MonoTypeface,
            8.5,
            new SolidColorBrush(Color.FromRgb(100, 100, 100)),
            dpi);
        drawingContext.DrawText(stat3, new Point(badgeX + 8, badgeY + 34));

        // ---------------------------------------------------------
        // Draw Interactive Hover Overlay (Exact Bin Details)
        // ---------------------------------------------------------
        if (_hoveredBinIndex >= 0 && _hoveredBinIndex < bins.Count)
        {
            var bin = bins[_hoveredBinIndex];
            double pct = totalN > 0 ? ((double)bin.Count / totalN) * 100.0 : 0.0;
            double bx1 = MapX(bin.LowerBound);
            double bx2 = MapX(bin.UpperBound);
            double midX = (bx1 + bx2) / 2.0;

            string headerText = $"Histogram Bin #{_hoveredBinIndex + 1}";
            string rangeText = $"Interval: [{bin.LowerBound.ToString(numFmt, CultureInfo.InvariantCulture)} - {bin.UpperBound.ToString(numFmt, CultureInfo.InvariantCulture)} {Units}]";
            string countText = $"Count: {bin.Count} parts ({pct:F1}% of N={totalN})";
            string midText = $"Midpoint: {bin.Midpoint.ToString(numFmt, CultureInfo.InvariantCulture)} {Units}";

            var hFmt = new FormattedText(headerText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldTypeface, 11.0, new SolidColorBrush(Color.FromRgb(226, 232, 240)), dpi);
            var rFmt = new FormattedText(rangeText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoBoldTypeface, 12.0, new SolidColorBrush(Color.FromRgb(56, 189, 248)), dpi);
            var cFmt = new FormattedText(countText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldTypeface, 10.0, new SolidColorBrush(Color.FromRgb(74, 222, 128)), dpi);
            var mFmt = new FormattedText(midText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 9.5, new SolidColorBrush(Color.FromRgb(203, 213, 225)), dpi);

            double pad = 10.0;
            double cw = Math.Max(hFmt.Width, Math.Max(rFmt.Width, Math.Max(cFmt.Width, mFmt.Width))) + (pad * 2) + 12;
            double ch = hFmt.Height + rFmt.Height + cFmt.Height + mFmt.Height + (pad * 2) + 8;

            double cx = (midX + 14 + cw <= leftMargin + plotW + 15) ? (midX + 14) : (midX - 14 - cw);
            double cy = topMargin + 10;

            var cardRect = new Rect(cx, cy, cw, ch);
            var shadowBrush = new SolidColorBrush(Color.FromArgb(45, 0, 0, 0));
            shadowBrush.Freeze();
            drawingContext.DrawRoundedRectangle(shadowBrush, null, new Rect(cx + 2, cy + 2, cw, ch), 5, 5);

            var cardBg = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            cardBg.Freeze();
            var cardBorder = new Pen(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 1.2);
            cardBorder.Freeze();
            drawingContext.DrawRoundedRectangle(cardBg, cardBorder, cardRect, 5, 5);

            double ty = cy + pad;
            drawingContext.DrawText(hFmt, new Point(cx + pad, ty));
            ty += hFmt.Height + 2;
            drawingContext.DrawText(rFmt, new Point(cx + pad, ty));
            ty += rFmt.Height + 2;
            drawingContext.DrawText(cFmt, new Point(cx + pad, ty));
            ty += cFmt.Height + 2;
            drawingContext.DrawText(mFmt, new Point(cx + pad, ty));
        }
    }

    private static void DrawEmptyState(DrawingContext drawingContext, double w, double h, double dpi, string chartTitle)
    {
        var text = new FormattedText(
            $"{chartTitle}\nNo capability / histogram data available.\nCapture live measurements on the Measure screen to view distribution.",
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
