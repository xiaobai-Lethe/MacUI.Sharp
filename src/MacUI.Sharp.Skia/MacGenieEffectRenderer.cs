using System.Threading;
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
/// <c>UpdateLayeredWindow</c>) and Linux X11/Wayland (32-bit ARGB overlay windows) using caller-owned
/// reusable premultiplied BGRA32 bitmaps. Managed mesh arrays are pooled lock-free across frames with
/// zero retained native Skia handles between static calls; callers driving a multi-frame animation loop
/// can optionally use <see cref="MacGenieRenderSession"/> to reuse native <see cref="SKPaint"/> and
/// <see cref="SKPath"/> objects deterministically across frames.
/// </remarks>
public static class MacGenieEffectRenderer
{
    private const int MaxMeshDimension = 254;
    private const int MeshPoolSize = 4;

    // Fast SIMD bilinear sampling (avoids expensive per-frame CPU mipmap generation during 60-144 fps animation).
    private static readonly SKSamplingOptions FastSmoothSampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    // Bounded lock-free pool of managed-only mesh scratch arrays (zero native Skia handles, GC-safe).
    private static readonly GenieMeshBuffers?[] s_meshPool = new GenieMeshBuffers?[MeshPoolSize];

    internal sealed class GenieMeshBuffers
    {
        private int _cols;
        private int _rows;
        private float _texWidth = -1f;
        private float _texHeight = -1f;
        private bool _texCoordsValid;

        public int Cols => _cols;
        public int Rows => _rows;
        public SKPoint[] Positions { get; private set; } = Array.Empty<SKPoint>();
        public SKPoint[] TexCoords { get; private set; } = Array.Empty<SKPoint>();
        public ushort[] Indices { get; private set; } = Array.Empty<ushort>();

        public void EnsureBuffers(int cols, int rows, float texWidth, float texHeight)
        {
            if (_cols != cols || _rows != rows)
            {
                int vertexCount = (cols + 1) * (rows + 1);
                int indexCount = cols * rows * 6;

                if (Positions.Length != vertexCount || TexCoords.Length != vertexCount)
                {
                    SKPoint[] positions = new SKPoint[vertexCount];
                    SKPoint[] texCoords = new SKPoint[vertexCount];
                    Positions = positions;
                    TexCoords = texCoords;
                }

                if (Indices.Length != indexCount)
                {
                    Indices = new ushort[indexCount];
                }

                FillGridIndices(cols, rows, Indices);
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

        public void Clear()
        {
            _cols = 0;
            _rows = 0;
            _texWidth = -1f;
            _texHeight = -1f;
            _texCoordsValid = false;
            Positions = Array.Empty<SKPoint>();
            TexCoords = Array.Empty<SKPoint>();
            Indices = Array.Empty<ushort>();
        }
    }

    /// <summary>
    /// Releases all pooled managed mesh scratch buffers retained by <see cref="MacGenieEffectRenderer"/>
    /// (and <see cref="MacWindowMaximizeRenderer"/>) so their arrays can be reclaimed immediately by the
    /// garbage collector. Safe to invoke concurrently from any thread; in-flight renders are unaffected.
    /// </summary>
    public static void ReleaseCachedResources()
    {
        for (int i = 0; i < MeshPoolSize; i++)
        {
            Interlocked.Exchange(ref s_meshPool[i], null);
        }

        MacWindowMaximizeRenderer.ReleaseCachedResources();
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
        RenderFrameToCanvasCore(
            canvas,
            snapshot,
            geometry,
            effect,
            progress,
            cols,
            rows,
            drawShadow,
            sessionBuffers: null,
            reusableSilhouettePath: null,
            reusableMeshPaint: null,
            reusableShadowPaint: null);
    }

    internal static void RenderFrameToCanvasCore(
        SKCanvas canvas,
        SKImage snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int cols,
        int rows,
        bool drawShadow,
        GenieMeshBuffers? sessionBuffers,
        SKPath? reusableSilhouettePath,
        SKPaint? reusableMeshPaint,
        SKPaint? reusableShadowPaint)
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

        GenieMeshBuffers? rentedBuffers = sessionBuffers is null
            ? RentMeshBuffers(effectiveCols, effectiveRows)
            : null;
        GenieMeshBuffers buffers = sessionBuffers ?? rentedBuffers!;
        try
        {
            buffers.EnsureBuffers(effectiveCols, effectiveRows, snapshot.Width, snapshot.Height);

            SKPoint[] skPositions = buffers.Positions;
            SKPoint[] skTexCoords = buffers.TexCoords;
            ushort[] indices = buffers.Indices;

            if (skPositions.Length == 0 || indices.Length == 0)
            {
                return;
            }

            FillPositions(geometry, effect, p, effectiveCols, effectiveRows, skPositions);

            if (drawShadow)
            {
                DrawWarpedDropShadow(
                    canvas,
                    skPositions,
                    effectiveCols,
                    effectiveRows,
                    p,
                    opacity,
                    reusableSilhouettePath,
                    reusableShadowPaint);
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

            if (reusableMeshPaint is not null)
            {
                reusableMeshPaint.Color = new SKColor(255, 255, 255, alphaByte);
                reusableMeshPaint.Shader = imageShader;
                try
                {
                    canvas.DrawVertices(vertices, SKBlendMode.Modulate, reusableMeshPaint);
                }
                finally
                {
                    // Clear shader immediately so session paint never pins snapshot SKImage memory.
                    reusableMeshPaint.Shader = null;
                }
            }
            else
            {
                using var meshPaint = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Fill,
                    Color = new SKColor(255, 255, 255, alphaByte),
                    Shader = imageShader
                };
                canvas.DrawVertices(vertices, SKBlendMode.Modulate, meshPaint);
            }
        }
        finally
        {
            if (rentedBuffers is not null)
            {
                ReturnMeshBuffers(rentedBuffers);
            }
        }
    }

