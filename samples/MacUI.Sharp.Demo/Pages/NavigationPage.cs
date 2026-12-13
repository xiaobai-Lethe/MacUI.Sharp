using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 8: Navigation, Steps, Carousel &amp; Markdown featuring <see cref="MacPageHeader"/>,
/// <see cref="MacBreadcrumb"/>, <see cref="MacSteps"/>, <see cref="MacPagination"/>,
/// <see cref="MacCollapse"/> (Accordion), <see cref="MacDescriptions"/>, <see cref="MacTimeline"/>,
/// <see cref="MacCarousel"/> + <see cref="MacPipsPager"/>, and a rich live <see cref="MacMarkdownView"/>.
/// </summary>
public static class NavigationPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();

        // --- 1. MacPageHeader (Title, Subtitle, BackButton, Badge, Trailing Actions) ---
        var headerTrailing = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        };
        var deployBtn = new MacPushButton(
            DemoStrings.T("发布版本", "Deploy Release"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        deployBtn.Clicked += () => ctx.ToastManager.Success(
            DemoStrings.T("版本发布流水线已成功加入队列。", "Deployment pipeline queued cleanly."));

        var historyBtn = new MacPushButton(
            DemoStrings.T("发布记录", "History"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        historyBtn.Clicked += () => ctx.OpenDrawer(
            DemoStrings.T("版本发布记录", "Release History"),
            DemoStrings.T("近期已公证并签名的发布版本", "Recent notarized builds"));
        headerTrailing.AddRange(historyBtn, deployBtn);

        var pageHeader = new MacPageHeader(
            title: DemoStrings.T("导航、步骤与富文本内容", "Navigation, Steps & Rich Content"),
            subtitle: DemoStrings.T(
                "页面头部栏、访达路径面包屑、分步向导、分页条、手风琴、描述列表、时间轴、轮播与 Markdown 文档。",
                "Page headers, Finder breadcrumbs, multi-step wizards, pagination, accordions, timelines, carousels, and Markdown."),
            showBackButton: true,
            backLabel: DemoStrings.T("总览首页", "Overview"))
        {
            BadgeContent = new MacTag(DemoStrings.T("v2.0 工作台", "v2.0 Studio"), MacTagColor.Blue, icon: MacIconGlyph.Sparkles),
            TrailingContent = headerTrailing,
            ShowBottomDivider = true
        };
        pageHeader.BackClicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PageOverview);
        page.Add(pageHeader);

        // --- 2. Breadcrumb + Steps + Pagination ---
        var navStack = new MacStackPanel(MacOrientation.Vertical, 14f);

        var breadcrumbRow = new MacGrid { ColumnSpacing = 10f };
        breadcrumbRow.Columns.Add(MacGridLength.Star(1f));
        breadcrumbRow.Columns.Add(MacGridLength.Auto);
        breadcrumbRow.Rows.Add(MacGridLength.Auto);

        var breadcrumb = new MacBreadcrumb
        {
            ShowBackground = true,
            ShowRootIcon = true,
            MaxVisibleItems = 5
        };

        void ResetBreadcrumb()
        {
            breadcrumb.SetItems(new[]
            {
                new MacBreadcrumbItem("hd", "Macintosh HD", MacIconGlyph.Folder),
                new MacBreadcrumbItem("users", DemoStrings.T("用户", "Users")),
                new MacBreadcrumbItem("studio", DemoStrings.T("工作台", "Studio")),
                new MacBreadcrumbItem("proj", "MacUI.Sharp"),
                new MacBreadcrumbItem("src", DemoStrings.T("控件库", "Controls")),
                new MacBreadcrumbItem("nav", DemoStrings.T("导航组件", "Navigation"))
            });
        }
        ResetBreadcrumb();

        var breadcrumbStatus = new MacLabel(
            DemoStrings.T(
                "点击任意上级路径段可快速跳转；点击“重置路径”恢复完整访达路径。",
                "Click any ancestor segment to navigate; click Reset to restore full Finder path."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };
        breadcrumb.ItemClicked += (item, idx) =>
            breadcrumbStatus.Text = DemoStrings.F(
                "已导航至 “{0}”（第 {1} 级目录）",
                "Navigated to \"{0}\" (depth {1})",
                item.Title,
                idx + 1);

        var resetCrumbBtn = new MacPushButton(
            DemoStrings.T("重置路径", "Reset Path"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        resetCrumbBtn.Clicked += () =>
        {
            ResetBreadcrumb();
            breadcrumbStatus.Text = DemoStrings.T(
                "已恢复完整的访达面包屑路径。",
                "Restored full Finder breadcrumb path.");
        };

        breadcrumbRow.Add(breadcrumb, 0, 0);
        breadcrumbRow.Add(resetCrumbBtn, 0, 1);

        // Steps Wizard
        var steps = new MacSteps(MacOrientation.Horizontal, clickable: true)
            .AddStep(
                DemoStrings.T("环境配置", "Configure"),
                DemoStrings.T("选定 5 个 .NET 框架", "Select 5 .NET TFMs"),
                MacIconGlyph.Settings)
            .AddStep(
                DemoStrings.T("多端编译", "Compile"),
                "Skia + Win32 + Linux",
                MacIconGlyph.Layers)
            .AddStep(
                DemoStrings.T("视觉校验", "Verify"),
                DemoStrings.T("2x Retina 高分快照", "2x Retina Snapshots"),
                MacIconGlyph.Check)
            .AddStep(
                DemoStrings.T("正式发布", "Publish"),
                DemoStrings.T("签名 NuGet 工具包", "Signed NuGet Packages"),
                MacIconGlyph.Sparkles);
        steps.SetCurrent(1);

        var stepButtons = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f);
        var prevStepBtn = new MacPushButton(DemoStrings.T("上一步", "Previous"), MacButtonVariant.Secondary, ControlSize.Small);
        prevStepBtn.Clicked += () => steps.Previous();
        var nextStepBtn = new MacPushButton(DemoStrings.T("下一步", "Next Step"), MacButtonVariant.Primary, ControlSize.Small);
        nextStepBtn.Clicked += () => steps.Next();
        var errStepBtn = new MacPushButton(DemoStrings.T("标记异常", "Mark Error"), MacButtonVariant.Destructive, ControlSize.Small);
        errStepBtn.Clicked += () => steps.MarkError(steps.CurrentIndex);
        stepButtons.AddRange(prevStepBtn, nextStepBtn, errStepBtn);

        // Pagination
        var paginationStatus = new MacLabel(
            DemoStrings.T("当前显示第 21–30 项，共 248 项（第 3 页）", "Showing items 21–30 of 248 (Page 3)"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };
        var pagination = new MacPagination(totalItems: 248, pageSize: 10, currentPage: 3)
        {
            ShowTotalText = true
        };
        pagination.PageChanged += p =>
        {
            int start = (p - 1) * 10 + 1;
            int end = Math.Min(248, p * 10);
            paginationStatus.Text = DemoStrings.F(
                "当前显示第 {0}–{1} 项，共 248 项（第 {2} 页）",
                "Showing items {0}–{1} of 248 (Page {2})",
                start,
                end,
                p);
        };

        navStack.AddRange(
            new MacLabel(DemoStrings.T("MacBreadcrumb · 访达路径栏", "MacBreadcrumb · Finder Path Bar"), MacTypographyRole.Headline),
            breadcrumbRow,
            breadcrumbStatus,
            new MacDivider(),
            new MacLabel(DemoStrings.T("MacSteps · 交互式发布向导", "MacSteps · Interactive Release Wizard"), MacTypographyRole.Headline),
            steps,
            stepButtons,
            new MacDivider(),
            new MacLabel(DemoStrings.T("MacPagination · 胶囊分页条", "MacPagination · Numeric Page Strip"), MacTypographyRole.Headline),
            pagination,
            paginationStatus);

        page.Add(new MacCard(
            DemoStrings.T("面包屑、步骤条与分页器", "Breadcrumbs, Steps & Pagination"),
            DemoStrings.T("支持自动折叠溢出的路径栏、可点击步骤向导与页码导航条", "Overflow collapsing paths, clickable step indicators & page navigation"))
        {
            Content = navStack
        });

        // --- 3. Accordion (MacCollapse) | Key-Value Spec (MacDescriptions) ---
        var collapse = new MacCollapse(accordion: true, bordered: true)
            .AddItem(new MacCollapseItem(
                "render",
                DemoStrings.T("硬件图形渲染管线", "Hardware Rendering Pipeline"),
                new MacLabel(
                    DemoStrings.T(
                        "Windows 平台优先探测 ANGLE Direct3D 11，随后按序回退 WGL OpenGL 与 Skia 软件 CPU；Linux X11 平台按 EGL、GLX 与软件渲染顺序探测，并内置 GPU 驱动黑名单保护机制。",
                        "Win32 probes ANGLE Direct3D 11 first, then WGL OpenGL, then Skia Software CPU. Linux X11 probes EGL, GLX, and Software with an integrated GPU driver blacklist guard."),
                    MacTypographyRole.Subheadline)
                { IsSecondary = true, WordWrap = true },
                subtitle: DemoStrings.T("零闪烁多后端无缝切换呈现", "Zero-flicker multi-backend presentation"),
                isExpanded: true,
                icon: MacIconGlyph.Sparkles))
            .AddItem(new MacCollapseItem(
                "type",
                DemoStrings.T("苹果原生字体与排版规范", "Apple Typography & Metrics"),
                new MacLabel(
                    DemoStrings.T(
                        "精准还原 macOS 从大标题（26pt）到次级注脚（10pt）的完整字阶体系，结合 Skia 亚像素抗锯齿塑形与 Windows/Linux 中英文字体智能回退链。",
                        "Calibrated macOS type scale from LargeTitle (26pt) to Caption2 (10pt) with crisp subpixel Skia glyph shaping and automatic font fallback across Windows & Linux."),
                    MacTypographyRole.Subheadline)
                { IsSecondary = true, WordWrap = true },
                subtitle: DemoStrings.T("SF Pro · 苹方 / 微软雅黑 · Inter", "SF Pro · Segoe UI Variable · Inter"),
                isExpanded: false,
                icon: MacIconGlyph.Layers))
            .AddItem(new MacCollapseItem(
                "physics",
                DemoStrings.T("RK4 弹簧物理动画时钟", "RK4 Spring Animation Clock"),
                new MacLabel(
                    DemoStrings.T(
                        "采用四阶龙格-库塔（Runge-Kutta）弹簧求解器，在 60Hz–120Hz 刷新率下丝滑驱动开关、分段控件胶囊、轮播滑动与抽屉弹出动画。",
                        "Fourth-order Runge-Kutta spring solver drives toggles, segmented control pills, carousel swipes, and drawers smoothly at 60–120Hz."),
                    MacTypographyRole.Subheadline)
                { IsSecondary = true, WordWrap = true },
                subtitle: DemoStrings.T("内置轻快、顺滑与弹性三档物理预设", "Snappy, Smooth & Bouncy presets"),
                isExpanded: false,
                icon: MacIconGlyph.Sliders));
        collapse.SnapAnimations();

        var descriptions = new MacDescriptions(DemoStrings.T("MacUI.Sharp 系统技术规格", "MacUI.Sharp System Specification"), columns: 2, bordered: true)
            .AddItem(DemoStrings.T("UI 框架", "Framework"), "MacUI.Sharp 2.0", valueColor: MacColor.FromHex("#007AFF"))
            .AddItem(DemoStrings.T("目标框架", "Target TFMs"), "net48, net8–net11")
            .AddItem(DemoStrings.T("图形引擎", "Graphics Engine"), "SkiaSharp 3.x")
            .AddItem(DemoStrings.T("色彩空间", "Color Space"), "Display P3 / OKLCH", valueColor: MacColor.FromHex("#AF52DE"))
            .AddItem(DemoStrings.T("圆角几何", "Corner Geometry"), DemoStrings.T("G2 连续超椭圆", "G2 Continuous Squircle"))
            .AddItem(DemoStrings.T("构建状态", "Build Health"), DemoStrings.T("0 警告 · 0 错误", "0 Warnings · 0 Errors"), valueColor: MacColor.FromHex("#34C759"))
            .AddItem(
                DemoStrings.T("宿主平台", "Host Platforms"),
                DemoStrings.T("Windows（Win32 P/Invoke）与 Linux（X11 P/Invoke）", "Windows (Win32 P/Invoke) & Linux (X11 P/Invoke)"),
                colSpan: 2);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacCollapse · 弹簧折叠手风琴", "MacCollapse · Spring Accordion"),
                DemoStrings.T("单展开手风琴模式下的顺滑阻尼展开面板", "Smooth expandable panels with single-open accordion mode"))
            { Content = collapse },
            new MacCard(
                DemoStrings.T("MacDescriptions · 参数描述表", "MacDescriptions · Metadata Grid"),
                DemoStrings.T("带边框多列苹果“系统信息”风格键值参数网格", "Bordered multi-column Apple System Information key-value table"))
            { Content = descriptions }));

        // --- 4. Timeline | Carousel + Synchronized PipsPager ---
        var timeline = new MacTimeline(MacTimelineMode.Left)
            .AddItem(new MacTimelineItem(
                DemoStrings.T("阶段一 · 核心架构与菜单系统", "Wave 1 · Core Architecture & Menus"),
                DemoStrings.T(
                    "构建 MacPopupLayer、原生菜单栏 MacMenuBar、多级联右键菜单 MacContextMenu、气泡弹出层与 ⌘K 聚光灯命令面板。",
                    "Added MacPopupLayer, MacMenuBar, cascading MacContextMenu, MacPopover & Spotlight MacCommandPalette."),
                DemoStrings.T("里程碑 1", "Milestone 1"),
                MacColor.FromHex("#007AFF"),
                MacIconGlyph.Sparkles))
            .AddItem(new MacTimelineItem(
                DemoStrings.T("阶段二 · 表单输入、选择器与取色器", "Wave 2 · Inputs, Selectors & Pickers"),
                DemoStrings.T(
                    "交付带校验的表单输入、多行文本域、验证码框、双栏穿梭框、图形日历、模拟表盘与 OKLCH 色彩工作室。",
                    "Delivered validated inputs, MacTextArea, MacOtpInput, MacTransfer, MacCalendar, Analog Clock & OKLCH Color Studio."),
                DemoStrings.T("里程碑 2", "Milestone 2"),
                MacColor.FromHex("#AF52DE"),
                MacIconGlyph.Palette))
            .AddItem(new MacTimelineItem(
                DemoStrings.T("阶段三 · 浮层通知、导航与文档", "Wave 3 · Overlays, Navigation & Showcase"),
                DemoStrings.T(
                    "完成液态玻璃轻提示、通知中心、侧滑抽屉、聚光灯新手导览、轮播卡片与原生 Markdown 文档渲染器。",
                    "Built MacToastManager, MacNotificationCenter, MacDrawer, MacTourOverlay, MacCarousel & MacMarkdownView."),
                DemoStrings.T("里程碑 3", "Milestone 3"),
                MacColor.FromHex("#FF9500"),
                MacIconGlyph.Bell))
            .AddItem(new MacTimelineItem(
                DemoStrings.T("阶段四 · 企业级表格、图表与工作区", "Wave 4 · Enterprise DataGrid, Charts & Workspace"),
                DemoStrings.T(
                    "发布 O(1) 虚拟化 10 万行表格、树形数据表、6 种苹果健康原生图表、Xcode 停靠区与信息聊天视图。",
                    "Shipped O(1) 100k-row MacDataGrid, MacTreeDataGrid, 6 native MacChart modes, Xcode Dock & iMessage Chat."),
                DemoStrings.T("里程碑 4", "Milestone 4"),
                MacColor.FromHex("#34C759"),
                MacIconGlyph.Check));

        // Carousel with 4 vibrant Apple feature cards + standalone synchronized MacPipsPager
        var carouselStack = new MacStackPanel(MacOrientation.Vertical, 10f);

        MacElement MakeSlide(string eyebrow, string title, string copy, MacColor top, MacColor bottom)
        {
            var slideBody = new MacStackPanel(MacOrientation.Vertical, 6f)
                .WithPadding(22f, 20f, 22f, 34f)
                .AddRange(
                    new MacLabel(eyebrow, MacTypographyRole.Caption1) { Color = MacColor.White.WithOpacity(0.85) },
                    new MacLabel(title, MacTypographyRole.Title2) { Color = MacColor.White },
                    new MacLabel(copy, MacTypographyRole.Subheadline) { Color = MacColor.White.WithOpacity(0.90), WordWrap = true });

            return new MacBorder(slideBody)
            {
                CornerRadius = new MacCornerRadius(14f),
                UseSquircle = true,
                BorderThickness = 1f,
                BorderColor = MacColor.FromRgba(255, 255, 255, 0.25),
                Background = MacLinearGradientBrush.Vertical(top, bottom)
            };
        }

        var carousel = new MacCarousel
        {
            Height = 208f,
            ShowArrows = true,
            ShowPips = true
        };
        carousel
            .AddSlide(MakeSlide(
                "MACOS 26 TAHOE",
                DemoStrings.T("液态玻璃光学引擎", "Liquid Glass Optics"),
                DemoStrings.T(
                    "基于 Skia SaveLayer 实时背景高斯模糊，叠加顶部高光折射冠与细腻磨砂微粒质感。",
                    "Real Skia SaveLayer backdrop blur with refractive specular crown highlights and subtle surface grain."),
                MacColor.FromHex("#0A84FF"),
                MacColor.FromHex("#5856D6")))
            .AddSlide(MakeSlide(
                DemoStrings.T("企业级数据承载", "ENTERPRISE DATA"),
                DemoStrings.T("十万级虚拟滚动行", "100,000 Virtual Rows"),
                DemoStrings.T(
                    "严格 O(可见行) 渲染复杂度，支持吸顶毛玻璃表头、排序筛选、行内编辑与底部汇总栏。",
                    "Strict O(visible) row rendering with sticky frosted headers, sorting, filtering, inline editing & summaries."),
                MacColor.FromHex("#30D158"),
                MacColor.FromHex("#0F766E")))
            .AddSlide(MakeSlide(
                DemoStrings.T("健康与体能图表", "HEALTH & ACTIVITY"),
                DemoStrings.T("原生矢量数据图表", "Native Vector Charts"),
                DemoStrings.T(
                    "平滑 Catmull-Rom 三次贝塞尔折线/面积图、超椭圆柱状图、堆叠柱图与环形饼图。",
                    "Smooth Catmull-Rom cubic Bezier Area/Line graphs, Squircle Bars, Stacked Bars, Pie & Donut charts."),
                MacColor.FromHex("#FF375F"),
                MacColor.FromHex("#AF52DE")))
            .AddSlide(MakeSlide(
                DemoStrings.T("零三方 UI 依赖", "ZERO DEPENDENCIES"),
                DemoStrings.T("全面覆盖 5 大 .NET 版本", "5 .NET Target Frameworks"),
                DemoStrings.T(
                    "一套纯净 C# 代码横跨 .NET Framework 4.8 至 .NET 11，同步原生支持 Windows 与 Linux。",
                    "One clean codebase spanning .NET Framework 4.8 through .NET 11 on both Windows and Linux."),
                MacColor.FromHex("#FF9F0A"),
                MacColor.FromHex("#FF453A")));
        carousel.SnapAnimation();

        var standalonePips = new MacPipsPager(pageCount: 4, selectedIndex: 0)
        {
            ShowPillBackdrop = true
        };
        standalonePips.SnapAnimation();

        bool syncingPips = false;
        carousel.SelectedIndexChanged += idx =>
        {
            if (syncingPips) return;
            syncingPips = true;
            standalonePips.SelectedIndex = idx;
            syncingPips = false;
        };
        standalonePips.SelectedIndexChanged += idx =>
        {
            if (syncingPips) return;
            syncingPips = true;
            carousel.GoTo(idx);
            syncingPips = false;
        };

        var pipsRow = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.Center,
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.T("独立圆点分页器（MacPipsPager）：", "Standalone MacPipsPager:"), MacTypographyRole.Caption1) { IsSecondary = true },
            standalonePips);

        carouselStack.AddRange(carousel, pipsRow);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacTimeline · 版本演进时间轴", "MacTimeline · Release Milestones"),
                DemoStrings.T("纵向活动流，支持语义色彩圆点与矢量图标徽标", "Vertical activity feed with semantic dots & SF glyphs"))
            { Content = timeline },
            new MacCard(
                DemoStrings.T("MacCarousel 与 MacPipsPager", "MacCarousel & MacPipsPager"),
                DemoStrings.T("弹簧阻尼特性轮播卡片，搭配液态玻璃切换箭头与圆点指示器", "Spring-animated feature slides with glass arrows & dot pager"))
            { Content = carouselStack }));

        // --- 5. Rich Live MacMarkdownView ---
        string sampleMarkdown = DemoStrings.T(
            "# MacUI.Sharp 架构设计指南\n\n" +
            "欢迎体验 **MacUI.Sharp**，一款 *拟真级* Apple macOS 桌面 UI 框架，原生支持 **液态玻璃（Liquid Glass）** 实时模糊与 `net48` 至 `net11.0` 多框架运行。参阅 [Apple HIG 设计指南](https://developer.apple.com/design/human-interface-guidelines) 了解更多材质与交互规范。\n\n" +
            "## 核心工程亮点\n\n" +
            "- **保留模式视觉树**：内置 G2 连续曲率超椭圆（Squircle）圆角几何\n" +
            "- **真实背景模糊**：基于 SkiaSharp `SaveLayer` 高斯滤镜实现毛玻璃折射\n" +
            "- **OKLCH 感知色彩**：在浅色与深色模式间自动保持视觉对比度一致\n\n" +
            "> “设计不只是外观和感受，设计关乎它如何运作。” — Apple 设计哲学\n\n" +
            "### 快速上手示例\n\n" +
            "```csharp\n" +
            "var theme = MacTheme.Create(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue);\n" +
            "var root = new MacWindowRoot(theme);\n" +
            "root.TitleBar.Title = \"MacUI.Sharp 拟真工作台\";\n" +
            "```\n\n" +
            "### 跨平台支持矩阵\n\n" +
            "| 目标平台 | 窗口宿主 | 主 GPU 后端 | 自动降级方案 |\n" +
            "| --- | --- | --- | --- |\n" +
            "| Windows | Win32 P/Invoke | ANGLE D3D11 | WGL / 软件渲染 |\n" +
            "| Linux | X11 P/Invoke | EGL 硬件加速 | GLX / 软件渲染 |\n" +
            "| 无头离屏 | Skia Offscreen | CPU 2x Retina | PNG 高分快照 |\n",
            "# MacUI.Sharp Architecture Guide\n\n" +
            "Welcome to **MacUI.Sharp**, a *photorealistic* Apple macOS UI framework supporting **Liquid Glass** vibrancy and `net48` through `net11.0`. Explore the [Apple HIG Reference](https://developer.apple.com/design/human-interface-guidelines) for material guidelines.\n\n" +
            "## Key Engineering Highlights\n\n" +
            "- **Retained Visual Tree** with crisp G2 continuous Squircle geometry\n" +
            "- **Real Backdrop Blur** via SkiaSharp `SaveLayer` image filters\n" +
            "- **OKLCH Perceptual Color** math for Light & Dark adaptive accents\n\n" +
            "> \"Design is not just what it looks like and feels like. Design is how it works.\" — Apple Design Philosophy\n\n" +
            "### Quick Start Snippet\n\n" +
            "```csharp\n" +
            "var theme = MacTheme.Create(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue);\n" +
            "var root = new MacWindowRoot(theme);\n" +
            "root.TitleBar.Title = \"MacUI.Sharp Studio\";\n" +
            "```\n\n" +
            "### Supported Platform Matrix\n\n" +
            "| Target | Window Host | Primary GPU | Fallback |\n" +
            "| --- | --- | --- | --- |\n" +
            "| Windows | Win32 P/Invoke | ANGLE D3D11 | WGL / Software |\n" +
            "| Linux | X11 P/Invoke | EGL Hardware | GLX / Software |\n" +
            "| Headless | Skia Offscreen | CPU 2x Retina | PNG Snapshot |\n");

        var markdownView = new MacMarkdownView(sampleMarkdown)
        {
            Height = 400f
        };
        markdownView.LinkClicked += url =>
            ctx.ToastManager.Show(
                DemoStrings.F("已点击 Markdown 链接 → {0}", "Markdown link clicked -> {0}", url),
                MacAlertSeverity.Info,
                2.8);

        page.Add(new MacCard(
            DemoStrings.T("MacMarkdownView · 富文本 Markdown 渲染器", "MacMarkdownView · Rich Document Renderer"),
            DemoStrings.T(
                "原生支持多级标题、粗斜体/行内代码/链接、引用块、语法围栏代码块与 GFM 表格",
                "Headings, inline bold/italic/code/links, blockquotes, fenced code blocks & Markdown tables"))
        {
            Content = markdownView
        });

        return page;
    }
}
