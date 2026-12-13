using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// SkiaSharp 3.x textured triangle-mesh warp renderer for Apple macOS Genie Effect and Scale Effect
/// window minimize/restore animations.
/// </summary>
/// <remarks>
/// Designed for 60-120 fps transparent overlay presentation on both Win32 (<c>WS_EX_LAYERED</c> +
/// <c>UpdateLayeredWindow</c>) and Linux X11 (32-bit ARGB overlay windows) using caller-owned
/// reusable premultiplied BGRA32 bitmaps.
/// </remarks>
public static class MacGenieEffectRenderer
{
    private const int MaxMeshDimension = 254;
    // Fast SIMD bilinear sampling (avoids expensive per-frame CPU mipmap generation during 60-144 fps animation).
    private static readonly SKSamplingOptions FastSmoothSampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    /// <summary>
    /// Renders a single warped transition frame of <paramref name="snapshot"/> onto <paramref name="canvas"/>
    /// in local coordinates relative to <see cref="MacGenieGeometry.OverlayBounds"/>.
    /// </summary>
    public static void RenderFrameToCanvas(
        SKCanvas canvas,
        SKImage snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int cols = 24,
        int rows = 32,
        bool drawShadow = true)
    {
        if (canvas is null)
        {
            throw new ArgumentNullException(nameof(canvas));
        }

        if (snapshot is null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        if (snapshot.Width <= 0 || snapshot.Height <= 0)
        {
            return;
        }

        bool needsTessellation = effect == MacWindowMinimizeEffect.Genie ||
                                 effect == MacWindowMinimizeEffect.Suck ||
                                 effect == MacWindowMinimizeEffect.FlipCollapse;

        int effectiveCols = needsTessellation
            ? MathHelper.Clamp(cols, 1, MaxMeshDimension)
            : 1;
        int effectiveRows = needsTessellation
            ? MathHelper.Clamp(rows, 1, MaxMeshDimension)
            : 1;

        MacGenieMeshCalculator.BuildTriangleMesh(
            geometry,
            effect,
            progress,
            effectiveCols,
            effectiveRows,
            snapshot.Width,
            snapshot.Height,
            out MacPoint[] positions,
            out MacPoint[] texCoords,
            out ushort[] indices,
            out float opacity);

        if (positions.Length == 0 || indices.Length == 0 || opacity <= 0.001f)
        {
            return;
        }

        var skPositions = new SKPoint[positions.Length];
        var skTexCoords = new SKPoint[texCoords.Length];
        for (int i = 0; i < positions.Length; i++)
        {
            skPositions[i] = new SKPoint(positions[i].X, positions[i].Y);
            skTexCoords[i] = new SKPoint(texCoords[i].X, texCoords[i].Y);
        }

        if (drawShadow)
        {
            DrawWarpedDropShadow(canvas, skPositions, effectiveCols, effectiveRows, progress, opacity);
        }

        byte alphaByte = (byte)MathHelper.Clamp((int)Math.Round(opacity * 255f), 0, 255);
        if (alphaByte == 0)
        {
            return;
        }

        using SKShader? imageShader = SKShader.CreateImage(
            snapshot,
            SKShaderTileMode.Clamp,
            SKShaderTileMode.Clamp,
            FastSmoothSampling);

        if (imageShader is null)
        {
            return;
        }

        using SKVertices? vertices = SKVertices.CreateCopy(
            SKVertexMode.Triangles,
            skPositions,
            skTexCoords,
            colors: null,
            indices);

        if (vertices is null)
        {
            return;
        }

        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(255, 255, 255, alphaByte),
            Shader = imageShader
        };

        canvas.DrawVertices(vertices, SKBlendMode.Modulate, paint);
    }

