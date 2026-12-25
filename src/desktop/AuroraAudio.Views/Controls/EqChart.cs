using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using AuroraAudio.Core.Models;

namespace AuroraAudio.Views.Controls;

public sealed class BandGainEventArgs : EventArgs
{
    public BandGainEventArgs(int index, double gain) { Index = index; Gain = gain; }
    public int Index { get; }
    public double Gain { get; }
}

/// <summary>
/// Interactive graphic equalizer chart: grid (-12..+12 dB), smooth log-frequency
/// response curve with area fill, guide lines, blue stems and draggable handles.
/// Bands are positioned by log-frequency so the curve passes through every handle.
/// </summary>
public sealed class EqChart : FrameworkElement
{
    public static readonly DependencyProperty CurveProperty = DependencyProperty.Register(
        nameof(Curve), typeof(double[]), typeof(EqChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GainsProperty = DependencyProperty.Register(
        nameof(Gains), typeof(double[]), typeof(EqChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FrequenciesProperty = DependencyProperty.Register(
        nameof(Frequencies), typeof(double[]), typeof(EqChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double[]? Curve { get => (double[]?)GetValue(CurveProperty); set => SetValue(CurveProperty, value); }
    public double[]? Gains { get => (double[]?)GetValue(GainsProperty); set => SetValue(GainsProperty, value); }
    public double[]? Frequencies { get => (double[]?)GetValue(FrequenciesProperty); set => SetValue(FrequenciesProperty, value); }

    public event EventHandler<BandGainEventArgs>? BandChanged;
    public event EventHandler<BandGainEventArgs>? BandResetRequested;

    private const double DbRange = 12.0;
    private const int GridSteps = 4; // +12, +6, 0, -6, -12 dB

    // Cached plot layout from the last render
    private double _plotLeft, _plotRight, _plotTop, _plotBottom;
    private int _dragIndex = -1;
    private int _hoverIndex = -1;

    private static readonly Brush GridBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xD8, 0xE2, 0xF6)));
    private static readonly Brush GuideBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xE3, 0xEA, 0xF9)));
    private static readonly Brush AxisLabelBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x5E, 0x6E, 0x8C)));
    private static readonly Brush BandLabelBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x21, 0x32, 0x54)));
    private static readonly Brush CurveBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x2F, 0x86, 0xFD)));
    private static readonly Brush HandleFill = Frozen(new SolidColorBrush(Colors.White));
    private static readonly Brush HandleGlow = Frozen(new SolidColorBrush(Color.FromArgb(34, 47, 134, 253)));
    private static readonly Brush HandleActiveGlow = Frozen(new SolidColorBrush(Color.FromArgb(72, 47, 134, 253)));
    private static readonly Brush HandlePenBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x2E, 0x85, 0xFD)));

    private static Brush Frozen(Brush b) { b.Freeze(); return b; }

    public EqChart()
    {
        Focusable = false;
        ClipToBounds = false;
        SnapsToDevicePixels = true;
        MouseDown += OnMouseDownHandler;
        MouseMove += OnMouseMoveHandler;
        MouseUp += OnMouseUpHandler;
        MouseLeave += (_, _) => { if (_dragIndex < 0) _hoverIndex = -1; InvalidateVisual(); };
        MouseWheel += OnMouseWheelHandler;
    }

    private double GainToY(double gain)
    {
        double zero = (_plotTop + _plotBottom) / 2.0;
        double half = (_plotBottom - _plotTop) / 2.0;
        return zero - Math.Clamp(gain, -DbRange, DbRange) / DbRange * half;
    }

    private double YToGain(double y)
    {
        double zero = (_plotTop + _plotBottom) / 2.0;
        double half = (_plotBottom - _plotTop) / 2.0;
        if (half <= 0) return 0;
        return Math.Clamp((zero - y) / half * DbRange, -DbRange, DbRange);
    }

    private static double FrequencyToX(double hz, double left, double right)
    {
        double t = Math.Log10(Math.Clamp(hz, 20.0, 20000.0) / 20.0) / 3.0;
        return left + t * (right - left);
    }

    private double XForIndex(int index)
    {
        var freqs = Frequencies;
        if (freqs == null || index < 0 || index >= freqs.Length) return _plotLeft;
        return FrequencyToX(freqs[index], _plotLeft, _plotRight);
    }

    private int BandCount => Math.Min(Gains?.Length ?? 0, Frequencies?.Length ?? 0);

    private int NearestBand(Point p)
    {
        int count = BandCount;
        if (count == 0) return -1;
        int best = -1;
        double bestDist = double.MaxValue;
        for (int i = 0; i < count; i++)
        {
            double x = XForIndex(i);
            double dx = Math.Abs(p.X - x);
            if (dx > 26 || p.Y < _plotTop - 26 || p.Y > _plotBottom + 30) continue;
            double y = GainToY(Gains![i]);
            double dy = Math.Min(Math.Abs(p.Y - y), 40.0);
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < bestDist) { bestDist = dist; best = i; }
        }
        return best;
    }

    private void OnMouseDownHandler(object sender, MouseButtonEventArgs e)
    {
        var pos = e.GetPosition(this);
        int idx = NearestBand(pos);
        if (idx < 0) return;
        if (e.ClickCount >= 2)
        {
            BandResetRequested?.Invoke(this, new BandGainEventArgs(idx, 0));
            e.Handled = true;
            return;
        }
        _dragIndex = idx;
        _hoverIndex = idx;
        CaptureMouse();
        Cursor = Cursors.SizeNS;
        EmitGain(idx, YToGain(pos.Y));
        InvalidateVisual();
        e.Handled = true;
    }

    private void OnMouseMoveHandler(object sender, MouseEventArgs e)
    {
        var pos = e.GetPosition(this);
        if (_dragIndex >= 0 && e.LeftButton == MouseButtonState.Pressed)
        {
            EmitGain(_dragIndex, YToGain(pos.Y));
            e.Handled = true;
            return;
        }
        int hover = NearestBand(pos);
        Cursor = hover >= 0 ? Cursors.SizeNS : Cursors.Arrow;
        if (hover != _hoverIndex)
        {
            _hoverIndex = hover;
            InvalidateVisual();
        }
    }

    private void OnMouseUpHandler(object sender, MouseButtonEventArgs e)
    {
        if (_dragIndex >= 0)
        {
            _dragIndex = -1;
            if (IsMouseCaptured) ReleaseMouseCapture();
            Cursor = Cursors.Arrow;
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        // Capture can be lost without a MouseUp (Alt-Tab, context switch, window deactivation).
        if (_dragIndex >= 0 || _hoverIndex >= 0 || Cursor != Cursors.Arrow)
        {
            _dragIndex = -1;
            _hoverIndex = -1;
            Cursor = Cursors.Arrow;
            InvalidateVisual();
        }
    }

    private void OnMouseWheelHandler(object sender, MouseWheelEventArgs e)
    {
        int idx = _dragIndex >= 0 ? _dragIndex : NearestBand(e.GetPosition(this));
        if (idx < 0 || Gains == null || idx >= BandCount) return;
        double step = e.Delta > 0 ? 0.5 : -0.5;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) step /= 5.0;
        double newGain = Math.Round(Math.Clamp(Gains[idx] + step, -DbRange, DbRange) * 10) / 10.0;
        BandChanged?.Invoke(this, new BandGainEventArgs(idx, newGain));
        e.Handled = true;
    }

    private void EmitGain(int index, double gain)
    {
        gain = Math.Round(Math.Clamp(gain, -DbRange, DbRange) * 10) / 10.0;
        if (index >= 0 && index < BandCount && Math.Abs(Gains![index] - gain) > 0.001)
        {
            BandChanged?.Invoke(this, new BandGainEventArgs(index, gain));
        }
    }

    private Brush Res(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 50 || h < 50) return;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var gridPen = new Pen(Res("ChartGridBrush", GridBrush), 1.1);
        var guidePen = new Pen(Res("ChartGuideBrush", GuideBrush), 3.2);
        var axisBrush = Res("ChartAxisTextBrush", AxisLabelBrush);
        var bandBrush = Res("ChartBandTextBrush", BandLabelBrush);
        var curveBrush = Res("ChartCurveBrush", CurveBrush);
        var curveColor = curveBrush is SolidColorBrush ccb ? ccb.Color : Color.FromRgb(0x2F, 0x86, 0xFD);
        var curvePen = new Pen(curveBrush, 3.0) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var handleBrush = Res("ChartHandleFillBrush", HandleFill);
        var handlePen = new Pen(curveBrush, 3.6);
        var stemStart = Res("ChartStemStartBrush", new SolidColorBrush(Color.FromRgb(0x0E, 0x74, 0xFC)));
        var stemEnd = Res("ChartStemEndBrush", new SolidColorBrush(Color.FromRgb(0x4C, 0x9C, 0xFF)));
        var stemGrad = new LinearGradientBrush { StartPoint = new Point(0, 1), EndPoint = new Point(0, 0) };
        stemGrad.GradientStops.Add(new GradientStop(stemStart is SolidColorBrush ss ? ss.Color : Color.FromRgb(0x0E, 0x74, 0xFC), 0));
        stemGrad.GradientStops.Add(new GradientStop(stemEnd is SolidColorBrush se ? se.Color : Color.FromRgb(0x4C, 0x9C, 0xFF), 1));
        stemGrad.Freeze();
        var stemPen = new Pen(stemGrad, 7.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        _plotLeft = 84;
        _plotRight = w - 18;
        _plotTop = Math.Max(22, h * 0.062);
        _plotBottom = Math.Max(_plotTop + 80, h - Math.Max(50, h * 0.135));

        int count = BandCount;
        var gains = Gains ?? Array.Empty<double>();
        var freqs = Frequencies ?? Array.Empty<double>();

        // Vertical guide lines behind each band
        for (int i = 0; i < count; i++)
        {
            double x = FrequencyToX(freqs[i], _plotLeft, _plotRight);
            dc.DrawLine(guidePen, new Point(x, _plotTop + 2), new Point(x, _plotBottom));
        }

        // Horizontal dB grid lines + labels
        for (int i = 0; i <= GridSteps; i++)
        {
            double gain = DbRange - i * (2 * DbRange / GridSteps);
            double y = GainToY(gain);
            dc.DrawLine(gridPen, new Point(_plotLeft, y), new Point(_plotRight, y));
            string label = gain > 0 ? $"+{gain:0} dB" : gain < 0 ? $"{Math.Abs(gain):0} dB".Insert(0, "−") : "0 dB";
            var ft = Text(label, 17, UiFonts.Medium, axisBrush, dpi);
            dc.DrawText(ft, new Point(_plotLeft - 16 - ft.Width, y - ft.Height / 2.0));
        }

        // Area fill under the response curve down to the bottom of the plot
        var curve = Curve;
        if (curve != null && curve.Length >= 2)
        {
            var fillGeo = new StreamGeometry();
            using (var ctx = fillGeo.Open())
            {
                ctx.BeginFigure(new Point(_plotLeft, _plotBottom), true, true);
                for (int i = 0; i < curve.Length; i++)
                {
                    double t = (double)i / (curve.Length - 1);
                    double x = _plotLeft + t * (_plotRight - _plotLeft);
                    double y = GainToY(double.IsFinite(curve[i]) ? curve[i] : 0);
                    ctx.LineTo(new Point(x, y), true, false);
                }
                ctx.LineTo(new Point(_plotRight, _plotBottom), true, false);
            }
            fillGeo.Freeze();
            var fill = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(0, _plotTop),
                EndPoint = new Point(0, _plotBottom)
            };
            fill.GradientStops.Add(new GradientStop(Color.FromArgb(64, curveColor.R, curveColor.G, curveColor.B), 0.0));
            fill.GradientStops.Add(new GradientStop(Color.FromArgb(34, curveColor.R, curveColor.G, curveColor.B), 0.5));
            fill.GradientStops.Add(new GradientStop(Color.FromArgb(10, curveColor.R, curveColor.G, curveColor.B), 1.0));
            fill.Freeze();
            dc.DrawGeometry(fill, null, fillGeo);

            var lineGeo = new StreamGeometry();
            using (var ctx = lineGeo.Open())
            {
                for (int i = 0; i < curve.Length; i++)
                {
                    double t = (double)i / (curve.Length - 1);
                    double x = _plotLeft + t * (_plotRight - _plotLeft);
                    double y = GainToY(double.IsFinite(curve[i]) ? curve[i] : 0);
                    if (i == 0) ctx.BeginFigure(new Point(x, y), false, false);
                    else ctx.LineTo(new Point(x, y), true, true);
                }
            }
            lineGeo.Freeze();
            dc.DrawGeometry(null, curvePen, lineGeo);
        }

        // Stems + handles + frequency labels
        for (int i = 0; i < count; i++)
        {
            double x = FrequencyToX(freqs[i], _plotLeft, _plotRight);
            double y = GainToY(gains[i]);
            bool active = i == _dragIndex || i == _hoverIndex;
            dc.DrawLine(stemPen, new Point(x, _plotBottom), new Point(x, y));

            double radius = count > 20 ? 6.6 : count > 12 ? 8.6 : 11.0;
            dc.DrawEllipse(active ? HandleActiveGlow : HandleGlow, null, new Point(x, y), radius + 4, radius + 4);
            var hp = new Pen(HandlePenBrush, count > 20 ? 2.6 : count > 12 ? 3.0 : 3.6);
            dc.DrawEllipse(handleBrush, hp, new Point(x, y), radius, radius);

            // Stagger frequency labels for 15/31 bands to avoid overlap.
            int step = count <= 10 ? 1 : count <= 15 ? 2 : 3;
            if (i % step == 0 && i <= count - 1 - (step == 2 ? 1 : step == 3 ? 2 : 0))
            {
                string label = DspConstants.FormatFrequency(freqs[i]);
                double fs = count > 20 ? 10.5 : count > 12 ? 13.0 : 16.0;
                var ft = Text(label, fs, UiFonts.Medium, bandBrush, dpi);
                dc.DrawText(ft, new Point(x - ft.Width / 2.0, _plotBottom + 13));
            }
        }
    }

    private static FormattedText Text(string text, double size, Typeface typeface, Brush brush, double dpi) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush, dpi);
}
