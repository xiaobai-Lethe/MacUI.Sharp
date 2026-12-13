using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Win32;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.Platform;

public sealed class PlatformGenieTransitionTests
{
    [Fact]
    public void MacWindowOptions_TransitionOptions_DefaultsToNoneAnd360Ms()
    {
        var windowOptions = new MacWindowOptions();

        Assert.NotNull(windowOptions.TransitionOptions);
        Assert.Equal(MacWindowMinimizeEffect.None, windowOptions.TransitionOptions.MinimizeEffect);
        Assert.Equal(360, windowOptions.TransitionOptions.DurationMs);
        Assert.Equal(24, windowOptions.TransitionOptions.MeshColumns);
        Assert.Equal(32, windowOptions.TransitionOptions.MeshRows);

        windowOptions.TransitionOptions.MinimizeEffect = MacWindowMinimizeEffect.Genie;
        windowOptions.TransitionOptions.DurationMs = 420;
        Assert.Equal(MacWindowMinimizeEffect.Genie, windowOptions.TransitionOptions.MinimizeEffect);
        Assert.Equal(420, windowOptions.TransitionOptions.DurationMs);
    }

    [Theory]
    [InlineData(Win32Native.ABE_LEFT, MacDockEdge.Left)]
    [InlineData(Win32Native.ABE_TOP, MacDockEdge.Top)]
    [InlineData(Win32Native.ABE_RIGHT, MacDockEdge.Right)]
    [InlineData(Win32Native.ABE_BOTTOM, MacDockEdge.Bottom)]
    [InlineData(99u, MacDockEdge.Bottom)]
    public void Win32GenieMathHelper_MapAppBarEdge_MapsAllEdgesSafely(uint appBarEdge, MacDockEdge expected)
    {
        Assert.Equal(expected, Win32GenieMathHelper.MapAppBarEdge(appBarEdge));
    }

    [Theory]
    [InlineData(MacDockEdge.Bottom, 0f, 1032f, 1920f, 48f, 1.0f)]
    [InlineData(MacDockEdge.Top, 0f, 0f, 1920f, 48f, 1.0f)]
    [InlineData(MacDockEdge.Left, 0f, 0f, 64f, 1080f, 1.0f)]
    [InlineData(MacDockEdge.Right, 1856f, 0f, 64f, 1080f, 1.0f)]
    [InlineData(MacDockEdge.Bottom, 0f, 1368f, 2560f, 72f, 1.5f)]
    [InlineData(MacDockEdge.Right, 3728f, 0f, 112f, 2160f, 2.0f)]
    public void Win32GenieMathHelper_ComputeTaskbarTargetRect_ClampsWithinTaskbarForAllEdgesAndOffsets(
        MacDockEdge edge,
        float tbX,
        float tbY,
        float tbW,
        float tbH,
        float dpiScale)
    {
        var taskbar = new MacRect(tbX, tbY, tbW, tbH);
        var windowSamples = new[]
        {
            new MacRect(320f, 180f, 900f, 620f),      // Centered / normal window
            new MacRect(-1200f, -900f, 600f, 420f),   // Dragged far past top-left
            new MacRect(5000f, 4000f, 600f, 420f),    // Dragged far past bottom-right
            MacRect.Empty                              // Empty reference rect -> taskbar center
        };

        foreach (MacRect windowRect in windowSamples)
        {
            MacRect target = Win32GenieMathHelper.ComputeTaskbarTargetRect(windowRect, taskbar, edge, dpiScale);

            Assert.True(target.Width > 0f && !float.IsNaN(target.Width) && !float.IsInfinity(target.Width));
            Assert.True(target.Height > 0f && !float.IsNaN(target.Height) && !float.IsInfinity(target.Height));

            // Strictly clamped inside taskbar rectangle.
            Assert.True(target.Left >= taskbar.Left - 0.01f, $"Target left {target.Left} escaped taskbar left {taskbar.Left} for {edge}.");
            Assert.True(target.Right <= taskbar.Right + 0.01f, $"Target right {target.Right} escaped taskbar right {taskbar.Right} for {edge}.");
            Assert.True(target.Top >= taskbar.Top - 0.01f, $"Target top {target.Top} escaped taskbar top {taskbar.Top} for {edge}.");
            Assert.True(target.Bottom <= taskbar.Bottom + 0.01f, $"Target bottom {target.Bottom} escaped taskbar bottom {taskbar.Bottom} for {edge}.");

            if (edge == MacDockEdge.Left || edge == MacDockEdge.Right)
            {
                Assert.True(target.Height >= target.Width, $"Vertical taskbar slot should be taller than wide ({target.Width}x{target.Height}).");
            }
            else
            {
                Assert.True(target.Width >= target.Height, $"Horizontal taskbar slot should be wider than tall ({target.Width}x{target.Height}).");
            }
        }
    }

