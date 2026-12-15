using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Actionable command entry displayed and filtered inside a <see cref="MacCommandPalette"/>.
/// </summary>
public sealed record MacCommandPaletteItem(
    string Id,
    string Title,
    string? Category = null,
    string? Shortcut = null,
    MacIconGlyph Icon = MacIconGlyph.None,
    Action? Execute = null);

/// <summary>
/// Authentic Apple Spotlight / <c>⌘K</c> Command Palette featuring a <c>600px</c> frosted Liquid Glass
/// rounded shell with deep <see cref="MacTheme.WindowShadow"/> elevation, embedded magnifying-glass search header,
/// live case-insensitive fuzzy and substring filtering, category pill badges, shortcut keycaps,
/// mouse/scroll interaction, and Up/Down/Enter/Escape keyboard execution.
/// </summary>
public class MacCommandPalette : MacElement
{
    public const float DefaultWidth = 600f;
    private const float HeaderHeight = 54f;
    private const float RowHeight = 44f;
    private const float ResultsVerticalPadding = 6f;
    private const float ResultsHorizontalInset = 8f;
    private const float EmptyStateHeight = 82f;
    private const float FooterHeight = 32f;

    private readonly List<MacCommandPaletteItem> _items = new();
    private readonly List<MacCommandPaletteItem> _filteredItems = new();
    private readonly MacSingleLineEditCore _editCore = new();
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private string _placeholder = "Spotlight Search";
    private string _emptyStateText = "No matching commands";
    private int _selectedIndex = -1;
    private int _hoveredIndex = -1;
    private int _scrollOffset;
    private int _maxVisibleResults = 7;
    private bool _showFooterHints = true;
    private bool _isClearHovered;
    private bool _isSelectingWithPointer;
    private float _queryScrollShift;
    private double _caretTimer;
    private bool _caretVisible = true;

    private MacPopupLayer? _hostLayer;
    private MacPopupEntry? _activeEntry;
    private bool _isOpen;

    /// <summary>
    /// Raised immediately after a command item is executed via Enter or click.
    /// </summary>
    public event Action<MacCommandPaletteItem>? ItemExecuted;

    /// <summary>
    /// Raised when the user requests dismissal (for example by pressing Escape).
    /// </summary>
    public event Action? DismissRequested;

    /// <summary>
    /// Raised whenever <see cref="Query"/> changes.
    /// </summary>
    public event Action<string>? QueryChanged;

    public MacCommandPalette(IEnumerable<MacCommandPaletteItem>? items = null)
    {
        Width = DefaultWidth;
        MinWidth = 360f;
        IsFocusable = true;
        ClipToBounds = false;

        _editCore.TextChanged += OnEditCoreTextChanged;
        _editCore.StateChanged += OnEditCoreStateChanged;

        if (items != null)
        {
            _items.AddRange(items);
            ApplyFilter();
        }
    }

    /// <summary>
    /// All registered command items available to this command palette.
    /// </summary>
    public IReadOnlyList<MacCommandPaletteItem> Items => _items;

    /// <summary>
    /// Live filtered and relevance-ranked command items matching <see cref="Query"/>.
    /// </summary>
    public IReadOnlyList<MacCommandPaletteItem> FilteredItems => _filteredItems;

    /// <summary>
    /// Current search query entered into the Spotlight search header.
    /// </summary>
    public string Query
    {
        get => _editCore.Text;
        set
        {
            string next = value ?? string.Empty;
            SetQueryProgrammatic(next);
        }
    }

    private void OnEditCoreTextChanged(string text)
    {
        HandleQueryMutated(text);
    }

    private void OnEditCoreStateChanged()
    {
        ResetCaretBlink();
        InvalidateVisual();
    }

    private void SetQueryProgrammatic(string next)
    {
        if (string.Equals(_editCore.Text, next, StringComparison.Ordinal))
        {
            _editCore.CaretIndex = next.Length;
            _editCore.ClearSelection();
            ResetCaretBlink();
            InvalidateVisual();
            return;
        }

        _editCore.SetTextProgrammatic(next, resetUndo: true);
    }

    private void HandleQueryMutated(string query)
    {
        if (query.Length == 0)
            _queryScrollShift = 0f;

        ResetCaretBlink();
        ApplyFilter();
        InvalidateMeasure();
        InvalidateVisual();
        _hostLayer?.RepositionAll();
        QueryChanged?.Invoke(query);
    }

