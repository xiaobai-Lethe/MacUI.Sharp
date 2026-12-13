using System.Runtime.InteropServices;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 1: Executive Apple Studio Home showcasing the Liquid Glass hero banner, menu-bar status pills,
/// live KPI <see cref="MacStatistic"/> cards (125 controls · 100% coverage), bilingual toggle,
/// Experimental Genie quick-launcher, overlay quick-launchers, and interactive sandbox controls.
/// </summary>
public static class OverviewPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();

        // --- 1. Liquid Glass Hero Welcome Banner over Apple Aurora Wallpaper ---
        var heroGrid = new MacGrid { ColumnSpacing = 16f };
        heroGrid.Columns.Add(MacGridLength.Star(1f));
        heroGrid.Columns.Add(MacGridLength.Auto);
        heroGrid.Rows.Add(MacGridLength.Auto);

        var heroTextCol = new MacStackPanel(MacOrientation.Vertical, 6f);

        var titleRow = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        };
        titleRow.Add(new MacLabel(
            DemoStrings.T("MacUI.Sharp 拟真工作台", "MacUI.Sharp Studio"),
            MacTypographyRole.Title1));
        titleRow.Add(new MacTag("macOS 26 Tahoe", MacTagColor.Blue, icon: MacIconGlyph.Sparkles));
        heroTextCol.Add(titleRow);

        heroTextCol.Add(new MacLabel(
            DemoStrings.T(
                "面向 Windows 与 Linux 的高拟真 Apple macOS Sequoia & Tahoe 液态玻璃 UI 框架，原生覆盖 .NET 4.8 至 .NET 11。",
                "Photorealistic Apple macOS Sequoia & Tahoe Liquid Glass UI framework for Windows & Linux across .NET 4.8 through .NET 11."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        });

        var heroMetaRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f)
            .WithMargin(0f, 4f, 0f, 0f);

        var stylePill = new DemoChrome.StatusChip(
            ctx.Root.Theme.IsLiquidGlass
                ? DemoStrings.T("macOS 26 液态玻璃", "macOS 26 Liquid Glass")
                : DemoStrings.T("macOS 经典风格", "macOS Classic"),
            highlight: true)
        {
            MinWidth = DemoStrings.IsChinese ? 132f : 148f
        };
        var runtimePill = new DemoChrome.StatusChip(ctx.RuntimeLabel, highlight: false);
        var osPill = new DemoChrome.StatusChip(
            RuntimeInformation.OSDescription.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) >= 0
                ? "Windows · Win32"
                : "Linux · X11",
            highlight: false);
        var backendPill = new DemoChrome.StatusChip(DemoChrome.ShortenBackend(ctx.BackendLabel), highlight: false);
        heroMetaRow.AddRange(stylePill, runtimePill, osPill, backendPill);
        heroTextCol.Add(heroMetaRow);

        // Quick-launch Studio Overlays & Live Language Switch strip inside the hero
        var quickLaunchRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f)
            .WithMargin(0f, 8f, 0f, 0f);

        var cmdBtn = new MacPushButton(
            DemoStrings.T("聚光灯 Cmd+K", "Spotlight ⌘K"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Search
        };
        cmdBtn.Clicked += () => ctx.OpenCommandPalette();

        var genieLabsBtn = new MacPushButton(
            DemoStrings.T("实验性功能 · 神奇效果", "Experimental · Genie"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Sparkles
        };
        genieLabsBtn.Clicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PageProStudio);

        var langBtn = new MacPushButton(
            DemoStrings.T("切换为 English", "Switch to 中文"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Palette
        };
        langBtn.Clicked += () => ctx.ToggleLanguage();

        var alertBtn = new MacPushButton(
            DemoStrings.T("提示框", "Alert"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Bell
        };
        alertBtn.Clicked += () => ctx.ShowDemoAlert();

        var sheetBtn = new MacPushButton(
            DemoStrings.T("表单", "Sheet"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Layers
        };
        sheetBtn.Clicked += () => ctx.ShowDemoSheet();

        var toastBtn = new MacPushButton(
            DemoStrings.T("轻提示", "Toast"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Check
        };
        int toastCounter = 0;
        toastBtn.Clicked += () =>
        {
            toastCounter++;
            MacAlertSeverity sev = (MacAlertSeverity)(toastCounter % 4);
            string msg = sev switch
            {
                MacAlertSeverity.Success => DemoStrings.F(
                    "第 #{0} 次构建已通过全部 5 个 .NET 目标框架验证。",
                    "Build #{0} verified across all 5 .NET TFMs.",
                    toastCounter),
                MacAlertSeverity.Warning => DemoStrings.T(
                    "GPU 驱动回退探测已在 2.4 ms 内完成。",
                    "GPU driver fallback probe completed in 2.4 ms."),
                MacAlertSeverity.Error => DemoStrings.T(
                    "模拟公证检查需要有效的代码签名证书。",
                    "Simulated notarization check requires code-sign key."),
                _ => DemoStrings.F(
                    "第 #{0} 张液态玻璃 2x 视网膜快照已加入渲染队列。",
                    "Liquid Glass snapshot #{0} queued at 2x Retina DPI.",
                    toastCounter)
            };
            ctx.ToastManager.Show(msg, sev, 3.5);
        };

        var notifyBtn = new MacPushButton(
            DemoStrings.T("通知横幅", "Notification"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Sparkles
        };
        notifyBtn.Clicked += () =>
        {
            ctx.NotificationCenter.Show(new MacNotificationItem(
                title: DemoStrings.T("MacUI.Sharp 构建成功", "MacUI.Sharp Build Succeeded"),
                message: DemoStrings.T(
                    "已完成 net48、net8.0、net9.0、net10.0 与 net11.0 零警告编译。",
                    "Compiled net48, net8.0, net9.0, net10.0, and net11.0 with 0 warnings."),
                severity: MacAlertSeverity.Success,
                appName: "Xcode Studio",
                timestampText: DemoStrings.T("刚刚", "now"),
                actionText: DemoStrings.T("查看图表", "Open Charts"),
                onAction: () => ctx.NavigateToPage(ShowcaseWindowFactory.PageCharts),
                durationSeconds: 6.0)
            {
                Icon = MacIconGlyph.Sparkles
            });
        };

        quickLaunchRow.AddRange(cmdBtn, genieLabsBtn, langBtn, alertBtn, sheetBtn, toastBtn, notifyBtn);
        heroTextCol.Add(quickLaunchRow);

        // Right column of Hero: authentic macOS Menu-Bar Status Pill Cluster
        var statusCluster = new MacStackPanel(MacOrientation.Vertical, 10f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.End
        };

        var menuBarPillContent = new MacStackPanel(MacOrientation.Horizontal, 12f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacSignalIndicator(strength: 4, maxBars: 4, style: MacSignalStyle.WifiArcs),
            new MacSignalIndicator(strength: 4, maxBars: 4, style: MacSignalStyle.Bars),
            new MacBatteryIndicator(level: 94d, isCharging: true, showPercentage: true));

        var menuBarStatusPill = new MacBorder(menuBarPillContent)
        {
            Padding = new MacThickness(12f, 7f),
            CornerRadius = new MacCornerRadius(14f),
            UseSquircle = false,
            BorderThickness = 1f,
            BorderColor = MacColor.FromRgba(255, 255, 255, 0.35),
            Background = new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.16))
        };

        var statusCaption = new MacLabel(
            DemoStrings.T("Apple Studio Display · 6016×3384 @ 2x", "Apple Studio Display · 6016×3384 @ 2x"),
            MacTypographyRole.Caption2)
        {
            IsSecondary = true,
            TextAlignment = MacTextAlignment.End
        };

        var inspectorBtn = new MacPushButton(
            DemoStrings.T("设置与实验功能", "Settings & Labs"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Settings
        };
        inspectorBtn.Clicked += () => ctx.OpenDrawer();

        statusCluster.AddRange(menuBarStatusPill, statusCaption, inspectorBtn);

        heroGrid.Add(heroTextCol, 0, 0);
        heroGrid.Add(statusCluster, 0, 1);

        var heroGlassCard = new MacGlassPanel
        {
            Padding = new MacThickness(20f, 18f, 20f, 18f),
            Content = heroGrid
        };

        page.Add(new DemoChrome.AmbientAuroraContainer(heroGlassCard, compact: true));

        // --- 2. Live 4-Column KPI MacStatistic Cards ---
        var kpiGrid = new MacUniformGrid(columns: 4, rows: 1, spacing: 12f);

        MacCard MakeStatCard(MacStatistic stat) =>
            new MacCard
            {
                Padding = new MacThickness(14f, 12f),
                Content = stat
            };

        var controlsStat = new MacStatistic(DemoStrings.T("原生控件总数", "Native Controls"), 125d)
        {
            TrendText = DemoStrings.T("14 页 100% 全覆盖", "100% · 14 Pages"),
            TrendDirection = MacTrendDirection.Up,
            Icon = MacIconGlyph.Sparkles,
            AccentColor = MacColor.FromHex("#007AFF")
        };

        var tfmStat = new MacStatistic(DemoStrings.T(".NET 目标框架", ".NET Frameworks"), 5d)
        {
            TrendText = "net48 – net11",
            TrendDirection = MacTrendDirection.Up,
            Icon = MacIconGlyph.Layers,
            AccentColor = MacColor.FromHex("#AF52DE")
        };

        var rowsStat = new MacStatistic(DemoStrings.T("虚拟表格行数", "Virtual Grid Rows"), 100000d)
        {
            TrendText = DemoStrings.T("O(1) 视口虚拟化", "O(1) Viewport"),
            TrendDirection = MacTrendDirection.Up,
            Icon = MacIconGlyph.Sliders,
            AccentColor = MacColor.FromHex("#34C759")
        };

        var springStat = new MacStatistic(DemoStrings.T("弹簧物理引擎", "Spring Physics"), 120d, suffix: " Hz")
        {
            TrendText = DemoStrings.T("RK4 子步积分", "RK4 Sub-stepped"),
            TrendDirection = MacTrendDirection.Up,
            Icon = MacIconGlyph.Check,
            AccentColor = MacColor.FromHex("#FF9500")
        };

        kpiGrid.AddRange(
            MakeStatCard(controlsStat),
            MakeStatCard(tfmStat),
            MakeStatCard(rowsStat),
            MakeStatCard(springStat));
        page.Add(kpiGrid);

        // --- 3. Interactive Quick Controls Row ---
        var controlsBody = new MacStackPanel(MacOrientation.Vertical, 12f);

        var styleSegment = new MacSegmentedControl(
            DemoStrings.T("经典 Sequoia", "Classic Sequoia"),
            DemoStrings.T("macOS 26 液态玻璃", "macOS 26 Liquid Glass"))
        {
            SelectedIndex = ctx.Root.Theme.IsLiquidGlass ? 1 : 0
        };
        styleSegment.SnapAnimation();
        styleSegment.SelectedIndexChanged += idx =>
        {
            if (ctx.IsSyncingTheme()) return;
            ctx.Root.Theme = ctx.Root.Theme.WithStyle(idx == 1 ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);
        };

        var togglesGrid = new MacGrid { ColumnSpacing = 14f };
        togglesGrid.Columns.Add(MacGridLength.Star(1f));
        togglesGrid.Columns.Add(MacGridLength.Star(1f));
        togglesGrid.Rows.Add(MacGridLength.Auto);

        var leftSwitches = new MacStackPanel(MacOrientation.Vertical, 9f);

        var glassSwitch = new MacSwitch(
            ctx.Root.Theme.IsLiquidGlass,
            DemoStrings.T("液态玻璃半透明材质", "Liquid Glass vibrancy"));
        glassSwitch.Toggled += isOn =>
        {
            if (ctx.IsSyncingTheme()) return;
            ctx.Root.Theme = ctx.Root.Theme.WithStyle(isOn ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);
        };

        var darkSwitch = new MacSwitch(
            ctx.Root.Theme.IsDark,
            DemoStrings.T("深色外观模式", "Dark Appearance"));
        darkSwitch.Toggled += isOn =>
        {
            if (ctx.IsSyncingTheme()) return;
            ctx.Root.Theme = ctx.Root.Theme.WithMode(isOn ? MacThemeMode.Dark : MacThemeMode.Light);
        };

        var gpuSwitch = new MacSwitch(
            true,
            DemoStrings.T("GPU 硬件加速渲染", "GPU Hardware Acceleration"));
        gpuSwitch.Toggled += isOn =>
            ctx.ToastManager.Show(
                isOn
                    ? DemoStrings.T("已优先启用 GPU 硬件加速呈现（ANGLE / EGL）。", "GPU hardware presentation preferred (ANGLE / EGL).")
                    : DemoStrings.T("已切换至 Skia CPU 软件光栅渲染器。", "Skia CPU software rasterizer selected."),
                MacAlertSeverity.Info,
                2.5);

        leftSwitches.AddRange(glassSwitch, darkSwitch, gpuSwitch);

        var rightTelemetry = new MacStackPanel(MacOrientation.Vertical, 8f);
        var sliderTitleRow = new MacGrid { ColumnSpacing = 8f };
        sliderTitleRow.Columns.Add(MacGridLength.Star(1f));
        sliderTitleRow.Columns.Add(MacGridLength.Auto);
        sliderTitleRow.Columns.Add(MacGridLength.Auto);
        sliderTitleRow.Rows.Add(MacGridLength.Auto);

        var fidelityLabel = new MacLabel(DemoStrings.T("着色器渲染精度", "Shader Fidelity"), MacTypographyRole.Headline);
        var fidelityValue = new MacLabel("78%", MacTypographyRole.Headline) { TextAlignment = MacTextAlignment.End };
        var spinner = new MacProgressRing(16f, isAnimating: true);
        sliderTitleRow.Add(fidelityLabel, 0, 0);
        sliderTitleRow.Add(fidelityValue, 0, 1);
        sliderTitleRow.Add(spinner, 0, 2);

        var slider = new MacSlider(0d, 100d, 78d) { ShowTicks = true, TickCount = 5 };
        var progress = new MacProgressBar(78d, 100d);
        var capacity = new MacCapacityIndicator(78d, 100d, isSegmented: true)
        {
            SegmentCount = 14,
            WarningThreshold = 0.72,
            CriticalThreshold = 0.88
        };

        slider.ValueChanged += val =>
        {
            fidelityValue.Text = $"{(int)Math.Round(val)}%";
            progress.Value = val;
            capacity.Value = val;
        };

        rightTelemetry.AddRange(sliderTitleRow, slider, progress, capacity);

        togglesGrid.Add(leftSwitches, 0, 0);
        togglesGrid.Add(rightTelemetry, 0, 1);

        var quickNavRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f);
        MacPushButton MakeJumpBtn(string text, string pageId, MacIconGlyph icon)
        {
            var b = new MacPushButton(text, MacButtonVariant.Secondary, ControlSize.Small) { Icon = icon };
            b.Clicked += () => ctx.NavigateToPage(pageId);
            return b;
        }
        quickNavRow.AddRange(
            MakeJumpBtn(DemoStrings.T("专业与实验功能", "Pro & Labs"), ShowcaseWindowFactory.PageProStudio, MacIconGlyph.Sparkles),
            MakeJumpBtn(DemoStrings.T("布局与窗口外观", "Layouts & Chrome"), ShowcaseWindowFactory.PageLayouts, MacIconGlyph.Overview),
            MakeJumpBtn(DemoStrings.T("10 万行表格", "100k DataGrid"), ShowcaseWindowFactory.PageDataGrid, MacIconGlyph.Layers),
            MakeJumpBtn(DemoStrings.T("健康图表", "Health Charts"), ShowcaseWindowFactory.PageCharts, MacIconGlyph.Sliders),
            MakeJumpBtn(DemoStrings.T("Xcode 工作区", "Xcode Dock"), ShowcaseWindowFactory.PageWorkspace, MacIconGlyph.Folder),
            MakeJumpBtn(DemoStrings.T("液态玻璃实验室", "Liquid Glass"), ShowcaseWindowFactory.PageGlass, MacIconGlyph.Sparkles));

        controlsBody.AddRange(styleSegment, togglesGrid, new MacDivider(), quickNavRow);

        var interactiveCard = new MacCard(
            DemoStrings.T("工作台控制面板", "Studio Control Surface"),
            DemoStrings.T("实时主题切换、弹簧开关、联动遥测滑块与快捷页面跳转", "Live theme switcher, spring toggles, linked telemetry slider & quick navigation"))
        {
            Content = controlsBody
        };

        // Right Card: Finder-Style Rendering Backend ListView
        var backendList = new MacListView { RowHeight = 38f }
            .AddItem(new MacListItem(
                "angle",
                "ANGLE Direct3D 11",
                DemoStrings.T("默认 Win32 GPU 硬件桥接", "Default Win32 GPU bridge"),
                "Win32",
                MacIconGlyph.Sparkles))
            .AddItem(new MacListItem(
                "egl",
                "X11 EGL / GLX",
                DemoStrings.T("带驱动黑名单保护的 Linux GPU", "Driver-blacklisted Linux GPU"),
                "Linux",
                MacIconGlyph.Layers))
            .AddItem(new MacListItem(
                "wgl",
                "Native OpenGL (WGL)",
                DemoStrings.T("Windows 平台硬件 OpenGL 回退", "Hardware fallback on Windows"),
                "Win32",
                MacIconGlyph.Settings))
            .AddItem(new MacListItem(
                "sw",
                "Skia Software Raster",
                DemoStrings.T("零闪烁 CPU 软件光栅保底路径", "Guaranteed zero-flicker CPU path"),
                DemoStrings.T("保底", "Fallback"),
                MacIconGlyph.Shield));
        backendList.SelectedIndex = 0;
        backendList.SelectionChanged += item =>
        {
            if (item != null)
            {
                ctx.ToastManager.Show(
                    DemoStrings.F(
                        "已查看渲染后端：{0}（{1}）",
                        "Inspected backend: {0} ({1})",
                        item.Title,
                        item.TrailingText ?? string.Empty),
                    MacAlertSeverity.Info,
                    2.5);
            }
        };

        var listCard = new MacCard(
            DemoStrings.T("渲染管线与后端探测", "Rendering Pipeline & Backends"),
            DemoStrings.T("Finder 风格列表视图，支持键盘与指针选择", "Finder-style list view with keyboard & pointer selection"))
        {
            Content = backendList
        };

        page.Add(DemoChrome.CreateWeightedTwoColumnGrid(interactiveCard, listCard, 1.35f, 1.0f));

        ctx.RegisterThemeSync(theme =>
        {
            stylePill.Text = theme.IsLiquidGlass
                ? DemoStrings.T("macOS 26 液态玻璃", "macOS 26 Liquid Glass")
                : DemoStrings.T("macOS 经典风格", "macOS Classic");
            styleSegment.SelectedIndex = theme.IsLiquidGlass ? 1 : 0;
            glassSwitch.IsOn = theme.IsLiquidGlass;
            darkSwitch.IsOn = theme.IsDark;
        });

        return page;
    }
}
