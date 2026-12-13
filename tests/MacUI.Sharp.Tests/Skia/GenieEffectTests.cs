using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.Skia;

public sealed class GenieEffectTests
{
    [Fact]
    public void WindowTransitionOptions_DefaultValues_MatchMacOsDefaults()
    {
        var options = new MacWindowTransitionOptions();

        Assert.Equal(MacWindowMinimizeEffect.None, options.MinimizeEffect);
        Assert.Equal(360, options.DurationMs);
        Assert.Equal(24, options.MeshColumns);
        Assert.Equal(32, options.MeshRows);
    }

    [Fact]
    public void ComputeOverlayGeometry_EnclosesSourceAndTargetWithPadding()
    {
        var windowRect = new MacRect(120f, 80f, 600f, 420f);
        var dockRect = new MacRect(380f, 760f, 56f, 40f);

        MacGenieGeometry geometry = MacGenieMeshCalculator.ComputeOverlayGeometry(
            windowRect,
            dockRect,
            MacDockEdge.Bottom,
            padding: 12f);

        Assert.Equal(MacDockEdge.Bottom, geometry.Edge);
        Assert.Equal(108f, geometry.OverlayBounds.Left, precision: 3);
        Assert.Equal(68f, geometry.OverlayBounds.Top, precision: 3);
        Assert.Equal(732f, geometry.OverlayBounds.Right, precision: 3);
        Assert.Equal(812f, geometry.OverlayBounds.Bottom, precision: 3);

        // Local coordinates map cleanly relative to OverlayBounds.Location
        Assert.Equal(12f, geometry.SourceRectLocal.Left, precision: 3);
        Assert.Equal(12f, geometry.SourceRectLocal.Top, precision: 3);
        Assert.Equal(600f, geometry.SourceRectLocal.Width, precision: 3);
        Assert.Equal(420f, geometry.SourceRectLocal.Height, precision: 3);

        Assert.Equal(272f, geometry.TargetRectLocal.Left, precision: 3);
        Assert.Equal(692f, geometry.TargetRectLocal.Top, precision: 3);
        Assert.Equal(56f, geometry.TargetRectLocal.Width, precision: 3);
        Assert.Equal(40f, geometry.TargetRectLocal.Height, precision: 3);
    }

    [Theory]
    [InlineData(MacDockEdge.Bottom)]
    [InlineData(MacDockEdge.Top)]
    [InlineData(MacDockEdge.Left)]
    [InlineData(MacDockEdge.Right)]
    public void GenieMesh_AtProgressZeroAndOne_MapsCornersExactlyToSourceAndTarget(MacDockEdge edge)
    {
        MacGenieGeometry geometry = CreateSampleGeometry(edge);
        const int cols = 16;
        const int rows = 20;
        const float texW = 600f;
        const float texH = 420f;

        int stride = cols + 1;
        int topLeftIndex = 0;
        int topRightIndex = cols;
        int bottomLeftIndex = rows * stride;
        int bottomRightIndex = rows * stride + cols;

        // p = 0f -> exact SourceRectLocal
        MacGenieMeshCalculator.BuildTriangleMesh(
            geometry,
            MacWindowMinimizeEffect.Genie,
            progress: 0f,
            cols,
            rows,
            texW,
            texH,
            out MacPoint[] startPositions,
            out MacPoint[] startTexCoords,
            out ushort[] startIndices,
            out float startOpacity);

        Assert.Equal(stride * (rows + 1), startPositions.Length);
        Assert.Equal(startPositions.Length, startTexCoords.Length);
        Assert.Equal(cols * rows * 6, startIndices.Length);
        Assert.Equal(1f, startOpacity, precision: 3);

        AssertPointNear(new MacPoint(geometry.SourceRectLocal.Left, geometry.SourceRectLocal.Top), startPositions[topLeftIndex]);
        AssertPointNear(new MacPoint(geometry.SourceRectLocal.Right, geometry.SourceRectLocal.Top), startPositions[topRightIndex]);
        AssertPointNear(new MacPoint(geometry.SourceRectLocal.Left, geometry.SourceRectLocal.Bottom), startPositions[bottomLeftIndex]);
        AssertPointNear(new MacPoint(geometry.SourceRectLocal.Right, geometry.SourceRectLocal.Bottom), startPositions[bottomRightIndex]);

        AssertPointNear(new MacPoint(0f, 0f), startTexCoords[topLeftIndex]);
        AssertPointNear(new MacPoint(texW, 0f), startTexCoords[topRightIndex]);
        AssertPointNear(new MacPoint(0f, texH), startTexCoords[bottomLeftIndex]);
        AssertPointNear(new MacPoint(texW, texH), startTexCoords[bottomRightIndex]);

        foreach (ushort idx in startIndices)
        {
            Assert.True(idx < startPositions.Length);
        }

        // p = 1f -> exact TargetRectLocal
        MacGenieMeshCalculator.BuildTriangleMesh(
            geometry,
            MacWindowMinimizeEffect.Genie,
            progress: 1f,
            cols,
            rows,
            texW,
            texH,
            out MacPoint[] endPositions,
            out _,
            out _,
            out float endOpacity);

        Assert.InRange(endOpacity, 0.5f, 1.0f);
        AssertPointNear(new MacPoint(geometry.TargetRectLocal.Left, geometry.TargetRectLocal.Top), endPositions[topLeftIndex]);
        AssertPointNear(new MacPoint(geometry.TargetRectLocal.Right, geometry.TargetRectLocal.Top), endPositions[topRightIndex]);
        AssertPointNear(new MacPoint(geometry.TargetRectLocal.Left, geometry.TargetRectLocal.Bottom), endPositions[bottomLeftIndex]);
        AssertPointNear(new MacPoint(geometry.TargetRectLocal.Right, geometry.TargetRectLocal.Bottom), endPositions[bottomRightIndex]);
    }