    [Theory]
    [InlineData(MacDockEdge.Bottom, 0f, 1078f, 1920f, 2f, 0f)]
    [InlineData(MacDockEdge.Top, 0f, 0f, 1920f, 2f, float.NaN)]
    [InlineData(MacDockEdge.Left, 0f, 0f, 2f, 1080f, -1.5f)]
    [InlineData(MacDockEdge.Right, 1918f, 0f, 2f, 1080f, float.PositiveInfinity)]
    public void Win32GenieMathHelper_ComputeTaskbarTargetRect_HandlesAutoHideAndInvalidDpiSafely(
        MacDockEdge edge,
        float tbX,
        float tbY,
        float tbW,
        float tbH,
        float invalidDpi)
    {
        var autoHideBar = new MacRect(tbX, tbY, tbW, tbH);
        var windowRect = new MacRect(400f, 200f, 800f, 540f);

        MacRect target = Win32GenieMathHelper.ComputeTaskbarTargetRect(windowRect, autoHideBar, edge, invalidDpi);

        Assert.False(float.IsNaN(target.X) || float.IsInfinity(target.X));
        Assert.False(float.IsNaN(target.Y) || float.IsInfinity(target.Y));
        Assert.True(target.Width >= 32f && target.Height >= 32f);
    }

    [Theory]
    [InlineData(MacDockEdge.Bottom)]
    [InlineData(MacDockEdge.Top)]
    [InlineData(MacDockEdge.Left)]
    [InlineData(MacDockEdge.Right)]
    public void Win32GenieMathHelper_FallbackAndMonitorInference_ProduceValidStrips(MacDockEdge edge)
    {
        var monitor = new MacRect(1920f, 0f, 1920f, 1080f);
        MacRect fallbackBar = Win32GenieMathHelper.ComputeFallbackTaskbarRect(monitor, edge, 1.25f);

        Assert.True(fallbackBar.Width > 0f && fallbackBar.Height > 0f);
        Assert.True(fallbackBar.Left >= monitor.Left && fallbackBar.Right <= monitor.Right + 0.01f);
        Assert.True(fallbackBar.Top >= monitor.Top && fallbackBar.Bottom <= monitor.Bottom + 0.01f);

        MacRect workWithBar = edge switch
        {
            MacDockEdge.Top => new MacRect(1920f, 48f, 1920f, 1032f),
            MacDockEdge.Left => new MacRect(1984f, 0f, 1856f, 1080f),
            MacDockEdge.Right => new MacRect(1920f, 0f, 1856f, 1080f),
            _ => new MacRect(1920f, 0f, 1920f, 1032f)
        };

        bool inferred = Win32GenieMathHelper.TryInferMonitorTaskbarStrip(monitor, workWithBar, edge, out MacRect inferredBar);
        Assert.True(inferred);
        Assert.True(inferredBar.Width >= 48f && inferredBar.Height >= 48f);

        bool noBar = Win32GenieMathHelper.TryInferMonitorTaskbarStrip(monitor, monitor, edge, out _);
        Assert.False(noBar);
    }