    private IMacClipboard ResolveClipboard() =>
        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard);

    /// <summary>
    /// Placeholder text rendered when <see cref="Query"/> is empty.
    /// </summary>
    public string Placeholder
    {
        get => _placeholder;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_placeholder, next, StringComparison.Ordinal))
                return;

            _placeholder = next;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Message displayed when <see cref="FilteredItems"/> has no matches.
    /// </summary>
    public string EmptyStateText
    {
        get => _emptyStateText;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_emptyStateText, next, StringComparison.Ordinal))
                return;

            _emptyStateText = next;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Current text caret position inside <see cref="Query"/>.
    /// </summary>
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
    /// Start UTF-16 character index of the active query selection.
    /// </summary>
    public int SelectionStart => _editCore.SelectionStart;

    /// <summary>
    /// Length in UTF-16 code units of the active query selection.
    /// </summary>
    public int SelectionLength => _editCore.SelectionLength;

    /// <summary>
    /// Indicates whether one or more characters in <see cref="Query"/> are currently selected.
    /// </summary>
    public bool HasSelection => _editCore.HasSelection;

    /// <summary>
    /// Currently selected substring within <see cref="Query"/>.
    /// </summary>
    public string SelectedText => _editCore.SelectedText;

    /// <summary>
    /// Current in-progress native IME pre-edit composition text, or empty when not composing.
    /// </summary>
    public string ImeCompositionText => _editCore.ImePreeditText;

    /// <summary>
    /// Indicates whether a native IME composition session is currently active in the search box.
    /// </summary>
    public bool IsImeComposing => _editCore.IsComposingIme;

    public bool CanUndo => _editCore.CanUndo;

    public bool CanRedo => _editCore.CanRedo;

    public void SelectAll() => _editCore.SelectAll();

    public void ClearSelection() => _editCore.ClearSelection();

    public bool Undo() => _editCore.Undo();

    public bool Redo() => _editCore.Redo();

    /// <summary>
    /// Index of the currently selected result within <see cref="FilteredItems"/>, or <c>-1</c> if empty.
    /// </summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = _filteredItems.Count == 0
                ? -1
                : MathHelper.Clamp(value, 0, _filteredItems.Count - 1);
            if (_selectedIndex == next)
                return;

            _selectedIndex = next;
            EnsureSelectionVisible();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Currently highlighted <see cref="MacCommandPaletteItem"/>, or <see langword="null"/> if no matches exist.
    /// </summary>
    public MacCommandPaletteItem? SelectedItem =>
        _selectedIndex >= 0 && _selectedIndex < _filteredItems.Count ? _filteredItems[_selectedIndex] : null;

    /// <summary>
    /// Maximum number of result rows displayed before scrolling activates. Defaults to 7.
    /// </summary>
    public int MaxVisibleResults
    {
        get => _maxVisibleResults;
        set
        {
            int clamped = MathHelper.Clamp(value, 1, 20);
            if (_maxVisibleResults == clamped)
                return;

            _maxVisibleResults = clamped;
            EnsureSelectionVisible();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls whether the subtle Spotlight keyboard legend footer bar is rendered.
    /// </summary>
    public bool ShowFooterHints
    {
        get => _showFooterHints;
        set
        {
            if (_showFooterHints == value)
                return;

            _showFooterHints = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Indicates whether this command palette is currently hosted open in a <see cref="MacPopupLayer"/>.
    /// </summary>
    public bool IsOpen => _isOpen;

    public override bool SupportsInlineImeComposition => true;

    public override bool IsAcceptingTextInput => IsEnabled && (_isOpen || IsFocused);

    /// <summary>
    /// Adds a single command item to the palette and refreshes filtering.
    /// </summary>
    public MacCommandPalette AddItem(MacCommandPaletteItem item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));

        _items.Add(item);
        ApplyFilter();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Adds multiple command items to the palette and refreshes filtering.
    /// </summary>
    public MacCommandPalette AddItems(IEnumerable<MacCommandPaletteItem> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        _items.AddRange(items);
        ApplyFilter();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Replaces all registered items with <paramref name="items"/> and refreshes filtering.
    /// </summary>
    public MacCommandPalette SetItems(IEnumerable<MacCommandPaletteItem> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));

        _items.Clear();
        _items.AddRange(items);
        ApplyFilter();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Removes all command items from the palette.
    /// </summary>
    public void ClearItems()
    {
        _items.Clear();
        _filteredItems.Clear();
        _selectedIndex = -1;
        _hoveredIndex = -1;
        _scrollOffset = 0;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Opens this command palette centered inside <paramref name="layer"/> with Spotlight placement and focus.
    /// </summary>
    public void Open(MacPopupLayer layer)
    {
        if (layer == null)
            throw new ArgumentNullException(nameof(layer));

        if (_isOpen)
            Close();

        _hostLayer = layer;
        _isOpen = true;
        _editCore.CaretIndex = _editCore.Text.Length;
        _editCore.ClearSelection();
        ResetCaretBlink();
        ApplyFilter();

        MacRect anchor = layer.Bounds.IsEmpty
            ? MacRect.Empty
            : new MacRect(
                layer.Bounds.CenterX,
                layer.Bounds.Top + Math.Max(72f, layer.Bounds.Height * 0.16f),
                1f,
                1f);

        _activeEntry = layer.Open(
            this,
            anchor,
            layer.Bounds.IsEmpty ? MacPopupPlacement.Center : MacPopupPlacement.BottomCenter,
            offset: 0f,
            lightDismiss: true,
            closeOnEscape: true,
            onClosed: HandleEntryClosed);

        MacWindowRoot.FindFor(layer)?.FocusManager.SetFocus(this);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Closes this command palette if opened via <see cref="Open(MacPopupLayer)"/>.
    /// </summary>
    public void Close()
    {
        if (!_isOpen)
            return;

        MacPopupLayer? layer = _hostLayer;
        MacPopupEntry? entry = _activeEntry;

        if (layer != null && entry != null && layer.Close(entry))
            return;

        HandleEntryClosed();
    }

    /// <summary>
    /// Executes the currently selected command item, if any.
    /// </summary>
    public bool ExecuteSelected()
    {
        MacCommandPaletteItem? item = SelectedItem;
        if (item == null)
            return false;

        ExecuteItem(item);
        return true;
    }

    private void ExecuteItem(MacCommandPaletteItem item)
    {
        if (_isOpen)
            Close();

        item.Execute?.Invoke();
        ItemExecuted?.Invoke(item);
    }

    private void RequestDismiss()
    {
        if (_isOpen)
        {
            Close();
            return;
        }

        DismissRequested?.Invoke();
    }

    private void HandleEntryClosed()
    {
        if (!_isOpen && _activeEntry == null && _hostLayer == null)
            return;

        MacPopupLayer? previousLayer = _hostLayer;
        _isOpen = false;
        _isSelectingWithPointer = false;
        _activeEntry = null;
        _hostLayer = null;

        _editCore.ClearImeComposition();

        if (previousLayer != null)
        {
            MacWindowRoot? root = MacWindowRoot.FindFor(previousLayer);
            if (root != null && ReferenceEquals(root.FocusManager.FocusedElement, this))
                root.FocusManager.ClearFocus();
        }

        InvalidateVisual();
        DismissRequested?.Invoke();
    }

    private void ApplyFilter()
    {
        _filteredItems.Clear();

        string trimmed = _editCore.Text.Trim();
        if (trimmed.Length == 0)
        {
            _filteredItems.AddRange(_items);
        }
        else
        {
            var scored = new List<(MacCommandPaletteItem Item, int Score, int Order)>(_items.Count);
            for (int i = 0; i < _items.Count; i++)
            {
                MacCommandPaletteItem item = _items[i];
                int score = ComputeMatchScore(item, trimmed);
                if (score >= 0)
                {
                    scored.Add((item, score, i));
                }
            }

            scored.Sort((a, b) =>
            {
                int cmp = b.Score.CompareTo(a.Score);
                return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
            });

            for (int i = 0; i < scored.Count; i++)
            {
                _filteredItems.Add(scored[i].Item);
            }
        }

        _hoveredIndex = -1;
        _scrollOffset = 0;
        _selectedIndex = _filteredItems.Count > 0 ? 0 : -1;
    }

    private static int ComputeMatchScore(MacCommandPaletteItem item, string query)
    {
        string title = item.Title ?? string.Empty;
        string category = item.Category ?? string.Empty;

        // 1. Exact title match
        if (string.Equals(title, query, StringComparison.OrdinalIgnoreCase))
            return 1000;

        // 2. Title prefix match
        if (title.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            return 880 - Math.Min(80, Math.Max(0, title.Length - query.Length));

        // 3. Title substring match (with word-boundary bonus)
        int titleIdx = title.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (titleIdx >= 0)
        {
            int boundaryBonus = IsWordBoundary(title, titleIdx) ? 90 : 0;
            return 700 + boundaryBonus - Math.Min(60, titleIdx * 2);
        }

        // 4. Category substring match
        if (category.Length > 0)
        {
            int catIdx = category.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (catIdx >= 0)
            {
                int prefixBonus = catIdx == 0 ? 45 : 0;
                return 520 + prefixBonus - Math.Min(40, catIdx * 2);
            }
        }

        // 5. Fuzzy subsequence match on Title
        int titleFuzzy = ScoreFuzzySubsequence(title, query);
        if (titleFuzzy >= 0)
            return 260 + titleFuzzy;

        // 6. Fuzzy subsequence match across "Title Category"
        if (category.Length > 0)
        {
            int combinedFuzzy = ScoreFuzzySubsequence(title + " " + category, query);
            if (combinedFuzzy >= 0)
                return 120 + combinedFuzzy;
        }

        return -1;
    }

    private static int ScoreFuzzySubsequence(string target, string query)
    {
        if (string.IsNullOrEmpty(target) || string.IsNullOrEmpty(query))
            return -1;

        int qi = 0;
        int lastMatch = -2;
        int bonus = 0;
        int matchedChars = 0;

        for (int ti = 0; ti < target.Length && qi < query.Length; ti++)
        {
            // Skip spaces inside multi-word fuzzy queries
            while (qi < query.Length && char.IsWhiteSpace(query[qi]))
                qi++;
            if (qi >= query.Length)
                break;

            if (char.ToLowerInvariant(target[ti]) == char.ToLowerInvariant(query[qi]))
            {
                if (ti == 0)
                    bonus += 14;
                else if (ti == lastMatch + 1)
                    bonus += 20;
                else if (IsWordBoundary(target, ti))
                    bonus += 16;
                else if (lastMatch >= 0)
                    bonus -= Math.Min(8, ti - lastMatch - 1);

                lastMatch = ti;
                qi++;
                matchedChars++;
            }
        }

        while (qi < query.Length && char.IsWhiteSpace(query[qi]))
            qi++;

        if (qi < query.Length || matchedChars == 0)
            return -1;

        return MathHelper.Clamp(bonus, 0, 220);
    }

    private static bool IsWordBoundary(string text, int index)
    {
        if (index <= 0)
            return true;

        char prev = text[index - 1];
        char curr = text[index];
        if (prev == ' ' || prev == '-' || prev == '_' || prev == '/' || prev == '.' || prev == ':')
            return true;

        return char.IsLower(prev) && char.IsUpper(curr);
    }

    private void EnsureSelectionVisible()
    {
        if (_selectedIndex < 0 || _filteredItems.Count <= _maxVisibleResults)
        {
            _scrollOffset = 0;
            return;
        }

        if (_selectedIndex < _scrollOffset)
            _scrollOffset = _selectedIndex;
        else if (_selectedIndex >= _scrollOffset + _maxVisibleResults)
            _scrollOffset = _selectedIndex - _maxVisibleResults + 1;

        int maxScroll = Math.Max(0, _filteredItems.Count - _maxVisibleResults);
        _scrollOffset = MathHelper.Clamp(_scrollOffset, 0, maxScroll);
    }

    private MacRect GetHeaderRect() => new(Bounds.Left, Bounds.Top, Bounds.Width, HeaderHeight);

    private MacRect GetClearButtonRect()
    {
        const float size = 18f;
        return new MacRect(
            Bounds.Right - 16f - size,
            Bounds.Top + (HeaderHeight - size) * 0.5f,
            size,
            size);
    }

    private MacRect GetQueryTextRect()
    {
        float left = Bounds.Left + 48f;
        float right = Bounds.Right - (string.IsNullOrEmpty(_editCore.Text) ? 56f : 44f);
        return new MacRect(left, Bounds.Top, Math.Max(0f, right - left), HeaderHeight);
    }

    private MacTextStyle BuildQueryTextStyle(MacTheme theme, MacColor color)
    {
        return theme.Typography.Title2 with
        {
            FontSize = 18f,
            Weight = MacFontWeight.Regular,
            Color = ApplyElementOpacity(color),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };
    }

    private MacRect GetResultsAreaRect()
    {
        float top = Bounds.Top + HeaderHeight + 1f;
        float footer = _showFooterHints ? FooterHeight : 0f;
        return new MacRect(Bounds.Left, top, Bounds.Width, Math.Max(0f, Bounds.Bottom - top - footer));
    }

    private int HitTestResultRow(MacPoint point)
    {
        if (_filteredItems.Count == 0)
            return -1;

        MacRect resultsRect = GetResultsAreaRect();
        if (!resultsRect.Contains(point))
            return -1;

        float listTop = resultsRect.Top + ResultsVerticalPadding;
        if (point.Y < listTop)
            return -1;

        int visibleRow = (int)((point.Y - listTop) / RowHeight);
        int visibleCount = Math.Min(_maxVisibleResults, _filteredItems.Count - _scrollOffset);
        if (visibleRow < 0 || visibleRow >= visibleCount)
            return -1;

        int index = _scrollOffset + visibleRow;
        return index >= 0 && index < _filteredItems.Count ? index : -1;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (_isSelectingWithPointer)
        {
            Cursor = MacCursorType.IBeam;
            MacRect textRect = GetQueryTextRect();
            MacTextStyle style = BuildQueryTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
            float localX = Math.Max(0f, e.Position.X - textRect.X + _queryScrollShift);
            _editCore.SetCaretFromPoint(localX, style, extendSelection: true);
            e.Handled = true;
            return;
        }

        bool overClear = !string.IsNullOrEmpty(_editCore.Text) && GetClearButtonRect().Inflate(4f, 4f).Contains(e.Position);
        if (_isClearHovered != overClear)
        {
            _isClearHovered = overClear;
            InvalidateVisual();
        }

        if (overClear)
        {
            Cursor = MacCursorType.Hand;
            return;
        }

        if (GetHeaderRect().Contains(e.Position))
        {
            Cursor = MacCursorType.IBeam;
            if (_hoveredIndex != -1)
            {
                _hoveredIndex = -1;
                InvalidateVisual();
            }
            return;
        }

        int rowIdx = HitTestResultRow(e.Position);
        Cursor = rowIdx >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
        if (_hoveredIndex != rowIdx)
        {
            _hoveredIndex = rowIdx;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        bool dirty = false;
        if (_hoveredIndex != -1)
        {
            _hoveredIndex = -1;
            dirty = true;
        }
        if (_isClearHovered)
        {
            _isClearHovered = false;
            dirty = true;
        }
        if (dirty)
            InvalidateVisual();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        // Clear button in search header
        if (!string.IsNullOrEmpty(_editCore.Text) && GetClearButtonRect().Inflate(4f, 4f).Contains(e.Position))
        {
            _isSelectingWithPointer = false;
            _editCore.ClearImeComposition();
            _isClearHovered = false;
            Query = string.Empty;
            e.Handled = true;
            return;
        }

        // Caret positioning / selection in search header
        if (GetHeaderRect().Contains(e.Position))
        {
            MacRect textRect = GetQueryTextRect();
            MacTextStyle style = BuildQueryTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
            float localX = Math.Max(0f, e.Position.X - textRect.X + _queryScrollShift);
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
            ResetCaretBlink();
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        _isSelectingWithPointer = false;

        // Click on result row selects and executes
        int rowIdx = HitTestResultRow(e.Position);
        if (rowIdx >= 0 && rowIdx < _filteredItems.Count)
        {
            _selectedIndex = rowIdx;
            e.Handled = true;
            ExecuteItem(_filteredItems[rowIdx]);
            return;
        }

        e.Handled = true;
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
        if (e == null || !IsEnabled || _filteredItems.Count <= _maxVisibleResults)
            return;

        int maxScroll = Math.Max(0, _filteredItems.Count - _maxVisibleResults);
        int delta = e.DeltaY < 0f ? 1 : (e.DeltaY > 0f ? -1 : 0);
        if (delta == 0)
            return;

        int next = MathHelper.Clamp(_scrollOffset + delta, 0, maxScroll);
        if (next != _scrollOffset)
        {
            _scrollOffset = next;
            InvalidateVisual();
        }
        e.Handled = true;
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (e == null || !IsEnabled || string.IsNullOrEmpty(e.Text))
            return;

        _editCore.HandleTextInput(e);
    }

    public override void OnImeComposition(MacImeCompositionEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        _editCore.HandleImeComposition(e);
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        if (_editCore.IsComposingIme)
        {
            _editCore.HandleKeyDown(e, ResolveClipboard());
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case MacKey.Down:
                if (_filteredItems.Count > 0)
                {
                    SelectedIndex = _selectedIndex < 0 ? 0 : (_selectedIndex + 1) % _filteredItems.Count;
                }
                e.Handled = true;
                return;

            case MacKey.Up:
                if (_filteredItems.Count > 0)
                {
                    SelectedIndex = _selectedIndex <= 0 ? _filteredItems.Count - 1 : _selectedIndex - 1;
                }
                e.Handled = true;
                return;

            case MacKey.PageDown:
                if (_filteredItems.Count > 0)
                {
                    SelectedIndex = Math.Min(_filteredItems.Count - 1, Math.Max(0, _selectedIndex) + _maxVisibleResults);
                }
                e.Handled = true;
                return;

            case MacKey.PageUp:
                if (_filteredItems.Count > 0)
                {
                    SelectedIndex = Math.Max(0, _selectedIndex - _maxVisibleResults);
                }
                e.Handled = true;
                return;

            case MacKey.Enter:
            case MacKey.NumpadEnter:
                if (ExecuteSelected())
                {
                    e.Handled = true;
                }
                return;

            case MacKey.Escape:
                e.Handled = true;
                RequestDismiss();
                return;
        }

        _editCore.HandleKeyDown(e, ResolveClipboard());
    }

    public override MacRect? GetImeCaretRect()
    {
        if (!IsFocused || !IsEnabled || Bounds.IsEmpty || (!_isOpen && Parent == null))
            return null;

        MacRect textRect = GetQueryTextRect();
        if (textRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildQueryTextStyle(theme, theme.LabelColor);
        string displayText = _editCore.GetDisplayTextWithPreedit(out _, out _);
        float caretOffsetX = displayText.Length > 0
            ? _editCore.MeasureCaretOffsetX(style)
            : 0.5f;
        float scrollShift = caretOffsetX > textRect.Width - 6f
            ? caretOffsetX - (textRect.Width - 6f)
            : 0f;

        float caretX = MathHelper.Clamp(textRect.X + caretOffsetX - scrollShift, textRect.Left, textRect.Right);
        float caretH = Math.Min(Math.Max(1f, textRect.Height - 4f), 22f);
        float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
        return new MacRect(caretX, caretY, 1.8f, Math.Max(1f, caretH));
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

    private void ResetCaretBlink()
    {
        _caretTimer = 0d;
        _caretVisible = true;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = Width ?? DefaultWidth;
        if (!float.IsInfinity(availableSize.Width))
            w = Math.Min(w, availableSize.Width);
        w = Math.Max(MinWidth, w);

        int visibleRows = Math.Min(_filteredItems.Count, _maxVisibleResults);
        float bodyH = visibleRows > 0
            ? visibleRows * RowHeight + ResultsVerticalPadding * 2f
            : EmptyStateHeight;
        float footerH = _showFooterHints ? FooterHeight : 0f;
        float totalH = HeaderHeight + 1f + bodyH + footerH;

        if (!float.IsInfinity(availableSize.Height))
            totalH = Math.Min(totalH, availableSize.Height);

        return new MacSize(w, totalH);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass ? 18f : 12f;
        MacCornerRadius corner = new(radius);
        MacBackdropBlurStyle glass = theme.OverlayGlass;

        // 1. Deep Apple Spotlight WindowShadow elevation
        canvas.DrawShadow(Bounds, corner, theme.WindowShadow, squircle: true);

        // 2. Frosted Liquid Glass / vibrancy shell
        canvas.DrawBackdropBlur(Bounds, corner, glass, squircle: true);

        // 3. Outer subtle dark edge in Dark mode for dramatic floating contrast
        if (theme.IsDark)
        {
            canvas.DrawRoundRect(
                Bounds.Inflate(0.5f, 0.5f),
                new MacCornerRadius(radius + 0.5f),
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, 0.52)),
                strokeWidth: 0.9f,
                squircle: true);
        }

        // 4. Specular outer glass perimeter border
        canvas.DrawRoundRect(
            Bounds,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(glass.SpecularBorderColor),
            strokeWidth: glass.BorderThickness,
            squircle: true);

        // 5. Luminous refractive top specular highlight
        if (glass.TopSpecularHighlight.HasValue && Bounds.Width > radius * 2f)
        {
            float rimInset = Math.Min(radius, Bounds.Width * 0.25f);
            canvas.DrawLine(
                new MacPoint(Bounds.Left + rimInset, Bounds.Top + 0.9f),
                new MacPoint(Bounds.Right - rimInset, Bounds.Top + 0.9f),
                ApplyElementOpacity(glass.TopSpecularHighlight.Value),
                1.15f,
                roundCap: true);
        }

        // Clip interior content cleanly inside the Squircle shell
        canvas.Save();
        canvas.ClipRoundRect(Bounds, corner, squircle: true);

        RenderSearchHeader(canvas, theme);
        RenderResultsList(canvas, theme);

        if (_showFooterHints)
        {
            RenderFooter(canvas, theme);
        }

        canvas.Restore();
    }

    private void RenderSearchHeader(IMacCanvas canvas, MacTheme theme)
    {
        // Leading magnifying glass icon
        const float iconSize = 20f;
        MacRect searchIconRect = new(
            Bounds.Left + 18f,
            Bounds.Top + (HeaderHeight - iconSize) * 0.5f,
            iconSize,
            iconSize);
        MacColor iconColor = IsFocused ? theme.LabelColor.MultiplyOpacity(0.78) : theme.SecondaryLabelColor;
        MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Search, searchIconRect, ApplyElementOpacity(iconColor), 1.85f);

        // Query text or placeholder + selection highlight + inline IME pre-edit + blinking accent caret
        MacRect textRect = GetQueryTextRect();
        if (!textRect.IsEmpty)
        {
            canvas.Save();
            try
            {
                canvas.ClipRect(textRect.Inflate(1f, 0f));

                string displayText = _editCore.GetDisplayTextWithPreedit(out int preeditStart, out int preeditLength);
                bool hasPreedit = _editCore.IsComposingIme &&
                                  preeditLength > 0 &&
                                  preeditStart >= 0 &&
                                  preeditStart <= displayText.Length;

                if (displayText.Length > 0)
                {
                    MacTextStyle style = BuildQueryTextStyle(theme, theme.LabelColor);
                    float caretOffsetX = _editCore.MeasureCaretOffsetX(style);
                    float totalTextWidth = MacInputHelpers.MeasureLineWidth(canvas, displayText, style);
                    float scrollShift = caretOffsetX > textRect.Width - 6f
                        ? caretOffsetX - (textRect.Width - 6f)
                        : 0f;
                    _queryScrollShift = scrollShift;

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
                            float selStartX = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, selStart, style);
                            float selEndX = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, selEnd, style);
                            float selLeftX = Math.Min(selStartX, selEndX);
                            float selRightX = Math.Max(selStartX, selEndX);
                            float selW = Math.Max(2f, selRightX - selLeftX);
                            float selH = Math.Min(Math.Max(1f, textRect.Height - 12f), style.FontSize * 1.38f);
                            float selY = textRect.Y + (textRect.Height - selH) * 0.5f;

                            MacRect selRect = new(textRect.X + selLeftX - scrollShift, selY, selW, selH);
                            MacColor selFill = MacInputHelpers.ResolveSelectionHighlightColor(theme, IsFocused || _isOpen);
                            canvas.DrawRoundRect(
                                selRect,
                                new MacCornerRadius(4f),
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
                            textRect,
                            scrollShift,
                            style,
                            theme);
                    }

                    MacRect shifted = new(
                        textRect.X - scrollShift,
                        textRect.Y,
                        Math.Max(textRect.Width + scrollShift, totalTextWidth) + 12f,
                        textRect.Height);
                    canvas.DrawText(displayText, shifted, style);

                    if (hasPreedit && safePreeditLength > 0)
                    {
                        DrawImePreeditUnderline(
                            canvas,
                            displayText,
                            preeditStart,
                            safePreeditLength,
                            textRect,
                            scrollShift,
                            style,
                            theme);
                    }

                    if (IsFocused && _caretVisible && IsEnabled && (!_editCore.HasSelection || hasPreedit))
                    {
                        float caretX = textRect.X + caretOffsetX - scrollShift;
                        const float caretH = 22f;
                        float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
                        canvas.DrawLine(
                            new MacPoint(caretX, caretY),
                            new MacPoint(caretX, caretY + caretH),
                            ApplyElementOpacity(theme.AccentColor),
                            1.8f,
                            roundCap: true);
                    }
                }
                else
                {
                    _queryScrollShift = 0f;
                    if (!string.IsNullOrEmpty(_placeholder))
                    {
                        MacTextStyle phStyle = BuildQueryTextStyle(theme, theme.TertiaryLabelColor);
                        canvas.DrawText(_placeholder, textRect, phStyle);
                    }

                    if (IsFocused && _caretVisible && IsEnabled)
                    {
                        const float caretH = 22f;
                        float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
                        canvas.DrawLine(
                            new MacPoint(textRect.X + 0.5f, caretY),
                            new MacPoint(textRect.X + 0.5f, caretY + caretH),
                            ApplyElementOpacity(theme.AccentColor),
                            1.8f,
                            roundCap: true);
                    }
                }
            }
            finally
            {
                canvas.Restore();
            }
        }

        // Trailing clear (×) pill or subtle ⌘K keycap badge
        if (!string.IsNullOrEmpty(_editCore.Text))
        {
            MacRect clearRect = GetClearButtonRect();
            MacColor pillBg = _isClearHovered ? theme.SecondaryLabelColor : theme.TertiaryLabelColor;
            canvas.DrawEllipse(clearRect, new MacSolidBrush(ApplyElementOpacity(pillBg)));

            MacColor xColor = theme.IsDark ? MacColor.FromHex("#1C1C1E") : MacColor.White;
            float cx = clearRect.CenterX;
            float cy = clearRect.CenterY;
            const float d = 3.2f;
            canvas.DrawLine(new MacPoint(cx - d, cy - d), new MacPoint(cx + d, cy + d), ApplyElementOpacity(xColor), 1.5f, roundCap: true);
            canvas.DrawLine(new MacPoint(cx + d, cy - d), new MacPoint(cx - d, cy + d), ApplyElementOpacity(xColor), 1.5f, roundCap: true);
        }
        else
        {
            MacRect badgeRect = new(Bounds.Right - 46f, Bounds.Top + (HeaderHeight - 22f) * 0.5f, 30f, 22f);
            MacColor badgeFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.08)
                : MacColor.FromRgba(0, 0, 0, 0.055);
            MacColor badgeBorder = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.14)
                : MacColor.FromRgba(0, 0, 0, 0.10);

            canvas.DrawRoundRect(
                badgeRect,
                new MacCornerRadius(6f),
                new MacSolidBrush(ApplyElementOpacity(badgeFill)),
                stroke: ApplyElementOpacity(badgeBorder),
                strokeWidth: 0.75f,
                squircle: true);

            MacTextStyle badgeStyle = theme.Typography.Subheadline with
            {
                FontSize = 11f,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText("\u2318K", badgeRect, badgeStyle);
        }

        // Hairline separator below header
        float divY = Bounds.Top + HeaderHeight + 0.5f;
        canvas.DrawLine(
            new MacPoint(Bounds.Left, divY),
            new MacPoint(Bounds.Right, divY),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);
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

        float bandH = Math.Min(Math.Max(1f, textRect.Height - 12f), style.FontSize * 1.38f);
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
            canvas.DrawRoundRect(pill, new MacCornerRadius(4f), new MacSolidBrush(ApplyElementOpacity(targetBg)), squircle: false);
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
        float textBandH = Math.Min(Math.Max(1f, textRect.Height - 10f), style.FontSize * 1.24f);
        float underlineY = Math.Min(textRect.Bottom - 2f, textRect.Y + (textRect.Height + textBandH) * 0.5f);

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
                        thickness = 2.2f;
                        break;

                    case MacImeClauseAttribute.InputError:
                        lineColor = MacInputHelpers.ResolveValidationErrorColor(theme);
                        thickness = 1.9f;
                        break;

                    case MacImeClauseAttribute.Converted:
                        lineColor = theme.SecondaryLabelColor.WithOpacity(0.75);
                        thickness = 1.25f;
                        break;

                    default:
                        lineColor = theme.AccentColor.WithOpacity(theme.IsDark ? 0.80 : 0.72);
                        thickness = 1.6f;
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
                1.75f,
                roundCap: true);
        }
    }

    private void RenderResultsList(IMacCanvas canvas, MacTheme theme)
    {
        MacRect resultsRect = GetResultsAreaRect();
        if (resultsRect.IsEmpty)
            return;

        if (_filteredItems.Count == 0)
        {
            MacTextStyle emptyStyle = theme.Typography.Body with
            {
                FontSize = 13.5f,
                Weight = MacFontWeight.Medium,
                Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText(_emptyStateText, resultsRect, emptyStyle);
            return;
        }

        bool anyIcon = false;
        for (int i = 0; i < _filteredItems.Count; i++)
        {
            if (_filteredItems[i].Icon != MacIconGlyph.None)
            {
                anyIcon = true;
                break;
            }
        }

        int visibleCount = Math.Min(_maxVisibleResults, _filteredItems.Count - _scrollOffset);
        float pillRadius = theme.IsLiquidGlass ? 10f : 7f;
        MacCornerRadius pillCorner = new(pillRadius);
        bool hasScrollbar = _filteredItems.Count > _maxVisibleResults;
        float rightReserve = hasScrollbar ? 8f : 0f;

        for (int v = 0; v < visibleCount; v++)
        {
            int idx = _scrollOffset + v;
            MacCommandPaletteItem item = _filteredItems[idx];

            float rowY = resultsRect.Top + ResultsVerticalPadding + v * RowHeight;
            MacRect rowRect = new(
                resultsRect.Left + ResultsHorizontalInset,
                rowY,
                Math.Max(0f, resultsRect.Width - ResultsHorizontalInset * 2f - rightReserve),
                RowHeight - 2f);

            bool isSelected = idx == _selectedIndex;
            bool isHovered = idx == _hoveredIndex && !isSelected;

            if (isSelected)
            {
                canvas.DrawRoundRect(
                    rowRect,
                    pillCorner,
                    MacLinearGradientBrush.Vertical(
                        ApplyElementOpacity(theme.AccentLight),
                        ApplyElementOpacity(theme.AccentColor)),
                    squircle: true);

                MacRect innerRim = rowRect.Deflate(0.75f);
                if (!innerRim.IsEmpty)
                {
                    canvas.DrawRoundRect(
                        innerRim,
                        new MacCornerRadius(Math.Max(1f, pillRadius - 0.75f)),
                        fill: null,
                        stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.22)),
                        strokeWidth: 0.75f,
                        squircle: true);
                }
            }
            else if (isHovered)
            {
                MacColor hoverFill = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.065)
                    : MacColor.FromRgba(0, 0, 0, 0.045);
                canvas.DrawRoundRect(
                    rowRect,
                    pillCorner,
                    new MacSolidBrush(ApplyElementOpacity(hoverFill)),
                    squircle: true);
            }

            float leftX = rowRect.Left + 10f;
            float rightX = rowRect.Right - 10f;

            // Leading icon tile
            if (anyIcon)
            {
                const float tileSize = 28f;
                MacRect tileRect = new(leftX, rowRect.Top + (rowRect.Height - tileSize) * 0.5f, tileSize, tileSize);

                if (item.Icon != MacIconGlyph.None)
                {
                    MacColor tileBg = isSelected
                        ? MacColor.FromRgba(255, 255, 255, 0.20)
                        : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.08) : MacColor.FromRgba(0, 0, 0, 0.055));

                    canvas.DrawRoundRect(
                        tileRect,
                        new MacCornerRadius(7f),
                        new MacSolidBrush(ApplyElementOpacity(tileBg)),
                        squircle: true);

                    const float glyphSize = 15f;
                    MacRect glyphRect = new(
                        tileRect.CenterX - glyphSize * 0.5f,
                        tileRect.CenterY - glyphSize * 0.5f,
                        glyphSize,
                        glyphSize);
                    MacColor glyphColor = isSelected ? theme.AccentForegroundColor : theme.AccentColor;
                    MacGlyphPaths.DrawGlyph(canvas, item.Icon, glyphRect, ApplyElementOpacity(glyphColor), 1.6f);
                }

                leftX += tileSize + 10f;
            }

            // Trailing shortcut keycap pill
            if (!string.IsNullOrWhiteSpace(item.Shortcut))
            {
                MacColor keyFg = isSelected ? MacColor.FromRgba(255, 255, 255, 0.94) : theme.SecondaryLabelColor;
                MacTextStyle keyStyle = theme.Typography.Subheadline with
                {
                    FontSize = 11.5f,
                    Weight = MacFontWeight.Medium,
                    Color = ApplyElementOpacity(keyFg),
                    Alignment = MacTextAlignment.Center,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.None
                };

                float keyTextW = MacTextMetrics.MeasureSingleLineWidth(item.Shortcut!, keyStyle);
                float keyW = Math.Max(26f, keyTextW + 12f);
                const float keyH = 22f;
                MacRect keyRect = new(rightX - keyW, rowRect.Top + (rowRect.Height - keyH) * 0.5f, keyW, keyH);

                MacColor keyBg = isSelected
                    ? MacColor.FromRgba(255, 255, 255, 0.18)
                    : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.07) : MacColor.FromRgba(0, 0, 0, 0.045));
                MacColor keyBorder = isSelected
                    ? MacColor.FromRgba(255, 255, 255, 0.30)
                    : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.14) : MacColor.FromRgba(0, 0, 0, 0.10));

                canvas.DrawRoundRect(
                    keyRect,
                    new MacCornerRadius(5.5f),
                    new MacSolidBrush(ApplyElementOpacity(keyBg)),
                    stroke: ApplyElementOpacity(keyBorder),
                    strokeWidth: 0.75f,
                    squircle: true);
                canvas.DrawText(item.Shortcut!, keyRect, keyStyle);

                rightX = keyRect.Left - 8f;
            }

            // Category pill badge
            if (!string.IsNullOrWhiteSpace(item.Category))
            {
                MacColor catFg = isSelected ? MacColor.FromRgba(255, 255, 255, 0.92) : theme.SecondaryLabelColor;
                MacTextStyle catStyle = theme.Typography.Caption1 with
                {
                    FontSize = 11f,
                    Weight = MacFontWeight.Medium,
                    Color = ApplyElementOpacity(catFg),
                    Alignment = MacTextAlignment.Center,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                float catTextW = MacTextMetrics.MeasureSingleLineWidth(item.Category!, catStyle);
                float catW = Math.Min(120f, Math.Max(34f, catTextW + 14f));
                const float catH = 20f;
                MacRect catRect = new(rightX - catW, rowRect.Top + (rowRect.Height - catH) * 0.5f, catW, catH);

                MacColor catBg = isSelected
                    ? MacColor.FromRgba(255, 255, 255, 0.20)
                    : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.09) : MacColor.FromRgba(0, 0, 0, 0.06));

                canvas.DrawRoundRect(
                    catRect,
                    new MacCornerRadius(5.5f),
                    new MacSolidBrush(ApplyElementOpacity(catBg)),
                    squircle: true);
                canvas.DrawText(item.Category!, catRect, catStyle);

                rightX = catRect.Left - 10f;
            }

            // Primary title
            float titleW = Math.Max(0f, rightX - leftX);
            if (titleW > 2f)
            {
                MacColor titleColor = isSelected ? theme.AccentForegroundColor : theme.LabelColor;
                MacTextStyle titleStyle = theme.Typography.Body with
                {
                    FontSize = 13.5f,
                    Weight = isSelected ? MacFontWeight.SemiBold : MacFontWeight.Medium,
                    Color = ApplyElementOpacity(titleColor),
                    Alignment = MacTextAlignment.Start,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                canvas.DrawText(item.Title, new MacRect(leftX, rowRect.Top, titleW, rowRect.Height), titleStyle);
            }
        }

        // Subtle macOS overlay scroll thumb when results exceed viewport
        if (hasScrollbar)
        {
            float trackTop = resultsRect.Top + ResultsVerticalPadding;
            float trackH = Math.Max(16f, resultsRect.Height - ResultsVerticalPadding * 2f);
            float ratio = (float)_maxVisibleResults / _filteredItems.Count;
            float thumbH = Math.Max(22f, trackH * ratio);
            int maxScroll = Math.Max(1, _filteredItems.Count - _maxVisibleResults);
            float thumbY = trackTop + (trackH - thumbH) * ((float)_scrollOffset / maxScroll);
            MacRect thumbRect = new(resultsRect.Right - 7f, thumbY, 4f, thumbH);
            MacColor thumbColor = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.28)
                : MacColor.FromRgba(0, 0, 0, 0.24);
            canvas.DrawRoundRect(thumbRect, new MacCornerRadius(2f), new MacSolidBrush(ApplyElementOpacity(thumbColor)), squircle: false);
        }
    }

    private void RenderFooter(IMacCanvas canvas, MacTheme theme)
    {
        MacRect footerRect = new(Bounds.Left, Bounds.Bottom - FooterHeight, Bounds.Width, FooterHeight);

        MacColor footerTint = theme.IsDark
            ? MacColor.FromRgba(0, 0, 0, 0.16)
            : MacColor.FromRgba(0, 0, 0, 0.028);
        canvas.DrawRect(footerRect, new MacSolidBrush(ApplyElementOpacity(footerTint)));

        canvas.DrawLine(
            new MacPoint(footerRect.Left, footerRect.Top + 0.5f),
            new MacPoint(footerRect.Right, footerRect.Top + 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        string countText = _filteredItems.Count == 0
            ? "No results"
            : _filteredItems.Count == 1
                ? "1 command"
                : $"{_filteredItems.Count} commands";

        MacTextStyle leftStyle = theme.Typography.Subheadline with
        {
            FontSize = 11f,
            Weight = MacFontWeight.Medium,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center
        };
        canvas.DrawText(countText, new MacRect(footerRect.Left + 16f, footerRect.Top, 160f, footerRect.Height), leftStyle);

        MacTextStyle hintsStyle = leftStyle with
        {
            Color = ApplyElementOpacity(theme.TertiaryLabelColor),
            Alignment = MacTextAlignment.End
        };
        canvas.DrawText(
            "\u2191\u2193 Navigate   \u21B5 Execute   esc Dismiss",
            new MacRect(footerRect.Left + 180f, footerRect.Top, Math.Max(0f, footerRect.Width - 196f), footerRect.Height),
            hintsStyle);
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Dialog;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Command Palette";
    }

    public override string? GetAccessibilityValue() => Query;

    public override bool? GetAccessibilityExpandedState() => _isOpen;
}
