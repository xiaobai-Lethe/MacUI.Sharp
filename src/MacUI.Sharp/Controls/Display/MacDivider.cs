using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Crisp Apple macOS hairline separator supporting horizontal and vertical orientations
/// with an optional centered subtle text label (such as "OR" or section captions).
/// </summary>
public class MacDivider : MacElement
{
    private MacOrientation _orientation = MacOrientation.Horizontal;
    private string? _label;
    private MacColor? _color;
    private float _thickness = 1f;

    public MacDivider(MacOrientation orientation = MacOrientation.Horizontal, string? label = null)
    {
        _orientation = orientation;
        _label = label;
        IsHitTestVisible = false;
    }

    public MacOrientation Orientation
    {
        get => _orientation;
        set
        {
            if (_orientation == value) return;
            _orientation = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional centered subtle divider text rendered between two symmetric hairline segments
    /// when <see cref="Orientation"/> is <see cref="MacOrientation.Horizontal"/>.
    /// </summary>
    public string? Label
    {
        get => _label;
        set
        {
            if (string.Equals(_label, value, StringComparison.Ordinal)) return;
            _label = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional separator color override. Defaults to <see cref="MacTheme.SeparatorColor"/>.
    /// </summary>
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

    public float Thickness
    {
        get => _thickness;
        set
        {
            float clamped = Math.Max(0.5f, value);
            if (Math.Abs(_thickness - clamped) < 0.001f) return;
            _thickness = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);

        if (_orientation == MacOrientation.Vertical)
        {
            float desiredW = Math.Max(_thickness, 1f);
            float desiredH = float.IsInfinity(inner.Height) ? 16f : inner.Height;
            return new MacSize(desiredW + Padding.Horizontal, desiredH + Padding.Vertical);
        }

        if (!string.IsNullOrWhiteSpace(_label))
        {
            MacTextStyle style = CreateLabelStyle(EffectiveTheme);
            float textW = MacTextMetrics.MeasureSingleLineWidth(_label!, style);
            float minW = textW + 40f;
            float desiredW = float.IsInfinity(inner.Width) ? minW : Math.Max(inner.Width, textW + 16f);
            float desiredH = Math.Max(_thickness, 16f);
            return new MacSize(desiredW + Padding.Horizontal, desiredH + Padding.Vertical);
        }

        float lineW = float.IsInfinity(inner.Width) ? 1f : inner.Width;
        float lineH = Math.Max(_thickness, 1f);
        return new MacSize(lineW + Padding.Horizontal, lineH + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacColor lineColor = ApplyElementOpacity(_color ?? theme.SeparatorColor);

        if (_orientation == MacOrientation.Vertical)
        {
            float midX = inner.CenterX;
            canvas.DrawLine(
                new MacPoint(midX, inner.Top),
                new MacPoint(midX, inner.Bottom),
                lineColor,
                _thickness,
                roundCap: false);
            return;
        }

        float midY = inner.CenterY;

        if (!string.IsNullOrWhiteSpace(_label))
        {
            MacTextStyle style = CreateLabelStyle(theme);
            float maxTextW = Math.Max(0f, inner.Width - 20f);
            MacSize measured = canvas.MeasureText(_label!, style, maxTextW);
            float gap = 10f;
            float halfText = Math.Min(measured.Width * 0.5f, Math.Max(0f, (inner.Width * 0.5f) - gap));

            float leftEnd = inner.CenterX - halfText - gap;
            float rightStart = inner.CenterX + halfText + gap;

            if (leftEnd > inner.Left + 0.5f)
            {
                canvas.DrawLine(
                    new MacPoint(inner.Left, midY),
                    new MacPoint(leftEnd, midY),
                    lineColor,
                    _thickness,
                    roundCap: false);
            }

            if (rightStart < inner.Right - 0.5f)
            {
                canvas.DrawLine(
                    new MacPoint(rightStart, midY),
                    new MacPoint(inner.Right, midY),
                    lineColor,
                    _thickness,
                    roundCap: false);
            }

            canvas.DrawText(_label!, inner, style);
            return;
        }

        canvas.DrawLine(
            new MacPoint(inner.Left, midY),
            new MacPoint(inner.Right, midY),
            lineColor,
            _thickness,
            roundCap: false);
    }

    private MacTextStyle CreateLabelStyle(MacTheme theme) =>
        theme.Typography.GetStyle(
            MacTypographyRole.Subheadline,
            ApplyElementOpacity(theme.SecondaryLabelColor),
            MacTextAlignment.Center) with
        {
            FontSize = 11f,
            Weight = MacFontWeight.Medium,
            LetterSpacing = 0.25f,
            VerticalAlignment = MacVerticalAlignment.Center
        };

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Separator;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_label))
            return _label!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Divider";
    }
}
