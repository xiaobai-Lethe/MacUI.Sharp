using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS editable combo box inspired by Devolutions <c>EditableComboBox</c> and AppKit <c>NSComboBox</c>:
/// combines a recessed macOS text input well backed by <see cref="MacSingleLineEditCore"/> (selection, grapheme stepping,
/// word navigation, clipboard, undo/redo, and inline IME composition) with a trailing dropdown chevron trigger, allowing
/// users to either type arbitrary text freely or pick from a live-filtered frosted <see cref="MacPopupLayer"/> dropdown list.
/// </summary>
public class MacEditableComboBox : MacElement
{
    private readonly List<MacSelectOption> _items = new();
    private readonly List<MacSelectOption> _filteredItems = new();
    private readonly MacSingleLineEditCore _editCore = new();
    private readonly IMacClipboard _fallbackClipboard = new InMemoryClipboard();

    private string _lastSyncedText = string.Empty;
    private string _placeholder = "Type or select...";
    private MacSelectOption? _selectedOption;
    private int _highlightedIndex = -1;
    private bool _isOpen;
    private bool _filterOnType = true;
    private bool _isFilteringActive;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private float _maxDropDownHeight = 240f;

    private bool _isTriggerHovered;
    private bool _isTriggerPressed;
    private bool _isSelectingWithPointer;
    private float _scrollShift;
    private double _caretTimer;
    private bool _caretVisible = true;
    private bool _suppressEditCoreEvents;

    private MacSelectorDropdownPanel? _popupPanel;
    private MacPopupEntry? _popupEntry;
    private MacWindowRoot? _attachedRoot;
    private Action<MacElement?, MacElement?>? _focusChangedHandler;

    public event Action<string>? TextChanged;
    public event Action<MacSelectOption?>? SelectionChanged;
    public event Action<string>? Submitted;
    public event Action<bool>? OpenChanged;

    public MacEditableComboBox(
        string placeholder = "Type or select...",
        Theme.ControlSize controlSize = Theme.ControlSize.Regular)
    {
        _placeholder = placeholder ?? string.Empty;
        _controlSize = controlSize;
        IsFocusable = true;
        Cursor = MacCursorType.IBeam;

        _editCore.TextChanged += OnEditCoreTextChanged;
        _editCore.StateChanged += OnEditCoreStateChanged;
    }

    public IReadOnlyList<MacSelectOption> Items
    {
        get => _items;
        set => SetItems(value);
    }

    public IReadOnlyList<MacSelectOption> FilteredItems => _filteredItems;

    public string Text
    {
        get => _editCore.Text;
        set => SetTextInternal(value ?? string.Empty, explicitSelection: null, hasExplicitSelection: false);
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

    public MacSelectOption? SelectedOption
    {
        get => _selectedOption;
        set
        {
            if (value == null)
            {
                if (_selectedOption == null) return;
                _selectedOption = null;
                SyncPopupSelection();
                InvalidateVisual();
                SelectionChanged?.Invoke(null);
                return;
            }

            if (!value.IsEnabled)
                return;

            SetTextInternal(value.Label, explicitSelection: value, hasExplicitSelection: true);
        }
    }

    public int SelectedIndex
    {
        get
        {
            if (_selectedOption == null)
                return -1;
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Value, _selectedOption.Value, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }
        set
        {
            if (value < 0 || value >= _items.Count)
            {
                SelectedOption = null;
                return;
            }

            Select(value);
        }
    }

    public string? SelectedValue
    {
        get => _selectedOption?.Value;
        set
        {
            if (value == null)
            {
                SelectedOption = null;
                return;
            }

            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Value, value, StringComparison.Ordinal) && _items[i].IsEnabled)
                {
                    Select(i);
                    return;
                }
            }

