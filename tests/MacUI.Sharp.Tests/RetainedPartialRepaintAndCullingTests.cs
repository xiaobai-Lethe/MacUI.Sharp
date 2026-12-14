using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests;

public sealed class RetainedPartialRepaintAndCullingTests : IDisposable
{
    public RetainedPartialRepaintAndCullingTests()
    {
        ResetGlobals();
    }

    public void Dispose()
    {
        ResetGlobals();
    }

    private static void ResetGlobals()
    {
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
    }

    [Fact]
    public void RetainedGpuCapabilityWindow_EnablesPartialRepaintOnAngleEgl_WiresScheduling_AndReportsTelemetry()
    {
        const long expectedCacheBytes = 12L * 1024L * 1024L;

        MacPerformanceMode originalPerf = MacConfig.PerformanceMode;
        MacFrameRateLimitMode originalFpsMode = MacConfig.FrameRateMode;
        int originalTargetFps = MacConfig.TargetFps;

        try
        {
            MacConfig.SetPerformanceMode(MacPerformanceMode.HighQuality);
            MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.FixedCap, 240);

            var button = new MacPushButton("Apply") { Width = 100f, Height = 32f };
            var stack = new MacStackPanel(MacOrientation.Vertical, 16f)
            {
                Padding = new MacThickness(24f)
            };
            stack.AddChild(button);
            stack.AddChild(new MacCard("Summary", "Static details")
            {
                Height = 160f,
                Content = new MacLabel("Retained GPU backing layer test")
            });

            var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
            var gpuWin1 = new MockRetainedGpuWindow
            {
                ActiveBackend = RenderBackendType.AngleEgl,
                SupportsPreservedBackBuffer = true,
                IsRetainedGpuLayerActive = true,
                GpuResourceCacheBytes = expectedCacheBytes
            };

            root.AttachPlatformWindow(gpuWin1);

            // Even on AngleEgl, retained GPU backing layer enables safe partial repaint!
            Assert.True(root.SupportsPartialRepaint);
            Assert.NotNull(gpuWin1.NextWakeDelayProvider);
            Assert.NotNull(gpuWin1.HasPendingRenderCallback);
            Assert.NotNull(gpuWin1.HitTestCallback);
            Assert.Null(gpuWin1.NextWakeDelayProvider!());

            // AttachPlatformWindow syncs initial PerformanceMode and FrameRatePolicy immediately.
            Assert.Equal(1, gpuWin1.ApplyPerformanceModeCalls);
            Assert.Equal(MacPerformanceMode.HighQuality, gpuWin1.LastAppliedPerformanceMode);
            Assert.Equal(1, gpuWin1.ApplyFrameRatePolicyCalls);
            Assert.Equal(MacFrameRateLimitMode.FixedCap, gpuWin1.LastAppliedFrameRateMode);
            Assert.Equal(240, gpuWin1.LastAppliedTargetFps);

            // Toggling preserved back-buffer capability dynamically toggles SupportsPartialRepaint.
            gpuWin1.SupportsPreservedBackBuffer = false;
            Assert.False(root.SupportsPartialRepaint);
            gpuWin1.SupportsPreservedBackBuffer = true;
            Assert.True(root.SupportsPartialRepaint);

            var viewport = new MacSize(1000f, 700f);
            var canvas = new RecordingCanvas();

            // Frame 1: full frame, with pointer already inside the window container (as in normal desktop usage).
            root.RenderToCanvas(canvas, viewport);
            Assert.False(root.LastFrameWasPartialRepaint);
            Assert.True(root.Telemetry.RetainedGpuLayerActive);
            Assert.Equal(expectedCacheBytes, root.Telemetry.GpuResourceCacheBytes);

            root.PointerRouter.RouteMove(root, new MacPointerEventArgs(new MacPoint(button.Bounds.Right + 60f, button.Bounds.Center.Y)));
            root.RenderToCanvas(canvas, viewport);

            // Frame 2: moving pointer onto the single button triggers a small partial dirty-rect repaint.
            canvas.Reset();
            root.PointerRouter.RouteMove(root, new MacPointerEventArgs(button.Bounds.Center));
            Assert.True(button.IsHovered);
            root.RenderToCanvas(canvas, viewport);

            Assert.True(root.LastFrameWasPartialRepaint);
            Assert.Equal(1, root.PartialRepaintFrameCount);
            Assert.True(root.Telemetry.LastFrameWasPartialRepaint);
            Assert.True(
                root.Telemetry.LastDirtyAreaPercent < 15f,
                $"Expected single button hover dirty area < 15%, got {root.Telemetry.LastDirtyAreaPercent:F2}%.");
            Assert.True(root.Telemetry.RetainedGpuLayerActive);
            Assert.Equal(expectedCacheBytes, root.Telemetry.GpuResourceCacheBytes);
            Assert.Equal(0, canvas.SaveDepth);

            // Re-attaching a second window cleans up all callbacks on the previously attached window.
            var gpuWin2 = new MockRetainedGpuWindow
            {
                ActiveBackend = RenderBackendType.Wgl,
                SupportsPreservedBackBuffer = true,
                IsRetainedGpuLayerActive = true,
                GpuResourceCacheBytes = 8L * 1024L * 1024L
            };

            root.AttachPlatformWindow(gpuWin2);
            Assert.Null(gpuWin1.NextWakeDelayProvider);
            Assert.Null(gpuWin1.HasPendingRenderCallback);
            Assert.Null(gpuWin1.HitTestCallback);
            Assert.NotNull(gpuWin2.NextWakeDelayProvider);
            Assert.Equal(MacPerformanceMode.HighQuality, gpuWin2.LastAppliedPerformanceMode);
            Assert.Equal(240, gpuWin2.LastAppliedTargetFps);
        }
        finally
        {
            MacConfig.SetPerformanceMode(originalPerf);
            MacConfig.SetFrameRateLimit(originalFpsMode, originalTargetFps);
        }
    }

    [Theory]
    [InlineData(MacWindowBackdropType.Mica, MacThemeMode.Light)]
    [InlineData(MacWindowBackdropType.Acrylic, MacThemeMode.Dark)]
    public void TranslucentWindowBackdrop_PartialRepaintIsPixelIdenticalToFullRepaint_WithZeroDoubleAlphaDarkening(
        MacWindowBackdropType backdrop,
        MacThemeMode themeMode)
    {
        const int width = 480;
        const int height = 320;
        var viewport = new MacSize(width, height);
        MacTheme theme = MacTheme.Create(themeMode, MacVisualStyle.Classic, MacAccentColor.Blue);

        var partialButton = new MacPushButton("Action")
        {
            Width = 108f,
            Height = 32f,
            Margin = new MacThickness(48f, 44f, 0f, 0f)
        };
        var partialRoot = new MacWindowRoot(theme)
        {
            EnablePartialRepaint = true,
            Content = new MacStackPanel(MacOrientation.Vertical, 12f).Add(partialButton)
        };
        partialRoot.SetBackdrop(backdrop);

        var fullButton = new MacPushButton("Action")
        {
            Width = 108f,
            Height = 32f,
            Margin = new MacThickness(48f, 44f, 0f, 0f)
        };
        var fullRoot = new MacWindowRoot(theme)
        {
            EnablePartialRepaint = false,
            Content = new MacStackPanel(MacOrientation.Vertical, 12f).Add(fullButton)
        };
        fullRoot.SetBackdrop(backdrop);

        using SkiaSurfaceHost partialHost = SkiaSurfaceHost.CreateSoftware(width, height);
        using SkiaSurfaceHost fullHost = SkiaSurfaceHost.CreateSoftware(width, height);

        // Initial full frame on both hosts.
        partialRoot.RenderToCanvas(partialHost.BorrowCanvas(), viewport);
        fullRoot.RenderToCanvas(fullHost.BorrowCanvas(), viewport);
        partialHost.Flush();
        fullHost.Flush();

        Assert.Equal(fullHost.CopyPixelsBgra(), partialHost.CopyPixelsBgra());

        // Perform 5 consecutive visual-only partial repaints over the translucent backdrop.
        // Changing Variant invalidates visuals without dirtying layout, ensuring every iteration runs
        // as a true clipped partial repaint. If partial repaint failed to clear the clipped dirty region
        // before compositing the semi-transparent backdrop fill, alpha would accumulate and darken it.
        partialButton.Variant = MacButtonVariant.Primary;
        fullButton.Variant = MacButtonVariant.Primary;

        for (int i = 0; i < 5; i++)
        {
            partialButton.InvalidateVisual();
            partialRoot.RenderToCanvas(partialHost.BorrowCanvas(), viewport);
            Assert.True(partialRoot.LastFrameWasPartialRepaint);
        }

        fullButton.InvalidateVisual();
        fullRoot.RenderToCanvas(fullHost.BorrowCanvas(), viewport);
        Assert.False(fullRoot.LastFrameWasPartialRepaint);

        partialHost.Flush();
        fullHost.Flush();

        byte[] partialPixels = partialHost.CopyPixelsBgra();
        byte[] fullPixels = fullHost.CopyPixelsBgra();

        Assert.Equal(fullPixels.Length, partialPixels.Length);
        Assert.Equal(fullPixels, partialPixels);

        // Verify the translucent backdrop pixel right beside the button inside the dirty clip has alpha < 255.
        int sampleX = Math.Min(width - 1, (int)Math.Round(partialButton.Bounds.Right + 3f));
        int sampleY = Math.Min(height - 1, (int)Math.Round(partialButton.Bounds.Center.Y));
        int offset = ((sampleY * width) + sampleX) * 4;
        byte sampledAlpha = partialPixels[offset + 3];
        MacColor expectedBackdropColor = MacWindowRoot.ResolveBackdropSurfaceColor(theme.WindowBackground, backdrop, theme.Mode);
        Assert.True(sampledAlpha > 0 && sampledAlpha < 255, $"Expected translucent backdrop alpha in (0, 255), got {sampledAlpha}.");
        Assert.Equal(expectedBackdropColor.A, sampledAlpha);
    }

    [Fact]
    public void MacScrollViewer_60StackedCards_CullsOffscreenSubtreesAndUpdatesOnScroll()
    {
        const int cardCount = 60;
        const float cardHeight = 80f;

        var cards = new List<TrackingCard>(cardCount);
        var stack = new MacStackPanel(MacOrientation.Vertical, 0f);
        for (int i = 0; i < cardCount; i++)
        {
            var card = new TrackingCard($"Card #{i}", $"Row {i}") { Height = cardHeight };
            cards.Add(card);
            stack.AddChild(card);
        }

        var scroller = new MacScrollViewer
        {
            Content = stack,
            VerticalScrollEnabled = true,
            SmoothScrolling = false
        };

        var root = new MacWindowRoot(MacTheme.Light()) { Content = scroller };
        // Window height 452 -> 52 DIP title bar + 400 DIP scroll viewport height.
        var viewport = new MacSize(640f, 452f);
        var canvas = new RecordingCanvas();

        // Render at top (scroll offset 0): only ~5-6 cards are visible, >= 40 cards must be culled.
        root.RenderToCanvas(canvas, viewport);

        Assert.True(
            root.Telemetry.CulledElementCount >= 40,
            $"Expected >= 40 culled offscreen cards at scroll offset 0, got {root.Telemetry.CulledElementCount}.");
        Assert.Equal(1, cards[0].RenderCount);
        Assert.Equal(1, cards[2].RenderCount);
        Assert.Equal(0, cards[40].RenderCount);
        Assert.Equal(0, cards[59].RenderCount);
        Assert.Equal(0, canvas.SaveDepth);

        // Scroll down halfway (offset = 2400 -> cards 30..34 visible; cards 0..25 and 40..59 offscreen).
        for (int i = 0; i < cards.Count; i++)
            cards[i].ResetRenderCount();

        scroller.ScrollTo(2400f);
        canvas.Reset();
        root.RenderToCanvas(canvas, viewport);

        Assert.True(
            root.Telemetry.CulledElementCount >= 40,
            $"Expected >= 40 culled cards after scrolling to y=2400, got {root.Telemetry.CulledElementCount}.");
        Assert.Equal(0, cards[0].RenderCount);
        Assert.Equal(0, cards[10].RenderCount);
        Assert.Equal(1, cards[31].RenderCount);
        Assert.Equal(1, cards[32].RenderCount);
        Assert.Equal(1, cards[33].RenderCount);
        Assert.Equal(0, cards[50].RenderCount);
        Assert.Equal(0, cards[59].RenderCount);
        Assert.Equal(0, canvas.SaveDepth);
    }

    [Fact]
    public void DirtyRectCulling_SingleTopLeftCardInvalidation_SkipsDistantBottomRightCards()
    {
        var cards = new List<TrackingCard>(12);
        var grid = new MacUniformGrid(columns: 4, rows: 3, spacing: 20f)
        {
            Padding = new MacThickness(20f)
        };
        for (int i = 0; i < 12; i++)
        {
            var card = new TrackingCard($"Tile {i}", "Metrics");
            cards.Add(card);
            grid.Add(card);
        }

        var root = new MacWindowRoot(MacTheme.Light()) { Content = grid };
        var viewport = new MacSize(1000f, 700f);
        var canvas = new RecordingCanvas();

        // Frame 1: full repaint renders every card.
        root.RenderToCanvas(canvas, viewport);
        Assert.False(root.LastFrameWasPartialRepaint);
        Assert.All(cards, c => Assert.Equal(1, c.RenderCount));

        // Reset counters and invalidate ONLY the top-left card (index 0).
        for (int i = 0; i < cards.Count; i++)
            cards[i].ResetRenderCount();

        cards[0].InvalidateVisual();
        canvas.Reset();
        root.RenderToCanvas(canvas, viewport);

        Assert.True(root.LastFrameWasPartialRepaint);
        Assert.Equal(1, cards[0].RenderCount);
        Assert.Equal(0, cards[11].RenderCount); // distant bottom-right card skipped
        Assert.Equal(0, cards[10].RenderCount);
        Assert.Equal(0, cards[7].RenderCount);
        Assert.True(
            root.Telemetry.CulledElementCount > 0,
            $"Expected Telemetry.CulledElementCount > 0 during partial repaint, got {root.Telemetry.CulledElementCount}.");
        Assert.Equal(0, canvas.SaveDepth);
    }

    private sealed class TrackingCard : MacCard
    {
        public TrackingCard(string title, string subtitle)
            : base(title, subtitle)
        {
        }

        public int RenderCount { get; private set; }

        public void ResetRenderCount() => RenderCount = 0;

        protected override void OnRender(IMacCanvas canvas)
        {
            RenderCount++;
            base.OnRender(canvas);
        }
    }

    private sealed class MockRetainedGpuWindow : IPlatformWindow, IPerformanceWindowCapability
    {
        public IntPtr NativeHandle => IntPtr.Zero;
        public MacSize ClientSize => new(1000f, 700f);
        public float DpiScale => 1f;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive => true;
        public bool SupportsPerPixelTransparency => true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend { get; set; } = RenderBackendType.AngleEgl;
        public string RendererDescription => "Mock ANGLE D3D11 Retained";
        public BackendSelectionResult BackendDiagnostics =>
            new(ActiveBackend, RendererDescription, Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; } = MacWindowMinimizeEffect.None;
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost => null;
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

        public bool SupportsPreservedBackBuffer { get; set; } = true;
        public bool IsRetainedGpuLayerActive { get; set; } = true;
        public long GpuResourceCacheBytes { get; set; }
        public Func<double?>? NextWakeDelayProvider { get; set; }

        public int ApplyPerformanceModeCalls { get; private set; }
        public MacPerformanceMode LastAppliedPerformanceMode { get; private set; } = MacPerformanceMode.Balanced;
        public int ApplyFrameRatePolicyCalls { get; private set; }
        public MacFrameRateLimitMode LastAppliedFrameRateMode { get; private set; } = MacFrameRateLimitMode.AutoVSync;
        public int LastAppliedTargetFps { get; private set; }

        public void ApplyPerformanceMode(MacPerformanceMode mode)
        {
            ApplyPerformanceModeCalls++;
            LastAppliedPerformanceMode = mode;
        }

        public void ApplyFrameRatePolicy(MacFrameRateLimitMode mode, int targetFps)
        {
            ApplyFrameRatePolicyCalls++;
            LastAppliedFrameRateMode = mode;
            LastAppliedTargetFps = targetFps;
        }

        public void PurgeIdleResources() { }
        public void Show() { }
        public void Close() { }
        public void Minimize() { }
        public void ToggleMaximize() { }
        public void BeginWindowDrag() { }
        public void SetCursor(MacCursorType cursor) { }
        public void Invalidate() { }
        public void PlayMinimizeEffectPreview() { }
        public void PlayMaximizeEffectPreview() { }
        public void SetImeCaretRect(MacRect dipRect) { }
        public void SetWindowIcon(MacImageSource? icon) { }
        public void SetBackdrop(MacWindowBackdropType backdrop) { }
        public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0) { }
        public void Dispose() { }

        public event Action<IMacCanvas, MacSize, float>? RenderFrame { add { } remove { } }
        public event Action<MacSize>? Resized { add { } remove { } }
        public event Action<float>? DpiChanged { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerMoved { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerPressed { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerReleased { add { } remove { } }
        public event Action? PointerExited { add { } remove { } }
        public event Action<MacScrollEventArgs>? ScrollWheel { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyDown { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyUp { add { } remove { } }
        public event Action<MacTextInputEventArgs>? TextInput { add { } remove { } }
        public event Action<MacImeCompositionEventArgs>? ImeComposition { add { } remove { } }
        public event Action<bool>? ActivationChanged { add { } remove { } }
        public event Action<MacWindowClosingEventArgs>? Closing { add { } remove { } }
        public event Action<MacFileDropEventArgs>? FilesDropped { add { } remove { } }
        public event Action<MacThemeMode>? SystemThemeChanged { add { } remove { } }
        public event Action? Closed { add { } remove { } }
    }
}