    [Fact]
    public void Win32GenieMathHelper_ComputeAlignedOverlayGeometry_SnapsBoundsToWholePixels()
    {
        var windowRect = new MacRect(120.4f, 80.7f, 640f, 420f);
        var dockRect = new MacRect(410.2f, 1038.3f, 56f, 36f);

        MacGenieGeometry aligned = Win32GenieMathHelper.ComputeAlignedOverlayGeometry(
            windowRect,
            dockRect,
            MacDockEdge.Bottom,
            padding: 24f);

        Assert.Equal(Math.Floor(aligned.OverlayBounds.X), aligned.OverlayBounds.X);
        Assert.Equal(Math.Floor(aligned.OverlayBounds.Y), aligned.OverlayBounds.Y);
        Assert.Equal(Math.Floor(aligned.OverlayBounds.Width), aligned.OverlayBounds.Width);
        Assert.Equal(Math.Floor(aligned.OverlayBounds.Height), aligned.OverlayBounds.Height);

        Assert.Equal(windowRect.X, aligned.OverlayBounds.X + aligned.SourceRectLocal.X, precision: 3);
        Assert.Equal(windowRect.Y, aligned.OverlayBounds.Y + aligned.SourceRectLocal.Y, precision: 3);
        Assert.Equal(dockRect.X, aligned.OverlayBounds.X + aligned.TargetRectLocal.X, precision: 3);
        Assert.Equal(dockRect.Y, aligned.OverlayBounds.Y + aligned.TargetRectLocal.Y, precision: 3);
    }

    [Fact]
    public void Win32Native_QueryTaskbarEdgeAndTarget_ExecutesSafelyAndReturnsFiniteTarget()
    {
        Win32Native.QueryTaskbarEdgeAndTarget(IntPtr.Zero, out MacDockEdge edge, out MacRect target);

        Assert.True(Enum.IsDefined(typeof(MacDockEdge), edge));
        Assert.False(float.IsNaN(target.X) || float.IsInfinity(target.X));
        Assert.False(float.IsNaN(target.Y) || float.IsInfinity(target.Y));
        Assert.True(target.Width > 0f && target.Height > 0f);
    }

    [Fact]
    public void X11GenieAnimator_ComputeDefaultDockTarget_ClampsAcrossWindowPositionsAndDpi()
    {
        var leftOffscreen = new MacRect(-500f, 100f, 600f, 400f);
        MacRect targetLeft = X11GenieAnimator.ComputeDefaultDockTarget(leftOffscreen, 1920, 1080, 1.5f, out MacDockEdge edgeLeft);
        Assert.Equal(MacDockEdge.Bottom, edgeLeft);
        Assert.InRange(targetLeft.Left, 0f, 1920f - targetLeft.Width);
        Assert.InRange(targetLeft.Bottom, 1000f, 1080f);

        var rightOffscreen = new MacRect(2800f, 100f, 600f, 400f);
        MacRect targetRight = X11GenieAnimator.ComputeDefaultDockTarget(rightOffscreen, 1920, 1080, 1.5f, out MacDockEdge edgeRight);
        Assert.Equal(MacDockEdge.Bottom, edgeRight);
        Assert.InRange(targetRight.Right, targetRight.Width, 1920f);
        Assert.True(targetRight.Left > targetLeft.Left);
    }

