using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Versatile decorative container providing a customizable background brush, hairline or thick border,
/// Apple Squircle or circular corner rounding, and optional outer/inset box shadow around a single child.
/// </summary>
public class MacBorder : MacElement
{
    private MacElement? _content;
    private MacBrush? _background;
    private MacColor? _borderColor;
    private float _borderThickness = 1f;
    private MacCornerRadius _cornerRadius = MacCornerRadius.Zero;
    private bool _useSquircle = true;
    private MacBoxShadow? _shadow;

    public MacBorder(MacElement? content = null)
    {
        if (content != null)
        {
            Content = content;
        }
    }

    public MacElement? Content
    {
        get => _content;
        set
        {
            if (ReferenceEquals(_content, value)) return;
            if (_content != null) RemoveChild(_content);
            _content = value;
            if (_content != null) AddChild(_content);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacBrush? Background
    {
        get => _background;
        set
        {
            if (Equals(_background, value)) return;
            _background = value;
            InvalidateVisual();
        }
    }

    public MacColor? BorderColor
    {
        get => _borderColor;
        set
        {
            if (_borderColor == value) return;
            _borderColor = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float BorderThickness
    {
        get => _borderThickness;
        set
        {
            float clamped = Math.Max(0f, value);
            if (Math.Abs(_borderThickness - clamped) < 0.001f) return;
            _borderThickness = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacCornerRadius CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (_cornerRadius == value) return;
            _cornerRadius = value;
            InvalidateVisual();
        }
    }

    public bool UseSquircle
    {
        get => _useSquircle;
        set
        {
            if (_useSquircle == value) return;
            _useSquircle = value;
            InvalidateVisual();
        }
    }

    public MacBoxShadow? Shadow
    {
        get => _shadow;
        set
        {
            if (_shadow == value) return;
            _shadow = value;
            InvalidateVisual();
        }
    }

    private MacThickness ComputeTotalInset()
    {
        float b = _borderColor.HasValue && _borderThickness > 0f ? _borderThickness : 0f;
        return new MacThickness(
            Padding.Left + b,
            Padding.Top + b,
            Padding.Right + b,
            Padding.Bottom + b);
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacThickness inset = ComputeTotalInset();
        MacSize inner = availableSize.Deflate(inset);

        if (_content != null && _content.IsVisible)
        {
            MacSize measured = _content.Measure(inner);
            return new MacSize(measured.Width + inset.Horizontal, measured.Height + inset.Vertical);
        }

        float contentW = 0f;
        float contentH = 0f;
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (!child.IsVisible) continue;
            MacSize measured = child.Measure(inner);
            if (measured.Width > contentW) contentW = measured.Width;
            if (measured.Height > contentH) contentH = measured.Height;
        }

        return new MacSize(contentW + inset.Horizontal, contentH + inset.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(ComputeTotalInset());

        if (_content != null && _content.IsVisible)
        {
            _content.Arrange(inner);
            return;
        }

        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i].IsVisible)
                Children[i].Arrange(inner);
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        if (_shadow.HasValue)
        {
            MacBoxShadow rawShadow = _shadow.Value;
            MacBoxShadow effectiveShadow = rawShadow with { Color = ApplyElementOpacity(rawShadow.Color) };
            canvas.DrawShadow(Bounds, _cornerRadius, effectiveShadow, squircle: _useSquircle);
        }

        MacBrush? fill = ApplyBrushOpacity(_background);
        MacColor? stroke = _borderColor.HasValue && _borderThickness > 0f
            ? ApplyElementOpacity(_borderColor.Value)
            : (MacColor?)null;

        if (fill is null && !stroke.HasValue)
            return;

        if (_cornerRadius.MaxRadius > 0.001f)
        {
            canvas.DrawRoundRect(
                Bounds,
                _cornerRadius,
                fill,
                stroke,
                _borderThickness,
                squircle: _useSquircle);
        }
        else
        {
            canvas.DrawRect(Bounds, fill, stroke, _borderThickness);
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (ClipToBounds && _cornerRadius.MaxRadius > 0.001f)
        {
            canvas.Save();
            try
            {
                canvas.ClipRoundRect(Bounds, _cornerRadius, squircle: _useSquircle);
                base.RenderChildren(canvas);
            }
            finally
            {
                canvas.Restore();
            }

            return;
        }

        base.RenderChildren(canvas);
    }

    private MacBrush? ApplyBrushOpacity(MacBrush? brush)
    {
        if (brush is null)
            return null;

        if (EffectiveOpacity >= 0.999f)
            return brush;

        if (brush is MacSolidBrush solid)
        {
            return new MacSolidBrush(ApplyElementOpacity(solid.Color));
        }

        if (brush is MacLinearGradientBrush gradient)
        {
            var stops = new MacGradientStop[gradient.Stops.Count];
            for (int i = 0; i < gradient.Stops.Count; i++)
            {
                MacGradientStop stop = gradient.Stops[i];
                stops[i] = new MacGradientStop(stop.Offset, ApplyElementOpacity(stop.Color));
            }

            return new MacLinearGradientBrush(gradient.StartPoint, gradient.EndPoint, stops);
        }

        return brush;
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Border";
    }
}
