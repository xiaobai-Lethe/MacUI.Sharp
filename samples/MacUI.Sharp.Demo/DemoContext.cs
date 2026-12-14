using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;

namespace MacUI.Sharp.Demo;

/// <summary>
/// Shared live window services, global overlays, and navigation callbacks passed to every
/// MacUI.Sharp Studio showcase page.
/// </summary>
public sealed class DemoContext
{
    private readonly List<Action<MacTheme>> _themeSyncCallbacks = new();
    private readonly List<Action<MacWindowMinimizeEffect, int, bool>> _experimentalSyncCallbacks = new();
    private readonly List<Action<bool>> _performanceHudSyncCallbacks = new();

    private IPlatformWindow? _boundWindow;
    private MacScrollViewer? _activeScrollViewer;
    private MacElement? _defaultInspectorContent;
    private MacElement? _defaultInspectorFooter;
    private MacTrayIcon? _trayIcon;
    private MacWindowMinimizeEffect _minimizeEffect = MacWindowMinimizeEffect.None;
    private int _minimizeEffectDurationMs = 360;
    private bool _isTrayIconVisible;
    private bool _syncingExperimental;
    private bool _syncingPerformanceHud;
    private bool _isPerformanceHudVisible;

    public DemoContext(
        MacWindowRoot root,
        MacScrollViewer? scrollViewer,
        MacToastManager toastManager,
        MacNotificationCenter notificationCenter,
        MacDrawer inspectorDrawer,
        MacTourOverlay tourOverlay,
        MacCommandPalette commandPalette,
        string runtimeLabel,
        string backendLabel,
        Action<string> navigateToPage,
        Action toggleLanguage,
        Func<bool> isSyncingTheme,
        MacPerformanceHudOverlay? performanceHud = null,
        MacFeedbackHost? feedbackHost = null)
    {
        Root = root;
        _activeScrollViewer = scrollViewer;
        ToastManager = toastManager;
        NotificationCenter = notificationCenter;
        InspectorDrawer = inspectorDrawer;
        TourOverlay = tourOverlay;
        CommandPalette = commandPalette;
        PerformanceHud = performanceHud;
        FeedbackHost = feedbackHost;
        _isPerformanceHudVisible = performanceHud?.IsVisible ?? false;
        RuntimeLabel = runtimeLabel;
        BackendLabel = backendLabel;
        NavigateToPage = navigateToPage;
        ToggleLanguage = toggleLanguage;
        IsSyncingTheme = isSyncingTheme;
    }

    public MacWindowRoot Root { get; }
    public MacScrollViewer? ScrollViewer => _activeScrollViewer;
    public MacToastManager ToastManager { get; }
    public MacNotificationCenter NotificationCenter { get; }
    public MacDrawer InspectorDrawer { get; }
    public MacTourOverlay TourOverlay { get; }
    public MacCommandPalette CommandPalette { get; }
    public MacPerformanceHudOverlay? PerformanceHud { get; }
    public MacFeedbackHost? FeedbackHost { get; }
    public string RuntimeLabel { get; }
    public string BackendLabel { get; }
    public Action<string> NavigateToPage { get; }
    public Action ToggleLanguage { get; }
    public Func<bool> IsSyncingTheme { get; }

    internal void SetActiveScrollViewer(MacScrollViewer? scrollViewer)
    {
        _activeScrollViewer = scrollViewer;
    }

    internal void SetInspectorDrawerDefaults(MacElement content, MacElement footer)
    {
        _defaultInspectorContent = content;
        _defaultInspectorFooter = footer;
    }

    public MacWindowMinimizeEffect MinimizeEffect => _minimizeEffect;
    public int MinimizeEffectDurationMs => _minimizeEffectDurationMs;
    public bool IsTrayIconVisible => _isTrayIconVisible;
    public bool IsPerformanceHudVisible => _isPerformanceHudVisible;

    public void RegisterThemeSync(Action<MacTheme> callback)
    {
        if (callback != null)
            _themeSyncCallbacks.Add(callback);
    }

    public void ClearThemeSync()
    {
        _themeSyncCallbacks.Clear();
    }

    public void NotifyThemeSynced(MacTheme theme)
    {
        for (int i = 0; i < _themeSyncCallbacks.Count; i++)
            _themeSyncCallbacks[i](theme);
    }

    public void RegisterExperimentalSync(Action<MacWindowMinimizeEffect, int, bool> callback)
    {
        if (callback != null)
            _experimentalSyncCallbacks.Add(callback);
    }

    public void ClearExperimentalSync()
    {
        _experimentalSyncCallbacks.Clear();
    }

    public void RegisterPerformanceHudSync(Action<bool> callback)
    {
        if (callback != null)
            _performanceHudSyncCallbacks.Add(callback);
    }

    public void ClearPerformanceHudSync()
    {
        _performanceHudSyncCallbacks.Clear();
    }

