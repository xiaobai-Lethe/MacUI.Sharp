using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo;

/// <summary>
/// Shared live window services, global overlays, and navigation callbacks passed to every
/// MacUI.Sharp Studio showcase page.
/// </summary>
public sealed class DemoContext
{
    private readonly List<Action<MacTheme>> _themeSyncCallbacks = new();
    private readonly List<Action<MacWindowMinimizeEffect, int, bool>> _experimentalSyncCallbacks = new();

    private IPlatformWindow? _boundWindow;
    private MacTrayIcon? _trayIcon;
    private MacWindowMinimizeEffect _minimizeEffect = MacWindowMinimizeEffect.None;
    private int _minimizeEffectDurationMs = 360;
    private bool _isTrayIconVisible;
    private bool _syncingExperimental;

    public DemoContext(
        MacWindowRoot root,
        MacScrollViewer scrollViewer,
        MacToastManager toastManager,
        MacNotificationCenter notificationCenter,
        MacDrawer inspectorDrawer,
        MacTourOverlay tourOverlay,
        MacCommandPalette commandPalette,
        string runtimeLabel,
        string backendLabel,
        Action<string> navigateToPage,
        Action toggleLanguage,
        Func<bool> isSyncingTheme)
    {
        Root = root;
        ScrollViewer = scrollViewer;
        ToastManager = toastManager;
        NotificationCenter = notificationCenter;
        InspectorDrawer = inspectorDrawer;
        TourOverlay = tourOverlay;
        CommandPalette = commandPalette;
        RuntimeLabel = runtimeLabel;
        BackendLabel = backendLabel;
        NavigateToPage = navigateToPage;
        ToggleLanguage = toggleLanguage;
        IsSyncingTheme = isSyncingTheme;
    }

    public MacWindowRoot Root { get; }
    public MacScrollViewer ScrollViewer { get; }
    public MacToastManager ToastManager { get; }
    public MacNotificationCenter NotificationCenter { get; }
    public MacDrawer InspectorDrawer { get; }
    public MacTourOverlay TourOverlay { get; }
    public MacCommandPalette CommandPalette { get; }
    public string RuntimeLabel { get; }
    public string BackendLabel { get; }
    public Action<string> NavigateToPage { get; }
    public Action ToggleLanguage { get; }
    public Func<bool> IsSyncingTheme { get; }

    public MacWindowMinimizeEffect MinimizeEffect => _minimizeEffect;
    public int MinimizeEffectDurationMs => _minimizeEffectDurationMs;
    public bool IsTrayIconVisible => _isTrayIconVisible;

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

