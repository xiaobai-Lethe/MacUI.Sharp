using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Iconic Apple macOS Spotlight &amp; Mail thin vertical-bar relevance meter (<c>NSLevelIndicator</c> relevancy style).
/// </summary>
public class MacRelevanceIndicator : MacElement
{
    private double _value = 0.5d;
    private int _barCount = 16;
    private float _barWidth = 2f;
    private float _barGap = 2f;
    private MacColor? _activeColor;
    private MacColor? _inactiveColor;

    public MacRelevanceIndicator(double value = 0.5d, int barCount = 16)
    {
        _value = MathHelper.Clamp(value, 0d, 1d);
        _barCount = Math.Max(1, barCount);
        Height = 14f;
        IsHitTestVisible = false;
    }

    /// <summary>
    /// Normalized relevance score in <c>[0, 1]</c>.
    /// </summary>
    public double Value
    {
        get => _value;
        set
        {
            double clamped = MathHelper.Clamp(value, 0d, 1d);
            if (MathHelper.Approximately(_value, clamped)) return;
            _value = clamped;
            InvalidateVisual();
        }
    }

    public int BarCount
    {
        get => _barCount;
        set
        {
            int clamped = Math.Max(1, value);
            if (_barCount == clamped) return;
            _barCount = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float BarWidth
    {
        get => _barWidth;
        set
        {
            float clamped = Math.Max(1f, value);
            if (MathHelper.Approximately(_barWidth, clamped)) return;
            _barWidth = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float BarGap
    {
        get => _barGap;
        set
        {
            float clamped = Math.Max(0.5f, value);
            if (MathHelper.Approximately(_barGap, clamped)) return;
            _barGap = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacColor? ActiveColor
    {
        get => _activeColor;
        set
        {
            if (_activeColor == value) return;
            _activeColor = value;
            InvalidateVisual();
        }
    }

    public MacColor? InactiveColor
    {
        get => _inactiveColor;
        set
        {
            if (_inactiveColor == value) return;
            _inactiveColor = value;
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = _barCount * _barWidth + Math.Max(0, _barCount - 1) * _barGap;
        float h = Height ?? 14f;
        return new MacSize(w + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty || _barCount <= 0)
            return;

        float naturalW = _barCount * _barWidth + Math.Max(0, _barCount - 1) * _barGap;
        float scaleX = naturalW > inner.Width && naturalW > 0f ? inner.Width / naturalW : 1f;
        float barW = Math.Max(1f, _barWidth * scaleX);
        float gap = _barGap * scaleX;
        float barH = Math.Min(inner.Height, Height ?? 14f);
        float y = inner.Y + (inner.Height - barH) * 0.5f;
        MacCornerRadius radius = new(barW * 0.5f);

        MacColor activeBase = _activeColor ?? (theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.78)
            : MacColor.FromRgba(0, 0, 0, 0.62));
        MacColor inactiveBase = _inactiveColor ?? (theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.14)
            : MacColor.FromRgba(0, 0, 0, 0.11));

        double exactFilled = _value * _barCount;
        float step = barW + gap;

        for (int i = 0; i < _barCount; i++)
        {
            float x = inner.X + i * step;
            MacRect barRect = new(x, y, barW, barH);
            double fillAmount = MathHelper.Clamp(exactFilled - i, 0d, 1d);

            if (fillAmount <= 0.001d)
            {
                canvas.DrawRoundRect(
                    barRect,
                    radius,
                    new MacSolidBrush(ApplyElementOpacity(inactiveBase)),
                    squircle: false);
            }
            else if (fillAmount >= 0.999d)
            {
                // Subtle AppKit relevancy vertical sheen across active thin bars
                MacColor barTop = activeBase.Lighten(8);
                MacColor barBottom = activeBase;
                canvas.DrawRoundRect(
                    barRect,
                    radius,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(barTop), ApplyElementOpacity(barBottom)),
                    squircle: false);
            }
            else
            {
                MacColor blended = MacColor.Lerp(inactiveBase, activeBase, fillAmount);
                canvas.DrawRoundRect(
                    barRect,
                    radius,
                    new MacSolidBrush(ApplyElementOpacity(blended)),
                    squircle: false);
            }
        }
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ProgressBar;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Relevance";
    }

    public override string? GetAccessibilityValue() =>
        string.Format(CultureInfo.InvariantCulture, "{0}%", (int)Math.Round(_value * 100d));
}
