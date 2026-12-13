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
            ["app.title"] = "MacUI.Sharp 示例",
            ["app.title.short"] = "MacUI.Sharp 示例",
            ["app.langButton"] = "EN",
            ["app.langName"] = "简体中文",
            ["app.settingsButton"] = "设置",
            ["app.searchPlaceholder"] = "搜索页面或控件...",
            ["app.spotlightPlaceholder"] = "搜索 14 个页面、控件或常用操作...",
            ["section.studio"] = "示例",
            ["section.controls"] = "基础控件",
            ["section.data"] = "数据与应用",
            ["section.surfaces"] = "布局与外观",
            ["page.overview"] = "首页概览",
            ["page.buttons"] = "按钮与开关",
            ["page.inputs"] = "输入与表单",
            ["page.menus"] = "菜单与弹窗",
            ["page.selectors"] = "下拉与标签",
            ["page.pickers"] = "日期时间与取色",
            ["page.feedback"] = "提示与通知",
            ["page.navigation"] = "导航与文档",
            ["page.datagrid"] = "表格与树列表",
            ["page.charts"] = "数据图表",
            ["page.workspace"] = "工作区与消息",
            ["page.layouts"] = "布局与窗口",
            ["page.glass"] = "液态玻璃效果",
            ["page.prostudio"] = "进阶控件与实验"
        });

        MacLocalization.Current.RegisterDictionary(MacLocalization.English, new Dictionary<string, string>
        {
            ["app.title"] = "MacUI.Sharp Demo",
            ["app.title.short"] = "MacUI.Sharp Demo",
            ["app.langButton"] = "中文",
            ["app.langName"] = "English",
            ["app.settingsButton"] = "Settings",
            ["app.searchPlaceholder"] = "Search pages...",
            ["app.spotlightPlaceholder"] = "Search 14 pages, controls, or quick actions...",
            ["section.studio"] = "DEMO",
            ["section.controls"] = "CONTROLS",
            ["section.data"] = "DATA & APPS",
            ["section.surfaces"] = "LAYOUT & STYLE",
            ["page.overview"] = "Overview",
            ["page.buttons"] = "Buttons & Toggles",
            ["page.inputs"] = "Inputs & Forms",
            ["page.menus"] = "Menus & Popups",
            ["page.selectors"] = "Select & Tags",
            ["page.pickers"] = "Date, Time & Color",
            ["page.feedback"] = "Alerts & Notices",
            ["page.navigation"] = "Navigation & Docs",
            ["page.datagrid"] = "Tables & Trees",
            ["page.charts"] = "Charts",
            ["page.workspace"] = "Workspace & Chat",
            ["page.layouts"] = "Layouts & Window",
            ["page.glass"] = "Liquid Glass",
            ["page.prostudio"] = "Pro & Experimental"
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
