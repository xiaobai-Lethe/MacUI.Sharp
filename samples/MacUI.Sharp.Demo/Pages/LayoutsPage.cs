using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 13: Layouts &amp; Window Chrome showcasing all remaining layout containers and native macOS
/// window-chrome controls interactively: <see cref="MacTitleBar"/>, <see cref="MacTrafficLights"/>,
/// <see cref="MacToolbar"/>, <see cref="MacTabView"/>, <see cref="MacResizablePane"/>,
/// <see cref="MacDockPanel"/>, <see cref="MacViewbox"/>, <see cref="MacScrollBar"/>,
/// <see cref="MacWrapPanel"/>, and <see cref="MacUniformGrid"/>.
/// </summary>
public static class LayoutsPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("布局容器与窗口外观", "Layouts & Window Chrome"),
            DemoStrings.T(
                "全量展示原生 macOS 标题栏、红黄绿交通灯、工具栏、分段标签页、可拖拽分栏面板、停靠布局、自适应缩放视图、胶囊滚动条、流式换行与等分网格。",
                "Complete interactive gallery of macOS window titlebars, traffic lights, toolbars, segmented tab views, draggable split panes, dock layout, proportional Viewbox scaling, capsule scrollbars, wrap panels, and uniform grids.")));

        page.Add(BuildWindowChromeCard(ctx));
        page.Add(BuildTabViewCard(ctx));
        page.Add(BuildResizablePaneCard(ctx));
        page.Add(BuildDockViewboxScrollCard(ctx));
        page.Add(BuildWrapAndUniformGridCard(ctx));

        return page;
    }

    // =========================================================================
    // Card 1: MacTitleBar + MacTrafficLights + MacToolbar
    // =========================================================================
    private static MacElement BuildWindowChromeCard(DemoContext ctx)
    {
        var body = new MacStackPanel(MacOrientation.Vertical, 12f);

        var chromeLog = new MacLabel(
            DemoStrings.T(
                "悬停上方红黄绿交通灯可预览 × / − / + 图标，点击交通灯或微型标题栏按钮即可查看事件响应。",
                "Hover the traffic lights to reveal native × / − / + glyphs, or click any traffic light or toolbar action below."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void ReportChromeEvent(string message, MacAlertSeverity severity = MacAlertSeverity.Info)
        {
            chromeLog.Text = DemoStrings.F("窗口外观事件：{0}", "Window Chrome Event: {0}", message);
            ctx.ToastManager.Show(message, severity, 2.2);
        }

        // Active vs Inactive MacTrafficLights comparison gallery
        var activeLights = new MacTrafficLights { IsWindowActive = true };
        activeLights.CloseClicked += () => ReportChromeEvent(DemoStrings.T("活跃交通灯：点击了关闭 (×)", "Active Traffic Lights: Close (×) clicked"), MacAlertSeverity.Warning);
        activeLights.MinimizeClicked += () => ReportChromeEvent(DemoStrings.T("活跃交通灯：点击了最小化 (−)", "Active Traffic Lights: Minimize (−) clicked"));
        activeLights.MaximizeClicked += () => ReportChromeEvent(DemoStrings.T("活跃交通灯：点击了缩放/全屏 (+)", "Active Traffic Lights: Zoom / Fullscreen (+) clicked"), MacAlertSeverity.Success);

        var inactiveLights = new MacTrafficLights { IsWindowActive = false };
        inactiveLights.CloseClicked += () => ReportChromeEvent(DemoStrings.T("非活跃交通灯：悬停激活并点击了关闭 (×)", "Inactive Traffic Lights: Close (×) clicked"), MacAlertSeverity.Warning);
        inactiveLights.MinimizeClicked += () => ReportChromeEvent(DemoStrings.T("非活跃交通灯：点击了最小化 (−)", "Inactive Traffic Lights: Minimize (−) clicked"));
        inactiveLights.MaximizeClicked += () => ReportChromeEvent(DemoStrings.T("非活跃交通灯：点击了缩放 (+)", "Inactive Traffic Lights: Zoom (+) clicked"), MacAlertSeverity.Success);

        MacElement MakeTrafficPill(MacTrafficLights lights, string title, string subtitle)
        {
            var textCol = new MacStackPanel(MacOrientation.Vertical, 2f).AddRange(
                new MacLabel(title, MacTypographyRole.Callout) { FontWeight = MacFontWeight.SemiBold },
                new MacLabel(subtitle, MacTypographyRole.Caption2) { IsSecondary = true });

            var row = new MacStackPanel(MacOrientation.Horizontal, 14f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(lights, textCol);

            return new ThemedSurfaceBox(row, cornerRadius: 10f, useSubtleTint: true)
            {
                Padding = new MacThickness(14f, 10f)
            };
        }

        var trafficCompare = DemoChrome.CreateTwoColumnGrid(
            MakeTrafficPill(
                activeLights,
                DemoStrings.T("活跃窗口交通灯", "Active MacTrafficLights"),
                DemoStrings.T("鲜明红黄绿高光圆点 · 悬停显示 ×/−/+", "Vibrant red/amber/green dots · hover for ×/−/+")),
            MakeTrafficPill(
                inactiveLights,
                DemoStrings.T("非活跃窗口交通灯", "Inactive MacTrafficLights"),
                DemoStrings.T("失焦柔和石墨灰 · 鼠标移入即刻点亮", "Dimmed unfocused state · illuminates on hover")),
            12f);

        // Live Embedded Miniature MacTitleBar + MacToolbar Window Preview
        var miniTitleBar = new MacTitleBar
        {
            Title = DemoStrings.T("Xcode 工作区 · MainWindow.cs", "Xcode Studio · MainWindow.cs"),
            Subtitle = DemoStrings.T("macOS 26 统一标题栏与工具栏预览", "Unified 52px MacTitleBar + MacToolbar"),
            IsWindowActive = true
        };

        miniTitleBar.TrafficLights.CloseClicked += () =>
            ReportChromeEvent(DemoStrings.T("微型窗口：收到关闭请求 (CloseClicked)", "Mini Window: CloseClicked raised"), MacAlertSeverity.Warning);
        miniTitleBar.TrafficLights.MinimizeClicked += () =>
            ReportChromeEvent(DemoStrings.T("微型窗口：收到最小化请求 (MinimizeClicked)", "Mini Window: MinimizeClicked raised"));
        miniTitleBar.TrafficLights.MaximizeClicked += () =>
            ReportChromeEvent(DemoStrings.T("微型窗口：切换全屏缩放 (MaximizeClicked)", "Mini Window: MaximizeClicked raised"), MacAlertSeverity.Success);

        var leadSidebarBtn = new MacIconButton(
            MacIconGlyph.Overview,
            ControlSize.Small,
            isCircular: false,
            showBackground: true,
            tooltipText: DemoStrings.T("切换侧边栏", "Toggle Sidebar"));
        leadSidebarBtn.Clicked += () => ReportChromeEvent(DemoStrings.T("工具栏：切换微型侧边栏布局", "Toolbar: Toggled mini sidebar layout"));

        var leadFolderBtn = new MacIconButton(
            MacIconGlyph.Folder,
            ControlSize.Small,
            isCircular: false,
            showBackground: false,
            tooltipText: DemoStrings.T("项目导航", "Project Navigator"));
        leadFolderBtn.Clicked += () => ReportChromeEvent(DemoStrings.T("工具栏：打开项目文件导航器", "Toolbar: Opened project navigator"));

        var leadingToolbar = new MacToolbar { Spacing = 6f }
            .AddItem(leadSidebarBtn)
            .AddDivider()
            .AddItem(leadFolderBtn);

        var runActionBtn = new MacPushButton(
            DemoStrings.T("运行", "Run"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        runActionBtn.Clicked += () => ReportChromeEvent(
            DemoStrings.T("微型工具栏：已触发构建并运行 (Cmd+R)", "Mini Toolbar: Triggered Build & Run (⌘R)"),
            MacAlertSeverity.Success);

        var trailSearchBtn = new MacIconButton(
            MacIconGlyph.Search,
            ControlSize.Small,
            isCircular: false,
            showBackground: true,
            tooltipText: DemoStrings.T("快速查找", "Quick Open"));
        trailSearchBtn.Clicked += () => ctx.OpenCommandPalette();

        var trailInspectorBtn = new MacIconButton(
            MacIconGlyph.Sliders,
            ControlSize.Small,
            isCircular: false,
            showBackground: true,
            tooltipText: DemoStrings.T("检查器", "Inspector"));
        trailInspectorBtn.Clicked += () => ctx.OpenDrawer();

        var trailingToolbar = new MacToolbar { Spacing = 6f }
            .AddItem(runActionBtn)
            .AddDivider()
            .AddItem(trailSearchBtn)
            .AddItem(trailInspectorBtn);

        miniTitleBar.LeadingContent = leadingToolbar;
        miniTitleBar.TrailingContent = trailingToolbar;

        var activeToggle = new MacSwitch(
            true,
            DemoStrings.T("微型窗口处于活跃焦点状态 (IsWindowActive)", "Mini Window Active State (IsWindowActive)"),
            ControlSize.Small);
        activeToggle.SnapAnimation();
        activeToggle.Toggled += active =>
        {
            miniTitleBar.IsWindowActive = active;
            chromeLog.Text = active
                ? DemoStrings.T("微型标题栏已切换为活跃窗口状态。", "Mini MacTitleBar switched to Active window state.")
                : DemoStrings.T("微型标题栏已切换为非活跃失焦状态。", "Mini MacTitleBar switched to Inactive dimmed state.");
        };

        var miniBodyStrip = new MacGrid { ColumnSpacing = 12f }
            .WithPadding(14f, 10f);
        miniBodyStrip.Columns.Add(MacGridLength.Star(1f));
        miniBodyStrip.Columns.Add(MacGridLength.Auto);
        miniBodyStrip.Rows.Add(MacGridLength.Auto);
        miniBodyStrip.Add(chromeLog, 0, 0);
        miniBodyStrip.Add(activeToggle, 0, 1);

        var miniWindowContent = new MacStackPanel(MacOrientation.Vertical, 0f)
            .AddRange(miniTitleBar, miniBodyStrip);

        var miniWindowFrame = new ThemedSurfaceBox(miniWindowContent, cornerRadius: 12f, useSubtleTint: false)
        {
            ClipToBounds = true
        };

        body.AddRange(trafficCompare, miniWindowFrame);

        return new MacCard(
            DemoStrings.T("MacTitleBar · MacTrafficLights · MacToolbar 窗口外观画廊", "MacTitleBar, MacTrafficLights & MacToolbar"),
            DemoStrings.T("活跃与非活跃交通灯对比，以及内嵌真实可交互 52px 统一标题栏与工具栏", "Active vs. Inactive traffic lights comparison and live embedded 52px macOS titlebar with leading/trailing toolbars"))
        {
            Content = body
        };
    }

    // =========================================================================
    // Card 2: MacTabView (3 Bilingual Interactive Tabs)
    // =========================================================================
    private static MacElement BuildTabViewCard(DemoContext ctx)
    {
        var tabView = new MacTabView
        {
            CenterHeader = true,
            HeaderSpacing = 14f
        };

        // Tab 1: Overview
        var overviewTabBody = new MacStackPanel(MacOrientation.Vertical, 10f);
        overviewTabBody.Add(new MacLabel(
            DemoStrings.T(
                "MacTabView 将苹果原生弹簧驱动的 MacSegmentedControl 页眉与多页面内容呈现器结合，在切换标签时自动同步可见性与布局测量。",
                "MacTabView pairs a spring-animated MacSegmentedControl header with an active content presenter, automatically coordinating visibility and layout passes on switch."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        });

        var overviewTags = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f).AddRange(
            new MacTag("MacTabView", MacTagColor.Blue, icon: MacIconGlyph.Layers),
            new MacTag(DemoStrings.T("弹簧分段页眉", "Spring Header"), MacTagColor.Purple, icon: MacIconGlyph.Sparkles),
            new MacTag(DemoStrings.T("零闪烁切换", "Zero-Flicker"), MacTagColor.Green, icon: MacIconGlyph.Check),
            new MacTag(DemoStrings.T("双向语言支持", "Live Bilingual"), MacTagColor.Orange, icon: MacIconGlyph.Palette));

        var overviewActionRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f);
        var gotoMetricsBtn = new MacPushButton(
            DemoStrings.T("跳转到「性能指标」标签", "Jump to Metrics Tab"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sliders
        };
        gotoMetricsBtn.Clicked += () => tabView.SelectTab("metrics");

        var gotoSettingsBtn = new MacPushButton(
            DemoStrings.T("跳转到「布局设置」标签", "Jump to Settings Tab"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Settings
        };
        gotoSettingsBtn.Clicked += () => tabView.SelectTab("settings");

        overviewActionRow.AddRange(gotoMetricsBtn, gotoSettingsBtn);
        overviewTabBody.AddRange(overviewTags, overviewActionRow);

        var overviewPane = new ThemedSurfaceBox(overviewTabBody, cornerRadius: 10f, useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // Tab 2: Metrics
        var metricsBody = new MacStackPanel(MacOrientation.Vertical, 10f);
        var metricsGrid = new MacUniformGrid(columns: 3, rows: 1, spacing: 10f);

        MacElement MakeMiniMetric(string label, string value, string badge, MacTagColor tone)
        {
            var col = new MacStackPanel(MacOrientation.Vertical, 4f).AddRange(
                new MacLabel(label, MacTypographyRole.Caption1) { IsSecondary = true },
                new MacLabel(value, MacTypographyRole.Title2) { FontWeight = MacFontWeight.Bold },
                new MacTag(badge, tone));
            return new ThemedSurfaceBox(col, cornerRadius: 9f, useSubtleTint: false)
            {
                Padding = new MacThickness(12f, 10f)
            };
        }

        metricsGrid.AddRange(
            MakeMiniMetric(
                DemoStrings.T("布局测量耗时", "Layout Pass"),
                "0.38 ms",
                DemoStrings.T("极速响应", "Sub-ms"),
                MacTagColor.Green),
            MakeMiniMetric(
                DemoStrings.T("动画目标帧率", "Frame Pacing"),
                "120 Hz",
                "ProMotion",
                MacTagColor.Blue),
            MakeMiniMetric(
                DemoStrings.T("框架控件覆盖", "Control Coverage"),
                "117 / 117",
                "100%",
                MacTagColor.Purple));

        var budgetLabel = new MacLabel(
            DemoStrings.T("渲染帧预算余量（8.3 ms 帧周期内仅占用 18%）", "Frame Budget Headroom (18% utilized of 8.3 ms window)"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };
        var budgetBar = new MacProgressBar(82d, 100d);

        metricsBody.AddRange(metricsGrid, budgetLabel, budgetBar);
        var metricsPane = new ThemedSurfaceBox(metricsBody, cornerRadius: 10f, useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // Tab 3: Settings (Live control over MacTabView properties!)
        var settingsBody = new MacStackPanel(MacOrientation.Vertical, 10f);

        var centerHeaderCheck = new MacCheckBox(
            DemoStrings.T("分段页眉居中对齐（CenterHeader = true）", "Center Segmented Header (CenterHeader = true)"),
            isChecked: true);
        centerHeaderCheck.CheckedChanged += centered =>
        {
            tabView.CenterHeader = centered;
            ctx.ToastManager.Show(
                centered
                    ? DemoStrings.T("已启用 MacTabView 页眉居中对齐。", "MacTabView header aligned to Center.")
                    : DemoStrings.T("MacTabView 页眉已切换为全宽拉伸模式。", "MacTabView header stretched to full width."),
                MacAlertSeverity.Info,
                2.0);
        };

        var spacingReadout = new MacLabel(
            DemoStrings.F("页眉与内容区间距（HeaderSpacing）：{0} px", "Header-to-Content Spacing (HeaderSpacing): {0} px", 14),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };
        var spacingSlider = new MacSlider(6d, 28d, 14d);
        spacingSlider.ValueChanged += v =>
        {
            int px = (int)Math.Round(v);
            tabView.HeaderSpacing = px;
            spacingReadout.Text = DemoStrings.F(
                "页眉与内容区间距（HeaderSpacing）：{0} px",
                "Header-to-Content Spacing (HeaderSpacing): {0} px",
                px);
        };

        settingsBody.AddRange(centerHeaderCheck, spacingReadout, spacingSlider);
        var settingsPane = new ThemedSurfaceBox(settingsBody, cornerRadius: 10f, useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        tabView
            .AddTab("overview", DemoStrings.T("总览", "Overview"), overviewPane)
            .AddTab("metrics", DemoStrings.T("性能指标", "Metrics"), metricsPane)
            .AddTab("settings", DemoStrings.T("布局设置", "Settings"), settingsPane);

        var activeTabCaption = new MacLabel(
            DemoStrings.F("当前选中标签：{0}（Id: {1}）", "Active Tab: {0} (Id: {1})", DemoStrings.T("总览", "Overview"), "overview"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };
        tabView.SelectedTabChanged += tab =>
            activeTabCaption.Text = DemoStrings.F("当前选中标签：{0}（Id: {1}）", "Active Tab: {0} (Id: {1})", tab.Title, tab.Id);

        var cardBody = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(tabView, activeTabCaption);

        return new MacCard(
            DemoStrings.T("MacTabView · 分段标签页容器", "MacTabView · Segmented Tab View"),
            DemoStrings.T("点击顶部分段胶囊在「总览」「性能指标」「布局设置」三个内容页间实时切换", "Interactive macOS segmented tab view switching between Overview, Metrics, and Settings"))
        {
            Content = cardBody
        };
    }

    // =========================================================================
    // Card 3: MacResizablePane (Draggable Split Pane 140px – 320px)
    // =========================================================================
    private static MacElement BuildResizablePaneCard(DemoContext ctx)
    {
        var body = new MacStackPanel(MacOrientation.Vertical, 10f);

        const float MinW = 140f;
        const float MaxW = 320f;
        const float InitialW = 210f;

        var widthReadout = new MacLabel(
            DemoStrings.F("左侧栏实时宽度：{0} px（可拖拽范围 140–320 px）", "Left Pane Width: {0} px (Draggable Range: 140–320 px)", (int)InitialW),
            MacTypographyRole.Callout)
        {
            FontWeight = MacFontWeight.SemiBold
        };

        var splitProgress = new MacProgressBar((InitialW - MinW) / (MaxW - MinW) * 100d, 100d);

        var detailTitle = new MacLabel(
            DemoStrings.T("视觉树层次结构", "Visual Tree Hierarchy"),
            MacTypographyRole.Headline);
        var detailDesc = new MacLabel(
            DemoStrings.T(
                "向左右拖动中间 1px 细分隔线，体验类似 Finder 与 Xcode 导航栏的平滑分栏缩放，悬停时光标将自动切换为水平双向调整箭头。",
                "Drag the vertical hairline divider left or right just like Finder and Xcode split views. Hovering switches the pointer to a horizontal resize cursor."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var sideList = new MacListView { RowHeight = 32f }
            .AddItem(new MacListItem("tree", DemoStrings.T("视觉树", "Visual Tree"), null, "13", MacIconGlyph.Layers))
            .AddItem(new MacListItem("tokens", DemoStrings.T("主题令牌", "Theme Tokens"), null, "8", MacIconGlyph.Palette))
            .AddItem(new MacListItem("springs", DemoStrings.T("弹簧物理", "Spring RK4"), null, "120", MacIconGlyph.Sparkles));
        sideList.SelectedIndex = 0;
        sideList.SelectionChanged += item =>
        {
            if (item == null) return;
            detailTitle.Text = item.Id switch
            {
                "tokens" => DemoStrings.T("Apple 系统主题令牌", "Apple System Theme Tokens"),
                "springs" => DemoStrings.T("RK4 弹簧物理引擎", "RK4 Spring Physics Engine"),
                _ => DemoStrings.T("视觉树层次结构", "Visual Tree Hierarchy")
            };
            detailDesc.Text = item.Id switch
            {
                "tokens" => DemoStrings.T(
                    "统一管理浅色/深色外观、8 种 Apple 强调色、液态玻璃折射参数与 SF Pro 排版层级。",
                    "Centralized Light/Dark semantic tokens, 8 Apple accent colors, Liquid Glass blur optics, and SF Pro typography."),
                "springs" => DemoStrings.T(
                    "采用四阶龙格-库塔（RK4）子步积分，让开关、分段胶囊与手风琴过渡顺滑自然。",
                    "Sub-stepped 4th-order Runge-Kutta spring integration powering switches, segmented pills, and smooth disclosures."),
                _ => DemoStrings.T(
                    "向左右拖动中间 1px 细分隔线，体验类似 Finder 与 Xcode 导航栏的平滑分栏缩放，悬停时光标将自动切换为水平双向调整箭头。",
                    "Drag the vertical hairline divider left or right just like Finder and Xcode split views. Hovering switches the pointer to a horizontal resize cursor.")
            };
        };

        var sideContent = new MacStackPanel(MacOrientation.Vertical, 6f)
            .WithPadding(10f, 10f)
            .AddRange(
                new MacLabel(DemoStrings.T("侧边导航栏", "SIDEBAR PANE"), MacTypographyRole.Caption2)
                {
                    IsSecondary = true,
                    FontWeight = MacFontWeight.SemiBold
                },
                sideList);

        var mainContentStack = new MacStackPanel(MacOrientation.Vertical, 10f)
            .WithPadding(16f, 12f)
            .AddRange(
                detailTitle,
                detailDesc,
                new MacLabel(DemoStrings.T("当前左侧栏占比进度条", "Left Pane Split Ratio"), MacTypographyRole.Caption1) { IsSecondary = true },
                splitProgress);

        var splitPane = new MacResizablePane
        {
            MinPaneWidth = MinW,
            MaxPaneWidth = MaxW,
            PaneWidth = InitialW,
            Height = 186f,
            SidePane = new ThemedSurfaceBox(sideContent, cornerRadius: 0f, useSubtleTint: true, drawBorder: false) { ClipToBounds = true },
            MainContent = new ThemedSurfaceBox(mainContentStack, cornerRadius: 0f, useSubtleTint: false, drawBorder: false) { ClipToBounds = true }
        };

        splitPane.PaneWidthChanged += w =>
        {
            int px = (int)Math.Round(w);
            widthReadout.Text = DemoStrings.F(
                "左侧栏实时宽度：{0} px（可拖拽范围 140–320 px）",
                "Left Pane Width: {0} px (Draggable Range: 140–320 px)",
                px);
            splitProgress.Value = MathHelper.Clamp(((w - MinW) / (MaxW - MinW)) * 100d, 0d, 100d);
        };

        // Top control strip with live readout + quick snap presets
        var headerBar = new MacGrid { ColumnSpacing = 10f };
        headerBar.Columns.Add(MacGridLength.Star(1f));
        headerBar.Columns.Add(MacGridLength.Auto);
        headerBar.Rows.Add(MacGridLength.Auto);

        MacPushButton MakePresetBtn(string label, float targetWidth)
        {
            var btn = new MacPushButton(label, MacButtonVariant.Secondary, ControlSize.Small);
            btn.Clicked += () => splitPane.PaneWidth = targetWidth;
            return btn;
        }

        var presetRow = new MacStackPanel(MacOrientation.Horizontal, 6f)
            .AddRange(
                MakePresetBtn("140 px", 140f),
                MakePresetBtn("210 px", 210f),
                MakePresetBtn("320 px", 320f));

        headerBar.Add(widthReadout, 0, 0);
        headerBar.Add(presetRow, 0, 1);

        var splitFrame = new ThemedSurfaceBox(splitPane, cornerRadius: 10f, useSubtleTint: false)
        {
            ClipToBounds = true
        };

        body.AddRange(headerBar, splitFrame);

        return new MacCard(
            DemoStrings.T("MacResizablePane · 可拖拽水平分栏容器", "MacResizablePane · Interactive Split Pane"),
            DemoStrings.T("拖拽中间细分隔线可在 140px – 320px 间实时调整左侧栏宽度", "Drag the vertical hairline splitter between 140 px and 320 px with live width readout"))
        {
            Content = body
        };
    }

    // =========================================================================
    // Card 4: MacDockPanel + MacViewbox + MacScrollBar (Vertical & Horizontal)
    // =========================================================================
    private static MacElement BuildDockViewboxScrollCard(DemoContext ctx)
    {
        var cardStack = new MacStackPanel(MacOrientation.Vertical, 14f);

        // --- Sub-section A (Left): MacDockPanel ---
        var dockCol = new MacStackPanel(MacOrientation.Vertical, 8f);
        var dockHeaderRow = new MacGrid { ColumnSpacing = 8f };
        dockHeaderRow.Columns.Add(MacGridLength.Star(1f));
        dockHeaderRow.Columns.Add(MacGridLength.Auto);
        dockHeaderRow.Rows.Add(MacGridLength.Auto);

        dockHeaderRow.Add(new MacLabel(DemoStrings.T("MacDockPanel · 边缘停靠布局", "MacDockPanel · Edge Docking"), MacTypographyRole.Headline), 0, 0);

        var dockPanel = new MacDockPanel
        {
            LastChildFill = true,
            Height = 196f,
            Padding = new MacThickness(6f)
        };

        var fillToggle = new MacSwitch(true, "LastChildFill", ControlSize.Small);
        fillToggle.SnapAnimation();
        fillToggle.Toggled += fill => dockPanel.LastChildFill = fill;
        dockHeaderRow.Add(fillToggle, 0, 1);

        MacElement MakeDockRegion(string label, MacColor accent, float? width = null, float? height = null)
        {
            var region = new DockSwatchBox(label, accent)
            {
                Margin = new MacThickness(3f)
            };
            if (width.HasValue) region.Width = width.Value;
            if (height.HasValue) region.Height = height.Value;
            return region;
        }

        dockPanel
            .Add(MakeDockRegion(DemoStrings.T("Top · 顶部工具栏", "Top · Header"), MacColor.FromHex("#007AFF"), height: 32f), MacDock.Top)
            .Add(MakeDockRegion(DemoStrings.T("Bottom · 底部状态栏", "Bottom · Status"), MacColor.FromHex("#AF52DE"), height: 28f), MacDock.Bottom)
            .Add(MakeDockRegion(DemoStrings.T("左侧", "Left"), MacColor.FromHex("#34C759"), width: 64f), MacDock.Left)
            .Add(MakeDockRegion(DemoStrings.T("右侧", "Right"), MacColor.FromHex("#FF9500"), width: 64f), MacDock.Right)
            .Add(MakeDockRegion(DemoStrings.T("Fill · 自适应工作区", "Fill · Center"), MacColor.FromHex("#FF2D55")), MacDock.Left);

        var dockFrame = new ThemedSurfaceBox(dockPanel, cornerRadius: 10f, useSubtleTint: true)
        {
            ClipToBounds = true
        };

        dockCol.AddRange(
            dockHeaderRow,
            dockFrame,
            new MacLabel(
                DemoStrings.T("按添加顺序依次贴合上、下、左、右边缘，并由末尾元素填充中心区。", "Docks Top, Bottom, Left, and Right edges sequentially while the last child fills center space."),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true });

        // --- Sub-section B (Right): MacViewbox ---
        var viewboxCol = new MacStackPanel(MacOrientation.Vertical, 8f);
        viewboxCol.Add(new MacLabel(DemoStrings.T("MacViewbox · 矢量自适应缩放容器", "MacViewbox · Vector Scaling"), MacTypographyRole.Headline));

        var badgeContent = new VectorStudioBadge();
        var viewbox = new MacViewbox(badgeContent, MacImageStretch.Uniform)
        {
            Height = 148f,
            Padding = new MacThickness(8f)
        };

        var viewboxStatus = new MacLabel(
            DemoStrings.T("当前缩放模式：Uniform（保持纵横比完整居中）", "Stretch Mode: Uniform (preserves aspect ratio cleanly)"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var stretchSeg = new MacSegmentedControl(
            DemoStrings.T("等比 Uniform", "Uniform"),
            DemoStrings.T("拉伸 Fill", "Fill"),
            DemoStrings.T("原始 None", "None"))
        {
            Size = ControlSize.Small,
            SelectedIndex = 0
        };
        stretchSeg.SnapAnimation();
        stretchSeg.SelectedIndexChanged += idx =>
        {
            switch (idx)
            {
                case 1:
                    viewbox.Stretch = MacImageStretch.Fill;
                    viewboxStatus.Text = DemoStrings.T("当前缩放模式：Fill（非等比铺满整个视口边界）", "Stretch Mode: Fill (stretches non-uniformly to viewport edges)");
                    break;
                case 2:
                    viewbox.Stretch = MacImageStretch.None;
                    viewboxStatus.Text = DemoStrings.T("当前缩放模式：None（保持 1:1 原始逻辑像素尺寸）", "Stretch Mode: None (1:1 natural unscaled DIP dimensions)");
                    break;
                default:
                    viewbox.Stretch = MacImageStretch.Uniform;
                    viewboxStatus.Text = DemoStrings.T("当前缩放模式：Uniform（保持纵横比完整居中）", "Stretch Mode: Uniform (preserves aspect ratio cleanly)");
                    break;
            }
        };

        var viewboxFrame = new ThemedSurfaceBox(viewbox, cornerRadius: 10f, useSubtleTint: true)
        {
            ClipToBounds = true
        };

        viewboxCol.AddRange(stretchSeg, viewboxFrame, viewboxStatus);

        cardStack.Add(DemoChrome.CreateTwoColumnGrid(dockCol, viewboxCol, 16f));
        cardStack.Add(new MacDivider());

        // --- Sub-section C (Bottom): Standalone Interactive MacScrollBar (Vertical + Horizontal Sync) ---
        var scrollSection = new MacStackPanel(MacOrientation.Vertical, 10f);

        const float DemoViewport = 136f;
        const float DemoExtent = 460f;
        const float DemoMaxOffset = DemoExtent - DemoViewport;
        const float InitialOffset = 96f;

        var scrollProgressLabel = new MacLabel(string.Empty, MacTypographyRole.Callout)
        {
            FontWeight = MacFontWeight.SemiBold
        };

        void UpdateScrollProgressText(float offset)
        {
            int pct = DemoMaxOffset > 0.01f
                ? (int)Math.Round(MathHelper.Clamp(offset / DemoMaxOffset, 0f, 1f) * 100f)
                : 0;
            scrollProgressLabel.Text = DemoStrings.F(
                "胶囊滚动条同步进度：{0} / {1} px（{2}%）",
                "Synchronized Scrollbar Progress: {0} / {1} px ({2}%)",
                (int)Math.Round(offset),
                (int)Math.Round(DemoMaxOffset),
                pct);
        }

        UpdateScrollProgressText(InitialOffset);

        var verticalAlwaysBar = new MacScrollBar
        {
            ViewportSize = DemoViewport,
            ExtentSize = DemoExtent,
            Offset = InitialOffset,
            AutoHide = false,
            Height = 136f
        };

        var verticalAutoHideBar = new MacScrollBar
        {
            ViewportSize = DemoViewport,
            ExtentSize = DemoExtent,
            Offset = InitialOffset,
            AutoHide = true,
            Height = 136f
        };

        var horizontalCapsuleBar = new HorizontalCapsuleScrollBar
        {
            ViewportSize = DemoViewport,
            ExtentSize = DemoExtent,
            Offset = InitialOffset,
            AutoHide = false,
            Height = 14f
        };

        var miniScrollContent = new MacStackPanel(MacOrientation.Vertical, 6f)
            .WithPadding(10f, 8f);
        for (int i = 1; i <= 12; i++)
        {
            string rowTitle = DemoStrings.F(
                "渲染帧 #{0:00} · Skia 视口合成与胶囊滚动条同步测试行",
                "Frame #{0:00} · Skia viewport & macOS capsule scrollbar sync entry",
                i);
            var rowLabel = new MacLabel(rowTitle, MacTypographyRole.Caption1)
            {
                IsSecondary = i % 2 == 0
            };
            miniScrollContent.Add(new ThemedSurfaceBox(rowLabel, cornerRadius: 6f, useSubtleTint: i % 2 == 1, drawBorder: false)
            {
                Padding = new MacThickness(10f, 6f)
            });
        }

        var miniScrollViewer = new MacScrollViewer
        {
            Height = 136f,
            Content = miniScrollContent
        };

        bool syncingScroll = false;
        void SyncAllScrollBars(float normalizedOffset, object source)
        {
            if (syncingScroll) return;
            syncingScroll = true;
            try
            {
                float clamped = MathHelper.Clamp(normalizedOffset, 0f, DemoMaxOffset);
                float ratio = DemoMaxOffset > 0.01f ? clamped / DemoMaxOffset : 0f;

                if (!ReferenceEquals(source, verticalAlwaysBar))
                    verticalAlwaysBar.Offset = clamped;
                if (!ReferenceEquals(source, verticalAutoHideBar))
                    verticalAutoHideBar.Offset = clamped;
                if (!ReferenceEquals(source, horizontalCapsuleBar))
                    horizontalCapsuleBar.Offset = clamped;
                if (!ReferenceEquals(source, miniScrollViewer) && miniScrollViewer.MaxScrollOffsetY > 0.5f)
                    miniScrollViewer.ScrollTo(ratio * miniScrollViewer.MaxScrollOffsetY);

                UpdateScrollProgressText(clamped);
            }
            finally
            {
                syncingScroll = false;
            }
        }

        verticalAlwaysBar.OffsetChanged += off => SyncAllScrollBars(off, verticalAlwaysBar);
        verticalAutoHideBar.OffsetChanged += off => SyncAllScrollBars(off, verticalAutoHideBar);
        horizontalCapsuleBar.OffsetChanged += off => SyncAllScrollBars(off, horizontalCapsuleBar);
        miniScrollViewer.Scrolled += off =>
        {
            if (miniScrollViewer.MaxScrollOffsetY > 0.5f)
            {
                float mapped = (off / miniScrollViewer.MaxScrollOffsetY) * DemoMaxOffset;
                SyncAllScrollBars(mapped, miniScrollViewer);
            }
        };

        var autoHideSwitch = new MacSwitch(
            false,
            DemoStrings.T("启用自动淡隐 (AutoHide)", "Enable Auto-Hide"),
            ControlSize.Small);
        autoHideSwitch.SnapAnimation();
        autoHideSwitch.Toggled += hide =>
        {
            verticalAlwaysBar.AutoHide = hide;
            horizontalCapsuleBar.AutoHide = hide;
            if (!hide)
            {
                verticalAlwaysBar.WakeOverlay();
                horizontalCapsuleBar.WakeOverlay();
            }
        };

        var scrollHeaderRow = new MacGrid { ColumnSpacing = 12f };
        scrollHeaderRow.Columns.Add(MacGridLength.Star(1f));
        scrollHeaderRow.Columns.Add(MacGridLength.Auto);
        scrollHeaderRow.Rows.Add(MacGridLength.Auto);
        scrollHeaderRow.Add(scrollProgressLabel, 0, 0);
        scrollHeaderRow.Add(autoHideSwitch, 0, 1);

        // Grid with Mini ScrollViewer + 2 Vertical MacScrollBar tracks (Always Visible & Auto-Hiding)
        var scrollStage = new MacGrid { ColumnSpacing = 14f };
        scrollStage.Columns.Add(MacGridLength.Star(1f));
        scrollStage.Columns.Add(MacGridLength.Auto);
        scrollStage.Columns.Add(MacGridLength.Auto);
        scrollStage.Rows.Add(MacGridLength.Auto);

        var viewerFrame = new ThemedSurfaceBox(miniScrollViewer, cornerRadius: 9f, useSubtleTint: true)
        {
            ClipToBounds = true
        };

        MacElement MakeVerticalBarShowcase(MacScrollBar bar, string caption)
        {
            var barHolder = new ThemedSurfaceBox(bar, cornerRadius: 8f, useSubtleTint: true)
            {
                Padding = new MacThickness(8f, 4f)
            };
            var stack = new MacStackPanel(MacOrientation.Vertical, 4f)
            {
                HorizontalChildAlignment = MacHorizontalAlignment.Center
            }.AddRange(
                barHolder,
                new MacLabel(caption, MacTypographyRole.Caption2)
                {
                    IsSecondary = true,
                    TextAlignment = MacTextAlignment.Center
                });
            return stack;
        }

        scrollStage.Add(viewerFrame, 0, 0);
        scrollStage.Add(MakeVerticalBarShowcase(verticalAlwaysBar, DemoStrings.T("垂直 · 常驻", "Vertical · Solid")), 0, 1);
        scrollStage.Add(MakeVerticalBarShowcase(verticalAutoHideBar, DemoStrings.T("垂直 · 淡隐", "Vertical · Overlay")), 0, 2);

        var horizRow = new MacStackPanel(MacOrientation.Vertical, 4f).AddRange(
            new MacLabel(
                DemoStrings.T("水平胶囊滚动条（拖拽滑块或点击轨道可与上方垂直 MacScrollBar 与视口实时联动）", "Horizontal Capsule Scrollbar (drag thumb or click track — synced live with Vertical MacScrollBar & viewport)"),
                MacTypographyRole.Caption2)
            { IsSecondary = true },
            new ThemedSurfaceBox(horizontalCapsuleBar, cornerRadius: 9f, useSubtleTint: true)
            {
                Padding = new MacThickness(6f, 4f)
            });

        scrollSection.AddRange(scrollHeaderRow, scrollStage, horizRow);
        cardStack.Add(scrollSection);

        return new MacCard(
            DemoStrings.T("MacDockPanel · MacViewbox · MacScrollBar", "MacDockPanel, MacViewbox & MacScrollBar"),
            DemoStrings.T("五区边缘停靠容器、矢量等比缩放视图，以及垂直/水平联动 macOS 胶囊滚动条", "Five-region edge docking, crisp vector Viewbox scaling, and synchronized vertical/horizontal capsule scrollbars"))
        {
            Content = cardStack
        };
    }

    // =========================================================================
    // Card 5: MacWrapPanel & MacUniformGrid
    // =========================================================================
    private static MacElement BuildWrapAndUniformGridCard(DemoContext ctx)
    {
        // --- Left: MacWrapPanel Tag Chips ---
        var wrapStack = new MacStackPanel(MacOrientation.Vertical, 10f);
        wrapStack.Add(new MacLabel(
            DemoStrings.T("MacWrapPanel · 自动换行流式芯片", "MacWrapPanel · Wrapping Tag Chips"),
            MacTypographyRole.Headline));

        var wrapPanel = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);
        var wrapStatus = new MacLabel(string.Empty, MacTypographyRole.Caption1) { IsSecondary = true };

        var tagSpecs = new (string Zh, string En, MacTagColor Color, MacIconGlyph Icon, bool Selected)[]
        {
            ("液态玻璃 26", "Liquid Glass 26", MacTagColor.Blue, MacIconGlyph.Sparkles, true),
            ("Squircle 圆角", "Squircle Curves", MacTagColor.Purple, MacIconGlyph.Layers, true),
            ("RK4 弹簧", "RK4 Springs", MacTagColor.Green, MacIconGlyph.Check, false),
            ("ANGLE D3D11", "ANGLE D3D11", MacTagColor.Orange, MacIconGlyph.Settings, false),
            ("Skia 模糊", "Skia Blur", MacTagColor.Pink, MacIconGlyph.Palette, false),
            ("ProMotion 120Hz", "ProMotion 120Hz", MacTagColor.Accent, MacIconGlyph.Sliders, true),
            ("视网膜 2x", "Retina 2x DPI", MacTagColor.Blue, MacIconGlyph.Overview, false),
            ("Win32 宿主", "Win32 Host", MacTagColor.Neutral, MacIconGlyph.Folder, false),
            ("Linux X11", "Linux X11", MacTagColor.Neutral, MacIconGlyph.Shield, false),
            ("中英双语", "Bilingual", MacTagColor.Red, MacIconGlyph.Info, false)
        };

        var tags = new List<MacTag>();

        void RefreshWrapCount()
        {
            int selected = 0;
            for (int i = 0; i < tags.Count; i++)
            {
                if (tags[i].IsSelected)
                    selected++;
            }
            wrapStatus.Text = DemoStrings.F(
                "点击任意芯片切换选中态 · 已选 {0} / {1} 项",
                "Click chips to toggle selection · {0} of {1} selected",
                selected,
                tags.Count);
        }

        for (int i = 0; i < tagSpecs.Length; i++)
        {
            var spec = tagSpecs[i];
            var tag = new MacTag(DemoStrings.T(spec.Zh, spec.En), spec.Color, icon: spec.Icon)
            {
                IsSelected = spec.Selected,
                MinWidth = spec.Zh == "Win32 宿主" ? 106f : 0f
            };
            tag.Clicked += () =>
            {
                tag.IsSelected = !tag.IsSelected;
                RefreshWrapCount();
            };
            tags.Add(tag);
            wrapPanel.Add(tag);
        }
        RefreshWrapCount();

        var wrapBtnRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f);
        int extraChipIndex = 1;
        var addChipBtn = new MacPushButton(
            DemoStrings.T("追加芯片", "Add Chip"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Plus
        };
        addChipBtn.Clicked += () =>
        {
            MacTagColor color = (MacTagColor)((extraChipIndex % 7) + 1);
            var chip = new MacTag(
                DemoStrings.F("动态芯片 #{0}", "Dynamic #{0}", extraChipIndex++),
                color,
                isClosable: true,
                icon: MacIconGlyph.Sparkles)
            {
                IsSelected = true
            };
            chip.Clicked += () =>
            {
                chip.IsSelected = !chip.IsSelected;
                RefreshWrapCount();
            };
            chip.Closed += () =>
            {
                tags.Remove(chip);
                wrapPanel.RemoveChild(chip);
                RefreshWrapCount();
            };
            tags.Add(chip);
            wrapPanel.Add(chip);
            RefreshWrapCount();
        };

        var selectAllBtn = new MacPushButton(
            DemoStrings.T("全选芯片", "Select All"),
            MacButtonVariant.Borderless,
            ControlSize.Small);
        selectAllBtn.Clicked += () =>
        {
            for (int i = 0; i < tags.Count; i++)
                tags[i].IsSelected = true;
            RefreshWrapCount();
        };

        wrapBtnRow.AddRange(addChipBtn, selectAllBtn);
        wrapStack.AddRange(wrapPanel, wrapStatus, wrapBtnRow);

        // --- Right: MacUniformGrid (8 Apple System Accent Swatch Grid) ---
        var gridStack = new MacStackPanel(MacOrientation.Vertical, 10f);
        gridStack.Add(new MacLabel(
            DemoStrings.T("MacUniformGrid · 8 色 Apple 强调色等分网格", "MacUniformGrid · Equal-Cell Apple Swatch Grid"),
            MacTypographyRole.Headline));

        var uniformGrid = new MacUniformGrid(columns: 4, rows: 2, spacing: 8f);

        var accentDefs = new (MacAccentColor Accent, string Zh, string En)[]
        {
            (MacAccentColor.Blue, "苹果蓝", "Blue"),
            (MacAccentColor.Purple, "优雅紫", "Purple"),
            (MacAccentColor.Pink, "樱花粉", "Pink"),
            (MacAccentColor.Red, "珊瑚红", "Red"),
            (MacAccentColor.Orange, "活力橙", "Orange"),
            (MacAccentColor.Yellow, "日光黄", "Yellow"),
            (MacAccentColor.Green, "翡翠绿", "Green"),
            (MacAccentColor.Graphite, "石墨灰", "Graphite")
        };

        var swatchTiles = new List<AccentSwatchTile>();
        for (int i = 0; i < accentDefs.Length; i++)
        {
            var def = accentDefs[i];
            var tile = new AccentSwatchTile(def.Accent, DemoStrings.T(def.Zh, def.En))
            {
                IsSelected = ctx.Root.Theme.Accent == def.Accent
            };
            tile.Clicked += () =>
            {
                ctx.Root.Theme = ctx.Root.Theme.WithAccent(def.Accent);
                ctx.ToastManager.Show(
                    DemoStrings.F("系统强调色已切换为：{0}", "System Accent updated to: {0}", DemoStrings.T(def.Zh, def.En)),
                    MacAlertSeverity.Info,
                    2.0);
            };
            swatchTiles.Add(tile);
            uniformGrid.Add(tile);
        }

        ctx.RegisterThemeSync(theme =>
        {
            for (int i = 0; i < swatchTiles.Count; i++)
                swatchTiles[i].IsSelected = swatchTiles[i].Accent == theme.Accent;
        });

        gridStack.AddRange(
            uniformGrid,
            new MacLabel(
                DemoStrings.T("4×2 等宽等高网格：点击任意色块可实时切换整个工作台的系统强调色。", "4×2 equal-cell grid: click any swatch to apply its Apple accent color live across the Studio."),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true });

        return new MacCard(
            DemoStrings.T("MacWrapPanel 与 MacUniformGrid 容器", "MacWrapPanel & MacUniformGrid"),
            DemoStrings.T("自动换行流式芯片排布与等分网格 Apple 色彩选择器", "Flow-wrapping interactive tag chips & equal-cell Apple system accent swatch grid"))
        {
            Content = DemoChrome.CreateTwoColumnGrid(wrapStack, gridStack, 18f)
        };
    }

    // =========================================================================
    // Helper Visuals (Theme-Reactive Surfaces, Vector Badge, Horizontal Capsule Scrollbar & Swatch Tile)
    // =========================================================================

    private sealed class ThemedSurfaceBox : MacElement
    {
        private readonly float _cornerRadius;
        private readonly bool _useSubtleTint;
        private readonly bool _drawBorder;

        public ThemedSurfaceBox(MacElement content, float cornerRadius = 10f, bool useSubtleTint = false, bool drawBorder = true)
        {
            _cornerRadius = cornerRadius;
            _useSubtleTint = useSubtleTint;
            _drawBorder = drawBorder;
            AddChild(content);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacColor fill = _useSubtleTint
                ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.045) : MacColor.FromRgba(0, 0, 0, 0.028))
                : (theme.IsDark ? MacColor.FromRgba(30, 32, 39, 0.85) : MacColor.FromRgba(255, 255, 255, 0.88));

            if (_cornerRadius > 0.1f)
            {
                canvas.DrawRoundRect(
                    Bounds,
                    new MacCornerRadius(_cornerRadius),
                    new MacSolidBrush(ApplyElementOpacity(fill)),
                    stroke: null,
                    strokeWidth: 0f,
                    squircle: true);
            }
            else
            {
                canvas.DrawRect(
                    Bounds,
                    new MacSolidBrush(ApplyElementOpacity(fill)),
                    stroke: null,
                    strokeWidth: 0f);
            }
        }

        protected override void RenderChildren(IMacCanvas canvas)
        {
            if (ClipToBounds && _cornerRadius > 0.1f && !Bounds.IsEmpty)
            {
                canvas.Save();
                try
                {
                    canvas.ClipRoundRect(Bounds, new MacCornerRadius(_cornerRadius), squircle: true);
                    base.RenderChildren(canvas);
                }
                finally
                {
                    canvas.Restore();
                }
            }
            else
            {
                base.RenderChildren(canvas);
            }

            if (_drawBorder && !Bounds.IsEmpty)
            {
                MacTheme theme = EffectiveTheme;
                MacColor border = theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.12) : theme.BorderLow;
                if (_cornerRadius > 0.1f)
                {
                    canvas.DrawRoundRect(
                        Bounds,
                        new MacCornerRadius(_cornerRadius),
                        fill: null,
                        stroke: ApplyElementOpacity(border),
                        strokeWidth: 1f,
                        squircle: true);
                }
                else
                {
                    canvas.DrawRect(
                        Bounds,
                        fill: null,
                        stroke: ApplyElementOpacity(border),
                        strokeWidth: 1f);
                }
            }
        }
    }

    private sealed class DockSwatchBox : MacElement
    {
        private readonly string _label;
        private readonly MacColor _accent;

        public DockSwatchBox(string label, MacColor accent)
        {
            _label = label;
            _accent = accent;
            IsHitTestVisible = false;
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float w = float.IsInfinity(availableSize.Width) ? 80f : availableSize.Width;
            float h = float.IsInfinity(availableSize.Height) ? 32f : availableSize.Height;
            return new MacSize(w, h);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacCornerRadius radius = new(7f);
            MacColor bg = _accent.WithOpacity(theme.IsDark ? 0.28 : 0.17);
            MacColor border = _accent.WithOpacity(theme.IsDark ? 0.62 : 0.45);
            MacColor fg = theme.IsDark ? _accent.Lighten(32) : _accent.Darken(28);

            canvas.DrawRoundRect(
                Bounds,
                radius,
                new MacSolidBrush(ApplyElementOpacity(bg)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: 1f,
                squircle: true);

            MacTextStyle style = theme.Typography.GetStyle(
                MacTypographyRole.Caption1,
                ApplyElementOpacity(fg),
                MacTextAlignment.Center) with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(_label, Bounds.Deflate(4f), style);
        }
    }

    private sealed class VectorStudioBadge : MacElement
    {
        public VectorStudioBadge()
        {
            Width = 176f;
            Height = 94f;
            IsHitTestVisible = false;
        }

        protected override MacSize MeasureOverride(MacSize availableSize) => new(176f, 94f);

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacCornerRadius corner = new(14f);

            var grad = new MacLinearGradientBrush(
                new MacPoint(0f, 0f),
                new MacPoint(1f, 1f),
                new[]
                {
                    new MacGradientStop(0f, MacColor.FromHex("#0A84FF")),
                    new MacGradientStop(0.55f, MacColor.FromHex("#5E5CE6")),
                    new MacGradientStop(1f, MacColor.FromHex("#BF5AF2"))
                });

            canvas.DrawRoundRect(
                Bounds,
                corner,
                grad,
                stroke: MacColor.FromRgba(255, 255, 255, 0.35),
                strokeWidth: 1f,
                squircle: true);

            // Top specular rim line
            canvas.DrawLine(
                new MacPoint(Bounds.Left + 14f, Bounds.Top + 1f),
                new MacPoint(Bounds.Right - 14f, Bounds.Top + 1f),
                MacColor.FromRgba(255, 255, 255, 0.55),
                1.1f,
                roundCap: true);

            // Crisp vector emblem circle + Sparkles glyph
            MacRect badgeCircle = new(Bounds.X + 14f, Bounds.Y + 18f, 36f, 36f);
            canvas.DrawEllipse(
                badgeCircle,
                new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.22)),
                stroke: MacColor.FromRgba(255, 255, 255, 0.45),
                strokeWidth: 0.9f);
            MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Sparkles, badgeCircle.Deflate(8f), MacColor.White, 1.75f);

            MacTextStyle titleStyle = theme.Typography.Headline with
            {
                FontSize = 13.5f,
                Weight = MacFontWeight.Bold,
                Color = MacColor.White,
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            MacTextStyle subStyle = theme.Typography.Caption1 with
            {
                FontSize = 10.5f,
                Weight = MacFontWeight.Medium,
                Color = MacColor.FromRgba(255, 255, 255, 0.85),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center
            };

            canvas.DrawText("MacViewbox", new MacRect(Bounds.X + 60f, Bounds.Y + 18f, Bounds.Width - 70f, 18f), titleStyle);
            canvas.DrawText("SF Vector · 2x", new MacRect(Bounds.X + 60f, Bounds.Y + 37f, Bounds.Width - 70f, 15f), subStyle);

            // Bottom calibration rule ticks
            float ruleY = Bounds.Bottom - 16f;
            canvas.DrawLine(
                new MacPoint(Bounds.X + 16f, ruleY),
                new MacPoint(Bounds.Right - 16f, ruleY),
                MacColor.FromRgba(255, 255, 255, 0.42),
                1f,
                roundCap: true);

            for (int i = 0; i <= 6; i++)
            {
                float tx = Bounds.X + 16f + (Bounds.Width - 32f) * (i / 6f);
                float tickH = i % 3 == 0 ? 7f : 4f;
                canvas.DrawLine(
                    new MacPoint(tx, ruleY - tickH * 0.5f),
                    new MacPoint(tx, ruleY + tickH * 0.5f),
                    MacColor.FromRgba(255, 255, 255, 0.68),
                    1f,
                    roundCap: true);
            }
        }
    }

    private sealed class HorizontalCapsuleScrollBar : MacElement
    {
        private float _viewportSize = 136f;
        private float _extentSize = 460f;
        private float _offset;
        private bool _autoHide;
        private bool _isDragging;
        private float _dragStartX;
        private float _dragStartOffset;
        private float _visibilityAlpha = 1f;
        private double _idleTimer;

        public event Action<float>? OffsetChanged;

        public HorizontalCapsuleScrollBar()
        {
            Height = 14f;
            Cursor = MacCursorType.Hand;
        }

        public float ViewportSize
        {
            get => _viewportSize;
            set { _viewportSize = Math.Max(0f, value); InvalidateVisual(); }
        }

        public float ExtentSize
        {
            get => _extentSize;
            set { _extentSize = Math.Max(0f, value); InvalidateVisual(); }
        }

        public float MaxOffset => Math.Max(0f, _extentSize - _viewportSize);

        public float Offset
        {
            get => _offset;
            set
            {
                float clamped = MathHelper.Clamp(value, 0f, MaxOffset);
                if (MathHelper.Approximately(_offset, clamped)) return;
                _offset = clamped;
                WakeOverlay();
                InvalidateVisual();
                OffsetChanged?.Invoke(_offset);
            }
        }

        public bool AutoHide
        {
            get => _autoHide;
            set
            {
                if (_autoHide == value) return;
                _autoHide = value;
                if (!_autoHide) _visibilityAlpha = 1f;
                InvalidateVisual();
            }
        }

        public void WakeOverlay()
        {
            _visibilityAlpha = 1f;
            _idleTimer = 0d;
            InvalidateVisual();
        }

        private MacRect ComputeThumbRect()
        {
            float trackW = Math.Max(0f, Bounds.Width - 4f);
            if (trackW <= 0f || _extentSize <= 0f) return MacRect.Empty;

            float ratio = MathHelper.Clamp(_viewportSize / _extentSize, 0.10f, 1f);
            float thumbW = MathHelper.Clamp(trackW * ratio, 36f, trackW);
            float scrollable = Math.Max(0f, trackW - thumbW);
            float t = MaxOffset > 0.001f ? MathHelper.Clamp(_offset / MaxOffset, 0f, 1f) : 0f;

            bool active = IsHovered || _isDragging;
            float thumbH = active ? 8f : 6f;
            float x = Bounds.Left + 2f + scrollable * t;
            float y = Bounds.Top + (Bounds.Height - thumbH) * 0.5f;
            return new MacRect(x, y, thumbW, thumbH);
        }

        public override void OnPointerEntered(MacPointerEventArgs e) => WakeOverlay();

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left || MaxOffset <= 0.5f || !IsEnabled)
                return;

            MacRect thumb = ComputeThumbRect();
            if (thumb.Contains(e.Position))
            {
                _isDragging = true;
                _dragStartX = e.Position.X;
                _dragStartOffset = _offset;
                WakeOverlay();
                e.Handled = true;
                return;
            }

            float trackScrollable = Math.Max(1f, Bounds.Width - thumb.Width);
            float clickRatio = MathHelper.Clamp((e.Position.X - Bounds.Left - thumb.Width * 0.5f) / trackScrollable, 0f, 1f);
            Offset = clickRatio * MaxOffset;
            _isDragging = true;
            _dragStartX = e.Position.X;
            _dragStartOffset = _offset;
            e.Handled = true;
        }

        public override void OnPointerMoved(MacPointerEventArgs e)
        {
            if (!_isDragging || MaxOffset <= 0.5f)
                return;

            MacRect thumb = ComputeThumbRect();
            float trackScrollable = Math.Max(1f, Bounds.Width - thumb.Width);
            float deltaX = e.Position.X - _dragStartX;
            Offset = _dragStartOffset + (deltaX / trackScrollable) * MaxOffset;
            e.Handled = true;
        }

        public override void OnPointerReleased(MacPointerEventArgs e)
        {
            if (_isDragging)
            {
                _isDragging = false;
                _idleTimer = 0d;
                e.Handled = true;
                InvalidateVisual();
            }
        }

        public override void OnAnimationTick(double deltaTime)
        {
            if (!_autoHide || MaxOffset <= 0.5f) return;

            if (IsHovered || _isDragging)
            {
                if (_visibilityAlpha < 1f)
                {
                    _visibilityAlpha = Math.Min(1f, _visibilityAlpha + (float)(deltaTime * 6.0));
                    InvalidateVisual();
                }
                _idleTimer = 0d;
                return;
            }

            _idleTimer += deltaTime;
            if (_idleTimer > 1.2 && _visibilityAlpha > 0.25f)
            {
                _visibilityAlpha = Math.Max(0.25f, _visibilityAlpha - (float)(deltaTime * 2.2));
                InvalidateVisual();
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float w = float.IsInfinity(availableSize.Width) ? 240f : availableSize.Width;
            return new MacSize(w, 14f);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty || MaxOffset <= 0.5f)
                return;

            float alpha = _autoHide ? _visibilityAlpha : 1f;
            MacTheme theme = EffectiveTheme;
            bool active = IsHovered || _isDragging;

            if (active)
            {
                MacColor trackColor = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.07 * alpha)
                    : MacColor.FromRgba(0, 0, 0, 0.055 * alpha);
                canvas.DrawRoundRect(
                    Bounds,
                    new MacCornerRadius(Bounds.Height * 0.5f),
                    new MacSolidBrush(ApplyElementOpacity(trackColor)),
                    squircle: false);
            }

            MacRect thumb = ComputeThumbRect();
            double thumbOpacity = active ? 0.58 : 0.36;
            MacColor thumbColor = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, thumbOpacity * alpha)
                : MacColor.FromRgba(0, 0, 0, thumbOpacity * alpha);
            MacColor rimColor = theme.IsDark
                ? MacColor.FromRgba(0, 0, 0, 0.25 * alpha)
                : MacColor.FromRgba(255, 255, 255, 0.38 * alpha);

            canvas.DrawRoundRect(
                thumb,
                new MacCornerRadius(thumb.Height * 0.5f),
                new MacSolidBrush(ApplyElementOpacity(thumbColor)),
                stroke: ApplyElementOpacity(rimColor),
                strokeWidth: 0.75f,
                squircle: false);
        }
    }

    private sealed class AccentSwatchTile : MacElement
    {
        private readonly string _name;
        private bool _isSelected;
        private bool _pressed;

        public event Action? Clicked;

        public AccentSwatchTile(MacAccentColor accent, string name)
        {
            Accent = accent;
            _name = name;
            Height = 46f;
            Cursor = MacCursorType.Hand;
        }

        public MacAccentColor Accent { get; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                InvalidateVisual();
            }
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left || !IsEnabled) return;
            _pressed = true;
            e.Handled = true;
            InvalidateVisual();
        }

        public override void OnPointerReleased(MacPointerEventArgs e)
        {
            if (!_pressed) return;
            _pressed = false;
            e.Handled = true;
            InvalidateVisual();
            if (Bounds.Contains(e.Position) && IsEnabled)
                Clicked?.Invoke();
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float w = float.IsInfinity(availableSize.Width) ? 84f : availableSize.Width;
            return new MacSize(w, 46f);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty) return;

            MacTheme theme = EffectiveTheme;
            MacColor swatch = MacSystemColors.GetAccent(Accent).Resolve(theme.IsDark);
            MacColor top = _pressed ? swatch.Darken(12) : IsHovered ? swatch.Lighten(10) : swatch.Lighten(5);
            MacColor bottom = _pressed ? swatch.Darken(18) : swatch.Darken(6);
            MacCornerRadius corner = new(10f);

            if (_isSelected)
            {
                canvas.DrawRoundRect(
                    Bounds.Inflate(2f, 2f),
                    new MacCornerRadius(12f),
                    fill: null,
                    stroke: ApplyElementOpacity(swatch.WithOpacity(0.75)),
                    strokeWidth: 2f,
                    squircle: true);
            }

            canvas.DrawRoundRect(
                Bounds,
                corner,
                MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.35 : 0.14)),
                strokeWidth: 0.85f,
                squircle: true);

            // Top specular glass highlight
            canvas.DrawLine(
                new MacPoint(Bounds.Left + 10f, Bounds.Top + 1f),
                new MacPoint(Bounds.Right - 10f, Bounds.Top + 1f),
                MacColor.FromRgba(255, 255, 255, 0.34),
                0.9f,
                roundCap: true);

            // Contrast-aware label color (Yellow uses darker label on light yellow for crisp readability)
            MacColor fg = Accent == MacAccentColor.Yellow && !theme.IsDark
                ? MacColor.FromHex("#3A2A00")
                : MacColor.White;

            MacTextStyle style = theme.Typography.Caption1 with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyElementOpacity(fg),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(_name, Bounds.Deflate(4f), style);

            if (_isSelected)
            {
                MacRect dot = new(Bounds.Right - 14f, Bounds.Top + 6f, 8f, 8f);
                canvas.DrawEllipse(dot, new MacSolidBrush(fg.WithOpacity(0.92)));
            }
        }
    }
}
