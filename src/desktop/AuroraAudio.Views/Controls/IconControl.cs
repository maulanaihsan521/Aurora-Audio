using System.Collections.Concurrent;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using AuroraAudio.Core.Models;

namespace AuroraAudio.Views.Controls;

/// <summary>
/// Lightweight vector icon renderer (24x24 grid). Foreground is an AddOwner of
/// TextElement.Foreground so icons inherit colour from their parent control.
/// </summary>
public sealed class IconControl : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(IconKind), typeof(IconControl),
        new FrameworkPropertyMetadata(IconKind.None, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(IconControl), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(IconControl),
        new FrameworkPropertyMetadata(2.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly ConcurrentDictionary<string, Geometry> GeometryCache = new();

    public IconKind Kind
    {
        get => (IconKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public IconControl()
    {
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        Width = 20;
        Height = 20;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) ? 20 : availableSize.Width;
        double h = double.IsInfinity(availableSize.Height) ? 20 : availableSize.Height;
        return new Size(Math.Min(w, 64), Math.Min(h, 64));
    }

    private static Geometry Geo(string data) =>
        GeometryCache.GetOrAdd(data, d => Geometry.Parse(d).GetAsFrozen() as Geometry ?? Geometry.Parse(d));

    protected override void OnRender(DrawingContext dc)
    {
        if (Kind == IconKind.None || ActualWidth <= 0 || ActualHeight <= 0) return;
        double size = Math.Min(ActualWidth, ActualHeight);
        double scale = size / 24.0;
        var brush = Foreground ?? Brushes.Black;
        var pen = new Pen(brush, StrokeThickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };

        dc.PushTransform(new TranslateTransform((ActualWidth - size) / 2.0, (ActualHeight - size) / 2.0));
        dc.PushTransform(new ScaleTransform(scale, scale));

        switch (Kind)
        {
            case IconKind.Home:
                dc.DrawGeometry(null, pen, Geo("M3 11 L12 3 L21 11 M5.5 9.5 V20 H18.5 V9.5 M9.5 20 V14 H14.5 V20"));
                break;
            case IconKind.Equalizer:
            case IconKind.Wave:
                DrawRoundLine(dc, brush, 6, 8.5, 6, 16.5, 2.9);
                DrawRoundLine(dc, brush, 12, 3.5, 12, 20.5, 2.9);
                DrawRoundLine(dc, brush, 18, 9.5, 18, 15.5, 2.9);
                break;
            case IconKind.Parametric:
            case IconKind.Sliders:
                DrawLine(dc, pen, 3, 6, 21, 6); DrawLine(dc, pen, 3, 12, 21, 12); DrawLine(dc, pen, 3, 18, 21, 18);
                dc.DrawEllipse(brush, null, new Point(15, 6), 2.4, 2.4);
                dc.DrawEllipse(brush, null, new Point(8, 12), 2.4, 2.4);
                dc.DrawEllipse(brush, null, new Point(17, 18), 2.4, 2.4);
                break;
            case IconKind.Effects:
            case IconKind.Lightning:
            case IconKind.Bolt:
                dc.DrawGeometry(brush, null, Geo("M13.2 2 L4.5 13.6 H10.8 L9.8 22 L19.5 9.4 H12.8 Z"));
                break;
            case IconKind.Headphone:
            case IconKind.Headset:
                dc.DrawGeometry(null, pen, Geo("M4 14.5 V12 A8 8 0 0 1 20 12 V14.5"));
                DrawRoundLine(dc, brush, 5, 13.5, 5, 19, 3.2);
                DrawRoundLine(dc, brush, 19, 13.5, 19, 19, 3.2);
                break;
            case IconKind.Devices:
                dc.DrawGeometry(null, pen, Geo("M7 3 H17 A2 2 0 0 1 19 5 V19 A2 2 0 0 1 17 21 H7 A2 2 0 0 1 5 19 V5 A2 2 0 0 1 7 3 Z"));
                dc.DrawEllipse(null, pen, new Point(12, 14.2), 3.2, 3.2);
                dc.DrawEllipse(brush, null, new Point(12, 7.3), 1.2, 1.2);
                break;
            case IconKind.Presets:
                dc.DrawGeometry(null, pen, Geo("M12 3.2 L14.7 8.7 L20.8 9.6 L16.4 13.9 L17.4 20 L12 17.1 L6.6 20 L7.6 13.9 L3.2 9.6 L9.3 8.7 Z"));
                break;
            case IconKind.Diagnostics:
                dc.DrawGeometry(null, pen, Geo("M2.5 12.5 H7 L9.5 6.5 L13.5 17.5 L16 12.5 H21.5"));
                break;
            case IconKind.Settings:
                DrawGear(dc, pen, brush);
                break;
            case IconKind.Info:
                dc.DrawEllipse(null, pen, new Point(12, 12), 9, 9);
                dc.DrawEllipse(brush, null, new Point(12, 7.8), 1.25, 1.25);
                DrawLine(dc, pen, 12, 11, 12, 16.6);
                break;
            case IconKind.Save:
                dc.DrawGeometry(null, pen, Geo("M5 3.5 H16 L20.5 8 V18.5 A2 2 0 0 1 18.5 20.5 H5 A2 2 0 0 1 3 18.5 V5.5 A2 2 0 0 1 5 3.5 Z M7 3.5 V9 H15 V3.5 M7 20.5 V14 H17 V20.5"));
                break;
            case IconKind.Reset:
            case IconKind.Refresh:
                dc.DrawGeometry(null, pen, Geo("M20 12 A8 8 0 1 1 17.2 6.2 M20 4 V9 H15"));
                break;
            case IconKind.Music:
                DrawLine(dc, pen, 9, 17.3, 9, 5.5);
                DrawLine(dc, pen, 9, 5.5, 19, 3.5);
                DrawLine(dc, pen, 19, 3.5, 19, 15.2);
                dc.DrawEllipse(brush, null, new Point(6.3, 17.5), 2.8, 2.1);
                dc.DrawEllipse(brush, null, new Point(16.3, 15.4), 2.8, 2.1);
                break;
            case IconKind.Sun:
                dc.DrawEllipse(null, pen, new Point(12, 12), 4.0, 4.0);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    DrawLine(dc, pen, 12 + Math.Cos(a) * 7.0, 12 + Math.Sin(a) * 7.0, 12 + Math.Cos(a) * 9.4, 12 + Math.Sin(a) * 9.4);
                }
                break;
            case IconKind.Moon:
                dc.DrawGeometry(brush, null, Geo("M20.5 14.6 A8.8 8.8 0 1 1 9.4 3.5 A7.2 7.2 0 0 0 20.5 14.6 Z"));
                break;
            case IconKind.ChevronDown:
                dc.DrawGeometry(null, pen, Geo("M6 9 L12 15 L18 9"));
                break;
            case IconKind.Check:
                dc.DrawGeometry(null, pen, Geo("M5 12.5 L10 17.5 L19 7"));
                break;
            case IconKind.Plus:
                DrawLine(dc, pen, 12, 5, 12, 19);
                DrawLine(dc, pen, 5, 12, 19, 12);
                break;
            case IconKind.Trash:
                dc.DrawGeometry(null, pen, Geo("M4 7 H20 M9 7 V4 H15 V7 M6.2 7 L7.2 20 H16.8 L17.8 7 M10 11 V16 M14 11 V16"));
                break;
            case IconKind.Search:
                dc.DrawEllipse(null, pen, new Point(10.8, 10.8), 6.5, 6.5);
                DrawLine(dc, pen, 15.7, 15.7, 21, 21);
                break;
            case IconKind.Star:
                dc.DrawGeometry(null, pen, Geo("M12 3.2 L14.7 8.7 L20.8 9.6 L16.4 13.9 L17.4 20 L12 17.1 L6.6 20 L7.6 13.9 L3.2 9.6 L9.3 8.7 Z"));
                break;
            case IconKind.StarFilled:
                dc.DrawGeometry(brush, null, Geo("M12 3.2 L14.7 8.7 L20.8 9.6 L16.4 13.9 L17.4 20 L12 17.1 L6.6 20 L7.6 13.9 L3.2 9.6 L9.3 8.7 Z"));
                break;
            case IconKind.Play:
                dc.DrawGeometry(brush, null, Geo("M8 5 L19 12 L8 19 Z"));
                break;
            case IconKind.Stop:
                dc.DrawRoundedRectangle(brush, null, new Rect(6, 6, 12, 12), 2, 2);
                break;
            case IconKind.Export:
                dc.DrawGeometry(null, pen, Geo("M12 15 V3 M7.5 7.5 L12 3 L16.5 7.5 M5 14 V19 A1.5 1.5 0 0 0 6.5 20.5 H17.5 A1.5 1.5 0 0 0 19 19 V14"));
                break;
            case IconKind.Import:
                dc.DrawGeometry(null, pen, Geo("M12 3 V15 M7.5 10.5 L12 15 L16.5 10.5 M5 14 V19 A1.5 1.5 0 0 0 6.5 20.5 H17.5 A1.5 1.5 0 0 0 19 19 V14"));
                break;
            case IconKind.Speaker:
            case IconKind.Volume:
                dc.DrawGeometry(null, pen, Geo("M4 9.2 H8 L13 5 V19 L8 14.8 H4 Z"));
                if (Kind == IconKind.Speaker)
                {
                    dc.DrawGeometry(null, pen, Geo("M16 9 A4.2 4.2 0 0 1 16 15 M18.4 6.4 A7.8 7.8 0 0 1 18.4 17.6"));
                }
                else
                {
                    dc.DrawGeometry(null, pen, Geo("M16 9.5 A3.8 3.8 0 0 1 16 14.5"));
                }
                break;
            case IconKind.Shield:
                dc.DrawGeometry(null, pen, Geo("M12 3 L20 6 V11.5 C20 16.5 16.6 20 12 21 C7.4 20 4 16.5 4 11.5 V6 Z M8.5 12 L11 14.5 L15.8 9.5"));
                break;
            case IconKind.Monitor:
                dc.DrawGeometry(null, pen, Geo("M4.5 4 H19.5 A2 2 0 0 1 21.5 6 V15 A2 2 0 0 1 19.5 17 H4.5 A2 2 0 0 1 2.5 15 V6 A2 2 0 0 1 4.5 4 Z M8 21 H16 M12 17 V21"));
                break;
            case IconKind.Heart:
                dc.DrawGeometry(brush, null, Geo("M12 20.2 C7 16.2 3.5 13 3.5 8.8 A4.5 4.5 0 0 1 12 6.4 A4.5 4.5 0 0 1 20.5 8.8 C20.5 13 17 16.2 12 20.2 Z"));
                break;
            case IconKind.Close:
                DrawLine(dc, pen, 6, 6, 18, 18);
                DrawLine(dc, pen, 18, 6, 6, 18);
                break;
            case IconKind.Folder:
                dc.DrawGeometry(null, pen, Geo("M3 7 A2 2 0 0 1 5 5 H9 L11 8 H19 A2 2 0 0 1 21 10 V18 A2 2 0 0 1 19 20 H5 A2 2 0 0 1 3 18 Z"));
                break;
            case IconKind.Grid:
                dc.DrawRoundedRectangle(null, pen, new Rect(3.5, 3.5, 7, 7), 2, 2);
                dc.DrawRoundedRectangle(null, pen, new Rect(13.5, 3.5, 7, 7), 2, 2);
                dc.DrawRoundedRectangle(null, pen, new Rect(3.5, 13.5, 7, 7), 2, 2);
                dc.DrawRoundedRectangle(null, pen, new Rect(13.5, 13.5, 7, 7), 2, 2);
                break;
            case IconKind.Clock:
                dc.DrawEllipse(null, pen, new Point(12, 12), 9, 9);
                dc.DrawGeometry(null, pen, Geo("M12 7 V12 L15.5 14"));
                break;
            case IconKind.Chip:
                dc.DrawRoundedRectangle(null, pen, new Rect(6, 6, 12, 12), 2, 2);
                dc.DrawRoundedRectangle(null, pen, new Rect(9.5, 9.5, 5, 5), 1, 1);
                for (int i = 0; i < 3; i++)
                {
                    double p = 8.5 + i * 3.5;
                    DrawLine(dc, pen, p, 2.5, p, 6); DrawLine(dc, pen, p, 18, p, 21.5);
                    DrawLine(dc, pen, 2.5, p, 6, p); DrawLine(dc, pen, 18, p, 21.5, p);
                }
                break;
            case IconKind.CheckCircle:
                dc.DrawEllipse(null, pen, new Point(12, 12), 9, 9);
                dc.DrawGeometry(null, pen, Geo("M8 12.2 L11 15.2 L16.2 9.5"));
                break;
            case IconKind.AlertTriangle:
                dc.DrawGeometry(null, pen, Geo("M12 3.5 L21.5 20 H2.5 Z M12 9.5 V14 M12 17.2 V17.4"));
                break;
            case IconKind.XCircle:
                dc.DrawEllipse(null, pen, new Point(12, 12), 9, 9);
                dc.DrawGeometry(null, pen, Geo("M8.8 8.8 L15.2 15.2 M15.2 8.8 L8.8 15.2"));
                break;
            case IconKind.QuestionCircle:
                dc.DrawEllipse(null, pen, new Point(12, 12), 9, 9);
                dc.DrawGeometry(null, pen, Geo("M9.2 9.5 A2.9 2.9 0 1 1 12.2 12.4 C11.4 12.9 11.1 13.3 11.1 14.2 M11.1 17.1 V17.3"));
                break;
            case IconKind.Filter:
                dc.DrawGeometry(null, pen, Geo("M3.5 5 H20.5 L14 12.2 V19 L10 21 V12.2 Z"));
                break;
            case IconKind.Edit:
                dc.DrawGeometry(null, pen, Geo("M4 20 L8.2 19 L20 7.2 L16.8 4 L5 15.8 Z M14.5 6.3 L17.7 9.5"));
                break;
            case IconKind.Copy:
                dc.DrawGeometry(null, pen, Geo("M9 8 H19 A2 2 0 0 1 21 10 V19 A2 2 0 0 1 19 21 H9 A2 2 0 0 1 7 19 V10 A2 2 0 0 1 9 8 Z M5 16 H4 A1 1 0 0 1 3 15 V5 A1 1 0 0 1 4 4 H14 A1 1 0 0 1 15 5 V6"));
                break;
            case IconKind.Power:
                dc.DrawGeometry(null, pen, Geo("M12 3 V11 M7.2 6.2 A8 8 0 1 0 16.8 6.2"));
                break;
            case IconKind.ArrowRight:
                dc.DrawGeometry(null, pen, Geo("M4 12 H20 M14.5 6.5 L20 12 L14.5 17.5"));
                break;
            case IconKind.Database:
                dc.DrawEllipse(null, pen, new Point(12, 5.5), 7.5, 2.8);
                dc.DrawGeometry(null, pen, Geo("M4.5 5.5 V18.5 C4.5 20 7.9 21.3 12 21.3 C16.1 21.3 19.5 20 19.5 18.5 V5.5 M4.5 12 C4.5 13.5 7.9 14.8 12 14.8 C16.1 14.8 19.5 13.5 19.5 12"));
                break;
        }

        dc.Pop();
        dc.Pop();
    }

    private static void DrawLine(DrawingContext dc, Pen pen, double x1, double y1, double x2, double y2)
        => dc.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));

    private static void DrawRoundLine(DrawingContext dc, Brush brush, double x1, double y1, double x2, double y2, double thickness)
    {
        var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));
    }

    private static void DrawGear(DrawingContext dc, Pen pen, Brush brush)
    {
        dc.DrawEllipse(null, pen, new Point(12, 12), 6.2, 6.2);
        dc.DrawEllipse(null, pen, new Point(12, 12), 2.4, 2.4);
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4.0 + Math.PI / 8.0;
            double c = Math.Cos(a), s = Math.Sin(a);
            var p1 = new Point(12 + c * 7.6, 12 + s * 7.6);
            var p2 = new Point(12 + c * 10.2, 12 + s * 10.2);
            dc.DrawLine(new Pen(brush, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, p1, p2);
        }
    }
}
