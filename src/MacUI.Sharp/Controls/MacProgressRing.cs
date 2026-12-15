using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS 12-spoke tapered radial activity indicator spinner (<c>NSProgressIndicator</c> spinning style).
/// </summary>
public class MacProgressRing : MacElement
{
    private const int SpokeCount = 12;
    private const double StepIntervalSeconds = 1.0 / SpokeCount;

    private float _diameter = 20f;
    private bool _isAnimating = true;
    private MacColor? _color;
    private double _elapsedSeconds;
    private int _lastRenderedStep = -1;

    public MacProgressRing(float diameter = 20f, bool isAnimating = true)
    {
        _diameter = Math.Max(12f, diameter);
        _isAnimating = isAnimating;
        Width = _diameter;
        Height = _diameter;
        IsHitTestVisible = false;
    }

    public float Diameter
    {
        get => _diameter;
        set
        {
            float clamped = Math.Max(12f, value);
            if (Math.Abs(_diameter - clamped) < 0.01f) return;
            _diameter = clamped;
            Width = _diameter;
            Height = _diameter;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool IsAnimating
    {
        get => _isAnimating;
        set
        {
            if (_isAnimating == value) return;
            _isAnimating = value;
            InvalidateVisual();
        }
    }

    public MacColor? Color
    {
        get => _color;
        set
        {
            if (_color == value) return;
            _color = value;
            InvalidateVisual();
        }
    }

    public override bool HasActiveAnimation => (_isAnimating && IsVisible) || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        (_isAnimating && IsVisible)
            ? ComputePeriodicWakeDelay(_elapsedSeconds, StepIntervalSeconds, minDelaySeconds: 0.01)
            : (double?)null;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_isAnimating || !IsVisible || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        _elapsedSeconds += deltaTime;
        int currentStep = (int)Math.Floor(_elapsedSeconds * SpokeCount) % SpokeCount;
        if (currentStep < 0)
            currentStep += SpokeCount;

        if (currentStep != _lastRenderedStep)
        {
            _lastRenderedStep = currentStep;
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize) =>
        new(_diameter, _diameter);

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        float size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 2f) return;

        float cx = Bounds.CenterX;
        float cy = Bounds.CenterY;
        float outerR = size * 0.46f;
        float innerR = size * 0.22f;
        float strokeW = Math.Max(1.4f, size * 0.095f);

        MacColor baseColor = _color ?? (theme.IsDark ? MacColor.White : MacColor.FromHex("#3A3A3C"));

        // Classic Apple 12 steps per second rotation cadence
        int headStep = _isAnimating ? (int)Math.Floor(_elapsedSeconds * SpokeCount) % SpokeCount : 0;
        if (headStep < 0)
            headStep += SpokeCount;
        _lastRenderedStep = headStep;

        for (int i = 0; i < SpokeCount; i++)
        {
            double angle = (i * 2.0 * Math.PI / SpokeCount) - (Math.PI * 0.5);
            float cos = (float)Math.Cos(angle);
            float sin = (float)Math.Sin(angle);

            int distanceFromHead = (headStep - i + SpokeCount) % SpokeCount;
            // Exponential opacity decay tail matching native macOS NSProgressIndicator
            double spokeOpacity = 0.14 + 0.86 * Math.Pow(1.0 - (distanceFromHead / (double)SpokeCount), 1.8);

            MacPoint p1 = new(cx + cos * innerR, cy + sin * innerR);
            MacPoint p2 = new(cx + cos * outerR, cy + sin * outerR);

            canvas.DrawLine(
                p1,
                p2,
                ApplyElementOpacity(baseColor.WithOpacity(spokeOpacity)),
                strokeW,
                roundCap: true);
        }
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ProgressBar;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Tooltip))
            return Tooltip!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Progress Ring";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => _isAnimating ? "Indeterminate" : "Idle";
}
