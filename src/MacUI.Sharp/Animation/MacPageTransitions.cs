using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Animation;

/// <summary>
/// Curated Apple-grade page and view transition styles for content navigation, tabs, and stacked panes.
/// </summary>
public enum MacPageTransitionKind
{
    /// <summary>Immediate swap with no visual transition.</summary>
    None = 0,

    /// <summary>Smooth opacity cross-fade between outgoing and incoming content.</summary>
    CrossFade = 1,

    /// <summary>Directional horizontal push and fade aware of forward and backward navigation.</summary>
    SlideHorizontal = 2,

    /// <summary>Classic macOS Settings subtle vertical glide and fade.</summary>
    SlideVertical = 3,

    /// <summary>Zoom-fade where incoming scales 0.95 to 1.0 fading in while outgoing scales 1.0 to 1.03 fading out.</summary>
    ZoomFade = 4,

    /// <summary>Apple spring-like reveal with subtle overshoot slide, 0.97 to 1.0 scale, and smooth fade.</summary>
    SpringReveal = 5,

    /// <summary>iOS/macOS navigation stack depth push: outgoing recedes to 0.94 scale while incoming slides over from the side.</summary>
    ScalePush = 6,

    /// <summary>Horizontal subtle card-flip scaleX collapse/expand combined with a smooth cross-fade.</summary>
    FlipFade = 7
}

/// <summary>
/// Semantic navigation direction guiding directional page transitions.
/// </summary>
public enum MacTransitionDirection
{
    /// <summary>Automatically resolved by the hosting container (defaults to <see cref="Forward"/>).</summary>
    Auto = 0,

    /// <summary>Forward navigation (next tab, deeper page, or advancing step).</summary>
    Forward = 1,

    /// <summary>Backward navigation (previous tab, parent page, or returning step).</summary>
    Backward = 2
}

/// <summary>
/// Per-frame layer opacity, translation, and scale transforms for both outgoing and incoming views
/// during an active page transition.
/// </summary>
public readonly struct MacTransitionFrameTransform
{
    /// <summary>
    /// Initializes a new <see cref="MacTransitionFrameTransform"/> with explicit outgoing and incoming layer parameters.
    /// </summary>
    public MacTransitionFrameTransform(
        float outgoingOpacity,
        float outgoingOffsetX,
        float outgoingOffsetY,
        float outgoingScaleX,
        float outgoingScaleY,
        float incomingOpacity,
        float incomingOffsetX,
        float incomingOffsetY,
        float incomingScaleX,
        float incomingScaleY)
    {
        OutgoingOpacity = outgoingOpacity;
        OutgoingOffsetX = outgoingOffsetX;
        OutgoingOffsetY = outgoingOffsetY;
        OutgoingScaleX = outgoingScaleX;
        OutgoingScaleY = outgoingScaleY;
        IncomingOpacity = incomingOpacity;
        IncomingOffsetX = incomingOffsetX;
        IncomingOffsetY = incomingOffsetY;
        IncomingScaleX = incomingScaleX;
        IncomingScaleY = incomingScaleY;
    }

    public float OutgoingOpacity { get; }
    public float OutgoingOffsetX { get; }
    public float OutgoingOffsetY { get; }
    public float OutgoingScaleX { get; }
    public float OutgoingScaleY { get; }

    public float IncomingOpacity { get; }
    public float IncomingOffsetX { get; }
    public float IncomingOffsetY { get; }
    public float IncomingScaleX { get; }
    public float IncomingScaleY { get; }

    /// <summary>
    /// Final settled frame state where outgoing content is fully hidden and incoming content is at identity transform.
    /// </summary>
    public static MacTransitionFrameTransform Settled => new(
        outgoingOpacity: 0f,
        outgoingOffsetX: 0f,
        outgoingOffsetY: 0f,
        outgoingScaleX: 1f,
        outgoingScaleY: 1f,
        incomingOpacity: 1f,
        incomingOffsetX: 0f,
        incomingOffsetY: 0f,
        incomingScaleX: 1f,
        incomingScaleY: 1f);
}

