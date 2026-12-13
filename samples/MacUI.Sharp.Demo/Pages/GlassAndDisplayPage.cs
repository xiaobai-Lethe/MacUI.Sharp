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
            DemoStrings.T("液态玻璃与展示控件", "Liquid Glass & Display"),
            DemoStrings.T(
                "体验半透明液态玻璃卡片、大图预览灯箱、页面水印、折叠面板、分组框、渐变卡片、分隔线，以及空状态和结果反馈页。",
                "Explore translucent Liquid Glass panels, Quick Look image preview, watermarks, expanders, group boxes, gradient borders, dividers, and empty/result views.")));

        // --- 1. Vibrant Refractive Wallpaper Backdrop + Floating MacGlassPanel Control Center Tiles ---
        var ccGrid = new MacGrid { ColumnSpacing = 14f, RowSpacing = 14f };
        ccGrid.Columns.Add(MacGridLength.Star(1f));
        ccGrid.Columns.Add(MacGridLength.Star(1f));
        ccGrid.Rows.Add(MacGridLength.Auto);
        ccGrid.Rows.Add(MacGridLength.Auto);

        var connSwitches = new MacStackPanel(MacOrientation.Vertical, 9f);
        var wifiSw = new MacSwitch(true, DemoStrings.T("无线网络 · Home 6E", "Wi-Fi · Home 6E"));
        var btSw = new MacSwitch(true, DemoStrings.T("蓝牙 · AirPods Max", "Bluetooth · AirPods Max"));
        var airSw = new MacSwitch(true, DemoStrings.T("隔空投送 · 仅限联系人", "AirDrop · Contacts Only"));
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
            DemoStrings.T("网络连接", "Connectivity"),
            DemoStrings.T("半透明玻璃卡片", "Translucent Glass Tile"))
        {
            Content = connSwitches
        };

        var displaySlider = new MacSlider(0d, 100d, 86d);
        var soundSlider = new MacSlider(0d, 100d, 64d);
        var slidersPanel = new MacGlassPanel(
            DemoStrings.T("显示与声音", "Display & Sound"),
            DemoStrings.T("玻璃面板中的滑块", "Controls on Glass"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 9f).AddRange(
                new MacLabel(DemoStrings.T("屏幕亮度", "Display Brightness"), MacTypographyRole.Caption1) { IsSecondary = true },
                displaySlider,
                new MacLabel(DemoStrings.T("扬声器音量", "Speaker Volume"), MacTypographyRole.Caption1) { IsSecondary = true },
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
            DemoStrings.T("液态玻璃背景模糊", "Liquid Glass Backdrop"),
            DemoStrings.T("柔和虚化卡片后方背景，搭配清透亮边", "Soft real-time background blur with a crisp luminous edge"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacLabel(
                    DemoStrings.T(
                        "每张液态玻璃卡片都会柔和地虚化背后的彩色背景，并随着浅色或深色模式自动调整通透感与文字清晰度。",
                        "Each glass card gently blurs the colorful backdrop behind it and adapts its clarity and contrast automatically for Light and Dark modes."),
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
            DemoStrings.T("填充裁剪", "Fill Crop"),
            DemoStrings.T("完整适应", "Fit Inside"),
            DemoStrings.T("拉伸铺满", "Stretch"))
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
            DemoStrings.T("大图预览", "Preview Image"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Search
        };
        quickLookBtn.Clicked += () => ctx.ShowQuickLookPreview(
            auroraBitmap,
            DemoStrings.T("极光壁纸预览 · 2x 高清", "Aurora Wallpaper · 2x Retina"));

        var imageActionRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f)
            .AddRange(quickLookBtn, stretchSeg);

        imageStack.AddRange(macImage, imageActionRow);

        // Watermark wrapping a confidential architectural spec panel
        var watermarkInner = new MacStackPanel(MacOrientation.Vertical, 8f)
            .WithPadding(16f, 14f)
            .AddRange(
                new MacLabel(DemoStrings.T("界面视觉参考 · v26.1", "Visual Reference · v26.1"), MacTypographyRole.Headline),
                new MacLabel(
                    DemoStrings.T(
                        "用于演示页面水印效果的示例卡片，斜向文字清晰可见，同时不会挡住或拦截下方的鼠标点击。",
                        "A sample card showing diagonal page watermarks that stay readable without blocking clicks underneath."),
                    MacTypographyRole.Subheadline)
                { IsSecondary = true, WordWrap = true },
                new MacDescriptions(columns: 2, bordered: false)
                    .AddItem(DemoStrings.T("模糊强度", "Blur Radius"), "34 px")
                    .AddItem(DemoStrings.T("亮边通透度", "Edge Highlight"), "85%")
                    .AddItem(DemoStrings.T("显示倍率", "Display Scale"), DemoStrings.T("2x 高清", "2x Retina"))
                    .AddItem(DemoStrings.T("文档标记", "Label"), DemoStrings.T("仅供内部预览", "Internal Preview")));

        var watermarkSurface = new MacBorder(watermarkInner)
        {
            Height = 216f,
            CornerRadius = new MacCornerRadius(12f),
            UseSquircle = true,
            BorderThickness = 1f
        };

        var watermark = new MacWatermark(DemoStrings.T("MACUI.SHARP · 预览稿", "MACUI.SHARP · PREVIEW"), watermarkSurface)
        {
            AngleDegrees = -26f,
            GapX = 148f,
            GapY = 76f,
            FontSize = 12.5f
        };

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("图片显示与大图预览（MacImage · MacImagePreview）", "Image & Quick Look Preview"),
                DemoStrings.T("支持多种缩放方式，点击按钮可弹出支持缩放、旋转与拖拽的大图预览", "Multiple fit modes plus a full preview lightbox with zoom, rotate, and pan"))
            { Content = imageStack },
            new MacCard(
                DemoStrings.T("页面水印（MacWatermark）", "Watermark Overlay (MacWatermark)"),
                DemoStrings.T("平铺倾斜水印，自动穿透点击事件，不影响内部内容交互", "Tiled diagonal watermark that lets pointer events pass straight through"))
            { Content = watermark }));

        // --- 3. MacExpander & MacGroupBox | MacBorder & MacDivider ---
        var containersLeft = new MacStackPanel(MacOrientation.Vertical, 10f);

        var exp1 = new MacExpander(
            header: DemoStrings.T("液态玻璃外观选项", "Liquid Glass Options"),
            content: new MacStackPanel(MacOrientation.Vertical, 8f).AddRange(
                new MacCheckBox(DemoStrings.T("开启背景柔化模糊效果", "Enable soft background blur"), true),
                new MacCheckBox(DemoStrings.T("显示顶部清透高光边线", "Show subtle top highlight edge"), true)),
            isExpanded: true,
            subtitle: DemoStrings.T("点击标题可平滑展开或收起", "Click to expand or collapse smoothly"));
        exp1.SnapAnimation();

        var exp2 = new MacExpander(
            header: DemoStrings.T("兼容模式自动保护", "Automatic Compatibility Fallback"),
            content: new MacLabel(
                DemoStrings.T(
                    "如果当前设备缺少硬件加速支持，框架会自动切换为软件渲染，保证界面依然清晰正常显示。",
                    "If hardware acceleration isn't available, the framework switches cleanly to software rendering so the UI stays crisp."),
                MacTypographyRole.Subheadline)
            { IsSecondary = true, WordWrap = true },
            isExpanded: false,
            subtitle: DemoStrings.T("在老旧显卡环境下自动保持稳定", "Keeps rendering steady on older drivers"));
        exp2.SnapAnimation();

        var groupBox = new MacGroupBox(
            header: DemoStrings.T("分组框（MacGroupBox）", "Group Box (MacGroupBox)"),
            content: new MacStackPanel(MacOrientation.Vertical, 6f).AddRange(
                new MacLabel(
                    DemoStrings.T(
                        "将相关选项归类到同一个圆角区域里，让设置页面更有层次感。",
                        "Groups related settings inside a clean recessed rounded frame."),
                    MacTypographyRole.Subheadline)
                { IsSecondary = true, WordWrap = true },
                new MacCheckBox(DemoStrings.T("弹窗与卡片统一使用圆润边角", "Use smooth rounded corners across dialogs"), true)));

        containersLeft.AddRange(exp1, exp2, groupBox);

        var containersRight = new MacStackPanel(MacOrientation.Vertical, 12f);

        var customBorder = new MacBorder(
            new MacStackPanel(MacOrientation.Vertical, 4f)
                .WithPadding(14f, 12f)
                .AddRange(
                    new MacLabel(DemoStrings.T("自定义渐变卡片（MacBorder）", "Custom Gradient Card (MacBorder)"), MacTypographyRole.Headline) { Color = MacColor.White },
                    new MacLabel(
                        DemoStrings.T(
                            "支持渐变背景、圆角边框与柔和投影，适合制作醒目的横幅和卡片。",
                            "Supports gradient fills, custom borders, smooth corners & soft drop shadows."),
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
            new MacLabel(DemoStrings.T("Skia 图形", "Skia"), MacTypographyRole.Callout),
            new MacDivider(MacOrientation.Vertical),
            new MacLabel("Windows", MacTypographyRole.Callout),
            new MacDivider(MacOrientation.Vertical),
            new MacLabel("Linux", MacTypographyRole.Callout),
            new MacDivider(MacOrientation.Vertical),
            new MacLabel(DemoStrings.T("兼容回退", "Fallback"), MacTypographyRole.Callout));

        containersRight.AddRange(
            customBorder,
            new MacDivider(),
            new MacDivider(MacOrientation.Horizontal, DemoStrings.T("带标题的分隔线", "LABELED DIVIDER")),
            vertDividerRow);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("折叠面板与分组框（MacExpander · MacGroupBox）", "Expanders & Group Box"),
                DemoStrings.T("可收起展开的内容区与系统设置风格分组框", "Collapsible sections & macOS-style inset group boxes"))
            { Content = containersLeft },
            new MacCard(
                DemoStrings.T("自定义边框与分隔线（MacBorder · MacDivider）", "Custom Border & Dividers"),
                DemoStrings.T("渐变背景容器，以及水平、带标题和垂直分隔线", "Gradient surface container with horizontal, labeled & vertical dividers"))
            { Content = containersRight }));

        // --- 4. MacEmptyState & MacResultView ---
        var emptyState = new MacEmptyState(
            title: DemoStrings.T("还没有保存的截图", "No Saved Snapshots Yet"),
            description: DemoStrings.T(
                "运行 --screenshot-all 参数，可将全部 14 个示例页一键导出为高清 PNG 图片。",
                "Run --screenshot-all to export all 14 demo pages as crisp 2x Retina PNG images."),
            icon: MacIconGlyph.Folder,
            actionText: DemoStrings.T("模拟生成截图", "Simulate Export"));
        emptyState.ActionClicked += () =>
            ctx.ToastManager.Success(DemoStrings.T(
                "已模拟导出 14 张高清示例截图！",
                "Simulated exporting 14 Retina demo screenshots!"));

        var resultView = new MacResultView(
            severity: MacAlertSeverity.Success,
            title: DemoStrings.T("多版本兼容性检查已通过", "All 5 .NET Versions Ready"),
            subtitle: DemoStrings.T(
                "已支持 .NET 4.8、.NET 8、.NET 9、.NET 10 与 .NET 11，编译零错误、零警告。",
                "Verified across .NET 4.8, .NET 8, .NET 9, .NET 10, and .NET 11 with zero warnings."),
            primaryActionText: DemoStrings.T("返回首页", "Back to Overview"),
            secondaryActionText: DemoStrings.T("查看图表", "View Charts"));
        resultView.PrimaryClicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PageOverview);
        resultView.SecondaryClicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PageCharts);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("空状态提示（MacEmptyState）", "Empty State (MacEmptyState)"),
                DemoStrings.T("列表或目录为空时的友好引导页面", "Friendly placeholder view with a clear next action"))
            { Content = emptyState },
            new MacCard(
                DemoStrings.T("结果反馈页（MacResultView）", "Result Summary (MacResultView)"),
                DemoStrings.T("操作完成后的结果展示卡片，支持主次按钮", "Completion summary card with primary & secondary actions"))
            { Content = resultView }));

        return page;
    }
}