    public void SetPerformanceHudVisible(bool visible, bool notifyToast = false)
    {
        if (_syncingPerformanceHud)
            return;

        bool changed = _isPerformanceHudVisible != visible;
        _isPerformanceHudVisible = visible;
        if (PerformanceHud != null)
            PerformanceHud.IsVisible = visible;

        _syncingPerformanceHud = true;
        try
        {
            for (int i = 0; i < _performanceHudSyncCallbacks.Count; i++)
                _performanceHudSyncCallbacks[i](visible);
        }
        finally
        {
            _syncingPerformanceHud = false;
        }

        Root.InvalidateVisual(null);

        if (notifyToast && changed)
        {
            ToastManager.Show(
                visible
                    ? DemoStrings.T("已开启右下角实时性能监控浮窗（零主动唤醒）。", "Performance HUD enabled (zero-wakeup overlay).")
                    : DemoStrings.T("已关闭实时性能监控浮窗。", "Performance HUD hidden."),
                MacAlertSeverity.Info,
                2.2);
        }
    }

    public void SetMinimizeEffect(MacWindowMinimizeEffect effect, bool notifyToast = true)
    {
        if (_syncingExperimental)
            return;

        bool changed = _minimizeEffect != effect;
        _minimizeEffect = effect;

        if (_boundWindow != null)
            _boundWindow.MinimizeEffect = effect;

        NotifyExperimentalSynced();
        RefreshTrayLocalization();

        if (notifyToast && changed)
        {
            ShowMinimizeEffectToast(effect);
        }
    }

    public void SetMinimizeEffectDuration(int durationMs)
    {
        if (_syncingExperimental)
            return;

        int clamped = MathHelper.Clamp(durationMs, 120, 800);
        if (_minimizeEffectDurationMs == clamped)
            return;

        _minimizeEffectDurationMs = clamped;
        if (_boundWindow != null)
            _boundWindow.MinimizeEffectDurationMs = clamped;

        NotifyExperimentalSynced();
    }

    public void PlayMinimizeEffectPreview()
    {
        if (_boundWindow == null)
        {
            ToastManager.Show(
                DemoStrings.T(
                    "需要在桌面窗口中运行才能预览窗口动画。",
                    "Window animation preview is only available when running in a desktop window."),
                MacAlertSeverity.Warning,
                3.2);
            return;
        }

        MacWindowMinimizeEffect previewEffect = _minimizeEffect == MacWindowMinimizeEffect.None
            ? MacWindowMinimizeEffect.Genie
            : _minimizeEffect;

        _boundWindow.MinimizeEffect = previewEffect;
        _boundWindow.MinimizeEffectDurationMs = _minimizeEffectDurationMs;

        try
        {
            _boundWindow.PlayMinimizeEffectPreview();
        }
        finally
        {
            _boundWindow.MinimizeEffect = _minimizeEffect;
        }

        string effectName = ShowcaseWindowFactory.GetMinimizeEffectDisplayName(previewEffect);

        ToastManager.Show(
            DemoStrings.F(
                "已播放「{0}」动画演示（{1} 毫秒）。",
                "Played {0} preview ({1} ms).",
                effectName,
                _minimizeEffectDurationMs),
            MacAlertSeverity.Info,
            2.8);
    }

    public void SetTrayIconVisible(bool visible)
    {
        if (_syncingExperimental)
            return;

        bool changed = _isTrayIconVisible != visible;

        if (visible)
        {
            EnsureTrayIcon();
            _trayIcon!.Show();
            _isTrayIconVisible = true;
            NotifyExperimentalSynced();

            if (changed)
            {
                ToastManager.Show(
                    _trayIcon.IsNativeSupported
                        ? DemoStrings.T(
                            "系统托盘图标已显示，右键点击可快速预览动画或切换语言。",
                            "System tray icon is visible — right-click it to preview animations or switch languages.")
                        : DemoStrings.T(
                            "已开启托盘状态（当前环境不支持系统托盘图标）。",
                            "Tray state enabled (no desktop system tray is available in this environment)."),
                    MacAlertSeverity.Success,
                    3.2);
            }
        }
        else
        {
            _trayIcon?.Hide();
            _isTrayIconVisible = false;
            NotifyExperimentalSynced();

            if (changed)
            {
                ToastManager.Show(
                    DemoStrings.T("已隐藏系统托盘图标。", "System tray icon hidden."),
                    MacAlertSeverity.Info,
                    2.4);
            }
        }
    }

    public void SendTrayNotification()
    {
        bool autoShown = !_isTrayIconVisible;
        EnsureTrayIcon();

        if (!_isTrayIconVisible)
        {
            _trayIcon!.Show();
            _isTrayIconVisible = true;
            NotifyExperimentalSynced();
        }

        string title = DemoStrings.T("MacUI.Sharp 示例", "MacUI.Sharp Demo");
        string message = DemoStrings.T(
            "你好！这是一条来自系统托盘的桌面通知，你可以在设置中体验窗口动画和语言切换。",
            "Hello from the system tray! Try window animations or live language switching in Settings.");

        _trayIcon!.ShowNotification(title, message);

        ToastManager.Show(
            autoShown
                ? DemoStrings.T(
                    "已显示系统托盘图标，并发送了一条桌面通知。",
                    "Shown the system tray icon and sent a desktop notification.")
                : DemoStrings.T(
                    "已发送系统托盘通知。",
                    "Sent a desktop notification from the system tray."),
            MacAlertSeverity.Success,
            3.0);
    }