/// <summary>
/// Stateless evaluator and canvas compositing helper for <see cref="MacPageTransitionKind"/> transitions.
/// </summary>
public static class MacPageTransitionEvaluator
{
    /// <summary>
    /// Evaluates an Apple-style cubic ease-out-back curve at normalized time <paramref name="t"/> in <c>[0, 1]</c>,
    /// producing a subtle spring-like overshoot (default peak ~1.02) before settling cleanly at 1.0.
    /// </summary>
    public static float EaseOutBack(float t, float overshoot = 0.75f)
    {
        float clamped = MathHelper.Clamp(t, 0f, 1f);
        if (clamped <= 0f)
            return 0f;
        if (clamped >= 1f)
            return 1f;

        float c1 = Math.Max(0f, overshoot);
        float c3 = c1 + 1f;
        float u = clamped - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    /// <summary>
    /// Evaluates outgoing and incoming layer transforms for the specified transition <paramref name="kind"/>
    /// at normalized <paramref name="progress"/> in <c>[0, 1]</c>.
    /// </summary>
    public static MacTransitionFrameTransform Evaluate(
        MacPageTransitionKind kind,
        float progress,
        MacSize boundsSize,
        MacTransitionDirection direction = MacTransitionDirection.Forward,
        float distanceDip = 40f)
    {
        if (kind == MacPageTransitionKind.None)
            return MacTransitionFrameTransform.Settled;

        float t = float.IsNaN(progress) || float.IsInfinity(progress)
            ? 1f
            : MathHelper.Clamp(progress, 0f, 1f);

        if (t >= 1f)
            return MacTransitionFrameTransform.Settled;

        float dir = direction == MacTransitionDirection.Backward ? -1f : 1f;
        float dist = float.IsNaN(distanceDip) || float.IsInfinity(distanceDip)
            ? 40f
            : Math.Max(0f, distanceDip);

        float easeOut = (float)EasingCurves.Evaluate(t, MacEasingType.EaseOutCubic);
        float easeInOut = (float)EasingCurves.Evaluate(t, MacEasingType.EaseInOutCubic);

        switch (kind)
        {
            case MacPageTransitionKind.CrossFade:
                return new MacTransitionFrameTransform(
                    outgoingOpacity: MathHelper.Clamp(1f - easeInOut, 0f, 1f),
                    outgoingOffsetX: 0f,
                    outgoingOffsetY: 0f,
                    outgoingScaleX: 1f,
                    outgoingScaleY: 1f,
                    incomingOpacity: MathHelper.Clamp(easeInOut, 0f, 1f),
                    incomingOffsetX: 0f,
                    incomingOffsetY: 0f,
                    incomingScaleX: 1f,
                    incomingScaleY: 1f);

            case MacPageTransitionKind.SlideHorizontal:
            {
                float travel = boundsSize.Width > 0f
                    ? Math.Min(dist, Math.Max(12f, boundsSize.Width * 0.5f))
                    : dist;
                float outTravel = travel * 0.65f;
                float outFade = MathHelper.Clamp(1f - (t / 0.38f), 0f, 1f);
                float inNorm = MathHelper.Clamp((t - 0.16f) / 0.56f, 0f, 1f);

                return new MacTransitionFrameTransform(
                    outgoingOpacity: outFade * outFade,
                    outgoingOffsetX: -dir * outTravel * easeOut,
                    outgoingOffsetY: 0f,
                    outgoingScaleX: 1f,
                    outgoingScaleY: 1f,
                    incomingOpacity: (float)EasingCurves.Evaluate(inNorm, MacEasingType.EaseOutCubic),
                    incomingOffsetX: dir * travel * (1f - easeOut),
                    incomingOffsetY: 0f,
                    incomingScaleX: 1f,
                    incomingScaleY: 1f);
            }

            case MacPageTransitionKind.SlideVertical:
            {
                float vTravel = boundsSize.Height > 0f
                    ? Math.Min(dist * 0.55f, Math.Max(8f, boundsSize.Height * 0.25f))
                    : dist * 0.55f;
                float outFade = MathHelper.Clamp(1f - (t / 0.36f), 0f, 1f);
                float inNorm = MathHelper.Clamp((t - 0.18f) / 0.54f, 0f, 1f);

                return new MacTransitionFrameTransform(
                    outgoingOpacity: outFade * outFade,
                    outgoingOffsetX: 0f,
                    outgoingOffsetY: -dir * (vTravel * 0.5f) * easeOut,
                    outgoingScaleX: 1f,
                    outgoingScaleY: 1f,
                    incomingOpacity: (float)EasingCurves.Evaluate(inNorm, MacEasingType.EaseOutCubic),
                    incomingOffsetX: 0f,
                    incomingOffsetY: dir * vTravel * (1f - easeOut),
                    incomingScaleX: 1f,
                    incomingScaleY: 1f);
            }

            case MacPageTransitionKind.ZoomFade:
            {
                float outScale = 1f + 0.03f * easeOut;
                float inScale = 0.95f + 0.05f * easeOut;
                float outFade = MathHelper.Clamp(1f - (t / 0.38f), 0f, 1f);
                float inNorm = MathHelper.Clamp((t - 0.16f) / 0.56f, 0f, 1f);

                return new MacTransitionFrameTransform(
                    outgoingOpacity: outFade * outFade,
                    outgoingOffsetX: 0f,
                    outgoingOffsetY: 0f,
                    outgoingScaleX: outScale,
                    outgoingScaleY: outScale,
                    incomingOpacity: (float)EasingCurves.Evaluate(inNorm, MacEasingType.EaseOutCubic),
                    incomingOffsetX: 0f,
                    incomingOffsetY: 0f,
                    incomingScaleX: inScale,
                    incomingScaleY: inScale);
            }

            case MacPageTransitionKind.SpringReveal:
            {
                float spring = EaseOutBack(t, overshoot: 0.75f);
                float travel = boundsSize.Height > 0f
                    ? Math.Min(dist * 0.65f, Math.Max(10f, boundsSize.Height * 0.25f))
                    : dist * 0.65f;
                float outScale = 1f - 0.02f * easeOut;
                float inScale = 0.97f + 0.03f * spring;
                float outFade = MathHelper.Clamp(1f - (t / 0.36f), 0f, 1f);
                float inNorm = MathHelper.Clamp((t - 0.16f) / 0.56f, 0f, 1f);

                return new MacTransitionFrameTransform(
                    outgoingOpacity: outFade * outFade,
                    outgoingOffsetX: 0f,
                    outgoingOffsetY: -dir * travel * 0.35f * easeOut,
                    outgoingScaleX: outScale,
                    outgoingScaleY: outScale,
                    incomingOpacity: (float)EasingCurves.Evaluate(inNorm, MacEasingType.EaseOutCubic),
                    incomingOffsetX: 0f,
                    incomingOffsetY: dir * travel * (1f - spring),
                    incomingScaleX: inScale,
                    incomingScaleY: inScale);
            }

            case MacPageTransitionKind.ScalePush:
            {
                float pushTravel = boundsSize.Width > 0f
                    ? Math.Min(boundsSize.Width, Math.Max(dist, Math.Min(boundsSize.Width * 0.28f, 160f)))
                    : dist * 1.5f;
                float depthDrift = dist * 0.25f;

                if (dir >= 0f)
                {
                    float outScale = 1f - 0.06f * easeOut;
                    return new MacTransitionFrameTransform(
                        outgoingOpacity: MathHelper.Clamp(1f - easeOut * 1.1f, 0f, 1f),
                        outgoingOffsetX: -depthDrift * easeOut,
                        outgoingOffsetY: 0f,
                        outgoingScaleX: outScale,
                        outgoingScaleY: outScale,
                        incomingOpacity: MathHelper.Clamp(easeOut * 1.15f, 0f, 1f),
                        incomingOffsetX: pushTravel * (1f - easeOut),
                        incomingOffsetY: 0f,
                        incomingScaleX: 1f,
                        incomingScaleY: 1f);
                }

                float inScale = 0.94f + 0.06f * easeOut;
                return new MacTransitionFrameTransform(
                    outgoingOpacity: MathHelper.Clamp(1f - easeOut * 1.1f, 0f, 1f),
                    outgoingOffsetX: pushTravel * easeOut,
                    outgoingOffsetY: 0f,
                    outgoingScaleX: 1f,
                    outgoingScaleY: 1f,
                    incomingOpacity: MathHelper.Clamp(easeOut * 1.15f, 0f, 1f),
                    incomingOffsetX: -depthDrift * (1f - easeOut),
                    incomingOffsetY: 0f,
                    incomingScaleX: inScale,
                    incomingScaleY: inScale);
            }

            case MacPageTransitionKind.FlipFade:
            {
                float halfOut = MathHelper.Clamp(t / 0.55f, 0f, 1f);
                float eo = (float)EasingCurves.Evaluate(halfOut, MacEasingType.EaseInOutCubic);

                float halfIn = MathHelper.Clamp((t - 0.35f) / 0.65f, 0f, 1f);
                float ei = (float)EasingCurves.Evaluate(halfIn, MacEasingType.EaseOutCubic);

                return new MacTransitionFrameTransform(
                    outgoingOpacity: MathHelper.Clamp(1f - eo, 0f, 1f),
                    outgoingOffsetX: -dir * 8f * eo,
                    outgoingOffsetY: 0f,
                    outgoingScaleX: 1f - 0.28f * eo,
                    outgoingScaleY: 1f,
                    incomingOpacity: MathHelper.Clamp(ei, 0f, 1f),
                    incomingOffsetX: dir * 8f * (1f - ei),
                    incomingOffsetY: 0f,
                    incomingScaleX: 0.72f + 0.28f * ei,
                    incomingScaleY: 1f);
            }

            default:
                return MacTransitionFrameTransform.Settled;
        }
    }

    /// <summary>
    /// Applies group opacity, offset translation, and center-pivoted scaling around <paramref name="bounds"/>
    /// before invoking <paramref name="renderContent"/>, always pairing <see cref="IMacCanvas.SaveLayer"/> or
    /// <see cref="IMacCanvas.Save"/> with <see cref="IMacCanvas.Restore"/> inside a <c>try/finally</c> block.
    /// </summary>
    public static void ApplyLayerTransform(
        IMacCanvas canvas,
        MacRect bounds,
        float opacity,
        float offsetX,
        float offsetY,
        float scaleX,
        float scaleY,
        Action renderContent)
    {
        if (canvas == null || renderContent == null)
            return;

        float safeOpacity = float.IsNaN(opacity) || float.IsInfinity(opacity)
            ? 1f
            : MathHelper.Clamp(opacity, 0f, 1f);
        if (safeOpacity <= 0.001f)
            return;

        float safeOx = float.IsNaN(offsetX) || float.IsInfinity(offsetX) ? 0f : offsetX;
        float safeOy = float.IsNaN(offsetY) || float.IsInfinity(offsetY) ? 0f : offsetY;
        float safeSx = float.IsNaN(scaleX) || float.IsInfinity(scaleX) || scaleX <= 0.0001f ? 1f : scaleX;
        float safeSy = float.IsNaN(scaleY) || float.IsInfinity(scaleY) || scaleY <= 0.0001f ? 1f : scaleY;

        bool needsOpacityLayer = safeOpacity < 0.999f;
        bool hasTranslate = Math.Abs(safeOx) > 0.01f || Math.Abs(safeOy) > 0.01f;
        bool hasScale = Math.Abs(safeSx - 1f) > 0.0005f || Math.Abs(safeSy - 1f) > 0.0005f;

        if (!needsOpacityLayer && !hasTranslate && !hasScale)
        {
            renderContent();
            return;
        }

        MacRect? layerBounds = null;
        if (needsOpacityLayer && !bounds.IsEmpty)
        {
            float padX = Math.Abs(safeOx) + Math.Max(0f, safeSx - 1f) * bounds.Width * 0.5f + 64f;
            float padY = Math.Abs(safeOy) + Math.Max(0f, safeSy - 1f) * bounds.Height * 0.5f + 64f;
            layerBounds = bounds.Inflate(padX, padY);
        }

        if (needsOpacityLayer)
            canvas.SaveLayer(safeOpacity, layerBounds);
        else
            canvas.Save();

        try
        {
            if (hasTranslate)
                canvas.Translate(safeOx, safeOy);

            if (hasScale)
            {
                MacPoint center = bounds.Center;
                canvas.Translate(center.X, center.Y);
                canvas.Scale(safeSx, safeSy);
                canvas.Translate(-center.X, -center.Y);
            }

            if (hasTranslate || hasScale)
            {
                using (MacRenderCullContext.SuspendCulling())
                {
                    renderContent();
                }
            }
            else
            {
                renderContent();
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    /// <summary>
    /// Composites a pre-captured <see cref="IMacCanvasSnapshot"/> with group opacity, offset translation,
    /// and center-pivoted scaling around <paramref name="bounds"/> in a single textured draw call with
    /// zero offscreen <see cref="IMacCanvas.SaveLayer"/> allocations or per-frame backdrop re-blurs.
    /// Returns <see langword="false"/> if the snapshot could not be drawn so the caller can fall back cleanly.
    /// </summary>
    public static bool TryApplySnapshotTransform(
        IMacCanvas canvas,
        IMacCanvasSnapshotProvider provider,
        IMacCanvasSnapshot snapshot,
        MacRect bounds,
        float opacity,
        float offsetX,
        float offsetY,
        float scaleX,
        float scaleY)
    {
        if (canvas == null || provider == null || snapshot == null || bounds.IsEmpty)
            return false;

        float safeOpacity = float.IsNaN(opacity) || float.IsInfinity(opacity)
            ? 1f
            : MathHelper.Clamp(opacity, 0f, 1f);
        if (safeOpacity <= 0.001f)
            return true;

        float safeOx = float.IsNaN(offsetX) || float.IsInfinity(offsetX) ? 0f : offsetX;
        float safeOy = float.IsNaN(offsetY) || float.IsInfinity(offsetY) ? 0f : offsetY;
        float safeSx = float.IsNaN(scaleX) || float.IsInfinity(scaleX) || scaleX <= 0.0001f ? 1f : scaleX;
        float safeSy = float.IsNaN(scaleY) || float.IsInfinity(scaleY) || scaleY <= 0.0001f ? 1f : scaleY;

        bool hasTranslate = Math.Abs(safeOx) > 0.01f || Math.Abs(safeOy) > 0.01f;
        bool hasScale = Math.Abs(safeSx - 1f) > 0.0005f || Math.Abs(safeSy - 1f) > 0.0005f;

        if (!hasTranslate && !hasScale)
            return provider.TryDrawSnapshot(snapshot, bounds, safeOpacity);

        canvas.Save();
        try
        {
            if (hasTranslate)
                canvas.Translate(safeOx, safeOy);

            if (hasScale)
            {
                MacPoint center = bounds.Center;
                canvas.Translate(center.X, center.Y);
                canvas.Scale(safeSx, safeSy);
                canvas.Translate(-center.X, -center.Y);
            }

            return provider.TryDrawSnapshot(snapshot, bounds, safeOpacity);
        }
        finally
        {
            canvas.Restore();
        }
    }
}
