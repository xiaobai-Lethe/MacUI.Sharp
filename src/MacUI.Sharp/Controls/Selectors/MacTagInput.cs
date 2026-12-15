using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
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
    private readonly MacSingleLineEditCore _editCore = new();
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private string _placeholder = "Add tag...";
    private bool _allowDuplicates;
    private int _maxTags;
    private MacTagColor _tagColor = MacTagColor.Accent;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;

    private MacRect _inputRect = MacRect.Empty;
    private float _inputScrollShift;
    private int _hoveredCloseIndex = -1;
    private int _pressedCloseIndex = -1;
    private bool _isSelectingWithPointer;
    private int _lastPreeditLength;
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

        _editCore.TextChanged += OnEditCoreTextChanged;
        _editCore.StateChanged += OnEditCoreStateChanged;
    }

    public IReadOnlyList<string> Tags
    {
        get => _tags;
        set => SetTags(value);
    }

    public string InputText
    {
        get => _editCore.Text;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_editCore.Text, next, StringComparison.Ordinal))
                return;

            SetInputTextProgrammatic(next);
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
        get => _editCore.CaretIndex;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, _editCore.Text.Length);
            if (_editCore.CaretIndex == clamped && !_editCore.HasSelection)
                return;

            _editCore.CaretIndex = clamped;
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Start UTF-16 character index of the active draft selection.
    /// </summary>
    public int SelectionStart => _editCore.SelectionStart;

    /// <summary>
    /// Length in UTF-16 code units of the active draft selection.
    /// </summary>
    public int SelectionLength => _editCore.SelectionLength;

    /// <summary>
    /// Indicates whether one or more draft characters are currently selected.
    /// </summary>
    public bool HasSelection => _editCore.HasSelection;

    /// <summary>
    /// Currently selected substring within <see cref="InputText"/>.
    /// </summary>
    public string SelectedText => _editCore.SelectedText;

    /// <summary>
    /// Current in-progress native IME pre-edit composition string, or empty when not composing.
    /// </summary>
    public string ImeCompositionText => _editCore.ImePreeditText;

    /// <summary>
    /// Indicates whether a native IME composition session is currently active in the draft input.
    /// </summary>
    public bool IsImeComposing => _editCore.IsComposingIme;

    public bool CanUndo => _editCore.CanUndo;

    public bool CanRedo => _editCore.CanRedo;

    public void SelectAll() => _editCore.SelectAll();

    public void ClearSelection() => _editCore.ClearSelection();

    public bool Undo() => _editCore.Undo();

    public bool Redo() => _editCore.Redo();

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

    private void OnEditCoreTextChanged(string text)
    {
        _lastPreeditLength = _editCore.ImePreeditText.Length;
        if (text.Length == 0)
            _inputScrollShift = 0f;

        ResetCaretBlink();
        InvalidateMeasure();
        InvalidateVisual();
        InputTextChanged?.Invoke(text);
    }

    private void OnEditCoreStateChanged()
    {
        int preeditLen = _editCore.ImePreeditText.Length;
        bool preeditChanged = preeditLen != _lastPreeditLength;
        _lastPreeditLength = preeditLen;

        ResetCaretBlink();
        if (preeditChanged)
            InvalidateMeasure();
        InvalidateVisual();
    }

    private void SetInputTextProgrammatic(string next)
    {
        _editCore.SetTextProgrammatic(next, resetUndo: true);
        _lastPreeditLength = _editCore.ImePreeditText.Length;
        if (_editCore.Text.Length == 0)
            _inputScrollShift = 0f;
    }

    private IMacClipboard ResolveClipboard() =>
        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard);

    private void CommitPendingInput()
    {
        string raw = _editCore.Text;
        if (string.IsNullOrWhiteSpace(raw))
        {
            if (raw.Length > 0)
                SetInputTextProgrammatic(string.Empty);
            return;
        }

        bool added = AddTag(raw);
        if (added || (!_allowDuplicates && ContainsTagIgnoreCase(raw.Trim())))
        {
            SetInputTextProgrammatic(string.Empty);
        }
    }

    private static string FilterNonControlChars(string source, int startIndex, int length)
    {
        var sb = new StringBuilder(length);
        int end = startIndex + length;
        for (int i = startIndex; i < end; i++)
        {
            char c = source[i];
            if (!char.IsControl(c))
                sb.Append(c);
        }
        return sb.ToString();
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
        if (e == null)
            return;

        if (_isSelectingWithPointer && IsEnabled && !_inputRect.IsEmpty)
        {
            Cursor = MacCursorType.IBeam;
            MacTextStyle style = BuildInputStyle(EffectiveTheme, EffectiveTheme.LabelColor);
            float localX = Math.Max(0f, e.Position.X - _inputRect.X + _inputScrollShift);
            _editCore.SetCaretFromPoint(localX, style, extendSelection: true);
            e.Handled = true;
            return;
        }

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
        if (e == null || e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int closeIdx = HitTestChipClose(e.Position);
        if (closeIdx >= 0 && closeIdx < _tags.Count)
        {
            _isSelectingWithPointer = false;
            _pressedCloseIndex = closeIdx;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        _pressedCloseIndex = -1;
        if (!_inputRect.IsEmpty)
        {
            MacTextStyle style = BuildInputStyle(EffectiveTheme, EffectiveTheme.LabelColor);
            float localX = Math.Max(0f, e.Position.X - _inputRect.X + _inputScrollShift);
            if (e.ClickCount >= 3)
            {
                _isSelectingWithPointer = false;
                _editCore.SelectAll();
            }
            else if (e.ClickCount == 2)
            {
                _isSelectingWithPointer = false;
                int hit = _editCore.SetCaretFromPoint(localX, style);
                _editCore.SelectWordAt(hit);
            }
            else
            {
                _isSelectingWithPointer = true;
                _editCore.SetCaretFromPoint(localX, style, extendSelection: MacInputHelpers.HasShiftModifier(e.Modifiers));
            }
        }
        else
        {
            _isSelectingWithPointer = false;
            _editCore.CaretIndex = _editCore.Text.Length;
            _editCore.ClearSelection();
        }

        ResetCaretBlink();
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (e == null)
            return;

        if (_isSelectingWithPointer)
        {
            _isSelectingWithPointer = false;
            e.Handled = true;
        }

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

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_isSelectingWithPointer || _pressedCloseIndex >= 0)
        {
            _isSelectingWithPointer = false;
            _pressedCloseIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (e == null || !IsEnabled || string.IsNullOrEmpty(e.Text))
            return;

        if (e.Text.IndexOf(',') < 0)
        {
            _editCore.HandleTextInput(e);
            return;
        }

        string text = e.Text;
        int segStart = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            bool isEnd = i == text.Length;
            bool isComma = !isEnd && text[i] == ',';
            if (!isEnd && !isComma)
                continue;

            if (i > segStart)
            {
                string segment = FilterNonControlChars(text, segStart, i - segStart);
                if (segment.Length > 0)
                {
                    _editCore.InsertText(segment);
                    e.Handled = true;
                }
            }

            if (isComma)
            {
                CommitPendingInput();
                e.Handled = true;
            }

            segStart = i + 1;
        }
    }

    public override void OnImeComposition(MacImeCompositionEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (e.IsCommitted && !string.IsNullOrEmpty(e.CompositionText) && e.CompositionText.IndexOf(',') >= 0)
        {
            _editCore.ClearImeComposition();
            var textArgs = new MacTextInputEventArgs(e.CompositionText);
            OnTextInput(textArgs);
            e.Handled = true;
            return;
        }

        _editCore.HandleImeComposition(e);
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (_editCore.IsComposingIme)
        {
            _editCore.HandleKeyDown(e, ResolveClipboard());
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case MacKey.Enter:
            case MacKey.NumpadEnter:
                CommitPendingInput();
                e.Handled = true;
                return;

            case MacKey.Backspace:
                if (_editCore.Text.Length == 0 && !_editCore.HasSelection)
                {
                    if (_tags.Count > 0)
                    {
                        RemoveTagAt(_tags.Count - 1);
                    }
                    e.Handled = true;
                    return;
                }
                break;

            case MacKey.Escape:
                if (_editCore.Text.Length > 0)
                {
                    InputText = string.Empty;
                }
                else if (IsFocused)
                {
                    MacInputHelpers.ClearFocusOnce(this);
                }
                e.Handled = true;
                return;
        }

        _editCore.HandleKeyDown(e, ResolveClipboard());
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (isFocused)
        {
            ResetCaretBlink();
        }
        else
        {
            _caretVisible = false;
            _isSelectingWithPointer = false;
            _editCore.ClearImeComposition();
        }

        InvalidateVisual();
    }

    public override bool SupportsInlineImeComposition => true;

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
        string displayText = _editCore.GetDisplayTextWithPreedit(out _, out _);
        float textW = MacTextMetrics.MeasureSingleLineWidth(displayText, inputStyle) + 12f;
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
        string displayText = _editCore.GetDisplayTextWithPreedit(out _, out _);
        float caretOffsetX = displayText.Length > 0
            ? _editCore.MeasureCaretOffsetX(textStyle)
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
        string displayText = _editCore.GetDisplayTextWithPreedit(out _, out _);
        float measuredInputW = MacTextMetrics.MeasureSingleLineWidth(displayText, textStyle) + 12f;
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
        try
        {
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
            string displayText = _editCore.GetDisplayTextWithPreedit(out int preeditStart, out int preeditLength);
            bool hasPreedit = _editCore.IsComposingIme &&
                              preeditLength > 0 &&
                              preeditStart >= 0 &&
                              preeditStart <= displayText.Length;

            float measuredInputW = MacTextMetrics.MeasureSingleLineWidth(displayText, textStyle) + 12f;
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
                try
                {
                    canvas.ClipRect(_inputRect.Inflate(1f, 0f));

                    if (displayText.Length > 0)
                    {
                        float caretOffsetX = _editCore.MeasureCaretOffsetX(textStyle);
                        float totalTextWidth = MacInputHelpers.MeasureLineWidth(canvas, displayText, textStyle);
                        float scrollShift = caretOffsetX > _inputRect.Width - 4f
                            ? caretOffsetX - (_inputRect.Width - 4f)
                            : 0f;
                        _inputScrollShift = scrollShift;

                        int safePreeditLength = hasPreedit
                            ? Math.Min(displayText.Length - preeditStart, preeditLength)
                            : 0;

                        // Selection highlight (hidden during active IME pre-edit)
                        if (!hasPreedit && _editCore.HasSelection)
                        {
                            int selStart = MathHelper.Clamp(_editCore.SelectionStart, 0, displayText.Length);
                            int selEnd = MathHelper.Clamp(_editCore.SelectionStart + _editCore.SelectionLength, selStart, displayText.Length);
                            if (selEnd > selStart)
                            {
                                float selStartX = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, selStart, textStyle);
                                float selEndX = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, selEnd, textStyle);
                                float selLeftX = Math.Min(selStartX, selEndX);
                                float selRightX = Math.Max(selStartX, selEndX);
                                float selW = Math.Max(2f, selRightX - selLeftX);
                                float selH = Math.Min(Math.Max(1f, _inputRect.Height - 2f), textStyle.FontSize * 1.28f);
                                float selY = _inputRect.Y + (_inputRect.Height - selH) * 0.5f;

                                MacRect selRect = new(_inputRect.X + selLeftX - scrollShift, selY, selW, selH);
                                MacColor selFill = MacInputHelpers.ResolveSelectionHighlightColor(theme, IsFocused);
                                canvas.DrawRoundRect(
                                    selRect,
                                    new MacCornerRadius(3f),
                                    new MacSolidBrush(ApplyElementOpacity(selFill)),
                                    squircle: false);
                            }
                        }
                        else if (hasPreedit && safePreeditLength > 0)
                        {
                            DrawImeTargetClauseHighlights(
                                canvas,
                                displayText,
                                preeditStart,
                                safePreeditLength,
                                _inputRect,
                                scrollShift,
                                textStyle,
                                theme);
                        }

                        MacRect shifted = new(
                            _inputRect.X - scrollShift,
                            _inputRect.Y,
                            Math.Max(_inputRect.Width + scrollShift, totalTextWidth) + 8f,
                            _inputRect.Height);
                        canvas.DrawText(displayText, shifted, textStyle);

                        if (hasPreedit && safePreeditLength > 0)
                        {
                            DrawImePreeditUnderline(
                                canvas,
                                displayText,
                                preeditStart,
                                safePreeditLength,
                                _inputRect,
                                scrollShift,
                                textStyle,
                                theme);
                        }

                        if (IsFocused && _caretVisible && IsEnabled && (!_editCore.HasSelection || hasPreedit))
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
                        _inputScrollShift = 0f;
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
                }
                finally
                {
                    canvas.Restore();
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void DrawImeTargetClauseHighlights(
        IMacCanvas canvas,
        string displayText,
        int preeditStart,
        int preeditLength,
        MacRect textRect,
        float scrollShift,
        MacTextStyle style,
        MacTheme theme)
    {
        IReadOnlyList<MacImeClauseSpan>? clauses = _editCore.ImeClauses;
        if (clauses == null || clauses.Count == 0)
            return;

        float bandH = Math.Min(Math.Max(1f, textRect.Height - 2f), style.FontSize * 1.28f);
        float bandY = textRect.Y + (textRect.Height - bandH) * 0.5f;
        MacColor targetBg = theme.AccentSelection.MultiplyOpacity(0.65);

        for (int i = 0; i < clauses.Count; i++)
        {
            MacImeClauseSpan clause = clauses[i];
            if (clause.Attribute != MacImeClauseAttribute.TargetConverted &&
                clause.Attribute != MacImeClauseAttribute.TargetNotConverted)
            {
                continue;
            }

            int cStart = preeditStart + MathHelper.Clamp(clause.StartIndex, 0, preeditLength);
            int cEnd = preeditStart + MathHelper.Clamp(clause.StartIndex + clause.Length, 0, preeditLength);
            if (cEnd <= cStart)
                continue;

            float x0 = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, cStart, style);
            float x1 = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, cEnd, style);
            float leftX = Math.Min(x0, x1);
            float rightX = Math.Max(leftX + 2f, Math.Max(x0, x1));
            MacRect pill = new(textRect.X + leftX - scrollShift, bandY, rightX - leftX, bandH);
            canvas.DrawRoundRect(pill, new MacCornerRadius(3f), new MacSolidBrush(ApplyElementOpacity(targetBg)), squircle: false);
        }
    }

    private void DrawImePreeditUnderline(
        IMacCanvas canvas,
        string displayText,
        int preeditStart,
        int preeditLength,
        MacRect textRect,
        float scrollShift,
        MacTextStyle style,
        MacTheme theme)
    {
        float textBandH = Math.Min(Math.Max(1f, textRect.Height - 4f), style.FontSize * 1.2f);
        float underlineY = Math.Min(textRect.Bottom - 1f, textRect.Y + (textRect.Height + textBandH) * 0.5f);

        IReadOnlyList<MacImeClauseSpan>? clauses = _editCore.ImeClauses;
        bool drewClause = false;

        if (clauses != null && clauses.Count > 0)
        {
            for (int i = 0; i < clauses.Count; i++)
            {
                MacImeClauseSpan clause = clauses[i];
                int cStart = preeditStart + MathHelper.Clamp(clause.StartIndex, 0, preeditLength);
                int cEnd = preeditStart + MathHelper.Clamp(clause.StartIndex + clause.Length, 0, preeditLength);
                if (cEnd <= cStart)
                    continue;

                float x0 = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, cStart, style);
                float x1 = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, cEnd, style);
                float leftX = Math.Min(x0, x1);
                float rightX = Math.Max(leftX + 2f, Math.Max(x0, x1));

                MacColor lineColor;
                float thickness;
                switch (clause.Attribute)
                {
                    case MacImeClauseAttribute.TargetConverted:
                    case MacImeClauseAttribute.TargetNotConverted:
                        lineColor = theme.AccentColor.WithOpacity(theme.IsDark ? 0.95 : 0.90);
                        thickness = 2f;
                        break;

                    case MacImeClauseAttribute.InputError:
                        lineColor = MacInputHelpers.ResolveValidationErrorColor(theme);
                        thickness = 1.75f;
                        break;

                    case MacImeClauseAttribute.Converted:
                        lineColor = theme.SecondaryLabelColor.WithOpacity(0.75);
                        thickness = 1.15f;
                        break;

                    default:
                        lineColor = theme.AccentColor.WithOpacity(theme.IsDark ? 0.80 : 0.72);
                        thickness = 1.4f;
                        break;
                }

                canvas.DrawLine(
                    new MacPoint(textRect.X + leftX - scrollShift, underlineY),
                    new MacPoint(textRect.X + rightX - scrollShift, underlineY),
                    ApplyElementOpacity(lineColor),
                    thickness,
                    roundCap: true);
                drewClause = true;
            }
        }

        if (!drewClause)
        {
            float compStartX = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, preeditStart, style);
            float compEndX = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, preeditStart + preeditLength, style);
            float compLeftX = Math.Min(compStartX, compEndX);
            float compRightX = Math.Max(compLeftX + 2f, Math.Max(compStartX, compEndX));
            MacColor underlineColor = theme.AccentColor.WithOpacity(theme.IsDark ? 0.85 : 0.78);

            canvas.DrawLine(
                new MacPoint(textRect.X + compLeftX - scrollShift, underlineY),
                new MacPoint(textRect.X + compRightX - scrollShift, underlineY),
                ApplyElementOpacity(underlineColor),
                1.5f,
                roundCap: true);
        }
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.TextBox;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_placeholder))
            return _placeholder;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Tag Input";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        _tags.Count > 0 ? string.Join(", ", _tags) : _editCore.Text;
}
