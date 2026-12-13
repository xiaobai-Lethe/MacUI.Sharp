using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave4;

public sealed class ChartsTests
{
    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width = 520f,
        float height = 300f,
        MacTheme? theme = null)
    {
        if (theme != null)
            element.LocalTheme = theme;

        element.Measure(new MacSize(width, height));
        element.Arrange(new MacRect(0f, 0f, width, height));

        var canvas = new RecordingCanvas();
        element.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    private static MacChart CreateMultiSeriesChart(MacChartType chartType)
    {
        var chart = new MacChart(
            title: "Telemetry Overview",
            subtitle: "Quarterly Performance",
            chartType: chartType)
        {
            ShowLegend = true,
            ShowGridLines = true,
            ShowTooltipOnHover = true,
            ShowDataPoints = true,
            ValueFormat = "0.##"
        };

        chart
            .AddSeries("Revenue", new[]
            {
                new MacChartPoint("Q1", 120),
                new MacChartPoint("Q2", 185),
                new MacChartPoint("Q3", 240),
                new MacChartPoint("Q4", 310)
            }, MacSystemColors.SystemBlue.Light)
            .AddSeries("Operating", new[]
            {
                new MacChartPoint("Q1", 70),
                new MacChartPoint("Q2", 95),
                new MacChartPoint("Q3", 115),
                new MacChartPoint("Q4", 140)
            }, MacSystemColors.SystemGreen.Light);

        return chart;
    }

    private static MacChart CreateSingleSeriesPieChart(MacChartType chartType)
    {
        var chart = new MacChart(
            title: "Storage Breakdown",
            subtitle: "Apple Silicon SSD",
            chartType: chartType)
        {
            ShowLegend = true,
            ShowTooltipOnHover = true,
            DonutInnerRatio = 0.58f
        };

        chart.AddSeries("Disk", new[]
        {
            new MacChartPoint("Apps", 120, MacSystemColors.SystemBlue.Light),
            new MacChartPoint("Media", 85, MacSystemColors.SystemPurple.Light),
            new MacChartPoint("Docs", 45, MacSystemColors.SystemGreen.Light),
            new MacChartPoint("System", 50, MacSystemColors.SystemOrange.Light)
        });

        return chart;
    }

    // -------------------------------------------------------------------------
    // 1. MacChartScaleMath.ComputeNiceScale (Small, Large, Negative, Zero)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacChartScaleMath_ComputeNiceScale_ProducesCleanFriendlyTicksAcrossRanges()
    {
        // Small fractional range
        MacChartScaleMath.NiceAxisScale small = MacChartScaleMath.ComputeNiceScale(0.02, 0.87, targetTickCount: 5, includeZero: true);
        Assert.Equal(0d, small.Min, precision: 6);
        Assert.True(small.Max >= 0.87d);
        Assert.True(small.Step > 0d);
        Assert.True(small.Ticks.Count >= 3);
        Assert.Equal(small.Min, small.Ticks[0], precision: 6);
        Assert.Equal(small.Max, small.Ticks[small.Ticks.Count - 1], precision: 6);
        AssertMonotonicEvenTicks(small);

        // Large magnitude range (millions)
        MacChartScaleMath.NiceAxisScale large = MacChartScaleMath.ComputeNiceScale(125_000, 4_820_000, targetTickCount: 5, includeZero: true);
        Assert.Equal(0d, large.Min, precision: 4);
        Assert.True(large.Max >= 4_820_000d);
        Assert.True(large.Step >= 500_000d);
        AssertMonotonicEvenTicks(large);

        // Negative-only and mixed negative-to-positive ranges
        MacChartScaleMath.NiceAxisScale negOnly = MacChartScaleMath.ComputeNiceScale(-84, -12, targetTickCount: 5, includeZero: true);
        Assert.True(negOnly.Min <= -84d);
        Assert.Equal(0d, negOnly.Max, precision: 6);
        AssertMonotonicEvenTicks(negOnly);

        MacChartScaleMath.NiceAxisScale mixed = MacChartScaleMath.ComputeNiceScale(-37, 63, targetTickCount: 5, includeZero: true);
        Assert.True(mixed.Min <= -37d);
        Assert.True(mixed.Max >= 63d);
        Assert.Contains(mixed.Ticks, t => Math.Abs(t) < 1e-9);
        AssertMonotonicEvenTicks(mixed);

        // Zero / degenerate constant range
        MacChartScaleMath.NiceAxisScale zeroRange = MacChartScaleMath.ComputeNiceScale(0, 0, targetTickCount: 5, includeZero: true);
        Assert.Equal(0d, zeroRange.Min, precision: 6);
        Assert.True(zeroRange.Max > 0d);
        Assert.True(zeroRange.Step > 0d);
        AssertMonotonicEvenTicks(zeroRange);

        // Constant non-zero range without zero anchor
        MacChartScaleMath.NiceAxisScale constNoZero = MacChartScaleMath.ComputeNiceScale(50, 50, targetTickCount: 5, includeZero: false);
        Assert.True(constNoZero.Min < 50d);
        Assert.True(constNoZero.Max > 50d);
        AssertMonotonicEvenTicks(constNoZero);

        // Coordinate mapping endpoint accuracy
        double yMin = MacChartScaleMath.MapValueToCoordinate(0d, 0d, 100d, plotBottom: 200f, plotTop: 20f);
        double yMax = MacChartScaleMath.MapValueToCoordinate(100d, 0d, 100d, plotBottom: 200f, plotTop: 20f);
        double yMid = MacChartScaleMath.MapValueToCoordinate(50d, 0d, 100d, plotBottom: 200f, plotTop: 20f);
        Assert.Equal(200d, yMin, precision: 4);
        Assert.Equal(20d, yMax, precision: 4);
        Assert.Equal(110d, yMid, precision: 4);
    }

    private static void AssertMonotonicEvenTicks(MacChartScaleMath.NiceAxisScale scale)
    {
        Assert.True(scale.Ticks.Count >= 2);
        for (int i = 1; i < scale.Ticks.Count; i++)
        {
            double delta = scale.Ticks[i] - scale.Ticks[i - 1];
            Assert.True(delta > 0d, "Axis ticks must be strictly increasing.");
            Assert.InRange(delta, scale.Step * 0.999, scale.Step * 1.001);
        }
    }

    // -------------------------------------------------------------------------
    // 2. MacChart: All 6 Chart Types in Light Classic & Dark Liquid Glass
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(MacChartType.Line)]
    [InlineData(MacChartType.Area)]
    [InlineData(MacChartType.Bar)]
    [InlineData(MacChartType.StackedBar)]
    [InlineData(MacChartType.Pie)]
    [InlineData(MacChartType.Donut)]
    public void MacChart_AllSixChartTypes_RenderCleanlyAcrossLightClassicAndDarkLiquidGlass(MacChartType chartType)
    {
        MacChart chart = chartType == MacChartType.Pie || chartType == MacChartType.Donut
            ? CreateSingleSeriesPieChart(chartType)
            : CreateMultiSeriesChart(chartType);

        RecordingCanvas lightClassic = LayoutAndRender(
            chart,
            540f,
            320f,
            MacTheme.Light(MacVisualStyle.Classic));

        RecordingCanvas darkGlass = LayoutAndRender(
            chart,
            540f,
            320f,
            MacTheme.Dark(MacVisualStyle.LiquidGlass));

        Assert.True(darkGlass.HasCommand("DrawBackdropBlur"));

        if (chartType == MacChartType.Line || chartType == MacChartType.Area)
        {
            Assert.Contains(lightClassic.Records, r => r.Command == "DrawText" && r.Detail == "Telemetry Overview");
            Assert.Contains(lightClassic.Records, r => r.Command == "DrawText" && r.Detail == "Q1");
            Assert.Contains(lightClassic.Records, r => r.Command == "DrawText" && r.Detail == "Revenue");
            // Area draws both translucent area fill paths and curve stroke paths (2 fills + 2 strokes = 4 paths)
            int expectedPaths = chartType == MacChartType.Area ? 4 : 2;
            Assert.True(lightClassic.CountCommands("DrawPath") >= expectedPaths);
            Assert.True(darkGlass.CountCommands("DrawPath") >= expectedPaths);
        }
        else if (chartType == MacChartType.Bar || chartType == MacChartType.StackedBar)
        {
            Assert.Contains(lightClassic.Records, r => r.Command == "DrawText" && r.Detail == "Telemetry Overview");
            Assert.Contains(lightClassic.Records, r => r.Command == "DrawText" && r.Detail == "Q4");
            // 4 categories * 2 series = 8 bars/segments plus surface + legend pills
            Assert.True(lightClassic.CountCommands("DrawRoundRect") >= 8);
            Assert.True(darkGlass.CountCommands("DrawRoundRect") >= 8);
        }
        else if (chartType == MacChartType.Pie || chartType == MacChartType.Donut)
        {
            Assert.Contains(lightClassic.Records, r => r.Command == "DrawText" && r.Detail == "Storage Breakdown");
            Assert.Contains(lightClassic.Records, r => r.Command == "DrawText" && r.Detail == "Apps");
            // 4 slices rendered as cubic Bezier vector paths
            Assert.Equal(4, lightClassic.CountCommands("DrawPath"));
            Assert.Equal(4, darkGlass.CountCommands("DrawPath"));

            if (chartType == MacChartType.Donut)
            {
                // Donut center KPI displays total (120 + 85 + 45 + 50 = 300) and "Total" caption
                Assert.Contains(lightClassic.Records, r => r.Command == "DrawText" && r.Detail == "300");
                Assert.Contains(lightClassic.Records, r => r.Command == "DrawText" && r.Detail == "Total");
            }
        }
    }

    // -------------------------------------------------------------------------
    // 3. Series Visibility Toggling (Programmatic + Interactive Legend Click)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacChart_SeriesVisibilityToggle_UpdatesRenderedGeometryAndHandlesAllHiddenState()
    {
        MacChart chart = CreateMultiSeriesChart(MacChartType.Line);
        MacTheme lightClassic = MacTheme.Light(MacVisualStyle.Classic);

        // Count curve paths (2D paths with non-zero width & height, excluding 1D horizontal dashed gridlines)
        static int CountSeriesCurvePaths(RecordingCanvas c) =>
            c.Records.Count(r => r.Command == "DrawPath" && r.Bounds.Width > 10f && r.Bounds.Height > 5f);

        RecordingCanvas bothVisible = LayoutAndRender(chart, 540f, 300f, lightClassic);
        Assert.Equal(2, CountSeriesCurvePaths(bothVisible));

        // Toggle second series off via API
        chart.ToggleSeriesVisibility(1);
        Assert.False(chart.Series[1].IsVisible);

        RecordingCanvas oneVisible = LayoutAndRender(chart, 540f, 300f, lightClassic);
        Assert.Equal(1, CountSeriesCurvePaths(oneVisible));

        // Click first series legend pill via pointer to hide it as well -> shows "No Data" empty state
        DrawRecord revenueLegendLabel = oneVisible.Records.First(
            r => r.Command == "DrawText" && r.Detail == "Revenue");
        var pressArgs = new MacPointerEventArgs(revenueLegendLabel.Bounds.Center, MacPointerButton.Left);
        chart.OnPointerPressed(pressArgs);
        Assert.True(pressArgs.Handled);
        Assert.False(chart.Series[0].IsVisible);

        RecordingCanvas noneVisible = LayoutAndRender(chart, 540f, 300f, lightClassic);
        Assert.Equal(0, noneVisible.CountCommands("DrawPath"));
        Assert.Contains(noneVisible.Records, r => r.Command == "DrawText" && r.Detail == "No Data");

        // Toggle back on restores curves
        chart.ToggleSeriesVisibility(0);
        Assert.True(chart.Series[0].IsVisible);
        RecordingCanvas restored = LayoutAndRender(chart, 540f, 300f, lightClassic);
        Assert.Equal(1, CountSeriesCurvePaths(restored));
    }

    // -------------------------------------------------------------------------
    // 4. Hover Tooltip & Crosshair Draw Verification (Cartesian & Donut)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacChart_HoverInteraction_DrawsCrosshairGlowDotsAndLiquidGlassTooltip()
    {
        MacChart chart = CreateMultiSeriesChart(MacChartType.Area);
        MacTheme lightClassic = MacTheme.Light(MacVisualStyle.Classic);

        var hoverHistory = new List<(int SeriesIdx, int PointIdx)>();
        var clickHistory = new List<(int SeriesIdx, int PointIdx, MacChartPoint Point)>();
        chart.HoverChanged += (s, p) => hoverHistory.Add((s, p));
        chart.PointClicked += (s, p, pt) => clickHistory.Add((s, p, pt));

        RecordingCanvas idleCanvas = LayoutAndRender(chart, 540f, 320f, lightClassic);
        int idleBackdropBlurs = idleCanvas.CountCommands("DrawBackdropBlur");
        int idleCrosshairPaths = idleCanvas.Records.Count(
            r => r.Command == "DrawPath" && r.Bounds.Width < 0.01f && r.Bounds.Height > 40f);

        // Move pointer over the Q3 category column inside the plot area
        DrawRecord q3Label = idleCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Q3");
        var hoverPoint = new MacPoint(q3Label.Bounds.CenterX, 160f);
        chart.OnPointerMoved(new MacPointerEventArgs(hoverPoint));

        Assert.Equal(2, chart.HoveredIndex);
        Assert.True(chart.HoveredSeriesIndex >= 0);
        Assert.NotEmpty(hoverHistory);

        RecordingCanvas hoveredCanvas = LayoutAndRender(chart, 540f, 320f, lightClassic);
        int hoveredCrosshairPaths = hoveredCanvas.Records.Count(
            r => r.Command == "DrawPath" && r.Bounds.Width < 0.01f && r.Bounds.Height > 40f);

        // Dashed vertical crosshair vector path must be drawn when hovered
        Assert.True(hoveredCrosshairPaths > idleCrosshairPaths);
        // Floating frosted Liquid Glass tooltip draws a DrawBackdropBlur even on Classic surface
        Assert.True(hoveredCanvas.CountCommands("DrawBackdropBlur") > idleBackdropBlurs);
        // Tooltip displays formatted values for Q3 (Revenue = 240, Operating = 115)
        Assert.Contains(hoveredCanvas.Records, r => r.Command == "DrawText" && r.Detail == "240");
        Assert.Contains(hoveredCanvas.Records, r => r.Command == "DrawText" && r.Detail == "115");

        // Clicking hovered datum raises PointClicked
        var clickArgs = new MacPointerEventArgs(hoverPoint, MacPointerButton.Left);
        chart.OnPointerPressed(clickArgs);
        Assert.True(clickArgs.Handled);
        Assert.Single(clickHistory);
        Assert.Equal(2, clickHistory[0].PointIdx);

        // Dark Liquid Glass hovered render maintains SaveDepth == 0
        LayoutAndRender(chart, 540f, 320f, MacTheme.Dark(MacVisualStyle.LiquidGlass));

        // Exiting pointer clears hover state and removes tooltip/crosshair
        chart.OnPointerExited(new MacPointerEventArgs(new MacPoint(-10f, -10f)));
        Assert.Equal(-1, chart.HoveredIndex);
        Assert.Equal(-1, chart.HoveredSeriesIndex);

        // Verify Donut hover updates center KPI readout & renders slice tooltip cleanly
        MacChart donut = CreateSingleSeriesPieChart(MacChartType.Donut);
        donut.HoveredSeriesIndex = 0;
        donut.HoveredIndex = 0; // "Apps" = 120 / 300 = 40%
        donut.OnAnimationTick(0.016);
        RecordingCanvas donutHoverCanvas = LayoutAndRender(donut, 500f, 320f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(donutHoverCanvas.Records, r => r.Command == "DrawText" && r.Detail == "120");
        Assert.Contains(donutHoverCanvas.Records, r => r.Command == "DrawText" && r.Detail != null && r.Detail.IndexOf("40%", StringComparison.Ordinal) >= 0);
    }
}
