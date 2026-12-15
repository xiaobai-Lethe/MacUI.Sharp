using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 14: Pro Studio &amp; Experimental Labs showcasing experimental macOS Genie Effect window transitions,
/// native desktop system tray integration, and all 8 newly added developer/workspace controls:
/// <see cref="MacCodeEditor"/>, <see cref="MacKeyRecorder"/>, <see cref="MacPropertyGrid"/>,
/// <see cref="MacSvgIcon"/>, <see cref="MacCascader"/>, <see cref="MacColumnView"/>,
/// <see cref="MacSplitView"/>, <see cref="MacStatusBar"/>, plus bidirectional smooth
/// <see cref="MacScrollViewer"/> and horizontal <see cref="MacScrollBar"/>.
/// </summary>
public static partial class ProStudioPage
{
    private sealed class AttachedWindowRefreshSlot
    {
        public Action? Refresh;
    }

    private static readonly ConditionalWeakTable<MacWindowRoot, AttachedWindowRefreshSlot> WindowRefreshSlots = new();

    /// <summary>
    /// Synchronizes the Pro Studio multi-monitor and advanced window controls card with the
    /// live <see cref="MacWindowRoot.AttachedWindow"/> after platform window attachment.
    /// </summary>
    internal static void RefreshAttachedWindowState(MacWindowRoot? root)
    {
        if (root == null)
            return;

        if (WindowRefreshSlots.TryGetValue(root, out AttachedWindowRefreshSlot? slot))
            slot.Refresh?.Invoke();
    }

    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();

        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("进阶控件与实验功能", "Pro & Experimental"),
            DemoStrings.T(
                "体验 V0.5 342 矢量图标库、应用内拖拽与富剪贴板、MacForm 异步校验与多显示器窗口控制，以及过渡动画实验室、彩色 SVG、代码编辑器与三栏布局。",
                "Explore V0.5 342-icon catalog, in-app drag & drop, rich clipboard, MacForm async validation, multi-monitor window controls, plus Transition Studio, full-color SVG, code editor, and split panes.")));

        page.Add(BuildV05IconGalleryCard(ctx));
        page.Add(BuildV05DragDropAndRichClipboardCard(ctx));
        page.Add(BuildV05FormAndAsyncCommandCard(ctx));
        page.Add(BuildV05ScreenAndWindowControlsCard(ctx));
        page.Add(BuildTransitionAnimationStudioCard(ctx));
        page.Add(BuildWindowMinimizeAndMaximizeCard(ctx));
        page.Add(BuildV02PlatformAndEngineCard(ctx));
        page.Add(BuildExperimentalGenieCard(ctx));
        page.Add(BuildCodeEditorAndKeyRecorderCard(ctx));
        page.Add(BuildPropertyGridAndSvgStudioCard(ctx));
        page.Add(BuildCascaderAndColumnViewCard(ctx));
        page.Add(BuildSplitWorkspaceAndStatusBarCard(ctx));

        return page;
    }

    // =========================================================================
    // Section 0: V0.2 Platform & Engine Live Showcase
    // =========================================================================
    private static MacElement BuildV02PlatformAndEngineCard(DemoContext ctx)
    {
        // --- Tile 1: Full-Color Multi-Layer SVG vs. Monochrome Vector Icons ---
        MacSvgIcon colorBrandLogo = MacSvgIcon.FromSvgXml(DemoChrome.BrandLogoSvgXml, 68f);
        int svgLayers = colorBrandLogo.SvgDocument?.ElementCount ?? 0;
        int svgGradients = colorBrandLogo.SvgDocument?.GradientCount ?? 0;

        var monoSparkles = new MacSvgIcon(nameof(MacSvgPresets.Sparkles), 26f)
        {
            UseStrokeMode = true,
            StrokeWidth = 1.75f,
            StrokeColor = MacColor.FromHex("#14B8A6")
        };
        var monoLayers = new MacSvgIcon(nameof(MacSvgPresets.Layers), 26f)
        {
            UseStrokeMode = true,
            StrokeWidth = 1.75f,
            StrokeColor = MacColor.FromHex("#F59E0B")
        };
        var monoShield = new MacSvgIcon(nameof(MacSvgPresets.Shield), 26f)
        {
            UseStrokeMode = true,
            StrokeWidth = 1.75f,
            StrokeColor = MacColor.FromHex("#3B82F6")
        };

        var monoPairCol = new MacStackPanel(MacOrientation.Vertical, 6f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.T("单色线性图标", "Monochrome Icons"), MacTypographyRole.Caption2) { IsSecondary = true },
            new MacStackPanel(MacOrientation.Horizontal, 10f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(monoSparkles, monoLayers, monoShield));

        var svgRow = new MacStackPanel(MacOrientation.Horizontal, 16f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            colorBrandLogo,
            monoPairCol);

        var svgHeaderRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.T("彩色多层 SVG", "Full-Color SVG"), MacTypographyRole.Headline),
            new DemoChrome.StatusChip(
                DemoStrings.F("{0} 图层 · {1} 渐变", "{0} layers · {1} gradients", svgLayers, svgGradients),
                highlight: true));

        var svgTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                svgHeaderRow,
                svgRow,
                new MacLabel(
                    DemoStrings.T(
                        "直接解析完整 SVG 文档，支持线性/径向渐变、裁剪路径与多图层叠加，也能与经典单色矢量图标混排。",
                        "Renders multi-layer SVG documents with linear/radial gradients and clip paths right beside monochrome vector icons."),
                    MacTypographyRole.Caption1)
                {
                    IsSecondary = true,
                    WordWrap = true
                }),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Tile 2: Animated Multi-Frame Image (MacImage + MacAnimatedImageData) ---
        MacImageSource pulsingBadgeSource = CreatePulsingBadgeImageSource();
        var animatedBadge = new MacImage(pulsingBadgeSource, MacImageStretch.Uniform)
        {
            Width = 76f,
            Height = 76f,
            CornerRadius = new MacCornerRadius(16f),
            UseSquircle = true,
            PlayAnimation = true
        };

        var animHeaderRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.T("多帧动图播放", "Animated Image"), MacTypographyRole.Headline),
            new DemoChrome.StatusChip(
                DemoStrings.F("{0} 帧循环", "{0}-Frame Loop", animatedBadge.FrameCount),
                highlight: false));

        var playPauseBtn = new MacPushButton(
            DemoStrings.T("暂停动图", "Pause"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        playPauseBtn.Clicked += () =>
        {
            animatedBadge.PlayAnimation = !animatedBadge.PlayAnimation;
            playPauseBtn.Text = animatedBadge.PlayAnimation
                ? DemoStrings.T("暂停动图", "Pause")
                : DemoStrings.T("继续播放", "Play");
        };

        var resetAnimBtn = new MacPushButton(
            DemoStrings.T("回到首帧", "Reset"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        resetAnimBtn.Clicked += () => animatedBadge.ResetAnimation();

        var animControlsCol = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(
                DemoStrings.T(
                    "由 4 帧渐变像素序列实时驱动，兼容多帧 GIF 与动态 WebP。",
                    "Driven live by a 4-frame procedural gradient sequence — works seamlessly with animated GIF & WebP."),
                MacTypographyRole.Caption1)
            {
                IsSecondary = true,
                WordWrap = true
            },
            new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f).AddRange(playPauseBtn, resetAnimBtn));

        var animContentGrid = new MacGrid { ColumnSpacing = 14f };
        animContentGrid.Columns.Add(MacGridLength.Auto);
        animContentGrid.Columns.Add(MacGridLength.Star(1f));
        animContentGrid.Rows.Add(MacGridLength.Auto);
        animContentGrid.Add(animatedBadge, 0, 0);
        animContentGrid.Add(animControlsCol, 0, 1);

        var animTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                animHeaderRow,
                animContentGrid),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Tile 3: OS Native File Picker & Multi-Window Child Window ---
        var pickerReadout = new MacLabel(
            DemoStrings.T(
                "尚未选择文件 · 快捷键：Ctrl+Shift+D 切换深浅色，Ctrl+Shift+G 切换液态玻璃",
                "No file picked yet · Hotkeys: Ctrl+Shift+D Dark Mode, Ctrl+Shift+G Liquid Glass"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var openFileBtn = new MacPushButton(
            DemoStrings.T("打开文件", "Open File"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Folder
        };
        openFileBtn.Clicked += () =>
        {
            if (!MacFileDialog.HasProvider)
            {
                ctx.ToastManager.Show(
                    DemoStrings.T("当前为离线环境，桌面窗口运行时可直接打开系统文件选择器。", "Native file pickers are available when running in a desktop window."),
                    MacAlertSeverity.Info,
                    3.0);
                return;
            }

            var filters = new[]
            {
                new MacFileDialogFilter(DemoStrings.T("常用图片", "Images"), "png", "jpg", "jpeg", "gif", "webp", "svg"),
                new MacFileDialogFilter(DemoStrings.T("代码与文本", "Code & Text"), "cs", "json", "md", "txt"),
                new MacFileDialogFilter(DemoStrings.T("所有文件", "All Files"), "*")
            };

            MacFileDialogResult result = MacFileDialog.OpenFile(
                title: DemoStrings.T("选择一个文件", "Choose a File"),
                filters: filters);

            if (result.Confirmed && !string.IsNullOrEmpty(result.FirstPath))
            {
                string fileName = Path.GetFileName(result.FirstPath!);
                pickerReadout.Text = DemoStrings.F("已选文件：{0}", "Selected file: {0}", result.FirstPath!);
                ctx.ToastManager.Success(DemoStrings.F("已选择文件：{0}", "Opened file: {0}", fileName));
            }
            else
            {
                ctx.ToastManager.Show(
                    DemoStrings.T("已取消文件选择。", "File selection cancelled."),
                    MacAlertSeverity.Info,
                    2.0);
            }
        };

        var pickFolderBtn = new MacPushButton(
            DemoStrings.T("选择文件夹", "Pick Folder"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Folder
        };
        pickFolderBtn.Clicked += () =>
        {
            if (!MacFileDialog.HasProvider)
            {
                ctx.ToastManager.Show(
                    DemoStrings.T("当前为离线环境，桌面窗口运行时可直接打开系统文件夹选择器。", "Native folder pickers are available when running in a desktop window."),
                    MacAlertSeverity.Info,
                    3.0);
                return;
            }

            MacFileDialogResult result = MacFileDialog.OpenFolder(
                title: DemoStrings.T("选择一个文件夹", "Choose a Folder"));

            if (result.Confirmed && !string.IsNullOrEmpty(result.FirstPath))
            {
                pickerReadout.Text = DemoStrings.F("已选目录：{0}", "Selected folder: {0}", result.FirstPath!);
                ctx.ToastManager.Success(DemoStrings.F("已选择目录：{0}", "Picked folder: {0}", result.FirstPath!));
            }
            else
            {
                ctx.ToastManager.Show(
                    DemoStrings.T("已取消文件夹选择。", "Folder selection cancelled."),
                    MacAlertSeverity.Info,
                    2.0);
            }
        };

        int childWindowCounter = 0;
        var childWindowBtn = new MacPushButton(
            DemoStrings.T("打开独立子窗口", "Open Child Window"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Layers
        };
        childWindowBtn.Clicked += () =>
        {
            if (MacWindowManager.Host == null)
            {
                ctx.ToastManager.Show(
                    DemoStrings.T("独立子窗口需要在桌面窗口模式下体验。", "Open Child Window requires an interactive desktop window session."),
                    MacAlertSeverity.Info,
                    2.8);
                return;
            }

            int number = ++childWindowCounter;
            var childOptions = new MacWindowOptions
            {
                Title = DemoStrings.F("独立子窗口 #{0}", "Child Window #{0}", number),
                Width = 480,
                Height = 320,
                MinWidth = 360,
                MinHeight = 240,
                BorderlessCustomChrome = true,
                Resizable = true,
                StartCentered = true,
                Icon = DemoChrome.GetBrandWindowIcon(),
                Backdrop = MacConfig.Backdrop
            };

            MacWindowManager.Open(
                childOptions,
                childRoot =>
                {
                    var childThemeBtn = new MacPushButton(
                        DemoStrings.T("同步切换深浅色", "Toggle Dark Mode"),
                        MacButtonVariant.Primary,
                        ControlSize.Small)
                    {
                        Icon = MacIconGlyph.Moon
                    };
                    childThemeBtn.Clicked += () => MacConfig.ToggleDarkMode();

                    var childCloseBtn = new MacPushButton(
                        DemoStrings.T("关闭子窗口", "Close Window"),
                        MacButtonVariant.Secondary,
                        ControlSize.Small);
                    childCloseBtn.Clicked += () => childRoot.AttachedWindow?.Close();

                    return new MacCard(
                        DemoStrings.F("欢迎来到独立子窗口 #{0}", "Welcome to Child Window #{0}", number),
                        DemoStrings.T("与主窗口实时共享主题、语言与强调色", "Shares live theme, language, and accent with the main window"))
                    {
                        Content = new MacStackPanel(MacOrientation.Vertical, 12f).AddRange(
                            new MacLabel(
                                DemoStrings.T(
                                    "由 MacWindowManager 创建并托管，关闭时自动释放资源，无需手写窗口生命周期样板代码。",
                                    "Managed by MacWindowManager with automatic theme sync and clean resource disposal on close."),
                                MacTypographyRole.Body)
                            {
                                IsSecondary = true,
                                WordWrap = true
                            },
                            new MacStackPanel(MacOrientation.Horizontal, 10f)
                            {
                                VerticalChildAlignment = MacVerticalAlignment.Center
                            }.AddRange(childThemeBtn, childCloseBtn))
                    }.WithMargin(18f);
                },
                owner: ctx.Root);

            pickerReadout.Text = DemoStrings.F(
                "当前已打开 {0} 个托管窗口（主窗口与子窗口主题实时联动）",
                "{0} managed windows open (theme synced across windows)",
                MacWindowManager.Windows.Count);
            ctx.ToastManager.Success(DemoStrings.F("已打开独立子窗口 #{0}。", "Opened Child Window #{0}.", number));
        };

        var pickerAndWindowTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacLabel(DemoStrings.T("系统文件选择与多窗口", "Native Pickers & Multi-Window"), MacTypographyRole.Headline),
                new MacLabel(
                    DemoStrings.T(
                        "直接调用操作系统原生文件与目录对话框，或拉起与主窗口同步主题的独立子窗口。",
                        "Invoke native OS file/folder pickers or spawn secondary windows synchronized with the main window theme."),
                    MacTypographyRole.Caption1)
                {
                    IsSecondary = true,
                    WordWrap = true
                },
                new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f).AddRange(openFileBtn, pickFolderBtn, childWindowBtn),
                pickerReadout),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Tile 4: Native Control Host Preview (WebView2 / VLC / Child Window Slot) ---
        var nativeHostPreview = new MacNativeControlHost(
            placeholderText: DemoStrings.T(
                "原生控件槽位（可嵌入 WebView2 / VLC / 原生子窗口）",
                "Native Control Slot (WebView2 / VLC / Child Window)"))
        {
            Height = 112f,
            CornerRadius = 10f
        };

        var nativeHostTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 8f).AddRange(
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacLabel(DemoStrings.T("原生控件嵌入预览", "Native Control Host"), MacTypographyRole.Headline),
                    new MacTag("HWND / X11", MacTagColor.Blue)),
                nativeHostPreview,
                new MacLabel(
                    DemoStrings.T(
                        "自动按布局和高分屏比例同步物理像素区域；未挂载句柄或离线渲染时显示占位预览。",
                        "Automatically syncs HiDPI physical pixel bounds; displays a clean preview card when detached."),
                    MacTypographyRole.Caption1)
                {
                    IsSecondary = true,
                    WordWrap = true
                }),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Row 3: Dirty-Rect Partial Repaint & Accessibility Tree Live Readout ---
        var partialRepaintSwitch = new MacSwitch(
            ctx.Root.EnablePartialRepaint,
            DemoStrings.T("局部脏矩形重绘", "Partial Repaint"),
            ControlSize.Small);
        partialRepaintSwitch.SnapAnimation();

        var telemetryLabel = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void RefreshEngineReadout()
        {
            var a11yBuilder = new MacAccessibilityTreeBuilder(ctx.Root);
            MacAccessibilityNode rootNode = a11yBuilder.BuildAccessibilityTree();
            int nodeCount = CountAccessibilityNodes(rootNode);
            string repaintState = !ctx.Root.EnablePartialRepaint
                ? DemoStrings.T("全量重绘", "Full Repaint")
                : ctx.Root.SupportsPartialRepaint
                    ? DemoStrings.T("已开启", "Enabled")
                    : DemoStrings.T("GPU 多缓冲自动全帧防闪烁", "Auto Full-Frame (GPU Swapchain)");
            string lastMode = ctx.Root.LastFrameWasPartialRepaint
                ? DemoStrings.T("上一帧：局部裁剪", "Last frame: Partial")
                : DemoStrings.T("上一帧：全屏", "Last frame: Full");

            telemetryLabel.Text = DemoStrings.F(
                "脏矩形重绘：{0}（累计 {1} 帧局部刷新 · {2}）  ·  无障碍辅助树：{3} 个可见节点",
                "Dirty-Rect Repaint: {0} ({1} partial frames · {2})  ·  Accessibility Tree: {3} live nodes",
                repaintState,
                ctx.Root.PartialRepaintFrameCount,
                lastMode,
                nodeCount);
        }

        partialRepaintSwitch.Toggled += enabled =>
        {
            ctx.Root.EnablePartialRepaint = enabled;
            RefreshEngineReadout();
        };

        var refreshStatsBtn = new MacPushButton(
            DemoStrings.T("刷新读数", "Refresh"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Info
        };
        refreshStatsBtn.Clicked += () =>
        {
            RefreshEngineReadout();
            ctx.ToastManager.Show(
                DemoStrings.T("已更新局部重绘与无障碍树统计。", "Updated partial repaint & accessibility tree readout."),
                MacAlertSeverity.Info,
                1.8);
        };

        RefreshEngineReadout();

        var telemetryRowGrid = new MacGrid { ColumnSpacing = 12f };
        telemetryRowGrid.Columns.Add(MacGridLength.Auto);
        telemetryRowGrid.Columns.Add(MacGridLength.Star(1f));
        telemetryRowGrid.Columns.Add(MacGridLength.Auto);
        telemetryRowGrid.Rows.Add(MacGridLength.Auto);
        telemetryRowGrid.Add(partialRepaintSwitch, 0, 0);
        telemetryRowGrid.Add(telemetryLabel, 0, 1);
        telemetryRowGrid.Add(refreshStatsBtn, 0, 2);

        var telemetryStrip = new FirstRenderTelemetryBox(telemetryRowGrid, RefreshEngineReadout)
        {
            Padding = new MacThickness(14f, 10f)
        };

        var cardBody = new MacStackPanel(MacOrientation.Vertical, 12f).AddRange(
            DemoChrome.CreateTwoColumnGrid(svgTile, animTile, 14f),
            DemoChrome.CreateTwoColumnGrid(pickerAndWindowTile, nativeHostTile, 14f),
            telemetryStrip);

        return new MacCard(
            DemoStrings.T("V0.2 新能力体验", "V0.2 Platform & Engine"),
            DemoStrings.T(
                "彩色多层 SVG、多帧动图、系统原生文件选择、独立子窗口、原生控件嵌入与无障碍/局部重绘状态",
                "Full-color SVG, animated images, native file pickers, child windows, native control host & live engine stats"))
        {
            Content = cardBody
        };
    }

    private static MacImageSource CreatePulsingBadgeImageSource()
    {
        const int size = 76;
        const int frameCount = 4;
        var frames = new MacAnimatedImageFrame[frameCount];

        MacColor obsidian = MacColor.FromHex("#111622");
        MacColor teal = MacColor.FromHex("#14B8A6");
        MacColor mint = MacColor.FromHex("#5EEAD4");
        MacColor gold = MacColor.FromHex("#F59E0B");

        for (int f = 0; f < frameCount; f++)
        {
            double phase = f * (Math.PI * 0.5);
            double pulse = 0.5 + 0.5 * Math.Sin(phase);
            double ringRadius = 0.24 + 0.14 * pulse;
            byte[] pixels = new byte[size * size * 4];

            for (int y = 0; y < size; y++)
            {
                double ny = (double)y / (size - 1);
                int row = y * size * 4;

                for (int x = 0; x < size; x++)
                {
                    double nx = (double)x / (size - 1);
                    double dx = nx - 0.5;
                    double dy = ny - 0.5;
                    double dist = Math.Sqrt(dx * dx + dy * dy);

                    MacColor c = MacColor.Lerp(obsidian, MacColor.FromHex("#1B2436"), ny);

                    double tealGlow = Math.Exp(-((nx - (0.34 + 0.08 * pulse)) * (nx - (0.34 + 0.08 * pulse)) +
                                                 (ny - 0.36) * (ny - 0.36)) * 8.5);
                    c = MacColor.Lerp(c, teal, tealGlow * (0.55 + 0.30 * pulse));

                    double goldGlow = Math.Exp(-((nx - (0.68 - 0.08 * pulse)) * (nx - (0.68 - 0.08 * pulse)) +
                                                 (ny - 0.66) * (ny - 0.66)) * 9.5);
                    c = MacColor.Lerp(c, gold, goldGlow * (0.42 + 0.28 * (1.0 - pulse)));

                    double ringDist = Math.Abs(dist - ringRadius);
                    double ringMask = Math.Exp(-(ringDist * ringDist) * 260.0);
                    c = MacColor.Lerp(c, mint, ringMask * 0.72);

                    double coreMask = Math.Exp(-(dist * dist) * 42.0);
                    c = MacColor.Lerp(c, MacColor.White, coreMask * (0.28 + 0.22 * pulse));

                    int idx = row + x * 4;
                    pixels[idx + 0] = c.B;
                    pixels[idx + 1] = c.G;
                    pixels[idx + 2] = c.R;
                    pixels[idx + 3] = 255;
                }
            }

            frames[f] = new MacAnimatedImageFrame(pixels, size, size, durationMs: 320);
        }

        return MacImageSource.FromAnimatedData(new MacAnimatedImageData(frames, repetitionCount: 0), "v02-pulsing-badge");
    }

    private static int CountAccessibilityNodes(MacAccessibilityNode node)
    {
        int total = 1;
        for (int i = 0; i < node.Children.Count; i++)
            total += CountAccessibilityNodes(node.Children[i]);
        return total;
    }

    private sealed class FirstRenderTelemetryBox : MacElement
    {
        private readonly Action _onFirstRender;
        private bool _refreshedOnce;

        public FirstRenderTelemetryBox(MacElement content, Action onFirstRender)
        {
            _onFirstRender = onFirstRender;
            AddChild(content);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (!_refreshedOnce)
            {
                _refreshedOnce = true;
                _onFirstRender();
            }

            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacColor fill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.045)
                : MacColor.FromRgba(0, 0, 0, 0.028);
            MacColor border = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.12)
                : theme.BorderLow;

            canvas.DrawRoundRect(
                Bounds,
                new MacCornerRadius(10f),
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: 1f,
                squircle: true);
        }
    }

    // =========================================================================
    // Section 1: Experimental Features — macOS Genie Effect & System Tray
    // =========================================================================
    private static MacElement BuildExperimentalGenieCard(DemoContext ctx)
    {
        bool syncingExp = false;

        // --- Right Column: Live MacGenieMeshCalculator Multi-Effect Warp Diagram ---
        var previewWidget = new GenieCurvePreviewWidget
        {
            Height = 220f,
            Progress = 0.46f,
            Effect = MacConfig.MinimizeEffect == MacWindowMinimizeEffect.None
                ? MacWindowMinimizeEffect.Genie
                : MacConfig.MinimizeEffect
        };

        var warpReadout = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void RefreshWarpReadout(float p, MacWindowMinimizeEffect visualEffect)
        {
            int pct = (int)Math.Round(p * 100f);
            MacWindowMinimizeEffect effective = visualEffect == MacWindowMinimizeEffect.None
                ? MacWindowMinimizeEffect.Genie
                : visualEffect;
            string modeName = ShowcaseWindowFactory.GetMinimizeEffectDisplayName(effective, compact: true);
            warpReadout.Text = DemoStrings.F(
                "动画进度 {0}% · {1}网格预览",
                "Progress {0}% · {1} mesh preview",
                pct,
                modeName);
        }

        RefreshWarpReadout(previewWidget.Progress, previewWidget.Effect);

        var warpSlider = new MacSlider(0d, 0.90d, previewWidget.Progress);
        warpSlider.ValueChanged += v =>
        {
            float p = (float)v;
            previewWidget.Progress = p;
            RefreshWarpReadout(p, previewWidget.Effect);
        };

        var rightCol = new MacStackPanel(MacOrientation.Vertical, 8f)
            .AddRange(previewWidget, warpSlider, warpReadout);

        // --- Left Column: Experimental Settings, Duration & System Tray Controls ---
        var badgesRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f).AddRange(
            new MacTag(DemoStrings.T("6 种最小化动效", "6 Minimize Modes"), MacTagColor.Purple, icon: MacIconGlyph.Sparkles),
            new MacTag(DemoStrings.T("实时网格求解", "Live Mesh Solver"), MacTagColor.Blue, icon: MacIconGlyph.Layers),
            new MacTag(DemoStrings.T("系统托盘", "System Tray"), MacTagColor.Green, icon: MacIconGlyph.Bell));

        var expCaption = new MacLabel(
            DemoStrings.T(
                "拖动右侧进度条可实时观察神奇效果、缩放、轻滑淡出、旋涡吸点与轻翻折的三角网格变形轨迹，并配合系统托盘快速触发预览。",
                "Scrub the progress slider to inspect real-time triangle-mesh geometry for Genie, Scale, Fade Slide, Suck Vortex, and Flip Collapse, paired with native system tray controls."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var genieSwitch = new MacSwitch(
            MacConfig.MinimizeEffect != MacWindowMinimizeEffect.None,
            DemoStrings.T("启用自定义最小化动画", "Enable Custom Minimize Effect"),
            ControlSize.Regular);
        genieSwitch.SnapAnimation();

        var modeLabel = new MacLabel(
            DemoStrings.T("最小化动画样式（6 种）", "Minimize Animation Style (6 Modes)"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        MacPopUpButton modePicker = ShowcaseWindowFactory.CreateMinimizeEffectPopUp(ControlSize.Small);

        int initialExpDurationMs = MathHelper.Clamp(MacConfig.MinimizeDurationMs, 120, 800);
        var durationLabel = new MacLabel(
            DemoStrings.F("动画时长：{0} 毫秒", "Duration: {0} ms", initialExpDurationMs),
            MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold
        };

        var durationSlider = new MacSlider(120d, 800d, initialExpDurationMs);

        var traySwitch = new MacSwitch(
            ctx.IsTrayIconVisible,
            DemoStrings.T("显示系统托盘图标", "Show System Tray Icon"),
            ControlSize.Small);
        traySwitch.SnapAnimation();

        var previewBtn = new MacPushButton(
            DemoStrings.T("立即预览最小化", "Preview Minimize"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        previewBtn.Clicked += () => ShowcaseWindowFactory.PlayMinimizeEffectPreview(ctx);

        var drawerBtn = new MacPushButton(
            DemoStrings.T("打开外观与设置", "Open Settings"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Settings
        };
        drawerBtn.Clicked += () => ctx.OpenDrawer();

        var trayToastBtn = new MacPushButton(
            DemoStrings.T("发送托盘通知", "Send Tray Notice"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Bell
        };
        trayToastBtn.Clicked += () => ctx.SendTrayNotification();

        var actionRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(previewBtn, drawerBtn, trayToastBtn);

        var trayPill = new ThemedSurfaceBox(traySwitch, cornerRadius: 9f, useSubtleTint: true)
        {
            Padding = new MacThickness(12f, 8f)
        };

        genieSwitch.Toggled += enabled =>
        {
            if (syncingExp) return;
            MacWindowMinimizeEffect next = enabled ? MacWindowMinimizeEffect.Genie : MacWindowMinimizeEffect.None;
            MacConfig.SetMinimizeEffect(next);
        };

        modePicker.SelectionChanged += opt =>
        {
            if (syncingExp || opt == null) return;
            if (Enum.TryParse<MacWindowMinimizeEffect>(opt.Value, ignoreCase: true, out MacWindowMinimizeEffect parsed))
                MacConfig.SetMinimizeEffect(parsed);
        };

        durationSlider.ValueChanged += v =>
        {
            int ms = MathHelper.Clamp((int)Math.Round(v), 120, 800);
            durationLabel.Text = DemoStrings.F("动画时长：{0} 毫秒", "Duration: {0} ms", ms);
            if (syncingExp) return;
            MacConfig.SetMinimizeEffect(MacConfig.MinimizeEffect, ms);
        };

        traySwitch.Toggled += visible =>
        {
            if (syncingExp) return;
            ctx.SetTrayIconVisible(visible);
        };

        ShowcaseWindowFactory.RegisterMinimizeEffectSync(ctx, (effect, ms) =>
        {
            if (syncingExp) return;
            syncingExp = true;
            try
            {
                genieSwitch.IsOn = effect != MacWindowMinimizeEffect.None;
                int targetIndex = ShowcaseWindowFactory.GetMinimizeEffectIndex(effect);
                if (modePicker.SelectedIndex != targetIndex)
                    modePicker.SelectedIndex = targetIndex;

                int clampedMs = MathHelper.Clamp(ms, 120, 800);
                durationSlider.Value = clampedMs;
                durationLabel.Text = DemoStrings.F("动画时长：{0} 毫秒", "Duration: {0} ms", clampedMs);

                MacWindowMinimizeEffect diagramEffect = effect == MacWindowMinimizeEffect.None
                    ? MacWindowMinimizeEffect.Genie
                    : effect;
                previewWidget.Effect = diagramEffect;
                RefreshWarpReadout(previewWidget.Progress, diagramEffect);
            }
            finally
            {
                syncingExp = false;
            }
        });

        ctx.RegisterExperimentalSync((_, _, trayOn) =>
        {
            if (syncingExp) return;
            syncingExp = true;
            try
            {
                traySwitch.IsOn = trayOn;
            }
            finally
            {
                syncingExp = false;
            }
        });

        var leftCol = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
            badgesRow,
            expCaption,
            genieSwitch,
            modeLabel,
            modePicker,
            durationLabel,
            durationSlider,
            actionRow,
            trayPill);

        return new MacCard(
            DemoStrings.T("窗口最小化动画与系统托盘", "Window Minimize Effects & System Tray"),
            DemoStrings.T(
                "开启后窗口最小化与还原会呈现柔和的曲线缩放动画，并支持系统托盘通知",
                "Smooth curved minimize/restore animations with system tray notifications"))
        {
            Content = DemoChrome.CreateWeightedTwoColumnGrid(leftCol, rightCol, 1.25f, 0.95f, 18f)
        };
    }

    // =========================================================================
    // Helpers
    // =========================================================================

    private static float ToFloat(object? value, float fallback)
    {
        if (value is float f) return f;
        if (value is double d) return (float)d;
        if (value is int i) return i;
        if (value is decimal dec) return (float)dec;
        if (value is string s && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
            return parsed;
        return fallback;
    }

    // =========================================================================
    // Custom Visual 1: Live MacGenieMeshCalculator S-Curve Preview Widget
    // =========================================================================
    private sealed class GenieCurvePreviewWidget : MacElement
    {
        private float _progress = 0.46f;
        private MacWindowMinimizeEffect _effect = MacWindowMinimizeEffect.Genie;

        public GenieCurvePreviewWidget()
        {
            Height = 220f;
            IsHitTestVisible = false;
        }

        public float Progress
        {
            get => _progress;
            set
            {
                float clamped = MathHelper.Clamp(value, 0f, 0.95f);
                if (MathHelper.Approximately(_progress, clamped)) return;
                _progress = clamped;
                InvalidateVisual();
            }
        }

        public MacWindowMinimizeEffect Effect
        {
            get => _effect;
            set
            {
                if (_effect == value) return;
                _effect = value;
                InvalidateVisual();
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float w = float.IsInfinity(availableSize.Width) ? 340f : availableSize.Width;
            return new MacSize(w, Height ?? 220f);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacCornerRadius corner = new(12f);

            canvas.Save();
            canvas.ClipRoundRect(Bounds, corner, squircle: true);

            // 1. Miniature macOS Sequoia aurora wallpaper backdrop
            var wallpaperGrad = new MacLinearGradientBrush(
                new MacPoint(0f, 0f),
                new MacPoint(1f, 1f),
                new[]
                {
                    new MacGradientStop(0f, theme.IsDark ? MacColor.FromHex("#0A1530") : MacColor.FromHex("#152B61")),
                    new MacGradientStop(0.50f, theme.IsDark ? MacColor.FromHex("#242254") : MacColor.FromHex("#3A3882")),
                    new MacGradientStop(1f, theme.IsDark ? MacColor.FromHex("#1A3548") : MacColor.FromHex("#2B5C78"))
                });
            canvas.DrawRect(Bounds, wallpaperGrad);

            // Ambient aurora blooms
            canvas.DrawEllipse(
                new MacRect(Bounds.X - Bounds.Width * 0.12f, Bounds.Y - 24f, Bounds.Width * 0.70f, Bounds.Height * 0.72f),
                new MacSolidBrush(MacColor.FromHex("#38BDF8").WithOpacity(0.20)));
            canvas.DrawEllipse(
                new MacRect(Bounds.Right - Bounds.Width * 0.56f, Bounds.Y + Bounds.Height * 0.24f, Bounds.Width * 0.68f, Bounds.Height * 0.76f),
                new MacSolidBrush(MacColor.FromHex("#C084FC").WithOpacity(0.22)));

            // 2. Miniature top macOS menu bar strip
            MacRect menuBar = new(Bounds.X, Bounds.Y, Bounds.Width, 15f);
            canvas.DrawRect(menuBar, new MacSolidBrush(MacColor.FromRgba(12, 16, 28, 0.38)));

            // Tiny status dots on right of menu bar
            for (int i = 0; i < 3; i++)
            {
                float dotX = Bounds.Right - 14f - i * 8f;
                canvas.DrawEllipse(
                    new MacRect(dotX, Bounds.Y + 5.5f, 4f, 4f),
                    new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.55)));
            }

            // 3. Miniature macOS Dock capsule at bottom
            float dockW = MathHelper.Clamp(Bounds.Width * 0.64f, 128f, 210f);
            float dockH = 22f;
            MacRect dockRect = new(
                Bounds.X + (Bounds.Width - dockW) * 0.5f,
                Bounds.Bottom - dockH - 8f,
                dockW,
                dockH);

            canvas.DrawRoundRect(
                dockRect,
                new MacCornerRadius(8f),
                new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.20)),
                stroke: MacColor.FromRgba(255, 255, 255, 0.36),
                strokeWidth: 0.85f,
                squircle: true);

            MacColor[] dockAppColors =
            {
                MacColor.FromHex("#0A84FF"),
                MacColor.FromHex("#30D158"),
                MacColor.FromHex("#FF9F0A"),
                MacColor.FromHex("#BF5AF2"),
                MacColor.FromHex("#FF375F")
            };

            const int dockIconCount = 5;
            const int targetSlotIndex = 3;
            float iconSize = 13f;
            float iconGap = 8f;
            float totalIconsW = dockIconCount * iconSize + (dockIconCount - 1) * iconGap;
            float firstIconX = dockRect.X + (dockRect.Width - totalIconsW) * 0.5f;
            float iconY = dockRect.Y + (dockRect.Height - iconSize) * 0.5f;
            MacRect targetDockRect = MacRect.Empty;

            for (int i = 0; i < dockIconCount; i++)
            {
                MacRect slot = new(firstIconX + i * (iconSize + iconGap), iconY, iconSize, iconSize);
                if (i == targetSlotIndex)
                    targetDockRect = new MacRect(slot.X - 3f, slot.Y - 1f, slot.Width + 6f, slot.Height + 2f);

                canvas.DrawRoundRect(
                    slot,
                    new MacCornerRadius(3.8f),
                    new MacSolidBrush(dockAppColors[i].WithOpacity(i == targetSlotIndex ? 0.95 : 0.72)),
                    stroke: i == targetSlotIndex ? MacColor.White.WithOpacity(0.90) : MacColor.FromRgba(255, 255, 255, 0.30),
                    strokeWidth: i == targetSlotIndex ? 1.15f : 0.6f,
                    squircle: true);
            }

            // 4. Source unwarped window rectangle (faint dashed-style reference ghost)
            float srcW = MathHelper.Clamp(Bounds.Width * 0.54f, 118f, 186f);
            float srcH = MathHelper.Clamp(Bounds.Height * 0.48f, 84f, 108f);
            MacRect sourceRect = new(
                Bounds.X + (Bounds.Width - srcW) * 0.34f,
                menuBar.Bottom + 14f,
                srcW,
                srcH);

            canvas.DrawRoundRect(
                sourceRect,
                new MacCornerRadius(8f),
                new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.04)),
                stroke: MacColor.FromRgba(255, 255, 255, 0.24),
                strokeWidth: 0.85f,
                squircle: true);

            // 5. Render real MacGenieMeshCalculator warped geometry for all animated minimize modes!
            MacWindowMinimizeEffect effectiveVisualEffect = _effect == MacWindowMinimizeEffect.None
                ? MacWindowMinimizeEffect.Genie
                : _effect;
            float opacity = MacGenieMeshCalculator.EvaluateOpacity(effectiveVisualEffect, _progress);

            if (effectiveVisualEffect == MacWindowMinimizeEffect.Scale ||
                effectiveVisualEffect == MacWindowMinimizeEffect.FadeSlide)
            {
                RenderRectPreview(canvas, sourceRect, targetDockRect, effectiveVisualEffect, opacity);
            }
            else
            {
                RenderWarpedMeshPreview(canvas, sourceRect, targetDockRect, effectiveVisualEffect, opacity);
            }

            // 6. Top-right live progress badge
            string shortEffectTag = effectiveVisualEffect switch
            {
                MacWindowMinimizeEffect.Scale => DemoStrings.T("缩放", "Scale"),
                MacWindowMinimizeEffect.FadeSlide => DemoStrings.T("轻滑", "FadeSlide"),
                MacWindowMinimizeEffect.Suck => DemoStrings.T("旋涡", "Suck"),
                MacWindowMinimizeEffect.FlipCollapse => DemoStrings.T("翻折", "Flip"),
                _ => DemoStrings.T("神奇", "Genie")
            };
            string badgeText = string.Format(
                CultureInfo.InvariantCulture,
                "{0} · {1}%",
                shortEffectTag,
                (int)Math.Round(_progress * 100f));
            MacRect badgeRect = new(Bounds.Right - 114f, menuBar.Bottom + 7f, 104f, 20f);
            canvas.DrawRoundRect(
                badgeRect,
                new MacCornerRadius(10f),
                new MacSolidBrush(MacColor.FromRgba(12, 18, 34, 0.56)),
                stroke: MacColor.FromRgba(255, 255, 255, 0.24),
                strokeWidth: 0.75f,
                squircle: false);

            MacTextStyle badgeStyle = theme.Typography.Caption2 with
            {
                FontSize = 10f,
                Weight = MacFontWeight.SemiBold,
                Color = MacColor.White,
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText(badgeText, badgeRect, badgeStyle);

            canvas.Restore();

            // Outer hairline border
            MacColor rim = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.16)
                : MacColor.FromRgba(0, 0, 0, 0.12);
            canvas.DrawRoundRect(Bounds, corner, fill: null, stroke: ApplyElementOpacity(rim), strokeWidth: 1f, squircle: true);
        }

        private void RenderRectPreview(
            IMacCanvas canvas,
            MacRect src,
            MacRect dst,
            MacWindowMinimizeEffect effect,
            float opacity)
        {
            var geom = new MacGenieGeometry(Bounds, src, dst, MacDockEdge.Bottom);
            MacGenieMeshCalculator.BuildTriangleMesh(
                geom,
                effect,
                _progress,
                cols: 1,
                rows: 1,
                textureWidth: 1f,
                textureHeight: 1f,
                out MacPoint[] positions,
                out _,
                out _,
                out _);

            MacRect scaled = positions.Length >= 4
                ? new MacRect(
                    positions[0].X,
                    positions[0].Y,
                    Math.Max(1f, positions[1].X - positions[0].X),
                    Math.Max(1f, positions[2].Y - positions[0].Y))
                : MacGenieMeshCalculator.EvaluateScaleRect(src, dst, _progress);

            // Guide lines connecting source corners to scaled rect
            MacColor guideCol = MacColor.FromRgba(125, 211, 252, 0.35);
            canvas.DrawLine(new MacPoint(src.Left, src.Top), new MacPoint(scaled.Left, scaled.Top), guideCol, 0.8f);
            canvas.DrawLine(new MacPoint(src.Right, src.Top), new MacPoint(scaled.Right, scaled.Top), guideCol, 0.8f);
            canvas.DrawLine(new MacPoint(src.Left, src.Bottom), new MacPoint(scaled.Left, scaled.Bottom), guideCol, 0.8f);
            canvas.DrawLine(new MacPoint(src.Right, src.Bottom), new MacPoint(scaled.Right, scaled.Bottom), guideCol, 0.8f);

            MacCornerRadius r = new(Math.Max(3f, scaled.Width * 0.055f));
            var fill = MacLinearGradientBrush.Vertical(
                MacColor.FromRgba(96, 186, 255, 0.44 * opacity),
                MacColor.FromRgba(168, 120, 255, 0.30 * opacity));

            canvas.DrawRoundRect(
                scaled,
                r,
                fill,
                stroke: MacColor.FromRgba(224, 242, 254, 0.88 * opacity),
                strokeWidth: 1.25f,
                squircle: true);

            // Mini traffic lights scaled cleanly
            if (scaled.Width > 32f && scaled.Height > 18f)
            {
                float d = MathHelper.Clamp(scaled.Width * 0.042f, 2.2f, 4.8f);
                float ty = scaled.Top + Math.Max(3.5f, scaled.Height * 0.075f);
                MacColor[] lights =
                {
                    MacColor.FromHex("#FF5F57"),
                    MacColor.FromHex("#FEBC2E"),
                    MacColor.FromHex("#28C840")
                };
                for (int i = 0; i < 3; i++)
                {
                    float tx = scaled.Left + Math.Max(4f, scaled.Width * 0.06f) + i * (d + 2.4f);
                    canvas.DrawEllipse(new MacRect(tx, ty, d, d), new MacSolidBrush(lights[i].WithOpacity(opacity)));
                }
            }
        }

        private void RenderWarpedMeshPreview(
            IMacCanvas canvas,
            MacRect src,
            MacRect dst,
            MacWindowMinimizeEffect effect,
            float opacity)
        {
            const int cols = 8;
            const int rows = 14;
            int stride = cols + 1;

            var geom = new MacGenieGeometry(Bounds, src, dst, MacDockEdge.Bottom);
            MacGenieMeshCalculator.BuildTriangleMesh(
                geom,
                effect,
                _progress,
                cols,
                rows,
                textureWidth: 1f,
                textureHeight: 1f,
                out MacPoint[] positions,
                out _,
                out _,
                out _);

            if (positions.Length < stride * (rows + 1))
                return;

            MacPoint VertexAt(int r, int c) => positions[r * stride + c];

            // 1. Build closed outer silhouette polygon
            var silhouette = new MacVectorPath();
            MacPoint p0 = VertexAt(0, 0);
            silhouette.MoveTo(p0.X, p0.Y);

            for (int c = 1; c <= cols; c++)
            {
                MacPoint pt = VertexAt(0, c);
                silhouette.LineTo(pt.X, pt.Y);
            }
            for (int r = 1; r <= rows; r++)
            {
                MacPoint pt = VertexAt(r, cols);
                silhouette.LineTo(pt.X, pt.Y);
            }
            for (int c = cols - 1; c >= 0; c--)
            {
                MacPoint pt = VertexAt(rows, c);
                silhouette.LineTo(pt.X, pt.Y);
            }
            for (int r = rows - 1; r >= 1; r--)
            {
                MacPoint pt = VertexAt(r, 0);
                silhouette.LineTo(pt.X, pt.Y);
            }
            silhouette.Close();

            var glassFill = MacLinearGradientBrush.Vertical(
                MacColor.FromRgba(96, 186, 255, 0.44 * opacity),
                MacColor.FromRgba(168, 120, 255, 0.28 * opacity));
            canvas.DrawPath(silhouette, glassFill, stroke: null, strokeWidth: 0f);

            // 2. Warped miniature titlebar band (top ~21% of rows)
            const int titleRow = 3;
            var titleBand = new MacVectorPath();
            titleBand.MoveTo(p0.X, p0.Y);
            for (int c = 1; c <= cols; c++)
            {
                MacPoint pt = VertexAt(0, c);
                titleBand.LineTo(pt.X, pt.Y);
            }
            for (int r = 1; r <= titleRow; r++)
            {
                MacPoint pt = VertexAt(r, cols);
                titleBand.LineTo(pt.X, pt.Y);
            }
            for (int c = cols - 1; c >= 0; c--)
            {
                MacPoint pt = VertexAt(titleRow, c);
                titleBand.LineTo(pt.X, pt.Y);
            }
            for (int r = titleRow - 1; r >= 1; r--)
            {
                MacPoint pt = VertexAt(r, 0);
                titleBand.LineTo(pt.X, pt.Y);
            }
            titleBand.Close();
            canvas.DrawPath(titleBand, new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.20 * opacity)));

            // 3. Interior warped mesh grid lines (vertical iso-columns & horizontal iso-rows)
            MacColor meshStroke = MacColor.FromRgba(186, 230, 253, 0.48 * opacity);
            for (int c = 1; c < cols; c++)
            {
                var colPath = new MacVectorPath();
                for (int r = 0; r <= rows; r++)
                {
                    MacPoint pt = VertexAt(r, c);
                    if (r == 0) colPath.MoveTo(pt.X, pt.Y);
                    else colPath.LineTo(pt.X, pt.Y);
                }
                canvas.DrawPath(colPath, fill: null, stroke: meshStroke, strokeWidth: 0.75f);
            }

            for (int r = 1; r < rows; r += 2)
            {
                var rowPath = new MacVectorPath();
                for (int c = 0; c <= cols; c++)
                {
                    MacPoint pt = VertexAt(r, c);
                    if (c == 0) rowPath.MoveTo(pt.X, pt.Y);
                    else rowPath.LineTo(pt.X, pt.Y);
                }
                canvas.DrawPath(rowPath, fill: null, stroke: meshStroke, strokeWidth: 0.70f);
            }

            // 4. Outer crisp specular glass silhouette stroke
            canvas.DrawPath(
                silhouette,
                fill: null,
                stroke: MacColor.FromRgba(224, 242, 254, 0.90 * opacity),
                strokeWidth: 1.3f,
                roundCap: true);

            // 5. Warped miniature red / amber / green traffic lights along row 1
            MacPoint rowL = VertexAt(1, 0);
            MacPoint rowR = VertexAt(1, cols);
            float dxSpan = rowR.X - rowL.X;
            float dySpan = rowR.Y - rowL.Y;
            float rowSpan = (float)Math.Sqrt(dxSpan * dxSpan + dySpan * dySpan);
            if (rowSpan > 26f)
            {
                float dotD = MathHelper.Clamp(rowSpan * 0.036f, 2.5f, 5.0f);
                MacColor[] lights =
                {
                    MacColor.FromHex("#FF5F57"),
                    MacColor.FromHex("#FEBC2E"),
                    MacColor.FromHex("#28C840")
                };
                float[] uPositions = { 0.08f, 0.145f, 0.21f };
                for (int i = 0; i < 3; i++)
                {
                    float colF = uPositions[i] * cols;
                    int c0 = MathHelper.Clamp((int)Math.Floor(colF), 0, cols - 1);
                    float frac = colF - c0;
                    MacPoint a = VertexAt(1, c0);
                    MacPoint b = VertexAt(1, c0 + 1);
                    float px = MathHelper.Lerp(a.X, b.X, frac);
                    float py = MathHelper.Lerp(a.Y, b.Y, frac);
                    canvas.DrawEllipse(
                        new MacRect(px - dotD * 0.5f, py - dotD * 0.5f, dotD, dotD),
                        new MacSolidBrush(lights[i].WithOpacity(opacity)));
                }
            }
        }
    }

    // =========================================================================
    // Custom Visual 5: Theme-Reactive Squircle Surface Container
    // =========================================================================
    private sealed class ThemedSurfaceBox : MacElement
    {
        private readonly float _cornerRadius;
        private readonly bool _useSubtleTint;
        private readonly bool _drawBorder;

        public ThemedSurfaceBox(MacElement content, float cornerRadius = 10f, bool useSubtleTint = false, bool drawBorder = true)
        {
            _cornerRadius = cornerRadius;
            _useSubtleTint = useSubtleTint;
            _drawBorder = drawBorder;
            AddChild(content);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacColor fill = _useSubtleTint
                ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.045) : MacColor.FromRgba(0, 0, 0, 0.028))
                : (theme.IsDark ? MacColor.FromRgba(30, 32, 39, 0.85) : MacColor.FromRgba(255, 255, 255, 0.88));

            if (_cornerRadius > 0.1f)
            {
                canvas.DrawRoundRect(
                    Bounds,
                    new MacCornerRadius(_cornerRadius),
                    new MacSolidBrush(ApplyElementOpacity(fill)),
                    stroke: null,
                    strokeWidth: 0f,
                    squircle: true);
            }
            else
            {
                canvas.DrawRect(
                    Bounds,
                    new MacSolidBrush(ApplyElementOpacity(fill)),
                    stroke: null,
                    strokeWidth: 0f);
            }
        }

        protected override void RenderChildren(IMacCanvas canvas)
        {
            if (ClipToBounds && _cornerRadius > 0.1f && !Bounds.IsEmpty)
            {
                canvas.Save();
                try
                {
                    canvas.ClipRoundRect(Bounds, new MacCornerRadius(_cornerRadius), squircle: true);
                    base.RenderChildren(canvas);
                }
                finally
                {
                    canvas.Restore();
                }
            }
            else
            {
                base.RenderChildren(canvas);
            }

            if (_drawBorder && !Bounds.IsEmpty)
            {
                MacTheme theme = EffectiveTheme;
                MacColor border = theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.12) : theme.BorderLow;
                if (_cornerRadius > 0.1f)
                {
                    canvas.DrawRoundRect(
                        Bounds,
                        new MacCornerRadius(_cornerRadius),
                        fill: null,
                        stroke: ApplyElementOpacity(border),
                        strokeWidth: 1f,
                        squircle: true);
                }
                else
                {
                    canvas.DrawRect(
                        Bounds,
                        fill: null,
                        stroke: ApplyElementOpacity(border),
                        strokeWidth: 1f);
                }
            }
        }
    }
}
