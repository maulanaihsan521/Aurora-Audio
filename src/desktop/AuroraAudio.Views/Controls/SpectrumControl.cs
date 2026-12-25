using System.Windows;
using System.Windows.Media;

namespace AuroraAudio.Views.Controls;

/// <summary>Live 64-bin spectrum bars fed from the native loopback analyzer.</summary>
public sealed class SpectrumControl : FrameworkElement
{
    public static readonly DependencyProperty BinsProperty = DependencyProperty.Register(
        nameof(Bins), typeof(float[]), typeof(SpectrumControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnBinsChanged));

    public float[]? Bins { get => (float[]?)GetValue(BinsProperty); set => SetValue(BinsProperty, value); }

    private readonly double[] _display = new double[64];
    private bool _initialized;

    // Cached theme resources; rebuilt only when the resolved brush instances change.
    private Brush? _cachedTrack, _cachedAccent, _cachedAccent2, _cachedGrid;
    private Pen? _baselinePen;
    private LinearGradientBrush? _barGrad;

    private static void OnBinsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var c = (SpectrumControl)d;
        c.UpdateBars();
        c.InvalidateVisual();
    }

    private void UpdateBars()
    {
        var bins = Bins;
        if (bins == null) return;
        int n = Math.Min(64, bins.Length);
        for (int i = 0; i < 64; i++)
        {
            double target = i < n && float.IsFinite(bins[i]) ? Math.Clamp((bins[i] + 90.0) / 80.0, 0.0, 1.0) : 0.0;
            if (!_initialized) _display[i] = target;
            else if (target >= _display[i]) _display[i] = target;
            else _display[i] += (target - _display[i]) * 0.22;
        }
        _initialized = true;
    }

    private static readonly Brush FallbackTrack = Frozen(new SolidColorBrush(Color.FromRgb(0xE4, 0xEC, 0xFB)));
    private static readonly Brush FallbackAccent = Frozen(new SolidColorBrush(Color.FromRgb(0x2F, 0x86, 0xFD)));
    private static readonly Brush FallbackAccent2 = Frozen(new SolidColorBrush(Color.FromRgb(0x6C, 0xB0, 0xFF)));
    private static readonly Brush FallbackGrid = Frozen(new SolidColorBrush(Color.FromRgb(0xD8, 0xE2, 0xF6)));

    private static Brush Frozen(Brush b) { b.Freeze(); return b; }

    private Brush Res(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

    private void EnsureResources()
    {
        var track = Res("SpectrumTrackBrush", FallbackTrack);
        var accent = Res("AccentBrush", FallbackAccent);
        var accent2 = Res("AccentLightBrush", FallbackAccent2);
        var grid = Res("ChartGridBrush", FallbackGrid);
        if (ReferenceEquals(track, _cachedTrack) && ReferenceEquals(accent, _cachedAccent) &&
            ReferenceEquals(accent2, _cachedAccent2) && ReferenceEquals(grid, _cachedGrid) &&
            _baselinePen != null && _barGrad != null)
        {
            return;
        }
        _cachedTrack = track;
        _cachedAccent = accent;
        _cachedAccent2 = accent2;
        _cachedGrid = grid;

        var baseline = new Pen(grid, 1);
        baseline.Freeze();
        _baselinePen = baseline;

        var c1 = accent is SolidColorBrush s1 ? s1.Color : Color.FromRgb(0x2F, 0x86, 0xFD);
        var c2 = accent2 is SolidColorBrush s2 ? s2.Color : Color.FromRgb(0x6C, 0xB0, 0xFF);
        var grad = new LinearGradientBrush { StartPoint = new Point(0, 1), EndPoint = new Point(0, 0) };
        grad.GradientStops.Add(new GradientStop(c1, 0));
        grad.GradientStops.Add(new GradientStop(c2, 1));
        grad.Freeze();
        _barGrad = grad;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 20 || h < 20) return;
        EnsureResources();
        var track = _cachedTrack!;
        var baselinePen = _baselinePen!;
        var grad = _barGrad!;

        dc.DrawLine(baselinePen, new Point(0, h - 1), new Point(w, h - 1));

        int count = 64;
        double gap = w < 500 ? 3 : 4.5;
        double barW = Math.Max(2.0, (w - gap * (count - 1)) / count);
        double radius = Math.Min(barW / 2, 2.5);

        for (int i = 0; i < count; i++)
        {
            double x = i * (barW + gap);
            double minH = 4;
            double barH = minH + Math.Max(0.0, _display[i]) * (h - minH - 4);
            // Track background peak cap
            dc.DrawRoundedRectangle(track, null, new Rect(x, h - barH - 1, barW, barH), radius, radius);
            if (_display[i] > 0.015)
            {
                dc.DrawRoundedRectangle(grad, null, new Rect(x, h - barH, barW, barH), radius, radius);
            }
        }
    }
}
