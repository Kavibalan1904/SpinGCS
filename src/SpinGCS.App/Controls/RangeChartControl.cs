using System.Globalization;
using System.Windows;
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
            new FrameworkPropertyMetadata(4, FrameworkPropertyMetadataOptions.AffectsRender));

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

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 80 || h < 60) return;

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Background
        var bgBrush = new SolidColorBrush(Color.FromRgb(250, 250, 250));
        bgBrush.Freeze();
        var borderPen = new Pen(new SolidColorBrush(Color.FromRgb(224, 224, 224)), 1.0);
        borderPen.Freeze();
        drawingContext.DrawRoundedRectangle(bgBrush, borderPen, new Rect(0, 0, w, h), 4, 4);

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
            DrawEmptyState(drawingContext, w, h, dpi, Title);
            return;
        }

        double leftMargin = 65.0;
        double rightMargin = 110.0;
        double topMargin = 32.0;
        double bottomMargin = 32.0;

        double plotW = Math.Max(20, w - leftMargin - rightMargin);
        double plotH = Math.Max(20, h - topMargin - bottomMargin);

        double minY = Math.Min(0.0, rlcl);
        double maxY = Math.Max(rucl * 1.15, points.Max() * 1.15);
        if (maxY <= minY) maxY = minY + 0.01;
        double range = maxY - minY;

        double MapY(double val) => topMargin + plotH - ((val - minY) / range * plotH);
        double MapX(int index, int count) => leftMargin + (count <= 1 ? plotW / 2.0 : ((double)index / (count - 1)) * plotW);

        // Plot Area Background
        var plotBgBrush = new SolidColorBrush(Color.FromRgb(255, 255, 255));
        plotBgBrush.Freeze();
        var plotBorderPen = new Pen(new SolidColorBrush(Color.FromRgb(200, 200, 200)), 1.0);
        plotBorderPen.Freeze();
        drawingContext.DrawRectangle(plotBgBrush, plotBorderPen, new Rect(leftMargin, topMargin, plotW, plotH));

        // Title
        var titleText = new FormattedText(
            $"{Title} - {chartSubtitle}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            BoldTypeface,
            12.0,
            new SolidColorBrush(Color.FromRgb(33, 33, 33)),
            dpi);
        drawingContext.DrawText(titleText, new Point(leftMargin, 8));

        string numFmt = $"F{Math.Clamp(DecimalPlaces, 2, 5)}";

        // Draw Limits: RUCL, RBar, RLCL
        // 1. RUCL
        double ruclY = MapY(rucl);
        var uclPen = new Pen(new SolidColorBrush(Color.FromRgb(229, 57, 53)), 2.0)
        {
            DashStyle = new DashStyle(new double[] { 4, 2 }, 0)
        };
        uclPen.Freeze();
        drawingContext.DrawLine(uclPen, new Point(leftMargin, ruclY), new Point(leftMargin + plotW, ruclY));

        var uclLabel = new FormattedText(
            $"UCL_R: {rucl.ToString(numFmt, CultureInfo.InvariantCulture)}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MonoTypeface,
            9.5,
            new SolidColorBrush(Color.FromRgb(198, 40, 40)),
            dpi);
        drawingContext.DrawText(uclLabel, new Point(leftMargin + plotW + 6, ruclY - 6));

        // 2. R-Bar
        double rbarY = MapY(rbar);
        var clPen = new Pen(new SolidColorBrush(Color.FromRgb(46, 125, 50)), 2.0);
        clPen.Freeze();
        drawingContext.DrawLine(clPen, new Point(leftMargin, rbarY), new Point(leftMargin + plotW, rbarY));

        var rbarLabel = new FormattedText(
            $"R̄:     {rbar.ToString(numFmt, CultureInfo.InvariantCulture)}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MonoTypeface,
            9.5,
            new SolidColorBrush(Color.FromRgb(46, 125, 50)),
            dpi);
        drawingContext.DrawText(rbarLabel, new Point(leftMargin + plotW + 6, rbarY - 6));

        // 3. RLCL (if > 0)
        if (rlcl > 0)
        {
            double rlclY = MapY(rlcl);
            var lclPen = new Pen(new SolidColorBrush(Color.FromRgb(229, 57, 53)), 2.0)
            {
                DashStyle = new DashStyle(new double[] { 4, 2 }, 0)
            };
            lclPen.Freeze();
            drawingContext.DrawLine(lclPen, new Point(leftMargin, rlclY), new Point(leftMargin + plotW, rlclY));

            var lclLabel = new FormattedText(
                $"LCL_R: {rlcl.ToString(numFmt, CultureInfo.InvariantCulture)}",
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                MonoTypeface,
                9.5,
                new SolidColorBrush(Color.FromRgb(198, 40, 40)),
                dpi);
            drawingContext.DrawText(lclLabel, new Point(leftMargin + plotW + 6, rlclY - 6));
        }

        // Draw Connected Polyline
        var linePen = new Pen(new SolidColorBrush(Color.FromRgb(0, 137, 123)), 2.0); // Teal
        linePen.Freeze();

        Point? prevPoint = null;
        for (int i = 0; i < points.Count; i++)
        {
            double px = MapX(i, points.Count);
            double py = MapY(points[i]);
            var curPoint = new Point(px, py);

            if (prevPoint.HasValue)
            {
                drawingContext.DrawLine(linePen, prevPoint.Value, curPoint);
            }
            prevPoint = curPoint;
        }

        // Draw Nodes
        var nodeBrush = new SolidColorBrush(Color.FromRgb(0, 137, 123));
        nodeBrush.Freeze();
        var nodeBorderPen = new Pen(Brushes.White, 1.5);
        nodeBorderPen.Freeze();

        for (int i = 0; i < points.Count; i++)
        {
            double px = MapX(i, points.Count);
            double py = MapY(points[i]);
            drawingContext.DrawEllipse(nodeBrush, nodeBorderPen, new Point(px, py), 4.0, 4.0);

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

                drawingContext.DrawLine(plotBorderPen, new Point(px, topMargin + plotH), new Point(px, topMargin + plotH + 3));
            }
        }
    }

    private static void DrawEmptyState(DrawingContext drawingContext, double w, double h, double dpi, string chartTitle)
    {
        var text = new FormattedText(
            $"{chartTitle}\nNo range / dispersion samples recorded yet.\nClick 'Simulate 25 Subgroups' or capture measurements to view live Range chart.",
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
