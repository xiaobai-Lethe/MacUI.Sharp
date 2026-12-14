using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS single-line recessed text field featuring Squircle corners,
/// 3px translucent focus ring halo, placeholder text, blinking caret, password masking,
/// text selection with translucent accent highlight, undo/redo history, cross-platform
/// clipboard operations, validation error feedback, and complete keyboard editing.
/// </summary>
public class MacTextField : MacElement, IMacValidatable
{
    private readonly MacUndoRedoStack<string> _undoStack = new(100);
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private string _text = string.Empty;
    private string _placeholder = string.Empty;
    private bool _isPassword;
    private bool _isReadOnly;
    private int _maxLength;
    private int _caretIndex;
    private MacTextSelection _selection = MacTextSelection.Empty;
    private ControlSize _size = ControlSize.Regular;
    private MacFlowDirection _flowDirection = MacFlowDirection.Auto;
    private MacValidationResult? _validation;

    private bool _isSelectingWithPointer;
    private float _scrollShift;
    private double _caretTimer;
    private bool _caretVisible = true;
    private string _imeCompositionText = string.Empty;
    private int _imeCursorIndex;

    public event Action<string>? TextChanged;
    public event Action<string>? Submitted;
    public event Action<MacValidationResult>? ValidationStateChanged;

    public MacTextField(string placeholder = "")
    {
        _placeholder = placeholder ?? string.Empty;
        IsFocusable = true;
        Cursor = MacCursorType.IBeam;
    }