    public void BindPlatformWindow(IPlatformWindow window)
    {
        if (window == null)
            throw new ArgumentNullException(nameof(window));

        if (_boundWindow != null)
            _boundWindow.Closed -= DisposePlatformResources;

        _boundWindow = window;
        _boundWindow.MinimizeEffect = _minimizeEffect;
        _boundWindow.MinimizeEffectDurationMs = _minimizeEffectDurationMs;
        _boundWindow.Closed += DisposePlatformResources;

        if (_trayIcon != null)
        {
            bool wasVisible = _isTrayIconVisible;
            DisposeTrayIconOnly();
            if (wasVisible)
            {
                EnsureTrayIcon();
                _trayIcon!.Show();
                _isTrayIconVisible = true;
            }
        }
    }

    public void RefreshTrayLocalization()
    {
        if (_trayIcon == null)
            return;

        _trayIcon.Tooltip = DemoStrings.Get("app.title");
        RebuildTrayMenu(_trayIcon);
    }

    public void DisposePlatformResources()
    {
        if (_boundWindow != null)
        {
            _boundWindow.Closed -= DisposePlatformResources;
            _boundWindow = null;
        }

        DisposeTrayIconOnly();
        _isTrayIconVisible = false;
    }

    private void NotifyExperimentalSynced()
    {
        if (_syncingExperimental)
            return;

        _syncingExperimental = true;
        try
        {
            for (int i = 0; i < _experimentalSyncCallbacks.Count; i++)
                _experimentalSyncCallbacks[i](_minimizeEffect, _minimizeEffectDurationMs, _isTrayIconVisible);
        }
        finally
        {
            _syncingExperimental = false;
        }
    }

    private void ShowMinimizeEffectToast(MacWindowMinimizeEffect effect)
    {
        switch (effect)
        {
            case MacWindowMinimizeEffect.Genie:
                ToastManager.Show(
                    DemoStrings.T(
                        "已开启「神奇效果」：点击左上角黄色最小化按钮，或从任务栏还原窗口即可体验！",
                        "Genie Effect enabled: click the yellow minimize button or restore from the taskbar to see it!"),
                    MacAlertSeverity.Success,
                    4.0);
                break;

            case MacWindowMinimizeEffect.Scale:
                ToastManager.Show(
                    DemoStrings.T(
                        "已开启「缩放效果」：最小化或还原窗口时会播放平滑缩放动画。",
                        "Scale Effect enabled: minimizing or restoring will play a smooth zoom animation."),
                    MacAlertSeverity.Info,
                    3.4);
                break;

            default:
                ToastManager.Show(
                    DemoStrings.T(
                        "已关闭最小化动画，恢复系统默认方式。",
                        "Minimize animation turned off; restored default system behavior."),
                    MacAlertSeverity.Info,
                    2.6);
                break;
        }
    }

    private void EnsureTrayIcon()
    {
        if (_trayIcon != null)
            return;

        IntPtr ownerHandle = _boundWindow?.NativeHandle ?? IntPtr.Zero;
        var tray = new MacTrayIcon(ownerHandle)
        {
            Tooltip = DemoStrings.Get("app.title")
        };

        tray.Clicked += OnTrayIconActivated;
        tray.DoubleClicked += OnTrayIconActivated;
        RebuildTrayMenu(tray);
        _trayIcon = tray;
    }

    private void RebuildTrayMenu(MacTrayIcon tray)
    {
        tray.ClearMenuItems();
        tray.AddMenuItem(
            DemoStrings.T("显示主窗口", "Show Window"),
            () =>
            {
                _boundWindow?.Show();
                _boundWindow?.Invalidate();
            });
        tray.AddMenuItem(
            DemoStrings.T("预览神奇效果", "Preview Genie Effect"),
            PlayMinimizeEffectPreview);
        tray.AddMenuItem(
            DemoStrings.T("开启神奇效果", "Enable Genie Effect"),
            () => SetMinimizeEffect(
                _minimizeEffect == MacWindowMinimizeEffect.Genie
                    ? MacWindowMinimizeEffect.None
                    : MacWindowMinimizeEffect.Genie),
            isEnabled: true,
            isChecked: _minimizeEffect == MacWindowMinimizeEffect.Genie);
        tray.AddMenuItem(
            DemoStrings.T("切换语言（中文 / EN）", "Switch Language (EN / 中文)"),
            ToggleLanguage);
        tray.AddSeparator();
        tray.AddMenuItem(
            DemoStrings.T("退出示例", "Quit Demo"),
            () => _boundWindow?.Close());
    }

    private void OnTrayIconActivated()
    {
        _boundWindow?.Show();
        _boundWindow?.Invalidate();
    }

    private void DisposeTrayIconOnly()
    {
        if (_trayIcon == null)
            return;

        _trayIcon.Clicked -= OnTrayIconActivated;
        _trayIcon.DoubleClicked -= OnTrayIconActivated;
        _trayIcon.Dispose();
        _trayIcon = null;
    }

