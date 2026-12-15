using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS Spotlight-inspired live typeahead autocomplete search box featuring
/// a leading search glyph, circular clear (<c>×</c>) pill, ranked prefix/substring filtering,
/// frosted <see cref="MacPopupLayer"/> suggestion menu, full single-line text editing
/// (selection, grapheme stepping, word navigation, clipboard, undo/redo, inline IME composition),
/// and complete keyboard suggestion navigation.
/// </summary>
public class MacAutoCompleteBox : MacElement
{
    private readonly List<string> _items = new();
    private readonly List<string> _filteredItems = new();
    private readonly MacSingleLineEditCore _editCore = new();
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private string _placeholder = "Search...";
    private int _maxSuggestions = 8;
    private int _minimumPrefixLength = 1;
    private bool _isDropDownOpen;
    private int _highlightedIndex = -1;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private float _maxDropDownHeight = 250f;
    private bool _suppressAutoOpen;

    private bool _isClearHovered;
    private float _scrollShift;
    private double _caretTimer;
    private bool _caretVisible = true;

    private MacSelectorDropdownPanel? _popupPanel;
    private MacPopupEntry? _popupEntry;
    private MacWindowRoot? _attachedRoot;
    private Action<MacElement?, MacElement?>? _focusChangedHandler;

    public event Action<string>? TextChanged;
    public event Action<string>? ItemSelected;
    public event Action<bool>? DropDownOpenChanged;

    public MacAutoCompleteBox(
        string placeholder = "Search...",
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _placeholder = placeholder ?? string.Empty;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.IBeam;
    }

    public IReadOnlyList<string> Items
    {
        get => _items;
        set => SetItems(value);
    }

    public IReadOnlyList<string> FilteredItems => _filteredItems;

