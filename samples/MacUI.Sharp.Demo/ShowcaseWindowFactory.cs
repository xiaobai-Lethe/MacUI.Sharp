using MacUI.Sharp.Abstractions;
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

        // --- Live Global Overlay Layering ---
        var scrollViewer = new MacScrollViewer();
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

        var pages = new Dictionary<string, MacElement>(StringComparer.OrdinalIgnoreCase);
        bool syncingThemeControls = false;
        string currentPageId = NormalizePageId(initialPage);
        DemoContext? contextRef = null;

        void ShowPage(string pageId)
        {
            string normalized = NormalizePageId(pageId);
            currentPageId = normalized;
            if (!pages.TryGetValue(normalized, out MacElement? page))
                page = pages[PageOverview];

            scrollViewer.Content = page;
            scrollViewer.ScrollTo(0f);
            root.InvalidateMeasure();
            root.InvalidateVisual();
        }

        void NavigateToPage(string pageId)
        {
            string normalized = NormalizePageId(pageId);
            currentPageId = normalized;
            if (!sidebar.Select(normalized))
                ShowPage(normalized);
        }

        void BuildAllPages(DemoContext ctx)
        {
            ctx.ClearThemeSync();
            ctx.ClearExperimentalSync();
            ConfigureInspectorDrawer(ctx);
            ConfigureCommandPalette(ctx);

            pages[PageOverview] = OverviewPage.Build(ctx);
            pages[PageButtons] = ButtonsPage.Build(ctx);
            pages[PageInputs] = InputsPage.Build(ctx);
            pages[PageMenus] = MenusPage.Build(ctx);
            pages[PageSelectors] = SelectorsPage.Build(ctx);
            pages[PagePickers] = PickersPage.Build(ctx);
            pages[PageFeedback] = FeedbackPage.Build(ctx);
            pages[PageNavigation] = NavigationPage.Build(ctx);
            pages[PageDataGrid] = DataGridPage.Build(ctx);
            pages[PageCharts] = ChartsPage.Build(ctx);
            pages[PageWorkspace] = WorkspacePage.Build(ctx);
            pages[PageLayouts] = LayoutsPage.Build(ctx);
            pages[PageGlass] = GlassAndDisplayPage.Build(ctx);
            pages[PageProStudio] = ProStudioPage.Build(ctx);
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
            PopulateSidebarItems();
            sidebar.Select(activePage);
            accentFooter.InvalidateVisual();

            if (contextRef != null)
            {
                contextRef.RefreshTrayLocalization();
                BuildAllPages(contextRef);
                ShowPage(activePage);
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

        sidebar.SelectionChanged += item => ShowPage(item.Id);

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

        // Mount full-bleed overlay host as root.Content so Toast, NotificationCenter, Drawer & Tour work live
        var overlayHost = new DemoOverlayHost(
            scrollViewer,
            inspectorDrawer,
            notificationCenter,
            toastManager,
            tourOverlay);

        string startPage = NormalizePageId(initialPage);
        sidebar.Select(startPage);
        ShowPage(startPage);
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
            ctx.Root.InvalidateVisual();
            ctx.ToastManager.Show(
                DemoStrings.T("已恢复默认外观（浅色 · 液态玻璃 · 蓝色 · 清晰文字）。", "Restored defaults (Light · Liquid Glass · Blue · ClearType)."),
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
        foreach (MacElement el in root.WalkVisualTree())
        {
            if (el is MacSwitch sw)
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
            "prostudio" or "pro" or "labs" or "experimental" or "genie" or "settings" or "code" or "svg" => PageProStudio,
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
}