    public void OpenCommandPalette()
    {
        CommandPalette.Query = string.Empty;
        CommandPalette.Open(Root.PopupLayer);
    }

    public void OpenDrawer(
        string? title = null,
        string? subtitle = null,
        MacDrawerPlacement placement = MacDrawerPlacement.Right)
    {
        if (_defaultInspectorContent != null && !ReferenceEquals(InspectorDrawer.Content, _defaultInspectorContent))
            InspectorDrawer.Content = _defaultInspectorContent;
        if (_defaultInspectorFooter != null && !ReferenceEquals(InspectorDrawer.Footer, _defaultInspectorFooter))
            InspectorDrawer.Footer = _defaultInspectorFooter;

        InspectorDrawer.Title = title ?? DemoStrings.T("外观与设置", "Appearance & Settings");
        InspectorDrawer.Subtitle = subtitle ?? DemoStrings.T("性能帧率、窗口动画、外观与语言", "Performance, animations, theme & language");
        InspectorDrawer.Placement = placement;
        InspectorDrawer.DrawerSize = placement == MacDrawerPlacement.Bottom || placement == MacDrawerPlacement.Top
            ? 280f
            : 380f;
        InspectorDrawer.Open();
    }

    public void ShowDemoAlert()
    {
        var alert = new MacAlertDialog(
            title: DemoStrings.T("欢迎体验 MacUI.Sharp", "Welcome to MacUI.Sharp"),
            message: DemoStrings.T(
                "这里展示了 125 个 macOS Sequoia 与液态玻璃风格的 C# 桌面控件，支持 .NET 4.8 到 .NET 11、窗口最小化动画以及实时中英文切换。",
                "Explore 125 macOS Sequoia & Liquid Glass controls for C# desktop apps across .NET 4.8 to .NET 11, with smooth minimize animations and live language switching."),
            primaryButtonText: DemoStrings.T("好的", "Got It"),
            secondaryButtonText: DemoStrings.T("切换玻璃风格", "Toggle Glass"),
            icon: MacIconGlyph.Sparkles);

        alert.SecondaryClicked += () =>
        {
            Root.Theme = Root.Theme.WithStyle(
                Root.Theme.IsLiquidGlass ? MacVisualStyle.Classic : MacVisualStyle.LiquidGlass);
            ToastManager.Show(
                Root.Theme.IsLiquidGlass
                    ? DemoStrings.T("已切换为液态玻璃风格", "Switched to Liquid Glass style")
                    : DemoStrings.T("已切换为经典 Sequoia 风格", "Switched to Classic Sequoia style"),
                MacAlertSeverity.Info);
        };

        Root.ShowOverlay(alert);
    }

    public void ShowDestructiveAlert()
    {
        var alert = new MacAlertDialog(
            title: DemoStrings.T("恢复默认外观？", "Reset Appearance?"),
            message: DemoStrings.T(
                "界面将恢复为浅色模式、液态玻璃风格和默认蓝色主题。",
                "This restores Light mode, Liquid Glass style, and the default Blue accent."),
            primaryButtonText: DemoStrings.T("取消", "Cancel"),
            destructiveButtonText: DemoStrings.T("恢复默认", "Reset"),
            icon: MacIconGlyph.Warning);

        alert.DestructiveClicked += () =>
        {
            Root.Theme = MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue);
            ToastManager.Warning(DemoStrings.T("已恢复默认外观设置。", "Appearance reset to defaults."));
        };

        Root.ShowOverlay(alert);
    }

    public void ShowDemoSheet()
    {
        var sheet = new MacSheet(
            title: DemoStrings.T("窗口与外观设置", "Window & Appearance"),
            subtitle: DemoStrings.T("修改后会立即应用到当前窗口。", "Changes take effect immediately on this window."));

        var titleField = new MacTextField(DemoStrings.T("窗口标题", "Window title")) { Text = Root.TitleBar.Title };
        var glassToggle = new MacSwitch(Root.Theme.IsLiquidGlass, DemoStrings.T("开启液态玻璃效果", "Enable Liquid Glass"));
        var darkToggle = new MacSwitch(Root.Theme.IsDark, DemoStrings.T("开启深色模式", "Enable Dark Mode"));

        sheet.Content = new MacStackPanel(MacOrientation.Vertical, 12f)
            .AddRange(
                new MacLabel(DemoStrings.T("窗口标题", "Window Title"), MacTypographyRole.Caption1) { IsSecondary = true },
                titleField,
                glassToggle,
                darkToggle);

        var cancelBtn = new MacPushButton(DemoStrings.T("取消", "Cancel"), MacButtonVariant.Secondary);
        cancelBtn.Clicked += () => sheet.RequestDismiss();

        var applyBtn = new MacPushButton(DemoStrings.T("保存更改", "Apply"), MacButtonVariant.Primary);
        applyBtn.Clicked += () =>
        {
            if (!string.IsNullOrWhiteSpace(titleField.Text))
                Root.TitleBar.Title = titleField.Text;

            Root.Theme = MacTheme.Create(
                darkToggle.IsOn ? MacThemeMode.Dark : MacThemeMode.Light,
                glassToggle.IsOn ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic,
                Root.Theme.Accent);

            sheet.RequestDismiss();
            ToastManager.Success(DemoStrings.T("已更新窗口外观。", "Window appearance updated."));
        };

        sheet.Footer = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.End,
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(cancelBtn, applyBtn);

        Root.ShowOverlay(sheet);
    }

    public void ShowQuickLookPreview(MacImageSource source, string title)
    {
        var preview = new MacImagePreview(source, title)
        {
            Width = 760f,
            Height = 520f
        };
        preview.DismissRequested += () => Root.DismissOverlay();
        Root.ShowOverlay(preview);
    }
}