    [Fact]
    public void GenieMesh_AtMidProgress_ProducesAuthenticNarrowingSCurveFunnel()
    {
        const float srcLeft = 100f;
        const float srcRight = 700f;
        const float srcTop = 80f;
        const float srcBottom = 500f;
        const float dstLeft = 370f;
        const float dstRight = 430f;
        const float dstTop = 760f;
        const float dstBottom = 800f;
        const float progress = 0.45f;

        float[] vSamples = { 0.0f, 0.25f, 0.50f, 0.75f, 1.0f };
        var rowYs = new float[vSamples.Length];
        var widths = new float[vSamples.Length];

        for (int i = 0; i < vSamples.Length; i++)
        {
            MacGenieMeshCalculator.EvaluateRowBounds(
                vSamples[i],
                progress,
                srcLeft,
                srcRight,
                srcTop,
                srcBottom,
                dstLeft,
                dstRight,
                dstTop,
                dstBottom,
                out float rowY,
                out float leftX,
                out float rightX);

            rowYs[i] = rowY;
            widths[i] = rightX - leftX;
            Assert.True(rightX >= leftX, $"Expected rightX >= leftX at v={vSamples[i]}, got {leftX}..{rightX}.");
        }

        // Row Y monotonically descends while funnel width monotonically narrows from top to bottom.
        for (int i = 1; i < vSamples.Length; i++)
        {
            Assert.True(rowYs[i] > rowYs[i - 1], $"Expected descending rowY at sample {i}.");
            Assert.True(widths[i] < widths[i - 1], $"Expected narrowing funnel width from {widths[i - 1]} to {widths[i]}.");
        }

        // Top row stays wide near original width; bottom row pinches close to the dock icon neck
        // and reaches the dock mouth ahead of the trailing top edge.
        float sourceWidth = srcRight - srcLeft;
        Assert.True(widths[0] > sourceWidth * 0.85f, $"Top row width {widths[0]} should remain near source width {sourceWidth}.");
        Assert.True(widths[4] < sourceWidth * 0.20f, $"Bottom row width {widths[4]} should pinch sharply toward dock width.");
        Assert.True(rowYs[4] >= dstTop, $"Leading bottom edge ({rowYs[4]}) should have entered dock mouth ({dstTop}) at p=0.45.");
        Assert.True(rowYs[0] < srcTop + 120f, $"Trailing top edge ({rowYs[0]}) should still trail near source top ({srcTop}).");
    }

