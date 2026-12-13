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
    private static readonly SKSamplingOptions HighQualitySampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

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

        int effectiveCols = effect == MacWindowMinimizeEffect.Genie
            ? MathHelper.Clamp(cols, 1, MaxMeshDimension)
            : 1;
        int effectiveRows = effect == MacWindowMinimizeEffect.Genie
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
            HighQualitySampling);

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
        byte shadowAlpha = (byte)MathHelper.Clamp((int)Math.Round(56f * opacity * shadowFade), 0, 255);
        float shadowSigma = MathHelper.Lerp(4.2f, 1.6f, p);
        float shadowOffsetY = MathHelper.Lerp(3.2f, 1.0f, p);

        if (shadowAlpha == 0 || shadowSigma <= 0.1f)
        {
            return;
        }

        using SKPath silhouette = BuildSilhouettePath(positions, cols, rows);
        using SKMaskFilter? blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, shadowSigma);
        using var shadowPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(0, 0, 0, shadowAlpha),
            MaskFilter = blur
        };

        canvas.Save();
        canvas.Translate(0f, shadowOffsetY);
        canvas.DrawPath(silhouette, shadowPaint);
        canvas.Restore();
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
