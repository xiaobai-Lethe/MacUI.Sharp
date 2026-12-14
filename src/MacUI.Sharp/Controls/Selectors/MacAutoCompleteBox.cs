using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS Spotlight-inspired live typeahead autocomplete search box featuring
/// a leading search glyph, circular clear (<c>×</c>) pill, ranked prefix/substring filtering,
/// frosted <see cref="MacPopupLayer"/> suggestion menu, and full keyboard selection.
/// </summary>
public class MacAutoCompleteBox : MacElement
{
    private readonly List<string> _items = new();
    private readonly List<string> _filteredItems = new();

    private string _text = string.Empty;
    private string _placeholder = "Search...";
    private int _maxSuggestions = 8;
    private int _minimumPrefixLength = 1;
    private bool _isDropDownOpen;
    private int _highlightedIndex = -1;
    private int _caretIndex;
    private Theme.ControlSize _controlSize = Theme.ControlSize.Regular;
    private float _maxDropDownHeight = 250f;
    private bool _suppressAutoOpen;

    private bool _isClearHovered;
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
        get => _text;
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
        if (filteredIndex < 0 || filteredIndex >= _filteredItems.Count)
            return;

        string chosen = _filteredItems[filteredIndex];
        _suppressAutoOpen = true;
        try
        {
            SetTextInternal(chosen, allowAutoOpen: false);
            _caretIndex = _text.Length;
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

    private void SetTextInternal(string nextText, bool allowAutoOpen)
    {
        bool changed = !string.Equals(_text, nextText, StringComparison.Ordinal);
        _text = nextText;
        _caretIndex = MathHelper.Clamp(_caretIndex, 0, _text.Length);
        ResetCaretBlink();

        RebuildFilteredItems();
        SyncPopupAfterFilter(autoOpen: allowAutoOpen);
        InvalidateVisual();

        if (changed)
            TextChanged?.Invoke(_text);
    }

    private void RebuildFilteredItems()
    {
        _filteredItems.Clear();

        if (_text.Length < _minimumPrefixLength)
        {
            _highlightedIndex = -1;
            return;
        }

        if (_text.Length == 0)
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
                if (MacSelectorChrome.StartsWithIgnoreCase(candidate, _text))
                {
                    _filteredItems.Add(candidate);
                    if (_filteredItems.Count >= _maxSuggestions)
                        break;
                }
                else if (MacSelectorChrome.ContainsIgnoreCase(candidate, _text))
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
        else if (autoOpen && _text.Length >= _minimumPrefixLength)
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
        float right = Bounds.Right - (string.IsNullOrEmpty(_text) ? 9f : 28f);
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
        bool overClear = !string.IsNullOrEmpty(_text) && GetClearButtonRect().Inflate(3f, 3f).Contains(e.Position);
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
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (!string.IsNullOrEmpty(_text) && GetClearButtonRect().Inflate(3f, 3f).Contains(e.Position))
        {
            _isClearHovered = false;
            Cursor = MacCursorType.IBeam;
            _caretIndex = 0;
            SetTextInternal(string.Empty, allowAutoOpen: false);
            CloseDropDown();
            e.Handled = true;
            return;
        }

        MacRect textRect = GetTextContentRect();
        MacTextStyle style = BuildTextStyle(EffectiveTheme, EffectiveTheme.LabelColor);
        CaretIndex = MacTextMetrics.HitTestCaretIndex(_text, e.Position.X - textRect.X, style);
        ResetCaretBlink();

        if (_text.Length >= _minimumPrefixLength && _filteredItems.Count > 0 && !_isDropDownOpen)
            OpenDropDown();

        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnTextInput(MacTextInputEventArgs e)
    {
        if (!IsEnabled || string.IsNullOrEmpty(e.Text))
            return;

        var sb = new StringBuilder(e.Text.Length);
        for (int i = 0; i < e.Text.Length; i++)
        {
            char c = e.Text[i];
            if (!char.IsControl(c))
                sb.Append(c);
        }

        if (sb.Length == 0)
            return;

        string insert = sb.ToString();
        int pos = MathHelper.Clamp(_caretIndex, 0, _text.Length);
        string next = _text.Insert(pos, insert);
        _caretIndex = pos + insert.Length;
        e.Handled = true;

        SetTextInternal(next, allowAutoOpen: true);
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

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
                break;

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
                break;

            case MacKey.Enter:
                if (_isDropDownOpen && _filteredItems.Count > 0)
                {
                    int targetIndex = _highlightedIndex >= 0 && _highlightedIndex < _filteredItems.Count
                        ? _highlightedIndex
                        : 0;
                    SelectSuggestion(targetIndex);
                }
                e.Handled = true;
                break;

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
                        SetTextInternal(next, allowAutoOpen: true);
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
                        SetTextInternal(next, allowAutoOpen: true);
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
            if (_minimumPrefixLength == 0 && _filteredItems.Count > 0 && !_isDropDownOpen)
                OpenDropDown();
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
        float w = float.IsInfinity(availableSize.Width) ? 240f : availableSize.Width;
        return new MacSize(Math.Max(120f, w), h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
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

        // Trailing circular clear (×) pill button
        if (!string.IsNullOrEmpty(_text))
        {
            MacSelectorChrome.DrawClearPill(
                canvas,
                GetClearButtonRect(),
                theme,
                _isClearHovered,
                ApplyElementOpacity);
        }
    }
}
