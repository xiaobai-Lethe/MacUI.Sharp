using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.V03;

/// <summary>
/// Comprehensive test suite for V0.3-RC2 multi-style window minimize (6 effects)
/// and smooth dual-snapshot maximize/fullscreen/restore (6 effects) math, Skia rendering,
/// and global MacConfig / MacAppBuilder synchronization.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V03WindowTransitionsTests
{
    [Fact]
    public void MacGenieMeshCalculator_AllSixMinimizeEffects_ProduceValidMeshesAndBoundedOpacity()
    {
        var src = new MacRect(180f, 120f, 960f, 640f);
        var dst = new MacRect(620f, 1020f, 56f, 36f);
        MacGenieGeometry geom = MacGenieMeshCalculator.ComputeOverlayGeometry(src, dst, MacDockEdge.Bottom, 16f);

        MacWindowMinimizeEffect[] effects =
        {
            MacWindowMinimizeEffect.None,
            MacWindowMinimizeEffect.Genie,
            MacWindowMinimizeEffect.Scale,
            MacWindowMinimizeEffect.FadeSlide,
            MacWindowMinimizeEffect.Suck,
            MacWindowMinimizeEffect.FlipCollapse
        };

        float[] samples = { 0f, 0.25f, 0.5f, 0.75f, 1f };

        foreach (MacWindowMinimizeEffect effect in effects)
        {
            foreach (float p in samples)
            {
                MacGenieMeshCalculator.BuildTriangleMesh(
                    geom,
                    effect,
                    p,
                    cols: 12,
                    rows: 16,
                    textureWidth: 960f,
                    textureHeight: 640f,
                    out MacPoint[] positions,
                    out MacPoint[] texCoords,
                    out ushort[] indices,
                    out float opacity);

                Assert.Equal(13 * 17, positions.Length);
                Assert.Equal(positions.Length, texCoords.Length);
                Assert.Equal(12 * 16 * 6, indices.Length);
                Assert.InRange(opacity, 0f, 1f);

                for (int i = 0; i < positions.Length; i++)
                {
                    Assert.False(float.IsNaN(positions[i].X) || float.IsInfinity(positions[i].X));
                    Assert.False(float.IsNaN(positions[i].Y) || float.IsInfinity(positions[i].Y));
                }
            }
        }
    }

    [Fact]
    public void MacGenieMeshCalculator_SuckFadeSlideAndFlipCollapse_DeformAndFadeDistinctly()
    {
        var src = new MacRect(100f, 100f, 800f, 500f);
        var dst = new MacRect(472f, 980f, 56f, 36f);
        MacGenieGeometry geom = MacGenieMeshCalculator.ComputeOverlayGeometry(src, dst, MacDockEdge.Bottom, 16f);

        // FadeSlide reaches 0 opacity at p = 1
        Assert.Equal(0f, MacGenieMeshCalculator.EvaluateOpacity(MacWindowMinimizeEffect.FadeSlide, 1f), precision: 3);
        Assert.Equal(1f, MacGenieMeshCalculator.EvaluateOpacity(MacWindowMinimizeEffect.FadeSlide, 0f), precision: 3);

        // FlipCollapse collapses horizontal span significantly at p = 0.75
        MacGenieMeshCalculator.BuildTriangleMesh(
            geom,
            MacWindowMinimizeEffect.FlipCollapse,
            0.75f,
            cols: 8,
            rows: 8,
            textureWidth: 800f,
            textureHeight: 500f,
            out MacPoint[] flipPos,
            out _,
            out _,
            out float flipOpacity);
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        for (int i = 0; i < flipPos.Length; i++)
        {
            if (flipPos[i].X < minX) minX = flipPos[i].X;
            if (flipPos[i].X > maxX) maxX = flipPos[i].X;
        }
        Assert.True((maxX - minX) < src.Width * 0.55f);
        Assert.True(flipOpacity < 0.8f);

        // Suck converges vertices toward target dock at p = 1.0
        MacGenieMeshCalculator.BuildTriangleMesh(
            geom,
            MacWindowMinimizeEffect.Suck,
            1.0f,
            cols: 8,
            rows: 8,
            textureWidth: 800f,
            textureHeight: 500f,
            out MacPoint[] suckPos,
            out _,
            out _,
            out _);
        for (int i = 0; i < suckPos.Length; i++)
        {
            Assert.True(Math.Abs(suckPos[i].X - geom.TargetRectLocal.CenterX) <= geom.TargetRectLocal.Width);
            Assert.True(Math.Abs(suckPos[i].Y - geom.TargetRectLocal.CenterY) <= geom.TargetRectLocal.Height);
        }
    }

    [Fact]
    public void MacWindowMaximizeCalculator_ComputeOverlayGeometry_EnclosesBothRectsWithPadding()
    {
        var normal = new MacRect(200f, 120f, 960f, 640f);
        var full = new MacRect(0f, 0f, 1920f, 1040f);

        MacWindowMaximizeGeometry geom = MacWindowMaximizeCalculator.ComputeOverlayGeometry(normal, full, padding: 16f);

        Assert.Equal(-16f, geom.OverlayBounds.X, precision: 2);
        Assert.Equal(-16f, geom.OverlayBounds.Y, precision: 2);
        Assert.Equal(1952f, geom.OverlayBounds.Width, precision: 2);
        Assert.Equal(1072f, geom.OverlayBounds.Height, precision: 2);
        Assert.Equal(216f, geom.FromRectLocal.X, precision: 2);
        Assert.Equal(136f, geom.FromRectLocal.Y, precision: 2);
        Assert.Equal(16f, geom.ToRectLocal.X, precision: 2);
        Assert.Equal(16f, geom.ToRectLocal.Y, precision: 2);
    }

    [Fact]
    public void MacWindowMaximizeCalculator_AllSixEffects_EvaluateBoundsOpacityRadiusBlurAndRim()
    {
        var fromRect = new MacRect(200f, 100f, 900f, 600f);
        var toRect = new MacRect(0f, 0f, 1920f, 1040f);

        MacWindowMaximizeEffect[] effects =
        {
            MacWindowMaximizeEffect.None,
            MacWindowMaximizeEffect.SmoothMorph,
            MacWindowMaximizeEffect.SpringZoom,
            MacWindowMaximizeEffect.LiquidExpand,
            MacWindowMaximizeEffect.CrossFade,
            MacWindowMaximizeEffect.GlassBlur
        };

        foreach (MacWindowMaximizeEffect effect in effects)
        {
            MacWindowMaximizeFrame end = MacWindowMaximizeCalculator.Evaluate(fromRect, toRect, effect, 1f, isMaximizing: true, normalCornerRadius: 12f);
            Assert.Equal(toRect.Width, end.CurrentRect.Width, precision: 2);
            Assert.Equal(toRect.Height, end.CurrentRect.Height, precision: 2);
            Assert.Equal(0f, end.FromOpacity, precision: 3);
            Assert.Equal(1f, end.ToOpacity, precision: 3);
            Assert.Equal(0f, end.CornerRadius, precision: 3);

            MacWindowMaximizeFrame mid = MacWindowMaximizeCalculator.Evaluate(fromRect, toRect, effect, 0.5f, isMaximizing: true, normalCornerRadius: 12f);
            Assert.InRange(mid.FromOpacity, 0f, 1f);
            Assert.InRange(mid.ToOpacity, 0f, 1f);
            Assert.True(mid.CurrentRect.Width > 0f && mid.CurrentRect.Height > 0f);
        }

        // GlassBlur applies positive mid-transition blur sigma and returns to 0 at end
        MacWindowMaximizeFrame blurMid = MacWindowMaximizeCalculator.Evaluate(fromRect, toRect, MacWindowMaximizeEffect.GlassBlur, 0.5f, isMaximizing: true);
        MacWindowMaximizeFrame blurEnd = MacWindowMaximizeCalculator.Evaluate(fromRect, toRect, MacWindowMaximizeEffect.GlassBlur, 1f, isMaximizing: true);
        Assert.True(blurMid.BlurSigma > 2f);
        Assert.Equal(0f, blurEnd.BlurSigma, precision: 3);

        // LiquidExpand glows specular rim mid-transition and restores normal corner radius when unmaximizing
        MacWindowMaximizeFrame liquidMid = MacWindowMaximizeCalculator.Evaluate(toRect, fromRect, MacWindowMaximizeEffect.LiquidExpand, 0.5f, isMaximizing: false, normalCornerRadius: 12f);
        MacWindowMaximizeFrame liquidEnd = MacWindowMaximizeCalculator.Evaluate(toRect, fromRect, MacWindowMaximizeEffect.LiquidExpand, 1f, isMaximizing: false, normalCornerRadius: 12f);
        Assert.True(liquidMid.SpecularRimOpacity > 0.5f);
        Assert.Equal(12f, liquidEnd.CornerRadius, precision: 2);
    }

    [Fact]
    public void MacWindowMaximizeRenderer_DualSnapshotMorph_RendersNonEmptyPixelsForAllEffects()
    {
        using var fromBmp = new SKBitmap(new SKImageInfo(160, 100, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(fromBmp))
            c.Clear(new SKColor(40, 120, 240, 255));

        using var toBmp = new SKBitmap(new SKImageInfo(320, 200, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(toBmp))
            c.Clear(new SKColor(20, 184, 166, 255));

        using SKImage fromImg = SKImage.FromBitmap(fromBmp);
        using SKImage toImg = SKImage.FromBitmap(toBmp);

        var fromRect = new MacRect(80f, 50f, 160f, 100f);
        var toRect = new MacRect(0f, 0f, 320f, 200f);
        MacWindowMaximizeGeometry geom = MacWindowMaximizeCalculator.ComputeOverlayGeometry(fromRect, toRect, padding: 8f);

        using var target = new SKBitmap(new SKImageInfo(336, 216, SKColorType.Bgra8888, SKAlphaType.Premul));

        foreach (MacWindowMaximizeEffect effect in new[]
        {
            MacWindowMaximizeEffect.SmoothMorph,
            MacWindowMaximizeEffect.SpringZoom,
            MacWindowMaximizeEffect.LiquidExpand,
            MacWindowMaximizeEffect.CrossFade,
            MacWindowMaximizeEffect.GlassBlur
        })
        {
            MacWindowMaximizeRenderer.RenderFrameToBitmap(
                target,
                fromImg,
                toImg,
                geom,
                effect,
                progress: 0.5f,
                isMaximizing: true,
                normalCornerRadius: 10f,
                drawShadow: true);

            SKColor centerPixel = target.GetPixel(target.Width / 2, target.Height / 2);
            Assert.True(centerPixel.Alpha > 200, $"Expected opaque blended center pixel for {effect}, got alpha={centerPixel.Alpha}");
        }
    }

    [Fact]
    public void MacGenieEffectRenderer_NewMinimizeEffects_RenderVisiblePixelsOnSoftwareBitmap()
    {
        using var snapBmp = new SKBitmap(new SKImageInfo(200, 140, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(snapBmp))
            c.Clear(new SKColor(99, 102, 241, 255));
        using SKImage snapImg = SKImage.FromBitmap(snapBmp);

        var src = new MacRect(60f, 20f, 200f, 140f);
        var dst = new MacRect(132f, 220f, 56f, 36f);
        MacGenieGeometry geom = MacGenieMeshCalculator.ComputeOverlayGeometry(src, dst, MacDockEdge.Bottom, 12f);

        using var target = new SKBitmap(new SKImageInfo(
            (int)Math.Ceiling(geom.OverlayBounds.Width),
            (int)Math.Ceiling(geom.OverlayBounds.Height),
            SKColorType.Bgra8888,
            SKAlphaType.Premul));

        foreach (MacWindowMinimizeEffect effect in new[]
        {
            MacWindowMinimizeEffect.FadeSlide,
            MacWindowMinimizeEffect.Suck,
            MacWindowMinimizeEffect.FlipCollapse
        })
        {
            MacGenieEffectRenderer.RenderFrameToBitmap(target, snapImg, geom, effect, progress: 0.35f, cols: 16, rows: 20);
            bool hasVisible = false;
            for (int y = 0; y < target.Height && !hasVisible; y += 4)
            {
                for (int x = 0; x < target.Width; x += 4)
                {
                    if (target.GetPixel(x, y).Alpha > 20)
                    {
                        hasVisible = true;
                        break;
                    }
                }
            }
            Assert.True(hasVisible, $"Expected rendered pixels for minimize effect {effect}");
        }
    }

    [Fact]
    public void MacConfig_MaximizeEffect_SynchronizesAttachedWindowsAndResetsCleanly()
    {
        try
        {
            MacConfig.ResetDefaults();
            Assert.Equal(MacWindowMaximizeEffect.SmoothMorph, MacConfig.MaximizeEffect);
            Assert.Equal(280, MacConfig.MaximizeDurationMs);

            var root = new MacWindowRoot(MacTheme.Light());
            var window = new TransitionMockWindow();
            using IDisposable handle = MacConfig.AttachWindow(root, window);

            MacWindowMaximizeEffect? observedEffect = null;
            int? observedDuration = null;
            Action<MacWindowMaximizeEffect, int> handler = (e, d) =>
            {
                observedEffect = e;
                observedDuration = d;
            };
            MacConfig.MaximizeEffectChanged += handler;
            try
            {
                MacConfig.SetMaximizeEffect(MacWindowMaximizeEffect.LiquidExpand, 340);
                Assert.Equal(MacWindowMaximizeEffect.LiquidExpand, MacConfig.MaximizeEffect);
                Assert.Equal(340, MacConfig.MaximizeDurationMs);
                Assert.Equal(MacWindowMaximizeEffect.LiquidExpand, window.MaximizeEffect);
                Assert.Equal(340, window.MaximizeEffectDurationMs);
                Assert.Equal(MacWindowMaximizeEffect.LiquidExpand, observedEffect);
                Assert.Equal(340, observedDuration);
            }
            finally
            {
                MacConfig.MaximizeEffectChanged -= handler;
            }
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public void MacAppBuilder_UseMaximizeEffectAndMinimizeEffect_ConfigureOptionsCleanly()
    {
        try
        {
            MacConfig.ResetDefaults();
            MacAppBuilder builder = MacApp.Create()
                .UseMinimizeEffect(MacWindowMinimizeEffect.Suck, 420)
                .UseMaximizeEffect(MacWindowMaximizeEffect.GlassBlur, 320);

            Assert.NotNull(builder);

            var options = new MacWindowTransitionOptions
            {
                MinimizeEffect = MacWindowMinimizeEffect.FlipCollapse,
                DurationMs = 310,
                MaximizeEffect = MacWindowMaximizeEffect.SpringZoom,
                MaximizeDurationMs = 260
            };

            Assert.Equal(MacWindowMinimizeEffect.FlipCollapse, options.MinimizeEffect);
            Assert.Equal(MacWindowMaximizeEffect.SpringZoom, options.MaximizeEffect);
            Assert.Equal(260, options.MaximizeDurationMs);
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public void MacWindowMaximizeCalculator_AllFiveAnimatedEffects_AreVisuallyDistinct()
    {
        var fromRect = new MacRect(240f, 140f, 960f, 620f);
        var toRect = new MacRect(0f, 0f, 1920f, 1040f);

        // 1. CrossFade keeps outgoing & incoming at separate aspect-preserving rects (zero stretching)
        MacWindowMaximizeFrame crossMid = MacWindowMaximizeCalculator.Evaluate(fromRect, toRect, MacWindowMaximizeEffect.CrossFade, 0.45f, isMaximizing: true);
        Assert.True(Math.Abs(crossMid.EffectiveFromRect.Width - crossMid.EffectiveToRect.Width) > 300f);

        // 2. SpringZoom performs visible anticipation pullback at p=0.12 (smaller than fromRect!)
        MacWindowMaximizeFrame springPull = MacWindowMaximizeCalculator.Evaluate(fromRect, toRect, MacWindowMaximizeEffect.SpringZoom, 0.12f, isMaximizing: true);
        Assert.True(springPull.CurrentRect.Width < fromRect.Width * 0.97f);

        // 3. LiquidExpand activates diagonal sheen, strong specular rim, and liquid-droplet rounded corners
        MacWindowMaximizeFrame liquidMid = MacWindowMaximizeCalculator.Evaluate(fromRect, toRect, MacWindowMaximizeEffect.LiquidExpand, 0.5f, isMaximizing: true, normalCornerRadius: 12f);
        Assert.True(liquidMid.SpecularRimOpacity > 0.8f);
        Assert.InRange(liquidMid.SheenProgress, 0.4f, 0.6f);
        Assert.True(liquidMid.CornerRadius > 20f);

        // 4. GlassBlur produces strong depth-of-field bokeh sigma mid-flight
        MacWindowMaximizeFrame blurMid = MacWindowMaximizeCalculator.Evaluate(fromRect, toRect, MacWindowMaximizeEffect.GlassBlur, 0.5f, isMaximizing: true);
        Assert.True(blurMid.BlurSigma > 10f);

        // 5. Render all 5 animated effects at p=0.42 with high-contrast patterned snapshots and verify every effect yields distinct pixels
        using SKImage fromSnap = CreatePatternSnapshot(240, 150, new SKColor(28, 78, 216, 255), new SKColor(250, 204, 21, 255));
        using SKImage toSnap = CreatePatternSnapshot(400, 240, new SKColor(15, 118, 110, 255), new SKColor(244, 63, 94, 255));
        using SKImage? fromBlur = MacWindowMaximizeRenderer.CreatePreBlurredSnapshot(fromSnap);
        using SKImage? toBlur = MacWindowMaximizeRenderer.CreatePreBlurredSnapshot(toSnap);
        Assert.NotNull(fromBlur);
        Assert.NotNull(toBlur);

        MacWindowMaximizeGeometry geom = MacWindowMaximizeCalculator.ComputeOverlayGeometry(
            new MacRect(80f, 45f, 240f, 150f),
            new MacRect(0f, 0f, 400f, 240f),
            padding: 20f);

        var hashes = new HashSet<ulong>();
        MacWindowMaximizeEffect[] animatedEffects =
        {
            MacWindowMaximizeEffect.SmoothMorph,
            MacWindowMaximizeEffect.SpringZoom,
            MacWindowMaximizeEffect.LiquidExpand,
            MacWindowMaximizeEffect.CrossFade,
            MacWindowMaximizeEffect.GlassBlur
        };

        foreach (MacWindowMaximizeEffect effect in animatedEffects)
        {
            using var surface = SKSurface.Create(new SKImageInfo(440, 280, SKColorType.Bgra8888, SKAlphaType.Premul));
            Assert.NotNull(surface);
            surface!.Canvas.Clear(SKColors.Transparent);

            SKRect dirty = MacWindowMaximizeRenderer.RenderFrameToCanvas(
                surface.Canvas,
                fromSnap,
                toSnap,
                geom,
                effect,
                progress: 0.42f,
                isMaximizing: true,
                normalCornerRadius: 12f,
                drawShadow: true,
                fromBlurredSnapshot: effect == MacWindowMaximizeEffect.GlassBlur ? fromBlur : null,
                toBlurredSnapshot: effect == MacWindowMaximizeEffect.GlassBlur ? toBlur : null);

            Assert.True(dirty.Width > 100f && dirty.Height > 80f);
            surface.Flush();

            using SKImage rendered = surface.Snapshot();
            using SKBitmap bmp = SKBitmap.FromImage(rendered);
            ulong hash = ComputePixelHash(bmp);
            Assert.True(hashes.Add(hash), $"Expected {effect} to render visually distinct pixels from all other maximize effects.");
        }
    }

    [Fact]
    public void MacTransitionContentControl_OnSkiaCanvas_CachesSnapshotsOnceAcrossAllAnimationFrames()
    {
        try
        {
            MacConfig.ResetDefaults();

            var pageA = new CountingRenderElement(MacColor.FromHex("#2563EB"));
            var pageB = new CountingRenderElement(MacColor.FromHex("#10B981"));
            var host = new MacTransitionContentControl(pageA)
            {
                Transition = MacPageTransitionKind.ScalePush,
                DurationSeconds = 0.28,
                CacheTransitionSnapshots = true
            };

            var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass))
            {
                Content = host
            };

            using var surface = SKSurface.Create(new SKImageInfo(480, 320, SKColorType.Bgra8888, SKAlphaType.Premul));
            Assert.NotNull(surface);

            // Initial idle render so _hasRenderedOnce = true
            using (var canvas = new SkiaMacCanvas(surface!.Canvas))
                root.RenderToCanvas(canvas, new MacSize(480f, 320f));

            pageA.RenderCount = 0;
            pageB.RenderCount = 0;

            // Trigger transition and render 12 consecutive frames across the animation
            host.TransitionTo(pageB, MacTransitionDirection.Forward);
            Assert.True(host.IsTransitioning);

            for (int frame = 0; frame < 12; frame++)
            {
                using (var canvas = new SkiaMacCanvas(surface.Canvas))
                    root.RenderToCanvas(canvas, new MacSize(480f, 320f));

                root.StepAnimations(0.02);
            }

            // Each page must be rasterized ONLY ONCE into a cached snapshot across all 12 animated frames!
            Assert.Equal(1, pageA.RenderCount);
            Assert.Equal(1, pageB.RenderCount);

            // Finish transition and verify snapshots are cleanly released and normal live rendering resumes
            root.StepAnimations(0.5);
            Assert.False(host.IsTransitioning);
            using (var canvas = new SkiaMacCanvas(surface.Canvas))
                root.RenderToCanvas(canvas, new MacSize(480f, 320f));
            Assert.Equal(2, pageB.RenderCount);
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public void MacTabView_OnSkiaCanvas_CachesTabSnapshotsOnceAcrossTransitionFrames()
    {
        try
        {
            MacConfig.ResetDefaults();

            var tabA = new CountingRenderElement(MacColor.FromHex("#3B82F6"));
            var tabB = new CountingRenderElement(MacColor.FromHex("#F59E0B"));
            var tabView = new MacTabView
            {
                ContentTransition = MacPageTransitionKind.SlideHorizontal,
                TransitionDurationSeconds = 0.24,
                CacheTransitionSnapshots = true
            };
            tabView.AddTab("a", "Tab A", tabA).AddTab("b", "Tab B", tabB);

            var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass))
            {
                Content = tabView
            };

            using var surface = SKSurface.Create(new SKImageInfo(480, 320, SKColorType.Bgra8888, SKAlphaType.Premul));
            Assert.NotNull(surface);

            using (var canvas = new SkiaMacCanvas(surface!.Canvas))
                root.RenderToCanvas(canvas, new MacSize(480f, 320f));

            tabA.RenderCount = 0;
            tabB.RenderCount = 0;

            tabView.SelectTab(1);
            Assert.True(tabView.IsContentTransitioning);

            for (int frame = 0; frame < 10; frame++)
            {
                using (var canvas = new SkiaMacCanvas(surface.Canvas))
                    root.RenderToCanvas(canvas, new MacSize(480f, 320f));

                root.StepAnimations(0.02);
            }

            Assert.Equal(1, tabA.RenderCount);
            Assert.Equal(1, tabB.RenderCount);

            root.StepAnimations(0.5);
            Assert.False(tabView.IsContentTransitioning);
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public void MacDrawer_AndInteractiveControls_ReportHasActiveAnimationWhileAnimatingAndFalseWhenSettled()
    {
        try
        {
            MacConfig.ResetDefaults();

            var drawer = new MacDrawer("Settings", "Appearance");
            var toggle = new MacSwitch(false, "Liquid Glass");
            toggle.SnapAnimation();
            var seg = new MacSegmentedControl(new[] { "A", "B" }) { SelectedIndex = 0 };
            seg.SnapAnimation();
            var toasts = new MacToastManager();

            var container = new MacStackPanel(MacOrientation.Vertical, 8f)
                .AddRange(toggle, seg, drawer, toasts);
            var root = new MacWindowRoot(MacTheme.Light()) { Content = container };

            using var surface = SKSurface.Create(new SKImageInfo(800, 600, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var canvas = new SkiaMacCanvas(surface!.Canvas))
                root.RenderToCanvas(canvas, new MacSize(800f, 600f));

            // Idle state: no active animations, HasPendingRender is false (0% idle CPU)
            Assert.False(drawer.HasActiveAnimation);
            Assert.False(toggle.HasActiveAnimation);
            Assert.False(seg.HasActiveAnimation);
            Assert.False(toasts.HasActiveAnimation);
            Assert.False(root.HasPendingRender);

            // Opening the drawer immediately reports HasActiveAnimation & keeps HasPendingRender true until settled!
            drawer.Open();
            Assert.True(drawer.HasActiveAnimation);
            Assert.True(root.HasPendingRender);

            for (int i = 0; i < 90; i++)
                root.StepAnimations(1.0 / 60.0);

            Assert.True(drawer.SlideProgress.Value > 0.98);
            Assert.False(drawer.HasActiveAnimation);

            // Toggling MacSwitch & MacSegmentedControl also report HasActiveAnimation while springs move
            toggle.IsOn = true;
            Assert.True(toggle.HasActiveAnimation);
            seg.SelectedIndex = 1;
            Assert.True(seg.HasActiveAnimation);

            for (int i = 0; i < 90; i++)
                root.StepAnimations(1.0 / 60.0);

            Assert.False(toggle.HasActiveAnimation);
            Assert.False(seg.HasActiveAnimation);

            // Showing a toast reports HasActiveAnimation until auto-dismissed
            toasts.Show("Saved", MacAlertSeverity.Success, durationSeconds: 0.2);
            Assert.True(toasts.HasActiveAnimation);
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public async Task MacDispatcher_InstallSynchronizationContext_AndRunBackgroundAsync_MarshalOffAndBackToUiThread()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var mockHost = new DispatcherTestHost();

        int uiThreadId = -1;
        int workerThreadId = -1;
        int uiCompletedResult = -1;
        bool postedToUi = false;
        Task<int>? capturedTask = null;

        // Run the simulated UI loop on a dedicated thread so SynchronizationContext enter & restore
        // occur strictly on the exact same UI thread while the xUnit method awaits asynchronously.
        await Task.Run(() =>
        {
            uiThreadId = Thread.CurrentThread.ManagedThreadId;

            using (MacDispatcher.InstallSynchronizationContext(mockHost))
            {
                Assert.True(MacDispatcher.CheckAccess());
                Assert.Equal(uiThreadId, MacDispatcher.UiThreadId);
                Assert.IsType<MacUiSynchronizationContext>(SynchronizationContext.Current);

                Task<int> workTask = MacDispatcher.RunBackgroundAsync(
                    () =>
                    {
                        workerThreadId = Thread.CurrentThread.ManagedThreadId;
                        Assert.False(MacDispatcher.CheckAccess());
                        return 42;
                    },
                    onUiCompleted: value =>
                    {
                        postedToUi = true;
                        uiCompletedResult = value;
                    },
                    cancellationToken: ct);

                capturedTask = workTask;

                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!workTask.IsCompleted && sw.ElapsedMilliseconds < 3000)
                {
                    mockHost.Drain();
                    Thread.Sleep(5);
                }
                mockHost.Drain();
                Assert.True(workTask.IsCompleted);
            }
        }, ct);

        Assert.NotNull(capturedTask);
        int taskResult = await capturedTask!;
        Assert.Equal(42, taskResult);
        Assert.Equal(42, uiCompletedResult);
        Assert.True(postedToUi);
        Assert.True(mockHost.PostedCount >= 1);
        Assert.NotEqual(uiThreadId, workerThreadId);
        Assert.Null(MacDispatcher.UiThreadId);
    }

    private sealed class DispatcherTestHost : IPlatformHost
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _queue = new();
        public int PostedCount;
        public string PlatformName => "TestHost";
        public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null) =>
            throw new NotSupportedException();
        public void Run(IPlatformWindow mainWindow) { }
        public void RequestExit() { }
        public void PostToUiThread(Action action)
        {
            System.Threading.Interlocked.Increment(ref PostedCount);
            _queue.Enqueue(action);
        }
        public void Drain()
        {
            while (_queue.TryDequeue(out Action? action))
                action();
        }
        public void Dispose() { }
    }

    private static SKImage CreatePatternSnapshot(int w, int h, SKColor bg, SKColor stripe)
    {
        using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(bg);
            using var p = new SKPaint { Color = stripe, IsAntialias = true };
            for (int x = 16; x < w; x += 32)
                c.DrawRect(SKRect.Create(x, 12, 12, h - 24), p);
        }
        return SKImage.FromBitmap(bmp);
    }

    private static ulong ComputePixelHash(SKBitmap bmp)
    {
        ulong hash = 14695981039346656037UL;
        for (int y = 0; y < bmp.Height; y += 4)
        {
            for (int x = 0; x < bmp.Width; x += 4)
            {
                SKColor c = bmp.GetPixel(x, y);
                hash ^= (uint)c;
                hash *= 1099511628211UL;
            }
        }
        return hash;
    }

    private sealed class CountingRenderElement : MacElement
    {
        private readonly MacColor _fill;

        public CountingRenderElement(MacColor fill)
        {
            _fill = fill;
        }

        public int RenderCount { get; set; }

        protected override MacSize MeasureOverride(MacSize availableSize) =>
            new(
                float.IsInfinity(availableSize.Width) ? 300f : availableSize.Width,
                float.IsInfinity(availableSize.Height) ? 200f : availableSize.Height);

        protected override void OnRender(IMacCanvas canvas)
        {
            RenderCount++;
            canvas.DrawRoundRect(Bounds, new MacCornerRadius(12f), new MacSolidBrush(_fill));
        }
    }

    private sealed class TransitionMockWindow : IPlatformWindow
    {
        public IntPtr NativeHandle => IntPtr.Zero;
        public MacSize ClientSize => new(800f, 600f);
        public float DpiScale => 1f;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive => true;
        public bool SupportsPerPixelTransparency => false;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend => RenderBackendType.Software;
        public string RendererDescription => "Mock";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "Mock", Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; }
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost => null;
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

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
