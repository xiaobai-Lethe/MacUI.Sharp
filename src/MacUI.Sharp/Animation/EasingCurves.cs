using MacUI.Sharp.Compatibility;

namespace MacUI.Sharp.Animation;

/// <summary>
/// Standard Apple CoreAnimation and fluid UI easing curve types.
/// </summary>
public enum MacEasingType
{
    Linear = 0,
    EaseOutCubic = 1,
    EaseInOutCubic = 2,
    AppleDefault = 3,
    AntdEase = 4,
    AntdBall = 5,
    AntdResilience = 6
}

/// <summary>
/// Analytical and cubic-Bezier easing curve evaluators and inverse-progress solvers
/// for interruptible animations across .NET Framework 4.8 and .NET 8-11.
/// </summary>
public static class EasingCurves
{
    /// <summary>
    /// Evaluates the specified easing curve at normalized time <paramref name="t"/> in [0, 1].
    /// </summary>
    public static double Evaluate(double t, MacEasingType type)
    {
        double clamped = MathHelper.Clamp(t, 0.0, 1.0);

        return type switch
        {
            MacEasingType.Linear => clamped,
            MacEasingType.EaseOutCubic => EvaluateEaseOutCubic(clamped),
            MacEasingType.EaseInOutCubic => EvaluateEaseInOutCubic(clamped),
            MacEasingType.AppleDefault => CubicBezier(clamped, 0.25, 0.1, 0.25, 1.0),
            MacEasingType.AntdEase => Math.Sqrt(clamped),
            MacEasingType.AntdBall => Math.Sqrt(Math.Max(0.0, 1.0 - (clamped - 1.0) * (clamped - 1.0))),
            MacEasingType.AntdResilience => (-10.0 / 6.0) * clamped * (clamped - 1.6),
            _ => clamped
        };
    }

    /// <summary>
    /// Computes the normalized time progress corresponding to a given animated output <paramref name="value"/>,
    /// allowing mid-flight animation reversals without visual jumps.
    /// </summary>
    public static double ReverseProgress(double value, MacEasingType type, bool isReverse = false)
    {
        double v = isReverse ? 1.0 - value : value;

        switch (type)
        {
            case MacEasingType.Linear:
                return MathHelper.Clamp(v, 0.0, 1.0);

            case MacEasingType.EaseOutCubic:
            {
                double clamped = MathHelper.Clamp(v, 0.0, 1.0);
                return 1.0 - MathHelper.Cbrt(1.0 - clamped);
            }

            case MacEasingType.EaseInOutCubic:
            {
                double clamped = MathHelper.Clamp(v, 0.0, 1.0);
                return clamped <= 0.5
                    ? MathHelper.Cbrt(clamped / 4.0)
                    : 1.0 - MathHelper.Cbrt((1.0 - clamped) / 4.0);
            }

            case MacEasingType.AppleDefault:
                return InvertMonotonic(MathHelper.Clamp(v, 0.0, 1.0), MacEasingType.AppleDefault);

            case MacEasingType.AntdEase:
            {
                double clamped = MathHelper.Clamp(v, 0.0, 1.0);
                return clamped * clamped;
            }

            case MacEasingType.AntdBall:
            {
                double clamped = MathHelper.Clamp(v, 0.0, 1.0);
                return 1.0 - Math.Sqrt(Math.Max(0.0, 1.0 - clamped * clamped));
            }

            case MacEasingType.AntdResilience:
            {
                // y = -10/6 * x * (x - 1.6) => 10x^2 - 16x + 6y = 0
                // Rising branch reaches its apex at x = 0.8 (y = 16/15 ≈ 1.0667).
                if (v <= 0.0)
                    return 0.0;
                double discriminant = 256.0 - 240.0 * v;
                if (discriminant <= 0.0)
                    return 0.8;
                double root = (16.0 - Math.Sqrt(discriminant)) / 20.0;
                return MathHelper.Clamp(root, 0.0, 0.8);
            }

            default:
                return MathHelper.Clamp(v, 0.0, 1.0);
        }
    }

    /// <summary>
    /// Evaluates a standard CSS / CoreAnimation parametric cubic-Bezier timing function
    /// with control points (0, 0), (<paramref name="x1"/>, <paramref name="y1"/>),
    /// (<paramref name="x2"/>, <paramref name="y2"/>), (1, 1).
    /// </summary>
    public static double CubicBezier(double t, double x1, double y1, double x2, double y2)
    {
        if (t <= 0.0)
            return 0.0;
        if (t >= 1.0)
            return 1.0;

        double cx = 3.0 * x1;
        double bx = 3.0 * (x2 - x1) - cx;
        double ax = 1.0 - cx - bx;

        double cy = 3.0 * y1;
        double by = 3.0 * (y2 - y1) - cy;
        double ay = 1.0 - cy - by;

        // Solve Bx(u) = t using Newton-Raphson with bisection fallback
        double u = t;
        double lo = 0.0;
        double hi = 1.0;

        for (int i = 0; i < 8; i++)
        {
            double x = ((ax * u + bx) * u + cx) * u;
            double error = x - t;
            if (Math.Abs(error) < 1e-7)
                return ((ay * u + by) * u + cy) * u;

            if (error < 0.0)
                lo = u;
            else
                hi = u;

            double derivative = (3.0 * ax * u + 2.0 * bx) * u + cx;
            if (Math.Abs(derivative) < 1e-6)
                break;

            double next = u - error / derivative;
            if (next <= lo || next >= hi)
                u = 0.5 * (lo + hi);
            else
                u = next;
        }

        // Refine with bisection if Newton did not reach tolerance
        for (int i = 0; i < 24; i++)
        {
            double x = ((ax * u + bx) * u + cx) * u;
            double error = x - t;
            if (Math.Abs(error) < 1e-7)
                break;

            if (error < 0.0)
                lo = u;
            else
                hi = u;

            u = 0.5 * (lo + hi);
        }

        return ((ay * u + by) * u + cy) * u;
    }

    private static double EvaluateEaseOutCubic(double t)
    {
        double u = 1.0 - t;
        return 1.0 - u * u * u;
    }

    private static double EvaluateEaseInOutCubic(double t) =>
        t < 0.5
            ? 4.0 * t * t * t
            : 1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) / 2.0;

    private static double InvertMonotonic(double targetY, MacEasingType type)
    {
        if (targetY <= 0.0)
            return 0.0;
        if (targetY >= 1.0)
            return 1.0;

        double lo = 0.0;
        double hi = 1.0;
        for (int i = 0; i < 32; i++)
        {
            double mid = 0.5 * (lo + hi);
            double y = Evaluate(mid, type);
            if (y < targetY)
                lo = mid;
            else
                hi = mid;
        }

        return 0.5 * (lo + hi);
    }
}
