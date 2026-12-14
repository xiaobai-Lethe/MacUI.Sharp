using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Multi-style inline rich text display control rendering composable <see cref="MacFormattedText"/>
/// spans with mixed font families, sizes, weights, slants, colors, rounded background pills,
/// text decorations, baseline-aligned superscripts/subscripts, Unicode BiDi flow direction,
/// interactive text selection, clipboard copy, and clickable link tags.
/// </summary>
public class MacRichTextBlock : MacElement
{
    private const float PillHorizontalPadding = 3f;
    private const float DragThresholdSquared = 9f; // 3 DIP drag dead-zone to distinguish link clicks from drag selection

    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private MacFormattedText _formattedText;
    private MacTextStyle? _baseStyle;
    private bool _wordWrap = true;
    private bool _isSelectable = true;
    private MacFlowDirection _flowDirection = MacFlowDirection.Auto;
    private MacTextAlignment _textAlignment = MacTextAlignment.Start;
    private float _lineSpacing = 4f;

    private MacTextSelection _selection = MacTextSelection.Empty;
    private bool _isDraggingSelection;
    private bool _hasDraggedSelection;
    private MacPoint _pressOrigin = MacPoint.Zero;
    private int _hoveredLinkSpanIndex = -1;
    private int _pressedLinkSpanIndex = -1;
    private object? _pressedLinkTag;

    // Cached multi-span line layout invalidated automatically on content/style/width/theme/font changes.
    private bool _layoutValid;
    private RichLayoutCache? _cachedLayout;
    private MacFormattedText? _cachedFormattedText;
    private MacTextSpan[] _cachedSpans = Array.Empty<MacTextSpan>();
    private MacTextStyle? _cachedBaseStyle;
    private MacTheme? _cachedTheme;
    private IMacTextMeasurer? _cachedMeasurer;
    private int _cachedFontRegistryRevision = -1;
    private bool _cachedWordWrap = true;
    private MacFlowDirection _cachedFlowDirection = MacFlowDirection.Auto;
    private float _cachedLineSpacing = 4f;
    private float _cachedMaxWidth = float.NaN;
    private float _lastArrangedWidth = float.NaN;

    /// <summary>
    /// Raised when the user clicks a span carrying a non-null <see cref="MacTextSpan.Tag"/>
    /// without performing a drag selection.
    /// </summary>
    public event Action<object>? LinkClicked;

    /// <summary>
    /// Raised whenever <see cref="SelectedText"/> changes due to pointer or keyboard selection updates.
    /// </summary>
    public event Action<string>? SelectionChanged;

    public MacRichTextBlock()
        : this(null)
    {
    }

    public MacRichTextBlock(MacFormattedText? formattedText)
    {
        _formattedText = formattedText ?? new MacFormattedText();
        IsFocusable = true;
        Cursor = MacCursorType.IBeam;
    }

    /// <summary>
    /// Multi-span formatted inline text sequence rendered by this control.
    /// </summary>
    public MacFormattedText FormattedText
    {
        get => _formattedText;
        set
        {
            MacFormattedText next = value ?? new MacFormattedText();
            bool referenceChanged = !ReferenceEquals(_formattedText, next);
            bool spansChanged = referenceChanged || !MatchesCachedSpans(next.Spans);
            _formattedText = next;

            if (!spansChanged)
                return;

            _hoveredLinkSpanIndex = -1;
            _pressedLinkSpanIndex = -1;
            _pressedLinkTag = null;
            _isDraggingSelection = false;
            _hasDraggedSelection = false;
            UpdateCursorForHover();

            ClampSelectionAfterContentChange();
            InvalidateLayoutAndMeasure();
        }
    }

    /// <summary>
    /// Optional base typography style inherited by all spans. Defaults to
    /// <see cref="MacTypography.Body"/> from <see cref="MacElement.EffectiveTheme"/> when <see langword="null"/>.
    /// </summary>
    public MacTextStyle? BaseStyle
    {
        get => _baseStyle;
        set
        {
            if (Equals(_baseStyle, value))
                return;

            _baseStyle = value;
            InvalidateLayoutAndMeasure();
        }
    }

    /// <summary>
    /// Controls whether inline spans wrap across multiple visual lines to fit available width.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool WordWrap
    {
        get => _wordWrap;
        set
        {
            if (_wordWrap == value)
                return;

            _wordWrap = value;
            InvalidateLayoutAndMeasure();
        }
    }

