using System.Collections;
#if NET8_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Animation;

/// <summary>
/// Represents a single immutable keyframe stop along a normalized animation timeline (<c>[0..1]</c>).
/// When used inside <see cref="MacPropertyAnimation{T}.KeyFrames"/>, <see cref="Easing"/> controls the
/// easing curve entering this keyframe from the preceding keyframe (falling back to the animation's
/// default easing or linear interpolation when <see langword="null"/>).
/// </summary>
/// <typeparam name="T">Value type interpolated across keyframes.</typeparam>
/// <param name="Progress">Normalized timeline position along the animation cycle, clamped to <c>[0..1]</c>.</param>
/// <param name="Value">Target value reached at <paramref name="Progress"/>.</param>
/// <param name="Easing">
/// Optional easing curve applied to the segment entering this keyframe, or <see langword="null"/> to fall back
/// to the owning animation's easing or linear interpolation.
/// </param>
public readonly record struct MacKeyFrame<T>(double Progress, T Value, Func<double, double>? Easing = null)
{
    private readonly double _progress = ClampProgress(Progress);

    /// <summary>
    /// Normalized timeline position clamped to <c>[0..1]</c>.
    /// </summary>
    public double Progress
    {
        get => _progress;
        init => _progress = ClampProgress(value);
    }

    /// <summary>
    /// Initializes a new <see cref="MacKeyFrame{T}"/> using a built-in <see cref="MacEasingType"/> curve.
    /// </summary>
    /// <param name="progress">Normalized timeline position along the animation cycle, clamped to <c>[0..1]</c>.</param>
    /// <param name="value">Target value reached at <paramref name="progress"/>.</param>
    /// <param name="easing">Built-in <see cref="MacEasingType"/> curve applied to the segment entering this keyframe.</param>
    public MacKeyFrame(double progress, T value, MacEasingType easing)
        : this(progress, value, MacEasingDelegates.Get(easing))
    {
    }

    private static double ClampProgress(double progress)
    {
        if (double.IsNaN(progress) || double.IsNegativeInfinity(progress))
            return 0.0;
        if (double.IsPositiveInfinity(progress))
            return 1.0;
        return MathHelper.Clamp(progress, 0.0, 1.0);
    }
}

/// <summary>
/// Common contract for frame-stepped declarative animations composable inside a <see cref="MacStoryboard"/>.
/// </summary>
public interface IMacAnimation
{
    /// <summary>
    /// Duration of a single cycle in seconds. Values <c>&lt;= 0</c> snap immediately to the final value.
    /// </summary>
    double DurationSeconds { get; }

    /// <summary>
    /// Initial delay in seconds before the animation begins advancing.
    /// </summary>
    double DelaySeconds { get; }

    /// <summary>
    /// Gets a value indicating whether the animation has reached its final completed state.
    /// </summary>
    bool IsCompleted { get; }

    /// <summary>
    /// Resets playback progress and completion state so the animation can be replayed from the beginning.
    /// </summary>
    void Reset();

    /// <summary>
    /// Advances the animation by <paramref name="deltaSeconds"/>.
    /// Returns <see langword="true"/> while still running, or <see langword="false"/> once completed.
    /// </summary>
    /// <param name="deltaSeconds">Elapsed frame time in seconds to advance the animation by.</param>
    /// <param name="reduceMotion">When <see langword="true"/>, snaps immediately to the final value without motion.</param>
    /// <returns><see langword="true"/> while the animation remains active; <see langword="false"/> once completed.</returns>
    bool Step(double deltaSeconds, bool reduceMotion = false);

    /// <summary>
    /// Immediately jumps to the animation's final value, applies it, and marks <see cref="IsCompleted"/> as <see langword="true"/>.
    /// </summary>
    void CompleteImmediately();
}

/// <summary>
/// Internal extension allowing <see cref="MacStoryboard"/> in <see cref="MacStoryboardMode.Sequential"/> mode
/// to carry over exact leftover frame time from one completed animation into the next.
/// </summary>
internal interface IMacOverflowAnimation
{
    bool StepWithOverflow(double deltaSeconds, bool reduceMotion, out double unusedDeltaSeconds);
}

/// <summary>
/// Cached zero-allocation delegates for built-in <see cref="MacEasingType"/> curves.
/// </summary>
internal static class MacEasingDelegates
{
    private static readonly Func<double, double> Linear = static t => EasingCurves.Evaluate(t, MacEasingType.Linear);
    private static readonly Func<double, double> EaseOutCubic = static t => EasingCurves.Evaluate(t, MacEasingType.EaseOutCubic);
    private static readonly Func<double, double> EaseInOutCubic = static t => EasingCurves.Evaluate(t, MacEasingType.EaseInOutCubic);
    private static readonly Func<double, double> AppleDefault = static t => EasingCurves.Evaluate(t, MacEasingType.AppleDefault);
    private static readonly Func<double, double> AntdEase = static t => EasingCurves.Evaluate(t, MacEasingType.AntdEase);
    private static readonly Func<double, double> AntdBall = static t => EasingCurves.Evaluate(t, MacEasingType.AntdBall);
    private static readonly Func<double, double> AntdResilience = static t => EasingCurves.Evaluate(t, MacEasingType.AntdResilience);

    public static Func<double, double> Get(MacEasingType type) => type switch
    {
        MacEasingType.Linear => Linear,
        MacEasingType.EaseOutCubic => EaseOutCubic,
        MacEasingType.EaseInOutCubic => EaseInOutCubic,
        MacEasingType.AppleDefault => AppleDefault,
        MacEasingType.AntdEase => AntdEase,
        MacEasingType.AntdBall => AntdBall,
        MacEasingType.AntdResilience => AntdResilience,
        _ => Linear
    };
}

/// <summary>
/// Zero-reflection, NativeAOT-safe built-in interpolators for scalar and MacUI visual primitive types.
/// Scalar and geometry interpolators preserve overshoot values from elastic/spring easing curves while
/// guarding against <see cref="double.NaN"/> and infinite inputs.
/// </summary>
public static class MacInterpolators
{
    private static readonly Func<float, float, double, float> FloatDelegate = Float;
    private static readonly Func<double, double, double, double> DoubleDelegate = Double;
    private static readonly Func<int, int, double, int> Int32Delegate = Int32;
    private static readonly Func<MacColor, MacColor, double, MacColor> ColorDelegate = Color;
    private static readonly Func<MacPoint, MacPoint, double, MacPoint> PointDelegate = Point;
    private static readonly Func<MacSize, MacSize, double, MacSize> SizeDelegate = Size;
    private static readonly Func<MacRect, MacRect, double, MacRect> RectDelegate = Rect;
    private static readonly Func<MacThickness, MacThickness, double, MacThickness> ThicknessDelegate = Thickness;
    private static readonly Func<MacTransform2D, MacTransform2D, double, MacTransform2D> Transform2DDelegate = Transform2D;

