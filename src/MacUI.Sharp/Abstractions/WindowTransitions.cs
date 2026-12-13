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
    Scale = 2,

    /// <summary>
    /// Subtle downward/edgeward glide with gentle scale contraction and smooth opacity fade-out.
    /// </summary>
    FadeSlide = 3,

    /// <summary>
    /// Classic hidden macOS "Suck" effect that pulls all window corners radially along curved
    /// vortex trajectories directly into the target taskbar/dock anchor point.
    /// </summary>
    Suck = 4,

    /// <summary>
    /// Crisp horizontal perspective fold collapse that narrows the window toward the taskbar slot
    /// while fading smoothly out.
    /// </summary>
    FlipCollapse = 5
}

/// <summary>
/// Selects the animated transition effect applied when maximizing (entering fullscreen work-area)
/// or restoring a desktop window back to normal bounds.
/// </summary>
public enum MacWindowMaximizeEffect
{
    /// <summary>
    /// No custom transition animation; switches directly to native maximize/restore.
    /// </summary>
    None = 0,

    /// <summary>
    /// Smooth dual-snapshot morph (recommended default) that interpolates window bounds while
    /// cross-fading the old layout into the target layout and dynamically easing corner radius,
    /// completely eliminating layout-reflow tearing and jarring jumps.
    /// </summary>
    SmoothMorph = 1,

    /// <summary>
    /// Spring-eased Apple zoom with subtle elastic overshoot paired with dual-snapshot cross-fading.
    /// </summary>
    SpringZoom = 2,

    /// <summary>
    /// Liquid Glass elastic expansion that pairs smooth spring morphing with a luminous specular
    /// rim glow along the window perimeter during the transition.
    /// </summary>
    LiquidExpand = 3,

    /// <summary>
    /// Minimal distortion cross-fade that subtly scales near the target bounds while softly
    /// cross-dissolving between normal and maximized snapshots.
    /// </summary>
    CrossFade = 4,

    /// <summary>
    /// macOS Space-inspired depth-of-field blur morph that applies a gentle Gaussian focus pulse
    /// at mid-transition before snapping razor-sharp at the target bounds.
    /// </summary>
    GlassBlur = 5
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
    /// Gets or sets the maximize/fullscreen/restore transition effect. Defaults to
    /// <see cref="MacWindowMaximizeEffect.SmoothMorph"/> to prevent jarring full-screen jumps.
    /// </summary>
    public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;

    /// <summary>
    /// Gets or sets the maximize/restore transition duration in milliseconds (sweet spot is ~240-320 ms).
    /// </summary>
    public int MaximizeDurationMs { get; set; } = 280;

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

            case MacWindowMinimizeEffect.FadeSlide:
                return LerpExact(1f, 0f, EaseInOutCubic(p));

            case MacWindowMinimizeEffect.Suck:
                if (p <= 0.82f)
                    return 1f;
                return LerpExact(1f, 0.20f, SmoothStep((p - 0.82f) / 0.18f));

            case MacWindowMinimizeEffect.FlipCollapse:
                if (p <= 0.18f)
                    return 1f;
                return LerpExact(1f, 0.05f, SmoothStep((p - 0.18f) / 0.82f));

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

        if (effect == MacWindowMinimizeEffect.Suck)
        {
            BuildSuckMesh(geometry, p, safeCols, safeRows, safeTexWidth, safeTexHeight, positions, texCoords);
            return;
        }

        if (effect == MacWindowMinimizeEffect.FadeSlide)
        {
            MacRect rect = EvaluateFadeSlideRect(geometry.SourceRectLocal, geometry.TargetRectLocal, geometry.Edge, p);
            FillRectGrid(rect, safeCols, safeRows, safeTexWidth, safeTexHeight, positions, texCoords);
            return;
        }

