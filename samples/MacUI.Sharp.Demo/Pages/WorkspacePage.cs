using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 11: Xcode Dock, Finder, iMessage &amp; Platform Controls featuring a live interactive <see cref="MacDockWorkspace"/>
/// (Left Navigator + Center tabbed editor + Right Inspector + Bottom console),
/// <see cref="MacFileDialogView"/> backed by a rich <see cref="VirtualFileSystemProvider"/>,
/// <see cref="MacChatView"/> (Apple iMessage conversation with outgoing/incoming bubbles &amp; tapbacks),
/// and a Series 0.7 desktop platform &amp; multi-monitor card powered by <see cref="MacWindowManager"/> and <see cref="MacScreen"/>.
/// </summary>
public static class WorkspacePage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("工作区与消息", "Workspace & Chat"),
            DemoStrings.T(
                "展示完整桌面应用常见布局：可拖动调整的多栏工作区、类似访达的文件选择弹窗，以及支持回复和表情回应的消息对话界面。",
                "Real-world desktop layouts: a draggable multi-pane workspace, a Finder-style file browser, and an Apple Messages chat interface with reactions.")));

        // --- 1. Live Interactive Xcode MacDockWorkspace ---
        var dockCardBody = new MacStackPanel(MacOrientation.Vertical, 10f);

        var dockWorkspace = new MacDockWorkspace
        {
            Height = 390f,
            LeftWidth = 205f,
            RightWidth = 215f,
            BottomHeight = 112f
        };

        // Left Navigator Tree
        var navTree = new MacTreeView
        {
            ShowContainerChrome = false,
            ShowIndentGuides = true,
            EmptyText = DemoStrings.T("暂无文件", "No items")
        };
        var navRoot = new MacTreeNode("proj", "MacUI.Sharp", MacIconGlyph.Folder) { IsExpanded = true };
        var navShowcase = new MacTreeNode("f-showcase", "Showcase.cs", MacIconGlyph.Sparkles);
        var navShader = new MacTreeNode("f-shader", "LiquidGlass.sksl", MacIconGlyph.Layers);
        var navReadme = new MacTreeNode("f-readme", "README.md", MacIconGlyph.Info);
        navRoot.AddChild(navShowcase);
        navRoot.AddChild(navShader);
        navRoot.AddChild(navReadme);
        navTree.AddRoot(navRoot);
        navTree.SelectNode(navShowcase);

        // Center Tabbed Code Documents
        var csEditor = new MacTextArea
        {
            ShowLineNumbers = true,
            FontSize = 12f,
            Text =
                "namespace MacUI.Sharp.Studio;\n\n" +
                "public sealed class ShowcaseApp\n" +
                "{\n" +
                "    public static MacWindowRoot Create()\n" +
                "    {\n" +
                "        var theme = MacTheme.Dark(MacVisualStyle.LiquidGlass);\n" +
                "        return new MacWindowRoot(theme);\n" +
                "    }\n" +
                "}"
        };

        var shaderEditor = new MacTextArea
        {
            ShowLineNumbers = true,
            FontSize = 12f,
            Text =
                DemoStrings.T("// macOS 26 Tahoe 液态玻璃高光通道\n", "// macOS 26 Tahoe Liquid Glass Specular Pass\n") +
                "uniform float2 uResolution;\n" +
                "uniform float uBlurSigma = 34.0;\n\n" +
                "half4 main(float2 fragCoord) {\n" +
                "    float rim = smoothstep(0.0, 1.5, fragCoord.y);\n" +
                "    return half4(1.0, 1.0, 1.0, 0.35 * (1.0 - rim));\n" +
                "}"
        };

        var readmePreview = new MacMarkdownView(
            DemoStrings.T(
                "# MacUI.Sharp 工作区\n\n" +
                "- 拖动各分区之间的 **极细分隔线** 即可自由调整尺寸\n" +
                "- 点击顶部标签页在中央文档间快速切换\n" +
                "- 通过上方工具栏按钮随时折叠或展开左、右与底部区域\n\n" +
                "> 纯 C# 打造的 macOS 风格多栏工作区。",
                "# MacUI.Sharp Workspace\n\n" +
                "- Drag any **hairline splitter** between panes\n" +
                "- Click tabs to switch center documents\n" +
                "- Toggle Left, Right, or Bottom zones using toolbar pills above\n\n" +
                "> Clean macOS-style multi-pane workspace in C#."));

        // Right Inspector Pane
        var liveSyncSw = new MacSwitch(true, DemoStrings.T("实时预览同步", "Live Preview Sync"));
        var retinaGridSw = new MacSwitch(true, DemoStrings.T("Retina 2x 网格", "Retina 2x Grid"));
        liveSyncSw.SnapAnimation();
        retinaGridSw.SnapAnimation();

        var inspectorPaneContent = new MacStackPanel(MacOrientation.Vertical, 10f)
            .WithPadding(10f)
            .AddRange(
                new MacLabel(DemoStrings.T("文档检查器", "Document Inspector"), MacTypographyRole.Headline),
                new MacDescriptions(columns: 1, bordered: true)
                    .AddItem(DemoStrings.T("文本编码", "Encoding"), "UTF-8")
                    .AddItem(DemoStrings.T("换行符", "Line Endings"), "LF (Unix)")
                    .AddItem(DemoStrings.T("目标框架", "Target"), "net48–net11"),
                liveSyncSw,
                retinaGridSw);

        // Bottom Console Pane
        var consoleContent = new MacSelectableText(
            DemoStrings.T(
                "[17:04:11] 开始构建 MacUI.Sharp (net48;net8.0;net9.0;net10.0;net11.0)...\n" +
                "[17:04:13] MacUI.Sharp.Skia -> SkiaSharp 3 实时背景毛玻璃已初始化 (2x Retina)。\n" +
                "[17:04:14] 构建成功：0 个警告，0 个错误，耗时 2.84 秒。",
                "[17:04:11] Build started for MacUI.Sharp (net48;net8.0;net9.0;net10.0;net11.0)...\n" +
                "[17:04:13] MacUI.Sharp.Skia -> SkiaSharp 3 backdrop blur initialized (2x Retina).\n" +
                "[17:04:14] Build succeeded: 0 Warning(s), 0 Error(s) in 2.84s."),
            MacTypographyRole.Caption1)
        {
            WordWrap = true
        }.WithPadding(10f, 8f);

        dockWorkspace
            .AddPane(new MacDockPane("nav", DemoStrings.T("导航器", "Navigator"), navTree, MacDockZone.Left, MacIconGlyph.Folder, canClose: false))
            .AddPane(new MacDockPane("tab-cs", "Showcase.cs", csEditor, MacDockZone.Center, MacIconGlyph.Sparkles, canClose: true))
            .AddPane(new MacDockPane("tab-sksl", "LiquidGlass.sksl", shaderEditor, MacDockZone.Center, MacIconGlyph.Layers, canClose: true))
            .AddPane(new MacDockPane("tab-md", "README.md", readmePreview, MacDockZone.Center, MacIconGlyph.Info, canClose: true))
            .AddPane(new MacDockPane("insp", DemoStrings.T("检查器", "Inspector"), inspectorPaneContent, MacDockZone.Right, MacIconGlyph.Sliders, canClose: false))
            .AddPane(new MacDockPane("console", DemoStrings.T("构建控制台", "Build Console"), consoleContent, MacDockZone.Bottom, MacIconGlyph.Settings, canClose: false));

        dockWorkspace.ActivatePane("tab-cs");

        navTree.SelectionChanged += node =>
        {
            if (node == null) return;
            if (node.Id == "f-showcase") dockWorkspace.ActivatePane("tab-cs");
            else if (node.Id == "f-shader") dockWorkspace.ActivatePane("tab-sksl");
            else if (node.Id == "f-readme") dockWorkspace.ActivatePane("tab-md");
        };

        var dockToolbar = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        };
        var togLeft = new MacToggleButton(DemoStrings.T("导航器", "Navigator"), MacIconGlyph.Folder, isChecked: true, ControlSize.Small);
        togLeft.CheckedChanged += _ => dockWorkspace.ToggleZone(MacDockZone.Left);

        var togBottom = new MacToggleButton(DemoStrings.T("控制台", "Console"), MacIconGlyph.Settings, isChecked: true, ControlSize.Small);
        togBottom.CheckedChanged += _ => dockWorkspace.ToggleZone(MacDockZone.Bottom);

        var togRight = new MacToggleButton(DemoStrings.T("检查器", "Inspector"), MacIconGlyph.Sliders, isChecked: true, ControlSize.Small);
        togRight.CheckedChanged += _ => dockWorkspace.ToggleZone(MacDockZone.Right);

        dockToolbar.AddRange(
            togLeft,
            togBottom,
            togRight,
            new MacLabel(
                DemoStrings.T("拖动任意内部分隔线即可交互式调整 Xcode 分区尺寸。", "Drag any internal divider to resize Xcode zones interactively."),
                MacTypographyRole.Caption1)
            { IsSecondary = true });

        dockCardBody.AddRange(dockToolbar, dockWorkspace);
        page.Add(new MacCard(
            DemoStrings.T("多栏分屏工作区（MacDockWorkspace）", "Multi-Pane Workspace (MacDockWorkspace)"),
            DemoStrings.T("可收起的左侧目录栏、中央多标签编辑器、右侧属性栏与底部输出面板", "Collapsible Left Navigator, Center Tabbed Editor, Right Inspector & Bottom Console"))
        {
            Content = dockCardBody
        });

        // --- 2. Finder Open / Save Dialog (MacFileDialogView + Rich VirtualFileSystemProvider) ---
        var vfs = new VirtualFileSystemProvider(populateSampleData: false);
        vfs.AddFavorite("MacUI.Sharp", "/Users/Studio/MacUI.Sharp", MacIconGlyph.Sparkles)
           .AddFavorite(DemoStrings.T("控件源码", "Controls"), "/Users/Studio/MacUI.Sharp/Controls", MacIconGlyph.Layers)
           .AddFavorite(DemoStrings.T("示例工程", "Samples"), "/Users/Studio/MacUI.Sharp/Samples", MacIconGlyph.Folder)
           .AddFavorite(DemoStrings.T("高清截图", "Snapshots"), "/Users/Studio/Snapshots", MacIconGlyph.Palette);

        string kindSolution = DemoStrings.T("Visual Studio 解决方案", "Visual Studio Solution");
        string kindProps = DemoStrings.T("MSBuild 属性配置", "MSBuild Properties");
        string kindMarkdown = DemoStrings.T("Markdown 文档", "Markdown");
        string kindCSharp = DemoStrings.T("C# 源文件", "C# Source");
        string kindPdf = DemoStrings.T("PDF 文档", "PDF Document");
        string kindPng = DemoStrings.T("PNG 图像", "PNG Image");

        DateTime stamp = new(2026, 6, 15, 16, 40, 0, DateTimeKind.Utc);
        vfs.AddDirectory("/Users/Studio/MacUI.Sharp/Controls", stamp)
           .AddDirectory("/Users/Studio/MacUI.Sharp/Samples", stamp)
           .AddDirectory("/Users/Studio/MacUI.Sharp/Docs", stamp)
           .AddFile("/Users/Studio/MacUI.Sharp/MacUI.Sharp.sln", 4820, stamp, kindSolution)
           .AddFile("/Users/Studio/MacUI.Sharp/Directory.Build.props", 2140, stamp, kindProps)
           .AddFile("/Users/Studio/MacUI.Sharp/README.md", 18420, stamp, kindMarkdown)
           .AddFile("/Users/Studio/MacUI.Sharp/Controls/MacWindowRoot.cs", 26810, stamp, kindCSharp)
           .AddFile("/Users/Studio/MacUI.Sharp/Controls/MacDataGrid.cs", 89400, stamp, kindCSharp)
           .AddFile("/Users/Studio/MacUI.Sharp/Controls/MacChart.cs", 91250, stamp, kindCSharp)
           .AddFile("/Users/Studio/MacUI.Sharp/Controls/MacDockWorkspace.cs", 61400, stamp, kindCSharp)
           .AddFile("/Users/Studio/MacUI.Sharp/Samples/ShowcaseWindowFactory.cs", 22900, stamp, kindCSharp)
           .AddFile("/Users/Studio/MacUI.Sharp/Docs/LiquidGlassSpec.pdf", 428000, stamp, kindPdf)
           .AddFile("/Users/Studio/Snapshots/page-overview.png", 612400, stamp, kindPng)
           .AddFile("/Users/Studio/Snapshots/page-charts.png", 548900, stamp, kindPng);

        var finderCardBody = new MacStackPanel(MacOrientation.Vertical, 10f);
        var finderStatus = new MacLabel(
            DemoStrings.T(
                "当前目录：/Users/Studio/MacUI.Sharp · 双击文件夹即可进入浏览。",
                "Current Directory: /Users/Studio/MacUI.Sharp · Double-click folders to navigate."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        var fileDialog = new MacFileDialogView(vfs, MacFileDialogMode.OpenFile)
        {
            Height = 340f
        };
        fileDialog.NavigateTo("/Users/Studio/MacUI.Sharp");
        fileDialog.DirectoryChanged += dir =>
            finderStatus.Text = DemoStrings.F("当前目录：{0}", "Current Directory: {0}", dir);
        fileDialog.Confirmed += path =>
        {
            string resolved = path ?? string.Empty;
            finderStatus.Text = DemoStrings.F("已确认选择：{0}", "Confirmed selection: {0}", resolved);
            ctx.ToastManager.Success(DemoStrings.F("Finder 已选择：{0}", "Finder selected: {0}", resolved));
        };
        fileDialog.Cancelled += () =>
        {
            string msg = DemoStrings.T("已取消 Finder 文件表单。", "Finder sheet cancelled.");
            finderStatus.Text = msg;
            ctx.ToastManager.Show(msg, MacAlertSeverity.Info, 2.0);
        };

        var finderModeSeg = new MacSegmentedControl(
            DemoStrings.T("打开文件", "Open File"),
            DemoStrings.T("保存文件", "Save File"),
            DemoStrings.T("选择文件夹", "Select Folder"))
        {
            Size = ControlSize.Small,
            SelectedIndex = 0
        };
        finderModeSeg.SnapAnimation();
        finderModeSeg.SelectedIndexChanged += idx =>
        {
            fileDialog.Mode = idx switch
            {
                1 => MacFileDialogMode.SaveFile,
                2 => MacFileDialogMode.SelectFolder,
                _ => MacFileDialogMode.OpenFile
            };
        };

        var finderHeaderRow = new MacStackPanel(MacOrientation.Horizontal, 12f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(finderModeSeg, finderStatus);

        finderCardBody.AddRange(finderHeaderRow, fileDialog);
        page.Add(new MacCard(
            DemoStrings.T("MacFileDialogView · 原生 macOS 访达表单", "MacFileDialogView · Native macOS Finder Sheet"),
            DemoStrings.T("基于 VirtualFileSystemProvider，支持个人收藏侧栏、路径面包屑、实时搜索与打开/保存模式", "VirtualFileSystemProvider with Favorites sidebar, breadcrumbs, search filter & Open/Save modes"))
        {
            Content = finderCardBody
        });

        // --- 3. Apple iMessage Studio (Conversation Roster + Live MacChatView) ---
        var contactsList = new MacListView { RowHeight = 46f }
            .AddItem(new MacListItem(
                "design",
                DemoStrings.T("设计工程团队", "Design Engineering"),
                DemoStrings.T("液态玻璃高光规范非常细腻！", "Liquid Glass specs look crisp!"),
                DemoStrings.T("下午 4:18", "4:18 PM"),
                MacIconGlyph.Sparkles))
            .AddItem(new MacListItem(
                "release",
                DemoStrings.T("2.0 发布列车", "Release Train 2.0"),
                DemoStrings.T("5 个 .NET TFM 全部绿灯通过", "All 5 TFMs green in CI"),
                DemoStrings.T("下午 3:52", "3:52 PM"),
                MacIconGlyph.Check))
            .AddItem(new MacListItem(
                "graphics",
                DemoStrings.T("Skia 与图形组", "Skia & Metal Team"),
                DemoStrings.T("2x Retina 高清截图已就绪", "2x Retina snapshots ready"),
                DemoStrings.T("下午 2:15", "2:15 PM"),
                MacIconGlyph.Palette));
        contactsList.SelectedIndex = 0;

        string selfName = DemoStrings.T("我", "You");

        var chatView = new MacChatView
        {
            Height = 360f,
            ShowAvatars = true,
            ShowTimestamps = true,
            ShowInputBar = true,
            InputPlaceholder = DemoStrings.T("iMessage · 按回车键立即发送...", "iMessage · Press Enter to send..."),
            OutgoingSenderName = selfName
        };

        DateTime baseTime = new(2026, 6, 15, 16, 10, 0);
        chatView
            .AddMessage(new MacChatMessage(
                "m1",
                "Alan Dye",
                DemoStrings.T(
                    "刚在 Windows 和 Linux 上试用了新的液态玻璃风格——柔和的背景模糊和顶部亮边看起来非常舒服！",
                    "Just tried the new Liquid Glass theme on Windows & Linux — the soft blur and subtle top highlights look super clean!"),
                baseTime,
                isOutgoing: false,
                status: MacChatMessageStatus.Read,
                avatarColor: MacColor.FromHex("#AF52DE"),
                reactionEmoji: "❤️"))
            .AddMessage(new MacChatMessage(
                "m2",
                selfName,
                DemoStrings.T(
                    "谢谢 Alan！每张玻璃卡片都会随着背景色彩和 8 种强调色自动变化，浅色深色都很耐看。",
                    "Thanks Alan! Every glass card blends naturally with the background and adapts across all 8 accent colors."),
                baseTime.AddMinutes(2),
                isOutgoing: true,
                status: MacChatMessageStatus.Read,
                avatarColor: MacColor.FromHex("#007AFF"),
                reactionEmoji: "👍"))
            .AddMessage(new MacChatMessage(
                "m3",
                "Molly Anderson",
                DemoStrings.T(
                    "而且一万行表格、百万行大列表和模拟时钟在 .NET 4.8 到 .NET 11 上滑动都非常顺滑！",
                    "And the 10,000-row table, 1M-row list, and analog clock all feel super smooth from .NET 4.8 to .NET 11!"),
                baseTime.AddMinutes(5),
                isOutgoing: false,
                status: MacChatMessageStatus.Read,
                avatarColor: MacColor.FromHex("#FF9500"),
                reactionEmoji: "🔥"))
            .AddMessage(new MacChatMessage(
                "m4",
                selfName,
                DemoStrings.T(
                    "14 个中英双语示例页都已经准备好了，欢迎在下面输入框直接发一条消息试试看！",
                    "All 14 bilingual demo pages are ready — type a message below to test sending live!"),
                baseTime.AddMinutes(7),
                isOutgoing: true,
                status: MacChatMessageStatus.Delivered,
                avatarColor: MacColor.FromHex("#007AFF")));

        chatView.MessageSent += msg =>
        {
            ctx.ToastManager.Show(
                DemoStrings.F("已发送消息：「{0}」", "Sent message: \"{0}\"", msg),
                MacAlertSeverity.Success,
                2.2);
        };

        var messagesGrid = DemoChrome.CreateWeightedTwoColumnGrid(contactsList, chatView, 0.42f, 1.0f, 12f);
        page.Add(new MacCard(
            DemoStrings.T("消息对话（MacChatView）", "Messages Chat (MacChatView)"),
            DemoStrings.T("支持收发气泡、已读状态、表情回应与实时输入发送", "Incoming & outgoing bubbles, read receipts, emoji reactions & live composer"))
        {
            Content = messagesGrid
        });

        // --- 4. Series 0.7 Desktop Platform Controls & Live Multi-Monitor Telemetry ---
        page.Add(BuildPlatformAndMultiMonitorCard(ctx));

        return page;
    }

    private static MacElement BuildPlatformAndMultiMonitorCard(DemoContext ctx)
    {
        var cardBody = new MacStackPanel(MacOrientation.Vertical, 10f);

        (int initialMaxW, int initialMaxH) = MacWindowManager.GetMaxWindowSize(ctx.Root);
        bool initialMaxLimited = initialMaxW > 0 || initialMaxH > 0;

        MacImageSource activeBadge = MacImageSource.CreateGradientBitmap(
            24,
            24,
            MacColor.FromHex("#34C759"),
            MacColor.FromHex("#0D9488"),
            "taskbar-badge-active");

        var maxSizeChip = new DemoChrome.StatusChip(
            initialMaxLimited
                ? DemoStrings.T("上限 1440×960", "Max 1440×960")
                : DemoStrings.T("尺寸无上限", "Unconstrained"),
            highlight: initialMaxLimited);

        var statusLabel = new MacLabel(
            DemoStrings.T(
                "点击上方按钮可实时测试任务栏提醒闪烁、状态角标、窗口最大尺寸限制以及多显示器参数。",
                "Use the controls above to test taskbar attention flashing, overlay badges, max-size constraints, and live display telemetry."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        var flashBtn = new MacPushButton(
            DemoStrings.T("任务栏提醒闪烁", "Flash Window"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Bell
        };
        flashBtn.Clicked += () =>
        {
            bool flashed = MacWindowManager.FlashWindow(ctx.Root, MacWindowFlashMode.UntilForeground, 3);
            string message = flashed
                ? DemoStrings.T(
                    "已触发任务栏提醒闪烁（3 次或直至窗口回到前台）。",
                    "Window attention flash triggered (3 pulses or until foreground).")
                : DemoStrings.T(
                    "已发送任务栏闪烁请求（当前为离屏或无原生桌面窗口环境）。",
                    "Requested window attention flash (no native desktop window attached).");
            statusLabel.Text = message;
            ctx.ToastManager.Show(message, flashed ? MacAlertSeverity.Info : MacAlertSeverity.Warning, 2.4);
        };

        var badgeToggle = new MacToggleButton(
            DemoStrings.T("任务栏角标", "Taskbar Badge"),
            MacIconGlyph.Sparkles,
            isChecked: false,
            ControlSize.Small);
        badgeToggle.CheckedChanged += isActive =>
        {
            MacImageSource? badgeOrNull = isActive ? activeBadge : null;
            bool applied = MacWindowManager.SetTaskbarOverlayIcon(ctx.Root, badgeOrNull, "Active");
            string message = isActive
                ? (applied
                    ? DemoStrings.T("已开启 24×24 渐变任务栏角标（Active）。", "Enabled 24×24 gradient taskbar badge (Active).")
                    : DemoStrings.T("已开启角标状态（当前未附着原生桌面窗口）。", "Taskbar badge toggled on (no native desktop window attached)."))
                : (applied
                    ? DemoStrings.T("已清除任务栏角标。", "Cleared taskbar overlay badge.")
                    : DemoStrings.T("已清除角标状态。", "Taskbar badge toggled off."));
            statusLabel.Text = message;
            ctx.ToastManager.Show(message, isActive && applied ? MacAlertSeverity.Success : MacAlertSeverity.Info, 2.2);
        };

        var maxSizeToggle = new MacToggleButton(
            DemoStrings.T("切换最大尺寸限制", "Toggle Max Size Limit"),
            MacIconGlyph.Maximize,
            isChecked: initialMaxLimited,
            ControlSize.Small);
        maxSizeToggle.CheckedChanged += isLimited =>
        {
            bool applied = isLimited
                ? MacWindowManager.SetMaxWindowSize(ctx.Root, 1440, 960)
                : MacWindowManager.SetMaxWindowSize(ctx.Root, 0, 0);

            maxSizeChip.Text = isLimited
                ? DemoStrings.T("上限 1440×960", "Max 1440×960")
                : DemoStrings.T("尺寸无上限", "Unconstrained");

            string message = isLimited
                ? (applied
                    ? DemoStrings.T("已启用最大尺寸限制：1440×960 逻辑像素（DIP）。", "Max window size constrained to 1440×960 logical DIPs.")
                    : DemoStrings.T("已切换至 1440×960 限制状态（当前未附着原生窗口）。", "Max size limit toggled to 1440×960 (no native desktop window attached)."))
                : (applied
                    ? DemoStrings.T("已解除最大尺寸限制（0×0 无上限）。", "Max window size limit cleared (0×0 unconstrained).")
                    : DemoStrings.T("已恢复无上限尺寸状态。", "Max size limit cleared (unconstrained)."));
            statusLabel.Text = message;
            ctx.ToastManager.Show(message, isLimited && applied ? MacAlertSeverity.Warning : MacAlertSeverity.Info, 2.4);
        };

        var actionsRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(flashBtn, badgeToggle, maxSizeToggle);

        var statusRow = new MacGrid { ColumnSpacing = 8f };
        statusRow.Columns.Add(MacGridLength.Auto);
        statusRow.Columns.Add(MacGridLength.Star(1f));
        statusRow.Rows.Add(MacGridLength.Auto);
        statusRow.Add(
            new MacStackPanel(MacOrientation.Horizontal, 0f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.Add(maxSizeChip),
            0, 0);
        statusRow.Add(statusLabel, 0, 1);

        var primaryDeviceChip = new DemoChrome.StatusChip(
            DemoStrings.T("主显示器", "Primary"),
            highlight: true);

        var telemetryGrid = new MacDescriptions(columns: 4, bordered: true);

        void RefreshMonitorTelemetry(bool notifyToast)
        {
            IReadOnlyList<MacScreenInfo> screens = MacScreen.AllScreens;
            MacScreenInfo? primary = null;
            for (int i = 0; i < screens.Count; i++)
            {
                if (screens[i].IsPrimary)
                {
                    primary = screens[i];
                    break;
                }
            }

            primary ??= screens.Count > 0 ? screens[0] : null;

            primaryDeviceChip.Text = primary != null && !string.IsNullOrWhiteSpace(primary.DeviceName)
                ? primary.DeviceName
                : DemoStrings.T("主显示器", "Primary");

            string resolutionText = primary != null
                ? DemoStrings.F(
                    "{0}×{1} px",
                    "{0}×{1} px",
                    (int)Math.Round(primary.Bounds.Width),
                    (int)Math.Round(primary.Bounds.Height))
                : "—";

            string dpiText = primary != null
                ? DemoStrings.F(
                    "{0:0.##}x ({1}%)",
                    "{0:0.##}x ({1}%)",
                    primary.DpiScale,
                    (int)Math.Round(primary.DpiScale * 100f))
                : "—";

            string refreshText = primary != null
                ? DemoStrings.F("{0} Hz", "{0} Hz", primary.RefreshRateHz)
                : "—";

            telemetryGrid
                .ClearItems()
                .AddItem(DemoStrings.T("显示器数量", "Monitors"), DemoStrings.F("{0} 台", "{0}", screens.Count))
                .AddItem(DemoStrings.T("主屏分辨率", "Primary Resolution"), resolutionText)
                .AddItem(DemoStrings.T("DPI 缩放", "DPI Scale"), dpiText)
                .AddItem(DemoStrings.T("刷新率", "Refresh Rate"), refreshText);

            if (notifyToast)
            {
                string refreshedMsg = DemoStrings.F(
                    "已刷新多显示器遥测：{0} 台显示器，主屏 {1}，{2}，{3}。",
                    "Refreshed display telemetry: {0} monitor(s), primary {1}, {2}, {3}.",
                    screens.Count,
                    resolutionText,
                    dpiText,
                    refreshText);
                statusLabel.Text = refreshedMsg;
                ctx.ToastManager.Show(refreshedMsg, MacAlertSeverity.Info, 2.2);
            }
        }

        var refreshBtn = new MacPushButton(
            DemoStrings.T("刷新", "Refresh"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Refresh
        };
        refreshBtn.Clicked += () => RefreshMonitorTelemetry(notifyToast: true);

        var telemetryHeader = new MacGrid { ColumnSpacing = 10f };
        telemetryHeader.Columns.Add(MacGridLength.Star(1f));
        telemetryHeader.Columns.Add(MacGridLength.Auto);
        telemetryHeader.Rows.Add(MacGridLength.Auto);
        telemetryHeader.Add(
            new MacStackPanel(MacOrientation.Horizontal, 8f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(
                new MacLabel(
                    DemoStrings.T("多显示器实时遥测", "Multi-Monitor Telemetry"),
                    MacTypographyRole.Subheadline)
                {
                    FontWeight = MacFontWeight.SemiBold,
                    VerticalAlignment = MacVerticalAlignment.Center
                },
                primaryDeviceChip),
            0, 0);
        telemetryHeader.Add(refreshBtn, 0, 1);

        RefreshMonitorTelemetry(notifyToast: false);

        cardBody.AddRange(
            actionsRow,
            statusRow,
            new MacDivider(),
            telemetryHeader,
            telemetryGrid);

        return new MacCard(
            DemoStrings.T("桌面平台控制与多显示器（Series 0.7）", "Desktop Platform & Multi-Monitor (Series 0.7)"),
            DemoStrings.T(
                "集成任务栏提醒闪烁、状态角标、窗口最大尺寸限制与 MacScreen 实时多屏遥测（支持 Win32 / X11 / 原生 Wayland）",
                "Interactive taskbar attention flash, overlay badge, max-size constraints & live MacScreen telemetry (Win32 / X11 / Native Wayland)"))
        {
            Content = cardBody
        };
    }
}
