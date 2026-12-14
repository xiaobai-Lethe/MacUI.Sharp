using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Mature multi-line Apple macOS text editor supporting soft word-wrapping, horizontal scrolling
/// when unwrapped, optional Xcode-style line-number gutter, floating Find &amp; Replace bar,
/// true <c>'\t'</c> tab-stop expansion and <c>Shift+Tab</c> unindentation, translucent accent
/// selection highlights, full keyboard navigation, undo/redo history, cross-platform clipboard
/// operations, validation error feedback, mouse-wheel scrolling, and embedded auto-hiding
/// overlay <see cref="MacScrollBar"/> controls.
/// </summary>
public class MacTextArea : MacElement, IMacValidatable
{
    private const float HorizontalPadding = 10f;
    private const float VerticalPadding = 8f;
    private const float ScrollWheelStep = 36f;
    private const float ScrollBarThickness = 10f;
    private const float ScrollBarInsetRight = 2f;
    private const float ScrollBarInsetBottom = 2f;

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
        public readonly float MaxLineWidth;

        public CachedWrappedLayout(
            CachedVisualLine[] lines,
            float lineHeight,
            float totalContentHeight,
            float maxLineWidth)
        {
            Lines = lines;
            LineHeight = lineHeight;
            TotalContentHeight = totalContentHeight;
            MaxLineWidth = maxLineWidth;
        }
    }

    private readonly struct FindMatchSpan
    {
        public readonly int Start;
        public readonly int Length;

        public FindMatchSpan(int start, int length)
        {
            Start = start;
            Length = length;
        }

        public int End => Start + Length;
    }

    private enum FindBarFocusTarget
    {
        Editor = 0,
        FindInput = 1,
        ReplaceInput = 2
    }

    private enum FindBarPart
    {
        None = 0,
        FindInput = 1,
        MatchCaseButton = 2,
        PrevButton = 3,
        NextButton = 4,
        CloseButton = 5,
        ReplaceInput = 6,
        ReplaceButton = 7,
        ReplaceAllButton = 8
    }

    private readonly struct FindBarLayout
    {
        public readonly MacRect BarRect;
        public readonly MacRect FindInputRect;
        public readonly MacRect CountRect;
        public readonly MacRect MatchCaseButtonRect;
        public readonly MacRect PrevButtonRect;
        public readonly MacRect NextButtonRect;
        public readonly MacRect CloseButtonRect;
        public readonly MacRect ReplaceInputRect;
        public readonly MacRect ReplaceButtonRect;
        public readonly MacRect ReplaceAllButtonRect;

        public FindBarLayout(
            MacRect barRect,
            MacRect findInputRect,
            MacRect countRect,
            MacRect matchCaseButtonRect,
            MacRect prevButtonRect,
            MacRect nextButtonRect,
            MacRect closeButtonRect,
            MacRect replaceInputRect,
            MacRect replaceButtonRect,
            MacRect replaceAllButtonRect)
        {
            BarRect = barRect;
            FindInputRect = findInputRect;
            CountRect = countRect;
            MatchCaseButtonRect = matchCaseButtonRect;
            PrevButtonRect = prevButtonRect;
            NextButtonRect = nextButtonRect;
            CloseButtonRect = closeButtonRect;
            ReplaceInputRect = replaceInputRect;
            ReplaceButtonRect = replaceButtonRect;
            ReplaceAllButtonRect = replaceAllButtonRect;
        }

        public bool IsEmpty => BarRect.IsEmpty;
    }

    private readonly MacUndoRedoStack<string> _undoStack = new(100);
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();
    private readonly MacScrollBar _scrollBar;
    private readonly MacScrollBar _horizontalScrollBar;
    private readonly List<FindMatchSpan> _findMatches = new();

    private string _text = string.Empty;
    private long _textVersion;
    private int _cachedLogicalLineCount = 1;
    private string _placeholder = string.Empty;
    private bool _isReadOnly;
    private bool _showLineNumbers;
    private bool _wordWrap = true;
    private int _tabSize = 4;
    private float _fontSize = 13f;
    private MacFlowDirection _flowDirection = MacFlowDirection.Auto;
    private MacTextSelection _selection = MacTextSelection.Empty;
    private int _caretIndex;
    private float _scrollOffsetX;
    private float _scrollOffsetY;
    private float _maxLineWidth;
    private MacValidationResult? _validation;

    private bool _isSelectingWithPointer;
    private bool _syncingScrollBar;
    private bool _syncingHorizontalScrollBar;
    private float? _preferredCaretX;
    private double _caretTimer;
    private bool _caretVisible = true;
    private string _imeCompositionText = string.Empty;
    private int _imeCursorIndex;

    private bool _isFindBarOpen;
    private bool _isReplaceMode;
    private string _findQuery = string.Empty;
    private string _replaceQuery = string.Empty;
    private bool _findMatchCase;
    private long _findMatchesTextVersion = -1;
    private int _activeFindMatchIndex = -1;
    private FindBarFocusTarget _findBarFocus = FindBarFocusTarget.Editor;
    private FindBarPart _hoveredFindBarPart = FindBarPart.None;
    private int _findInputCaret;
    private int _replaceInputCaret;
    private bool _findInputAllSelected;
    private bool _replaceInputAllSelected;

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
    private int _cachedTabSize = -1;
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

        _horizontalScrollBar = new MacScrollBar
        {
            Orientation = MacOrientation.Horizontal,
            AutoHide = true,
            IsHitTestVisible = false,
            IsVisible = false
        };
        _horizontalScrollBar.OffsetChanged += OnHorizontalScrollBarOffsetChanged;
        AddChild(_horizontalScrollBar);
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
            ArrangeScrollBars(GetEditorBoxRect());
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
            if (_wordWrap)
            {
                _scrollOffsetX = 0f;
            }
            SyncScrollMetrics();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Number of space-equivalent columns per horizontal tab stop (clamped to <c>[1..16]</c>, default <c>4</c>).
    /// Controls both visual <c>'\t'</c> tab-stop expansion and <c>Tab</c> / <c>Shift+Tab</c> indentation steps.
    /// </summary>
    public int TabSize
    {
        get => _tabSize;
        set
        {
            int clamped = MathHelper.Clamp(value, 1, 16);
            if (_tabSize == clamped)
                return;

            _tabSize = clamped;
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

    /// <summary>
    /// Horizontal scroll offset in DIPs (active when <see cref="WordWrap"/> is <see langword="false"/>).
    /// </summary>
    public float ScrollOffsetX
    {
        get => _scrollOffsetX;
        set
        {
            float clamped = _wordWrap ? 0f : MathHelper.Clamp(value, 0f, ComputeMaxScrollOffsetX());
            if (MathHelper.Approximately(_scrollOffsetX, clamped))
                return;

            _scrollOffsetX = clamped;
            if (!_syncingHorizontalScrollBar)
            {
                _syncingHorizontalScrollBar = true;
                try
                {
                    _horizontalScrollBar.Offset = _scrollOffsetX;
                }
                finally
                {
                    _syncingHorizontalScrollBar = false;
                }
            }
            InvalidateVisual();
        }
    }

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

    public MacScrollBar HorizontalScrollBar => _horizontalScrollBar;

    /// <summary>
    /// Gets or sets whether the floating macOS Find/Replace bar is currently open.
    /// </summary>
    public bool IsFindBarOpen
    {
        get => _isFindBarOpen;
        set
        {
            if (_isFindBarOpen == value)
                return;

            if (value)
                OpenFind();
            else
                CloseFindReplace();
        }
    }

    /// <summary>
    /// Gets or sets whether the floating Find/Replace bar displays the second Replace row.
    /// </summary>
    public bool IsReplaceMode
    {
        get => _isReplaceMode;
        set
        {
            if (_isReplaceMode == value)
                return;

            _isReplaceMode = value;
            if (!_isReplaceMode && _findBarFocus == FindBarFocusTarget.ReplaceInput)
                _findBarFocus = _isFindBarOpen ? FindBarFocusTarget.FindInput : FindBarFocusTarget.Editor;

            InvalidateVisual();
        }
    }

    /// <summary>
    /// Current search query string used by Find &amp; Replace.
    /// </summary>
    public string FindQuery
    {
        get => _findQuery;
        set
        {
            string next = MacInputHelpers.NormalizeLineEndings(value);
            if (string.Equals(_findQuery, next, StringComparison.Ordinal))
                return;

            _findQuery = next;
            _findInputCaret = MathHelper.Clamp(_findInputCaret, 0, _findQuery.Length);
            _findInputAllSelected = false;
            RebuildFindMatches();
            if (_isFindBarOpen && _activeFindMatchIndex >= 0)
            {
                SelectActiveFindMatch(ensureVisible: true);
            }
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Current replacement text string used by <see cref="ReplaceCurrent"/> and <see cref="ReplaceAll"/>.
    /// </summary>
    public string ReplaceQuery
    {
        get => _replaceQuery;
        set
        {
            string next = MacInputHelpers.NormalizeLineEndings(value);
            if (string.Equals(_replaceQuery, next, StringComparison.Ordinal))
                return;

            _replaceQuery = next;
            _replaceInputCaret = MathHelper.Clamp(_replaceInputCaret, 0, _replaceQuery.Length);
            _replaceInputAllSelected = false;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, Find &amp; Replace performs ordinal case-sensitive matching;
    /// defaults to <see langword="false"/> (case-insensitive).
    /// </summary>
    public bool FindMatchCase
    {
        get => _findMatchCase;
        set
        {
            if (_findMatchCase == value)
                return;

            _findMatchCase = value;
            RebuildFindMatches();
            if (_isFindBarOpen && _activeFindMatchIndex >= 0)
            {
                SelectActiveFindMatch(ensureVisible: true);
            }
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Total number of non-overlapping matches for <see cref="FindQuery"/> in the current document.
    /// </summary>
    public int FindMatchCount
    {
        get
        {
            EnsureFindMatchesCurrent();
            return _findMatches.Count;
        }
    }

    /// <summary>
    /// Zero-based index of the currently active Find match, or <c>-1</c> when no matches exist.
    /// </summary>
    public int ActiveFindMatchIndex
    {
        get
        {
            EnsureFindMatchesCurrent();
            return _activeFindMatchIndex;
        }
    }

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

    private bool HasActiveCaretAnimation =>
        IsFocused && IsEnabled && (!_isReadOnly || (_isFindBarOpen && _findBarFocus == FindBarFocusTarget.FindInput));

    public override bool HasActiveAnimation => HasActiveCaretAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        HasActiveCaretAnimation ? ComputePeriodicWakeDelay(_caretTimer, 0.53) : (double?)null;

    private bool HasValidationError => _validation != null && !_validation.IsValid;

    private bool HasValidationCaption => HasValidationError && !string.IsNullOrWhiteSpace(_validation!.Message);

    /// <summary>
    /// Opens the floating Find bar, optionally seeding <see cref="FindQuery"/> with <paramref name="initialQuery"/>
    /// (or the current single-line selection when <paramref name="initialQuery"/> is <see langword="null"/>).
    /// </summary>
    public void OpenFind(string? initialQuery = null)
    {
        _isFindBarOpen = true;
        _isReplaceMode = false;
        ApplyInitialFindQuery(initialQuery);
        _findBarFocus = FindBarFocusTarget.FindInput;
        _findInputCaret = _findQuery.Length;
        _findInputAllSelected = _findQuery.Length > 0;
        _replaceInputAllSelected = false;
        ResetCaretBlink();
        InvalidateVisual();
    }

    /// <summary>
    /// Opens the floating Find &amp; Replace bar in Replace mode, optionally seeding <see cref="FindQuery"/>
    /// with <paramref name="initialQuery"/> (or the current single-line selection when <see langword="null"/>).
    /// </summary>
    public void OpenReplace(string? initialQuery = null)
    {
        _isFindBarOpen = true;
        _isReplaceMode = true;
        ApplyInitialFindQuery(initialQuery);
        _findBarFocus = _findQuery.Length > 0 ? FindBarFocusTarget.ReplaceInput : FindBarFocusTarget.FindInput;
        _findInputCaret = _findQuery.Length;
        _replaceInputCaret = _replaceQuery.Length;
        _findInputAllSelected = _findBarFocus == FindBarFocusTarget.FindInput && _findQuery.Length > 0;
        _replaceInputAllSelected = _findBarFocus == FindBarFocusTarget.ReplaceInput && _replaceQuery.Length > 0;
        ResetCaretBlink();
        InvalidateVisual();
    }

    /// <summary>
    /// Closes the floating Find &amp; Replace bar and returns keyboard focus to the document body.
    /// </summary>
    public void CloseFindReplace()
    {
        if (!_isFindBarOpen && !_isReplaceMode && _findBarFocus == FindBarFocusTarget.Editor)
            return;

        _isFindBarOpen = false;
        _isReplaceMode = false;
        _findBarFocus = FindBarFocusTarget.Editor;
        _findInputAllSelected = false;
        _replaceInputAllSelected = false;
        _hoveredFindBarPart = FindBarPart.None;
        ResetCaretBlink();
        InvalidateVisual();
    }

    /// <summary>
    /// Advances to the next match of <see cref="FindQuery"/> (wrapping from the last match to the first),
    /// selects it, and scrolls it into view.
    /// </summary>
    public bool FindNext()
    {
        EnsureFindMatchesCurrent();
        if (_findMatches.Count == 0)
        {
            _activeFindMatchIndex = -1;
            InvalidateVisual();
            return false;
        }

        if (_activeFindMatchIndex < 0 || _activeFindMatchIndex >= _findMatches.Count)
        {
            _activeFindMatchIndex = FindNearestMatchIndexAtOrAfter(_selection.End);
        }
        else
        {
            _activeFindMatchIndex = (_activeFindMatchIndex + 1) % _findMatches.Count;
        }

        SelectActiveFindMatch(ensureVisible: true);
        InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Moves to the previous match of <see cref="FindQuery"/> (wrapping from the first match to the last),
    /// selects it, and scrolls it into view.
    /// </summary>
    public bool FindPrevious()
    {
        EnsureFindMatchesCurrent();
        if (_findMatches.Count == 0)
        {
            _activeFindMatchIndex = -1;
            InvalidateVisual();
            return false;
        }

        if (_activeFindMatchIndex < 0 || _activeFindMatchIndex >= _findMatches.Count)
        {
            _activeFindMatchIndex = FindNearestMatchIndexBefore(_selection.Start);
        }
        else
        {
            _activeFindMatchIndex = (_activeFindMatchIndex - 1 + _findMatches.Count) % _findMatches.Count;
        }

        SelectActiveFindMatch(ensureVisible: true);
        InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Replaces the currently active match with <see cref="ReplaceQuery"/> as an undoable edit
    /// and advances to the next remaining match.
    /// </summary>
    public bool ReplaceCurrent()
    {
        if (!IsEnabled || _isReadOnly || string.IsNullOrEmpty(_findQuery))
            return false;

        EnsureFindMatchesCurrent();
        if (_findMatches.Count == 0)
        {
            _activeFindMatchIndex = -1;
            InvalidateVisual();
            return false;
        }

        ClearImeCompositionState();

        int matchIndex = ResolveCurrentReplaceMatchIndex();
        if (matchIndex < 0 || matchIndex >= _findMatches.Count)
            return false;

        FindMatchSpan match = _findMatches[matchIndex];
        string nextText = _text.Substring(0, match.Start) + _replaceQuery + _text.Substring(match.End);
        int afterReplacePos = match.Start + _replaceQuery.Length;

        if (!string.Equals(_text, nextText, StringComparison.Ordinal))
        {
            CommitInteractiveEdit(nextText, afterReplacePos);
        }
        else
        {
            _caretIndex = MathHelper.Clamp(afterReplacePos, 0, _text.Length);
            _selection = MacTextSelection.CaretAt(_caretIndex);
        }

        RebuildFindMatches();
        if (_findMatches.Count > 0)
        {
            _activeFindMatchIndex = FindNearestMatchIndexAtOrAfter(afterReplacePos);
            SelectActiveFindMatch(ensureVisible: true);
        }
        else
        {
            _activeFindMatchIndex = -1;
        }

        InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Replaces every non-overlapping match of <see cref="FindQuery"/> with <see cref="ReplaceQuery"/>
    /// in a single atomic undo entry, returning the number of replacements made.
    /// </summary>
    public int ReplaceAll()
    {
        if (!IsEnabled || _isReadOnly || string.IsNullOrEmpty(_findQuery))
            return 0;

        EnsureFindMatchesCurrent();
        int count = _findMatches.Count;
        if (count == 0)
            return 0;

        ClearImeCompositionState();

        int estimatedCapacity = Math.Max(0, _text.Length + count * (_replaceQuery.Length - _findQuery.Length));
        var sb = new StringBuilder(estimatedCapacity);
        int lastCopied = 0;
        int lastReplaceEnd = 0;

        for (int i = 0; i < count; i++)
        {
            FindMatchSpan match = _findMatches[i];
            if (match.Start > lastCopied)
                sb.Append(_text, lastCopied, match.Start - lastCopied);

            sb.Append(_replaceQuery);
            lastReplaceEnd = sb.Length;
            lastCopied = match.End;
        }

        if (lastCopied < _text.Length)
            sb.Append(_text, lastCopied, _text.Length - lastCopied);

        string nextText = sb.ToString();
        if (!string.Equals(_text, nextText, StringComparison.Ordinal))
        {
            CommitInteractiveEdit(nextText, lastReplaceEnd);
        }

        RebuildFindMatches();
        InvalidateVisual();
        return count;
    }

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

        if (_isFindBarOpen)
        {
            MacRect editorRect = GetEditorBoxRect();
            FindBarLayout barLayout = ComputeFindBarLayout(editorRect);
            if (!barLayout.IsEmpty && barLayout.BarRect.Contains(e.Position))
            {
                if (e.Button == MacPointerButton.Left)
                {
                    ClearImeCompositionState();
                    HandleFindBarPointerPressed(barLayout, e.Position);
                    e.Handled = true;
                }
                return;
            }

            if (_findBarFocus != FindBarFocusTarget.Editor)
            {
                _findBarFocus = FindBarFocusTarget.Editor;
                _findInputAllSelected = false;
                _replaceInputAllSelected = false;
            }
        }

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
        if (e == null || !IsEnabled)
            return;

        if (_isSelectingWithPointer)
        {
            int hitIndex = HitTestCharacterIndex(e.Position);
            Selection = _selection.ExtendTo(hitIndex);
            _preferredCaretX = null;
            EnsureCaretVisible();
            e.Handled = true;
            return;
        }

        if (_isFindBarOpen)
        {
            FindBarLayout barLayout = ComputeFindBarLayout(GetEditorBoxRect());
            FindBarPart nextHover = HitTestFindBarPart(barLayout, e.Position);
            if (nextHover != _hoveredFindBarPart)
            {
                _hoveredFindBarPart = nextHover;
                InvalidateVisual();
            }
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isSelectingWithPointer)
        {
            _isSelectingWithPointer = false;
            e.Handled = true;
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredFindBarPart != FindBarPart.None)
        {
            _hoveredFindBarPart = FindBarPart.None;
            InvalidateVisual();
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
        if (e == null || !IsEnabled)
            return;

        float deltaX = e.DeltaX;
        float deltaY = e.DeltaY;

        // Shift + vertical wheel scrolls horizontally when WordWrap is false
        if (MacInputHelpers.HasShiftModifier(e.Modifiers) &&
            !_wordWrap &&
            Math.Abs(deltaX) < 0.001f &&
            Math.Abs(deltaY) >= 0.001f)
        {
            deltaX = deltaY;
            deltaY = 0f;
        }

        bool consumed = false;

        if (!_wordWrap && Math.Abs(deltaX) >= 0.001f)
        {
            float maxScrollX = ComputeMaxScrollOffsetX();
            if (maxScrollX > 0.5f)
            {
                float beforeX = _scrollOffsetX;
                ScrollOffsetX = _scrollOffsetX - deltaX * ScrollWheelStep;
                if (!MathHelper.Approximately(beforeX, _scrollOffsetX))
                {
                    _horizontalScrollBar.WakeOverlay();
                    consumed = true;
                }
            }
        }

        if (Math.Abs(deltaY) >= 0.001f)
        {
            float maxScrollY = ComputeMaxScrollOffsetY();
            if (maxScrollY > 0.5f)
            {
                float beforeY = _scrollOffsetY;
                ScrollOffsetY = _scrollOffsetY - deltaY * ScrollWheelStep;
                if (!MathHelper.Approximately(beforeY, _scrollOffsetY))
                {
                    _scrollBar.WakeOverlay();
                    consumed = true;
                }
            }
        }

        if (consumed)
            e.Handled = true;
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (e == null || !IsEnabled || string.IsNullOrEmpty(e.Text))
            return;

        if (_isFindBarOpen && _findBarFocus != FindBarFocusTarget.Editor)
        {
            string singleLine = MacInputHelpers.SanitizeSingleLineText(e.Text);
            if (singleLine.Length > 0)
            {
                InsertIntoActiveFindBarInput(singleLine);
                e.Handled = true;
            }
            return;
        }

        if (_isReadOnly)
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
        if (e == null || !IsEnabled || !IsFocused)
            return;

        if (_isFindBarOpen && _findBarFocus != FindBarFocusTarget.Editor)
        {
            if (e.IsCommitted && !string.IsNullOrEmpty(e.CompositionText))
            {
                string singleLine = MacInputHelpers.SanitizeSingleLineText(e.CompositionText);
                if (singleLine.Length > 0)
                    InsertIntoActiveFindBarInput(singleLine);
            }
            e.Handled = true;
            return;
        }

        if (_isReadOnly)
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
        if (!IsFocused || !IsEnabled || Bounds.IsEmpty)
            return null;

        MacRect editorRect = GetEditorBoxRect();
        if (editorRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;

        if (_isFindBarOpen && _findBarFocus != FindBarFocusTarget.Editor)
        {
            FindBarLayout barLayout = ComputeFindBarLayout(editorRect);
            if (!barLayout.IsEmpty)
            {
                bool isFind = _findBarFocus == FindBarFocusTarget.FindInput;
                MacRect box = isFind ? barLayout.FindInputRect : barLayout.ReplaceInputRect;
                if (!box.IsEmpty)
                {
                    string q = isFind ? _findQuery : _replaceQuery;
                    int caret = MathHelper.Clamp(isFind ? _findInputCaret : _replaceInputCaret, 0, q.Length);
                    MacTextStyle inputStyle = BuildFindBarInputStyle(theme, theme.LabelColor);
                    float offsetX = MacTextMetrics.MeasurePrefixWidth(q, caret, inputStyle);
                    float cx = MathHelper.Clamp(box.X + 6f + offsetX, box.Left + 4f, box.Right - 4f);
                    float ch = Math.Max(10f, box.Height - 8f);
                    return new MacRect(cx, box.Y + (box.Height - ch) * 0.5f, 1.5f, ch);
                }
            }
            return null;
        }

        if (_isReadOnly)
            return null;

        MacTextStyle textStyle = BuildTextStyle(theme, theme.LabelColor);
        float lineHeight = ResolveLineHeight();
        float gutterW = GetGutterWidth();
        MacRect textViewport = GetTextViewportRect(editorRect, gutterW);
        if (textViewport.IsEmpty)
            return null;

        string renderText = BuildCompositionText(out _, out int compLength, out int visualCaretIndex);
        CachedWrappedLayout layout = compLength > 0
            ? BuildWrappedLayoutSnapshot(renderText, QuantizeLayoutWidth(textViewport.Width), textStyle, lineHeight, _wordWrap, _tabSize)
            : GetOrBuildWrappedLayout(theme, textStyle, textViewport.Width);

        int activeVisualLine = FindVisualLineForIndex(layout.Lines, visualCaretIndex, renderText.Length);
        CachedVisualLine span = layout.Lines[activeVisualLine];

        string lineText = span.Length > 0 ? renderText.Substring(span.StartIndex, span.Length) : string.Empty;
        int relCaret = MathHelper.Clamp(visualCaretIndex - span.StartIndex, 0, lineText.Length);
        float caretOffsetX = MeasureLinePrefixWidth(canvas: null, lineText, relCaret, textStyle, _tabSize);
        float scrollX = _wordWrap ? 0f : _scrollOffsetX;

        float caretX = MathHelper.Clamp(textViewport.X + caretOffsetX - scrollX, textViewport.Left, textViewport.Right);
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

        // Global Find & Replace shortcuts work regardless of whether editor body or Find bar has inner focus
        if (primary && e.Key == MacKey.F)
        {
            OpenFind();
            e.Handled = true;
            return;
        }

        if (primary && e.Key == MacKey.H)
        {
            OpenReplace();
            e.Handled = true;
            return;
        }

        if (!primary && e.Key == MacKey.F3)
        {
            if (shift)
                FindPrevious();
            else
                FindNext();

            e.Handled = true;
            return;
        }

        if (e.Key == MacKey.Escape && _isFindBarOpen)
        {
            CloseFindReplace();
            e.Handled = true;
            return;
        }

        if (_isFindBarOpen && _findBarFocus != FindBarFocusTarget.Editor)
        {
            if (HandleFindBarKeyDown(e, primary, shift))
                return;
        }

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
                    if (shift)
                    {
                        UnindentSelectionOrCurrentLine();
                    }
                    else
                    {
                        string indent = new string(' ', _tabSize);
                        string next = _selection.ReplaceSelection(_text, indent, out int newCaret);
                        CommitInteractiveEdit(next, newCaret);
                    }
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
            _hoveredFindBarPart = FindBarPart.None;
            ClearImeCompositionState();
        }

        InvalidateVisual();
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (!HasActiveCaretAnimation || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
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

        _scrollBar.Measure(new MacSize(ScrollBarThickness, Math.Max(0f, editorH - 6f)));
        _horizontalScrollBar.Measure(new MacSize(Math.Max(0f, w - GetGutterWidth() - 6f), ScrollBarThickness));
        return new MacSize(w, totalH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect editorRect = GetEditorBoxRect();
        ArrangeScrollBars(editorRect);
        SyncScrollMetrics();
    }

    private void ArrangeScrollBars(MacRect editorRect)
    {
        if (editorRect.IsEmpty)
            return;

        bool vCanScroll = _scrollBar.CanScroll;
        bool hCanScroll = !_wordWrap && _horizontalScrollBar.CanScroll;
        float cornerClearance = (vCanScroll && hCanScroll) ? 12f : 0f;

        float sbH = Math.Max(0f, editorRect.Height - 6f - cornerClearance);
        _scrollBar.Arrange(new MacRect(
            editorRect.Right - ScrollBarThickness - ScrollBarInsetRight,
            editorRect.Top + 3f,
            ScrollBarThickness,
            sbH));

        float gutterW = GetGutterWidth();
        float hLeft = editorRect.X + gutterW + 3f;
        float hW = Math.Max(0f, editorRect.Right - hLeft - 3f - cornerClearance);
        _horizontalScrollBar.Arrange(new MacRect(
            hLeft,
            editorRect.Bottom - ScrollBarThickness - ScrollBarInsetBottom,
            hW,
            ScrollBarThickness));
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

        // 3. Clipped inner editor content (optional line-number gutter + lines + find highlights + selection + IME + caret)
        MacTextStyle textStyle = BuildTextStyle(theme, theme.LabelColor);
        float lineHeight = ResolveLineHeight();
        float gutterW = GetGutterWidth();
        MacRect textViewport = GetTextViewportRect(editorRect, gutterW);

        string renderText = BuildCompositionText(out int compStart, out int compLength, out int visualCaretIndex);
        bool hasComposition = compLength > 0;
        int compEnd = compStart + compLength;

        CachedWrappedLayout layout = hasComposition
            ? BuildWrappedLayoutSnapshot(renderText, QuantizeLayoutWidth(textViewport.Width), textStyle, lineHeight, _wordWrap, _tabSize)
            : GetOrBuildWrappedLayout(theme, textStyle, textViewport.Width);

        bool wasVScrollable = _scrollBar.CanScroll;
        bool wasHScrollable = _horizontalScrollBar.CanScroll;
        SyncScrollMetrics(layout, textViewport, updateMaxLineWidth: !hasComposition);
        if (!hasComposition && (_scrollBar.CanScroll != wasVScrollable || _horizontalScrollBar.CanScroll != wasHScrollable))
        {
            ArrangeScrollBars(editorRect);
            textViewport = GetTextViewportRect(editorRect, gutterW);
            if (_wordWrap)
                layout = GetOrBuildWrappedLayout(theme, textStyle, textViewport.Width);
            SyncScrollMetrics(layout, textViewport, updateMaxLineWidth: true);
            ArrangeScrollBars(editorRect);
        }

        if (_isFindBarOpen)
            EnsureFindMatchesCurrent();

        bool editorOwnsCaret = IsFocused && _caretVisible && IsEnabled && !_isReadOnly &&
                               (!_isFindBarOpen || _findBarFocus == FindBarFocusTarget.Editor);
        float scrollX = _wordWrap ? 0f : _scrollOffsetX;
        float textOriginX = textViewport.X - scrollX;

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

                if (editorOwnsCaret)
                {
                    DrawCaret(canvas, textViewport.X + 0.5f, textViewport.Y, lineHeight, hasError ? errorRed : theme.AccentColor);
                }
            }
            else if (firstVisible <= lastVisible)
            {
                // Draw gutter line numbers first before clipping text horizontally to the scrollable text region
                if (_showLineNumbers && gutterW > 0f)
                {
                    for (int i = firstVisible; i <= lastVisible; i++)
                    {
                        CachedVisualLine span = layout.Lines[i];
                        if (!span.IsFirstVisualOfLogical)
                            continue;

                        float y = textViewport.Y + span.YOffset - _scrollOffsetY;
                        DrawGutterNumber(
                            canvas,
                            editorRect,
                            gutterW,
                            y,
                            span.LineHeight,
                            span.LogicalLineIndex + 1,
                            isActive: IsFocused && span.LogicalLineIndex == activeLogicalLine,
                            theme);
                    }
                }

                float textClipLeft = _showLineNumbers && gutterW > 0f
                    ? editorRect.X + gutterW + 1f
                    : editorRect.X + 1f;
                float textClipRight = Math.Max(textClipLeft, Math.Min(editorRect.Right - 1f, textViewport.Right + 2f));
                MacRect textClipRect = new(
                    textClipLeft,
                    textViewport.Y,
                    Math.Max(0f, textClipRight - textClipLeft),
                    textViewport.Height);

                canvas.Save();
                try
                {
                    if (!textClipRect.IsEmpty)
                        canvas.ClipRect(textClipRect);

                    MacColor selectionFill = ApplyElementOpacity(MacInputHelpers.ResolveSelectionHighlightColor(theme, IsFocused));
                    bool drawFindHighlights = _isFindBarOpen && !hasComposition && _findMatches.Count > 0;
                    MacColor activeMatchFill = ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromHex("#F5C200").WithOpacity(0.55)
                        : MacColor.FromHex("#FFE500").WithOpacity(0.92));
                    MacColor activeMatchStroke = ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromHex("#FFD60A")
                        : MacColor.FromHex("#D99100"));
                    MacColor otherMatchFill = ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromHex("#D4A100").WithOpacity(0.28)
                        : MacColor.FromHex("#FFE500").WithOpacity(0.36));
                    MacColor otherMatchStroke = ApplyElementOpacity(theme.IsDark
                        ? MacColor.FromRgba(255, 214, 10, 0.22)
                        : MacColor.FromRgba(180, 130, 0, 0.25));

                    for (int i = firstVisible; i <= lastVisible; i++)
                    {
                        CachedVisualLine span = layout.Lines[i];
                        float y = textViewport.Y + span.YOffset - _scrollOffsetY;
                        float spanLineHeight = span.LineHeight;

                        string lineText = span.Length > 0
                            ? (span.StartIndex == 0 && span.Length == renderText.Length
                                ? renderText
                                : renderText.Substring(span.StartIndex, span.Length))
                            : string.Empty;

                        bool hasTabs = lineText.IndexOf('\t') >= 0;
                        string expandedLine = hasTabs ? ExpandTabs(lineText, _tabSize) : lineText;

                        // Find match highlights behind selection and text
                        if (drawFindHighlights && span.Length > 0)
                        {
                            int matchCursor = FindFirstMatchIndexEndingAfter(span.StartIndex);
                            while (matchCursor < _findMatches.Count)
                            {
                                FindMatchSpan match = _findMatches[matchCursor];
                                if (match.Start >= span.EndIndex)
                                    break;

                                int overlapStart = Math.Max(match.Start, span.StartIndex) - span.StartIndex;
                                int overlapEnd = Math.Min(match.End, span.EndIndex) - span.StartIndex;
                                if (overlapEnd > overlapStart)
                                {
                                    int expStart = hasTabs ? MapRawIndexToExpandedIndex(lineText, overlapStart, _tabSize) : overlapStart;
                                    int expEnd = hasTabs ? MapRawIndexToExpandedIndex(lineText, overlapEnd, _tabSize) : overlapEnd;

                                    float mx0 = MacInputHelpers.MeasurePrefixWidth(canvas, expandedLine, expStart, textStyle);
                                    float mx1 = MacInputHelpers.MeasurePrefixWidth(canvas, expandedLine, expEnd, textStyle);

                                    float drawX0 = textOriginX + mx0;
                                    float drawX1 = textOriginX + Math.Max(mx0 + 4f, mx1);
                                    if (drawX1 >= textClipLeft - 2f && drawX0 <= textClipRight + 2f)
                                    {
                                        bool isActiveMatch = matchCursor == _activeFindMatchIndex;
                                        float capsuleH = Math.Min(spanLineHeight - 1f, _fontSize * 1.32f);
                                        float capsuleY = y + (spanLineHeight - capsuleH) * 0.5f;
                                        MacRect capsuleRect = new(
                                            drawX0 - 1f,
                                            capsuleY,
                                            Math.Max(4f, drawX1 - drawX0) + 2f,
                                            Math.Max(4f, capsuleH));

                                        canvas.DrawRoundRect(
                                            capsuleRect,
                                            new MacCornerRadius(3f),
                                            new MacSolidBrush(isActiveMatch ? activeMatchFill : otherMatchFill),
                                            stroke: isActiveMatch ? activeMatchStroke : otherMatchStroke,
                                            strokeWidth: isActiveMatch ? 1f : 0.6f,
                                            squircle: false);
                                    }
                                }

                                matchCursor++;
                            }
                        }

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

                                int expStart = hasTabs ? MapRawIndexToExpandedIndex(lineText, relStart, _tabSize) : relStart;
                                int expEnd = hasTabs ? MapRawIndexToExpandedIndex(lineText, relEnd, _tabSize) : relEnd;

                                float x0 = MacInputHelpers.MeasurePrefixWidth(canvas, expandedLine, expStart, textStyle);
                                float x1 = MacInputHelpers.MeasurePrefixWidth(canvas, expandedLine, expEnd, textStyle);
                                if (includesLineBreak)
                                    x1 += _fontSize * 0.42f;

                                float rawLeft = textOriginX + x0;
                                float rawRight = textOriginX + Math.Max(x0 + 3f, x1);
                                float clampedLeft = Math.Max(rawLeft, textClipLeft);
                                float clampedRight = Math.Min(rawRight, textClipRight);

                                if (clampedRight > clampedLeft)
                                {
                                    MacRect selRect = new(
                                        clampedLeft,
                                        y + 1f,
                                        clampedRight - clampedLeft,
                                        Math.Max(4f, spanLineHeight - 2f));

                                    canvas.DrawRoundRect(
                                        selRect,
                                        new MacCornerRadius(2.5f),
                                        new MacSolidBrush(selectionFill),
                                        squircle: false);
                                }
                            }
                        }

                        // Line text (with true '\t' tab-stop expansion)
                        if (expandedLine.Length > 0)
                        {
                            float drawW = _wordWrap
                                ? Math.Max(textViewport.Width, span.MeasuredWidth + 4f)
                                : Math.Max(textViewport.Width + scrollX, span.MeasuredWidth + 12f);

                            MacRect lineRect = new(textOriginX, y, drawW, spanLineHeight);
                            canvas.DrawText(expandedLine, lineRect, textStyle);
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
                                int expStart = hasTabs ? MapRawIndexToExpandedIndex(lineText, relStart, _tabSize) : relStart;
                                int expEnd = hasTabs ? MapRawIndexToExpandedIndex(lineText, relEnd, _tabSize) : relEnd;

                                float u0 = MacInputHelpers.MeasurePrefixWidth(canvas, expandedLine, expStart, textStyle);
                                float u1 = Math.Max(u0 + 2f, MacInputHelpers.MeasurePrefixWidth(canvas, expandedLine, expEnd, textStyle));
                                float underlineY = y + spanLineHeight - 2.5f;
                                MacColor underlineColor = hasError
                                    ? errorRed
                                    : theme.AccentColor.WithOpacity(theme.IsDark ? 0.85 : 0.78);

                                canvas.DrawLine(
                                    new MacPoint(textOriginX + u0, underlineY),
                                    new MacPoint(textOriginX + u1, underlineY),
                                    ApplyElementOpacity(underlineColor),
                                    1.5f,
                                    roundCap: true);
                            }
                        }

                        // Caret on active line when selection is collapsed or IME pre-edit is active
                        if (editorOwnsCaret && (_selection.IsEmpty || hasComposition) && i == activeVisualLine)
                        {
                            int relCaret = MathHelper.Clamp(visualCaretIndex - span.StartIndex, 0, lineText.Length);
                            int expCaret = hasTabs ? MapRawIndexToExpandedIndex(lineText, relCaret, _tabSize) : relCaret;
                            float caretX = textOriginX + MacInputHelpers.MeasurePrefixWidth(canvas, expandedLine, expCaret, textStyle);
                            if (caretX >= textClipLeft - 2f && caretX <= textClipRight + 2f)
                            {
                                DrawCaret(canvas, caretX, y, spanLineHeight, hasError ? errorRed : theme.AccentColor);
                            }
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

        // 4. Floating macOS Find & Replace bar overlay
        if (_isFindBarOpen)
        {
            DrawFindReplaceBar(canvas, editorRect, theme);
        }

        // 5. Apple red validation error caption underneath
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
        bool hasHorizontalBar = !_wordWrap && _horizontalScrollBar.CanScroll;
        float bottom = editorRect.Bottom - VerticalPadding - (hasHorizontalBar ? 8f : 0f);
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
            (!_wordWrap || _cachedLayoutWidth == quantizedWidth) &&
            MathHelper.Approximately(_cachedFontSize, fontSize) &&
            string.Equals(_cachedFontFamily, fontFamily, StringComparison.Ordinal) &&
            _cachedFontWeight == fontWeight &&
            _cachedFontSlant == fontSlant &&
            MathHelper.Approximately(_cachedLetterSpacing, letterSpacing) &&
            string.Equals(_cachedOpenTypeFeatures, openTypeFeatures, StringComparison.Ordinal) &&
            _cachedFlowDirection == flowDirection &&
            _cachedWordWrap == _wordWrap &&
            _cachedTabSize == _tabSize &&
            ReferenceEquals(_cachedMeasurer, activeMeasurer) &&
            ReferenceEquals(_cachedShaper, activeShaper) &&
            _cachedRenderingMode == renderingMode)
        {
            return _cachedLayout;
        }

        MacTextStyle buildStyle = style ?? BuildTextStyle(resolvedTheme, resolvedTheme.LabelColor);
        float lineHeight = ResolveLineHeight();
        CachedWrappedLayout built = BuildWrappedLayoutSnapshot(_text, quantizedWidth, buildStyle, lineHeight, _wordWrap, _tabSize);

        _cachedLayout = built;
        _maxLineWidth = built.MaxLineWidth;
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
        _cachedTabSize = _tabSize;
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
        bool wordWrap,
        int tabSize)
    {
        bool textHasTabs = text.IndexOf('\t') >= 0;
        List<MacTextLineSpan> spans = textHasTabs
            ? BuildVisualLinesWithTabs(text, wrapWidth, style, wordWrap, tabSize)
            : MacInputHelpers.BuildVisualLines(text, wrapWidth, style, wordWrap);
        MacTextStyle singleLineStyle = style with
        {
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        var lines = new CachedVisualLine[spans.Count];
        float yOffset = 0f;
        float maxLineWidth = 0f;

        for (int i = 0; i < spans.Count; i++)
        {
            MacTextLineSpan span = spans[i];
            float measuredWidth = 0f;
            if (span.Length > 0)
            {
                string lineText = (span.StartIndex == 0 && span.Length == text.Length)
                    ? text
                    : text.Substring(span.StartIndex, span.Length);
                string measureText = textHasTabs && lineText.IndexOf('\t') >= 0
                    ? ExpandTabs(lineText, tabSize)
                    : lineText;
                measuredWidth = MacTextMetrics.MeasureSingleLineWidth(measureText, singleLineStyle);
            }

            if (measuredWidth > maxLineWidth)
                maxLineWidth = measuredWidth;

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
        return new CachedWrappedLayout(lines, lineHeight, totalHeight, maxLineWidth);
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
        float scrollX = _wordWrap ? 0f : _scrollOffsetX;
        float localX = point.X - textViewport.X + scrollX;
        int col = HitTestCaretIndexWithTabs(lineText, localX, style, _tabSize);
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
            _preferredCaretX = MeasureLinePrefixWidth(canvas: null, currentText, col, style, _tabSize);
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
            int col = HitTestCaretIndexWithTabs(targetText, _preferredCaretX.Value, style, _tabSize);
            targetIndex = targetSpan.StartIndex + col;
        }

        MoveCaretTo(targetIndex, extend);
    }

    private int ComputeVisibleLineCount()
    {
        float viewportH = GetViewportHeightFallback();
        return Math.Max(1, (int)Math.Floor(viewportH / ResolveLineHeight()));
    }

    private float ComputeMaxScrollOffsetX()
    {
        if (_wordWrap)
            return 0f;

        float viewportW = ResolveTextAreaWidth();
        CachedWrappedLayout layout = GetOrBuildWrappedLayout();
        _maxLineWidth = layout.MaxLineWidth;
        if (_maxLineWidth <= viewportW)
            return 0f;

        return Math.Max(0f, (_maxLineWidth + 2f) - viewportW);
    }

    private float ComputeMaxScrollOffsetY()
    {
        float viewportH = GetViewportHeightFallback();
        CachedWrappedLayout layout = GetOrBuildWrappedLayout();
        return Math.Max(0f, layout.TotalContentHeight - viewportH);
    }

    private void SyncScrollMetrics()
    {
        MacRect editorRect = GetEditorBoxRect();
        bool hasArrangedRect = !editorRect.IsEmpty;
        bool wasVScrollable = _scrollBar.CanScroll;
        bool wasHScrollable = _horizontalScrollBar.CanScroll;

        CachedWrappedLayout layout = GetOrBuildWrappedLayout();
        SyncScrollMetrics(layout);

        if (hasArrangedRect && (_scrollBar.CanScroll != wasVScrollable || _horizontalScrollBar.CanScroll != wasHScrollable))
        {
            ArrangeScrollBars(editorRect);
            if (_wordWrap)
            {
                layout = GetOrBuildWrappedLayout();
            }
            SyncScrollMetrics(layout);
            ArrangeScrollBars(editorRect);
        }
    }

    private float GetViewportHeightFallback()
    {
        bool hasHorizontalBar = !_wordWrap && _horizontalScrollBar.CanScroll;
        float hBarReserve = hasHorizontalBar ? 8f : 0f;
        MacRect editorRect = GetEditorBoxRect();
        if (!editorRect.IsEmpty)
            return Math.Max(0f, editorRect.Height - VerticalPadding * 2f - hBarReserve);

        float fallbackH = Height ?? 120f;
        return Math.Max(ResolveLineHeight(), fallbackH - VerticalPadding * 2f - hBarReserve);
    }

    private void SyncScrollMetrics(CachedWrappedLayout layout, MacRect? explicitViewport = null, bool updateMaxLineWidth = true)
    {
        float contentMaxWidth = layout.MaxLineWidth;
        if (updateMaxLineWidth)
        {
            _maxLineWidth = contentMaxWidth;
            contentMaxWidth = _maxLineWidth;
        }

        float viewportW = explicitViewport.HasValue ? explicitViewport.Value.Width : ResolveTextAreaWidth();
        bool needsHScroll = !_wordWrap && contentMaxWidth > viewportW;
        float extentW = needsHScroll ? contentMaxWidth + 2f : viewportW;
        float maxScrollX = needsHScroll ? Math.Max(0f, extentW - viewportW) : 0f;
        float clampedOffsetX = _wordWrap ? 0f : MathHelper.Clamp(_scrollOffsetX, 0f, maxScrollX);
        _scrollOffsetX = clampedOffsetX;

        _syncingHorizontalScrollBar = true;
        try
        {
            _horizontalScrollBar.ViewportSize = viewportW;
            _horizontalScrollBar.ExtentSize = extentW;
            _horizontalScrollBar.Offset = clampedOffsetX;
            bool hCanScroll = !_wordWrap && _horizontalScrollBar.CanScroll;
            _horizontalScrollBar.IsVisible = hCanScroll;
            _horizontalScrollBar.IsHitTestVisible = hCanScroll;
        }
        finally
        {
            _syncingHorizontalScrollBar = false;
        }

        float viewportH = explicitViewport.HasValue ? explicitViewport.Value.Height : GetViewportHeightFallback();
        float extentH = Math.Max(layout.LineHeight, layout.TotalContentHeight);
        float maxScrollY = Math.Max(0f, extentH - viewportH);
        float clampedOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, maxScrollY);
        _scrollOffsetY = clampedOffsetY;

        _syncingScrollBar = true;
        try
        {
            _scrollBar.ViewportSize = viewportH;
            _scrollBar.ExtentSize = extentH;
            _scrollBar.Offset = clampedOffsetY;
            _scrollBar.IsHitTestVisible = _scrollBar.CanScroll;
        }
        finally
        {
            _syncingScrollBar = false;
        }
    }

    private void EnsureCaretVisible() =>
        EnsureRangeVisible(_caretIndex, _caretIndex);

    private void EnsureRangeVisible(int startIndex, int endIndex)
    {
        float viewportH = GetViewportHeightFallback();
        if (viewportH <= 0f)
            return;

        int clampedStart = MathHelper.Clamp(startIndex, 0, _text.Length);
        int clampedEnd = MathHelper.Clamp(endIndex, clampedStart, _text.Length);

        CachedWrappedLayout layout = GetOrBuildWrappedLayout();
        int lineIdx = FindVisualLineForIndex(layout.Lines, clampedEnd, _text.Length);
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

        if (!_wordWrap)
        {
            float viewportW = ResolveTextAreaWidth();
            if (viewportW > 0f)
            {
                MacTheme theme = EffectiveTheme;
                MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
                string lineText = span.Length > 0 ? _text.Substring(span.StartIndex, span.Length) : string.Empty;
                int relStart = MathHelper.Clamp(clampedStart - span.StartIndex, 0, lineText.Length);
                int relEnd = MathHelper.Clamp(clampedEnd - span.StartIndex, 0, lineText.Length);

                float xStart = MeasureLinePrefixWidth(canvas: null, lineText, relStart, style, _tabSize);
                float xEnd = relEnd == relStart
                    ? xStart
                    : MeasureLinePrefixWidth(canvas: null, lineText, relEnd, style, _tabSize);
                const float horizontalMargin = 8f;

                if (xStart < _scrollOffsetX)
                {
                    ScrollOffsetX = Math.Max(0f, xStart - horizontalMargin);
                }
                else if (xEnd + horizontalMargin > _scrollOffsetX + viewportW)
                {
                    float targetX = (xEnd - xStart) >= viewportW
                        ? Math.Max(0f, xStart - horizontalMargin)
                        : xEnd + horizontalMargin - viewportW;
                    ScrollOffsetX = targetX;
                }
            }
        }
    }

    private void OnScrollBarOffsetChanged(float offset)
    {
        if (_syncingScrollBar)
            return;

        _scrollOffsetY = MathHelper.Clamp(offset, 0f, ComputeMaxScrollOffsetY());
        InvalidateVisual();
    }

    private void OnHorizontalScrollBarOffsetChanged(float offset)
    {
        if (_syncingHorizontalScrollBar)
            return;

        _scrollOffsetX = _wordWrap ? 0f : MathHelper.Clamp(offset, 0f, ComputeMaxScrollOffsetX());
        InvalidateVisual();
    }

    private void CommitInteractiveEdit(string nextText, int newCaret)
    {
        int clamped = MathHelper.Clamp(newCaret, 0, MacInputHelpers.NormalizeLineEndings(nextText).Length);
        CommitInteractiveEdit(nextText, MacTextSelection.CaretAt(clamped));
    }

    private void CommitInteractiveEdit(string nextText, MacTextSelection nextSelection)
    {
        string normalized = MacInputHelpers.NormalizeLineEndings(nextText);
        if (string.Equals(_text, normalized, StringComparison.Ordinal))
        {
            Selection = nextSelection.Clamp(_text.Length);
            EnsureCaretVisible();
            return;
        }

        _undoStack.Push(_text);
        SetTextBuffer(normalized);
        _selection = nextSelection.Clamp(_text.Length);
        _caretIndex = _selection.Caret;
        _preferredCaretX = null;

        SyncScrollMetrics();
        EnsureCaretVisible();
        ResetCaretBlink();
        InvalidateVisual();
        TextChanged?.Invoke(_text);
    }

    private void UnindentSelectionOrCurrentLine()
    {
        if (_text.Length == 0)
            return;

        int selStart = _selection.Start;
        int selEnd = _selection.End;
        bool hasSelection = !_selection.IsEmpty;
        bool wasBackward = _selection.IsBackward;

        int firstLineStart = selStart > 0 ? _text.LastIndexOf('\n', selStart - 1) + 1 : 0;
        int effectiveEnd = (hasSelection && selEnd > selStart && _text[selEnd - 1] == '\n')
            ? selEnd - 1
            : selEnd;
        int lastLineEnd = effectiveEnd < _text.Length ? _text.IndexOf('\n', effectiveEnd) : -1;
        if (lastLineEnd < 0)
            lastLineEnd = _text.Length;

        var sb = new StringBuilder(_text.Length);
        if (firstLineStart > 0)
            sb.Append(_text, 0, firstLineStart);

        int newSelStart = selStart;
        int newSelEnd = selEnd;
        int totalRemoved = 0;

        int lineStart = firstLineStart;
        while (lineStart <= lastLineEnd)
        {
            int nextNewline = lineStart < _text.Length ? _text.IndexOf('\n', lineStart) : -1;
            int lineEnd = nextNewline >= 0 && nextNewline <= lastLineEnd ? nextNewline : lastLineEnd;

            int removeCount = 0;
            if (lineStart < lineEnd)
            {
                if (_text[lineStart] == '\t')
                {
                    removeCount = 1;
                }
                else
                {
                    while (lineStart + removeCount < lineEnd &&
                           removeCount < _tabSize &&
                           _text[lineStart + removeCount] == ' ')
                    {
                        removeCount++;
                    }
                }
            }

            if (removeCount > 0)
            {
                totalRemoved += removeCount;
                if (selStart > lineStart)
                    newSelStart -= Math.Min(removeCount, selStart - lineStart);
                if (selEnd > lineStart)
                    newSelEnd -= Math.Min(removeCount, selEnd - lineStart);
            }

            int keepStart = lineStart + removeCount;
            if (keepStart < lineEnd)
                sb.Append(_text, keepStart, lineEnd - keepStart);

            if (nextNewline < 0 || nextNewline >= lastLineEnd)
                break;

            sb.Append('\n');
            lineStart = nextNewline + 1;
        }

        if (lastLineEnd < _text.Length)
            sb.Append(_text, lastLineEnd, _text.Length - lastLineEnd);

        if (totalRemoved == 0)
            return;

        string nextText = sb.ToString();
        MacTextSelection nextSelection = hasSelection
            ? (wasBackward ? new MacTextSelection(newSelEnd, newSelStart) : new MacTextSelection(newSelStart, newSelEnd))
            : MacTextSelection.CaretAt(newSelStart);

        CommitInteractiveEdit(nextText, nextSelection);
    }

    // -------------------------------------------------------------------------
    // True '\t' Tab-Stop Expansion, Measurement, Wrapping & Hit-Testing
    // -------------------------------------------------------------------------

    private static string ExpandTabs(string line, int tabSize)
    {
        if (string.IsNullOrEmpty(line) || line.IndexOf('\t') < 0)
            return line;

        int stop = MathHelper.Clamp(tabSize, 1, 16);
        var sb = new StringBuilder(line.Length + stop * 2);
        int col = 0;
        int i = 0;
        int len = line.Length;

        while (i < len)
        {
            char c = line[i];
            if (c == '\t')
            {
                int spaces = stop - (col % stop);
                sb.Append(' ', spaces);
                col += spaces;
                i++;
            }
            else if (c >= 0x20 && c < 0x7F && (i + 1 >= len || line[i + 1] < 0x7F))
            {
                sb.Append(c);
                col++;
                i++;
            }
            else
            {
                int next = MacGraphemeCluster.GetNextClusterEnd(line, i);
                if (next <= i)
                    next = i + 1;
                sb.Append(line, i, next - i);
                col++;
                i = next;
            }
        }

        return sb.ToString();
    }

    private static int MapRawIndexToExpandedIndex(string rawLine, int rawIndex, int tabSize)
    {
        if (string.IsNullOrEmpty(rawLine) || rawIndex <= 0)
            return 0;

        int clamped = Math.Min(rawIndex, rawLine.Length);
        if (rawLine.IndexOf('\t') < 0)
            return clamped;

        int stop = MathHelper.Clamp(tabSize, 1, 16);
        int col = 0;
        int expandedPos = 0;
        int i = 0;

        while (i < clamped)
        {
            char c = rawLine[i];
            if (c == '\t')
            {
                int spaces = stop - (col % stop);
                col += spaces;
                expandedPos += spaces;
                i++;
            }
            else if (c >= 0x20 && c < 0x7F && (i + 1 >= rawLine.Length || rawLine[i + 1] < 0x7F))
            {
                col++;
                expandedPos++;
                i++;
            }
            else
            {
                int next = MacGraphemeCluster.GetNextClusterEnd(rawLine, i);
                if (next <= i)
                    next = i + 1;
                if (next <= clamped)
                {
                    col++;
                    expandedPos += next - i;
                    i = next;
                }
                else
                {
                    expandedPos += clamped - i;
                    break;
                }
            }
        }

        return expandedPos;
    }

    private static float MeasureLinePrefixWidth(
        IMacCanvas? canvas,
        string rawLine,
        int rawCharIndex,
        MacTextStyle style,
        int tabSize)
    {
        if (string.IsNullOrEmpty(rawLine) || rawCharIndex <= 0)
            return 0f;

        if (rawLine.IndexOf('\t') < 0)
        {
            return canvas != null
                ? MacInputHelpers.MeasurePrefixWidth(canvas, rawLine, rawCharIndex, style)
                : MacTextMetrics.MeasurePrefixWidth(rawLine, rawCharIndex, style);
        }

        string expanded = ExpandTabs(rawLine, tabSize);
        int expandedIdx = MapRawIndexToExpandedIndex(rawLine, rawCharIndex, tabSize);
        return canvas != null
            ? MacInputHelpers.MeasurePrefixWidth(canvas, expanded, expandedIdx, style)
            : MacTextMetrics.MeasurePrefixWidth(expanded, expandedIdx, style);
    }

    private static int HitTestCaretIndexWithTabs(string rawLine, float localX, MacTextStyle style, int tabSize)
    {
        if (string.IsNullOrEmpty(rawLine) || localX <= 0f)
            return 0;

        if (rawLine.IndexOf('\t') < 0)
            return MacTextMetrics.HitTestCaretIndex(rawLine, localX, style);

        int stop = MathHelper.Clamp(tabSize, 1, 16);
        string expanded = ExpandTabs(rawLine, stop);
        int expHit = MacTextMetrics.HitTestCaretIndex(expanded, localX, style);

        int col = 0;
        int expPos = 0;
        int rawIdx = 0;
        int len = rawLine.Length;

        while (rawIdx < len)
        {
            char c = rawLine[rawIdx];
            if (c == '\t')
            {
                int spaces = stop - (col % stop);
                int tabExpEnd = expPos + spaces;
                if (expHit <= expPos)
                    return rawIdx;

                if (expHit < tabExpEnd)
                {
                    float tabStartX = MacTextMetrics.MeasurePrefixWidth(expanded, expPos, style);
                    float tabEndX = MacTextMetrics.MeasurePrefixWidth(expanded, tabExpEnd, style);
                    return localX < (tabStartX + tabEndX) * 0.5f ? rawIdx : rawIdx + 1;
                }

                expPos = tabExpEnd;
                col += spaces;
                rawIdx++;
            }
            else if (c >= 0x20 && c < 0x7F && (rawIdx + 1 >= len || rawLine[rawIdx + 1] < 0x7F))
            {
                if (expHit <= expPos)
                    return rawIdx;

                expPos++;
                col++;
                rawIdx++;
            }
            else
            {
                int nextRaw = MacGraphemeCluster.GetNextClusterEnd(rawLine, rawIdx);
                if (nextRaw <= rawIdx)
                    nextRaw = rawIdx + 1;
                int clusterLen = nextRaw - rawIdx;
                int clusterExpEnd = expPos + clusterLen;

                if (expHit <= expPos)
                    return rawIdx;
                if (expHit < clusterExpEnd)
                {
                    float cStartX = MacTextMetrics.MeasurePrefixWidth(expanded, expPos, style);
                    float cEndX = MacTextMetrics.MeasurePrefixWidth(expanded, clusterExpEnd, style);
                    return localX < (cStartX + cEndX) * 0.5f ? rawIdx : nextRaw;
                }

                expPos = clusterExpEnd;
                col++;
                rawIdx = nextRaw;
            }
        }

        return len;
    }

    private static List<MacTextLineSpan> BuildVisualLinesWithTabs(
        string text,
        float maxWidth,
        MacTextStyle style,
        bool wordWrap,
        int tabSize)
    {
        var lines = new List<MacTextLineSpan>();
        if (string.IsNullOrEmpty(text))
        {
            lines.Add(new MacTextLineSpan(0, 0, 0, true));
            return lines;
        }

        bool canWrap = wordWrap && !float.IsInfinity(maxWidth) && !float.IsNaN(maxWidth) && maxWidth > 4f;
        int logicalIndex = 0;
        int paraStart = 0;

        while (paraStart <= text.Length)
        {
            int newlineIdx = paraStart < text.Length ? text.IndexOf('\n', paraStart) : -1;
            int paraEnd = newlineIdx >= 0 ? newlineIdx : text.Length;
            int paraLen = paraEnd - paraStart;

            if (paraLen == 0 || !canWrap)
            {
                lines.Add(new MacTextLineSpan(logicalIndex, paraStart, paraLen, true));
            }
            else
            {
                WrapParagraphWithTabs(text, paraStart, paraEnd, logicalIndex, maxWidth, style, tabSize, lines);
            }

            if (newlineIdx < 0)
                break;

            logicalIndex++;
            paraStart = newlineIdx + 1;
        }

        if (lines.Count == 0)
            lines.Add(new MacTextLineSpan(0, 0, 0, true));

        return lines;
    }

    private static void WrapParagraphWithTabs(
        string text,
        int paraStart,
        int paraEnd,
        int logicalIndex,
        float maxWidth,
        MacTextStyle style,
        int tabSize,
        List<MacTextLineSpan> output)
    {
        MacTextStyle singleLineStyle = style with
        {
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

        bool monotonicSpacing = style.LetterSpacing >= 0f;
        int cursor = paraStart;
        bool isFirst = true;

        while (cursor < paraEnd)
        {
            int remainingLen = paraEnd - cursor;
            if (MeasureTabExpandedSliceWidth(text, cursor, remainingLen, tabSize, singleLineStyle) <= maxWidth)
            {
                output.Add(new MacTextLineSpan(logicalIndex, cursor, remainingLen, isFirst));
                break;
            }

            int fitEnd = FindMaxFittingCodePointEndWithTabs(text, cursor, paraEnd, maxWidth, tabSize, singleLineStyle, monotonicSpacing);
            int lastBreak = FindLastBreakOpportunityWithTabs(text, cursor, fitEnd);
            int splitAt = lastBreak > cursor ? lastBreak : fitEnd;

            output.Add(new MacTextLineSpan(logicalIndex, cursor, splitAt - cursor, isFirst));
            cursor = splitAt;
            isFirst = false;
        }
    }

    private static float MeasureTabExpandedSliceWidth(
        string text,
        int start,
        int length,
        int tabSize,
        MacTextStyle singleLineStyle)
    {
        if (length <= 0)
            return 0f;

        string slice = (start == 0 && length == text.Length)
            ? text
            : text.Substring(start, length);
        string expanded = slice.IndexOf('\t') >= 0 ? ExpandTabs(slice, tabSize) : slice;
        return MacTextMetrics.MeasureSingleLineWidth(expanded, singleLineStyle);
    }

    private static int StepNextCodePointWithin(string text, int index, int limit)
    {
        if (index >= limit)
            return limit;

        int next = MacInputHelpers.StepNextCodePoint(text, index);
        return next <= limit ? next : limit;
    }

    private static int FindMaxFittingCodePointEndWithTabs(
        string text,
        int cursor,
        int paraEnd,
        float maxWidth,
        int tabSize,
        MacTextStyle singleLineStyle,
        bool allowBinarySearch)
    {
        int firstEnd = StepNextCodePointWithin(text, cursor, paraEnd);
        if (firstEnd >= paraEnd)
            return paraEnd;

        if (MeasureTabExpandedSliceWidth(text, cursor, firstEnd - cursor, tabSize, singleLineStyle) > maxWidth)
            return firstEnd;

        if (!allowBinarySearch)
        {
            int lastFit = firstEnd;
            int idx = firstEnd;
            while (idx < paraEnd)
            {
                int nextIdx = StepNextCodePointWithin(text, idx, paraEnd);
                float w = MeasureTabExpandedSliceWidth(text, cursor, nextIdx - cursor, tabSize, singleLineStyle);
                if (w > maxWidth)
                    break;
                lastFit = nextIdx;
                idx = nextIdx;
            }
            return lastFit;
        }

        int low = firstEnd;
        int high = paraEnd;
        int stepChars = 8;

        while (true)
        {
            int probe = low + stepChars;
            if (probe >= paraEnd)
            {
                high = paraEnd;
                break;
            }

            if (probe > cursor && char.IsHighSurrogate(text[probe - 1]) && char.IsLowSurrogate(text[probe]))
                probe++;

            if (probe >= paraEnd)
            {
                high = paraEnd;
                break;
            }

            float probeW = MeasureTabExpandedSliceWidth(text, cursor, probe - cursor, tabSize, singleLineStyle);
            if (probeW <= maxWidth)
            {
                low = probe;
                int remaining = paraEnd - low;
                stepChars = stepChars >= remaining / 2 ? remaining : stepChars * 2;
            }
            else
            {
                high = probe;
                break;
            }
        }

        while (true)
        {
            int nextLow = StepNextCodePointWithin(text, low, paraEnd);
            if (nextLow >= high)
                break;

            int mid = low + (high - low) / 2;
            if (mid > cursor && mid < paraEnd && char.IsHighSurrogate(text[mid - 1]) && char.IsLowSurrogate(text[mid]))
            {
                mid = mid + 1 < high ? mid + 1 : mid - 1;
            }

            if (mid <= low)
                mid = nextLow;
            if (mid >= high)
                break;

            float midW = MeasureTabExpandedSliceWidth(text, cursor, mid - cursor, tabSize, singleLineStyle);
            if (midW <= maxWidth)
                low = mid;
            else
                high = mid;
        }

        return low;
    }

    private static int FindLastBreakOpportunityWithTabs(string text, int cursor, int fitEnd)
    {
        int lastBreak = -1;
        int scan = cursor;

        while (scan < fitEnd)
        {
            int nextScan = StepNextCodePointWithin(text, scan, fitEnd);
            char ch = text[scan];

            if (ch == ' ' || ch == '\t' || ch == '-')
            {
                lastBreak = nextScan;
            }
            else if (ch >= 0x2E80 || (nextScan - scan) == 2)
            {
                lastBreak = nextScan;
            }
            else if (nextScan < fitEnd && (text[nextScan] >= 0x2E80 || char.IsHighSurrogate(text[nextScan])))
            {
                lastBreak = nextScan;
            }

            scan = nextScan;
        }

        return lastBreak;
    }

    // -------------------------------------------------------------------------
    // Find & Replace State, Navigation, Input Handling & Floating Bar Rendering
    // -------------------------------------------------------------------------

    private void ApplyInitialFindQuery(string? initialQuery)
    {
        if (initialQuery != null)
        {
            _findQuery = MacInputHelpers.NormalizeLineEndings(initialQuery);
            RebuildFindMatches();
            if (_activeFindMatchIndex >= 0)
                SelectActiveFindMatch(ensureVisible: true);
            return;
        }

        if (!_selection.IsEmpty)
        {
            string selected = SelectedText;
            if (selected.Length > 0 && selected.IndexOf('\n') < 0)
            {
                _findQuery = selected;
                RebuildFindMatches();
                int exactIdx = FindMatchIndexAtStart(_selection.Start);
                if (exactIdx >= 0)
                    _activeFindMatchIndex = exactIdx;
                return;
            }
        }

        RebuildFindMatches();
        if (_activeFindMatchIndex >= 0)
            SelectActiveFindMatch(ensureVisible: true);
    }

    private void EnsureFindMatchesCurrent()
    {
        if (_findMatchesTextVersion == _textVersion)
            return;

        RebuildFindMatches();
    }

    private void RebuildFindMatches()
    {
        _findMatches.Clear();
        _findMatchesTextVersion = _textVersion;

        if (string.IsNullOrEmpty(_text) || string.IsNullOrEmpty(_findQuery))
        {
            _activeFindMatchIndex = -1;
            return;
        }

        StringComparison comparison = _findMatchCase
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;

        int queryLen = _findQuery.Length;
        int cursor = 0;
        while (cursor <= _text.Length - queryLen)
        {
            int found = _text.IndexOf(_findQuery, cursor, comparison);
            if (found < 0)
                break;

            _findMatches.Add(new FindMatchSpan(found, queryLen));
            cursor = found + queryLen;
        }

        if (_findMatches.Count == 0)
        {
            _activeFindMatchIndex = -1;
            return;
        }

        _activeFindMatchIndex = FindNearestMatchIndexAtOrAfter(_selection.Start);
    }

    private int FindMatchIndexAtStart(int startIndex)
    {
        for (int i = 0; i < _findMatches.Count; i++)
        {
            if (_findMatches[i].Start == startIndex)
                return i;
        }
        return -1;
    }

    private int FindNearestMatchIndexAtOrAfter(int charIndex)
    {
        int count = _findMatches.Count;
        if (count == 0)
            return -1;

        int lo = 0;
        int hi = count;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_findMatches[mid].Start < charIndex)
                lo = mid + 1;
            else
                hi = mid;
        }

        return lo < count ? lo : 0;
    }

    private int FindNearestMatchIndexBefore(int charIndex)
    {
        int count = _findMatches.Count;
        if (count == 0)
            return -1;

        int lo = 0;
        int hi = count - 1;
        int candidate = -1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_findMatches[mid].Start < charIndex)
            {
                candidate = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return candidate >= 0 ? candidate : count - 1;
    }

    private int FindFirstMatchIndexEndingAfter(int charIndex)
    {
        int count = _findMatches.Count;
        int lo = 0;
        int hi = count;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_findMatches[mid].End <= charIndex)
                lo = mid + 1;
            else
                hi = mid;
        }
        return lo;
    }

    private int ResolveCurrentReplaceMatchIndex()
    {
        if (!_selection.IsEmpty)
        {
            for (int i = 0; i < _findMatches.Count; i++)
            {
                if (_findMatches[i].Start == _selection.Start && _findMatches[i].End == _selection.End)
                    return i;
            }
        }

        if (_activeFindMatchIndex >= 0 && _activeFindMatchIndex < _findMatches.Count)
            return _activeFindMatchIndex;

        return FindNearestMatchIndexAtOrAfter(_selection.Start);
    }

    private void SelectActiveFindMatch(bool ensureVisible)
    {
        if (_activeFindMatchIndex < 0 || _activeFindMatchIndex >= _findMatches.Count)
            return;

        FindMatchSpan match = _findMatches[_activeFindMatchIndex];
        int start = MathHelper.Clamp(match.Start, 0, _text.Length);
        int end = MathHelper.Clamp(match.End, start, _text.Length);
        _selection = new MacTextSelection(start, end);
        _caretIndex = end;
        _preferredCaretX = null;
        ResetCaretBlink();

        if (ensureVisible)
            EnsureRangeVisible(start, end);
    }

    private void InsertIntoActiveFindBarInput(string textToInsert)
    {
        if (_findBarFocus == FindBarFocusTarget.FindInput)
        {
            string current = _findInputAllSelected ? string.Empty : _findQuery;
            int caret = _findInputAllSelected ? 0 : MathHelper.Clamp(_findInputCaret, 0, current.Length);
            string next = current.Insert(caret, textToInsert);
            _findInputAllSelected = false;
            _findInputCaret = caret + textToInsert.Length;
            _findQuery = next;
            RebuildFindMatches();
            if (_activeFindMatchIndex >= 0)
                SelectActiveFindMatch(ensureVisible: true);
            ResetCaretBlink();
            InvalidateVisual();
        }
        else if (_findBarFocus == FindBarFocusTarget.ReplaceInput)
        {
            string current = _replaceInputAllSelected ? string.Empty : _replaceQuery;
            int caret = _replaceInputAllSelected ? 0 : MathHelper.Clamp(_replaceInputCaret, 0, current.Length);
            string next = current.Insert(caret, textToInsert);
            _replaceInputAllSelected = false;
            _replaceInputCaret = caret + textToInsert.Length;
            _replaceQuery = next;
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    private bool HandleFindBarKeyDown(MacKeyEventArgs e, bool primary, bool shift)
    {
        bool isFind = _findBarFocus == FindBarFocusTarget.FindInput;

        if (primary)
        {
            switch (e.Key)
            {
                case MacKey.A:
                    if (isFind)
                    {
                        _findInputAllSelected = _findQuery.Length > 0;
                        _findInputCaret = _findQuery.Length;
                    }
                    else
                    {
                        _replaceInputAllSelected = _replaceQuery.Length > 0;
                        _replaceInputCaret = _replaceQuery.Length;
                    }
                    ResetCaretBlink();
                    InvalidateVisual();
                    e.Handled = true;
                    return true;

                case MacKey.C:
                {
                    string q = isFind ? _findQuery : _replaceQuery;
                    if (q.Length > 0)
                        ResolveClipboard().SetText(q);
                    e.Handled = true;
                    return true;
                }

                case MacKey.X:
                {
                    string q = isFind ? _findQuery : _replaceQuery;
                    if (q.Length > 0)
                    {
                        ResolveClipboard().SetText(q);
                        SetActiveFindBarInputText(isFind, string.Empty, 0);
                    }
                    e.Handled = true;
                    return true;
                }

                case MacKey.V:
                {
                    string? raw = ResolveClipboard().GetText();
                    string sanitized = MacInputHelpers.SanitizeSingleLineText(raw);
                    if (sanitized.Length > 0)
                        InsertIntoActiveFindBarInput(sanitized);
                    e.Handled = true;
                    return true;
                }

                case MacKey.Z:
                    if (shift) Redo();
                    else Undo();
                    e.Handled = true;
                    return true;

                case MacKey.Y:
                    Redo();
                    e.Handled = true;
                    return true;

                case MacKey.Enter:
                    if (!isFind)
                    {
                        ReplaceAll();
                        e.Handled = true;
                        return true;
                    }
                    break;
            }
        }

        switch (e.Key)
        {
            case MacKey.Enter:
                if (isFind)
                {
                    if (shift) FindPrevious();
                    else FindNext();
                }
                else
                {
                    ReplaceCurrent();
                }
                e.Handled = true;
                return true;

            case MacKey.Tab:
                if (_isReplaceMode)
                {
                    _findBarFocus = isFind ? FindBarFocusTarget.ReplaceInput : FindBarFocusTarget.FindInput;
                    _findInputAllSelected = _findBarFocus == FindBarFocusTarget.FindInput && _findQuery.Length > 0;
                    _replaceInputAllSelected = _findBarFocus == FindBarFocusTarget.ReplaceInput && _replaceQuery.Length > 0;
                    _findInputCaret = _findQuery.Length;
                    _replaceInputCaret = _replaceQuery.Length;
                }
                else
                {
                    _findBarFocus = FindBarFocusTarget.Editor;
                    _findInputAllSelected = false;
                }
                ResetCaretBlink();
                InvalidateVisual();
                e.Handled = true;
                return true;

            case MacKey.Up:
                if (isFind)
                {
                    FindPrevious();
                    e.Handled = true;
                    return true;
                }
                break;

            case MacKey.Down:
                if (isFind)
                {
                    FindNext();
                    e.Handled = true;
                    return true;
                }
                break;

            case MacKey.Backspace:
            {
                string current = isFind ? _findQuery : _replaceQuery;
                bool allSel = isFind ? _findInputAllSelected : _replaceInputAllSelected;
                int caret = MathHelper.Clamp(isFind ? _findInputCaret : _replaceInputCaret, 0, current.Length);
                if (allSel)
                {
                    SetActiveFindBarInputText(isFind, string.Empty, 0);
                }
                else if (caret > 0 && current.Length > 0)
                {
                    int removeAt = MacGraphemeCluster.GetPreviousClusterStart(current, caret);
                    int removeEnd = Math.Min(current.Length, Math.Max(caret, MacGraphemeCluster.GetNextClusterEnd(current, removeAt)));
                    if (removeEnd > removeAt)
                        SetActiveFindBarInputText(isFind, current.Remove(removeAt, removeEnd - removeAt), removeAt);
                }
                e.Handled = true;
                return true;
            }

            case MacKey.Delete:
            {
                string current = isFind ? _findQuery : _replaceQuery;
                bool allSel = isFind ? _findInputAllSelected : _replaceInputAllSelected;
                int caret = MathHelper.Clamp(isFind ? _findInputCaret : _replaceInputCaret, 0, current.Length);
                if (allSel)
                {
                    SetActiveFindBarInputText(isFind, string.Empty, 0);
                }
                else if (caret < current.Length)
                {
                    int nextEnd = Math.Min(current.Length, MacGraphemeCluster.GetNextClusterEnd(current, caret));
                    if (nextEnd > caret)
                        SetActiveFindBarInputText(isFind, current.Remove(caret, nextEnd - caret), caret);
                }
                e.Handled = true;
                return true;
            }

            case MacKey.Left:
            {
                string current = isFind ? _findQuery : _replaceQuery;
                int caret = MathHelper.Clamp(isFind ? _findInputCaret : _replaceInputCaret, 0, current.Length);
                int nextCaret = (isFind ? _findInputAllSelected : _replaceInputAllSelected)
                    ? 0
                    : MacGraphemeCluster.GetPreviousClusterStart(current, caret);
                SetActiveFindBarCaret(isFind, nextCaret);
                e.Handled = true;
                return true;
            }

            case MacKey.Right:
            {
                string current = isFind ? _findQuery : _replaceQuery;
                int caret = MathHelper.Clamp(isFind ? _findInputCaret : _replaceInputCaret, 0, current.Length);
                int nextCaret = (isFind ? _findInputAllSelected : _replaceInputAllSelected)
                    ? current.Length
                    : MacGraphemeCluster.GetNextClusterEnd(current, caret);
                SetActiveFindBarCaret(isFind, nextCaret);
                e.Handled = true;
                return true;
            }

            case MacKey.Home:
                SetActiveFindBarCaret(isFind, 0);
                e.Handled = true;
                return true;

            case MacKey.End:
                SetActiveFindBarCaret(isFind, isFind ? _findQuery.Length : _replaceQuery.Length);
                e.Handled = true;
                return true;
        }

        e.Handled = true;
        return true;
    }

    private void SetActiveFindBarInputText(bool isFind, string nextText, int nextCaret)
    {
        if (isFind)
        {
            _findQuery = nextText;
            _findInputCaret = MathHelper.Clamp(nextCaret, 0, _findQuery.Length);
            _findInputAllSelected = false;
            RebuildFindMatches();
            if (_activeFindMatchIndex >= 0)
                SelectActiveFindMatch(ensureVisible: true);
        }
        else
        {
            _replaceQuery = nextText;
            _replaceInputCaret = MathHelper.Clamp(nextCaret, 0, _replaceQuery.Length);
            _replaceInputAllSelected = false;
        }

        ResetCaretBlink();
        InvalidateVisual();
    }

    private void SetActiveFindBarCaret(bool isFind, int nextCaret)
    {
        if (isFind)
        {
            _findInputCaret = MathHelper.Clamp(nextCaret, 0, _findQuery.Length);
            _findInputAllSelected = false;
        }
        else
        {
            _replaceInputCaret = MathHelper.Clamp(nextCaret, 0, _replaceQuery.Length);
            _replaceInputAllSelected = false;
        }

        ResetCaretBlink();
        InvalidateVisual();
    }

    private FindBarLayout ComputeFindBarLayout(MacRect editorRect)
    {
        if (editorRect.IsEmpty)
            return default;

        float rightInset = _scrollBar.CanScroll ? 14f : 8f;
        float topInset = 6f;
        float maxW = Math.Max(0f, editorRect.Width - rightInset - 8f);
        float barW = Math.Min(320f, maxW);

        const float padX = 6f;
        const float padY = 5f;
        const float rowH = 24f;
        const float rowGap = 5f;

        float desiredH = _isReplaceMode ? (padY * 2f + rowH * 2f + rowGap) : (padY * 2f + rowH);
        float barH = Math.Min(desiredH, Math.Max(0f, editorRect.Height - topInset * 2f));
        if (barW < 120f || barH < 24f)
            return default;

        MacRect barRect = new(editorRect.Right - rightInset - barW, editorRect.Top + topInset, barW, barH);
        float y1 = barRect.Y + padY;
        float btnY1 = y1 + 2f;
        float rx = barRect.Right - padX;

        MacRect closeRect = new(rx - 20f, btnY1, 20f, 20f);
        rx -= 22f;

        MacRect nextRect = new(rx - 20f, btnY1, 20f, 20f);
        rx -= 21f;

        MacRect prevRect = new(rx - 20f, btnY1, 20f, 20f);
        rx -= 23f;

        MacRect caseRect = new(rx - 24f, btnY1, 24f, 20f);
        rx -= 26f;

        MacRect countRect = MacRect.Empty;
        if (barW >= 220f)
        {
            countRect = new MacRect(rx - 38f, btnY1, 38f, 20f);
            rx -= 42f;
        }

        float findX = barRect.X + padX;
        float findW = Math.Max(24f, rx - findX - 4f);
        MacRect findInputRect = new(findX, y1, findW, rowH);

        MacRect replaceInputRect = MacRect.Empty;
        MacRect replaceBtnRect = MacRect.Empty;
        MacRect replaceAllBtnRect = MacRect.Empty;

        if (_isReplaceMode && barH >= padY * 2f + rowH * 2f + rowGap - 1f)
        {
            float y2 = y1 + rowH + rowGap;
            float btnY2 = y2 + 1f;
            float rx2 = barRect.Right - padX;

            replaceAllBtnRect = new MacRect(rx2 - 32f, btnY2, 32f, 22f);
            rx2 -= 36f;

            replaceBtnRect = new MacRect(rx2 - 56f, btnY2, 56f, 22f);
            rx2 -= 60f;

            float repW = Math.Max(24f, rx2 - findX - 4f);
            replaceInputRect = new MacRect(findX, y2, repW, rowH);
        }

        return new FindBarLayout(
            barRect,
            findInputRect,
            countRect,
            caseRect,
            prevRect,
            nextRect,
            closeRect,
            replaceInputRect,
            replaceBtnRect,
            replaceAllBtnRect);
    }

    private static FindBarPart HitTestFindBarPart(FindBarLayout layout, MacPoint point)
    {
        if (layout.IsEmpty || !layout.BarRect.Contains(point))
            return FindBarPart.None;

        if (layout.CloseButtonRect.Contains(point)) return FindBarPart.CloseButton;
        if (layout.NextButtonRect.Contains(point)) return FindBarPart.NextButton;
        if (layout.PrevButtonRect.Contains(point)) return FindBarPart.PrevButton;
        if (layout.MatchCaseButtonRect.Contains(point)) return FindBarPart.MatchCaseButton;
        if (layout.FindInputRect.Contains(point)) return FindBarPart.FindInput;

        if (!layout.ReplaceAllButtonRect.IsEmpty && layout.ReplaceAllButtonRect.Contains(point))
            return FindBarPart.ReplaceAllButton;
        if (!layout.ReplaceButtonRect.IsEmpty && layout.ReplaceButtonRect.Contains(point))
            return FindBarPart.ReplaceButton;
        if (!layout.ReplaceInputRect.IsEmpty && layout.ReplaceInputRect.Contains(point))
            return FindBarPart.ReplaceInput;

        return FindBarPart.None;
    }

    private void HandleFindBarPointerPressed(FindBarLayout layout, MacPoint point)
    {
        FindBarPart part = HitTestFindBarPart(layout, point);
        switch (part)
        {
            case FindBarPart.FindInput:
                _findBarFocus = FindBarFocusTarget.FindInput;
                _findInputCaret = _findQuery.Length;
                _findInputAllSelected = false;
                _replaceInputAllSelected = false;
                ResetCaretBlink();
                InvalidateVisual();
                break;

            case FindBarPart.ReplaceInput:
                _findBarFocus = FindBarFocusTarget.ReplaceInput;
                _replaceInputCaret = _replaceQuery.Length;
                _findInputAllSelected = false;
                _replaceInputAllSelected = false;
                ResetCaretBlink();
                InvalidateVisual();
                break;

            case FindBarPart.MatchCaseButton:
                FindMatchCase = !FindMatchCase;
                break;

            case FindBarPart.PrevButton:
                FindPrevious();
                break;

            case FindBarPart.NextButton:
                FindNext();
                break;

            case FindBarPart.CloseButton:
                CloseFindReplace();
                break;

            case FindBarPart.ReplaceButton:
                ReplaceCurrent();
                break;

            case FindBarPart.ReplaceAllButton:
                ReplaceAll();
                break;
        }
    }

    private MacTextStyle BuildFindBarInputStyle(MacTheme theme, MacColor color) =>
        theme.Typography.GetStyle(MacTypographyRole.Caption1, ApplyElementOpacity(color), MacTextAlignment.Start) with
        {
            FontSize = 11.5f,
            VerticalAlignment = MacVerticalAlignment.Center,
            WordWrap = false,
            Trimming = MacTextTrimming.None
        };

    private void DrawFindReplaceBar(IMacCanvas canvas, MacRect editorRect, MacTheme theme)
    {
        FindBarLayout layout = ComputeFindBarLayout(editorRect);
        if (layout.IsEmpty)
            return;

        EnsureFindMatchesCurrent();

        float barRadius = theme.IsLiquidGlass ? 9f : 7f;
        MacCornerRadius barCorner = new(barRadius);

        canvas.DrawShadow(layout.BarRect, barCorner, theme.PopupShadow, squircle: true);

        if (theme.IsLiquidGlass)
            canvas.DrawBackdropBlur(layout.BarRect, barCorner, theme.OverlayGlass, squircle: true);

        MacColor barFill = theme.IsLiquidGlass
            ? (theme.IsDark ? MacColor.FromRgba(38, 38, 42, 0.88) : MacColor.FromRgba(252, 252, 255, 0.92))
            : (theme.IsDark ? MacColor.FromRgb(42, 42, 46) : MacColor.FromRgb(248, 248, 250));

        canvas.DrawRoundRect(
            layout.BarRect,
            barCorner,
            new MacSolidBrush(ApplyElementOpacity(barFill)),
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.9f,
            squircle: true);

        // Row 1: Find input well
        DrawFindBarInputWell(
            canvas,
            layout.FindInputRect,
            _findQuery,
            placeholder: "Find",
            isFocused: IsFocused && _findBarFocus == FindBarFocusTarget.FindInput,
            caretIndex: _findInputCaret,
            allSelected: _findInputAllSelected,
            theme: theme);

        // Match counter ("1/3" or "0/0")
        if (!layout.CountRect.IsEmpty && _findQuery.Length > 0)
        {
            string countLabel = _findMatches.Count > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0}/{1}", _activeFindMatchIndex + 1, _findMatches.Count)
                : "0/0";
            MacColor countColor = _findMatches.Count > 0
                ? theme.SecondaryLabelColor
                : MacInputHelpers.ResolveValidationErrorColor(theme);
            MacTextStyle countStyle = theme.Typography.GetStyle(
                MacTypographyRole.Caption2,
                ApplyElementOpacity(countColor),
                MacTextAlignment.End) with
            {
                FontSize = 10.5f,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.None
            };
            canvas.DrawText(countLabel, layout.CountRect, countStyle);
        }

        // Case-sensitivity toggle button ("Aa")
        DrawFindBarToggleButton(
            canvas,
            layout.MatchCaseButtonRect,
            "Aa",
            isActive: _findMatchCase,
            isHovered: _hoveredFindBarPart == FindBarPart.MatchCaseButton,
            theme: theme);

        // Previous / Next / Close icon buttons
        DrawFindBarIconButton(
            canvas,
            layout.PrevButtonRect,
            isHovered: _hoveredFindBarPart == FindBarPart.PrevButton,
            isEnabled: _findMatches.Count > 0,
            theme: theme,
            drawGlyph: (c, rect, col) => DrawFindBarChevron(c, rect, col, pointingUp: true));

        DrawFindBarIconButton(
            canvas,
            layout.NextButtonRect,
            isHovered: _hoveredFindBarPart == FindBarPart.NextButton,
            isEnabled: _findMatches.Count > 0,
            theme: theme,
            drawGlyph: (c, rect, col) => DrawFindBarChevron(c, rect, col, pointingUp: false));

        DrawFindBarIconButton(
            canvas,
            layout.CloseButtonRect,
            isHovered: _hoveredFindBarPart == FindBarPart.CloseButton,
            isEnabled: true,
            theme: theme,
            drawGlyph: DrawFindBarCloseGlyph);

        // Row 2: Replace input + Replace / All buttons
        if (!layout.ReplaceInputRect.IsEmpty)
        {
            DrawFindBarInputWell(
                canvas,
                layout.ReplaceInputRect,
                _replaceQuery,
                placeholder: "Replace",
                isFocused: IsFocused && _findBarFocus == FindBarFocusTarget.ReplaceInput,
                caretIndex: _replaceInputCaret,
                allSelected: _replaceInputAllSelected,
                theme: theme);

            bool canReplace = IsEnabled && !_isReadOnly && _findMatches.Count > 0;
            DrawFindBarActionButton(
                canvas,
                layout.ReplaceButtonRect,
                "Replace",
                isHovered: _hoveredFindBarPart == FindBarPart.ReplaceButton,
                isEnabled: canReplace,
                theme: theme);

            DrawFindBarActionButton(
                canvas,
                layout.ReplaceAllButtonRect,
                "All",
                isHovered: _hoveredFindBarPart == FindBarPart.ReplaceAllButton,
                isEnabled: canReplace,
                theme: theme);
        }
    }

    private void DrawFindBarInputWell(
        IMacCanvas canvas,
        MacRect rect,
        string value,
        string placeholder,
        bool isFocused,
        int caretIndex,
        bool allSelected,
        MacTheme theme)
    {
        MacCornerRadius corner = new(5f);
        MacColor stroke = isFocused ? theme.AccentColor.WithOpacity(0.88) : theme.BorderMid;
        canvas.DrawRoundRect(
            rect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(theme.InputBackground)),
            stroke: ApplyElementOpacity(stroke),
            strokeWidth: isFocused ? 1.15f : 0.8f,
            squircle: false);

        MacRect innerRect = new(rect.X + 6f, rect.Y, Math.Max(0f, rect.Width - 12f), rect.Height);
        if (innerRect.IsEmpty)
            return;

        canvas.Save();
        try
        {
            canvas.ClipRect(innerRect);

            MacTextStyle textStyle = BuildFindBarInputStyle(theme, value.Length > 0 ? theme.LabelColor : theme.TertiaryLabelColor);
            if (value.Length == 0)
            {
                canvas.DrawText(placeholder, innerRect, textStyle);
                if (isFocused && _caretVisible && IsEnabled)
                {
                    float ch = Math.Max(10f, rect.Height - 8f);
                    float cy = rect.Y + (rect.Height - ch) * 0.5f;
                    canvas.DrawLine(
                        new MacPoint(innerRect.X + 0.5f, cy),
                        new MacPoint(innerRect.X + 0.5f, cy + ch),
                        ApplyElementOpacity(theme.AccentColor),
                        1.4f,
                        roundCap: true);
                }
            }
            else
            {
                int clampedCaret = MathHelper.Clamp(caretIndex, 0, value.Length);
                float caretOffset = MacInputHelpers.MeasurePrefixWidth(canvas, value, clampedCaret, textStyle);
                float scrollShift = caretOffset > innerRect.Width - 2f ? caretOffset - (innerRect.Width - 2f) : 0f;

                if (allSelected && isFocused)
                {
                    float fullW = MacInputHelpers.MeasureLineWidth(canvas, value, textStyle);
                    MacRect selRect = new(
                        innerRect.X - scrollShift,
                        rect.Y + 3f,
                        Math.Min(fullW, innerRect.Width + scrollShift),
                        Math.Max(4f, rect.Height - 6f));
                    canvas.DrawRoundRect(
                        selRect,
                        new MacCornerRadius(2.5f),
                        new MacSolidBrush(ApplyElementOpacity(MacInputHelpers.ResolveSelectionHighlightColor(theme, isFocused: true))),
                        squircle: false);
                }

                float drawW = Math.Max(innerRect.Width + scrollShift, MacInputHelpers.MeasureLineWidth(canvas, value, textStyle) + 8f);
                canvas.DrawText(value, new MacRect(innerRect.X - scrollShift, innerRect.Y, drawW, innerRect.Height), textStyle);

                if (isFocused && _caretVisible && IsEnabled && !allSelected)
                {
                    float cx = innerRect.X + caretOffset - scrollShift;
                    float ch = Math.Max(10f, rect.Height - 8f);
                    float cy = rect.Y + (rect.Height - ch) * 0.5f;
                    canvas.DrawLine(
                        new MacPoint(cx, cy),
                        new MacPoint(cx, cy + ch),
                        ApplyElementOpacity(theme.AccentColor),
                        1.4f,
                        roundCap: true);
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void DrawFindBarToggleButton(
        IMacCanvas canvas,
        MacRect rect,
        string label,
        bool isActive,
        bool isHovered,
        MacTheme theme)
    {
        MacColor? fill = isActive
            ? theme.AccentColor
            : isHovered
                ? theme.ControlHoverBackground
                : (MacColor?)null;

        if (fill.HasValue)
        {
            canvas.DrawRoundRect(
                rect,
                new MacCornerRadius(4.5f),
                new MacSolidBrush(ApplyElementOpacity(fill.Value)),
                squircle: false);
        }

        MacColor fg = isActive ? theme.AccentForegroundColor : theme.SecondaryLabelColor;
        MacTextStyle style = theme.Typography.GetStyle(
            MacTypographyRole.Caption2,
            ApplyElementOpacity(fg),
            MacTextAlignment.Center) with
        {
            FontSize = 10.5f,
            Weight = isActive ? MacFontWeight.SemiBold : MacFontWeight.Medium,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };
        canvas.DrawText(label, rect, style);
    }

    private void DrawFindBarIconButton(
        IMacCanvas canvas,
        MacRect rect,
        bool isHovered,
        bool isEnabled,
        MacTheme theme,
        Action<IMacCanvas, MacRect, MacColor> drawGlyph)
    {
        if (isHovered && isEnabled)
        {
            canvas.DrawRoundRect(
                rect,
                new MacCornerRadius(4.5f),
                new MacSolidBrush(ApplyElementOpacity(theme.ControlHoverBackground)),
                squircle: false);
        }

        MacColor fg = isEnabled ? theme.SecondaryLabelColor : theme.TertiaryLabelColor;
        drawGlyph(canvas, rect, ApplyElementOpacity(fg));
    }

    private void DrawFindBarActionButton(
        IMacCanvas canvas,
        MacRect rect,
        string label,
        bool isHovered,
        bool isEnabled,
        MacTheme theme)
    {
        MacColor fill = isHovered && isEnabled
            ? theme.ControlHoverBackground
            : theme.ControlBackground;

        canvas.DrawRoundRect(
            rect,
            new MacCornerRadius(5f),
            new MacSolidBrush(ApplyElementOpacity(fill)),
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.75f,
            squircle: false);

        MacColor fg = isEnabled ? theme.LabelColor : theme.TertiaryLabelColor;
        MacTextStyle style = theme.Typography.GetStyle(
            MacTypographyRole.Caption2,
            ApplyElementOpacity(fg),
            MacTextAlignment.Center) with
        {
            FontSize = 10.5f,
            Weight = MacFontWeight.Medium,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };
        canvas.DrawText(label, rect, style);
    }

    private static void DrawFindBarChevron(IMacCanvas canvas, MacRect rect, MacColor color, bool pointingUp)
    {
        float cx = rect.X + rect.Width * 0.5f;
        float cy = rect.Y + rect.Height * 0.5f;
        float dx = 3.5f;
        float dy = 2f;

        var path = new MacVectorPath();
        if (pointingUp)
        {
            path.MoveTo(cx - dx, cy + dy);
            path.LineTo(cx, cy - dy);
            path.LineTo(cx + dx, cy + dy);
        }
        else
        {
            path.MoveTo(cx - dx, cy - dy);
            path.LineTo(cx, cy + dy);
            path.LineTo(cx + dx, cy - dy);
        }

        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: 1.4f, roundCap: true);
    }

    private static void DrawFindBarCloseGlyph(IMacCanvas canvas, MacRect rect, MacColor color)
    {
        float cx = rect.X + rect.Width * 0.5f;
        float cy = rect.Y + rect.Height * 0.5f;
        const float r = 3.2f;
        canvas.DrawLine(new MacPoint(cx - r, cy - r), new MacPoint(cx + r, cy + r), color, 1.35f, roundCap: true);
        canvas.DrawLine(new MacPoint(cx + r, cy - r), new MacPoint(cx - r, cy + r), color, 1.35f, roundCap: true);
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