/// <summary>
/// Full-bleed content overlay container layering the main <see cref="MacScrollViewer"/> beneath
/// live pass-through <see cref="MacDrawer"/>, <see cref="MacNotificationCenter"/>,
/// <see cref="MacToastManager"/>, and <see cref="MacTourOverlay"/> surfaces.
/// </summary>
public sealed class DemoOverlayHost : MacElement
{
    public DemoOverlayHost(
        MacScrollViewer scrollViewer,
        MacDrawer drawer,
        MacNotificationCenter notificationCenter,
        MacToastManager toastManager,
        MacTourOverlay tourOverlay)
    {
        ScrollViewer = scrollViewer;
        Drawer = drawer;
        NotificationCenter = notificationCenter;
        ToastManager = toastManager;
        TourOverlay = tourOverlay;

        AddChild(scrollViewer);
        AddChild(drawer);
        AddChild(notificationCenter);
        AddChild(toastManager);
        AddChild(tourOverlay);
    }

    public MacScrollViewer ScrollViewer { get; }
    public MacDrawer Drawer { get; }
    public MacNotificationCenter NotificationCenter { get; }
    public MacToastManager ToastManager { get; }
    public MacTourOverlay TourOverlay { get; }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 980f : availableSize.Width;
        float h = float.IsInfinity(availableSize.Height) ? 740f : availableSize.Height;
        MacSize full = new(w, h);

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

/// <summary>
/// Reusable Apple Studio page layout helpers, vibrant aurora backdrops, status pills,
/// and procedural high-DPI artwork generators.
/// </summary>
public static class DemoChrome
{
    private static readonly object BrandIconLock = new();
    private static MacImageSource? _cachedBrandWindowIcon;

