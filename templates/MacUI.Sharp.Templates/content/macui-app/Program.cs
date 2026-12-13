using System;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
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
    private static void Main()
    {
        const string initialLanguage = "zh-CN";
        MacConfig.Language = initialLanguage;

        string activePage = PageOverview;

        MacApp.Create()
            .UseTitle("MacUIApp", T("跨平台桌面应用", "Cross-Platform Desktop App"))
            .UseSize(1020, 680, minWidth: 720, minHeight: 480)
            .UseHighDpi(true)
            .UseTextRendering(MacTextRenderingMode.Auto)
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseLanguage(initialLanguage)
            .UseSidebar(root =>
            {
                var sidebar = new MacSidebar();
                PopulateSidebar(sidebar, activePage);

                sidebar.SelectionChanged += item =>
                {
                    if (_isRefreshing)
                        return;

                    activePage = item.Id;
                    RefreshShell(root, sidebar, activePage);
                };

                MacConfig.LanguageChanged += _ => RefreshShell(root, sidebar, activePage);
                return sidebar;
            })
            .UseContent(root => BuildPageContent(root, activePage))
            .Run();
    }

    private static string T(string zh, string en) => MacLocalization.Current.Pick(zh, en);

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

    private static void RefreshShell(MacWindowRoot root, MacSidebar sidebar, string activePage)
    {
        if (_isRefreshing)
            return;

        _isRefreshing = true;
        try
        {
            root.TitleBar.Subtitle = T("跨平台桌面应用", "Cross-Platform Desktop App");
            PopulateSidebar(sidebar, activePage);

            if (root.Content is MacFeedbackHost feedbackHost)
                feedbackHost.Content = BuildPageContent(root, activePage);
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
                "基于 SkiaSharp 的跨平台仿 macOS 桌面应用模板，已启用 Per-Monitor V2 高分屏、ClearType 清晰文字与中英文热切换。",
                "Cross-platform macOS-style desktop starter powered by SkiaSharp with Per-Monitor V2 HiDPI, ClearType text rendering, and live bilingual localization."),
            MacTypographyRole.Body)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var nameField = new MacTextField(T("输入你的名字...", "Enter your name..."))
        {
            Text = "MacUIApp"
        };

        var greetBtn = new MacPushButton(T("发送问候", "Say Hello"), MacButtonVariant.Primary)
        {
            Icon = MacIconGlyph.Sparkles
        };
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
        };
        notifyBtn.Clicked += () =>
            MacNotification.Info(
                T("运行环境", "Runtime Info"),
                T($"当前渲染后端：{root.ActiveBackendLabel}", $"Active renderer: {root.ActiveBackendLabel}"));

        var dialogBtn = new MacPushButton(T("关于弹窗", "About Modal"), MacButtonVariant.Secondary)
        {
            Icon = MacIconGlyph.Info
        };
        dialogBtn.Clicked += () =>
            MacModal.Info(
                "MacUIApp",
                T(
                    "面向 Windows (Win32) 与 Linux (X11/Wayland) 的现代 C# 桌面界面框架。",
                    "Modern C# desktop UI framework targeting Windows (Win32) and Linux (X11/Wayland)."));

        var actionRow = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(greetBtn, notifyBtn, dialogBtn);

        var quickStartCard = new MacCard(
            T("快速交互示例", "Quick Interactive Demo"),
            T("体验输入框、消息提示与通知中心", "Try inputs, toast messages, and notification banners"))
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
            T("外观、主题与高分屏设置", "Appearance, Theme & HiDPI"),
            MacTypographyRole.Title1);

        var darkSwitch = new MacSwitch(MacConfig.IsDark, T("深色模式 (Dark Mode)", "Dark Mode"));
        darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

        var styleControl = new MacSegmentedControl(
            T("经典 Sequoia", "Classic Sequoia"),
            T("液态玻璃 Liquid Glass", "Liquid Glass"))
        {
            SelectedIndex = MacConfig.IsLiquidGlass ? 1 : 0
        };
        styleControl.SelectedIndexChanged += index =>
            MacConfig.SetVisualStyle(index == 1 ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);

        var langBtn = new MacPushButton(
            T("切换为 English", "Switch to 简体中文"),
            MacButtonVariant.Secondary)
        {
            Icon = MacIconGlyph.Settings
        };
        langBtn.Clicked += () => MacConfig.ToggleLanguage();

        var themeCard = new MacCard(
            T("实时外观切换", "Live Appearance Controls"),
            T("所有更改自动同步到当前窗口", "Changes synchronize across all open windows automatically"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 14f)
                .AddRange(darkSwitch, styleControl, langBtn)
        };

        return new MacStackPanel(MacOrientation.Vertical, 16f)
            .AddRange(heading, themeCard)
            .WithPadding(24f);
    }
}
