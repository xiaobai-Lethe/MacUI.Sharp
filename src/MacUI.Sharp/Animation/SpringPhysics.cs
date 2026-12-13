namespace MacUI.Sharp.Animation;

/// <summary>
/// Physical damped harmonic oscillator parameters modeled after Apple SwiftUI / CoreAnimation springs.
/// </summary>
public readonly record struct SpringParameters(double Stiffness, double Damping, double Mass = 1.0)
{
    /// <summary>
    /// Undamped angular frequency sqrt(k / m) in rad/s.
    /// </summary>
    public double NaturalFrequency => Math.Sqrt(Math.Max(0.0001, Stiffness) / Math.Max(0.0001, Mass));

    /// <summary>
    /// Damping ratio zeta = c / (2 * sqrt(k * m)). &lt; 1 underdamped (bouncy), 1 critically damped, &gt; 1 overdamped.
    /// </summary>
    public double DampingRatio =>
        Math.Max(0.0, Damping) / (2.0 * Math.Sqrt(Math.Max(0.0001, Stiffness) * Math.Max(0.0001, Mass)));

    /// <summary>
    /// Creates spring parameters from Apple's response duration (seconds) and damping fraction.
    /// </summary>
    public static SpringParameters FromResponse(double responseSeconds, double dampingRatio, double mass = 1.0)
    {
        double response = Math.Max(0.01, responseSeconds);
        double safeMass = Math.Max(0.0001, mass);
        double safeRatio = Math.Max(0.0, dampingRatio);

        double omega = (2.0 * Math.PI) / response;
        double stiffness = omega * omega * safeMass;
        double damping = 2.0 * safeRatio * omega * safeMass;
        return new SpringParameters(stiffness, damping, safeMass);
    }
}

/// <summary>
/// Curated Apple macOS spring presets for tactile controls, toggles, sheets, and popovers.
/// </summary>
public static class MacSprings
{
    /// <summary>
    /// Crisp, responsive spring for buttons, switches, and segmented controls.
    /// </summary>
    public static SpringParameters Snappy => new(Stiffness: 420.0, Damping: 32.0, Mass: 1.0);

    /// <summary>
    /// Critically damped smooth spring with zero overshoot for panels and hover transitions.
    /// </summary>
    public static SpringParameters Smooth => new(Stiffness: 260.0, Damping: 32.0, Mass: 1.0);

    /// <summary>
    /// Playful underdamped spring with subtle elastic overshoot for popovers and dock feedback.
    /// </summary>
    public static SpringParameters Bouncy => new(Stiffness: 320.0, Damping: 18.0, Mass: 1.0);

    /// <summary>
    /// Calm, dignified spring for modal sheets, drawers, and layout reflows.
    /// </summary>
    public static SpringParameters Gentle => new(Stiffness: 140.0, Damping: 22.0, Mass: 1.0);
}

/// <summary>
/// Real-time 1D spring physics integrator using sub-stepped 4th-order Runge-Kutta (RK4)
/// for unconditional numerical stability even across large frame deltas.
/// </summary>
public sealed class SpringAnimation
{
    private const double MaxSubStepSeconds = 1.0 / 240.0;
    private const double MaxTotalDeltaSeconds = 10.0;

    public SpringParameters Parameters { get; set; }

    public double Value { get; private set; }
    public double Target { get; private set; }
    public double Velocity { get; private set; }

    public double RestDisplacementThreshold { get; init; } = 0.0005;
    public double RestVelocityThreshold { get; init; } = 0.0005;

    public bool IsSettled =>
        Math.Abs(Target - Value) <= RestDisplacementThreshold &&
        Math.Abs(Velocity) <= RestVelocityThreshold;

    public SpringAnimation(SpringParameters parameters, double initialValue = 0.0)
    {
        Parameters = parameters;
        Value = initialValue;
        Target = initialValue;
        Velocity = 0.0;
    }

    public SpringAnimation(double initialValue = 0.0)
        : this(MacSprings.Smooth, initialValue)
    {
    }

    /// <summary>
    /// Sets a new target position while preserving current velocity for interruptible Apple-style motion.
    /// </summary>
    public void SetTarget(double target)
    {
        Target = target;
    }

    /// <summary>
    /// Sets a new target position along with an explicit initial velocity (e.g., from gesture release).
    /// </summary>
    public void SetTarget(double target, double initialVelocity)
    {
        Target = target;
        Velocity = initialVelocity;
    }

    /// <summary>
    /// Immediately jumps to <paramref name="value"/> and zeros velocity.
    /// </summary>
    public void SnapTo(double value)
    {
        Value = value;
        Target = value;
        Velocity = 0.0;
    }

    /// <summary>
    /// Advances the spring simulation by <paramref name="deltaTimeSeconds"/>.
    /// Returns <see langword="true"/> while still animating, or <see langword="false"/> once settled at <see cref="Target"/>.
    /// </summary>
    public bool Step(double deltaTimeSeconds)
    {
        if (double.IsNaN(deltaTimeSeconds) || double.IsInfinity(deltaTimeSeconds) || deltaTimeSeconds <= 0.0)
            return !IsSettled;

        if (IsSettled)
        {
            Value = Target;
            Velocity = 0.0;
            return false;
        }

        double k = Math.Max(0.0001, Parameters.Stiffness);
        double c = Math.Max(0.0, Parameters.Damping);
        double m = Math.Max(0.0001, Parameters.Mass);

        double remaining = Math.Min(deltaTimeSeconds, MaxTotalDeltaSeconds);
        int subSteps = Math.Max(1, (int)Math.Ceiling(remaining / MaxSubStepSeconds));
        double h = remaining / subSteps;

        double x = Value;
        double v = Velocity;
        double target = Target;

        for (int i = 0; i < subSteps; i++)
        {
            // 4th-order Runge-Kutta integration for x' = v, v' = (-k * (x - target) - c * v) / m
            double dx1 = v;
            double dv1 = (-k * (x - target) - c * v) / m;

            double x2 = x + 0.5 * h * dx1;
            double v2 = v + 0.5 * h * dv1;
            double dx2 = v2;
            double dv2 = (-k * (x2 - target) - c * v2) / m;

            double x3 = x + 0.5 * h * dx2;
            double v3 = v + 0.5 * h * dv2;
            double dx3 = v3;
            double dv3 = (-k * (x3 - target) - c * v3) / m;

            double x4 = x + h * dx3;
            double v4 = v + h * dv3;
            double dx4 = v4;
            double dv4 = (-k * (x4 - target) - c * v4) / m;

            x += (h / 6.0) * (dx1 + 2.0 * dx2 + 2.0 * dx3 + dx4);
            v += (h / 6.0) * (dv1 + 2.0 * dv2 + 2.0 * dv3 + dv4);

            if (Math.Abs(target - x) <= RestDisplacementThreshold &&
                Math.Abs(v) <= RestVelocityThreshold)
            {
                Value = target;
                Velocity = 0.0;
                return false;
            }
        }

        Value = x;
        Velocity = v;

        if (IsSettled)
        {
            Value = Target;
            Velocity = 0.0;
            return false;
        }

        return true;
    }
}
