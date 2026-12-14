using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Mature multi-line Apple macOS text editor supporting soft word-wrapping, optional Xcode-style
/// line-number gutter, translucent accent selection highlights, full keyboard navigation,
/// undo/redo history, cross-platform clipboard operations, validation error feedback,
/// mouse-wheel scrolling, and an embedded auto-hiding overlay <see cref="MacScrollBar"/>.
/// </summary>
public class MacTextArea : MacElement, IMacValidatable
{
    private const float HorizontalPadding = 10f;
    private const float VerticalPadding = 8f;
    private const float ScrollWheelStep = 36f;
    private const float ScrollBarInsetRight = 2f;

    private readonly struct CachedVisualLine
    {
        public readonly int LogicalLineIndex;
        public readonly int StartIndex;
        public readonly int Length;
        public readonly bool IsFirstVisualOfLogical;
        public readonly float YOffset;
        public readonly float MeasuredWidth;
        public readonly float LineHeight;

        public CachedVisualLine(
            int logicalLineIndex,
            int startIndex,
            int length,
            bool isFirstVisualOfLogical,
            float yOffset,
            float measuredWidth,
            float lineHeight)
        {
            LogicalLineIndex = logicalLineIndex;
            StartIndex = startIndex;
            Length = length;
            IsFirstVisualOfLogical = isFirstVisualOfLogical;
            YOffset = yOffset;
            MeasuredWidth = measuredWidth;
            LineHeight = lineHeight;
        }

        public int EndIndex => StartIndex + Length;
        public float Bottom => YOffset + LineHeight;
    }

    private sealed class CachedWrappedLayout
    {
        public readonly CachedVisualLine[] Lines;
        public readonly float LineHeight;
        public readonly float TotalContentHeight;

        public CachedWrappedLayout(
            CachedVisualLine[] lines,
            float lineHeight,
            float totalContentHeight)
        {
            Lines = lines;
            LineHeight = lineHeight;
            TotalContentHeight = totalContentHeight;
        }
    }

    private readonly MacUndoRedoStack<string> _undoStack = new(100);
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();
    private readonly MacScrollBar _scrollBar;

    private string _text = string.Empty;
    private long _textVersion;
    private int _cachedLogicalLineCount = 1;
    private string _placeholder = string.Empty;
    private bool _isReadOnly;
    private bool _showLineNumbers;
    private bool _wordWrap = true;
    private float _fontSize = 13f;
    private MacFlowDirection _flowDirection = MacFlowDirection.Auto;
    private MacTextSelection _selection = MacTextSelection.Empty;
    private int _caretIndex;
    private float _scrollOffsetY;
    private MacValidationResult? _validation;

    private bool _isSelectingWithPointer;
    private bool _syncingScrollBar;
    private float? _preferredCaretX;
    private double _caretTimer;
    private bool _caretVisible = true;
    private string _imeCompositionText = string.Empty;
    private int _imeCursorIndex;

    private CachedWrappedLayout? _cachedLayout;
    private long _cachedLayoutTextVersion = -1;
    private float _cachedLayoutWidth = float.NaN;
    private float _cachedFontSize = float.NaN;
    private string? _cachedFontFamily;
    private MacFontWeight _cachedFontWeight;
    private MacFontSlant _cachedFontSlant;
    private float _cachedLetterSpacing = float.NaN;
    private string? _cachedOpenTypeFeatures;
    private MacFlowDirection _cachedFlowDirection;
    private bool _cachedWordWrap;
    private IMacTextMeasurer? _cachedMeasurer;
    private IMacTextShaper? _cachedShaper;
    private MacTextRenderingMode _cachedRenderingMode;

    public event Action<string>? TextChanged;
    public event Action<MacValidationResult>? ValidationStateChanged;

    public MacTextArea(string placeholder = "")
    {
        _placeholder = placeholder ?? string.Empty;
        IsFocusable = true;
        Cursor = MacCursorType.IBeam;

        _scrollBar = new MacScrollBar
        {
            AutoHide = true,
            IsHitTestVisible = false
        };
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;
        AddChild(_scrollBar);
    }

