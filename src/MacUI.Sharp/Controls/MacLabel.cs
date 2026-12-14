using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Semantic Apple HIG typography label supporting macOS roles, secondary/tertiary hierarchy,
/// custom overrides, alignment, and optional word wrapping.
/// </summary>
public class MacLabel : MacElement
{
    private string _text = string.Empty;
    private MacTypographyRole _role = MacTypographyRole.Body;
    private MacColor? _color;
    private MacFontWeight? _fontWeight;
    private float? _fontSize;
    private MacTextAlignment _textAlignment = MacTextAlignment.Start;
    private MacVerticalAlignment _verticalAlignment = MacVerticalAlignment.Center;
    private bool _wordWrap;
    private bool _isSecondary;
    private bool _isTertiary;

    public MacLabel(string text = "", MacTypographyRole role = MacTypographyRole.Body)
    {
        _text = text ?? string.Empty;
        _role = role;
        IsHitTestVisible = false;
    }

    public string Text
    {
        get => _text;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_text, next, StringComparison.Ordinal)) return;
            _text = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacTypographyRole Role
    {
        get => _role;
        set
        {
            if (_role == value) return;
            _role = value;
            InvalidateMeasure();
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

    public MacFontWeight? FontWeight
    {
        get => _fontWeight;
        set
        {
            if (_fontWeight == value) return;
            _fontWeight = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float? FontSize
    {
        get => _fontSize;
        set
        {
            if (_fontSize == value) return;
            _fontSize = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacTextAlignment TextAlignment
    {
        get => _textAlignment;
        set
        {
            if (_textAlignment == value) return;
            _textAlignment = value;
            InvalidateVisual();
        }
    }

    public new MacVerticalAlignment VerticalAlignment
    {
        get => _verticalAlignment;
        set
        {
            if (_verticalAlignment == value) return;
            _verticalAlignment = value;
            InvalidateVisual();
        }
    }

    public bool WordWrap
    {
        get => _wordWrap;
        set
        {
            if (_wordWrap == value) return;
            _wordWrap = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool IsSecondary
    {
        get => _isSecondary;
        set
        {
            if (_isSecondary == value) return;
            _isSecondary = value;
            if (value) _isTertiary = false;
            InvalidateVisual();
        }
    }

    public bool IsTertiary
    {
        get => _isTertiary;
        set
        {
            if (_isTertiary == value) return;
            _isTertiary = value;
            if (value) _isSecondary = false;
            InvalidateVisual();
        }
    }

    public MacTextStyle ResolveTextStyle()
    {
        MacTheme theme = EffectiveTheme;
        MacColor resolvedColor = _color
            ?? (_isTertiary
                ? theme.TertiaryLabelColor
                : _isSecondary
                    ? theme.SecondaryLabelColor
                    : theme.LabelColor);

        resolvedColor = ApplyElementOpacity(resolvedColor);

        MacTextStyle style = theme.Typography.GetStyle(_role, resolvedColor, _textAlignment);
        return style with
        {
            Weight = _fontWeight ?? style.Weight,
            FontSize = _fontSize ?? style.FontSize,
            VerticalAlignment = _verticalAlignment,
            WordWrap = _wordWrap,
            Trimming = _wordWrap ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis
        };
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        MacTextStyle style = ResolveTextStyle();
        MacSize measured = MacTextMetrics.Measure(_text, style, inner.Width);
        return new MacSize(measured.Width + Padding.Horizontal, measured.Height + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (string.IsNullOrEmpty(_text))
            return;

        MacRect textRect = Bounds.Deflate(Padding);
        if (textRect.IsEmpty)
            return;

        canvas.DrawText(_text, textRect, ResolveTextStyle());
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Text;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_text))
            return _text;
        return Name ?? string.Empty;
    }

    public override string? GetAccessibilityValue() => _text;
}