    [Theory]
    [InlineData(MacWindowMinimizeEffect.Genie, MacDockEdge.Bottom)]
    [InlineData(MacWindowMinimizeEffect.Genie, MacDockEdge.Top)]
    [InlineData(MacWindowMinimizeEffect.Genie, MacDockEdge.Left)]
    [InlineData(MacWindowMinimizeEffect.Genie, MacDockEdge.Right)]
    [InlineData(MacWindowMinimizeEffect.Scale, MacDockEdge.Bottom)]
    public void GenieAndScale_MinimizeToRestoreRoundTrip_ProducesSymmetricNonEmptyFrames(
        MacWindowMinimizeEffect effect,
        MacDockEdge edge)
    {
        var windowRect = new MacRect(160f, 120f, 220f, 150f);
        MacRect dockRect = edge switch
        {
            MacDockEdge.Top => new MacRect(242f, 6f, 56f, 36f),
            MacDockEdge.Left => new MacRect(6f, 167f, 36f, 56f),
            MacDockEdge.Right => new MacRect(480f, 167f, 36f, 56f),
            _ => new MacRect(242f, 360f, 56f, 36f)
        };

        MacGenieGeometry geometry = Win32GenieMathHelper.ComputeAlignedOverlayGeometry(
            windowRect,
            dockRect,
            edge,
            padding: 16f);

        int overlayW = (int)Math.Round(geometry.OverlayBounds.Width);
        int overlayH = (int)Math.Round(geometry.OverlayBounds.Height);

        using SKBitmap syntheticWindow = CreateTestWindowSnapshot(220, 150);
        using SKImage snapshotImage = SKImage.FromBitmap(syntheticWindow);
        Assert.NotNull(snapshotImage);

        float[] minimizeSteps = { 0.0f, 0.25f, 0.50f, 0.75f, 1.0f };
        float[] restoreSteps = { 1.0f, 0.75f, 0.50f, 0.25f, 0.0f };

        var minimizePixelCounts = new int[minimizeSteps.Length];
        var minimizeCenters = new SKColor[minimizeSteps.Length];
        var minimizeMeshes = new MacPoint[minimizeSteps.Length][];
        var minimizeOpacities = new float[minimizeSteps.Length];

        using var targetBitmap = new SKBitmap(new SKImageInfo(overlayW, overlayH, SKColorType.Bgra8888, SKAlphaType.Premul));

        // Minimize sweep: 0 -> 1
        for (int i = 0; i < minimizeSteps.Length; i++)
        {
            float p = minimizeSteps[i];
            MacGenieMeshCalculator.BuildTriangleMesh(
                geometry,
                effect,
                p,
                cols: 16,
                rows: 20,
                textureWidth: snapshotImage.Width,
                textureHeight: snapshotImage.Height,
                out MacPoint[] positions,
                out _,
                out ushort[] indices,
                out float opacity);

            Assert.True(positions.Length > 0);
            Assert.True(indices.Length > 0);
            Assert.InRange(opacity, 0.2f, 1.0f);

            minimizeMeshes[i] = positions;
            minimizeOpacities[i] = opacity;

            MacGenieEffectRenderer.RenderFrameToBitmap(
                targetBitmap,
                snapshotImage,
                geometry,
                effect,
                p,
                cols: 16,
                rows: 20,
                drawShadow: true);

            // Outer padding corner remains completely transparent.
            Assert.Equal(0, targetBitmap.GetPixel(0, 0).Alpha);

            int nonTransparent = CountVisiblePixels(targetBitmap);
            Assert.True(nonTransparent > 0, $"Minimize frame at p={p} ({effect}/{edge}) was unexpectedly empty.");
            minimizePixelCounts[i] = nonTransparent;

            MacPoint center = EvaluateEffectCenter(geometry, effect, p);
            minimizeCenters[i] = targetBitmap.GetPixel(
                Math.Max(0, Math.Min(overlayW - 1, (int)Math.Round(center.X))),
                Math.Max(0, Math.Min(overlayH - 1, (int)Math.Round(center.Y))));
            Assert.True(minimizeCenters[i].Alpha >= 60, $"Expected visible center pixel at p={p}, got alpha={minimizeCenters[i].Alpha}.");
        }

        // Restore sweep: 1 -> 0 must mirror minimize symmetrically at every matching progress value.
        for (int r = 0; r < restoreSteps.Length; r++)
        {
            float p = restoreSteps[r];
            int matchIdx = minimizeSteps.Length - 1 - r;

            MacGenieMeshCalculator.BuildTriangleMesh(
                geometry,
                effect,
                p,
                cols: 16,
                rows: 20,
                textureWidth: snapshotImage.Width,
                textureHeight: snapshotImage.Height,
                out MacPoint[] restorePositions,
                out _,
                out _,
                out float restoreOpacity);

            Assert.Equal(minimizeOpacities[matchIdx], restoreOpacity, precision: 5);
            Assert.Equal(minimizeMeshes[matchIdx].Length, restorePositions.Length);
            for (int v = 0; v < restorePositions.Length; v++)
            {
                Assert.Equal(minimizeMeshes[matchIdx][v].X, restorePositions[v].X, precision: 3);
                Assert.Equal(minimizeMeshes[matchIdx][v].Y, restorePositions[v].Y, precision: 3);
            }

            MacGenieEffectRenderer.RenderFrameToBitmap(
                targetBitmap,
                snapshotImage,
                geometry,
                effect,
                p,
                cols: 16,
                rows: 20,
                drawShadow: true);

            Assert.Equal(0, targetBitmap.GetPixel(0, 0).Alpha);

            int restorePixelCount = CountVisiblePixels(targetBitmap);
            Assert.Equal(minimizePixelCounts[matchIdx], restorePixelCount);

            MacPoint center = EvaluateEffectCenter(geometry, effect, p);
            SKColor restoreCenter = targetBitmap.GetPixel(
                Math.Max(0, Math.Min(overlayW - 1, (int)Math.Round(center.X))),
                Math.Max(0, Math.Min(overlayH - 1, (int)Math.Round(center.Y))));
            Assert.Equal(minimizeCenters[matchIdx], restoreCenter);
        }

        // Collapsed dock frame (p = 1.0) is substantially smaller than full unwarped frame (p = 0.0).
        Assert.True(
            minimizePixelCounts[minimizeSteps.Length - 1] < minimizePixelCounts[0] / 3,
            $"Expected collapsed frame ({minimizePixelCounts[minimizeSteps.Length - 1]} px) to be far smaller than full frame ({minimizePixelCounts[0]} px).");
    }

