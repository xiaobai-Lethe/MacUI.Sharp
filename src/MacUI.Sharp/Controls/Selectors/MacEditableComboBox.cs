using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS editable combo box inspired by Devolutions <c>EditableComboBox</c> and AppKit <c>NSComboBox</c>:
/// combines a recessed macOS text input well with a trailing dropdown chevron trigger, allowing users to either
/// type arbitrary text freely or pick from a live-filtered frosted <see cref="MacPopupLayer"/> dropdown list.
/// </summary>
public class MacEditableComboBox : MacElement
{
    private readonly List<MacSelectOption> _items = new();
    private readonly List<MacSelectOption> _filteredItems = new();

    private string _text = string.Empty;
    private string _placeholder = "Type or select...";
    private MacSelectOption? _selectedOption;
    private int _highlightedIndex = -1;
    private int _caretIndex;
    private bool _isOpen;
    private bool _filterOnType = true;
    private bool _isFilteringActive;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private float _maxDropDownHeight = 240f;

    private bool _isTriggerHovered;
    private bool _isTriggerPressed;
    private double _caretTimer;
    private bool _caretVisible = true;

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
    }

    public IReadOnlyList<MacSelectOption> Items
    {
        get => _items;
        set => SetItems(value);
    }

    public IReadOnlyList<MacSelectOption> FilteredItems => _filteredItems;

    public string Text
    {
        get => _text;
        set => SetTextInternal(value ?? string.Empty, fromUserEdit: false, explicitSelection: null, hasExplicitSelection: false);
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

            SetTextInternal(value.Label, fromUserEdit: false, explicitSelection: value, hasExplicitSelection: true);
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
        get => _caretIndex;
        set
        {
            int clamped = MathHelper.Clamp(value, 0, _text.Length);
            if (_caretIndex == clamped) return;
            _caretIndex = clamped;
            ResetCaretBlink();
            InvalidateVisual();
        }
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
        _selectedOption = FindMatchingOptionByText(_text);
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
        SetTextInternal(option.Label, fromUserEdit: false, explicitSelection: option, hasExplicitSelection: true);
        _caretIndex = _text.Length;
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

    private void SetTextInternal(
        string nextText,
        bool fromUserEdit,
        MacSelectOption? explicitSelection,
        bool hasExplicitSelection)
    {
        bool textChanged = !string.Equals(_text, nextText, StringComparison.Ordinal);
        MacSelectOption? nextSelection = hasExplicitSelection
            ? explicitSelection
            : FindMatchingOptionByText(nextText);
        bool selectionChanged = !Equals(_selectedOption, nextSelection);

        _text = nextText;
        _caretIndex = MathHelper.Clamp(_caretIndex, 0, _text.Length);
        _selectedOption = nextSelection;
        ResetCaretBlink();

        if (hasExplicitSelection)
        {
            _isFilteringActive = false;
        }
        else
        {
            _isFilteringActive = _filterOnType && _text.Length > 0;
        }

        RebuildFilteredItems();

        if (fromUserEdit && _filterOnType)
        {
            if (_text.Length > 0 && _filteredItems.Count > 0)
            {
                if (!_isOpen)
                    OpenDropDownInternal(filterByCurrentText: true);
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

        InvalidateVisual();

        if (textChanged)
            TextChanged?.Invoke(_text);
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
        bool filter = _isFilteringActive && _filterOnType && !string.IsNullOrEmpty(_text);

        for (int i = 0; i < _items.Count; i++)
        {
            MacSelectOption opt = _items[i];
            if (!filter ||
                MacSelectorChrome.ContainsIgnoreCase(opt.Label, _text) ||
                MacSelectorChrome.ContainsIgnoreCase(opt.Value, _text))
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

    private void ResetCaretBlink()
    {
        _caretTimer = 0d;
        _caretVisible = true;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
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
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (GetTriggerButtonRect().Inflate(1.5f, 1.5f).Contains(e.Position))
        {
            _isTriggerPressed = true;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        MacRect textRect = GetTextContentRect();
        MacTextStyle style = BuildTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
        float localX = e.Position.X - textRect.X;
        CaretIndex = MacTextMetrics.HitTestCaretIndex(_text, localX, style);
        ResetCaretBlink();
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_isTriggerPressed)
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

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (!IsEnabled || string.IsNullOrEmpty(e.Text))
            return;

        var filtered = new StringBuilder(e.Text.Length);
        for (int i = 0; i < e.Text.Length; i++)
        {
            char c = e.Text[i];
            if (!char.IsControl(c))
                filtered.Append(c);
        }

        if (filtered.Length == 0)
            return;

        string insert = filtered.ToString();
        int pos = MathHelper.Clamp(_caretIndex, 0, _text.Length);
        string next = _text.Insert(pos, insert);
        _caretIndex = pos + insert.Length;
        e.Handled = true;

        SetTextInternal(next, fromUserEdit: true, explicitSelection: null, hasExplicitSelection: false);
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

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
                break;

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
                break;

            case MacKey.Enter:
                if (_isOpen && _highlightedIndex >= 0 && _highlightedIndex < _filteredItems.Count && _filteredItems[_highlightedIndex].IsEnabled)
                {
                    SelectOption(_filteredItems[_highlightedIndex]);
                }
                else
                {
                    CloseDropDown();
                    Submitted?.Invoke(_text);
                }
                e.Handled = true;
                break;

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
                break;

            case MacKey.Backspace:
                if (_caretIndex > 0 && _text.Length > 0)
                {
                    int removeAt = MacInputHelpers.StepPreviousCodePoint(_text, _caretIndex);
                    int removeLen = _caretIndex - removeAt;
                    if (removeLen > 0)
                    {
                        string next = _text.Remove(removeAt, removeLen);
                        _caretIndex = removeAt;
                        SetTextInternal(next, fromUserEdit: true, explicitSelection: null, hasExplicitSelection: false);
                    }
                }
                e.Handled = true;
                break;

            case MacKey.Delete:
                if (_caretIndex < _text.Length)
                {
                    int nextIndex = MacInputHelpers.StepNextCodePoint(_text, _caretIndex);
                    int removeLen = nextIndex - _caretIndex;
                    if (removeLen > 0)
                    {
                        string next = _text.Remove(_caretIndex, removeLen);
                        SetTextInternal(next, fromUserEdit: true, explicitSelection: null, hasExplicitSelection: false);
                    }
                }
                e.Handled = true;
                break;

            case MacKey.Left:
                CaretIndex = MacInputHelpers.StepPreviousCodePoint(_text, _caretIndex);
                e.Handled = true;
                break;

            case MacKey.Right:
                CaretIndex = MacInputHelpers.StepNextCodePoint(_text, _caretIndex);
                e.Handled = true;
                break;

            case MacKey.Home:
                CaretIndex = 0;
                e.Handled = true;
                break;

            case MacKey.End:
                CaretIndex = _text.Length;
                e.Handled = true;
                break;
        }
    }

    public override void OnFocusChanged(bool isFocused)
    {
        if (isFocused)
        {
            _caretIndex = MathHelper.Clamp(_caretIndex, 0, _text.Length);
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

    public override MacRect? GetImeCaretRect()
    {
        if (!IsFocused || !IsEnabled || Bounds.IsEmpty)
            return null;

        MacRect textRect = GetTextContentRect();
        if (textRect.IsEmpty)
            return null;

        MacTheme theme = EffectiveTheme;
        MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
        int clampedCaret = MathHelper.Clamp(_caretIndex, 0, _text.Length);
        float caretOffsetX = _text.Length > 0
            ? MacTextMetrics.MeasurePrefixWidth(_text, clampedCaret, style)
            : 0.5f;
        float scrollShift = caretOffsetX > textRect.Width - 4f
            ? caretOffsetX - (textRect.Width - 4f)
            : 0f;

        float caretX = MathHelper.Clamp(textRect.X + caretOffsetX - scrollShift, textRect.Left, textRect.Right);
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

        // Text / Placeholder + Caret
        MacRect textRect = GetTextContentRect();
        if (!textRect.IsEmpty)
        {
            canvas.Save();
            canvas.ClipRect(textRect.Inflate(1f, 0f));

            if (_text.Length > 0)
            {
                MacTextStyle style = BuildTextStyle(theme, theme.LabelColor);
                float caretOffsetX = MacTextMetrics.MeasurePrefixWidth(_text, _caretIndex, style);
                float scrollShift = caretOffsetX > textRect.Width - 4f
                    ? caretOffsetX - (textRect.Width - 4f)
                    : 0f;

                MacRect shiftedRect = new(textRect.X - scrollShift, textRect.Y, textRect.Width + scrollShift + 8f, textRect.Height);
                canvas.DrawText(_text, shiftedRect, style);

                if (IsFocused && _caretVisible && IsEnabled)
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
                if (!string.IsNullOrEmpty(_placeholder))
                {
                    MacTextStyle phStyle = BuildTextStyle(theme, theme.TertiaryLabelColor);
                    canvas.DrawText(_placeholder, textRect, phStyle);
                }

                if (IsFocused && _caretVisible && IsEnabled)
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

            canvas.Restore();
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
}