    public string Text
    {
        get => _text;
        set
        {
            string next = MacInputHelpers.NormalizeLineEndings(value);
            if (string.Equals(_text, next, StringComparison.Ordinal))
                return;

            SetTextBuffer(next);
            _undoStack.Clear();
            ClearImeCompositionState();
            _caretIndex = MathHelper.Clamp(_caretIndex, 0, _text.Length);
            _selection = MacTextSelection.CaretAt(_caretIndex);
            _preferredCaretX = null;
            SyncScrollMetrics();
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

    /// <summary>
    /// When <see langword="true"/> (default), pressing <c>Tab</c> inserts indentation spaces and consumes
    /// the key event; when <see langword="false"/>, pressing <c>Tab</c> leaves <see cref="MacKeyEventArgs.Handled"/>
    /// as <see langword="false"/> so keyboard focus moves to the next focusable control.
    /// </summary>
    public bool AcceptsTab { get; set; } = true;

    public bool ShowLineNumbers
    {
        get => _showLineNumbers;
        set
        {
            if (_showLineNumbers == value) return;
            _showLineNumbers = value;
            SyncScrollMetrics();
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
            SyncScrollMetrics();
            InvalidateVisual();
        }
    }

    public float FontSize
    {
        get => _fontSize;
        set
        {
            float clamped = MathHelper.Clamp(value, 9f, 36f);
            if (MathHelper.Approximately(_fontSize, clamped)) return;
            _fontSize = clamped;
            SyncScrollMetrics();
            InvalidateMeasure();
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
            SyncScrollMetrics();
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
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    public string SelectedText => _selection.GetSelectedText(_text);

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
            _preferredCaretX = null;
            ResetCaretBlink();
            EnsureCaretVisible();
            InvalidateVisual();
        }
    }

    public int LineCount => _cachedLogicalLineCount;

    /// <summary>
    /// Diagnostic counter recording how many times the cached wrapped-line layout snapshot
    /// has been rebuilt due to text, width, typography, wrap mode, or text measurer changes.
    /// </summary>
    public long CachedLayoutRebuildCount { get; private set; }

    public float ScrollOffsetY
    {
        get => _scrollOffsetY;
        set
        {
            float clamped = MathHelper.Clamp(value, 0f, ComputeMaxScrollOffsetY());
            if (MathHelper.Approximately(_scrollOffsetY, clamped))
                return;

            _scrollOffsetY = clamped;
            if (!_syncingScrollBar)
            {
                _syncingScrollBar = true;
                try
                {
                    _scrollBar.Offset = _scrollOffsetY;
                }
                finally
                {
                    _syncingScrollBar = false;
                }
            }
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

    public bool CanUndo => _undoStack.CanUndo;

    public bool CanRedo => _undoStack.CanRedo;

    /// <summary>
    /// Enables the built-in bilingual right-click edit context menu (Undo, Redo, Cut, Copy, Paste, Select All).
    /// </summary>
    public bool EnableDefaultContextMenu { get; set; } = true;

    public MacScrollBar ScrollBar => _scrollBar;

    /// <summary>
    /// Current in-progress native IME pre-edit composition text, or empty when not composing.
    /// </summary>
    public string ImeCompositionText => _imeCompositionText;

    /// <summary>
    /// Indicates whether a native IME composition session is currently active in this editor.
    /// </summary>
    public bool IsImeComposing => _imeCompositionText.Length > 0;

    public override bool SupportsInlineImeComposition => true;

    public override bool IsAcceptingTextInput => IsEnabled;

    public override bool HasActiveAnimation => IsFocused && IsEnabled && !_isReadOnly;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        (IsFocused && IsEnabled && !_isReadOnly) ? ComputePeriodicWakeDelay(_caretTimer, 0.53) : (double?)null;

    private bool HasValidationError => _validation != null && !_validation.IsValid;

    private bool HasValidationCaption => HasValidationError && !string.IsNullOrWhiteSpace(_validation!.Message);

    public void SelectAll()
    {
        Selection = MacTextSelection.SelectAll(_text);
        _preferredCaretX = null;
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
        if (_selection.IsEmpty)
            return;

        string selected = SelectedText;
        if (selected.Length == 0)
            return;

        ResolveClipboard().SetText(selected);
    }

    public void Cut()
    {
        if (!IsEnabled || _isReadOnly)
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

        string sanitized = MacInputHelpers.SanitizeMultiLineText(raw);
        if (sanitized.Length == 0)
        {
            if (hadComposition)
                InvalidateVisual();
            return;
        }

        string next = _selection.ReplaceSelection(_text, sanitized, out int newCaret);
        CommitInteractiveEdit(next, newCaret);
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
                    canCut: editable && hasSelection,
                    canCopy: hasSelection,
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

        int hitIndex = HitTestCharacterIndex(e.Position);

        if (e.ClickCount >= 3)
        {
            _isSelectingWithPointer = false;
            SelectLogicalLineAt(hitIndex);
        }
        else if (e.ClickCount == 2)
        {
            _isSelectingWithPointer = false;
            Selection = MacInputHelpers.SelectWordRange(_text, hitIndex);
        }
        else if (MacInputHelpers.HasShiftModifier(e.Modifiers))
        {
            _isSelectingWithPointer = true;
            Selection = _selection.ExtendTo(hitIndex);
        }
        else
        {
            _isSelectingWithPointer = true;
            _caretIndex = hitIndex;
            _selection = MacTextSelection.CaretAt(hitIndex);
        }

        _preferredCaretX = null;
        ResetCaretBlink();
        EnsureCaretVisible();
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!_isSelectingWithPointer || !IsEnabled)
            return;

        int hitIndex = HitTestCharacterIndex(e.Position);
        Selection = _selection.ExtendTo(hitIndex);
        _preferredCaretX = null;
        EnsureCaretVisible();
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

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || Math.Abs(e.DeltaY) < 0.001f)
            return;

        float maxScroll = ComputeMaxScrollOffsetY();
        if (maxScroll <= 0.5f)
            return;

        float before = _scrollOffsetY;
        ScrollOffsetY = _scrollOffsetY - e.DeltaY * ScrollWheelStep;
        if (!MathHelper.Approximately(before, _scrollOffsetY))
        {
            _scrollBar.WakeOverlay();
            e.Handled = true;
        }
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (!IsEnabled || _isReadOnly || string.IsNullOrEmpty(e.Text))
            return;

        ClearImeCompositionState();

        string sanitized = MacInputHelpers.SanitizeMultiLineText(e.Text);
        if (sanitized.Length == 0)
            return;

        string next = _selection.ReplaceSelection(_text, sanitized, out int newCaret);
        CommitInteractiveEdit(next, newCaret);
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
                string sanitized = MacInputHelpers.SanitizeMultiLineText(e.CompositionText);
                if (sanitized.Length > 0)
                {
                    string next = _selection.ReplaceSelection(_text, sanitized, out int newCaret);
                    CommitInteractiveEdit(next, newCaret);
                }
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
            ResetCaretBlink();
            EnsureCaretVisible();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_imeCompositionText.Length > 0)
        {
            ClearImeCompositionState();
            ResetCaretBlink();
            InvalidateVisual();
        }

        e.Handled = true;
    }

    public override MacRect? GetImeCaretRect()
    {
        if (!IsFocused || !IsEnabled || _isReadOnly || Bounds.IsEmpty)
            return null;

        MacRect editorRect = GetEditorBoxRect();
        if (editorRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;
        MacTextStyle textStyle = BuildTextStyle(theme, theme.LabelColor);
        float lineHeight = ResolveLineHeight();
        float gutterW = GetGutterWidth();
        MacRect textViewport = GetTextViewportRect(editorRect, gutterW);
        if (textViewport.IsEmpty)
            return null;

        string renderText = BuildCompositionText(out _, out int compLength, out int visualCaretIndex);
        CachedWrappedLayout layout = compLength > 0
            ? BuildWrappedLayoutSnapshot(renderText, QuantizeLayoutWidth(textViewport.Width), textStyle, lineHeight, _wordWrap)
            : GetOrBuildWrappedLayout(theme, textStyle, textViewport.Width);

        int activeVisualLine = FindVisualLineForIndex(layout.Lines, visualCaretIndex, renderText.Length);
        CachedVisualLine span = layout.Lines[activeVisualLine];

        string lineText = span.Length > 0 ? renderText.Substring(span.StartIndex, span.Length) : string.Empty;
        int relCaret = MathHelper.Clamp(visualCaretIndex - span.StartIndex, 0, lineText.Length);
        float caretOffsetX = MacTextMetrics.MeasurePrefixWidth(lineText, relCaret, textStyle);

        float caretX = MathHelper.Clamp(textViewport.X + caretOffsetX, textViewport.Left, textViewport.Right);
        float lineY = textViewport.Y + span.YOffset - _scrollOffsetY;
        float spanLineHeight = span.LineHeight;
        float caretH = Math.Min(spanLineHeight - 2f, _fontSize * 1.25f);
        float caretY = lineY + (spanLineHeight - caretH) * 0.5f;
        float clampedY = MathHelper.Clamp(caretY, textViewport.Top, Math.Max(textViewport.Top, textViewport.Bottom - caretH));

        return new MacRect(caretX, clampedY, 1.5f, Math.Max(1f, caretH));
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || !IsEnabled)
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

                case MacKey.Home:
                    _preferredCaretX = null;
                    MoveCaretTo(0, shift);
                    e.Handled = true;
                    return;

                case MacKey.End:
                    _preferredCaretX = null;
                    MoveCaretTo(_text.Length, shift);
                    e.Handled = true;
                    return;

                case MacKey.Left:
                    _preferredCaretX = null;
                    MoveCaretTo(StepPreviousWord(_text, _selection.Caret), extend: shift);
                    e.Handled = true;
                    return;

                case MacKey.Right:
                    _preferredCaretX = null;
                    MoveCaretTo(StepNextWord(_text, _selection.Caret), extend: shift);
                    e.Handled = true;
                    return;

                case MacKey.Backspace:
                    if (!_isReadOnly)
                    {
                        if (!_selection.IsEmpty)
                        {
                            CommitInteractiveEdit(_selection.ReplaceSelection(_text, string.Empty, out int newCaret), newCaret);
                        }
                        else if (_caretIndex > 0 && _text.Length > 0)
                        {
                            int removeAt = StepPreviousWord(_text, _caretIndex);
                            int removeLen = _caretIndex - removeAt;
                            if (removeLen > 0)
                                CommitInteractiveEdit(_text.Remove(removeAt, removeLen), removeAt);
                        }
                    }
                    e.Handled = true;
                    return;

                case MacKey.Delete:
                    if (!_isReadOnly)
                    {
                        if (!_selection.IsEmpty)
                        {
                            CommitInteractiveEdit(_selection.ReplaceSelection(_text, string.Empty, out int newCaret), newCaret);
                        }
                        else if (_caretIndex < _text.Length)
                        {
                            int nextIndex = StepNextWord(_text, _caretIndex);
                            int removeLen = nextIndex - _caretIndex;
                            if (removeLen > 0)
                                CommitInteractiveEdit(_text.Remove(_caretIndex, removeLen), _caretIndex);
                        }
                    }
                    e.Handled = true;
                    return;
            }
        }