            SelectedOption = null;
        }
    }

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (value)
                OpenDropDown();
            else
                CloseDropDown();
        }
    }

    public bool FilterOnType
    {
        get => _filterOnType;
        set
        {
            if (_filterOnType == value) return;
            _filterOnType = value;
            RebuildFilteredItems();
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
            int clamped = MathHelper.Clamp(value, 0, _editCore.Text.Length);
            if (_editCore.CaretIndex == clamped && !_editCore.HasSelection)
                return;

            _suppressEditCoreEvents = true;
            try
            {
                _editCore.CaretIndex = clamped;
                _editCore.ClearSelection();
            }
            finally
            {
                _suppressEditCoreEvents = false;
            }

            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    public int SelectionStart => _editCore.SelectionStart;

    public int SelectionLength => _editCore.SelectionLength;

    public bool HasSelection => _editCore.HasSelection;

    public string SelectedText => _editCore.SelectedText;

    public bool CanUndo => _editCore.CanUndo;

    public bool CanRedo => _editCore.CanRedo;

    /// <summary>
    /// When <see langword="true"/>, blocks interactive text modification while still allowing focus,
    /// caret navigation, text selection, and clipboard copy.
    /// </summary>
    public bool IsReadOnly
    {
        get => _editCore.IsReadOnly;
        set
        {
            if (_editCore.IsReadOnly == value)
                return;

            _editCore.IsReadOnly = value;
            if (value)
                CancelImeCompositionIfActive();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Indicates whether a native IME composition session is currently active in this combo box.
    /// </summary>
    public bool IsImeComposing => _editCore.IsComposingIme;

    /// <summary>
    /// Current in-progress native IME pre-edit composition string, or empty when not composing.
    /// </summary>
    public string ImeCompositionText => _editCore.ImePreeditText;

    public void SelectAll()
    {
        _editCore.SelectAll();
        EnsureCaretVisible(GetTextContentRect().Width);
        ResetCaretBlink();
        InvalidateVisual();
    }

    public void ClearSelection()
    {
        _editCore.ClearSelection();
        ResetCaretBlink();
        InvalidateVisual();
    }

    public bool Undo()
    {
        if (!IsEnabled || IsReadOnly)
            return false;

        bool applied = _editCore.Undo();
        if (applied)
        {
            SyncFromEditCoreIfTextChanged();
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
        }

        return applied;
    }

    public bool Redo()
    {
        if (!IsEnabled || IsReadOnly)
            return false;

        bool applied = _editCore.Redo();
        if (applied)
        {
            SyncFromEditCoreIfTextChanged();
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
        }

        return applied;
    }

    public void Copy()
    {
        _editCore.Copy(ResolveClipboard());
    }

    public void Cut()
    {
        if (!IsEnabled || IsReadOnly)
            return;

        if (_editCore.Cut(ResolveClipboard()))
            SyncFromEditCoreIfTextChanged();
    }

    public void Paste()
    {
        if (!IsEnabled || IsReadOnly)
            return;

        if (_editCore.Paste(ResolveClipboard()))
            SyncFromEditCoreIfTextChanged();
    }

    public MacEditableComboBox AddItem(MacSelectOption option)
    {
        if (option == null) throw new ArgumentNullException(nameof(option));
        _items.Add(option);
        RebuildFilteredItems();
        InvalidateVisual();
        return this;
    }

    public MacEditableComboBox AddItem(
        string value,
        string label,
        string? group = null,
        MacIconGlyph icon = MacIconGlyph.None,
        bool isEnabled = true) =>
        AddItem(new MacSelectOption(value, label, group, icon, isEnabled));

    public MacEditableComboBox AddItems(IEnumerable<MacSelectOption> options)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));
        foreach (MacSelectOption option in options)
        {
            if (option != null)
                _items.Add(option);
        }
        RebuildFilteredItems();
        InvalidateVisual();
        return this;
    }

    public void SetItems(IEnumerable<MacSelectOption>? options)
    {
        _items.Clear();
        if (options != null)
        {
            foreach (MacSelectOption option in options)
            {
                if (option != null)
                    _items.Add(option);
            }
        }

        MacSelectOption? prevSelection = _selectedOption;
        _selectedOption = FindMatchingOptionByText(_editCore.Text);
        RebuildFilteredItems();
        InvalidateVisual();

        if (!Equals(prevSelection, _selectedOption))
            SelectionChanged?.Invoke(_selectedOption);
    }

    public void ClearItems()
    {
        bool hadSelection = _selectedOption != null;
        _items.Clear();
        _filteredItems.Clear();
        _selectedOption = null;
        _highlightedIndex = -1;
        CloseDropDown();
        InvalidateVisual();

        if (hadSelection)
            SelectionChanged?.Invoke(null);
    }

    /// <summary>
    /// Selects the item at <paramref name="index"/> in <see cref="Items"/>, updates <see cref="Text"/>,
    /// and closes the dropdown.
    /// </summary>
    public void Select(int index)
    {
        if (index < 0 || index >= _items.Count || !_items[index].IsEnabled)
            return;

        SelectOption(_items[index]);
    }

    /// <summary>
    /// Selects a specific <see cref="MacSelectOption"/>, populates <see cref="Text"/>, and closes the dropdown.
    /// </summary>
    public void SelectOption(MacSelectOption option)
    {
        if (option == null || !option.IsEnabled)
            return;

        _isFilteringActive = false;
        SetTextInternal(option.Label, explicitSelection: option, hasExplicitSelection: true);
        _suppressEditCoreEvents = true;
        try
        {
            _editCore.CaretIndex = _editCore.Text.Length;
            _editCore.ClearSelection();
        }
        finally
        {
            _suppressEditCoreEvents = false;
        }

        EnsureCaretVisible(GetTextContentRect().Width);
        CloseDropDown();
    }

    public void OpenDropDown()
    {
        OpenDropDownInternal(filterByCurrentText: _isFilteringActive);
    }

    public void CloseDropDown()
    {
        if (!_isOpen)
            return;

        _isOpen = false;
        _isFilteringActive = false;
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
        OpenChanged?.Invoke(false);
    }

    private void OpenDropDownInternal(bool filterByCurrentText)
    {
        if (!IsEnabled)
            return;

        _isFilteringActive = filterByCurrentText && _filterOnType;
        RebuildFilteredItems();

        if (_isOpen)
        {
            SyncPopupPanelState();
            _attachedRoot?.PopupLayer.RepositionAll();
            return;
        }

        _isOpen = true;
        _highlightedIndex = FindSelectedFilteredIndex();
        if (_highlightedIndex < 0)
            _highlightedIndex = FindFirstEnabledFilteredIndex();

        AttachPopupToLayerIfReady();

        InvalidateVisual();
        OpenChanged?.Invoke(true);
    }

    private void AttachPopupToLayerIfReady()
    {
        if (!_isOpen || _popupEntry != null)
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
        if (!_isOpen)
            return;

        _isOpen = false;
        _isFilteringActive = false;
        _popupEntry = null;
        DetachFocusHook();
        _attachedRoot = null;
        InvalidateVisual();
        OpenChanged?.Invoke(false);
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

        _popupPanel = new MacSelectorDropdownPanel(MacDropdownItemMode.SingleCheckmark)
        {
            EmptyText = "No matching items"
        };
        _popupPanel.ItemActivated += filteredIndex =>
        {
            if (filteredIndex >= 0 && filteredIndex < _filteredItems.Count)
            {
                SelectOption(_filteredItems[filteredIndex]);
                MacWindowRoot.FindFor(this)?.FocusManager.SetFocus(this);
            }
        };
    }

    private void OnEditCoreTextChanged(string nextText)
    {
        if (_suppressEditCoreEvents)
            return;

        ApplyObservedUserTextChange(nextText ?? string.Empty);
    }

    private void OnEditCoreStateChanged()
    {
        if (_suppressEditCoreEvents)
            return;

        EnsureCaretVisible(GetTextContentRect().Width);
        ResetCaretBlink();
        InvalidateVisual();
    }

    private void SyncFromEditCoreIfTextChanged()
    {
        string current = _editCore.Text;
        if (!string.Equals(_lastSyncedText, current, StringComparison.Ordinal))
        {
            ApplyObservedUserTextChange(current);
        }
    }

    private void ApplyObservedUserTextChange(string nextText)
    {
        if (string.Equals(_lastSyncedText, nextText, StringComparison.Ordinal))
            return;

        _lastSyncedText = nextText;
        MacSelectOption? nextSelection = FindMatchingOptionByText(nextText);
        bool selectionChanged = !Equals(_selectedOption, nextSelection);
        _selectedOption = nextSelection;
        ResetCaretBlink();

        _isFilteringActive = _filterOnType && nextText.Length > 0;
        RebuildFilteredItems();

        if (_filterOnType)
        {
            if (nextText.Length > 0 && _filteredItems.Count > 0)
            {
                if (!_isOpen)
                {
                    OpenDropDownInternal(filterByCurrentText: true);
                }
                else
                {
                    _highlightedIndex = FindFirstEnabledFilteredIndex();
                    SyncPopupPanelState();
                    _attachedRoot?.PopupLayer.RepositionAll();
                }
            }
            else if (_isOpen)
            {
                _highlightedIndex = FindFirstEnabledFilteredIndex();
                SyncPopupPanelState();
                _attachedRoot?.PopupLayer.RepositionAll();
            }
        }
        else if (_isOpen)
        {
            SyncPopupPanelState();
            _attachedRoot?.PopupLayer.RepositionAll();
        }

        if (nextText.Length == 0)
            _scrollShift = 0f;
        else
            EnsureCaretVisible(GetTextContentRect().Width);

        InvalidateVisual();

        TextChanged?.Invoke(nextText);
        if (selectionChanged)
            SelectionChanged?.Invoke(_selectedOption);
    }

    private void SetTextInternal(
        string nextText,
        MacSelectOption? explicitSelection,
        bool hasExplicitSelection)
    {
        string currentText = _editCore.Text;
        bool textChanged = !string.Equals(currentText, nextText, StringComparison.Ordinal);
        MacSelectOption? nextSelection = hasExplicitSelection
            ? explicitSelection
            : FindMatchingOptionByText(nextText);
        bool selectionChanged = !Equals(_selectedOption, nextSelection);

        if (textChanged || hasExplicitSelection || _editCore.IsComposingIme)
        {
            _suppressEditCoreEvents = true;
            try
            {
                _editCore.SetTextProgrammatic(nextText, true);
            }
            finally
            {
                _suppressEditCoreEvents = false;
            }
        }

        string appliedText = _editCore.Text;
        _lastSyncedText = appliedText;
        _selectedOption = nextSelection;
        ResetCaretBlink();

        if (hasExplicitSelection)
        {
            _isFilteringActive = false;
        }
        else
        {
            _isFilteringActive = _filterOnType && appliedText.Length > 0;
        }

        RebuildFilteredItems();

        if (_isOpen)
        {
            SyncPopupPanelState();
            _attachedRoot?.PopupLayer.RepositionAll();
        }

        if (appliedText.Length == 0)
            _scrollShift = 0f;
        else
            EnsureCaretVisible(GetTextContentRect().Width);

        InvalidateVisual();

        if (textChanged)
            TextChanged?.Invoke(appliedText);
        if (selectionChanged)
            SelectionChanged?.Invoke(_selectedOption);
    }

    private MacSelectOption? FindMatchingOptionByText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return null;

        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsEnabled && string.Equals(_items[i].Label, text, StringComparison.Ordinal))
                return _items[i];
        }

        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsEnabled && string.Equals(_items[i].Label, text, StringComparison.OrdinalIgnoreCase))
                return _items[i];
        }

        return null;
    }

    private void RebuildFilteredItems()
    {
        _filteredItems.Clear();
        string currentText = _editCore.Text;
        bool filter = _isFilteringActive && _filterOnType && !string.IsNullOrEmpty(currentText);

        for (int i = 0; i < _items.Count; i++)
        {
            MacSelectOption opt = _items[i];
            if (!filter ||
                MacSelectorChrome.ContainsIgnoreCase(opt.Label, currentText) ||
                MacSelectorChrome.ContainsIgnoreCase(opt.Value, currentText))
            {
                _filteredItems.Add(opt);
            }
        }

        if (_highlightedIndex >= _filteredItems.Count)
            _highlightedIndex = FindFirstEnabledFilteredIndex();

        SyncPopupSelection();
    }

    private void SyncPopupSelection()
    {
        if (_popupPanel == null)
            return;

        _popupPanel.SetOptions(_filteredItems);
        _popupPanel.SelectedOptionIndex = FindSelectedFilteredIndex();
        _popupPanel.HighlightedOptionIndex = _highlightedIndex;
    }

    private void SyncPopupPanelState()
    {
        if (_popupPanel == null)
            return;

        _popupPanel.MinPanelWidth = Math.Max(150f, Bounds.Width);
        _popupPanel.MaxPanelHeight = _maxDropDownHeight;
        _popupPanel.ItemRowHeight = EffectiveTheme.IsLiquidGlass ? 28f : 26f;
        _popupPanel.SetOptions(_filteredItems);
        _popupPanel.SelectedOptionIndex = FindSelectedFilteredIndex();
        _popupPanel.HighlightedOptionIndex = _highlightedIndex;
        _popupPanel.EnsureHighlightedVisible();
    }

    private int FindSelectedFilteredIndex()
    {
        if (_selectedOption == null)
            return -1;

        for (int i = 0; i < _filteredItems.Count; i++)
        {
            if (string.Equals(_filteredItems[i].Value, _selectedOption.Value, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    private int FindFirstEnabledFilteredIndex()
    {
        for (int i = 0; i < _filteredItems.Count; i++)
        {
            if (_filteredItems[i].IsEnabled)
                return i;
        }
        return -1;
    }

    private int FindNextEnabledFilteredIndex(int from, int step)
    {
        if (_filteredItems.Count == 0)
            return -1;

        int cursor = from < 0
            ? (step > 0 ? 0 : _filteredItems.Count - 1)
            : from + step;

        while (cursor >= 0 && cursor < _filteredItems.Count)
        {
            if (_filteredItems[cursor].IsEnabled)
                return cursor;
            cursor += step;
        }

        return from >= 0 && from < _filteredItems.Count && _filteredItems[from].IsEnabled ? from : -1;
    }

    private MacRect GetTriggerButtonRect()
    {
        float inset = _controlSize == Theme.ControlSize.Mini ? 2f : 2.5f;
        float triggerW = _controlSize switch
        {
            Theme.ControlSize.Mini => 18f,
            Theme.ControlSize.Small => 21f,
            Theme.ControlSize.Regular => 24f,
            Theme.ControlSize.Large => 28f,
            _ => 24f
        };

        float h = Math.Max(0f, Bounds.Height - inset * 2f);
        return new MacRect(Bounds.Right - inset - triggerW, Bounds.Y + inset, triggerW, h);
    }

    private MacRect GetTextContentRect()
    {
        MacRect trigger = GetTriggerButtonRect();
        float left = Bounds.X + 9f;
        float right = Math.Max(left, trigger.Left - 6f);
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
            _editCore.ClearImeComposition();
    }

    private void EnsureCaretVisible(float viewportWidth)
    {
        if (viewportWidth <= 0f || float.IsNaN(viewportWidth) || float.IsInfinity(viewportWidth))
            return;

        string displayText = _editCore.GetDisplayTextWithPreedit(out _, out _);
        if (displayText.Length == 0)
        {
            _scrollShift = 0f;
            return;
        }

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
        float caretOffsetX = _editCore.MeasureCaretOffsetX(style);
        float totalTextWidth = MacTextMetrics.MeasureSingleLineWidth(displayText, style);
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

        if (_isSelectingWithPointer && IsEnabled)
        {
            MacRect textRect = GetTextContentRect();
            MacTextStyle style = BuildTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
            float localX = e.Position.X - textRect.X + _scrollShift;
            _editCore.SetCaretFromPoint(localX, style, extendSelection: true);
            EnsureCaretVisible(textRect.Width);
            ResetCaretBlink();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        bool overTrigger = GetTriggerButtonRect().Inflate(1.5f, 1.5f).Contains(e.Position);
        Cursor = overTrigger ? MacCursorType.Hand : MacCursorType.IBeam;
        if (_isTriggerHovered != overTrigger)
        {
            _isTriggerHovered = overTrigger;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isTriggerHovered)
        {
            _isTriggerHovered = false;
            InvalidateVisual();
        }
        Cursor = MacCursorType.IBeam;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (GetTriggerButtonRect().Inflate(1.5f, 1.5f).Contains(e.Position))
        {
            _isSelectingWithPointer = false;
            _isTriggerPressed = true;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        CancelImeCompositionIfActive();

        MacRect textRect = GetTextContentRect();
        if (e.ClickCount >= 2)
        {
            _isSelectingWithPointer = false;
            _editCore.SelectAll();
        }
        else
        {
            _isSelectingWithPointer = true;
            MacTextStyle style = BuildTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
            float localX = e.Position.X - textRect.X + _scrollShift;
            _editCore.SetCaretFromPoint(localX, style, extendSelection: MacInputHelpers.HasShiftModifier(e.Modifiers));
        }

        EnsureCaretVisible(textRect.Width);
        ResetCaretBlink();
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isSelectingWithPointer)
        {
            _isSelectingWithPointer = false;
            if (e != null)
                e.Handled = true;
            return;
        }

        if (e == null || !_isTriggerPressed)
            return;

        _isTriggerPressed = false;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && GetTriggerButtonRect().Inflate(2.5f, 2.5f).Contains(e.Position))
        {
            if (_isOpen)
                CloseDropDown();
            else
                OpenDropDownInternal(filterByCurrentText: false);
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _isTriggerPressed || _isSelectingWithPointer;
        _isTriggerPressed = false;
        _isSelectingWithPointer = false;
        if (changed)
            InvalidateVisual();
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (e == null || !IsEnabled || IsReadOnly || string.IsNullOrEmpty(e.Text))
            return;

        _editCore.HandleTextInput(e);
        SyncFromEditCoreIfTextChanged();
    }

    public override void OnImeComposition(MacImeCompositionEventArgs e)
    {
        if (e == null || !IsEnabled || IsReadOnly)
            return;

        _editCore.HandleImeComposition(e);
        SyncFromEditCoreIfTextChanged();
        EnsureCaretVisible(GetTextContentRect().Width);
        ResetCaretBlink();
        InvalidateVisual();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || !IsEnabled)
            return;

        if (_editCore.IsComposingIme)
        {
            _editCore.HandleKeyDown(e, ResolveClipboard());
            SyncFromEditCoreIfTextChanged();
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case MacKey.Down:
                if (!_isOpen)
                {
                    OpenDropDownInternal(filterByCurrentText: _isFilteringActive);
                }
                else
                {
                    _highlightedIndex = FindNextEnabledFilteredIndex(_highlightedIndex, +1);
                    if (_popupPanel != null)
                        _popupPanel.HighlightedOptionIndex = _highlightedIndex;
                    InvalidateVisual();
                }
                e.Handled = true;
                return;

            case MacKey.Up:
                if (!_isOpen)
                {
                    OpenDropDownInternal(filterByCurrentText: _isFilteringActive);
                }
                else
                {
                    _highlightedIndex = FindNextEnabledFilteredIndex(_highlightedIndex, -1);
                    if (_popupPanel != null)
                        _popupPanel.HighlightedOptionIndex = _highlightedIndex;
                    InvalidateVisual();
                }
                e.Handled = true;
                return;

            case MacKey.Enter:
            case MacKey.NumpadEnter:
                if (_isOpen && _highlightedIndex >= 0 && _highlightedIndex < _filteredItems.Count && _filteredItems[_highlightedIndex].IsEnabled)
                {
                    SelectOption(_filteredItems[_highlightedIndex]);
                }
                else
                {
                    CloseDropDown();
                    Submitted?.Invoke(_editCore.Text);
                }
                e.Handled = true;
                return;

            case MacKey.Escape:
                if (_isOpen)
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

        _editCore.HandleKeyDown(e, ResolveClipboard());
        SyncFromEditCoreIfTextChanged();
        if (e.Handled)
        {
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
            InvalidateVisual();
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (isFocused)
        {
            EnsureCaretVisible(GetTextContentRect().Width);
            ResetCaretBlink();
        }
        else
        {
            _caretVisible = false;
            _isSelectingWithPointer = false;
            CancelImeCompositionIfActive();
        }

        InvalidateVisual();
    }

    public override bool SupportsInlineImeComposition => IsEnabled && !IsReadOnly;

    public override bool IsAcceptingTextInput => IsEnabled;

    public override bool HasActiveAnimation => (IsFocused && IsEnabled && !IsReadOnly) || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds() =>
        (IsFocused && IsEnabled && !IsReadOnly) ? ComputePeriodicWakeDelay(_caretTimer, 0.53) : (double?)null;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!IsFocused || !IsEnabled || IsReadOnly || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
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
        if (!IsFocused || !IsEnabled || IsReadOnly || Bounds.IsEmpty)
            return null;

        MacRect textRect = GetTextContentRect();
        if (textRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
        string displayText = _editCore.GetDisplayTextWithPreedit(out _, out _);
        float caretOffsetX = displayText.Length > 0
            ? _editCore.MeasureCaretOffsetX(style)
            : 0.5f;
        float totalTextWidth = displayText.Length > 0
            ? MacTextMetrics.MeasureSingleLineWidth(displayText, style)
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
        float w = float.IsInfinity(availableSize.Width) ? 220f : availableSize.Width;
        return new MacSize(Math.Max(110f, w), h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        EnsureCaretVisible(GetTextContentRect().Width);
        if (_isOpen)
        {
            if (_popupEntry == null)
            {
                AttachPopupToLayerIfReady();
            }
            else
            {
                _popupEntry.Anchor = bounds;
                if (_popupPanel != null)
                    _popupPanel.MinPanelWidth = Math.Max(150f, bounds.Width);
                _attachedRoot?.PopupLayer.RepositionAll();
            }
        }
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
            IsFocused || _isOpen,
            IsEnabled,
            ApplyElementOpacity,
            IsHovered);

        // Selection highlight, Text / Placeholder, Inline IME pre-edit + underline, and Caret
        MacRect textRect = GetTextContentRect();
        if (!textRect.IsEmpty)
        {
            canvas.Save();
            try
            {
                canvas.ClipRect(textRect.Inflate(1f, 0f));

                string displayText = _editCore.GetDisplayTextWithPreedit(out int preeditStart, out int preeditLength);
                int clampedPreeditStart = MathHelper.Clamp(preeditStart, 0, displayText.Length);
                int clampedPreeditLen = _editCore.IsComposingIme
                    ? MathHelper.Clamp(preeditLength, 0, displayText.Length - clampedPreeditStart)
                    : 0;
                bool hasPreedit = clampedPreeditLen > 0;

                if (displayText.Length > 0)
                {
                    MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
                    float caretOffsetX = _editCore.MeasureCaretOffsetX(style);
                    float totalTextWidth = MacInputHelpers.MeasureLineWidth(canvas, displayText, style);
                    EnsureCaretVisibleCore(textRect.Width, caretOffsetX, totalTextWidth);
                    float scrollShift = _scrollShift;

                    // Translucent macOS selection highlight behind selected characters (hidden while IME pre-edit is active)
                    if (!hasPreedit && _editCore.HasSelection)
                    {
                        int selStart = MathHelper.Clamp(_editCore.SelectionStart, 0, displayText.Length);
                        int selEnd = MathHelper.Clamp(selStart + _editCore.SelectionLength, selStart, displayText.Length);
                        if (selEnd > selStart)
                        {
                            float selStartX = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, selStart, style);
                            float selEndX = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, selEnd, style);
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
                    }

                    // Optional subtle highlight behind active TargetConverted IME clause
                    if (hasPreedit)
                    {
                        DrawImeClauseHighlights(
                            canvas,
                            textRect,
                            displayText,
                            clampedPreeditStart,
                            clampedPreeditLen,
                            scrollShift,
                            style,
                            theme);
                    }

                    MacRect shiftedRect = new(
                        textRect.X - scrollShift,
                        textRect.Y,
                        Math.Max(textRect.Width + scrollShift, totalTextWidth) + 8f,
                        textRect.Height);
                    canvas.DrawText(displayText, shiftedRect, style);

                    // Crisp macOS IME composition pre-edit underline (clause-aware with smooth fallback)
                    if (hasPreedit)
                    {
                        DrawImePreeditUnderline(
                            canvas,
                            textRect,
                            displayText,
                            clampedPreeditStart,
                            clampedPreeditLen,
                            scrollShift,
                            style,
                            theme);
                    }

                    if (IsFocused && _caretVisible && IsEnabled && !IsReadOnly && (!_editCore.HasSelection || hasPreedit))
                    {
                        float caretX = textRect.X + caretOffsetX - scrollShift;
                        float caretH = Math.Min(textRect.Height - 8f, style.FontSize * 1.25f);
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

                    if (IsFocused && _caretVisible && IsEnabled && !IsReadOnly)
                    {
                        float fontSize = ControlSizeMetrics.GetFontSize(_controlSize);
                        float caretH = Math.Min(textRect.Height - 8f, fontSize * 1.25f);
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

        // Trailing macOS dropdown chevron trigger button
        MacRect triggerRect = GetTriggerButtonRect();
        if (!triggerRect.IsEmpty)
        {
            float trigRadius = Math.Max(3.5f, Math.Min(triggerRect.Height * 0.5f, radius - 1.5f));
            MacCornerRadius trigCorner = new(trigRadius);
            bool activeTrigger = _isOpen || _isTriggerPressed;

            if (activeTrigger)
            {
                MacColor fg = MacButtonChrome.DrawIlluminatedAccentSurface(
                    canvas,
                    triggerRect,
                    trigCorner,
                    theme,
                    isHovered: _isTriggerHovered,
                    isPressed: _isTriggerPressed,
                    applyOpacity: ApplyElementOpacity,
                    squircle: true,
                    drawOuterShadow: false);

                MacButtonChrome.DrawChevron(
                    canvas,
                    triggerRect.Deflate(2f),
                    _isOpen ? MacChevronDirection.Up : MacChevronDirection.Down,
                    ApplyElementOpacity(fg),
                    _controlSize == Theme.ControlSize.Mini ? 1.3f : 1.5f);
            }
            else
            {
                // Subtle vertical separator before trigger cap
                float sepX = triggerRect.Left - 1.5f;
                canvas.DrawLine(
                    new MacPoint(sepX, Bounds.Top + 5f),
                    new MacPoint(sepX, Bounds.Bottom - 5f),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: true);

                if (_isTriggerHovered)
                {
                    MacColor hoverFill = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.10)
                        : MacColor.FromRgba(0, 0, 0, 0.06);
                    canvas.DrawRoundRect(
                        triggerRect,
                        trigCorner,
                        new MacSolidBrush(ApplyElementOpacity(hoverFill)),
                        squircle: true);
                }

                MacColor chevronColor = _isTriggerHovered
                    ? theme.LabelColor
                    : theme.SecondaryLabelColor;

                MacButtonChrome.DrawChevron(
                    canvas,
                    triggerRect.Deflate(2f),
                    MacChevronDirection.Down,
                    ApplyElementOpacity(chevronColor),
                    _controlSize == Theme.ControlSize.Mini ? 1.3f : 1.5f);
            }
        }
    }

    private void DrawImeClauseHighlights(
        IMacCanvas canvas,
        MacRect textRect,
        string displayText,
        int preeditStart,
        int preeditLength,
        float scrollShift,
        MacTextStyle style,
        MacTheme theme)
    {
        IReadOnlyList<MacImeClauseSpan>? clauses = _editCore.ImeClauses;
        if (clauses == null || clauses.Count == 0)
            return;

        float bandH = Math.Min(textRect.Height - 6f, style.FontSize * 1.32f);
        float bandY = textRect.Y + (textRect.Height - bandH) * 0.5f;
        MacColor targetFill = theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.16);

        for (int i = 0; i < clauses.Count; i++)
        {
            MacImeClauseSpan clause = clauses[i];
            if (clause.Attribute != MacImeClauseAttribute.TargetConverted &&
                clause.Attribute != MacImeClauseAttribute.TargetNotConverted)
            {
                continue;
            }

            int relStart = MathHelper.Clamp(clause.StartIndex, 0, preeditLength);
            int relEnd = MathHelper.Clamp(clause.StartIndex + clause.Length, relStart, preeditLength);
            if (relEnd <= relStart)
                continue;

            float x0 = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, preeditStart + relStart, style);
            float x1 = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, preeditStart + relEnd, style);
            float left = Math.Min(x0, x1);
            float width = Math.Max(2f, Math.Abs(x1 - x0));

            canvas.DrawRoundRect(
                new MacRect(textRect.X + left - scrollShift, bandY, width, bandH),
                new MacCornerRadius(2.5f),
                new MacSolidBrush(ApplyElementOpacity(targetFill)),
                squircle: false);
        }
    }

    private void DrawImePreeditUnderline(
        IMacCanvas canvas,
        MacRect textRect,
        string displayText,
        int preeditStart,
        int preeditLength,
        float scrollShift,
        MacTextStyle style,
        MacTheme theme)
    {
        float textBandH = Math.Min(textRect.Height - 6f, style.FontSize * 1.2f);
        float underlineY = textRect.Y + (textRect.Height + textBandH) * 0.5f;
        IReadOnlyList<MacImeClauseSpan>? clauses = _editCore.ImeClauses;

        bool drewClause = false;
        if (clauses != null && clauses.Count > 0)
        {
            for (int i = 0; i < clauses.Count; i++)
            {
                MacImeClauseSpan clause = clauses[i];
                int relStart = MathHelper.Clamp(clause.StartIndex, 0, preeditLength);
                int relEnd = MathHelper.Clamp(clause.StartIndex + clause.Length, relStart, preeditLength);
                if (relEnd <= relStart)
                    continue;

                float c0 = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, preeditStart + relStart, style);
                float c1 = MacInputHelpers.MeasurePrefixWidth(canvas, displayText, preeditStart + relEnd, style);
                float left = Math.Min(c0, c1);
                float right = Math.Max(left + 2f, Math.Max(c0, c1));

                MacColor lineColor;
                float strokeWidth;
                switch (clause.Attribute)
                {
                    case MacImeClauseAttribute.TargetConverted:
                    case MacImeClauseAttribute.TargetNotConverted:
                        lineColor = theme.AccentColor;
                        strokeWidth = 2f;
                        break;
                    case MacImeClauseAttribute.InputError:
                        lineColor = MacInputHelpers.ResolveValidationErrorColor(theme);
                        strokeWidth = 1.75f;
                        break;
                    case MacImeClauseAttribute.Converted:
                        lineColor = theme.SecondaryLabelColor.WithOpacity(theme.IsDark ? 0.72 : 0.65);
                        strokeWidth = 1.2f;
                        break;
                    default:
                        lineColor = theme.AccentColor.WithOpacity(theme.IsDark ? 0.85 : 0.78);
                        strokeWidth = 1.5f;
                        break;
                }

                canvas.DrawLine(
                    new MacPoint(textRect.X + left - scrollShift, underlineY),
                    new MacPoint(textRect.X + right - scrollShift, underlineY),
                    ApplyElementOpacity(lineColor),
                    strokeWidth,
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
        return "Editable Combo Box";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() => Text;

    /// <inheritdoc />
    public override bool? GetAccessibilityExpandedState() => _isOpen;

    /// <inheritdoc />
    public override bool GetAccessibilityReadOnlyState() => IsReadOnly;
}
