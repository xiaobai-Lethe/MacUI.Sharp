using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 11: Xcode Dock, Finder &amp; iMessage featuring a live interactive <see cref="MacDockWorkspace"/>
/// (Left Navigator + Center tabbed editor + Right Inspector + Bottom console),
/// <see cref="MacFileDialogView"/> backed by a rich <see cref="VirtualFileSystemProvider"/>,
/// and <see cref="MacChatView"/> (Apple iMessage conversation with outgoing/incoming bubbles &amp; tapbacks).
/// </summary>
public static class WorkspacePage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("Xcode 停靠、Finder 与信息工作区", "Xcode Dock, Finder & iMessage"),
            DemoStrings.T(
                "完整应用级 macOS 工作区：可拖拽多分区 Xcode 停靠 IDE、原生 Finder 打开/保存文件表单，以及支持点按回应与实时发送的 Apple 信息（iMessage）对话视图。",
                "Full application-class macOS workspaces: draggable Xcode multi-pane docking IDE, native Finder Open/Save dialog sheet, and Apple Messages conversation view with tapback reactions.")));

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
                "> 纯 C# 原生打造的 Xcode 风格多分区工程工作台。",
                "# MacUI.Sharp Workspace\n\n" +
                "- Drag any **hairline splitter** between panes\n" +
                "- Click tabs to switch center documents\n" +
                "- Toggle Left, Right, or Bottom zones using toolbar pills above\n\n" +
                "> Native Xcode-style ergonomics built cleanly in C#."));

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
            DemoStrings.T("MacDockWorkspace · Xcode 多分区工作台", "MacDockWorkspace · Xcode Multi-Pane Studio"),
            DemoStrings.T("可折叠左侧导航器、中央多标签编辑器、右侧检查器与底部控制台", "Collapsible Left Navigator, Center Tabbed Editor, Right Inspector & Bottom Console"))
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
                    "刚在 Windows 和 Linux 上验收了最新的 macOS 26 Tahoe 液态玻璃工作台——顶部镜面高光与实时折射质感极其逼真！",
                    "Just reviewed the new macOS 26 Tahoe Liquid Glass showcase on Windows & Linux — the specular top rim highlights look remarkably authentic!"),
                baseTime,
                isOutgoing: false,
                status: MacChatMessageStatus.Read,
                avatarColor: MacColor.FromHex("#AF52DE"),
                reactionEmoji: "❤️"))
            .AddMessage(new MacChatMessage(
                "m2",
                selfName,
                DemoStrings.T(
                    "谢谢 Alan！每一张超椭圆卡片都使用 Skia SaveLayer 实时背景模糊，并可平滑适配全部 8 种苹果系统强调色。",
                    "Thanks Alan! Every Squircle card uses live Skia SaveLayer backdrop blur and adapts smoothly across all 8 Apple accent colors."),
                baseTime.AddMinutes(2),
                isOutgoing: true,
                status: MacChatMessageStatus.Read,
                avatarColor: MacColor.FromHex("#007AFF"),
                reactionEmoji: "👍"))
            .AddMessage(new MacChatMessage(
                "m3",
                "Molly Anderson",
                DemoStrings.T(
                    "而且万行虚拟化 DataGrid、百万行虚拟列表与拟真模拟表盘在 .NET 4.8 到 .NET 11 上都能稳稳跑满 120Hz！",
                    "And the 10,000-row virtualized DataGrid, 1M virtual list, and analog clock dial hit 120Hz cleanly on .NET 4.8 through .NET 11!"),
                baseTime.AddMinutes(5),
                isOutgoing: false,
                status: MacChatMessageStatus.Read,
                avatarColor: MacColor.FromHex("#FF9500"),
                reactionEmoji: "🔥"))
            .AddMessage(new MacChatMessage(
                "m4",
                selfName,
                DemoStrings.T(
                    "13 页全量双语 Studio 演示版已经就绪，欢迎在下方输入框直接发送一条 iMessage 测试实时聊天气泡！",
                    "Shipping the 13-page bilingual Studio Demo right now. Type a message below to test live iMessage sending!"),
                baseTime.AddMinutes(7),
                isOutgoing: true,
                status: MacChatMessageStatus.Delivered,
                avatarColor: MacColor.FromHex("#007AFF")));

        chatView.MessageSent += msg =>
        {
            ctx.ToastManager.Show(
                DemoStrings.F("已发送 iMessage：「{0}」", "Sent iMessage: \"{0}\"", msg),
                MacAlertSeverity.Success,
                2.2);
        };

        var messagesGrid = DemoChrome.CreateWeightedTwoColumnGrid(contactsList, chatView, 0.42f, 1.0f, 12f);
        page.Add(new MacCard(
            DemoStrings.T("MacChatView · Apple 信息对话工作室", "MacChatView · Apple Messages Studio"),
            DemoStrings.T("蓝色发出与毛玻璃接收聊天气泡、已读回执、点按回应表情与底部实时输入栏", "Blue outgoing & frosted incoming speech bubbles, read receipts, tapbacks & live composer"))
        {
            Content = messagesGrid
        });

        return page;
    }
}