    /// <summary>
    /// Controls whether users can select text with the pointer or keyboard and copy to clipboard.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool IsSelectable
    {
        get => _isSelectable;
        set
        {
            if (_isSelectable == value)
                return;

            _isSelectable = value;
            IsFocusable = value;

            if (!value)
            {
                _isDraggingSelection = false;
                _hasDraggedSelection = false;
                SetSelection(MacTextSelection.Empty);
            }

            UpdateCursorForHover();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Base Unicode BiDi reading direction for paragraph alignment and span ordering.
    /// Defaults to <see cref="MacFlowDirection.Auto"/>.
    /// </summary>
    public MacFlowDirection FlowDirection
    {
        get => _flowDirection;
        set
        {
            if (_flowDirection == value)
                return;

            _flowDirection = value;
            InvalidateLayoutAndMeasure();
        }
    }

    /// <summary>
    /// Horizontal alignment of wrapped lines within the control's padded content box.
    /// Defaults to <see cref="MacTextAlignment.Start"/>.
    /// </summary>
    public MacTextAlignment TextAlignment
    {
        get => _textAlignment;
        set
        {
            if (_textAlignment == value)
                return;

            _textAlignment = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Extra vertical spacing (in DIP) inserted between consecutive visual lines.
    /// Defaults to <c>4</c>.
    /// </summary>
    public float LineSpacing
    {
        get => _lineSpacing;
        set
        {
            float sanitized = float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(0f, value);
            if (MathHelper.Approximately(_lineSpacing, sanitized))
                return;

            _lineSpacing = sanitized;
            InvalidateLayoutAndMeasure();
        }
    }

    /// <summary>
    /// Gets or sets the current character selection range over <see cref="MacFormattedText.PlainText"/>.
    /// </summary>
    public MacTextSelection Selection
    {
        get
        {
            if (!_isSelectable)
                return MacTextSelection.Empty;

            return _selection.Clamp(GetPlainTextLength());
        }
        set => SetSelection(value);
    }

    /// <summary>
    /// Currently selected plain text, or an empty string when no selection is active.
    /// </summary>
    public string SelectedText
    {
        get
        {
            if (!_isSelectable || _selection.IsEmpty)
                return string.Empty;

            string plain = _formattedText.PlainText;
            MacTextSelection clamped = _selection.Clamp(plain.Length);
            return clamped.GetSelectedText(plain);
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> when <see cref="IsSelectable"/> is enabled and at least one character is selected.
    /// </summary>
    public bool HasSelection
    {
        get
        {
            if (!_isSelectable || _selection.IsEmpty)
                return false;

            int len = GetPlainTextLength();
            return !_selection.Clamp(len).IsEmpty;
        }
    }

    /// <summary>
    /// Explicitly invalidates the cached multi-span line layout after mutating <see cref="FormattedText"/> in place.
    /// </summary>
    public void InvalidateTextLayout()
    {
        ClampSelectionAfterContentChange();
        InvalidateLayoutAndMeasure();
    }

    /// <summary>
    /// Selects all plain text across every span when <see cref="IsSelectable"/> is <see langword="true"/>.
    /// </summary>
    public void SelectAll()
    {
        if (!_isSelectable)
            return;

        SetSelection(MacTextSelection.SelectAll(_formattedText.PlainText));
    }

    /// <summary>
    /// Clears any active text selection.
    /// </summary>
    public void ClearSelection()
    {
        SetSelection(MacTextSelection.Empty);
    }

    /// <summary>
    /// Copies <see cref="SelectedText"/> to the active window clipboard when a non-empty selection exists.
    /// </summary>
    public void Copy()
    {
        if (!_isSelectable)
            return;

        string selected = SelectedText;
        if (selected.Length == 0)
            return;

        ResolveClipboard().SetText(selected);
    }

    /// <summary>
    /// Resolves the effective base <see cref="MacTextStyle"/> used for spans when no per-span override is set.
    /// </summary>
    public MacTextStyle ResolveBaseStyle() => ResolveBaseStyle(EffectiveTheme);

    public override void OnPointerEntered(MacPointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (!IsEnabled || _isDraggingSelection)
            return;

        int hoveredLink = HitTestLinkSpanIndex(e.Position);
        if (hoveredLink != _hoveredLinkSpanIndex)
        {
            _hoveredLinkSpanIndex = hoveredLink;
            InvalidateVisual();
        }

        UpdateCursorForHover();
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_isDraggingSelection)
            return;

        if (_hoveredLinkSpanIndex >= 0)
        {
            _hoveredLinkSpanIndex = -1;
            InvalidateVisual();
        }

        UpdateCursorForHover();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int linkSpanIndex = HitTestLinkSpanIndex(e.Position);
        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

        _pressOrigin = e.Position;
        _hasDraggedSelection = false;

        if (linkSpanIndex >= 0 && e.ClickCount == 1 && !shift)
        {
            _pressedLinkSpanIndex = linkSpanIndex;
            _pressedLinkTag = GetSpanTag(linkSpanIndex);
        }
        else
        {
            _pressedLinkSpanIndex = -1;
            _pressedLinkTag = null;
        }

        if (_isSelectable)
        {
            int hitIndex = HitTestCharacterIndex(e.Position);

            if (e.ClickCount >= 3)
            {
                _isDraggingSelection = false;
                _pressedLinkSpanIndex = -1;
                _pressedLinkTag = null;
                SelectAll();
            }
            else if (e.ClickCount == 2)
            {
                _isDraggingSelection = false;
                _pressedLinkSpanIndex = -1;
                _pressedLinkTag = null;
                SetSelection(MacInputHelpers.SelectWordRange(_formattedText.PlainText, hitIndex));
            }
            else if (shift)
            {
                _isDraggingSelection = true;
                _hasDraggedSelection = true;
                SetSelection(_selection.ExtendTo(hitIndex));
            }
            else
            {
                _isDraggingSelection = true;
                SetSelection(MacTextSelection.CaretAt(hitIndex));
            }

            if (_pressedLinkSpanIndex >= 0)
                InvalidateVisual();

            e.Handled = true;
            return;
        }

        if (linkSpanIndex >= 0)
        {
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (_isDraggingSelection && _isSelectable)
        {
            int hitIndex = HitTestCharacterIndex(e.Position);
            float dx = e.Position.X - _pressOrigin.X;
            float dy = e.Position.Y - _pressOrigin.Y;
            bool exceededThreshold = (dx * dx + dy * dy) >= DragThresholdSquared;
            bool startedOnLink = _pressedLinkSpanIndex >= 0;

            if (_hasDraggedSelection || exceededThreshold || (!startedOnLink && hitIndex != _selection.Anchor))
            {
                if (exceededThreshold || (!startedOnLink && hitIndex != _selection.Anchor))
                    _hasDraggedSelection = true;

                SetSelection(_selection.ExtendTo(hitIndex));
            }

            if (_hasDraggedSelection || !startedOnLink)
                Cursor = MacCursorType.IBeam;

            e.Handled = true;
            return;
        }

        int nextHovered = HitTestLinkSpanIndex(e.Position);
        if (nextHovered != _hoveredLinkSpanIndex)
        {
            _hoveredLinkSpanIndex = nextHovered;
            InvalidateVisual();
        }

        UpdateCursorForHover();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        bool wasDragging = _isDraggingSelection;
        bool draggedSelection = _hasDraggedSelection || (_isSelectable && HasSelection);
        int pressedLinkIdx = _pressedLinkSpanIndex;
        object? pressedLinkTag = _pressedLinkTag;

        _isDraggingSelection = false;
        _hasDraggedSelection = false;
        _pressedLinkSpanIndex = -1;
        _pressedLinkTag = null;

        int releaseLinkIdx = Bounds.Contains(e.Position) ? HitTestLinkSpanIndex(e.Position) : -1;
        _hoveredLinkSpanIndex = releaseLinkIdx;
        UpdateCursorForHover();

        if (IsEnabled &&
            pressedLinkIdx >= 0 &&
            pressedLinkTag != null &&
            !draggedSelection &&
            releaseLinkIdx == pressedLinkIdx)
        {
            e.Handled = true;
            InvalidateVisual();
            LinkClicked?.Invoke(pressedLinkTag);
            return;
        }

        if (wasDragging || pressedLinkIdx >= 0)
        {
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();

        bool hadActiveState = _isDraggingSelection || _pressedLinkSpanIndex >= 0 || _hoveredLinkSpanIndex >= 0;
        _isDraggingSelection = false;
        _hasDraggedSelection = false;
        _pressedLinkSpanIndex = -1;
        _pressedLinkTag = null;
        _hoveredLinkSpanIndex = -1;
        UpdateCursorForHover();

        if (hadActiveState)
            InvalidateVisual();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || !_isSelectable)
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

        string plain = _formattedText.PlainText;
        MacTextSelection current = _selection.Clamp(plain.Length);

        switch (e.Key)
        {
            case MacKey.Left:
            {
                int prev = MacInputHelpers.StepPreviousCodePoint(plain, current.Caret);
                if (shift)
                    SetSelection(current.ExtendTo(prev));
                else if (!current.IsEmpty)
                    SetSelection(current.CollapseToStart());
                else
                    SetSelection(MacTextSelection.CaretAt(prev));
                e.Handled = true;
                break;
            }

            case MacKey.Right:
            {
                int next = MacInputHelpers.StepNextCodePoint(plain, current.Caret);
                if (shift)
                    SetSelection(current.ExtendTo(next));
                else if (!current.IsEmpty)
                    SetSelection(current.CollapseToEnd());
                else
                    SetSelection(MacTextSelection.CaretAt(next));
                e.Handled = true;
                break;
            }

            case MacKey.Home:
                SetSelection(shift ? current.ExtendTo(0) : MacTextSelection.CaretAt(0));
                e.Handled = true;
                break;

            case MacKey.End:
                SetSelection(shift ? current.ExtendTo(plain.Length) : MacTextSelection.CaretAt(plain.Length));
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
        {
            _isDraggingSelection = false;
            _hasDraggedSelection = false;
        }

        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree()
    {
        _isDraggingSelection = false;
        _hasDraggedSelection = false;
        _pressedLinkSpanIndex = -1;
        _pressedLinkTag = null;
        _hoveredLinkSpanIndex = -1;
        base.OnDetachedFromVisualTree();
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        RichLayoutCache layout = EnsureLayout(inner.Width, EffectiveTheme);

        float desiredW = layout.TotalWidth > 0f ? (float)Math.Ceiling(layout.TotalWidth) + 2f : 0f;
        if (_wordWrap && !float.IsInfinity(inner.Width) && !float.IsNaN(inner.Width) && inner.Width > 0f)
            desiredW = Math.Min(inner.Width, desiredW);

        float desiredH = (float)Math.Ceiling(layout.TotalHeight);
        return new MacSize(desiredW + Padding.Horizontal, desiredH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);

        if (float.IsNaN(_lastArrangedWidth) || Math.Abs(bounds.Width - _lastArrangedWidth) > 0.05f)
        {
            _lastArrangedWidth = bounds.Width;
            _layoutValid = false;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacRect textRect = Bounds.Deflate(Padding);
        if (textRect.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        RichLayoutCache layout = EnsureLayout(textRect.Width, theme);

        if (layout.PlainText.Length == 0)
            return;

        MacTextSelection clampedSelection = _isSelectable
            ? _selection.Clamp(layout.PlainText.Length)
            : MacTextSelection.Empty;
        bool hasActiveSelection = !clampedSelection.IsEmpty;
        MacColor selectionFill = hasActiveSelection
            ? ApplyElementOpacity(MacInputHelpers.ResolveSelectionHighlightColor(theme, IsFocused))
            : MacColor.Transparent;

        for (int lineIdx = 0; lineIdx < layout.Lines.Count; lineIdx++)
        {
            RichLayoutLine line = layout.Lines[lineIdx];
            if (line.Fragments.Count == 0)
                continue;

            float lineOffsetX = ComputeLineAlignmentOffsetX(textRect.Width, line.Width, _textAlignment, layout.IsRtl);
            float lineX = textRect.X + lineOffsetX;
            float lineY = textRect.Y + line.Y;

            for (int fragIdx = 0; fragIdx < line.Fragments.Count; fragIdx++)
            {
                RichTextFragment frag = line.Fragments[fragIdx];
                float fragOuterX = lineX + frag.OuterX;
                float fragTextX = lineX + frag.TextX;
                float fragTopY = lineY + line.Baseline - frag.Ascent - frag.BaselineOffset;

                bool isLink = frag.Span.Tag != null;
                bool isHoveredLink = isLink && IsEnabled && _hoveredLinkSpanIndex == frag.SpanIndex;
                bool isPressedLink = isLink && IsEnabled && _pressedLinkSpanIndex == frag.SpanIndex && !_hasDraggedSelection;

                // 1. Optional rounded span Background pill (e.g. inline code highlight) or subtle link hover wash
                if (frag.Span.Background.HasValue)
                {
                    float pillH = Math.Min(frag.LineHeight, frag.Style.FontSize * 1.35f + 2f);
                    float pillY = fragTopY + (frag.LineHeight - pillH) * 0.5f;
                    MacRect pillRect = new(fragOuterX, pillY, frag.OuterWidth, pillH);

                    canvas.DrawRoundRect(
                        pillRect,
                        new MacCornerRadius(4f),
                        new MacSolidBrush(ApplyElementOpacity(frag.Span.Background.Value)),
                        squircle: false);
                }
                else if (isHoveredLink)
                {
                    float hoverH = Math.Min(frag.LineHeight, frag.Style.FontSize * 1.32f + 1f);
                    float hoverY = fragTopY + (frag.LineHeight - hoverH) * 0.5f;
                    MacRect hoverRect = new(fragOuterX - 2f, hoverY, frag.OuterWidth + 4f, hoverH);
                    MacColor hoverTint = ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.16 : 0.09));

                    canvas.DrawRoundRect(
                        hoverRect,
                        new MacCornerRadius(4f),
                        new MacSolidBrush(hoverTint),
                        squircle: false);
                }

                // 2. Translucent macOS selection highlight rectangle for selected characters inside this fragment
                if (hasActiveSelection &&
                    clampedSelection.End > frag.PlainStartIndex &&
                    clampedSelection.Start < frag.PlainEndIndex)
                {
                    int overlapStart = Math.Max(clampedSelection.Start, frag.PlainStartIndex);
                    int overlapEnd = Math.Min(clampedSelection.End, frag.PlainEndIndex);

                    if (overlapEnd > overlapStart)
                    {
                        int relStart = MathHelper.Clamp(overlapStart - frag.PlainStartIndex, 0, frag.Text.Length);
                        int relEnd = MathHelper.Clamp(overlapEnd - frag.PlainStartIndex, 0, frag.Text.Length);

                        float x0 = relStart == 0 ? 0f : MacTextMetrics.MeasurePrefixWidth(frag.Text, relStart, frag.Style);
                        float x1 = relEnd == frag.Text.Length ? frag.TextWidth : MacTextMetrics.MeasurePrefixWidth(frag.Text, relEnd, frag.Style);

                        float selLeft = Math.Min(x0, x1);
                        float selWidth = Math.Max(3f, Math.Abs(x1 - x0));
                        float selH = Math.Min(frag.LineHeight, frag.Style.FontSize * 1.30f);
                        float selY = fragTopY + (frag.LineHeight - selH) * 0.5f;

                        canvas.DrawRoundRect(
                            new MacRect(fragTextX + selLeft, selY, selWidth, selH),
                            new MacCornerRadius(3f),
                            new MacSolidBrush(selectionFill),
                            squircle: false);
                    }
                }

                // 3. Render fragment text with full typography (Slant, Decorations, FlowDirection, OpenTypeFeatures)
                MacColor textColor = ResolveFragmentDrawColor(frag, theme, isHoveredLink, isPressedLink);
                MacTextDecorations decorations = isHoveredLink
                    ? (frag.Style.Decorations | MacTextDecorations.Underline)
                    : frag.Style.Decorations;

                MacColor? decorationColor = frag.Style.DecorationColor.HasValue
                    ? ApplyElementOpacity(frag.Style.DecorationColor.Value)
                    : (MacColor?)null;

                MacTextStyle drawStyle = frag.Style with
                {
                    Color = ApplyElementOpacity(textColor),
                    Decorations = decorations,
                    DecorationColor = decorationColor
                };

                MacRect drawRect = new(fragTextX, fragTopY, Math.Max(frag.TextWidth + 4f, 1f), frag.LineHeight);
                canvas.DrawText(frag.Text, drawRect, drawStyle);
            }
        }

        DrawFocusRing(canvas, Bounds, FocusRingCornerRadius);
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Text;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;

        string plain = _formattedText.PlainText;
        if (!string.IsNullOrEmpty(plain))
            return plain;

        return Name ?? string.Empty;
    }

    public override string? GetAccessibilityValue() => _formattedText.PlainText;

    private MacColor ResolveFragmentDrawColor(
        RichTextFragment frag,
        MacTheme theme,
        bool isHoveredLink,
        bool isPressedLink)
    {
        MacColor baseColor = frag.Style.Color ?? theme.LabelColor;

        if (!isHoveredLink && !isPressedLink)
            return baseColor;

        if (isPressedLink)
            return theme.IsDark ? baseColor.Darken(14) : baseColor.Darken(18);

        bool hasExplicitForeground = frag.Span.Foreground.HasValue ||
            (frag.Span.StyleOverride != null && frag.Span.StyleOverride.Color.HasValue);

        if (hasExplicitForeground)
            return theme.IsDark ? baseColor.Lighten(14) : baseColor.Darken(14);

        // Hovered link uses theme accent styling (falling back to darkened/lightened link blue when accent equals link)
        MacColor accentHover = theme.AccentColor != theme.LinkColor
            ? theme.AccentColor
            : (theme.IsDark ? theme.LinkColor.Lighten(14) : theme.LinkColor.Darken(14));

        return accentHover;
    }

    private MacTextStyle ResolveBaseStyle(MacTheme theme)
    {
        MacTextStyle source = _baseStyle ?? theme.Typography.Body;
        MacColor resolvedColor = source.Color ?? theme.LabelColor;
        MacFlowDirection resolvedFlow = _flowDirection != MacFlowDirection.Auto
            ? _flowDirection
            : source.FlowDirection;

        return source with
        {
            Color = resolvedColor,
            FlowDirection = resolvedFlow,
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };
    }

    private MacTextStyle ResolveSpanStyle(MacTextSpan span, MacTextStyle baseStyle, MacTheme theme)
    {
        MacTextStyle resolved = span.ResolveStyle(baseStyle);

        // If a span overrides FontSize without providing its own StyleOverride line height, scale LineHeight proportionally.
        float lineHeight = resolved.LineHeight;
        if (span.FontSize.HasValue && (span.StyleOverride == null || span.StyleOverride.LineHeight <= 0f))
        {
            float baseRatio = baseStyle.FontSize > 0.5f && baseStyle.LineHeight > 0f
                ? baseStyle.LineHeight / baseStyle.FontSize
                : 1.32f;
            lineHeight = Math.Max(resolved.FontSize * 1.15f, resolved.FontSize * baseRatio);
        }
        else if (lineHeight <= 0f)
        {
            lineHeight = Math.Max(1f, resolved.FontSize) * 1.32f;
        }

        // Links with no explicit foreground color inherit Apple HIG LinkColor.
        MacColor resolvedColor = resolved.Color ?? theme.LabelColor;
        if (span.Tag != null &&
            !span.Foreground.HasValue &&
            (span.StyleOverride == null || !span.StyleOverride.Color.HasValue))
        {
            resolvedColor = theme.LinkColor;
        }

        MacFlowDirection resolvedFlow = _flowDirection != MacFlowDirection.Auto
            ? _flowDirection
            : resolved.FlowDirection;

        return resolved with
        {
            LineHeight = lineHeight,
            Color = resolvedColor,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = false,
            Trimming = MacTextTrimming.None,
            FlowDirection = resolvedFlow
        };
    }

    private RichLayoutCache EnsureLayout(float maxWidth, MacTheme theme)
    {
        MacTextStyle resolvedBase = ResolveBaseStyle(theme);
        float effectiveMaxWidth = _wordWrap ? NormalizeMaxWidth(maxWidth) : float.PositiveInfinity;

        if (IsLayoutCacheValid(theme, resolvedBase, effectiveMaxWidth))
            return _cachedLayout!;

        RichLayoutCache built = BuildLayout(theme, resolvedBase, effectiveMaxWidth);

        IReadOnlyList<MacTextSpan> spans = _formattedText.Spans;
        MacTextSpan[] spanSnapshot = spans.Count == 0 ? Array.Empty<MacTextSpan>() : new MacTextSpan[spans.Count];
        for (int i = 0; i < spans.Count; i++)
            spanSnapshot[i] = spans[i];

        _cachedLayout = built;
        _cachedFormattedText = _formattedText;
        _cachedSpans = spanSnapshot;
        _cachedBaseStyle = resolvedBase;
        _cachedTheme = theme;
        _cachedMeasurer = MacTextMetrics.CustomMeasurer;
        _cachedFontRegistryRevision = MacFontRegistry.Revision;
        _cachedWordWrap = _wordWrap;
        _cachedFlowDirection = _flowDirection;
        _cachedLineSpacing = _lineSpacing;
        _cachedMaxWidth = effectiveMaxWidth;
        _layoutValid = true;

        return built;
    }

    private bool IsLayoutCacheValid(MacTheme theme, MacTextStyle resolvedBase, float effectiveMaxWidth)
    {
        if (!_layoutValid || _cachedLayout == null)
            return false;

        if (!ReferenceEquals(_cachedFormattedText, _formattedText))
            return false;

        if (!ReferenceEquals(_cachedTheme, theme))
            return false;

        if (!ReferenceEquals(_cachedMeasurer, MacTextMetrics.CustomMeasurer))
            return false;

        if (_cachedFontRegistryRevision != MacFontRegistry.Revision)
            return false;

        if (_cachedWordWrap != _wordWrap ||
            _cachedFlowDirection != _flowDirection ||
            !MathHelper.Approximately(_cachedLineSpacing, _lineSpacing) ||
            !ApproximatelyWidth(_cachedMaxWidth, effectiveMaxWidth))
        {
            return false;
        }

        if (!Equals(_cachedBaseStyle, resolvedBase))
            return false;

        return MatchesCachedSpans(_formattedText.Spans);
    }

    private bool MatchesCachedSpans(IReadOnlyList<MacTextSpan> spans)
    {
        if (_cachedSpans.Length != spans.Count)
            return false;

        for (int i = 0; i < spans.Count; i++)
        {
            if (!ReferenceEquals(_cachedSpans[i], spans[i]))
                return false;
        }

        return true;
    }

    private RichLayoutCache BuildLayout(MacTheme theme, MacTextStyle resolvedBase, float effectiveMaxWidth)
    {
        IReadOnlyList<MacTextSpan> spans = _formattedText.Spans;
        string plainText = _formattedText.PlainText;
        bool isRtl = ResolveIsRtl(resolvedBase.FlowDirection, plainText);

        ComputeFragmentVerticalMetrics(resolvedBase, out float baseAscent, out float baseDescent, out float baseLineHeight);

        var lines = new List<RichLayoutLine>();
        if (spans.Count == 0)
        {
            var emptyLine = new RichLayoutLine
            {
                LogicalStartIndex = 0,
                Y = 0f,
                Width = 0f,
                MaxAscent = baseAscent,
                MaxDescent = baseDescent,
                Baseline = baseAscent,
                Height = baseLineHeight
            };
            lines.Add(emptyLine);
            return new RichLayoutCache(lines, string.Empty, 0f, baseLineHeight, isRtl);
        }

        bool canWrap = _wordWrap && !float.IsInfinity(effectiveMaxWidth) && !float.IsNaN(effectiveMaxWidth) && effectiveMaxWidth > 1f;
        var currentLine = new RichLayoutLine { LogicalStartIndex = 0 };
        int plainOffset = 0;

        for (int spanIdx = 0; spanIdx < spans.Count; spanIdx++)
        {
            MacTextSpan span = spans[spanIdx];
            string text = span.Text;
            if (string.IsNullOrEmpty(text))
                continue;

            MacTextStyle spanStyle = ResolveSpanStyle(span, resolvedBase, theme);
            ComputeFragmentVerticalMetrics(spanStyle, out float fragAscent, out float fragDescent, out float fragLineHeight);
            float pillPadX = span.Background.HasValue ? PillHorizontalPadding : 0f;

            int pos = 0;
            while (pos < text.Length)
            {
                int brk = FindNextLineBreak(text, pos);
                int segEnd = brk >= 0 ? brk : text.Length;

                if (segEnd > pos)
                {
                    string segment = (pos == 0 && segEnd == text.Length)
                        ? text
                        : text.Substring(pos, segEnd - pos);

                    LayoutSegmentIntoLines(
                        lines,
                        ref currentLine,
                        spanIdx,
                        span,
                        spanStyle,
                        segment,
                        plainOffset + pos,
                        canWrap,
                        effectiveMaxWidth,
                        pillPadX,
                        fragAscent,
                        fragDescent,
                        fragLineHeight,
                        baseAscent,
                        baseDescent);
                }

                if (brk < 0)
                    break;

                int breakLen = (text[brk] == '\r' && brk + 1 < text.Length && text[brk + 1] == '\n') ? 2 : 1;
                int nextLogicalStart = plainOffset + brk + breakLen;
                currentLine = CommitAndStartNextLine(lines, currentLine, baseAscent, baseDescent, nextLogicalStart);
                pos = brk + breakLen;
            }

            plainOffset += text.Length;
        }

        FinalizeLineMetrics(currentLine, baseAscent, baseDescent);
        lines.Add(currentLine);

        float cursorY = 0f;
        float maxLineWidth = 0f;

        for (int i = 0; i < lines.Count; i++)
        {
            RichLayoutLine line = lines[i];
            line.Y = cursorY;

            if (isRtl && line.Fragments.Count > 1)
                ApplyRtlFragmentOrder(line);

            if (line.Width > maxLineWidth)
                maxLineWidth = line.Width;

            cursorY += line.Height;
            if (i + 1 < lines.Count)
                cursorY += _lineSpacing;
        }

        return new RichLayoutCache(lines, plainText, maxLineWidth, Math.Max(baseLineHeight, cursorY), isRtl);
    }

    private static void LayoutSegmentIntoLines(
        List<RichLayoutLine> lines,
        ref RichLayoutLine currentLine,
        int spanIndex,
        MacTextSpan span,
        MacTextStyle spanStyle,
        string segment,
        int segmentPlainStart,
        bool canWrap,
        float maxWidth,
        float pillPadX,
        float fragAscent,
        float fragDescent,
        float fragLineHeight,
        float baseAscent,
        float baseDescent)
    {
        int segCursor = 0;
        while (segCursor < segment.Length)
        {
            string remaining = segCursor == 0 ? segment : segment.Substring(segCursor);
            float fullTextW = MacTextMetrics.MeasureSingleLineWidth(remaining, spanStyle);
            float fullOuterW = fullTextW + (pillPadX * 2f);

            if (!canWrap)
            {
                AddFragmentToLine(
                    currentLine,
                    spanIndex,
                    span,
                    spanStyle,
                    remaining,
                    segmentPlainStart + segCursor,
                    fullTextW,
                    pillPadX,
                    fragAscent,
                    fragDescent,
                    fragLineHeight);
                break;
            }

            float availableOnLine = maxWidth - currentLine.Width;

            if (fullOuterW <= availableOnLine + 0.25f)
            {
                AddFragmentToLine(
                    currentLine,
                    spanIndex,
                    span,
                    spanStyle,
                    remaining,
                    segmentPlainStart + segCursor,
                    fullTextW,
                    pillPadX,
                    fragAscent,
                    fragDescent,
                    fragLineHeight);
                break;
            }

            float availableTextW = availableOnLine - (pillPadX * 2f);

            if (currentLine.Fragments.Count > 0)
            {
                if (availableTextW <= 0.5f)
                {
                    int nextCursor = SkipSoftWrapLeadingSpaces(segment, segCursor);
                    if (nextCursor >= segment.Length)
                        break;

                    currentLine = CommitAndStartNextLine(lines, currentLine, baseAscent, baseDescent, segmentPlainStart + nextCursor);
                    segCursor = nextCursor;
                    continue;
                }

                int fitLen = FindMaxFittingPrefixLength(remaining, availableTextW, spanStyle);
                int breakLen = fitLen > 0 ? FindLastBreakOpportunity(remaining, fitLen) : -1;

                if (breakLen <= 0)
                {
                    // Move whole word intact to a fresh line rather than splitting mid-word on an already-populated line.
                    int nextCursor = SkipSoftWrapLeadingSpaces(segment, segCursor);
                    if (nextCursor >= segment.Length)
                        break;

                    currentLine = CommitAndStartNextLine(lines, currentLine, baseAscent, baseDescent, segmentPlainStart + nextCursor);
                    segCursor = nextCursor;
                    continue;
                }

                string piece = breakLen == remaining.Length ? remaining : remaining.Substring(0, breakLen);
                float pieceW = MacTextMetrics.MeasureSingleLineWidth(piece, spanStyle);
                AddFragmentToLine(
                    currentLine,
                    spanIndex,
                    span,
                    spanStyle,
                    piece,
                    segmentPlainStart + segCursor,
                    pieceW,
                    pillPadX,
                    fragAscent,
                    fragDescent,
                    fragLineHeight);

                int afterBreak = SkipSoftWrapLeadingSpaces(segment, segCursor + breakLen);
                if (afterBreak >= segment.Length)
                    break;

                currentLine = CommitAndStartNextLine(lines, currentLine, baseAscent, baseDescent, segmentPlainStart + afterBreak);
                segCursor = afterBreak;
                continue;
            }

            // Line is currently empty: take at least one Unicode code point to guarantee forward progress.
            float emptyLineBudget = Math.Max(0f, maxWidth - (pillPadX * 2f));
            int firstCodePointLen = MacInputHelpers.StepNextCodePoint(remaining, 0);
            int emptyFitLen = FindMaxFittingPrefixLength(remaining, emptyLineBudget, spanStyle);
            if (emptyFitLen < firstCodePointLen)
                emptyFitLen = firstCodePointLen;

            int emptyBreakLen = FindLastBreakOpportunity(remaining, emptyFitLen);
            int takeLen = emptyBreakLen > 0 ? emptyBreakLen : emptyFitLen;
            if (takeLen < firstCodePointLen)
                takeLen = firstCodePointLen;

            string linePiece = takeLen == remaining.Length ? remaining : remaining.Substring(0, takeLen);
            float linePieceW = MacTextMetrics.MeasureSingleLineWidth(linePiece, spanStyle);
            AddFragmentToLine(
                currentLine,
                spanIndex,
                span,
                spanStyle,
                linePiece,
                segmentPlainStart + segCursor,
                linePieceW,
                pillPadX,
                fragAscent,
                fragDescent,
                fragLineHeight);

            int nextSegCursor = SkipSoftWrapLeadingSpaces(segment, segCursor + takeLen);
            if (nextSegCursor >= segment.Length)
                break;

            currentLine = CommitAndStartNextLine(lines, currentLine, baseAscent, baseDescent, segmentPlainStart + nextSegCursor);
            segCursor = nextSegCursor;
        }
    }

    private static void AddFragmentToLine(
        RichLayoutLine line,
        int spanIndex,
        MacTextSpan span,
        MacTextStyle spanStyle,
        string text,
        int plainStartIndex,
        float textWidth,
        float pillPadX,
        float fragAscent,
        float fragDescent,
        float fragLineHeight)
    {
        float outerX = line.Width;
        float outerWidth = textWidth + (pillPadX * 2f);
        float baselineOffset = float.IsNaN(span.BaselineOffset) || float.IsInfinity(span.BaselineOffset)
            ? 0f
            : span.BaselineOffset;

        var frag = new RichTextFragment(
            spanIndex,
            span,
            spanStyle,
            text,
            plainStartIndex,
            outerX,
            outerWidth,
            outerX + pillPadX,
            textWidth,
            fragAscent,
            fragDescent,
            fragLineHeight,
            baselineOffset);

        line.Fragments.Add(frag);
        line.Width = outerX + outerWidth;

        // Positive BaselineOffset shifts upward (superscript), negative shifts downward (subscript).
        float effectiveAscent = Math.Max(0f, fragAscent + baselineOffset);
        float effectiveDescent = Math.Max(0f, fragDescent - baselineOffset);

        if (effectiveAscent > line.MaxAscent)
            line.MaxAscent = effectiveAscent;
        if (effectiveDescent > line.MaxDescent)
            line.MaxDescent = effectiveDescent;
    }

    private static RichLayoutLine CommitAndStartNextLine(
        List<RichLayoutLine> lines,
        RichLayoutLine completedLine,
        float baseAscent,
        float baseDescent,
        int nextLogicalStart)
    {
        FinalizeLineMetrics(completedLine, baseAscent, baseDescent);
        lines.Add(completedLine);
        return new RichLayoutLine { LogicalStartIndex = nextLogicalStart };
    }

    private static void FinalizeLineMetrics(RichLayoutLine line, float baseAscent, float baseDescent)
    {
        if (line.Fragments.Count == 0)
        {
            line.MaxAscent = baseAscent;
            line.MaxDescent = baseDescent;
        }
        else
        {
            if (line.MaxAscent <= 0f)
                line.MaxAscent = baseAscent;
            if (line.MaxDescent < 0f)
                line.MaxDescent = 0f;
        }

        line.Baseline = line.MaxAscent;
        line.Height = Math.Max(1f, line.MaxAscent + line.MaxDescent);
    }

    private static void ApplyRtlFragmentOrder(RichLayoutLine line)
    {
        float rtlX = line.Width;
        for (int i = 0; i < line.Fragments.Count; i++)
        {
            RichTextFragment frag = line.Fragments[i];
            rtlX -= frag.OuterWidth;
            float padX = frag.TextX - frag.OuterX;
            frag.OuterX = rtlX;
            frag.TextX = rtlX + padX;
        }
    }

    private static void ComputeFragmentVerticalMetrics(
        MacTextStyle style,
        out float ascent,
        out float descent,
        out float lineHeight)
    {
        float fontSize = Math.Max(1f, style.FontSize);
        lineHeight = style.LineHeight > 0f && !float.IsNaN(style.LineHeight) && !float.IsInfinity(style.LineHeight)
            ? Math.Max(fontSize, style.LineHeight)
            : fontSize * 1.32f;

        // Matches SkiaMacCanvas optical baseline centering inside a Top-aligned line box:
        // ((lineHeight - (ascent + descent)) * 0.5) + ascent with canonical ascent ≈ 0.88 * em, descent ≈ 0.24 * em.
        ascent = MathHelper.Clamp((lineHeight * 0.5f) + (fontSize * 0.32f), fontSize * 0.65f, lineHeight);
        descent = Math.Max(0f, lineHeight - ascent);
    }

    private static int FindNextLineBreak(string text, int startIndex)
    {
        for (int i = startIndex; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\n' || c == '\r')
                return i;
        }

        return -1;
    }

    private static int SkipSoftWrapLeadingSpaces(string text, int index)
    {
        int i = index;
        while (i < text.Length && text[i] == ' ')
            i++;
        return i;
    }

    private static int FindMaxFittingPrefixLength(string text, float maxWidth, MacTextStyle style)
    {
        if (string.IsNullOrEmpty(text) || maxWidth <= 0f)
            return 0;

        int firstEnd = MacInputHelpers.StepNextCodePoint(text, 0);
        if (MacTextMetrics.MeasurePrefixWidth(text, firstEnd, style) > maxWidth + 0.25f)
            return 0;

        if (firstEnd >= text.Length)
            return text.Length;

        if (style.LetterSpacing < 0f)
        {
            int lastFit = firstEnd;
            int idx = firstEnd;
            while (idx < text.Length)
            {
                int nextIdx = MacInputHelpers.StepNextCodePoint(text, idx);
                if (MacTextMetrics.MeasurePrefixWidth(text, nextIdx, style) > maxWidth + 0.25f)
                    break;

                lastFit = nextIdx;
                idx = nextIdx;
            }

            return lastFit;
        }

        // Exponential gallop followed by code-point-aligned binary search keeps wrapping O(log N) per line
        // while guaranteeing UTF-16 surrogate pairs (Emoji / CJK Extension-B) are never split.
        int low = firstEnd;
        int high = text.Length;
        int step = 8;

        while (true)
        {
            int probe = low + step;
            if (probe >= text.Length)
            {
                high = text.Length;
                break;
            }

            if (probe > 0 && char.IsHighSurrogate(text[probe - 1]) && char.IsLowSurrogate(text[probe]))
                probe++;

            if (probe >= text.Length)
            {
                high = text.Length;
                break;
            }

            if (MacTextMetrics.MeasurePrefixWidth(text, probe, style) <= maxWidth + 0.25f)
            {
                low = probe;
                int remaining = text.Length - low;
                step = step >= remaining / 2 ? remaining : step * 2;
            }
            else
            {
                high = probe;
                break;
            }
        }

        while (true)
        {
            int nextLow = MacInputHelpers.StepNextCodePoint(text, low);
            if (nextLow >= high)
                break;

            int mid = low + ((high - low) / 2);
            if (mid > 0 && mid < text.Length && char.IsHighSurrogate(text[mid - 1]) && char.IsLowSurrogate(text[mid]))
                mid = mid + 1 < high ? mid + 1 : mid - 1;

            if (mid <= low)
                mid = nextLow;
            if (mid >= high)
                break;

            if (MacTextMetrics.MeasurePrefixWidth(text, mid, style) <= maxWidth + 0.25f)
                low = mid;
            else
                high = mid;
        }

        return low;
    }

    private static int FindLastBreakOpportunity(string text, int fitLen)
    {
        if (fitLen <= 0)
            return -1;

        if (fitLen >= text.Length)
            return text.Length;

        // If the character immediately following the fitting prefix is whitespace, [0..fitLen) ends on a clean word boundary.
        if (text[fitLen] == ' ' || text[fitLen] == '\t')
            return fitLen;

        int lastBreak = -1;
        int scan = 0;

        while (scan < fitLen)
        {
            int nextScan = MacInputHelpers.StepNextCodePoint(text, scan);
            if (nextScan > fitLen)
                nextScan = fitLen;

            char ch = text[scan];
            if (ch == ' ' || ch == '\t' || ch == '-')
            {
                lastBreak = nextScan;
            }
            else if (ch >= 0x2E80 || (nextScan - scan) == 2)
            {
                lastBreak = nextScan;
            }
            else if (nextScan < fitLen && (text[nextScan] >= 0x2E80 || char.IsHighSurrogate(text[nextScan])))
            {
                lastBreak = nextScan;
            }

            scan = nextScan;
        }

        return lastBreak;
    }

    private int HitTestLinkSpanIndex(MacPoint point)
    {
        if (_formattedText.IsEmpty)
            return -1;

        MacRect textRect = Bounds.Deflate(Padding);
        if (textRect.IsEmpty)
            return -1;

        RichLayoutCache layout = EnsureLayout(textRect.Width, EffectiveTheme);
        if (layout.Lines.Count == 0)
            return -1;

        for (int lineIdx = 0; lineIdx < layout.Lines.Count; lineIdx++)
        {
            RichLayoutLine line = layout.Lines[lineIdx];
            if (line.Fragments.Count == 0)
                continue;

            float lineY = textRect.Y + line.Y;
            if (point.Y < lineY - 2f || point.Y > lineY + line.Height + 2f)
                continue;

            float lineOffsetX = ComputeLineAlignmentOffsetX(textRect.Width, line.Width, _textAlignment, layout.IsRtl);
            float lineX = textRect.X + lineOffsetX;

            for (int fragIdx = 0; fragIdx < line.Fragments.Count; fragIdx++)
            {
                RichTextFragment frag = line.Fragments[fragIdx];
                if (frag.Span.Tag == null)
                    continue;

                float fragLeft = lineX + frag.OuterX;
                float fragRight = fragLeft + frag.OuterWidth;
                float fragTop = lineY + line.Baseline - frag.Ascent - frag.BaselineOffset;
                float fragBottom = fragTop + frag.LineHeight;

                if (point.X >= fragLeft && point.X <= fragRight &&
                    point.Y >= fragTop && point.Y <= fragBottom)
                {
                    return frag.SpanIndex;
                }
            }
        }

        return -1;
    }

    private int HitTestCharacterIndex(MacPoint point)
    {
        string plain = _formattedText.PlainText;
        if (plain.Length == 0)
            return 0;

        MacRect textRect = Bounds.Deflate(Padding);
        float layoutWidth = textRect.IsEmpty ? (Width ?? float.PositiveInfinity) : textRect.Width;
        RichLayoutCache layout = EnsureLayout(layoutWidth, EffectiveTheme);
        if (layout.Lines.Count == 0)
            return 0;

        float localY = point.Y - textRect.Y;
        int lineIdx = layout.Lines.Count - 1;

        if (localY <= layout.Lines[0].Y)
        {
            lineIdx = 0;
        }
        else
        {
            for (int i = 0; i < layout.Lines.Count; i++)
            {
                RichLayoutLine candidate = layout.Lines[i];
                float cutoff = candidate.Y + candidate.Height + (i + 1 < layout.Lines.Count ? _lineSpacing * 0.5f : 0f);
                if (localY < cutoff)
                {
                    lineIdx = i;
                    break;
                }
            }
        }

        RichLayoutLine line = layout.Lines[lineIdx];
        if (line.Fragments.Count == 0)
            return MathHelper.Clamp(line.LogicalStartIndex, 0, plain.Length);

        float contentWidth = textRect.IsEmpty ? layout.TotalWidth : textRect.Width;
        float lineOffsetX = ComputeLineAlignmentOffsetX(contentWidth, line.Width, _textAlignment, layout.IsRtl);
        float relX = point.X - (textRect.X + lineOffsetX);

        if (!layout.IsRtl)
        {
            RichTextFragment first = line.Fragments[0];
            if (relX <= first.OuterX)
                return MathHelper.Clamp(first.PlainStartIndex, 0, plain.Length);

            for (int i = 0; i < line.Fragments.Count; i++)
            {
                RichTextFragment frag = line.Fragments[i];
                if (relX <= frag.OuterX + frag.OuterWidth || i == line.Fragments.Count - 1)
                {
                    int col = MacTextMetrics.HitTestCaretIndex(frag.Text, relX - frag.TextX, frag.Style);
                    return MathHelper.Clamp(frag.PlainStartIndex + col, 0, plain.Length);
                }
            }

            return MathHelper.Clamp(line.Fragments[line.Fragments.Count - 1].PlainEndIndex, 0, plain.Length);
        }

        // RTL visual order: logical start is on the right edge, logical end is on the left edge.
        if (relX >= line.Width)
            return MathHelper.Clamp(line.Fragments[0].PlainStartIndex, 0, plain.Length);
        if (relX <= 0f)
            return MathHelper.Clamp(line.Fragments[line.Fragments.Count - 1].PlainEndIndex, 0, plain.Length);

        RichTextFragment nearest = line.Fragments[0];
        float nearestDist = float.PositiveInfinity;

        for (int i = 0; i < line.Fragments.Count; i++)
        {
            RichTextFragment frag = line.Fragments[i];
            float left = frag.OuterX;
            float right = left + frag.OuterWidth;
            if (relX >= left && relX <= right)
            {
                int col = MacTextMetrics.HitTestCaretIndex(frag.Text, relX - frag.TextX, frag.Style);
                return MathHelper.Clamp(frag.PlainStartIndex + col, 0, plain.Length);
            }

            float dist = relX < left ? (left - relX) : (relX - right);
            if (dist < nearestDist)
            {
                nearestDist = dist;
                nearest = frag;
            }
        }

        int fallbackCol = MacTextMetrics.HitTestCaretIndex(nearest.Text, relX - nearest.TextX, nearest.Style);
        return MathHelper.Clamp(nearest.PlainStartIndex + fallbackCol, 0, plain.Length);
    }

    private void SetSelection(MacTextSelection next)
    {
        string plain = _formattedText.PlainText;
        MacTextSelection previous = _selection.Clamp(plain.Length);
        MacTextSelection clamped = _isSelectable ? next.Clamp(plain.Length) : MacTextSelection.Empty;

        if (_selection == clamped && previous == clamped)
            return;

        string previousText = previous.GetSelectedText(plain);
        string nextText = clamped.GetSelectedText(plain);

        _selection = clamped;
        InvalidateVisual();

        if (!string.Equals(previousText, nextText, StringComparison.Ordinal))
            SelectionChanged?.Invoke(nextText);
    }

    private void ClampSelectionAfterContentChange()
    {
        if (_selection.IsEmpty)
            return;

        string plain = _formattedText.PlainText;
        MacTextSelection clamped = _isSelectable ? _selection.Clamp(plain.Length) : MacTextSelection.Empty;
        if (_selection == clamped)
            return;

        _selection = clamped;
        SelectionChanged?.Invoke(_selection.GetSelectedText(plain));
    }

    private void UpdateCursorForHover()
    {
        if (!IsEnabled)
        {
            Cursor = MacCursorType.Arrow;
            return;
        }

        if (_isDraggingSelection && _isSelectable)
        {
            Cursor = MacCursorType.IBeam;
            return;
        }

        if (_hoveredLinkSpanIndex >= 0)
        {
            Cursor = MacCursorType.Hand;
            return;
        }

        Cursor = _isSelectable ? MacCursorType.IBeam : MacCursorType.Arrow;
    }

    private IMacClipboard ResolveClipboard()
    {
        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        return root?.AttachedWindow?.Clipboard
            ?? root?.Clipboard
            ?? _fallbackClipboard;
    }

    private object? GetSpanTag(int spanIndex)
    {
        IReadOnlyList<MacTextSpan> spans = _formattedText.Spans;
        return spanIndex >= 0 && spanIndex < spans.Count ? spans[spanIndex].Tag : null;
    }

    private int GetPlainTextLength()
    {
        IReadOnlyList<MacTextSpan> spans = _formattedText.Spans;
        int total = 0;
        for (int i = 0; i < spans.Count; i++)
            total += spans[i].Text.Length;
        return total;
    }

    private void InvalidateLayoutAndMeasure()
    {
        _layoutValid = false;
        InvalidateMeasure();
        InvalidateVisual();
    }

    private static float ComputeLineAlignmentOffsetX(
        float contentWidth,
        float lineWidth,
        MacTextAlignment alignment,
        bool isRtl)
    {
        MacTextAlignment visualAlignment = alignment;
        if (isRtl)
        {
            visualAlignment = alignment switch
            {
                MacTextAlignment.Start => MacTextAlignment.End,
                MacTextAlignment.End => MacTextAlignment.Start,
                _ => MacTextAlignment.Center
            };
        }

        return MacInputHelpers.ComputeLineAlignmentOffsetX(contentWidth, lineWidth, visualAlignment);
    }

    private static float NormalizeMaxWidth(float maxWidth)
    {
        if (float.IsNaN(maxWidth) || float.IsInfinity(maxWidth))
            return float.PositiveInfinity;

        return maxWidth <= 0f ? 0f : maxWidth;
    }

    private static bool ApproximatelyWidth(float a, float b)
    {
        if (float.IsPositiveInfinity(a) && float.IsPositiveInfinity(b))
            return true;
        if (float.IsNaN(a) && float.IsNaN(b))
            return true;
        if (float.IsInfinity(a) || float.IsInfinity(b) || float.IsNaN(a) || float.IsNaN(b))
            return false;
        return Math.Abs(a - b) <= 0.05f;
    }

    private static bool ResolveIsRtl(MacFlowDirection flowDirection, string plainText)
    {
        if (flowDirection == MacFlowDirection.RightToLeft)
            return true;
        if (flowDirection == MacFlowDirection.LeftToRight)
            return false;

        // UAX #9 P2/P3: first strong directional character determines base paragraph direction.
        for (int i = 0; i < plainText.Length; i++)
        {
            char c = plainText[i];
            if (IsStrongRtlChar(c))
                return true;
            if (char.IsLetter(c))
                return false;
        }

        return false;
    }

    private static bool IsStrongRtlChar(char c) =>
        (c >= 0x0590 && c <= 0x05FF) || // Hebrew
        (c >= 0x0600 && c <= 0x06FF) || // Arabic
        (c >= 0x0700 && c <= 0x074F) || // Syriac
        (c >= 0x0750 && c <= 0x077F) || // Arabic Supplement
        (c >= 0x0780 && c <= 0x07BF) || // Thaana
        (c >= 0x08A0 && c <= 0x08FF) || // Arabic Extended-A
        (c >= 0xFB50 && c <= 0xFDFF) || // Arabic Presentation Forms-A
        (c >= 0xFE70 && c <= 0xFEFF);   // Arabic Presentation Forms-B

    private sealed class RichTextFragment
    {
        public RichTextFragment(
            int spanIndex,
            MacTextSpan span,
            MacTextStyle style,
            string text,
            int plainStartIndex,
            float outerX,
            float outerWidth,
            float textX,
            float textWidth,
            float ascent,
            float descent,
            float lineHeight,
            float baselineOffset)
        {
            SpanIndex = spanIndex;
            Span = span;
            Style = style;
            Text = text;
            PlainStartIndex = plainStartIndex;
            OuterX = outerX;
            OuterWidth = outerWidth;
            TextX = textX;
            TextWidth = textWidth;
            Ascent = ascent;
            Descent = descent;
            LineHeight = lineHeight;
            BaselineOffset = baselineOffset;
        }

        public int SpanIndex { get; }
        public MacTextSpan Span { get; }
        public MacTextStyle Style { get; }
        public string Text { get; }
        public int PlainStartIndex { get; }
        public int PlainEndIndex => PlainStartIndex + Text.Length;
        public float OuterX { get; set; }
        public float OuterWidth { get; }
        public float TextX { get; set; }
        public float TextWidth { get; }
        public float Ascent { get; }
        public float Descent { get; }
        public float LineHeight { get; }
        public float BaselineOffset { get; }
    }

    private sealed class RichLayoutLine
    {
        public readonly List<RichTextFragment> Fragments = new();
        public int LogicalStartIndex;
        public float Y;
        public float Width;
        public float MaxAscent;
        public float MaxDescent;
        public float Baseline;
        public float Height;
    }

    private sealed class RichLayoutCache
    {
        public RichLayoutCache(
            List<RichLayoutLine> lines,
            string plainText,
            float totalWidth,
            float totalHeight,
            bool isRtl)
        {
            Lines = lines;
            PlainText = plainText;
            TotalWidth = totalWidth;
            TotalHeight = totalHeight;
            IsRtl = isRtl;
        }

        public List<RichLayoutLine> Lines { get; }
        public string PlainText { get; }
        public float TotalWidth { get; }
        public float TotalHeight { get; }
        public bool IsRtl { get; }
    }
}
