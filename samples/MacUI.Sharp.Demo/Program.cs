using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Demo.Pages;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using SkiaSharp;

namespace MacUI.Sharp.Demo;

public static class Program
{
    private const int LiveSmokeMinMs = 150;
    private const int LiveSmokeMaxMs = 15000;
    private const int LiveSmokeDefaultFallbackMs = 500;
    private const int LiveSmokeCloseGraceMs = 400;
    private const int LiveSmokeWatchdogExtraMs = 8000;

    [STAThread]
    public static int Main(string[] args)
    {
        MacDesktopApp.EnsurePlatformRegistered();

        var options = ParseArgs(args ?? Array.Empty<string>());

        if (options.ShowHelp)
        {
            PrintUsage();
            return 0;
        }

        if (!string.IsNullOrWhiteSpace(options.ScreenshotAllDir))
        {
            return RunHeadlessScreenshotAll(options);
        }

        if (!string.IsNullOrWhiteSpace(options.ScreenshotGeniePath))
        {
            return RunHeadlessGenieScreenshot(options);
        }

        if (!string.IsNullOrWhiteSpace(options.ScreenshotPath))
        {
            return RunHeadlessScreenshot(options);
        }

        return RunInteractiveDesktopWindow(options);
    }

    private static int RunHeadlessScreenshot(DemoCliOptions options)
    {
        const float retinaDpiScale = 2.0f;
        var logicalSize = new MacSize(options.Width, options.Height);
        string backendLabel = "Skia 2x Retina Snapshot";

        MacConfig.SetPerformanceMode(options.PerformanceMode);
        MacConfig.SetFrameRateLimit(options.FrameRateMode, options.TargetFps);

        MacWindowRoot root = ShowcaseWindowFactory.Create(
            initialMode: options.ThemeMode,
            initialStyle: options.VisualStyle,
            initialAccent: options.AccentColor,
            initialPage: options.Page,
            backendLabel: backendLabel,
            initialLanguage: options.Language,
            showPerformanceHud: options.ShowHud,
            enableDevTools: options.EnableDevTools,
            openDevTools: options.EnableDevTools);

        ShowcaseWindowFactory.SnapAllAnimations(root);
        root.StepAnimations(0.42);

        SkiaSnapshotExporter.RenderToPngFile(
            options.ScreenshotPath!,
            logicalSize,
            retinaDpiScale,
            (canvas, size) =>
            {
                if (canvas is SkiaMacCanvas skiaCanvas)
                    skiaCanvas.PerformanceMode = options.PerformanceMode;

                if (options.ShowHud || options.EnableDevTools)
                {
                    // Warm-up pass populates MacWindowRoot.Telemetry before painting the HUD or DevTools overlay.
                    root.RenderToCanvas(canvas, size);
                    root.InvalidateVisual(null);
                }

                root.RenderToCanvas(canvas, size);
            });

        Console.WriteLine(
            $"Saved Retina snapshot ({(int)(options.Width * retinaDpiScale)}x{(int)(options.Height * retinaDpiScale)} px, perf={options.PerformanceMode}, hud={options.ShowHud}, devtools={options.EnableDevTools}) -> {options.ScreenshotPath}");
        return 0;
    }

    private static int RunHeadlessScreenshotAll(DemoCliOptions options)
    {
        const float retinaDpiScale = 2.0f;
        var logicalSize = new MacSize(options.Width, options.Height);
        string backendLabel = "Skia 2x Retina Snapshot";
        string outputDir = options.ScreenshotAllDir!;

        MacConfig.SetPerformanceMode(options.PerformanceMode);
        MacConfig.SetFrameRateLimit(options.FrameRateMode, options.TargetFps);

        Directory.CreateDirectory(outputDir);

        IReadOnlyList<string> allPages = ShowcaseWindowFactory.AllPageIds;
        for (int i = 0; i < allPages.Count; i++)
        {
            string pageId = allPages[i];
            string outputPath = Path.Combine(outputDir, $"page-{pageId}.png");

            MacWindowRoot root = ShowcaseWindowFactory.Create(
                initialMode: options.ThemeMode,
                initialStyle: options.VisualStyle,
                initialAccent: options.AccentColor,
                initialPage: pageId,
                backendLabel: backendLabel,
                initialLanguage: options.Language,
                showPerformanceHud: options.ShowHud,
                enableDevTools: options.EnableDevTools,
                openDevTools: options.EnableDevTools);

            ShowcaseWindowFactory.SnapAllAnimations(root);
            root.StepAnimations(0.42);

            SkiaSnapshotExporter.RenderToPngFile(
                outputPath,
                logicalSize,
                retinaDpiScale,
                (canvas, size) =>
                {
                    if (canvas is SkiaMacCanvas skiaCanvas)
                        skiaCanvas.PerformanceMode = options.PerformanceMode;

                    if (options.ShowHud || options.EnableDevTools)
                    {
                        root.RenderToCanvas(canvas, size);
                        root.InvalidateVisual(null);
                    }

                    root.RenderToCanvas(canvas, size);
                });

            Console.WriteLine(
                $"[{i + 1:00}/{allPages.Count:00}] Saved {pageId} ({(int)(options.Width * retinaDpiScale)}x{(int)(options.Height * retinaDpiScale)} px) -> {outputPath}");
        }

        Console.WriteLine($"Exported all {allPages.Count} Retina Studio pages into {outputDir}");
        return 0;
    }

