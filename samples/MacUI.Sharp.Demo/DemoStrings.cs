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
            ["page.prostudio"] = "进阶控件与实验",
            ["perf.sectionTitle"] = "性能与帧率",
            ["perf.sectionBadge"] = "0% 待机",
            ["perf.modeLabel"] = "性能模式",
            ["perf.mode.highQuality"] = "极致画质",
            ["perf.mode.balanced"] = "智能均衡",
            ["perf.mode.powerSaver"] = "极致省电",
            ["perf.mode.highQualityDesc"] = "全分辨率液态玻璃模糊与精细阴影，60 FPS 指示器，96 MB GPU 缓存。",
            ["perf.mode.balancedDesc"] = "半分辨率缓存模糊与阴影贴图缓存，交互满刷，30 FPS 指示器，48 MB 缓存。",
            ["perf.mode.powerSaverDesc"] = "轻量半透明磨砂（跳过多遍模糊）与快速阴影，20 FPS 指示器，24 MB 缓存。",
            ["perf.fpsLabel"] = "动画帧率上限",
            ["perf.fps.auto"] = "自动 (跟随显示器 VSync)",
            ["perf.fps.unlimited"] = "解锁无上限 (关闭 VSync)",
            ["perf.fpsHint"] = "静止画面始终以 0 FPS 休眠，解锁帧率仅在动画或滚动期间生效。",
            ["perf.hudToggle"] = "实时性能监控浮窗",
            ["perf.hud.title"] = "性能监控"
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
            ["page.prostudio"] = "Pro & Experimental",
            ["perf.sectionTitle"] = "Performance & Frame Rate",
            ["perf.sectionBadge"] = "0% Idle",
            ["perf.modeLabel"] = "Performance Mode",
            ["perf.mode.highQuality"] = "High Quality",
            ["perf.mode.balanced"] = "Balanced",
            ["perf.mode.powerSaver"] = "Power Saver",
            ["perf.mode.highQualityDesc"] = "Full-res Liquid Glass blur & crisp shadows, 60 FPS indicators, 96 MB GPU cache.",
            ["perf.mode.balancedDesc"] = "Half-res cached blur & shadow cache, native interactive refresh, 30 FPS indicators, 48 MB cache.",
            ["perf.mode.powerSaverDesc"] = "Lightweight vibrancy frost (skips multi-pass blur), fast shadows, 20 FPS indicators, 24 MB cache.",
            ["perf.fpsLabel"] = "Animation Frame Rate",
            ["perf.fps.auto"] = "Auto (Display VSync)",
            ["perf.fps.unlimited"] = "Unlimited (VSync Off)",
            ["perf.fpsHint"] = "Idle screens always sleep at 0 FPS regardless of FPS unlock.",
            ["perf.hudToggle"] = "Performance HUD Overlay",
            ["perf.hud.title"] = "PERF HUD"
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
