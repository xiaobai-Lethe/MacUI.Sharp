using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 13: macOS 26 Tahoe Liquid Glass &amp; Display Lab featuring a vibrant refractive wallpaper backdrop
/// with floating <see cref="MacGlassPanel"/> Control Center tiles, Series 0.6 SkSL optical refraction controls
/// (<see cref="MacConfig.LiquidGlassRefractionEnabled"/> / <see cref="MacConfig.LiquidGlassRefractionStrength"/>),
/// <see cref="MacRichTextBlock"/> rich typography &amp; BiDi showcase, <see cref="MacDrawingSurface"/> custom
/// <see cref="IMacVectorCanvas"/> rendering paired with upgraded <see cref="MacSvgIcon"/> markup,
/// <see cref="MacImage"/> + <see cref="MacImagePreview"/> Quick Look launcher, <see cref="MacExpander"/>,
/// <see cref="MacGroupBox"/>, <see cref="MacBorder"/>, <see cref="MacDivider"/>, <see cref="MacWatermark"/>,
/// <see cref="MacEmptyState"/>, and <see cref="MacResultView"/>.
/// </summary>
public static class GlassAndDisplayPage
{
    private const float CircleBezierKappa = 0.55228475f;
    private static readonly float[] WaveDashPattern = { 8f, 5f };
    private static readonly float[] BadgeDashPattern = { 6.5f, 4.5f };

    /// <summary>
    /// Upgraded Series 0.6 SVG showcase exercising <c>fill-rule="evenodd"</c>, circular <c>&lt;clipPath&gt;</c>,
    /// <c>stroke-dasharray</c>, and a <c>&lt;linearGradient&gt;</c> stroke.
    /// </summary>
    private const string UpgradedShowcaseSvgMarkup =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"120\" height=\"120\" viewBox=\"0 0 120 120\" fill=\"none\">\n" +
        "  <defs>\n" +
        "    <linearGradient id=\"v6-tile\" x1=\"8\" y1=\"6\" x2=\"112\" y2=\"114\" gradientUnits=\"userSpaceOnUse\">\n" +
        "      <stop offset=\"0%\" stop-color=\"#141C2F\" />\n" +
        "      <stop offset=\"55%\" stop-color=\"#1E1836\" />\n" +
        "      <stop offset=\"100%\" stop-color=\"#0E2233\" />\n" +
        "    </linearGradient>\n" +
        "    <linearGradient id=\"v6-stroke\" x1=\"12\" y1=\"12\" x2=\"108\" y2=\"108\" gradientUnits=\"userSpaceOnUse\">\n" +
        "      <stop offset=\"0%\" stop-color=\"#38BDF8\" />\n" +
        "      <stop offset=\"50%\" stop-color=\"#A855F7\" />\n" +
        "      <stop offset=\"100%\" stop-color=\"#FB7185\" />\n" +
        "    </linearGradient>\n" +
        "    <linearGradient id=\"v6-aperture\" x1=\"28\" y1=\"24\" x2=\"92\" y2=\"96\" gradientUnits=\"userSpaceOnUse\">\n" +
        "      <stop offset=\"0%\" stop-color=\"#5EEAD4\" />\n" +
        "      <stop offset=\"52%\" stop-color=\"#38BDF8\" />\n" +
        "      <stop offset=\"100%\" stop-color=\"#818CF8\" />\n" +
        "    </linearGradient>\n" +
        "    <linearGradient id=\"v6-glow\" x1=\"16\" y1=\"30\" x2=\"104\" y2=\"90\" gradientUnits=\"userSpaceOnUse\">\n" +
        "      <stop offset=\"0%\" stop-color=\"#38BDF8\" stop-opacity=\"0.34\" />\n" +
        "      <stop offset=\"55%\" stop-color=\"#C084FC\" stop-opacity=\"0.24\" />\n" +
        "      <stop offset=\"100%\" stop-color=\"#F472B6\" stop-opacity=\"0.30\" />\n" +
        "    </linearGradient>\n" +
        "    <clipPath id=\"v6-lens-clip\">\n" +
        "      <circle cx=\"60\" cy=\"60\" r=\"44\" />\n" +
        "    </clipPath>\n" +
        "  </defs>\n" +
        "  <rect x=\"6\" y=\"6\" width=\"108\" height=\"108\" rx=\"26\" fill=\"url(#v6-tile)\" stroke=\"#FFFFFF\" stroke-opacity=\"0.16\" stroke-width=\"1.2\" />\n" +
        "  <g clip-path=\"url(#v6-lens-clip)\">\n" +
        "    <circle cx=\"38\" cy=\"36\" r=\"32\" fill=\"#38BDF8\" fill-opacity=\"0.22\" />\n" +
        "    <circle cx=\"84\" cy=\"84\" r=\"30\" fill=\"#F472B6\" fill-opacity=\"0.22\" />\n" +
        "    <path d=\"M12 72 C 34 46, 56 92, 82 54 C 94 38, 104 42, 112 52 L 112 112 L 12 112 Z\" fill=\"url(#v6-glow)\" />\n" +
        "  </g>\n" +
        "  <circle cx=\"60\" cy=\"60\" r=\"44\" fill=\"none\" stroke=\"url(#v6-stroke)\" stroke-width=\"3\" stroke-dasharray=\"10 5\" stroke-linecap=\"round\" />\n" +
        "  <path d=\"M60 28 C77.67 28 92 42.33 92 60 C92 77.67 77.67 92 60 92 C42.33 92 28 77.67 28 60 C28 42.33 42.33 28 60 28 Z M60 43 L77 60 L60 77 L43 60 Z\" fill=\"url(#v6-aperture)\" fill-rule=\"evenodd\" />\n" +
        "  <circle cx=\"60\" cy=\"60\" r=\"5.5\" fill=\"#FFFFFF\" fill-opacity=\"0.92\" />\n" +
        "</svg>";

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

