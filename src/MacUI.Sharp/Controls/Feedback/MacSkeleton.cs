using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Structural geometry presets for <see cref="MacSkeleton"/> loading placeholders.
/// </summary>
public enum MacSkeletonShape
{
    RoundedRect = 0,
    Circle = 1,
    TextLines = 2
}

/// <summary>
/// Apple macOS shimmer loading skeleton supporting rounded cards, circular avatar bones,
/// and organic multi-line text placeholders with a smooth diagonal light sweep driven by <see cref="OnAnimationTick"/>.
/// </summary>
public class MacSkeleton : MacElement
{
    private const float TextLineHeight = 12f;
    private const float TextLineGap = 10f;

    private MacSkeletonShape _shape = MacSkeletonShape.RoundedRect;
    private int _lineCount = 3;
    private float _cornerRadius = 8f;
    private double _shimmerPhase;
    private double _frameAccumulator;
    private bool _isAnimated = true;

    public MacSkeleton(MacSkeletonShape shape = MacSkeletonShape.RoundedRect, int lineCount = 3)
    {
        _shape = shape;
        _lineCount = Math.Max(1, lineCount);
        IsHitTestVisible = false;
    }

    public MacSkeletonShape Shape
    {
        get => _shape;
        set
        {
            if (_shape == value) return;
            _shape = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public int LineCount
    {
        get => _lineCount;
        set
        {
            int clamped = Math.Max(1, value);
            if (_lineCount == clamped) return;
            _lineCount = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float CornerRadius
    {
        get => _cornerRadius;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_cornerRadius, clamped)) return;
            _cornerRadius = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Normalized shimmer sweep phase in <c>[0, 1)</c>, advanced automatically during <see cref="OnAnimationTick"/>.
    /// </summary>
    public double ShimmerPhase
    {
        get => _shimmerPhase;
        set
        {
            double normalized = value % 1.0;
            if (normalized < 0.0) normalized += 1.0;
            if (MathHelper.Approximately(_shimmerPhase, normalized)) return;
            _shimmerPhase = normalized;
            InvalidateVisual();
        }
    }

    public bool IsAnimated
    {
        get => _isAnimated;
        set
        {
            if (_isAnimated == value) return;
            _isAnimated = value;
            _frameAccumulator = 0.0;
            InvalidateVisual();
        }
    }

    public override bool HasActiveAnimation => (_isAnimated && IsVisible) || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds()
    {
        if (!_isAnimated || !IsVisible)
            return null;

        double interval = MacPerformancePolicy.GetLowFrequencyAnimationIntervalSeconds(MacConfig.PerformanceMode);
        return ComputePeriodicWakeDelay(_frameAccumulator, interval, minDelaySeconds: 0.008);
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_isAnimated || !IsVisible || deltaTime <= 0.0 || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime))
            return;

        _shimmerPhase = (_shimmerPhase + deltaTime * 0.72) % 1.0;

        double interval = MacPerformancePolicy.GetLowFrequencyAnimationIntervalSeconds(MacConfig.PerformanceMode);
        _frameAccumulator += deltaTime;
        if (_frameAccumulator >= interval)
        {
            _frameAccumulator %= interval;
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float availW = float.IsInfinity(availableSize.Width) ? 220f : availableSize.Width;

        switch (_shape)
        {
            case MacSkeletonShape.Circle:
            {
                float d = Width ?? Height ?? 40f;
                return new MacSize(d + Padding.Horizontal, d + Padding.Vertical);
            }

            case MacSkeletonShape.TextLines:
            {
                float h = _lineCount * TextLineHeight + Math.Max(0, _lineCount - 1) * TextLineGap;
                return new MacSize(availW, h + Padding.Vertical);
            }

            default: // RoundedRect
            {
                float h = Height ?? 64f;
                return new MacSize(availW, h + Padding.Vertical);
            }
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        MacColor baseFill = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.085)
            : MacColor.FromRgba(0, 0, 0, 0.075);

        MacColor highlightPeak = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.16)
            : MacColor.FromRgba(255, 255, 255, 0.65);

        MacColor highlightMid = highlightPeak.MultiplyOpacity(0.45);
        MacColor transparent = highlightPeak.WithAlpha(0);

        switch (_shape)
        {
            case MacSkeletonShape.Circle:
            {
                float d = Math.Min(inner.Width, inner.Height);
                MacRect circleRect = new(
                    inner.X + (inner.Width - d) * 0.5f,
                    inner.Y + (inner.Height - d) * 0.5f,
                    d,
                    d);
                DrawBone(canvas, circleRect, new MacCornerRadius(d * 0.5f), squircle: false, baseFill, transparent, highlightMid, highlightPeak);
                break;
            }

            case MacSkeletonShape.TextLines:
            {
                float y = inner.Y;
                MacCornerRadius lineRadius = new(Math.Min(_cornerRadius, TextLineHeight * 0.5f));
                for (int i = 0; i < _lineCount; i++)
                {
                    if (y >= inner.Bottom)
                        break;

                    float lineH = Math.Min(TextLineHeight, inner.Bottom - y);
                    float widthFactor = ResolveLineWidthFactor(i, _lineCount);
                    MacRect lineRect = new(inner.X, y, Math.Max(12f, inner.Width * widthFactor), lineH);
                    DrawBone(canvas, lineRect, lineRadius, squircle: false, baseFill, transparent, highlightMid, highlightPeak);
                    y += TextLineHeight + TextLineGap;
                }
                break;
            }

            default: // RoundedRect
            {
                MacCornerRadius rectRadius = new(Math.Min(_cornerRadius, Math.Min(inner.Width, inner.Height) * 0.5f));
                DrawBone(canvas, inner, rectRadius, squircle: true, baseFill, transparent, highlightMid, highlightPeak);
                break;
            }
        }
    }

    private void DrawBone(
        IMacCanvas canvas,
        MacRect rect,
        MacCornerRadius radius,
        bool squircle,
        MacColor baseFill,
        MacColor transparent,
        MacColor highlightMid,
        MacColor highlightPeak)
    {
        if (rect.IsEmpty)
            return;

        // Soft bone backdrop
        canvas.DrawRoundRect(
            rect,
            radius,
            new MacSolidBrush(ApplyElementOpacity(baseFill)),
            squircle: squircle);

        if (!_isAnimated && _shimmerPhase <= 0.0001)
            return;

        // Smooth diagonal Apple shimmer band swept across the clipped bone
        float center = -0.45f + (float)_shimmerPhase * 1.90f;
        float halfBand = 0.38f;

        MacLinearGradientBrush shimmerBrush = new(
            new MacPoint(center - halfBand, 0.25f),
            new MacPoint(center + halfBand, 0.75f),
            new[]
            {
                new MacGradientStop(0.00f, ApplyElementOpacity(transparent)),
                new MacGradientStop(0.25f, ApplyElementOpacity(highlightMid)),
                new MacGradientStop(0.50f, ApplyElementOpacity(highlightPeak)),
                new MacGradientStop(0.75f, ApplyElementOpacity(highlightMid)),
                new MacGradientStop(1.00f, ApplyElementOpacity(transparent))
            });

        canvas.Save();
        canvas.ClipRoundRect(rect, radius, squircle: squircle);
        canvas.DrawRect(rect, shimmerBrush);
        canvas.Restore();
    }

    private static float ResolveLineWidthFactor(int index, int count)
    {
        if (count == 1)
            return 0.85f;
        if (index == count - 1)
            return 0.66f;
        return (index % 3) switch
        {
            0 => 1.00f,
            1 => 0.94f,
            _ => 0.88f
        };
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ProgressBar;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Loading Placeholder";
    }

    public override string? GetAccessibilityValue() => "Loading";
}
