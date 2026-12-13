using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Abstractions;

/// <summary>
/// Selects the animated transition effect applied when minimizing or restoring a desktop window.
/// </summary>
public enum MacWindowMinimizeEffect
{
    /// <summary>
    /// No custom warp animation; delegates directly to the native platform minimize behavior.
    /// </summary>
    None = 0,

    /// <summary>
    /// Authentic Apple macOS Genie Effect that pinches the window along C1-continuous S-curves
    /// and pulls it smoothly into the target dock/taskbar rectangle.
    /// </summary>
    Genie = 1,

    /// <summary>
    /// Smooth Apple macOS Scale Effect that uniformly scales and translates the window into
    /// the target dock/taskbar rectangle with a subtle tail opacity fade.
    /// </summary>
    Scale = 2
}

/// <summary>
/// Identifies the screen edge where the dock or taskbar resides for directional Genie deformation.
/// </summary>
public enum MacDockEdge
{
    Bottom = 0,
    Top = 1,
    Left = 2,
    Right = 3
}

/// <summary>
/// Configures window minimize/restore transition behavior and mesh tessellation fidelity.
/// </summary>
public sealed class MacWindowTransitionOptions
{
    /// <summary>
    /// Gets or sets the minimize/restore transition effect. Defaults to <see cref="MacWindowMinimizeEffect.None"/>
    /// so applications opt in explicitly or via an experimental features setting.
    /// </summary>
    public MacWindowMinimizeEffect MinimizeEffect { get; set; } = MacWindowMinimizeEffect.None;

    /// <summary>
    /// Gets or sets the transition duration in milliseconds (macOS Genie sweet spot is ~340-380 ms).
    /// </summary>
    public int DurationMs { get; set; } = 360;

    /// <summary>
    /// Gets or sets the number of horizontal mesh columns used when tessellating the warped window.
    /// </summary>
    public int MeshColumns { get; set; } = 24;

    /// <summary>
    /// Gets or sets the number of vertical mesh rows used when tessellating the warped window.
    /// </summary>
    public int MeshRows { get; set; } = 32;
}

/// <summary>
/// Screen-space overlay bounding box and local-space source/target rectangles for rendering a
/// transparent window transition animation.
/// </summary>
public readonly record struct MacGenieGeometry(
    MacRect OverlayBounds,
    MacRect SourceRectLocal,
    MacRect TargetRectLocal,
    MacDockEdge Edge);

/// <summary>
/// Pure mathematical solver for Apple macOS Genie Effect (2-phase pinch + slide along raised-cosine
/// S-curves) and Scale Effect window minimize/restore triangle meshes.
/// </summary>
/// <remarks>
/// Minimize runs <c>progress</c> from <c>0f</c> (full unwarped window) to <c>1f</c> (collapsed into
/// the dock target); restore runs <c>progress</c> in reverse from <c>1f</c> back to <c>0f</c>.
/// </remarks>
public static class MacGenieMeshCalculator
{
    private const float GeometryEpsilon = 0.001f;
    private const float PinchEndProgress = 0.48f;
    private const float SlideTopStartProgress = 0.25f;
    private const float SlideTopSpanProgress = 0.75f;
    private const float SlideBottomEndProgress = 0.65f;
    private const float ScaleFadeStartProgress = 0.85f;
    private const float GenieFadeStartProgress = 0.90f;
    private const int MaxMeshDimension = 254; // (254 + 1) * (254 + 1) = 65025 <= ushort.MaxValue

