using System.Globalization;
using System.Windows;
using System.Windows.Media;
using AuroraAudio.Core.Models;

namespace AuroraAudio.Views.Controls;

/// <summary>Read-only frequency response chart (parametric EQ, headphone correction, previews).</summary>
public sealed class CurveChart : FrameworkElement
{
    public static readonly DependencyProperty CurveProperty = DependencyProperty.Register(
        nameof(Curve), typeof(double[]), typeof(CurveChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MarkerFrequenciesProperty = DependencyProperty.Register(
        nameof(MarkerFrequencies), typeof(double[]), typeof(CurveChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillToZeroProperty = DependencyProperty.Register(
        nameof(FillToZero), typeof(bool), typeof(CurveChart),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public double[]? Curve { get => (double[]?)GetValue(CurveProperty); set => SetValue(CurveProperty, value); }
    public double[]? MarkerFrequencies { get => (double[]?)GetValue(MarkerFrequenciesProperty); set => SetValue(MarkerFrequenciesProperty, value); }
    public bool FillToZero { get => (bool)GetValue(FillToZeroProperty); set => SetValue(FillToZeroProperty, value); }

    private static readonly double[] XTicks = { 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 };

    private Brush Res(string key, Color fallback)
    {
        return TryFindResource(key) as Brush ?? new SolidColorBrush(fallback);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 60 || h < 60) return;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double left = 54, right = w - 18, top = 20, bottom = h - 34;
        if (right - left < 40 || bottom - top < 40) return;

        var gridBrush = Res("ChartGridBrush", Color.FromRgb(0xD8, 0xE2, 0xF6));
        var axisBrush = Res("ChartAxisTextBrush", Color.FromRgb(0x5E, 0x6E, 0x8C));
        var labelBrush = Res("ChartBandTextBrush", Color.FromRgb(0x21, 0x32, 0x54));
        var accent = Res("AccentBrush", Color.FromRgb(0x2F, 0x86, 0xFD));
        var gridPen = new Pen(gridBrush, 1.1);
        double zeroY = (top + bottom) / 2.0;
        double half = (bottom - top) / 2.0;

        double Y(double db) => zeroY - Math.Clamp(db, -12, 12) / 12.0 * half;
        double X(double hz) => left + Math.Log10(Math.Clamp(hz, 20, 20000) / 20.0) / 3.0 * (right - left);

        // Horizontal grid + labels
        for (int i = 0; i <= 4; i++)
        {
            double gain = 12 - i * 6;
            double y = Y(gain);
            dc.DrawLine(gridPen, new Point(left, y), new Point(right, y));
            string label = gain > 0 ? $"+{gain} dB" : gain < 0 ? $"{gain} dB".Replace("-", "−") : "0 dB";
            var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiFonts.Medium, 10.5, axisBrush, dpi);
            dc.DrawText(ft, new Point(left - 8 - ft.Width, y - ft.Height / 2));
        }

        // Vertical frequency grid + labels
        foreach (double f in XTicks)
        {
            double x = X(f);
            dc.DrawLine(gridPen, new Point(x, top), new Point(x, bottom));
            string label = DspConstants.FormatFrequency(f);
            var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiFonts.Medium, 10.5, labelBrush, dpi);
            dc.DrawText(ft, new Point(x - ft.Width / 2, bottom + 9));
        }

        var curve = Curve;
        var accentColor = accent is SolidColorBrush accentScb ? accentScb.Color : Color.FromRgb(0x2F, 0x86, 0xFD);
        if (curve == null || curve.Length < 2)
        {
            dc.DrawLine(new Pen(accent, 2), new Point(left, zeroY), new Point(right, zeroY));
            return;
        }

        // Area fill between curve and 0 dB line
        if (FillToZero)
        {
            var fillGeo = new StreamGeometry();
            using (var ctx = fillGeo.Open())
            {
                ctx.BeginFigure(new Point(left, zeroY), true, true);
                for (int i = 0; i < curve.Length; i++)
                {
                    double t = (double)i / (curve.Length - 1);
                    double x = left + t * (right - left);
                    double db = double.IsFinite(curve[i]) ? curve[i] : 0;
                    double y = zeroY - Math.Clamp(db, -12, 12) / 12.0 * half;
                    ctx.LineTo(new Point(x, y), true, false);
                }
                ctx.LineTo(new Point(right, zeroY), true, false);
            }
            fillGeo.Freeze();
            var fillBrush = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(0, top),
                EndPoint = new Point(0, bottom)
            };
            fillBrush.GradientStops.Add(new GradientStop(Color.FromArgb(70, accentColor.R, accentColor.G, accentColor.B), 0));
            fillBrush.GradientStops.Add(new GradientStop(Color.FromArgb(18, accentColor.R, accentColor.G, accentColor.B), 1));
            fillBrush.Freeze();
            dc.DrawGeometry(fillBrush, null, fillGeo);
        }

        // Curve line
        var lineGeo = new StreamGeometry();
        using (var ctx = lineGeo.Open())
        {
            for (int i = 0; i < curve.Length; i++)
            {
                double t = (double)i / (curve.Length - 1);
                double x = left + t * (right - left);
                double db = double.IsFinite(curve[i]) ? curve[i] : 0;
                double y = zeroY - Math.Clamp(db, -12, 12) / 12.0 * half;
                if (i == 0) ctx.BeginFigure(new Point(x, y), false, false);
                else ctx.LineTo(new Point(x, y), true, true);
            }
        }
        lineGeo.Freeze();
        var curvePen = new Pen(accent, 2.6) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawGeometry(null, curvePen, lineGeo);

        // Markers for active filters (theme accent, translucent)
        var markers = MarkerFrequencies;
        if (markers != null)
        {
            var dashPen = new Pen(new SolidColorBrush(Color.FromArgb(110, accentColor.R, accentColor.G, accentColor.B)), 1.2)
            {
                DashStyle = new DashStyle(new double[] { 4, 4 }, 0)
            };
            dashPen.Freeze();
            var markerPen = new Pen(accent, 2.4);
            markerPen.Freeze();
            foreach (double f in markers)
            {
                double x = X(f);
                dc.DrawLine(dashPen, new Point(x, top), new Point(x, bottom));
                double t = Math.Clamp((Math.Log10(Math.Clamp(f, 20, 20000) / 20.0)) / 3.0, 0, 1);
                int idx = (int)Math.Round(t * (curve.Length - 1));
                double db = double.IsFinite(curve[idx]) ? curve[idx] : 0;
                double y = zeroY - Math.Clamp(db, -12, 12) / 12.0 * half;
                dc.DrawEllipse(Brushes.White, markerPen, new Point(x, y), 5.5, 5.5);
            }
        }
    }
}