    /// <summary>
    /// Linearly interpolates between <paramref name="from"/> and <paramref name="to"/> at <paramref name="t"/>.
    /// </summary>
    /// <param name="from">Start value at <c>t = 0</c>.</param>
    /// <param name="to">Target value at <c>t = 1</c>.</param>
    /// <param name="t">Interpolation progress (overshoot values outside <c>[0..1]</c> are preserved).</param>
    /// <returns>The interpolated single-precision value.</returns>
    public static float Float(float from, float to, double t)
    {
        if (double.IsNaN(t) || double.IsNegativeInfinity(t) || t == 0.0)
            return from;
        if (double.IsPositiveInfinity(t) || t == 1.0)
            return to;
        return (float)(from + ((double)to - from) * t);
    }

    /// <summary>
    /// Linearly interpolates between <paramref name="from"/> and <paramref name="to"/> at <paramref name="t"/>.
    /// </summary>
    /// <param name="from">Start value at <c>t = 0</c>.</param>
    /// <param name="to">Target value at <c>t = 1</c>.</param>
    /// <param name="t">Interpolation progress (overshoot values outside <c>[0..1]</c> are preserved).</param>
    /// <returns>The interpolated double-precision value.</returns>
    public static double Double(double from, double to, double t)
    {
        if (double.IsNaN(t) || double.IsNegativeInfinity(t) || t == 0.0)
            return from;
        if (double.IsPositiveInfinity(t) || t == 1.0)
            return to;
        return from + (to - from) * t;
    }

    /// <summary>
    /// Linearly interpolates between <paramref name="from"/> and <paramref name="to"/> at <paramref name="t"/>,
    /// rounding to the nearest 32-bit signed integer without overflow.
    /// </summary>
    /// <param name="from">Start integer value at <c>t = 0</c>.</param>
    /// <param name="to">Target integer value at <c>t = 1</c>.</param>
    /// <param name="t">Interpolation progress (clamped to the <see cref="int"/> range on overshoot).</param>
    /// <returns>The interpolated and rounded 32-bit signed integer.</returns>
    public static int Int32(int from, int to, double t)
    {
        if (double.IsNaN(t) || double.IsNegativeInfinity(t) || t == 0.0)
            return from;
        if (double.IsPositiveInfinity(t) || t == 1.0)
            return to;

        double interpolated = from + ((double)to - from) * t;
        double clamped = MathHelper.Clamp(interpolated, int.MinValue, int.MaxValue);
        return (int)Math.Round(clamped);
    }

    /// <summary>
    /// Interpolates between two <see cref="MacColor"/> values via <see cref="MacColor.Lerp"/>.
    /// </summary>
    /// <param name="from">Start color at <c>t = 0</c>.</param>
    /// <param name="to">Target color at <c>t = 1</c>.</param>
    /// <param name="t">Interpolation progress.</param>
    /// <returns>The interpolated <see cref="MacColor"/>.</returns>
    public static MacColor Color(MacColor from, MacColor to, double t)
    {
        if (double.IsNaN(t) || double.IsNegativeInfinity(t))
            return from;
        if (double.IsPositiveInfinity(t))
            return to;
        return MacColor.Lerp(from, to, t);
    }

    /// <summary>
    /// Component-wise linear interpolation between two <see cref="MacPoint"/> values.
    /// </summary>
    /// <param name="from">Start point at <c>t = 0</c>.</param>
    /// <param name="to">Target point at <c>t = 1</c>.</param>
    /// <param name="t">Interpolation progress.</param>
    /// <returns>The interpolated <see cref="MacPoint"/>.</returns>
    public static MacPoint Point(MacPoint from, MacPoint to, double t) =>
        new(
            Float(from.X, to.X, t),
            Float(from.Y, to.Y, t));

    /// <summary>
    /// Component-wise linear interpolation between two <see cref="MacSize"/> values.
    /// </summary>
    /// <param name="from">Start size at <c>t = 0</c>.</param>
    /// <param name="to">Target size at <c>t = 1</c>.</param>
    /// <param name="t">Interpolation progress.</param>
    /// <returns>The interpolated <see cref="MacSize"/>.</returns>
    public static MacSize Size(MacSize from, MacSize to, double t) =>
        new(
            Float(from.Width, to.Width, t),
            Float(from.Height, to.Height, t));

    /// <summary>
    /// Component-wise linear interpolation between two <see cref="MacRect"/> values.
    /// </summary>
    /// <param name="from">Start rectangle at <c>t = 0</c>.</param>
    /// <param name="to">Target rectangle at <c>t = 1</c>.</param>
    /// <param name="t">Interpolation progress.</param>
    /// <returns>The interpolated <see cref="MacRect"/>.</returns>
    public static MacRect Rect(MacRect from, MacRect to, double t) =>
        new(
            Float(from.X, to.X, t),
            Float(from.Y, to.Y, t),
            Float(from.Width, to.Width, t),
            Float(from.Height, to.Height, t));

    /// <summary>
    /// Component-wise linear interpolation between two <see cref="MacThickness"/> values.
    /// </summary>
    /// <param name="from">Start thickness at <c>t = 0</c>.</param>
    /// <param name="to">Target thickness at <c>t = 1</c>.</param>
    /// <param name="t">Interpolation progress.</param>
    /// <returns>The interpolated <see cref="MacThickness"/>.</returns>
    public static MacThickness Thickness(MacThickness from, MacThickness to, double t) =>
        new(
            Float(from.Left, to.Left, t),
            Float(from.Top, to.Top, t),
            Float(from.Right, to.Right, t),
            Float(from.Bottom, to.Bottom, t));

    /// <summary>
    /// Component-wise linear interpolation between two <see cref="MacTransform2D"/> values
    /// (translation, scale, and rotation degrees).
    /// </summary>
    /// <param name="from">Start 2D transform at <c>t = 0</c>.</param>
    /// <param name="to">Target 2D transform at <c>t = 1</c>.</param>
    /// <param name="t">Interpolation progress.</param>
    /// <returns>The interpolated <see cref="MacTransform2D"/>.</returns>
    public static MacTransform2D Transform2D(MacTransform2D from, MacTransform2D to, double t) =>
        new(
            Float(from.TranslateX, to.TranslateX, t),
            Float(from.TranslateY, to.TranslateY, t),
            Float(from.ScaleX, to.ScaleX, t),
            Float(from.ScaleY, to.ScaleY, t),
            Float(from.RotationDegrees, to.RotationDegrees, t));

