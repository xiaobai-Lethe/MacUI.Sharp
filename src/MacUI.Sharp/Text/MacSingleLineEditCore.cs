using System;
using System.Collections.Generic;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Text;

/// <summary>
/// Shared, UI-independent single-line text editing engine providing Unicode extended grapheme-cluster-atomic
/// caret navigation and deletion (<see cref="MacGraphemeCluster"/>), directional selection
/// (<see cref="MacTextSelection"/>), bounded undo/redo history (<see cref="MacUndoRedoStack{T}"/>),
/// word-boundary navigation, cross-platform clipboard shortcuts, <see cref="MaxLength"/> enforcement,
/// and live CJK IME pre-edit composition with clause attributes.
/// </summary>
public sealed class MacSingleLineEditCore
{
    private const int DefaultUndoCapacity = 100;
    private const int WordClassWhitespace = 0;
    private const int WordClassWord = 1;
    private const int WordClassSymbol = 2;

    private readonly record struct EditSnapshot(string Text, MacTextSelection Selection);

    private readonly MacUndoRedoStack<EditSnapshot> _undoStack;

    private string _text = string.Empty;
    private MacTextSelection _selection = MacTextSelection.Empty;
    private int _maxLength;
    private bool _isReadOnly;

    private string _imePreeditText = string.Empty;
    private int _imePreeditCursorIndex;
    private IReadOnlyList<MacImeClauseSpan> _imeClauses = Array.Empty<MacImeClauseSpan>();

    /// <summary>
    /// Initializes a new <see cref="MacSingleLineEditCore"/> with the default undo history capacity (100).
    /// </summary>
    public MacSingleLineEditCore()
        : this(DefaultUndoCapacity)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="MacSingleLineEditCore"/> with the specified undo/redo history capacity.
    /// </summary>
    /// <param name="undoCapacity">Maximum number of undo snapshots retained (must be at least 1).</param>
    public MacSingleLineEditCore(int undoCapacity)
    {
        _undoStack = new MacUndoRedoStack<EditSnapshot>(undoCapacity);
    }

    /// <summary>
    /// Raised whenever committed <see cref="Text"/> changes (both interactive edits and programmatic updates).
    /// </summary>
    public event Action<string>? TextChanged;

    /// <summary>
    /// Raised whenever any observable editing state changes (text, caret, selection, IME pre-edit,
    /// <see cref="IsReadOnly"/>, or <see cref="MaxLength"/>).
    /// </summary>
    public event Action? StateChanged;

    /// <summary>
    /// Current committed single-line text buffer (excluding any uncommitted IME pre-edit string).
    /// Setting this property delegates to <see cref="SetTextProgrammatic(string, bool)"/> with
    /// <c>resetUndo: false</c>.
    /// </summary>
    public string Text
    {
        get => _text;
        set => SetTextProgrammatic(value, resetUndo: false);
    }

