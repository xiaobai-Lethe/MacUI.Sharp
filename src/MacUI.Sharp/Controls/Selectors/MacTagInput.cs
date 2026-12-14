using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS token / tag input field inspired by Devolutions <c>TagInput</c> and AppKit <c>NSTokenField</c>:
/// displays inline closable macOS tag pills alongside a live typing area where <c>Enter</c> or comma (<c>,</c>) commits
/// a new tag and <c>Backspace</c> on an empty input removes the last tag.
/// </summary>
public class MacTagInput : MacElement
{
    private const float ChipHeight = 21f;
    private const float ChipGapX = 5f;
    private const float ChipGapY = 4f;
    private const float FieldPadX = 7f;
    private const float FieldPadY = 4.5f;
    private const float MinInputSlotWidth = 64f;

    private readonly List<string> _tags = new();
    private readonly List<MacRect> _chipCloseRects = new();

    private string _inputText = string.Empty;
    private string _placeholder = "Add tag...";
    private bool _allowDuplicates;
    private int _maxTags;
    private MacTagColor _tagColor = MacTagColor.Accent;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private int _caretIndex;

    private MacRect _inputRect = MacRect.Empty;
    private int _hoveredCloseIndex = -1;
    private int _pressedCloseIndex = -1;
    private double _caretTimer;
    private bool _caretVisible = true;

    public event Action<IReadOnlyList<string>>? TagsChanged;
    public event Action<string>? InputTextChanged;

    public MacTagInput(
        string placeholder = "Add tag...",
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _placeholder = placeholder ?? string.Empty;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.IBeam;
    }

    public IReadOnlyList<string> Tags
    {
        get => _tags;
        set => SetTags(value);
    }