        // --- 1.5 Series 0.6 Showcase: Optical Refraction, Rich Typography & BiDi, Vector Canvas + Upgraded SVG ---
        page.Add(BuildSeries06ShowcaseSection(ctx));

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

    private static MacElement BuildSeries06ShowcaseSection(DemoContext ctx)
    {
        var section = new MacStackPanel(MacOrientation.Vertical, 16f);
        section.Add(DemoChrome.CreateTwoColumnGrid(
            BuildOpticalRefractionCard(ctx),
            BuildRichTypographyCard(ctx)));
        section.Add(BuildVectorCanvasAndSvgCard(ctx));
        return section;
    }

    private static MacElement BuildOpticalRefractionCard(DemoContext ctx)
    {
        bool initialEnabled = MacConfig.LiquidGlassRefractionEnabled;
        float initialStrength = MacConfig.LiquidGlassRefractionStrength;

        var refractionChip = new DemoChrome.StatusChip(
            initialEnabled ? FormatPercent(initialStrength) : DemoStrings.T("已关闭", "Off"),
            highlight: true);

        var previewHeader = new MacGrid { ColumnSpacing = 10f };
        previewHeader.Columns.Add(MacGridLength.Star(1f));
        previewHeader.Columns.Add(MacGridLength.Auto);
        previewHeader.Rows.Add(MacGridLength.Auto);

        previewHeader.Add(
            new MacStackPanel(MacOrientation.Vertical, 2f).AddRange(
                new MacLabel(DemoStrings.T("实时光学折射预览", "Live Optical Rim"), MacTypographyRole.Headline),
                new MacLabel(
                    DemoStrings.T("SkSL 边缘高光与柔和色散即时响应", "SkSL edge highlight responds live below"),
                    MacTypographyRole.Caption1)
                { IsSecondary = true, WordWrap = true }),
            0,
            0);

        previewHeader.Add(
            new MacStackPanel(MacOrientation.Horizontal, 0f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(refractionChip),
            0,
            1);

        var previewGlass = new MacGlassPanel
        {
            Padding = new MacThickness(14f, 11f),
            CornerRadius = 14f,
            Content = previewHeader
        };

        var refractionToggle = new MacSwitch(
            initialEnabled,
            DemoStrings.T("开启光学折射边", "Enable Optical Refraction"));
        refractionToggle.SnapAnimation();

        var strengthPercentLabel = new MacLabel(FormatPercent(initialStrength), MacTypographyRole.Callout)
        {
            FontWeight = MacFontWeight.SemiBold,
            OpenTypeFeatures = "tnum",
            IsSecondary = !initialEnabled
        };

        var strengthHeader = new MacGrid { ColumnSpacing = 8f };
        strengthHeader.Columns.Add(MacGridLength.Star(1f));
        strengthHeader.Columns.Add(MacGridLength.Auto);
        strengthHeader.Rows.Add(MacGridLength.Auto);
        strengthHeader.Add(
            new MacLabel(DemoStrings.T("折射边缘强度", "Refraction Strength"), MacTypographyRole.Caption1) { IsSecondary = true },
            0,
            0);
        strengthHeader.Add(strengthPercentLabel, 0, 1);

        var strengthSlider = new MacSlider(0d, 1d, initialStrength)
        {
            IsEnabled = initialEnabled
        };

        void SyncRefractionReadout()
        {
            bool enabled = MacConfig.LiquidGlassRefractionEnabled;
            string pctText = FormatPercent(MacConfig.LiquidGlassRefractionStrength);
            strengthPercentLabel.Text = pctText;
            strengthPercentLabel.IsSecondary = !enabled;
            refractionChip.Text = enabled ? pctText : DemoStrings.T("已关闭", "Off");
        }

        refractionToggle.Toggled += isOn =>
        {
            MacConfig.LiquidGlassRefractionEnabled = isOn;
            strengthSlider.IsEnabled = isOn;
            SyncRefractionReadout();
            ctx.Root.InvalidateVisual(null);
        };

        strengthSlider.ValueChanged += value =>
        {
            MacConfig.LiquidGlassRefractionStrength = (float)value;
            SyncRefractionReadout();
            ctx.Root.InvalidateVisual(null);
        };

        var content = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
            new DemoChrome.AmbientAuroraContainer(previewGlass, compact: true),
            refractionToggle,
            strengthHeader,
            strengthSlider,
            new MacLabel(
                DemoStrings.T(
                    "拖动滑块即可实时观察上方与本卡片内所有液态玻璃边缘的 SkSL 光学折射与色散变化。",
                    "Drag the slider to watch the SkSL optical rim and subtle dispersion respond live across every glass card."),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true });

        return new MacCard(
            DemoStrings.T("液态玻璃光学折射（SkSL）", "Optical Liquid Glass Refraction"),
            DemoStrings.T("全局开关与强度滑块实时驱动玻璃边缘折射效果", "Live toggle & strength slider for SkSL optical edge refraction"))
        {
            Content = content
        };
    }