    /// <summary>
    /// Returns the built-in zero-reflection interpolator for <typeparamref name="T"/> when supported
    /// (<see cref="float"/>, <see cref="double"/>, <see cref="int"/>, <see cref="MacColor"/>,
    /// <see cref="MacPoint"/>, <see cref="MacSize"/>, <see cref="MacRect"/>, <see cref="MacThickness"/>,
    /// or <see cref="MacTransform2D"/>); otherwise <see langword="null"/>.
    /// </summary>
    /// <typeparam name="T">Animated value type to look up a built-in interpolator for.</typeparam>
    /// <returns>The built-in interpolator delegate for <typeparamref name="T"/>, or <see langword="null"/> if unsupported.</returns>
    public static Func<T, T, double, T>? TryGetDefault<T>()
    {
        if (typeof(T) == typeof(float))
            return (Func<T, T, double, T>)(object)FloatDelegate;
        if (typeof(T) == typeof(double))
            return (Func<T, T, double, T>)(object)DoubleDelegate;
        if (typeof(T) == typeof(int))
            return (Func<T, T, double, T>)(object)Int32Delegate;
        if (typeof(T) == typeof(MacColor))
            return (Func<T, T, double, T>)(object)ColorDelegate;
        if (typeof(T) == typeof(MacPoint))
            return (Func<T, T, double, T>)(object)PointDelegate;
        if (typeof(T) == typeof(MacSize))
            return (Func<T, T, double, T>)(object)SizeDelegate;
        if (typeof(T) == typeof(MacRect))
            return (Func<T, T, double, T>)(object)RectDelegate;
        if (typeof(T) == typeof(MacThickness))
            return (Func<T, T, double, T>)(object)ThicknessDelegate;
        if (typeof(T) == typeof(MacTransform2D))
            return (Func<T, T, double, T>)(object)Transform2DDelegate;

        return null;
    }

    /// <summary>
    /// Attempts to retrieve the built-in zero-reflection interpolator for <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="T">Animated value type to look up a built-in interpolator for.</typeparam>
    /// <param name="interpolator">Receives the built-in interpolator delegate when supported; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if a built-in interpolator exists for <typeparamref name="T"/>; otherwise <see langword="false"/>.</returns>
    public static bool TryGetDefault<T>(
#if NET8_0_OR_GREATER
        [NotNullWhen(true)]
#endif
        out Func<T, T, double, T>? interpolator)
    {
        interpolator = TryGetDefault<T>();
        return interpolator != null;
    }
}

/// <summary>
/// Declarative property animation supporting both simple <see cref="From"/> to <see cref="To"/> transitions
/// and multi-stop <see cref="KeyFrames"/> with per-segment easing, delays, repetition, auto-reverse,
/// and reduced-motion accessibility snapping.
/// </summary>
/// <typeparam name="T">Type of property value animated by this instance.</typeparam>
public sealed class MacPropertyAnimation<T> : IMacAnimation, IMacOverflowAnimation
{
    private const double DefaultDurationSeconds = 0.25;

    private readonly TrackedKeyFrameList _keyFrames = new();
    private List<MacKeyFrame<T>>? _sortedKeyFrames;
    private int _sortedKeyFramesVersion = -1;
    private double _elapsedSeconds;
    private bool _hasStarted;

    /// <summary>
    /// Initializes a new <see cref="MacPropertyAnimation{T}"/> with default duration (<c>0.25</c>s)
    /// and an automatic built-in interpolator when available from <see cref="MacInterpolators.TryGetDefault{T}()"/>.
    /// </summary>
    public MacPropertyAnimation()
    {
        Interpolator = MacInterpolators.TryGetDefault<T>();
    }

    /// <summary>
    /// Initializes a new <see cref="MacPropertyAnimation{T}"/> with explicit endpoints, duration,
    /// optional target <paramref name="setter"/>, <paramref name="easing"/>, and custom <paramref name="interpolator"/>.
    /// </summary>
    /// <param name="from">Starting value when <see cref="KeyFrames"/> is empty.</param>
    /// <param name="to">Target value when <see cref="KeyFrames"/> is empty.</param>
    /// <param name="durationSeconds">Duration of a single animation cycle in seconds (default <c>0.25</c>).</param>
    /// <param name="setter">Optional callback invoked with each evaluated value.</param>
    /// <param name="easing">Optional easing curve mapping linear progress <c>[0..1]</c> to eased progress.</param>
    /// <param name="interpolator">Optional custom interpolator overriding the default from <see cref="MacInterpolators.TryGetDefault{T}()"/>.</param>
    public MacPropertyAnimation(
        T from,
        T to,
        double durationSeconds = DefaultDurationSeconds,
        Action<T>? setter = null,
        Func<double, double>? easing = null,
        Func<T, T, double, T>? interpolator = null)
        : this()
    {
        From = from;
        To = to;
        DurationSeconds = durationSeconds;
        Setter = setter;
        Easing = easing;
        if (interpolator != null)
            Interpolator = interpolator;
        CurrentValue = from;
    }

    /// <summary>
    /// Starting value used when <see cref="KeyFrames"/> is empty.
    /// </summary>
    public T From { get; set; } = default!;

    /// <summary>
    /// Target value used when <see cref="KeyFrames"/> is empty.
    /// </summary>
    public T To { get; set; } = default!;

    /// <summary>
    /// Duration of a single cycle in seconds (default <c>0.25</c>). Values <c>&lt;= 0</c> complete immediately.
    /// </summary>
    public double DurationSeconds { get; set; } = DefaultDurationSeconds;

    /// <summary>
    /// Delay in seconds before active playback begins (default <c>0</c>).
    /// </summary>
    public double DelaySeconds { get; set; }

    /// <summary>
    /// Total number of cycles to play (<c>1</c> = play once; <c>0</c> or negative = repeat indefinitely).
    /// When combined with <see cref="AutoReverse"/>, odd cycles run forward (<c>0 -&gt; 1</c>) and even cycles
    /// run in reverse (<c>1 -&gt; 0</c>).
    /// </summary>
    public int RepeatCount { get; set; } = 1;

    /// <summary>
    /// When <see langword="true"/>, alternating cycles play in reverse (<c>1 -&gt; 0</c>).
    /// </summary>
    public bool AutoReverse { get; set; }

    /// <summary>
    /// Optional easing function mapping normalized linear progress <c>[0..1]</c> to eased progress.
    /// Also used as the fallback easing for <see cref="KeyFrames"/> segments whose destination keyframe
    /// does not specify its own easing.
    /// </summary>
    public Func<double, double>? Easing { get; set; }