    /// <summary>
    /// Exact Obsidian / Emerald-Teal / Warm-Gold MacUI.Sharp brand logo SVG (synced with docs/public/logo.svg).
    /// </summary>
    public const string BrandLogoSvgXml =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"128\" height=\"128\" viewBox=\"0 0 128 128\" fill=\"none\" role=\"img\" aria-label=\"MacUI.Sharp\">\n" +
        "  <defs>\n" +
        "    <linearGradient id=\"tile-bg\" x1=\"16\" y1=\"8\" x2=\"112\" y2=\"120\" gradientUnits=\"userSpaceOnUse\">\n" +
        "      <stop offset=\"0%\" stop-color=\"#1E2129\" />\n" +
        "      <stop offset=\"55%\" stop-color=\"#13151B\" />\n" +
        "      <stop offset=\"100%\" stop-color=\"#0B0D11\" />\n" +
        "    </linearGradient>\n" +
        "    <linearGradient id=\"tile-rim\" x1=\"64\" y1=\"6\" x2=\"64\" y2=\"122\" gradientUnits=\"userSpaceOnUse\">\n" +
        "      <stop offset=\"0%\" stop-color=\"#FFFFFF\" stop-opacity=\"0.24\" />\n" +
        "      <stop offset=\"50%\" stop-color=\"#94A3B8\" stop-opacity=\"0.08\" />\n" +
        "      <stop offset=\"100%\" stop-color=\"#2DD4BF\" stop-opacity=\"0.22\" />\n" +
        "    </linearGradient>\n" +
        "    <radialGradient id=\"ambient-teal\" cx=\"38%\" cy=\"32%\" r=\"60%\">\n" +
        "      <stop offset=\"0%\" stop-color=\"#14B8A6\" stop-opacity=\"0.34\" />\n" +
        "      <stop offset=\"100%\" stop-color=\"#14B8A6\" stop-opacity=\"0\" />\n" +
        "    </radialGradient>\n" +
        "    <radialGradient id=\"ambient-gold\" cx=\"76%\" cy=\"74%\" r=\"52%\">\n" +
        "      <stop offset=\"0%\" stop-color=\"#F59E0B\" stop-opacity=\"0.26\" />\n" +
        "      <stop offset=\"100%\" stop-color=\"#F59E0B\" stop-opacity=\"0\" />\n" +
        "    </radialGradient>\n" +
        "    <linearGradient id=\"prism-teal\" x1=\"24\" y1=\"28\" x2=\"86\" y2=\"98\" gradientUnits=\"userSpaceOnUse\">\n" +
        "      <stop offset=\"0%\" stop-color=\"#5EEAD4\" />\n" +
        "      <stop offset=\"52%\" stop-color=\"#14B8A6\" />\n" +
        "      <stop offset=\"100%\" stop-color=\"#0D9488\" />\n" +
        "    </linearGradient>\n" +
        "    <linearGradient id=\"prism-gold\" x1=\"62\" y1=\"28\" x2=\"104\" y2=\"98\" gradientUnits=\"userSpaceOnUse\">\n" +
        "      <stop offset=\"0%\" stop-color=\"#FDE68A\" />\n" +
        "      <stop offset=\"55%\" stop-color=\"#F59E0B\" />\n" +
        "      <stop offset=\"100%\" stop-color=\"#EA580C\" />\n" +
        "    </linearGradient>\n" +
        "    <linearGradient id=\"glass-pane\" x1=\"42\" y1=\"30\" x2=\"86\" y2=\"86\" gradientUnits=\"userSpaceOnUse\">\n" +
        "      <stop offset=\"0%\" stop-color=\"#FFFFFF\" stop-opacity=\"0.92\" />\n" +
        "      <stop offset=\"100%\" stop-color=\"#CBD5E1\" stop-opacity=\"0.78\" />\n" +
        "    </linearGradient>\n" +
        "    <clipPath id=\"tile-clip\">\n" +
        "      <rect x=\"6\" y=\"6\" width=\"116\" height=\"116\" rx=\"28\" />\n" +
        "    </clipPath>\n" +
        "  </defs>\n" +
        "  <rect x=\"6\" y=\"6\" width=\"116\" height=\"116\" rx=\"28\" fill=\"url(#tile-bg)\" />\n" +
        "  <g clip-path=\"url(#tile-clip)\">\n" +
        "    <rect x=\"6\" y=\"6\" width=\"116\" height=\"116\" fill=\"url(#ambient-teal)\" />\n" +
        "    <rect x=\"6\" y=\"6\" width=\"116\" height=\"116\" fill=\"url(#ambient-gold)\" />\n" +
        "  </g>\n" +
        "  <rect x=\"7\" y=\"7\" width=\"114\" height=\"114\" rx=\"27\" stroke=\"url(#tile-rim)\" stroke-width=\"2\" />\n" +
        "  <path d=\"M30 92V40C30 34.48 34.48 30 40 30H45.2C48.8 30 52.12 31.94 53.88 35.08L68.5 61.2L57.8 78.6L46 57.5V92C46 95.31 43.31 98 40 98H36C32.69 98 30 95.31 30 92Z\" fill=\"url(#prism-teal)\" />\n" +
        "  <path d=\"M98 92V40C98 34.48 93.52 30 88 30H82.8C79.2 30 75.88 31.94 74.12 35.08L60.2 60L70.8 77.6L82 57.5V92C82 95.31 84.69 98 88 98H92C95.31 98 98 95.31 98 92Z\" fill=\"url(#prism-gold)\" />\n" +
        "  <path d=\"M64 53.5L74.8 72.2C76.2 74.6 74.46 77.6 71.7 77.6H56.3C53.54 77.6 51.8 74.6 53.2 72.2L64 53.5Z\" fill=\"url(#glass-pane)\" />\n" +
        "  <circle cx=\"96\" cy=\"24\" r=\"3.2\" fill=\"#2DD4BF\" />\n" +
        "  <circle cx=\"105\" cy=\"24\" r=\"3.2\" fill=\"#F59E0B\" />\n" +
        "</svg>";

    /// <summary>
    /// Renders and caches a crisp 64x64 PNG window icon directly from <see cref="BrandLogoSvgXml"/>
    /// for OS taskbar and titlebar presentation via <see cref="MacWindowRoot.SetWindowIcon"/>.
    /// </summary>
    public static MacImageSource GetBrandWindowIcon()
    {
        if (_cachedBrandWindowIcon != null)
            return _cachedBrandWindowIcon;

        lock (BrandIconLock)
        {
            if (_cachedBrandWindowIcon != null)
                return _cachedBrandWindowIcon;

            try
            {
                const int iconSize = 64;
                MacSvgDocument doc = MacSvgDocument.Parse(BrandLogoSvgXml);
                using SkiaSurfaceHost surfaceHost = SkiaSurfaceHost.CreateSoftware(iconSize, iconSize);
                using SkiaMacCanvas canvas = surfaceHost.CreateCanvas();
                canvas.Clear(MacColor.Transparent);
                doc.Render(canvas, new MacRect(0f, 0f, iconSize, iconSize), opacity: 1f, currentColor: MacColor.White);
                surfaceHost.Flush();

                using SKImage snapshot = surfaceHost.Surface.Snapshot();
                using SKData? encoded = snapshot.Encode(SKEncodedImageFormat.Png, 100);
                if (encoded != null)
                {
                    _cachedBrandWindowIcon = MacImageSource.FromBytes(encoded.ToArray(), "macui-sharp-icon.png");
                    return _cachedBrandWindowIcon;
                }
            }
            catch
            {
                // Fall back to a crisp procedural gradient icon if offscreen encoding is unavailable.
            }

            _cachedBrandWindowIcon = MacImageSource.CreateGradientBitmap(
                64,
                64,
                MacColor.FromHex("#14B8A6"),
                MacColor.FromHex("#0F172A"),
                "macui-sharp-icon");
            return _cachedBrandWindowIcon;
        }
    }