    [Theory]
    [InlineData(MacDockEdge.Bottom)]
    [InlineData(MacDockEdge.Top)]
    [InlineData(MacDockEdge.Left)]
    [InlineData(MacDockEdge.Right)]
    public void GenieMesh_AllDockEdges_StayFiniteAndWithinOverlayBounds(MacDockEdge edge)
    {
        MacGenieGeometry geometry = CreateSampleGeometry(edge, offCenterTarget: true);
        float[] progressSamples = { -0.25f, 0f, 0.15f, 0.35f, 0.45f, 0.7f, 0.9f, 1.0f, 1.25f, float.NaN };
        const float tolerance = 0.01f;

        foreach (float progress in progressSamples)
        {
            MacGenieMeshCalculator.BuildTriangleMesh(
                geometry,
                MacWindowMinimizeEffect.Genie,
                progress,
                cols: 12,
                rows: 16,
                textureWidth: 500f,
                textureHeight: 340f,
                out MacPoint[] positions,
                out MacPoint[] texCoords,
                out ushort[] indices,
                out float opacity);

            Assert.True(indices.Length > 0);
            Assert.InRange(opacity, 0f, 1f);

            for (int i = 0; i < positions.Length; i++)
            {
                MacPoint p = positions[i];
                MacPoint uv = texCoords[i];

                Assert.False(float.IsNaN(p.X) || float.IsInfinity(p.X), $"Non-finite position X for {edge} at p={progress}.");
                Assert.False(float.IsNaN(p.Y) || float.IsInfinity(p.Y), $"Non-finite position Y for {edge} at p={progress}.");
                Assert.False(float.IsNaN(uv.X) || float.IsInfinity(uv.X));
                Assert.False(float.IsNaN(uv.Y) || float.IsInfinity(uv.Y));

                Assert.InRange(p.X, -tolerance, geometry.OverlayBounds.Width + tolerance);
                Assert.InRange(p.Y, -tolerance, geometry.OverlayBounds.Height + tolerance);
            }
        }
    }

    [Fact]
    public void ScaleEffect_InterpolatesSmoothlyWithSubtleTailOpacityFade()
    {
        var src = new MacRect(20f, 20f, 600f, 400f);
        var dst = new MacRect(300f, 620f, 60f, 40f);
        var geometry = new MacGenieGeometry(new MacRect(0f, 0f, 640f, 680f), src, dst, MacDockEdge.Bottom);

        MacRect atStart = MacGenieMeshCalculator.EvaluateScaleRect(src, dst, 0f);
        MacRect atQuarter = MacGenieMeshCalculator.EvaluateScaleRect(src, dst, 0.25f);
        MacRect atMid = MacGenieMeshCalculator.EvaluateScaleRect(src, dst, 0.5f);
        MacRect atThreeQuarters = MacGenieMeshCalculator.EvaluateScaleRect(src, dst, 0.75f);
        MacRect atEnd = MacGenieMeshCalculator.EvaluateScaleRect(src, dst, 1f);

        AssertRectNear(src, atStart);
        AssertRectNear(dst, atEnd);
        Assert.Equal((src.Width + dst.Width) * 0.5f, atMid.Width, precision: 3);
        Assert.Equal((src.Height + dst.Height) * 0.5f, atMid.Height, precision: 3);

        // Smooth cubic in-out strictly shrinks width and height toward target
        Assert.True(atStart.Width > atQuarter.Width && atQuarter.Width > atMid.Width);
        Assert.True(atMid.Width > atThreeQuarters.Width && atThreeQuarters.Width > atEnd.Width);

        // Opacity remains 1.0 up to p = 0.85 and smoothly fades at the tail (p > 0.85)
        MacGenieMeshCalculator.BuildTriangleMesh(geometry, MacWindowMinimizeEffect.Scale, 0.50f, 2, 2, 600f, 400f, out _, out _, out _, out float op50);
        MacGenieMeshCalculator.BuildTriangleMesh(geometry, MacWindowMinimizeEffect.Scale, 0.85f, 2, 2, 600f, 400f, out _, out _, out _, out float op85);
        MacGenieMeshCalculator.BuildTriangleMesh(geometry, MacWindowMinimizeEffect.Scale, 0.92f, 2, 2, 600f, 400f, out _, out _, out _, out float op92);
        MacGenieMeshCalculator.BuildTriangleMesh(geometry, MacWindowMinimizeEffect.Scale, 1.00f, 2, 2, 600f, 400f, out _, out _, out _, out float op100);

        Assert.Equal(1f, op50, precision: 3);
        Assert.Equal(1f, op85, precision: 3);
        Assert.True(op92 < op85 && op92 > op100, $"Expected smooth tail opacity fade, got op85={op85}, op92={op92}, op100={op100}.");
        Assert.True(op100 > 0f && op100 < 1f);
    }