    /// <summary>
    /// Interpolation delegate between two <typeparamref name="T"/> values. Automatically initialized via
    /// <see cref="MacInterpolators.TryGetDefault{T}()"/> for all supported built-in types.
    /// </summary>
    public Func<T, T, double, T>? Interpolator { get; set; }

    /// <summary>
    /// Callback invoked with each newly evaluated value whenever the animation advances or completes.
    /// </summary>
    public Action<T>? Setter { get; set; }

    /// <summary>
    /// Optional multi-stop keyframe track. When non-empty, keyframes are stably sorted by
    /// <see cref="MacKeyFrame{T}.Progress"/> and override simple <see cref="From"/>/<see cref="To"/> interpolation.
    /// </summary>
    public IList<MacKeyFrame<T>> KeyFrames => _keyFrames;

    /// <summary>
    /// Most recently evaluated value.
    /// </summary>
    public T CurrentValue { get; private set; } = default!;

    /// <summary>
    /// Current evaluated normalized progress in <c>[0..1]</c> along the active cycle.
    /// </summary>
    public double Progress { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the animation has completed.
    /// </summary>
    public bool IsCompleted { get; private set; }

    /// <summary>
    /// Adds a keyframe stop to <see cref="KeyFrames"/> and returns this instance for fluent configuration.
    /// </summary>
    /// <param name="progress">Normalized timeline position clamped to <c>[0..1]</c>.</param>
    /// <param name="value">Target value reached at <paramref name="progress"/>.</param>
    /// <param name="easing">Optional easing function applied to the segment entering this keyframe.</param>
    /// <returns>This <see cref="MacPropertyAnimation{T}"/> instance for fluent chaining.</returns>
    public MacPropertyAnimation<T> AddKeyFrame(double progress, T value, Func<double, double>? easing = null)
    {
        _keyFrames.Add(new MacKeyFrame<T>(progress, value, easing));
        return this;
    }

    /// <summary>
    /// Adds a keyframe stop using a built-in <see cref="MacEasingType"/> curve and returns this instance.
    /// </summary>
    /// <param name="progress">Normalized timeline position clamped to <c>[0..1]</c>.</param>
    /// <param name="value">Target value reached at <paramref name="progress"/>.</param>
    /// <param name="easing">Built-in <see cref="MacEasingType"/> curve applied to the segment entering this keyframe.</param>
    /// <returns>This <see cref="MacPropertyAnimation{T}"/> instance for fluent chaining.</returns>
    public MacPropertyAnimation<T> AddKeyFrame(double progress, T value, MacEasingType easing)
    {
        _keyFrames.Add(new MacKeyFrame<T>(progress, value, easing));
        return this;
    }

    /// <inheritdoc />
    public void Reset()
    {
        _elapsedSeconds = 0.0;
        _hasStarted = false;
        Progress = 0.0;
        IsCompleted = false;
        CurrentValue = GetStartValue();
    }

    /// <inheritdoc />
    public bool Step(double deltaSeconds, bool reduceMotion = false) =>
        StepWithOverflow(deltaSeconds, reduceMotion, out _);

    /// <inheritdoc />
    public void CompleteImmediately()
    {
        if (IsCompleted)
            return;

        bool endsAtStart = EndsAtStartValue();
        double finalProgress = endsAtStart ? 0.0 : 1.0;
        T finalValue = endsAtStart ? GetStartValue() : GetEndValue();

        double delay = EffectiveDelaySeconds;
        double duration = IsPositiveFinite(DurationSeconds) ? DurationSeconds : 0.0;
        double totalDuration = RepeatCount > 0 ? delay + duration * RepeatCount : delay;
        _elapsedSeconds = double.IsInfinity(totalDuration) || double.IsNaN(totalDuration)
            ? double.MaxValue
            : totalDuration;
        _hasStarted = true;
        Progress = finalProgress;
        CurrentValue = finalValue;
        IsCompleted = true;
        Setter?.Invoke(finalValue);
    }

    bool IMacOverflowAnimation.StepWithOverflow(double deltaSeconds, bool reduceMotion, out double unusedDeltaSeconds) =>
        StepWithOverflow(deltaSeconds, reduceMotion, out unusedDeltaSeconds);

    private bool StepWithOverflow(double deltaSeconds, bool reduceMotion, out double unusedDeltaSeconds)
    {
        unusedDeltaSeconds = 0.0;

        if (IsCompleted)
        {
            unusedDeltaSeconds = SanitizeNonNegativeDelta(deltaSeconds);
            return false;
        }

        double safeDelta = SanitizeNonNegativeDelta(deltaSeconds);

        if (reduceMotion || !IsPositiveFinite(DurationSeconds))
        {
            unusedDeltaSeconds = safeDelta;
            CompleteImmediately();
            return false;
        }

        // Ignore invalid negative, NaN, or infinite frame deltas without mutating state.
        if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0.0)
            return true;

        if (!_hasStarted)
        {
            CurrentValue = GetStartValue();
            _hasStarted = true;
        }

        double delay = EffectiveDelaySeconds;
        double duration = DurationSeconds;
        double remainingDelay = Math.Max(0.0, delay - _elapsedSeconds);
        double delayEpsilon = delay * 1e-9;

        if (remainingDelay > delayEpsilon && safeDelta + delayEpsilon < remainingDelay)
        {
            double nextElapsed = _elapsedSeconds + safeDelta;
            _elapsedSeconds = double.IsInfinity(nextElapsed) ? double.MaxValue : nextElapsed;
            Progress = 0.0;
            return true;
        }

        double deltaAfterDelay = Math.Max(0.0, safeDelta - remainingDelay);
        double prevActive = Math.Max(0.0, _elapsedSeconds - delay);
        bool isInfinite = RepeatCount <= 0;
        double activeElapsed;

        if (!isInfinite)
        {
            double totalActiveDuration = duration * RepeatCount;
            if (!double.IsInfinity(totalActiveDuration))
            {
                double remainingActive = Math.Max(0.0, totalActiveDuration - prevActive);
                double completionEpsilon = totalActiveDuration * 1e-9;
                if (deltaAfterDelay >= remainingActive - completionEpsilon)
                {
                    unusedDeltaSeconds = Math.Max(0.0, deltaAfterDelay - remainingActive);
                    CompleteImmediately();
                    return false;
                }
            }

            double nextActive = prevActive + deltaAfterDelay;
            activeElapsed = double.IsInfinity(nextActive) ? double.MaxValue : nextActive;
            double nextTotal = delay + activeElapsed;
            _elapsedSeconds = double.IsInfinity(nextTotal) ? double.MaxValue : nextTotal;
        }
        else
        {
            double cyclePeriod = AutoReverse ? duration * 2.0 : duration;
            if (IsPositiveFinite(cyclePeriod))
            {
                double foldedPrev = prevActive % cyclePeriod;
                double foldedDelta = deltaAfterDelay % cyclePeriod;
                double foldedActive = (foldedPrev + foldedDelta) % cyclePeriod;
                activeElapsed = double.IsNaN(foldedActive) || foldedActive < 0.0 ? 0.0 : foldedActive;
            }
            else
            {
                double nextActive = prevActive + deltaAfterDelay;
                activeElapsed = double.IsInfinity(nextActive) ? double.MaxValue : nextActive;
            }

            double nextTotal = delay + activeElapsed;
            _elapsedSeconds = double.IsInfinity(nextTotal) ? double.MaxValue : nextTotal;
        }

        double rawCycles = activeElapsed / duration;
        double cycleCount = double.IsNaN(rawCycles) || double.IsInfinity(rawCycles) ? 0.0 : Math.Floor(rawCycles);
        double localProgress = double.IsNaN(rawCycles) || double.IsInfinity(rawCycles)
            ? 0.0
            : MathHelper.Clamp(rawCycles - cycleCount, 0.0, 1.0);

        bool isReversing = AutoReverse && ((cycleCount % 2.0) >= 1.0);
        double evaluatedProgress = isReversing ? 1.0 - localProgress : localProgress;

        Progress = evaluatedProgress;
        T value = EvaluateAt(evaluatedProgress);
        CurrentValue = value;
        Setter?.Invoke(value);
        return !IsCompleted;
    }