    private static MacElement BuildRichTypographyCard(DemoContext ctx)
    {
        var richText = new MacRichTextBlock(BuildRichTypographyText(ctx.Root.Theme))
        {
            WordWrap = true,
            IsSelectable = true,
            FlowDirection = MacFlowDirection.Auto,
            LineSpacing = 5f
        };

        richText.LinkClicked += tag =>
        {
            string target = tag as string ?? "https://macui.sharp/typography";
            ctx.ToastManager.Show(
                DemoStrings.F("已点击内联链接：{0}", "Opened inline link: {0}", target),
                MacAlertSeverity.Info,
                2.8);
        };

        var richSurface = new MacBorder(richText)
        {
            CornerRadius = new MacCornerRadius(10f),
            UseSquircle = true,
            BorderThickness = 1f,
            Padding = new MacThickness(12f, 10f)
        };
        ApplyRecessedSurface(richSurface, ctx.Root.Theme);

        ctx.RegisterThemeSync(theme =>
        {
            ApplyRecessedSurface(richSurface, theme);
            richText.FormattedText = BuildRichTypographyText(theme);
        });

        var chipsRow = new MacWrapPanel(MacOrientation.Horizontal, 6f, 6f).AddRange(
            new DemoChrome.StatusChip("HarfBuzz", highlight: true),
            new DemoChrome.StatusChip(DemoStrings.T("双向排版 RTL", "BiDi RTL"), highlight: false),
            new DemoChrome.StatusChip("Emoji ZWJ", highlight: false),
            new DemoChrome.StatusChip(DemoStrings.T("可拖选复制", "Selectable"), highlight: false));

        var content = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
            richSurface,
            chipsRow,
            new MacLabel(
                DemoStrings.T(
                    "点击蓝色内联链接可触发轻量提示，也支持鼠标拖选文字并按 Ctrl/Cmd+C 复制。",
                    "Click the inline link to show a toast, or drag-select any run and copy with Ctrl/Cmd+C."),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true });