    /// <summary>
    /// Computes the minimal screen-space overlay bounding box enclosing both <paramref name="windowScreenRect"/>
    /// and <paramref name="dockTargetScreenRect"/> plus <paramref name="padding"/>, along with local coordinates
    /// relative to <see cref="MacGenieGeometry.OverlayBounds"/>.
    /// </summary>
    public static MacGenieGeometry ComputeOverlayGeometry(
        MacRect windowScreenRect,
        MacRect dockTargetScreenRect,
        MacDockEdge edge,
        float padding = 12f)
    {
        float safePadding = IsFinite(padding) ? Math.Max(0f, padding) : 0f;

        float winLeft = Math.Min(windowScreenRect.Left, windowScreenRect.Right);
        float winRight = Math.Max(windowScreenRect.Left, windowScreenRect.Right);
        float winTop = Math.Min(windowScreenRect.Top, windowScreenRect.Bottom);
        float winBottom = Math.Max(windowScreenRect.Top, windowScreenRect.Bottom);

        float dstLeft = Math.Min(dockTargetScreenRect.Left, dockTargetScreenRect.Right);
        float dstRight = Math.Max(dockTargetScreenRect.Left, dockTargetScreenRect.Right);
        float dstTop = Math.Min(dockTargetScreenRect.Top, dockTargetScreenRect.Bottom);
        float dstBottom = Math.Max(dockTargetScreenRect.Top, dockTargetScreenRect.Bottom);

        float minX = Math.Min(winLeft, dstLeft) - safePadding;
        float minY = Math.Min(winTop, dstTop) - safePadding;
        float maxX = Math.Max(winRight, dstRight) + safePadding;
        float maxY = Math.Max(winBottom, dstBottom) + safePadding;

        var overlayBounds = new MacRect(minX, minY, Math.Max(0f, maxX - minX), Math.Max(0f, maxY - minY));
        var sourceRectLocal = new MacRect(winLeft - minX, winTop - minY, winRight - winLeft, winBottom - winTop);
        var targetRectLocal = new MacRect(dstLeft - minX, dstTop - minY, dstRight - dstLeft, dstBottom - dstTop);

        return new MacGenieGeometry(overlayBounds, sourceRectLocal, targetRectLocal, edge);
    }

    /// <summary>
    /// Evaluates the authentic macOS 2-phase Genie funnel horizontal span and vertical coordinate
    /// for a normalized row <paramref name="vNorm"/> in <c>[0, 1]</c> pulling downward into a bottom dock.
    /// </summary>
    public static void EvaluateRowBounds(
        float vNorm,
        float progress,
        float srcLeft,
        float srcRight,
        float srcTop,
        float srcBottom,
        float dstLeft,
        float dstRight,
        float dstTop,
        float dstBottom,
        out float rowY,
        out float leftX,
        out float rightX)
    {
        float p = Clamp01(progress);
        float v = Clamp01(vNorm);

        // Phase 1 — Pinch: smoothly establishes the left/right raised-cosine S-curve funnel walls.
        float pinchT = SmoothStep(p / PinchEndProgress);

        // Phase 2 — Slide: leading bottom edge reaches the dock mouth first while the top edge trails behind.
        float slideTopT = EaseInOutCubic((p - SlideTopStartProgress) / SlideTopSpanProgress);
        float slideBottomT = EaseOutQuad(p / SlideBottomEndProgress);

        float winTop = LerpExact(srcTop, dstTop, slideTopT);
        float winBottom = LerpExact(srcBottom, dstBottom, slideBottomT);
        rowY = LerpExact(winTop, winBottom, v);

        // Funnel spans from window top edge (srcTop) down to the dock entry mouth (dstTop),
        // ensuring all vertices inside [dstTop, dstBottom] align cleanly with [dstLeft, dstRight].
        float funnelSpan = dstTop - srcTop;
        float u = funnelSpan > GeometryEpsilon
            ? Clamp01((rowY - srcTop) / funnelSpan)
            : LerpExact(v, 1f, slideTopT);

        // Classic C1-continuous raised cosine S-curve with horizontal tangents at u=0 and u=1.
        float s = 0.5f - 0.5f * (float)Math.Cos(Math.PI * u);

        float curveLeft = LerpExact(srcLeft, dstLeft, s);
        float curveRight = LerpExact(srcRight, dstRight, s);

        leftX = LerpExact(srcLeft, curveLeft, pinchT);
        rightX = LerpExact(srcRight, curveRight, pinchT);
    }

