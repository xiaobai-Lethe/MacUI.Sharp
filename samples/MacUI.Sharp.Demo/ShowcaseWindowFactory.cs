using System.Globalization;
using System.Runtime.CompilerServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Demo.Pages;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;

namespace MacUI.Sharp.Demo;

/// <summary>
/// Builds the interactive 14-page panoramic MacUI.Sharp Studio macOS showcase window covering
/// 100% of MacUI.Sharp's 125 controls &amp; layout containers with live Simplified Chinese / English
/// bilingual switching, Light/Dark appearance toggling, Classic Sequoia &amp; macOS 26 Liquid Glass styles,
/// Experimental Genie minimize effects, system tray integration, all 8 Apple accent colors,
/// and global overlays (Toast, Notification Center, Settings Drawer, Spotlight, Tour).
/// </summary>
public static class ShowcaseWindowFactory
{
    public const string PageOverview = "overview";
    public const string PageButtons = "buttons";
    public const string PageInputs = "inputs";
    public const string PageMenus = "menus";
    public const string PageSelectors = "selectors";
    public const string PagePickers = "pickers";
    public const string PageFeedback = "feedback";
    public const string PageNavigation = "navigation";
    public const string PageDataGrid = "datagrid";
    public const string PageCharts = "charts";
    public const string PageWorkspace = "workspace";
    public const string PageLayouts = "layouts";
    public const string PageGlass = "glass";
    public const string PageProStudio = "prostudio";

    /// <summary>
    /// Canonical ordered list of all 14 showcase page identifiers.
    /// </summary>
    public static IReadOnlyList<string> AllPageIds { get; } = new[]
    {
        PageOverview,
        PageButtons,
        PageInputs,
        PageMenus,
        PageSelectors,
        PagePickers,
        PageFeedback,
        PageNavigation,
        PageDataGrid,
        PageCharts,
        PageWorkspace,
        PageLayouts,
        PageGlass,
        PageProStudio
    };

    /// <summary>
    /// Canonical ordered list of all 8 curated V0.3 page transition styles.
    /// </summary>
    public static IReadOnlyList<MacPageTransitionKind> AllPageTransitions { get; } = new[]
    {
        MacPageTransitionKind.SlideVertical,
        MacPageTransitionKind.SlideHorizontal,
        MacPageTransitionKind.CrossFade,
        MacPageTransitionKind.ZoomFade,
        MacPageTransitionKind.SpringReveal,
        MacPageTransitionKind.ScalePush,
        MacPageTransitionKind.FlipFade,
        MacPageTransitionKind.None
    };

    /// <summary>
    /// Canonical ordered list of all 6 window minimize/restore transition effects.
    /// </summary>
    public static IReadOnlyList<MacWindowMinimizeEffect> AllMinimizeEffects { get; } = new[]
    {
        MacWindowMinimizeEffect.Genie,
        MacWindowMinimizeEffect.Scale,
        MacWindowMinimizeEffect.FadeSlide,
        MacWindowMinimizeEffect.Suck,
        MacWindowMinimizeEffect.FlipCollapse,
        MacWindowMinimizeEffect.None
    };

    /// <summary>
    /// Canonical ordered list of all 6 window maximize/fullscreen/restore transition effects.
    /// </summary>
    public static IReadOnlyList<MacWindowMaximizeEffect> AllMaximizeEffects { get; } = new[]
    {
        MacWindowMaximizeEffect.SmoothMorph,
        MacWindowMaximizeEffect.SpringZoom,
        MacWindowMaximizeEffect.LiquidExpand,
        MacWindowMaximizeEffect.CrossFade,
        MacWindowMaximizeEffect.GlassBlur,
        MacWindowMaximizeEffect.None
    };

    private static readonly ConditionalWeakTable<DemoContext, TransitionSyncHub> TransitionHubs = new();
    private static readonly object GlobalHubSync = new();
    private static readonly List<WeakReference<TransitionSyncHub>> LiveTransitionHubs = new();
    private static bool _globalTransitionHooksRegistered;

    internal static string GetTransitionDisplayName(MacPageTransitionKind kind, bool compact = false) => kind switch
    {
        MacPageTransitionKind.SlideVertical => compact
            ? DemoStrings.T("上下轻滑", "Slide Vertical")
            : DemoStrings.T("上下轻滑 (macOS 设置)", "Slide Vertical"),
        MacPageTransitionKind.SlideHorizontal => DemoStrings.T("左右推进", "Slide Horizontal"),
        MacPageTransitionKind.CrossFade => DemoStrings.T("柔和淡入淡出", "Cross Fade"),
        MacPageTransitionKind.ZoomFade => DemoStrings.T("微缩放淡入", "Zoom Fade"),
        MacPageTransitionKind.SpringReveal => DemoStrings.T("苹果弹簧切入", "Spring Reveal"),
        MacPageTransitionKind.ScalePush => DemoStrings.T("景深卡片推进", "Scale Push"),
        MacPageTransitionKind.FlipFade => DemoStrings.T("轻翻页淡入", "Flip Fade"),
        _ => DemoStrings.T("无动画直切", "None")
    };

    internal static string GetMinimizeEffectDisplayName(MacWindowMinimizeEffect effect, bool compact = false) => effect switch
    {
        MacWindowMinimizeEffect.Genie => compact
            ? DemoStrings.T("神奇效果", "Genie")
            : DemoStrings.T("神奇效果 (Genie)", "Genie Effect"),
        MacWindowMinimizeEffect.Scale => compact
            ? DemoStrings.T("经典缩放", "Scale")
            : DemoStrings.T("经典缩放 (Scale)", "Scale Effect"),
        MacWindowMinimizeEffect.FadeSlide => compact
            ? DemoStrings.T("轻滑淡出", "Fade Slide")
            : DemoStrings.T("轻滑淡出 (FadeSlide)", "Fade Slide"),
        MacWindowMinimizeEffect.Suck => compact
            ? DemoStrings.T("旋涡吸点", "Suck Vortex")
            : DemoStrings.T("旋涡吸点 (Suck)", "Suck Vortex"),
        MacWindowMinimizeEffect.FlipCollapse => compact
            ? DemoStrings.T("轻翻折收起", "Flip Collapse")
            : DemoStrings.T("轻翻折收起 (Flip)", "Flip Collapse"),
        _ => compact
            ? DemoStrings.T("系统默认", "None")
            : DemoStrings.T("系统默认 (无动画)", "None (Native)")
    };

    internal static string GetMaximizeEffectDisplayName(MacWindowMaximizeEffect effect, bool compact = false) => effect switch
    {
        MacWindowMaximizeEffect.SmoothMorph => compact
            ? DemoStrings.T("丝滑形变", "Smooth Morph")
            : DemoStrings.T("丝滑双帧形变 (推荐)", "Smooth Morph"),
        MacWindowMaximizeEffect.SpringZoom => DemoStrings.T("苹果弹簧缩放", "Spring Zoom"),
        MacWindowMaximizeEffect.LiquidExpand => DemoStrings.T("液态玻璃展开", "Liquid Expand"),
        MacWindowMaximizeEffect.CrossFade => DemoStrings.T("柔和交叉淡化", "Cross Fade"),
        MacWindowMaximizeEffect.GlassBlur => DemoStrings.T("毛玻璃景深聚焦", "Glass Blur"),
        _ => compact
            ? DemoStrings.T("系统默认", "None")
            : DemoStrings.T("系统默认 (无动画)", "None (Native)")
    };

    internal static int GetTransitionIndex(MacPageTransitionKind kind)
    {
        for (int i = 0; i < AllPageTransitions.Count; i++)
        {
            if (AllPageTransitions[i] == kind)
                return i;
        }
        return 0;
    }

    internal static int GetMinimizeEffectIndex(MacWindowMinimizeEffect effect)
    {
        for (int i = 0; i < AllMinimizeEffects.Count; i++)
        {
            if (AllMinimizeEffects[i] == effect)
                return i;
        }
        return 0;
    }

    internal static int GetMaximizeEffectIndex(MacWindowMaximizeEffect effect)
    {
        for (int i = 0; i < AllMaximizeEffects.Count; i++)
        {
            if (AllMaximizeEffects[i] == effect)
                return i;
        }
        return 0;
    }

    internal static int PerformanceModeToSegmentIndex(MacPerformanceMode mode) => mode switch
    {
        MacPerformanceMode.HighQuality => 0,
        MacPerformanceMode.PowerSaver => 2,
        _ => 1
    };

    internal static MacPerformanceMode SegmentIndexToPerformanceMode(int index) => index switch
    {
        0 => MacPerformanceMode.HighQuality,
        2 => MacPerformanceMode.PowerSaver,
        _ => MacPerformanceMode.Balanced
    };

    internal static string GetPerformanceModeDisplayName(MacPerformanceMode mode) => mode switch
    {
        MacPerformanceMode.HighQuality => DemoStrings.Get("perf.mode.highQuality"),
        MacPerformanceMode.PowerSaver => DemoStrings.Get("perf.mode.powerSaver"),
        _ => DemoStrings.Get("perf.mode.balanced")
    };

    internal static string GetPerformanceModeDescription(MacPerformanceMode mode) => mode switch
    {
        MacPerformanceMode.HighQuality => DemoStrings.Get("perf.mode.highQualityDesc"),
        MacPerformanceMode.PowerSaver => DemoStrings.Get("perf.mode.powerSaverDesc"),
        _ => DemoStrings.Get("perf.mode.balancedDesc")
    };

    internal static string GetFrameRatePolicyDisplayName(MacFrameRateLimitMode mode, int targetFps)
    {
        if (mode == MacFrameRateLimitMode.Unlimited)
            return DemoStrings.Get("perf.fps.unlimited");

        if (mode == MacFrameRateLimitMode.FixedCap && targetFps > 0)
            return string.Format(CultureInfo.InvariantCulture, "{0} FPS", targetFps);

        return DemoStrings.Get("perf.fps.auto");
    }

    internal static MacComboBox CreateFrameRateComboBox(ControlSize size = ControlSize.Regular)
    {
        var picker = new MacComboBox(DemoStrings.Get("perf.fpsLabel"), size);
        picker
            .AddItem(new MacSelectOption("auto", DemoStrings.Get("perf.fps.auto")))
            .AddItem(new MacSelectOption("60", "60 FPS"))
            .AddItem(new MacSelectOption("120", "120 FPS"))
            .AddItem(new MacSelectOption("144", "144 FPS"))
            .AddItem(new MacSelectOption("240", "240 FPS"))
            .AddItem(new MacSelectOption("360", "360 FPS"))
            .AddItem(new MacSelectOption("unlimited", DemoStrings.Get("perf.fps.unlimited")));

        SelectFrameRateOption(picker, MacConfig.FrameRateMode, MacConfig.TargetFps);
        return picker;
    }

    internal static void SelectFrameRateOption(MacComboBox picker, MacFrameRateLimitMode mode, int targetFps)
    {
        if (mode == MacFrameRateLimitMode.Unlimited)
        {
            picker.SelectedValue = "unlimited";
            return;
        }

        if (mode == MacFrameRateLimitMode.FixedCap && targetFps > 0)
        {
            string key = targetFps.ToString(CultureInfo.InvariantCulture);
            for (int i = 0; i < picker.Items.Count; i++)
            {
                if (string.Equals(picker.Items[i].Value, key, StringComparison.Ordinal))
                {
                    picker.SelectedIndex = i;
                    return;
                }
            }

            picker.AddItem(new MacSelectOption(key, string.Format(CultureInfo.InvariantCulture, "{0} FPS", targetFps)));
            picker.SelectedIndex = picker.Items.Count - 1;
            return;
        }

        picker.SelectedValue = "auto";
    }

    internal static MacPopUpButton CreatePageTransitionPopUp(ControlSize size = ControlSize.Regular)
    {
        var picker = new MacPopUpButton(DemoStrings.T("页面切换过渡", "Page Transition"), size);
        for (int i = 0; i < AllPageTransitions.Count; i++)
        {
            MacPageTransitionKind kind = AllPageTransitions[i];
            picker.AddItem(new MacSelectOption(kind.ToString(), GetTransitionDisplayName(kind)));
        }
        picker.SelectedIndex = GetTransitionIndex(MacConfig.DefaultPageTransition);
        return picker;
    }

    internal static MacPopUpButton CreateMinimizeEffectPopUp(ControlSize size = ControlSize.Regular)
    {
        var picker = new MacPopUpButton(DemoStrings.T("窗口最小化动画", "Window Minimize Effect"), size);
        for (int i = 0; i < AllMinimizeEffects.Count; i++)
        {
            MacWindowMinimizeEffect effect = AllMinimizeEffects[i];
            picker.AddItem(new MacSelectOption(effect.ToString(), GetMinimizeEffectDisplayName(effect)));
        }
        picker.SelectedIndex = GetMinimizeEffectIndex(MacConfig.MinimizeEffect);
        return picker;
    }