        if (effect == MacWindowMinimizeEffect.FlipCollapse)
        {
            BuildFlipCollapseMesh(geometry, p, safeCols, safeRows, safeTexWidth, safeTexHeight, positions, texCoords);
            return;
        }

        if (effect != MacWindowMinimizeEffect.Genie)
        {
            MacRect rect = effect == MacWindowMinimizeEffect.Scale
                ? EvaluateScaleRect(geometry.SourceRectLocal, geometry.TargetRectLocal, p)
                : geometry.SourceRectLocal;

            FillRectGrid(rect, safeCols, safeRows, safeTexWidth, safeTexHeight, positions, texCoords);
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

    private static void FillRectGrid(
        MacRect rect,
        int cols,
        int rows,
        float texW,
        float texH,
        MacPoint[] positions,
        MacPoint[] texCoords)
    {
        int stride = cols + 1;
        float invCols = 1f / cols;
        float invRows = 1f / rows;
        for (int r = 0; r <= rows; r++)
        {
            float v = r * invRows;
            float y = LerpExact(rect.Top, rect.Bottom, v);
            float ty = v * texH;
            int rowOffset = r * stride;
            for (int c = 0; c <= cols; c++)
            {
                float u = c * invCols;
                int idx = rowOffset + c;
                positions[idx] = new MacPoint(LerpExact(rect.Left, rect.Right, u), y);
                texCoords[idx] = new MacPoint(u * texW, ty);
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

    private static void BuildSuckMesh(
        MacGenieGeometry geometry,
        float progress,
        int cols,
        int rows,
        float texW,
        float texH,
        MacPoint[] positions,
        MacPoint[] texCoords)
    {
        MacRect src = geometry.SourceRectLocal;
        MacRect dst = geometry.TargetRectLocal;
        float anchorX = dst.CenterX;
        float anchorY = dst.CenterY;
        int stride = cols + 1;
        float invCols = 1f / cols;
        float invRows = 1f / rows;

        // Compute max vertex distance from anchor so vertices closer to the dock enter first
        // while far corners trail behind along a smooth vortex pull.
        float maxDist = 1f;
        float[] cornerX = { src.Left, src.Right, src.Left, src.Right };
        float[] cornerY = { src.Top, src.Top, src.Bottom, src.Bottom };
        for (int i = 0; i < 4; i++)
        {
            float dx = cornerX[i] - anchorX;
            float dy = cornerY[i] - anchorY;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            if (d > maxDist) maxDist = d;
        }

        float p = Clamp01(progress);
        for (int r = 0; r <= rows; r++)
        {
            float v = r * invRows;
            float sy = LerpExact(src.Top, src.Bottom, v);
            float ty = v * texH;
            int rowOffset = r * stride;

            for (int c = 0; c <= cols; c++)
            {
                float u = c * invCols;
                float sx = LerpExact(src.Left, src.Right, u);

                float dx = sx - anchorX;
                float dy = sy - anchorY;
                float distNorm = Clamp01((float)Math.Sqrt(dx * dx + dy * dy) / maxDist);

                // Near points start pulling immediately; far points lag by up to 0.34 progress
                float delay = distNorm * 0.34f;
                float localT = EaseInOutCubic(Clamp01((p - delay) / Math.Max(0.01f, 1f - delay)));

                // Gentle curved swirl arc perpendicular to pull vector peaking mid-flight
                float swirl = (float)Math.Sin(Math.PI * localT) * 0.14f * distNorm;
                float targetX = LerpExact(dst.Left, dst.Right, u);
                float targetY = LerpExact(dst.Top, dst.Bottom, v);

                float x = LerpExact(sx, targetX, localT) - dy * swirl;
                float y = LerpExact(sy, targetY, localT) + dx * swirl * 0.35f;

                int idx = rowOffset + c;
                positions[idx] = new MacPoint(x, y);
                texCoords[idx] = new MacPoint(u * texW, ty);
            }
        }
    }

    private static void BuildFlipCollapseMesh(
        MacGenieGeometry geometry,
        float progress,
        int cols,
        int rows,
        float texW,
        float texH,
        MacPoint[] positions,
        MacPoint[] texCoords)
    {
        MacRect src = geometry.SourceRectLocal;
        MacRect dst = geometry.TargetRectLocal;
        float p = Clamp01(progress);
        float eased = EaseInOutCubic(p);

        float cx = LerpExact(src.CenterX, dst.CenterX, eased * 0.75f);
        float cy = LerpExact(src.CenterY, dst.CenterY, eased * 0.75f);
        float halfW = Math.Max(1f, src.Width * 0.5f * (float)Math.Cos(eased * Math.PI * 0.485));
        float halfH = Math.Max(1f, LerpExact(src.Height * 0.5f, Math.Max(dst.Height * 0.5f, src.Height * 0.22f), eased));
        // Subtle 3D perspective skew along horizontal axis (left side shrinks slightly more than right)
        float tilt = (float)Math.Sin(eased * Math.PI * 0.5) * halfH * 0.16f;

        int stride = cols + 1;
        float invCols = 1f / cols;
        float invRows = 1f / rows;

        for (int r = 0; r <= rows; r++)
        {
            float v = r * invRows;
            float ty = v * texH;
            int rowOffset = r * stride;

            for (int c = 0; c <= cols; c++)
            {
                float u = c * invCols;
                float x = LerpExact(cx - halfW, cx + halfW, u);
                float colTilt = LerpExact(-tilt, tilt, u);
                float colTop = (cy - halfH) - colTilt;
                float colBottom = (cy + halfH) + colTilt;
                float y = LerpExact(colTop, colBottom, v);

                int idx = rowOffset + c;
                positions[idx] = new MacPoint(x, y);
                texCoords[idx] = new MacPoint(u * texW, ty);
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

/// <summary>
/// Screen-space overlay bounding box and local-space start/end rectangles for rendering a
/// smooth maximize/fullscreen/restore window transition animation.
/// </summary>
public readonly record struct MacWindowMaximizeGeometry(
    MacRect OverlayBounds,
    MacRect FromRectLocal,
    MacRect ToRectLocal);

/// <summary>
/// Evaluated single-frame parameters for rendering a dual-snapshot maximize/restore window transition.
/// </summary>
public readonly record struct MacWindowMaximizeFrame(
    MacRect CurrentRect,
    float FromOpacity,
    float ToOpacity,
    float CornerRadius,
    float BlurSigma,
    float SpecularRimOpacity,
    MacRect? FromRect = null,
    MacRect? ToRect = null,
    float SheenProgress = -1f)
{
    /// <summary>
    /// Gets the destination rectangle for the outgoing snapshot (defaults to <see cref="CurrentRect"/>).
    /// </summary>
    public MacRect EffectiveFromRect => FromRect ?? CurrentRect;

    /// <summary>
    /// Gets the destination rectangle for the incoming target snapshot (defaults to <see cref="CurrentRect"/>).
    /// </summary>
    public MacRect EffectiveToRect => ToRect ?? CurrentRect;
}

/// <summary>
/// Pure mathematical solver for smooth Apple-style maximize / fullscreen / restore window transitions,
/// supporting dual-snapshot morphing, elastic spring zoom, liquid glass expansion with optical sheen,
/// zero-stretch cinematic cross-fade, and depth-of-field bokeh blur.
/// </summary>
public static class MacWindowMaximizeCalculator
{
    /// <summary>
    /// Computes the minimal screen-space overlay bounding box enclosing both <paramref name="fromScreenRect"/>
    /// and <paramref name="toScreenRect"/> plus <paramref name="padding"/>.
    /// </summary>
    public static MacWindowMaximizeGeometry ComputeOverlayGeometry(
        MacRect fromScreenRect,
        MacRect toScreenRect,
        float padding = 28f)
    {
        float safePad = !float.IsNaN(padding) && !float.IsInfinity(padding) ? Math.Max(0f, padding) : 0f;

        float fLeft = Math.Min(fromScreenRect.Left, fromScreenRect.Right);
        float fRight = Math.Max(fromScreenRect.Left, fromScreenRect.Right);
        float fTop = Math.Min(fromScreenRect.Top, fromScreenRect.Bottom);
        float fBottom = Math.Max(fromScreenRect.Top, fromScreenRect.Bottom);

        float tLeft = Math.Min(toScreenRect.Left, toScreenRect.Right);
        float tRight = Math.Max(toScreenRect.Left, toScreenRect.Right);
        float tTop = Math.Min(toScreenRect.Top, toScreenRect.Bottom);
        float tBottom = Math.Max(toScreenRect.Top, toScreenRect.Bottom);

        float minX = Math.Min(fLeft, tLeft) - safePad;
        float minY = Math.Min(fTop, tTop) - safePad;
        float maxX = Math.Max(fRight, tRight) + safePad;
        float maxY = Math.Max(fBottom, tBottom) + safePad;

        var overlay = new MacRect(minX, minY, Math.Max(1f, maxX - minX), Math.Max(1f, maxY - minY));
        var fromLocal = new MacRect(fLeft - minX, fTop - minY, Math.Max(1f, fRight - fLeft), Math.Max(1f, fBottom - fTop));
        var toLocal = new MacRect(tLeft - minX, tTop - minY, Math.Max(1f, tRight - tLeft), Math.Max(1f, tBottom - tTop));
        return new MacWindowMaximizeGeometry(overlay, fromLocal, toLocal);
    }

    /// <summary>
    /// Evaluates the interpolated bounds, dual-snapshot cross-fade opacities, dynamic corner radius,
    /// focus blur sigma, liquid-glass rim glow, and optional optical sheen for a single frame at
    /// <paramref name="progress"/> in <c>[0, 1]</c>.
    /// </summary>
    public static MacWindowMaximizeFrame Evaluate(
        MacRect fromRect,
        MacRect toRect,
        MacWindowMaximizeEffect effect,
        float progress,
        bool isMaximizing,
        float normalCornerRadius = 12f)
    {
        float p = float.IsNaN(progress) || progress <= 0f ? 0f : (progress >= 1f ? 1f : progress);
        float baseRadius = Math.Max(0f, normalCornerRadius);
        float startRadius = isMaximizing ? baseRadius : 0f;
        float endRadius = isMaximizing ? 0f : baseRadius;

        if (effect == MacWindowMaximizeEffect.None || p >= 1f)
        {
            return new MacWindowMaximizeFrame(
                toRect,
                FromOpacity: 0f,
                ToOpacity: 1f,
                CornerRadius: endRadius,
                BlurSigma: 0f,
                SpecularRimOpacity: 0f,
                FromRect: toRect,
                ToRect: toRect,
                SheenProgress: -1f);
        }

        if (p <= 0f)
        {
            return new MacWindowMaximizeFrame(
                fromRect,
                FromOpacity: 1f,
                ToOpacity: 0f,
                CornerRadius: startRadius,
                BlurSigma: 0f,
                SpecularRimOpacity: 0f,
                FromRect: fromRect,
                ToRect: effect == MacWindowMaximizeEffect.CrossFade ? toRect : fromRect,
                SheenProgress: -1f);
        }

        float smooth = EaseOutCubic(p);
        float inOut = EaseInOutCubic(p);
        float radius = MathHelper.Lerp(startRadius, endRadius, smooth);

        switch (effect)
        {
            case MacWindowMaximizeEffect.SpringZoom:
            {
                // Distinct 2-stage Apple elastic spring:
                // 1) Brief tactile pullback (0.935x) around center during p in [0..0.15]
                // 2) Rapid damped harmonic launch with visible inward cushion rebound before locking into toRect.
                MacRect rect;
                if (p < 0.15f)
                {
                    float pullT = SmoothStep(p / 0.15f);
                    float pullScale = MathHelper.Lerp(1f, 0.935f, pullT);
                    rect = ScaleRectAroundCenter(fromRect, pullScale);
                }
                else
                {
                    float u = (p - 0.15f) / 0.85f;
                    MacRect pulledStart = ScaleRectAroundCenter(fromRect, 0.935f);
                    float launchT = EaseOutQuint(u);
                    MacRect baseRect = LerpRect(pulledStart, toRect, launchT);

                    // Visible damped elastic bounce around target: overshoots slightly, rebounds inward ~2.2%, settles crisply.
                    float dampedWave = (float)(Math.Exp(-4.6 * u) * Math.Sin(u * Math.PI * 2.5));
                    float bounceScale = isMaximizing
                        ? 1f - 0.028f * dampedWave
                        : 1f + 0.055f * dampedWave;
                    rect = ScaleRectAroundCenter(baseRect, MathHelper.Clamp(bounceScale, 0.88f, 1.07f));
                }

                float crossT = SmoothStep(Clamp01((p - 0.16f) / 0.56f));
                return new MacWindowMaximizeFrame(
                    rect,
                    FromOpacity: 1f - crossT,
                    ToOpacity: crossT,
                    CornerRadius: radius,
                    BlurSigma: 0f,
                    SpecularRimOpacity: 0f,
                    FromRect: rect,
                    ToRect: rect,
                    SheenProgress: -1f);
            }

            case MacWindowMaximizeEffect.LiquidExpand:
            {
                // macOS 26 Tahoe Liquid Glass expansion: smooth organic morph, liquid-droplet corner radius bloom,
                // vivid multi-layer cyan/white specular rim, and diagonal glass light sheen sweeping across surface.
                float liquidT = EaseOutQuart(p);
                MacRect baseRect = LerpRect(fromRect, toRect, liquidT);
                float breathe = 1f + (float)Math.Sin(Math.PI * p) * (isMaximizing ? -0.012f : 0.025f);
                MacRect rect = ScaleRectAroundCenter(baseRect, breathe);

                float bell = (float)Math.Sin(Math.PI * p);
                float liquidRadius = Math.Max(radius, bell * Math.Max(26f, baseRadius * 2.3f));
                float crossT = SmoothStep(Clamp01((p - 0.12f) / 0.68f));
                return new MacWindowMaximizeFrame(
                    rect,
                    FromOpacity: 1f - crossT,
                    ToOpacity: crossT,
                    CornerRadius: liquidRadius,
                    BlurSigma: 0f,
                    SpecularRimOpacity: MathHelper.Clamp(bell * 1.05f, 0f, 1f),
                    FromRect: rect,
                    ToRect: rect,
                    SheenProgress: p);
            }

            case MacWindowMaximizeEffect.CrossFade:
            {
                // Zero-stretch cinematic dissolve: outgoing snapshot stays at its own aspect ratio (gently receding)
                // while incoming snapshot fades in ALREADY at target aspect ratio (gently emerging into place).
                float outScale = isMaximizing
                    ? MathHelper.Lerp(1f, 0.92f, smooth)
                    : MathHelper.Lerp(1f, 1.035f, smooth);
                float inScale = isMaximizing
                    ? MathHelper.Lerp(0.945f, 1f, smooth)
                    : MathHelper.Lerp(1.045f, 1f, smooth);

                MacRect outRect = ScaleRectAroundCenter(fromRect, outScale);
                MacRect inRect = ScaleRectAroundCenter(toRect, inScale);
                // Overlap dissolve curves slightly so the window stays rich and solid without dimming out mid-flight
                float outAlpha = 1f - SmoothStep(Clamp01(p / 0.85f));
                float inAlpha = SmoothStep(Clamp01(p / 0.65f));

                return new MacWindowMaximizeFrame(
                    inRect,
                    FromOpacity: outAlpha,
                    ToOpacity: inAlpha,
                    CornerRadius: radius,
                    BlurSigma: 0f,
                    SpecularRimOpacity: 0f,
                    FromRect: outRect,
                    ToRect: inRect,
                    SheenProgress: -1f);
            }

            case MacWindowMaximizeEffect.GlassBlur:
            {
                // macOS Space depth-of-field bokeh focus pulse: smooth morph paired with vivid mid-flight frosted blur
                // (accelerated via pre-blurred 1/4-res snapshots) that snaps razor-sharp on landing.
                MacRect rect = LerpRect(fromRect, toRect, inOut);
                float crossT = SmoothStep(Clamp01((p - 0.18f) / 0.62f));
                float bell = (float)Math.Sin(Math.PI * p);
                float sigma = (float)Math.Pow(bell, 1.25) * 14f;
                return new MacWindowMaximizeFrame(
                    rect,
                    FromOpacity: 1f - crossT,
                    ToOpacity: crossT,
                    CornerRadius: Math.Max(radius, bell * 16f),
                    BlurSigma: sigma,
                    SpecularRimOpacity: bell * 0.45f,
                    FromRect: rect,
                    ToRect: rect,
                    SheenProgress: -1f);
            }

            case MacWindowMaximizeEffect.SmoothMorph:
            default:
            {
                MacRect rect = LerpRect(fromRect, toRect, inOut);
                float crossT = SmoothStep(Clamp01((p - 0.14f) / 0.66f));
                return new MacWindowMaximizeFrame(
                    rect,
                    FromOpacity: 1f - crossT,
                    ToOpacity: crossT,
                    CornerRadius: radius,
                    BlurSigma: 0f,
                    SpecularRimOpacity: 0f,
                    FromRect: rect,
                    ToRect: rect,
                    SheenProgress: -1f);
            }
        }
    }

    private static MacRect LerpRect(MacRect a, MacRect b, float t)
    {
        float x = MathHelper.Lerp(a.X, b.X, t);
        float y = MathHelper.Lerp(a.Y, b.Y, t);
        float w = Math.Max(1f, MathHelper.Lerp(a.Width, b.Width, t));
        float h = Math.Max(1f, MathHelper.Lerp(a.Height, b.Height, t));
        return new MacRect(x, y, w, h);
    }

    private static MacRect ScaleRectAroundCenter(MacRect rect, float scale)
    {
        float s = Math.Max(0.05f, scale);
        float w = Math.Max(1f, rect.Width * s);
        float h = Math.Max(1f, rect.Height * s);
        float cx = rect.X + rect.Width * 0.5f;
        float cy = rect.Y + rect.Height * 0.5f;
        return new MacRect(cx - w * 0.5f, cy - h * 0.5f, w, h);
    }

    private static float EaseOutCubic(float t)
    {
        float inv = 1f - Clamp01(t);
        return 1f - inv * inv * inv;
    }

    private static float EaseOutQuart(float t)
    {
        float inv = 1f - Clamp01(t);
        float inv2 = inv * inv;
        return 1f - inv2 * inv2;
    }

    private static float EaseOutQuint(float t)
    {
        float inv = 1f - Clamp01(t);
        float inv2 = inv * inv;
        return 1f - inv2 * inv2 * inv;
    }

    private static float EaseInOutCubic(float t)
    {
        float c = Clamp01(t);
        if (c < 0.5f) return 4f * c * c * c;
        float f = -2f * c + 2f;
        return 1f - (f * f * f) * 0.5f;
    }

    private static float SmoothStep(float t)
    {
        float c = Clamp01(t);
        return c * c * (3f - 2f * c);
    }

    private static float Clamp01(float v) => v <= 0f ? 0f : (v >= 1f ? 1f : v);
}