    /// <summary>
    /// Evaluates a single warped Genie vertex at normalized mesh coordinates (<paramref name="uNorm"/>,
    /// <paramref name="vNorm"/>) for any <see cref="MacDockEdge"/>.
    /// </summary>
    public static MacPoint EvaluateGeniePoint(
        float uNorm,
        float vNorm,
        float progress,
        MacRect sourceRect,
        MacRect targetRect,
        MacDockEdge edge)
    {
        float u = Clamp01(uNorm);
        float v = Clamp01(vNorm);

        switch (edge)
        {
            case MacDockEdge.Top:
            {
                EvaluateRowBounds(
                    1f - v,
                    progress,
                    sourceRect.Left,
                    sourceRect.Right,
                    -sourceRect.Bottom,
                    -sourceRect.Top,
                    targetRect.Left,
                    targetRect.Right,
                    -targetRect.Bottom,
                    -targetRect.Top,
                    out float negY,
                    out float leftX,
                    out float rightX);

                return new MacPoint(LerpExact(leftX, rightX, u), -negY);
            }

            case MacDockEdge.Right:
            {
                EvaluateRowBounds(
                    u,
                    progress,
                    sourceRect.Top,
                    sourceRect.Bottom,
                    sourceRect.Left,
                    sourceRect.Right,
                    targetRect.Top,
                    targetRect.Bottom,
                    targetRect.Left,
                    targetRect.Right,
                    out float colX,
                    out float topY,
                    out float bottomY);

                return new MacPoint(colX, LerpExact(topY, bottomY, v));
            }

            case MacDockEdge.Left:
            {
                EvaluateRowBounds(
                    1f - u,
                    progress,
                    sourceRect.Top,
                    sourceRect.Bottom,
                    -sourceRect.Right,
                    -sourceRect.Left,
                    targetRect.Top,
                    targetRect.Bottom,
                    -targetRect.Right,
                    -targetRect.Left,
                    out float negColX,
                    out float topY,
                    out float bottomY);

                return new MacPoint(-negColX, LerpExact(topY, bottomY, v));
            }

            case MacDockEdge.Bottom:
            default:
            {
                EvaluateRowBounds(
                    v,
                    progress,
                    sourceRect.Left,
                    sourceRect.Right,
                    sourceRect.Top,
                    sourceRect.Bottom,
                    targetRect.Left,
                    targetRect.Right,
                    targetRect.Top,
                    targetRect.Bottom,
                    out float rowY,
                    out float leftX,
                    out float rightX);

                return new MacPoint(LerpExact(leftX, rightX, u), rowY);
            }
        }
    }

    /// <summary>
    /// Evaluates the smoothly eased rectangle for <see cref="MacWindowMinimizeEffect.Scale"/>.
    /// </summary>
    public static MacRect EvaluateScaleRect(MacRect src, MacRect dst, float progress)
    {
        float eased = EaseInOutCubic(Clamp01(progress));

        float left = LerpExact(src.Left, dst.Left, eased);
        float top = LerpExact(src.Top, dst.Top, eased);
        float right = LerpExact(src.Right, dst.Right, eased);
        float bottom = LerpExact(src.Bottom, dst.Bottom, eased);

        return new MacRect(left, top, Math.Max(0f, right - left), Math.Max(0f, bottom - top));
    }

    /// <summary>
    /// Evaluates frame opacity for the given transition <paramref name="effect"/> and <paramref name="progress"/>.
    /// </summary>
    public static float EvaluateOpacity(MacWindowMinimizeEffect effect, float progress)
    {
        float p = Clamp01(progress);

        switch (effect)
        {
            case MacWindowMinimizeEffect.Scale:
                if (p <= ScaleFadeStartProgress)
                {
                    return 1f;
                }

                float scaleTail = SmoothStep((p - ScaleFadeStartProgress) / (1f - ScaleFadeStartProgress));
                return LerpExact(1f, 0.25f, scaleTail);

            case MacWindowMinimizeEffect.Genie:
                if (p <= GenieFadeStartProgress)
                {
                    return 1f;
                }

                float genieTail = SmoothStep((p - GenieFadeStartProgress) / (1f - GenieFadeStartProgress));
                return LerpExact(1f, 0.82f, genieTail);

            case MacWindowMinimizeEffect.None:
            default:
                return 1f;
        }
    }

