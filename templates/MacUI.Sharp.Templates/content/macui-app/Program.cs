using System;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUIApp;

internal static class Program
{
    private const string PageOverview = "overview";
    private const string PageAppearance = "appearance";
    private static bool _isRefreshing;

    [STAThread]
    private static void Main(string[] args)
    {
        const string initialLanguage = "zh-CN";
        MacConfig.Language = initialLanguage;

        string activePage = PageOverview;
        var pageHost = new MacTransitionContentControl
        {
            FollowGlobalConfig = true,
            Transition = MacPageTransitionKind.SlideVertical,
            DurationSeconds = 0.24
        };

        MacDesktopApp.Create()
            .UseDevTools(MacKey.F12)
            .UseTitle("MacUIApp", T("跨平台桌面应用", "Cross-Platform Desktop App"))
            .UseSize(1020, 680, minWidth: 720, minHeight: 480)
            .UseHighDpi(true)
            .UseTextRendering(MacTextRenderingMode.Auto)
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseLanguage(initialLanguage)
            .UseSidebar(root =>
            {
                var sidebar = new MacSidebar()
                    .WithAutomationId("shell.sidebar");
                PopulateSidebar(sidebar, activePage);

                sidebar.SelectionChanged += item =>
                {
                    if (_isRefreshing || string.Equals(activePage, item.Id, StringComparison.Ordinal))
                        return;

                    MacTransitionDirection direction = GetPageIndex(item.Id) >= GetPageIndex(activePage)
                        ? MacTransitionDirection.Forward
                        : MacTransitionDirection.Backward;
                    activePage = item.Id;
                    NavigatePage(root, pageHost, activePage, direction);
                };

                Action<string> onLanguageChanged = _ =>
                    RefreshLocalizedShell(root, sidebar, pageHost, activePage);

                MacConfig.LanguageChanged += onLanguageChanged;

                Action? onDetached = null;
                onDetached = () =>
                {
                    MacConfig.LanguageChanged -= onLanguageChanged;
                    root.DetachedFromVisualTree -= onDetached;
                };
                root.DetachedFromVisualTree += onDetached;

                return sidebar;
            })
            .UseContent(root =>
            {
                pageHost.TransitionTo(
                    BuildPageContent(root, activePage),
                    overrideTransition: MacPageTransitionKind.None);
                return pageHost;
            })
            .Run();
    }

    private static string T(string zh, string en) => MacLocalization.Current.Pick(zh, en);

    private static int GetPageIndex(string pageId) =>
        string.Equals(pageId, PageAppearance, StringComparison.Ordinal) ? 1 : 0;

    private static void PopulateSidebar(MacSidebar sidebar, string selectedId)
    {
        sidebar.ClearItems();
        sidebar
            .AddItem(new MacSidebarItem(
                PageOverview,
                T("概览", "Overview"),
                MacIconGlyph.Overview,
                Section: T("导航", "Navigation")))
            .AddItem(new MacSidebarItem(
                PageAppearance,
                T("外观与清晰度", "Appearance"),
                MacIconGlyph.Palette,
                Section: T("导航", "Navigation")));

        sidebar.SelectedId = selectedId;
    }

    private static void NavigatePage(
        MacWindowRoot root,
        MacTransitionContentControl pageHost,
        string activePage,
        MacTransitionDirection direction,
        MacPageTransitionKind? overrideTransition = null)
    {
        pageHost.TransitionTo(
            BuildPageContent(root, activePage),
            direction,
            overrideTransition: overrideTransition);
    }