    private static GenieMeshBuffers RentMeshBuffers(int cols, int rows)
    {
        // Pass 1: prefer a pooled buffer whose (Cols, Rows) already matches so indices & arrays are reused verbatim.
        for (int i = 0; i < MeshPoolSize; i++)
        {
            GenieMeshBuffers? candidate = Volatile.Read(ref s_meshPool[i]);
            if (candidate is not null && candidate.Cols == cols && candidate.Rows == rows)
            {
                if (ReferenceEquals(Interlocked.CompareExchange(ref s_meshPool[i], null, candidate), candidate))
                {
                    return candidate;
                }
            }
        }

        // Pass 2: if any slot is empty, allocate a dedicated buffer for this resolution so common resolutions
        // (e.g. Genie 24x32 and Scale 1x1) stay warm side by side without thrashing.
        for (int i = 0; i < MeshPoolSize; i++)
        {
            if (Volatile.Read(ref s_meshPool[i]) is null)
            {
                return new GenieMeshBuffers();
            }
        }

        // Pass 3: all slots hold other resolutions; recycle the first available slot to keep memory bounded.
        for (int i = 0; i < MeshPoolSize; i++)
        {
            GenieMeshBuffers? recycled = Interlocked.Exchange(ref s_meshPool[i], null);
            if (recycled is not null)
            {
                return recycled;
            }
        }

        return new GenieMeshBuffers();
    }