    internal static MacPopUpButton CreateMaximizeEffectPopUp(ControlSize size = ControlSize.Regular)
    {
        var picker = new MacPopUpButton(DemoStrings.T("全屏过渡动画", "Fullscreen Effect"), size);
        for (int i = 0; i < AllMaximizeEffects.Count; i++)
        {
            MacWindowMaximizeEffect effect = AllMaximizeEffects[i];
            picker.AddItem(new MacSelectOption(effect.ToString(), GetMaximizeEffectDisplayName(effect)));
        }
        picker.SelectedIndex = GetMaximizeEffectIndex(MacConfig.MaximizeEffect);
        return picker;
    }

    internal static void PlayMinimizeEffectPreview(DemoContext ctx)
    {
        IPlatformWindow? win = ctx.Root.AttachedWindow;
        if (win == null)
        {
            ctx.ToastManager.Show(
                DemoStrings.T(
                    "需要在桌面窗口中运行才能预览窗口最小化动画（当前为离屏预览模式）。",
                    "Window minimize preview requires an interactive desktop window (unavailable in headless mode)."),
                MacAlertSeverity.Warning,
                3.2);
            return;
        }

        MacWindowMinimizeEffect activeEffect = MacConfig.MinimizeEffect;
        MacWindowMinimizeEffect previewEffect = activeEffect == MacWindowMinimizeEffect.None
            ? MacWindowMinimizeEffect.Genie
            : activeEffect;
        int durationMs = MacConfig.MinimizeDurationMs;

        win.MinimizeEffect = previewEffect;
        win.MinimizeEffectDurationMs = durationMs;
        try
        {
            win.PlayMinimizeEffectPreview();
        }
        finally
        {
            win.MinimizeEffect = activeEffect;
        }

        ctx.ToastManager.Show(
            DemoStrings.F(
                "已播放最小化「{0}」动画演示（{1} 毫秒）。",
                "Played {0} minimize preview ({1} ms).",
                GetMinimizeEffectDisplayName(previewEffect),
                durationMs),
            MacAlertSeverity.Info,
            2.8);
    }

    internal static void PlayMaximizeEffectPreview(DemoContext ctx)
    {
        IPlatformWindow? win = ctx.Root.AttachedWindow;
        if (win == null)
        {
            ctx.ToastManager.Show(
                DemoStrings.T(
                    "需要在桌面窗口中运行才能预览全屏 / 最大化动画（当前为离屏预览模式）。",
                    "Fullscreen/maximize preview requires an interactive desktop window (unavailable in headless mode)."),
                MacAlertSeverity.Warning,
                3.2);
            return;
        }

        MacWindowMaximizeEffect activeEffect = MacConfig.MaximizeEffect;
        MacWindowMaximizeEffect previewEffect = activeEffect == MacWindowMaximizeEffect.None
            ? MacWindowMaximizeEffect.SmoothMorph
            : activeEffect;
        int durationMs = MacConfig.MaximizeDurationMs;

        win.MaximizeEffect = previewEffect;
        win.MaximizeEffectDurationMs = durationMs;
        try
        {
            win.PlayMaximizeEffectPreview();
        }
        finally
        {
            win.MaximizeEffect = activeEffect;
        }

        ctx.ToastManager.Show(
            DemoStrings.F(
                "已播放全屏 / 最大化「{0}」动画演示（{1} 毫秒）。",
                "Played {0} fullscreen/maximize preview ({1} ms).",
                GetMaximizeEffectDisplayName(previewEffect),
                durationMs),
            MacAlertSeverity.Info,
            2.8);
    }

    internal static void ToggleWindowMaximize(DemoContext ctx)
    {
        IPlatformWindow? win = ctx.Root.AttachedWindow;
        if (win == null)
        {
            ctx.ToastManager.Show(
                DemoStrings.T(
                    "需要在桌面窗口中运行才能切换窗口全屏 / 最大化（当前为离屏预览模式）。",
                    "Toggling fullscreen/maximize requires an interactive desktop window (unavailable in headless mode)."),
                MacAlertSeverity.Warning,
                3.0);
            return;
        }

        if (!ctx.Root.CanMaximize)
        {
            ctx.ToastManager.Show(
                DemoStrings.T(
                    "当前窗口已关闭最大化权限（CanMaximize = false）。",
                    "Window maximize is currently disabled (CanMaximize = false)."),
                MacAlertSeverity.Warning,
                2.4);
            return;
        }

        win.MaximizeEffect = MacConfig.MaximizeEffect;
        win.MaximizeEffectDurationMs = MacConfig.MaximizeDurationMs;
        win.ToggleMaximize();
    }

    internal static MacTransitionContentControl? GetPageTransitionHost(DemoContext ctx) =>
        GetOrCreateTransitionHub(ctx).PageTransitionHost;

    internal static void RegisterTransitionSync(DemoContext ctx, Action<MacPageTransitionKind, double> callback) =>
        GetOrCreateTransitionHub(ctx).RegisterTransitionSync(callback);

    internal static void RegisterReduceMotionSync(DemoContext ctx, Action<bool> callback) =>
        GetOrCreateTransitionHub(ctx).RegisterReduceMotionSync(callback);

    internal static void RegisterThemeTransitionSync(DemoContext ctx, Action<bool> callback) =>
        GetOrCreateTransitionHub(ctx).RegisterThemeTransitionSync(callback);

    internal static void RegisterMinimizeEffectSync(DemoContext ctx, Action<MacWindowMinimizeEffect, int> callback) =>
        GetOrCreateTransitionHub(ctx).RegisterMinimizeEffectSync(callback);

    internal static void RegisterMaximizeEffectSync(DemoContext ctx, Action<MacWindowMaximizeEffect, int> callback) =>
        GetOrCreateTransitionHub(ctx).RegisterMaximizeEffectSync(callback);

    internal static void RegisterPerformanceModeSync(DemoContext ctx, Action<MacPerformanceMode> callback) =>
        GetOrCreateTransitionHub(ctx).RegisterPerformanceModeSync(callback);

    internal static void RegisterFrameRatePolicySync(DemoContext ctx, Action<MacFrameRateLimitMode, int> callback) =>
        GetOrCreateTransitionHub(ctx).RegisterFrameRatePolicySync(callback);

    internal static void SetEnableThemeTransition(DemoContext ctx, bool enabled)
    {
        MacConfig.EnableThemeTransition = enabled;
        GetOrCreateTransitionHub(ctx).NotifyThemeTransitionChanged(enabled);
    }

    private static void ClearTransitionSync(DemoContext ctx) =>
        GetOrCreateTransitionHub(ctx).ClearCallbacks();

    private static TransitionSyncHub GetOrCreateTransitionHub(DemoContext ctx)
    {
        EnsureGlobalTransitionHooks();
        return TransitionHubs.GetValue(ctx, _ =>
        {
            var hub = new TransitionSyncHub();
            lock (GlobalHubSync)
            {
                PruneDeadTransitionHubsLocked();
                LiveTransitionHubs.Add(new WeakReference<TransitionSyncHub>(hub));
            }
            return hub;
        });
    }

    private static void EnsureGlobalTransitionHooks()
    {
        lock (GlobalHubSync)
        {
            if (_globalTransitionHooksRegistered)
                return;

            _globalTransitionHooksRegistered = true;
            MacConfig.PageTransitionChanged += OnGlobalPageTransitionChanged;
            MacConfig.ReduceMotionChanged += OnGlobalReduceMotionChanged;
            MacConfig.MinimizeEffectChanged += OnGlobalMinimizeEffectChanged;
            MacConfig.MaximizeEffectChanged += OnGlobalMaximizeEffectChanged;
            MacConfig.PerformanceModeChanged += OnGlobalPerformanceModeChanged;
            MacConfig.FrameRatePolicyChanged += OnGlobalFrameRatePolicyChanged;
            MacLocalization.Current.LanguageChanged += OnGlobalLanguageChanged;
        }
    }

    private static void OnGlobalLanguageChanged(string languageCode)
    {
        List<TransitionSyncHub> hubs = SnapshotLiveTransitionHubs();
        for (int i = 0; i < hubs.Count; i++)
            hubs[i].NotifyLanguageChanged(languageCode);
    }

    private static void OnGlobalPerformanceModeChanged(MacPerformanceMode mode)
    {
        List<TransitionSyncHub> hubs = SnapshotLiveTransitionHubs();
        for (int i = 0; i < hubs.Count; i++)
            hubs[i].NotifyPerformanceModeChanged(mode);
    }

    private static void OnGlobalFrameRatePolicyChanged(MacFrameRateLimitMode mode, int targetFps)
    {
        List<TransitionSyncHub> hubs = SnapshotLiveTransitionHubs();
        for (int i = 0; i < hubs.Count; i++)
            hubs[i].NotifyFrameRatePolicyChanged(mode, targetFps);
    }

    private static void OnGlobalPageTransitionChanged(MacPageTransitionKind kind, double durationSeconds)
    {
        List<TransitionSyncHub> hubs = SnapshotLiveTransitionHubs();
        for (int i = 0; i < hubs.Count; i++)
            hubs[i].NotifyTransitionChanged(kind, durationSeconds);
    }

    private static void OnGlobalReduceMotionChanged(bool reduceMotion)
    {
        List<TransitionSyncHub> hubs = SnapshotLiveTransitionHubs();
        for (int i = 0; i < hubs.Count; i++)
            hubs[i].NotifyReduceMotionChanged(reduceMotion);
    }

    private static void OnGlobalMinimizeEffectChanged(MacWindowMinimizeEffect effect, int durationMs)
    {
        List<TransitionSyncHub> hubs = SnapshotLiveTransitionHubs();
        for (int i = 0; i < hubs.Count; i++)
            hubs[i].NotifyMinimizeEffectChanged(effect, durationMs);
    }

    private static void OnGlobalMaximizeEffectChanged(MacWindowMaximizeEffect effect, int durationMs)
    {
        List<TransitionSyncHub> hubs = SnapshotLiveTransitionHubs();
        for (int i = 0; i < hubs.Count; i++)
            hubs[i].NotifyMaximizeEffectChanged(effect, durationMs);
    }

    private static List<TransitionSyncHub> SnapshotLiveTransitionHubs()
    {
        lock (GlobalHubSync)
        {
            var result = new List<TransitionSyncHub>(LiveTransitionHubs.Count);
            for (int i = LiveTransitionHubs.Count - 1; i >= 0; i--)
            {
                if (LiveTransitionHubs[i].TryGetTarget(out TransitionSyncHub? hub) && hub != null)
                    result.Add(hub);
                else
                    LiveTransitionHubs.RemoveAt(i);
            }
            return result;
        }
    }

    private static void PruneDeadTransitionHubsLocked()
    {
        for (int i = LiveTransitionHubs.Count - 1; i >= 0; i--)
        {
            if (!LiveTransitionHubs[i].TryGetTarget(out _))
                LiveTransitionHubs.RemoveAt(i);
        }
    }

    /// <summary>
    /// Creates a configured <see cref="MacWindowRoot"/> hosting the complete 14-page bilingual
    /// MacUI.Sharp Studio showcase covering all 125 controls &amp; layouts.
    /// </summary>
    public static MacWindowRoot Create(
        MacThemeMode initialMode = MacThemeMode.Light,
        MacVisualStyle initialStyle = MacVisualStyle.LiquidGlass,
        MacAccentColor initialAccent = MacAccentColor.Blue,
        string initialPage = PageOverview,
        string? backendLabel = null,
        string? initialLanguage = null,
        bool showPerformanceHud = false,
        bool enableDevTools = false,
        bool openDevTools = false) =>
        CreateWithContext(
            initialMode,
            initialStyle,
            initialAccent,
            initialPage,
            backendLabel,
            initialLanguage,
            showPerformanceHud,
            enableDevTools,
            openDevTools).Root;

