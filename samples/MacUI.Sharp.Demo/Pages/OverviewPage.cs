using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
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
            DemoStrings.T("MacUI.Sharp 示例", "MacUI.Sharp Demo"),
            MacTypographyRole.Title1));
        titleRow.Add(new MacTag("macOS 26 Tahoe", MacTagColor.Blue, icon: MacIconGlyph.Sparkles));
        heroTextCol.Add(titleRow);

        heroTextCol.Add(new MacLabel(
            DemoStrings.T(
                "在 Windows 与 Linux 上呈现 macOS Sequoia 和液态玻璃风格的 C# 桌面界面库，支持 .NET 4.8 到 .NET 11。",
                "A C# desktop UI library bringing macOS Sequoia and Liquid Glass styling to Windows and Linux, from .NET 4.8 to .NET 11."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        });

        var heroMetaRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f)
            .WithMargin(0f, 4f, 0f, 0f);

        var stylePill = new DemoChrome.StatusChip(
            ctx.Root.Theme.IsLiquidGlass
                ? DemoStrings.T("液态玻璃风格", "Liquid Glass")
                : DemoStrings.T("经典风格", "Classic Style"),
            highlight: true)
        {
            MinWidth = DemoStrings.IsChinese ? 104f : 112f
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
            DemoStrings.T("快捷搜索 ⌘K", "Quick Search ⌘K"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Search
        };
        cmdBtn.Clicked += () => ctx.OpenCommandPalette();

        var transitionsBtn = new MacPushButton(
            DemoStrings.T("预览过渡动画", "Transitions"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Sparkles
        };
        transitionsBtn.Clicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PageProStudio);

        var genieLabsBtn = new MacPushButton(
            DemoStrings.T("窗口最小化动画", "Genie Effect"),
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
            DemoStrings.T("对话框", "Alert"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Bell
        };
        alertBtn.Clicked += () => ctx.ShowDemoAlert();

        var sheetBtn = new MacPushButton(
            DemoStrings.T("弹窗表单", "Sheet"),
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
                    "已保存当前示例配置（第 {0} 次）。",
                    "Saved demo preferences (#{0}).",
                    toastCounter),
                MacAlertSeverity.Warning => DemoStrings.T(
                    "当前环境已自动切换到兼容渲染模式。",
                    "Switched automatically to compatible rendering mode."),
                MacAlertSeverity.Error => DemoStrings.T(
                    "导出已暂停，请先选择一个保存文件夹。",
                    "Export paused — please choose a destination folder first."),
                _ => DemoStrings.F(
                    "第 {0} 张高清界面预览图已准备就绪。",
                    "High-res preview snapshot #{0} is ready.",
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
                title: DemoStrings.T("MacUI.Sharp 示例已就绪", "MacUI.Sharp Demo Ready"),
                message: DemoStrings.T(
                    "已加载全部 14 个分类示例页，支持在 Windows 与 Linux 上流畅运行。",
                    "All 14 showcase pages are loaded and ready on Windows & Linux."),
                severity: MacAlertSeverity.Success,
                appName: "MacUI.Sharp",
                timestampText: DemoStrings.T("刚刚", "now"),
                actionText: DemoStrings.T("查看图表", "Open Charts"),
                onAction: () => ctx.NavigateToPage(ShowcaseWindowFactory.PageCharts),
                durationSeconds: 6.0)
            {
                Icon = MacIconGlyph.Sparkles
            });
        };

        quickLaunchRow.AddRange(cmdBtn, transitionsBtn, genieLabsBtn, langBtn, alertBtn, sheetBtn, toastBtn, notifyBtn);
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
            DemoStrings.T("Studio Display · 2x 高清显示", "Studio Display · 2x Retina"),
            MacTypographyRole.Caption2)
        {
            IsSecondary = true,
            TextAlignment = MacTextAlignment.End
        };

        var inspectorBtn = new MacPushButton(
            DemoStrings.T("外观与设置", "Settings"),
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

        var controlsStat = new MacStatistic(DemoStrings.T("内置控件", "Built-in Controls"), 125d)
        {
            TrendText = DemoStrings.T("14 个示例页", "14 Demo Pages"),
            TrendDirection = MacTrendDirection.Up,
            Icon = MacIconGlyph.Sparkles,
            AccentColor = MacColor.FromHex("#007AFF")
        };

        var tfmStat = new MacStatistic(DemoStrings.T(".NET 版本支持", ".NET Versions"), 5d)
        {
            TrendText = "net48 – net11",
            TrendDirection = MacTrendDirection.Up,
            Icon = MacIconGlyph.Layers,
            AccentColor = MacColor.FromHex("#AF52DE")
        };

        var rowsStat = new MacStatistic(DemoStrings.T("大列表承载", "Large Lists"), 100000d)
        {
            TrendText = DemoStrings.T("流畅大列表", "Smooth virtual scroll"),
            TrendDirection = MacTrendDirection.Up,
            Icon = MacIconGlyph.Sliders,
            AccentColor = MacColor.FromHex("#34C759")
        };

        var springStat = new MacStatistic(DemoStrings.T("流畅动效", "Smooth Animations"), 120d, suffix: " fps")
        {
            TrendText = DemoStrings.T("丝滑动画", "Fluid motion"),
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
            DemoStrings.T("液态玻璃", "Liquid Glass"))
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

        var leftSwitches = new MacStackPanel(MacOrientation.Vertical, 7f);

        var glassSwitch = new MacSwitch(
            ctx.Root.Theme.IsLiquidGlass,
            DemoStrings.T("液态玻璃效果", "Liquid Glass"));
        glassSwitch.Toggled += isOn =>
        {
            if (ctx.IsSyncingTheme()) return;
            ctx.Root.Theme = ctx.Root.Theme.WithStyle(isOn ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);
        };

        var refractionSwitch = new ConfigSyncedSwitch(
            () => MacConfig.LiquidGlassRefractionEnabled,
            DemoStrings.T("液态玻璃边缘折射", "Optical Glass Rim"));
        refractionSwitch.SnapAnimation();
        refractionSwitch.Toggled += isOn =>
        {
            if (refractionSwitch.IsSyncingFromConfig || ctx.IsSyncingTheme())
                return;

            MacConfig.LiquidGlassRefractionEnabled = isOn;
            ctx.Root.InvalidateVisual(null);
            ctx.ToastManager.Show(
                isOn
                    ? (ctx.Root.Theme.IsLiquidGlass
                        ? DemoStrings.T(
                            "已开启液态玻璃边缘折射，玻璃卡片与浮层边缘会呈现清透的光学折射高光。",
                            "Optical glass rim refraction enabled — glass surfaces now show subtle rim refraction.")
                        : DemoStrings.T(
                            "已开启液态玻璃边缘折射，切换至液态玻璃风格即可看到边缘折射效果。",
                            "Optical glass rim refraction enabled — switch to Liquid Glass style to see the effect."))
                    : DemoStrings.T(
                        "已关闭液态玻璃边缘折射，保留纯净柔和的毛玻璃质感。",
                        "Optical glass rim refraction disabled — keeping clean frosted glass surfaces."),
                MacAlertSeverity.Info,
                2.5);
        };

        var darkSwitch = new MacSwitch(
            ctx.Root.Theme.IsDark,
            DemoStrings.T("深色模式", "Dark Mode"));
        darkSwitch.Toggled += isOn =>
        {
            if (ctx.IsSyncingTheme()) return;
            ctx.Root.Theme = ctx.Root.Theme.WithMode(isOn ? MacThemeMode.Dark : MacThemeMode.Light);
        };

        var gpuSwitch = new MacSwitch(
            true,
            DemoStrings.T("硬件加速显示", "Hardware Acceleration"));
        gpuSwitch.Toggled += isOn =>
            ctx.ToastManager.Show(
                isOn
                    ? DemoStrings.T("已开启硬件加速，动画和模糊效果会更流畅。", "Hardware acceleration enabled for smoother blur and animations.")
                    : DemoStrings.T("已切换为软件兼容渲染模式。", "Switched to software compatibility rendering."),
                MacAlertSeverity.Info,
                2.5);

        leftSwitches.AddRange(glassSwitch, refractionSwitch, darkSwitch, gpuSwitch);

        var rightTelemetry = new MacStackPanel(MacOrientation.Vertical, 9f)
        {
            VerticalAlignment = MacLayoutVerticalAlignment.Center
        };
        var sliderTitleRow = new MacGrid { ColumnSpacing = 8f };
        sliderTitleRow.Columns.Add(MacGridLength.Star(1f));
        sliderTitleRow.Columns.Add(MacGridLength.Auto);
        sliderTitleRow.Columns.Add(MacGridLength.Auto);
        sliderTitleRow.Rows.Add(MacGridLength.Auto);

        var fidelityLabel = new MacLabel(DemoStrings.T("模糊强度", "Blur quality"), MacTypographyRole.Headline);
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

        // Compact global page transition & fullscreen maximize effect switchers synced live with Settings Drawer & Pro Studio
        bool syncingTransitionPicker = false;
        var overviewTransitionPicker = ShowcaseWindowFactory.CreatePageTransitionPopUp(ControlSize.Small);
        overviewTransitionPicker.SelectionChanged += opt =>
        {
            if (syncingTransitionPicker || opt == null)
                return;

            if (Enum.TryParse<MacPageTransitionKind>(opt.Value, ignoreCase: true, out MacPageTransitionKind parsed))
            {
                MacConfig.SetPageTransition(parsed);
                ctx.ToastManager.Show(
                    DemoStrings.F(
                        "页面切换过渡已设为「{0}」，点击左侧菜单即可体验。",
                        "Page transition set to {0} — click any sidebar page to preview.",
                        ShowcaseWindowFactory.GetTransitionDisplayName(parsed)),
                    MacAlertSeverity.Info,
                    2.4);
            }
        };

        var openTransitionStudioBtn = new MacPushButton(
            DemoStrings.T("预览过渡动画", "Transitions"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        openTransitionStudioBtn.Clicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PageProStudio);

        bool syncingMaximizePicker = false;
        var overviewMaximizePicker = ShowcaseWindowFactory.CreateMaximizeEffectPopUp(ControlSize.Small);
        overviewMaximizePicker.SelectionChanged += opt =>
        {
            if (syncingMaximizePicker || opt == null)
                return;

            if (Enum.TryParse<MacWindowMaximizeEffect>(opt.Value, ignoreCase: true, out MacWindowMaximizeEffect parsed))
            {
                MacConfig.SetMaximizeEffect(parsed);
                ctx.ToastManager.Show(
                    DemoStrings.F(
                        "全屏过渡动画已设为「{0}」，点击标题栏绿色按钮即可体验。",
                        "Fullscreen effect set to {0} — click the green traffic-light button to try it.",
                        ShowcaseWindowFactory.GetMaximizeEffectDisplayName(parsed)),
                    MacAlertSeverity.Info,
                    2.4);
            }
        };

        var previewMaximizeQuickBtn = new MacPushButton(
            DemoStrings.T("预览全屏", "Preview"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        previewMaximizeQuickBtn.Clicked += () => ShowcaseWindowFactory.PlayMaximizeEffectPreview(ctx);

        var transitionQuickRow = new MacGrid { ColumnSpacing = 10f, RowSpacing = 8f };
        transitionQuickRow.Columns.Add(MacGridLength.Auto);
        transitionQuickRow.Columns.Add(MacGridLength.Star(1f));
        transitionQuickRow.Columns.Add(MacGridLength.Auto);
        transitionQuickRow.Rows.Add(MacGridLength.Auto);
        transitionQuickRow.Rows.Add(MacGridLength.Auto);
        transitionQuickRow.Add(
            new MacLabel(DemoStrings.T("页面切换过渡", "Page Transition"), MacTypographyRole.Subheadline)
            {
                FontWeight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center
            },
            0, 0);
        transitionQuickRow.Add(overviewTransitionPicker, 0, 1);
        transitionQuickRow.Add(openTransitionStudioBtn, 0, 2);
        transitionQuickRow.Add(
            new MacLabel(DemoStrings.T("全屏过渡动画", "Fullscreen Effect"), MacTypographyRole.Subheadline)
            {
                FontWeight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center
            },
            1, 0);
        transitionQuickRow.Add(overviewMaximizePicker, 1, 1);
        transitionQuickRow.Add(previewMaximizeQuickBtn, 1, 2);

        ShowcaseWindowFactory.RegisterTransitionSync(ctx, (kind, _) =>
        {
            if (syncingTransitionPicker)
                return;

            syncingTransitionPicker = true;
            try
            {
                int targetIndex = ShowcaseWindowFactory.GetTransitionIndex(kind);
                if (overviewTransitionPicker.SelectedIndex != targetIndex)
                    overviewTransitionPicker.SelectedIndex = targetIndex;
            }
            finally
            {
                syncingTransitionPicker = false;
            }
        });

        ShowcaseWindowFactory.RegisterMaximizeEffectSync(ctx, (effect, _) =>
        {
            if (syncingMaximizePicker)
                return;

            syncingMaximizePicker = true;
            try
            {
                int targetIndex = ShowcaseWindowFactory.GetMaximizeEffectIndex(effect);
                if (overviewMaximizePicker.SelectedIndex != targetIndex)
                    overviewMaximizePicker.SelectedIndex = targetIndex;
            }
            finally
            {
                syncingMaximizePicker = false;
            }
        });

        var quickNavRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f);
        MacPushButton MakeJumpBtn(string text, string pageId, MacIconGlyph icon)
        {
            var b = new MacPushButton(text, MacButtonVariant.Secondary, ControlSize.Small) { Icon = icon };
            b.Clicked += () => ctx.NavigateToPage(pageId);
            return b;
        }
        quickNavRow.AddRange(
            MakeJumpBtn(DemoStrings.T("进阶控件与实验功能", "Pro & Experimental"), ShowcaseWindowFactory.PageProStudio, MacIconGlyph.Sparkles),
            MakeJumpBtn(DemoStrings.T("布局与窗口", "Layouts & Window"), ShowcaseWindowFactory.PageLayouts, MacIconGlyph.Overview),
            MakeJumpBtn(DemoStrings.T("表格与树列表", "Tables & Trees"), ShowcaseWindowFactory.PageDataGrid, MacIconGlyph.Layers),
            MakeJumpBtn(DemoStrings.T("数据图表", "Charts"), ShowcaseWindowFactory.PageCharts, MacIconGlyph.Sliders),
            MakeJumpBtn(DemoStrings.T("工作区与消息", "Workspace & Chat"), ShowcaseWindowFactory.PageWorkspace, MacIconGlyph.Folder),
            MakeJumpBtn(DemoStrings.T("液态玻璃效果", "Liquid Glass"), ShowcaseWindowFactory.PageGlass, MacIconGlyph.Sparkles));

        controlsBody.AddRange(styleSegment, togglesGrid, transitionQuickRow, new MacDivider(), quickNavRow);

        var interactiveCard = new MacCard(
            DemoStrings.T("快速体验", "Quick Controls"),
            DemoStrings.T("随时切换界面风格、边缘折射与深浅模式，拖动滑块体验控件联动", "Switch styles, optical glass rim, dark mode, and test linked controls live"))
        {
            Content = controlsBody
        };

        // Right Card: Finder-Style Rendering Backend ListView
        var backendList = new MacListView { RowHeight = 38f }
            .AddItem(new MacListItem(
                "angle",
                "Direct3D 11 (ANGLE)",
                DemoStrings.T("Windows 默认硬件加速", "Default GPU acceleration on Windows"),
                "Win32",
                MacIconGlyph.Sparkles))
            .AddItem(new MacListItem(
                "egl",
                "OpenGL (EGL / GLX)",
                DemoStrings.T("Linux 桌面硬件加速", "Hardware acceleration on Linux"),
                "Linux",
                MacIconGlyph.Layers))
            .AddItem(new MacListItem(
                "wgl",
                "OpenGL (WGL)",
                DemoStrings.T("Windows 备用硬件加速", "Fallback hardware mode on Windows"),
                "Win32",
                MacIconGlyph.Settings))
            .AddItem(new MacListItem(
                "sw",
                DemoStrings.T("软件兼容渲染", "Software Renderer"),
                DemoStrings.T("无独立显卡时也能稳定显示", "Reliable fallback without GPU"),
                DemoStrings.T("通用", "Fallback"),
                MacIconGlyph.Shield));
        backendList.SelectedIndex = 0;
        backendList.SelectionChanged += item =>
        {
            if (item != null)
            {
                ctx.ToastManager.Show(
                    DemoStrings.F(
                        "已选择渲染方式：{0}（{1}）",
                        "Selected renderer: {0} ({1})",
                        item.Title,
                        item.TrailingText ?? string.Empty),
                    MacAlertSeverity.Info,
                    2.5);
            }
        };

        var listCard = new MacCard(
            DemoStrings.T("图形渲染方式", "Graphics Renderer"),
            DemoStrings.T("按平台自动选择最合适的绘制方式，点击可查看说明", "Automatically picks the best backend on each platform"))
        {
            Content = backendList
        };

        page.Add(DemoChrome.CreateWeightedTwoColumnGrid(interactiveCard, listCard, 1.35f, 1.0f));

        ctx.RegisterThemeSync(theme =>
        {
            stylePill.Text = theme.IsLiquidGlass
                ? DemoStrings.T("液态玻璃风格", "Liquid Glass")
                : DemoStrings.T("经典风格", "Classic Style");
            styleSegment.SelectedIndex = theme.IsLiquidGlass ? 1 : 0;
            glassSwitch.IsOn = theme.IsLiquidGlass;
            darkSwitch.IsOn = theme.IsDark;
            refractionSwitch.SyncFromConfig(snapAnimation: false);
        });

        return page;
    }

    private sealed class ConfigSyncedSwitch : MacSwitch
    {
        private readonly Func<bool> _getter;
        private bool _syncingFromConfig;

        public ConfigSyncedSwitch(Func<bool> getter, string label, ControlSize size = ControlSize.Regular)
            : base(getter(), label, size)
        {
            _getter = getter;
        }

        public bool IsSyncingFromConfig => _syncingFromConfig;

        public void SyncFromConfig(bool snapAnimation = false)
        {
            bool target = _getter();
            if (IsOn == target)
                return;

            _syncingFromConfig = true;
            try
            {
                IsOn = target;
                if (snapAnimation)
                    SnapAnimation();
            }
            finally
            {
                _syncingFromConfig = false;
            }
        }

        protected override void OnAttachedToVisualTree()
        {
            base.OnAttachedToVisualTree();
            SyncFromConfig(snapAnimation: true);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            SyncFromConfig(snapAnimation: true);
            base.OnRender(canvas);
        }
    }
}