    /// <summary>
    /// Renders a single warped transition frame of a bitmap <paramref name="snapshot"/> onto <paramref name="canvas"/>.
    /// </summary>
    public static void RenderFrameToCanvas(
        SKCanvas canvas,
        SKBitmap snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int cols = 24,
        int rows = 32,
        bool drawShadow = true)
    {
        if (canvas is null)
        {
            throw new ArgumentNullException(nameof(canvas));
        }

        if (snapshot is null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        if (snapshot.Width <= 0 || snapshot.Height <= 0)
        {
            return;
        }

        using SKImage? snapshotImage = SKImage.FromBitmap(snapshot);
        if (snapshotImage is null)
        {
            return;
        }

        RenderFrameToCanvas(canvas, snapshotImage, geometry, effect, progress, cols, rows, drawShadow);
    }

    /// <summary>
    /// Clears <paramref name="targetPremulBgra"/> to transparent and renders a single warped frame of
    /// <paramref name="snapshot"/> directly into the caller's reusable BGRA32 premultiplied bitmap buffer
    /// with zero per-frame bitmap allocations.
    /// </summary>
    public static void RenderFrameToBitmap(
        SKBitmap targetPremulBgra,
        SKImage snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int cols = 24,
        int rows = 32,
        bool drawShadow = true)
    {
        if (targetPremulBgra is null)
        {
            throw new ArgumentNullException(nameof(targetPremulBgra));
        }

        if (snapshot is null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        if (targetPremulBgra.Width <= 0 || targetPremulBgra.Height <= 0)
        {
            return;
        }

        using var canvas = new SKCanvas(targetPremulBgra);
        canvas.Clear(SKColors.Transparent);
        RenderFrameToCanvas(canvas, snapshot, geometry, effect, progress, cols, rows, drawShadow);
        canvas.Flush();
    }

    /// <summary>
    /// Clears <paramref name="targetPremulBgra"/> to transparent and renders a single warped frame of
    /// bitmap <paramref name="snapshot"/> directly into the caller's reusable BGRA32 premultiplied buffer.
    /// </summary>
    public static void RenderFrameToBitmap(
        SKBitmap targetPremulBgra,
        SKBitmap snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int cols = 24,
        int rows = 32,
        bool drawShadow = true)
    {
        if (targetPremulBgra is null)
        {
            throw new ArgumentNullException(nameof(targetPremulBgra));
        }

        if (snapshot is null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        if (targetPremulBgra.Width <= 0 || targetPremulBgra.Height <= 0)
        {
            return;
        }

        if (snapshot.Width <= 0 || snapshot.Height <= 0)
        {
            using var clearCanvas = new SKCanvas(targetPremulBgra);
            clearCanvas.Clear(SKColors.Transparent);
            clearCanvas.Flush();
            return;
        }

        using SKImage? snapshotImage = SKImage.FromBitmap(snapshot);
        if (snapshotImage is null)
        {
            return;
        }

        RenderFrameToBitmap(targetPremulBgra, snapshotImage, geometry, effect, progress, cols, rows, drawShadow);
    }

    private static void DrawWarpedDropShadow(
        SKCanvas canvas,
        SKPoint[] positions,
        int cols,
        int rows,
        float progress,
        float opacity)
    {
        float p = float.IsNaN(progress) ? 0f : MathHelper.Clamp(progress, 0f, 1f);
        float shadowFade = MathHelper.Lerp(1f, 0.35f, p);
        float alphaBase = 48f * opacity * shadowFade;
        float shadowOffsetY = MathHelper.Lerp(4.0f, 1.2f, p);

        if (alphaBase < 1.5f)
        {
            return;
        }

        // Fast zero-blur 2-layer soft silhouette shadow (eliminates ~15 ms/frame CPU Gaussian MaskFilter stall).
        using SKPath silhouette = BuildSilhouettePath(positions, cols, rows);
        using var shadowPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        byte outerAlpha = (byte)MathHelper.Clamp((int)Math.Round(alphaBase * 0.42f), 0, 255);
        byte innerAlpha = (byte)MathHelper.Clamp((int)Math.Round(alphaBase * 0.68f), 0, 255);

        if (outerAlpha > 0)
        {
            shadowPaint.Color = new SKColor(0, 0, 0, outerAlpha);
            canvas.Save();
            canvas.Translate(0f, shadowOffsetY * 1.9f);
            canvas.DrawPath(silhouette, shadowPaint);
            canvas.Restore();
        }

        if (innerAlpha > 0)
        {
            shadowPaint.Color = new SKColor(0, 0, 0, innerAlpha);
            canvas.Save();
            canvas.Translate(0f, shadowOffsetY);
            canvas.DrawPath(silhouette, shadowPaint);
            canvas.Restore();
        }
    }

    private static SKPath BuildSilhouettePath(SKPoint[] positions, int cols, int rows)
    {
        var path = new SKPath();
        int stride = cols + 1;

        // Top edge: left -> right
        path.MoveTo(positions[0]);
        for (int c = 1; c <= cols; c++)
        {
            path.LineTo(positions[c]);
        }

        // Right edge: top -> bottom
        for (int r = 1; r <= rows; r++)
        {
            path.LineTo(positions[r * stride + cols]);
        }

        // Bottom edge: right -> left
        for (int c = cols - 1; c >= 0; c--)
        {
            path.LineTo(positions[rows * stride + c]);
        }

        // Left edge: bottom -> top
        for (int r = rows - 1; r >= 1; r--)
        {
            path.LineTo(positions[r * stride]);
        }

        path.Close();
        return path;
    }
}

/// <summary>
/// High-performance SkiaSharp 3.x dual-snapshot morphing renderer for smooth Apple-style maximize / fullscreen /
/// restore window transitions across Win32 layered overlays and Linux X11 ARGB overlays.
/// Optimized for locked 60-144 fps CPU-layered compositing via pre-blurred 1/4-res GlassBlur snapshots,
/// zero-blur multi-ring elevation shadows, fast SIMD bilinear sampling, and dirty-rect tracking.
/// </summary>
public static class MacWindowMaximizeRenderer
{
    private const float MaxGlassBlurSigma = 14f;
    private static readonly SKSamplingOptions FastSmoothSampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    /// <summary>
    /// Pre-computes a downscaled Gaussian-blurred <see cref="SKImage"/> once before a
    /// <see cref="MacWindowMaximizeEffect.GlassBlur"/> animation starts (~1.5 ms total) so every animation
    /// frame composites crisp-to-blurred depth-of-field bokeh at &lt; 1.5 ms/frame instead of running
    /// full-screen CPU blurs per frame.
    /// </summary>
    public static SKImage? CreatePreBlurredSnapshot(SKImage? source, int downscaleFactor = 4, float blurSigma = 5.5f)
    {
        if (source is null || source.Width <= 0 || source.Height <= 0)
            return null;

        int factor = MathHelper.Clamp(downscaleFactor, 2, 8);
        int smallW = Math.Max(4, source.Width / factor);
        int smallH = Math.Max(4, source.Height / factor);
        float safeSigma = MathHelper.Clamp(blurSigma, 1f, 24f);

        var info = new SKImageInfo(smallW, smallH, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(info);
        if (surface is null)
            return null;

        SKCanvas canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        using SKImageFilter? blur = SKImageFilter.CreateBlur(safeSigma, safeSigma, SKShaderTileMode.Clamp);
        using var paint = new SKPaint
        {
            IsAntialias = false,
            ImageFilter = blur
        };

        canvas.DrawImage(source, SKRect.Create(0f, 0f, smallW, smallH), FastSmoothSampling, paint);
        surface.Flush();
        return surface.Snapshot();
    }

    /// <summary>
    /// Renders a single smooth maximize/restore frame blending <paramref name="fromSnapshot"/> into
    /// <paramref name="toSnapshot"/> (optional fallback to <paramref name="fromSnapshot"/>) onto
    /// <paramref name="canvas"/> in local coordinates relative to <see cref="MacWindowMaximizeGeometry.OverlayBounds"/>.
    /// Returns the pixel bounding rectangle touched by this frame (including shadow and specular rim)
    /// so layered animators can perform fast dirty-rect partial clears instead of clearing the full monitor buffer.
    /// </summary>
    public static SKRect RenderFrameToCanvas(
        SKCanvas canvas,
        SKImage fromSnapshot,
        SKImage? toSnapshot,
        MacWindowMaximizeGeometry geometry,
        MacWindowMaximizeEffect effect,
        float progress,
        bool isMaximizing,
        float normalCornerRadius = 12f,
        bool drawShadow = true,
        SKImage? fromBlurredSnapshot = null,
        SKImage? toBlurredSnapshot = null)
    {
        if (canvas is null)
            throw new ArgumentNullException(nameof(canvas));
        if (fromSnapshot is null)
            throw new ArgumentNullException(nameof(fromSnapshot));

        MacWindowMaximizeFrame frame = MacWindowMaximizeCalculator.Evaluate(
            geometry.FromRectLocal,
            geometry.ToRectLocal,
            effect,
            progress,
            isMaximizing,
            normalCornerRadius);

        MacRect fromMac = frame.EffectiveFromRect;
        MacRect toMac = frame.EffectiveToRect;
        bool dualRectMode = effect == MacWindowMaximizeEffect.CrossFade &&
                            toSnapshot != null &&
                            !ApproximatelyEqualRect(fromMac, toMac);

        if (dualRectMode)
        {
            return RenderDualRectCrossFade(
                canvas,
                fromSnapshot,
                toSnapshot!,
                fromMac,
                toMac,
                frame,
                isMaximizing,
                normalCornerRadius,
                drawShadow);
        }

        SKRect dest = ToSkRectSafe(frame.CurrentRect);
        float r = MathHelper.Clamp(frame.CornerRadius, 0f, Math.Min(dest.Width, dest.Height) * 0.5f);
        float clampedP = MathHelper.Clamp(progress, 0f, 1f);
        float shadowMargin = 0f;

        // 1. Fast zero-blur 3-ring soft floating elevation shadow (fades out cleanly as window docks flush to fullscreen)
        if (drawShadow)
        {
            float shadowWeight = isMaximizing ? (1f - clampedP) : clampedP;
            shadowMargin = DrawFastLayeredShadow(canvas, dest, r, shadowWeight);
        }

        // 2. Clip to dynamically morphing rounded rectangle (or square at fullscreen)
        canvas.Save();
        if (r > 0.5f)
        {
            using var rrect = new SKRoundRect(dest, r, r);
            canvas.ClipRoundRect(rrect, SKClipOperation.Intersect, antialias: true);
        }
        else
        {
            canvas.ClipRect(dest, SKClipOperation.Intersect, antialias: true);
        }

        float blurBlend = frame.BlurSigma > 0.25f
            ? MathHelper.Clamp(frame.BlurSigma / MaxGlassBlurSigma, 0f, 1f)
            : 0f;
        bool hasPreBlurred = blurBlend > 0.01f &&
                             fromBlurredSnapshot != null &&
                             (toSnapshot == null || toBlurredSnapshot != null);

        // Fallback CPU blur only when caller didn't supply pre-blurred snapshots (e.g. headless unit tests)
        SKImageFilter? fallbackBlurFilter = (!hasPreBlurred && frame.BlurSigma > 0.25f)
            ? SKImageFilter.CreateBlur(frame.BlurSigma, frame.BlurSigma, SKShaderTileMode.Clamp)
            : null;

        try
        {
            if (toSnapshot != null)
            {
                // Porter-Duff SrcOver cross-fade on identical dest rect: draw outgoing at full opacity as solid base
                // (when incoming is not yet fully opaque), then blend incoming on top by ToOpacity so alpha stays 100% opaque
                // with zero ghostly desktop bleed-through mid-transition.
                bool needBase = frame.ToOpacity < 0.995f && frame.FromOpacity > 0.005f;
                if (hasPreBlurred)
                {
                    if (needBase)
                        DrawBlendedCrispAndBlurred(canvas, fromSnapshot, fromBlurredSnapshot!, dest, 1f, blurBlend);
                    DrawBlendedCrispAndBlurred(canvas, toSnapshot, toBlurredSnapshot!, dest, frame.ToOpacity, blurBlend);
                }
                else
                {
                    if (needBase)
                        DrawSnapshotLayer(canvas, fromSnapshot, dest, 1f, fallbackBlurFilter);
                    DrawSnapshotLayer(canvas, toSnapshot, dest, frame.ToOpacity, fallbackBlurFilter);
                }
            }
            else if (hasPreBlurred)
            {
                DrawBlendedCrispAndBlurred(canvas, fromSnapshot, fromBlurredSnapshot!, dest, 1f, blurBlend);
            }
            else
            {
                DrawSnapshotLayer(canvas, fromSnapshot, dest, 1f, fallbackBlurFilter);
            }

            // 2b. Subtle frosted luminous veil at peak GlassBlur depth-of-field
            if (blurBlend > 0.02f)
            {
                byte veilAlpha = (byte)MathHelper.Clamp((int)Math.Round(blurBlend * 34f), 0, 255);
                if (veilAlpha > 0)
                {
                    using var veilPaint = new SKPaint
                    {
                        IsAntialias = false,
                        Style = SKPaintStyle.Fill,
                        Color = new SKColor(235, 246, 255, veilAlpha)
                    };
                    canvas.DrawRect(dest, veilPaint);
                }
            }

            // 2c. Diagonal macOS 26 Liquid Glass optical light sheen sweeping across surface during LiquidExpand
            if (frame.SheenProgress >= 0f && frame.SheenProgress <= 1f)
            {
                DrawLiquidGlassSheen(canvas, dest, frame.SheenProgress);
            }
        }
        finally
        {
            fallbackBlurFilter?.Dispose();
            canvas.Restore();
        }

        // 3. Multi-layer luminous Liquid Glass specular rim stroke during LiquidExpand / GlassBlur
        float rimPad = 0f;
        if (frame.SpecularRimOpacity > 0.01f)
        {
            rimPad = DrawLiquidSpecularRim(canvas, dest, r, frame.SpecularRimOpacity, isStrongBloom: effect == MacWindowMaximizeEffect.LiquidExpand);
        }

        float pad = Math.Max(shadowMargin, rimPad) + 4f;
        return new SKRect(dest.Left - pad, dest.Top - pad, dest.Right + pad, dest.Bottom + pad + shadowMargin * 0.45f);
    }

    private static SKRect RenderDualRectCrossFade(
        SKCanvas canvas,
        SKImage fromSnapshot,
        SKImage toSnapshot,
        MacRect fromMac,
        MacRect toMac,
        MacWindowMaximizeFrame frame,
        bool isMaximizing,
        float normalCornerRadius,
        bool drawShadow)
    {
        SKRect fromSk = ToSkRectSafe(fromMac);
        SKRect toSk = ToSkRectSafe(toMac);
        float fromR = isMaximizing ? MathHelper.Clamp(normalCornerRadius, 0f, Math.Min(fromSk.Width, fromSk.Height) * 0.5f) : 0f;
        float toR = isMaximizing ? 0f : MathHelper.Clamp(normalCornerRadius, 0f, Math.Min(toSk.Width, toSk.Height) * 0.5f);

        float maxShadowMargin = 0f;

        if (frame.FromOpacity > 0.005f)
        {
            if (drawShadow && isMaximizing)
                maxShadowMargin = Math.Max(maxShadowMargin, DrawFastLayeredShadow(canvas, fromSk, fromR, frame.FromOpacity));

            DrawClippedSnapshot(canvas, fromSnapshot, fromSk, fromR, frame.FromOpacity);
        }

        if (frame.ToOpacity > 0.005f)
        {
            if (drawShadow && !isMaximizing)
                maxShadowMargin = Math.Max(maxShadowMargin, DrawFastLayeredShadow(canvas, toSk, toR, frame.ToOpacity));

            DrawClippedSnapshot(canvas, toSnapshot, toSk, toR, frame.ToOpacity);
        }

        SKRect union = SKRect.Union(fromSk, toSk);
        float pad = maxShadowMargin + 4f;
        return new SKRect(union.Left - pad, union.Top - pad, union.Right + pad, union.Bottom + pad + maxShadowMargin * 0.45f);
    }

    private static void DrawClippedSnapshot(SKCanvas canvas, SKImage snapshot, SKRect dest, float radius, float opacity)
    {
        byte alpha = (byte)MathHelper.Clamp((int)Math.Round(opacity * 255f), 0, 255);
        if (alpha == 0)
            return;

        canvas.Save();
        try
        {
            if (radius > 0.5f)
            {
                using var rrect = new SKRoundRect(dest, radius, radius);
                canvas.ClipRoundRect(rrect, SKClipOperation.Intersect, antialias: true);
            }
            else
            {
                canvas.ClipRect(dest, SKClipOperation.Intersect, antialias: true);
            }

            using var paint = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(255, 255, 255, alpha)
            };
            canvas.DrawImage(snapshot, dest, FastSmoothSampling, paint);
        }
        finally
        {
            canvas.Restore();
        }
    }

    private static void DrawSnapshotLayer(
        SKCanvas canvas,
        SKImage snapshot,
        SKRect dest,
        float opacity,
        SKImageFilter? imageFilter)
    {
        if (opacity <= 0.005f)
            return;

        byte alpha = (byte)MathHelper.Clamp((int)Math.Round(opacity * 255f), 0, 255);
        if (alpha == 0)
            return;

        using var paint = new SKPaint
        {
            IsAntialias = true,
            Color = new SKColor(255, 255, 255, alpha),
            ImageFilter = imageFilter
        };
        canvas.DrawImage(snapshot, dest, FastSmoothSampling, paint);
    }

    private static void DrawBlendedCrispAndBlurred(
        SKCanvas canvas,
        SKImage crisp,
        SKImage blurred,
        SKRect dest,
        float layerOpacity,
        float blurBlend)
    {
        if (layerOpacity <= 0.005f)
            return;

        // Draw crisp base at full layerOpacity, then SrcOver pre-blurred snapshot by layerOpacity * blurBlend
        // so combined alpha never drops below layerOpacity (zero see-through hollowing at peak blur).
        byte aCrisp = (byte)MathHelper.Clamp((int)Math.Round(layerOpacity * 255f), 0, 255);
        if (aCrisp > 0)
        {
            using var paint = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(255, 255, 255, aCrisp)
            };
            canvas.DrawImage(crisp, dest, FastSmoothSampling, paint);
        }

        float blurWeight = layerOpacity * MathHelper.Clamp(blurBlend, 0f, 1f);
        if (blurWeight > 0.005f)
        {
            byte aBlur = (byte)MathHelper.Clamp((int)Math.Round(blurWeight * 255f), 0, 255);
            if (aBlur > 0)
            {
                using var paint = new SKPaint
                {
                    IsAntialias = true,
                    Color = new SKColor(255, 255, 255, aBlur)
                };
                canvas.DrawImage(blurred, dest, FastSmoothSampling, paint);
            }
        }
    }

    private static float DrawFastLayeredShadow(SKCanvas canvas, SKRect dest, float radius, float weight)
    {
        float w = MathHelper.Clamp(weight, 0f, 1f);
        if (w <= 0.03f)
            return 0f;

        // 3 zero-blur translucent shadow rings (~0.1 ms total vs ~30 ms for full-screen CPU SKMaskFilter blur)
        float maxExpand = 14f * (0.4f + 0.6f * w);
        float baseDy = 6f * (0.35f + 0.65f * w);

        using var shadowPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        DrawShadowRing(canvas, dest, radius, maxExpand, baseDy, 14f * w, shadowPaint);
        DrawShadowRing(canvas, dest, radius, maxExpand * 0.55f, baseDy, 22f * w, shadowPaint);
        DrawShadowRing(canvas, dest, radius, maxExpand * 0.22f, baseDy, 34f * w, shadowPaint);

        return maxExpand + baseDy;
    }

    private static void DrawShadowRing(
        SKCanvas canvas,
        SKRect dest,
        float radius,
        float expand,
        float dy,
        float alphaFloat,
        SKPaint shadowPaint)
    {
        byte a = (byte)MathHelper.Clamp((int)Math.Round(alphaFloat), 0, 255);
        if (a == 0)
            return;

        shadowPaint.Color = new SKColor(0, 0, 0, a);
        var sr = new SKRect(dest.Left - expand, dest.Top - expand * 0.4f + dy, dest.Right + expand, dest.Bottom + expand + dy);
        float srRadius = radius + expand * 0.7f;
        if (srRadius > 0.5f)
            canvas.DrawRoundRect(sr, srRadius, srRadius, shadowPaint);
        else
            canvas.DrawRect(sr, shadowPaint);
    }

    private static void DrawLiquidGlassSheen(SKCanvas canvas, SKRect dest, float progress)
    {
        float bell = (float)Math.Sin(Math.PI * MathHelper.Clamp(progress, 0f, 1f));
        if (bell <= 0.02f)
            return;

        float sweep = MathHelper.Lerp(-0.35f, 1.35f, progress);
        float cx = dest.Left + dest.Width * sweep;
        float cy = dest.Top + dest.Height * sweep;
        float bandSpan = Math.Max(140f, (dest.Width + dest.Height) * 0.18f);

        byte peakAlpha = (byte)MathHelper.Clamp((int)Math.Round(bell * 92f), 0, 255);
        byte tintAlpha = (byte)MathHelper.Clamp((int)Math.Round(bell * 54f), 0, 255);

        using SKShader? sheenShader = SKShader.CreateLinearGradient(
            new SKPoint(cx - bandSpan, cy - bandSpan * 0.55f),
            new SKPoint(cx + bandSpan, cy + bandSpan * 0.55f),
            new[]
            {
                new SKColor(180, 240, 255, 0),
                new SKColor(120, 235, 255, tintAlpha),
                new SKColor(255, 255, 255, peakAlpha),
                new SKColor(120, 235, 255, tintAlpha),
                new SKColor(180, 240, 255, 0)
            },
            new[] { 0f, 0.30f, 0.50f, 0.70f, 1f },
            SKShaderTileMode.Clamp);

        if (sheenShader is null)
            return;

        using var paint = new SKPaint
        {
            IsAntialias = false,
            Style = SKPaintStyle.Fill,
            Shader = sheenShader,
            BlendMode = SKBlendMode.Screen
        };

        canvas.DrawRect(dest, paint);
    }

    private static float DrawLiquidSpecularRim(SKCanvas canvas, SKRect dest, float radius, float rimOpacity, bool isStrongBloom)
    {
        float clamped = MathHelper.Clamp(rimOpacity, 0f, 1f);
        float maxPad = 0f;

        // Outer soft luminous cyan-sky halo
        if (isStrongBloom)
        {
            byte haloAlpha = (byte)MathHelper.Clamp((int)Math.Round(clamped * 115f), 0, 255);
            if (haloAlpha > 0)
            {
                using var haloPaint = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 7.0f,
                    Color = new SKColor(92, 224, 255, haloAlpha)
                };
                SKRect haloRect = dest;
                haloRect.Inflate(-2.5f, -2.5f);
                float hr = Math.Max(0f, radius - 2.5f);
                if (hr > 0.5f)
                    canvas.DrawRoundRect(haloRect, hr, hr, haloPaint);
                else
                    canvas.DrawRect(haloRect, haloPaint);
                maxPad = 4f;
            }
        }

        // Crisp bright white-cyan inner specular border
        byte innerAlpha = (byte)MathHelper.Clamp((int)Math.Round(clamped * (isStrongBloom ? 235f : 175f)), 0, 255);
        if (innerAlpha > 0)
        {
            using var rimPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = isStrongBloom ? 2.6f : 1.8f,
                Color = isStrongBloom
                    ? new SKColor(225, 252, 255, innerAlpha)
                    : new SKColor(150, 235, 240, innerAlpha)
            };
            SKRect inset = dest;
            inset.Inflate(-1.5f, -1.5f);
            float ir = Math.Max(0f, radius - 1.5f);
            if (ir > 0.5f)
                canvas.DrawRoundRect(inset, ir, ir, rimPaint);
            else
                canvas.DrawRect(inset, rimPaint);
            maxPad = Math.Max(maxPad, 2f);
        }

        return maxPad;
    }