    private static MacPoint EvaluateEffectCenter(MacGenieGeometry geometry, MacWindowMinimizeEffect effect, float progress)
    {
        if (effect == MacWindowMinimizeEffect.Scale)
        {
            MacRect scaled = MacGenieMeshCalculator.EvaluateScaleRect(geometry.SourceRectLocal, geometry.TargetRectLocal, progress);
            return new MacPoint(scaled.CenterX, scaled.CenterY);
        }

        return MacGenieMeshCalculator.EvaluateGeniePoint(
            0.5f,
            0.5f,
            progress,
            geometry.SourceRectLocal,
            geometry.TargetRectLocal,
            geometry.Edge);
    }

    private static int CountVisiblePixels(SKBitmap bitmap)
    {
        int count = 0;
        int w = bitmap.Width;
        int h = bitmap.Height;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (bitmap.GetPixel(x, y).Alpha > 0)
                    count++;
            }
        }
        return count;
    }

    private static SKBitmap CreateTestWindowSnapshot(int width, int height)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(32, 36, 44, 255));

        using var titleBarPaint = new SKPaint { IsAntialias = true, Color = new SKColor(52, 60, 74, 255) };
        canvas.DrawRect(SKRect.Create(0f, 0f, width, 32f), titleBarPaint);

        using var contentPaint = new SKPaint { IsAntialias = true, Color = new SKColor(238, 242, 248, 255) };
        canvas.DrawRect(SKRect.Create(16f, 44f, width - 32f, height - 60f), contentPaint);

        using var accentPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0, 122, 255, 255) };
        canvas.DrawRect(SKRect.Create(width * 0.25f, height * 0.35f, width * 0.5f, height * 0.3f), accentPaint);

        canvas.Flush();
        return bitmap;
    }
}