        int clamped = MathHelper.Clamp(durationMs, 180, 800);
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
                    "实时桌面动画预览需要在交互式桌面窗口模式下运行（当前为离屏快照环境）。",
                    "Live desktop animation preview requires an interactive desktop window (currently running headless)."),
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

        string effectName = previewEffect == MacWindowMinimizeEffect.Scale
            ? DemoStrings.T("缩放效果", "Scale Effect")
            : DemoStrings.T("神奇效果", "Genie Effect");

        ToastManager.Show(
            DemoStrings.F(
                "已播放实验性「{0}」实时桌面演示（{1} ms）。",
                "Played live desktop {0} preview ({1} ms).",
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
                            "系统托盘图标已显示：右键托盘图标可快速预览神奇效果或切换语言。",
                            "System tray icon shown: right-click it to preview Genie Effect or switch language.")
                        : DemoStrings.T(
                            "已启用系统托盘模拟状态（当前无原生系统托盘宿主）。",
                            "System tray enabled in headless fallback mode (no native tray host attached)."),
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

        string title = DemoStrings.T("MacUI.Sharp 拟真工作台", "MacUI.Sharp Studio");
        string message = DemoStrings.T(
            "来自系统托盘的原生通知：实验性神奇最小化效果与中英双语切换已就绪。",
            "Native notification from system tray: Experimental Genie Effect & live bilingual switching ready.");

        _trayIcon!.ShowNotification(title, message);

        ToastManager.Show(
            autoShown
                ? DemoStrings.T(
                    "已自动开启系统托盘图标并发送桌面通知。",
                    "Enabled system tray icon and dispatched desktop notification.")
                : DemoStrings.T(
                    "已通过系统托盘发送原生桌面通知。",
                    "Dispatched native desktop notification via system tray."),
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
                        "已开启实验性「神奇效果」：点击左上角黄色最小化按钮或从任务栏恢复即可体验！",
                        "Experimental Genie Effect enabled: click the yellow minimize button or restore from taskbar!"),
                    MacAlertSeverity.Success,
                    4.0);
                break;

            case MacWindowMinimizeEffect.Scale:
                ToastManager.Show(
                    DemoStrings.T(
                        "已开启实验性「缩放效果」：最小化或从任务栏恢复窗口时将播放平滑缩放动画。",
                        "Experimental Scale Effect enabled: minimizing or restoring will animate smoothly."),
                    MacAlertSeverity.Info,
                    3.4);
                break;

            default:
                ToastManager.Show(
                    DemoStrings.T(
                        "已关闭实验性最小化动画，恢复为系统原生最小化行为。",
                        "Experimental minimize effect disabled; native OS minimize behavior restored."),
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
            DemoStrings.T("显示工作台窗口", "Show Window"),
            () =>
            {
                _boundWindow?.Show();
                _boundWindow?.Invalidate();
            });
        tray.AddMenuItem(
            DemoStrings.T("预览神奇最小化效果", "Preview Genie Effect"),
            PlayMinimizeEffectPreview);
        tray.AddMenuItem(
            DemoStrings.T("启用神奇最小化效果", "Enable Genie Effect"),
            () => SetMinimizeEffect(
                _minimizeEffect == MacWindowMinimizeEffect.Genie
                    ? MacWindowMinimizeEffect.None
                    : MacWindowMinimizeEffect.Genie),
            isEnabled: true,
            isChecked: _minimizeEffect == MacWindowMinimizeEffect.Genie);
        tray.AddMenuItem(
            DemoStrings.T("切换界面语言（中文 / EN）", "Switch Language (EN / 中文)"),
            ToggleLanguage);
        tray.AddSeparator();
        tray.AddMenuItem(
            DemoStrings.T("退出工作台", "Exit"),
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
        InspectorDrawer.Title = title ?? DemoStrings.T("工作台设置与实验性功能", "Studio Settings & Labs");
        InspectorDrawer.Subtitle = subtitle ?? DemoStrings.T("神奇最小化效果、外观材质与语言偏好", "Genie Effect, Appearance & Language");
        InspectorDrawer.Placement = placement;
        InspectorDrawer.DrawerSize = placement == MacDrawerPlacement.Bottom || placement == MacDrawerPlacement.Top
            ? 280f
            : 380f;
        InspectorDrawer.Open();
    }

    public void ShowDemoAlert()
    {
        var alert = new MacAlertDialog(
            title: DemoStrings.T("MacUI.Sharp 工作台已就绪", "MacUI.Sharp Studio Ready"),
            message: DemoStrings.T(
                "全部 125 个拟真 Apple macOS Sequoia 与 Tahoe 控件已完整运行在 .NET Framework 4.8 与 .NET 8–11 之上，支持实验性神奇最小化效果、中英文实时切换与 GPU/软件自动降级。",
                "All 125 photorealistic Apple macOS Sequoia & Tahoe controls are active across .NET Framework 4.8 and .NET 8–11 with experimental Genie minimize effects, live bilingual switching, and automatic GPU/Software fallback."),
            primaryButtonText: DemoStrings.T("继续", "Continue"),
            secondaryButtonText: DemoStrings.T("切换液态玻璃", "Toggle Glass"),
            icon: MacIconGlyph.Sparkles);

        alert.SecondaryClicked += () =>
        {
            Root.Theme = Root.Theme.WithStyle(
                Root.Theme.IsLiquidGlass ? MacVisualStyle.Classic : MacVisualStyle.LiquidGlass);
            ToastManager.Show(
                Root.Theme.IsLiquidGlass
                    ? DemoStrings.T("已切换至 macOS 26 液态玻璃风格", "Switched to macOS 26 Liquid Glass")
                    : DemoStrings.T("已切换至 macOS 经典 Sequoia 风格", "Switched to macOS Classic Sequoia"),
                MacAlertSeverity.Info);
        };

        Root.ShowOverlay(alert);
    }

    public void ShowDestructiveAlert()
    {
        var alert = new MacAlertDialog(
            title: DemoStrings.T("重置工作台偏好设置？", "Reset Workspace Preferences?"),
            message: DemoStrings.T(
                "将恢复为浅色模式、macOS 26 液态玻璃风格以及苹果蓝系统强调色。",
                "This will restore Light appearance, macOS 26 Liquid Glass style, and Apple Blue accent defaults."),
            primaryButtonText: DemoStrings.T("取消", "Cancel"),
            destructiveButtonText: DemoStrings.T("恢复默认", "Reset Defaults"),
            icon: MacIconGlyph.Warning);

        alert.DestructiveClicked += () =>
        {
            Root.Theme = MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue);
            ToastManager.Warning(DemoStrings.T("工作台外观已恢复为苹果默认配置。", "Workspace appearance restored to Apple defaults."));
        };

        Root.ShowOverlay(alert);
    }

    public void ShowDemoSheet()
    {
        var sheet = new MacSheet(
            title: DemoStrings.T("外观与窗口设置表单", "Appearance & Chrome Sheet"),
            subtitle: DemoStrings.T("修改会立即生效到当前实时 macOS 工作台窗口。", "Changes apply immediately to the live macOS Studio window."));

        var titleField = new MacTextField(DemoStrings.T("窗口标题", "Window title")) { Text = Root.TitleBar.Title };
        var glassToggle = new MacSwitch(Root.Theme.IsLiquidGlass, DemoStrings.T("启用 macOS 26 液态玻璃材质", "Enable macOS 26 Liquid Glass"));
        var darkToggle = new MacSwitch(Root.Theme.IsDark, DemoStrings.T("启用深色外观", "Enable Dark Appearance"));

        sheet.Content = new MacStackPanel(MacOrientation.Vertical, 12f)
            .AddRange(
                new MacLabel(DemoStrings.T("窗口标题", "Window Title"), MacTypographyRole.Caption1) { IsSecondary = true },
                titleField,
                glassToggle,
                darkToggle);

        var cancelBtn = new MacPushButton(DemoStrings.T("取消", "Cancel"), MacButtonVariant.Secondary);
        cancelBtn.Clicked += () => sheet.RequestDismiss();

        var applyBtn = new MacPushButton(DemoStrings.T("应用更改", "Apply Changes"), MacButtonVariant.Primary);
        applyBtn.Clicked += () =>
        {
            if (!string.IsNullOrWhiteSpace(titleField.Text))
                Root.TitleBar.Title = titleField.Text;

            Root.Theme = MacTheme.Create(
                darkToggle.IsOn ? MacThemeMode.Dark : MacThemeMode.Light,
                glassToggle.IsOn ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic,
                Root.Theme.Accent);

            sheet.RequestDismiss();
            ToastManager.Success(DemoStrings.T("已更新工作台窗口外观。", "Updated Studio window appearance."));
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

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float estimatedWidth = string.IsNullOrEmpty(_text) ? 0f : _text.Length * 6.3f + 4f;
            return new MacSize(Math.Max(28f, estimatedWidth + Padding.Horizontal), 21f);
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

            MacTextStyle style = theme.Typography.GetStyle(
                MacTypographyRole.Caption1,
                ApplyElementOpacity(fg),
                MacTextAlignment.Center) with
            {
                FontSize = 11f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center
            };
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
