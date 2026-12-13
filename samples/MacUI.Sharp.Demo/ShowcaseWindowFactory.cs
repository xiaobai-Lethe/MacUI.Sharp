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

    internal static int GetTransitionIndex(MacPageTransitionKind kind)
    {
        for (int i = 0; i < AllPageTransitions.Count; i++)
        {
            if (AllPageTransitions[i] == kind)
                return i;
        }
        return 0;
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

    internal static MacTransitionContentControl? GetPageTransitionHost(DemoContext ctx) =>
        GetOrCreateTransitionHub(ctx).PageTransitionHost;

    internal static void RegisterTransitionSync(DemoContext ctx, Action<MacPageTransitionKind, double> callback) =>
        GetOrCreateTransitionHub(ctx).RegisterTransitionSync(callback);

    internal static void RegisterReduceMotionSync(DemoContext ctx, Action<bool> callback) =>
        GetOrCreateTransitionHub(ctx).RegisterReduceMotionSync(callback);

    internal static void RegisterThemeTransitionSync(DemoContext ctx, Action<bool> callback) =>
        GetOrCreateTransitionHub(ctx).RegisterThemeTransitionSync(callback);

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
        }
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
        string? initialLanguage = null) =>
        CreateWithContext(
            initialMode,
            initialStyle,
            initialAccent,
            initialPage,
            backendLabel,
            initialLanguage).Root;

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
        string? initialLanguage = null)
    {
        DemoStrings.EnsureInitialized();
        if (!string.IsNullOrWhiteSpace(initialLanguage))
            DemoStrings.CurrentLanguage = initialLanguage!;

        MacTheme initialTheme = MacTheme.Create(initialMode, initialStyle, initialAccent);
        var root = new MacWindowRoot(initialTheme);
        root.SetWindowIcon(DemoChrome.GetBrandWindowIcon());

        string runtimeLabel = GetFriendlyRuntimeLabel();
        string effectiveBackend = string.IsNullOrWhiteSpace(backendLabel) ? "Skia GPU / Software" : backendLabel!;
        root.ActiveBackendLabel = effectiveBackend;

        // --- Unified macOS TitleBar with Live 中/EN Switcher ---
        root.TitleBar.Title = DemoStrings.Get("app.title");
        root.TitleBar.Subtitle = $"{runtimeLabel}  ·  {effectiveBackend}";

        var spotlightButton = new MacPushButton("⌘K", initialStyle == MacVisualStyle.LiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary, ControlSize.Small)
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
                .AddItem(new MacSidebarItem(PageProStudio, DemoStrings.Get("page.prostudio"), MacIconGlyph.Sparkles, Badge: "NEW", Section: sStudio))
                .AddItem(new MacSidebarItem(PageButtons, DemoStrings.Get("page.buttons"), MacIconGlyph.Check, Section: sControls))
                .AddItem(new MacSidebarItem(PageInputs, DemoStrings.Get("page.inputs"), MacIconGlyph.Search, Section: sControls))
                .AddItem(new MacSidebarItem(PageMenus, DemoStrings.Get("page.menus"), MacIconGlyph.Settings, Badge: "⌘K", Section: sControls))
                .AddItem(new MacSidebarItem(PageSelectors, DemoStrings.Get("page.selectors"), MacIconGlyph.Sliders, Section: sControls))
                .AddItem(new MacSidebarItem(PagePickers, DemoStrings.Get("page.pickers"), MacIconGlyph.Palette, Section: sControls))
                .AddItem(new MacSidebarItem(PageFeedback, DemoStrings.Get("page.feedback"), MacIconGlyph.Bell, Section: sControls))
                .AddItem(new MacSidebarItem(PageNavigation, DemoStrings.Get("page.navigation"), MacIconGlyph.Info, Section: sData))
                .AddItem(new MacSidebarItem(PageDataGrid, DemoStrings.Get("page.datagrid"), MacIconGlyph.Layers, Badge: "1M", Section: sData))
                .AddItem(new MacSidebarItem(PageCharts, DemoStrings.Get("page.charts"), MacIconGlyph.Sliders, Section: sData))
                .AddItem(new MacSidebarItem(PageWorkspace, DemoStrings.Get("page.workspace"), MacIconGlyph.Folder, Section: sData))
                .AddItem(new MacSidebarItem(PageLayouts, DemoStrings.Get("page.layouts"), MacIconGlyph.Layers, Badge: "11", Section: sSurfaces))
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
        var scrollViewer = new MacScrollViewer();
        var pageTransitionHost = new MacTransitionContentControl
        {
            FollowGlobalConfig = true,
            Transition = MacPageTransitionKind.SlideVertical,
            DurationSeconds = 0.28
        };
        var toastManager = new MacToastManager();
        var notificationCenter = new MacNotificationCenter();
        var inspectorDrawer = new MacDrawer(
            DemoStrings.T("外观与设置", "Appearance & Settings"),
            DemoStrings.T("窗口动画、界面风格与语言设置", "Window animations, theme & language"),
            MacDrawerPlacement.Right);
        var tourOverlay = new MacTourOverlay();
        var commandPalette = new MacCommandPalette
        {
            Placeholder = DemoStrings.Get("app.spotlightPlaceholder")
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
            ClearTransitionSync(ctx);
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

        void RefreshChromeForLanguage()
        {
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

        void ToggleLanguage()
        {
            MacLocalization.Current.ToggleChineseEnglish();
            RefreshChromeForLanguage();
            toastManager.Show(
                DemoStrings.T("已切换为简体中文", "Switched language to English"),
                MacAlertSeverity.Info,
                2.2);
        }

        var context = new DemoContext(
            root,
            scrollViewer,
            toastManager,
            notificationCenter,
            inspectorDrawer,
            tourOverlay,
            commandPalette,
            runtimeLabel,
            effectiveBackend,
            NavigateToPage,
            ToggleLanguage,
            () => syncingThemeControls);
        contextRef = context;
        GetOrCreateTransitionHub(context).PageTransitionHost = pageTransitionHost;

        spotlightButton.Clicked += () => context.OpenCommandPalette();
        langToggleButton.Clicked += ToggleLanguage;
        settingsButton.Clicked += () => context.OpenDrawer();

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

        // Mount full-bleed overlay host as root.Content so animated page transitions + Toast, NotificationCenter, Drawer & Tour work live
        var overlayHost = new TransitionOverlayHost(
            pageTransitionHost,
            inspectorDrawer,
            notificationCenter,
            toastManager,
            tourOverlay);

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

        return (root, context);
    }

    private static void ConfigureInspectorDrawer(DemoContext ctx)
    {
        ctx.InspectorDrawer.Title = DemoStrings.T("外观与设置", "Appearance & Settings");
        ctx.InspectorDrawer.Subtitle = DemoStrings.T("窗口动画、界面风格与语言设置", "Window animations, theme & language");

        var drawerBody = new MacStackPanel(MacOrientation.Vertical, 12f);

        // --- Section 1: Experimental Features (Genie / Scale Minimize Effect) ---
        var experimentalHeaderRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.T("窗口最小化动画", "Window Minimize Effect"), MacTypographyRole.Headline),
            new MacTag(DemoStrings.T("实验功能", "Experimental"), MacTagColor.Purple, icon: MacIconGlyph.Sparkles));

        var experimentalHint = new MacLabel(
            DemoStrings.T(
                "开启后，点击左上角黄色最小化按钮或从任务栏还原窗口时，就能看到类似 macOS 的柔和曲线收起与展开动画。",
                "When enabled, minimizing or restoring the window plays a smooth curved macOS-style Genie animation."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var genieSwitch = new MacSwitch(
            ctx.MinimizeEffect == MacWindowMinimizeEffect.Genie,
            DemoStrings.T("开启神奇效果", "Enable Genie Effect"));
        genieSwitch.SnapAnimation();
        genieSwitch.Toggled += isOn =>
        {
            ctx.SetMinimizeEffect(isOn ? MacWindowMinimizeEffect.Genie : MacWindowMinimizeEffect.None);
        };

        var effectSegment = new MacSegmentedControl(
            DemoStrings.T("关闭", "Off"),
            DemoStrings.T("神奇效果", "Genie"),
            DemoStrings.T("缩放效果", "Scale"))
        {
            SelectedIndex = MathHelper.Clamp((int)ctx.MinimizeEffect, 0, 2)
        };
        effectSegment.SnapAnimation();
        effectSegment.SelectedIndexChanged += idx =>
        {
            ctx.SetMinimizeEffect((MacWindowMinimizeEffect)MathHelper.Clamp(idx, 0, 2));
        };

        var durationReadout = new MacLabel(
            DemoStrings.F("动画时长：{0} 毫秒", "Duration: {0} ms", ctx.MinimizeEffectDurationMs),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        var durationSlider = new MacSlider(200d, 650d, MathHelper.Clamp(ctx.MinimizeEffectDurationMs, 200, 650))
        {
            ShowTicks = true,
            TickCount = 5
        };
        durationSlider.ValueChanged += val =>
        {
            int ms = (int)Math.Round(val);
            durationReadout.Text = DemoStrings.F("动画时长：{0} 毫秒", "Duration: {0} ms", ms);
            ctx.SetMinimizeEffectDuration(ms);
        };

        var previewGenieBtn = new MacPushButton(
            DemoStrings.T("预览动画", "Preview Effect"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Sparkles
        };
        previewGenieBtn.Clicked += () => ctx.PlayMinimizeEffectPreview();

        var openLabsPageBtn = new MacPushButton(
            DemoStrings.T("更多实验功能", "More Experimental"),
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

        var experimentalActionsRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(previewGenieBtn, openLabsPageBtn);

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
                DemoStrings.T("清晰 (ClearType)", "ClearType"),
                DemoStrings.T("网格抗锯齿", "Grid-Fit"),
                DemoStrings.T("柔和抗锯齿", "Smooth")
            })
        {
            SelectedIndex = MacTextMetrics.TextRenderingMode switch
            {
                MacTextRenderingMode.AntiAliasGridFit => 1,
                MacTextRenderingMode.SmoothAntiAlias => 2,
                _ => 0
            }
        };
        textRenderingSegment.SnapAnimation();
        textRenderingSegment.SelectedIndexChanged += idx =>
        {
            MacTextRenderingMode mode = idx switch
            {
                1 => MacTextRenderingMode.AntiAliasGridFit,
                2 => MacTextRenderingMode.SmoothAntiAlias,
                _ => MacTextRenderingMode.ClearTypeGridFit
            };
            MacConfig.SetTextRenderingMode(mode);
            ctx.Root.InvalidateVisual();
        };

        var specs = new MacDescriptions(DemoStrings.T("当前环境", "Environment"), columns: 1, bordered: true)
            .AddItem(DemoStrings.T("运行版本", "Runtime"), ctx.RuntimeLabel)
            .AddItem(DemoStrings.T("图形渲染", "Graphics"), DemoChrome.ShortenBackend(ctx.BackendLabel))
            .AddItem(DemoStrings.T("高分屏模式", "HiDPI Mode"), DemoStrings.T("Per-Monitor V2 + 像素对齐", "Per-Monitor V2 + Pixel Snap"))
            .AddItem(DemoStrings.T("包含内容", "Included"), DemoStrings.T("14 个页面 · 125 个控件", "14 Pages · 125 Controls"))
            .AddItem(DemoStrings.T("界面语言", "Language"), DemoStrings.Get("app.langName"));

        drawerBody.AddRange(
            experimentalHeaderRow,
            experimentalHint,
            genieSwitch,
            effectSegment,
            durationReadout,
            durationSlider,
            experimentalActionsRow,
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
            MacConfig.FollowSystemTheme = false;
            followSystemSwitch.IsOn = false;
            MacConfig.SetBackdrop(MacWindowBackdropType.None);
            ctx.Root.SetBackdrop(MacWindowBackdropType.None);
            backdropSegment.SelectedIndex = 0;

            ctx.Root.Theme = MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue);
            MacConfig.SetTextRenderingMode(MacTextRenderingMode.Auto);
            textRenderingSegment.SelectedIndex = 0;
            MacConfig.SetPageTransition(MacPageTransitionKind.SlideVertical, 0.28);
            SetEnableThemeTransition(ctx, true);
            MacConfig.ReduceMotion = false;
            ctx.Root.InvalidateVisual();
            ctx.ToastManager.Show(
                DemoStrings.T("已恢复默认外观与过渡动画设置。", "Restored default appearance and transition settings."),
                MacAlertSeverity.Info,
                2.4);
        };

        ctx.InspectorDrawer.Content = drawerBody;
        ctx.InspectorDrawer.Footer = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.End,
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(resetBtn, closeDrawerBtn);

        ctx.RegisterThemeSync(theme =>
        {
            drawerGlassSwitch.IsOn = theme.IsLiquidGlass;
            drawerDarkSwitch.IsOn = theme.IsDark;
            accentPicker.SelectedIndex = (int)theme.Accent;
        });

        ctx.RegisterExperimentalSync((effect, durationMs, _) =>
        {
            genieSwitch.IsOn = effect == MacWindowMinimizeEffect.Genie;
            effectSegment.SelectedIndex = MathHelper.Clamp((int)effect, 0, 2);
            durationSlider.Value = MathHelper.Clamp(durationMs, 200, 650);
            durationReadout.Text = DemoStrings.F("动画时长：{0} 毫秒", "Duration: {0} ms", durationMs);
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
    }

    private static void ConfigureCommandPalette(DemoContext ctx)
    {
        string nav = DemoStrings.T("页面", "Pages");
        string labs = DemoStrings.T("实验功能", "Experimental");
        string appear = DemoStrings.T("外观与语言", "Appearance & Language");
        string overlays = DemoStrings.T("弹窗与提示", "Overlays");

        ctx.CommandPalette.SetItems(new[]
        {
            new MacCommandPaletteItem("lang-toggle", DemoStrings.T("切换界面语言（中文 ↔ English）", "Switch Language (English ↔ 中文)"), appear, "⌘L", MacIconGlyph.Palette, () => ctx.ToggleLanguage()),
            new MacCommandPaletteItem("nav-overview", DemoStrings.T("前往 首页概览", "Go to Overview"), nav, "⌘1", MacIconGlyph.Overview, () => ctx.NavigateToPage(PageOverview)),
            new MacCommandPaletteItem("nav-prostudio", DemoStrings.T("前往 进阶控件与实验功能", "Go to Pro & Experimental"), nav, "⌘0", MacIconGlyph.Sparkles, () => ctx.NavigateToPage(PageProStudio)),
            new MacCommandPaletteItem("nav-buttons", DemoStrings.T("前往 按钮与开关", "Go to Buttons & Toggles"), nav, "⌘2", MacIconGlyph.Check, () => ctx.NavigateToPage(PageButtons)),
            new MacCommandPaletteItem("nav-inputs", DemoStrings.T("前往 输入与表单", "Go to Inputs & Forms"), nav, "⌘3", MacIconGlyph.Search, () => ctx.NavigateToPage(PageInputs)),
            new MacCommandPaletteItem("nav-menus", DemoStrings.T("前往 菜单与弹窗", "Go to Menus & Popups"), nav, "⌘4", MacIconGlyph.Settings, () => ctx.NavigateToPage(PageMenus)),
            new MacCommandPaletteItem("nav-selectors", DemoStrings.T("前往 下拉与标签", "Go to Select & Tags"), nav, "⌘5", MacIconGlyph.Sliders, () => ctx.NavigateToPage(PageSelectors)),
            new MacCommandPaletteItem("nav-pickers", DemoStrings.T("前往 日期时间与取色", "Go to Date, Time & Color"), nav, "⌘6", MacIconGlyph.Palette, () => ctx.NavigateToPage(PagePickers)),
            new MacCommandPaletteItem("nav-feedback", DemoStrings.T("前往 提示与通知", "Go to Alerts & Notices"), nav, "⌘7", MacIconGlyph.Bell, () => ctx.NavigateToPage(PageFeedback)),
            new MacCommandPaletteItem("nav-navigation", DemoStrings.T("前往 导航与文档", "Go to Navigation & Docs"), nav, "⌘8", MacIconGlyph.Info, () => ctx.NavigateToPage(PageNavigation)),
            new MacCommandPaletteItem("nav-datagrid", DemoStrings.T("前往 表格与树列表", "Go to Tables & Trees"), nav, "⌘9", MacIconGlyph.Layers, () => ctx.NavigateToPage(PageDataGrid)),
            new MacCommandPaletteItem("nav-charts", DemoStrings.T("前往 数据图表", "Go to Charts"), nav, null, MacIconGlyph.Sliders, () => ctx.NavigateToPage(PageCharts)),
            new MacCommandPaletteItem("nav-workspace", DemoStrings.T("前往 工作区与消息", "Go to Workspace & Chat"), nav, null, MacIconGlyph.Folder, () => ctx.NavigateToPage(PageWorkspace)),
            new MacCommandPaletteItem("nav-layouts", DemoStrings.T("前往 布局与窗口", "Go to Layouts & Window"), nav, null, MacIconGlyph.Layers, () => ctx.NavigateToPage(PageLayouts)),
            new MacCommandPaletteItem("nav-glass", DemoStrings.T("前往 液态玻璃效果", "Go to Liquid Glass"), nav, null, MacIconGlyph.Sparkles, () => ctx.NavigateToPage(PageGlass)),
            new MacCommandPaletteItem("exp-genie-toggle", DemoStrings.T("开启/关闭神奇最小化效果", "Toggle Genie Minimize Effect"), labs, "⌥⌘G", MacIconGlyph.Sparkles,
                () => ctx.SetMinimizeEffect(ctx.MinimizeEffect == MacWindowMinimizeEffect.Genie ? MacWindowMinimizeEffect.None : MacWindowMinimizeEffect.Genie)),
            new MacCommandPaletteItem("exp-genie-preview", DemoStrings.T("预览神奇最小化动画", "Preview Genie Animation"), labs, null, MacIconGlyph.Sparkles,
                () => ctx.PlayMinimizeEffectPreview()),
            new MacCommandPaletteItem("exp-transitions", DemoStrings.T("打开过渡动画预览实验室", "Open Transition Animation Studio"), labs, null, MacIconGlyph.Sparkles,
                () => ctx.NavigateToPage(PageProStudio)),
            new MacCommandPaletteItem("exp-reduce-motion", DemoStrings.T("切换减弱动态效果", "Toggle Reduce Motion"), appear, null, MacIconGlyph.Sliders,
                () => MacConfig.ReduceMotion = !MacConfig.ReduceMotion),
            new MacCommandPaletteItem("theme-mode", DemoStrings.T("切换 浅色 / 深色模式", "Toggle Light / Dark Mode"), appear, "⌘D", MacIconGlyph.Moon,
                () => ctx.Root.Theme = ctx.Root.Theme.WithMode(ctx.Root.Theme.IsDark ? MacThemeMode.Light : MacThemeMode.Dark)),
            new MacCommandPaletteItem("theme-style", DemoStrings.T("切换 经典 / 液态玻璃风格", "Toggle Classic / Liquid Glass"), appear, "⌘G", MacIconGlyph.Sparkles,
                () => ctx.Root.Theme = ctx.Root.Theme.WithStyle(ctx.Root.Theme.IsLiquidGlass ? MacVisualStyle.Classic : MacVisualStyle.LiquidGlass)),
            new MacCommandPaletteItem("action-settings", DemoStrings.T("打开外观与设置", "Open Appearance & Settings"), overlays, "⌘,", MacIconGlyph.Settings,
                () => ctx.OpenDrawer()),
            new MacCommandPaletteItem("action-toast", DemoStrings.T("显示一条轻提示", "Show a Toast Message"), overlays, null, MacIconGlyph.Check,
                () => ctx.ToastManager.Success(DemoStrings.T("已通过 ⌘K 快捷搜索执行操作！", "Action triggered from ⌘K Quick Search!"))),
            new MacCommandPaletteItem("action-notify", DemoStrings.T("发送一条通知横幅", "Send a Notification Banner"), overlays, null, MacIconGlyph.Bell,
                () => ctx.NotificationCenter.Show(
                    DemoStrings.T("快捷搜索已触发", "Quick Search Action"),
                    DemoStrings.T("这是通过 ⌘K 触发的右上角通知横幅。", "Notification banner opened via ⌘K."),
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
            "prostudio" or "pro" or "labs" or "experimental" or "genie" or "transitions" or "animation" or "settings" or "code" or "svg" => PageProStudio,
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
        public TransitionOverlayHost(
            MacTransitionContentControl pageHost,
            MacDrawer drawer,
            MacNotificationCenter notificationCenter,
            MacToastManager toastManager,
            MacTourOverlay tourOverlay)
        {
            AddChild(pageHost);
            AddChild(drawer);
            AddChild(notificationCenter);
            AddChild(toastManager);
            AddChild(tourOverlay);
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
                if (Children[i].IsVisible)
                    Children[i].Arrange(bounds);
            }
        }
    }

    private sealed class TransitionSyncHub
    {
        private readonly List<Action<MacPageTransitionKind, double>> _transitionCallbacks = new();
        private readonly List<Action<bool>> _reduceMotionCallbacks = new();
        private readonly List<Action<bool>> _themeTransitionCallbacks = new();

        public MacTransitionContentControl? PageTransitionHost { get; set; }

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

        public void ClearCallbacks()
        {
            _transitionCallbacks.Clear();
            _reduceMotionCallbacks.Clear();
            _themeTransitionCallbacks.Clear();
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
    }
}
