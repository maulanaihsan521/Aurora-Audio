using AuroraAudio.Core.Layout;

namespace AuroraAudio.Tests;

public sealed class MetricStripLayoutTests
{
    [Fact]
    public void Split_EmptyStrip_ReturnsNoRows()
    {
        var rows = MetricStripLayout.Split(Array.Empty<double>(), 500, 14);

        Assert.Empty(rows);
        Assert.True(MetricStripLayout.FitsSingleRow(Array.Empty<double>(), 500, 14));
    }

    [Fact]
    public void Split_AllItemsFit_ReturnsSingleRowWithSpacing()
    {
        double[] widths = { 92, 90, 128, 120, 104 };

        var rows = MetricStripLayout.Split(widths, 700, 14);

        var row = Assert.Single(rows);
        Assert.Equal(0, row.Start);
        Assert.Equal(5, row.Count);
        Assert.Equal(widths.Sum() + 14 * 4, row.Width, 3);
        Assert.True(MetricStripLayout.FitsSingleRow(widths, 700, 14));
    }

    [Fact]
    public void Split_ExactBoundary_FitsSingleRowWithinTolerance()
    {
        double[] widths = { 100, 100, 100 };

        var rows = MetricStripLayout.Split(widths, 320, 10);
        var rowsNear = MetricStripLayout.Split(widths, 320.005, 10);

        Assert.Single(rows);
        Assert.Single(rowsNear);
        Assert.True(MetricStripLayout.FitsSingleRow(widths, 320, 10));
    }

    [Fact]
    public void Split_TooNarrow_WrapsInOrderWithoutLosingItems()
    {
        double[] widths = { 100, 100, 100, 100, 100 };

        var rows = MetricStripLayout.Split(widths, 220, 10);

        Assert.False(MetricStripLayout.FitsSingleRow(widths, 220, 10));
        Assert.Equal(3, rows.Count);
        Assert.Equal(new MetricRow(0, 2, 210), rows[0]);
        Assert.Equal(new MetricRow(2, 2, 210), rows[1]);
        Assert.Equal(new MetricRow(4, 1, 100), rows[2]);
        Assert.Equal(widths.Length, rows.Sum(r => r.Count));
        Assert.Equal(0, rows[0].Start);
        Assert.Equal(2, rows[1].Start);
        Assert.Equal(4, rows[2].Start);
    }

    [Fact]
    public void Split_SingleOversizedItem_GetsItsOwnRow()
    {
        double[] widths = { 300, 50, 50 };

        var rows = MetricStripLayout.Split(widths, 200, 10);

        Assert.Equal(2, rows.Count);
        Assert.Equal(new MetricRow(0, 1, 300), rows[0]);
        Assert.Equal(new MetricRow(1, 2, 110), rows[1]);
    }

    [Fact]
    public void Split_UnboundedWidth_KeepsEverythingOnOneRow()
    {
        double[] widths = { 100, 100, 100, 100, 100 };

        var rows = MetricStripLayout.Split(widths, double.PositiveInfinity, 14);

        var row = Assert.Single(rows);
        Assert.Equal(5, row.Count);
        Assert.Equal(500 + 14 * 4, row.Width, 3);
    }

    [Fact]
    public void Split_NegativeSpacing_TreatedAsZero()
    {
        double[] widths = { 80, 80 };

        var rows = MetricStripLayout.Split(widths, 160, -20);

        var row = Assert.Single(rows);
        Assert.Equal(160, row.Width, 3);
    }
}
