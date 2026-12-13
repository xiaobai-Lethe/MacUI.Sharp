using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 10: Apple Health / Activity Native Charts showcasing Area, Line, Bar, StackedBar,
/// and Donut <see cref="MacChart"/> visualizations arranged cleanly in a 2×2 + feature dashboard grid.
/// </summary>
public static class ChartsPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();

        // Header + Interactive Timeframe Segmented Switcher
        var headerGrid = new MacGrid { ColumnSpacing = 12f };
        headerGrid.Columns.Add(MacGridLength.Star(1f));
        headerGrid.Columns.Add(MacGridLength.Auto);
        headerGrid.Rows.Add(MacGridLength.Auto);

        headerGrid.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("Apple 健康与活动原生图表", "Apple Health & Activity Native Charts"),
            DemoStrings.T(
                "平滑 Catmull-Rom 贝塞尔面积与折线图、苹果超椭圆圆角柱状与堆叠柱状图，以及矢量环形图——支持点击图例胶囊切换系列与毛玻璃悬停读数。",
                "Smooth Catmull-Rom Bezier Area & Line curves, Squircle rounded Bar & StackedBar series, and vector Donut rings with clickable legend pills and frosted hover tooltips.")), 0, 0);

        string label7d = DemoStrings.T("近 7 天", "7 Days");
        string label30d = DemoStrings.T("近 30 天", "30 Days");
        string labelQuarter = DemoStrings.T("本季度", "Quarter");

        var periodSegment = new MacSegmentedControl(label7d, label30d, labelQuarter)
        {
            Size = ControlSize.Small,
            Height = 26f,
            SelectedIndex = 0
        };
        periodSegment.SnapAnimation();
        var periodWrap = new MacStackPanel(MacOrientation.Vertical)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.End
        }.WithMargin(0f, 6f, 0f, 0f).Add(periodSegment);
        headerGrid.Add(periodWrap, 0, 1);
        page.Add(headerGrid);

        // --- 1. Area Chart: GPU Frame Rate & Render Budget ---
        var areaChart = new MacChart(
            title: DemoStrings.T("ProMotion 实时帧率 (FPS)", "ProMotion Frame Rate (FPS)"),
            subtitle: DemoStrings.T("平滑面积图 · 悬停数据点或点击图例胶囊切换系列", "Smooth Area · Hover points or click legend pills to toggle series"),
            chartType: MacChartType.Area)
        {
            Height = 272f,
            ShowLegend = true,
            ShowGridLines = true,
            ShowDataPoints = true,
            ValueFormat = "0"
        };

        // --- 2. Line Chart: Apple Health Active & Resting Energy ---
        var lineChart = new MacChart(
            title: DemoStrings.T("Apple 健康 · 活动能量 (千卡)", "Apple Health · Active Energy (kcal)"),
            subtitle: DemoStrings.T("多系列平滑贝塞尔折线图 · 健身记录圆环遥测", "Multi-Series Smooth Bezier Line · Activity Rings Telemetry"),
            chartType: MacChartType.Line)
        {
            Height = 272f,
            ShowLegend = true,
            ShowGridLines = true,
            ShowDataPoints = true,
            ValueFormat = "0"
        };

        // --- 3. Bar Chart: Compilation & Frame Benchmarks Across 5 .NET TFMs ---
        var barChart = new MacChart(
            title: DemoStrings.T("各 .NET 目标框架渲染吞吐量", "Build & Render Throughput by .NET TFM"),
            subtitle: DemoStrings.T("分组超椭圆柱状图 · 万行表格压测帧率 (FPS)", "Grouped Squircle Bars · Frames per Second (10k Grid Stress)"),
            chartType: MacChartType.Bar)
        {
            Height = 272f,
            ShowLegend = true,
            ShowGridLines = true,
            ValueFormat = "0"
        };

        // --- 4. StackedBar Chart: GPU & Memory Footprint Breakdown ---
        var stackedBarChart = new MacChart(
            title: DemoStrings.T("内存占用构成分析 (MB)", "Memory Allocation Breakdown (MB)"),
            subtitle: DemoStrings.T("堆叠超椭圆柱状图 · 离屏纹理、字形图集与视觉树", "Stacked Squircle Bars · Shaders, Glyph Atlas & Retained Tree"),
            chartType: MacChartType.StackedBar)
        {
            Height = 272f,
            ShowLegend = true,
            ShowGridLines = true,
            ValueFormat = "0"
        };

        // --- 5. Feature Donut Chart: Studio Asset & Binary Distribution ---
        var donutChart = new MacChart(
            title: DemoStrings.T("macOS 工作台资源占用分布", "macOS Studio Resource Footprint"),
            subtitle: DemoStrings.T("交互式环形图 · 点击图例芯片开关扇区", "Interactive Donut Ring · Click legend chips to slice-toggle"),
            chartType: MacChartType.Donut)
        {
            Height = 276f,
            DonutInnerRatio = 0.58f,
            ShowLegend = true,
            ValueFormat = "0.#"
        };

        string q1 = DemoStrings.T("一季度", "Q1");
        string q2 = DemoStrings.T("二季度", "Q2");
        string q3 = DemoStrings.T("三季度", "Q3");
        string q4 = DemoStrings.T("四季度", "Q4");

        void PopulateCharts(int periodIndex)
        {
            double scale = periodIndex == 0 ? 1.0 : periodIndex == 1 ? 1.12 : 1.24;
            string[] days = periodIndex == 0
                ? new[]
                {
                    DemoStrings.T("周一", "Mon"),
                    DemoStrings.T("周二", "Tue"),
                    DemoStrings.T("周三", "Wed"),
                    DemoStrings.T("周四", "Thu"),
                    DemoStrings.T("周五", "Fri"),
                    DemoStrings.T("周六", "Sat"),
                    DemoStrings.T("周日", "Sun")
                }
                : periodIndex == 1
                    ? new[]
                    {
                        DemoStrings.T("第1周", "Wk 1"),
                        DemoStrings.T("第2周", "Wk 2"),
                        DemoStrings.T("第3周", "Wk 3"),
                        DemoStrings.T("第4周", "Wk 4"),
                        DemoStrings.T("第5周", "Wk 5"),
                        DemoStrings.T("第6周", "Wk 6"),
                        DemoStrings.T("第7周", "Wk 7")
                    }
                    : new[]
                    {
                        DemoStrings.T("1月", "Jan"),
                        DemoStrings.T("2月", "Feb"),
                        DemoStrings.T("3月", "Mar"),
                        DemoStrings.T("4月", "Apr"),
                        DemoStrings.T("5月", "May"),
                        DemoStrings.T("6月", "Jun"),
                        DemoStrings.T("7月", "Jul")
                    };

            areaChart.ClearSeries();
            areaChart.AddSeries(
                DemoStrings.T("ANGLE / EGL GPU 加速", "ANGLE / EGL GPU"),
                new[]
                {
                    new MacChartPoint(days[0], Math.Min(120, 114 * scale)),
                    new MacChartPoint(days[1], Math.Min(120, 118 * scale)),
                    new MacChartPoint(days[2], Math.Min(120, 116 * scale)),
                    new MacChartPoint(days[3], Math.Min(120, 120)),
                    new MacChartPoint(days[4], Math.Min(120, 119 * scale)),
                    new MacChartPoint(days[5], Math.Min(120, 117 * scale)),
                    new MacChartPoint(days[6], Math.Min(120, 120))
                },
                MacColor.FromHex("#007AFF"));
            areaChart.AddSeries(
                DemoStrings.T("软件 CPU 光栅化", "Software CPU"),
                new[]
                {
                    new MacChartPoint(days[0], 62),
                    new MacChartPoint(days[1], 68),
                    new MacChartPoint(days[2], 65),
                    new MacChartPoint(days[3], 74),
                    new MacChartPoint(days[4], 71),
                    new MacChartPoint(days[5], 69),
                    new MacChartPoint(days[6], 76)
                },
                MacColor.FromHex("#30D158"));

            lineChart.ClearSeries();
            lineChart.AddSeries(
                DemoStrings.T("活动消耗 (千卡)", "Move (kcal)"),
                new[]
                {
                    new MacChartPoint(days[0], Math.Round(540 * scale)),
                    new MacChartPoint(days[1], Math.Round(680 * scale)),
                    new MacChartPoint(days[2], Math.Round(610 * scale)),
                    new MacChartPoint(days[3], Math.Round(790 * scale)),
                    new MacChartPoint(days[4], Math.Round(720 * scale)),
                    new MacChartPoint(days[5], Math.Round(860 * scale)),
                    new MacChartPoint(days[6], Math.Round(750 * scale))
                },
                MacColor.FromHex("#FF2D55"));
            lineChart.AddSeries(
                DemoStrings.T("锻炼目标", "Exercise Goal"),
                new[]
                {
                    new MacChartPoint(days[0], 420),
                    new MacChartPoint(days[1], 490),
                    new MacChartPoint(days[2], 515),
                    new MacChartPoint(days[3], 560),
                    new MacChartPoint(days[4], 540),
                    new MacChartPoint(days[5], 610),
                    new MacChartPoint(days[6], 590)
                },
                MacColor.FromHex("#34C759"));
            lineChart.AddSeries(
                DemoStrings.T("站立指数", "Stand Index"),
                new[]
                {
                    new MacChartPoint(days[0], 290),
                    new MacChartPoint(days[1], 320),
                    new MacChartPoint(days[2], 310),
                    new MacChartPoint(days[3], 350),
                    new MacChartPoint(days[4], 340),
                    new MacChartPoint(days[5], 380),
                    new MacChartPoint(days[6], 365)
                },
                MacColor.FromHex("#5AC8FA"));

            barChart.ClearSeries();
            barChart.AddSeries(
                DemoStrings.T("液态玻璃风格", "Liquid Glass"),
                new[]
                {
                    new MacChartPoint("net48", 94),
                    new MacChartPoint("net8", 114),
                    new MacChartPoint("net9", 118),
                    new MacChartPoint("net10", 120),
                    new MacChartPoint("net11", 120)
                },
                MacColor.FromHex("#007AFF"));
            barChart.AddSeries(
                DemoStrings.T("经典 Sequoia", "Classic Sequoia"),
                new[]
                {
                    new MacChartPoint("net48", 108),
                    new MacChartPoint("net8", 120),
                    new MacChartPoint("net9", 120),
                    new MacChartPoint("net10", 120),
                    new MacChartPoint("net11", 120)
                },
                MacColor.FromHex("#AF52DE"));

            stackedBarChart.ClearSeries();
            stackedBarChart.AddSeries(
                DemoStrings.T("Skia 离屏纹理", "Skia Textures"),
                new[]
                {
                    new MacChartPoint(q1, Math.Round(18 * scale)),
                    new MacChartPoint(q2, Math.Round(22 * scale)),
                    new MacChartPoint(q3, Math.Round(20 * scale)),
                    new MacChartPoint(q4, Math.Round(24 * scale))
                },
                MacColor.FromHex("#007AFF"));
            stackedBarChart.AddSeries(
                DemoStrings.T("字形图集缓存", "Glyph Atlas"),
                new[]
                {
                    new MacChartPoint(q1, 11),
                    new MacChartPoint(q2, 13),
                    new MacChartPoint(q3, 12),
                    new MacChartPoint(q4, 14)
                },
                MacColor.FromHex("#FF9500"));
            stackedBarChart.AddSeries(
                DemoStrings.T("保留视觉树", "Visual Tree"),
                new[]
                {
                    new MacChartPoint(q1, 7),
                    new MacChartPoint(q2, 8),
                    new MacChartPoint(q3, 9),
                    new MacChartPoint(q4, 8)
                },
                MacColor.FromHex("#34C759"));

            donutChart.ClearSeries();
            donutChart.AddSeries(
                DemoStrings.T("资源占比", "Footprint"),
                new[]
                {
                    new MacChartPoint(DemoStrings.T("UI 控件核心 (38%)", "UI Controls (38%)"), 38, MacColor.FromHex("#007AFF")),
                    new MacChartPoint(DemoStrings.T("Skia 模糊着色器 (24%)", "Skia Blur Shaders (24%)"), 24, MacColor.FromHex("#AF52DE")),
                    new MacChartPoint(DemoStrings.T("SF 矢量字形 (16%)", "SF Vector Glyphs (16%)"), 16, MacColor.FromHex("#34C759")),
                    new MacChartPoint(DemoStrings.T("排版与缓存 (13%)", "Typography & Cache (13%)"), 13, MacColor.FromHex("#FF9500")),
                    new MacChartPoint(DemoStrings.T("Win32/X11 宿主 (9%)", "Win32/X11 Hosts (9%)"), 9, MacColor.FromHex("#FF2D55"))
                });
        }

        PopulateCharts(0);
        periodSegment.SelectedIndexChanged += idx =>
        {
            PopulateCharts(idx);
            string label = idx == 0 ? label7d : idx == 1 ? label30d : labelQuarter;
            ctx.ToastManager.Show(
                DemoStrings.F("遥测图表已切换至「{0}」视图。", "Updated telemetry charts to {0} view.", label),
                MacAlertSeverity.Info,
                2.0);
        };

        // --- 2x2 Primary Chart Grid ---
        var grid2x2 = new MacGrid { ColumnSpacing = 16f, RowSpacing = 16f };
        grid2x2.Columns.Add(MacGridLength.Star(1f));
        grid2x2.Columns.Add(MacGridLength.Star(1f));
        grid2x2.Rows.Add(MacGridLength.Auto);
        grid2x2.Rows.Add(MacGridLength.Auto);

        grid2x2.Add(areaChart, 0, 0);
        grid2x2.Add(lineChart, 0, 1);
        grid2x2.Add(barChart, 1, 0);
        grid2x2.Add(stackedBarChart, 1, 1);
        page.Add(grid2x2);

        // --- Feature Bottom Row: Donut Chart + Telemetry Highlights ---
        var donutHighlights = new MacDescriptions(DemoStrings.T("图表引擎核心特性", "Chart Engine Highlights"), columns: 1, bordered: true)
            .AddItem(
                DemoStrings.T("曲线插值", "Curve Interpolation"),
                DemoStrings.T("Catmull-Rom 三次贝塞尔", "Catmull-Rom Cubic Bezier"),
                valueColor: MacColor.FromHex("#007AFF"))
            .AddItem(
                DemoStrings.T("坐标轴刻度", "Axis Tick Math"),
                DemoStrings.T("Heckbert 智能取整算法", "Heckbert Nice-Scale"))
            .AddItem(
                DemoStrings.T("柱形几何", "Bar Geometry"),
                DemoStrings.T("顶部圆角 Apple 超椭圆", "Top-Rounded Apple Squircles"))
            .AddItem(
                DemoStrings.T("饼图 / 环形图", "Pie / Donut"),
                DemoStrings.T("矢量弧段 + 悬停微弹出", "Cubic Vector Wedges + Pop-Out"))
            .AddItem(
                DemoStrings.T("悬停读数", "Hover Readout"),
                DemoStrings.T("液态玻璃毛玻璃提示框", "Frosted Liquid Glass Tooltip"),
                valueColor: MacColor.FromHex("#34C759"))
            .AddItem(
                DemoStrings.T("图例控制", "Legend Controls"),
                DemoStrings.T("点击图例胶囊切换系列显隐", "Click Pills to Toggle Series"));

        var highlightCard = new MacCard(
            DemoStrings.T("Apple 健康与股市级保真度", "Apple Health & Stocks Fidelity"),
            DemoStrings.T("零第三方图表依赖 —— 100% 纯 Skia 矢量路径绘制", "Zero third-party charting packages — 100% pure Skia vector paths"))
        {
            Content = donutHighlights
        };

        page.Add(DemoChrome.CreateWeightedTwoColumnGrid(donutChart, highlightCard, 1.35f, 1.0f));

        return page;
    }
}