    private static int RunHeadlessGenieScreenshot(DemoCliOptions options)
    {
        const float retinaDpiScale = 2.0f;
        const float genieProgress = 0.45f;

        float desktopW = Math.Max(options.Width, 1280);
        float desktopH = Math.Max(options.Height, 820);
        float winW = (float)Math.Round(desktopW * 0.78f);
        float winH = (float)Math.Round(desktopH * 0.76f);

        MacWindowMinimizeEffect effect = options.InitialMinimizeEffect == MacWindowMinimizeEffect.Scale
            ? MacWindowMinimizeEffect.Scale
            : MacWindowMinimizeEffect.Genie;

        string backendLabel = "Skia 2x Retina · Genie Effect";
        MacConfig.SetPerformanceMode(options.PerformanceMode);
        MacConfig.SetFrameRateLimit(options.FrameRateMode, options.TargetFps);

        MacWindowRoot root = ShowcaseWindowFactory.Create(
            initialMode: options.ThemeMode,
            initialStyle: options.VisualStyle,
            initialAccent: options.AccentColor,
            initialPage: options.Page,
            backendLabel: backendLabel,
            initialLanguage: options.Language,
            showPerformanceHud: options.ShowHud,
            enableDevTools: options.EnableDevTools,
            openDevTools: options.EnableDevTools);

        ShowcaseWindowFactory.SnapAllAnimations(root);
        root.StepAnimations(0.42);

        MacTheme theme = root.Theme;

        int winPxW = Math.Max(1, (int)Math.Ceiling(winW * retinaDpiScale));
        int winPxH = Math.Max(1, (int)Math.Ceiling(winH * retinaDpiScale));
        int deskPxW = Math.Max(1, (int)Math.Ceiling(desktopW * retinaDpiScale));
        int deskPxH = Math.Max(1, (int)Math.Ceiling(desktopH * retinaDpiScale));

        using SKImage windowSnapshot = RenderWindowSnapshot(root, winW, winH, winPxW, winPxH, retinaDpiScale, options.PerformanceMode);
        using SkiaSurfaceHost deskHost = SkiaSurfaceHost.CreateSoftware(deskPxW, deskPxH);
        deskHost.ApplyPerformanceMode(options.PerformanceMode);
        using SkiaMacCanvas canvas = deskHost.CreateCanvas();

        canvas.Save();
        canvas.Scale(retinaDpiScale, retinaDpiScale);

        // 1. Authentic macOS Sequoia / Tahoe Aurora Wallpaper Backdrop
        DrawMacDesktopWallpaper(canvas, desktopW, desktopH, theme);

        // 2. Top macOS Translucent Menu Bar
        DrawMacDesktopMenuBar(canvas, desktopW, theme, effect, genieProgress);

        // 3. Bottom Floating Liquid Glass Dock with target minimized-window slot
        MacRect dockTargetRect = DrawMacDesktopDock(canvas, desktopW, desktopH, theme);

        // 4. Live MacGenieEffectRenderer warping the 2x Retina Studio window snapshot at p = 0.45
        var sourceRect = new MacRect((desktopW - winW) * 0.5f, 48f, winW, winH);
        var geometry = new MacGenieGeometry(
            new MacRect(0f, 0f, desktopW, desktopH),
            sourceRect,
            dockTargetRect,
            MacDockEdge.Bottom);

        MacGenieEffectRenderer.RenderFrameToCanvas(
            canvas.NativeCanvas,
            windowSnapshot,
            geometry,
            effect,
            progress: genieProgress,
            cols: 32,
            rows: 44,
            drawShadow: true);

        // 5. Crisp floating telemetry caption badge
        DrawGenieCaptionBadge(canvas, desktopH, theme, effect, genieProgress);

        canvas.Restore();
        deskHost.Flush();

        string fullPath = Path.GetFullPath(options.ScreenshotGeniePath!);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        using SKImage finalSnapshot = deskHost.Surface.Snapshot();
        using SKData? encoded = finalSnapshot.Encode(SKEncodedImageFormat.Png, 100);
        if (encoded == null)
            throw new InvalidOperationException("Failed to encode Genie Effect demonstration PNG.");

        File.WriteAllBytes(fullPath, encoded.ToArray());

        Console.WriteLine(
            $"Saved Genie Effect Retina demonstration ({deskPxW}x{deskPxH} px, effect={effect}, p={genieProgress:0.00}) -> {fullPath}");
        return 0;
    }

    private static SKImage RenderWindowSnapshot(
        MacWindowRoot root,
        float logicalW,
        float logicalH,
        int pxW,
        int pxH,
        float dpiScale,
        MacPerformanceMode performanceMode)
    {
        using SkiaSurfaceHost winHost = SkiaSurfaceHost.CreateSoftware(pxW, pxH);
        winHost.ApplyPerformanceMode(performanceMode);
        using SkiaMacCanvas winCanvas = winHost.CreateCanvas();

        winCanvas.Save();
        winCanvas.Scale(dpiScale, dpiScale);
        winCanvas.ClipRoundRect(new MacRect(0f, 0f, logicalW, logicalH), new MacCornerRadius(14f), squircle: true);
        root.RenderToCanvas(winCanvas, new MacSize(logicalW, logicalH));
        winCanvas.Restore();
        winHost.Flush();

        return winHost.Surface.Snapshot();
    }