    /// <summary>
    /// Creates a configured <see cref="MacWindowRoot"/> along with its live <see cref="DemoContext"/>
    /// so desktop hosts can bind platform window transitions (Genie / Scale) and system tray resources.
    /// </summary>
    public static (MacWindowRoot Root, DemoContext Context) CreateWithContext(
        MacThemeMode initialMode = MacThemeMode.Light,
        MacVisualStyle initialStyle = MacVisualStyle.LiquidGlass,
        MacAccentColor initialAccent = MacAccentColor.Blue,
        string initialPage = PageOverview,
        string? backendLabel = null,
        string? initialLanguage = null,
        bool showPerformanceHud = false,
        bool enableDevTools = false,
        bool openDevTools = false)
    {
        DemoStrings.EnsureInitialized();
        if (!string.IsNullOrWhiteSpace(initialLanguage))
            DemoStrings.CurrentLanguage = initialLanguage!;

        MacTheme initialTheme = MacTheme.Create(initialMode, initialStyle, initialAccent);
        var root = new MacWindowRoot(initialTheme)
        {
            CanMinimize = true,
            CanMaximize = true
        };
        root.SetWindowIcon(DemoChrome.GetBrandWindowIcon());

        string runtimeLabel = GetFriendlyRuntimeLabel();
        string effectiveBackend = string.IsNullOrWhiteSpace(backendLabel) ? "Skia GPU / Software" : backendLabel!;
        root.ActiveBackendLabel = effectiveBackend;

        // --- Unified macOS TitleBar with Live 中/EN Switcher ---
        root.TitleBar.Title = DemoStrings.Get("app.title");
        root.TitleBar.Subtitle = $"{runtimeLabel}  ·  {effectiveBackend}";

        var spotlightButton = new MacPushButton("Ctrl+K", initialStyle == MacVisualStyle.LiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary, ControlSize.Small)
        {
            Icon = MacIconGlyph.Search
        };

        var langToggleButton = new MacPushButton(
            DemoStrings.Get("app.langButton"),
            initialStyle == MacVisualStyle.LiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary,
            ControlSize.Small);

        var styleToggleButton = new MacPushButton(
            initialStyle == MacVisualStyle.LiquidGlass ? DemoStrings.Get("theme.liquidGlass") : DemoStrings.Get("theme.classic"),
            initialStyle == MacVisualStyle.LiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };

        var modeToggleButton = new MacPushButton(
            initialMode == MacThemeMode.Dark ? DemoStrings.Get("theme.dark") : DemoStrings.Get("theme.light"),
            initialStyle == MacVisualStyle.LiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = initialMode == MacThemeMode.Dark ? MacIconGlyph.Moon : MacIconGlyph.Sun
        };

        var settingsButton = new MacPushButton(
            DemoStrings.Get("app.settingsButton"),
            initialStyle == MacVisualStyle.LiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Settings
        };

        var titleBarToolbar = new MacToolbar { Spacing = 8f }
            .AddItem(spotlightButton)
            .AddItem(langToggleButton)
            .AddItem(styleToggleButton)
            .AddItem(modeToggleButton)
            .AddItem(settingsButton);

        root.TitleBar.TrailingContent = titleBarToolbar;

        // --- Sidebar with all 14 panoramic pages + Search Header + 8-Dot Accent Palette Footer ---
        var sidebar = new MacSidebar { Width = 240f };

        var sidebarSearch = new MacSearchField(DemoStrings.Get("app.searchPlaceholder"))
        {
            Size = ControlSize.Small
        };
        sidebar.Header = sidebarSearch;

        void PopulateSidebarItems()
        {
            sidebar.ClearItems();
            string sStudio = DemoStrings.Get("section.studio");
            string sControls = DemoStrings.Get("section.controls");
            string sData = DemoStrings.Get("section.data");
            string sSurfaces = DemoStrings.Get("section.surfaces");

            sidebar
                .AddItem(new MacSidebarItem(PageOverview, DemoStrings.Get("page.overview"), MacIconGlyph.Overview, Badge: "14", Section: sStudio))
                .AddItem(new MacSidebarItem(PageProStudio, DemoStrings.Get("page.prostudio"), MacIconGlyph.Sparkles, Badge: DemoStrings.T("新", "NEW"), Section: sStudio))
                .AddItem(new MacSidebarItem(PageButtons, DemoStrings.Get("page.buttons"), MacIconGlyph.CheckCircle, Section: sControls))
                .AddItem(new MacSidebarItem(PageInputs, DemoStrings.Get("page.inputs"), MacIconGlyph.Edit, Section: sControls))
                .AddItem(new MacSidebarItem(PageMenus, DemoStrings.Get("page.menus"), MacIconGlyph.Command, Badge: "⌘K", Section: sControls))
                .AddItem(new MacSidebarItem(PageSelectors, DemoStrings.Get("page.selectors"), MacIconGlyph.SlidersHorizontal, Section: sControls))
                .AddItem(new MacSidebarItem(PagePickers, DemoStrings.Get("page.pickers"), MacIconGlyph.Palette, Section: sControls))
                .AddItem(new MacSidebarItem(PageFeedback, DemoStrings.Get("page.feedback"), MacIconGlyph.Bell, Section: sControls))
                .AddItem(new MacSidebarItem(PageNavigation, DemoStrings.Get("page.navigation"), MacIconGlyph.Compass, Section: sData))
                .AddItem(new MacSidebarItem(PageDataGrid, DemoStrings.Get("page.datagrid"), MacIconGlyph.Table, Badge: "1M", Section: sData))
                .AddItem(new MacSidebarItem(PageCharts, DemoStrings.Get("page.charts"), MacIconGlyph.BarChart2, Section: sData))
                .AddItem(new MacSidebarItem(PageWorkspace, DemoStrings.Get("page.workspace"), MacIconGlyph.FolderTree, Section: sData))
                .AddItem(new MacSidebarItem(PageLayouts, DemoStrings.Get("page.layouts"), MacIconGlyph.Columns, Badge: "11", Section: sSurfaces))
                .AddItem(new MacSidebarItem(PageGlass, DemoStrings.Get("page.glass"), MacIconGlyph.Sparkles, Badge: "26", Section: sSurfaces));
        }

        PopulateSidebarItems();

        var accentFooter = new AccentPaletteFooter(initialAccent);
        accentFooter.AccentSelected += accent =>
        {
            root.Theme = root.Theme.WithAccent(accent);
        };
        sidebar.Footer = accentFooter;
        root.Sidebar = sidebar;

        // --- Live Global Overlay Layering + Animated Page Transition Host ---
        var pageTransitionHost = new MacTransitionContentControl
        {
            FollowGlobalConfig = true,
            Transition = MacPageTransitionKind.SlideVertical,
            DurationSeconds = 0.28
        };
        var feedbackHost = new MacFeedbackHost(pageTransitionHost);
        MacToastManager toastManager = feedbackHost.ToastManager;
        MacNotificationCenter notificationCenter = feedbackHost.NotificationCenter;
        MacDrawer inspectorDrawer = feedbackHost.Drawer;
        inspectorDrawer.Title = DemoStrings.T("外观与设置", "Appearance & Settings");
        inspectorDrawer.Subtitle = DemoStrings.T("性能帧率、窗口动画、外观与语言", "Performance, animations, theme & language");
        inspectorDrawer.Placement = MacDrawerPlacement.Right;
        var tourOverlay = new MacTourOverlay();
        var commandPalette = new MacCommandPalette
        {
            Placeholder = DemoStrings.Get("app.spotlightPlaceholder")
        };
        var performanceHud = new MacPerformanceHudOverlay(() => root.Telemetry)
        {
            IsVisible = showPerformanceHud
        };

        var pages = new Dictionary<string, MacScrollViewer>(StringComparer.OrdinalIgnoreCase);
        bool syncingThemeControls = false;
        bool suppressSidebarNavigation = false;
        string currentPageId = NormalizePageId(initialPage);

        int GetPageOrderIndex(string pageId)
        {
            for (int i = 0; i < sidebar.Items.Count; i++)
            {
                if (string.Equals(sidebar.Items[i].Id, pageId, StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            for (int i = 0; i < AllPageIds.Count; i++)
            {
                if (string.Equals(AllPageIds[i], pageId, StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            return 0;
        }

        int currentPageIndex = GetPageOrderIndex(currentPageId);
        DemoContext? contextRef = null;

        void ShowPage(string pageId, bool animate = true)
        {
            string normalized = NormalizePageId(pageId);
            if (!pages.TryGetValue(normalized, out MacScrollViewer? nextPageScroll))
            {
                normalized = PageOverview;
                nextPageScroll = pages[PageOverview];
            }

            int oldIndex = currentPageIndex;
            int newIndex = GetPageOrderIndex(normalized);
            MacTransitionDirection direction = newIndex >= oldIndex
                ? MacTransitionDirection.Forward
                : MacTransitionDirection.Backward;

            currentPageId = normalized;
            currentPageIndex = newIndex;

            nextPageScroll.ScrollTo(0f);
            contextRef?.SetActiveScrollViewer(nextPageScroll);

            if (ReferenceEquals(pageTransitionHost.Content, nextPageScroll))
            {
                root.InvalidateMeasure();
                root.InvalidateVisual();
                return;
            }

            if (animate)
            {
                pageTransitionHost.TransitionTo(nextPageScroll, direction);
            }
            else
            {
                pageTransitionHost.TransitionTo(
                    nextPageScroll,
                    direction,
                    overrideTransition: MacPageTransitionKind.None);
            }

            root.InvalidateMeasure();
            root.InvalidateVisual();
        }

        void NavigateToPage(string pageId)
        {
            string normalized = NormalizePageId(pageId);
            if (!sidebar.Select(normalized))
                ShowPage(normalized, animate: true);
        }

        static MacScrollViewer WrapPageScrollViewer(MacElement page) =>
            new MacScrollViewer { Content = page };

        void BuildAllPages(DemoContext ctx)
        {
            ctx.ClearThemeSync();
            ctx.ClearExperimentalSync();
            ctx.ClearPerformanceHudSync();
            ClearTransitionSync(ctx);
            RegisterWindowEffectBridge(ctx);
            ConfigureInspectorDrawer(ctx);
            ConfigureCommandPalette(ctx);

            pages[PageOverview] = WrapPageScrollViewer(OverviewPage.Build(ctx));
            pages[PageButtons] = WrapPageScrollViewer(ButtonsPage.Build(ctx));
            pages[PageInputs] = WrapPageScrollViewer(InputsPage.Build(ctx));
            pages[PageMenus] = WrapPageScrollViewer(MenusPage.Build(ctx));
            pages[PageSelectors] = WrapPageScrollViewer(SelectorsPage.Build(ctx));
            pages[PagePickers] = WrapPageScrollViewer(PickersPage.Build(ctx));
            pages[PageFeedback] = WrapPageScrollViewer(FeedbackPage.Build(ctx));
            pages[PageNavigation] = WrapPageScrollViewer(NavigationPage.Build(ctx));
            pages[PageDataGrid] = WrapPageScrollViewer(DataGridPage.Build(ctx));
            pages[PageCharts] = WrapPageScrollViewer(ChartsPage.Build(ctx));
            pages[PageWorkspace] = WrapPageScrollViewer(WorkspacePage.Build(ctx));
            pages[PageLayouts] = WrapPageScrollViewer(LayoutsPage.Build(ctx));
            pages[PageGlass] = WrapPageScrollViewer(GlassAndDisplayPage.Build(ctx));
            pages[PageProStudio] = WrapPageScrollViewer(ProStudioPage.Build(ctx));
        }

        bool isRefreshingLanguage = false;
        string lastAppliedLanguage = DemoStrings.CurrentLanguage;

        void RefreshChromeForLanguage()
        {
            if (isRefreshingLanguage)
                return;

            isRefreshingLanguage = true;
            try
            {
                lastAppliedLanguage = DemoStrings.CurrentLanguage;

                MacTheme theme = root.Theme;
                root.TitleBar.Title = DemoStrings.Get("app.title");
                langToggleButton.Text = DemoStrings.Get("app.langButton");
                settingsButton.Text = DemoStrings.Get("app.settingsButton");
                styleToggleButton.Text = theme.IsLiquidGlass
                    ? DemoStrings.Get("theme.liquidGlass")
                    : DemoStrings.Get("theme.classic");
                modeToggleButton.Text = theme.IsDark
                    ? DemoStrings.Get("theme.dark")
                    : DemoStrings.Get("theme.light");

                sidebarSearch.Placeholder = DemoStrings.Get("app.searchPlaceholder");
                commandPalette.Placeholder = DemoStrings.Get("app.spotlightPlaceholder");

                string activePage = currentPageId;
                suppressSidebarNavigation = true;
                try
                {
                    PopulateSidebarItems();
                    sidebar.Select(activePage);
                }
                finally
                {
                    suppressSidebarNavigation = false;
                }

                accentFooter.InvalidateVisual();

                if (contextRef != null)
                {
                    contextRef.RefreshTrayLocalization();
                    BuildAllPages(contextRef);
                    ShowPage(activePage, animate: false);
                    SnapAllAnimations(root);
                }
            }
            finally
            {
                isRefreshingLanguage = false;
            }
        }

        void ToggleLanguage()
        {
            if (isRefreshingLanguage)
                return;

            MacLocalization.Current.ToggleChineseEnglish();
            if (!string.Equals(lastAppliedLanguage, DemoStrings.CurrentLanguage, StringComparison.OrdinalIgnoreCase))
                RefreshChromeForLanguage();

            toastManager.Show(
                DemoStrings.T("已切换为简体中文", "Switched language to English"),
                MacAlertSeverity.Info,
                2.2);
        }

        var context = new DemoContext(
            root,
            scrollViewer: null,
            toastManager,
            notificationCenter,
            inspectorDrawer,
            tourOverlay,
            commandPalette,
            runtimeLabel,
            effectiveBackend,
            NavigateToPage,
            ToggleLanguage,
            () => syncingThemeControls,
            performanceHud,
            feedbackHost);
        contextRef = context;
        TransitionSyncHub hub = GetOrCreateTransitionHub(context);
        hub.PageTransitionHost = pageTransitionHost;
        hub.LanguageChangedHandler = lang =>
        {
            if (isRefreshingLanguage || string.Equals(lastAppliedLanguage, lang, StringComparison.OrdinalIgnoreCase))
                return;

            RefreshChromeForLanguage();
        };

        spotlightButton.Clicked += () => context.OpenCommandPalette();
        langToggleButton.Clicked += ToggleLanguage;
        settingsButton.Clicked += () =>
        {
            if (context.InspectorDrawer.IsOpen)
                context.InspectorDrawer.Close();
            else
                context.OpenDrawer();
        };

        styleToggleButton.Clicked += () =>
        {
            MacVisualStyle next = root.Theme.IsLiquidGlass ? MacVisualStyle.Classic : MacVisualStyle.LiquidGlass;
            root.Theme = root.Theme.WithStyle(next);
        };

        modeToggleButton.Clicked += () =>
        {
            MacThemeMode next = root.Theme.IsDark ? MacThemeMode.Light : MacThemeMode.Dark;
            root.Theme = root.Theme.WithMode(next);
        };

        // --- V0.2 Window-Scoped Global Hotkeys ---
        void ToggleCommandPalette()
        {
            if (commandPalette.IsOpen)
                commandPalette.Close();
            else
                context.OpenCommandPalette();
        }

        void ToggleInspectorDrawer()
        {
            if (commandPalette.IsOpen)
                commandPalette.Close();

            if (context.InspectorDrawer.IsOpen)
                context.InspectorDrawer.Close();
            else
                context.OpenDrawer();
        }

        void RegisterPageHotkey(MacKey key, string pageId, string hotkeyId)
        {
            root.Hotkeys.Register(
                key,
                MacKeyModifiers.Control,
                () =>
                {
                    if (commandPalette.IsOpen)
                        commandPalette.Close();
                    NavigateToPage(pageId);
                },
                id: hotkeyId);
        }

        root.Hotkeys.Register(
            MacKey.K,
            MacKeyModifiers.Control,
            ToggleCommandPalette,
            id: "demo-open-spotlight");

        root.Hotkeys.Register(
            MacKey.K,
            MacKeyModifiers.Meta,
            ToggleCommandPalette,
            id: "demo-open-spotlight-meta");

        root.Hotkeys.Register(
            MacKey.Comma,
            MacKeyModifiers.Control,
            ToggleInspectorDrawer,
            id: "demo-toggle-settings");

        root.Hotkeys.Register(
            MacKey.Comma,
            MacKeyModifiers.Meta,
            ToggleInspectorDrawer,
            id: "demo-toggle-settings-meta");

        root.Hotkeys.Register(
            MacKey.G,
            MacKeyModifiers.Control | MacKeyModifiers.Alt,
            () =>
            {
                MacWindowMinimizeEffect next = MacConfig.MinimizeEffect == MacWindowMinimizeEffect.Genie
                    ? MacWindowMinimizeEffect.None
                    : MacWindowMinimizeEffect.Genie;
                MacConfig.SetMinimizeEffect(next);
                toastManager.Show(
                    next == MacWindowMinimizeEffect.Genie
                        ? DemoStrings.T("已通过快捷键开启神奇最小化效果（Ctrl+Alt+G）", "Genie minimize effect enabled (Ctrl+Alt+G)")
                        : DemoStrings.T("已通过快捷键关闭神奇最小化效果（Ctrl+Alt+G）", "Genie minimize effect disabled (Ctrl+Alt+G)"),
                    MacAlertSeverity.Info,
                    2.2);
            },
            id: "demo-toggle-genie");

        RegisterPageHotkey(MacKey.D1, PageOverview, "demo-nav-overview");
        RegisterPageHotkey(MacKey.D2, PageButtons, "demo-nav-buttons");
        RegisterPageHotkey(MacKey.D3, PageInputs, "demo-nav-inputs");
        RegisterPageHotkey(MacKey.D4, PageMenus, "demo-nav-menus");
        RegisterPageHotkey(MacKey.D5, PageSelectors, "demo-nav-selectors");
        RegisterPageHotkey(MacKey.D6, PagePickers, "demo-nav-pickers");
        RegisterPageHotkey(MacKey.D7, PageFeedback, "demo-nav-feedback");
        RegisterPageHotkey(MacKey.D8, PageNavigation, "demo-nav-navigation");
        RegisterPageHotkey(MacKey.D9, PageDataGrid, "demo-nav-datagrid");
        RegisterPageHotkey(MacKey.D0, PageProStudio, "demo-nav-prostudio");

        root.Hotkeys.Register(
            MacKey.D,
            MacKeyModifiers.Control | MacKeyModifiers.Shift,
            () =>
            {
                MacThemeMode next = root.Theme.IsDark ? MacThemeMode.Light : MacThemeMode.Dark;
                root.Theme = root.Theme.WithMode(next);
                toastManager.Show(
                    next == MacThemeMode.Dark
                        ? DemoStrings.T("已通过快捷键切换为深色模式（Ctrl+Shift+D）", "Switched to Dark Mode (Ctrl+Shift+D)")
                        : DemoStrings.T("已通过快捷键切换为浅色模式（Ctrl+Shift+D）", "Switched to Light Mode (Ctrl+Shift+D)"),
                    MacAlertSeverity.Info,
                    2.2);
            },
            id: "demo-toggle-dark");

        root.Hotkeys.Register(
            MacKey.G,
            MacKeyModifiers.Control | MacKeyModifiers.Shift,
            () =>
            {
                MacVisualStyle next = root.Theme.IsLiquidGlass ? MacVisualStyle.Classic : MacVisualStyle.LiquidGlass;
                root.Theme = root.Theme.WithStyle(next);
                toastManager.Show(
                    next == MacVisualStyle.LiquidGlass
                        ? DemoStrings.T("已通过快捷键切换为液态玻璃风格（Ctrl+Shift+G）", "Switched to Liquid Glass style (Ctrl+Shift+G)")
                        : DemoStrings.T("已通过快捷键切换为经典 Sequoia 风格（Ctrl+Shift+G）", "Switched to Classic Sequoia style (Ctrl+Shift+G)"),
                    MacAlertSeverity.Info,
                    2.2);
            },
            id: "demo-toggle-glass");

        root.Hotkeys.Register(
            MacKey.L,
            MacKeyModifiers.Control | MacKeyModifiers.Shift,
            ToggleLanguage,
            id: "demo-toggle-language");

        // --- Build all 14 modular pages ---
        BuildAllPages(context);

        root.ThemeChanged += theme =>
        {
            syncingThemeControls = true;
            try
            {
                MacButtonVariant chromeVariant = theme.IsLiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary;
                spotlightButton.Variant = chromeVariant;
                langToggleButton.Variant = chromeVariant;
                settingsButton.Variant = chromeVariant;

                styleToggleButton.Text = theme.IsLiquidGlass
                    ? DemoStrings.Get("theme.liquidGlass")
                    : DemoStrings.Get("theme.classic");
                styleToggleButton.Variant = chromeVariant;

                modeToggleButton.Text = theme.IsDark
                    ? DemoStrings.Get("theme.dark")
                    : DemoStrings.Get("theme.light");
                modeToggleButton.Icon = theme.IsDark ? MacIconGlyph.Moon : MacIconGlyph.Sun;
                modeToggleButton.Variant = chromeVariant;

                accentFooter.SelectedAccent = theme.Accent;
                context.NotifyThemeSynced(theme);
            }
            finally
            {
                syncingThemeControls = false;
            }
        };

        sidebar.SelectionChanged += item =>
        {
            if (!suppressSidebarNavigation)
                ShowPage(item.Id, animate: true);
        };

        sidebarSearch.TextChanged += query =>
        {
            if (string.IsNullOrWhiteSpace(query))
                return;

            string q = query.Trim();
            foreach (MacSidebarItem item in sidebar.Items)
            {
                if (item.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    item.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sidebar.Select(item.Id);
                    break;
                }
            }
        };

        // Mount full-bleed overlay host as root.Content so animated page transitions + Toast, NotificationCenter, Drawer, Tour & Perf HUD work live
        var overlayHost = new TransitionOverlayHost(
            feedbackHost,
            tourOverlay,
            performanceHud);

        string startPage = NormalizePageId(initialPage);
        suppressSidebarNavigation = true;
        try
        {
            sidebar.Select(startPage);
        }
        finally
        {
            suppressSidebarNavigation = false;
        }
        ShowPage(startPage, animate: false);
        root.Content = overlayHost;

        if (enableDevTools || openDevTools)
        {
            var devTools = root.EnableDevTools(MacKey.F12);
            if (openDevTools)
                devTools.Open();
        }

        return (root, context);
    }

    private static void RegisterWindowEffectBridge(DemoContext ctx)
    {
        bool syncingBridge = false;
        MacWindowMinimizeEffect lastCtxMinimizeEffect = ctx.MinimizeEffect;
        int lastCtxMinimizeDurationMs = ctx.MinimizeEffectDurationMs;

        ctx.RegisterExperimentalSync((effect, durationMs, _) =>
        {
            if (syncingBridge)
                return;

            bool effectChanged = effect != lastCtxMinimizeEffect;
            bool durationChanged = durationMs != lastCtxMinimizeDurationMs;
            lastCtxMinimizeEffect = effect;
            lastCtxMinimizeDurationMs = durationMs;

            if (!effectChanged && !durationChanged)
                return;

            syncingBridge = true;
            try
            {
                if (durationChanged)
                    MacConfig.SetMinimizeEffect(effect, durationMs);
                else
                    MacConfig.SetMinimizeEffect(effect);
            }
            finally
            {
                syncingBridge = false;
            }
        });

        RegisterMinimizeEffectSync(ctx, (effect, durationMs) =>
        {
            IPlatformWindow? win = ctx.Root.AttachedWindow;
            if (win != null)
            {
                win.MinimizeEffect = effect;
                win.MinimizeEffectDurationMs = durationMs;
            }

            if (syncingBridge)
                return;

            syncingBridge = true;
            try
            {
                lastCtxMinimizeEffect = effect;
                lastCtxMinimizeDurationMs = MathHelper.Clamp(durationMs, 120, 800);
                if (ctx.MinimizeEffect != effect)
                    ctx.SetMinimizeEffect(effect, notifyToast: false);
                if (ctx.MinimizeEffectDurationMs != lastCtxMinimizeDurationMs)
                    ctx.SetMinimizeEffectDuration(lastCtxMinimizeDurationMs);
            }
            finally
            {
                syncingBridge = false;
            }
        });

        RegisterMaximizeEffectSync(ctx, (effect, durationMs) =>
        {
            IPlatformWindow? win = ctx.Root.AttachedWindow;
            if (win != null)
            {
                win.MaximizeEffect = effect;
                win.MaximizeEffectDurationMs = durationMs;
            }
        });
    }

    private static void ConfigureInspectorDrawer(DemoContext ctx)
    {
        ctx.InspectorDrawer.Title = DemoStrings.T("外观与设置", "Appearance & Settings");
        ctx.InspectorDrawer.Subtitle = DemoStrings.T("性能帧率、窗口动画、外观与语言", "Performance, animations, theme & language");

        var drawerBody = new MacStackPanel(MacOrientation.Vertical, 12f);
        bool syncingPerformanceControls = false;
        bool syncingWindowEffects = false;
        bool syncingReset = false;

        // --- Section 0: Performance Mode, Animation Frame Rate & Real-Time HUD ---
        var perfHeaderRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.Get("perf.sectionTitle"), MacTypographyRole.Headline),
            new MacTag(DemoStrings.Get("perf.sectionBadge"), MacTagColor.Green, icon: MacIconGlyph.Sparkles));

        var perfModeLabel = new MacLabel(DemoStrings.Get("perf.modeLabel"), MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        MacPerformanceMode initialPerfMode = MacConfig.PerformanceMode;
        var perfModeSegment = new MacSegmentedControl(
            new[]
            {
                DemoStrings.Get("perf.mode.highQuality"),
                DemoStrings.Get("perf.mode.balanced"),
                DemoStrings.Get("perf.mode.powerSaver")
            })
        {
            SelectedIndex = PerformanceModeToSegmentIndex(initialPerfMode)
        };
        perfModeSegment.SnapAnimation();

        var perfModeSubtitle = new MacLabel(
            GetPerformanceModeDescription(initialPerfMode),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        perfModeSegment.SelectedIndexChanged += idx =>
        {
            if (syncingPerformanceControls)
                return;

            MacPerformanceMode nextMode = SegmentIndexToPerformanceMode(idx);
            MacConfig.PerformanceMode = nextMode;
            perfModeSubtitle.Text = GetPerformanceModeDescription(nextMode);
            ctx.ToastManager.Show(
                DemoStrings.F("性能模式已切换为：{0}", "Performance Mode set to: {0}", GetPerformanceModeDisplayName(nextMode)),
                MacAlertSeverity.Info,
                2.2);
        };

        var frameRateLabel = new MacLabel(DemoStrings.Get("perf.fpsLabel"), MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        MacComboBox frameRatePicker = CreateFrameRateComboBox(ControlSize.Regular);
        frameRatePicker.SelectionChanged += opt =>
        {
            if (syncingPerformanceControls || opt == null)
                return;

            if (string.Equals(opt.Value, "auto", StringComparison.OrdinalIgnoreCase))
            {
                MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.AutoVSync, 0);
            }
            else if (string.Equals(opt.Value, "unlimited", StringComparison.OrdinalIgnoreCase))
            {
                MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.Unlimited, 0);
            }
            else if (int.TryParse(opt.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int capFps) && capFps > 0)
            {
                MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.FixedCap, capFps);
            }
            else
            {
                return;
            }

            ctx.ToastManager.Show(
                DemoStrings.F(
                    "动画帧率上限已设为：{0}",
                    "Animation Frame Rate set to: {0}",
                    GetFrameRatePolicyDisplayName(MacConfig.FrameRateMode, MacConfig.TargetFps)),
                MacAlertSeverity.Info,
                2.2);
        };

        var frameRateHint = new MacLabel(DemoStrings.Get("perf.fpsHint"), MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var perfHudSwitch = new MacSwitch(
            ctx.IsPerformanceHudVisible,
            DemoStrings.Get("perf.hudToggle"));
        perfHudSwitch.SnapAnimation();
        perfHudSwitch.Toggled += isOn =>
        {
            if (syncingPerformanceControls)
                return;

            ctx.SetPerformanceHudVisible(isOn, notifyToast: true);
        };

        // --- Section 1: Window Minimize Effects (All 6 Effects) ---
        var minimizeHeaderRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.T("窗口最小化动画", "Window Minimize Effect"), MacTypographyRole.Headline),
            new MacTag(DemoStrings.T("6 种动效", "6 Effects"), MacTagColor.Purple, icon: MacIconGlyph.Sparkles));

        var minimizeHint = new MacLabel(
            DemoStrings.T(
                "支持 6 种 macOS 风格最小化与恢复动效（神奇、缩放、轻滑淡出、旋涡吸点、轻翻折与原生），点击左上角黄色最小化按钮即可体验。",
                "Choose from 6 macOS-style minimize/restore animations (Genie, Scale, Fade Slide, Suck Vortex, Flip Collapse, or Native)."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        MacPopUpButton minimizeEffectPicker = CreateMinimizeEffectPopUp(ControlSize.Regular);
        minimizeEffectPicker.SelectionChanged += opt =>
        {
            if (syncingWindowEffects || opt == null)
                return;

            if (Enum.TryParse<MacWindowMinimizeEffect>(opt.Value, ignoreCase: true, out MacWindowMinimizeEffect parsed))
            {
                MacConfig.SetMinimizeEffect(parsed);
                ctx.ToastManager.Show(
                    DemoStrings.F("窗口最小化动画已设为：{0}", "Window minimize effect set to: {0}", GetMinimizeEffectDisplayName(parsed)),
                    MacAlertSeverity.Info,
                    2.2);
            }
        };

        int initialMinimizeMs = MathHelper.Clamp(MacConfig.MinimizeDurationMs, 120, 800);
        var minimizeDurationReadout = new MacLabel(
            DemoStrings.F("最小化时长：{0} 毫秒", "Minimize duration: {0} ms", initialMinimizeMs),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        var minimizeDurationSlider = new MacSlider(120d, 800d, initialMinimizeMs)
        {
            ShowTicks = true,
            TickCount = 5
        };
        minimizeDurationSlider.ValueChanged += val =>
        {
            int ms = MathHelper.Clamp((int)Math.Round(val), 120, 800);
            minimizeDurationReadout.Text = DemoStrings.F("最小化时长：{0} 毫秒", "Minimize duration: {0} ms", ms);
            if (syncingWindowEffects)
                return;

            MacConfig.SetMinimizeEffect(MacConfig.MinimizeEffect, ms);
        };

        var previewMinimizeBtn = new MacPushButton(
            DemoStrings.T("立即预览最小化", "Preview Minimize"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Sparkles
        };
        previewMinimizeBtn.Clicked += () => PlayMinimizeEffectPreview(ctx);

        var openLabsPageBtn = new MacPushButton(
            DemoStrings.T("更多动效实验室", "Open Labs"),
            MacButtonVariant.Secondary,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Sliders
        };
        openLabsPageBtn.Clicked += () =>
        {
            ctx.InspectorDrawer.Close();
            ctx.NavigateToPage(PageProStudio);
        };

        var minimizeActionsRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(previewMinimizeBtn, openLabsPageBtn);

        // --- Section 1.2: Fullscreen / Maximize Effects (All 6 Effects) ---
        var maximizeHeaderRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.T("全屏 / 最大化过渡动画", "Fullscreen & Maximize Effects"), MacTypographyRole.Headline),
            new MacTag(DemoStrings.T("6 种动效", "6 Effects"), MacTagColor.Green, icon: MacIconGlyph.Sparkles));

        var maximizeHint = new MacLabel(
            DemoStrings.T(
                "点击左上角绿色全屏按钮或双击标题栏时，双帧形变合成让窗口丝滑过渡至全屏工作区，彻底消除布局跳变与撕裂。",
                "Smooth dual-snapshot compositing when maximizing or restoring the window, eliminating jarring jumps and layout tearing."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        MacPopUpButton maximizeEffectPicker = CreateMaximizeEffectPopUp(ControlSize.Regular);
        maximizeEffectPicker.SelectionChanged += opt =>
        {
            if (syncingWindowEffects || opt == null)
                return;

            if (Enum.TryParse<MacWindowMaximizeEffect>(opt.Value, ignoreCase: true, out MacWindowMaximizeEffect parsed))
            {
                MacConfig.SetMaximizeEffect(parsed);
                ctx.ToastManager.Show(
                    DemoStrings.F("全屏 / 最大化动画已设为：{0}", "Fullscreen/maximize effect set to: {0}", GetMaximizeEffectDisplayName(parsed)),
                    MacAlertSeverity.Info,
                    2.2);
            }
        };

        int initialMaximizeMs = MathHelper.Clamp(MacConfig.MaximizeDurationMs, 120, 650);
        var maximizeDurationReadout = new MacLabel(
            DemoStrings.F("全屏过渡时长：{0} 毫秒", "Maximize duration: {0} ms", initialMaximizeMs),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        var maximizeDurationSlider = new MacSlider(120d, 650d, initialMaximizeMs)
        {
            ShowTicks = true,
            TickCount = 5
        };
        maximizeDurationSlider.ValueChanged += val =>
        {
            int ms = MathHelper.Clamp((int)Math.Round(val), 120, 650);
            maximizeDurationReadout.Text = DemoStrings.F("全屏过渡时长：{0} 毫秒", "Maximize duration: {0} ms", ms);
            if (syncingWindowEffects)
                return;

            MacConfig.SetMaximizeEffect(MacConfig.MaximizeEffect, ms);
        };

        var previewMaximizeBtn = new MacPushButton(
            DemoStrings.T("立即预览全屏动画", "Preview Maximize"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Sparkles
        };
        previewMaximizeBtn.Clicked += () => PlayMaximizeEffectPreview(ctx);

        var toggleMaximizeBtn = new MacPushButton(
            DemoStrings.T("直接切换全屏", "Toggle Maximize"),
            MacButtonVariant.Secondary,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Layers
        };
        toggleMaximizeBtn.Clicked += () => ToggleWindowMaximize(ctx);

        var maximizeActionsRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(previewMaximizeBtn, toggleMaximizeBtn);

        // --- Section 1.5: V0.3 Page & View Transition Animations ---
        bool syncingTransitionControls = false;

        var transitionHeaderRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.T("页面切换过渡动画", "Page Transitions"), MacTypographyRole.Headline),
            new MacTag(DemoStrings.T("8 种模式", "8 Modes"), MacTagColor.Blue, icon: MacIconGlyph.Sparkles));

        var transitionHint = new MacLabel(
            DemoStrings.T(
                "控制左侧 14 个示例页的切换动画与时长，实时联动预览实验室并支持减弱动态无障碍模式。",
                "Controls live navigation transitions across all 14 pages, synced with Transition Studio and Reduce Motion."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        MacPopUpButton pageTransitionPicker = CreatePageTransitionPopUp(ControlSize.Regular);
        pageTransitionPicker.SelectionChanged += opt =>
        {
            if (syncingTransitionControls || opt == null)
                return;

            if (Enum.TryParse<MacPageTransitionKind>(opt.Value, ignoreCase: true, out MacPageTransitionKind parsed))
            {
                MacConfig.SetPageTransition(parsed);
                ctx.ToastManager.Show(
                    DemoStrings.F("页面切换过渡已设为：{0}", "Page transition set to: {0}", GetTransitionDisplayName(parsed)),
                    MacAlertSeverity.Info,
                    2.0);
            }
        };

        int initialTransitionMs = MathHelper.Clamp((int)Math.Round(MacConfig.PageTransitionDurationSeconds * 1000.0), 120, 650);
        var transitionDurationReadout = new MacLabel(
            DemoStrings.F("过渡时长：{0} 毫秒", "Transition duration: {0} ms", initialTransitionMs),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        var transitionDurationSlider = new MacSlider(120d, 650d, initialTransitionMs)
        {
            ShowTicks = true,
            TickCount = 5
        };
        transitionDurationSlider.ValueChanged += val =>
        {
            int ms = MathHelper.Clamp((int)Math.Round(val), 120, 650);
            transitionDurationReadout.Text = DemoStrings.F("过渡时长：{0} 毫秒", "Transition duration: {0} ms", ms);
            if (syncingTransitionControls)
                return;

            MacConfig.SetPageTransition(MacConfig.DefaultPageTransition, ms / 1000.0);
        };

        var themeTransitionSwitch = new MacSwitch(
            MacConfig.EnableThemeTransition,
            DemoStrings.T("主题平滑过渡", "Smooth Theme Transition"));
        themeTransitionSwitch.SnapAnimation();
        themeTransitionSwitch.Toggled += isOn =>
        {
            if (syncingTransitionControls)
                return;

            SetEnableThemeTransition(ctx, isOn);
        };

        var reduceMotionSwitch = new MacSwitch(
            MacConfig.ReduceMotion,
            DemoStrings.T("减弱动态效果", "Reduce Motion"));
        reduceMotionSwitch.SnapAnimation();
        reduceMotionSwitch.Toggled += isOn =>
        {
            if (syncingTransitionControls)
                return;

            MacConfig.ReduceMotion = isOn;
            ctx.ToastManager.Show(
                isOn
                    ? DemoStrings.T("已开启减弱动态效果，所有页面与弹窗切换将即时完成。", "Reduce Motion enabled — page and overlay transitions will snap immediately.")
                    : DemoStrings.T("已恢复流畅过渡动画。", "Fluid transition animations restored."),
                MacAlertSeverity.Info,
                2.2);
        };

        // --- Section 2: Language & Appearance ---
        var langSegment = new MacSegmentedControl(new[] { "简体中文", "English" })
        {
            SelectedIndex = DemoStrings.IsChinese ? 0 : 1
        };
        langSegment.SnapAnimation();
        langSegment.SelectedIndexChanged += idx =>
        {
            bool wantZh = idx == 0;
            if (wantZh != DemoStrings.IsChinese)
                ctx.ToggleLanguage();
        };

        var drawerGlassSwitch = new MacSwitch(ctx.Root.Theme.IsLiquidGlass, DemoStrings.T("液态玻璃效果", "Liquid Glass"));
        drawerGlassSwitch.SnapAnimation();
        drawerGlassSwitch.Toggled += isOn =>
        {
            if (ctx.IsSyncingTheme()) return;
            ctx.Root.Theme = ctx.Root.Theme.WithStyle(isOn ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);
        };

        var drawerDarkSwitch = new MacSwitch(ctx.Root.Theme.IsDark, DemoStrings.T("深色模式", "Dark Mode"));
        drawerDarkSwitch.SnapAnimation();
        drawerDarkSwitch.Toggled += isOn =>
        {
            if (ctx.IsSyncingTheme()) return;
            ctx.Root.Theme = ctx.Root.Theme.WithMode(isOn ? MacThemeMode.Dark : MacThemeMode.Light);
        };

        var followSystemSwitch = new MacSwitch(
            MacConfig.FollowSystemTheme,
            DemoStrings.T("跟随系统外观", "Follow System Theme"));
        followSystemSwitch.SnapAnimation();
        followSystemSwitch.Toggled += isOn =>
        {
            if (syncingReset)
                return;

            MacConfig.FollowSystemTheme = isOn;
            if (isOn)
            {
                MacThemeMode systemMode = DetectSystemThemeModeSafe(ctx.Root.Theme.Mode);
                if (ctx.Root.Theme.Mode != systemMode)
                    ctx.Root.Theme = ctx.Root.Theme.WithMode(systemMode);

                ctx.ToastManager.Show(
                    DemoStrings.T(
                        "已开启跟随系统外观，明暗模式会自动跟随操作系统切换。",
                        "Follow System Theme enabled — Light/Dark mode will match your OS."),
                    MacAlertSeverity.Info,
                    2.4);
            }
            else
            {
                ctx.ToastManager.Show(
                    DemoStrings.T("已关闭跟随系统外观，可随时手动切换明暗模式。", "Follow System Theme turned off."),
                    MacAlertSeverity.Info,
                    2.2);
            }
        };

        static int BackdropToSegmentIndex(MacWindowBackdropType backdrop) => backdrop switch
        {
            MacWindowBackdropType.Mica => 1,
            MacWindowBackdropType.Acrylic => 2,
            MacWindowBackdropType.Tabbed or MacWindowBackdropType.MicaAlt => 3,
            _ => 0
        };

        static MacWindowBackdropType SegmentIndexToBackdrop(int idx) => idx switch
        {
            1 => MacWindowBackdropType.Mica,
            2 => MacWindowBackdropType.Acrylic,
            3 => MacWindowBackdropType.Tabbed,
            _ => MacWindowBackdropType.None
        };

        MacWindowBackdropType initialBackdrop = ctx.Root.Backdrop != MacWindowBackdropType.None
            ? ctx.Root.Backdrop
            : MacConfig.Backdrop;

        var backdropSegment = new MacSegmentedControl(
            new[]
            {
                DemoStrings.T("无", "None"),
                "Mica",
                "Acrylic",
                "Tabbed"
            })
        {
            SelectedIndex = BackdropToSegmentIndex(initialBackdrop)
        };
        backdropSegment.SnapAnimation();
        backdropSegment.SelectedIndexChanged += idx =>
        {
            if (syncingReset)
                return;

            MacWindowBackdropType nextBackdrop = SegmentIndexToBackdrop(idx);
            MacConfig.SetBackdrop(nextBackdrop);
            ctx.Root.SetBackdrop(nextBackdrop);
            string backdropName = nextBackdrop == MacWindowBackdropType.None
                ? DemoStrings.T("无", "None")
                : nextBackdrop.ToString();
            ctx.ToastManager.Show(
                DemoStrings.F("窗口背景材质已切换为：{0}", "Window backdrop set to: {0}", backdropName),
                MacAlertSeverity.Info,
                2.2);
        };

        var accentPicker = new MacPopUpButton(DemoStrings.T("强调色", "Accent Color"));
        accentPicker
            .AddItem(new MacSelectOption("Blue", DemoStrings.T("蓝色", "Blue")))
            .AddItem(new MacSelectOption("Purple", DemoStrings.T("紫色", "Purple")))
            .AddItem(new MacSelectOption("Pink", DemoStrings.T("粉色", "Pink")))
            .AddItem(new MacSelectOption("Red", DemoStrings.T("红色", "Red")))
            .AddItem(new MacSelectOption("Orange", DemoStrings.T("橙色", "Orange")))
            .AddItem(new MacSelectOption("Yellow", DemoStrings.T("黄色", "Yellow")))
            .AddItem(new MacSelectOption("Green", DemoStrings.T("绿色", "Green")))
            .AddItem(new MacSelectOption("Graphite", DemoStrings.T("石墨灰", "Graphite")));
        accentPicker.SelectedIndex = (int)ctx.Root.Theme.Accent;
        accentPicker.SelectionChanged += opt =>
        {
            if (ctx.IsSyncingTheme() || opt == null) return;
            if (Enum.TryParse<MacAccentColor>(opt.Value, ignoreCase: true, out MacAccentColor parsed))
                ctx.Root.Theme = ctx.Root.Theme.WithAccent(parsed);
        };

        var textRenderingSegment = new MacSegmentedControl(
            new[]
            {
                DemoStrings.T("自动", "Auto"),
                "ClearType",
                DemoStrings.T("网格", "Grid-Fit"),
                DemoStrings.T("柔和", "Smooth")
            })
        {
            SelectedIndex = MacTextMetrics.TextRenderingMode switch
            {
                MacTextRenderingMode.ClearTypeGridFit => 1,
                MacTextRenderingMode.AntiAliasGridFit => 2,
                MacTextRenderingMode.SmoothAntiAlias => 3,
                _ => 0
            }
        };
        textRenderingSegment.SnapAnimation();
        textRenderingSegment.SelectedIndexChanged += idx =>
        {
            if (syncingReset)
                return;

            MacTextRenderingMode mode = idx switch
            {
                1 => MacTextRenderingMode.ClearTypeGridFit,
                2 => MacTextRenderingMode.AntiAliasGridFit,
                3 => MacTextRenderingMode.SmoothAntiAlias,
                _ => MacTextRenderingMode.Auto
            };
            MacConfig.SetTextRenderingMode(mode);
            ctx.Root.InvalidateVisual();
        };

        var specs = new MacDescriptions(DemoStrings.T("当前环境", "Environment"), columns: 1, bordered: true)
            .AddItem(DemoStrings.T("运行版本", "Runtime"), ctx.RuntimeLabel)
            .AddItem(DemoStrings.T("渲染API", "Graphics API"), DemoChrome.ShortenBackend(ctx.BackendLabel))
            .AddItem(DemoStrings.T("高分屏模式", "HiDPI Mode"), DemoStrings.T("Per-Monitor V2 + 像素对齐", "Per-Monitor V2 + Pixel Snap"))
            .AddItem(DemoStrings.T("包含内容", "Included"), DemoStrings.T("14 个页面 · 125 个控件", "14 Pages · 125 Controls"))
            .AddItem(DemoStrings.T("内置图标库", "Icon Catalog"), DemoStrings.F("{0} 个矢量图标", "{0} Vector Icons", MacIconCatalog.All.Count))
            .AddItem(DemoStrings.T("界面语言", "Language"), DemoStrings.Get("app.langName"));

        drawerBody.AddRange(
            perfHeaderRow,
            perfModeLabel,
            perfModeSegment,
            perfModeSubtitle,
            frameRateLabel,
            frameRatePicker,
            frameRateHint,
            perfHudSwitch,
            new MacDivider(),
            minimizeHeaderRow,
            minimizeHint,
            minimizeEffectPicker,
            minimizeDurationReadout,
            minimizeDurationSlider,
            minimizeActionsRow,
            new MacDivider(),
            maximizeHeaderRow,
            maximizeHint,
            maximizeEffectPicker,
            maximizeDurationReadout,
            maximizeDurationSlider,
            maximizeActionsRow,
            new MacDivider(),
            transitionHeaderRow,
            transitionHint,
            pageTransitionPicker,
            transitionDurationReadout,
            transitionDurationSlider,
            themeTransitionSwitch,
            reduceMotionSwitch,
            new MacDivider(),
            new MacLabel(DemoStrings.T("界面语言", "Language"), MacTypographyRole.Headline),
            langSegment,
            new MacDivider(),
            new MacLabel(DemoStrings.T("外观风格", "Appearance"), MacTypographyRole.Headline),
            drawerGlassSwitch,
            drawerDarkSwitch,
            followSystemSwitch,
            new MacLabel(DemoStrings.T("强调色", "Accent Color"), MacTypographyRole.Caption1) { IsSecondary = true },
            accentPicker,
            new MacLabel(DemoStrings.T("窗口背景材质", "Window Backdrop"), MacTypographyRole.Caption1) { IsSecondary = true },
            backdropSegment,
            new MacLabel(DemoStrings.T("文字清晰度（HiDPI）", "Text Sharpness (HiDPI)"), MacTypographyRole.Caption1) { IsSecondary = true },
            textRenderingSegment,
            new MacDivider(),
            specs);

        var closeDrawerBtn = new MacPushButton(DemoStrings.T("完成", "Done"), MacButtonVariant.Primary, ControlSize.Regular);
        closeDrawerBtn.Clicked += () => ctx.InspectorDrawer.Close();
        var resetBtn = new MacPushButton(DemoStrings.T("恢复默认", "Reset"), MacButtonVariant.Secondary, ControlSize.Regular);
        resetBtn.Clicked += () =>
        {
            syncingReset = true;
            try
            {
                MacConfig.FollowSystemTheme = false;
                followSystemSwitch.IsOn = false;
                MacConfig.SetBackdrop(MacWindowBackdropType.None);
                ctx.Root.SetBackdrop(MacWindowBackdropType.None);
                backdropSegment.SelectedIndex = 0;

                ctx.Root.Theme = MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue);
                MacConfig.SetTextRenderingMode(MacTextRenderingMode.Auto);
                textRenderingSegment.SelectedIndex = 0;
                MacConfig.SetMinimizeEffect(MacWindowMinimizeEffect.None, 360);
                MacConfig.SetMaximizeEffect(MacWindowMaximizeEffect.SmoothMorph, 280);
                MacConfig.SetPageTransition(MacPageTransitionKind.SlideVertical, 0.28);
                SetEnableThemeTransition(ctx, true);
                MacConfig.ReduceMotion = false;
                MacConfig.SetPerformanceMode(MacPerformanceMode.Balanced);
                MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.AutoVSync, 0);
                ctx.SetPerformanceHudVisible(false, notifyToast: false);
                ctx.Root.TopMost = false;
                ctx.Root.WindowOpacity = 1f;
                ctx.Root.CanMinimize = true;
                ctx.Root.CanMaximize = true;
                if (ctx.Root.IsFullscreen)
                    ctx.Root.SetFullscreen(false);
                ctx.Root.InvalidateVisual();
            }
            finally
            {
                syncingReset = false;
            }

            ctx.ToastManager.Show(
                DemoStrings.T("已恢复默认外观与过渡动画设置。", "Restored default appearance and transition settings."),
                MacAlertSeverity.Info,
                2.4);
        };

        var drawerFooter = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.End,
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(resetBtn, closeDrawerBtn);

        ctx.InspectorDrawer.Content = drawerBody;
        ctx.InspectorDrawer.Footer = drawerFooter;
        ctx.SetInspectorDrawerDefaults(drawerBody, drawerFooter);

        ctx.RegisterThemeSync(theme =>
        {
            drawerGlassSwitch.IsOn = theme.IsLiquidGlass;
            drawerDarkSwitch.IsOn = theme.IsDark;
            accentPicker.SelectedIndex = (int)theme.Accent;
        });

        RegisterMinimizeEffectSync(ctx, (effect, durationMs) =>
        {
            if (syncingWindowEffects)
                return;

            syncingWindowEffects = true;
            try
            {
                int targetIndex = GetMinimizeEffectIndex(effect);
                if (minimizeEffectPicker.SelectedIndex != targetIndex)
                    minimizeEffectPicker.SelectedIndex = targetIndex;

                int clampedMs = MathHelper.Clamp(durationMs, 120, 800);
                minimizeDurationSlider.Value = clampedMs;
                minimizeDurationReadout.Text = DemoStrings.F("最小化时长：{0} 毫秒", "Minimize duration: {0} ms", clampedMs);
            }
            finally
            {
                syncingWindowEffects = false;
            }
        });

        RegisterMaximizeEffectSync(ctx, (effect, durationMs) =>
        {
            if (syncingWindowEffects)
                return;

            syncingWindowEffects = true;
            try
            {
                int targetIndex = GetMaximizeEffectIndex(effect);
                if (maximizeEffectPicker.SelectedIndex != targetIndex)
                    maximizeEffectPicker.SelectedIndex = targetIndex;

                int clampedMs = MathHelper.Clamp(durationMs, 120, 650);
                maximizeDurationSlider.Value = clampedMs;
                maximizeDurationReadout.Text = DemoStrings.F("全屏过渡时长：{0} 毫秒", "Maximize duration: {0} ms", clampedMs);
            }
            finally
            {
                syncingWindowEffects = false;
            }
        });

        RegisterTransitionSync(ctx, (kind, durationSeconds) =>
        {
            if (syncingTransitionControls)
                return;

            syncingTransitionControls = true;
            try
            {
                int targetIndex = GetTransitionIndex(kind);
                if (pageTransitionPicker.SelectedIndex != targetIndex)
                    pageTransitionPicker.SelectedIndex = targetIndex;

                int ms = MathHelper.Clamp((int)Math.Round(durationSeconds * 1000.0), 120, 650);
                transitionDurationSlider.Value = ms;
                transitionDurationReadout.Text = DemoStrings.F("过渡时长：{0} 毫秒", "Transition duration: {0} ms", ms);
            }
            finally
            {
                syncingTransitionControls = false;
            }
        });

        RegisterThemeTransitionSync(ctx, enabled =>
        {
            if (syncingTransitionControls)
                return;

            syncingTransitionControls = true;
            try
            {
                themeTransitionSwitch.IsOn = enabled;
            }
            finally
            {
                syncingTransitionControls = false;
            }
        });

        RegisterReduceMotionSync(ctx, reduceMotion =>
        {
            if (syncingTransitionControls)
                return;

            syncingTransitionControls = true;
            try
            {
                reduceMotionSwitch.IsOn = reduceMotion;
            }
            finally
            {
                syncingTransitionControls = false;
            }
        });

        RegisterPerformanceModeSync(ctx, mode =>
        {
            if (syncingPerformanceControls)
                return;

            syncingPerformanceControls = true;
            try
            {
                int targetIndex = PerformanceModeToSegmentIndex(mode);
                if (perfModeSegment.SelectedIndex != targetIndex)
                    perfModeSegment.SelectedIndex = targetIndex;
                perfModeSubtitle.Text = GetPerformanceModeDescription(mode);
            }
            finally
            {
                syncingPerformanceControls = false;
            }
        });

        RegisterFrameRatePolicySync(ctx, (mode, targetFps) =>
        {
            if (syncingPerformanceControls)
                return;

            syncingPerformanceControls = true;
            try
            {
                SelectFrameRateOption(frameRatePicker, mode, targetFps);
            }
            finally
            {
                syncingPerformanceControls = false;
            }
        });

        ctx.RegisterPerformanceHudSync(visible =>
        {
            if (syncingPerformanceControls)
                return;

            syncingPerformanceControls = true;
            try
            {
                if (perfHudSwitch.IsOn != visible)
                    perfHudSwitch.IsOn = visible;
            }
            finally
            {
                syncingPerformanceControls = false;
            }
        });
    }

    private static void ConfigureCommandPalette(DemoContext ctx)
    {
        string nav = DemoStrings.T("页面", "Pages");
        string labs = DemoStrings.T("实验功能", "Experimental");
        string appear = DemoStrings.T("外观与语言", "Appearance & Language");
        string overlays = DemoStrings.T("弹窗与提示", "Overlays");

        ctx.CommandPalette.SetItems(new[]
        {
            new MacCommandPaletteItem("lang-toggle", DemoStrings.T("切换界面语言（中文 ↔ English）", "Switch Language (English ↔ 中文)"), appear, "Ctrl+Shift+L", MacIconGlyph.Globe, () => ctx.ToggleLanguage()),
            new MacCommandPaletteItem("nav-overview", DemoStrings.T("前往 首页概览", "Go to Overview"), nav, "Ctrl+1", MacIconGlyph.Overview, () => ctx.NavigateToPage(PageOverview)),
            new MacCommandPaletteItem("nav-prostudio", DemoStrings.T("前往 进阶控件与实验功能", "Go to Pro & Experimental"), nav, "Ctrl+0", MacIconGlyph.Sparkles, () => ctx.NavigateToPage(PageProStudio)),
            new MacCommandPaletteItem("nav-buttons", DemoStrings.T("前往 按钮与开关", "Go to Buttons & Toggles"), nav, "Ctrl+2", MacIconGlyph.CheckCircle, () => ctx.NavigateToPage(PageButtons)),
            new MacCommandPaletteItem("nav-inputs", DemoStrings.T("前往 输入与表单", "Go to Inputs & Forms"), nav, "Ctrl+3", MacIconGlyph.Edit, () => ctx.NavigateToPage(PageInputs)),
            new MacCommandPaletteItem("nav-menus", DemoStrings.T("前往 菜单与弹窗", "Go to Menus & Popups"), nav, "Ctrl+4", MacIconGlyph.Command, () => ctx.NavigateToPage(PageMenus)),
            new MacCommandPaletteItem("nav-selectors", DemoStrings.T("前往 下拉与标签", "Go to Select & Tags"), nav, "Ctrl+5", MacIconGlyph.SlidersHorizontal, () => ctx.NavigateToPage(PageSelectors)),
            new MacCommandPaletteItem("nav-pickers", DemoStrings.T("前往 日期时间与取色", "Go to Date, Time & Color"), nav, "Ctrl+6", MacIconGlyph.Palette, () => ctx.NavigateToPage(PagePickers)),
            new MacCommandPaletteItem("nav-feedback", DemoStrings.T("前往 提示与通知", "Go to Alerts & Notices"), nav, "Ctrl+7", MacIconGlyph.Bell, () => ctx.NavigateToPage(PageFeedback)),
            new MacCommandPaletteItem("nav-navigation", DemoStrings.T("前往 导航与文档", "Go to Navigation & Docs"), nav, "Ctrl+8", MacIconGlyph.Compass, () => ctx.NavigateToPage(PageNavigation)),
            new MacCommandPaletteItem("nav-datagrid", DemoStrings.T("前往 表格与树列表", "Go to Tables & Trees"), nav, "Ctrl+9", MacIconGlyph.Table, () => ctx.NavigateToPage(PageDataGrid)),
            new MacCommandPaletteItem("nav-charts", DemoStrings.T("前往 数据图表", "Go to Charts"), nav, null, MacIconGlyph.BarChart2, () => ctx.NavigateToPage(PageCharts)),
            new MacCommandPaletteItem("nav-workspace", DemoStrings.T("前往 工作区与消息", "Go to Workspace & Chat"), nav, null, MacIconGlyph.FolderTree, () => ctx.NavigateToPage(PageWorkspace)),
            new MacCommandPaletteItem("nav-layouts", DemoStrings.T("前往 布局与窗口", "Go to Layouts & Window"), nav, null, MacIconGlyph.Columns, () => ctx.NavigateToPage(PageLayouts)),
            new MacCommandPaletteItem("nav-glass", DemoStrings.T("前往 液态玻璃效果", "Go to Liquid Glass"), nav, null, MacIconGlyph.Sparkles, () => ctx.NavigateToPage(PageGlass)),
            new MacCommandPaletteItem("v05-icons", DemoStrings.F("浏览 V0.5 内置 {0} 矢量图标库", "Browse V0.5 {0}-Icon Vector Gallery", MacIconCatalog.All.Count), labs, null, MacIconGlyph.LayoutGrid,
                () => ctx.NavigateToPage(PageProStudio)),
            new MacCommandPaletteItem("v05-topmost", DemoStrings.T("切换窗口置顶（Always On Top）", "Toggle Window Always On Top (TopMost)"), labs, null, MacIconGlyph.Pin,
                () =>
                {
                    bool next = !ctx.Root.TopMost;
                    ctx.Root.TopMost = next;
                    ctx.ToastManager.Show(
                        next
                            ? DemoStrings.T("窗口已设为置顶（Always On Top）。", "Window set to Always On Top.")
                            : DemoStrings.T("已取消窗口置顶。", "Window Always On Top disabled."),
                        MacAlertSeverity.Info,
                        2.0);
                }),
            new MacCommandPaletteItem("v05-fullscreen", DemoStrings.T("切换无边框显示器全屏（SetFullscreen）", "Toggle Borderless Monitor Fullscreen"), labs, null, MacIconGlyph.Maximize,
                () =>
                {
                    bool next = !ctx.Root.IsFullscreen;
                    ctx.Root.SetFullscreen(next);
                    ctx.ToastManager.Show(
                        ctx.Root.AttachedWindow is IAdvancedWindowCapability
                            ? (next
                                ? DemoStrings.T("已进入无边框全屏模式。", "Entered borderless fullscreen.")
                                : DemoStrings.T("已退出无边框全屏模式。", "Exited borderless fullscreen."))
                            : DemoStrings.T("全屏切换仅在桌面窗口模式下生效。", "Fullscreen requires an interactive desktop window."),
                        MacAlertSeverity.Info,
                        2.0);
                }),
            new MacCommandPaletteItem("exp-genie-toggle", DemoStrings.T("开启/关闭神奇最小化效果", "Toggle Genie Minimize Effect"), labs, "Ctrl+Alt+G", MacIconGlyph.Sparkles,
                () => MacConfig.SetMinimizeEffect(MacConfig.MinimizeEffect == MacWindowMinimizeEffect.Genie ? MacWindowMinimizeEffect.None : MacWindowMinimizeEffect.Genie)),
            new MacCommandPaletteItem("exp-genie-preview", DemoStrings.T("预览最小化动画", "Preview Minimize Animation"), labs, null, MacIconGlyph.Sparkles,
                () => PlayMinimizeEffectPreview(ctx)),
            new MacCommandPaletteItem("exp-maximize-preview", DemoStrings.T("预览全屏 / 最大化动画", "Preview Maximize Animation"), labs, null, MacIconGlyph.Sparkles,
                () => PlayMaximizeEffectPreview(ctx)),
            new MacCommandPaletteItem("exp-transitions", DemoStrings.T("打开过渡动画预览实验室", "Open Transition Animation Studio"), labs, null, MacIconGlyph.Sparkles,
                () => ctx.NavigateToPage(PageProStudio)),
            new MacCommandPaletteItem("exp-reduce-motion", DemoStrings.T("切换减弱动态效果", "Toggle Reduce Motion"), appear, null, MacIconGlyph.Sliders,
                () => MacConfig.ReduceMotion = !MacConfig.ReduceMotion),
            new MacCommandPaletteItem("theme-mode", DemoStrings.T("切换 浅色 / 深色模式", "Toggle Light / Dark Mode"), appear, "Ctrl+Shift+D", MacIconGlyph.Moon,
                () => ctx.Root.Theme = ctx.Root.Theme.WithMode(ctx.Root.Theme.IsDark ? MacThemeMode.Light : MacThemeMode.Dark)),
            new MacCommandPaletteItem("theme-style", DemoStrings.T("切换 经典 / 液态玻璃风格", "Toggle Classic / Liquid Glass"), appear, "Ctrl+Shift+G", MacIconGlyph.Sparkles,
                () => ctx.Root.Theme = ctx.Root.Theme.WithStyle(ctx.Root.Theme.IsLiquidGlass ? MacVisualStyle.Classic : MacVisualStyle.LiquidGlass)),
            new MacCommandPaletteItem("action-settings", DemoStrings.T("打开外观与设置", "Open Appearance & Settings"), overlays, "Ctrl+,", MacIconGlyph.Settings,
                () => ctx.OpenDrawer()),
            new MacCommandPaletteItem("perf-hud-toggle", DemoStrings.T("开启/关闭实时性能监控浮窗", "Toggle Performance HUD Overlay"), labs, null, MacIconGlyph.Gauge,
                () => ctx.SetPerformanceHudVisible(!ctx.IsPerformanceHudVisible, notifyToast: true)),
            new MacCommandPaletteItem("perf-mode-high", DemoStrings.T("性能模式：极致画质", "Performance Mode: High Quality"), labs, null, MacIconGlyph.Sparkles,
                () => MacConfig.PerformanceMode = MacPerformanceMode.HighQuality),
            new MacCommandPaletteItem("perf-mode-balanced", DemoStrings.T("性能模式：智能均衡", "Performance Mode: Balanced"), labs, null, MacIconGlyph.Sparkles,
                () => MacConfig.PerformanceMode = MacPerformanceMode.Balanced),
            new MacCommandPaletteItem("perf-mode-power", DemoStrings.T("性能模式：极致省电", "Performance Mode: Power Saver"), labs, null, MacIconGlyph.Sparkles,
                () => MacConfig.PerformanceMode = MacPerformanceMode.PowerSaver),
            new MacCommandPaletteItem("perf-fps-unlimited", DemoStrings.T("切换动画帧率无上限（关闭 VSync）", "Toggle Unlimited Frame Rate (VSync Off)"), labs, null, MacIconGlyph.Sparkles,
                () => MacConfig.UnlockFrameRate = !MacConfig.UnlockFrameRate),
            new MacCommandPaletteItem("action-toast", DemoStrings.T("显示一条轻提示", "Show a Toast Message"), overlays, null, MacIconGlyph.Check,
                () => ctx.ToastManager.Success(DemoStrings.T("已通过 Ctrl+K 快捷搜索执行操作！", "Action triggered from Ctrl+K Quick Search!"))),
            new MacCommandPaletteItem("action-notify", DemoStrings.T("发送一条通知横幅", "Send a Notification Banner"), overlays, null, MacIconGlyph.Bell,
                () => ctx.NotificationCenter.Show(
                    DemoStrings.T("快捷搜索已触发", "Quick Search Action"),
                    DemoStrings.T("这是通过 Ctrl+K 触发的右上角通知横幅。", "Notification banner opened via Ctrl+K."),
                    MacAlertSeverity.Info)),
            new MacCommandPaletteItem("action-alert", DemoStrings.T("打开提示对话框", "Show Alert Dialog"), overlays, null, MacIconGlyph.Info,
                () => ctx.ShowDemoAlert()),
            new MacCommandPaletteItem("action-sheet", DemoStrings.T("打开窗口设置弹窗", "Open Window Settings Sheet"), overlays, null, MacIconGlyph.Layers,
                () => ctx.ShowDemoSheet())
        });
    }

    public static void UpdateBackendSubtitle(MacWindowRoot root, string backendDescription)
    {
        if (root == null)
            return;

        string runtimeLabel = GetFriendlyRuntimeLabel();
        root.ActiveBackendLabel = backendDescription;
        root.TitleBar.Subtitle = $"{runtimeLabel}  ·  {backendDescription}";
    }

    public static void SnapAllAnimations(MacWindowRoot root)
    {
        if (root == null)
            return;

        root.SnapTransitions();
        root.PopupLayer.SnapAnimations();

        var elements = new List<MacElement>(root.WalkVisualTree());
        for (int i = 0; i < elements.Count; i++)
        {
            MacElement el = elements[i];
            if (el is MacTransitionContentControl transitionHost)
                transitionHost.SnapTransition();
            else if (el is MacTabView tabView)
                tabView.SnapAnimation();
            else if (el is MacSwitch sw)
                sw.SnapAnimation();
            else if (el is MacSegmentedControl seg)
                seg.SnapAnimation();
            else if (el is MacDisclosureButton disc)
                disc.SnapAnimation();
            else if (el is MacExpander exp)
                exp.SnapAnimation();
            else if (el is MacCollapse col)
                col.SnapAnimations();
            else if (el is MacCarousel car)
                car.SnapAnimation();
            else if (el is MacPipsPager pips)
                pips.SnapAnimation();
            else if (el is MacSplitView splitView)
            {
                splitView.SetLeadingCollapsed(splitView.IsLeadingCollapsed, animate: false);
                splitView.SetMiddleCollapsed(splitView.IsMiddleCollapsed, animate: false);
            }
        }
    }

    public static string NormalizePageId(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return PageOverview;

        string key = raw!.Trim().ToLowerInvariant();
        return key switch
        {
            "overview" or "home" => PageOverview,
            "buttons" or "toggles" => PageButtons,
            "inputs" or "forms" or "search" => PageInputs,
            "menus" or "popovers" or "popup" or "spotlight" or "dialogs" or "sheets" => PageMenus,
            "selectors" or "dropdowns" or "tags" or "transfer" => PageSelectors,
            "pickers" or "date" or "time" or "color" or "calendar" => PagePickers,
            "feedback" or "avatars" or "overlays" or "indicators" or "sliders" or "progress" => PageFeedback,
            "navigation" or "steps" or "carousel" or "markdown" or "docs" => PageNavigation,
            "datagrid" or "data" or "grid" or "table" or "tree" or "trees" or "lists" or "virtual" => PageDataGrid,
            "charts" or "chart" or "health" or "analytics" => PageCharts,
            "workspace" or "xcode" or "dock" or "finder" or "chat" or "imessage" => PageWorkspace,
            "layouts" or "layout" or "chrome" or "tabs" or "split" or "viewbox" => PageLayouts,
            "glass" or "liquidglass" or "tahoe" or "display" => PageGlass,
            "prostudio" or "pro" or "labs" or "experimental" or "genie" or "transitions" or "animation" or "settings" or "code" or "svg" or "icons" or "dragdrop" or "clipboard" or "form" or "screen" or "v05" => PageProStudio,
            _ => PageOverview
        };
    }

    private static MacThemeMode DetectSystemThemeModeSafe(MacThemeMode fallback)
    {
        try
        {
            if (PlatformInfo.IsWindows)
                return Win32SystemThemeProvider.DetectCurrentSystemThemeMode();

            if (PlatformInfo.IsLinux)
            {
                using var provider = new LinuxSystemThemeProvider();
                return provider.DetectSystemThemeMode();
            }
        }
        catch
        {
            // Keep current appearance safely in restricted or headless environments.
        }

        return fallback;
    }

    public static string GetFriendlyRuntimeLabel()
    {
#if NET11_0_OR_GREATER
        return ".NET 11.0";
#elif NET10_0_OR_GREATER
        return ".NET 10.0";
#elif NET9_0_OR_GREATER
        return ".NET 9.0";
#elif NET8_0_OR_GREATER
        return ".NET 8.0";
#else
        return ".NET Framework 4.8";
#endif
    }

    private sealed class AccentPaletteFooter : MacElement
    {
        private static readonly MacAccentColor[] Palette =
        {
            MacAccentColor.Blue,
            MacAccentColor.Purple,
            MacAccentColor.Pink,
            MacAccentColor.Red,
            MacAccentColor.Orange,
            MacAccentColor.Yellow,
            MacAccentColor.Green,
            MacAccentColor.Graphite
        };

        private const float DotSize = 16f;
        private const float DotSpacing = 7f;
        private const float LabelHeight = 15f;

        private MacAccentColor _selectedAccent;
        private int _hoveredIndex = -1;

        public event Action<MacAccentColor>? AccentSelected;

        public AccentPaletteFooter(MacAccentColor initialAccent)
        {
            _selectedAccent = initialAccent;
            Padding = new MacThickness(6f, 6f, 6f, 2f);
            Cursor = MacCursorType.Arrow;
        }

        public MacAccentColor SelectedAccent
        {
            get => _selectedAccent;
            set
            {
                if (_selectedAccent == value) return;
                _selectedAccent = value;
                InvalidateVisual();
            }
        }

        private MacRect GetDotRect(int index)
        {
            MacRect inner = Bounds.Deflate(Padding);
            float totalW = Palette.Length * DotSize + (Palette.Length - 1) * DotSpacing;
            float startX = inner.X + Math.Max(0f, (inner.Width - totalW) * 0.5f);
            float y = inner.Y + LabelHeight + 5f;
            return new MacRect(startX + index * (DotSize + DotSpacing), y, DotSize, DotSize);
        }

        private int HitTestDot(MacPoint pt)
        {
            for (int i = 0; i < Palette.Length; i++)
            {
                if (GetDotRect(i).Inflate(2.5f, 2.5f).Contains(pt))
                    return i;
            }
            return -1;
        }

        public override void OnPointerMoved(MacPointerEventArgs e)
        {
            int idx = HitTestDot(e.Position);
            Cursor = idx >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
            if (_hoveredIndex != idx)
            {
                _hoveredIndex = idx;
                InvalidateVisual();
            }
        }

        public override void OnPointerExited(MacPointerEventArgs e)
        {
            _hoveredIndex = -1;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left)
                return;

            int idx = HitTestDot(e.Position);
            if (idx >= 0)
            {
                _selectedAccent = Palette[idx];
                e.Handled = true;
                InvalidateVisual();
                AccentSelected?.Invoke(_selectedAccent);
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float w = float.IsInfinity(availableSize.Width) ? 200f : availableSize.Width;
            return new MacSize(w, Padding.Vertical + LabelHeight + 5f + DotSize + 2f);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            MacTheme theme = EffectiveTheme;
            MacRect inner = Bounds.Deflate(Padding);

            canvas.DrawLine(
                new MacPoint(Bounds.Left + 4f, Bounds.Top + 0.5f),
                new MacPoint(Bounds.Right - 4f, Bounds.Top + 0.5f),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: false);

            MacTextStyle captionStyle = theme.Typography.GetStyle(
                MacTypographyRole.Caption2,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 10f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText(
                DemoStrings.Get("theme.accentColor"),
                new MacRect(inner.X + 2f, inner.Y, inner.Width - 4f, LabelHeight),
                captionStyle);

            for (int i = 0; i < Palette.Length; i++)
            {
                MacAccentColor accent = Palette[i];
                MacColor color = MacSystemColors.GetAccent(accent).Resolve(theme.IsDark);
                MacRect dot = GetDotRect(i);
                bool selected = accent == _selectedAccent;
                bool hovered = i == _hoveredIndex;

                if (hovered && !selected)
                {
                    canvas.DrawEllipse(
                        dot.Inflate(2f, 2f),
                        new MacSolidBrush(color.WithOpacity(0.24)));
                }

                canvas.DrawEllipse(
                    dot,
                    new MacSolidBrush(ApplyElementOpacity(color)),
                    stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.32 : 0.16)),
                    strokeWidth: 0.75f);

                if (selected)
                {
                    MacRect innerRing = dot.Deflate(3.5f);
                    canvas.DrawEllipse(
                        innerRing,
                        new MacSolidBrush(MacColor.White.WithOpacity(0.95)));
                }
            }
        }
    }

    private sealed class TransitionOverlayHost : MacElement
    {
        private const float HudInset = 16f;
        private readonly MacDrawer _drawer;
        private readonly MacPerformanceHudOverlay _performanceHud;

        public TransitionOverlayHost(
            MacFeedbackHost feedbackHost,
            MacTourOverlay tourOverlay,
            MacPerformanceHudOverlay performanceHud)
        {
            _drawer = feedbackHost.Drawer;
            _performanceHud = performanceHud;

            AddChild(feedbackHost);
            AddChild(tourOverlay);
            AddChild(performanceHud);

            _drawer.OpenChanged += _ => InvalidateArrange();
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float w = float.IsInfinity(availableSize.Width) ? 980f : availableSize.Width;
            float h = float.IsInfinity(availableSize.Height) ? 740f : availableSize.Height;
            var full = new MacSize(w, h);

            for (int i = 0; i < Children.Count; i++)
            {
                if (Children[i].IsVisible)
                    Children[i].Measure(full);
            }

            return full;
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            for (int i = 0; i < Children.Count; i++)
            {
                MacElement child = Children[i];
                if (!child.IsVisible)
                    continue;

                if (ReferenceEquals(child, _performanceHud))
                {
                    float hudW = Math.Min(
                        _performanceHud.DesiredSize.Width > 0f ? _performanceHud.DesiredSize.Width : MacPerformanceHudOverlay.DefaultWidth,
                        Math.Max(0f, bounds.Width - HudInset * 2f));
                    float hudH = Math.Min(
                        _performanceHud.DesiredSize.Height > 0f ? _performanceHud.DesiredSize.Height : MacPerformanceHudOverlay.DefaultHeight,
                        Math.Max(0f, bounds.Height - HudInset * 2f));

                    float rightInset = HudInset;
                    if (_drawer.IsOpen &&
                        _drawer.Placement == MacDrawerPlacement.Right &&
                        bounds.Width > _drawer.DrawerSize + hudW + HudInset * 3f)
                    {
                        rightInset += _drawer.DrawerSize;
                    }

                    float hudX = Math.Max(bounds.X + HudInset, bounds.Right - hudW - rightInset);
                    float hudY = Math.Max(bounds.Y + HudInset, bounds.Bottom - hudH - HudInset);
                    _performanceHud.Arrange(new MacRect(hudX, hudY, hudW, hudH));
                }
                else
                {
                    child.Arrange(bounds);
                }
            }
        }
    }

    private sealed class TransitionSyncHub
    {
        private readonly List<Action<MacPageTransitionKind, double>> _transitionCallbacks = new();
        private readonly List<Action<bool>> _reduceMotionCallbacks = new();
        private readonly List<Action<bool>> _themeTransitionCallbacks = new();
        private readonly List<Action<MacWindowMinimizeEffect, int>> _minimizeEffectCallbacks = new();
        private readonly List<Action<MacWindowMaximizeEffect, int>> _maximizeEffectCallbacks = new();
        private readonly List<Action<MacPerformanceMode>> _performanceModeCallbacks = new();
        private readonly List<Action<MacFrameRateLimitMode, int>> _frameRatePolicyCallbacks = new();

        public MacTransitionContentControl? PageTransitionHost { get; set; }
        public Action<string>? LanguageChangedHandler { get; set; }

        public void NotifyLanguageChanged(string languageCode) =>
            LanguageChangedHandler?.Invoke(languageCode);

        public void RegisterTransitionSync(Action<MacPageTransitionKind, double> callback)
        {
            if (callback != null)
                _transitionCallbacks.Add(callback);
        }

        public void RegisterReduceMotionSync(Action<bool> callback)
        {
            if (callback != null)
                _reduceMotionCallbacks.Add(callback);
        }

        public void RegisterThemeTransitionSync(Action<bool> callback)
        {
            if (callback != null)
                _themeTransitionCallbacks.Add(callback);
        }

        public void RegisterMinimizeEffectSync(Action<MacWindowMinimizeEffect, int> callback)
        {
            if (callback != null)
                _minimizeEffectCallbacks.Add(callback);
        }

        public void RegisterMaximizeEffectSync(Action<MacWindowMaximizeEffect, int> callback)
        {
            if (callback != null)
                _maximizeEffectCallbacks.Add(callback);
        }

        public void RegisterPerformanceModeSync(Action<MacPerformanceMode> callback)
        {
            if (callback != null)
                _performanceModeCallbacks.Add(callback);
        }

        public void RegisterFrameRatePolicySync(Action<MacFrameRateLimitMode, int> callback)
        {
            if (callback != null)
                _frameRatePolicyCallbacks.Add(callback);
        }

        public void ClearCallbacks()
        {
            _transitionCallbacks.Clear();
            _reduceMotionCallbacks.Clear();
            _themeTransitionCallbacks.Clear();
            _minimizeEffectCallbacks.Clear();
            _maximizeEffectCallbacks.Clear();
            _performanceModeCallbacks.Clear();
            _frameRatePolicyCallbacks.Clear();
        }

        public void NotifyTransitionChanged(MacPageTransitionKind kind, double durationSeconds)
        {
            for (int i = 0; i < _transitionCallbacks.Count; i++)
                _transitionCallbacks[i](kind, durationSeconds);
        }

        public void NotifyReduceMotionChanged(bool reduceMotion)
        {
            for (int i = 0; i < _reduceMotionCallbacks.Count; i++)
                _reduceMotionCallbacks[i](reduceMotion);
        }

        public void NotifyThemeTransitionChanged(bool enabled)
        {
            for (int i = 0; i < _themeTransitionCallbacks.Count; i++)
                _themeTransitionCallbacks[i](enabled);
        }

        public void NotifyMinimizeEffectChanged(MacWindowMinimizeEffect effect, int durationMs)
        {
            for (int i = 0; i < _minimizeEffectCallbacks.Count; i++)
                _minimizeEffectCallbacks[i](effect, durationMs);
        }

        public void NotifyMaximizeEffectChanged(MacWindowMaximizeEffect effect, int durationMs)
        {
            for (int i = 0; i < _maximizeEffectCallbacks.Count; i++)
                _maximizeEffectCallbacks[i](effect, durationMs);
        }

        public void NotifyPerformanceModeChanged(MacPerformanceMode mode)
        {
            for (int i = 0; i < _performanceModeCallbacks.Count; i++)
                _performanceModeCallbacks[i](mode);
        }

        public void NotifyFrameRatePolicyChanged(MacFrameRateLimitMode mode, int targetFps)
        {
            for (int i = 0; i < _frameRatePolicyCallbacks.Count; i++)
                _frameRatePolicyCallbacks[i](mode, targetFps);
        }
    }
}
