using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Read-only selectable Apple macOS typography label supporting pointer drag selection,
/// double-click word selection, triple-click full selection, keyboard selection shortcuts
/// (<c>Ctrl/Cmd+A</c>, <c>Ctrl/Cmd+C</c>, <c>Shift+Arrows</c>), and translucent macOS selection highlights.
/// </summary>
public class MacSelectableText : MacElement
{
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private string _text = string.Empty;
    private MacTypographyRole _role = MacTypographyRole.Body;
    private MacColor? _color;
    private MacFontSlant _fontSlant = MacFontSlant.Upright;
    private MacTextDecorations _textDecorations = MacTextDecorations.None;
    private MacFlowDirection _flowDirection = MacFlowDirection.Auto;
    private string? _openTypeFeatures;
    private MacColor? _decorationColor;
    private MacTextAlignment _textAlignment = MacTextAlignment.Start;
    private MacVerticalAlignment _verticalAlignment = MacVerticalAlignment.Center;
    private bool _wordWrap;
    private MacTextSelection _selection = MacTextSelection.Empty;
    private bool _isDraggingSelection;

    public event Action<MacTextSelection>? SelectionChanged;

    public MacSelectableText(string text = "", MacTypographyRole role = MacTypographyRole.Body)
    {
        _text = MacInputHelpers.NormalizeLineEndings(text);
        _role = role;
        IsFocusable = true;
        Cursor = MacCursorType.IBeam;
    }

    public string Text
    {
        get => _text;
        set
        {
            string next = MacInputHelpers.NormalizeLineEndings(value);
            if (string.Equals(_text, next, StringComparison.Ordinal)) return;
            _text = next;
            MacTextSelection clamped = _selection.Clamp(_text.Length);
            if (_selection != clamped)
            {
                _selection = clamped;
                SelectionChanged?.Invoke(_selection);
            }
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

    public MacTextSelection Selection
    {
        get => _selection;
        set
        {
            MacTextSelection clamped = value.Clamp(_text.Length);
            if (_selection == clamped) return;
            _selection = clamped;
            InvalidateVisual();
            SelectionChanged?.Invoke(_selection);
        }
    }

    public string SelectedText => _selection.GetSelectedText(_text);

    public void SelectAll()
    {
        Selection = MacTextSelection.SelectAll(_text);
    }

    public void ClearSelection()
    {
        Selection = MacTextSelection.Empty;
    }

    public void Copy()
    {
        if (_selection.IsEmpty)
            return;

        string selected = SelectedText;
        if (selected.Length == 0)
            return;

        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard).SetText(selected);
    }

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

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int hitIndex = HitTestCharacterIndex(e.Position);

        if (e.ClickCount >= 3)
        {
            _isDraggingSelection = false;
            SelectAll();
        }
        else if (e.ClickCount == 2)
        {
            _isDraggingSelection = false;
            Selection = MacInputHelpers.SelectWordRange(_text, hitIndex);
        }
        else if (MacInputHelpers.HasShiftModifier(e.Modifiers))
        {
            _isDraggingSelection = true;
            Selection = _selection.ExtendTo(hitIndex);
        }
        else
        {
            _isDraggingSelection = true;
            Selection = MacTextSelection.CaretAt(hitIndex);
        }

        e.Handled = true;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!_isDraggingSelection || !IsEnabled)
            return;

