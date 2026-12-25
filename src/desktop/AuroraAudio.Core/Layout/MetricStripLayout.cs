namespace AuroraAudio.Core.Layout;

/// <summary>One row produced by <see cref="MetricStripLayout.Split"/>: first child index, child count and used width.</summary>
public readonly record struct MetricRow(int Start, int Count, double Width);

/// <summary>
/// Pure row-breaking math for the dashboard metric strip. Shared by the WPF panel and unit tests so
/// the "spread on one row / wrap when narrow" decision can be verified without a UI thread.
/// </summary>
public static class MetricStripLayout
{
    private const double Tolerance = 0.01;

    /// <summary>
    /// Greedily packs item widths into rows. Items keep their order, a row never exceeds
    /// <paramref name="availableWidth"/> unless it holds a single item wider than the row.
    /// </summary>
    public static List<MetricRow> Split(IReadOnlyList<double> widths, double availableWidth, double columnSpacing)
    {
        var rows = new List<MetricRow>();
        if (widths.Count == 0) return rows;

        double spacing = Math.Max(0, columnSpacing);
        int start = 0;
        double used = 0;

        for (int i = 0; i < widths.Count; i++)
        {
            double w = Math.Max(0, widths[i]);
            double needed = i == start ? w : used + spacing + w;
            bool overflows = i > start && !double.IsInfinity(availableWidth) && needed > availableWidth + Tolerance;
            if (overflows)
            {
                rows.Add(new MetricRow(start, i - start, used));
                start = i;
                used = w;
            }
            else
            {
                used = needed;
            }
        }

        rows.Add(new MetricRow(start, widths.Count - start, used));
        return rows;
    }

    /// <summary>True when every item fits on a single row (the strip then spreads them as equal columns).</summary>
    public static bool FitsSingleRow(IReadOnlyList<double> widths, double availableWidth, double columnSpacing)
        => widths.Count == 0 || Split(widths, availableWidth, columnSpacing).Count == 1;
}