    public string Text
    {
        get => _text;
        set
        {
            string next = value ?? string.Empty;
            if (_maxLength > 0 && next.Length > _maxLength)
                next = next.Substring(0, _maxLength);

            if (string.Equals(_text, next, StringComparison.Ordinal))
                return;

            _text = next;
            _undoStack.Clear();
            ClearImeCompositionState();
            _caretIndex = MathHelper.Clamp(_caretIndex, 0, _text.Length);
            _selection = MacTextSelection.CaretAt(_caretIndex);
            if (_text.Length == 0)
                _scrollShift = 0f;
            else
                EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
            TextChanged?.Invoke(_text);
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

    public bool IsPassword
    {
        get => _isPassword;
        set
        {
            if (_isPassword == value) return;
            _isPassword = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, blocks text input, deletion, cut, paste, and undo/redo while still
    /// allowing focus, cursor navigation, text selection, and clipboard copy (<c>Ctrl+C</c>).
    /// </summary>
    public bool IsReadOnly
    {
        get => _isReadOnly;
        set
        {
            if (_isReadOnly == value) return;
            _isReadOnly = value;
            if (_isReadOnly)
                ClearImeCompositionState();
            InvalidateVisual();
        }
    }

    public int MaxLength
    {
        get => _maxLength;
        set
        {
            _maxLength = Math.Max(0, value);
            if (_maxLength > 0 && _text.Length > _maxLength)
                Text = _text.Substring(0, _maxLength);
        }
    }

    public int CaretIndex
    {
        get => _caretIndex;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, _text.Length);
            MacTextSelection collapsed = MacTextSelection.CaretAt(clamped);
            if (_caretIndex == clamped && _selection == collapsed)
                return;

            _caretIndex = clamped;
            _selection = collapsed;
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    public MacTextSelection Selection
    {
        get => _selection;
        set
        {
            MacTextSelection clamped = value.Clamp(_text.Length);
            if (_selection == clamped && _caretIndex == clamped.Caret)
                return;

            _selection = clamped;
            _caretIndex = clamped.Caret;
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    public string SelectedText => _selection.GetSelectedText(_text);

    public bool CanUndo => _undoStack.CanUndo;

    public bool CanRedo => _undoStack.CanRedo;

    /// <summary>
    /// Enables the built-in bilingual right-click edit context menu (Undo, Redo, Cut, Copy, Paste, Select All).
    /// </summary>
    public bool EnableDefaultContextMenu { get; set; } = true;

    /// <summary>
    /// Current in-progress native IME pre-edit composition text, or empty when not composing.
    /// </summary>
    public string ImeCompositionText => _imeCompositionText;

    /// <summary>
    /// Indicates whether a native IME composition session is currently active in this field.
    /// </summary>
    public bool IsImeComposing => _imeCompositionText.Length > 0;

    public override bool SupportsInlineImeComposition => true;

    public override bool IsAcceptingTextInput => IsEnabled;

    public override bool HasActiveAnimation => IsFocused && IsEnabled && !_isReadOnly;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        (IsFocused && IsEnabled && !_isReadOnly) ? ComputePeriodicWakeDelay(_caretTimer, 0.53) : (double?)null;

    public ControlSize Size
    {
        get => _size;
        set
        {
            if (_size == value) return;
            _size = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Base Unicode BiDi writing direction (<see cref="MacFlowDirection.Auto"/> detects from the first strong character).
    /// Forwarded into <see cref="BuildTextStyle"/> for measurement, caret hit-testing, and rendering.
    /// </summary>
    public MacFlowDirection FlowDirection
    {
        get => _flowDirection;
        set
        {
            if (_flowDirection == value) return;
            _flowDirection = value;
            EnsureCaretVisible(GetTextContentRect().Width);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public Func<string, MacValidationResult>? Validator { get; set; }

    public MacValidationResult? Validation
    {
        get => _validation;
        set
        {
            if (Equals(_validation, value)) return;
            MacValidationResult previousState = ValidationState;
            _validation = value;
            InvalidateMeasure();
            InvalidateVisual();
            MacValidationResult nextState = ValidationState;
            if (!Equals(previousState, nextState))
                ValidationStateChanged?.Invoke(nextState);
        }
    }

    public MacValidationResult ValidationState
    {
        get => _validation ?? MacValidationResult.Success;
        set => Validation = value ?? MacValidationResult.Success;
    }

    public MacValidationResult Validate()
    {
        Func<string, MacValidationResult>? validator = Validator;
        if (validator != null)
        {
            ValidationState = validator(_text) ?? MacValidationResult.Success;
        }
        return ValidationState;
    }

    private bool HasValidationError => _validation != null && !_validation.IsValid;

    private bool HasValidationCaption => HasValidationError && !string.IsNullOrWhiteSpace(_validation!.Message);

    public void SelectAll()
    {
        Selection = MacTextSelection.SelectAll(_text);
    }

    public bool Undo()
    {
        if (!IsEnabled || _isReadOnly)
            return false;

        bool hadComposition = _imeCompositionText.Length > 0;
        ClearImeCompositionState();
        if (!_undoStack.TryUndo(_text, out string previous))
        {
            if (hadComposition)
                InvalidateVisual();
            return false;
        }

        ApplyHistorySnapshot(previous);
        return true;
    }

    public bool Redo()
    {
        if (!IsEnabled || _isReadOnly)
            return false;

        bool hadComposition = _imeCompositionText.Length > 0;
        ClearImeCompositionState();
        if (!_undoStack.TryRedo(_text, out string next))
        {
            if (hadComposition)
                InvalidateVisual();
            return false;
        }

        ApplyHistorySnapshot(next);
        return true;
    }

    public void Copy()
    {
        if (_isPassword || _selection.IsEmpty)
            return;

        string selected = SelectedText;
        if (selected.Length == 0)
            return;

        ResolveClipboard().SetText(selected);
    }

    public void Cut()
    {
        if (!IsEnabled || _isReadOnly || _isPassword)
            return;

        bool hadComposition = _imeCompositionText.Length > 0;
        ClearImeCompositionState();
        if (_selection.IsEmpty)
        {
            if (hadComposition)
                InvalidateVisual();
            return;
        }

        string selected = SelectedText;
        if (selected.Length == 0)
        {
            if (hadComposition)
                InvalidateVisual();
            return;
        }

        ResolveClipboard().SetText(selected);
        CommitInteractiveEdit(_selection.ReplaceSelection(_text, string.Empty, out int newCaret), newCaret);
    }

    public void Paste()
    {
        if (!IsEnabled || _isReadOnly)
            return;

        bool hadComposition = _imeCompositionText.Length > 0;
        ClearImeCompositionState();
        string? raw = ResolveClipboard().GetText();
        if (string.IsNullOrEmpty(raw))
        {
            if (hadComposition)
                InvalidateVisual();
            return;
        }

        string sanitized = MacInputHelpers.SanitizeSingleLineText(raw);
        if (sanitized.Length == 0)
        {
            if (hadComposition)
                InvalidateVisual();
            return;
        }

        InsertAtSelection(sanitized);
    }

    /// <summary>
    /// Additional leading horizontal inset for subclasses (such as <see cref="MacSearchField"/>).
    /// </summary>
    protected virtual float LeadingContentInset => 0f;

    /// <summary>
    /// Additional trailing horizontal inset for subclasses (such as <see cref="MacSearchField"/>).
    /// </summary>
    protected virtual float TrailingContentInset => 0f;

    /// <summary>
    /// Resolves corner radius for the field box. Overridden by <see cref="MacSearchField"/> for pill styling.
    /// </summary>
    protected virtual float ResolveCornerRadius(MacTheme theme) =>
        ControlSizeMetrics.GetCornerRadius(_size, theme.IsLiquidGlass);

    protected string GetDisplayText() =>
        _isPassword && _text.Length > 0 ? new string('\u2022', _text.Length) : _text;

    private float GetFieldBoxHeight() =>
        _size switch
        {
            ControlSize.Mini => 20f,
            ControlSize.Small => 24f,
            ControlSize.Regular => 28f,
            ControlSize.Large => 34f,
            _ => 28f
        };

    protected MacRect GetFieldBoxRect()
    {
        if (!HasValidationCaption)
            return Bounds;

        float boxH = GetFieldBoxHeight();
        if (Bounds.Height > boxH + 6f)
            return new MacRect(Bounds.X, Bounds.Y, Bounds.Width, boxH);

        return Bounds;
    }

    protected MacRect GetTextContentRect()
    {
        MacRect box = GetFieldBoxRect();
        float padH = 9f;
        float left = box.X + padH + LeadingContentInset;
        float right = box.Right - padH - TrailingContentInset;
        return new MacRect(left, box.Y, Math.Max(0f, right - left), box.Height);
    }

    protected MacTextStyle BuildTextStyle(MacTheme theme, MacColor color)
    {
        float fontSize = ControlSizeMetrics.GetFontSize(_size);
        return theme.Typography.GetStyle(MacTypographyRole.Body, ApplyElementOpacity(color), MacTextAlignment.Start) with
        {
            FontSize = fontSize,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None,
            FlowDirection = _flowDirection
        };
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (e.Button == MacPointerButton.Right)
        {
            if (EnableDefaultContextMenu)
            {
                bool editable = !_isReadOnly;
                bool hasSelection = !_selection.IsEmpty;
                if (MacTextEditContextMenu.TryShow(
                    this,
                    e.Position,
                    canUndo: editable && CanUndo,
                    canRedo: editable && CanRedo,
                    canCut: editable && !_isPassword && hasSelection,
                    canCopy: !_isPassword && hasSelection,
                    canPaste: editable && MacTextEditContextMenu.HasClipboardText(ResolveClipboard()),
                    canSelectAll: _text.Length > 0,
                    onUndo: () => Undo(),
                    onRedo: () => Redo(),
                    onCut: Cut,
                    onCopy: Copy,
                    onPaste: Paste,
                    onSelectAll: SelectAll))
                {
                    e.Handled = true;
                }
            }
            return;
        }

        if (e.Button != MacPointerButton.Left)
            return;

        ClearImeCompositionState();

        MacRect textRect = GetTextContentRect();
        string display = GetDisplayText();
        MacTextStyle style = BuildTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
        float localX = e.Position.X - textRect.X + _scrollShift;
        int hitIndex = MacTextMetrics.HitTestCaretIndex(display, localX, style);

        if (e.ClickCount >= 3)
        {
            _isSelectingWithPointer = false;
            SelectAll();
        }
        else if (e.ClickCount == 2)
        {
            _isSelectingWithPointer = false;
            Selection = _isPassword
                ? MacTextSelection.SelectAll(_text)
                : MacInputHelpers.SelectWordRange(_text, hitIndex);
        }
        else if (MacInputHelpers.HasShiftModifier(e.Modifiers))
        {
            _isSelectingWithPointer = true;
            Selection = _selection.ExtendTo(hitIndex);
        }
        else
        {
            _isSelectingWithPointer = true;
            CaretIndex = hitIndex;
        }

        ResetCaretBlink();
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!_isSelectingWithPointer || !IsEnabled)
            return;

        MacRect textRect = GetTextContentRect();
        string display = GetDisplayText();
        MacTextStyle style = BuildTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
        float localX = e.Position.X - textRect.X + _scrollShift;
        int hitIndex = MacTextMetrics.HitTestCaretIndex(display, localX, style);

        Selection = _selection.ExtendTo(hitIndex);
        e.Handled = true;
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isSelectingWithPointer)
        {
            _isSelectingWithPointer = false;
            e.Handled = true;
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        if (_isSelectingWithPointer)
        {
            _isSelectingWithPointer = false;
            InvalidateVisual();
        }
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (e == null || !IsEnabled || !IsFocused || _isReadOnly || string.IsNullOrEmpty(e.Text))
            return;

        ClearImeCompositionState();

        // Filter out control characters (handled by OnKeyDown)
        var filtered = new System.Text.StringBuilder(e.Text.Length);
        for (int i = 0; i < e.Text.Length; i++)
        {
            char c = e.Text[i];
            if (!char.IsControl(c))
                filtered.Append(c);
        }

        if (filtered.Length == 0)
            return;

        InsertAtSelection(filtered.ToString());
        e.Handled = true;
    }

    public override void OnImeComposition(MacImeCompositionEventArgs e)
    {
        if (e == null || !IsEnabled || !IsFocused || _isReadOnly)
            return;

        if (e.IsCommitted)
        {
            ClearImeCompositionState();

            if (!string.IsNullOrEmpty(e.CompositionText))
            {
                string sanitized = MacInputHelpers.SanitizeSingleLineText(e.CompositionText);
                if (sanitized.Length > 0)
                    InsertAtSelection(sanitized);
            }
            else
            {
                ResetCaretBlink();
                InvalidateVisual();
            }

            e.Handled = true;
            return;
        }

        if (e.IsActive)
        {
            string composition = MacInputHelpers.SanitizeSingleLineText(e.CompositionText);
            _imeCompositionText = composition;
            _imeCursorIndex = MathHelper.Clamp(e.CursorIndex, 0, composition.Length);
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_imeCompositionText.Length > 0)
        {
            ClearImeCompositionState();
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
        }

        e.Handled = true;
    }

    public override MacRect? GetImeCaretRect()
    {
        if (!IsFocused || !IsEnabled || _isReadOnly || Bounds.IsEmpty)
            return null;

        MacRect textRect = GetTextContentRect();
        if (textRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
        string display = GetDisplayText();
        string combined = BuildCompositionDisplay(display, out _, out _, out int visualCaretIndex);

        float caretOffsetX = MacTextMetrics.MeasurePrefixWidth(combined, visualCaretIndex, style);
        float totalTextWidth = combined.Length > 0
            ? MacTextMetrics.MeasureSingleLineWidth(combined, style)
            : 0f;
        EnsureCaretVisibleCore(textRect.Width, caretOffsetX, totalTextWidth);

        float caretX = MathHelper.Clamp(textRect.X + caretOffsetX - _scrollShift, textRect.Left, textRect.Right);
        float caretH = Math.Min(textRect.Height - 8f, style.FontSize * 1.25f);
        float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
        return new MacRect(caretX, caretY, 1.5f, Math.Max(1f, caretH));
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || !IsEnabled || !IsFocused)
            return;

        if (_imeCompositionText.Length > 0)
        {
            e.Handled = true;
            return;
        }

        bool primary = MacInputHelpers.HasPrimaryShortcutModifier(e.Modifiers);
        bool shift = MacInputHelpers.HasShiftModifier(e.Modifiers);

        if (primary)
        {
            switch (e.Key)
            {
                case MacKey.A:
                    SelectAll();
                    e.Handled = true;
                    return;

                case MacKey.C:
                    Copy();
                    e.Handled = true;
                    return;

                case MacKey.X:
                    Cut();
                    e.Handled = true;
                    return;

                case MacKey.V:
                    Paste();
                    e.Handled = true;
                    return;

                case MacKey.Z:
                    if (shift) Redo();
                    else Undo();
                    e.Handled = true;
                    return;

                case MacKey.Y:
                    Redo();
                    e.Handled = true;
                    return;
            }
        }

        switch (e.Key)
        {
            case MacKey.Backspace:
                if (!_isReadOnly)
                {
                    if (!_selection.IsEmpty)
                    {
                        CommitInteractiveEdit(_selection.ReplaceSelection(_text, string.Empty, out int newCaret), newCaret);
                    }
                    else if (_caretIndex > 0 && _text.Length > 0)
                    {
                        int removeAt = primary
                            ? StepPreviousWordBoundary(_text, _caretIndex)
                            : MacGraphemeCluster.GetPreviousClusterStart(_text, _caretIndex);
                        int removeLen = _caretIndex - removeAt;
                        if (removeLen > 0)
                            CommitInteractiveEdit(_text.Remove(removeAt, removeLen), removeAt);
                    }
                }
                e.Handled = true;
                break;

            case MacKey.Delete:
                if (!_isReadOnly)
                {
                    if (!_selection.IsEmpty)
                    {
                        CommitInteractiveEdit(_selection.ReplaceSelection(_text, string.Empty, out int newCaret), newCaret);
                    }
                    else if (_caretIndex < _text.Length)
                    {
                        int nextIndex = primary
                            ? StepNextWordBoundary(_text, _caretIndex)
                            : MacGraphemeCluster.GetNextClusterEnd(_text, _caretIndex);
                        int removeLen = nextIndex - _caretIndex;
                        if (removeLen > 0)
                            CommitInteractiveEdit(_text.Remove(_caretIndex, removeLen), _caretIndex);
                    }
                }
                e.Handled = true;
                break;

            case MacKey.Left:
                if (primary)
                {
                    int target = StepPreviousWordBoundary(_text, shift ? _selection.Caret : _caretIndex);
                    if (shift)
                        Selection = _selection.ExtendTo(target);
                    else
                        CaretIndex = target;
                }
                else if (shift)
                {
                    Selection = _selection.ExtendTo(MacGraphemeCluster.GetPreviousClusterStart(_text, _selection.Caret));
                }
                else if (!_selection.IsEmpty)
                {
                    Selection = _selection.CollapseToStart();
                }
                else
                {
                    CaretIndex = MacGraphemeCluster.GetPreviousClusterStart(_text, _caretIndex);
                }
                e.Handled = true;
                break;

            case MacKey.Right:
                if (primary)
                {
                    int target = StepNextWordBoundary(_text, shift ? _selection.Caret : _caretIndex);
                    if (shift)
                        Selection = _selection.ExtendTo(target);
                    else
                        CaretIndex = target;
                }
                else if (shift)
                {
                    Selection = _selection.ExtendTo(MacGraphemeCluster.GetNextClusterEnd(_text, _selection.Caret));
                }
                else if (!_selection.IsEmpty)
                {
                    Selection = _selection.CollapseToEnd();
                }
                else
                {
                    CaretIndex = MacGraphemeCluster.GetNextClusterEnd(_text, _caretIndex);
                }
                e.Handled = true;
                break;

            case MacKey.Home:
                if (shift)
                    Selection = _selection.ExtendTo(0);
                else
                    CaretIndex = 0;
                e.Handled = true;
                break;

            case MacKey.End:
                if (shift)
                    Selection = _selection.ExtendTo(_text.Length);
                else
                    CaretIndex = _text.Length;
                e.Handled = true;
                break;

            case MacKey.Enter:
                Submitted?.Invoke(_text);
                e.Handled = true;
                break;

            case MacKey.Escape:
                MacInputHelpers.ClearFocusOnce(this);
                e.Handled = true;
                break;
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (isFocused)
        {
            _selection = _selection.Clamp(_text.Length);
            _caretIndex = _selection.Caret;
            ResetCaretBlink();
        }
        else
        {
            _caretVisible = false;
            _isSelectingWithPointer = false;
            ClearImeCompositionState();
        }

        InvalidateVisual();
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (!IsFocused || !IsEnabled || _isReadOnly || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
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

    protected void ResetCaretBlink()
    {
        _caretTimer = 0d;
        _caretVisible = true;
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.TextBox;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_placeholder))
            return _placeholder;
        return Name ?? string.Empty;
    }

    public override string? GetAccessibilityValue() =>
        _isPassword ? new string('\u2022', _text.Length) : _text;

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float h = GetFieldBoxHeight();
        if (HasValidationCaption)
            h += MacInputHelpers.ValidationCaptionGap + MacInputHelpers.ValidationCaptionHeight;

        float w = float.IsInfinity(availableSize.Width) ? 220f : availableSize.Width;
        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        EnsureCaretVisible(GetTextContentRect().Width);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect boxRect = GetFieldBoxRect();
        float radius = ResolveCornerRadius(theme);
        MacCornerRadius corner = new(radius);
        bool hasError = HasValidationError;
        MacColor errorRed = MacInputHelpers.ResolveValidationErrorColor(theme);

        // 3px translucent macOS focus ring halo (red on validation error)
        if (IsFocused && IsEnabled && ShowFocusRing)
        {
            if (hasError)
            {
                MacColor focusHalo = errorRed.WithOpacity(theme.IsDark ? 0.42 : 0.32);
                canvas.DrawRoundRect(
                    boxRect.Inflate(2.5f, 2.5f),
                    new MacCornerRadius(radius + 2.5f),
                    fill: null,
                    stroke: ApplyElementOpacity(focusHalo),
                    strokeWidth: 3f,
                    squircle: true);
            }
            else
            {
                DrawFocusRing(canvas, boxRect, radius);
            }
        }

        // Recessed macOS input well
        MacColor surfaceColor = _isReadOnly
            ? (theme.IsDark ? theme.InputBackground.Lighten(3) : theme.InputBackground.Darken(2))
            : theme.InputBackground;

        MacColor borderColor = hasError
            ? errorRed.WithOpacity(IsFocused ? 0.95 : 0.85)
            : IsFocused
                ? theme.AccentColor.WithOpacity(0.82)
                : theme.BorderMid;

        float strokeW = hasError
            ? (IsFocused ? 1.25f : 1.15f)
            : (IsFocused ? 1.15f : 0.9f);

        canvas.DrawRoundRect(
            boxRect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(surfaceColor)),
            stroke: ApplyElementOpacity(borderColor),
            strokeWidth: strokeW,
            squircle: true);

        canvas.DrawShadow(boxRect, corner, theme.ControlRecessedShadow, squircle: true);

        // Draw selection highlight, text/placeholder, and blinking caret clipped inside content well
        MacRect textRect = GetTextContentRect();
        if (!textRect.IsEmpty)
        {
            canvas.Save();
            try
            {
                canvas.ClipRect(textRect.Inflate(1f, 0f));

                string display = GetDisplayText();
                string combined = BuildCompositionDisplay(display, out int compStart, out int compLength, out int visualCaretIndex);
                bool hasComposition = compLength > 0;

                if (combined.Length > 0)
                {
                    MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
                    float caretOffsetX = MacInputHelpers.MeasurePrefixWidth(canvas, combined, visualCaretIndex, style);
                    float totalTextWidth = MacInputHelpers.MeasureLineWidth(canvas, combined, style);
                    EnsureCaretVisibleCore(textRect.Width, caretOffsetX, totalTextWidth);
                    float scrollShift = _scrollShift;

                    // Translucent macOS selection highlight behind selected characters (hidden while replacing with IME pre-edit)
                    if (!hasComposition && !_selection.IsEmpty)
                    {
                        float selStartX = MacInputHelpers.MeasurePrefixWidth(canvas, combined, _selection.Start, style);
                        float selEndX = MacInputHelpers.MeasurePrefixWidth(canvas, combined, _selection.End, style);
                        float selLeftX = Math.Min(selStartX, selEndX);
                        float selRightX = Math.Max(selStartX, selEndX);
                        float selW = Math.Max(2f, selRightX - selLeftX);
                        float selH = Math.Min(textRect.Height - 6f, style.FontSize * 1.32f);
                        float selY = textRect.Y + (textRect.Height - selH) * 0.5f;

                        MacRect selRect = new(
                            textRect.X + selLeftX - scrollShift,
                            selY,
                            selW,
                            selH);

                        MacColor selFill = MacInputHelpers.ResolveSelectionHighlightColor(theme, IsFocused);
                        canvas.DrawRoundRect(
                            selRect,
                            new MacCornerRadius(3f),
                            new MacSolidBrush(ApplyElementOpacity(selFill)),
                            squircle: false);
                    }

                    MacRect shiftedRect = new(
                        textRect.X - scrollShift,
                        textRect.Y,
                        Math.Max(textRect.Width + scrollShift, totalTextWidth) + 8f,
                        textRect.Height);
                    canvas.DrawText(combined, shiftedRect, style);

                    // Crisp macOS IME composition pre-edit underline
                    if (hasComposition)
                    {
                        float compStartX = MacInputHelpers.MeasurePrefixWidth(canvas, combined, compStart, style);
                        float compEndX = MacInputHelpers.MeasurePrefixWidth(canvas, combined, compStart + compLength, style);
                        float compLeftX = Math.Min(compStartX, compEndX);
                        float compRightX = Math.Max(compLeftX + 2f, Math.Max(compStartX, compEndX));
                        float textBandH = Math.Min(textRect.Height - 6f, style.FontSize * 1.2f);
                        float underlineY = textRect.Y + (textRect.Height + textBandH) * 0.5f;
                        MacColor underlineColor = hasError
                            ? errorRed
                            : theme.AccentColor.WithOpacity(theme.IsDark ? 0.85 : 0.78);

                        canvas.DrawLine(
                            new MacPoint(textRect.X + compLeftX - scrollShift, underlineY),
                            new MacPoint(textRect.X + compRightX - scrollShift, underlineY),
                            ApplyElementOpacity(underlineColor),
                            1.5f,
                            roundCap: true);
                    }

                    if (IsFocused && _caretVisible && IsEnabled && !_isReadOnly && (_selection.IsEmpty || hasComposition))
                    {
                        float caretX = textRect.X + caretOffsetX - scrollShift;
                        float caretH = Math.Min(textRect.Height - 8f, style.FontSize * 1.25f);
                        float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
                        canvas.DrawLine(
                            new MacPoint(caretX, caretY),
                            new MacPoint(caretX, caretY + caretH),
                            ApplyElementOpacity(hasError ? errorRed : theme.AccentColor),
                            1.5f,
                            roundCap: true);
                    }
                }
                else
                {
                    _scrollShift = 0f;
                    if (!string.IsNullOrEmpty(_placeholder))
                    {
                        MacTextStyle phStyle = BuildTextStyle(theme, theme.TertiaryLabelColor);
                        canvas.DrawText(_placeholder, textRect, phStyle);
                    }

                    if (IsFocused && _caretVisible && IsEnabled && !_isReadOnly)
                    {
                        float fontSize = ControlSizeMetrics.GetFontSize(_size);
                        float caretH = Math.Min(textRect.Height - 8f, fontSize * 1.25f);
                        float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
                        canvas.DrawLine(
                            new MacPoint(textRect.X + 0.5f, caretY),
                            new MacPoint(textRect.X + 0.5f, caretY + caretH),
                            ApplyElementOpacity(hasError ? errorRed : theme.AccentColor),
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

        OnRenderDecorations(canvas, theme);

        // Crisp Apple red helper text caption underneath when validation fails
        if (HasValidationCaption)
        {
            float captionY = boxRect.Bottom + MacInputHelpers.ValidationCaptionGap;
            float captionH = Math.Max(MacInputHelpers.ValidationCaptionHeight, Bounds.Bottom - captionY);
            MacRect captionRect = new(boxRect.X + 2f, captionY, Math.Max(0f, boxRect.Width - 4f), captionH);
            MacInputHelpers.DrawValidationCaption(canvas, captionRect, _validation!.Message!, theme, ApplyElementOpacity);
        }
    }

    /// <summary>
    /// Hook for subclasses to render leading/trailing field chrome (icons, clear pills).
    /// </summary>
    protected virtual void OnRenderDecorations(IMacCanvas canvas, MacTheme theme)
    {
    }

    /// <summary>
    /// Adjusts persistent horizontal text scroll only when the caret moves outside the visible
    /// viewport window, and clamps the scroll shift whenever the text shrinks.
    /// </summary>
    protected void EnsureCaretVisible(float viewportWidth)
    {
        if (viewportWidth <= 0f || float.IsNaN(viewportWidth) || float.IsInfinity(viewportWidth))
            return;

        string display = GetDisplayText();
        string combined = BuildCompositionDisplay(display, out _, out _, out int visualCaretIndex);
        if (combined.Length == 0)
        {
            _scrollShift = 0f;
            return;
        }

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
        float caretOffsetX = MacTextMetrics.MeasurePrefixWidth(combined, visualCaretIndex, style);
        float totalTextWidth = MacTextMetrics.MeasureSingleLineWidth(combined, style);
        EnsureCaretVisibleCore(viewportWidth, caretOffsetX, totalTextWidth);
    }

    private void EnsureCaretVisibleCore(float viewportWidth, float caretOffsetX, float totalTextWidth)
    {
        if (viewportWidth <= 0f || float.IsNaN(viewportWidth) || float.IsInfinity(viewportWidth))
            return;

        float usableWidth = Math.Max(0f, viewportWidth - 4f);
        float maxScroll = Math.Max(0f, totalTextWidth - usableWidth);

        float shift = float.IsNaN(_scrollShift) || float.IsInfinity(_scrollShift)
            ? 0f
            : MathHelper.Clamp(_scrollShift, 0f, maxScroll);

        if (caretOffsetX < shift)
        {
            shift = caretOffsetX;
        }
        else if (caretOffsetX > shift + usableWidth)
        {
            shift = caretOffsetX - usableWidth;
        }

        _scrollShift = MathHelper.Clamp(shift, 0f, maxScroll);
    }

    private const int WordClassWhitespace = 0;
    private const int WordClassWord = 1;
    private const int WordClassSymbol = 2;

    private int StepPreviousWordBoundary(string text, int index)
    {
        if (string.IsNullOrEmpty(text) || index <= 0)
            return 0;

        if (_isPassword)
            return 0;

        int pos = Math.Min(index, text.Length);

        while (pos > 0)
        {
            int prev = MacGraphemeCluster.GetPreviousClusterStart(text, pos);
            if (prev >= pos)
                break;

            if (ClassifyWordCluster(text, prev) != WordClassWhitespace)
                break;

            pos = prev;
        }

        if (pos <= 0)
            return 0;

        int firstStart = MacGraphemeCluster.GetPreviousClusterStart(text, pos);
        if (firstStart >= pos)
            return pos;

        int targetClass = ClassifyWordCluster(text, firstStart);
        pos = firstStart;

        while (pos > 0)
        {
            int prev = MacGraphemeCluster.GetPreviousClusterStart(text, pos);
            if (prev >= pos)
                break;

            if (ClassifyWordCluster(text, prev) != targetClass)
                break;

            pos = prev;
        }

        return pos;
    }

    private int StepNextWordBoundary(string text, int index)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        if (_isPassword)
            return text.Length;

        int len = text.Length;
        if (index >= len)
            return len;

        int pos = Math.Max(0, index);

        while (pos < len)
        {
            if (ClassifyWordCluster(text, pos) != WordClassWhitespace)
                break;

            int next = MacGraphemeCluster.GetNextClusterEnd(text, pos);
            if (next <= pos)
                break;

            pos = next;
        }

        if (pos >= len)
            return len;

        int targetClass = ClassifyWordCluster(text, pos);
        while (pos < len)
        {
            if (ClassifyWordCluster(text, pos) != targetClass)
                break;

            int next = MacGraphemeCluster.GetNextClusterEnd(text, pos);
            if (next <= pos)
                break;

            pos = next;
        }

        return pos;
    }

    private static int ClassifyWordCluster(string text, int clusterStart)
    {
        if (clusterStart < 0 || clusterStart >= text.Length)
            return WordClassWhitespace;

        char c = text[clusterStart];
        if (char.IsWhiteSpace(text, clusterStart))
            return WordClassWhitespace;

        if (c == '_' || char.IsLetterOrDigit(text, clusterStart))
            return WordClassWord;

        return WordClassSymbol;
    }

    private IMacClipboard ResolveClipboard() =>
        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard);

    private void ClearImeCompositionState()
    {
        _imeCompositionText = string.Empty;
        _imeCursorIndex = 0;
    }

    private string BuildCompositionDisplay(
        string displayText,
        out int compositionStart,
        out int compositionLength,
        out int visualCaretIndex)
    {
        if (_imeCompositionText.Length == 0 || !IsFocused || !IsEnabled || _isReadOnly)
        {
            compositionStart = 0;
            compositionLength = 0;
            visualCaretIndex = MathHelper.Clamp(_caretIndex, 0, displayText.Length);
            return displayText;
        }

        string imeDisplay = _isPassword
            ? new string('\u2022', _imeCompositionText.Length)
            : _imeCompositionText;

        int insertStart = _selection.IsEmpty
            ? MathHelper.Clamp(_caretIndex, 0, displayText.Length)
            : MathHelper.Clamp(_selection.Start, 0, displayText.Length);
        int insertEnd = _selection.IsEmpty
            ? insertStart
            : MathHelper.Clamp(_selection.End, insertStart, displayText.Length);

        compositionStart = insertStart;
        compositionLength = imeDisplay.Length;
        visualCaretIndex = insertStart + MathHelper.Clamp(_imeCursorIndex, 0, imeDisplay.Length);

        return displayText.Substring(0, insertStart) + imeDisplay + displayText.Substring(insertEnd);
    }

    private void InsertAtSelection(string insert)
    {
        if (string.IsNullOrEmpty(insert))
            return;

        if (_maxLength > 0)
        {
            int remainingLength = _text.Length - _selection.Length;
            int allowed = Math.Max(0, _maxLength - remainingLength);
            if (allowed == 0)
                return;
            if (insert.Length > allowed)
                insert = insert.Substring(0, allowed);
        }

        string next = _selection.ReplaceSelection(_text, insert, out int newCaret);
        CommitInteractiveEdit(next, newCaret);
    }

    private void CommitInteractiveEdit(string nextText, int newCaret)
    {
        if (string.Equals(_text, nextText, StringComparison.Ordinal))
        {
            CaretIndex = newCaret;
            return;
        }

        _undoStack.Push(_text);
        _text = nextText;
        _caretIndex = MathHelper.Clamp(newCaret, 0, _text.Length);
        _selection = MacTextSelection.CaretAt(_caretIndex);
        if (_text.Length == 0)
            _scrollShift = 0f;
        else
            EnsureCaretVisible(GetTextContentRect().Width);

        ResetCaretBlink();
        InvalidateVisual();
        TextChanged?.Invoke(_text);
    }

    private void ApplyHistorySnapshot(string snapshot)
    {
        string before = _text;
        string next = snapshot ?? string.Empty;
        if (_maxLength > 0 && next.Length > _maxLength)
            next = next.Substring(0, _maxLength);

        _text = next;
        _caretIndex = MacInputHelpers.ComputeRestoredCaretIndex(before, _text);
        _selection = MacTextSelection.CaretAt(_caretIndex);
        if (_text.Length == 0)
            _scrollShift = 0f;
        else
            EnsureCaretVisible(GetTextContentRect().Width);

        ResetCaretBlink();
        InvalidateVisual();
        TextChanged?.Invoke(_text);
    }
}

internal static class MacTextEditContextMenu
{
    public static bool TryShow(
        MacElement owner,
        MacPoint position,
        bool canUndo,
        bool canRedo,
        bool canCut,
        bool canCopy,
        bool canPaste,
        bool canSelectAll,
        Action onUndo,
        Action onRedo,
        Action onCut,
        Action onCopy,
        Action onPaste,
        Action onSelectAll)
    {
        MacWindowRoot? root = MacWindowRoot.FindFor(owner);
        if (root == null)
            return false;

        MacLocalization loc = MacLocalization.Current;
        Action Wrap(Action action) => () =>
        {
            root.FocusManager.SetFocus(owner);
            action();
        };

        var menu = new MacContextMenu
        {
            LocalTheme = owner.LocalTheme
        };

        menu.AddItem(loc.Pick("撤销", "Undo"), Wrap(onUndo), "Ctrl+Z", isEnabled: canUndo, id: "edit.undo");
        menu.AddItem(loc.Pick("重做", "Redo"), Wrap(onRedo), "Ctrl+Y", isEnabled: canRedo, id: "edit.redo");
        menu.AddSeparator();
        menu.AddItem(loc.Pick("剪切", "Cut"), Wrap(onCut), "Ctrl+X", isEnabled: canCut, id: "edit.cut");
        menu.AddItem(loc.Pick("复制", "Copy"), Wrap(onCopy), "Ctrl+C", isEnabled: canCopy, id: "edit.copy");
        menu.AddItem(loc.Pick("粘贴", "Paste"), Wrap(onPaste), "Ctrl+V", isEnabled: canPaste, id: "edit.paste");
        menu.AddSeparator();
        menu.AddItem(loc.Pick("全选", "Select All"), Wrap(onSelectAll), "Ctrl+A", isEnabled: canSelectAll, id: "edit.selectAll");

        menu.Show(root.PopupLayer, position);
        return true;
    }

    public static bool HasClipboardText(IMacClipboard clipboard)
    {
        if (clipboard == null)
            return false;

        try
        {
            return !string.IsNullOrEmpty(clipboard.GetText());
        }
        catch
        {
            return false;
        }
    }
}
