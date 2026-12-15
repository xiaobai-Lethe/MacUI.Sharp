using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using MacNotes;
using MacNotes.ViewModels;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.V09;

/// <summary>
/// Fast, deterministic 5-TFM (<c>net48;net8.0;net9.0;net10.0;net11.0</c>) xUnit v3 500-cycle
/// leak, stress, and soak verification suite for <c>V0.9-RC4</c> (<c>0.9.0-rc.4</c>) covering
/// <see cref="MacWindowRoot"/> + <see cref="MacTestSession"/>, <see cref="MacPopupLayer"/>,
/// <see cref="SkiaSnapshotExporter"/>, <see cref="MacStoryboard"/>, <see cref="MacTooltipService"/>,
/// <see cref="MacDevToolsOverlay"/>, <see cref="SkiaImageCache"/>, <see cref="MacWindowManager"/>,
/// garbage-collection eligibility of detached window graphs + <see cref="MacNotesViewModel"/>,
/// and mixed CJK/ASCII checklist wrapping in <see cref="MacMarkdownView"/>.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V09RC4LeakAndStressSoakTests : IDisposable
{
    private const int SoakCycles = 500;
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public V09RC4LeakAndStressSoakTests()
    {
        ResetGlobalState();
    }

    public void Dispose()
    {
        ResetGlobalState();
    }

    private static void ResetGlobalState()
    {
        MacUIContext.Root?.TooltipService.Hide();
        MacWindowManager.CloseAll();
        MacWindowManager.UnbindHost();
        MacWindowManager.ShutdownMode = MacShutdownMode.OnLastWindowClose;
        MacWindowManager.MainWindow = null;
        MacScreen.RegisterProvider(null);
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        MacLocalization.Current.CurrentLanguage = MacLocalization.English;
        SkiaImageCache.MaxCacheBytes = SkiaImageCache.DefaultMaxCacheBytes;
        SkiaImageCache.Shared.TrimRetired();
        SkiaImageCache.Shared.Clear();
    }

    private static void AssertValidPngHeader(byte[]? pngBytes)
    {
        Assert.NotNull(pngBytes);
        Assert.True(pngBytes!.Length > PngSignature.Length);
        for (int i = 0; i < PngSignature.Length; i++)
        {
            Assert.Equal(PngSignature[i], pngBytes[i]);
        }
    }

    private static void AssertValidWebpHeader(byte[]? webpBytes)
    {
        Assert.NotNull(webpBytes);
        Assert.True(webpBytes!.Length > 12);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(webpBytes, 0, 4));
        Assert.Equal("WEBP", Encoding.ASCII.GetString(webpBytes, 8, 4));
    }

    private static void AssertCanvasCoordinatesFinite(RecordingCanvas canvas)
    {
        for (int i = 0; i < canvas.Records.Count; i++)
        {
            MacRect b = canvas.Records[i].Bounds;
            Assert.False(float.IsNaN(b.X) || float.IsInfinity(b.X), "Non-finite X in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Y) || float.IsInfinity(b.Y), "Non-finite Y in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Width) || float.IsInfinity(b.Width), "Non-finite Width in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Height) || float.IsInfinity(b.Height), "Non-finite Height in " + canvas.Records[i].Command);
        }
    }

    private static void DrawSmallExportCard(IMacCanvas canvas, MacSize size)
    {
        canvas.Clear(MacColor.FromRgb(245, 247, 250));
        canvas.DrawRoundRect(
            new MacRect(8f, 8f, size.Width - 16f, size.Height - 16f),
            new MacCornerRadius(10f),
            MacLinearGradientBrush.Horizontal(MacColor.FromHex("#0A84FF"), MacColor.FromHex("#5E5CE6")),
            stroke: MacColor.FromRgba(0, 0, 0, 0.14),
            strokeWidth: 1f,
            squircle: true);
        canvas.DrawEllipse(
            new MacRect(18f, 18f, 24f, 24f),
            new MacSolidBrush(MacColor.White));
        canvas.DrawLine(
            new MacPoint(50f, 30f),
            new MacPoint(size.Width - 18f, 30f),
            MacColor.White,
            strokeWidth: 2f,
            roundCap: true);
    }

    // =========================================================================
    // 1. MacWindowRoot + MacTestSession 500-Cycle Soak
    // =========================================================================

    [Fact]
    public void WindowRoot_AndHeadlessSession_500CycleSoak_RemainsBalancedWithZeroLeaks()
    {
        MacTheme lightGlass = MacTheme.Light(MacVisualStyle.LiquidGlass);
        MacTheme darkClassic = MacTheme.Dark(MacVisualStyle.Classic);
        int totalClicks = 0;

        for (int i = 0; i < SoakCycles; i++)
        {
            MacTheme theme = (i & 1) == 0 ? lightGlass : darkClassic;
            int cycleClicks = 0;

            var actionButton = new MacPushButton("Run " + i.ToString(CultureInfo.InvariantCulture), MacButtonVariant.Primary)
            {
                Name = "SoakActionButton",
                Width = 140f,
                HorizontalAlignment = MacLayoutHorizontalAlignment.Left
            };
            actionButton.Clicked += () =>
            {
                cycleClicks++;
                totalClicks++;
            };

            var content = new MacStackPanel(MacOrientation.Vertical, 8f)
            {
                Padding = new MacThickness(14f)
            }.AddRange(
                new MacLabel("Cycle " + i.ToString(CultureInfo.InvariantCulture)),
                actionButton,
                new MacCheckBox("Enable hardware acceleration", isChecked: (i & 1) == 0),
                new MacSwitch(isOn: (i % 3) == 0, label: "Live preview"),
                new MacTextField("Search query") { Width = 220f, HorizontalAlignment = MacLayoutHorizontalAlignment.Left },
                new MacProgressBar(i % 101, 100d));

            var root = new MacWindowRoot(theme)
            {
                Content = content
            };
            root.TitleBar.Title = "Soak Window " + i.ToString(CultureInfo.InvariantCulture);

            using (var session = MacTestSession.FromWindow(root, width: 640f, height: 420f))
            {
                session.Layout();
                RecordingCanvas canvas = session.RenderToRecordingCanvas();
                Assert.Equal(0, canvas.SaveDepth);
                Assert.NotEmpty(canvas.Records);
                AssertCanvasCoordinatesFinite(canvas);

                session.Click(actionButton);
                Assert.Equal(1, cycleClicks);
                Assert.Equal(1, session.RenderedFrameCount);
            }

            root.PopupLayer.CloseAll();
            root.TooltipService.Hide();
            root.FocusManager.ClearFocus();
            root.DetachPlatformWindow();
            root.Content = null;
        }

        Assert.Equal(SoakCycles, totalClicks);
        Assert.Empty(MacWindowManager.Windows);
    }

    // =========================================================================
    // 2. MacPopupLayer 500-Cycle Open / Dismiss / Clear + Theme Switch Soak
    // =========================================================================

    [Fact]
    public void PopupLayer_500CycleOpenCloseAndThemeSwitchSoak_ZeroResidualPopups()
    {
        MacTheme lightGlass = MacTheme.Light(MacVisualStyle.LiquidGlass);
        MacTheme darkClassic = MacTheme.Dark(MacVisualStyle.Classic);
        var viewport = new MacSize(800f, 520f);

        var anchorButton = new MacPushButton("Anchor", MacButtonVariant.Secondary)
        {
            Name = "PopupAnchor",
            Width = 140f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };

        var root = new MacWindowRoot(lightGlass)
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 10f)
            {
                Padding = new MacThickness(20f)
            }.Add(anchorButton)
        };
        root.EnablePartialRepaint = false;
        root.Measure(viewport);
        root.Arrange(new MacRect(0f, 0f, viewport.Width, viewport.Height));

        MacPopupLayer popupLayer = root.PopupLayer;
        int openedEvents = 0;
        int closedEvents = 0;
        popupLayer.PopupOpened += _ => openedEvents++;
        popupLayer.PopupClosed += _ => closedEvents++;

        var canvas = new RecordingCanvas();

        for (int i = 0; i < SoakCycles; i++)
        {
            root.Theme = (i & 1) == 0 ? lightGlass : darkClassic;

            bool isModal = (i % 5) == 0;
            var primaryPopupContent = new MacBorder(new MacLabel("Popup #" + i.ToString(CultureInfo.InvariantCulture)))
            {
                Width = 180f,
                Height = 60f
            };

            MacPopupEntry primaryEntry = popupLayer.Open(
                primaryPopupContent,
                anchorButton,
                placement: (i & 1) == 0 ? MacPopupPlacement.BottomStart : MacPopupPlacement.TopStart,
                offset: 6f,
                lightDismiss: true,
                closeOnEscape: true,
                isModal: isModal);

            Assert.True(popupLayer.HasOpenPopups);
            Assert.True(primaryEntry.IsOpen);

            if ((i % 3) == 0)
            {
                var nestedContent = new MacBorder(new MacLabel("Nested #" + i.ToString(CultureInfo.InvariantCulture)))
                {
                    Width = 140f,
                    Height = 44f
                };

                MacPopupEntry nestedEntry = popupLayer.Open(
                    nestedContent,
                    new MacRect(220f, 110f, 100f, 28f),
                    new MacPopupOptions
                    {
                        Placement = MacPopupPlacement.RightStart,
                        LightDismiss = true,
                        CloseOnEscape = true
                    });

                Assert.True(nestedEntry.IsOpen);
                Assert.Equal(2, popupLayer.Entries.Count);
            }

            if ((i % 5) == 0)
            {
                canvas.Reset();
                root.RenderToCanvas(canvas, viewport);
                Assert.Equal(0, canvas.SaveDepth);
                Assert.NotEmpty(canvas.Records);
            }

            switch (i % 4)
            {
                case 0:
                    Assert.True(popupLayer.DismissAllLightDismiss());
                    break;

                case 1:
                    popupLayer.HandlePointerPressed(new MacPoint(780f, 500f));
                    popupLayer.CloseAll();
                    break;

                case 2:
                    popupLayer.CloseTop();
                    popupLayer.CloseAll();
                    break;

                default:
                    popupLayer.Close(primaryEntry);
                    popupLayer.CloseAll();
                    break;
            }

            Assert.False(popupLayer.HasOpenPopups);
            Assert.Empty(popupLayer.Entries);
            Assert.Empty(popupLayer.Children);
            Assert.Null(popupLayer.TopEntry);
            Assert.Null(popupLayer.ActiveModalPopupContent);
        }

        Assert.Equal(openedEvents, closedEvents);
        Assert.True(openedEvents >= SoakCycles);

        canvas.Reset();
        root.RenderToCanvas(canvas, viewport);
        Assert.Equal(0, canvas.SaveDepth);
        Assert.Empty(popupLayer.Entries);
    }

    // =========================================================================
    // 3. SkiaSnapshotExporter 500-Cycle PNG / SVG / PDF (+ WebP) Export Soak
    // =========================================================================

    [Fact]
    public void SkiaSnapshotExporter_500CyclePngSvgPdfExportSoak_ValidOutputsAndCleanDisposal()
    {
        var viewport = new MacSize(120f, 80f);

        bool webpSupported = false;
        try
        {
            byte[] probe = SkiaSnapshotExporter.RenderToEncodedBytes(
                viewport,
                dpiScale: 1f,
                MacImageExportFormat.Webp,
                quality: 75,
                DrawSmallExportCard);
            if (probe.Length > 12 &&
                string.Equals(Encoding.ASCII.GetString(probe, 0, 4), "RIFF", StringComparison.Ordinal) &&
                string.Equals(Encoding.ASCII.GetString(probe, 8, 4), "WEBP", StringComparison.Ordinal))
            {
                webpSupported = true;
            }
        }
        catch (InvalidOperationException)
        {
            webpSupported = false;
        }

        int formatModulo = webpSupported ? 4 : 3;
        int pngCount = 0;
        int svgCount = 0;
        int pdfCount = 0;
        int webpCount = 0;

        for (int i = 0; i < SoakCycles; i++)
        {
            int formatSlot = i % formatModulo;
            if (formatSlot == 0)
            {
                byte[] png = SkiaSnapshotExporter.RenderToPngBytes(viewport, dpiScale: 1f, DrawSmallExportCard);
                AssertValidPngHeader(png);
                pngCount++;
            }
            else if (formatSlot == 1)
            {
                byte[] svgBytes = SkiaSnapshotExporter.RenderToSvgBytes(viewport, DrawSmallExportCard);
                Assert.True(svgBytes.Length > 32);
                string svg = Encoding.UTF8.GetString(svgBytes);
                Assert.Contains("<svg", svg, StringComparison.Ordinal);
                Assert.Contains("</svg>", svg, StringComparison.Ordinal);
                svgCount++;
            }
            else if (formatSlot == 2)
            {
                byte[] pdfBytes = SkiaSnapshotExporter.RenderToPdfBytes(viewport, DrawSmallExportCard);
                Assert.True(pdfBytes.Length > 64);
                Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));
                pdfCount++;
            }
            else
            {
                byte[] webpBytes = SkiaSnapshotExporter.RenderToEncodedBytes(
                    viewport,
                    dpiScale: 1f,
                    MacImageExportFormat.Webp,
                    quality: 75,
                    DrawSmallExportCard);
                AssertValidWebpHeader(webpBytes);
                webpCount++;
            }
        }

        Assert.True(pngCount >= 125);
        Assert.True(svgCount >= 125);
        Assert.True(pdfCount >= 125);
        Assert.Equal(SoakCycles, pngCount + svgCount + pdfCount + webpCount);
    }

    // =========================================================================
    // 4. MacStoryboard + MacTooltipService + MacDevToolsOverlay 500-Cycle Soak
    // =========================================================================

    [Fact]
    public void Storyboard_TooltipService_AndDevToolsOverlay_500CycleSoak_CleanStateAndBalancedRender()
    {
        var viewportSize = new MacSize(900f, 560f);
        var viewportRect = new MacRect(0f, 0f, viewportSize.Width, viewportSize.Height);

        var statusLabel = new MacLabel("Ready")
        {
            Name = "SoakStatusLabel"
        };
        var targetButton = new MacPushButton("Inspect", MacButtonVariant.Primary)
        {
            Name = "SoakTooltipTarget",
            Tooltip = "Inspect element telemetry",
            TooltipShortcut = "Ctrl+I",
            Width = 150f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };

        var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 10f)
            {
                Padding = new MacThickness(20f)
            }.AddRange(statusLabel, targetButton)
        };
        root.Measure(viewportSize);
        root.Arrange(viewportRect);

        MacTooltipService tooltipService = root.TooltipService;
        tooltipService.ShowDelaySeconds = 0.20;
        tooltipService.HideDelaySeconds = 0.05;
        tooltipService.WarmWindowSeconds = 0.15;

        MacDevToolsOverlay devTools = root.EnableDevTools(MacKey.F12);
        MacDevToolsTab[] tabs =
        {
            MacDevToolsTab.VisualTree,
            MacDevToolsTab.Properties,
            MacDevToolsTab.Events,
            MacDevToolsTab.Accessibility,
            MacDevToolsTab.Performance
        };

        MacPoint buttonCenter = targetButton.PointToWindow(targetButton.Bounds.Center);
        var canvas = new RecordingCanvas();

        for (int i = 0; i < SoakCycles; i++)
        {
            // A. MacStoryboard start / tick / cancel (or complete) on root.AnimationClock
            float animValueA = 0f;
            float animValueB = 0f;

            using (var storyboard = new MacStoryboard
            {
                Mode = (i & 1) == 0 ? MacStoryboardMode.Parallel : MacStoryboardMode.Sequential
            })
            {
                storyboard
                    .Add(new MacPropertyAnimation<float>(0f, 1f, durationSeconds: 0.12, setter: v => animValueA = v))
                    .Add(new MacPropertyAnimation<float>(0f, 1f, durationSeconds: 0.12, setter: v => animValueB = v));

                storyboard.Begin(root.AnimationClock);
                Assert.True(storyboard.IsRunning);
                Assert.True(root.AnimationClock.HasActiveAnimations);

                Assert.True(root.AnimationClock.Tick(0.05));

                if ((i & 1) == 0)
                {
                    storyboard.Stop();
                    Assert.False(storyboard.IsRunning);
                    Assert.False(storyboard.IsCompleted);
                    Assert.False(root.AnimationClock.HasActiveAnimations);
                }
                else
                {
                    Assert.True(root.AnimationClock.Tick(0.30));
                    Assert.True(storyboard.IsCompleted);
                    Assert.False(storyboard.IsRunning);
                    Assert.False(root.AnimationClock.HasActiveAnimations);
                    Assert.InRange(animValueA, 0.999f, 1.001f);
                    Assert.InRange(animValueB, 0.999f, 1.001f);
                }
            }

            // B. MacTooltipService hover / show / render / hide
            tooltipService.OnPointerMoved(targetButton, buttonCenter);
            Assert.True(tooltipService.Step(0.25));
            tooltipService.Step(0.20);

            Assert.True(tooltipService.IsTooltipVisible);
            Assert.Same(targetButton, tooltipService.ActiveTarget);
            Assert.Equal("Inspect element telemetry", tooltipService.ActiveText);
            Assert.InRange(tooltipService.Opacity, 0.99f, 1.01f);

            canvas.Reset();
            tooltipService.Render(canvas, viewportRect, root.Theme);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.NotEmpty(canvas.Records);

            switch (i % 4)
            {
                case 0:
                    tooltipService.Hide();
                    break;
                case 1:
                    tooltipService.OnPointerPressed();
                    break;
                case 2:
                    tooltipService.OnKeyDown();
                    break;
                default:
                    tooltipService.OnPointerMoved(null, new MacPoint(1f, 1f));
                    tooltipService.Step(0.10);
                    tooltipService.Hide();
                    break;
            }

            Assert.False(tooltipService.IsTooltipVisible);
            Assert.Null(tooltipService.ActiveTarget);
            Assert.False(tooltipService.HasActiveAnimation);
            Assert.Null(tooltipService.GetNextWakeDelaySeconds());

            // C. MacDevToolsOverlay open / telemetry / render / close (SaveDepth == 0)
            MacDevToolsTab tab = tabs[i % tabs.Length];
            devTools.Open(tab);
            devTools.SelectElement((i & 1) == 0 ? targetButton : statusLabel);
            devTools.ShowPerformanceHud = (i % 3) == 0;
            devTools.ShowLayoutBounds = (i % 4) == 0;
            devTools.ShowDirtyRectHeatmap = (i % 5) == 0;
            devTools.RecordEvent("PointerDown", targetButton, "cycle-" + i.ToString(CultureInfo.InvariantCulture), handled: true);
            devTools.RecordFrameTiming(1.4, dirtyRectCount: 1, drawCommandCount: 20);
            if (devTools.ShowDirtyRectHeatmap)
            {
                devTools.RecordDirtyRect(targetButton.Bounds);
                devTools.Step(0.05);
            }

            canvas.Reset();
            devTools.Render(canvas, root, viewportRect, root.Theme);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.NotEmpty(canvas.Records);
            Assert.True(devTools.IsOpen);
            Assert.False(devTools.PanelBounds.IsEmpty);

            devTools.Close();
            Assert.False(devTools.IsOpen);
            Assert.True(devTools.PanelBounds.IsEmpty);
        }

        // Clean final state and bounded telemetry buffers
        devTools.ShowPerformanceHud = false;
        devTools.ShowLayoutBounds = false;
        devTools.ShowDirtyRectHeatmap = false;
        devTools.SelectElement(null);
        devTools.Telemetry.ClearDirtyRects();

        Assert.False(devTools.IsOpen);
        Assert.False(devTools.HasVisualOverlay);
        Assert.False(devTools.HasActiveAnimation);
        Assert.Equal((long)SoakCycles, devTools.Telemetry.TotalEventsRecorded);
        Assert.Equal((long)SoakCycles, devTools.Telemetry.TotalFramesRecorded);
        Assert.True(devTools.Telemetry.EventLog.Count <= devTools.Options.MaxEventLogEntries);
        Assert.True(devTools.Telemetry.FrameSamples.Count <= devTools.Options.MaxFrameSamples);
        Assert.False(root.AnimationClock.HasActiveAnimations);
        Assert.False(tooltipService.IsTooltipVisible);
    }

    // =========================================================================
    // 5. SkiaImageCache 500-Cycle Register / Render / TrimRetired / Clear Soak
    // =========================================================================

    [Fact]
    public void SkiaImageCache_500CycleRegisterAndTrimRetired_BoundedCountAndZeroErrors()
    {
        const int maxEntries = 32;
        long maxExpectedBytes = (long)maxEntries * 8L * 8L * 4L;

        var surfaceInfo = new SKImageInfo(32, 32, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(surfaceInfo);
        Assert.NotNull(surface);

        using var cache = new SkiaImageCache(maxEntries: maxEntries);
        using var canvas = new SkiaMacCanvas(surface!.Canvas, SkiaTypefaceCache.Shared, cache);

        var tileInfo = new SKImageInfo(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var tileBitmap = new SKBitmap(tileInfo);

        int totalTrimmed = 0;

        for (int i = 0; i < SoakCycles; i++)
        {
            var color = new SKColor(
                (byte)((i * 37) & 0xFF),
                (byte)((i * 73) & 0xFF),
                (byte)((i * 113) & 0xFF),
                255);
            tileBitmap.Erase(color);

            byte[] pngBytes;
            using (SKImage? tileImage = SKImage.FromBitmap(tileBitmap))
            {
                Assert.NotNull(tileImage);
                using SKData? encoded = tileImage!.Encode(SKEncodedImageFormat.Png, 100);
                Assert.NotNull(encoded);
                pngBytes = encoded!.ToArray();
            }

            MacImageSource source = MacImageSource.FromBytes(
                pngBytes,
                "soak-tile-" + i.ToString(CultureInfo.InvariantCulture) + ".png");

            // Unleased lookup exercises the deferred-retirement queue when evicted by LRU.
            SKImage? decoded = cache.GetOrDecode(source);
            Assert.NotNull(decoded);
            Assert.Equal(8, decoded!.Width);
            Assert.Equal(8, decoded.Height);

            // Lease-protected render onto SKSurface via SkiaMacCanvas.
            canvas.Save();
            canvas.DrawImage(source, new MacRect(0f, 0f, 32f, 32f), MacImageStretch.Uniform, opacity: 1f);
            canvas.Restore();

            Assert.InRange(cache.Count, 1, maxEntries);
            Assert.True(cache.CurrentBytes <= maxExpectedBytes);
            Assert.True(cache.DeferredRetirementCount <= SkiaImageCache.DefaultMaxDeferredRetirements);

            if (((i + 1) % 25) == 0)
            {
                totalTrimmed += cache.TrimRetired();
                Assert.Equal(0, cache.DeferredRetirementCount);
            }

            if (((i + 1) % 125) == 0)
            {
                cache.Clear();
                Assert.Equal(0, cache.Count);
                Assert.Equal(0L, cache.CurrentBytes);
                Assert.Equal(0, cache.DeferredRetirementCount);
            }
        }

        surface.Canvas.Flush();
        Assert.True(totalTrimmed > 0, "Expected retired images to be drained via TrimRetired during 500-cycle LRU soak.");

        cache.TrimRetired();
        cache.Clear();
        Assert.Equal(0, cache.Count);
        Assert.Equal(0L, cache.CurrentBytes);
        Assert.Equal(0, cache.DeferredRetirementCount);

        // Also verify SkiaImageCache.Shared TrimRetired() and Clear() remain clean.
        SkiaImageCache.Shared.TrimRetired();
        SkiaImageCache.Shared.Clear();
        Assert.Equal(0, SkiaImageCache.CachedEntryCount);
        Assert.Equal(0L, SkiaImageCache.CurrentCacheBytes);
    }

    // =========================================================================
    // 6. MacWindowManager 500-Cycle Open / Activate / Close Soak
    // =========================================================================

    [Fact]
    public void WindowManager_500CycleOpenActivateClose_LeavesZeroOpenWindows()
    {
        using var host = new MacHeadlessPlatformHost(dpiScale: 1f, autoQuitOnRun: true);
        MacWindowManager.BindHost(host);
        MacWindowManager.ShutdownMode = MacShutdownMode.OnExplicitShutdown;

        int openedEvents = 0;
        int closedEvents = 0;
        Action<MacManagedWindow> onOpened = _ => openedEvents++;
        Action<MacManagedWindow> onClosed = _ => closedEvents++;

        MacWindowManager.WindowOpened += onOpened;
        MacWindowManager.WindowClosed += onClosed;
        try
        {
            MacManagedWindow primary = MacWindowManager.Open(
                new MacWindowOptions
                {
                    Title = "Primary Soak Host",
                    Width = 520,
                    Height = 360
                },
                _ => new MacLabel("Primary Window"));

            Assert.Single(MacWindowManager.Windows);
            Assert.Same(primary, MacWindowManager.ActiveWindow);

            for (int i = 0; i < SoakCycles; i++)
            {
                string title = "Secondary #" + i.ToString(CultureInfo.InvariantCulture);
                MacManagedWindow secondary = MacWindowManager.Open(
                    new MacWindowOptions
                    {
                        Title = title,
                        Width = 360,
                        Height = 240
                    },
                    _ => new MacStackPanel(MacOrientation.Vertical, 6f).Add(new MacLabel(title)),
                    owner: primary.Root,
                    modal: (i % 10) == 0);

                Assert.Equal(2, MacWindowManager.Windows.Count);
                Assert.Same(secondary, MacWindowManager.ActiveWindow);
                Assert.Same(secondary.Root, MacUIContext.Root);

                // Toggle activation from secondary -> primary -> secondary to exercise activation routing.
                var primaryHeadless = Assert.IsType<MacHeadlessWindow>(primary.Window);
                var secondaryHeadless = Assert.IsType<MacHeadlessWindow>(secondary.Window);

                primaryHeadless.SetActive(false);
                primary.Root.ActivateWindow();
                Assert.Same(primary, MacWindowManager.ActiveWindow);
                Assert.Same(primary.Root, MacUIContext.Root);

                secondaryHeadless.SetActive(false);
                secondary.Root.ActivateWindow();
                Assert.Same(secondary, MacWindowManager.ActiveWindow);
                Assert.Same(secondary.Root, MacUIContext.Root);

                secondary.Close();
                Assert.True(secondary.IsClosed);
                Assert.Single(MacWindowManager.Windows);
                Assert.Same(primary, MacWindowManager.ActiveWindow);
            }

            primary.Close();
            Assert.True(primary.IsClosed);
            Assert.Empty(MacWindowManager.Windows);
            Assert.Null(MacWindowManager.ActiveWindow);
            Assert.Empty(host.Windows);
            Assert.Null(MacUIContext.Root);
            Assert.Equal(SoakCycles + 1, openedEvents);
            Assert.Equal(SoakCycles + 1, closedEvents);

            // Idempotent no-op when zero windows remain.
            MacWindowManager.CloseAll();
            Assert.Empty(MacWindowManager.Windows);
        }
        finally
        {
            MacWindowManager.WindowOpened -= onOpened;
            MacWindowManager.WindowClosed -= onClosed;
        }
    }

    // =========================================================================
    // 7. Detached Window Tree + MacNotesViewModel Garbage Collection Eligibility
    // =========================================================================

    [Fact]
    public void DetachedWindowTree_AndMacNotesViewModel_EligibleForGarbageCollection()
    {
        var refs = CreateExerciseAndDetachMacNotesGraph();

        for (int attempt = 0; attempt < 5 && (refs.RootRef.IsAlive || refs.ViewModelRef.IsAlive || refs.A11yBuilderRef.IsAlive); attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.False(refs.RootRef.IsAlive, "Detached MacWindowRoot remained strongly rooted after GC.");
        Assert.False(refs.ViewModelRef.IsAlive, "Disposed MacNotesViewModel remained strongly rooted after GC.");
        Assert.False(refs.A11yBuilderRef.IsAlive, "MacAccessibilityTreeBuilder remained strongly rooted after GC.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference RootRef, WeakReference ViewModelRef, WeakReference A11yBuilderRef) CreateExerciseAndDetachMacNotesGraph()
    {
        var vm = new MacNotesViewModel();
        MacWindowRoot root = MacNotesWindowFactory.CreateWindow(vm, enableDevTools: true, openDevTools: true);

        using (var session = MacTestSession.FromWindow(root, width: 1024f, height: 680f))
        {
            RecordingCanvas canvas = session.RenderToRecordingCanvas();
            Assert.Equal(0, canvas.SaveDepth);
            Assert.NotEmpty(canvas.Records);
        }

        var a11yBuilder = new MacAccessibilityTreeBuilder(root);
        MacAccessibilityNode a11yTree = a11yBuilder.BuildAccessibilityTree();
        Assert.NotNull(a11yTree);
        Assert.NotEmpty(a11yTree.Children);

        IReadOnlyList<MacDevToolsVisualNode> visualTree = MacDevToolsInspector.FlattenVisualTree(root);
        Assert.NotEmpty(visualTree);

        IReadOnlyList<MacDevToolsPropertyRow> rootProperties = MacDevToolsInspector.ExtractProperties(root);
        Assert.NotEmpty(rootProperties);

        IReadOnlyList<MacDevToolsA11yRow> a11yPreview = MacDevToolsInspector.BuildAccessibilityPreview(root);
        Assert.NotEmpty(a11yPreview);

        root.DevToolsOverlay?.Close();
        root.DevToolsOverlay?.SelectElement(null);
        root.DevToolsOverlay = null;
        root.TooltipService.Hide();
        root.PopupLayer.CloseAll();
        root.FocusManager.ClearFocus();
        root.DetachPlatformWindow();
        root.Content = null;
        root.Sidebar = null;
        root.Tag = null;
        vm.Dispose();

        return (
            new WeakReference(root),
            new WeakReference(vm),
            new WeakReference(a11yBuilder));
    }

    // =========================================================================
    // 8. MacMarkdownView Mixed CJK & ASCII Checklist Wrapping Without Overflow
    // =========================================================================

    [Fact]
    public void MacMarkdownView_MixedCjkAndAsciiChecklist_WrapsWithinAvailableWidthWithoutOverflow()
    {
        SkiaTextMeasurer.EnsureRegistered();

        const string checklistMarkdown =
            "- [x] HiDPI ClearType & Skia 渲染API retained GPU offscreen compositing";
        const float controlWidth = 360f;

        MacTheme[] themes =
        {
            MacTheme.Light(MacVisualStyle.LiquidGlass),
            MacTheme.Dark(MacVisualStyle.Classic)
        };

        for (int t = 0; t < themes.Length; t++)
        {
            var view = new MacMarkdownView(checklistMarkdown)
            {
                Width = controlWidth,
                LocalTheme = themes[t]
            };

            MacMarkdownBlock block = Assert.Single(view.Blocks);
            Assert.Equal(MacMarkdownBlockKind.TaskList, block.Kind);
            Assert.NotNull(block.TaskItems);
            MacMarkdownTaskItem taskItem = Assert.Single(block.TaskItems!);
            Assert.True(taskItem.IsChecked);

            MacSize measured = view.Measure(new MacSize(controlWidth, float.PositiveInfinity));
            float arrangedHeight = Math.Max(160f, measured.Height);
            view.Arrange(new MacRect(0f, 0f, controlWidth, arrangedHeight));

            Assert.Equal(controlWidth, view.Bounds.Width);
            Assert.Equal(controlWidth, view.Bounds.Right);

            var canvas = new RecordingCanvas();
            view.Render(canvas);

            Assert.Equal(0, canvas.SaveDepth);
            Assert.NotEmpty(canvas.Records);
            AssertCanvasCoordinatesFinite(canvas);

            IReadOnlyList<DrawRecord> textRecords = canvas.GetRecords(nameof(RecordingCanvas.DrawText));
            Assert.True(
                textRecords.Count >= 2,
                $"Expected mixed CJK/ASCII checklist at Width={controlWidth} to wrap onto multiple DrawText records, actual count={textRecords.Count}.");

            var distinctLineYs = new List<float>();
            var combinedText = new StringBuilder();

            for (int i = 0; i < textRecords.Count; i++)
            {
                DrawRecord rec = textRecords[i];
                Assert.True(
                    rec.Bounds.Left >= view.Bounds.Left,
                    $"DrawText[{i}] left ({rec.Bounds.Left}) fell left of control bound ({view.Bounds.Left}).");
                Assert.True(
                    rec.Bounds.Right <= view.Bounds.Right,
                    $"DrawText[{i}] right ({rec.Bounds.Right}) overflowed control right bound ({view.Bounds.Right}) for detail '{rec.Detail}'.");

                bool seenLine = false;
                for (int yIdx = 0; yIdx < distinctLineYs.Count; yIdx++)
                {
                    if (Math.Abs(distinctLineYs[yIdx] - rec.Bounds.Y) <= 1f)
                    {
                        seenLine = true;
                        break;
                    }
                }

                if (!seenLine)
                {
                    distinctLineYs.Add(rec.Bounds.Y);
                }

                if (!string.IsNullOrEmpty(rec.Detail))
                {
                    string detail = rec.Detail!;
                    int metaIdx = detail.IndexOf(" [", StringComparison.Ordinal);
                    string rawText = metaIdx >= 0 ? detail.Substring(0, metaIdx) : detail;
                    if (combinedText.Length > 0)
                        combinedText.Append(' ');
                    combinedText.Append(rawText);
                }
            }

            Assert.True(
                distinctLineYs.Count >= 2,
                $"Expected multi-line wrap (>= 2 distinct Y rows) for mixed CJK/ASCII checklist at Width={controlWidth}, actual rows={distinctLineYs.Count}.");

            IReadOnlyList<DrawRecord> lineRecords = canvas.GetRecords(nameof(RecordingCanvas.DrawLine));
            for (int i = 0; i < lineRecords.Count; i++)
            {
                DrawRecord line = lineRecords[i];
                Assert.True(
                    line.Bounds.Left >= view.Bounds.Left,
                    $"DrawLine[{i}] left ({line.Bounds.Left}) fell left of control bound ({view.Bounds.Left}).");
                Assert.True(
                    line.Bounds.Right <= view.Bounds.Right,
                    $"DrawLine[{i}] right ({line.Bounds.Right}) overflowed control right bound ({view.Bounds.Right}).");
            }

            string renderedText = combinedText.ToString();
            Assert.Contains("HiDPI", renderedText, StringComparison.Ordinal);
            Assert.Contains("渲染", renderedText, StringComparison.Ordinal);
            Assert.Contains("API", renderedText, StringComparison.Ordinal);
            Assert.Contains("compositing", renderedText, StringComparison.Ordinal);
        }
    }
}