    private static void ReturnMeshBuffers(GenieMeshBuffers buffers)
    {
        for (int i = 0; i < MeshPoolSize; i++)
        {
            if (Interlocked.CompareExchange(ref s_meshPool[i], buffers, null) is null)
            {
                return;
            }
        }

        // Pool is full; rotate slot 0 so the most recently used resolution remains warm while older
        // managed arrays are released cleanly to the GC.
        Interlocked.Exchange(ref s_meshPool[0], buffers);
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
        float opacity,
        SKPath? reusableSilhouettePath,
        SKPaint? reusableShadowPaint)
    {
        float p = Clamp01(progress);
        float shadowFade = MathHelper.Lerp(1f, 0.35f, p);
        float alphaBase = 48f * opacity * shadowFade;
        float shadowOffsetY = MathHelper.Lerp(4.0f, 1.2f, p);

        if (alphaBase < 1.5f)
        {
            return;
        }

        byte outerAlpha = (byte)MathHelper.Clamp((int)Math.Round(alphaBase * 0.42f), 0, 255);
        byte innerAlpha = (byte)MathHelper.Clamp((int)Math.Round(alphaBase * 0.68f), 0, 255);
        if (outerAlpha == 0 && innerAlpha == 0)
        {
            return;
        }

        // Fast zero-blur 2-layer soft silhouette shadow (eliminates ~15 ms/frame CPU Gaussian MaskFilter stall).
        SKPath? ownedSilhouette = null;
        SKPaint? ownedShadowPaint = null;
        try
        {
            SKPath silhouette = reusableSilhouettePath ?? (ownedSilhouette = new SKPath());
            SKPaint shadowPaint = reusableShadowPaint ?? (ownedShadowPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            });

            FillSilhouettePath(silhouette, positions, cols, rows);

            if (outerAlpha > 0)
            {
                shadowPaint.Color = new SKColor(0, 0, 0, outerAlpha);
                canvas.Save();
                try
                {
                    canvas.Translate(0f, shadowOffsetY * 1.9f);
                    canvas.DrawPath(silhouette, shadowPaint);
                }
                finally
                {
                    canvas.Restore();
                }
            }

            if (innerAlpha > 0)
            {
                shadowPaint.Color = new SKColor(0, 0, 0, innerAlpha);
                canvas.Save();
                try
                {
                    canvas.Translate(0f, shadowOffsetY);
                    canvas.DrawPath(silhouette, shadowPaint);
                }
                finally
                {
                    canvas.Restore();
                }
            }
        }
        finally
        {
            ownedShadowPaint?.Dispose();
            ownedSilhouette?.Dispose();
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

    private static void FillGridIndices(int cols, int rows, ushort[] indices)
    {
        int stride = cols + 1;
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
/// Reusable, deterministically disposable rendering session for multi-frame macOS Genie, Scale,
/// Suck, FadeSlide, and FlipCollapse window animations.
/// </summary>
/// <remarks>
/// Owns reusable native <see cref="SKPaint"/> and <see cref="SKPath"/> instances alongside
/// pre-sized managed mesh buffers (<see cref="SKPoint"/> positions/texture coordinates and
/// <see cref="ushort"/> triangle indices) so a 60-144 fps animation sequence performs zero
/// per-frame paint, path, or mesh-array allocations and releases every native Skia handle
/// immediately upon <see cref="Dispose"/>. Instances are intended for sequential single-thread
/// animation loops and are not safe for concurrent frame rendering on the same instance.
/// </remarks>
public sealed class MacGenieRenderSession : IDisposable
{
    private readonly MacGenieEffectRenderer.GenieMeshBuffers _buffers = new();
    private readonly SKPath _silhouettePath;
    private readonly SKPaint _meshPaint;
    private readonly SKPaint _shadowPaint;
    private int _disposed;

    /// <summary>
    /// Initializes a new <see cref="MacGenieRenderSession"/> with reusable native paint/path
    /// scratch objects and managed mesh buffers.
    /// </summary>
    public MacGenieRenderSession()
    {
        SKPath? silhouettePath = null;
        SKPaint? meshPaint = null;
        SKPaint? shadowPaint = null;
        try
        {
            silhouettePath = new SKPath();
            meshPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            };
            shadowPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            };

            _silhouettePath = silhouettePath;
            _meshPaint = meshPaint;
            _shadowPaint = shadowPaint;
        }
        catch
        {
            shadowPaint?.Dispose();
            meshPaint?.Dispose();
            silhouettePath?.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Gets a value indicating whether this render session has been disposed.
    /// </summary>
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>
    /// Renders a single warped transition frame of <paramref name="snapshot"/> onto <paramref name="canvas"/>
    /// in local coordinates relative to <see cref="MacGenieGeometry.OverlayBounds"/>, reusing this session's
    /// native paint/path objects and managed mesh arrays.
    /// </summary>
    public void RenderFrameToCanvas(
        SKCanvas canvas,
        SKImage snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int cols = 24,
        int rows = 32,
        bool drawShadow = true)
    {
        ThrowIfDisposed();
        MacGenieEffectRenderer.RenderFrameToCanvasCore(
            canvas,
            snapshot,
            geometry,
            effect,
            progress,
            cols,
            rows,
            drawShadow,
            _buffers,
            _silhouettePath,
            _meshPaint,
            _shadowPaint);
    }

    /// <summary>
    /// Renders a single warped transition frame of a bitmap <paramref name="snapshot"/> onto <paramref name="canvas"/>,
    /// reusing this session's native paint/path objects and managed mesh arrays.
    /// </summary>
    public void RenderFrameToCanvas(
        SKCanvas canvas,
        SKBitmap snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int cols = 24,
        int rows = 32,
        bool drawShadow = true)
    {
        ThrowIfDisposed();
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
    /// <paramref name="snapshot"/> directly into the caller's reusable BGRA32 premultiplied bitmap buffer.
    /// </summary>
    public void RenderFrameToBitmap(
        SKBitmap targetPremulBgra,
        SKImage snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int cols = 24,
        int rows = 32,
        bool drawShadow = true)
    {
        ThrowIfDisposed();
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
    public void RenderFrameToBitmap(
        SKBitmap targetPremulBgra,
        SKBitmap snapshot,
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int cols = 24,
        int rows = 32,
        bool drawShadow = true)
    {
        ThrowIfDisposed();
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

    /// <summary>
    /// Immediately disposes all owned native Skia objects (<see cref="SKPaint"/> and <see cref="SKPath"/>)
    /// and releases managed mesh scratch arrays. Safe to call multiple times.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _meshPaint.Shader = null;
        _meshPaint.Dispose();
        _shadowPaint.Dispose();
        _silhouettePath.Dispose();
        _buffers.Clear();
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(MacGenieRenderSession));
        }
    }
}

/// <summary>
/// High-performance SkiaSharp 3.x dual-snapshot morphing renderer for smooth Apple-style maximize / fullscreen /
/// restore window transitions across Win32 layered overlays and Linux X11/Wayland ARGB overlays.
/// Optimized for locked 60-144 fps CPU-layered compositing via pre-blurred 1/4-res GlassBlur snapshots,
/// zero-blur multi-ring elevation shadows, fast SIMD bilinear sampling, and dirty-rect tracking.
/// </summary>
public static class MacWindowMaximizeRenderer
{
    private const float MaxGlassBlurSigma = 14f;
    private const int SheenColorPoolSize = 4;
    private static readonly SKSamplingOptions FastSmoothSampling = new(SKFilterMode.Linear, SKMipmapMode.None);
    private static readonly float[] SheenGradientStops = { 0f, 0.30f, 0.50f, 0.70f, 1f };

    // Bounded lock-free pool of managed-only 5-stop sheen color arrays (zero native Skia handles).
    private static readonly SKColor[]?[] s_sheenColorPool = new SKColor[]?[SheenColorPoolSize];

    /// <summary>
    /// Releases all pooled managed scratch buffers retained by <see cref="MacWindowMaximizeRenderer"/>
    /// so their arrays can be reclaimed immediately by the garbage collector.
    /// Safe to invoke concurrently from any thread; in-flight renders are unaffected.
    /// </summary>
    public static void ReleaseCachedResources()
    {
        for (int i = 0; i < SheenColorPoolSize; i++)
        {
            Interlocked.Exchange(ref s_sheenColorPool[i], null);
        }
    }

    private static SKColor[] RentSheenColors()
    {
        for (int i = 0; i < SheenColorPoolSize; i++)
        {
            SKColor[]? cached = Interlocked.Exchange(ref s_sheenColorPool[i], null);
            if (cached is not null)
            {
                return cached;
            }
        }

        return new SKColor[5];
    }

    private static void ReturnSheenColors(SKColor[] colors)
    {
        for (int i = 0; i < SheenColorPoolSize; i++)
        {
            if (Interlocked.CompareExchange(ref s_sheenColorPool[i], colors, null) is null)
            {
                return;
            }
        }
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
        float clampedP = Clamp01(progress);
        float shadowMargin = 0f;

        // 1. Fast zero-blur 3-ring soft floating elevation shadow (fades out cleanly as window docks flush to fullscreen)
        if (drawShadow)
        {
            float shadowWeight = isMaximizing ? (1f - clampedP) : clampedP;
            shadowMargin = DrawFastLayeredShadow(canvas, dest, r, shadowWeight);
        }

        // 2. Clip to dynamically morphing rounded rectangle (or square at fullscreen)
        canvas.Save();
        SKImageFilter? fallbackBlurFilter = null;
        try
        {
            if (r > 0.5f)
            {
                using var clipRoundRect = new SKRoundRect(dest, r, r);
                canvas.ClipRoundRect(clipRoundRect, SKClipOperation.Intersect, antialias: true);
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
            fallbackBlurFilter = (!hasPreBlurred && frame.BlurSigma > 0.25f)
                ? SKImageFilter.CreateBlur(frame.BlurSigma, frame.BlurSigma, SKShaderTileMode.Clamp)
                : null;

            using var imagePaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            };

            if (toSnapshot != null)
            {
                // Porter-Duff SrcOver cross-fade on identical dest rect: draw outgoing at full opacity as solid base
                // (when incoming is not yet fully opaque), then blend incoming on top by ToOpacity so alpha stays 100% opaque
                // with zero ghostly desktop bleed-through mid-transition.
                bool needBase = frame.ToOpacity < 0.995f && frame.FromOpacity > 0.005f;
                if (hasPreBlurred)
                {
                    if (needBase)
                        DrawBlendedCrispAndBlurred(canvas, imagePaint, fromSnapshot, fromBlurredSnapshot!, dest, 1f, blurBlend);
                    DrawBlendedCrispAndBlurred(canvas, imagePaint, toSnapshot, toBlurredSnapshot!, dest, frame.ToOpacity, blurBlend);
                }
                else
                {
                    if (needBase)
                        DrawSnapshotLayer(canvas, imagePaint, fromSnapshot, dest, 1f, fallbackBlurFilter);
                    DrawSnapshotLayer(canvas, imagePaint, toSnapshot, dest, frame.ToOpacity, fallbackBlurFilter);
                }
            }
            else if (hasPreBlurred)
            {
                DrawBlendedCrispAndBlurred(canvas, imagePaint, fromSnapshot, fromBlurredSnapshot!, dest, 1f, blurBlend);
            }
            else
            {
                DrawSnapshotLayer(canvas, imagePaint, fromSnapshot, dest, 1f, fallbackBlurFilter);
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

        using var imagePaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        if (frame.FromOpacity > 0.005f)
        {
            if (drawShadow && isMaximizing)
                maxShadowMargin = Math.Max(maxShadowMargin, DrawFastLayeredShadow(canvas, fromSk, fromR, frame.FromOpacity));

            DrawClippedSnapshot(canvas, imagePaint, fromSnapshot, fromSk, fromR, frame.FromOpacity);
        }

        if (frame.ToOpacity > 0.005f)
        {
            if (drawShadow && !isMaximizing)
                maxShadowMargin = Math.Max(maxShadowMargin, DrawFastLayeredShadow(canvas, toSk, toR, frame.ToOpacity));

            DrawClippedSnapshot(canvas, imagePaint, toSnapshot, toSk, toR, frame.ToOpacity);
        }

        SKRect union = SKRect.Union(fromSk, toSk);
        float pad = maxShadowMargin + 4f;
        return new SKRect(union.Left - pad, union.Top - pad, union.Right + pad, union.Bottom + pad + maxShadowMargin * 0.45f);
    }

    private static void DrawClippedSnapshot(
        SKCanvas canvas,
        SKPaint imagePaint,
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
                using var clipRoundRect = new SKRoundRect(dest, radius, radius);
                canvas.ClipRoundRect(clipRoundRect, SKClipOperation.Intersect, antialias: true);
            }
            else
            {
                canvas.ClipRect(dest, SKClipOperation.Intersect, antialias: true);
            }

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
        SKPaint imagePaint,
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

        imagePaint.Color = new SKColor(255, 255, 255, alpha);
        imagePaint.ImageFilter = imageFilter;
        try
        {
            canvas.DrawImage(snapshot, dest, FastSmoothSampling, imagePaint);
        }
        finally
        {
            imagePaint.ImageFilter = null;
        }
    }

    private static void DrawBlendedCrispAndBlurred(
        SKCanvas canvas,
        SKPaint imagePaint,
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
        using var layerPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            BlendMode = SKBlendMode.SrcOver,
            Color = new SKColor(255, 255, 255, layerAlpha)
        };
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

    private static void DrawLiquidGlassSheen(
        SKCanvas canvas,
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

        SKColor[] sheenColors = RentSheenColors();
        try
        {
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

            using var paint = new SKPaint
            {
                IsAntialias = false,
                Style = SKPaintStyle.Fill,
                BlendMode = SKBlendMode.Screen,
                Shader = sheenShader
            };
            canvas.DrawRect(dest, paint);
        }
        finally
        {
            ReturnSheenColors(sheenColors);
        }
    }

    private static float DrawLiquidSpecularRim(
        SKCanvas canvas,
        SKRect dest,
        float radius,
        float rimOpacity,
        bool isStrongBloom)
    {
        float clamped = Clamp01(rimOpacity);
        float maxPad = 0f;

        using var rimPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke
        };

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