    [Fact]
    public void GenieEffectRenderer_RenderFrameToBitmap_ProducesWarpedPixelsAndTransparentBackground()
    {
        var windowRect = new MacRect(100f, 60f, 240f, 160f);
        var dockRect = new MacRect(195f, 340f, 50f, 32f);
        MacGenieGeometry geometry = MacGenieMeshCalculator.ComputeOverlayGeometry(
            windowRect,
            dockRect,
            MacDockEdge.Bottom,
            padding: 16f);

        using SKBitmap syntheticSnapshot = CreateSyntheticWindowBitmap(240, 160);
        using SKImage snapshotImage = SKImage.FromBitmap(syntheticSnapshot);
        Assert.NotNull(snapshotImage);

        int overlayWidth = (int)Math.Ceiling(geometry.OverlayBounds.Width);
        int overlayHeight = (int)Math.Ceiling(geometry.OverlayBounds.Height);

        // Reuse a single BGRA32 premultiplied buffer across all animation frames.
        using var reusableTarget = new SKBitmap(
            new SKImageInfo(overlayWidth, overlayHeight, SKColorType.Bgra8888, SKAlphaType.Premul));

        float[] frames = { 0f, 0.4f, 0.7f, 1.0f };
        var opaquePixelCounts = new int[frames.Length];

        for (int i = 0; i < frames.Length; i++)
        {
            float p = frames[i];
            MacGenieEffectRenderer.RenderFrameToBitmap(
                reusableTarget,
                snapshotImage,
                geometry,
                MacWindowMinimizeEffect.Genie,
                p,
                cols: 24,
                rows: 32);

            // Outer padding corner must remain completely transparent.
            SKColor cornerPixel = reusableTarget.GetPixel(0, 0);
            Assert.Equal(0, cornerPixel.Alpha);

            // Center of the warped silhouette must be visibly painted.
            MacPoint meshCenter = MacGenieMeshCalculator.EvaluateGeniePoint(
                0.5f,
                0.5f,
                p,
                geometry.SourceRectLocal,
                geometry.TargetRectLocal,
                MacDockEdge.Bottom);
            SKColor centerPixel = reusableTarget.GetPixel(
                (int)Math.Round(meshCenter.X),
                (int)Math.Round(meshCenter.Y));
            Assert.True(centerPixel.Alpha >= 180, $"Expected opaque warped center pixel at p={p}, got alpha={centerPixel.Alpha}.");

            // Regions far left and right of the narrowed dock neck must stay transparent outside the funnel.
            if (p >= 0.4f)
            {
                int dockMidY = (int)Math.Round(geometry.TargetRectLocal.CenterY);
                Assert.Equal(0, reusableTarget.GetPixel(20, dockMidY).Alpha);
                Assert.Equal(0, reusableTarget.GetPixel(overlayWidth - 20, dockMidY).Alpha);
            }

            // Once the trailing top edge has slid down past the original top, old top pixels must be cleared.
            if (p >= 0.7f)
            {
                int oldTopX = (int)Math.Round(geometry.SourceRectLocal.CenterX);
                int oldTopY = (int)Math.Round(geometry.SourceRectLocal.Top + 14f);
                Assert.Equal(0, reusableTarget.GetPixel(oldTopX, oldTopY).Alpha);
            }

            int nonTransparent = 0;
            for (int y = 0; y < overlayHeight; y++)
            {
                for (int x = 0; x < overlayWidth; x++)
                {
                    if (reusableTarget.GetPixel(x, y).Alpha > 0)
                    {
                        nonTransparent++;
                    }
                }
            }

            Assert.True(nonTransparent > 0, $"Expected non-transparent pixels at p={p}.");
            opaquePixelCounts[i] = nonTransparent;
        }

        // Final collapsed dock frame occupies far fewer pixels than the unwarped start frame.
        Assert.True(
            opaquePixelCounts[3] < opaquePixelCounts[0] / 4,
            $"Expected collapsed frame ({opaquePixelCounts[3]} px) to be much smaller than start frame ({opaquePixelCounts[0]} px).");
    }