    private double EffectiveDelaySeconds =>
        double.IsNaN(DelaySeconds) || double.IsInfinity(DelaySeconds) || DelaySeconds <= 0.0
            ? 0.0
            : DelaySeconds;

    private bool EndsAtStartValue() =>
        AutoReverse && RepeatCount > 0 && (RepeatCount % 2 == 0);

    private T GetStartValue()
    {
        if (_keyFrames.Count > 0)
        {
            List<MacKeyFrame<T>> sorted = GetSortedKeyFrames();
            return sorted[0].Value;
        }

        return From;
    }

    private T GetEndValue()
    {
        if (_keyFrames.Count > 0)
        {
            List<MacKeyFrame<T>> sorted = GetSortedKeyFrames();
            return sorted[sorted.Count - 1].Value;
        }

        return To;
    }

    private T EvaluateAt(double normalizedProgress)
    {
        double u = MathHelper.Clamp(normalizedProgress, 0.0, 1.0);

        if (_keyFrames.Count > 0)
            return EvaluateKeyFrames(u);

        double eased = Easing != null ? Easing(u) : u;
        return Interpolate(From, To, eased);
    }

    private T EvaluateKeyFrames(double u)
    {
        List<MacKeyFrame<T>> frames = GetSortedKeyFrames();
        int count = frames.Count;

        if (count == 1 || u <= frames[0].Progress)
            return frames[0].Value;

        if (u >= frames[count - 1].Progress)
            return frames[count - 1].Value;

        int leftIndex = 0;
        for (int i = 0; i < count - 1; i++)
        {
            if (u >= frames[i].Progress)
                leftIndex = i;
            else
                break;
        }

        int rightIndex = leftIndex + 1;
        MacKeyFrame<T> left = frames[leftIndex];
        MacKeyFrame<T> right = frames[rightIndex];

        double span = right.Progress - left.Progress;
        if (span <= 0.0)
            return right.Value;

        double localT = MathHelper.Clamp((u - left.Progress) / span, 0.0, 1.0);
        Func<double, double>? segmentEasing = right.Easing ?? Easing;
        double easedT = segmentEasing != null ? segmentEasing(localT) : localT;
        return Interpolate(left.Value, right.Value, easedT);
    }

    private T Interpolate(T start, T end, double t)
    {
        Func<T, T, double, T>? interpolator = Interpolator ?? MacInterpolators.TryGetDefault<T>();
        if (interpolator != null)
            return interpolator(start, end, t);

        if (double.IsNaN(t) || double.IsNegativeInfinity(t))
            return start;
        return t >= 1.0 ? end : start;
    }

    private List<MacKeyFrame<T>> GetSortedKeyFrames()
    {
        if (_sortedKeyFrames == null)
            _sortedKeyFrames = new List<MacKeyFrame<T>>(_keyFrames.Count);

        if (_sortedKeyFramesVersion != _keyFrames.Version)
        {
            _sortedKeyFrames.Clear();
            for (int i = 0; i < _keyFrames.Count; i++)
                _sortedKeyFrames.Add(_keyFrames[i]);

            // Stable insertion sort preserves declaration order for duplicate Progress stops
            // with zero allocations and O(n) cost on already-sorted tracks.
            for (int i = 1; i < _sortedKeyFrames.Count; i++)
            {
                MacKeyFrame<T> current = _sortedKeyFrames[i];
                int j = i - 1;
                while (j >= 0 && _sortedKeyFrames[j].Progress > current.Progress)
                {
                    _sortedKeyFrames[j + 1] = _sortedKeyFrames[j];
                    j--;
                }

                _sortedKeyFrames[j + 1] = current;
            }

            _sortedKeyFramesVersion = _keyFrames.Version;
        }

        return _sortedKeyFrames;
    }