    public static MacStackPanel CreatePageRoot() =>
        new MacStackPanel(MacOrientation.Vertical, 16f)
            .WithPadding(22f, 18f, 22f, 28f);

    public static MacStackPanel CreatePageTitleHeader(string title, string subtitle)
    {
        var header = new MacStackPanel(MacOrientation.Vertical, 4f);
        header.Add(new MacLabel(title, MacTypographyRole.Title1));
        header.Add(new MacLabel(subtitle, MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        });
        return header;
    }

    public static MacGrid CreateTwoColumnGrid(MacElement left, MacElement right, float spacing = 16f)
    {
        var grid = new MacGrid { ColumnSpacing = spacing };
        grid.Columns.Add(MacGridLength.Star(1f));
        grid.Columns.Add(MacGridLength.Star(1f));
        grid.Rows.Add(MacGridLength.Auto);
        grid.Add(left, 0, 0);
        grid.Add(right, 0, 1);
        return grid;
    }

    public static MacGrid CreateWeightedTwoColumnGrid(
        MacElement left,
        MacElement right,
        float leftWeight,
        float rightWeight,
        float spacing = 16f)
    {
        var grid = new MacGrid { ColumnSpacing = spacing };
        grid.Columns.Add(MacGridLength.Star(leftWeight));
        grid.Columns.Add(MacGridLength.Star(rightWeight));
        grid.Rows.Add(MacGridLength.Auto);
        grid.Add(left, 0, 0);
        grid.Add(right, 0, 1);
        return grid;
    }

    public static string ShortenBackend(string label)
    {
        if (string.IsNullOrWhiteSpace(label))
            return "Skia";
        return label.Length <= 28 ? label : label.Substring(0, 27) + "…";
    }

    /// <summary>
    /// Generates a photorealistic macOS Tahoe-inspired multi-stop procedural aurora BGRA bitmap
    /// with glowing atmospheric mesh rings for <see cref="MacImage"/> and <see cref="MacImagePreview"/>.
    /// </summary>
    public static MacImageSource CreateProceduralAuroraImage(int width, int height, string name = "macOS-Tahoe-Aurora.png")
    {
        byte[] pixels = new byte[width * height * 4];
        MacColor topLeft = MacColor.FromHex("#0A1633");
        MacColor midBlue = MacColor.FromHex("#1D4ED8");
        MacColor midPurple = MacColor.FromHex("#A855F7");
        MacColor warmCoral = MacColor.FromHex("#FB7185");
        MacColor cyanGlow = MacColor.FromHex("#38BDF8");

        for (int y = 0; y < height; y++)
        {
            double ny = height <= 1 ? 0d : (double)y / (height - 1);
            int row = y * width * 4;

            for (int x = 0; x < width; x++)
            {
                double nx = width <= 1 ? 0d : (double)x / (width - 1);

                // Diagonal silk mesh wave
                double wave = 0.5 + 0.5 * Math.Sin((nx * 3.1 + ny * 2.2) * Math.PI * 0.75);
                MacColor baseCol = MacColor.Lerp(topLeft, midBlue, MathHelper.Clamp(nx * 0.65 + ny * 0.45, 0d, 1d));
                baseCol = MacColor.Lerp(baseCol, midPurple, wave * 0.52);

                // Glowing radial bloom 1 (cyan-teal crest)
                double dx1 = nx - 0.24;
                double dy1 = ny - 0.30;
                double g1 = Math.Exp(-(dx1 * dx1 * 7.5 + dy1 * dy1 * 9.5));
                baseCol = MacColor.Lerp(baseCol, cyanGlow, g1 * 0.75);

                // Glowing radial bloom 2 (rose-coral crest)
                double dx2 = nx - 0.76;
                double dy2 = ny - 0.66;
                double g2 = Math.Exp(-(dx2 * dx2 * 6.5 + dy2 * dy2 * 8.0));
                baseCol = MacColor.Lerp(baseCol, warmCoral, g2 * 0.72);

                // Subtle ribbon highlight
                double ribbonDist = Math.Abs(ny - (0.48 + 0.14 * Math.Sin(nx * Math.PI * 2.0)));
                double ribbon = Math.Exp(-ribbonDist * ribbonDist * 95.0);
                baseCol = MacColor.Lerp(baseCol, MacColor.White, ribbon * 0.28);

                int idx = row + x * 4;
                pixels[idx + 0] = baseCol.B;
                pixels[idx + 1] = baseCol.G;
                pixels[idx + 2] = baseCol.R;
                pixels[idx + 3] = 255;
            }
        }

        return MacImageSource.FromBgraPixels(width, height, pixels, name);
    }

    /// <summary>
    /// Compact status pill badge styled after macOS System Settings / Xcode capability chips.
    /// </summary>
    public sealed class StatusChip : MacElement
    {
        private string _text;
        private readonly bool _highlight;

        public StatusChip(string text, bool highlight)
        {
            _text = text;
            _highlight = highlight;
            Padding = new MacThickness(9f, 3.5f);
            IsHitTestVisible = false;
        }

