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
            DemoStrings.T("布局与窗口", "Layouts & Window"),
            DemoStrings.T(
                "展示 macOS 风格标题栏、红黄绿窗口按钮、工具栏、分段标签页、可拖拽分栏、边缘停靠、自适应缩放、滚动条、自动换行与等分网格。",
                "Interactive gallery of macOS titlebars, window buttons, toolbars, segmented tabs, draggable split panes, edge docking, proportional scaling, scrollbars, wrap panels, and uniform grids.")));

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
                "将鼠标移到红黄绿按钮上可看到 × / − / + 图标，点击按钮或工具栏试试看。",
                "Hover the red/yellow/green buttons to reveal × / − / + glyphs, or click any control below."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void ReportChromeEvent(string message, MacAlertSeverity severity = MacAlertSeverity.Info)
        {
            chromeLog.Text = DemoStrings.F("触发操作：{0}", "Action: {0}", message);
            ctx.ToastManager.Show(message, severity, 2.2);
        }

        // Active vs Inactive MacTrafficLights comparison gallery
        var activeLights = new MacTrafficLights { IsWindowActive = true };
        activeLights.CloseClicked += () => ReportChromeEvent(DemoStrings.T("当前窗口：点击了关闭 (×)", "Active Window: Close (×) clicked"), MacAlertSeverity.Warning);
        activeLights.MinimizeClicked += () => ReportChromeEvent(DemoStrings.T("当前窗口：点击了最小化 (−)", "Active Window: Minimize (−) clicked"));
        activeLights.MaximizeClicked += () => ReportChromeEvent(DemoStrings.T("当前窗口：点击了缩放/全屏 (+)", "Active Window: Zoom (+) clicked"), MacAlertSeverity.Success);

        var inactiveLights = new MacTrafficLights { IsWindowActive = false };
        inactiveLights.CloseClicked += () => ReportChromeEvent(DemoStrings.T("后台窗口：点击了关闭 (×)", "Inactive Window: Close (×) clicked"), MacAlertSeverity.Warning);
        inactiveLights.MinimizeClicked += () => ReportChromeEvent(DemoStrings.T("后台窗口：点击了最小化 (−)", "Inactive Window: Minimize (−) clicked"));
        inactiveLights.MaximizeClicked += () => ReportChromeEvent(DemoStrings.T("后台窗口：点击了缩放 (+)", "Inactive Window: Zoom (+) clicked"), MacAlertSeverity.Success);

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
                DemoStrings.T("前台窗口按钮", "Active Window Buttons"),
                DemoStrings.T("鲜明红黄绿圆点 · 悬停显示 ×/−/+", "Colorful red/amber/green dots · hover for ×/−/+")),
            MakeTrafficPill(
                inactiveLights,
                DemoStrings.T("后台窗口按钮", "Inactive Window Buttons"),
                DemoStrings.T("未聚焦时柔和灰色 · 移入后恢复亮色", "Soft gray when unfocused · lights up on hover")),
            12f);

        // Live Embedded Miniature MacTitleBar + MacToolbar Window Preview
        var miniTitleBar = new MacTitleBar
        {
            Title = DemoStrings.T("我的项目 · MainWindow.cs", "My Project · MainWindow.cs"),
            Subtitle = DemoStrings.T("内嵌标题栏与工具栏预览", "Embedded TitleBar & Toolbar Preview"),
            IsWindowActive = true
        };

        miniTitleBar.TrafficLights.CloseClicked += () =>
            ReportChromeEvent(DemoStrings.T("示例窗口：点击了关闭", "Mini Window: Close clicked"), MacAlertSeverity.Warning);
        miniTitleBar.TrafficLights.MinimizeClicked += () =>
            ReportChromeEvent(DemoStrings.T("示例窗口：点击了最小化", "Mini Window: Minimize clicked"));
        miniTitleBar.TrafficLights.MaximizeClicked += () =>
            ReportChromeEvent(DemoStrings.T("示例窗口：点击了全屏缩放", "Mini Window: Zoom clicked"), MacAlertSeverity.Success);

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
            DemoStrings.T("模拟当前窗口获得焦点", "Window Is Active"),
            ControlSize.Small);
        activeToggle.SnapAnimation();
        activeToggle.Toggled += active =>
        {
            miniTitleBar.IsWindowActive = active;
            chromeLog.Text = active
                ? DemoStrings.T("示例标题栏已切换为前台活跃状态。", "Mini titlebar switched to Active state.")
                : DemoStrings.T("示例标题栏已切换为后台未聚焦状态。", "Mini titlebar switched to Inactive state.");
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
            DemoStrings.T("标题栏、窗口按钮与工具栏（MacTitleBar · MacToolbar）", "TitleBar, Window Buttons & Toolbar"),
            DemoStrings.T("对比前台与后台窗口按钮状态，并体验可交互的内嵌标题栏", "Compare active vs. inactive window buttons with a live embedded titlebar"))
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
                "MacTabView 将顶部分段切换栏与多页内容组合在一起，点击标签即可平滑切换不同页面。",
                "MacTabView pairs a smooth segmented header with tabbed content panels for quick switching."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        });

        var overviewTags = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f).AddRange(
            new MacTag("MacTabView", MacTagColor.Blue, icon: MacIconGlyph.Layers),
            new MacTag(DemoStrings.T("平滑切换", "Smooth Tabs"), MacTagColor.Purple, icon: MacIconGlyph.Sparkles),
            new MacTag(DemoStrings.T("清晰排版", "Clean Layout"), MacTagColor.Green, icon: MacIconGlyph.Check),
            new MacTag(DemoStrings.T("中英双语", "Bilingual"), MacTagColor.Orange, icon: MacIconGlyph.Palette));

        var overviewActionRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f);
        var gotoMetricsBtn = new MacPushButton(
            DemoStrings.T("查看「运行表现」", "Jump to Performance"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sliders
        };
        gotoMetricsBtn.Clicked += () => tabView.SelectTab("metrics");

        var gotoSettingsBtn = new MacPushButton(
            DemoStrings.T("查看「样式调整」", "Jump to Settings"),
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
                DemoStrings.T("布局响应", "Layout Speed"),
                "0.38 ms",
                DemoStrings.T("极快", "Fast"),
                MacTagColor.Green),
            MakeMiniMetric(
                DemoStrings.T("动画帧率", "Animation"),
                "120 fps",
                DemoStrings.T("丝滑", "Smooth"),
                MacTagColor.Blue),
            MakeMiniMetric(
                DemoStrings.T("内置控件", "Controls"),
                "125 / 125",
                "100%",
                MacTagColor.Purple));

        var budgetLabel = new MacLabel(
            DemoStrings.T("每帧渲染余量充足，界面保持轻快跟手（82% 富余）", "Plenty of frame headroom keeps the UI light and responsive (82% free)"),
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
            DemoStrings.T("顶部标签栏居中显示", "Center Tab Header"),
            isChecked: true);
        centerHeaderCheck.CheckedChanged += centered =>
        {
            tabView.CenterHeader = centered;
            ctx.ToastManager.Show(
                centered
                    ? DemoStrings.T("顶部标签栏已居中显示。", "Tab header centered.")
                    : DemoStrings.T("顶部标签栏已切换为撑满宽度。", "Tab header stretched to full width."),
                MacAlertSeverity.Info,
                2.0);
        };

        var spacingReadout = new MacLabel(
            DemoStrings.F("标签栏与内容间距：{0} px", "Spacing Below Header: {0} px", 14),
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
                "标签栏与内容间距：{0} px",
                "Spacing Below Header: {0} px",
                px);
        };

        settingsBody.AddRange(centerHeaderCheck, spacingReadout, spacingSlider);
        var settingsPane = new ThemedSurfaceBox(settingsBody, cornerRadius: 10f, useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        tabView
            .AddTab("overview", DemoStrings.T("概览", "Overview"), overviewPane)
            .AddTab("metrics", DemoStrings.T("运行表现", "Performance"), metricsPane)
            .AddTab("settings", DemoStrings.T("样式调整", "Settings"), settingsPane);

        var activeTabCaption = new MacLabel(
            DemoStrings.F("当前标签：{0}", "Active Tab: {0}", DemoStrings.T("概览", "Overview")),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };
        tabView.SelectedTabChanged += tab =>
            activeTabCaption.Text = DemoStrings.F("当前标签：{0}", "Active Tab: {0}", tab.Title);

        var cardBody = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(tabView, activeTabCaption);

        return new MacCard(
            DemoStrings.T("分段标签页（MacTabView）", "Segmented Tabs (MacTabView)"),
            DemoStrings.T("点击顶部分段按钮在「概览」「运行表现」「样式调整」之间切换", "Click the top pill tabs to switch between Overview, Performance, and Settings"))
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
            DemoStrings.F("左侧栏宽度：{0} px（可拖动范围 140–320 px）", "Left Pane Width: {0} px (Range: 140–320 px)", (int)InitialW),
            MacTypographyRole.Callout)
        {
            FontWeight = MacFontWeight.SemiBold
        };

        var splitProgress = new MacProgressBar((InitialW - MinW) / (MaxW - MinW) * 100d, 100d);

        var detailTitle = new MacLabel(
            DemoStrings.T("可拖拽分栏布局", "Draggable Split Layout"),
            MacTypographyRole.Headline);
        var detailDesc = new MacLabel(
            DemoStrings.T(
                "左右拖动中间的细分隔线即可调整侧栏宽度，就像 macOS 访达一样顺手自然。",
                "Drag the thin vertical divider left or right to resize the sidebar just like Finder."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var sideList = new MacListView { RowHeight = 32f }
            .AddItem(new MacListItem("tree", DemoStrings.T("页面结构", "Layout Tree"), null, "14", MacIconGlyph.Layers))
            .AddItem(new MacListItem("tokens", DemoStrings.T("外观主题", "Theme Styles"), null, "8", MacIconGlyph.Palette))
            .AddItem(new MacListItem("springs", DemoStrings.T("流畅动效", "Smooth Motion"), null, "120", MacIconGlyph.Sparkles));
        sideList.SelectedIndex = 0;
        sideList.SelectionChanged += item =>
        {
            if (item == null) return;
            detailTitle.Text = item.Id switch
            {
                "tokens" => DemoStrings.T("浅色与深色外观", "Light & Dark Themes"),
                "springs" => DemoStrings.T("自然流畅的过渡动效", "Natural Smooth Animations"),
                _ => DemoStrings.T("可拖拽分栏布局", "Draggable Split Layout")
            };
            detailDesc.Text = item.Id switch
            {
                "tokens" => DemoStrings.T(
                    "支持浅色与深色自动切换、8 种系统强调色，以及经典与液态玻璃两种界面风格。",
                    "Includes Light and Dark modes, 8 system accent colors, and both Classic and Liquid Glass styles."),
                "springs" => DemoStrings.T(
                    "开关、分段按钮与折叠面板都带有柔和的弹性过渡，点击与滑动都更跟手。",
                    "Switches, segmented controls, and collapsible panels animate with gentle, responsive motion."),
                _ => DemoStrings.T(
                    "左右拖动中间的细分隔线即可调整侧栏宽度，就像 macOS 访达一样顺手自然。",
                    "Drag the thin vertical divider left or right to resize the sidebar just like Finder.")
            };
        };

        var sideContent = new MacStackPanel(MacOrientation.Vertical, 6f)
            .WithPadding(10f, 10f)
            .AddRange(
                new MacLabel(DemoStrings.T("侧边栏", "SIDEBAR"), MacTypographyRole.Caption2)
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
                new MacLabel(DemoStrings.T("左侧栏宽度占比", "Left Pane Width Ratio"), MacTypographyRole.Caption1) { IsSecondary = true },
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
                "左侧栏宽度：{0} px（可拖动范围 140–320 px）",
                "Left Pane Width: {0} px (Range: 140–320 px)",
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
            DemoStrings.T("可拖拽分栏（MacResizablePane）", "Draggable Split Pane (MacResizablePane)"),
            DemoStrings.T("拖动分隔线或点击右侧快捷按钮，实时调整侧栏宽度", "Drag the divider or use preset buttons to resize the left pane"))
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

        dockHeaderRow.Add(new MacLabel(DemoStrings.T("边缘停靠布局（MacDockPanel）", "Edge Docking (MacDockPanel)"), MacTypographyRole.Headline), 0, 0);

        var dockPanel = new MacDockPanel
        {
            LastChildFill = true,
            Height = 196f,
            Padding = new MacThickness(6f)
        };

        var fillToggle = new MacSwitch(true, DemoStrings.T("末项填满中间", "Fill Center"), ControlSize.Small);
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
            .Add(MakeDockRegion(DemoStrings.T("顶部导航栏", "Top · Header"), MacColor.FromHex("#007AFF"), height: 32f), MacDock.Top)
            .Add(MakeDockRegion(DemoStrings.T("底部状态栏", "Bottom · Status"), MacColor.FromHex("#AF52DE"), height: 28f), MacDock.Bottom)
            .Add(MakeDockRegion(DemoStrings.T("左侧", "Left"), MacColor.FromHex("#34C759"), width: 64f), MacDock.Left)
            .Add(MakeDockRegion(DemoStrings.T("右侧", "Right"), MacColor.FromHex("#FF9500"), width: 64f), MacDock.Right)
            .Add(MakeDockRegion(DemoStrings.T("中间内容区", "Center Content"), MacColor.FromHex("#FF2D55")), MacDock.Left);

        var dockFrame = new ThemedSurfaceBox(dockPanel, cornerRadius: 10f, useSubtleTint: true)
        {
            ClipToBounds = true
        };

        dockCol.AddRange(
            dockHeaderRow,
            dockFrame,
            new MacLabel(
                DemoStrings.T("子元素按顺序贴合上、下、左、右边缘，最后一个元素自动填满中间区域。", "Children dock to the Top, Bottom, Left, and Right edges while the last item fills the center."),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true });

        // --- Sub-section B (Right): MacViewbox ---
        var viewboxCol = new MacStackPanel(MacOrientation.Vertical, 8f);
        viewboxCol.Add(new MacLabel(DemoStrings.T("等比缩放容器（MacViewbox）", "Proportional Scaling (MacViewbox)"), MacTypographyRole.Headline));

        var badgeContent = new VectorStudioBadge();
        var viewbox = new MacViewbox(badgeContent, MacImageStretch.Uniform)
        {
            Height = 148f,
            Padding = new MacThickness(8f)
        };

        var viewboxStatus = new MacLabel(
            DemoStrings.T("缩放方式：等比适应（保持比例完整居中）", "Mode: Uniform (keeps aspect ratio centered)"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var stretchSeg = new MacSegmentedControl(
            DemoStrings.T("等比适应", "Uniform"),
            DemoStrings.T("拉伸铺满", "Fill"),
            DemoStrings.T("原始大小", "None"))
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
                    viewboxStatus.Text = DemoStrings.T("缩放方式：拉伸铺满（填满整个区域）", "Mode: Fill (stretches to fill the box)");
                    break;
                case 2:
                    viewbox.Stretch = MacImageStretch.None;
                    viewboxStatus.Text = DemoStrings.T("缩放方式：原始大小（不缩放）", "Mode: None (original unscaled size)");
                    break;
                default:
                    viewbox.Stretch = MacImageStretch.Uniform;
                    viewboxStatus.Text = DemoStrings.T("缩放方式：等比适应（保持比例完整居中）", "Mode: Uniform (keeps aspect ratio centered)");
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
                "滚动条位置：{0} / {1} px（{2}%）",
                "Scroll Position: {0} / {1} px ({2}%)",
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
                "示例条目 #{0:00} · 拖动任意滚动条即可查看联动效果",
                "Sample Row #{0:00} · Drag any scrollbar to test live sync",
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
            DemoStrings.T("空闲时自动隐藏", "Auto-Hide When Idle"),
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
        scrollStage.Add(MakeVerticalBarShowcase(verticalAlwaysBar, DemoStrings.T("常驻显示", "Always On")), 0, 1);
        scrollStage.Add(MakeVerticalBarShowcase(verticalAutoHideBar, DemoStrings.T("自动淡隐", "Auto-Hide")), 0, 2);

        var horizRow = new MacStackPanel(MacOrientation.Vertical, 4f).AddRange(
            new MacLabel(
                DemoStrings.T("水平滚动条（拖动滑块可与上方列表和垂直滚动条实时联动）", "Horizontal Scrollbar (drag thumb to sync with the list and vertical bars above)"),
                MacTypographyRole.Caption2)
            { IsSecondary = true },
            new ThemedSurfaceBox(horizontalCapsuleBar, cornerRadius: 9f, useSubtleTint: true)
            {
                Padding = new MacThickness(6f, 4f)
            });

        scrollSection.AddRange(scrollHeaderRow, scrollStage, horizRow);
        cardStack.Add(scrollSection);

        return new MacCard(
            DemoStrings.T("停靠布局、自适应缩放与滚动条", "Dock Layout, Scaling & Scrollbars"),
            DemoStrings.T("边缘停靠、等比缩放容器，以及相互联动的垂直与水平滚动条", "Edge docking, proportional scaling, and synchronized vertical & horizontal scrollbars"))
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
            DemoStrings.T("自动换行布局（MacWrapPanel）", "Auto-Wrapping Tags (MacWrapPanel)"),
            MacTypographyRole.Headline));

        var wrapPanel = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);
        var wrapStatus = new MacLabel(string.Empty, MacTypographyRole.Caption1) { IsSecondary = true };

        var tagSpecs = new (string Zh, string En, MacTagColor Color, MacIconGlyph Icon, bool Selected)[]
        {
            ("液态玻璃", "Liquid Glass", MacTagColor.Blue, MacIconGlyph.Sparkles, true),
            ("圆润边角", "Smooth Corners", MacTagColor.Purple, MacIconGlyph.Layers, true),
            ("丝滑动画", "Smooth Motion", MacTagColor.Green, MacIconGlyph.Check, false),
            ("硬件加速", "GPU Boost", MacTagColor.Orange, MacIconGlyph.Settings, false),
            ("背景模糊", "Backdrop Blur", MacTagColor.Pink, MacIconGlyph.Palette, false),
            ("高刷新率", "High Refresh", MacTagColor.Accent, MacIconGlyph.Sliders, true),
            ("高清显示", "Retina 2x", MacTagColor.Blue, MacIconGlyph.Overview, false),
            ("Windows", "Windows", MacTagColor.Neutral, MacIconGlyph.Folder, false),
            ("Linux", "Linux", MacTagColor.Neutral, MacIconGlyph.Shield, false),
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
                "点击任意标签切换选中状态 · 已选 {0} / {1} 项",
                "Click tags to toggle selection · {0} of {1} selected",
                selected,
                tags.Count);
        }

        for (int i = 0; i < tagSpecs.Length; i++)
        {
            var spec = tagSpecs[i];
            var tag = new MacTag(DemoStrings.T(spec.Zh, spec.En), spec.Color, icon: spec.Icon)
            {
                IsSelected = spec.Selected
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
            DemoStrings.T("添加标签", "Add Tag"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Plus
        };
        addChipBtn.Clicked += () =>
        {
            MacTagColor color = (MacTagColor)((extraChipIndex % 7) + 1);
            var chip = new MacTag(
                DemoStrings.F("新标签 #{0}", "Tag #{0}", extraChipIndex++),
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
            DemoStrings.T("全部选中", "Select All"),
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
            DemoStrings.T("等分网格（MacUniformGrid）· 系统强调色", "Uniform Grid · Accent Colors"),
            MacTypographyRole.Headline));

        var uniformGrid = new MacUniformGrid(columns: 4, rows: 2, spacing: 8f);

        var accentDefs = new (MacAccentColor Accent, string Zh, string En)[]
        {
            (MacAccentColor.Blue, "蓝色", "Blue"),
            (MacAccentColor.Purple, "紫色", "Purple"),
            (MacAccentColor.Pink, "粉色", "Pink"),
            (MacAccentColor.Red, "红色", "Red"),
            (MacAccentColor.Orange, "橙色", "Orange"),
            (MacAccentColor.Yellow, "黄色", "Yellow"),
            (MacAccentColor.Green, "绿色", "Green"),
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
                    DemoStrings.F("已切换强调色为：{0}", "Accent color set to {0}", DemoStrings.T(def.Zh, def.En)),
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
                DemoStrings.T("4×2 等分网格：点击任意色块即可实时更换整个界面的强调色。", "4×2 equal-cell grid: click any swatch to update the accent color live."),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true });

        return new MacCard(
            DemoStrings.T("自动换行与等分网格", "Wrap Panel & Uniform Grid"),
            DemoStrings.T("空间不足时自动换行的标签排布，以及整齐等分的强调色网格", "Flow-wrapping tag chips and an equal-cell accent color grid"))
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
            canvas.DrawText(DemoStrings.T("矢量 · 2x", "Vector · 2x"), new MacRect(Bounds.X + 60f, Bounds.Y + 37f, Bounds.Width - 70f, 15f), subStyle);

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
