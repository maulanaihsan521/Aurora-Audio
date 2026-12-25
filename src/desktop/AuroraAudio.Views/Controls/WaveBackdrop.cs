using System.Windows;
using System.Windows.Media;

namespace AuroraAudio.Views.Controls;

/// <summary>Decorative layered waves used on the sidebar status card (purely visual).</summary>
public sealed class WaveBackdrop : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 20 || h < 20) return;

        var accent = TryFindResource("AccentBrush") as SolidColorBrush;
        Color c = accent?.Color ?? Color.FromRgb(0x2F, 0x86, 0xFD);

        DrawWave(dc, w, h, 0.46, 0.10, 0.55, 0.6, Color.FromArgb(70, c.R, c.G, c.B));
        DrawWave(dc, w, h, 0.62, 0.14, 1.15, 2.1, Color.FromArgb(95, c.R, c.G, c.B));
        DrawWave(dc, w, h, 0.80, 0.10, 0.85, 4.4, Color.FromArgb(140, 190, 220, 255));
    }

    private static void DrawWave(DrawingContext dc, double w, double h, double baseLevel, double amplitude, double cycles, double phase, Color color)
    {
        const int steps = 64;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, h), true, true);
            for (int i = 0; i <= steps; i++)
            {
                double t = (double)i / steps;
                double x = t * w;
                double y = h * (baseLevel - amplitude * 0.5) - Math.Sin(t * cycles * Math.PI * 2 + phase) * h * amplitude * 0.5
                           - Math.Sin(t * cycles * Math.PI * 3.1 + phase * 0.7) * h * amplitude * 0.18;
                ctx.LineTo(new Point(x, y), true, false);
            }
            ctx.LineTo(new Point(w, h), true, false);
        }
        geo.Freeze();
        var brush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, h)
        };
        brush.GradientStops.Add(new GradientStop(color, 0));
        var endColor = Color.FromArgb((byte)Math.Min(255, color.A + 30), 255, 255, 255);
        brush.GradientStops.Add(new GradientStop(endColor, 0.55));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(28, color.R, color.G, color.B), 1));
        brush.Freeze();
        dc.DrawGeometry(brush, null, geo);
    }
}