    public string InputText
    {
        get => _inputText;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_inputText, next, StringComparison.Ordinal))
                return;

            _inputText = next;
            _caretIndex = MathHelper.Clamp(_caretIndex, 0, _inputText.Length);
            ResetCaretBlink();
            InvalidateMeasure();
            InvalidateVisual();
            InputTextChanged?.Invoke(_inputText);
        }
    }

    public string Placeholder
    {
        get => _placeholder;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_placeholder, next, StringComparison.Ordinal)) return;
            _placeholder = next;
            InvalidateVisual();
        }
    }

    public bool AllowDuplicates
    {
        get => _allowDuplicates;
        set => _allowDuplicates = value;
    }

    /// <summary>
    /// Maximum number of tags permitted. A value of <c>0</c> or less means unlimited.
    /// </summary>
    public int MaxTags
    {
        get => _maxTags;
        set
        {
            int clamped = Math.Max(0, value);
            if (_maxTags == clamped) return;
            _maxTags = clamped;

            if (_maxTags > 0 && _tags.Count > _maxTags)
            {
                _tags.RemoveRange(_maxTags, _tags.Count - _maxTags);
                InvalidateMeasure();
                InvalidateVisual();
                RaiseTagsChanged();
            }
        }
    }

    public MacTagColor TagColor
    {
        get => _tagColor;
        set
        {
            if (_tagColor == value) return;
            _tagColor = value;
            InvalidateVisual();
        }
    }

    public Theme.ControlSize ControlSize
    {
        get => _controlSize;
        set
        {
            if (_controlSize == value) return;
            _controlSize = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public int CaretIndex
    {
        get => _caretIndex;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, _inputText.Length);
            if (_caretIndex == clamped) return;
            _caretIndex = clamped;
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Adds a trimmed tag if non-empty, allowed by <see cref="AllowDuplicates"/>, and within <see cref="MaxTags"/>.
    /// Returns <see langword="true"/> if added.
    /// </summary>
    public bool AddTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return false;

        string cleaned = tag.Trim();
        if (cleaned.Length == 0)
            return false;

        if (_maxTags > 0 && _tags.Count >= _maxTags)
            return false;

        if (!_allowDuplicates && ContainsTagIgnoreCase(cleaned))
            return false;

        _tags.Add(cleaned);
        InvalidateMeasure();
        InvalidateVisual();
        RaiseTagsChanged();
        return true;
    }

    /// <summary>
    /// Removes the first matching tag and raises <see cref="TagsChanged"/> when removed.
    /// </summary>
    public bool RemoveTag(string tag)
    {
        if (string.IsNullOrEmpty(tag) || _tags.Count == 0)
            return false;

        int index = -1;
        for (int i = 0; i < _tags.Count; i++)
        {
            if (string.Equals(_tags[i], tag, StringComparison.Ordinal))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            for (int i = 0; i < _tags.Count; i++)
            {
                if (string.Equals(_tags[i], tag, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }
        }

        return index >= 0 && RemoveTagAt(index);
    }

    /// <summary>
    /// Removes the tag at <paramref name="index"/> and raises <see cref="TagsChanged"/>.
    /// </summary>
    public bool RemoveTagAt(int index)
    {
        if (index < 0 || index >= _tags.Count)
            return false;

        _tags.RemoveAt(index);
        _hoveredCloseIndex = -1;
        _pressedCloseIndex = -1;
        InvalidateMeasure();
        InvalidateVisual();
        RaiseTagsChanged();
        return true;
    }

    /// <summary>
    /// Removes all tags and raises <see cref="TagsChanged"/> if any tags were present.
    /// </summary>
    public void ClearTags()
    {
        if (_tags.Count == 0)
            return;

        _tags.Clear();
        _hoveredCloseIndex = -1;
        _pressedCloseIndex = -1;
        InvalidateMeasure();
        InvalidateVisual();
        RaiseTagsChanged();
    }

    private void SetTags(IEnumerable<string>? tags)
    {
        var next = new List<string>();
        if (tags != null)
        {
            foreach (string raw in tags)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                string cleaned = raw.Trim();
                if (cleaned.Length == 0)
                    continue;

                if (_maxTags > 0 && next.Count >= _maxTags)
                    break;

                if (!_allowDuplicates)
                {
                    bool dup = false;
                    for (int i = 0; i < next.Count; i++)
                    {
                        if (string.Equals(next[i], cleaned, StringComparison.OrdinalIgnoreCase))
                        {
                            dup = true;
                            break;
                        }
                    }
                    if (dup)
                        continue;
                }

                next.Add(cleaned);
            }
        }

        if (next.Count == _tags.Count)
        {
            bool identical = true;
            for (int i = 0; i < next.Count; i++)
            {
                if (!string.Equals(next[i], _tags[i], StringComparison.Ordinal))
                {
                    identical = false;
                    break;
                }
            }
            if (identical)
                return;
        }

        _tags.Clear();
        _tags.AddRange(next);
        _hoveredCloseIndex = -1;
        _pressedCloseIndex = -1;
        InvalidateMeasure();
        InvalidateVisual();
        RaiseTagsChanged();
    }

    private bool ContainsTagIgnoreCase(string tag)
    {
        for (int i = 0; i < _tags.Count; i++)
        {
            if (string.Equals(_tags[i], tag, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private void RaiseTagsChanged()
    {
        TagsChanged?.Invoke(_tags.ToArray());
    }

    private void CommitPendingInput()
    {
        string raw = _inputText;
        if (string.IsNullOrWhiteSpace(raw))
        {
            if (_inputText.Length > 0)
                InputText = string.Empty;
            return;
        }

        bool added = AddTag(raw);
        if (added || (!_allowDuplicates && ContainsTagIgnoreCase(raw.Trim())))
        {
            _inputText = string.Empty;
            _caretIndex = 0;
            ResetCaretBlink();
            InvalidateMeasure();
            InvalidateVisual();
            InputTextChanged?.Invoke(_inputText);
        }
    }

    private MacTextStyle BuildInputStyle(MacTheme theme, MacColor color)
    {
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        return theme.Typography.GetStyle(MacTypographyRole.Body, ApplyElementOpacity(color), MacTextAlignment.Start) with
        {
            FontSize = fontSize,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };
    }

    private void ResetCaretBlink()
    {
        _caretTimer = 0d;
        _caretVisible = true;
    }

    private int HitTestChipClose(MacPoint point)
    {
        for (int i = 0; i < _chipCloseRects.Count; i++)
        {
            if (!_chipCloseRects[i].IsEmpty && _chipCloseRects[i].Inflate(2.5f, 2.5f).Contains(point))
                return i;
        }
        return -1;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        int closeIdx = HitTestChipClose(e.Position);
        Cursor = closeIdx >= 0 ? MacCursorType.Hand : MacCursorType.IBeam;
        if (_hoveredCloseIndex != closeIdx)
        {
            _hoveredCloseIndex = closeIdx;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredCloseIndex != -1)
        {
            _hoveredCloseIndex = -1;
            InvalidateVisual();
        }
        Cursor = MacCursorType.IBeam;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int closeIdx = HitTestChipClose(e.Position);
        if (closeIdx >= 0 && closeIdx < _tags.Count)
        {
            _pressedCloseIndex = closeIdx;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        _pressedCloseIndex = -1;
        if (!_inputRect.IsEmpty)
        {
            MacTextStyle style = BuildInputStyle(EffectiveTheme, EffectiveTheme.LabelColor);
            float localX = Math.Max(0f, e.Position.X - _inputRect.X);
            CaretIndex = MacTextMetrics.HitTestCaretIndex(_inputText, localX, style);
        }
        else
        {
            CaretIndex = _inputText.Length;
        }

        ResetCaretBlink();
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedCloseIndex < 0)
            return;

        int idx = _pressedCloseIndex;
        _pressedCloseIndex = -1;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && idx < _chipCloseRects.Count && idx < _tags.Count &&
            _chipCloseRects[idx].Inflate(3f, 3f).Contains(e.Position))
        {
            RemoveTagAt(idx);
        }
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (!IsEnabled || string.IsNullOrEmpty(e.Text))
            return;

        bool inputModified = false;

        for (int i = 0; i < e.Text.Length; i++)
        {
            char c = e.Text[i];
            if (c == ',')
            {
                CommitPendingInput();
                e.Handled = true;
                continue;
            }

            if (char.IsControl(c))
                continue;

            int pos = MathHelper.Clamp(_caretIndex, 0, _inputText.Length);
            _inputText = _inputText.Insert(pos, c.ToString());
            _caretIndex = pos + 1;
            inputModified = true;
            e.Handled = true;
        }

        if (inputModified)
        {
            ResetCaretBlink();
            InvalidateMeasure();
            InvalidateVisual();
            InputTextChanged?.Invoke(_inputText);
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        switch (e.Key)
        {
            case MacKey.Enter:
                CommitPendingInput();
                e.Handled = true;
                break;

            case MacKey.Backspace:
                if (_inputText.Length == 0)
                {
                    if (_tags.Count > 0)
                    {
                        RemoveTagAt(_tags.Count - 1);
                    }
                }
                else if (_caretIndex > 0)
                {
                    int removeAt = MacInputHelpers.StepPreviousCodePoint(_inputText, _caretIndex);
                    int removeLen = _caretIndex - removeAt;
                    if (removeLen > 0)
                    {
                        _inputText = _inputText.Remove(removeAt, removeLen);
                        _caretIndex = removeAt;
                        ResetCaretBlink();
                        InvalidateMeasure();
                        InvalidateVisual();
                        InputTextChanged?.Invoke(_inputText);
                    }
                }
                e.Handled = true;
                break;

            case MacKey.Delete:
                if (_caretIndex < _inputText.Length)
                {
                    int nextIndex = MacInputHelpers.StepNextCodePoint(_inputText, _caretIndex);
                    int removeLen = nextIndex - _caretIndex;
                    if (removeLen > 0)
                    {
                        _inputText = _inputText.Remove(_caretIndex, removeLen);
                        ResetCaretBlink();
                        InvalidateMeasure();
                        InvalidateVisual();
                        InputTextChanged?.Invoke(_inputText);
                    }
                }
                e.Handled = true;
                break;

            case MacKey.Left:
                CaretIndex = MacInputHelpers.StepPreviousCodePoint(_inputText, _caretIndex);
                e.Handled = true;
                break;

            case MacKey.Right:
                CaretIndex = MacInputHelpers.StepNextCodePoint(_inputText, _caretIndex);
                e.Handled = true;
                break;

            case MacKey.Home:
                CaretIndex = 0;
                e.Handled = true;
                break;

            case MacKey.End:
                CaretIndex = _inputText.Length;
                e.Handled = true;
                break;

            case MacKey.Escape:
                if (_inputText.Length > 0)
                {
                    InputText = string.Empty;
                }
                else if (IsFocused)
                {
                    MacInputHelpers.ClearFocusOnce(this);
                }
                e.Handled = true;
                break;
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (isFocused)
        {
            _caretIndex = MathHelper.Clamp(_caretIndex, 0, _inputText.Length);
            ResetCaretBlink();
        }
        else
        {
            _caretVisible = false;
        }

        InvalidateVisual();
    }

    public override bool IsAcceptingTextInput => IsEnabled;

    public override bool HasActiveAnimation => (IsFocused && IsEnabled) || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        (IsFocused && IsEnabled) ? ComputePeriodicWakeDelay(_caretTimer, 0.53) : (double?)null;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!IsFocused || !IsEnabled || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        bool prevVisible = _caretVisible;
        _caretTimer += deltaTime;
        if (_caretTimer >= 0.53)
        {
            _caretTimer %= 0.53;
            _caretVisible = !_caretVisible;
        }

        if (prevVisible != _caretVisible)
            InvalidateCaretVisual();
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        float minH = Math.Max(30f, MacSelectorChrome.GetSelectorHeight(_controlSize) + 2f);
        float w = float.IsInfinity(availableSize.Width) ? 280f : availableSize.Width;
        float innerW = Math.Max(60f, w - FieldPadX * 2f);

        float contentH = CalculateFlowHeight(innerW, theme);
        return new MacSize(Math.Max(140f, w), Math.Max(minH, contentH + FieldPadY * 2f));
    }

    private float CalculateFlowHeight(float contentW, MacTheme theme)
    {
        float x = 0f;
        float y = 0f;

        for (int i = 0; i < _tags.Count; i++)
        {
            float chipW = Math.Min(contentW, MacSelectorChrome.MeasureTagChipWidth(_tags[i], MacIconGlyph.None, isClosable: true, theme));
            if (x > 0f && x + chipW > contentW)
            {
                x = 0f;
                y += ChipHeight + ChipGapY;
            }
            x += chipW + ChipGapX;
        }

        MacTextStyle inputStyle = BuildInputStyle(theme, theme.LabelColor);
        float textW = MacTextMetrics.MeasureSingleLineWidth(_inputText, inputStyle) + 12f;
        float neededInputW = Math.Min(contentW, Math.Max(MinInputSlotWidth, textW));

        if (x > 0f && x + neededInputW > contentW)
        {
            y += ChipHeight + ChipGapY;
        }

        return y + ChipHeight;
    }

    public override MacRect? GetImeCaretRect()
    {
        if (!IsFocused || !IsEnabled || Bounds.IsEmpty)
            return null;

        UpdateLayoutHitRects(Bounds);
        if (_inputRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;
        MacTextStyle textStyle = BuildInputStyle(theme, theme.LabelColor);
        int clampedCaret = MathHelper.Clamp(_caretIndex, 0, _inputText.Length);
        float caretOffsetX = _inputText.Length > 0
            ? MacTextMetrics.MeasurePrefixWidth(_inputText, clampedCaret, textStyle)
            : 0.5f;
        float scrollShift = caretOffsetX > _inputRect.Width - 4f
            ? caretOffsetX - (_inputRect.Width - 4f)
            : 0f;

        float caretX = MathHelper.Clamp(_inputRect.X + caretOffsetX - scrollShift, _inputRect.Left, _inputRect.Right);
        float caretH = Math.Min(Math.Max(1f, _inputRect.Height - 4f), textStyle.FontSize * 1.2f);
        float rawCaretY = _inputRect.Y + (_inputRect.Height - caretH) * 0.5f;
        float minY = Bounds.Top + FieldPadY;
        float maxY = Math.Max(minY, Bounds.Bottom - FieldPadY - caretH);
        float caretY = MathHelper.Clamp(rawCaretY, minY, maxY);
        return new MacRect(caretX, caretY, 1.5f, Math.Max(1f, caretH));
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        UpdateLayoutHitRects(bounds);
    }

    private void UpdateLayoutHitRects(MacRect bounds)
    {
        _chipCloseRects.Clear();
        _inputRect = MacRect.Empty;

        if (bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect inner = new(
            bounds.X + FieldPadX,
            bounds.Y + FieldPadY,
            Math.Max(0f, bounds.Width - FieldPadX * 2f),
            Math.Max(0f, bounds.Height - FieldPadY * 2f));

        if (inner.IsEmpty)
            return;

        float totalFlowH = CalculateFlowHeight(inner.Width, theme);
        float x = inner.X;
        float y = inner.Y + Math.Max(0f, (inner.Height - totalFlowH) * 0.5f);
        const float closeSize = 13f;

        for (int i = 0; i < _tags.Count; i++)
        {
            float chipW = Math.Min(inner.Width, MacSelectorChrome.MeasureTagChipWidth(_tags[i], MacIconGlyph.None, isClosable: true, theme));
            if (x > inner.X && x + chipW > inner.Right)
            {
                x = inner.X;
                y += ChipHeight + ChipGapY;
            }

            MacRect chipRect = new(x, y, chipW, ChipHeight);
            _chipCloseRects.Add(new MacRect(
                chipRect.Right - 4.5f - closeSize,
                chipRect.Y + (chipRect.Height - closeSize) * 0.5f,
                closeSize,
                closeSize));
            x += chipW + ChipGapX;
        }

        MacTextStyle textStyle = BuildInputStyle(theme, theme.LabelColor);
        float measuredInputW = MacTextMetrics.MeasureSingleLineWidth(_inputText, textStyle) + 12f;
        float minSlotW = Math.Min(inner.Width, Math.Max(MinInputSlotWidth, measuredInputW));
        if (x > inner.X && x + minSlotW > inner.Right)
        {
            x = inner.X;
            y += ChipHeight + ChipGapY;
        }

        float inputW = Math.Max(0f, inner.Right - x);
        _inputRect = new MacRect(x + 2f, y, Math.Max(0f, inputW - 2f), ChipHeight);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = ControlSizeMetrics.GetCornerRadius(_controlSize, theme.IsLiquidGlass);

        MacSelectorChrome.DrawInputWell(
            canvas,
            Bounds,
            radius,
            theme,
            IsFocused,
            IsEnabled,
            ApplyElementOpacity,
            IsHovered);

        _chipCloseRects.Clear();
        _inputRect = MacRect.Empty;

        MacRect inner = new(
            Bounds.X + FieldPadX,
            Bounds.Y + FieldPadY,
            Math.Max(0f, Bounds.Width - FieldPadX * 2f),
            Math.Max(0f, Bounds.Height - FieldPadY * 2f));

        if (inner.IsEmpty)
            return;

        canvas.Save();
        canvas.ClipRect(inner.Inflate(1f, 1f));

        float totalFlowH = CalculateFlowHeight(inner.Width, theme);
        float startY = inner.Y + Math.Max(0f, (inner.Height - totalFlowH) * 0.5f);
        float x = inner.X;
        float y = startY;

        for (int i = 0; i < _tags.Count; i++)
        {
            string tag = _tags[i];
            float chipW = Math.Min(inner.Width, MacSelectorChrome.MeasureTagChipWidth(tag, MacIconGlyph.None, isClosable: true, theme));
            if (x > inner.X && x + chipW > inner.Right)
            {
                x = inner.X;
                y += ChipHeight + ChipGapY;
            }

            MacRect chipRect = new(x, y, chipW, ChipHeight);
            MacSelectorChrome.DrawTagChip(
                canvas,
                chipRect,
                tag,
                MacIconGlyph.None,
                _tagColor,
                theme,
                isClosable: true,
                isCloseHovered: _hoveredCloseIndex == i,
                isClosePressed: _pressedCloseIndex == i,
                applyOpacity: ApplyElementOpacity,
                out MacRect closeRect);

            _chipCloseRects.Add(closeRect);
            x += chipW + ChipGapX;
        }

        // Inline live typing area
        MacTextStyle textStyle = BuildInputStyle(theme, theme.LabelColor);
        float measuredInputW = MacTextMetrics.MeasureSingleLineWidth(_inputText, textStyle) + 12f;
        float minSlotW = Math.Min(inner.Width, Math.Max(MinInputSlotWidth, measuredInputW));

        if (x > inner.X && x + minSlotW > inner.Right)
        {
            x = inner.X;
            y += ChipHeight + ChipGapY;
        }

        float inputW = Math.Max(0f, inner.Right - x);
        _inputRect = new MacRect(x + 2f, y, Math.Max(0f, inputW - 2f), ChipHeight);

        if (!_inputRect.IsEmpty)
        {
            canvas.Save();
            canvas.ClipRect(_inputRect.Inflate(1f, 0f));

            if (_inputText.Length > 0)
            {
                float caretOffsetX = MacTextMetrics.MeasurePrefixWidth(_inputText, _caretIndex, textStyle);
                float scrollShift = caretOffsetX > _inputRect.Width - 4f
                    ? caretOffsetX - (_inputRect.Width - 4f)
                    : 0f;

                MacRect shifted = new(_inputRect.X - scrollShift, _inputRect.Y, _inputRect.Width + scrollShift + 8f, _inputRect.Height);
                canvas.DrawText(_inputText, shifted, textStyle);

                if (IsFocused && _caretVisible && IsEnabled)
                {
                    float caretX = _inputRect.X + caretOffsetX - scrollShift;
                    float caretH = Math.Min(_inputRect.Height - 4f, textStyle.FontSize * 1.2f);
                    float caretY = _inputRect.Y + (_inputRect.Height - caretH) * 0.5f;
                    canvas.DrawLine(
                        new MacPoint(caretX, caretY),
                        new MacPoint(caretX, caretY + caretH),
                        ApplyElementOpacity(theme.AccentColor),
                        1.5f,
                        roundCap: true);
                }
            }
            else
            {
                if (_tags.Count == 0 && !string.IsNullOrEmpty(_placeholder))
                {
                    MacTextStyle phStyle = BuildInputStyle(theme, theme.TertiaryLabelColor);
                    canvas.DrawText(_placeholder, _inputRect, phStyle);
                }
                else if (_tags.Count > 0 && IsFocused && !string.IsNullOrEmpty(_placeholder) && (_maxTags <= 0 || _tags.Count < _maxTags))
                {
                    MacTextStyle phStyle = BuildInputStyle(theme, theme.QuaternaryLabelColor);
                    canvas.DrawText(_placeholder, _inputRect, phStyle);
                }

                if (IsFocused && _caretVisible && IsEnabled)
                {
                    float caretH = Math.Min(_inputRect.Height - 4f, textStyle.FontSize * 1.2f);
                    float caretY = _inputRect.Y + (_inputRect.Height - caretH) * 0.5f;
                    canvas.DrawLine(
                        new MacPoint(_inputRect.X + 0.5f, caretY),
                        new MacPoint(_inputRect.X + 0.5f, caretY + caretH),
                        ApplyElementOpacity(theme.AccentColor),
                        1.5f,
                        roundCap: true);
                }
            }

            canvas.Restore();
        }

        canvas.Restore();
    }
}
