using System.Runtime.CompilerServices;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Builds genuine Apple-style continuous superellipse (Squircle) rounded rectangle paths.
/// Each corner transitions smoothly from zero curvature on the straight edge to circular arc
/// curvature at the corner apex (G2 curvature continuity), avoiding the abrupt curvature kink
/// visible in standard circular rounded rectangles.
/// </summary>
public static class SquirclePathBuilder
{
    /// <summary>
    /// Apple macOS/iOS default continuous corner smoothing factor (0.6).
    /// </summary>
    public const float DefaultSmoothing = 0.6f;

    private const float CircleBezierKappa = 0.5522847498307936f;
    private const float OneMinusCircleBezierKappa = 1f - CircleBezierKappa;
    private const float Epsilon = 0.0005f;
    private const float SmoothingThreshold = 0.001f;
    private const double CentralArcThetaThreshold = 0.001;
    private const double QuarterPi = Math.PI * 0.25;
    private const double HalfPi = Math.PI * 0.5;
    private const double FourThirds = 4.0 / 3.0;

    // Exact IEEE-754 double for tan(pi / 8) = sqrt(2) - 1.
    // Used to compute tan(theta / 4) = tan(pi/8 - alpha/2) algebraically from tan(alpha / 2)
    // with zero Math.Tan calls.
    private const double TanPiOver8 = 0.41421356237309503;

    // Precomputed unit-radius G2 corner factors for Apple's DefaultSmoothing (0.6f).
    // Derived from alpha = (Math.PI * 0.25) * (double)DefaultSmoothing so default-smoothing
    // corners execute with zero trigonometric calls, zero divisions, and bit-identical float32 output.
    private const double DefaultOneMinusSinA = 0.546009483576043;
    private const double DefaultOneMinusCosA = 0.1089934843127639;
    private const double DefaultTanHalfACosA = 0.21391174744152111;
    private const double DefaultC1OffsetScale = 0.19043728854777559;
    private const double DefaultArcHandleCosA = 0.18816207968155135;
    private const double DefaultArcHandleSinA = 0.095873372665682022;

    /// <summary>
    /// Creates an Apple continuous rounded rectangle path with a uniform corner radius.
    /// </summary>
    /// <param name="rect">Target bounding rectangle.</param>
    /// <param name="radius">Uniform corner radius in DIPs.</param>
    /// <param name="smoothing">
    /// Corner continuity smoothing factor in [0, 1]. Apple macOS/iOS continuous corners use 0.6.
    /// A value of 0 produces standard circular arcs; values automatically taper toward circular
    /// arcs when the radius approaches half of the shorter side (preserving flawless pills and circles).
    /// </param>
    public static SKPath CreateSquircle(SKRect rect, float radius, float smoothing = DefaultSmoothing)
    {
        return BuildInto(new SKPath(), rect, radius, smoothing);
    }

    /// <summary>
    /// Creates an Apple continuous rounded rectangle path with per-corner radii.
    /// </summary>
    /// <param name="rect">Target bounding rectangle.</param>
    /// <param name="radius">Per-corner radii in DIPs.</param>
    /// <param name="smoothing">
    /// Corner continuity smoothing factor in [0, 1]. Apple macOS/iOS continuous corners use 0.6.
    /// </param>
    public static SKPath CreateSquircle(SKRect rect, MacCornerRadius radius, float smoothing = DefaultSmoothing)
    {
        return BuildInto(new SKPath(), rect, radius, smoothing);
    }

    /// <summary>
    /// Rewinds <paramref name="destination"/> and builds an Apple continuous rounded rectangle path
    /// directly into it using a uniform corner radius and <see cref="DefaultSmoothing"/> without
    /// allocating a new <see cref="SKPath"/>.
    /// </summary>
    /// <param name="destination">Existing <see cref="SKPath"/> to rewind and populate.</param>
    /// <param name="rect">Target bounding rectangle.</param>
    /// <param name="radius">Uniform corner radius in DIPs.</param>
    /// <returns>The populated <paramref name="destination"/> instance.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <see langword="null"/>.</exception>
    public static SKPath BuildInto(SKPath destination, SKRect rect, float radius)
    {
        return BuildInto(destination, rect, radius, DefaultSmoothing);
    }