    private static bool IsPositiveFinite(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value > 0.0;

    private static double SanitizeNonNegativeDelta(double deltaSeconds) =>
        double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0
            ? 0.0
            : deltaSeconds;

    private sealed class TrackedKeyFrameList : IList<MacKeyFrame<T>>
    {
        private readonly List<MacKeyFrame<T>> _items = new();

        public int Version { get; private set; }

        public MacKeyFrame<T> this[int index]
        {
            get => _items[index];
            set
            {
                _items[index] = value;
                Version++;
            }
        }

        public int Count => _items.Count;
        public bool IsReadOnly => false;

        public void Add(MacKeyFrame<T> item)
        {
            _items.Add(item);
            Version++;
        }

        public void Clear()
        {
            if (_items.Count == 0)
                return;
            _items.Clear();
            Version++;
        }

        public bool Contains(MacKeyFrame<T> item) => _items.Contains(item);
        public void CopyTo(MacKeyFrame<T>[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);
        public IEnumerator<MacKeyFrame<T>> GetEnumerator() => _items.GetEnumerator();
        public int IndexOf(MacKeyFrame<T> item) => _items.IndexOf(item);

        public void Insert(int index, MacKeyFrame<T> item)
        {
            _items.Insert(index, item);
            Version++;
        }

        public bool Remove(MacKeyFrame<T> item)
        {
            bool removed = _items.Remove(item);
            if (removed)
                Version++;
            return removed;
        }

        public void RemoveAt(int index)
        {
            _items.RemoveAt(index);
            Version++;
        }

        IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();
    }
}

/// <summary>
/// Execution scheduling mode for child animations inside a <see cref="MacStoryboard"/>.
/// </summary>
public enum MacStoryboardMode
{
    /// <summary>All child animations advance simultaneously on each frame.</summary>
    Parallel = 0,

    /// <summary>Child animations execute one after another in <see cref="MacStoryboard.Children"/> order.</summary>
    Sequential = 1
}

/// <summary>
/// Declarative timeline orchestrator that plays a collection of <see cref="IMacAnimation"/> children
/// in <see cref="MacStoryboardMode.Parallel"/> or <see cref="MacStoryboardMode.Sequential"/> mode,
/// integrating seamlessly with <see cref="AnimationClock"/> and <see cref="MacConfig.ReduceMotion"/>.
/// </summary>
public sealed class MacStoryboard : IDisposable
{
    private readonly TrackedAnimationList _children = new();
    private readonly List<IMacAnimation> _stepScratch = new();
    private readonly Func<double, bool> _onClockTickDelegate;
    private AnimationClock? _attachedClock;
    private IDisposable? _clockSubscription;
    private int _clockAttachVersion;
    private int _sequentialIndex;
    private double _currentChildElapsed;
    private int _runGeneration;
    private bool _isStepping;
    private int _steppingGeneration;
    private bool _stepScratchInUse;
    private bool _disposed;

    /// <summary>
    /// Initializes a new <see cref="MacStoryboard"/> with default <see cref="MacStoryboardMode.Parallel"/> scheduling.
    /// </summary>
    public MacStoryboard()
    {
        _onClockTickDelegate = OnClockTick;
    }

    /// <summary>
    /// Scheduling mode governing whether <see cref="Children"/> run simultaneously or sequentially
    /// (default <see cref="MacStoryboardMode.Parallel"/>).
    /// </summary>
    public MacStoryboardMode Mode { get; set; } = MacStoryboardMode.Parallel;

    /// <summary>
    /// Mutable list of child animations orchestrated by this storyboard.
    /// </summary>
    public IList<IMacAnimation> Children => _children;

    /// <summary>
    /// Gets a value indicating whether this storyboard is currently active (including while paused).
    /// </summary>
    public bool IsRunning { get; private set; }

    /// <summary>
    /// Gets a value indicating whether playback is currently paused.
    /// </summary>
    public bool IsPaused { get; private set; }

    /// <summary>
    /// Gets a value indicating whether all child animations have finished playback.
    /// </summary>
    public bool IsCompleted { get; private set; }

    /// <summary>
    /// Raised once all child animations complete.
    /// </summary>
    public event Action? Completed;

    /// <summary>
    /// Appends <paramref name="animation"/> to <see cref="Children"/> and returns this storyboard for fluent chaining.
    /// </summary>
    /// <param name="animation">Child animation to append to this storyboard.</param>
    /// <returns>This <see cref="MacStoryboard"/> instance for fluent chaining.</returns>
    public MacStoryboard Add(IMacAnimation animation)
    {
        if (animation is null)
            throw new ArgumentNullException(nameof(animation));

        _children.Add(animation);
        return this;
    }

    /// <summary>
    /// Resets all child animations and starts playback. When <paramref name="clock"/> is supplied,
    /// frames advance automatically on each <see cref="AnimationClock.Tick"/> while respecting
    /// <see cref="MacConfig.ReduceMotion"/> and <see cref="MacConfig.AnimationEnabled"/>, and the
    /// subscription is released automatically upon completion, <see cref="Stop"/>, or <see cref="Dispose"/>.
    /// Pass <see langword="null"/> to drive playback deterministically via <see cref="Step"/>.
    /// </summary>
    /// <param name="clock">Optional <see cref="AnimationClock"/> that automatically ticks this storyboard, or <see langword="null"/> for manual stepping.</param>
    public void Begin(AnimationClock? clock = null)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(MacStoryboard));

        DetachClock(clearClockReference: true);
        _runGeneration++;
        int generation = _runGeneration;

        _sequentialIndex = 0;
        _currentChildElapsed = 0.0;
        IsPaused = false;
        IsCompleted = false;
        IsRunning = true;

        ResetChildrenSafely(generation);

        if (_disposed || _runGeneration != generation || !IsRunning || IsPaused || IsCompleted)
            return;

        if (_children.Count == 0)
        {
            FinishStoryboard();
            return;
        }

        if (clock != null)
        {
            if (ShouldReduceMotion(reduceMotionOverride: null))
            {
                CompleteRemainingChildren(startIndex: 0, generation);
                if (!_disposed && _runGeneration == generation && IsRunning && !IsPaused && !IsCompleted)
                    FinishStoryboard();
                return;
            }

            AttachClock(clock, generation);
        }
    }

    /// <summary>
    /// Pauses playback without resetting child progress, detaching from any attached
    /// <see cref="AnimationClock"/> so idle demand-driven rendering can sleep until <see cref="Resume"/>.
    /// </summary>
    public void Pause()
    {
        if (_disposed || !IsRunning || IsPaused || IsCompleted)
            return;

        IsPaused = true;
        DetachClock(clearClockReference: false);
    }

    /// <summary>
    /// Resumes paused playback and re-attaches to the <see cref="AnimationClock"/> passed to <see cref="Begin"/>, if any.
    /// </summary>
    public void Resume()
    {
        if (_disposed || !IsRunning || !IsPaused || IsCompleted)
            return;

        IsPaused = false;

        AnimationClock? clock = _attachedClock;
        if (clock != null)
        {
            int generation = _runGeneration;
            if (ShouldReduceMotion(reduceMotionOverride: null))
            {
                int startIndex = Mode == MacStoryboardMode.Sequential ? _sequentialIndex : 0;
                CompleteRemainingChildren(startIndex, generation);
                if (!_disposed && _runGeneration == generation && IsRunning && !IsPaused && !IsCompleted)
                    FinishStoryboard();
                return;
            }

            AttachClock(clock, generation);
        }
    }

