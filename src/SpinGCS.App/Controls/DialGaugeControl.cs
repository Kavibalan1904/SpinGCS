using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SpinGCS.App.Controls;

/// <summary>
/// Analog 300-degree circular dial meter with Red/Amber/Green tolerance bands,
/// major/minor ticks, scale labels, and a live reading needle.
/// </summary>
public class DialGaugeControl : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(
            nameof(Value),
            typeof(double),
            typeof(DialGaugeControl),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ScaleMinProperty =
        DependencyProperty.Register(
            nameof(ScaleMin),
            typeof(double),
            typeof(DialGaugeControl),
            new FrameworkPropertyMetadata(-5.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ScaleMaxProperty =
        DependencyProperty.Register(
            nameof(ScaleMax),
            typeof(double),
            typeof(DialGaugeControl),
            new FrameworkPropertyMetadata(5.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LslProperty =
        DependencyProperty.Register(
            nameof(Lsl),
            typeof(double),
            typeof(DialGaugeControl),
            new FrameworkPropertyMetadata(-1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UslProperty =
        DependencyProperty.Register(
            nameof(Usl),
            typeof(double),
            typeof(DialGaugeControl),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty WarnLowProperty =
        DependencyProperty.Register(
            nameof(WarnLow),
            typeof(double),
            typeof(DialGaugeControl),
            new FrameworkPropertyMetadata(-0.5, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty WarnHighProperty =
        DependencyProperty.Register(
            nameof(WarnHigh),
            typeof(double),
            typeof(DialGaugeControl),
            new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DecimalPlacesProperty =
        DependencyProperty.Register(
            nameof(DecimalPlaces),
            typeof(int),
            typeof(DialGaugeControl),
            new FrameworkPropertyMetadata(3, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double ScaleMin
    {
        get => (double)GetValue(ScaleMinProperty);
        set => SetValue(ScaleMinProperty, value);
    }

    public double ScaleMax
    {
        get => (double)GetValue(ScaleMaxProperty);
        set => SetValue(ScaleMaxProperty, value);
    }

    public double Lsl
    {
        get => (double)GetValue(LslProperty);
        set => SetValue(LslProperty, value);
    }

    public double Usl
    {
        get => (double)GetValue(UslProperty);
        set => SetValue(UslProperty, value);
    }

    public double WarnLow
    {
        get => (double)GetValue(WarnLowProperty);
        set => SetValue(WarnLowProperty, value);
    }

    public double WarnHigh
    {
        get => (double)GetValue(WarnHighProperty);
        set => SetValue(WarnHighProperty, value);
    }

    public int DecimalPlaces
    {
        get => (int)GetValue(DecimalPlacesProperty);
        set => SetValue(DecimalPlacesProperty, value);
    }

    private const double StartAngleDeg = -150.0;
    private const double SweepAngleDeg = 300.0;

    private static readonly SolidColorBrush OkBrush = CreateFrozenBrush(0x2E, 0x7D, 0x32);
    private static readonly SolidColorBrush WarnBrush = CreateFrozenBrush(0xFF, 0xA0, 0x00);
    private static readonly SolidColorBrush FailBrush = CreateFrozenBrush(0xE5, 0x39, 0x35);
    private static readonly SolidColorBrush BlackBrush = CreateFrozenBrush(0x00, 0x00, 0x00);
    private static readonly Typeface LabelTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        => CreateFrozenBrush(0xFF, r, g, b);

    private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var dc = drawingContext;

        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 40 || h < 40) return;

        const double padding = 10.0;
        double radius = Math.Min((w - padding * 2.0) / 2.0, (h - padding * 2.0) / 1.866);
        if (radius <= 12.0) return;

        double cx = w / 2.0;
        double cy = (h / 2.0) + radius * 0.067;

        double sMin = ScaleMin;
        double sMax = ScaleMax;
        if (sMax <= sMin + 1e-9)
        {
            sMax = sMin + 1.0;
        }
        double span = sMax - sMin;

        // Clamp and order tolerance thresholds monotonically within [sMin, sMax]
        double lsl = Math.Clamp(Lsl, sMin, sMax);
        double warnLow = Math.Clamp(WarnLow, lsl, sMax);
        double warnHigh = Math.Clamp(WarnHigh, warnLow, sMax);
        double usl = Math.Clamp(Usl, warnHigh, sMax);

        double aMin = StartAngleDeg;
        double aLsl = ValueToAngle(lsl, sMin, span);
        double aWarnLow = ValueToAngle(warnLow, sMin, span);
        double aWarnHigh = ValueToAngle(warnHigh, sMin, span);
        double aUsl = ValueToAngle(usl, sMin, span);
        double aMax = StartAngleDeg + SweepAngleDeg;

        double rOuter = radius;
        double rBandInner = radius * 0.85;

        // 1. Colored tolerance bands (Red -> Amber -> Green -> Amber -> Red)
        DrawSectorArc(dc, cx, cy, rBandInner, rOuter, aMin, aLsl, FailBrush);
        DrawSectorArc(dc, cx, cy, rBandInner, rOuter, aLsl, aWarnLow, WarnBrush);
        DrawSectorArc(dc, cx, cy, rBandInner, rOuter, aWarnLow, aWarnHigh, OkBrush);
        DrawSectorArc(dc, cx, cy, rBandInner, rOuter, aWarnHigh, aUsl, WarnBrush);
        DrawSectorArc(dc, cx, cy, rBandInner, rOuter, aUsl, aMax, FailBrush);

        // 2. Outer black arc rim
        double rimThickness = Math.Clamp(radius * 0.03, 1.8, 3.5);
        var rimPen = new Pen(BlackBrush, rimThickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        rimPen.Freeze();
        DrawArcStroke(dc, cx, cy, rOuter, aMin, aMax, rimPen);

        // 3. Major (11) and Minor (10) tick marks
        var majorTickPen = new Pen(BlackBrush, Math.Clamp(radius * 0.032, 1.8, 3.5));
        majorTickPen.Freeze();
        var minorTickPen = new Pen(BlackBrush, Math.Clamp(radius * 0.015, 1.0, 2.0));
        minorTickPen.Freeze();

        double rMajorInner = radius * 0.79;
        double rMinorInner = radius * 0.85;
        double rLabel = radius * 0.64;
        double fontSize = Math.Clamp(radius * 0.115, 8.5, 13.5);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        int labelDecimals = Math.Clamp(DecimalPlaces, 0, 3);
        string fmt = labelDecimals == 0 ? "0" : "0." + new string('0', labelDecimals);

        for (int i = 0; i <= 10; i++)
        {
            double angle = StartAngleDeg + i * 30.0;
            Point pOuter = PointOnCircle(cx, cy, rOuter, angle);
            Point pInner = PointOnCircle(cx, cy, rMajorInner, angle);
            dc.DrawLine(majorTickPen, pInner, pOuter);

            // Numeric scale label
            double tickVal = sMin + (i / 10.0) * span;
            if (Math.Abs(tickVal) < 1e-9) tickVal = 0.0;
            string text = tickVal.ToString(fmt, CultureInfo.InvariantCulture);

            var ft = new FormattedText(
                text,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                LabelTypeface,
                fontSize,
                BlackBrush,
                dpi);

            Point pLabel = PointOnCircle(cx, cy, rLabel, angle);
            dc.DrawText(ft, new Point(pLabel.X - ft.Width / 2.0, pLabel.Y - ft.Height / 2.0));

            // Minor tick halfway to next major tick
            if (i < 10)
            {
                double minorAngle = angle + 15.0;
                Point pmOuter = PointOnCircle(cx, cy, rOuter, minorAngle);
                Point pmInner = PointOnCircle(cx, cy, rMinorInner, minorAngle);
                dc.DrawLine(minorTickPen, pmInner, pmOuter);
            }
        }

        // 4. Live reading needle colored to the active limit zone
        double needleAngle = ValueToAngle(Value, sMin, span);
        bool isFail = Value <= Lsl || Value >= Usl;
        bool isWarn = !isFail && (Value <= WarnLow || Value >= WarnHigh);
        SolidColorBrush zoneBrush = isFail ? FailBrush : (isWarn ? WarnBrush : OkBrush);

        Point needleTip = PointOnCircle(cx, cy, radius * 0.96, needleAngle);
        double needleThickness = Math.Clamp(radius * 0.036, 2.2, 4.0);
        var needlePen = new Pen(zoneBrush, needleThickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        needlePen.Freeze();

        dc.DrawLine(needlePen, new Point(cx, cy), needleTip);
        dc.DrawEllipse(zoneBrush, null, new Point(cx, cy), needleThickness * 1.15, needleThickness * 1.15);
    }

    private static double ValueToAngle(double value, double sMin, double span)
    {
        double ratio = Math.Clamp((value - sMin) / span, 0.0, 1.0);
        return StartAngleDeg + ratio * SweepAngleDeg;
    }

    private static Point PointOnCircle(double cx, double cy, double r, double angleDeg)
    {
        double rad = (angleDeg - 90.0) * Math.PI / 180.0;
        return new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
    }

    private static void DrawSectorArc(
        DrawingContext dc,
        double cx,
        double cy,
        double rInner,
        double rOuter,
        double startDeg,
        double endDeg,
        Brush brush)
    {
        if (endDeg - startDeg <= 0.1) return;

        bool isLargeArc = (endDeg - startDeg) > 180.0;
        Point pOuterStart = PointOnCircle(cx, cy, rOuter, startDeg);
        Point pOuterEnd = PointOnCircle(cx, cy, rOuter, endDeg);
        Point pInnerEnd = PointOnCircle(cx, cy, rInner, endDeg);
        Point pInnerStart = PointOnCircle(cx, cy, rInner, startDeg);

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(pOuterStart, isFilled: true, isClosed: true);
            ctx.ArcTo(pOuterEnd, new Size(rOuter, rOuter), 0, isLargeArc, SweepDirection.Clockwise, true, false);
            ctx.LineTo(pInnerEnd, true, false);
            ctx.ArcTo(pInnerStart, new Size(rInner, rInner), 0, isLargeArc, SweepDirection.Counterclockwise, true, false);
        }
        geom.Freeze();
        dc.DrawGeometry(brush, null, geom);
    }

    private static void DrawArcStroke(
        DrawingContext dc,
        double cx,
        double cy,
        double r,
        double startDeg,
        double endDeg,
        Pen pen)
    {
        if (endDeg - startDeg <= 0.1) return;

        bool isLargeArc = (endDeg - startDeg) > 180.0;
        Point pStart = PointOnCircle(cx, cy, r, startDeg);
        Point pEnd = PointOnCircle(cx, cy, r, endDeg);

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(pStart, isFilled: false, isClosed: false);
            ctx.ArcTo(pEnd, new Size(r, r), 0, isLargeArc, SweepDirection.Clockwise, true, false);
        }
        geom.Freeze();
        dc.DrawGeometry(null, pen, geom);
    }
}