    private static void DrawMacDesktopWallpaper(IMacCanvas canvas, float w, float h, MacTheme theme)
    {
        var fullRect = new MacRect(0f, 0f, w, h);
        MacColor topLeft = theme.IsDark ? MacColor.FromHex("#071127") : MacColor.FromHex("#1A3568");
        MacColor mid = theme.IsDark ? MacColor.FromHex("#1A1740") : MacColor.FromHex("#4B3B8C");
        MacColor bottomRight = theme.IsDark ? MacColor.FromHex("#0F2A38") : MacColor.FromHex("#205A7E");

        var bgBrush = new MacLinearGradientBrush(
            new MacPoint(0f, 0f),
            new MacPoint(1f, 1f),
            new[]
            {
                new MacGradientStop(0f, topLeft),
                new MacGradientStop(0.52f, mid),
                new MacGradientStop(1f, bottomRight)
            });
        canvas.DrawRect(fullRect, bgBrush);

        void DrawAuroraBloom(float cx, float cy, float rx, float ry, MacColor color, double peakAlpha)
        {
            const int layers = 7;
            for (int i = layers; i >= 1; i--)
            {
                float scale = 0.28f + 0.72f * (i / (float)layers);
                double alpha = (peakAlpha / layers) * (1.40 - 0.55 * (i / (float)layers));
                canvas.DrawEllipse(
                    new MacRect(cx - rx * scale, cy - ry * scale, rx * 2f * scale, ry * 2f * scale),
                    new MacSolidBrush(color.WithOpacity(alpha)));
            }
        }

        DrawAuroraBloom(w * 0.18f, h * 0.24f, w * 0.42f, h * 0.44f, MacColor.FromHex("#38BDF8"), theme.IsDark ? 0.44 : 0.52);
        DrawAuroraBloom(w * 0.78f, h * 0.28f, w * 0.38f, h * 0.42f, MacColor.FromHex("#C084FC"), theme.IsDark ? 0.42 : 0.48);
        DrawAuroraBloom(w * 0.62f, h * 0.74f, w * 0.44f, h * 0.36f, MacColor.FromHex("#FB7185"), theme.IsDark ? 0.34 : 0.42);
        DrawAuroraBloom(w * 0.26f, h * 0.78f, w * 0.36f, h * 0.32f, MacColor.FromHex("#34D399"), theme.IsDark ? 0.28 : 0.34);
    }

    private static void DrawMacDesktopMenuBar(
        IMacCanvas canvas,
        float desktopW,
        MacTheme theme,
        MacWindowMinimizeEffect effect,
        float progress)
    {
        var barRect = new MacRect(0f, 0f, desktopW, 28f);
        var barGlass = new MacBackdropBlurStyle(
            BlurRadius: 22f,
            TintColor: MacColor.FromRgba(15, 20, 35, 0.36),
            SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.16),
            BorderThickness: 0.75f,
            NoiseOpacity: 0.02f,
            TopSpecularHighlight: null);

        canvas.DrawBackdropBlur(barRect, new MacCornerRadius(0f), barGlass, squircle: false);
        canvas.DrawLine(
            new MacPoint(0f, 28f),
            new MacPoint(desktopW, 28f),
            MacColor.FromRgba(255, 255, 255, 0.14),
            0.8f,
            roundCap: false);

