using System.Globalization;
using MacUI.Sharp.Localization;

namespace MacUI.Sharp.Demo;

/// <summary>
/// Centralized bilingual (Simplified Chinese / English) localization helper for MacUI.Sharp Studio Demo,
/// backed directly by <see cref="MacLocalization.Current"/> so language changes propagate live across
/// all 14 showcase pages, titlebar controls, sidebar sections, Spotlight commands, and modal overlays.
/// </summary>
public static class DemoStrings
{
    private static bool _initialized;

    public static bool IsChinese => MacLocalization.Current.IsChinese;

    public static string CurrentLanguage
    {
        get => MacLocalization.Current.CurrentLanguage;
        set => MacLocalization.Current.CurrentLanguage = value;
    }

    public static void EnsureInitialized()
    {
        if (_initialized)
            return;

        _initialized = true;

        MacLocalization.Current.RegisterDictionary(MacLocalization.ChineseSimplified, new Dictionary<string, string>
        {
            ["app.title"] = "MacUI.Sharp 拟真工作台",
            ["app.title.short"] = "MacUI.Sharp Studio",
            ["app.langButton"] = "EN",
            ["app.langName"] = "简体中文",
            ["app.settingsButton"] = "设置",
            ["app.searchPlaceholder"] = "搜索页面或控件...",
            ["app.spotlightPlaceholder"] = "搜索全部 14 个页面、125 个控件或执行工作台指令...",
            ["section.studio"] = "工作台",
            ["section.controls"] = "基础控件",
            ["section.data"] = "数据与应用",
            ["section.surfaces"] = "布局与材质",
            ["page.overview"] = "总览首页",
            ["page.buttons"] = "按钮与开关",
            ["page.inputs"] = "文本与表单输入",
            ["page.menus"] = "菜单与聚光灯",
            ["page.selectors"] = "选择器与标签",
            ["page.pickers"] = "日期时间与取色",
            ["page.feedback"] = "反馈与浮层通知",
            ["page.navigation"] = "导航步骤与文档",
            ["page.datagrid"] = "虚拟表格与树视图",
            ["page.charts"] = "健康原生图表",
            ["page.workspace"] = "Xcode 与信息工作区",
            ["page.layouts"] = "布局与窗口外观",
            ["page.glass"] = "液态玻璃实验室",
            ["page.prostudio"] = "专业与实验功能"
        });

        MacLocalization.Current.RegisterDictionary(MacLocalization.English, new Dictionary<string, string>
        {
            ["app.title"] = "MacUI.Sharp Studio",
            ["app.title.short"] = "MacUI.Sharp Studio",
            ["app.langButton"] = "中文",
            ["app.langName"] = "English",
            ["app.settingsButton"] = "Settings",
            ["app.searchPlaceholder"] = "Jump to page...",
            ["app.spotlightPlaceholder"] = "Jump to any of 14 pages, 125 controls, or run a command...",
            ["section.studio"] = "STUDIO",
            ["section.controls"] = "CONTROLS",
            ["section.data"] = "DATA & APPS",
            ["section.surfaces"] = "LAYOUT & SURFACES",
            ["page.overview"] = "Overview",
            ["page.buttons"] = "Buttons & Toggles",
            ["page.inputs"] = "Inputs & Forms",
            ["page.menus"] = "Menus & Spotlight",
            ["page.selectors"] = "Selectors & Tags",
            ["page.pickers"] = "Date, Time & Color",
            ["page.feedback"] = "Feedback & Overlays",
            ["page.navigation"] = "Navigation & Docs",
            ["page.datagrid"] = "DataGrid & Trees",
            ["page.charts"] = "Health Charts",
            ["page.workspace"] = "Xcode & Messages",
            ["page.layouts"] = "Layouts & Chrome",
            ["page.glass"] = "Liquid Glass Lab",
            ["page.prostudio"] = "Pro & Labs"
        });
    }

    public static string Get(string key, string? fallback = null)
    {
        EnsureInitialized();
        return MacLocalization.Current.Get(key, fallback);
    }

    /// <summary>
    /// Selects localized text inline: returns <paramref name="zh"/> in Simplified Chinese mode
    /// and <paramref name="en"/> in English mode.
    /// </summary>
    public static string T(string zh, string en) => MacLocalization.Current.Pick(zh, en);

    /// <summary>
    /// Formats a localized template cleanly with invariant culture.
    /// </summary>
    public static string F(string zhFormat, string enFormat, params object[] args)
    {
        string template = T(zhFormat, enFormat);
        return args == null || args.Length == 0
            ? template
            : string.Format(CultureInfo.InvariantCulture, template, args);
    }
}