        switch (e.Key)
        {
            case MacKey.Enter:
                if (!_isReadOnly)
                {
                    string next = _selection.ReplaceSelection(_text, "\n", out int newCaret);
                    CommitInteractiveEdit(next, newCaret);
                }
                e.Handled = true;
                break;

            case MacKey.Tab:
                if (AcceptsTab && !_isReadOnly)
                {
                    string next = _selection.ReplaceSelection(_text, "    ", out int newCaret);
                    CommitInteractiveEdit(next, newCaret);
                    e.Handled = true;
                }
                break;

            case MacKey.Backspace:
                if (!_isReadOnly)
                {
                    if (!_selection.IsEmpty)
                    {
                        CommitInteractiveEdit(_selection.ReplaceSelection(_text, string.Empty, out int newCaret), newCaret);
                    }
                    else if (_caretIndex > 0 && _text.Length > 0)
                    {
                        int removeAt = MacGraphemeCluster.GetPreviousClusterStart(_text, _caretIndex);
                        int removeEnd = Math.Min(_text.Length, Math.Max(_caretIndex, MacGraphemeCluster.GetNextClusterEnd(_text, removeAt)));
                        int removeLen = removeEnd - removeAt;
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
                        int removeAt = _caretIndex;
                        int nextIndex = Math.Min(_text.Length, MacGraphemeCluster.GetNextClusterEnd(_text, _caretIndex));
                        if (removeAt > 0)
                        {
                            int prevStart = MacGraphemeCluster.GetPreviousClusterStart(_text, removeAt);
                            int prevEnd = Math.Min(_text.Length, MacGraphemeCluster.GetNextClusterEnd(_text, prevStart));
                            if (prevEnd > removeAt)
                            {
                                removeAt = prevStart;
                                nextIndex = prevEnd;
                            }
                        }

                        int removeLen = nextIndex - removeAt;
                        if (removeLen > 0)
                            CommitInteractiveEdit(_text.Remove(removeAt, removeLen), removeAt);
                    }
                }
                e.Handled = true;
                break;

            case MacKey.Left:
                _preferredCaretX = null;
                if (shift)
                    MoveCaretTo(MacGraphemeCluster.GetPreviousClusterStart(_text, _selection.Caret), extend: true);
                else if (!_selection.IsEmpty)
                    MoveCaretTo(_selection.Start, extend: false);
                else
                    MoveCaretTo(MacGraphemeCluster.GetPreviousClusterStart(_text, _caretIndex), extend: false);
                e.Handled = true;
                break;

            case MacKey.Right:
                _preferredCaretX = null;
                if (shift)
                    MoveCaretTo(MacGraphemeCluster.GetNextClusterEnd(_text, _selection.Caret), extend: true);
                else if (!_selection.IsEmpty)
                    MoveCaretTo(_selection.End, extend: false);
                else
                    MoveCaretTo(MacGraphemeCluster.GetNextClusterEnd(_text, _caretIndex), extend: false);
                e.Handled = true;
                break;

            case MacKey.Up:
                MoveCaretVertically(-1, shift);
                e.Handled = true;
                break;

            case MacKey.Down:
                MoveCaretVertically(1, shift);
                e.Handled = true;
                break;

            case MacKey.PageUp:
                MoveCaretVertically(-Math.Max(1, ComputeVisibleLineCount()), shift);
                e.Handled = true;
                break;

            case MacKey.PageDown:
                MoveCaretVertically(Math.Max(1, ComputeVisibleLineCount()), shift);
                e.Handled = true;
                break;

            case MacKey.Home:
            {
                _preferredCaretX = null;
                CachedWrappedLayout layout = GetOrBuildWrappedLayout();
                int lineIdx = FindVisualLineForIndex(layout.Lines, _caretIndex, _text.Length);
                MoveCaretTo(layout.Lines[lineIdx].StartIndex, shift);
                e.Handled = true;
                break;
            }

            case MacKey.End:
            {
                _preferredCaretX = null;
                CachedWrappedLayout layout = GetOrBuildWrappedLayout();
                int lineIdx = FindVisualLineForIndex(layout.Lines, _caretIndex, _text.Length);
                MoveCaretTo(layout.Lines[lineIdx].EndIndex, shift);
                e.Handled = true;
                break;
            }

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

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.TextBox;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_placeholder))
            return _placeholder;
        return Name ?? string.Empty;
    }

    public override string? GetAccessibilityValue() => _text;

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 320f : availableSize.Width;
        float editorH = float.IsInfinity(availableSize.Height)
            ? 120f
            : Math.Max(56f, availableSize.Height - (HasValidationCaption ? MacInputHelpers.ValidationCaptionGap + MacInputHelpers.ValidationCaptionHeight : 0f));

        float totalH = editorH;
        if (HasValidationCaption)
            totalH += MacInputHelpers.ValidationCaptionGap + MacInputHelpers.ValidationCaptionHeight;

        _scrollBar.Measure(new MacSize(10f, Math.Max(0f, editorH - 6f)));
        return new MacSize(w, totalH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect editorRect = GetEditorBoxRect();
        float sbH = Math.Max(0f, editorRect.Height - 6f);
        _scrollBar.Arrange(new MacRect(
            editorRect.Right - 10f - ScrollBarInsetRight,
            editorRect.Top + 3f,
            10f,
            sbH));

        SyncScrollMetrics();
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect editorRect = GetEditorBoxRect();
        if (editorRect.IsEmpty)
            return;

        float radius = theme.IsLiquidGlass ? 10f : 6f;
        MacCornerRadius corner = new(radius);
        bool hasError = HasValidationError;
        MacColor errorRed = MacInputHelpers.ResolveValidationErrorColor(theme);

        // 1. 3px translucent macOS focus ring halo
        if (IsFocused && IsEnabled && ShowFocusRing)
        {
            if (hasError)
            {
                MacColor focusHalo = errorRed.WithOpacity(theme.IsDark ? 0.42 : 0.32);
                canvas.DrawRoundRect(
                    editorRect.Inflate(2.5f, 2.5f),
                    new MacCornerRadius(radius + 2.5f),
                    fill: null,
                    stroke: ApplyElementOpacity(focusHalo),
                    strokeWidth: 3f,
                    squircle: true);
            }
            else
            {
                DrawFocusRing(canvas, editorRect, radius);
            }
        }

        // 2. Recessed macOS editor surface
        MacColor surfaceColor = _isReadOnly
            ? (theme.IsDark ? theme.InputBackground.Lighten(3) : theme.InputBackground.Darken(2))
            : theme.InputBackground;

        MacColor borderColor = hasError
            ? errorRed.WithOpacity(IsFocused ? 0.95 : 0.85)
            : IsFocused
                ? theme.AccentColor.WithOpacity(0.82)
                : theme.BorderMid;

        float strokeWidth = hasError
            ? (IsFocused ? 1.25f : 1.15f)
            : (IsFocused ? 1.15f : 0.9f);

        canvas.DrawRoundRect(
            editorRect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(surfaceColor)),
            stroke: ApplyElementOpacity(borderColor),
            strokeWidth: strokeWidth,
            squircle: true);

        canvas.DrawShadow(editorRect, corner, theme.ControlRecessedShadow, squircle: true);

        // 3. Clipped inner editor content (optional line-number gutter + lines + selection + IME + caret)
        MacTextStyle textStyle = BuildTextStyle(theme, theme.LabelColor);
        float lineHeight = ResolveLineHeight();
        float gutterW = GetGutterWidth();
        MacRect textViewport = GetTextViewportRect(editorRect, gutterW);

        string renderText = BuildCompositionText(out int compStart, out int compLength, out int visualCaretIndex);
        bool hasComposition = compLength > 0;
        int compEnd = compStart + compLength;

        CachedWrappedLayout layout = hasComposition
            ? BuildWrappedLayoutSnapshot(renderText, QuantizeLayoutWidth(textViewport.Width), textStyle, lineHeight, _wordWrap)
            : GetOrBuildWrappedLayout(theme, textStyle, textViewport.Width);

        bool wasScrollable = _scrollBar.CanScroll;
        SyncScrollMetrics(layout.TotalContentHeight, textViewport.Height, layout.LineHeight);
        if (!hasComposition && _scrollBar.CanScroll != wasScrollable)
        {
            textViewport = GetTextViewportRect(editorRect, gutterW);
            layout = GetOrBuildWrappedLayout(theme, textStyle, textViewport.Width);
            SyncScrollMetrics(layout.TotalContentHeight, textViewport.Height, layout.LineHeight);
        }

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(editorRect.Deflate(1f), new MacCornerRadius(Math.Max(0f, radius - 1f)), squircle: true);

            // Optional Xcode-style line-number gutter backdrop spans full editor height
            if (_showLineNumbers && gutterW > 0f)
            {
                MacRect gutterRect = new(editorRect.X, editorRect.Y, gutterW, editorRect.Height);
                MacColor gutterFill = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.03)
                    : MacColor.FromRgba(0, 0, 0, 0.028);

                canvas.DrawRect(gutterRect, new MacSolidBrush(ApplyElementOpacity(gutterFill)));
                canvas.DrawLine(
                    new MacPoint(gutterRect.Right, gutterRect.Top),
                    new MacPoint(gutterRect.Right, gutterRect.Bottom),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
            }

            // Clip scrolling line numbers & text strictly inside vertical text padding
            if (!textViewport.IsEmpty)
            {
                canvas.ClipRect(new MacRect(
                    editorRect.X + 1f,
                    textViewport.Y,
                    Math.Max(0f, editorRect.Width - 2f),
                    textViewport.Height));
            }

            // Determine visible visual line window strictly overlapping [ScrollOffsetY, ScrollOffsetY + textViewport.Height]
            FindVisibleLineRange(layout, _scrollOffsetY, textViewport.Height, out int firstVisible, out int lastVisible);

            int activeVisualLine = FindVisualLineForIndex(layout.Lines, visualCaretIndex, renderText.Length);
            int activeLogicalLine = layout.Lines[activeVisualLine].LogicalLineIndex;

            if (renderText.Length == 0)
            {
                if (_showLineNumbers && gutterW > 0f)
                {
                    DrawGutterNumber(canvas, editorRect, gutterW, textViewport.Y, lineHeight, 1, isActive: IsFocused, theme);
                }

                if (!string.IsNullOrEmpty(_placeholder))
                {
                    MacTextStyle phStyle = BuildTextStyle(theme, theme.TertiaryLabelColor);
                    MacRect phRect = new(textViewport.X, textViewport.Y, textViewport.Width, lineHeight);
                    canvas.DrawText(_placeholder, phRect, phStyle);
                }

                if (IsFocused && _caretVisible && IsEnabled && !_isReadOnly)
                {
                    DrawCaret(canvas, textViewport.X + 0.5f, textViewport.Y, lineHeight, hasError ? errorRed : theme.AccentColor);
                }
            }
            else if (firstVisible <= lastVisible)
            {
                MacColor selectionFill = ApplyElementOpacity(MacInputHelpers.ResolveSelectionHighlightColor(theme, IsFocused));

                for (int i = firstVisible; i <= lastVisible; i++)
                {
                    CachedVisualLine span = layout.Lines[i];
                    float y = textViewport.Y + span.YOffset - _scrollOffsetY;
                    float spanLineHeight = span.LineHeight;

                    if (_showLineNumbers && gutterW > 0f && span.IsFirstVisualOfLogical)
                    {
                        DrawGutterNumber(
                            canvas,
                            editorRect,
                            gutterW,
                            y,
                            spanLineHeight,
                            span.LogicalLineIndex + 1,
                            isActive: IsFocused && span.LogicalLineIndex == activeLogicalLine,
                            theme);
                    }

                    string lineText = span.Length > 0
                        ? (span.StartIndex == 0 && span.Length == renderText.Length
                            ? renderText
                            : renderText.Substring(span.StartIndex, span.Length))
                        : string.Empty;

                    // Selection highlight for this visual line (hidden while replacing selection with IME pre-edit)
                    if (!hasComposition && !_selection.IsEmpty)
                    {
                        int lineSelStart = Math.Max(_selection.Start, span.StartIndex);
                        int lineSelEnd = Math.Min(_selection.End, span.EndIndex);

                        // Also highlight trailing newline indicator width when selection continues past this line
                        bool includesLineBreak = _selection.Start <= span.EndIndex &&
                                                 _selection.End > span.EndIndex &&
                                                 span.EndIndex < _text.Length &&
                                                 _text[span.EndIndex] == '\n';

                        if (lineSelEnd > lineSelStart || includesLineBreak)
                        {
                            int relStart = MathHelper.Clamp(lineSelStart - span.StartIndex, 0, lineText.Length);
                            int relEnd = MathHelper.Clamp(lineSelEnd - span.StartIndex, 0, lineText.Length);

                            float x0 = MacInputHelpers.MeasurePrefixWidth(canvas, lineText, relStart, textStyle);
                            float x1 = MacInputHelpers.MeasurePrefixWidth(canvas, lineText, relEnd, textStyle);
                            if (includesLineBreak)
                                x1 += _fontSize * 0.42f;

                            float selW = Math.Max(3f, x1 - x0);
                            MacRect selRect = new(
                                textViewport.X + x0,
                                y + 1f,
                                Math.Min(selW, Math.Max(0f, textViewport.Right - (textViewport.X + x0))),
                                Math.Max(4f, spanLineHeight - 2f));

                            if (!selRect.IsEmpty)
                            {
                                canvas.DrawRoundRect(
                                    selRect,
                                    new MacCornerRadius(2.5f),
                                    new MacSolidBrush(selectionFill),
                                    squircle: false);
                            }
                        }
                    }

                    // Line text
                    if (lineText.Length > 0)
                    {
                        float drawW = _wordWrap
                            ? Math.Max(textViewport.Width, span.MeasuredWidth + 4f)
                            : Math.Max(textViewport.Width, span.MeasuredWidth + 12f);

                        MacRect lineRect = new(textViewport.X, y, drawW, spanLineHeight);
                        canvas.DrawText(lineText, lineRect, textStyle);
                    }

                    // Crisp macOS IME pre-edit underline under the active composition span
                    if (hasComposition)
                    {
                        int lineCompStart = Math.Max(compStart, span.StartIndex);
                        int lineCompEnd = Math.Min(compEnd, span.EndIndex);
                        if (lineCompEnd > lineCompStart)
                        {
                            int relStart = MathHelper.Clamp(lineCompStart - span.StartIndex, 0, lineText.Length);
                            int relEnd = MathHelper.Clamp(lineCompEnd - span.StartIndex, 0, lineText.Length);
                            float u0 = MacInputHelpers.MeasurePrefixWidth(canvas, lineText, relStart, textStyle);
                            float u1 = Math.Max(u0 + 2f, MacInputHelpers.MeasurePrefixWidth(canvas, lineText, relEnd, textStyle));
                            float underlineY = y + spanLineHeight - 2.5f;
                            MacColor underlineColor = hasError
                                ? errorRed
                                : theme.AccentColor.WithOpacity(theme.IsDark ? 0.85 : 0.78);

                            canvas.DrawLine(
                                new MacPoint(textViewport.X + u0, underlineY),
                                new MacPoint(textViewport.X + u1, underlineY),
                                ApplyElementOpacity(underlineColor),
                                1.5f,
                                roundCap: true);
                        }
                    }

                    // Caret on active line when selection is collapsed or IME pre-edit is active
                    if (IsFocused && _caretVisible && IsEnabled && !_isReadOnly && (_selection.IsEmpty || hasComposition) && i == activeVisualLine)
                    {
                        int relCaret = MathHelper.Clamp(visualCaretIndex - span.StartIndex, 0, lineText.Length);
                        float caretX = textViewport.X + MacInputHelpers.MeasurePrefixWidth(canvas, lineText, relCaret, textStyle);
                        DrawCaret(canvas, caretX, y, spanLineHeight, hasError ? errorRed : theme.AccentColor);
                    }
                }
            }
        }
        finally
        {
            canvas.Restore();
        }

        // 4. Apple red validation error caption underneath
        if (HasValidationCaption)
        {
            float captionY = editorRect.Bottom + MacInputHelpers.ValidationCaptionGap;
            float captionH = Math.Max(MacInputHelpers.ValidationCaptionHeight, Bounds.Bottom - captionY);
            MacRect captionRect = new(editorRect.X + 2f, captionY, Math.Max(0f, editorRect.Width - 4f), captionH);
            MacInputHelpers.DrawValidationCaption(canvas, captionRect, _validation!.Message!, theme, ApplyElementOpacity);
        }
    }

    private void DrawGutterNumber(
        IMacCanvas canvas,
        MacRect editorRect,
        float gutterW,
        float lineY,
        float lineHeight,
        int lineNumber,
        bool isActive,
        MacTheme theme)
    {
        MacColor numColor = isActive ? theme.SecondaryLabelColor : theme.TertiaryLabelColor;
        MacTextStyle numStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            ApplyElementOpacity(numColor),
            MacTextAlignment.End) with
        {
            FontSize = Math.Max(10f, _fontSize - 2f),
            Weight = isActive ? MacFontWeight.SemiBold : MacFontWeight.Regular,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        MacRect numRect = new(editorRect.X + 4f, lineY, Math.Max(0f, gutterW - 11f), lineHeight);
        canvas.DrawText(lineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture), numRect, numStyle);
    }

    private void DrawCaret(IMacCanvas canvas, float caretX, float lineY, float lineHeight, MacColor color)
    {
        float caretH = Math.Min(lineHeight - 2f, _fontSize * 1.25f);
        float caretY = lineY + (lineHeight - caretH) * 0.5f;
        canvas.DrawLine(
            new MacPoint(caretX, caretY),
            new MacPoint(caretX, caretY + caretH),
            ApplyElementOpacity(color),
            1.5f,
            roundCap: true);
    }

    private IMacClipboard ResolveClipboard() =>
        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard);

    private MacTextStyle BuildTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.GetStyle(MacTypographyRole.Body, ApplyElementOpacity(color), MacTextAlignment.Start) with
        {
            FontSize = _fontSize,
            LineHeight = ResolveLineHeight(),
            VerticalAlignment = MacVerticalAlignment.Center,
            WordWrap = false,
            Trimming = MacTextTrimming.None,
            FlowDirection = _flowDirection
        };

    private float ResolveLineHeight() => (float)Math.Ceiling(_fontSize * 1.42f);

    private float GetGutterWidth()
    {
        if (!_showLineNumbers)
            return 0f;

        int lines = Math.Max(1, LineCount);
        int digits = lines < 10 ? 2 : (int)Math.Floor(Math.Log10(lines)) + 1;
        return Math.Max(34f, digits * 8.5f + 16f);
    }

    private MacRect GetEditorBoxRect()
    {
        if (!HasValidationCaption)
            return Bounds;

        float captionReserve = MacInputHelpers.ValidationCaptionGap + MacInputHelpers.ValidationCaptionHeight;
        if (Bounds.Height > captionReserve + 32f)
            return new MacRect(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height - captionReserve);

        return Bounds;
    }

    private MacRect GetTextViewportRect(MacRect editorRect, float gutterWidth)
    {
        float left = editorRect.X + gutterWidth + HorizontalPadding;
        float right = editorRect.Right - HorizontalPadding - (_scrollBar.CanScroll ? 8f : 0f);
        float top = editorRect.Y + VerticalPadding;
        float bottom = editorRect.Bottom - VerticalPadding;
        return new MacRect(left, top, Math.Max(0f, right - left), Math.Max(0f, bottom - top));
    }

    private void SetTextBuffer(string next)
    {
        _text = next;
        _textVersion++;
        _cachedLogicalLineCount = MacInputHelpers.CountLogicalLines(next);
    }

    private float ResolveTextAreaWidth()
    {
        MacRect editorRect = GetEditorBoxRect();
        float gutterW = GetGutterWidth();

        if (!editorRect.IsEmpty)
            return GetTextViewportRect(editorRect, gutterW).Width;

        float fallbackW = Width ?? 320f;
        return Math.Max(20f, fallbackW - gutterW - HorizontalPadding * 2f);
    }

    private static float QuantizeLayoutWidth(float width)
    {
        if (float.IsNaN(width) || float.IsInfinity(width) || width <= 0f)
            return 0f;

        return (float)Math.Round(width * 2.0, MidpointRounding.AwayFromZero) * 0.5f;
    }

    private CachedWrappedLayout GetOrBuildWrappedLayout(
        MacTheme? theme = null,
        MacTextStyle? style = null,
        float? explicitTextAreaWidth = null)
    {
        MacTheme resolvedTheme = theme ?? EffectiveTheme;
        MacTextStyle sourceStyle = style ?? resolvedTheme.Typography.Body;
        string fontFamily = sourceStyle.FontFamily;
        float fontSize = style != null ? style.FontSize : _fontSize;
        MacFontWeight fontWeight = sourceStyle.Weight;
        MacFontSlant fontSlant = sourceStyle.Slant;
        float letterSpacing = sourceStyle.LetterSpacing;
        string? openTypeFeatures = sourceStyle.OpenTypeFeatures;
        MacFlowDirection flowDirection = style != null ? style.FlowDirection : _flowDirection;

        float rawWidth = explicitTextAreaWidth ?? ResolveTextAreaWidth();
        float quantizedWidth = QuantizeLayoutWidth(rawWidth);
        IMacTextMeasurer? activeMeasurer = MacTextMetrics.CustomMeasurer;
        IMacTextShaper? activeShaper = MacTextMetrics.TextShaper;
        MacTextRenderingMode renderingMode = MacTextMetrics.TextRenderingMode;

        if (_cachedLayout != null &&
            _cachedLayoutTextVersion == _textVersion &&
            _cachedLayoutWidth == quantizedWidth &&
            MathHelper.Approximately(_cachedFontSize, fontSize) &&
            string.Equals(_cachedFontFamily, fontFamily, StringComparison.Ordinal) &&
            _cachedFontWeight == fontWeight &&
            _cachedFontSlant == fontSlant &&
            MathHelper.Approximately(_cachedLetterSpacing, letterSpacing) &&
            string.Equals(_cachedOpenTypeFeatures, openTypeFeatures, StringComparison.Ordinal) &&
            _cachedFlowDirection == flowDirection &&
            _cachedWordWrap == _wordWrap &&
            ReferenceEquals(_cachedMeasurer, activeMeasurer) &&
            ReferenceEquals(_cachedShaper, activeShaper) &&
            _cachedRenderingMode == renderingMode)
        {
            return _cachedLayout;
        }

        MacTextStyle buildStyle = style ?? BuildTextStyle(resolvedTheme, resolvedTheme.LabelColor);
        float lineHeight = ResolveLineHeight();
        CachedWrappedLayout built = BuildWrappedLayoutSnapshot(_text, quantizedWidth, buildStyle, lineHeight, _wordWrap);

        _cachedLayout = built;
        _cachedLayoutTextVersion = _textVersion;
        _cachedLayoutWidth = quantizedWidth;
        _cachedFontSize = fontSize;
        _cachedFontFamily = fontFamily;
        _cachedFontWeight = fontWeight;
        _cachedFontSlant = fontSlant;
        _cachedLetterSpacing = letterSpacing;
        _cachedOpenTypeFeatures = openTypeFeatures;
        _cachedFlowDirection = flowDirection;
        _cachedWordWrap = _wordWrap;
        _cachedMeasurer = activeMeasurer;
        _cachedShaper = activeShaper;
        _cachedRenderingMode = renderingMode;
        CachedLayoutRebuildCount++;

        return built;
    }

    private static CachedWrappedLayout BuildWrappedLayoutSnapshot(
        string text,
        float wrapWidth,
        MacTextStyle style,
        float lineHeight,
        bool wordWrap)
    {
        List<MacTextLineSpan> spans = MacInputHelpers.BuildVisualLines(text, wrapWidth, style, wordWrap);
        MacTextStyle singleLineStyle = style with
        {
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        var lines = new CachedVisualLine[spans.Count];
        float yOffset = 0f;

        for (int i = 0; i < spans.Count; i++)
        {
            MacTextLineSpan span = spans[i];
            float measuredWidth = 0f;
            if (span.Length > 0)
            {
                string lineText = (span.StartIndex == 0 && span.Length == text.Length)
                    ? text
                    : text.Substring(span.StartIndex, span.Length);
                measuredWidth = MacTextMetrics.MeasureSingleLineWidth(lineText, singleLineStyle);
            }

            lines[i] = new CachedVisualLine(
                span.LogicalLineIndex,
                span.StartIndex,
                span.Length,
                span.IsFirstVisualOfLogical,
                yOffset,
                measuredWidth,
                lineHeight);

            yOffset += lineHeight;
        }

        float totalHeight = Math.Max(lineHeight, yOffset);
        return new CachedWrappedLayout(lines, lineHeight, totalHeight);
    }

    private static void FindVisibleLineRange(
        CachedWrappedLayout layout,
        float scrollOffsetY,
        float viewportHeight,
        out int firstVisible,
        out int lastVisible)
    {
        CachedVisualLine[] lines = layout.Lines;
        int count = lines.Length;
        if (count == 0 || viewportHeight <= 0f)
        {
            firstVisible = 0;
            lastVisible = -1;
            return;
        }

        float viewTop = scrollOffsetY;
        float viewBottom = scrollOffsetY + viewportHeight;
        if (viewBottom <= lines[0].YOffset || viewTop >= lines[count - 1].Bottom)
        {
            firstVisible = 0;
            lastVisible = -1;
            return;
        }

        int first = -1;
        if (viewTop <= lines[0].YOffset)
        {
            first = 0;
        }
        else if (layout.LineHeight > 0f)
        {
            int guess = MathHelper.Clamp((int)Math.Floor(viewTop / layout.LineHeight), 0, count - 1);
            if (lines[guess].Bottom > viewTop && (guess == 0 || lines[guess - 1].Bottom <= viewTop))
                first = guess;
        }

        if (first < 0)
        {
            int lo = 0;
            int hi = count - 1;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (lines[mid].Bottom <= viewTop)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            first = lo;
        }

        int last = -1;
        if (viewBottom >= lines[count - 1].Bottom)
        {
            last = count - 1;
        }
        else if (layout.LineHeight > 0f)
        {
            int guess = MathHelper.Clamp((int)Math.Floor((viewBottom - 0.0001f) / layout.LineHeight), 0, count - 1);
            if (lines[guess].YOffset < viewBottom && (guess == count - 1 || lines[guess + 1].YOffset >= viewBottom))
                last = guess;
        }

        if (last < 0)
        {
            int lo = first;
            int hi = count - 1;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo + 1) >> 1);
                if (lines[mid].YOffset < viewBottom)
                    lo = mid;
                else
                    hi = mid - 1;
            }
            last = lo;
        }

        if (first > last || lines[first].YOffset >= viewBottom || lines[last].Bottom <= viewTop)
        {
            firstVisible = 0;
            lastVisible = -1;
            return;
        }

        firstVisible = first;
        lastVisible = last;
    }

    private static int FindVisualLineForY(CachedWrappedLayout layout, float contentY)
    {
        CachedVisualLine[] lines = layout.Lines;
        int count = lines.Length;
        if (count <= 1 || contentY <= lines[0].YOffset)
            return 0;

        if (contentY >= lines[count - 1].YOffset)
            return count - 1;

        if (layout.LineHeight > 0f)
        {
            int guess = MathHelper.Clamp((int)Math.Floor(contentY / layout.LineHeight), 0, count - 1);
            if (contentY >= lines[guess].YOffset && contentY < lines[guess].Bottom)
                return guess;
        }

        int lo = 0;
        int hi = count - 1;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo + 1) >> 1);
            if (lines[mid].YOffset <= contentY)
                lo = mid;
            else
                hi = mid - 1;
        }

        return lo;
    }

    private static int FindVisualLineForIndex(CachedVisualLine[] lines, int charIndex, int textLength)
    {
        int count = lines.Length;
        if (count <= 1)
            return 0;

        int clamped = MathHelper.Clamp(charIndex, 0, textLength);
        int lo = 0;
        int hi = count - 1;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo + 1) >> 1);
            if (lines[mid].StartIndex <= clamped)
                lo = mid;
            else
                hi = mid - 1;
        }

        return lo;
    }

    private void ClearImeCompositionState()
    {
        _imeCompositionText = string.Empty;
        _imeCursorIndex = 0;
    }

    private string BuildCompositionText(
        out int compositionStart,
        out int compositionLength,
        out int visualCaretIndex)
    {
        if (_imeCompositionText.Length == 0 || !IsFocused || !IsEnabled || _isReadOnly)
        {
            compositionStart = 0;
            compositionLength = 0;
            visualCaretIndex = MathHelper.Clamp(_caretIndex, 0, _text.Length);
            return _text;
        }

        int insertStart = _selection.IsEmpty
            ? MathHelper.Clamp(_caretIndex, 0, _text.Length)
            : MathHelper.Clamp(_selection.Start, 0, _text.Length);
        int insertEnd = _selection.IsEmpty
            ? insertStart
            : MathHelper.Clamp(_selection.End, insertStart, _text.Length);

        compositionStart = insertStart;
        compositionLength = _imeCompositionText.Length;
        visualCaretIndex = insertStart + MathHelper.Clamp(_imeCursorIndex, 0, _imeCompositionText.Length);

        return _text.Substring(0, insertStart) + _imeCompositionText + _text.Substring(insertEnd);
    }

    private int HitTestCharacterIndex(MacPoint point)
    {
        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
        MacRect editorRect = GetEditorBoxRect();
        float gutterW = GetGutterWidth();
        MacRect textViewport = GetTextViewportRect(editorRect, gutterW);
        float textAreaWidth = !editorRect.IsEmpty
            ? textViewport.Width
            : Math.Max(20f, (Width ?? 320f) - gutterW - HorizontalPadding * 2f);
        CachedWrappedLayout layout = GetOrBuildWrappedLayout(theme, style, textAreaWidth);

        float relY = point.Y - textViewport.Y + _scrollOffsetY;
        int lineIdx = FindVisualLineForY(layout, relY);
        CachedVisualLine span = layout.Lines[lineIdx];

        if (span.Length == 0)
            return span.StartIndex;

        string lineText = _text.Substring(span.StartIndex, span.Length);
        float localX = point.X - textViewport.X;
        int col = MacTextMetrics.HitTestCaretIndex(lineText, localX, style);
        return span.StartIndex + col;
    }

    private void SelectLogicalLineAt(int charIndex)
    {
        if (_text.Length == 0)
        {
            Selection = MacTextSelection.Empty;
            return;
        }

        int clamped = MathHelper.Clamp(charIndex, 0, _text.Length);
        int start = clamped > 0 ? _text.LastIndexOf('\n', clamped - 1) + 1 : 0;
        int end = clamped < _text.Length ? _text.IndexOf('\n', clamped) : -1;
        if (end < 0)
            end = _text.Length;

        Selection = new MacTextSelection(start, end);
    }

    private void MoveCaretTo(int index, bool extend)
    {
        int clamped = MathHelper.Clamp(index, 0, _text.Length);
        if (extend)
        {
            Selection = _selection.ExtendTo(clamped);
        }
        else
        {
            _caretIndex = clamped;
            _selection = MacTextSelection.CaretAt(clamped);
            ResetCaretBlink();
            InvalidateVisual();
        }

        EnsureCaretVisible();
    }

    private void MoveCaretVertically(int lineDelta, bool extend)
    {
        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
        CachedWrappedLayout layout = GetOrBuildWrappedLayout(theme, style);

        int currentLineIdx = FindVisualLineForIndex(layout.Lines, _caretIndex, _text.Length);
        CachedVisualLine currentSpan = layout.Lines[currentLineIdx];

        if (!_preferredCaretX.HasValue)
        {
            string currentText = currentSpan.Length > 0 ? _text.Substring(currentSpan.StartIndex, currentSpan.Length) : string.Empty;
            int col = MathHelper.Clamp(_caretIndex - currentSpan.StartIndex, 0, currentText.Length);
            _preferredCaretX = MacTextMetrics.MeasurePrefixWidth(currentText, col, style);
        }

        int targetLineIdx = MathHelper.Clamp(currentLineIdx + lineDelta, 0, layout.Lines.Length - 1);
        CachedVisualLine targetSpan = layout.Lines[targetLineIdx];

        int targetIndex;
        if (targetLineIdx == currentLineIdx && lineDelta < 0)
        {
            targetIndex = 0;
        }
        else if (targetLineIdx == currentLineIdx && lineDelta > 0)
        {
            targetIndex = _text.Length;
        }
        else if (targetSpan.Length == 0)
        {
            targetIndex = targetSpan.StartIndex;
        }
        else
        {
            string targetText = _text.Substring(targetSpan.StartIndex, targetSpan.Length);
            int col = MacTextMetrics.HitTestCaretIndex(targetText, _preferredCaretX.Value, style);
            targetIndex = targetSpan.StartIndex + col;
        }

        MoveCaretTo(targetIndex, extend);
    }

    private int ComputeVisibleLineCount()
    {
        float viewportH = GetViewportHeightFallback();
        return Math.Max(1, (int)Math.Floor(viewportH / ResolveLineHeight()));
    }

    private float ComputeMaxScrollOffsetY()
    {
        float viewportH = GetViewportHeightFallback();
        CachedWrappedLayout layout = GetOrBuildWrappedLayout();
        return Math.Max(0f, layout.TotalContentHeight - viewportH);
    }

    private void SyncScrollMetrics()
    {
        float viewportH = GetViewportHeightFallback();
        bool hasArrangedRect = !GetEditorBoxRect().IsEmpty;
        bool wasScrollable = _scrollBar.CanScroll;

        CachedWrappedLayout layout = GetOrBuildWrappedLayout();
        SyncScrollMetrics(layout.TotalContentHeight, viewportH, layout.LineHeight);

        if (hasArrangedRect && _scrollBar.CanScroll != wasScrollable)
        {
            layout = GetOrBuildWrappedLayout();
            SyncScrollMetrics(layout.TotalContentHeight, viewportH, layout.LineHeight);
        }
    }

    private float GetViewportHeightFallback()
    {
        MacRect editorRect = GetEditorBoxRect();
        if (!editorRect.IsEmpty)
            return Math.Max(0f, editorRect.Height - VerticalPadding * 2f);

        float fallbackH = Height ?? 120f;
        return Math.Max(ResolveLineHeight(), fallbackH - VerticalPadding * 2f);
    }

    private void SyncScrollMetrics(float totalContentHeight, float viewportHeight, float lineHeight)
    {
        float extentH = Math.Max(lineHeight, totalContentHeight);
        float maxScroll = Math.Max(0f, extentH - viewportHeight);
        float clampedOffset = MathHelper.Clamp(_scrollOffsetY, 0f, maxScroll);
        _scrollOffsetY = clampedOffset;

        _syncingScrollBar = true;
        try
        {
            _scrollBar.ViewportSize = viewportHeight;
            _scrollBar.ExtentSize = extentH;
            _scrollBar.Offset = clampedOffset;
            _scrollBar.IsHitTestVisible = _scrollBar.CanScroll;
        }
        finally
        {
            _syncingScrollBar = false;
        }
    }

    private void EnsureCaretVisible()
    {
        MacRect editorRect = GetEditorBoxRect();
        if (editorRect.IsEmpty)
            return;

        float viewportH = Math.Max(0f, editorRect.Height - VerticalPadding * 2f);
        if (viewportH <= 0f)
            return;

        CachedWrappedLayout layout = GetOrBuildWrappedLayout();
        int lineIdx = FindVisualLineForIndex(layout.Lines, _caretIndex, _text.Length);
        CachedVisualLine span = layout.Lines[lineIdx];
        float lineTop = span.YOffset;
        float lineBottom = span.Bottom;

        if (lineTop < _scrollOffsetY)
        {
            ScrollOffsetY = lineTop;
        }
        else if (lineBottom > _scrollOffsetY + viewportH)
        {
            ScrollOffsetY = lineBottom - viewportH;
        }
    }

    private void OnScrollBarOffsetChanged(float offset)
    {
        if (_syncingScrollBar)
            return;

        _scrollOffsetY = MathHelper.Clamp(offset, 0f, ComputeMaxScrollOffsetY());
        InvalidateVisual();
    }

    private void CommitInteractiveEdit(string nextText, int newCaret)
    {
        string normalized = MacInputHelpers.NormalizeLineEndings(nextText);
        if (string.Equals(_text, normalized, StringComparison.Ordinal))
        {
            CaretIndex = newCaret;
            return;
        }

        _undoStack.Push(_text);
        SetTextBuffer(normalized);
        _caretIndex = MathHelper.Clamp(newCaret, 0, _text.Length);
        _selection = MacTextSelection.CaretAt(_caretIndex);
        _preferredCaretX = null;

        SyncScrollMetrics();
        EnsureCaretVisible();
        ResetCaretBlink();
        InvalidateVisual();
        TextChanged?.Invoke(_text);
    }

    private void ApplyHistorySnapshot(string snapshot)
    {
        string before = _text;
        SetTextBuffer(MacInputHelpers.NormalizeLineEndings(snapshot));
        _caretIndex = MacInputHelpers.ComputeRestoredCaretIndex(before, _text);
        _selection = MacTextSelection.CaretAt(_caretIndex);
        _preferredCaretX = null;

        SyncScrollMetrics();
        EnsureCaretVisible();
        ResetCaretBlink();
        InvalidateVisual();
        TextChanged?.Invoke(_text);
    }

    private void ResetCaretBlink()
    {
        _caretTimer = 0d;
        _caretVisible = true;
    }

    private enum WordClusterClass
    {
        Newline = 0,
        Whitespace = 1,
        Word = 2,
        Punctuation = 3
    }

    private static WordClusterClass ClassifyCluster(string text, int clusterStart)
    {
        char c = text[clusterStart];
        if (c == '\n' || c == '\r')
            return WordClusterClass.Newline;

        if (c == '_')
            return WordClusterClass.Word;

        if (!char.IsSurrogate(c))
        {
            if (char.IsWhiteSpace(c))
                return WordClusterClass.Whitespace;
            if (char.IsLetterOrDigit(c))
                return WordClusterClass.Word;
            return WordClusterClass.Punctuation;
        }

        UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(text, clusterStart);
        return cat switch
        {
            UnicodeCategory.UppercaseLetter or
            UnicodeCategory.LowercaseLetter or
            UnicodeCategory.TitlecaseLetter or
            UnicodeCategory.ModifierLetter or
            UnicodeCategory.OtherLetter or
            UnicodeCategory.DecimalDigitNumber or
            UnicodeCategory.LetterNumber or
            UnicodeCategory.OtherNumber => WordClusterClass.Word,
            UnicodeCategory.SpaceSeparator or
            UnicodeCategory.LineSeparator or
            UnicodeCategory.ParagraphSeparator => WordClusterClass.Whitespace,
            _ => WordClusterClass.Punctuation
        };
    }

    private static int StepPreviousWord(string text, int index)
    {
        if (string.IsNullOrEmpty(text) || index <= 0)
            return 0;

        int pos = Math.Min(index, text.Length);
        int prev = MacGraphemeCluster.GetPreviousClusterStart(text, pos);
        if (prev >= pos)
            return 0;

        WordClusterClass firstClass = ClassifyCluster(text, prev);
        if (firstClass == WordClusterClass.Newline)
            return prev;

        pos = prev;

        if (firstClass == WordClusterClass.Whitespace)
        {
            while (pos > 0)
            {
                int nextPrev = MacGraphemeCluster.GetPreviousClusterStart(text, pos);
                if (nextPrev >= pos)
                    break;

                WordClusterClass cls = ClassifyCluster(text, nextPrev);
                if (cls == WordClusterClass.Newline)
                    return pos;
                if (cls != WordClusterClass.Whitespace)
                    break;

                pos = nextPrev;
            }

            if (pos == 0)
                return 0;

            int tokenStart = MacGraphemeCluster.GetPreviousClusterStart(text, pos);
            if (tokenStart >= pos)
                return pos;

            firstClass = ClassifyCluster(text, tokenStart);
            if (firstClass == WordClusterClass.Newline)
                return pos;

            pos = tokenStart;
        }

        while (pos > 0)
        {
            int nextPrev = MacGraphemeCluster.GetPreviousClusterStart(text, pos);
            if (nextPrev >= pos)
                break;

            if (ClassifyCluster(text, nextPrev) != firstClass)
                break;

            pos = nextPrev;
        }

        return pos;
    }

    private static int StepNextWord(string text, int index)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        int len = text.Length;
        if (index >= len)
            return len;

        int pos = Math.Max(0, index);
        WordClusterClass firstClass = ClassifyCluster(text, pos);
        int next = MacGraphemeCluster.GetNextClusterEnd(text, pos);
        if (next <= pos)
            return len;

        if (firstClass == WordClusterClass.Newline)
            return next;

        pos = next;

        if (firstClass == WordClusterClass.Whitespace)
        {
            while (pos < len)
            {
                WordClusterClass cls = ClassifyCluster(text, pos);
                if (cls == WordClusterClass.Newline)
                    return pos;
                if (cls != WordClusterClass.Whitespace)
                    break;

                int afterWs = MacGraphemeCluster.GetNextClusterEnd(text, pos);
                if (afterWs <= pos)
                    return len;
                pos = afterWs;
            }

            if (pos >= len)
                return len;

            firstClass = ClassifyCluster(text, pos);
            if (firstClass == WordClusterClass.Newline)
                return pos;

            int tokenEnd = MacGraphemeCluster.GetNextClusterEnd(text, pos);
            if (tokenEnd <= pos)
                return len;
            pos = tokenEnd;
        }

        while (pos < len)
        {
            if (ClassifyCluster(text, pos) != firstClass)
                break;

            int after = MacGraphemeCluster.GetNextClusterEnd(text, pos);
            if (after <= pos)
                return len;
            pos = after;
        }

        return pos;
    }
}
