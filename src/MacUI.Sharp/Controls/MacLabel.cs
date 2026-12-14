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
    private MacFontSlant _fontSlant = MacFontSlant.Upright;
    private MacTextDecorations _textDecorations = MacTextDecorations.None;
    private MacFlowDirection _flowDirection = MacFlowDirection.Auto;
    private string? _openTypeFeatures;
    private MacColor? _decorationColor;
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

    /// <summary>
    /// Font posture / slant (<see cref="MacFontSlant.Upright"/>, <see cref="MacFontSlant.Italic"/>, or <see cref="MacFontSlant.Oblique"/>).
    /// </summary>
    public MacFontSlant FontSlant
    {
        get => _fontSlant;
        set
        {
            if (_fontSlant == value) return;
            _fontSlant = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Composable text decorations (<see cref="MacTextDecorations.Underline"/>, <see cref="MacTextDecorations.Strikethrough"/>, <see cref="MacTextDecorations.Overline"/>).
    /// </summary>
    public MacTextDecorations TextDecorations
    {
        get => _textDecorations;
        set
        {
            if (_textDecorations == value) return;
            _textDecorations = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Base Unicode BiDi writing direction (<see cref="MacFlowDirection.Auto"/> detects from the first strong character).
    /// </summary>
    public MacFlowDirection FlowDirection
    {
        get => _flowDirection;
        set
        {
            if (_flowDirection == value) return;
            _flowDirection = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional comma-separated OpenType feature tags (for example <c>"tnum,liga,zero"</c> or <c>"-liga,+smcp"</c>).
    /// </summary>
    public string? OpenTypeFeatures
    {
        get => _openTypeFeatures;
        set
        {
            if (string.Equals(_openTypeFeatures, value, StringComparison.Ordinal)) return;
            _openTypeFeatures = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional override color for <see cref="TextDecorations"/> lines (defaults to the resolved text color when <see langword="null"/>).
    /// </summary>
    public MacColor? DecorationColor
    {
        get => _decorationColor;
        set
        {
            if (_decorationColor == value) return;
            _decorationColor = value;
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
        MacColor? resolvedDecorationColor = _decorationColor.HasValue
            ? ApplyElementOpacity(_decorationColor.Value)
            : (MacColor?)null;

        MacTextStyle style = theme.Typography.GetStyle(_role, resolvedColor, _textAlignment);
        return style with
        {
            Weight = _fontWeight ?? style.Weight,
            FontSize = _fontSize ?? style.FontSize,
            VerticalAlignment = _verticalAlignment,
            WordWrap = _wordWrap,
            Trimming = _wordWrap ? MacTextTrimming.None : MacTextTrimming.CharacterEllipsis,
            Slant = _fontSlant,
            Decorations = _textDecorations,
            FlowDirection = _flowDirection,
            OpenTypeFeatures = _openTypeFeatures,
            DecorationColor = resolvedDecorationColor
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