        public string Text
        {
            get => _text;
            set
            {
                if (string.Equals(_text, value, StringComparison.Ordinal)) return;
                _text = value ?? string.Empty;
                InvalidateMeasure();
                InvalidateVisual();
            }
        }

        private static MacTextStyle BuildTextStyle(MacTheme theme, MacColor color) =>
            theme.Typography.GetStyle(
                MacTypographyRole.Caption1,
                color,
                MacTextAlignment.Center) with
            {
                FontSize = 11f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center
            };

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float measuredWidth = 0f;
            if (!string.IsNullOrEmpty(_text))
            {
                MacTheme theme = EffectiveTheme;
                MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
                measuredWidth = (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(_text, style)) + 2f;
            }

            return new MacSize(Math.Max(28f, measuredWidth + Padding.Horizontal), 21f);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            MacTheme theme = EffectiveTheme;
            MacColor bg = _highlight
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.28 : 0.16)
                : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.10) : MacColor.FromRgba(0, 0, 0, 0.065));
            MacColor border = _highlight
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.48 : 0.30)
                : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.14) : MacColor.FromRgba(0, 0, 0, 0.08));
            MacColor fg = _highlight
                ? (theme.IsDark ? theme.AccentLight : theme.AccentDark)
                : theme.SecondaryLabelColor;

            canvas.DrawRoundRect(
                Bounds,
                new MacCornerRadius(Bounds.Height * 0.5f),
                new MacSolidBrush(ApplyElementOpacity(bg)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: 0.85f,
                squircle: false);

            MacTextStyle style = BuildTextStyle(theme, ApplyElementOpacity(fg));
            canvas.DrawText(_text, Bounds, style);
        }
    }

    /// <summary>
    /// Paints a luminous Apple macOS Sequoia/Tahoe aurora mesh behind translucent Liquid Glass cards
    /// so Skia's live backdrop blur refracts vibrant ambient color cleanly.
    /// </summary>
    public sealed class AmbientAuroraContainer : MacElement
    {
        private readonly bool _compact;

        public AmbientAuroraContainer(MacElement child, bool compact)
        {
            _compact = compact;
            Padding = compact ? new MacThickness(14f) : new MacThickness(22f);
            AddChild(child);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            MacTheme theme = EffectiveTheme;
            float radius = theme.IsLiquidGlass ? 18f : 12f;
            MacCornerRadius corner = new(radius);

            canvas.Save();
            canvas.ClipRoundRect(Bounds, corner, squircle: true);

            MacColor gradStart = theme.IsDark
                ? MacColor.FromHex("#1A233A")
                : MacColor.FromHex("#DCEBFA");
            MacColor gradMid = theme.IsDark
                ? MacColor.FromHex("#271B3D")
                : MacColor.FromHex("#EFE1FA");
            MacColor gradEnd = theme.IsDark
                ? MacColor.FromHex("#182C34")
                : MacColor.FromHex("#FBE7DF");

            var baseBrush = new MacLinearGradientBrush(
                new MacPoint(0f, 0f),
                new MacPoint(1f, 1f),
                new[]
                {
                    new MacGradientStop(0f, gradStart),
                    new MacGradientStop(0.52f, gradMid),
                    new MacGradientStop(1f, gradEnd)
                });
            canvas.DrawRect(Bounds, baseBrush);

            float w = Bounds.Width;
            float h = Bounds.Height;
            double orbAlpha = theme.IsDark ? (_compact ? 0.36 : 0.50) : (_compact ? 0.30 : 0.44);

            void DrawSoftBloom(float cx, float cy, float rx, float ry, MacColor color, double peakAlpha)
            {
                const int layers = 6;
                for (int i = layers; i >= 1; i--)
                {
                    float scale = 0.35f + 0.65f * (i / (float)layers);
                    double layerAlpha = (peakAlpha / layers) * (1.35 - 0.55 * (i / (float)layers));
                    canvas.DrawEllipse(
                        new MacRect(cx - rx * scale, cy - ry * scale, rx * 2f * scale, ry * 2f * scale),
                        new MacSolidBrush(color.WithOpacity(layerAlpha)));
                }
            }

            DrawSoftBloom(Bounds.X + w * 0.16f, Bounds.Y + h * 0.25f, w * 0.36f, h * 0.85f, theme.AccentColor, orbAlpha);
            DrawSoftBloom(
                Bounds.X + w * 0.64f,
                Bounds.Y + h * 0.32f,
                w * 0.34f,
                h * 0.80f,
                MacColor.FromHex(theme.IsDark ? "#BF5AF2" : "#AF52DE"),
                orbAlpha * 0.90);
            DrawSoftBloom(
                Bounds.X + w * 0.86f,
                Bounds.Y + h * 0.78f,
                w * 0.32f,
                h * 0.75f,
                MacColor.FromHex(theme.IsDark ? "#5AC8F5" : "#34C759"),
                orbAlpha * 0.80);

            canvas.Restore();

            MacColor rim = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.16)
                : MacColor.FromRgba(0, 0, 0, 0.08);
            canvas.DrawRoundRect(Bounds, corner, fill: null, stroke: rim, strokeWidth: 1f, squircle: true);
        }
    }
}