        return new MacCard(
            DemoStrings.T("富文本与双向排版（MacRichTextBlock）", "Rich Typography & BiDi (MacRichTextBlock)"),
            DemoStrings.T("内联混排样式、可点击链接、阿拉伯语 RTL 与复合 Emoji", "Inline styles, clickable links, Arabic RTL BiDi & ZWJ emoji"))
        {
            Content = content
        };
    }

    private static MacFormattedText BuildRichTypographyText(MacTheme theme)
    {
        var formatted = new MacFormattedText();
        if (DemoStrings.IsChinese)
        {
            formatted
                .Append("支持 ")
                .AppendBold("粗体")
                .Append("、")
                .AppendItalic("斜体")
                .Append("、")
                .AppendUnderline("下划线")
                .Append("、")
                .AppendStrikethrough("删除线")
                .Append(" 与 ")
                .Append("强调色文本", foreground: theme.AccentColor, weight: MacFontWeight.SemiBold)
                .Append("，点击 ")
                .AppendLink("排版说明链接", "https://macui.sharp/typography")
                .Append(" 查看提示。\n")
                .Append("多语言与 Emoji 混排：中文 · English · ")
                .Append("مرحبا بالعالم")
                .Append(" · 👨‍👩‍👧‍👦 🇺🇸");
        }
        else
        {
            formatted
                .Append("Supports ")
                .AppendBold("Bold")
                .Append(", ")
                .AppendItalic("Italic")
                .Append(", ")
                .AppendUnderline("Underline")
                .Append(", ")
                .AppendStrikethrough("Strikethrough")
                .Append(", and ")
                .Append("Accent Color", foreground: theme.AccentColor, weight: MacFontWeight.SemiBold)
                .Append(". Click ")
                .AppendLink("Typography Guide", "https://macui.sharp/typography")
                .Append(" for a toast.\n")
                .Append("Multilingual & Emoji: 中文 · English · ")
                .Append("مرحبا بالعالم")
                .Append(" · 👨‍👩‍👧‍👦 🇺🇸");
        }

        return formatted;
    }

    private static MacElement BuildVectorCanvasAndSvgCard(DemoContext ctx)
    {
        MacDrawingSurface? surfaceRef = null;
        var drawingSurface = new MacDrawingSurface(
            (canvas, bounds, elapsed) =>
            {
                MacTheme activeTheme = surfaceRef != null ? surfaceRef.EffectiveTheme : ctx.Root.Theme;
                DrawVectorStudioScene(canvas, bounds, activeTheme, elapsed);
            },
            isAnimating: false)
        {
            Height = 148f,
            CornerRadius = new MacCornerRadius(12f),
            UseSquircle = true
        };
        surfaceRef = drawingSurface;

        var animateToggle = new MacSwitch(
            false,
            DemoStrings.T("动态波形", "Animate Wave"),
            ControlSize.Small);
        animateToggle.SnapAnimation();
        animateToggle.Toggled += isOn => drawingSurface.IsAnimating = isOn;

        var stepPhaseButton = new MacPushButton(
            DemoStrings.T("步进相位", "Step Phase"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Refresh
        };
        stepPhaseButton.Clicked += () => drawingSurface.StepAnimation(0.35);

        var vectorActionsRow = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(animateToggle, stepPhaseButton);

        var vectorColumn = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
            drawingSurface,
            vectorActionsRow);

        var svgIcon = new MacSvgIcon
        {
            SvgMarkup = UpgradedShowcaseSvgMarkup,
            IconSize = 88f,
            Stretch = MacImageStretch.Uniform
        };

        var svgSpecList = new MacStackPanel(MacOrientation.Vertical, 4f).AddRange(
            new MacLabel(DemoStrings.T("增强 SVG 徽章", "Upgraded SVG"), MacTypographyRole.Headline),
            new MacLabel("• fill-rule=\"evenodd\"", MacTypographyRole.Caption1) { IsSecondary = true },
            new MacLabel(DemoStrings.T("• <clipPath> 圆形裁剪", "• <clipPath> circular clip"), MacTypographyRole.Caption1) { IsSecondary = true },
            new MacLabel(DemoStrings.T("• stroke-dasharray 虚线", "• stroke-dasharray ring"), MacTypographyRole.Caption1) { IsSecondary = true },
            new MacLabel(DemoStrings.T("• linearGradient 渐变描边", "• linearGradient stroke"), MacTypographyRole.Caption1) { IsSecondary = true });

        var svgStageRow = new MacStackPanel(MacOrientation.Horizontal, 14f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(svgIcon, svgSpecList);

        var svgSurface = new MacBorder(svgStageRow)
        {
            Height = 148f,
            CornerRadius = new MacCornerRadius(12f),
            UseSquircle = true,
            BorderThickness = 1f,
            Padding = new MacThickness(14f, 12f)
        };
        ApplyRecessedSurface(svgSurface, ctx.Root.Theme);

        ctx.RegisterThemeSync(theme => ApplyRecessedSurface(svgSurface, theme));

        var svgColumn = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
            svgSurface,
            new MacLabel(
                DemoStrings.T(
                    "内置 SVG 解析器直接呈现奇偶镂空、路径裁剪与渐变虚线描边。",
                    "Native SVG parser renders even-odd cutouts, clip paths, and dashed gradient strokes."),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true });

        return new MacCard(
            DemoStrings.T("自定义矢量画布与增强 SVG（MacDrawingSurface · MacSvgIcon）", "Custom Vector Canvas & Upgraded SVG"),
            DemoStrings.T(
                "通过扩展矢量渲染API（ClipPath · MacStrokeStyle · MacMatrix2D）绘制多层曲线与仿射变换徽章，并搭配升级后的 SVG 渲染",
                "Multi-curve Apple waves and a transformed dashed gradient badge via IMacVectorCanvas, paired with upgraded SVG rendering"))
        {
            Content = DemoChrome.CreateWeightedTwoColumnGrid(vectorColumn, svgColumn, leftWeight: 1.55f, rightWeight: 1f)
        };
    }

    private static void DrawVectorStudioScene(IMacCanvas canvas, MacRect bounds, MacTheme theme, double elapsed)
    {
        float x = bounds.X;
        float y = bounds.Y;
        float w = bounds.Width;
        float h = bounds.Height;
        if (w <= 4f || h <= 4f)
            return;

        // 1. Studio backdrop gradient
        var backdropBrush = new MacLinearGradientBrush(
            new MacPoint(0f, 0f),
            new MacPoint(1f, 1f),
            theme.IsDark
                ? new[]
                {
                    new MacGradientStop(0f, MacColor.FromHex("#10182B")),
                    new MacGradientStop(0.55f, MacColor.FromHex("#1B1934")),
                    new MacGradientStop(1f, MacColor.FromHex("#102432"))
                }
                : new[]
                {
                    new MacGradientStop(0f, MacColor.FromHex("#F4F8FF")),
                    new MacGradientStop(0.55f, MacColor.FromHex("#F2EDFD")),
                    new MacGradientStop(1f, MacColor.FromHex("#ECF7F5"))
                });
        canvas.DrawRect(bounds, backdropBrush);

        // 2. Clipped multi-curve Apple wave ribbons (IMacVectorCanvas.ClipPath + MacStrokeStyle)
        MacRect clipRect = new(x + 8f, y + 8f, Math.Max(4f, w - 16f), Math.Max(4f, h - 16f));
        MacVectorPath waveClipPath = CreateRoundedRectPath(clipRect, 10f);

        float phase = (float)(elapsed * 1.45);
        float dy1 = (float)Math.Sin(phase) * 9f;
        float dy2 = (float)Math.Cos(phase * 0.85) * 10f;

        var waveFillPath = new MacVectorPath()
            .MoveTo(x - 6f, y + h * 0.62f + dy1)
            .CubicTo(
                x + w * 0.18f, y + h * 0.24f - dy2,
                x + w * 0.34f, y + h * 0.84f + dy1,
                x + w * 0.52f, y + h * 0.52f - dy1 * 0.5f)
            .CubicTo(
                x + w * 0.70f, y + h * 0.20f + dy2,
                x + w * 0.84f, y + h * 0.74f - dy1,
                x + w + 6f, y + h * 0.42f + dy2 * 0.5f)
            .LineTo(x + w + 6f, y + h + 4f)
            .LineTo(x - 6f, y + h + 4f)
            .Close();

        var dashedWavePath = new MacVectorPath()
            .MoveTo(x - 6f, y + h * 0.50f - dy2 * 0.5f)
            .CubicTo(
                x + w * 0.20f, y + h * 0.82f + dy1,
                x + w * 0.38f, y + h * 0.16f - dy2,
                x + w * 0.58f, y + h * 0.56f + dy1 * 0.6f)
            .CubicTo(
                x + w * 0.76f, y + h * 0.88f - dy2 * 0.6f,
                x + w * 0.88f, y + h * 0.30f + dy1,
                x + w + 6f, y + h * 0.58f - dy1 * 0.4f);

        var primaryWavePath = new MacVectorPath()
            .MoveTo(x - 6f, y + h * 0.68f + dy2 * 0.3f)
            .CubicTo(
                x + w * 0.22f, y + h * 0.32f + dy1,
                x + w * 0.42f, y + h * 0.78f - dy2 * 0.5f,
                x + w * 0.64f, y + h * 0.40f + dy1 * 0.4f)
            .CubicTo(
                x + w * 0.78f, y + h * 0.18f - dy1,
                x + w * 0.90f, y + h * 0.64f + dy2 * 0.4f,
                x + w + 6f, y + h * 0.34f - dy2 * 0.3f);

        var waveAreaBrush = new MacLinearGradientBrush(
            new MacPoint(0f, 0f),
            new MacPoint(1f, 0f),
            new[]
            {
                new MacGradientStop(0f, MacColor.FromHex("#007AFF").WithOpacity(theme.IsDark ? 0.28 : 0.20)),
                new MacGradientStop(0.52f, MacColor.FromHex("#AF52DE").WithOpacity(theme.IsDark ? 0.24 : 0.18)),
                new MacGradientStop(1f, MacColor.FromHex("#FF2D55").WithOpacity(theme.IsDark ? 0.20 : 0.14))
            });

        var dashedStrokeBrush = new MacLinearGradientBrush(
            new MacPoint(0f, 0f),
            new MacPoint(1f, 0f),
            new[]
            {
                new MacGradientStop(0f, MacColor.FromHex("#34C759")),
                new MacGradientStop(0.50f, MacColor.FromHex("#32ADE6")),
                new MacGradientStop(1f, MacColor.FromHex("#AF52DE"))
            });

        var primaryStrokeBrush = new MacLinearGradientBrush(
            new MacPoint(0f, 0f),
            new MacPoint(1f, 0f),
            new[]
            {
                new MacGradientStop(0f, MacColor.FromHex("#38BDF8")),
                new MacGradientStop(0.52f, theme.AccentColor),
                new MacGradientStop(1f, MacColor.FromHex("#C084FC"))
            });

        IMacVectorCanvas? vectorCanvas = canvas as IMacVectorCanvas;

        canvas.Save();
        try
        {
            if (vectorCanvas != null)
                vectorCanvas.ClipPath(waveClipPath);
            else
                canvas.ClipRoundRect(clipRect, new MacCornerRadius(10f), squircle: false);

            canvas.DrawPath(waveFillPath, waveAreaBrush);

            if (vectorCanvas != null)
            {
                var dashedWaveStyle = new MacStrokeStyle(
                    Width: 2.2f,
                    Cap: MacStrokeCap.Round,
                    Join: MacStrokeJoin.Round,
                    DashPattern: WaveDashPattern,
                    DashPhase: (float)(-elapsed * 24.0),
                    Brush: dashedStrokeBrush);
                vectorCanvas.DrawPath(dashedWavePath, fill: null, dashedWaveStyle);

                var primaryWaveStyle = new MacStrokeStyle(
                    Width: 2.6f,
                    Cap: MacStrokeCap.Round,
                    Join: MacStrokeJoin.Round,
                    Brush: primaryStrokeBrush);
                vectorCanvas.DrawPath(primaryWavePath, fill: null, primaryWaveStyle);
            }
            else
            {
                canvas.DrawPath(dashedWavePath, fill: null, stroke: MacColor.FromHex("#32ADE6"), strokeWidth: 2f);
                canvas.DrawPath(primaryWavePath, fill: null, stroke: theme.AccentColor, strokeWidth: 2.5f);
            }
        }
        finally
        {
            canvas.Restore();
        }

        // 3. Dashed gradient vector badge positioned via MacMatrix2D + IMacVectorCanvas.ConcatMatrix
        float badgeRadius = Math.Min(28f, Math.Max(16f, Math.Min(w, h) * 0.22f));
        float badgeCx = Math.Max(x + badgeRadius + 14f, x + w - badgeRadius - 24f);
        float badgeCy = y + h * 0.5f;
        float badgeAngle = (float)((elapsed * 32.0) - 12.0);

        MacMatrix2D badgeMatrix = MacMatrix2D.Multiply(
            MacMatrix2D.CreateTranslation(badgeCx, badgeCy),
            MacMatrix2D.CreateRotation(badgeAngle));

        MacVectorPath badgeRingPath = CreateCirclePath(0f, 0f, badgeRadius);
        var badgeSurfaceFill = new MacSolidBrush(
            theme.IsDark
                ? MacColor.FromRgba(16, 24, 42, 0.76)
                : MacColor.FromRgba(255, 255, 255, 0.84));
        var badgeRingGradient = new MacLinearGradientBrush(
            new MacPoint(0f, 0f),
            new MacPoint(1f, 1f),
            new[]
            {
                new MacGradientStop(0f, MacColor.FromHex("#38BDF8")),
                new MacGradientStop(0.50f, MacColor.FromHex("#818CF8")),
                new MacGradientStop(1f, MacColor.FromHex("#F472B6"))
            });

        float outerDiamond = badgeRadius * 0.52f;
        float innerDiamond = badgeRadius * 0.22f;
        var emblemPath = new MacVectorPath { FillRule = MacPathFillRule.EvenOdd }
            .MoveTo(0f, -outerDiamond)
            .LineTo(outerDiamond, 0f)
            .LineTo(0f, outerDiamond)
            .LineTo(-outerDiamond, 0f)
            .Close()
            .MoveTo(0f, -innerDiamond)
            .LineTo(innerDiamond, 0f)
            .LineTo(0f, innerDiamond)
            .LineTo(-innerDiamond, 0f)
            .Close();

        var emblemFill = new MacLinearGradientBrush(
            new MacPoint(0f, 0f),
            new MacPoint(1f, 1f),
            new[]
            {
                new MacGradientStop(0f, MacColor.FromHex("#5EEAD4")),
                new MacGradientStop(0.55f, theme.AccentColor),
                new MacGradientStop(1f, MacColor.FromHex("#AF52DE"))
            });

        canvas.Save();
        try
        {
            if (vectorCanvas != null)
            {
                vectorCanvas.ConcatMatrix(badgeMatrix);
                var badgeStroke = new MacStrokeStyle(
                    Width: 2.4f,
                    Cap: MacStrokeCap.Round,
                    Join: MacStrokeJoin.Round,
                    DashPattern: BadgeDashPattern,
                    DashPhase: 0f,
                    Brush: badgeRingGradient);
                vectorCanvas.DrawPath(badgeRingPath, badgeSurfaceFill, badgeStroke);
            }
            else
            {
                canvas.Translate(badgeCx, badgeCy);
                canvas.Rotate(badgeAngle);
                canvas.DrawPath(badgeRingPath, badgeSurfaceFill, stroke: theme.AccentColor, strokeWidth: 2.2f);
            }

            canvas.DrawPath(emblemPath, emblemFill);
            canvas.DrawEllipse(
                new MacRect(-2.6f, -2.6f, 5.2f, 5.2f),
                new MacSolidBrush(MacColor.White.WithOpacity(0.92)));
        }
        finally
        {
            canvas.Restore();
        }

        // 4. Crisp outer frame hairline
        MacColor frameStroke = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.14)
            : MacColor.FromRgba(0, 0, 0, 0.08);
        canvas.DrawRoundRect(bounds, new MacCornerRadius(12f), fill: null, stroke: frameStroke, strokeWidth: 1f, squircle: true);
    }

    private static MacVectorPath CreateRoundedRectPath(MacRect rect, float radius)
    {
        float r = Math.Min(radius, Math.Min(rect.Width * 0.5f, rect.Height * 0.5f));
        float k = r * CircleBezierKappa;
        float left = rect.X;
        float top = rect.Y;
        float right = rect.Right;
        float bottom = rect.Bottom;

        return new MacVectorPath()
            .MoveTo(left + r, top)
            .LineTo(right - r, top)
            .CubicTo(right - r + k, top, right, top + r - k, right, top + r)
            .LineTo(right, bottom - r)
            .CubicTo(right, bottom - r + k, right - r + k, bottom, right - r, bottom)
            .LineTo(left + r, bottom)
            .CubicTo(left + r - k, bottom, left, bottom - r + k, left, bottom - r)
            .LineTo(left, top + r)
            .CubicTo(left, top + r - k, left + r - k, top, left + r, top)
            .Close();
    }

    private static MacVectorPath CreateCirclePath(float cx, float cy, float r)
    {
        float k = r * CircleBezierKappa;
        return new MacVectorPath()
            .MoveTo(cx, cy - r)
            .CubicTo(cx + k, cy - r, cx + r, cy - k, cx + r, cy)
            .CubicTo(cx + r, cy + k, cx + k, cy + r, cx, cy + r)
            .CubicTo(cx - k, cy + r, cx - r, cy + k, cx - r, cy)
            .CubicTo(cx - r, cy - k, cx - k, cy - r, cx, cy - r)
            .Close();
    }

    private static void ApplyRecessedSurface(MacBorder surface, MacTheme theme)
    {
        surface.Background = new MacSolidBrush(
            theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.045)
                : MacColor.FromRgba(0, 0, 0, 0.032));
        surface.BorderColor = theme.BorderLow;
    }

    private static string FormatPercent(float normalized)
    {
        int percent = (int)Math.Round((double)normalized * 100d);
        return string.Format(CultureInfo.InvariantCulture, "{0}%", percent);
    }
}