        MacTextStyle boldMenu = theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            MacColor.White.WithOpacity(0.95),
            MacTextAlignment.Start) with
        {
            FontSize = 12.5f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        MacTextStyle normalMenu = boldMenu with
        {
            Weight = MacFontWeight.Regular,
            Color = MacColor.White.WithOpacity(0.86)
        };

        canvas.DrawText(DemoStrings.T("MacUI.Sharp 示例", "MacUI.Sharp Demo"), new MacRect(18f, 0f, 150f, 28f), boldMenu);
        canvas.DrawText(
            DemoStrings.T("文件    编辑    视图    窗口    实验功能    帮助", "File    Edit    View    Window    Experimental    Help"),
            new MacRect(166f, 0f, 440f, 28f),
            normalMenu);

        string statusRight = DemoStrings.F(
            "{0}预览 · 进度 {1}%",
            "{0} Preview · {1}%",
            effect == MacWindowMinimizeEffect.Scale ? DemoStrings.T("缩放效果", "Scale") : DemoStrings.T("神奇效果", "Genie"),
            (int)Math.Round(progress * 100f));

        canvas.DrawText(
            statusRight,
            new MacRect(desktopW - 340f, 0f, 322f, 28f),
            normalMenu with { Alignment = MacTextAlignment.End });
    }

    private static MacRect DrawMacDesktopDock(IMacCanvas canvas, float desktopW, float desktopH, MacTheme theme)
    {
        const float dockW = 480f;
        const float dockH = 58f;
        float dockX = (desktopW - dockW) * 0.5f;
        float dockY = desktopH - dockH - 12f;
        var dockRect = new MacRect(dockX, dockY, dockW, dockH);
        var dockCorner = new MacCornerRadius(18f);

        canvas.DrawShadow(
            dockRect,
            dockCorner,
            new MacBoxShadow(0f, 10f, 28f, 0f, MacColor.FromRgba(0, 0, 0, 0.38)),
            squircle: true);

        var dockGlass = new MacBackdropBlurStyle(
            BlurRadius: 28f,
            TintColor: MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.16 : 0.28),
            SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.42),
            BorderThickness: 1.0f,
            NoiseOpacity: 0.025f,
            TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.55));

        canvas.DrawBackdropBlur(dockRect, dockCorner, dockGlass, squircle: true);
        canvas.DrawRoundRect(dockRect, dockCorner, fill: null, stroke: MacColor.FromRgba(255, 255, 255, 0.36), strokeWidth: 1f, squircle: true);

        MacColor[] iconTops =
        {
            MacColor.FromHex("#38BDF8"),
            MacColor.FromHex("#60A5FA"),
            MacColor.FromHex("#4ADE80"),
            MacColor.FromHex("#818CF8"),
            MacColor.FromHex("#FB7185"),
            MacColor.FromHex("#FBBF24")
        };
        MacColor[] iconBottoms =
        {
            MacColor.FromHex("#0284C7"),
            MacColor.FromHex("#2563EB"),
            MacColor.FromHex("#16A34A"),
            MacColor.FromHex("#4F46E5"),
            MacColor.FromHex("#E11D48"),
            MacColor.FromHex("#D97706")
        };

        const float tileSize = 40f;
        const float tileGap = 11f;
        float cursorX = dockX + 16f;
        float tileY = dockY + (dockH - tileSize) * 0.5f;

        for (int i = 0; i < iconTops.Length; i++)
        {
            var tileRect = new MacRect(cursorX, tileY, tileSize, tileSize);
            canvas.DrawRoundRect(
                tileRect,
                new MacCornerRadius(10f),
                MacLinearGradientBrush.Vertical(iconTops[i], iconBottoms[i]),
                stroke: MacColor.FromRgba(255, 255, 255, 0.35),
                strokeWidth: 0.8f,
                squircle: true);
            cursorX += tileSize + tileGap;
        }

        // Dock divider separating apps from minimized window slots
        float dividerX = cursorX + 2f;
        canvas.DrawLine(
            new MacPoint(dividerX, dockY + 11f),
            new MacPoint(dividerX, dockY + dockH - 11f),
            MacColor.FromRgba(255, 255, 255, 0.38),
            1f,
            roundCap: true);

        // Glowing target dock slot receiving the Genie-warped Studio window
        var targetSlot = new MacRect(dividerX + 14f, tileY + 1f, 54f, 38f);
        canvas.DrawRoundRect(
            targetSlot,
            new MacCornerRadius(8f),
            new MacSolidBrush(theme.AccentColor.WithOpacity(0.28)),
            stroke: MacColor.FromRgba(255, 255, 255, 0.65),
            strokeWidth: 1.1f,
            squircle: true);

        // Active running dot below target slot
        canvas.DrawEllipse(
            new MacRect(targetSlot.CenterX - 2f, dockY + dockH - 6.5f, 4f, 4f),
            new MacSolidBrush(MacColor.White.WithOpacity(0.92)));

        // Trash tile at far right of dock
        var trashRect = new MacRect(targetSlot.Right + 14f, tileY, tileSize, tileSize);
        canvas.DrawRoundRect(
            trashRect,
            new MacCornerRadius(10f),
            MacLinearGradientBrush.Vertical(MacColor.FromHex("#CBD5E1"), MacColor.FromHex("#64748B")),
            stroke: MacColor.FromRgba(255, 255, 255, 0.35),
            strokeWidth: 0.8f,
            squircle: true);

        return targetSlot;
    }

    private static void DrawGenieCaptionBadge(
        IMacCanvas canvas,
        float desktopH,
        MacTheme theme,
        MacWindowMinimizeEffect effect,
        float progress)
    {
        var badgeRect = new MacRect(20f, desktopH - 52f, 340f, 32f);
        var badgeCorner = new MacCornerRadius(16f);
        var badgeGlass = new MacBackdropBlurStyle(
            BlurRadius: 20f,
            TintColor: MacColor.FromRgba(12, 16, 28, 0.48),
            SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.28),
            BorderThickness: 0.9f,
            NoiseOpacity: 0.02f,
            TopSpecularHighlight: null);

        canvas.DrawBackdropBlur(badgeRect, badgeCorner, badgeGlass, squircle: false);
        canvas.DrawRoundRect(badgeRect, badgeCorner, fill: null, stroke: MacColor.FromRgba(255, 255, 255, 0.26), strokeWidth: 0.9f, squircle: false);

        string caption = DemoStrings.F(
            "{0}预览 · 动画进度 {1}%",
            "{0} Preview · Progress {1}%",
            effect == MacWindowMinimizeEffect.Scale ? DemoStrings.T("缩放效果", "Scale") : DemoStrings.T("神奇效果", "Genie"),
            (int)Math.Round(progress * 100f));

        MacTextStyle style = theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            MacColor.White.WithOpacity(0.94),
            MacTextAlignment.Center) with
        {
            FontSize = 11.5f,
            Weight = MacFontWeight.Medium,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        canvas.DrawText(caption, badgeRect, style);
    }

    private static int RunInteractiveDesktopWindow(DemoCliOptions options)
    {
        MacConfig.SetPerformanceMode(options.PerformanceMode);
        MacConfig.SetFrameRateLimit(options.FrameRateMode, options.TargetFps);

        using LiveSmokeSession? liveSmoke = options.LiveSmokeMs.HasValue
            ? new LiveSmokeSession(options.LiveSmokeMs.Value)
            : null;

        {
            using IPlatformHost host = CreatePlatformHost();

            var windowOptions = new MacWindowOptions
            {
                Title = "MacUI.Sharp Demo",
                Width = options.Width,
                Height = options.Height,
                MinWidth = 880,
                MinHeight = 620,
                BorderlessCustomChrome = true,
                Resizable = true,
                StartCentered = true,
                Icon = DemoChrome.GetBrandWindowIcon(),
                TransitionOptions = new MacWindowTransitionOptions
                {
                    MinimizeEffect = options.InitialMinimizeEffect
                }
            };

            var platformOptions = new MacPlatformOptions
            {
                EnablePerMonitorDpi = true,
                EnableDriverBlacklist = true,
                EnableVulkan = options.EnableVulkan,
                PreferWayland = options.PreferWayland,
                PreferredBackends = options.ForceSoftware
                    ? new[] { RenderBackendType.Software }
                    : Array.Empty<RenderBackendType>(),
                PerformanceMode = options.PerformanceMode,
                FrameRateMode = options.FrameRateMode,
                TargetFps = options.TargetFps // 0 = Auto-match native monitor refresh rate (60 / 120 / 144 / 165 / 240 Hz)
            };

            using IPlatformWindow window = host.CreateWindow(windowOptions, platformOptions);
            liveSmoke?.Attach(host, window);

            string activeBackendSummary = $"{window.ActiveBackend} ({window.RendererDescription})";
            IDisposable? configBinding = null;
            DemoContext? context = null;
            try
            {
                MacDispatcher.Bind(host);
                MacWindowManager.BindHost(host);
                MacWindowManager.SetDefaultPlatformOptions(platformOptions);

                var (root, createdContext) = ShowcaseWindowFactory.CreateWithContext(
                    initialMode: options.ThemeMode,
                    initialStyle: options.VisualStyle,
                    initialAccent: options.AccentColor,
                    initialPage: options.Page,
                    backendLabel: activeBackendSummary,
                    initialLanguage: options.Language,
                    showPerformanceHud: options.ShowHud,
                    enableDevTools: true,
                    openDevTools: options.EnableDevTools);
                context = createdContext;

                MacConfig.SetTheme(root.Theme);
                configBinding = MacConfig.AttachWindow(root, window);
                root.ThemeChanged += theme => MacConfig.SetTheme(theme);

                root.AttachPlatformWindow(window);
                liveSmoke?.SubscribeRenderFrame(window);
                context.BindPlatformWindow(window);
                MacWindowManager.RegisterExistingWindow(root, window, feedbackHost: context.FeedbackHost, binding: null, isModal: false, owner: null, ownsWindow: false);
                ProStudioPage.RefreshAttachedWindowState(root);
                ShowcaseWindowFactory.UpdateBackendSubtitle(root, activeBackendSummary);

                if (options.InitialMinimizeEffect != MacWindowMinimizeEffect.None)
                {
                    context.SetMinimizeEffect(options.InitialMinimizeEffect, notifyToast: false);
                }

                if (window is Win32Window win32Window)
                {
                    win32Window.SetDarkTitleBarHint(root.Theme.IsDark);
                    root.ThemeChanged += theme => win32Window.SetDarkTitleBarHint(theme.IsDark);
                }

                liveSmoke?.Start();
                host.Run(window);
            }
            finally
            {
                liveSmoke?.MarkLoopExited();
                MacWindowManager.CloseAll();
                MacWindowManager.UnbindHost();
                MacDispatcher.CancelAll();
                MacDispatcher.Unbind();
                configBinding?.Dispose();
                context?.DisposePlatformResources();
            }
        }

        return liveSmoke != null ? liveSmoke.CompleteAndReport() : 0;
    }

    private static IPlatformHost CreatePlatformHost()
    {
        if (PlatformInfo.IsWindows)
            return MacPlatformRegistry.TryCreateWin32Host() ?? new Win32PlatformHost();

        if (PlatformInfo.IsLinux)
            return MacPlatformRegistry.TryCreateLinuxHost() ?? new LinuxPlatformHost();

        throw new PlatformNotSupportedException(
            "MacUI.Sharp interactive windowing supports Windows (Win32) and Linux (X11 / Wayland). Use --screenshot <path> for headless export.");
    }

    private static DemoCliOptions ParseArgs(string[] args)
    {
        var opts = new DemoCliOptions();

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (string.Equals(arg, "--screenshot", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                opts.ScreenshotPath = args[++i];
            }
            else if (string.Equals(arg, "--screenshot-all", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                opts.ScreenshotAllDir = args[++i];
            }
            else if (string.Equals(arg, "--screenshot-genie", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                opts.ScreenshotGeniePath = args[++i];
            }
            else if (string.Equals(arg, "--genie", StringComparison.OrdinalIgnoreCase))
            {
                opts.InitialMinimizeEffect = MacWindowMinimizeEffect.Genie;
            }
            else if (string.Equals(arg, "--scale-effect", StringComparison.OrdinalIgnoreCase))
            {
                opts.InitialMinimizeEffect = MacWindowMinimizeEffect.Scale;
            }
            else if ((string.Equals(arg, "--theme", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(arg, "--mode", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length)
            {
                string val = args[++i].Trim().ToLowerInvariant();
                opts.ThemeMode = val == "dark" ? MacThemeMode.Dark : MacThemeMode.Light;
            }
            else if (string.Equals(arg, "--style", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                string val = args[++i].Trim().ToLowerInvariant();
                opts.VisualStyle = val == "classic" ? MacVisualStyle.Classic : MacVisualStyle.LiquidGlass;
            }
            else if (string.Equals(arg, "--accent", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                opts.AccentColor = ParseAccent(args[++i]);
            }
            else if (string.Equals(arg, "--page", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                opts.Page = ShowcaseWindowFactory.NormalizePageId(args[++i]);
            }
            else if (string.Equals(arg, "--width", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (int.TryParse(args[++i], out int w) && w >= 400 && w <= 4096)
                    opts.Width = w;
            }
            else if (string.Equals(arg, "--height", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (int.TryParse(args[++i], out int h) && h >= 300 && h <= 4096)
                    opts.Height = h;
            }
            else if (string.Equals(arg, "--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                opts.Language = MacLocalization.NormalizeLanguageCode(args[++i]);
            }
            else if (string.Equals(arg, "--perf-mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                opts.PerformanceMode = ParsePerformanceMode(args[++i]);
            }
            else if (string.Equals(arg, "--fps", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                ApplyFpsOption(opts, args[++i]);
            }
            else if (string.Equals(arg, "--show-hud", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(arg, "--hud", StringComparison.OrdinalIgnoreCase))
            {
                opts.ShowHud = true;
            }
            else if (string.Equals(arg, "--devtools", StringComparison.OrdinalIgnoreCase))
            {
                opts.EnableDevTools = true;
            }
            else if (string.Equals(arg, "--software", StringComparison.OrdinalIgnoreCase))
            {
                opts.ForceSoftware = true;
            }
            else if (string.Equals(arg, "--vulkan", StringComparison.OrdinalIgnoreCase))
            {
                opts.EnableVulkan = true;
            }
            else if (string.Equals(arg, "--wayland", StringComparison.OrdinalIgnoreCase))
            {
                opts.PreferWayland = true;
            }
            else if (string.Equals(arg, "--live-smoke-ms", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Length)
                {
                    string next = args[i + 1];
                    if (long.TryParse(next.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ||
                        !next.StartsWith("-", StringComparison.Ordinal))
                    {
                        i++;
                        opts.LiveSmokeMs = ParseLiveSmokeMs(next);
                    }
                    else
                    {
                        opts.LiveSmokeMs = LiveSmokeDefaultFallbackMs;
                    }
                }
                else
                {
                    opts.LiveSmokeMs = LiveSmokeDefaultFallbackMs;
                }
            }
            else if (arg.StartsWith("--live-smoke-ms=", StringComparison.OrdinalIgnoreCase))
            {
                opts.LiveSmokeMs = ParseLiveSmokeMs(arg.Substring("--live-smoke-ms=".Length));
            }
            else if (string.Equals(arg, "--help", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(arg, "-h", StringComparison.OrdinalIgnoreCase))
            {
                opts.ShowHelp = true;
            }
        }

        return opts;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("MacUI.Sharp Studio Demo (14-Category Panoramic Bilingual macOS Showcase — All 125 Controls)");
        Console.WriteLine("Usage: MacUI.Sharp.Demo [options]");
        Console.WriteLine("  --lang <zh|en>                 Initial language: zh (Simplified Chinese) or en (English) (default: zh)");
        Console.WriteLine("  --theme, --mode <light|dark>   Initial appearance (default: light)");
        Console.WriteLine("  --style <classic|glass>        Initial macOS visual style (default: glass)");
        Console.WriteLine("  --accent <blue|purple|pink|red|orange|yellow|green|graphite>");
        Console.WriteLine("  --page <overview|prostudio|buttons|inputs|menus|selectors|pickers|feedback|navigation|datagrid|charts|workspace|layouts|glass>");
        Console.WriteLine("  --width <400..4096>            Window logical width (default: 1280)");
        Console.WriteLine("  --height <300..4096>           Window logical height (default: 820)");
        Console.WriteLine("  --genie                        Pre-enable Experimental macOS Genie minimize/restore effect");
        Console.WriteLine("  --scale-effect                 Pre-enable Experimental macOS Scale minimize/restore effect");
        Console.WriteLine("  --perf-mode <high|balanced|powersaver>  Initial GPU/CPU performance profile (default: balanced)");
        Console.WriteLine("  --fps <auto|unlimited|60|120|144|240|360|N>  Active animation frame-rate limit (default: auto VSync)");
        Console.WriteLine("  --show-hud                     Show bottom-right real-time Performance HUD overlay");
        Console.WriteLine("  --devtools                     Enable and immediately open built-in F12 DevTools overlay");
        Console.WriteLine("  --software                     Force CPU Skia Software rasterizer");
        Console.WriteLine("  --vulkan                       Enable Vulkan probe in backend selection");
        Console.WriteLine("  --wayland                      Prefer native Wayland on Linux sessions (sets PreferWayland = true)");
        Console.WriteLine("  --screenshot <path.png>        Render single page at 2x Retina PNG offscreen and exit");
        Console.WriteLine("  --screenshot-all <outputDir>   Render all 14 pages to <outputDir>/page-<id>.png at 2x Retina DPI");
        Console.WriteLine("  --screenshot-genie <path.png>  Export 2x Retina Genie Effect visual demonstration PNG (p = 0.45)");
        Console.WriteLine("  --live-smoke-ms <150..15000>   Run live native window smoke test for <ms>, print status token, and exit");
        Console.WriteLine("  -h, --help                     Show this help message");
    }

    private static MacAccentColor ParseAccent(string raw)
    {
        return raw.Trim().ToLowerInvariant() switch
        {
            "purple" => MacAccentColor.Purple,
            "pink" => MacAccentColor.Pink,
            "red" => MacAccentColor.Red,
            "orange" => MacAccentColor.Orange,
            "yellow" => MacAccentColor.Yellow,
            "green" => MacAccentColor.Green,
            "graphite" or "gray" => MacAccentColor.Graphite,
            _ => MacAccentColor.Blue
        };
    }

    private static MacPerformanceMode ParsePerformanceMode(string raw)
    {
        return raw.Trim().ToLowerInvariant() switch
        {
            "high" or "highquality" or "quality" or "max" => MacPerformanceMode.HighQuality,
            "powersaver" or "power" or "saver" or "eco" or "low" => MacPerformanceMode.PowerSaver,
            _ => MacPerformanceMode.Balanced
        };
    }

    private static void ApplyFpsOption(DemoCliOptions opts, string raw)
    {
        string token = raw.Trim().ToLowerInvariant();
        if (token == "auto" || token == "vsync" || token == "0")
        {
            opts.FrameRateMode = MacFrameRateLimitMode.AutoVSync;
            opts.TargetFps = 0;
            return;
        }

        if (token == "unlimited" || token == "unlock" || token == "max" || token == "off")
        {
            opts.FrameRateMode = MacFrameRateLimitMode.Unlimited;
            opts.TargetFps = 0;
            return;
        }

        if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int fps) && fps > 0)
        {
            opts.FrameRateMode = MacFrameRateLimitMode.FixedCap;
            opts.TargetFps = fps;
        }
    }

    private static int ParseLiveSmokeMs(string raw)
    {
        if (long.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed))
        {
            if (parsed < LiveSmokeMinMs)
                return LiveSmokeMinMs;
            if (parsed > LiveSmokeMaxMs)
                return LiveSmokeMaxMs;
            return (int)parsed;
        }

        return LiveSmokeDefaultFallbackMs;
    }

    private sealed class LiveSmokeSession : IDisposable
    {
        private readonly int _targetMs;
        private readonly int _watchdogMs;
        private readonly Stopwatch _stopwatch = new();
        private readonly ManualResetEventSlim _loopExitedEvent = new(false);
        private readonly ManualResetEventSlim _cleanupFinishedEvent = new(false);
        private IPlatformHost? _host;
        private IPlatformWindow? _window;
        private Action<IMacCanvas, MacSize, float>? _renderFrameHandler;
        private Thread? _controllerThread;
        private string _platformName = PlatformInfo.IsWindows ? "Windows (Win32)" : "Linux";
        private int _activeBackendRaw = (int)RenderBackendType.Auto;
        private long _renderedFrames;
        private long _elapsedMs;
        private int _loopExited;
        private int _completed;
        private bool _disposed;

        public LiveSmokeSession(int targetMs)
        {
            _targetMs = targetMs;
            _watchdogMs = targetMs + LiveSmokeWatchdogExtraMs;
        }

        public void Attach(IPlatformHost host, IPlatformWindow window)
        {
            _host = host;
            _window = window;
            Volatile.Write(ref _platformName, host.PlatformName);
            Volatile.Write(ref _activeBackendRaw, (int)window.ActiveBackend);
        }

        public void SubscribeRenderFrame(IPlatformWindow window)
        {
            UnsubscribeRenderFrame();
            _window = window;
            _renderFrameHandler = OnRenderFrame;
            window.RenderFrame += _renderFrameHandler;
        }

        public void Start()
        {
            _stopwatch.Restart();
            var thread = new Thread(RunController)
            {
                IsBackground = true,
                Name = "MacUI.LiveSmoke"
            };
            _controllerThread = thread;
            thread.Start();
        }

        public void MarkLoopExited()
        {
            UnsubscribeRenderFrame();
            if (Interlocked.Exchange(ref _loopExited, 1) == 0)
            {
                Interlocked.Exchange(ref _elapsedMs, _stopwatch.ElapsedMilliseconds);
                try { _loopExitedEvent.Set(); } catch (ObjectDisposedException) { }
            }
        }

        public int CompleteAndReport()
        {
            if (Interlocked.CompareExchange(ref _completed, 1, 0) != 0)
                return 124;

            try { _cleanupFinishedEvent.Set(); } catch (ObjectDisposedException) { }

            long frames = Interlocked.Read(ref _renderedFrames);
            long elapsedMs = Interlocked.Read(ref _elapsedMs);
            string platform = Volatile.Read(ref _platformName);
            RenderBackendType backend = (RenderBackendType)Volatile.Read(ref _activeBackendRaw);

            if (frames < 1)
            {
                Console.Error.WriteLine(
                    $"LIVE_SMOKE_FAILED reason=no_frames_rendered platform={platform} backend={backend} frames={frames.ToString(CultureInfo.InvariantCulture)} elapsedMs={elapsedMs.ToString(CultureInfo.InvariantCulture)}");
                Console.Error.Flush();
                return 1;
            }

            Console.Out.WriteLine(
                $"LIVE_SMOKE_OK platform={platform} backend={backend} frames={frames.ToString(CultureInfo.InvariantCulture)} elapsedMs={elapsedMs.ToString(CultureInfo.InvariantCulture)}");
            Console.Out.Flush();
            return 0;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            UnsubscribeRenderFrame();
            Interlocked.Exchange(ref _completed, 1);
            Interlocked.Exchange(ref _loopExited, 1);
            try { _loopExitedEvent.Set(); } catch (ObjectDisposedException) { }
            try { _cleanupFinishedEvent.Set(); } catch (ObjectDisposedException) { }

            Thread? controller = _controllerThread;
            bool joined = controller == null || controller.Join(1000);
            if (joined)
            {
                _loopExitedEvent.Dispose();
                _cleanupFinishedEvent.Dispose();
            }
        }

        private void OnRenderFrame(IMacCanvas canvas, MacSize size, float dpiScale)
        {
            Interlocked.Increment(ref _renderedFrames);
            IPlatformWindow? window = _window;
            if (window != null)
                Volatile.Write(ref _activeBackendRaw, (int)window.ActiveBackend);
        }

        private void UnsubscribeRenderFrame()
        {
            Action<IMacCanvas, MacSize, float>? handler = _renderFrameHandler;
            IPlatformWindow? window = _window;
            if (handler != null && window != null)
            {
                try { window.RenderFrame -= handler; } catch { }
            }

            _renderFrameHandler = null;
        }

        private void RunController()
        {
            if (!TryWait(_loopExitedEvent, _targetMs))
            {
                TryPostUiAction(() =>
                {
                    IPlatformWindow? window = _window;
                    IPlatformHost? host = _host;
                    if (window != null)
                    {
                        try { window.Close(); } catch { }
                    }

                    // On Win32, Close() posts WM_CLOSE asynchronously; let the loop pump WM_CLOSE -> WM_DESTROY
                    // cleanly first before escalating to host.RequestExit() after the brief grace period.
                    if (host != null && window is not Win32Window)
                    {
                        try { host.RequestExit(); } catch { }
                    }
                });

                if (!TryWait(_loopExitedEvent, LiveSmokeCloseGraceMs))
                {
                    TryPostUiAction(() =>
                    {
                        IPlatformHost? host = _host;
                        if (host != null)
                        {
                            try { host.RequestExit(); } catch { }
                        }
                    });

                    if (Volatile.Read(ref _loopExited) == 0)
                    {
                        IPlatformHost? host = _host;
                        if (host != null)
                        {
                            try { host.RequestExit(); } catch { }
                        }
                    }
                }
            }

            long remainingMs = _watchdogMs - _stopwatch.ElapsedMilliseconds;
            int waitMs = remainingMs > 0
                ? (remainingMs > int.MaxValue ? int.MaxValue : (int)remainingMs)
                : 0;

            if (waitMs > 0 && TryWait(_cleanupFinishedEvent, waitMs))
                return;

            if (TryIsSet(_cleanupFinishedEvent))
                return;

            if (Interlocked.CompareExchange(ref _completed, 1, 0) == 0)
            {
                long frames = Interlocked.Read(ref _renderedFrames);
                long elapsedMs = _stopwatch.ElapsedMilliseconds;
                string platform = Volatile.Read(ref _platformName);
                RenderBackendType backend = (RenderBackendType)Volatile.Read(ref _activeBackendRaw);
                Console.Error.WriteLine(
                    $"LIVE_SMOKE_TIMEOUT platform={platform} backend={backend} frames={frames.ToString(CultureInfo.InvariantCulture)} elapsedMs={elapsedMs.ToString(CultureInfo.InvariantCulture)} targetMs={_targetMs.ToString(CultureInfo.InvariantCulture)} watchdogMs={_watchdogMs.ToString(CultureInfo.InvariantCulture)}");
                Console.Error.Flush();
                Environment.Exit(124);
            }
        }

        private void TryPostUiAction(Action action)
        {
            if (Volatile.Read(ref _loopExited) != 0 || !MacDispatcher.IsBound)
                return;

            try
            {
                MacDispatcher.Post(() =>
                {
                    if (Volatile.Read(ref _loopExited) != 0)
                        return;

                    action();
                });
            }
            catch
            {
                // Host may have already exited or disposed concurrently.
            }
        }

        private static bool TryWait(ManualResetEventSlim waitEvent, int millisecondsTimeout)
        {
            try
            {
                return waitEvent.Wait(millisecondsTimeout);
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
        }

        private static bool TryIsSet(ManualResetEventSlim waitEvent)
        {
            try
            {
                return waitEvent.IsSet;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
        }
    }

    private sealed class DemoCliOptions
    {
        public string? ScreenshotPath { get; set; }
        public string? ScreenshotAllDir { get; set; }
        public string? ScreenshotGeniePath { get; set; }
        public int? LiveSmokeMs { get; set; }
        public string Language { get; set; } = MacLocalization.ChineseSimplified;
        public MacThemeMode ThemeMode { get; set; } = MacThemeMode.Light;
        public MacVisualStyle VisualStyle { get; set; } = MacVisualStyle.LiquidGlass;
        public MacAccentColor AccentColor { get; set; } = MacAccentColor.Blue;
        public string Page { get; set; } = ShowcaseWindowFactory.PageOverview;
        public MacWindowMinimizeEffect InitialMinimizeEffect { get; set; } = MacWindowMinimizeEffect.None;
        public MacPerformanceMode PerformanceMode { get; set; } = MacPerformanceMode.Balanced;
        public MacFrameRateLimitMode FrameRateMode { get; set; } = MacFrameRateLimitMode.AutoVSync;
        public int TargetFps { get; set; }
        public bool ShowHud { get; set; }
        public bool EnableDevTools { get; set; }
        public int Width { get; set; } = 1280;
        public int Height { get; set; } = 820;
        public bool ForceSoftware { get; set; }
        public bool EnableVulkan { get; set; }
        public bool PreferWayland { get; set; }
        public bool ShowHelp { get; set; }
    }
}