    public string Text
    {
        get => _editCore.Text;
        set => SetTextInternal(value ?? string.Empty, allowAutoOpen: !_suppressAutoOpen);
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

    public int MaxSuggestions
    {
        get => _maxSuggestions;
        set
        {
            int clamped = Math.Max(1, value);
            if (_maxSuggestions == clamped) return;
            _maxSuggestions = clamped;
            RebuildFilteredItems();
            SyncPopupAfterFilter(autoOpen: false);
        }
    }

    public int MinimumPrefixLength
    {
        get => _minimumPrefixLength;
        set
        {
            int clamped = Math.Max(0, value);
            if (_minimumPrefixLength == clamped) return;
            _minimumPrefixLength = clamped;
            RebuildFilteredItems();
            SyncPopupAfterFilter(autoOpen: false);
        }
    }

    public bool IsDropDownOpen
    {
        get => _isDropDownOpen;
        set
        {
            if (value)
                OpenDropDown();
            else
                CloseDropDown();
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

    public float MaxDropDownHeight
    {
        get => _maxDropDownHeight;
        set
        {
            float clamped = Math.Max(60f, value);
            if (MathHelper.Approximately(_maxDropDownHeight, clamped)) return;
            _maxDropDownHeight = clamped;
            if (_popupPanel != null)
                _popupPanel.MaxPanelHeight = clamped;
        }
    }

    public int CaretIndex
    {
        get => _editCore.CaretIndex;
        set
        {
            int previousCaret = _editCore.CaretIndex;
            bool hadSelection = _editCore.HasSelection;
            _editCore.CaretIndex = value;
            if (_editCore.CaretIndex == previousCaret && hadSelection == _editCore.HasSelection)
                return;

            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    public int SelectionStart => _editCore.SelectionStart;

    public int SelectionLength => _editCore.SelectionLength;

    public bool HasSelection => _editCore.HasSelection;

    public string SelectedText => _editCore.SelectedText;

    public bool IsReadOnly
    {
        get => _editCore.IsReadOnly;
        set
        {
            if (_editCore.IsReadOnly == value) return;
            _editCore.IsReadOnly = value;
            if (value)
            {
                CancelImeCompositionIfActive();
                CloseDropDown();
            }
            InvalidateVisual();
        }
    }

    public bool IsImeComposing => _editCore.IsComposingIme;

    public string ImeCompositionText => _editCore.ImePreeditText;

    public void SelectAll()
    {
        int prevStart = _editCore.SelectionStart;
        int prevLength = _editCore.SelectionLength;
        int prevCaret = _editCore.CaretIndex;

        _editCore.SelectAll();
        if (_editCore.SelectionStart != prevStart
            || _editCore.SelectionLength != prevLength
            || _editCore.CaretIndex != prevCaret)
        {
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    public void ClearSelection()
    {
        if (!_editCore.HasSelection)
            return;

        _editCore.ClearSelection();
        EnsureCaretVisible(GetTextContentRect().Width);
        ResetCaretBlink();
        InvalidateVisual();
    }

    public bool Undo()
    {
        if (!IsEnabled || _editCore.IsReadOnly)
            return false;

        string previousText = _editCore.Text;
        int previousCaret = _editCore.CaretIndex;
        _editCore.Undo();

        bool textChanged = !string.Equals(previousText, _editCore.Text, StringComparison.Ordinal);
        if (textChanged || previousCaret != _editCore.CaretIndex)
        {
            SyncAfterEditCoreMutation(previousText, allowAutoOpen: textChanged);
            return textChanged;
        }

        return false;
    }

    public bool Redo()
    {
        if (!IsEnabled || _editCore.IsReadOnly)
            return false;

        string previousText = _editCore.Text;
        int previousCaret = _editCore.CaretIndex;
        _editCore.Redo();

        bool textChanged = !string.Equals(previousText, _editCore.Text, StringComparison.Ordinal);
        if (textChanged || previousCaret != _editCore.CaretIndex)
        {
            SyncAfterEditCoreMutation(previousText, allowAutoOpen: textChanged);
            return textChanged;
        }

        return false;
    }

    public MacAutoCompleteBox AddItem(string item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        _items.Add(item);
        RebuildFilteredItems();
        if (_isDropDownOpen)
            SyncPopupAfterFilter(autoOpen: false);
        return this;
    }

    public MacAutoCompleteBox AddItems(IEnumerable<string> items)
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        foreach (string item in items)
        {
            if (item != null)
                _items.Add(item);
        }
        RebuildFilteredItems();
        if (_isDropDownOpen)
            SyncPopupAfterFilter(autoOpen: false);
        return this;
    }

    public void SetItems(IEnumerable<string>? items)
    {
        _items.Clear();
        if (items != null)
        {
            foreach (string item in items)
            {
                if (item != null)
                    _items.Add(item);
            }
        }
        RebuildFilteredItems();
        if (_isDropDownOpen)
            SyncPopupAfterFilter(autoOpen: false);
    }

    public void ClearItems()
    {
        _items.Clear();
        _filteredItems.Clear();
        _highlightedIndex = -1;
        CloseDropDown();
        InvalidateVisual();
    }

    public void OpenDropDown()
    {
        if (!IsEnabled)
            return;

        RebuildFilteredItems();
        if (_filteredItems.Count == 0)
        {
            CloseDropDown();
            return;
        }

        if (_isDropDownOpen)
        {
            SyncPopupPanelState();
            _attachedRoot?.PopupLayer.RepositionAll();
            return;
        }

        _isDropDownOpen = true;
        _highlightedIndex = -1;

        AttachPopupToLayerIfReady();

        InvalidateVisual();
        DropDownOpenChanged?.Invoke(true);
    }

    public void CloseDropDown()
    {
        if (!_isDropDownOpen)
            return;

        _isDropDownOpen = false;
        _highlightedIndex = -1;
        DetachFocusHook();

        MacPopupEntry? entry = _popupEntry;
        MacWindowRoot? root = _attachedRoot ?? MacWindowRoot.FindFor(this);
        _popupEntry = null;
        _attachedRoot = null;

        if (entry != null && root != null && entry.IsOpen)
        {
            root.PopupLayer.Close(entry);
        }

        InvalidateVisual();
        DropDownOpenChanged?.Invoke(false);
    }

    /// <summary>
    /// Selects the suggestion at <paramref name="filteredIndex"/> in <see cref="FilteredItems"/>,
    /// commits it to <see cref="Text"/>, closes the dropdown, and raises <see cref="ItemSelected"/>.
    /// </summary>
    public void SelectSuggestion(int filteredIndex)
    {
        if (_editCore.IsReadOnly || filteredIndex < 0 || filteredIndex >= _filteredItems.Count)
            return;

        string chosen = _filteredItems[filteredIndex];
        _suppressAutoOpen = true;
        try
        {
            SetTextInternal(chosen, allowAutoOpen: false, moveCaretToEnd: true);
        }
        finally
        {
            _suppressAutoOpen = false;
        }

        CloseDropDown();
        ItemSelected?.Invoke(chosen);
    }

    private void AttachPopupToLayerIfReady()
    {
        if (!_isDropDownOpen || _popupEntry != null)
            return;

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root == null)
            return;

        EnsurePopupPanel();
        SyncPopupPanelState();
        _popupPanel!.LocalTheme = LocalTheme;

        _attachedRoot = root;
        _focusChangedHandler = (_, next) =>
        {
            if (next != null && !ReferenceEquals(next, this))
                CloseDropDown();
        };
        root.FocusManager.FocusChanged += _focusChangedHandler;

        _popupEntry = root.PopupLayer.Open(
            _popupPanel,
            Bounds,
            MacPopupPlacement.BottomStart,
            offset: 4f,
            lightDismiss: true,
            closeOnEscape: true,
            onClosed: OnPopupClosedFromLayer);
    }

    private void OnPopupClosedFromLayer()
    {
        if (!_isDropDownOpen)
            return;

        _isDropDownOpen = false;
        _highlightedIndex = -1;
        _popupEntry = null;
        DetachFocusHook();
        _attachedRoot = null;
        InvalidateVisual();
        DropDownOpenChanged?.Invoke(false);
    }

    private void DetachFocusHook()
    {
        if (_attachedRoot != null && _focusChangedHandler != null)
        {
            _attachedRoot.FocusManager.FocusChanged -= _focusChangedHandler;
        }
        _focusChangedHandler = null;
    }

    private void EnsurePopupPanel()
    {
        if (_popupPanel != null)
            return;

        _popupPanel = new MacSelectorDropdownPanel(MacDropdownItemMode.AutoComplete)
        {
            EmptyText = "No suggestions"
        };
        _popupPanel.ItemActivated += index =>
        {
            SelectSuggestion(index);
            MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(this);
        };
    }

    private void SetTextInternal(string nextText, bool allowAutoOpen, bool moveCaretToEnd = false)
    {
        string previousText = _editCore.Text;
        bool changed = !string.Equals(previousText, nextText, StringComparison.Ordinal);

        if (changed)
        {
            _editCore.SetTextProgrammatic(nextText, true);
        }

        if (moveCaretToEnd)
        {
            _editCore.CaretIndex = _editCore.Text.Length;
        }

        if (_editCore.Text.Length == 0 && !_editCore.IsComposingIme)
            _scrollShift = 0f;
        else
            EnsureCaretVisible(GetTextContentRect().Width);

        ResetCaretBlink();
        RebuildFilteredItems();
        SyncPopupAfterFilter(autoOpen: allowAutoOpen);
        InvalidateVisual();

        if (changed)
            TextChanged?.Invoke(_editCore.Text);
    }

    private void SyncAfterEditCoreMutation(string previousText, bool allowAutoOpen)
    {
        string current = _editCore.Text;
        bool textChanged = !string.Equals(previousText, current, StringComparison.Ordinal);

        if (current.Length == 0 && !_editCore.IsComposingIme)
            _scrollShift = 0f;
        else
            EnsureCaretVisible(GetTextContentRect().Width);

        ResetCaretBlink();

        if (textChanged)
        {
            RebuildFilteredItems();
            SyncPopupAfterFilter(autoOpen: allowAutoOpen);
        }

        InvalidateVisual();

        if (textChanged)
            TextChanged?.Invoke(current);
    }

    private void RebuildFilteredItems()
    {
        _filteredItems.Clear();

        string query = _editCore.Text;
        if (query.Length < _minimumPrefixLength)
        {
            _highlightedIndex = -1;
            return;
        }

        if (query.Length == 0)
        {
            int count = Math.Min(_maxSuggestions, _items.Count);
            for (int i = 0; i < count; i++)
                _filteredItems.Add(_items[i]);
        }
        else
        {
            // Rank prefix matches ahead of mid-string matches while preserving order
            var containsMatches = new List<string>();
            for (int i = 0; i < _items.Count; i++)
            {
                string candidate = _items[i];
                if (MacSelectorChrome.StartsWithIgnoreCase(candidate, query))
                {
                    _filteredItems.Add(candidate);
                    if (_filteredItems.Count >= _maxSuggestions)
                        break;
                }
                else if (MacSelectorChrome.ContainsIgnoreCase(candidate, query))
                {
                    containsMatches.Add(candidate);
                }
            }

            for (int i = 0; i < containsMatches.Count && _filteredItems.Count < _maxSuggestions; i++)
            {
                _filteredItems.Add(containsMatches[i]);
            }
        }

        if (_highlightedIndex >= _filteredItems.Count)
            _highlightedIndex = -1;
    }

    private void SyncPopupAfterFilter(bool autoOpen)
    {
        if (_filteredItems.Count == 0)
        {
            if (_isDropDownOpen)
                CloseDropDown();
            return;
        }

        if (_isDropDownOpen)
        {
            SyncPopupPanelState();
            _attachedRoot?.PopupLayer.RepositionAll();
        }
        else if (autoOpen && _editCore.Text.Length >= _minimumPrefixLength)
        {
            OpenDropDown();
        }
    }

    private void SyncPopupPanelState()
    {
        if (_popupPanel == null)
            return;

        var options = new List<MacSelectOption>(_filteredItems.Count);
        for (int i = 0; i < _filteredItems.Count; i++)
        {
            options.Add(new MacSelectOption(_filteredItems[i], _filteredItems[i]));
        }

        _popupPanel.MinPanelWidth = Math.Max(160f, Bounds.Width);
        _popupPanel.MaxPanelHeight = _maxDropDownHeight;
        _popupPanel.ItemRowHeight = EffectiveTheme.IsLiquidGlass ? 28f : 26f;
        _popupPanel.SetOptions(options);
        _popupPanel.HighlightedOptionIndex = _highlightedIndex;
        _popupPanel.EnsureHighlightedVisible();
    }

    private bool ShowClearButton => _editCore.Text.Length > 0 && !_editCore.IsReadOnly;

    private MacRect GetClearButtonRect()
    {
        float size = 15f;
        return new MacRect(
            Bounds.Right - size - 7f,
            Bounds.Y + (Bounds.Height - size) * 0.5f,
            size,
            size);
    }

    private MacRect GetTextContentRect()
    {
        float left = Bounds.X + 28f;
        float right = Bounds.Right - (ShowClearButton ? 28f : 9f);
        return new MacRect(left, Bounds.Y, Math.Max(0f, right - left), Bounds.Height);
    }

    private MacTextStyle BuildTextStyle(MacTheme theme, MacColor color)
    {
        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
        return theme.Typography.GetStyle(MacTypographyRole.Body, ApplyElementOpacity(color), MacTextAlignment.Start) with
        {
            FontSize = fontSize,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };
    }

    private IMacClipboard ResolveClipboard() =>
        MacInputHelpers.ResolveClipboard(this, _fallbackClipboard);

    private void CancelImeCompositionIfActive()
    {
        if (_editCore.IsComposingIme)
        {
            _editCore.HandleImeComposition(new MacImeCompositionEventArgs(string.Empty, 0, isActive: false, isCommitted: false));
        }
    }

    private void EnsureCaretVisible(float viewportWidth)
    {
        if (viewportWidth <= 0f || float.IsNaN(viewportWidth) || float.IsInfinity(viewportWidth))
            return;

        string display = _editCore.GetDisplayTextWithPreedit(out _, out _);
        if (display.Length == 0)
        {
            _scrollShift = 0f;
            return;
        }

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
        float caretOffsetX = _editCore.MeasureCaretOffsetX(style);
        float totalTextWidth = MacTextMetrics.MeasureSingleLineWidth(display, style);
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

    private void ResetCaretBlink()
    {
        _caretTimer = 0d;
        _caretVisible = true;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (e == null)
            return;

        bool overClear = ShowClearButton && GetClearButtonRect().Inflate(3f, 3f).Contains(e.Position);
        Cursor = overClear ? MacCursorType.Hand : MacCursorType.IBeam;
        if (_isClearHovered != overClear)
        {
            _isClearHovered = overClear;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isClearHovered)
        {
            _isClearHovered = false;
            InvalidateVisual();
        }
        Cursor = MacCursorType.IBeam;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (ShowClearButton && GetClearButtonRect().Inflate(3f, 3f).Contains(e.Position))
        {
            _isClearHovered = false;
            Cursor = MacCursorType.IBeam;
            CancelImeCompositionIfActive();
            SetTextInternal(string.Empty, allowAutoOpen: false, moveCaretToEnd: false);
            _editCore.CaretIndex = 0;
            CloseDropDown();
            e.Handled = true;
            return;
        }

        CancelImeCompositionIfActive();

        MacRect textRect = GetTextContentRect();
        MacTextStyle style = BuildTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
        if (e.ClickCount >= 3)
        {
            _editCore.SelectAll();
        }
        else
        {
            float localX = Math.Max(0f, e.Position.X - textRect.X + _scrollShift);
            _editCore.SetCaretFromPoint(localX, style);
        }

        EnsureCaretVisible(textRect.Width);
        ResetCaretBlink();

        if (!_editCore.IsReadOnly
            && _editCore.Text.Length >= _minimumPrefixLength
            && _filteredItems.Count > 0
            && !_isDropDownOpen)
        {
            OpenDropDown();
        }

        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (e == null || !IsEnabled || _editCore.IsReadOnly || string.IsNullOrEmpty(e.Text))
            return;

        string previousText = _editCore.Text;
        _editCore.HandleTextInput(e);

        if (!string.Equals(previousText, _editCore.Text, StringComparison.Ordinal))
        {
            e.Handled = true;
            SyncAfterEditCoreMutation(previousText, allowAutoOpen: true);
        }
        else if (e.Handled)
        {
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    public override void OnImeComposition(MacImeCompositionEventArgs e)
    {
        if (e == null || !IsEnabled || _editCore.IsReadOnly)
            return;

        string previousText = _editCore.Text;
        _editCore.HandleImeComposition(e);
        e.Handled = true;

        bool textChanged = !string.Equals(previousText, _editCore.Text, StringComparison.Ordinal);
        if (textChanged)
        {
            SyncAfterEditCoreMutation(previousText, allowAutoOpen: true);
        }
        else
        {
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (_editCore.IsComposingIme)
        {
            string prevImeText = _editCore.Text;
            _editCore.HandleKeyDown(e, ResolveClipboard());
            e.Handled = true;
            SyncAfterEditCoreMutation(prevImeText, allowAutoOpen: false);
            return;
        }

        switch (e.Key)
        {
            case MacKey.Down:
                if (!_isDropDownOpen)
                {
                    if (_filteredItems.Count > 0)
                    {
                        OpenDropDown();
                        _highlightedIndex = 0;
                        if (_popupPanel != null)
                            _popupPanel.HighlightedOptionIndex = 0;
                        InvalidateVisual();
                    }
                }
                else if (_filteredItems.Count > 0)
                {
                    _highlightedIndex = _highlightedIndex < 0
                        ? 0
                        : Math.Min(_filteredItems.Count - 1, _highlightedIndex + 1);
                    if (_popupPanel != null)
                        _popupPanel.HighlightedOptionIndex = _highlightedIndex;
                    InvalidateVisual();
                }
                e.Handled = true;
                return;

            case MacKey.Up:
                if (_isDropDownOpen && _filteredItems.Count > 0)
                {
                    _highlightedIndex = _highlightedIndex < 0
                        ? _filteredItems.Count - 1
                        : Math.Max(0, _highlightedIndex - 1);
                    if (_popupPanel != null)
                        _popupPanel.HighlightedOptionIndex = _highlightedIndex;
                    InvalidateVisual();
                }
                e.Handled = true;
                return;

            case MacKey.Enter:
                if (_isDropDownOpen && _filteredItems.Count > 0)
                {
                    int targetIndex = _highlightedIndex >= 0 && _highlightedIndex < _filteredItems.Count
                        ? _highlightedIndex
                        : 0;
                    SelectSuggestion(targetIndex);
                }
                e.Handled = true;
                return;

            case MacKey.Escape:
                if (_isDropDownOpen)
                {
                    CloseDropDown();
                }
                else if (IsFocused)
                {
                    MacInputHelpers.ClearFocusOnce(this);
                }
                e.Handled = true;
                return;
        }

        string previousText = _editCore.Text;
        int previousCaret = _editCore.CaretIndex;
        int previousSelectionStart = _editCore.SelectionStart;
        int previousSelectionLength = _editCore.SelectionLength;
        bool wasComposing = _editCore.IsComposingIme;

        _editCore.HandleKeyDown(e, ResolveClipboard());

        bool textChanged = !string.Equals(previousText, _editCore.Text, StringComparison.Ordinal);
        bool stateChanged = textChanged
            || previousCaret != _editCore.CaretIndex
            || previousSelectionStart != _editCore.SelectionStart
            || previousSelectionLength != _editCore.SelectionLength
            || wasComposing != _editCore.IsComposingIme;

        if (stateChanged || e.Handled)
        {
            e.Handled = true;
            SyncAfterEditCoreMutation(previousText, allowAutoOpen: textChanged);
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (isFocused)
        {
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            if (!_editCore.IsReadOnly && _minimumPrefixLength == 0 && _filteredItems.Count > 0 && !_isDropDownOpen)
                OpenDropDown();
        }
        else
        {
            _caretVisible = false;
            CancelImeCompositionIfActive();
        }

        InvalidateVisual();
    }

    public override bool SupportsInlineImeComposition => true;

    public override bool IsAcceptingTextInput => IsEnabled;

    public override bool HasActiveAnimation => (IsFocused && IsEnabled && !_editCore.IsReadOnly) || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        (IsFocused && IsEnabled && !_editCore.IsReadOnly) ? ComputePeriodicWakeDelay(_caretTimer, 0.53) : (double?)null;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!IsFocused || !IsEnabled || _editCore.IsReadOnly || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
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

    public override MacRect? GetImeCaretRect()
    {
        if (!IsFocused || !IsEnabled || _editCore.IsReadOnly || Bounds.IsEmpty)
            return null;

        MacRect textRect = GetTextContentRect();
        if (textRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
        string display = _editCore.GetDisplayTextWithPreedit(out _, out _);
        float caretOffsetX = display.Length > 0
            ? _editCore.MeasureCaretOffsetX(style)
            : 0.5f;
        float totalTextWidth = display.Length > 0
            ? MacTextMetrics.MeasureSingleLineWidth(display, style)
            : 0f;
        EnsureCaretVisibleCore(textRect.Width, caretOffsetX, totalTextWidth);

        float caretX = MathHelper.Clamp(textRect.X + caretOffsetX - _scrollShift, textRect.Left, textRect.Right);
        float caretH = Math.Min(Math.Max(1f, textRect.Height - 8f), style.FontSize * 1.25f);
        float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
        return new MacRect(caretX, caretY, 1.5f, Math.Max(1f, caretH));
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float h = MacSelectorChrome.GetSelectorHeight(_controlSize);
        float w = float.IsInfinity(availableSize.Width) ? 240f : availableSize.Width;
        return new MacSize(Math.Max(120f, w), h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        EnsureCaretVisible(GetTextContentRect().Width);
        if (_isDropDownOpen)
        {
            if (_popupEntry == null)
            {
                AttachPopupToLayerIfReady();
            }
            else
            {
                _popupEntry.Anchor = bounds;
                if (_popupPanel != null)
                    _popupPanel.MinPanelWidth = Math.Max(160f, bounds.Width);
                _attachedRoot?.PopupLayer.RepositionAll();
            }
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass
            ? Bounds.Height * 0.5f
            : Math.Min(Bounds.Height * 0.5f, 8f);

        MacSelectorChrome.DrawInputWell(
            canvas,
            Bounds,
            radius,
            theme,
            IsFocused || _isDropDownOpen,
            IsEnabled,
            ApplyElementOpacity,
            IsHovered);

        // Leading search magnifying glass glyph
        float iconSize = 13.5f;
        MacRect searchIconRect = new(
            Bounds.X + 8.5f,
            Bounds.Y + (Bounds.Height - iconSize) * 0.5f,
            iconSize,
            iconSize);

        MacGlyphPaths.DrawGlyph(
            canvas,
            MacIconGlyph.Search,
            searchIconRect,
            ApplyElementOpacity(IsFocused || _isDropDownOpen ? theme.AccentColor : theme.SecondaryLabelColor),
            1.6f);

        // Selection highlight, text / IME pre-edit / placeholder, and blinking caret
        MacRect textRect = GetTextContentRect();
        if (!textRect.IsEmpty)
        {
            canvas.Save();
            try
            {
                canvas.ClipRect(textRect.Inflate(1f, 0f));

                string display = _editCore.GetDisplayTextWithPreedit(out int preeditStart, out int preeditLength);
                bool hasPreedit = _editCore.IsComposingIme && preeditLength > 0 && display.Length > 0;

                if (display.Length > 0)
                {
                    MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
                    float caretOffsetX = _editCore.MeasureCaretOffsetX(style);
                    float totalTextWidth = MacInputHelpers.MeasureLineWidth(canvas, display, style);
                    EnsureCaretVisibleCore(textRect.Width, caretOffsetX, totalTextWidth);
                    float scrollShift = _scrollShift;

                    // Translucent macOS selection highlight behind selected characters (hidden while replacing with IME pre-edit)
                    if (!hasPreedit && _editCore.HasSelection)
                    {
                        int selStart = MathHelper.Clamp(_editCore.SelectionStart, 0, display.Length);
                        int selEnd = MathHelper.Clamp(selStart + Math.Max(0, _editCore.SelectionLength), selStart, display.Length);
                        if (selEnd > selStart)
                        {
                            float selStartX = MacInputHelpers.MeasurePrefixWidth(canvas, display, selStart, style);
                            float selEndX = MacInputHelpers.MeasurePrefixWidth(canvas, display, selEnd, style);
                            float selLeftX = Math.Min(selStartX, selEndX);
                            float selRightX = Math.Max(selStartX, selEndX);
                            float selW = Math.Max(2f, selRightX - selLeftX);
                            float selH = Math.Min(Math.Max(1f, textRect.Height - 6f), style.FontSize * 1.32f);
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
                    }

                    MacRect shiftedRect = new(
                        textRect.X - scrollShift,
                        textRect.Y,
                        Math.Max(textRect.Width + scrollShift, totalTextWidth) + 8f,
                        textRect.Height);
                    canvas.DrawText(display, shiftedRect, style);

                    // Crisp inline IME pre-edit composition underline (with clause-aware emphasis when provided)
                    if (hasPreedit)
                    {
                        int compStart = MathHelper.Clamp(preeditStart, 0, display.Length);
                        int compEnd = MathHelper.Clamp(compStart + preeditLength, compStart, display.Length);
                        if (compEnd > compStart)
                        {
                            float textBandH = Math.Min(Math.Max(1f, textRect.Height - 6f), style.FontSize * 1.2f);
                            float underlineY = textRect.Y + (textRect.Height + textBandH) * 0.5f;
                            DrawImePreeditUnderline(canvas, display, compStart, compEnd, style, textRect, scrollShift, underlineY, theme);
                        }
                    }

                    if (IsFocused && _caretVisible && IsEnabled && !_editCore.IsReadOnly && (!_editCore.HasSelection || hasPreedit))
                    {
                        float caretX = textRect.X + caretOffsetX - scrollShift;
                        float caretH = Math.Min(Math.Max(1f, textRect.Height - 8f), style.FontSize * 1.25f);
                        float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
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
                    _scrollShift = 0f;
                    if (!string.IsNullOrEmpty(_placeholder))
                    {
                        MacTextStyle phStyle = BuildTextStyle(theme, theme.TertiaryLabelColor);
                        canvas.DrawText(_placeholder, textRect, phStyle);
                    }

                    if (IsFocused && _caretVisible && IsEnabled && !_editCore.IsReadOnly)
                    {
                        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
                        float caretH = Math.Min(Math.Max(1f, textRect.Height - 8f), fontSize * 1.25f);
                        float caretY = textRect.Y + (textRect.Height - caretH) * 0.5f;
                        canvas.DrawLine(
                            new MacPoint(textRect.X + 0.5f, caretY),
                            new MacPoint(textRect.X + 0.5f, caretY + caretH),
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

        // Trailing circular clear (×) pill button
        if (ShowClearButton)
        {
            MacSelectorChrome.DrawClearPill(
                canvas,
                GetClearButtonRect(),
                theme,
                _isClearHovered,
                ApplyElementOpacity);
        }
    }

    private void DrawImePreeditUnderline(
        IMacCanvas canvas,
        string display,
        int compStart,
        int compEnd,
        MacTextStyle style,
        MacRect textRect,
        float scrollShift,
        float underlineY,
        MacTheme theme)
    {
        IReadOnlyList<MacImeClauseSpan>? clauses = _editCore.ImeClauses;
        if (clauses != null && clauses.Count > 0)
        {
            bool drewAny = false;
            for (int i = 0; i < clauses.Count; i++)
            {
                MacImeClauseSpan clause = clauses[i];
                if (clause.Length <= 0)
                    continue;

                int cStart = MathHelper.Clamp(compStart + Math.Max(0, clause.StartIndex), compStart, compEnd);
                int cEnd = MathHelper.Clamp(cStart + clause.Length, cStart, compEnd);
                if (cEnd <= cStart)
                    continue;

                float cStartX = MacInputHelpers.MeasurePrefixWidth(canvas, display, cStart, style);
                float cEndX = MacInputHelpers.MeasurePrefixWidth(canvas, display, cEnd, style);
                float cLeftX = Math.Min(cStartX, cEndX);
                float cRightX = Math.Max(cLeftX + 2f, Math.Max(cStartX, cEndX));

                bool isTarget = clause.Attribute == MacImeClauseAttribute.TargetConverted
                    || clause.Attribute == MacImeClauseAttribute.TargetNotConverted;

                MacColor clauseColor = clause.Attribute == MacImeClauseAttribute.InputError
                    ? MacInputHelpers.ResolveValidationErrorColor(theme)
                    : isTarget
                        ? theme.AccentColor
                        : theme.AccentColor.WithOpacity(theme.IsDark ? 0.65 : 0.55);

                float strokeWidth = isTarget ? 2.0f : 1.25f;
                canvas.DrawLine(
                    new MacPoint(textRect.X + cLeftX - scrollShift, underlineY),
                    new MacPoint(textRect.X + cRightX - scrollShift, underlineY),
                    ApplyElementOpacity(clauseColor),
                    strokeWidth,
                    roundCap: true);
                drewAny = true;
            }

            if (drewAny)
                return;
        }

        float compStartX = MacInputHelpers.MeasurePrefixWidth(canvas, display, compStart, style);
        float compEndX = MacInputHelpers.MeasurePrefixWidth(canvas, display, compEnd, style);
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

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ComboBox;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(_placeholder))
            return _placeholder;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Auto Complete";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => Text;

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isDropDownOpen;

    /// <inheritdoc />
    public override bool GetAccessibilityReadOnlyState() => IsReadOnly;
}
