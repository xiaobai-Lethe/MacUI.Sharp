using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Semantic macOS text element inspired by Devolutions <c>SearchHighlightTextBlock</c> that renders
/// authentic Apple macOS Find yellow (<c>#FFE500</c> in Light, <c>#D4A100</c> in Dark) rounded highlight
/// capsules behind every case-insensitive match of <see cref="HighlightQuery"/>.
/// </summary>
public class MacSearchHighlightText : MacElement
{
    private readonly struct MatchSpan
    {
        public readonly int Start;
        public readonly int Length;
        public int End => Start + Length;

        public MatchSpan(int start, int length)
        {
            Start = start;
            Length = length;
        }
    }

    private string _text = string.Empty;
    private string _highlightQuery = string.Empty;
    private MacTypographyRole _role = MacTypographyRole.Body;
    private MacColor? _highlightColor;
    private MacColor? _color;
    private MacFontSlant _fontSlant = MacFontSlant.Upright;
    private MacTextDecorations _textDecorations = MacTextDecorations.None;
    private MacFlowDirection _flowDirection = MacFlowDirection.Auto;
    private string? _openTypeFeatures;
    private MacColor? _decorationColor;
    private MacTextAlignment _textAlignment = MacTextAlignment.Start;
    private MacVerticalAlignment _verticalAlignment = MacVerticalAlignment.Center;
    private bool _wordWrap;

    public MacSearchHighlightText(
        string text = "",
        string highlightQuery = "",
        MacTypographyRole role = MacTypographyRole.Body)
    {
        _text = text ?? string.Empty;
        _highlightQuery = highlightQuery ?? string.Empty;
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

    public string HighlightQuery
    {
        get => _highlightQuery;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_highlightQuery, next, StringComparison.Ordinal)) return;
            _highlightQuery = next;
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

    public MacColor? HighlightColor
    {
        get => _highlightColor;
        set
        {
            if (_highlightColor == value) return;
            _highlightColor = value;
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

    public int MatchCount
    {
        get
        {
            if (string.IsNullOrEmpty(_text) || string.IsNullOrEmpty(_highlightQuery))
                return 0;

            string normalized = MacInputHelpers.NormalizeLineEndings(_text);
            int count = 0;
            int cursor = 0;
            while (cursor <= normalized.Length - _highlightQuery.Length)
            {
                int found = normalized.IndexOf(_highlightQuery, cursor, StringComparison.OrdinalIgnoreCase);
                if (found < 0)
                    break;

                count++;
                cursor = found + _highlightQuery.Length;
            }

            return count;
        }
    }

    public MacColor ResolveHighlightColor(MacTheme theme) =>
        _highlightColor ?? (theme.IsDark ? MacColor.FromHex("#D4A100") : MacColor.FromHex("#FFE500"));

    public MacTextStyle ResolveTextStyle()
    {
        MacTheme theme = EffectiveTheme;
        MacColor resolvedColor = ApplyElementOpacity(_color ?? theme.LabelColor);
        MacColor? resolvedDecorationColor = _decorationColor.HasValue
            ? ApplyElementOpacity(_decorationColor.Value)
            : (MacColor?)null;
        MacTextStyle baseStyle = theme.Typography.GetStyle(_role, resolvedColor, _textAlignment);
        return baseStyle with
        {
            VerticalAlignment = _verticalAlignment,
            WordWrap = _wordWrap,
            Trimming = MacTextTrimming.None,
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
        if (string.IsNullOrEmpty(_text) || Bounds.IsEmpty)
            return;

        MacRect textRect = Bounds.Deflate(Padding);
        if (textRect.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = ResolveTextStyle();
        float lineHeight = style.LineHeight > 0f ? style.LineHeight : style.FontSize * 1.32f;

        string normalized = MacInputHelpers.NormalizeLineEndings(_text);
        List<MacTextLineSpan> lines = MacInputHelpers.BuildVisualLines(normalized, textRect.Width, style, _wordWrap);
        List<MatchSpan> matches = FindMatches(normalized, _highlightQuery);

        float totalHeight = lines.Count * lineHeight;
        float blockTop = _verticalAlignment switch
        {
            MacVerticalAlignment.Top => textRect.Top,
            MacVerticalAlignment.Bottom => textRect.Bottom - totalHeight,
            _ => textRect.Top + (textRect.Height - totalHeight) * 0.5f
        };

        MacColor capsuleFill = ApplyElementOpacity(ResolveHighlightColor(theme));
        MacColor capsuleStroke = ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.24 : 0.10));

        MacTextStyle lineStyle = style with
        {
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        for (int lineIdx = 0; lineIdx < lines.Count; lineIdx++)
        {
            MacTextLineSpan span = lines[lineIdx];
            string lineText = span.Length > 0 ? normalized.Substring(span.StartIndex, span.Length) : string.Empty;
            if (lineText.Length == 0)
                continue;

            float lineWidth = MacInputHelpers.MeasureLineWidth(canvas, lineText, lineStyle);
            float lineOffsetX = MacInputHelpers.ComputeLineAlignmentOffsetX(textRect.Width, lineWidth, _textAlignment);
            float lineX = textRect.X + lineOffsetX;
            float lineY = blockTop + lineIdx * lineHeight;

            // 1. Draw rounded macOS Find yellow highlight capsules behind every match overlapping this line
            for (int m = 0; m < matches.Count; m++)
            {
                MatchSpan match = matches[m];
                if (match.End <= span.StartIndex || match.Start >= span.EndIndex)
                    continue;

                int overlapStart = Math.Max(match.Start, span.StartIndex) - span.StartIndex;
                int overlapEnd = Math.Min(match.End, span.EndIndex) - span.StartIndex;
                if (overlapEnd <= overlapStart)
                    continue;

                float x0 = MacInputHelpers.MeasurePrefixWidth(canvas, lineText, overlapStart, lineStyle);
                float x1 = MacInputHelpers.MeasurePrefixWidth(canvas, lineText, overlapEnd, lineStyle);
                float capsuleW = Math.Max(4f, x1 - x0);
                float capsuleH = Math.Min(lineHeight, style.FontSize * 1.28f);
                float capsuleY = lineY + (lineHeight - capsuleH) * 0.5f;

                MacRect capsuleRect = new(
                    lineX + x0 - 1.5f,
                    capsuleY,
                    capsuleW + 3f,
                    capsuleH);

                canvas.DrawRoundRect(
                    capsuleRect,
                    new MacCornerRadius(3.5f),
                    new MacSolidBrush(capsuleFill),
                    stroke: capsuleStroke,
                    strokeWidth: 0.6f,
                    squircle: false);
            }

            // 2. Draw text cleanly on top of the highlight capsules
            MacRect lineRect = new(lineX, lineY, Math.Max(textRect.Width - lineOffsetX, lineWidth + 4f), lineHeight);
            canvas.DrawText(lineText, lineRect, lineStyle);
        }
    }

    private static List<MatchSpan> FindMatches(string source, string query)
    {
        var results = new List<MatchSpan>();
        if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(query))
            return results;

        int cursor = 0;
        while (cursor <= source.Length - query.Length)
        {
            int found = source.IndexOf(query, cursor, StringComparison.OrdinalIgnoreCase);
            if (found < 0)
                break;

            results.Add(new MatchSpan(found, query.Length));
            cursor = found + query.Length;
        }

        return results;
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Text;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_text))
            return _text;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Highlighted Text";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => _text;
}