    private static void RefreshLocalizedShell(
        MacWindowRoot root,
        MacSidebar sidebar,
        MacTransitionContentControl pageHost,
        string activePage)
    {
        if (_isRefreshing)
            return;

        _isRefreshing = true;
        try
        {
            root.TitleBar.Subtitle = T("跨平台桌面应用", "Cross-Platform Desktop App");
            PopulateSidebar(sidebar, activePage);
            NavigatePage(
                root,
                pageHost,
                activePage,
                MacTransitionDirection.Auto,
                overrideTransition: MacPageTransitionKind.CrossFade);
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private static MacElement BuildPageContent(MacWindowRoot root, string activePage)
    {
        MacElement body = string.Equals(activePage, PageAppearance, StringComparison.Ordinal)
            ? BuildAppearancePage()
            : BuildOverviewPage(root);

        return new MacScrollViewer
        {
            Content = body
        };
    }

    private static MacElement BuildOverviewPage(MacWindowRoot root)
    {
        var heading = new MacLabel(
            T("欢迎使用 MacUI.Sharp", "Welcome to MacUI.Sharp"),
            MacTypographyRole.LargeTitle);

        var lead = new MacLabel(
            T(
                "基于 SkiaSharp 渲染API 的跨平台桌面应用模板，内置高分屏清晰文字、流畅页面过渡、中英文热切换与 F12 开发者工具。",
                "A clean cross-platform desktop starter powered by the SkiaSharp graphics API, with crisp HiDPI text, smooth page transitions, live bilingual switching, and built-in F12 DevTools."),
            MacTypographyRole.Body)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var nameField = new MacTextField(T("输入你的名字...", "Enter your name..."))
        {
            Text = "MacUIApp"
        }
            .WithAutomationId("overview.name-field")
            .WithTooltip(T("输入名字后按 Enter 即可发送问候", "Type your name and press Enter to say hello"));

        var greetBtn = new MacPushButton(T("发送问候", "Say Hello"), MacButtonVariant.Primary)
        {
            Icon = MacIconGlyph.Sparkles
        }
            .WithAutomationId("overview.greet-button")
            .WithTooltip(T("弹出问候提示（按 F12 可随时打开开发者工具）", "Show a friendly greeting toast (press F12 anytime to toggle DevTools)"));
        greetBtn.Clicked += () =>
        {
            string name = string.IsNullOrWhiteSpace(nameField.Text)
                ? T("朋友", "Friend")
                : nameField.Text.Trim();
            MacMessage.Success(T($"你好，{name}！欢迎来到 MacUI.Sharp。", $"Hello, {name}! Welcome to MacUI.Sharp."));
        };
        nameField.Submitted += _ => greetBtn.Click();

        var notifyBtn = new MacPushButton(T("通知横幅", "Notification"), MacButtonVariant.Secondary)
        {
            Icon = MacIconGlyph.Bell
        }
            .WithAutomationId("overview.notify-button")
            .WithTooltip(T("查看当前正在使用的渲染API 信息", "Display a banner with the active graphics API"));
        notifyBtn.Clicked += () =>
            MacNotification.Info(
                T("运行环境", "Runtime Info"),
                T($"当前渲染API：{root.ActiveBackendLabel}", $"Active graphics API: {root.ActiveBackendLabel}"));

        var dialogBtn = new MacPushButton(T("关于弹窗", "About"), MacButtonVariant.Secondary)
        {
            Icon = MacIconGlyph.Info
        }
            .WithAutomationId("overview.about-button")
            .WithTooltip(T("打开应用简介弹窗", "Open the application overview dialog"));
        dialogBtn.Clicked += () =>
            MacModal.Info(
                "MacUIApp",
                T(
                    "面向 Windows (Win32) 与 Linux (X11 / Wayland) 的现代 C# 桌面界面框架，支持 .NET 4.8 与 .NET 8–11（NativeAOT / 裁剪就绪），按 F12 可随时打开内置开发者工具。",
                    "A modern C# desktop UI framework targeting Windows (Win32) and Linux (X11 / Wayland), supporting .NET 4.8 and .NET 8–11 (NativeAOT & trimming ready). Press F12 anytime to open built-in DevTools."));

        var actionRow = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(greetBtn, notifyBtn, dialogBtn);

        var quickStartCard = new MacCard(
            T("快速体验", "Quick Start"),
            T("试试输入框、悬停提示、通知横幅与 F12 开发者工具", "Try the text field, hover tooltips, notifications, and F12 DevTools"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                .AddRange(nameField, actionRow)
        };

        return new MacStackPanel(MacOrientation.Vertical, 16f)
            .AddRange(heading, lead, quickStartCard)
            .WithPadding(24f);
    }

    private static MacElement BuildAppearancePage()
    {
        var heading = new MacLabel(
            T("外观与偏好", "Appearance & Preferences"),
            MacTypographyRole.Title1);

        var darkSwitch = new MacSwitch(MacConfig.IsDark, T("深色模式", "Dark Mode"))
            .WithAutomationId("appearance.dark-mode-switch")
            .WithTooltip(T("在浅色与深色主题之间即时切换", "Switch instantly between light and dark themes"));
        darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

        var styleControl = new MacSegmentedControl(
            T("经典 Sequoia", "Classic Sequoia"),
            T("液态玻璃 Liquid Glass", "Liquid Glass"))
        {
            SelectedIndex = MacConfig.IsLiquidGlass ? 1 : 0
        }
            .WithAutomationId("appearance.visual-style-segmented")
            .WithTooltip(T("在经典 macOS 与液态玻璃外观风格之间切换", "Choose between classic macOS and Liquid Glass visual styles"));
        styleControl.SelectedIndexChanged += index =>
            MacConfig.SetVisualStyle(index == 1 ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);

        var langBtn = new MacPushButton(
            T("切换为 English", "Switch to 简体中文"),
            MacButtonVariant.Secondary)
        {
            Icon = MacIconGlyph.Settings
        }
            .WithAutomationId("appearance.language-button")
            .WithTooltip(T("无需重启，即时切换界面语言", "Switch UI language live without restarting"));
        langBtn.Clicked += () => MacConfig.ToggleLanguage();

        var themeCard = new MacCard(
            T("实时外观切换", "Live Appearance"),
            T("所有设置会即时应用并同步到当前所有窗口", "Changes apply immediately across all open windows"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 14f)
                .AddRange(darkSwitch, styleControl, langBtn)
        };

        return new MacStackPanel(MacOrientation.Vertical, 16f)
            .AddRange(heading, themeCard)
            .WithPadding(24f);
    }
}