    /// <summary>
    /// Rewinds <paramref name="destination"/> and builds an Apple continuous rounded rectangle path
    /// directly into it using a uniform corner radius without allocating a new <see cref="SKPath"/>.
    /// </summary>
    /// <param name="destination">Existing <see cref="SKPath"/> to rewind and populate.</param>
    /// <param name="rect">Target bounding rectangle.</param>
    /// <param name="radius">Uniform corner radius in DIPs.</param>
    /// <param name="smoothing">
    /// Corner continuity smoothing factor in [0, 1]. Apple macOS/iOS continuous corners use 0.6.
    /// </param>
    /// <returns>The populated <paramref name="destination"/> instance.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <see langword="null"/>.</exception>
    public static SKPath BuildInto(SKPath destination, SKRect rect, float radius, float smoothing)
    {
        if (destination is null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        destination.Rewind();

        float width = rect.Width;
        float height = rect.Height;
        if (IsInvalidRect(width, height))
        {
            return destination;
        }

        EmitUniformSquircle(destination, rect, width, height, radius, smoothing);
        return destination;
    }

    /// <summary>
    /// Rewinds <paramref name="destination"/> and builds an Apple continuous rounded rectangle path
    /// directly into it using per-corner radii and <see cref="DefaultSmoothing"/> without
    /// allocating a new <see cref="SKPath"/>.
    /// </summary>
    /// <param name="destination">Existing <see cref="SKPath"/> to rewind and populate.</param>
    /// <param name="rect">Target bounding rectangle.</param>
    /// <param name="radius">Per-corner radii in DIPs.</param>
    /// <returns>The populated <paramref name="destination"/> instance.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <see langword="null"/>.</exception>
    public static SKPath BuildInto(SKPath destination, SKRect rect, MacCornerRadius radius)
    {
        return BuildInto(destination, rect, radius, DefaultSmoothing);
    }

    /// <summary>
    /// Rewinds <paramref name="destination"/> and builds an Apple continuous rounded rectangle path
    /// directly into it using per-corner radii without allocating a new <see cref="SKPath"/>.
    /// </summary>
    /// <param name="destination">Existing <see cref="SKPath"/> to rewind and populate.</param>
    /// <param name="rect">Target bounding rectangle.</param>
    /// <param name="radius">Per-corner radii in DIPs.</param>
    /// <param name="smoothing">
    /// Corner continuity smoothing factor in [0, 1]. Apple macOS/iOS continuous corners use 0.6.
    /// </param>
    /// <returns>The populated <paramref name="destination"/> instance.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <see langword="null"/>.</exception>
    public static SKPath BuildInto(SKPath destination, SKRect rect, MacCornerRadius radius, float smoothing)
    {
        if (destination is null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        destination.Rewind();

        float width = rect.Width;
        float height = rect.Height;
        if (IsInvalidRect(width, height))
        {
            return destination;
        }

        float tl = radius.TopLeft;
        if (tl == radius.TopRight && tl == radius.BottomRight && tl == radius.BottomLeft)
        {
            EmitUniformSquircle(destination, rect, width, height, tl, smoothing);
            return destination;
        }

        EmitPerCornerSquircle(destination, rect, width, height, radius, smoothing);
        return destination;
    }

    /// <summary>
    /// Proportionally normalizes corner radii when opposing corners exceed an edge length
    /// (matches CSS / CoreGraphics / Skia clamping so pills, circles, and narrow tracks stay flawless).
    /// </summary>
    internal static void NormalizeRadii(
        float width,
        float height,
        MacCornerRadius radius,
        out float tl,
        out float tr,
        out float br,
        out float bl)
    {
        float rawTl = radius.TopLeft;
        if (rawTl == radius.TopRight && rawTl == radius.BottomRight && rawTl == radius.BottomLeft)
        {
            if (!(rawTl > 0f))
            {
                tl = 0f;
                tr = 0f;
                br = 0f;
                bl = 0f;
                return;
            }

            float halfMinSide = (width < height ? width : height) * 0.5f;
            float uniform = halfMinSide <= 0f
                ? 0f
                : (rawTl < halfMinSide ? rawTl : halfMinSide);
            tl = uniform;
            tr = uniform;
            br = uniform;
            bl = uniform;
            return;
        }

        NormalizeRadiiNonUniform(width, height, radius, out tl, out tr, out br, out bl);
    }

    private static void NormalizeRadiiNonUniform(
        float width,
        float height,
        MacCornerRadius radius,
        out float tl,
        out float tr,
        out float br,
        out float bl)
    {
        float maxSide = width > height ? width : height;
        tl = SanitizeRadius(radius.TopLeft, maxSide);
        tr = SanitizeRadius(radius.TopRight, maxSide);
        br = SanitizeRadius(radius.BottomRight, maxSide);
        bl = SanitizeRadius(radius.BottomLeft, maxSide);

        float radiusScale = 1f;

        float topSum = tl + tr;
        if (topSum > width && topSum > Epsilon)
        {
            float scale = width / topSum;
            if (scale < radiusScale)
            {
                radiusScale = scale;
            }
        }

        float bottomSum = bl + br;
        if (bottomSum > width && bottomSum > Epsilon)
        {
            float scale = width / bottomSum;
            if (scale < radiusScale)
            {
                radiusScale = scale;
            }
        }

        float leftSum = tl + bl;
        if (leftSum > height && leftSum > Epsilon)
        {
            float scale = height / leftSum;
            if (scale < radiusScale)
            {
                radiusScale = scale;
            }
        }

        float rightSum = tr + br;
        if (rightSum > height && rightSum > Epsilon)
        {
            float scale = height / rightSum;
            if (scale < radiusScale)
            {
                radiusScale = scale;
            }
        }

        if (radiusScale < 1f)
        {
            tl *= radiusScale;
            tr *= radiusScale;
            br *= radiusScale;
            bl *= radiusScale;
        }
    }

    private static void EmitUniformSquircle(
        SKPath destination,
        SKRect rect,
        float width,
        float height,
        float rawRadius,
        float smoothing)
    {
        if (!(rawRadius > Epsilon))
        {
            destination.AddRect(rect);
            return;
        }

        float halfMinSide = (width < height ? width : height) * 0.5f;
        float r = rawRadius < halfMinSide ? rawRadius : halfMinSide;
        if (r <= Epsilon)
        {
            destination.AddRect(rect);
            return;
        }

        float targetSmoothing = SanitizeSmoothing(smoothing);
        float desiredExtension = r * (1f + targetSmoothing);
        float ext;
        float effectiveSmoothing;
        if (desiredExtension <= halfMinSide)
        {
            ext = desiredExtension;
            effectiveSmoothing = targetSmoothing;
        }
        else
        {
            ext = halfMinSide;
            effectiveSmoothing = Clamp01((ext / r) - 1f);
        }

        CornerGeometry corner = BuildCornerGeometry(r, ext, effectiveSmoothing);

        float left = rect.Left;
        float top = rect.Top;
        float right = rect.Right;
        float bottom = rect.Bottom;

        if (corner.Mode == CornerMode.SmoothWithArc)
        {
            float u1 = corner.U1;
            float v1 = corner.V1;
            float uC1 = corner.UC1;
            float uC2 = corner.UC2;
            float a1u = corner.A1U;
            float a1v = corner.A1V;

            float topStartX = left + ext;
            float topEndX = right - ext;
            float rightStartY = top + ext;
            float rightEndY = bottom - ext;
            bool hasHorizontalEdge = Math.Abs(topStartX - topEndX) > Epsilon;
            bool hasVerticalEdge = Math.Abs(rightStartY - rightEndY) > Epsilon;

            destination.MoveTo(topStartX, top);
            if (hasHorizontalEdge)
            {
                destination.LineTo(topEndX, top);
            }

            // Top-Right corner
            destination.CubicTo(right - uC1, top, right - uC2, top, right - u1, top + v1);
            destination.CubicTo(right - a1u, top + a1v, right - a1v, top + a1u, right - v1, top + u1);
            destination.CubicTo(right, top + uC2, right, top + uC1, right, rightStartY);

            if (hasVerticalEdge)
            {
                destination.LineTo(right, rightEndY);
            }

            // Bottom-Right corner
            destination.CubicTo(right, bottom - uC1, right, bottom - uC2, right - v1, bottom - u1);
            destination.CubicTo(right - a1v, bottom - a1u, right - a1u, bottom - a1v, right - u1, bottom - v1);
            destination.CubicTo(right - uC2, bottom, right - uC1, bottom, topEndX, bottom);

            if (hasHorizontalEdge)
            {
                destination.LineTo(topStartX, bottom);
            }

            // Bottom-Left corner
            destination.CubicTo(left + uC1, bottom, left + uC2, bottom, left + u1, bottom - v1);
            destination.CubicTo(left + a1u, bottom - a1v, left + a1v, bottom - a1u, left + v1, bottom - u1);
            destination.CubicTo(left, bottom - uC2, left, bottom - uC1, left, rightEndY);

            if (hasVerticalEdge)
            {
                destination.LineTo(left, rightStartY);
            }

            // Top-Left corner
            destination.CubicTo(left, top + uC1, left, top + uC2, left + v1, top + u1);
            destination.CubicTo(left + a1v, top + a1u, left + a1u, top + a1v, left + u1, top + v1);
            destination.CubicTo(left + uC2, top, left + uC1, top, topStartX, top);

            destination.Close();
            return;
        }

        if (corner.Mode == CornerMode.SmoothNoArc)
        {
            float u1 = corner.U1;
            float v1 = corner.V1;
            float uC1 = corner.UC1;
            float uC2 = corner.UC2;

            float topStartX = left + ext;
            float topEndX = right - ext;
            float rightStartY = top + ext;
            float rightEndY = bottom - ext;
            bool hasHorizontalEdge = Math.Abs(topStartX - topEndX) > Epsilon;
            bool hasVerticalEdge = Math.Abs(rightStartY - rightEndY) > Epsilon;

            destination.MoveTo(topStartX, top);
            if (hasHorizontalEdge)
            {
                destination.LineTo(topEndX, top);
            }

            // Top-Right corner
            destination.CubicTo(right - uC1, top, right - uC2, top, right - u1, top + v1);
            destination.CubicTo(right, top + uC2, right, top + uC1, right, rightStartY);

            if (hasVerticalEdge)
            {
                destination.LineTo(right, rightEndY);
            }

            // Bottom-Right corner
            destination.CubicTo(right, bottom - uC1, right, bottom - uC2, right - v1, bottom - u1);
            destination.CubicTo(right - uC2, bottom, right - uC1, bottom, topEndX, bottom);

            if (hasHorizontalEdge)
            {
                destination.LineTo(topStartX, bottom);
            }

            // Bottom-Left corner
            destination.CubicTo(left + uC1, bottom, left + uC2, bottom, left + u1, bottom - v1);
            destination.CubicTo(left, bottom - uC2, left, bottom - uC1, left, rightEndY);

            if (hasVerticalEdge)
            {
                destination.LineTo(left, rightStartY);
            }

            // Top-Left corner
            destination.CubicTo(left, top + uC1, left, top + uC2, left + v1, top + u1);
            destination.CubicTo(left + uC2, top, left + uC1, top, topStartX, top);

            destination.Close();
            return;
        }

        // Pure circular quarter-arcs (exact pill / circle / zero-smoothing fallback).
        float handle = corner.UC1;
        float topStartCircX = left + ext;
        float topEndCircX = right - ext;
        float rightStartCircY = top + r;
        float rightEndCircY = bottom - ext;
        float bottomStartCircX = right - r;
        float leftStartCircY = bottom - r;
        float leftEndCircY = top + ext;

        destination.MoveTo(topStartCircX, top);
        if (Math.Abs(topStartCircX - topEndCircX) > Epsilon)
        {
            destination.LineTo(topEndCircX, top);
        }

        destination.CubicTo(right - handle, top, right, top + handle, right, rightStartCircY);
        if (Math.Abs(rightStartCircY - rightEndCircY) > Epsilon)
        {
            destination.LineTo(right, rightEndCircY);
        }

        destination.CubicTo(right, bottom - handle, right - handle, bottom, bottomStartCircX, bottom);
        if (Math.Abs(bottomStartCircX - topStartCircX) > Epsilon)
        {
            destination.LineTo(topStartCircX, bottom);
        }

        destination.CubicTo(left + handle, bottom, left, bottom - handle, left, leftStartCircY);
        if (Math.Abs(leftStartCircY - leftEndCircY) > Epsilon)
        {
            destination.LineTo(left, leftEndCircY);
        }

        destination.CubicTo(left, top + handle, left + handle, top, left + r, top);
        destination.Close();
    }

    private static void EmitPerCornerSquircle(
        SKPath destination,
        SKRect rect,
        float width,
        float height,
        MacCornerRadius radius,
        float smoothing)
    {
        NormalizeRadiiNonUniform(width, height, radius, out float tl, out float tr, out float br, out float bl);

        if (tl <= Epsilon && tr <= Epsilon && br <= Epsilon && bl <= Epsilon)
        {
            destination.AddRect(rect);
            return;
        }

        float targetSmoothing = SanitizeSmoothing(smoothing);

        // Compute non-overlapping maximum transition spans along each edge so adjacent squircle
        // easing curves never collide or self-intersect.
        ComputeEdgeBudgets(width, tl, tr, out float topBudgetTl, out float topBudgetTr);
        ComputeEdgeBudgets(height, tr, br, out float rightBudgetTr, out float rightBudgetBr);
        ComputeEdgeBudgets(width, br, bl, out float bottomBudgetBr, out float bottomBudgetBl);
        ComputeEdgeBudgets(height, bl, tl, out float leftBudgetBl, out float leftBudgetTl);

        CornerParams paramTr = ComputeCornerParams(tr, topBudgetTr < rightBudgetTr ? topBudgetTr : rightBudgetTr, targetSmoothing);
        CornerParams paramBr = ComputeCornerParams(br, rightBudgetBr < bottomBudgetBr ? rightBudgetBr : bottomBudgetBr, targetSmoothing);
        CornerParams paramBl = ComputeCornerParams(bl, bottomBudgetBl < leftBudgetBl ? bottomBudgetBl : leftBudgetBl, targetSmoothing);
        CornerParams paramTl = ComputeCornerParams(tl, leftBudgetTl < topBudgetTl ? leftBudgetTl : topBudgetTl, targetSmoothing);

        // Deduplicate identical corner parameters (e.g. top-rounded sheets/tabs, segmented controls).
        CornerGeometry geomTr = BuildCornerGeometry(paramTr.Radius, paramTr.Extension, paramTr.EffectiveSmoothing);
        CornerGeometry geomBr = paramBr.SameAs(paramTr)
            ? geomTr
            : BuildCornerGeometry(paramBr.Radius, paramBr.Extension, paramBr.EffectiveSmoothing);
        CornerGeometry geomBl = paramBl.SameAs(paramBr)
            ? geomBr
            : (paramBl.SameAs(paramTr)
                ? geomTr
                : BuildCornerGeometry(paramBl.Radius, paramBl.Extension, paramBl.EffectiveSmoothing));
        CornerGeometry geomTl = paramTl.SameAs(paramTr)
            ? geomTr
            : (paramTl.SameAs(paramBl)
                ? geomBl
                : (paramTl.SameAs(paramBr)
                    ? geomBr
                    : BuildCornerGeometry(paramTl.Radius, paramTl.Extension, paramTl.EffectiveSmoothing)));

        float left = rect.Left;
        float top = rect.Top;
        float right = rect.Right;
        float bottom = rect.Bottom;

        // Start along the top edge after the top-left corner transition.
        float curX = left + geomTl.Extension;
        float curY = top;
        destination.MoveTo(curX, curY);

        // Top edge -> Top-Right corner
        LineToIfDistinct(destination, ref curX, ref curY, right - geomTr.Extension, top);
        EmitTopRightCorner(destination, in geomTr, right, top, ref curX, ref curY);

        // Right edge -> Bottom-Right corner
        LineToIfDistinct(destination, ref curX, ref curY, right, bottom - geomBr.Extension);
        EmitBottomRightCorner(destination, in geomBr, right, bottom, ref curX, ref curY);

        // Bottom edge -> Bottom-Left corner
        LineToIfDistinct(destination, ref curX, ref curY, left + geomBl.Extension, bottom);
        EmitBottomLeftCorner(destination, in geomBl, left, bottom, ref curX, ref curY);

        // Left edge -> Top-Left corner
        LineToIfDistinct(destination, ref curX, ref curY, left, top + geomTl.Extension);
        EmitTopLeftCorner(destination, in geomTl, left, top);

        destination.Close();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsInvalidRect(float width, float height) =>
        !(width > Epsilon) ||
        !(height > Epsilon) ||
        float.IsPositiveInfinity(width) ||
        float.IsPositiveInfinity(height);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SanitizeRadius(float value, float infinityFallback)
    {
        if (!(value > 0f))
        {
            return 0f;
        }

        return float.IsPositiveInfinity(value) ? infinityFallback : value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SanitizeSmoothing(float smoothing)
    {
        if (smoothing == DefaultSmoothing)
        {
            return DefaultSmoothing;
        }

        if (float.IsNaN(smoothing))
        {
            return DefaultSmoothing;
        }

        return Clamp01(smoothing);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Clamp01(float value)
    {
        if (value <= 0f)
        {
            return 0f;
        }

        if (value >= 1f)
        {
            return 1f;
        }

        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ComputeEdgeBudgets(float edgeLength, float radiusA, float radiusB, out float budgetA, out float budgetB)
    {
        float sum = radiusA + radiusB;
        if (sum <= Epsilon)
        {
            budgetA = 0f;
            budgetB = 0f;
            return;
        }

        if (radiusA <= Epsilon)
        {
            budgetA = 0f;
            budgetB = edgeLength;
            return;
        }

        if (radiusB <= Epsilon)
        {
            budgetA = edgeLength;
            budgetB = 0f;
            return;
        }

        budgetA = edgeLength * (radiusA / sum);
        budgetB = edgeLength - budgetA;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static CornerParams ComputeCornerParams(float radius, float maxExtension, float targetSmoothing)
    {
        if (radius <= Epsilon)
        {
            return default;
        }

        float clampedMax = radius > maxExtension ? radius : maxExtension;
        float desiredExtension = radius * (1f + targetSmoothing);
        if (desiredExtension <= clampedMax)
        {
            return new CornerParams(radius, desiredExtension, targetSmoothing);
        }

        float effectiveSmoothing = Clamp01((clampedMax / radius) - 1f);
        return new CornerParams(radius, clampedMax, effectiveSmoothing);
    }

    private static CornerGeometry BuildCornerGeometry(float radius, float extension, float effectiveSmoothing)
    {
        if (radius <= Epsilon)
        {
            return default;
        }

        if (effectiveSmoothing <= SmoothingThreshold)
        {
            // Pure circular quarter-arc (exact pill / circle / zero-smoothing fallback).
            float handle = radius * OneMinusCircleBezierKappa;
            return new CornerGeometry(CornerMode.Circular, extension, radius, 0f, handle, 0f, 0f, 0f);
        }

        // Exact G2-continuous 3-segment Apple continuous corner:
        //   1. Entry cubic Bezier: zero curvature on incoming straight edge -> curvature 1/r at arc start P1
        //   2. Central circular arc: spans angle theta = pi/2 * (1 - s) from P1 to P2
        //   3. Exit cubic Bezier: symmetric mirror from curvature 1/r at P2 -> zero curvature on outgoing edge
        double rd = radius;
        if (effectiveSmoothing == DefaultSmoothing)
        {
            float u1Def = (float)(rd * DefaultOneMinusSinA);
            float v1Def = (float)(rd * DefaultOneMinusCosA);
            double uQ1Def = u1Def + (rd * DefaultTanHalfACosA);
            double c1OffsetDef = rd * DefaultC1OffsetScale;
            float uC2Def = (float)uQ1Def;
            float uC1Def = (float)Math.Min(extension, uQ1Def + c1OffsetDef);
            float a1uDef = (float)(u1Def - (rd * DefaultArcHandleCosA));
            float a1vDef = (float)(v1Def + (rd * DefaultArcHandleSinA));
            return new CornerGeometry(CornerMode.SmoothWithArc, extension, u1Def, v1Def, uC1Def, uC2Def, a1uDef, a1vDef);
        }

        double alpha = QuarterPi * effectiveSmoothing; // Transition angle per side (0 .. 45 deg)
        double theta = HalfPi - (2.0 * alpha); // Central circular arc angle
#if NET8_0_OR_GREATER
        (double sinA, double cosA) = Math.SinCos(alpha);
#else
        double sinA = Math.Sin(alpha);
        double cosA = Math.Cos(alpha);
#endif
        // Exact half-angle identity: tan(alpha / 2) = sin(alpha) / (1 + cos(alpha))
        // and tan^2(alpha / 2) / sin(alpha) = tan(alpha / 2) / (1 + cos(alpha)).
        double invOnePlusCosA = 1.0 / (1.0 + cosA);
        double tanHalfA = sinA * invOnePlusCosA;

        // Join point P1 on the circle of radius r centered at (r, r) in local (u, v) coordinates.
        float u1 = (float)(rd * (1.0 - sinA));
        float v1 = (float)(rd * (1.0 - cosA));

        // Intersection Q1 of incoming edge line (v = 0) with the circle tangent at P1.
        double uQ1 = u1 + (rd * tanHalfA * cosA);

        // Place C1 on v = 0 at exact analytical distance from Q1 so curvature at P1 equals 1/r
        // while keeping curvature at P0 strictly 0 (P0, C1, C2 all collinear along v = 0).
        double c1Offset = 1.5 * rd * (tanHalfA * invOnePlusCosA);
        float uC2 = (float)uQ1;
        float uC1 = (float)Math.Min(extension, uQ1 + c1Offset);

        if (theta > CentralArcThetaThreshold)
        {
            // Exact subtraction identity: tan(theta / 4) = tan(pi/8 - alpha/2)
            // = (tan(pi/8) - tan(alpha/2)) / (1 + tan(pi/8) * tan(alpha/2)).
            double tanQuarterTheta = (TanPiOver8 - tanHalfA) / (1.0 + (TanPiOver8 * tanHalfA));
            double arcHandle = FourThirds * rd * tanQuarterTheta;
            float a1u = (float)(u1 - (arcHandle * cosA));
            float a1v = (float)(v1 + (arcHandle * sinA));
            return new CornerGeometry(CornerMode.SmoothWithArc, extension, u1, v1, uC1, uC2, a1u, a1v);
        }

        return new CornerGeometry(CornerMode.SmoothNoArc, extension, u1, v1, uC1, uC2, 0f, 0f);
    }

    private static void EmitTopRightCorner(
        SKPath path,
        in CornerGeometry c,
        float right,
        float top,
        ref float curX,
        ref float curY)
    {
        CornerMode mode = c.Mode;
        if (mode == CornerMode.Sharp)
        {
            return;
        }

        if (mode == CornerMode.Circular)
        {
            float endY = top + c.U1;
            path.CubicTo(right - c.UC1, top, right, top + c.UC1, right, endY);
            curX = right;
            curY = endY;
            return;
        }

        path.CubicTo(right - c.UC1, top, right - c.UC2, top, right - c.U1, top + c.V1);
        if (mode == CornerMode.SmoothWithArc)
        {
            path.CubicTo(right - c.A1U, top + c.A1V, right - c.A1V, top + c.A1U, right - c.V1, top + c.U1);
        }

        float smoothEndY = top + c.Extension;
        path.CubicTo(right, top + c.UC2, right, top + c.UC1, right, smoothEndY);
        curX = right;
        curY = smoothEndY;
    }

    private static void EmitBottomRightCorner(
        SKPath path,
        in CornerGeometry c,
        float right,
        float bottom,
        ref float curX,
        ref float curY)
    {
        CornerMode mode = c.Mode;
        if (mode == CornerMode.Sharp)
        {
            return;
        }

        if (mode == CornerMode.Circular)
        {
            float endX = right - c.U1;
            path.CubicTo(right, bottom - c.UC1, right - c.UC1, bottom, endX, bottom);
            curX = endX;
            curY = bottom;
            return;
        }

        path.CubicTo(right, bottom - c.UC1, right, bottom - c.UC2, right - c.V1, bottom - c.U1);
        if (mode == CornerMode.SmoothWithArc)
        {
            path.CubicTo(right - c.A1V, bottom - c.A1U, right - c.A1U, bottom - c.A1V, right - c.U1, bottom - c.V1);
        }

        float smoothEndX = right - c.Extension;
        path.CubicTo(right - c.UC2, bottom, right - c.UC1, bottom, smoothEndX, bottom);
        curX = smoothEndX;
        curY = bottom;
    }

    private static void EmitBottomLeftCorner(
        SKPath path,
        in CornerGeometry c,
        float left,
        float bottom,
        ref float curX,
        ref float curY)
    {
        CornerMode mode = c.Mode;
        if (mode == CornerMode.Sharp)
        {
            return;
        }

        if (mode == CornerMode.Circular)
        {
            float endY = bottom - c.U1;
            path.CubicTo(left + c.UC1, bottom, left, bottom - c.UC1, left, endY);
            curX = left;
            curY = endY;
            return;
        }

        path.CubicTo(left + c.UC1, bottom, left + c.UC2, bottom, left + c.U1, bottom - c.V1);
        if (mode == CornerMode.SmoothWithArc)
        {
            path.CubicTo(left + c.A1U, bottom - c.A1V, left + c.A1V, bottom - c.A1U, left + c.V1, bottom - c.U1);
        }

        float smoothEndY = bottom - c.Extension;
        path.CubicTo(left, bottom - c.UC2, left, bottom - c.UC1, left, smoothEndY);
        curX = left;
        curY = smoothEndY;
    }

    private static void EmitTopLeftCorner(
        SKPath path,
        in CornerGeometry c,
        float left,
        float top)
    {
        CornerMode mode = c.Mode;
        if (mode == CornerMode.Sharp)
        {
            return;
        }

        if (mode == CornerMode.Circular)
        {
            path.CubicTo(left, top + c.UC1, left + c.UC1, top, left + c.U1, top);
            return;
        }

        path.CubicTo(left, top + c.UC1, left, top + c.UC2, left + c.V1, top + c.U1);
        if (mode == CornerMode.SmoothWithArc)
        {
            path.CubicTo(left + c.A1V, top + c.A1U, left + c.A1U, top + c.A1V, left + c.U1, top + c.V1);
        }

        path.CubicTo(left + c.UC2, top, left + c.UC1, top, left + c.Extension, top);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void LineToIfDistinct(SKPath path, ref float curX, ref float curY, float x, float y)
    {
        if (Math.Abs(curX - x) > Epsilon || Math.Abs(curY - y) > Epsilon)
        {
            path.LineTo(x, y);
            curX = x;
            curY = y;
        }
    }

    private enum CornerMode : byte
    {
        Sharp = 0,
        Circular = 1,
        SmoothNoArc = 2,
        SmoothWithArc = 3
    }

    private readonly struct CornerParams
    {
        public CornerParams(float radius, float extension, float effectiveSmoothing)
        {
            Radius = radius;
            Extension = extension;
            EffectiveSmoothing = effectiveSmoothing;
        }

        public float Radius { get; }
        public float Extension { get; }
        public float EffectiveSmoothing { get; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool SameAs(CornerParams other) =>
            Radius == other.Radius &&
            Extension == other.Extension &&
            EffectiveSmoothing == other.EffectiveSmoothing;
    }

    private readonly struct CornerGeometry
    {
        public CornerGeometry(
            CornerMode mode,
            float extension,
            float u1,
            float v1,
            float uC1,
            float uC2,
            float a1u,
            float a1v)
        {
            Mode = mode;
            Extension = extension;
            U1 = u1;
            V1 = v1;
            UC1 = uC1;
            UC2 = uC2;
            A1U = a1u;
            A1V = a1v;
        }

        public CornerMode Mode { get; }
        public float Extension { get; }

        // In Circular mode: U1 holds Radius and UC1 holds the quarter-circle Bezier handle offset.
        // In Smooth modes: P1 = (U1, V1), P2 = (V1, U1), A1 = (A1U, A1V), A2 = (A1V, A1U).
        public float U1 { get; }
        public float V1 { get; }
        public float UC1 { get; }
        public float UC2 { get; }
        public float A1U { get; }
        public float A1V { get; }
    }
}