    private static SKRect ToSkRectSafe(MacRect rect) =>
        SKRect.Create(rect.X, rect.Y, Math.Max(1f, rect.Width), Math.Max(1f, rect.Height));

    private static bool ApproximatelyEqualRect(MacRect a, MacRect b) =>
        Math.Abs(a.X - b.X) < 0.5f &&
        Math.Abs(a.Y - b.Y) < 0.5f &&
        Math.Abs(a.Width - b.Width) < 0.5f &&
        Math.Abs(a.Height - b.Height) < 0.5f;

    /// <summary>
    /// Clears <paramref name="targetPremulBgra"/> to transparent and renders a single maximize/restore
    /// transition frame directly into the caller's reusable BGRA32 premultiplied buffer.
    /// </summary>
    public static void RenderFrameToBitmap(
        SKBitmap targetPremulBgra,
        SKImage fromSnapshot,
        SKImage? toSnapshot,
        MacWindowMaximizeGeometry geometry,
        MacWindowMaximizeEffect effect,
        float progress,
        bool isMaximizing,
        float normalCornerRadius = 12f,
        bool drawShadow = true,
        SKImage? fromBlurredSnapshot = null,
        SKImage? toBlurredSnapshot = null)
    {
        if (targetPremulBgra is null)
            throw new ArgumentNullException(nameof(targetPremulBgra));
        if (fromSnapshot is null)
            throw new ArgumentNullException(nameof(fromSnapshot));
        if (targetPremulBgra.Width <= 0 || targetPremulBgra.Height <= 0)
            return;

        using var canvas = new SKCanvas(targetPremulBgra);
        canvas.Clear(SKColors.Transparent);
        RenderFrameToCanvas(
            canvas,
            fromSnapshot,
            toSnapshot,
            geometry,
            effect,
            progress,
            isMaximizing,
            normalCornerRadius,
            drawShadow,
            fromBlurredSnapshot,
            toBlurredSnapshot);
        canvas.Flush();
    }
}