    /// <summary>
    /// Builds a row-major indexed triangle mesh (<paramref name="positions"/>, pixel-space <paramref name="texCoords"/>,
    /// <paramref name="indices"/>) and frame <paramref name="opacity"/> ready for Skia <c>DrawVertices</c>.
    /// </summary>
    public static void BuildTriangleMesh(
        MacGenieGeometry geometry,
        MacWindowMinimizeEffect effect,
        float progress,
        int cols,
        int rows,
        float textureWidth,
        float textureHeight,
        out MacPoint[] positions,
        out MacPoint[] texCoords,
        out ushort[] indices,
        out float opacity)
    {
        int safeCols = MathHelper.Clamp(cols, 1, MaxMeshDimension);
        int safeRows = MathHelper.Clamp(rows, 1, MaxMeshDimension);
        float safeTexWidth = IsFinite(textureWidth) ? Math.Max(0f, textureWidth) : 0f;
        float safeTexHeight = IsFinite(textureHeight) ? Math.Max(0f, textureHeight) : 0f;
        float p = Clamp01(progress);

        int stride = safeCols + 1;
        int vertexCount = stride * (safeRows + 1);
        positions = new MacPoint[vertexCount];
        texCoords = new MacPoint[vertexCount];
        indices = BuildGridIndices(safeCols, safeRows);
        opacity = EvaluateOpacity(effect, p);

        float invCols = 1f / safeCols;
        float invRows = 1f / safeRows;

        if (effect != MacWindowMinimizeEffect.Genie)
        {
            MacRect rect = effect == MacWindowMinimizeEffect.Scale
                ? EvaluateScaleRect(geometry.SourceRectLocal, geometry.TargetRectLocal, p)
                : geometry.SourceRectLocal;

            for (int r = 0; r <= safeRows; r++)
            {
                float v = r * invRows;
                float y = LerpExact(rect.Top, rect.Bottom, v);
                float ty = v * safeTexHeight;
                int rowOffset = r * stride;

                for (int c = 0; c <= safeCols; c++)
                {
                    float u = c * invCols;
                    int idx = rowOffset + c;
                    positions[idx] = new MacPoint(LerpExact(rect.Left, rect.Right, u), y);
                    texCoords[idx] = new MacPoint(u * safeTexWidth, ty);
                }
            }

            return;
        }

        MacRect src = geometry.SourceRectLocal;
        MacRect dst = geometry.TargetRectLocal;

        switch (geometry.Edge)
        {
            case MacDockEdge.Top:
                for (int r = 0; r <= safeRows; r++)
                {
                    float v = r * invRows;
                    float ty = v * safeTexHeight;
                    EvaluateRowBounds(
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

                    for (int c = 0; c <= safeCols; c++)
                    {
                        float u = c * invCols;
                        int idx = rowOffset + c;
                        positions[idx] = new MacPoint(LerpExact(leftX, rightX, u), y);
                        texCoords[idx] = new MacPoint(u * safeTexWidth, ty);
                    }
                }
                break;

            case MacDockEdge.Right:
                for (int c = 0; c <= safeCols; c++)
                {
                    float u = c * invCols;
                    float tx = u * safeTexWidth;
                    EvaluateRowBounds(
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

                    for (int r = 0; r <= safeRows; r++)
                    {
                        float v = r * invRows;
                        int idx = r * stride + c;
                        positions[idx] = new MacPoint(colX, LerpExact(topY, bottomY, v));
                        texCoords[idx] = new MacPoint(tx, v * safeTexHeight);
                    }
                }
                break;

            case MacDockEdge.Left:
                for (int c = 0; c <= safeCols; c++)
                {
                    float u = c * invCols;
                    float tx = u * safeTexWidth;
                    EvaluateRowBounds(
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

                    for (int r = 0; r <= safeRows; r++)
                    {
                        float v = r * invRows;
                        int idx = r * stride + c;
                        positions[idx] = new MacPoint(colX, LerpExact(topY, bottomY, v));
                        texCoords[idx] = new MacPoint(tx, v * safeTexHeight);
                    }
                }
                break;

            case MacDockEdge.Bottom:
            default:
                for (int r = 0; r <= safeRows; r++)
                {
                    float v = r * invRows;
                    float ty = v * safeTexHeight;
                    EvaluateRowBounds(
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

                    for (int c = 0; c <= safeCols; c++)
                    {
                        float u = c * invCols;
                        int idx = rowOffset + c;
                        positions[idx] = new MacPoint(LerpExact(leftX, rightX, u), rowY);
                        texCoords[idx] = new MacPoint(u * safeTexWidth, ty);
                    }
                }
                break;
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

    private static float SmoothStep(float t)
    {
        float c = Clamp01(t);
        return c * c * (3f - 2f * c);
    }

    private static float EaseOutQuad(float t)
    {
        float c = Clamp01(t);
        float inv = 1f - c;
        return 1f - inv * inv;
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

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
