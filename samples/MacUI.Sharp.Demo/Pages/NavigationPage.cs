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
            title: DemoStrings.T("导航与文档", "Navigation & Docs"),
            subtitle: DemoStrings.T(
                "包含页面顶栏、路径面包屑、步骤条、分页器、折叠手风琴、信息列表、时间轴、轮播卡片与 Markdown 文档。",
                "Page headers, breadcrumbs, step wizards, pagination, accordions, info tables, timelines, carousels, and Markdown."),
            showBackButton: true,
            backLabel: DemoStrings.T("首页概览", "Overview"))
        {
            BadgeContent = new MacTag(DemoStrings.T("v2.0 示例", "v2.0 Demo"), MacTagColor.Blue, icon: MacIconGlyph.Sparkles),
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
                new MacBreadcrumbItem("studio", DemoStrings.T("项目", "Projects")),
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
                DemoStrings.T("跨平台图形渲染", "Cross-Platform Graphics"),
                new MacLabel(
                    DemoStrings.T(
                        "在 Windows 与 Linux 上都会优先启用硬件加速以保证画面流畅；在虚拟机或老旧显卡环境下，会自动切换为兼容软件渲染。",
                        "Uses hardware acceleration on Windows and Linux when available, and automatically switches to software rendering on older drivers or VMs."),
                    MacTypographyRole.Subheadline)
                { IsSecondary = true, WordWrap = true },
                subtitle: DemoStrings.T("自动适配显卡环境，流畅稳定", "Automatic GPU with smooth fallback"),
                isExpanded: true,
                icon: MacIconGlyph.Sparkles))
            .AddItem(new MacCollapseItem(
                "type",
                DemoStrings.T("清晰舒适的字体排版", "Crisp Typography"),
                new MacLabel(
                    DemoStrings.T(
                        "遵循 macOS 清晰的字号层级，从大标题到小注释比例协调，并自动匹配 Windows 与 Linux 下的中英文字体。",
                        "Follows Apple's clear typographic hierarchy from large titles to captions with automatic system font matching on Windows & Linux."),
                    MacTypographyRole.Subheadline)
                { IsSecondary = true, WordWrap = true },
                subtitle: DemoStrings.T("自动匹配系统字体", "Clean Chinese & English font pairing"),
                isExpanded: false,
                icon: MacIconGlyph.Layers))
            .AddItem(new MacCollapseItem(
                "physics",
                DemoStrings.T("柔和自然的动画效果", "Smooth Animations"),
                new MacLabel(
                    DemoStrings.T(
                        "开关、分段按钮、轮播卡片和侧滑抽屉都带有柔和的弹性过渡，点击与滑动都自然跟手。",
                        "Switches, segmented controls, carousels, and drawers use gentle spring transitions that feel responsive and natural."),
                    MacTypographyRole.Subheadline)
                { IsSecondary = true, WordWrap = true },
                subtitle: DemoStrings.T("轻快、顺滑与柔和多种节奏", "Snappy, Smooth & Gentle presets"),
                isExpanded: false,
                icon: MacIconGlyph.Sliders));
        collapse.SnapAnimations();

        var descriptions = new MacDescriptions(DemoStrings.T("MacUI.Sharp 概览", "About MacUI.Sharp"), columns: 2, bordered: true)
            .AddItem(DemoStrings.T("UI 框架", "Framework"), "MacUI.Sharp 2.0", valueColor: MacColor.FromHex("#007AFF"))
            .AddItem(DemoStrings.T("支持版本", ".NET Versions"), "net48, net8–net11")
            .AddItem(DemoStrings.T("图形引擎", "Graphics"), "SkiaSharp 3.x")
            .AddItem(DemoStrings.T("色彩支持", "Color Support"), "Display P3 / OKLCH", valueColor: MacColor.FromHex("#AF52DE"))
            .AddItem(DemoStrings.T("圆角风格", "Corners"), DemoStrings.T("苹果圆润边角", "Apple Smooth Corners"))
            .AddItem(DemoStrings.T("构建状态", "Build Status"), DemoStrings.T("0 警告 · 0 错误", "0 Warnings · 0 Errors"), valueColor: MacColor.FromHex("#34C759"))
            .AddItem(
                DemoStrings.T("运行平台", "Platforms"),
                DemoStrings.T("Windows 与 Linux 桌面", "Windows & Linux Desktop"),
                colSpan: 2);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("折叠手风琴（MacCollapse）", "Accordion (MacCollapse)"),
                DemoStrings.T("点击标题平滑展开，一次仅展开一个分组", "Smooth expandable sections in single-open accordion mode"))
            { Content = collapse },
            new MacCard(
                DemoStrings.T("信息列表（MacDescriptions）", "Info Table (MacDescriptions)"),
                DemoStrings.T("清晰的多列键值表格，适合展示概览和属性信息", "Clean multi-column key-value table for specs and details"))
            { Content = descriptions }));

        // --- 4. Timeline | Carousel + Synchronized PipsPager ---
        var timeline = new MacTimeline(MacTimelineMode.Left)
            .AddItem(new MacTimelineItem(
                DemoStrings.T("阶段一 · 核心框架与菜单", "Wave 1 · Core Framework & Menus"),
                DemoStrings.T(
                    "完成顶部菜单栏、多级右键菜单、弹出气泡与 ⌘K 快捷搜索面板。",
                    "Added top menu bar, cascading context menus, popovers & ⌘K Quick Search."),
                DemoStrings.T("里程碑 1", "Milestone 1"),
                MacColor.FromHex("#007AFF"),
                MacIconGlyph.Sparkles))
            .AddItem(new MacTimelineItem(
                DemoStrings.T("阶段二 · 表单输入、下拉与取色", "Wave 2 · Inputs, Selectors & Pickers"),
                DemoStrings.T(
                    "加入实时校验输入框、多行编辑、验证码、双栏穿梭、日历、模拟表盘与取色板。",
                    "Delivered validated inputs, multi-line editor, OTP, transfer, calendar, analog clock & color pickers."),
                DemoStrings.T("里程碑 2", "Milestone 2"),
                MacColor.FromHex("#AF52DE"),
                MacIconGlyph.Palette))
            .AddItem(new MacTimelineItem(
                DemoStrings.T("阶段三 · 提示通知、导航与文档", "Wave 3 · Notices, Navigation & Docs"),
                DemoStrings.T(
                    "新增轻提示、通知横幅、侧滑抽屉、分步新手引导、轮播卡片与 Markdown 文档视图。",
                    "Built toasts, notification banners, sliding drawers, guided tours, carousels & Markdown view."),
                DemoStrings.T("里程碑 3", "Milestone 3"),
                MacColor.FromHex("#FF9500"),
                MacIconGlyph.Bell))
            .AddItem(new MacTimelineItem(
                DemoStrings.T("阶段四 · 大数据表格、图表与工作区", "Wave 4 · Tables, Charts & Workspace"),
                DemoStrings.T(
                    "加入流畅滚动的 10 万行表格、树形列表、多款原生数据图表、多栏工作区与消息聊天界面。",
                    "Added fast 100k-row tables, tree grids, 6 native chart types, split workspaces, and a messaging view."),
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
                DemoStrings.T("液态玻璃风格", "Liquid Glass Style"),
                DemoStrings.T(
                    "柔和的背景实时模糊搭配清透亮边，在浅色与深色模式下都通透耐看。",
                    "Soft real-time backdrop blur with a crisp luminous edge in both Light and Dark modes."),
                MacColor.FromHex("#0A84FF"),
                MacColor.FromHex("#5856D6")))
            .AddSlide(MakeSlide(
                DemoStrings.T("大表格与列表", "LARGE DATA"),
                DemoStrings.T("十万行流畅滚动", "100,000 Smooth Rows"),
                DemoStrings.T(
                    "只绘制当前屏幕看到的行，支持排序、搜索筛选、双击编辑与底部汇总。",
                    "Renders only visible rows with sorting, live search, inline editing & summary totals."),
                MacColor.FromHex("#30D158"),
                MacColor.FromHex("#0F766E")))
            .AddSlide(MakeSlide(
                DemoStrings.T("数据可视化", "NATIVE CHARTS"),
                DemoStrings.T("内置矢量图表", "Built-In Vector Charts"),
                DemoStrings.T(
                    "平滑曲线面积图、圆角柱状图、堆叠柱图和环形图，悬停即可查看数值。",
                    "Smooth area & line curves, rounded bars, stacked bars & donut rings with hover readouts."),
                MacColor.FromHex("#FF375F"),
                MacColor.FromHex("#AF52DE")))
            .AddSlide(MakeSlide(
                DemoStrings.T("跨版本支持", "MULTI-TARGET"),
                DemoStrings.T("覆盖 5 个 .NET 版本", "5 .NET Versions"),
                DemoStrings.T(
                    "一套纯净 C# 代码横跨 .NET Framework 4.8 到 .NET 11，原生支持 Windows 与 Linux。",
                    "One clean C# codebase spanning .NET Framework 4.8 through .NET 11 on Windows and Linux."),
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
            "# MacUI.Sharp 使用指南\n\n" +
            "欢迎体验 **MacUI.Sharp**！它是一款为 Windows 与 Linux 打造的 macOS 风格 C# 桌面界面库，支持 **液态玻璃（Liquid Glass）** 与经典 Sequoia 两种风格，兼容 `net48` 到 `net11.0`。可参考 [Apple 设计规范](https://developer.apple.com/design/human-interface-guidelines) 了解更多设计理念。\n\n" +
            "## 主要特点\n\n" +
            "- **圆润自然的视觉细节**：遵循 macOS 的比例、圆角与柔和投影\n" +
            "- **实时背景模糊**：液态玻璃卡片能够柔和地透出背景色彩\n" +
            "- **浅色与深色自适应**：一键切换明暗外观与 8 种强调色\n\n" +
            "> “设计不只是看起来像什么，更关乎用起来是否顺手。”\n\n" +
            "### 快速上手\n\n" +
            "```csharp\n" +
            "var theme = MacTheme.Create(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue);\n" +
            "var root = new MacWindowRoot(theme);\n" +
            "root.TitleBar.Title = \"MacUI.Sharp 示例\";\n" +
            "```\n\n" +
            "### 平台支持\n\n" +
            "| 平台 | 桌面窗口 | 默认加速 | 兼容回退 |\n" +
            "| --- | --- | --- | --- |\n" +
            "| Windows | Win32 原生窗口 | Direct3D 11 | OpenGL / 软件渲染 |\n" +
            "| Linux | X11 原生窗口 | OpenGL (EGL) | GLX / 软件渲染 |\n" +
            "| 截图导出 | 离屏绘制 | 2x 高清导出 | PNG 图片 |\n",
            "# MacUI.Sharp Quick Guide\n\n" +
            "Welcome to **MacUI.Sharp** — a C# desktop UI library bringing macOS Sequoia and **Liquid Glass** styling to Windows & Linux across `net48` through `net11.0`. See the [Apple Design Guidelines](https://developer.apple.com/design/human-interface-guidelines) for inspiration.\n\n" +
            "## Highlights\n\n" +
            "- **Thoughtful macOS Details**: Smooth rounded corners, balanced spacing & soft shadows\n" +
            "- **Live Backdrop Blur**: Translucent Liquid Glass cards that blend cleanly with color\n" +
            "- **Adaptive Themes**: Switch effortlessly between Light, Dark, and 8 accent colors\n\n" +
            "> \"Design is not just what it looks like and feels like. Design is how it works.\"\n\n" +
            "### Quick Start\n\n" +
            "```csharp\n" +
            "var theme = MacTheme.Create(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue);\n" +
            "var root = new MacWindowRoot(theme);\n" +
            "root.TitleBar.Title = \"MacUI.Sharp Demo\";\n" +
            "```\n\n" +
            "### Platform Support\n\n" +
            "| Platform | Desktop Host | Default GPU | Fallback |\n" +
            "| --- | --- | --- | --- |\n" +
            "| Windows | Native Win32 | Direct3D 11 | OpenGL / Software |\n" +
            "| Linux | Native X11 | OpenGL (EGL) | GLX / Software |\n" +
            "| Snapshot | Offscreen | 2x Retina | PNG Export |\n");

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
