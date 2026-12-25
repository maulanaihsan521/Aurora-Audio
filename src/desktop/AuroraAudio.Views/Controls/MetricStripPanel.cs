using System.Windows;
using System.Windows.Controls;
using AuroraAudio.Core.Layout;

namespace AuroraAudio.Views.Controls;

/// <summary>
/// Lays out a short strip of metric cells (label + value). When every cell fits on one line the
/// cells are spread as equal columns, matching the reference dashboard layout. When the card is
/// too narrow (small windows, high DPI scaling) the cells wrap onto additional rows instead of
/// overlapping each other.
/// </summary>
public sealed class MetricStripPanel : Panel
{
    public static readonly DependencyProperty ColumnSpacingProperty = DependencyProperty.Register(
        nameof(ColumnSpacing), typeof(double), typeof(MetricStripPanel),
        new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty RowSpacingProperty = DependencyProperty.Register(
        nameof(RowSpacing), typeof(double), typeof(MetricStripPanel),
        new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double ColumnSpacing
    {
        get => (double)GetValue(ColumnSpacingProperty);
        set => SetValue(ColumnSpacingProperty, value);
    }

    public double RowSpacing
    {
        get => (double)GetValue(RowSpacingProperty);
        set => SetValue(RowSpacingProperty, value);
    }

    private readonly List<double> _widths = new();
    private readonly List<MetricRow> _rows = new();

    protected override Size MeasureOverride(Size availableSize)
    {
        int n = InternalChildren.Count;
        if (n == 0) return new Size(0, 0);

        _widths.Clear();
        double sumWidth = 0;
        double maxHeight = 0;
        for (int i = 0; i < n; i++)
        {
            UIElement child = InternalChildren[i];
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            double w = child.DesiredSize.Width;
            _widths.Add(w);
            sumWidth += w;
            maxHeight = Math.Max(maxHeight, child.DesiredSize.Height);
        }

        double spacing = Math.Max(0, ColumnSpacing);
        double availableWidth = availableSize.Width;
        bool unbounded = double.IsInfinity(availableWidth);
        if (unbounded || MetricStripLayout.FitsSingleRow(_widths, availableWidth, spacing))
        {
            double singleRowWidth = sumWidth + spacing * (n - 1);
            return new Size(unbounded ? singleRowWidth : availableWidth, maxHeight);
        }

        _rows.Clear();
        _rows.AddRange(MetricStripLayout.Split(_widths, availableWidth, spacing));
        double height = RowSpacingOrZero() * (_rows.Count - 1);
        foreach (var row in _rows)
        {
            double rowHeight = 0;
            for (int i = row.Start; i < row.Start + row.Count; i++)
                rowHeight = Math.Max(rowHeight, InternalChildren[i].DesiredSize.Height);
            height += rowHeight;
        }
        return new Size(availableWidth, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int n = InternalChildren.Count;
        if (n == 0) return finalSize;

        _widths.Clear();
        for (int i = 0; i < n; i++) _widths.Add(InternalChildren[i].DesiredSize.Width);

        double spacing = Math.Max(0, ColumnSpacing);
        if (MetricStripLayout.FitsSingleRow(_widths, finalSize.Width, spacing))
        {
            // Spread the spare width evenly on top of each cell's natural width so text never
            // overlaps a neighbour even when one cell (e.g. "Frames 94.208 frame") is wider
            // than the average column.
            double required = RowTotal(_widths, spacing);
            double extra = Math.Max(0, (finalSize.Width - required) / n);
            double x = 0;
            for (int i = 0; i < n; i++)
            {
                double w = _widths[i] + extra;
                InternalChildren[i].Arrange(new Rect(x, 0, w, finalSize.Height));
                x += w + spacing;
            }
            return finalSize;
        }

        _rows.Clear();
        _rows.AddRange(MetricStripLayout.Split(_widths, finalSize.Width, spacing));

        double totalHeight = RowSpacingOrZero() * (_rows.Count - 1);
        var rowHeights = new double[_rows.Count];
        for (int r = 0; r < _rows.Count; r++)
        {
            var row = _rows[r];
            double rowHeight = 0;
            for (int i = row.Start; i < row.Start + row.Count; i++)
                rowHeight = Math.Max(rowHeight, InternalChildren[i].DesiredSize.Height);
            rowHeights[r] = rowHeight;
            totalHeight += rowHeight;
        }

        double y = Math.Max(0, (finalSize.Height - totalHeight) / 2);
        for (int r = 0; r < _rows.Count; r++)
        {
            var row = _rows[r];
            double x = 0;
            for (int i = row.Start; i < row.Start + row.Count; i++)
            {
                double w = _widths[i];
                InternalChildren[i].Arrange(new Rect(x, y, w, rowHeights[r]));
                x += w + spacing;
            }
            y += rowHeights[r] + RowSpacingOrZero();
        }
        return finalSize;
    }

    private static double RowTotal(IReadOnlyList<double> widths, double spacing)
    {
        double total = 0;
        for (int i = 0; i < widths.Count; i++) total += widths[i];
        return total + spacing * Math.Max(0, widths.Count - 1);
    }

    private double RowSpacingOrZero() => Math.Max(0, RowSpacing);
}