        int hitIndex = HitTestCharacterIndex(e.Position);
        Selection = _selection.ExtendTo(hitIndex);
        e.Handled = true;
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isDraggingSelection)
        {
            _isDraggingSelection = false;
            e.Handled = true;
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_isDraggingSelection)
        {
            _isDraggingSelection = false;
            InvalidateVisual();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        bool primary = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

        if (primary)
        {
            if (e.Key == MacKey.A)
            {
                SelectAll();
                e.Handled = true;
                return;
            }

            if (e.Key == MacKey.C)
            {
                Copy();
                e.Handled = true;
                return;
            }
        }

        switch (e.Key)
        {
            case MacKey.Left:
                if (shift)
                    Selection = _selection.ExtendTo(Math.Max(0, _selection.Caret - 1));
                else if (!_selection.IsEmpty)
                    Selection = _selection.CollapseToStart();
                else
                    Selection = MacTextSelection.CaretAt(Math.Max(0, _selection.Caret - 1));
                e.Handled = true;
                break;

            case MacKey.Right:
                if (shift)
                    Selection = _selection.ExtendTo(Math.Min(_text.Length, _selection.Caret + 1));
                else if (!_selection.IsEmpty)
                    Selection = _selection.CollapseToEnd();
                else
                    Selection = MacTextSelection.CaretAt(Math.Min(_text.Length, _selection.Caret + 1));
                e.Handled = true;
                break;

            case MacKey.Home:
                Selection = shift ? _selection.ExtendTo(0) : MacTextSelection.CaretAt(0);
                e.Handled = true;
                break;

            case MacKey.End:
                Selection = shift ? _selection.ExtendTo(_text.Length) : MacTextSelection.CaretAt(_text.Length);
                e.Handled = true;
                break;

            case MacKey.Escape:
                ClearSelection();
                e.Handled = true;
                break;
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (!isFocused)
            _isDraggingSelection = false;

        InvalidateVisual();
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

        List<MacTextLineSpan> lines = MacInputHelpers.BuildVisualLines(_text, textRect.Width, style, _wordWrap);
        float totalHeight = lines.Count * lineHeight;
        float blockTop = _verticalAlignment switch
        {
            MacVerticalAlignment.Top => textRect.Top,
            MacVerticalAlignment.Bottom => textRect.Bottom - totalHeight,
            _ => textRect.Top + (textRect.Height - totalHeight) * 0.5f
        };

        MacTextStyle lineStyle = style with
        {
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        MacColor selectionFill = ApplyElementOpacity(MacInputHelpers.ResolveSelectionHighlightColor(theme, IsFocused));

        for (int lineIdx = 0; lineIdx < lines.Count; lineIdx++)
        {
            MacTextLineSpan span = lines[lineIdx];
            string lineText = span.Length > 0 ? _text.Substring(span.StartIndex, span.Length) : string.Empty;
            float lineWidth = MacInputHelpers.MeasureLineWidth(canvas, lineText, lineStyle);
            float lineOffsetX = MacInputHelpers.ComputeLineAlignmentOffsetX(textRect.Width, lineWidth, _textAlignment);
            float lineX = textRect.X + lineOffsetX;
            float lineY = blockTop + lineIdx * lineHeight;

            // 1. Translucent macOS selection highlight behind selected characters
            if (!_selection.IsEmpty)
            {
                int lineSelStart = Math.Max(_selection.Start, span.StartIndex);
                int lineSelEnd = Math.Min(_selection.End, span.EndIndex);

                if (lineSelEnd > lineSelStart)
                {
                    int relStart = MathHelper.Clamp(lineSelStart - span.StartIndex, 0, lineText.Length);
                    int relEnd = MathHelper.Clamp(lineSelEnd - span.StartIndex, 0, lineText.Length);
                    float x0 = MacInputHelpers.MeasurePrefixWidth(canvas, lineText, relStart, lineStyle);
                    float x1 = MacInputHelpers.MeasurePrefixWidth(canvas, lineText, relEnd, lineStyle);
                    float selW = Math.Max(3f, x1 - x0);
                    float selH = Math.Min(lineHeight, style.FontSize * 1.30f);
                    float selY = lineY + (lineHeight - selH) * 0.5f;

                    canvas.DrawRoundRect(
                        new MacRect(lineX + x0, selY, selW, selH),
                        new MacCornerRadius(3f),
                        new MacSolidBrush(selectionFill),
                        squircle: false);
                }
            }

            // 2. Render text line cleanly on top
            if (lineText.Length > 0)
            {
                MacRect lineRect = new(lineX, lineY, Math.Max(textRect.Width - lineOffsetX, lineWidth + 4f), lineHeight);
                canvas.DrawText(lineText, lineRect, lineStyle);
            }
        }
    }

    private int HitTestCharacterIndex(MacPoint point)
    {
        if (string.IsNullOrEmpty(_text))
            return 0;

        MacRect textRect = Bounds.Deflate(Padding);
        MacTextStyle style = ResolveTextStyle();
        float lineHeight = style.LineHeight > 0f ? style.LineHeight : style.FontSize * 1.32f;
        float layoutWidth = textRect.IsEmpty ? (Width ?? 300f) : textRect.Width;

        List<MacTextLineSpan> lines = MacInputHelpers.BuildVisualLines(_text, layoutWidth, style, _wordWrap);
        float totalHeight = lines.Count * lineHeight;
        float blockTop = _verticalAlignment switch
        {
            MacVerticalAlignment.Top => textRect.Top,
            MacVerticalAlignment.Bottom => textRect.Bottom - totalHeight,
            _ => textRect.Top + (textRect.Height - totalHeight) * 0.5f
        };

        int lineIdx = MathHelper.Clamp((int)Math.Floor((point.Y - blockTop) / lineHeight), 0, lines.Count - 1);
        MacTextLineSpan span = lines[lineIdx];
        if (span.Length == 0)
            return span.StartIndex;

        string lineText = _text.Substring(span.StartIndex, span.Length);
        float lineWidth = MacTextMetrics.MeasureSingleLineWidth(lineText, style);
        float lineOffsetX = MacInputHelpers.ComputeLineAlignmentOffsetX(layoutWidth, lineWidth, _textAlignment);
        float localX = point.X - (textRect.X + lineOffsetX);
        int col = MacTextMetrics.HitTestCaretIndex(lineText, localX, style);
        return span.StartIndex + col;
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
        return "Selectable Text";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => _text;
}