    /// <summary>
    /// Stops playback immediately at the current animation values and unsubscribes from any attached
    /// <see cref="AnimationClock"/> without raising <see cref="Completed"/>.
    /// </summary>
    public void Stop()
    {
        _runGeneration++;
        DetachClock(clearClockReference: true);
        _sequentialIndex = 0;
        _currentChildElapsed = 0.0;
        IsRunning = false;
        IsPaused = false;
    }

    /// <summary>
    /// Deterministically advances the storyboard by <paramref name="deltaSeconds"/>.
    /// Returns <see langword="true"/> while the storyboard remains active (including while paused),
    /// or <see langword="false"/> once completed or stopped.
    /// </summary>
    /// <param name="deltaSeconds">Elapsed frame time in seconds to advance active child animations by.</param>
    /// <param name="reduceMotionOverride">
    /// Optional explicit override for reduced-motion snapping; when <see langword="null"/>, falls back to
    /// <see cref="MacConfig.ReduceMotion"/> and <see cref="MacConfig.AnimationEnabled"/>.
    /// </param>
    /// <returns><see langword="true"/> while the storyboard remains active (including while paused); otherwise <see langword="false"/>.</returns>
    public bool Step(double deltaSeconds, bool? reduceMotionOverride = null)
    {
        if (_disposed || IsCompleted || !IsRunning)
            return false;

        if (IsPaused)
            return true;

        int generation = _runGeneration;
        if (_isStepping && _steppingGeneration == generation)
            return IsRunning;

        bool prevStepping = _isStepping;
        int prevSteppingGen = _steppingGeneration;
        _isStepping = true;
        _steppingGeneration = generation;

        try
        {
            if (_children.Count == 0)
            {
                FinishStoryboard();
                return IsRunning;
            }

            bool reduceMotion = ShouldReduceMotion(reduceMotionOverride);
            if (reduceMotion)
            {
                int startIndex = Mode == MacStoryboardMode.Sequential ? _sequentialIndex : 0;
                CompleteRemainingChildren(startIndex, generation);
                if (!_disposed && _runGeneration == generation && IsRunning && !IsPaused && !IsCompleted)
                    FinishStoryboard();
                return IsRunning;
            }

            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0.0)
                return true;

            return Mode == MacStoryboardMode.Sequential
                ? StepSequential(deltaSeconds, generation)
                : StepParallel(deltaSeconds, generation);
        }
        finally
        {
            _isStepping = prevStepping;
            _steppingGeneration = prevSteppingGen;
        }
    }

    /// <summary>
    /// Stops playback, unsubscribes from any attached <see cref="AnimationClock"/>, and releases completion handlers.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Stop();
        Completed = null;
        _children.Clear();
        if (!_stepScratchInUse)
            _stepScratch.Clear();
    }

    private void ResetChildrenSafely(int generation)
    {
        if (_children.Count == 0)
            return;

        int startVersion = _children.Version;
        List<IMacAnimation> snapshot = AcquireChildSnapshot(0, out bool ownsScratch);
        try
        {
            for (int i = 0; i < snapshot.Count; i++)
            {
                if (_disposed || _runGeneration != generation || !IsRunning || IsPaused || IsCompleted)
                    return;

                IMacAnimation child = snapshot[i];
                if (_children.Version != startVersion && !_children.Contains(child))
                    continue;

                child.Reset();
            }
        }
        finally
        {
            ReleaseChildSnapshot(snapshot, ownsScratch);
        }
    }

    private bool StepParallel(double deltaSeconds, int generation)
    {
        bool anyRunning = false;
        int startVersion = _children.Version;
        List<IMacAnimation> snapshot = AcquireChildSnapshot(0, out bool ownsScratch);

        try
        {
            for (int i = 0; i < snapshot.Count; i++)
            {
                if (_disposed || _runGeneration != generation || !IsRunning || IsPaused || IsCompleted)
                    return IsRunning;

                IMacAnimation child = snapshot[i];
                if (_children.Version != startVersion && !_children.Contains(child))
                    continue;

                if (child.IsCompleted)
                    continue;

                if (child.Step(deltaSeconds, reduceMotion: false))
                    anyRunning = true;
            }
        }
        finally
        {
            ReleaseChildSnapshot(snapshot, ownsScratch);
        }

        if (_disposed || _runGeneration != generation || !IsRunning || IsPaused || IsCompleted)
            return IsRunning;

        if (_children.Version != startVersion)
        {
            anyRunning = false;
            for (int i = 0; i < _children.Count; i++)
            {
                IMacAnimation? child = _children[i];
                if (child != null && !child.IsCompleted)
                {
                    anyRunning = true;
                    break;
                }
            }
        }

        if (!anyRunning)
        {
            FinishStoryboard();
            return IsRunning;
        }

        return true;
    }

    private bool StepSequential(double deltaSeconds, int generation)
    {
        double remainingDelta = deltaSeconds;
        bool steppedAny = false;
        if (_sequentialIndex < 0)
            _sequentialIndex = 0;

        while (_sequentialIndex < _children.Count)
        {
            if (_disposed || _runGeneration != generation || !IsRunning || IsPaused || IsCompleted)
                return IsRunning;

            IMacAnimation? child = _children[_sequentialIndex];
            if (child is null || child.IsCompleted)
            {
                _sequentialIndex++;
                _currentChildElapsed = 0.0;
                continue;
            }

            // Once an earlier child has consumed the full frame delta, wait for the next tick
            // before starting the subsequent child animation.
            if (steppedAny && remainingDelta <= 1e-12)
                return true;

            steppedAny = true;
            bool stillRunning;
            double unusedDelta;
            int childVersionBefore = _children.Version;

            if (child is IMacOverflowAnimation overflowChild)
            {
                stillRunning = overflowChild.StepWithOverflow(remainingDelta, reduceMotion: false, out unusedDelta);
                if (double.IsNaN(unusedDelta) || double.IsInfinity(unusedDelta) || unusedDelta <= 0.0)
                    unusedDelta = 0.0;
                else if (unusedDelta > remainingDelta)
                    unusedDelta = remainingDelta;
            }
            else
            {
                double prevElapsed = _currentChildElapsed;
                double nextElapsed = prevElapsed + remainingDelta;
                stillRunning = child.Step(remainingDelta, reduceMotion: false);
                if (stillRunning)
                {
                    _currentChildElapsed = double.IsInfinity(nextElapsed) ? double.MaxValue : nextElapsed;
                    unusedDelta = 0.0;
                }
                else
                {
                    double childDelay = double.IsNaN(child.DelaySeconds) || double.IsInfinity(child.DelaySeconds) || child.DelaySeconds <= 0.0
                        ? 0.0
                        : child.DelaySeconds;
                    double childDuration = double.IsNaN(child.DurationSeconds) || double.IsInfinity(child.DurationSeconds) || child.DurationSeconds <= 0.0
                        ? 0.0
                        : child.DurationSeconds;
                    double expectedTotal = childDelay + childDuration;
                    if (double.IsInfinity(expectedTotal))
                    {
                        unusedDelta = 0.0;
                    }
                    else
                    {
                        double remainingExpected = Math.Max(0.0, expectedTotal - prevElapsed);
                        unusedDelta = Math.Max(0.0, remainingDelta - remainingExpected);
                    }
                }
            }

            if (_disposed || _runGeneration != generation || !IsRunning || IsPaused || IsCompleted)
                return IsRunning;

            if (stillRunning)
            {
                if (_children.Version != childVersionBefore)
                {
                    int relocated = _children.IndexOf(child);
                    if (relocated >= 0)
                    {
                        _sequentialIndex = relocated;
                    }
                    else
                    {
                        _currentChildElapsed = 0.0;
                        if (_sequentialIndex >= _children.Count)
                        {
                            _sequentialIndex = _children.Count;
                            break;
                        }
                    }
                }

                return true;
            }

            if (_children.Version == childVersionBefore)
            {
                _sequentialIndex++;
            }
            else if (_sequentialIndex < _children.Count && ReferenceEquals(_children[_sequentialIndex], child))
            {
                _sequentialIndex++;
            }
            else
            {
                int relocated = _children.IndexOf(child);
                if (relocated >= 0)
                    _sequentialIndex = relocated + 1;
                else if (_sequentialIndex > _children.Count)
                    _sequentialIndex = _children.Count;
            }

            _currentChildElapsed = 0.0;
            remainingDelta = unusedDelta;
        }

        if (!_disposed && _runGeneration == generation && IsRunning && !IsPaused && !IsCompleted)
            FinishStoryboard();

        return IsRunning;
    }

    private void CompleteRemainingChildren(int startIndex, int generation)
    {
        int index = Math.Max(0, startIndex);
        if (index < _children.Count)
        {
            int startVersion = _children.Version;
            List<IMacAnimation> snapshot = AcquireChildSnapshot(index, out bool ownsScratch);
            try
            {
                for (int i = 0; i < snapshot.Count; i++)
                {
                    if (_disposed || _runGeneration != generation || !IsRunning || IsPaused || IsCompleted)
                        return;

                    IMacAnimation child = snapshot[i];
                    if (_children.Version != startVersion && !_children.Contains(child))
                        continue;

                    if (child.IsCompleted)
                        continue;

                    child.CompleteImmediately();
                }
            }
            finally
            {
                ReleaseChildSnapshot(snapshot, ownsScratch);
            }
        }

        if (!_disposed && _runGeneration == generation && IsRunning && !IsPaused && !IsCompleted)
        {
            _sequentialIndex = _children.Count;
            _currentChildElapsed = 0.0;
        }
    }

    private List<IMacAnimation> AcquireChildSnapshot(int startIndex, out bool ownsScratch)
    {
        List<IMacAnimation> buffer;
        if (!_stepScratchInUse)
        {
            _stepScratchInUse = true;
            ownsScratch = true;
            buffer = _stepScratch;
            buffer.Clear();
        }
        else
        {
            ownsScratch = false;
            buffer = new List<IMacAnimation>(Math.Max(0, _children.Count - startIndex));
        }

        for (int i = startIndex; i < _children.Count; i++)
        {
            IMacAnimation? child = _children[i];
            if (child != null)
                buffer.Add(child);
        }

        return buffer;
    }

    private void ReleaseChildSnapshot(List<IMacAnimation> buffer, bool ownsScratch)
    {
        buffer.Clear();
        if (ownsScratch)
            _stepScratchInUse = false;
    }

    private bool OnClockTick(double deltaSeconds)
    {
        if (_disposed || !IsRunning || IsPaused || IsCompleted)
            return false;

        int generation = _runGeneration;
        bool keepRunning = Step(deltaSeconds, reduceMotionOverride: null);
        return keepRunning && !_disposed && _runGeneration == generation && IsRunning && !IsPaused && !IsCompleted;
    }

    private void FinishStoryboard()
    {
        _runGeneration++;
        DetachClock(clearClockReference: true);
        IsRunning = false;
        IsPaused = false;
        IsCompleted = true;
        Completed?.Invoke();
    }

    private void AttachClock(AnimationClock clock, int runGeneration)
    {
        DetachClock(clearClockReference: false);
        _attachedClock = clock;
        int attachVersion = ++_clockAttachVersion;

        IDisposable subscription = clock.Register(_onClockTickDelegate);
        if (_disposed ||
            _runGeneration != runGeneration ||
            _clockAttachVersion != attachVersion ||
            !IsRunning ||
            IsPaused ||
            IsCompleted ||
            !ReferenceEquals(_attachedClock, clock))
        {
            subscription.Dispose();
            return;
        }

        _clockSubscription = subscription;
    }

    private void DetachClock(bool clearClockReference)
    {
        _clockAttachVersion++;
        IDisposable? subscription = _clockSubscription;
        _clockSubscription = null;
        if (clearClockReference)
            _attachedClock = null;

        subscription?.Dispose();
    }

    private static bool ShouldReduceMotion(bool? reduceMotionOverride) =>
        reduceMotionOverride ?? (MacConfig.ReduceMotion || !MacConfig.AnimationEnabled);

    private sealed class TrackedAnimationList : IList<IMacAnimation>
    {
        private readonly List<IMacAnimation> _items = new();

        public int Version { get; private set; }

        public IMacAnimation this[int index]
        {
            get => _items[index];
            set
            {
                _items[index] = value;
                Version++;
            }
        }

        public int Count => _items.Count;
        public bool IsReadOnly => false;

        public void Add(IMacAnimation item)
        {
            _items.Add(item);
            Version++;
        }

        public void Clear()
        {
            if (_items.Count == 0)
                return;
            _items.Clear();
            Version++;
        }

        public bool Contains(IMacAnimation item) => _items.Contains(item);
        public void CopyTo(IMacAnimation[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);
        public IEnumerator<IMacAnimation> GetEnumerator() => _items.GetEnumerator();
        public int IndexOf(IMacAnimation item) => _items.IndexOf(item);

        public void Insert(int index, IMacAnimation item)
        {
            _items.Insert(index, item);
            Version++;
        }

        public bool Remove(IMacAnimation item)
        {
            bool removed = _items.Remove(item);
            if (removed)
                Version++;
            return removed;
        }

        public void RemoveAt(int index)
        {
            _items.RemoveAt(index);
            Version++;
        }

        IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();
    }
}