    [Fact]
    public void GenieEffectRenderer_ScaleAndBitmapOverloads_RenderCleanlyWithoutShadow()
    {
        MacGenieGeometry geometry = CreateSampleGeometry(MacDockEdge.Right);
        using SKBitmap snapshot = CreateSyntheticWindowBitmap(160, 120);
        int width = (int)Math.Ceiling(geometry.OverlayBounds.Width);
        int height = (int)Math.Ceiling(geometry.OverlayBounds.Height);

        using var target = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        MacGenieEffectRenderer.RenderFrameToBitmap(
            target,
            snapshot,
            geometry,
            MacWindowMinimizeEffect.Scale,
            progress: 0.5f,
            drawShadow: false);

        MacRect expectedMid = MacGenieMeshCalculator.EvaluateScaleRect(
            geometry.SourceRectLocal,
            geometry.TargetRectLocal,
            0.5f);

        SKColor midPixel = target.GetPixel((int)Math.Round(expectedMid.CenterX), (int)Math.Round(expectedMid.CenterY));
        Assert.True(midPixel.Alpha >= 240, $"Expected crisp scale-mode center pixel, got alpha={midPixel.Alpha}.");
        Assert.Equal(0, target.GetPixel(0, 0).Alpha);
    }

    private static MacGenieGeometry CreateSampleGeometry(MacDockEdge edge, bool offCenterTarget = false)
    {
        var windowRect = new MacRect(220f, 160f, 500f, 340f);
        MacRect dockRect = edge switch
        {
            MacDockEdge.Top => new MacRect(offCenterTarget ? 780f : 440f, 10f, 56f, 36f),
            MacDockEdge.Left => new MacRect(10f, offCenterTarget ? 540f : 290f, 40f, 56f),
            MacDockEdge.Right => new MacRect(920f, offCenterTarget ? 40f : 290f, 40f, 56f),
            _ => new MacRect(offCenterTarget ? 820f : 440f, 680f, 56f, 40f)
        };

        return MacGenieMeshCalculator.ComputeOverlayGeometry(windowRect, dockRect, edge, padding: 12f);
    }

    private static SKBitmap CreateSyntheticWindowBitmap(int width, int height)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(28, 34, 46, 255));

        using var headerPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0, 122, 255, 255) };
        canvas.DrawRect(SKRect.Create(0f, 0f, width, height * 0.22f), headerPaint);

        using var cardPaint = new SKPaint { IsAntialias = true, Color = new SKColor(245, 247, 250, 255) };
        canvas.DrawRect(SKRect.Create(width * 0.1f, height * 0.30f, width * 0.8f, height * 0.55f), cardPaint);

        using var accentPaint = new SKPaint { IsAntialias = true, Color = new SKColor(255, 59, 48, 255) };
        canvas.DrawRect(SKRect.Create(width * 0.25f, height * 0.42f, width * 0.5f, height * 0.3f), accentPaint);

        canvas.Flush();
        return bitmap;
    }

    private static void AssertPointNear(MacPoint expected, MacPoint actual, float tolerance = 0.01f)
    {
        Assert.InRange(actual.X, expected.X - tolerance, expected.X + tolerance);
        Assert.InRange(actual.Y, expected.Y - tolerance, expected.Y + tolerance);
    }

    private static void AssertRectNear(MacRect expected, MacRect actual, float tolerance = 0.01f)
    {
        Assert.InRange(actual.X, expected.X - tolerance, expected.X + tolerance);
        Assert.InRange(actual.Y, expected.Y - tolerance, expected.Y + tolerance);
        Assert.InRange(actual.Width, expected.Width - tolerance, expected.Width + tolerance);
        Assert.InRange(actual.Height, expected.Height - tolerance, expected.Height + tolerance);
    }
}
