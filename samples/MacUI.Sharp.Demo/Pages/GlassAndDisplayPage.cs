using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 13: macOS 26 Tahoe Liquid Glass &amp; Display Lab featuring a vibrant refractive wallpaper backdrop
/// with floating <see cref="MacGlassPanel"/> Control Center tiles, <see cref="MacImage"/> +
/// <see cref="MacImagePreview"/> Quick Look launcher, <see cref="MacExpander"/>, <see cref="MacGroupBox"/>,
/// <see cref="MacBorder"/>, <see cref="MacDivider"/>, <see cref="MacWatermark"/>,
/// <see cref="MacEmptyState"/>, and <see cref="MacResultView"/>.
/// </summary>
public static class GlassAndDisplayPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("macOS 26 Tahoe 液态玻璃与展示实验室", "macOS 26 Tahoe Liquid Glass & Display Lab"),
            DemoStrings.T(
                "基于 Skia 实时折射模糊的控制中心磁贴、快速查看（Quick Look）图片灯箱、斜向平铺水印、弹簧折叠面板、系统分组框、渐变边框、分隔线与空状态/结果页。",
                "Refractive Skia backdrop blur Control Center tiles, Quick Look image preview lightbox, diagonal watermarks, spring expanders, group boxes, borders, dividers, and empty/result states.")));

        // --- 1. Vibrant Refractive Wallpaper Backdrop + Floating MacGlassPanel Control Center Tiles ---
        var ccGrid = new MacGrid { ColumnSpacing = 14f, RowSpacing = 14f };
        ccGrid.Columns.Add(MacGridLength.Star(1f));
        ccGrid.Columns.Add(MacGridLength.Star(1f));
        ccGrid.Rows.Add(MacGridLength.Auto);
        ccGrid.Rows.Add(MacGridLength.Auto);

        var connSwitches = new MacStackPanel(MacOrientation.Vertical, 9f);
        var wifiSw = new MacSwitch(true, DemoStrings.T("无线局域网  ·  Apple Studio 6E", "Wi-Fi  ·  Apple Studio 6E"));
        var btSw = new MacSwitch(true, DemoStrings.T("蓝牙  ·  AirPods Max", "Bluetooth  ·  AirPods Max"));
        var airSw = new MacSwitch(true, DemoStrings.T("隔空投送  ·  仅限联系人", "AirDrop  ·  Contacts Only"));
        wifiSw.SnapAnimation();
        btSw.SnapAnimation();
        airSw.SnapAnimation();
        var connStatusRow = new MacStackPanel(MacOrientation.Horizontal, 12f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacSignalIndicator(4, 4, MacSignalStyle.WifiArcs),
            new MacBatteryIndicator(96d, isCharging: true, showPercentage: true));
        connSwitches.AddRange(wifiSw, btSw, airSw, connStatusRow);

        var connectivityPanel = new MacGlassPanel(
            DemoStrings.T("连接中心", "Connectivity"),
            DemoStrings.T("控制中心液态玻璃磁贴", "Control Center Frosted Glass Tile"))
        {
            Content = connSwitches
        };

        var displaySlider = new MacSlider(0d, 100d, 86d);
        var soundSlider = new MacSlider(0d, 100d, 64d);
        var slidersPanel = new MacGlassPanel(
            DemoStrings.T("显示与空间音频", "Display & Spatial Audio"),
            DemoStrings.T("折射高光滑块控件", "Refractive Specular Controls"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 9f).AddRange(
                new MacLabel(DemoStrings.T("Pro Display XDR 显示器亮度", "Pro Display XDR Brightness"), MacTypographyRole.Caption1) { IsSecondary = true },
                displaySlider,
                new MacLabel(DemoStrings.T("Studio 扬声器音量", "Studio Speakers Volume"), MacTypographyRole.Caption1) { IsSecondary = true },
                soundSlider)
        };

        var toggleGlassBtn = new MacPushButton(
            DemoStrings.T("切换 经典 / 液态玻璃", "Toggle Classic / Liquid Glass"),
            MacButtonVariant.Glass)
        {
            Icon = MacIconGlyph.Sparkles
        };
        toggleGlassBtn.Clicked += () =>
            ctx.Root.Theme = ctx.Root.Theme.WithStyle(ctx.Root.Theme.IsLiquidGlass ? MacVisualStyle.Classic : MacVisualStyle.LiquidGlass);

        var toggleModeBtn = new MacPushButton(
            DemoStrings.T("切换 浅色 / 深色", "Toggle Light / Dark"),
            MacButtonVariant.Glass)
        {
            Icon = MacIconGlyph.Moon
        };
        toggleModeBtn.Clicked += () =>
            ctx.Root.Theme = ctx.Root.Theme.WithMode(ctx.Root.Theme.IsDark ? MacThemeMode.Light : MacThemeMode.Dark);

        var opticsPanel = new MacGlassPanel(
            DemoStrings.T("材质光学引擎", "Material Optics"),
            DemoStrings.T("28px–42px Skia SaveLayer 实时背景模糊 + 镜面高光棱线 + 微颗粒质感", "28px–42px Skia SaveLayer Backdrop Blur + Specular Rim + Micro-Grain"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacLabel(
                    DemoStrings.T(
                        "每一块悬浮 MacGlassPanel 均通过 Skia 高斯图像滤镜实时采样底层壁纸像素，并叠加清透的顶部镜面高光与柔和边缘折光。",
                        "Each floating MacGlassPanel samples live underlying wallpaper pixels through a Skia Gaussian image filter while layering a crisp top crown highlight."),
                    MacTypographyRole.Body)
                { WordWrap = true },
                new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f).AddRange(toggleGlassBtn, toggleModeBtn))
        };

        ccGrid.Add(connectivityPanel, 0, 0);
        ccGrid.Add(slidersPanel, 0, 1);
        ccGrid.Add(opticsPanel, 1, 0, rowSpan: 1, colSpan: 2);

        page.Add(new DemoChrome.AmbientAuroraContainer(ccGrid, compact: false));

        // --- 2. MacImage (Procedural Gradient Bitmap) + Quick Look MacImagePreview | MacWatermark ---
        MacImageSource auroraBitmap = DemoChrome.CreateProceduralAuroraImage(480, 260, "macOS-26-Tahoe-Aurora.png");

        var imageStack = new MacStackPanel(MacOrientation.Vertical, 10f);
        var macImage = new MacImage(auroraBitmap, MacImageStretch.UniformToFill)
        {
            Height = 166f,
            CornerRadius = new MacCornerRadius(12f),
            UseSquircle = true
        };

        var stretchSeg = new MacSegmentedControl(
            DemoStrings.T("等比填充", "UniformToFill"),
            DemoStrings.T("等比适配", "Uniform"),
            DemoStrings.T("拉伸铺满", "Fill"))
        {
            Size = ControlSize.Small,
            SelectedIndex = 0
        };
        stretchSeg.SnapAnimation();
        stretchSeg.SelectedIndexChanged += idx =>
        {
            macImage.Stretch = idx switch
            {
                1 => MacImageStretch.Uniform,
                2 => MacImageStretch.Fill,
                _ => MacImageStretch.UniformToFill
            };
        };

        var quickLookBtn = new MacPushButton(
            DemoStrings.T("打开快速查看预览", "Open Quick Look Preview"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Search
        };
        quickLookBtn.Clicked += () => ctx.ShowQuickLookPreview(
            auroraBitmap,
            DemoStrings.T("macOS-26-Tahoe-Aurora.png · 2x 视网膜画质", "macOS-26-Tahoe-Aurora.png · 2x Retina"));

        var imageActionRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f)
            .AddRange(quickLookBtn, stretchSeg);

        imageStack.AddRange(macImage, imageActionRow);

        // Watermark wrapping a confidential architectural spec panel
        var watermarkInner = new MacStackPanel(MacOrientation.Vertical, 8f)
            .WithPadding(16f, 14f)
            .AddRange(
                new MacLabel(DemoStrings.T("库比蒂诺显示光学规范 · 26.1 版", "Cupertino Display Spec · Rev 26.1"), MacTypographyRole.Headline),
                new MacLabel(
                    DemoStrings.T(
                        "面向 Apple Pro Display XDR、MacBook Pro Liquid Retina XDR 及跨平台 Skia 宿主的液态玻璃亮度校准矩阵。",
                        "Optical glass luminance calibration matrix for Apple Pro Display XDR, MacBook Pro Liquid Retina XDR, and cross-platform Skia hosts."),
                    MacTypographyRole.Subheadline)
                { IsSecondary = true, WordWrap = true },
                new MacDescriptions(columns: 2, bordered: false)
                    .AddItem(DemoStrings.T("模糊半径", "Blur Sigma"), "34.0 px")
                    .AddItem(DemoStrings.T("边缘高光", "Rim Specular"), DemoStrings.T("0.85 透明度", "0.85 Alpha"))
                    .AddItem(DemoStrings.T("像素倍率", "DPR Scale"), "2.0x Retina")
                    .AddItem(DemoStrings.T("文档密级", "Classification"), DemoStrings.T("内部设计规范", "Internal Studio")));

        var watermarkSurface = new MacBorder(watermarkInner)
        {
            Height = 216f,
            CornerRadius = new MacCornerRadius(12f),
            UseSquircle = true,
            BorderThickness = 1f
        };

        var watermark = new MacWatermark(DemoStrings.T("MACOS 26 · TAHOE 内部稿", "MACOS 26 · TAHOE"), watermarkSurface)
        {
            AngleDegrees = -26f,
            GapX = 148f,
            GapY = 76f,
            FontSize = 12.5f
        };

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacImage 与快速查看 MacImagePreview", "MacImage & Quick Look MacImagePreview"),
                DemoStrings.T("程序化 32 位 BGRA 极光位图，支持模态缩放、旋转与平移灯箱预览", "Procedural 32-bit BGRA aurora artwork with modal zoom/rotate/pan lightbox"))
            { Content = imageStack },
            new MacCard(
                DemoStrings.T("MacWatermark · 平铺安全水印层", "MacWatermark · Tiled Security Overlay"),
                DemoStrings.T("事件穿透的倾斜排版水印，可覆盖任意容器视图", "Pass-through rotated typographic watermark over arbitrary containers"))
            { Content = watermark }));

        // --- 3. MacExpander & MacGroupBox | MacBorder & MacDivider ---
        var containersLeft = new MacStackPanel(MacOrientation.Vertical, 10f);

        var exp1 = new MacExpander(
            header: DemoStrings.T("液态玻璃合成参数", "Liquid Glass Compositing Settings"),
            content: new MacStackPanel(MacOrientation.Vertical, 8f).AddRange(
                new MacCheckBox(DemoStrings.T("启用 28px–42px 高斯实时背景滤镜", "Enable 28px–42px Gaussian backdrop filter"), true),
                new MacCheckBox(DemoStrings.T("绘制顶部镜面高光棱线", "Render top specular glint line"), true)),
            isExpanded: true,
            subtitle: DemoStrings.T("弹簧动画折叠容器", "Spring-animated disclosure container"));
        exp1.SnapAnimation();

        var exp2 = new MacExpander(
            header: DemoStrings.T("显卡驱动安全降级策略", "Advanced Driver Blacklist Policy"),
            content: new MacLabel(
                DemoStrings.T(
                    "当检测到老旧或不稳定的 OpenGL 驱动时，自动无缝回退至 Skia CPU 软件光栅化渲染管线。",
                    "Automatically falls back to Skia CPU software rasterization when unstable legacy OpenGL drivers are detected."),
                MacTypographyRole.Subheadline)
            { IsSecondary = true, WordWrap = true },
            isExpanded: false,
            subtitle: DemoStrings.T("Win32 与 Linux X11 稳定性保护", "Win32 & Linux X11 safety guard"));
        exp2.SnapAnimation();

        var groupBox = new MacGroupBox(
            header: DemoStrings.T("系统设置分组框", "System Settings Group Box"),
            content: new MacStackPanel(MacOrientation.Vertical, 6f).AddRange(
                new MacLabel(
                    DemoStrings.T(
                        "MacGroupBox 绘制原汁原味的 macOS 内嵌圆角描边与微弱层次抬升效果。",
                        "MacGroupBox renders an authentic macOS inset rounded bezel with subtle elevation."),
                    MacTypographyRole.Subheadline)
                { IsSecondary = true, WordWrap = true },
                new MacCheckBox(DemoStrings.T("在全部对话框中统一启用超椭圆圆角", "Use Squircle corners across dialogs"), true)));

        containersLeft.AddRange(exp1, exp2, groupBox);

        var containersRight = new MacStackPanel(MacOrientation.Vertical, 12f);

        var customBorder = new MacBorder(
            new MacStackPanel(MacOrientation.Vertical, 4f)
                .WithPadding(14f, 12f)
                .AddRange(
                    new MacLabel(DemoStrings.T("MacBorder · 自定义超椭圆渐变容器", "MacBorder · Custom Squircle Container"), MacTypographyRole.Headline) { Color = MacColor.White },
                    new MacLabel(
                        DemoStrings.T(
                            "支持线性渐变背景、自定义边框描边、苹果超椭圆连续曲率平滑与柔和投影。",
                            "Supports linear gradients, custom borders, Squircle smoothing & drop shadows."),
                        MacTypographyRole.Caption1)
                    { Color = MacColor.White.WithOpacity(0.90), WordWrap = true }))
        {
            CornerRadius = new MacCornerRadius(14f),
            UseSquircle = true,
            BorderThickness = 1.2f,
            BorderColor = MacColor.FromRgba(255, 255, 255, 0.32),
            Background = MacLinearGradientBrush.Horizontal(MacColor.FromHex("#007AFF"), MacColor.FromHex("#AF52DE")),
            Shadow = new MacBoxShadow(0f, 6f, 18f, 0f, MacColor.FromRgba(0, 122, 255, 0.28))
        };

        var vertDividerRow = new MacStackPanel(MacOrientation.Horizontal, 12f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center,
            Height = 26f
        }.AddRange(
            new MacLabel("Skia 3", MacTypographyRole.Callout),
            new MacDivider(MacOrientation.Vertical),
            new MacLabel("Win32 ANGLE", MacTypographyRole.Callout),
            new MacDivider(MacOrientation.Vertical),
            new MacLabel("Linux EGL", MacTypographyRole.Callout),
            new MacDivider(MacOrientation.Vertical),
            new MacLabel(DemoStrings.T("软件回退", "Software Fallback"), MacTypographyRole.Callout));

        containersRight.AddRange(
            customBorder,
            new MacDivider(),
            new MacDivider(MacOrientation.Horizontal, DemoStrings.T("居中文字分隔线", "CENTERED LABEL DIVIDER")),
            vertDividerRow);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacExpander 与 MacGroupBox", "MacExpander & MacGroupBox"),
                DemoStrings.T("平滑弹簧折叠面板与 macOS 经典内嵌分组框", "Smooth disclosure expanders & macOS recessed group boxes"))
            { Content = containersLeft },
            new MacCard(
                DemoStrings.T("MacBorder 与 MacDivider", "MacBorder & MacDivider"),
                DemoStrings.T("自定义超椭圆渐变卡片、带标题水平与垂直极细分隔线", "Custom Squircle gradient surfaces, labeled horizontal & vertical hairlines"))
            { Content = containersRight }));

        // --- 4. MacEmptyState & MacResultView ---
        var emptyState = new MacEmptyState(
            title: DemoStrings.T("暂无归档截图", "No Archived Snapshots"),
            description: DemoStrings.T(
                "运行 --screenshot-all 即可将全部 13 个工作台页面以 2x Retina 分辨率导出为 PNG 归档。",
                "Run --screenshot-all to export all 13 Studio pages at 2x Retina DPI into PNG archives."),
            icon: MacIconGlyph.Folder,
            actionText: DemoStrings.T("模拟截图捕获", "Simulate Capture"));
        emptyState.ActionClicked += () =>
            ctx.ToastManager.Success(DemoStrings.T(
                "已模拟捕获 13 张 2560×1640 px 视网膜高清截图！",
                "Captured 13 Retina snapshots at 2560×1640 px!"));

        var resultView = new MacResultView(
            severity: MacAlertSeverity.Success,
            title: DemoStrings.T("全部 5 个 .NET 目标框架验证通过", "All 5 .NET Targets Verified"),
            subtitle: DemoStrings.T(
                "net48、net8.0、net9.0、net10.0 与 net11.0 均已实现零错误、零警告编译通过。",
                "net48, net8.0, net9.0, net10.0, and net11.0 compiled with 0 errors and 0 warnings."),
            primaryActionText: DemoStrings.T("返回总览首页", "Open Overview"),
            secondaryActionText: DemoStrings.T("查看原生图表", "View Charts"));
        resultView.PrimaryClicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PageOverview);
        resultView.SecondaryClicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PageCharts);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacEmptyState · 空状态视图", "MacEmptyState"),
                DemoStrings.T("居中 SF 风格空状态占位与主操作按钮", "Centered SF-style empty state with call-to-action"))
            { Content = emptyState },
            new MacCard(
                DemoStrings.T("MacResultView · 结果反馈页", "MacResultView"),
                DemoStrings.T("任务完成总结卡片，支持主次双操作按钮", "Completion summary hero with primary & secondary actions"))
            { Content = resultView }));

        return page;
    }
}
