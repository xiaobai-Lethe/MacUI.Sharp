using MacUI.Sharp.Compatibility;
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
    private const float Epsilon = 0.0005f;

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
        float clampedRadius = float.IsNaN(radius) ? 0f : Math.Max(0f, radius);
        return CreateSquircle(rect, new MacCornerRadius(clampedRadius), smoothing);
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
        var path = new SKPath();

        float width = rect.Width;
        float height = rect.Height;
        if (width <= Epsilon ||
            height <= Epsilon ||
            float.IsNaN(width) ||
            float.IsNaN(height) ||
            float.IsInfinity(width) ||
            float.IsInfinity(height))
        {
            return path;
        }

        NormalizeRadii(width, height, radius, out float tl, out float tr, out float br, out float bl);

        if (tl <= Epsilon && tr <= Epsilon && br <= Epsilon && bl <= Epsilon)
        {
            path.AddRect(rect);
            return path;
        }

        float targetSmoothing = float.IsNaN(smoothing)
            ? DefaultSmoothing
            : MathHelper.Clamp(smoothing, 0f, 1f);

        // Compute non-overlapping maximum transition spans along each edge so adjacent squircle
        // easing curves never collide or self-intersect.
        ComputeEdgeBudgets(width, tl, tr, out float topBudgetTl, out float topBudgetTr);
        ComputeEdgeBudgets(height, tr, br, out float rightBudgetTr, out float rightBudgetBr);
        ComputeEdgeBudgets(width, br, bl, out float bottomBudgetBr, out float bottomBudgetBl);
        ComputeEdgeBudgets(height, bl, tl, out float leftBudgetBl, out float leftBudgetTl);

        CornerParams cornerTr = ComputeCorner(tr, Math.Min(topBudgetTr, rightBudgetTr), targetSmoothing);
        CornerParams cornerBr = ComputeCorner(br, Math.Min(rightBudgetBr, bottomBudgetBr), targetSmoothing);
        CornerParams cornerBl = ComputeCorner(bl, Math.Min(bottomBudgetBl, leftBudgetBl), targetSmoothing);
        CornerParams cornerTl = ComputeCorner(tl, Math.Min(leftBudgetTl, topBudgetTl), targetSmoothing);

        float left = rect.Left;
        float top = rect.Top;
        float right = rect.Right;
        float bottom = rect.Bottom;

        // Start along the top edge after the top-left corner transition.
        path.MoveTo(left + cornerTl.Extension, top);

        // Top edge -> Top-Right corner
        LineToIfDistinct(path, right - cornerTr.Extension, top);
        EmitCorner(
            path,
            cornerTr,
            vertexX: right,
            vertexY: top,
            e1X: -1f,
            e1Y: 0f,
            e2X: 0f,
            e2Y: 1f);

        // Right edge -> Bottom-Right corner
        LineToIfDistinct(path, right, bottom - cornerBr.Extension);
        EmitCorner(
            path,
            cornerBr,
            vertexX: right,
            vertexY: bottom,
            e1X: 0f,
            e1Y: -1f,
            e2X: -1f,
            e2Y: 0f);

        // Bottom edge -> Bottom-Left corner
        LineToIfDistinct(path, left + cornerBl.Extension, bottom);
        EmitCorner(
            path,
            cornerBl,
            vertexX: left,
            vertexY: bottom,
            e1X: 1f,
            e1Y: 0f,
            e2X: 0f,
            e2Y: -1f);

        // Left edge -> Top-Left corner
        LineToIfDistinct(path, left, top + cornerTl.Extension);
        EmitCorner(
            path,
            cornerTl,
            vertexX: left,
            vertexY: top,
            e1X: 0f,
            e1Y: 1f,
            e2X: 1f,
            e2Y: 0f);

        path.Close();
        return path;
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
        float maxSide = Math.Max(width, height);
        tl = SanitizeRadius(radius.TopLeft, maxSide);
        tr = SanitizeRadius(radius.TopRight, maxSide);
        br = SanitizeRadius(radius.BottomRight, maxSide);
        bl = SanitizeRadius(radius.BottomLeft, maxSide);

        float radiusScale = 1f;
        if (tl + tr > width && tl + tr > Epsilon)
        {
            radiusScale = Math.Min(radiusScale, width / (tl + tr));
        }

        if (bl + br > width && bl + br > Epsilon)
        {
            radiusScale = Math.Min(radiusScale, width / (bl + br));
        }

        if (tl + bl > height && tl + bl > Epsilon)
        {
            radiusScale = Math.Min(radiusScale, height / (tl + bl));
        }

        if (tr + br > height && tr + br > Epsilon)
        {
            radiusScale = Math.Min(radiusScale, height / (tr + br));
        }

        tl *= radiusScale;
        tr *= radiusScale;
        br *= radiusScale;
        bl *= radiusScale;
    }

    private static float SanitizeRadius(float value, float infinityFallback)
    {
        if (float.IsNaN(value) || value <= 0f)
        {
            return 0f;
        }

        if (float.IsPositiveInfinity(value))
        {
            return infinityFallback;
        }

        return value;
    }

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

    private static CornerParams ComputeCorner(float radius, float maxExtension, float targetSmoothing)
    {
        if (radius <= Epsilon)
        {
            return new CornerParams(0f, 0f, 0f);
        }

        float clampedMax = Math.Max(radius, maxExtension);
        float extension = Math.Min(radius * (1f + targetSmoothing), clampedMax);
        float effectiveSmoothing = MathHelper.Clamp((extension / radius) - 1f, 0f, 1f);
        return new CornerParams(radius, extension, effectiveSmoothing);
    }

    private static void EmitCorner(
        SKPath path,
        CornerParams corner,
        float vertexX,
        float vertexY,
        float e1X,
        float e1Y,
        float e2X,
        float e2Y)
    {
        float r = corner.Radius;
        if (r <= Epsilon)
        {
            return;
        }

        // Local corner coordinate frame:
        //   P(u, v) = Vertex + u * e1 + v * e2
        // where e1 points backward along the incoming edge and e2 points forward along the outgoing edge.
        // Incoming straight edge meets the corner at (extension, 0); outgoing edge leaves at (0, extension).
        float s = corner.EffectiveSmoothing;
        if (s <= 0.001f)
        {
            // Pure circular quarter-arc (exact pill / circle / zero-smoothing fallback).
            float handle = r * (1f - CircleBezierKappa);
            Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, handle, 0f, out float c1x, out float c1y);
            Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, 0f, handle, out float c2x, out float c2y);
            Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, 0f, r, out float ex, out float ey);
            path.CubicTo(c1x, c1y, c2x, c2y, ex, ey);
            return;
        }

        // Exact G2-continuous 3-segment Apple continuous corner:
        //   1. Entry cubic Bezier: zero curvature on incoming straight edge -> curvature 1/r at arc start P1
        //   2. Central circular arc: spans angle theta = pi/2 * (1 - s) from P1 to P2
        //   3. Exit cubic Bezier: symmetric mirror from curvature 1/r at P2 -> zero curvature on outgoing edge
        double alpha = (Math.PI * 0.25) * s; // Transition angle per side (0 .. 45 deg)
        double theta = (Math.PI * 0.5) - (2.0 * alpha); // Central circular arc angle
        double sinA = Math.Sin(alpha);
        double cosA = Math.Cos(alpha);
        double tanHalfA = Math.Tan(alpha * 0.5);

        // Join point P1 on the circle of radius r centered at (r, r) in local (u, v) coordinates
        float u1 = (float)(r * (1.0 - sinA));
        float v1 = (float)(r * (1.0 - cosA));

        // Intersection Q1 of incoming edge line (v = 0) with the circle tangent at P1
        double tangentDist = r * tanHalfA;
        double uQ1 = u1 + tangentDist * cosA;

        // Place C1 on v = 0 at exact analytical distance from Q1 so curvature at P1 equals 1/r
        // while keeping curvature at P0 strictly 0 (P0, C1, C2 all collinear along v = 0).
        double c1Offset = 1.5 * r * (tanHalfA * tanHalfA) / sinA;
        float uC2 = (float)uQ1;
        float uC1 = (float)Math.Min(corner.Extension, uQ1 + c1Offset);

        // Segment 1: Entry G2 transition curve P0(extension, 0) -> P1(u1, v1)
        Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, uC1, 0f, out float s1c1x, out float s1c1y);
        Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, uC2, 0f, out float s1c2x, out float s1c2y);
        Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, u1, v1, out float p1x, out float p1y);
        path.CubicTo(s1c1x, s1c1y, s1c2x, s1c2y, p1x, p1y);

        // Segment 2: Central circular arc P1(u1, v1) -> P2(v1, u1)
        float u2 = v1;
        float v2 = u1;
        if (theta > 0.001)
        {
            double arcHandle = (4.0 / 3.0) * r * Math.Tan(theta * 0.25);
            float a1u = (float)(u1 - arcHandle * cosA);
            float a1v = (float)(v1 + arcHandle * sinA);
            float a2u = (float)(u2 + arcHandle * sinA);
            float a2v = (float)(v2 - arcHandle * cosA);

            Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, a1u, a1v, out float s2c1x, out float s2c1y);
            Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, a2u, a2v, out float s2c2x, out float s2c2y);
            Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, u2, v2, out float p2x, out float p2y);
            path.CubicTo(s2c1x, s2c1y, s2c2x, s2c2y, p2x, p2y);
        }

        // Segment 3: Exit G2 transition curve P2(u2, v2) -> P3(0, extension)
        Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, 0f, uC2, out float s3c1x, out float s3c1y);
        Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, 0f, uC1, out float s3c2x, out float s3c2y);
        Map(vertexX, vertexY, e1X, e1Y, e2X, e2Y, 0f, corner.Extension, out float p3x, out float p3y);
        path.CubicTo(s3c1x, s3c1y, s3c2x, s3c2y, p3x, p3y);
    }

    private static void Map(
        float vx,
        float vy,
        float e1x,
        float e1y,
        float e2x,
        float e2y,
        float u,
        float v,
        out float x,
        out float y)
    {
        x = vx + (u * e1x) + (v * e2x);
        y = vy + (u * e1y) + (v * e2y);
    }

    private static void LineToIfDistinct(SKPath path, float x, float y)
    {
        SKPoint last = path.LastPoint;
        if (Math.Abs(last.X - x) > Epsilon || Math.Abs(last.Y - y) > Epsilon)
        {
            path.LineTo(x, y);
        }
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
    }
}
