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

    [ThreadStatic]
    private static GenieScratchBuffers? s_scratch;

    private sealed class GenieScratchBuffers
    {
        private int _cols;
        private int _rows;
        private float _texWidth = -1f;
        private float _texHeight = -1f;
        private bool _texCoordsValid;

        public SKPoint[] Positions = Array.Empty<SKPoint>();
        public SKPoint[] TexCoords = Array.Empty<SKPoint>();
        public ushort[] Indices = Array.Empty<ushort>();

        public readonly SKPath SilhouettePath = new();
        public readonly SKPaint MeshPaint = new()
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };
        public readonly SKPaint ShadowPaint = new()
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        public void EnsureBuffers(int cols, int rows, float texWidth, float texHeight)
        {
            if (_cols != cols || _rows != rows)
            {
                int vertexCount = (cols + 1) * (rows + 1);
                Positions = new SKPoint[vertexCount];
                TexCoords = new SKPoint[vertexCount];
                Indices = BuildGridIndices(cols, rows);
                _cols = cols;
                _rows = rows;
                _texCoordsValid = false;
            }

            if (!_texCoordsValid || _texWidth != texWidth || _texHeight != texHeight)
            {
                int stride = cols + 1;
                float invCols = 1f / cols;
                float invRows = 1f / rows;

                for (int r = 0; r <= rows; r++)
                {
                    float ty = (r * invRows) * texHeight;
                    int rowOffset = r * stride;
                    for (int c = 0; c <= cols; c++)
                    {
                        TexCoords[rowOffset + c] = new SKPoint((c * invCols) * texWidth, ty);
                    }
                }

                _texWidth = texWidth;
                _texHeight = texHeight;
                _texCoordsValid = true;
            }
        }
    }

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

        float p = Clamp01(progress);
        float opacity = MacGenieMeshCalculator.EvaluateOpacity(effect, p);
        if (opacity <= 0.001f)
        {
            return;
        }

        byte alphaByte = (byte)MathHelper.Clamp((int)Math.Round(opacity * 255f), 0, 255);
        if (alphaByte == 0)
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

        GenieScratchBuffers scratch = s_scratch ??= new GenieScratchBuffers();
        scratch.EnsureBuffers(effectiveCols, effectiveRows, snapshot.Width, snapshot.Height);

        SKPoint[] skPositions = scratch.Positions;
        SKPoint[] skTexCoords = scratch.TexCoords;
        ushort[] indices = scratch.Indices;

        if (skPositions.Length == 0 || indices.Length == 0)
        {
            return;
        }

        FillPositions(geometry, effect, p, effectiveCols, effectiveRows, skPositions);

        if (drawShadow)
        {
            DrawWarpedDropShadow(canvas, scratch, skPositions, effectiveCols, effectiveRows, p, opacity);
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

        SKPaint paint = scratch.MeshPaint;
        paint.Color = new SKColor(255, 255, 255, alphaByte);
        paint.Shader = imageShader;
        try
        {
            canvas.DrawVertices(vertices, SKBlendMode.Modulate, paint);
        }
        finally
        {
            // Clear shader immediately so thread-local scratch paint never pins snapshot SKImage memory.
            paint.Shader = null;
        }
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
        GenieScratchBuffers scratch,
        SKPoint[] positions,
        int cols,
        int rows,
        float progress,
        float opacity)
    {
        float p = Clamp01(progress);
        float shadowFade = MathHelper.Lerp(1f, 0.35f, p);
        float alphaBase = 48f * opacity * shadowFade;
        float shadowOffsetY = MathHelper.Lerp(4.0f, 1.2f, p);

        if (alphaBase < 1.5f)
        {
            return;
        }

        // Fast zero-blur 2-layer soft silhouette shadow (eliminates ~15 ms/frame CPU Gaussian MaskFilter stall).
        SKPath silhouette = scratch.SilhouettePath;
        FillSilhouettePath(silhouette, positions, cols, rows);
        SKPaint shadowPaint = scratch.ShadowPaint;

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

    private static void FillSilhouettePath(SKPath path, SKPoint[] positions, int cols, int rows)
    {
        path.Rewind();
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
    }

    private static void FillPositions(
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float p,
        int cols,
        int rows,
        SKPoint[] positions)
    {
        if (effect == MacWindowMinimizeEffect.Suck)
        {
            FillSuckPositions(geometry, p, cols, rows, positions);
            return;
        }

        if (effect == MacWindowMinimizeEffect.FadeSlide)
        {
            MacRect rect = EvaluateFadeSlideRect(geometry.SourceRectLocal, geometry.TargetRectLocal, geometry.Edge, p);
            FillRectPositions(rect, cols, rows, positions);
            return;
        }

        if (effect == MacWindowMinimizeEffect.FlipCollapse)
        {
            FillFlipCollapsePositions(geometry, p, cols, rows, positions);
            return;
        }

        if (effect != MacWindowMinimizeEffect.Genie)
        {
            MacRect rect = effect == MacWindowMinimizeEffect.Scale
                ? MacGenieMeshCalculator.EvaluateScaleRect(geometry.SourceRectLocal, geometry.TargetRectLocal, p)
                : geometry.SourceRectLocal;

            FillRectPositions(rect, cols, rows, positions);
            return;
        }

        int stride = cols + 1;
        float invCols = 1f / cols;
        float invRows = 1f / rows;
        MacRect src = geometry.SourceRectLocal;
        MacRect dst = geometry.TargetRectLocal;

        switch (geometry.Edge)
        {
            case MacDockEdge.Top:
                for (int r = 0; r <= rows; r++)
                {
                    float v = r * invRows;
                    MacGenieMeshCalculator.EvaluateRowBounds(
                        1f - v,
                        p,
                        src.Left,
                        src.Right,
                        -src.Bottom,
                        -src.Top,
                        dst.Left,
                        dst.Right,
                        -dst.Bottom,
                        -dst.Top,
                        out float negY,
                        out float leftX,
                        out float rightX);

                    float y = -negY;
                    int rowOffset = r * stride;

                    for (int c = 0; c <= cols; c++)
                    {
                        float u = c * invCols;
                        positions[rowOffset + c] = new SKPoint(LerpExact(leftX, rightX, u), y);
                    }
                }
                break;

            case MacDockEdge.Right:
                for (int c = 0; c <= cols; c++)
                {
                    float u = c * invCols;
                    MacGenieMeshCalculator.EvaluateRowBounds(
                        u,
                        p,
                        src.Top,
                        src.Bottom,
                        src.Left,
                        src.Right,
                        dst.Top,
                        dst.Bottom,
                        dst.Left,
                        dst.Right,
                        out float colX,
                        out float topY,
                        out float bottomY);

                    for (int r = 0; r <= rows; r++)
                    {
                        float v = r * invRows;
                        positions[r * stride + c] = new SKPoint(colX, LerpExact(topY, bottomY, v));
                    }
                }
                break;

            case MacDockEdge.Left:
                for (int c = 0; c <= cols; c++)
                {
                    float u = c * invCols;
                    MacGenieMeshCalculator.EvaluateRowBounds(
                        1f - u,
                        p,
                        src.Top,
                        src.Bottom,
                        -src.Right,
                        -src.Left,
                        dst.Top,
                        dst.Bottom,
                        -dst.Right,
                        -dst.Left,
                        out float negColX,
                        out float topY,
                        out float bottomY);

                    float colX = -negColX;

                    for (int r = 0; r <= rows; r++)
                    {
                        float v = r * invRows;
                        positions[r * stride + c] = new SKPoint(colX, LerpExact(topY, bottomY, v));
                    }
                }
                break;

            case MacDockEdge.Bottom:
            default:
                for (int r = 0; r <= rows; r++)
                {
                    float v = r * invRows;
                    MacGenieMeshCalculator.EvaluateRowBounds(
                        v,
                        p,
                        src.Left,
                        src.Right,
                        src.Top,
                        src.Bottom,
                        dst.Left,
                        dst.Right,
                        dst.Top,
                        dst.Bottom,
                        out float rowY,
                        out float leftX,
                        out float rightX);

                    int rowOffset = r * stride;

                    for (int c = 0; c <= cols; c++)
                    {
                        float u = c * invCols;
                        positions[rowOffset + c] = new SKPoint(LerpExact(leftX, rightX, u), rowY);
                    }
                }
                break;
        }
    }

    private static void FillRectPositions(MacRect rect, int cols, int rows, SKPoint[] positions)
    {
        int stride = cols + 1;
        float invCols = 1f / cols;
        float invRows = 1f / rows;

        for (int r = 0; r <= rows; r++)
        {
            float v = r * invRows;
            float y = LerpExact(rect.Top, rect.Bottom, v);
            int rowOffset = r * stride;

            for (int c = 0; c <= cols; c++)
            {
                float u = c * invCols;
                positions[rowOffset + c] = new SKPoint(LerpExact(rect.Left, rect.Right, u), y);
            }
        }
    }

    private static MacRect EvaluateFadeSlideRect(MacRect src, MacRect dst, MacDockEdge edge, float progress)
    {
        float eased = EaseInOutCubic(Clamp01(progress));
        float scale = LerpExact(1f, 0.86f, eased);
        float w = src.Width * scale;
        float h = src.Height * scale;
        float shift = Math.Min(120f, Math.Max(48f, Math.Min(src.Width, src.Height) * 0.22f)) * eased;

        float dx = edge switch
        {
            MacDockEdge.Left => -shift,
            MacDockEdge.Right => shift,
            _ => (dst.CenterX - src.CenterX) * 0.14f * eased
        };
        float dy = edge switch
        {
            MacDockEdge.Top => -shift,
            MacDockEdge.Bottom => shift,
            _ => (dst.CenterY - src.CenterY) * 0.14f * eased
        };

        float cx = src.CenterX + dx;
        float cy = src.CenterY + dy;
        return new MacRect(cx - w * 0.5f, cy - h * 0.5f, Math.Max(1f, w), Math.Max(1f, h));
    }

    private static void FillSuckPositions(
        MacGenieGeometry geometry,
        float p,
        int cols,
        int rows,
        SKPoint[] positions)
    {
        MacRect src = geometry.SourceRectLocal;
        MacRect dst = geometry.TargetRectLocal;
        float anchorX = dst.CenterX;
        float anchorY = dst.CenterY;
        int stride = cols + 1;
        float invCols = 1f / cols;
        float invRows = 1f / rows;

        float maxDist = 1f;
        float d0 = Distance(src.Left, src.Top, anchorX, anchorY);
        if (d0 > maxDist) maxDist = d0;
        float d1 = Distance(src.Right, src.Top, anchorX, anchorY);
        if (d1 > maxDist) maxDist = d1;
        float d2 = Distance(src.Left, src.Bottom, anchorX, anchorY);
        if (d2 > maxDist) maxDist = d2;
        float d3 = Distance(src.Right, src.Bottom, anchorX, anchorY);
        if (d3 > maxDist) maxDist = d3;

        for (int r = 0; r <= rows; r++)
        {
            float v = r * invRows;
            float sy = LerpExact(src.Top, src.Bottom, v);
            int rowOffset = r * stride;

            for (int c = 0; c <= cols; c++)
            {
                float u = c * invCols;
                float sx = LerpExact(src.Left, src.Right, u);

                float dx = sx - anchorX;
                float dy = sy - anchorY;
                float distNorm = Clamp01((float)Math.Sqrt(dx * dx + dy * dy) / maxDist);

                float delay = distNorm * 0.34f;
                float localT = EaseInOutCubic(Clamp01((p - delay) / Math.Max(0.01f, 1f - delay)));

                float swirl = (float)Math.Sin(Math.PI * localT) * 0.14f * distNorm;
                float targetX = LerpExact(dst.Left, dst.Right, u);
                float targetY = LerpExact(dst.Top, dst.Bottom, v);

                float x = LerpExact(sx, targetX, localT) - dy * swirl;
                float y = LerpExact(sy, targetY, localT) + dx * swirl * 0.35f;

                positions[rowOffset + c] = new SKPoint(x, y);
            }
        }
    }

    private static void FillFlipCollapsePositions(
        MacGenieGeometry geometry,
        float p,
        int cols,
        int rows,
        SKPoint[] positions)
    {
        MacRect src = geometry.SourceRectLocal;
        MacRect dst = geometry.TargetRectLocal;
        float eased = EaseInOutCubic(p);

        float cx = LerpExact(src.CenterX, dst.CenterX, eased * 0.75f);
        float cy = LerpExact(src.CenterY, dst.CenterY, eased * 0.75f);
        float halfW = Math.Max(1f, src.Width * 0.5f * (float)Math.Cos(eased * Math.PI * 0.485));
        float halfH = Math.Max(1f, LerpExact(src.Height * 0.5f, Math.Max(dst.Height * 0.5f, src.Height * 0.22f), eased));
        float tilt = (float)Math.Sin(eased * Math.PI * 0.5) * halfH * 0.16f;

        int stride = cols + 1;
        float invCols = 1f / cols;
        float invRows = 1f / rows;

        for (int r = 0; r <= rows; r++)
        {
            float v = r * invRows;
            int rowOffset = r * stride;

            for (int c = 0; c <= cols; c++)
            {
                float u = c * invCols;
                float x = LerpExact(cx - halfW, cx + halfW, u);
                float colTilt = LerpExact(-tilt, tilt, u);
                float colTop = (cy - halfH) - colTilt;
                float colBottom = (cy + halfH) + colTilt;
                float y = LerpExact(colTop, colBottom, v);

                positions[rowOffset + c] = new SKPoint(x, y);
            }
        }
    }

    private static ushort[] BuildGridIndices(int cols, int rows)
    {
        int stride = cols + 1;
        var indices = new ushort[cols * rows * 6];
        int write = 0;

        for (int r = 0; r < rows; r++)
        {
            int topRow = r * stride;
            int bottomRow = topRow + stride;

            for (int c = 0; c < cols; c++)
            {
                ushort i00 = (ushort)(topRow + c);
                ushort i10 = (ushort)(topRow + c + 1);
                ushort i01 = (ushort)(bottomRow + c);
                ushort i11 = (ushort)(bottomRow + c + 1);

                indices[write++] = i00;
                indices[write++] = i10;
                indices[write++] = i11;

                indices[write++] = i00;
                indices[write++] = i11;
                indices[write++] = i01;
            }
        }

        return indices;
    }

    private static float Distance(float x, float y, float ax, float ay)
    {
        float dx = x - ax;
        float dy = y - ay;
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }

    private static float EaseInOutCubic(float t)
    {
        float c = Clamp01(t);
        if (c < 0.5f)
        {
            return 4f * c * c * c;
        }

        float f = -2f * c + 2f;
        return 1f - (f * f * f) * 0.5f;
    }

    private static float LerpExact(float a, float b, float t)
    {
        float c = Clamp01(t);
        if (c <= 0f)
        {
            return a;
        }

        if (c >= 1f)
        {
            return b;
        }

        return MathHelper.Lerp(a, b, c);
    }

    private static float Clamp01(float value)
    {
        if (float.IsNaN(value) || value <= 0f)
        {
            return 0f;
        }

        if (value >= 1f)
        {
            return 1f;
        }

        return value;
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
    private static readonly float[] SheenGradientStops = { 0f, 0.30f, 0.50f, 0.70f, 1f };

    [ThreadStatic]
    private static MaximizeScratchBuffers? s_scratch;

    private sealed class MaximizeScratchBuffers
    {
        public readonly SKPaint ImagePaint = new()
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        public readonly SKPaint LayerPaint = new()
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            BlendMode = SKBlendMode.SrcOver
        };

        public readonly SKPaint VeilPaint = new()
        {
            IsAntialias = false,
            Style = SKPaintStyle.Fill
        };

        public readonly SKPaint ShadowPaint = new()
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        public readonly SKPaint SheenPaint = new()
        {
            IsAntialias = false,
            Style = SKPaintStyle.Fill,
            BlendMode = SKBlendMode.Screen
        };

        public readonly SKPaint RimPaint = new()
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke
        };

        public readonly SKRoundRect ClipRoundRect = new();
        public readonly SKColor[] SheenColors = new SKColor[5];
    }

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

        MaximizeScratchBuffers scratch = s_scratch ??= new MaximizeScratchBuffers();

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
                scratch,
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
        float clampedP = Clamp01(progress);
        float shadowMargin = 0f;

        // 1. Fast zero-blur 3-ring soft floating elevation shadow (fades out cleanly as window docks flush to fullscreen)
        if (drawShadow)
        {
            float shadowWeight = isMaximizing ? (1f - clampedP) : clampedP;
            shadowMargin = DrawFastLayeredShadow(canvas, scratch, dest, r, shadowWeight);
        }

        // 2. Clip to dynamically morphing rounded rectangle (or square at fullscreen)
        canvas.Save();
        if (r > 0.5f)
        {
            scratch.ClipRoundRect.SetRect(dest, r, r);
            canvas.ClipRoundRect(scratch.ClipRoundRect, SKClipOperation.Intersect, antialias: true);
        }
        else
        {
            canvas.ClipRect(dest, SKClipOperation.Intersect, antialias: true);
        }

        float blurBlend = frame.BlurSigma > 0.25f
            ? Clamp01(frame.BlurSigma / MaxGlassBlurSigma)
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
                        DrawSnapshotLayer(canvas, scratch, fromSnapshot, dest, 1f, fallbackBlurFilter);
                    DrawSnapshotLayer(canvas, scratch, toSnapshot, dest, frame.ToOpacity, fallbackBlurFilter);
                }
            }
            else if (hasPreBlurred)
            {
                DrawBlendedCrispAndBlurred(canvas, fromSnapshot, fromBlurredSnapshot!, dest, 1f, blurBlend);
            }
            else
            {
                DrawSnapshotLayer(canvas, scratch, fromSnapshot, dest, 1f, fallbackBlurFilter);
            }

            // 2b. Subtle frosted luminous veil at peak GlassBlur depth-of-field
            if (blurBlend > 0.02f)
            {
                byte veilAlpha = (byte)MathHelper.Clamp((int)Math.Round(blurBlend * 34f), 0, 255);
                if (veilAlpha > 0)
                {
                    SKPaint veilPaint = scratch.VeilPaint;
                    veilPaint.Color = new SKColor(235, 246, 255, veilAlpha);
                    canvas.DrawRect(dest, veilPaint);
                }
            }

            // 2c. Diagonal macOS 26 Liquid Glass optical light sheen sweeping across surface during LiquidExpand
            if (frame.SheenProgress >= 0f && frame.SheenProgress <= 1f)
            {
                DrawLiquidGlassSheen(canvas, scratch, dest, frame.SheenProgress);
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
            rimPad = DrawLiquidSpecularRim(canvas, scratch, dest, r, frame.SpecularRimOpacity, isStrongBloom: effect == MacWindowMaximizeEffect.LiquidExpand);
        }

        float pad = Math.Max(shadowMargin, rimPad) + 4f;
        return new SKRect(dest.Left - pad, dest.Top - pad, dest.Right + pad, dest.Bottom + pad + shadowMargin * 0.45f);
    }

    private static SKRect RenderDualRectCrossFade(
        SKCanvas canvas,
        MaximizeScratchBuffers scratch,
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
                maxShadowMargin = Math.Max(maxShadowMargin, DrawFastLayeredShadow(canvas, scratch, fromSk, fromR, frame.FromOpacity));

            DrawClippedSnapshot(canvas, scratch, fromSnapshot, fromSk, fromR, frame.FromOpacity);
        }

        if (frame.ToOpacity > 0.005f)
        {
            if (drawShadow && !isMaximizing)
                maxShadowMargin = Math.Max(maxShadowMargin, DrawFastLayeredShadow(canvas, scratch, toSk, toR, frame.ToOpacity));

            DrawClippedSnapshot(canvas, scratch, toSnapshot, toSk, toR, frame.ToOpacity);
        }

        SKRect union = SKRect.Union(fromSk, toSk);
        float pad = maxShadowMargin + 4f;
        return new SKRect(union.Left - pad, union.Top - pad, union.Right + pad, union.Bottom + pad + maxShadowMargin * 0.45f);
    }

    private static void DrawClippedSnapshot(
        SKCanvas canvas,
        MaximizeScratchBuffers scratch,
        SKImage snapshot,
        SKRect dest,
        float radius,
        float opacity)
    {
        byte alpha = (byte)MathHelper.Clamp((int)Math.Round(Clamp01(opacity) * 255f), 0, 255);
        if (alpha == 0)
            return;

        canvas.Save();
        try
        {
            if (radius > 0.5f)
            {
                scratch.ClipRoundRect.SetRect(dest, radius, radius);
                canvas.ClipRoundRect(scratch.ClipRoundRect, SKClipOperation.Intersect, antialias: true);
            }
            else
            {
                canvas.ClipRect(dest, SKClipOperation.Intersect, antialias: true);
            }

            SKPaint imagePaint = scratch.ImagePaint;
            imagePaint.ImageFilter = null;
            imagePaint.Color = new SKColor(255, 255, 255, alpha);
            canvas.DrawImage(snapshot, dest, FastSmoothSampling, imagePaint);
        }
        finally
        {
            canvas.Restore();
        }
    }

    private static void DrawSnapshotLayer(
        SKCanvas canvas,
        MaximizeScratchBuffers scratch,
        SKImage snapshot,
        SKRect dest,
        float opacity,
        SKImageFilter? imageFilter)
    {
        float clampedOpacity = Clamp01(opacity);
        if (clampedOpacity <= 0.005f)
            return;

        byte alpha = (byte)MathHelper.Clamp((int)Math.Round(clampedOpacity * 255f), 0, 255);
        if (alpha == 0)
            return;

        SKPaint paint = scratch.ImagePaint;
        paint.Color = new SKColor(255, 255, 255, alpha);
        paint.ImageFilter = imageFilter;
        try
        {
            canvas.DrawImage(snapshot, dest, FastSmoothSampling, paint);
        }
        finally
        {
            paint.ImageFilter = null;
        }
    }

    private static void DrawBlendedCrispAndBlurred(
        SKCanvas canvas,
        SKImage crisp,
        SKImage blurred,
        SKRect dest,
        float layerOpacity,
        float blurBlend)
    {
        float clampedOpacity = Clamp01(layerOpacity);
        if (clampedOpacity <= 0.005f)
            return;

        byte layerAlpha = (byte)MathHelper.Clamp((int)Math.Round(clampedOpacity * 255f), 0, 255);
        if (layerAlpha == 0)
            return;

        float clampedBlur = Clamp01(blurBlend);
        MaximizeScratchBuffers scratch = s_scratch ??= new MaximizeScratchBuffers();
        SKPaint imagePaint = scratch.ImagePaint;
        imagePaint.ImageFilter = null;

        // Pure crisp fast path (no SaveLayer allocation).
        if (clampedBlur <= 0.001f)
        {
            imagePaint.Color = new SKColor(255, 255, 255, layerAlpha);
            canvas.DrawImage(crisp, dest, FastSmoothSampling, imagePaint);
            return;
        }

        // Pure blurred fast path (no SaveLayer allocation).
        if (clampedBlur >= 0.999f)
        {
            imagePaint.Color = new SKColor(255, 255, 255, layerAlpha);
            canvas.DrawImage(blurred, dest, FastSmoothSampling, imagePaint);
            return;
        }

        byte blurAlpha = (byte)MathHelper.Clamp((int)Math.Round(clampedBlur * 255f), 0, 255);
        if (blurAlpha == 0)
        {
            imagePaint.Color = new SKColor(255, 255, 255, layerAlpha);
            canvas.DrawImage(crisp, dest, FastSmoothSampling, imagePaint);
            return;
        }

        if (blurAlpha == 255)
        {
            imagePaint.Color = new SKColor(255, 255, 255, layerAlpha);
            canvas.DrawImage(blurred, dest, FastSmoothSampling, imagePaint);
            return;
        }

        // Fully opaque layer fast path: crisp (1.0) + blurred SrcOver (blurBlend) yields exact
        // linear blend (1 - blurBlend) * crisp + blurBlend * blurred at alpha 1.0 without SaveLayer.
        if (layerAlpha == 255)
        {
            imagePaint.Color = SKColors.White;
            canvas.DrawImage(crisp, dest, FastSmoothSampling, imagePaint);

            imagePaint.Color = new SKColor(255, 255, 255, blurAlpha);
            canvas.DrawImage(blurred, dest, FastSmoothSampling, imagePaint);
            return;
        }

        // Translucent cross-fade path: wrap crisp (alpha 1.0) + blurred SrcOver (alpha blurBlend)
        // inside a single outer SaveLayer at layerOpacity so combined alpha equals layerOpacity
        // exactly, eliminating the a + a*b*(1 - a) > a opacity bulge during fades.
        SKPaint layerPaint = scratch.LayerPaint;
        layerPaint.Color = new SKColor(255, 255, 255, layerAlpha);
        canvas.SaveLayer(dest, layerPaint);
        try
        {
            imagePaint.Color = SKColors.White;
            canvas.DrawImage(crisp, dest, FastSmoothSampling, imagePaint);

            imagePaint.Color = new SKColor(255, 255, 255, blurAlpha);
            canvas.DrawImage(blurred, dest, FastSmoothSampling, imagePaint);
        }
        finally
        {
            canvas.Restore();
        }
    }

    private static float DrawFastLayeredShadow(
        SKCanvas canvas,
        MaximizeScratchBuffers scratch,
        SKRect dest,
        float radius,
        float weight)
    {
        float w = Clamp01(weight);
        if (w <= 0.03f)
            return 0f;

        // 3 zero-blur translucent shadow rings (~0.1 ms total vs ~30 ms for full-screen CPU SKMaskFilter blur)
        float maxExpand = 14f * (0.4f + 0.6f * w);
        float baseDy = 6f * (0.35f + 0.65f * w);

        SKPaint shadowPaint = scratch.ShadowPaint;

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

    private static void DrawLiquidGlassSheen(
        SKCanvas canvas,
        MaximizeScratchBuffers scratch,
        SKRect dest,
        float progress)
    {
        float bell = (float)Math.Sin(Math.PI * Clamp01(progress));
        if (bell <= 0.02f)
            return;

        float sweep = MathHelper.Lerp(-0.35f, 1.35f, progress);
        float cx = dest.Left + dest.Width * sweep;
        float cy = dest.Top + dest.Height * sweep;
        float bandSpan = Math.Max(140f, (dest.Width + dest.Height) * 0.18f);

        byte peakAlpha = (byte)MathHelper.Clamp((int)Math.Round(bell * 92f), 0, 255);
        byte tintAlpha = (byte)MathHelper.Clamp((int)Math.Round(bell * 54f), 0, 255);

        SKColor[] sheenColors = scratch.SheenColors;
        sheenColors[0] = new SKColor(180, 240, 255, 0);
        sheenColors[1] = new SKColor(120, 235, 255, tintAlpha);
        sheenColors[2] = new SKColor(255, 255, 255, peakAlpha);
        sheenColors[3] = new SKColor(120, 235, 255, tintAlpha);
        sheenColors[4] = new SKColor(180, 240, 255, 0);

        using SKShader? sheenShader = SKShader.CreateLinearGradient(
            new SKPoint(cx - bandSpan, cy - bandSpan * 0.55f),
            new SKPoint(cx + bandSpan, cy + bandSpan * 0.55f),
            sheenColors,
            SheenGradientStops,
            SKShaderTileMode.Clamp);

        if (sheenShader is null)
            return;

        SKPaint paint = scratch.SheenPaint;
        paint.Shader = sheenShader;
        try
        {
            canvas.DrawRect(dest, paint);
        }
        finally
        {
            paint.Shader = null;
        }
    }

    private static float DrawLiquidSpecularRim(
        SKCanvas canvas,
        MaximizeScratchBuffers scratch,
        SKRect dest,
        float radius,
        float rimOpacity,
        bool isStrongBloom)
    {
        float clamped = Clamp01(rimOpacity);
        float maxPad = 0f;
        SKPaint rimPaint = scratch.RimPaint;

        // Outer soft luminous cyan-sky halo
        if (isStrongBloom)
        {
            byte haloAlpha = (byte)MathHelper.Clamp((int)Math.Round(clamped * 115f), 0, 255);
            if (haloAlpha > 0)
            {
                rimPaint.StrokeWidth = 7.0f;
                rimPaint.Color = new SKColor(92, 224, 255, haloAlpha);
                SKRect haloRect = dest;
                haloRect.Inflate(-2.5f, -2.5f);
                float hr = Math.Max(0f, radius - 2.5f);
                if (hr > 0.5f)
                    canvas.DrawRoundRect(haloRect, hr, hr, rimPaint);
                else
                    canvas.DrawRect(haloRect, rimPaint);
                maxPad = 4f;
            }
        }

        // Crisp bright white-cyan inner specular border
        byte innerAlpha = (byte)MathHelper.Clamp((int)Math.Round(clamped * (isStrongBloom ? 235f : 175f)), 0, 255);
        if (innerAlpha > 0)
        {
            rimPaint.StrokeWidth = isStrongBloom ? 2.6f : 1.8f;
            rimPaint.Color = isStrongBloom
                ? new SKColor(225, 252, 255, innerAlpha)
                : new SKColor(150, 235, 240, innerAlpha);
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

    private static float Clamp01(float value)
    {
        if (float.IsNaN(value) || value <= 0f)
            return 0f;
        if (value >= 1f)
            return 1f;
        return value;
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
