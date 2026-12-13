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
            DemoStrings.T("数据图表", "Charts"),
            DemoStrings.T(
                "内置面积图、折线图、柱状图、堆叠柱图和环形图——悬停可查看具体数值，点击图例可随时显示或隐藏对应系列。",
                "Built-in Area, Line, Bar, Stacked Bar, and Donut charts — hover for live values and click legend pills to toggle series.")), 0, 0);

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
            title: DemoStrings.T("画面流畅度 (FPS)", "Frame Rate (FPS)"),
            subtitle: DemoStrings.T("面积图 · 悬停查看数值，点击图例可切换显示", "Area Chart · Hover points or click legend pills to toggle"),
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
            title: DemoStrings.T("健康活动 · 能量消耗 (千卡)", "Health · Active Energy (kcal)"),
            subtitle: DemoStrings.T("多系列平滑折线图 · 每日运动记录", "Multi-Series Line Chart · Daily Activity"),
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
            title: DemoStrings.T("各 .NET 版本运行帧率", "Frame Rate by .NET Version"),
            subtitle: DemoStrings.T("分组圆角柱状图 · 万行表格滚动表现 (FPS)", "Grouped Bars · 10k Table Scroll Performance (FPS)"),
            chartType: MacChartType.Bar)
        {
            Height = 272f,
            ShowLegend = true,
            ShowGridLines = true,
            ValueFormat = "0"
        };

        // --- 4. StackedBar Chart: GPU & Memory Footprint Breakdown ---
        var stackedBarChart = new MacChart(
            title: DemoStrings.T("内存使用分布 (MB)", "Memory Usage (MB)"),
            subtitle: DemoStrings.T("堆叠柱状图 · 图像缓存、字体与界面元素", "Stacked Bars · Image Cache, Fonts & UI Elements"),
            chartType: MacChartType.StackedBar)
        {
            Height = 272f,
            ShowLegend = true,
            ShowGridLines = true,
            ValueFormat = "0"
        };

        // --- 5. Feature Donut Chart: Studio Asset & Binary Distribution ---
        var donutChart = new MacChart(
            title: DemoStrings.T("应用资源占比", "App Resource Breakdown"),
            subtitle: DemoStrings.T("交互式环形图 · 点击图例可开关对应分类", "Interactive Donut · Click legend pills to toggle slices"),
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
                DemoStrings.T("硬件加速 (GPU)", "Hardware GPU"),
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
                DemoStrings.T("软件渲染 (CPU)", "Software CPU"),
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
                DemoStrings.T("图像缓存", "Image Cache"),
                new[]
                {
                    new MacChartPoint(q1, Math.Round(18 * scale)),
                    new MacChartPoint(q2, Math.Round(22 * scale)),
                    new MacChartPoint(q3, Math.Round(20 * scale)),
                    new MacChartPoint(q4, Math.Round(24 * scale))
                },
                MacColor.FromHex("#007AFF"));
            stackedBarChart.AddSeries(
                DemoStrings.T("字体缓存", "Font Cache"),
                new[]
                {
                    new MacChartPoint(q1, 11),
                    new MacChartPoint(q2, 13),
                    new MacChartPoint(q3, 12),
                    new MacChartPoint(q4, 14)
                },
                MacColor.FromHex("#FF9500"));
            stackedBarChart.AddSeries(
                DemoStrings.T("界面控件", "UI Elements"),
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
                DemoStrings.T("资源占比", "Breakdown"),
                new[]
                {
                    new MacChartPoint(DemoStrings.T("界面控件 (38%)", "UI Controls (38%)"), 38, MacColor.FromHex("#007AFF")),
                    new MacChartPoint(DemoStrings.T("模糊与动效 (24%)", "Blur & Motion (24%)"), 24, MacColor.FromHex("#AF52DE")),
                    new MacChartPoint(DemoStrings.T("图标与字体 (16%)", "Icons & Fonts (16%)"), 16, MacColor.FromHex("#34C759")),
                    new MacChartPoint(DemoStrings.T("布局与缓存 (13%)", "Layout & Cache (13%)"), 13, MacColor.FromHex("#FF9500")),
                    new MacChartPoint(DemoStrings.T("窗口支持 (9%)", "Window Hosts (9%)"), 9, MacColor.FromHex("#FF2D55"))
                });
        }

        PopulateCharts(0);
        periodSegment.SelectedIndexChanged += idx =>
        {
            PopulateCharts(idx);
            string label = idx == 0 ? label7d : idx == 1 ? label30d : labelQuarter;
            ctx.ToastManager.Show(
                DemoStrings.F("图表时间范围已切换为「{0}」。", "Updated charts to {0} view.", label),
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

        // --- Feature Bottom Row: Donut Chart + Highlights ---
        var donutHighlights = new MacDescriptions(DemoStrings.T("图表特点", "Chart Features"), columns: 1, bordered: true)
            .AddItem(
                DemoStrings.T("平滑曲线", "Smooth Curves"),
                DemoStrings.T("自然圆滑的折线与柔和面积渐变", "Fluid curves & soft area fills"),
                valueColor: MacColor.FromHex("#007AFF"))
            .AddItem(
                DemoStrings.T("智能刻度", "Smart Axis Scale"),
                DemoStrings.T("根据数据自动生成整洁刻度", "Clean automatic tick intervals"))
            .AddItem(
                DemoStrings.T("圆角柱形", "Rounded Bars"),
                DemoStrings.T("顶部圆润的 macOS 风格柱状条", "Soft top-rounded macOS bars"))
            .AddItem(
                DemoStrings.T("交互环形图", "Interactive Donut"),
                DemoStrings.T("鼠标悬停时扇区轻巧突出显示", "Slices gently pop out on hover"))
            .AddItem(
                DemoStrings.T("悬停提示", "Hover Tooltips"),
                DemoStrings.T("毛玻璃浮层实时显示精确数值", "Frosted tooltip with live values"),
                valueColor: MacColor.FromHex("#34C759"))
            .AddItem(
                DemoStrings.T("图例开关", "Legend Toggles"),
                DemoStrings.T("点击图例即可隐藏或显示系列", "Click pills to show or hide series"));

        var highlightCard = new MacCard(
            DemoStrings.T("开箱即用的原生图表", "Built-In Native Charts"),
            DemoStrings.T("无需额外图表库，纯矢量绘制、清晰锐利", "Zero third-party chart packages — crisp native vector rendering"))
        {
            Content = donutHighlights
        };

        page.Add(DemoChrome.CreateWeightedTwoColumnGrid(donutChart, highlightCard, 1.35f, 1.0f));

        return page;
    }
}