    /// <summary>
    /// Active UTF-16 caret offset inside <see cref="Text"/>. Setting this property clamps the value
    /// to <c>[0, Text.Length]</c> and collapses any active selection to the new caret position.
    /// </summary>
    public int CaretIndex
    {
        get => _selection.Caret;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, _text.Length);
            SetSelectionInternal(MacTextSelection.CaretAt(clamped));
        }
    }

    /// <summary>
    /// UTF-16 anchor offset of the current selection inside <see cref="Text"/>.
    /// </summary>
    public int SelectionAnchor
    {
        get => _selection.Anchor;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, _text.Length);
            SetSelectionInternal(new MacTextSelection(clamped, _selection.Caret));
        }
    }

    /// <summary>
    /// Current directional selection snapshot (<see cref="SelectionAnchor"/> and <see cref="CaretIndex"/>).
    /// </summary>
    public MacTextSelection Selection
    {
        get => _selection;
        set => SetSelectionInternal(value.Clamp(_text.Length));
    }

    /// <summary>
    /// Returns <see langword="true"/> when one or more UTF-16 code units are currently selected.
    /// </summary>
    public bool HasSelection => !_selection.IsEmpty;

    /// <summary>
    /// Inclusive start UTF-16 index of the current selection (equal to <see cref="CaretIndex"/> when collapsed).
    /// </summary>
    public int SelectionStart => _selection.Start;

    /// <summary>
    /// Number of selected UTF-16 code units (<c>0</c> when collapsed).
    /// </summary>
    public int SelectionLength => _selection.Length;

    /// <summary>
    /// Substring of <see cref="Text"/> currently covered by the selection, or <see cref="string.Empty"/> when collapsed.
    /// </summary>
    public string SelectedText => _selection.GetSelectedText(_text);

    /// <summary>
    /// Maximum permitted UTF-16 length of <see cref="Text"/>. <c>0</c> indicates unlimited length.
    /// Reducing <see cref="MaxLength"/> below <see cref="Text"/> length truncates <see cref="Text"/>
    /// at a valid grapheme cluster boundary.
    /// </summary>
    public int MaxLength
    {
        get => _maxLength;
        set
        {
            int next = Math.Max(0, value);
            if (_maxLength == next)
                return;

            _maxLength = next;
            if (_maxLength > 0 && _text.Length > _maxLength)
            {
                ClearImeCompositionCore();
                string truncated = TruncateToMaxLength(_text, _maxLength);
                _text = truncated;
                _selection = _selection.Clamp(_text.Length);
                RaiseTextAndStateChanged();
            }
            else
            {
                RaiseStateChanged();
            }
        }
    }

    /// <summary>
    /// When <see langword="true"/>, blocks interactive text insertion, deletion, cut, paste, undo/redo,
    /// and IME composition while permitting caret navigation, selection, copy, and programmatic updates.
    /// </summary>
    public bool IsReadOnly
    {
        get => _isReadOnly;
        set
        {
            if (_isReadOnly == value)
                return;

            _isReadOnly = value;
            if (_isReadOnly)
                ClearImeCompositionCore();

            RaiseStateChanged();
        }
    }

    /// <summary>
    /// Current uncommitted IME pre-edit composition string, or <see cref="string.Empty"/> when not composing.
    /// </summary>
    public string ImePreeditText => _imePreeditText;

    /// <summary>
    /// Caret offset inside <see cref="ImePreeditText"/> while an IME composition session is active.
    /// </summary>
    public int ImePreeditCursorIndex => _imePreeditCursorIndex;

    /// <summary>
    /// Per-clause conversion attributes covering <see cref="ImePreeditText"/> for underlined/highlighted IME rendering.
    /// </summary>
    public IReadOnlyList<MacImeClauseSpan> ImeClauses => _imeClauses;

    /// <summary>
    /// Returns <see langword="true"/> while an active non-empty IME pre-edit string is being composed.
    /// </summary>
    public bool IsComposingIme => _imePreeditText.Length > 0;

    /// <summary>
    /// Returns <see langword="true"/> when at least one prior edit state can be undone.
    /// </summary>
    public bool CanUndo => _undoStack.CanUndo;

    /// <summary>
    /// Returns <see langword="true"/> when at least one undone edit state can be redone.
    /// </summary>
    public bool CanRedo => _undoStack.CanRedo;

    /// <summary>
    /// Replaces <see cref="Text"/> programmatically without pushing an undo entry, sanitizing line breaks
    /// and control characters, enforcing <see cref="MaxLength"/>, and clearing any active IME pre-edit.
    /// </summary>
    /// <param name="text">Replacement text value (treated as empty when <see langword="null"/>).</param>
    /// <param name="resetUndo">When <see langword="true"/>, clears the undo and redo history stacks.</param>
    public void SetTextProgrammatic(string? text, bool resetUndo = false)
    {
        string next = SanitizeSingleLine(text);
        if (_maxLength > 0 && next.Length > _maxLength)
            next = TruncateToMaxLength(next, _maxLength);

        bool hadIme = ClearImeCompositionCore();
        bool clearedUndoHistory = false;
        if (resetUndo)
        {
            clearedUndoHistory = _undoStack.CanUndo || _undoStack.CanRedo;
            _undoStack.Clear();
        }

        if (string.Equals(_text, next, StringComparison.Ordinal))
        {
            MacTextSelection clamped = _selection.Clamp(_text.Length);
            bool selectionChanged = _selection != clamped;
            _selection = clamped;
            if (hadIme || clearedUndoHistory || selectionChanged)
                RaiseStateChanged();
            return;
        }

        _text = next;
        _selection = MacTextSelection.CaretAt(_text.Length);
        RaiseTextAndStateChanged();
    }

    /// <summary>
    /// Inserts <paramref name="input"/> at the current caret or replaces the active selection.
    /// Strips <c>\r</c>, <c>\n</c>, line separators, and control characters to maintain single-line text,
    /// enforces <see cref="MaxLength"/> on grapheme-cluster boundaries, and records an undo snapshot.
    /// </summary>
    /// <param name="input">Text to sanitize and insert.</param>
    /// <returns><see langword="true"/> when the text buffer was modified; otherwise <see langword="false"/>.</returns>
    public bool InsertText(string? input)
    {
        if (_isReadOnly)
            return false;

        bool hadIme = ClearImeCompositionCore();
        string sanitized = SanitizeSingleLine(input);
        if (sanitized.Length == 0)
        {
            if (hadIme)
                RaiseStateChanged();
            return false;
        }

        return InsertSanitizedCore(sanitized, hadIme);
    }

    /// <summary>
    /// Processes single-line editing, navigation, selection, clipboard, and undo/redo keyboard shortcuts.
    /// All single-step and word-level operations respect Unicode extended grapheme clusters via
    /// <see cref="MacGraphemeCluster"/>.
    /// </summary>
    /// <param name="e">Key-down event payload.</param>
    /// <param name="clipboard">Optional clipboard used for <c>Ctrl+C</c>, <c>Ctrl+X</c>, and <c>Ctrl+V</c>.</param>
    /// <returns><see langword="true"/> when the key event was handled by this editing core.</returns>
    public bool HandleKeyDown(MacKeyEventArgs e, IMacClipboard? clipboard = null)
    {
        if (e == null)
            return false;

        if (IsComposingIme)
        {
            e.Handled = true;
            return true;
        }

        bool ctrlOrMeta = (e.Modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) != 0;
        bool alt = (e.Modifiers & MacKeyModifiers.Alt) != 0;
        bool shift = (e.Modifiers & MacKeyModifiers.Shift) != 0;
        bool primaryShortcut = ctrlOrMeta && !alt;
        bool wordModifier = ctrlOrMeta || alt;

        if (primaryShortcut)
        {
            switch (e.Key)
            {
                case MacKey.A when !shift:
                    SelectAll();
                    e.Handled = true;
                    return true;

                case MacKey.C when !shift:
                    Copy(clipboard);
                    e.Handled = true;
                    return true;

                case MacKey.X when !shift:
                    Cut(clipboard);
                    e.Handled = true;
                    return true;

                case MacKey.V when !shift:
                    Paste(clipboard);
                    e.Handled = true;
                    return true;

                case MacKey.Z:
                    if (shift)
                        Redo();
                    else
                        Undo();
                    e.Handled = true;
                    return true;

                case MacKey.Y when !shift:
                    Redo();
                    e.Handled = true;
                    return true;
            }
        }

        switch (e.Key)
        {
            case MacKey.Left:
                MoveCaretLeft(shift, wordModifier);
                e.Handled = true;
                return true;

            case MacKey.Right:
                MoveCaretRight(shift, wordModifier);
                e.Handled = true;
                return true;

            case MacKey.Home:
                if (shift)
                    SetSelectionInternal(_selection.ExtendTo(0));
                else
                    SetSelectionInternal(MacTextSelection.CaretAt(0));
                e.Handled = true;
                return true;

            case MacKey.End:
                if (shift)
                    SetSelectionInternal(_selection.ExtendTo(_text.Length));
                else
                    SetSelectionInternal(MacTextSelection.CaretAt(_text.Length));
                e.Handled = true;
                return true;

            case MacKey.Backspace:
                if (!_isReadOnly)
                    DeleteBackward(wordModifier);
                e.Handled = true;
                return true;

            case MacKey.Delete:
                if (!_isReadOnly)
                    DeleteForward(wordModifier);
                e.Handled = true;
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// Handles committed printable text input, clearing any active IME pre-edit string and inserting
    /// sanitized single-line characters at the caret/selection.
    /// </summary>
    /// <param name="e">Text input event payload.</param>
    /// <returns><see langword="true"/> when printable text input was accepted and consumed.</returns>
    public bool HandleTextInput(MacTextInputEventArgs e)
    {
        if (e == null || _isReadOnly || string.IsNullOrEmpty(e.Text))
            return false;

        bool hadIme = ClearImeCompositionCore();
        string sanitized = SanitizeSingleLine(e.Text);
        if (sanitized.Length == 0)
        {
            if (hadIme)
                RaiseStateChanged();
            return false;
        }

        InsertSanitizedCore(sanitized, hadIme);
        e.Handled = true;
        return true;
    }

    /// <summary>
    /// Handles native IME composition updates, tracking live pre-edit text, cursor offset, and clause spans
    /// while active, committing sanitized text into <see cref="Text"/> on <see cref="MacImeCompositionEventArgs.IsCommitted"/>,
    /// and clearing pre-edit state when composition ends or is cancelled.
    /// </summary>
    /// <param name="e">IME composition event payload.</param>
    /// <returns><see langword="true"/> when the composition event was handled.</returns>
    public bool HandleImeComposition(MacImeCompositionEventArgs e)
    {
        if (e == null || _isReadOnly)
            return false;

        if (e.IsCommitted)
        {
            bool hadIme = ClearImeCompositionCore();
            string committed = SanitizeSingleLine(e.CompositionText);
            if (committed.Length > 0)
            {
                InsertSanitizedCore(committed, hadIme);
            }
            else if (hadIme)
            {
                RaiseStateChanged();
            }

            e.Handled = true;
            return true;
        }

        if (e.IsActive)
        {
            string preedit = SanitizeSingleLine(e.CompositionText);
            if (preedit.Length == 0)
            {
                if (ClearImeCompositionCore())
                    RaiseStateChanged();

                e.Handled = true;
                return true;
            }

            int nextCursor = MathHelper.Clamp(e.CursorIndex, 0, preedit.Length);
            IReadOnlyList<MacImeClauseSpan> nextClauses = NormalizeClauses(e.Clauses, preedit.Length);

            bool changed = !string.Equals(_imePreeditText, preedit, StringComparison.Ordinal) ||
                           _imePreeditCursorIndex != nextCursor ||
                           !AreClausesEqual(_imeClauses, nextClauses);

            _imePreeditText = preedit;
            _imePreeditCursorIndex = nextCursor;
            _imeClauses = nextClauses;

            if (changed)
                RaiseStateChanged();

            e.Handled = true;
            return true;
        }

        if (ClearImeCompositionCore())
            RaiseStateChanged();

        e.Handled = true;
        return true;
    }

    /// <summary>
    /// Clears any active IME pre-edit string, cursor index, and clause spans without committing them.
    /// </summary>
    public void ClearImeComposition()
    {
        if (ClearImeCompositionCore())
            RaiseStateChanged();
    }

    /// <summary>
    /// Returns the visual display string with any active IME pre-edit spliced at the current caret or
    /// replacing the active selection, along with the UTF-16 span of the spliced pre-edit segment.
    /// </summary>
    /// <param name="preeditStart">Start UTF-16 index of the pre-edit slice inside the returned string (<c>0</c> when inactive).</param>
    /// <param name="preeditLength">UTF-16 length of the pre-edit slice (<c>0</c> when inactive).</param>
    /// <returns>Display string suitable for rendering and measurement.</returns>
    public string GetDisplayTextWithPreedit(out int preeditStart, out int preeditLength) =>
        GetDisplayTextWithPreedit(out preeditStart, out preeditLength, out _);

    /// <summary>
    /// Returns the visual display string with any active IME pre-edit spliced at the current caret or
    /// replacing the active selection, outputting both the pre-edit span and the visual caret index.
    /// </summary>
    /// <param name="preeditStart">Start UTF-16 index of the pre-edit slice inside the returned string (<c>0</c> when inactive).</param>
    /// <param name="preeditLength">UTF-16 length of the pre-edit slice (<c>0</c> when inactive).</param>
    /// <param name="visualCaretIndex">Visual UTF-16 caret offset inside the returned string.</param>
    /// <returns>Display string suitable for rendering and measurement.</returns>
    public string GetDisplayTextWithPreedit(out int preeditStart, out int preeditLength, out int visualCaretIndex)
    {
        if (_imePreeditText.Length == 0)
        {
            preeditStart = 0;
            preeditLength = 0;
            visualCaretIndex = MathHelper.Clamp(_selection.Caret, 0, _text.Length);
            return _text;
        }

        int insertStart = _selection.IsEmpty
            ? MathHelper.Clamp(_selection.Caret, 0, _text.Length)
            : MathHelper.Clamp(_selection.Start, 0, _text.Length);
        int insertEnd = _selection.IsEmpty
            ? insertStart
            : MathHelper.Clamp(_selection.End, insertStart, _text.Length);

        preeditStart = insertStart;
        preeditLength = _imePreeditText.Length;
        visualCaretIndex = insertStart + MathHelper.Clamp(_imePreeditCursorIndex, 0, _imePreeditText.Length);

        if (insertStart == 0 && insertEnd == _text.Length)
            return _imePreeditText;

        return _text.Substring(0, insertStart) + _imePreeditText + _text.Substring(insertEnd);
    }

    /// <summary>
    /// Selects the entire committed <see cref="Text"/> buffer from index <c>0</c> to <see cref="Text"/> length.
    /// </summary>
    public void SelectAll()
    {
        bool hadIme = ClearImeCompositionCore();
        MacTextSelection all = MacTextSelection.SelectAll(_text);
        if (_selection != all || hadIme)
        {
            _selection = all;
            RaiseStateChanged();
        }
    }

    /// <summary>
    /// Collapses any active selection to a zero-length caret at the current <see cref="CaretIndex"/>.
    /// </summary>
    public void ClearSelection()
    {
        SetSelectionInternal(MacTextSelection.CaretAt(_selection.Caret));
    }

    /// <summary>
    /// Selects the grapheme-cluster-safe word, whitespace, or symbol token surrounding <paramref name="index"/>.
    /// </summary>
    /// <param name="index">UTF-16 probe index inside <see cref="Text"/>.</param>
    public void SelectWordAt(int index)
    {
        bool hadIme = ClearImeCompositionCore();
        if (_text.Length == 0)
        {
            if (hadIme)
                RaiseStateChanged();
            return;
        }

        int clamped = SnapToNearestGraphemeBoundary(_text, index);
        int probeStart;
        if (clamped >= _text.Length)
        {
            probeStart = MacGraphemeCluster.GetPreviousClusterStart(_text, _text.Length);
        }
        else if (clamped > 0 && ClassifyWordCluster(_text, clamped) != WordClassWord)
        {
            int leftStart = MacGraphemeCluster.GetPreviousClusterStart(_text, clamped);
            probeStart = ClassifyWordCluster(_text, leftStart) == WordClassWord ? leftStart : clamped;
        }
        else
        {
            probeStart = clamped;
        }

        int targetClass = ClassifyWordCluster(_text, probeStart);
        int start = probeStart;
        while (start > 0)
        {
            int prev = MacGraphemeCluster.GetPreviousClusterStart(_text, start);
            if (prev >= start || ClassifyWordCluster(_text, prev) != targetClass)
                break;
            start = prev;
        }

        int end = MacGraphemeCluster.GetNextClusterEnd(_text, probeStart);
        while (end < _text.Length)
        {
            if (ClassifyWordCluster(_text, end) != targetClass)
                break;
            int next = MacGraphemeCluster.GetNextClusterEnd(_text, end);
            if (next <= end)
                break;
            end = next;
        }

        MacTextSelection wordSelection = new(start, end);
        if (_selection != wordSelection || hadIme)
        {
            _selection = wordSelection;
            RaiseStateChanged();
        }
    }

    /// <summary>
    /// Copies <see cref="SelectedText"/> into <paramref name="clipboard"/> when a non-empty selection exists.
    /// </summary>
    /// <param name="clipboard">Destination clipboard.</param>
    /// <returns><see langword="true"/> if text was written to <paramref name="clipboard"/>.</returns>
    public bool Copy(IMacClipboard? clipboard)
    {
        if (clipboard == null || !HasSelection)
            return false;

        string selected = SelectedText;
        if (selected.Length == 0)
            return false;

        clipboard.SetText(selected);
        return true;
    }

    /// <summary>
    /// Copies <see cref="SelectedText"/> into <paramref name="clipboard"/> (when provided) and deletes
    /// the selected range with undo recording.
    /// </summary>
    /// <param name="clipboard">Optional destination clipboard.</param>
    /// <returns><see langword="true"/> if a non-empty selection was removed.</returns>
    public bool Cut(IMacClipboard? clipboard)
    {
        if (_isReadOnly)
            return false;

        bool hadIme = ClearImeCompositionCore();
        if (!HasSelection)
        {
            if (hadIme)
                RaiseStateChanged();
            return false;
        }

        string selected = SelectedText;
        if (selected.Length == 0)
        {
            if (hadIme)
                RaiseStateChanged();
            return false;
        }

        clipboard?.SetText(selected);
        string next = _selection.ReplaceSelection(_text, string.Empty, out int newCaret);
        CommitInteractiveEdit(next, newCaret, hadIme);
        return true;
    }

    /// <summary>
    /// Reads plain text from <paramref name="clipboard"/>, sanitizes it to single-line text, and inserts it
    /// at the caret/selection with <see cref="MaxLength"/> enforcement and undo recording.
    /// </summary>
    /// <param name="clipboard">Source clipboard.</param>
    /// <returns><see langword="true"/> if text from <paramref name="clipboard"/> was inserted.</returns>
    public bool Paste(IMacClipboard? clipboard)
    {
        if (_isReadOnly || clipboard == null)
            return false;

        string? raw = clipboard.GetText();
        return InsertText(raw);
    }

    /// <summary>
    /// Reverts to the most recent snapshot on the undo stack.
    /// </summary>
    /// <returns><see langword="true"/> if an undo transition was applied; otherwise <see langword="false"/>.</returns>
    public bool Undo()
    {
        if (_isReadOnly)
            return false;

        bool hadIme = ClearImeCompositionCore();
        EditSnapshot current = new(_text, _selection);
        if (!_undoStack.TryUndo(current, out EditSnapshot previous))
        {
            if (hadIme)
                RaiseStateChanged();
            return false;
        }

        ApplyHistorySnapshot(previous);
        return true;
    }

    /// <summary>
    /// Re-applies the most recently undone snapshot from the redo stack.
    /// </summary>
    /// <returns><see langword="true"/> if a redo transition was applied; otherwise <see langword="false"/>.</returns>
    public bool Redo()
    {
        if (_isReadOnly)
            return false;

        bool hadIme = ClearImeCompositionCore();
        EditSnapshot current = new(_text, _selection);
        if (!_undoStack.TryRedo(current, out EditSnapshot next))
        {
            if (hadIme)
                RaiseStateChanged();
            return false;
        }

        ApplyHistorySnapshot(next);
        return true;
    }

    /// <summary>
    /// Hit-tests <paramref name="localX"/> against <see cref="Text"/> using <see cref="MacTextMetrics.HitTestCaretIndex"/>,
    /// snaps to a valid Unicode extended grapheme cluster boundary, and moves the caret to that position.
    /// </summary>
    /// <param name="localX">Horizontal coordinate relative to the start of the text run (in DIPs).</param>
    /// <param name="style">Typography style used for text measurement.</param>
    /// <returns>The updated <see cref="CaretIndex"/>.</returns>
    public int SetCaretFromPoint(float localX, MacTextStyle style) =>
        SetCaretFromPoint(localX, style, extendSelection: false);

    /// <summary>
    /// Hit-tests <paramref name="localX"/> against <see cref="Text"/> using <see cref="MacTextMetrics.HitTestCaretIndex"/>,
    /// snaps to a valid Unicode extended grapheme cluster boundary, and either moves the caret or extends the selection.
    /// </summary>
    /// <param name="localX">Horizontal coordinate relative to the start of the text run (in DIPs).</param>
    /// <param name="style">Typography style used for text measurement.</param>
    /// <param name="extendSelection">
    /// When <see langword="true"/>, preserves <see cref="SelectionAnchor"/> and extends the selection to the hit index.
    /// </param>
    /// <returns>The updated <see cref="CaretIndex"/>.</returns>
    public int SetCaretFromPoint(float localX, MacTextStyle style, bool extendSelection)
    {
        if (style == null)
            throw new ArgumentNullException(nameof(style));

        bool hadIme = ClearImeCompositionCore();
        int rawHit = MacTextMetrics.HitTestCaretIndex(_text, localX, style);
        int snapped = SnapToNearestGraphemeBoundary(_text, rawHit);

        MacTextSelection next = extendSelection
            ? _selection.ExtendTo(snapped)
            : MacTextSelection.CaretAt(snapped);

        if (_selection != next || hadIme)
        {
            _selection = next;
            RaiseStateChanged();
        }

        return _selection.Caret;
    }

    /// <summary>
    /// Measures the horizontal offset (in DIPs) of the visual caret using <see cref="MacTextMetrics.MeasurePrefixWidth"/>,
    /// accounting for any active IME pre-edit text spliced at the caret.
    /// </summary>
    /// <param name="style">Typography style used for text measurement.</param>
    /// <returns>Non-negative horizontal offset of the caret in DIPs.</returns>
    public float MeasureCaretOffsetX(MacTextStyle style)
    {
        if (style == null)
            throw new ArgumentNullException(nameof(style));

        string display = GetDisplayTextWithPreedit(out _, out _, out int visualCaretIndex);
        if (display.Length == 0 || visualCaretIndex <= 0)
            return 0f;

        return MacTextMetrics.MeasurePrefixWidth(display, visualCaretIndex, style);
    }

    private void MoveCaretLeft(bool shift, bool wordModifier)
    {
        if (wordModifier)
        {
            int target = StepPreviousWordBoundary(_text, _selection.Caret);
            SetSelectionInternal(shift ? _selection.ExtendTo(target) : MacTextSelection.CaretAt(target));
        }
        else if (shift)
        {
            int prev = MacGraphemeCluster.GetPreviousClusterStart(_text, _selection.Caret);
            SetSelectionInternal(_selection.ExtendTo(prev));
        }
        else if (HasSelection)
        {
            SetSelectionInternal(_selection.CollapseToStart());
        }
        else
        {
            int prev = MacGraphemeCluster.GetPreviousClusterStart(_text, _selection.Caret);
            SetSelectionInternal(MacTextSelection.CaretAt(prev));
        }
    }

    private void MoveCaretRight(bool shift, bool wordModifier)
    {
        if (wordModifier)
        {
            int target = StepNextWordBoundary(_text, _selection.Caret);
            SetSelectionInternal(shift ? _selection.ExtendTo(target) : MacTextSelection.CaretAt(target));
        }
        else if (shift)
        {
            int next = MacGraphemeCluster.GetNextClusterEnd(_text, _selection.Caret);
            SetSelectionInternal(_selection.ExtendTo(next));
        }
        else if (HasSelection)
        {
            SetSelectionInternal(_selection.CollapseToEnd());
        }
        else
        {
            int next = MacGraphemeCluster.GetNextClusterEnd(_text, _selection.Caret);
            SetSelectionInternal(MacTextSelection.CaretAt(next));
        }
    }

    private void DeleteBackward(bool wordModifier)
    {
        if (HasSelection)
        {
            string next = _selection.ReplaceSelection(_text, string.Empty, out int newCaret);
            CommitInteractiveEdit(next, newCaret, forceStateChanged: false);
            return;
        }

        int caret = _selection.Caret;
        if (caret <= 0 || _text.Length == 0)
            return;

        int removeAt = wordModifier
            ? StepPreviousWordBoundary(_text, caret)
            : MacGraphemeCluster.GetPreviousClusterStart(_text, caret);
        int removeLen = caret - removeAt;
        if (removeLen > 0)
            CommitInteractiveEdit(_text.Remove(removeAt, removeLen), removeAt, forceStateChanged: false);
    }

    private void DeleteForward(bool wordModifier)
    {
        if (HasSelection)
        {
            string next = _selection.ReplaceSelection(_text, string.Empty, out int newCaret);
            CommitInteractiveEdit(next, newCaret, forceStateChanged: false);
            return;
        }

        int caret = _selection.Caret;
        if (caret >= _text.Length)
            return;

        int nextIndex = wordModifier
            ? StepNextWordBoundary(_text, caret)
            : MacGraphemeCluster.GetNextClusterEnd(_text, caret);
        int removeLen = nextIndex - caret;
        if (removeLen > 0)
            CommitInteractiveEdit(_text.Remove(caret, removeLen), caret, forceStateChanged: false);
    }

    private bool InsertSanitizedCore(string sanitized, bool hadIme)
    {
        if (_maxLength > 0)
        {
            int remainingLength = _text.Length - _selection.Length;
            int allowed = Math.Max(0, _maxLength - remainingLength);
            if (allowed == 0)
            {
                if (hadIme)
                    RaiseStateChanged();
                return false;
            }

            if (sanitized.Length > allowed)
            {
                sanitized = TruncateToMaxLength(sanitized, allowed);
                if (sanitized.Length == 0)
                {
                    if (hadIme)
                        RaiseStateChanged();
                    return false;
                }
            }
        }

        string next = _selection.ReplaceSelection(_text, sanitized, out int newCaret);
        return CommitInteractiveEdit(next, newCaret, hadIme);
    }

    private bool CommitInteractiveEdit(string nextText, int newCaret, bool forceStateChanged)
    {
        MacTextSelection collapsed = MacTextSelection.CaretAt(MathHelper.Clamp(newCaret, 0, nextText.Length));
        if (string.Equals(_text, nextText, StringComparison.Ordinal))
        {
            bool selectionChanged = _selection != collapsed;
            _selection = collapsed;
            if (selectionChanged || forceStateChanged)
                RaiseStateChanged();
            return false;
        }

        _undoStack.Push(new EditSnapshot(_text, _selection));
        _text = nextText;
        _selection = collapsed;
        RaiseTextAndStateChanged();
        return true;
    }

    private void ApplyHistorySnapshot(EditSnapshot snapshot)
    {
        string restoredText = snapshot.Text ?? string.Empty;
        if (_maxLength > 0 && restoredText.Length > _maxLength)
            restoredText = TruncateToMaxLength(restoredText, _maxLength);

        MacTextSelection restoredSelection = snapshot.Selection.Clamp(restoredText.Length);
        bool textChanged = !string.Equals(_text, restoredText, StringComparison.Ordinal);

        _text = restoredText;
        _selection = restoredSelection;

        if (textChanged)
            TextChanged?.Invoke(_text);

        RaiseStateChanged();
    }

    private void SetSelectionInternal(MacTextSelection next)
    {
        if (_selection == next)
            return;

        _selection = next;
        RaiseStateChanged();
    }

    private bool ClearImeCompositionCore()
    {
        if (_imePreeditText.Length == 0 && _imePreeditCursorIndex == 0 && _imeClauses.Count == 0)
            return false;

        _imePreeditText = string.Empty;
        _imePreeditCursorIndex = 0;
        _imeClauses = Array.Empty<MacImeClauseSpan>();
        return true;
    }

    private void RaiseTextAndStateChanged()
    {
        TextChanged?.Invoke(_text);
        StateChanged?.Invoke();
    }

    private void RaiseStateChanged()
    {
        StateChanged?.Invoke();
    }

    private static string SanitizeSingleLine(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        string source = text!;
        bool needsFilter = false;
        for (int i = 0; i < source.Length; i++)
        {
            if (IsDisallowedSingleLineChar(source[i]))
            {
                needsFilter = true;
                break;
            }
        }

        if (!needsFilter)
            return source;

        var sb = new StringBuilder(source.Length);
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (!IsDisallowedSingleLineChar(c))
                sb.Append(c);
        }

        return sb.ToString();
    }

    private static bool IsDisallowedSingleLineChar(char c) =>
        c == '\r' || c == '\n' || c == '\u2028' || c == '\u2029' || char.IsControl(c);

    private static string TruncateToMaxLength(string text, int maxLength)
    {
        if (maxLength <= 0 || string.IsNullOrEmpty(text))
            return string.Empty;

        if (text.Length <= maxLength)
            return text;

        int pos = 0;
        int bestEnd = 0;
        while (pos < text.Length)
        {
            int next = MacGraphemeCluster.GetNextClusterEnd(text, pos);
            if (next <= pos || next > maxLength)
                break;

            bestEnd = next;
            pos = next;
        }

        return bestEnd > 0 ? text.Substring(0, bestEnd) : string.Empty;
    }

    private static int SnapToNearestGraphemeBoundary(string text, int index)
    {
        if (string.IsNullOrEmpty(text) || index <= 0)
            return 0;

        if (index >= text.Length)
            return text.Length;

        char prevChar = text[index - 1];
        char currChar = text[index];
        if (prevChar >= 0x20 && prevChar < 0x7F && currChar >= 0x20 && currChar < 0x7F)
            return index;

        int pos = 0;
        while (pos < text.Length)
        {
            int next = MacGraphemeCluster.GetNextClusterEnd(text, pos);
            if (next <= pos)
                return pos;

            if (next == index)
                return index;

            if (next > index)
                return (index - pos) < (next - index) ? pos : next;

            pos = next;
        }

        return text.Length;
    }

    private static int StepPreviousWordBoundary(string text, int index)
    {
        if (string.IsNullOrEmpty(text) || index <= 0)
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

    private static int StepNextWordBoundary(string text, int index)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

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

    private static IReadOnlyList<MacImeClauseSpan> NormalizeClauses(
        IReadOnlyList<MacImeClauseSpan>? clauses,
        int preeditLength)
    {
        if (clauses == null || clauses.Count == 0 || preeditLength <= 0)
            return Array.Empty<MacImeClauseSpan>();

        List<MacImeClauseSpan>? normalized = null;
        for (int i = 0; i < clauses.Count; i++)
        {
            MacImeClauseSpan span = clauses[i];
            if (span.Length <= 0)
                continue;

            int start = MathHelper.Clamp(span.StartIndex, 0, preeditLength);
            long rawEnd = (long)span.StartIndex + span.Length;
            int end = rawEnd >= preeditLength
                ? preeditLength
                : (rawEnd <= start ? start : (int)rawEnd);
            int len = end - start;
            if (len <= 0)
                continue;

            normalized ??= new List<MacImeClauseSpan>(clauses.Count);
            normalized.Add(new MacImeClauseSpan(start, len, span.Attribute));
        }

        return normalized != null ? normalized.ToArray() : Array.Empty<MacImeClauseSpan>();
    }

    private static bool AreClausesEqual(
        IReadOnlyList<MacImeClauseSpan> left,
        IReadOnlyList<MacImeClauseSpan> right)
    {
        if (ReferenceEquals(left, right))
            return true;

        if (left.Count != right.Count)
            return false;

        for (int i = 0; i < left.Count; i++)
        {
            if (left[i] != right[i])
                return false;
        }

        return true;
    }
}
