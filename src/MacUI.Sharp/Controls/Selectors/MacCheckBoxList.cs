using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Row model displayed inside a <see cref="MacCheckBoxList"/> with optional subtitle and SF-style glyph.
/// </summary>
public sealed record MacCheckBoxListItem(
    string Value,
    string Label,
    string? Subtitle = null,
    MacIconGlyph Icon = MacIconGlyph.None,
    bool IsEnabled = true);

/// <summary>
/// Authentic Apple macOS Finder-style checkbox list inspired by Devolutions <c>CheckBoxListBox</c>:
/// alternating-row vertical list where every row renders a native macOS Squircle checkbox, label,
/// optional subtitle and icon, optional tri-state "Select All" header bar, overlay scrolling,
/// and full keyboard navigation.
/// </summary>
public class MacCheckBoxList : MacElement
{
    private const float SelectAllHeaderHeight = 32f;

    private readonly List<MacCheckBoxListItem> _items = new();
    private readonly HashSet<string> _checkedSet = new(StringComparer.Ordinal);
    private readonly MacScrollBar _scrollBar;

    private bool _showSelectAll;
    private string _selectAllLabel = "Select All";
    private bool _showAlternatingRows = true;
    private float _rowHeight = 32f;
    private float _scrollOffset;

    private int _hoveredIndex = -1;
    private int _focusedIndex = -1;
    private int _pressedRowIndex = -1;
    private bool _isHeaderHovered;
    private bool _isHeaderPressed;
    private bool _suppressChildLayoutInvalidation;

    public event Action<IReadOnlyList<string>>? CheckedChanged;

    public MacCheckBoxList()
    {
        IsFocusable = true;
        ClipToBounds = false;
        Padding = new MacThickness(6f);

        _scrollBar = new MacScrollBar();
        _scrollBar.OffsetChanged += offset =>
        {
            _scrollOffset = offset;
            InvalidateVisual();
        };
        AddChild(_scrollBar);
    }

    public IReadOnlyList<MacCheckBoxListItem> Items
    {
        get => _items;
        set => SetItems(value);
    }

    public IReadOnlyList<string> CheckedValues
    {
        get => GetOrderedCheckedValues();
        set => SetCheckedValues(value);
    }

    public bool ShowSelectAll
    {
        get => _showSelectAll;
        set
        {
            if (_showSelectAll == value) return;
            _showSelectAll = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string SelectAllLabel
    {
        get => _selectAllLabel;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_selectAllLabel, next, StringComparison.Ordinal)) return;
            _selectAllLabel = next;
            InvalidateVisual();
        }
    }

    public bool ShowAlternatingRows
    {
        get => _showAlternatingRows;
        set
        {
            if (_showAlternatingRows == value) return;
            _showAlternatingRows = value;
            InvalidateVisual();
        }
    }

    public float RowHeight
    {
        get => _rowHeight;
        set
        {
            float clamped = Math.Max(26f, value);
            if (MathHelper.Approximately(_rowHeight, clamped)) return;
            _rowHeight = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacCheckBoxList AddItem(MacCheckBoxListItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        _items.Add(item);
        SyncScrollMetrics();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacCheckBoxList AddItem(
        string value,
        string label,
        string? subtitle = null,
        MacIconGlyph icon = MacIconGlyph.None,
        bool isEnabled = true) =>
        AddItem(new MacCheckBoxListItem(value, label, subtitle, icon, isEnabled));

    public MacCheckBoxList AddItem(MacSelectOption option)
    {
        if (option == null) throw new ArgumentNullException(nameof(option));
        return AddItem(new MacCheckBoxListItem(option.Value, option.Label, option.Group, option.Icon, option.IsEnabled));
    }

    public MacCheckBoxList AddItems(IEnumerable<MacCheckBoxListItem> items)
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        foreach (MacCheckBoxListItem item in items)
        {
            if (item != null)
                _items.Add(item);
        }
        SyncScrollMetrics();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacCheckBoxList AddItems(IEnumerable<MacSelectOption> options)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));
        foreach (MacSelectOption option in options)
        {
            if (option != null)
                _items.Add(new MacCheckBoxListItem(option.Value, option.Label, option.Group, option.Icon, option.IsEnabled));
        }
        SyncScrollMetrics();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public void SetItems(IEnumerable<MacCheckBoxListItem>? items)
    {
        _items.Clear();
        if (items != null)
        {
            foreach (MacCheckBoxListItem item in items)
            {
                if (item != null)
                    _items.Add(item);
            }
        }

        if (_focusedIndex >= _items.Count)
            _focusedIndex = _items.Count - 1;
        if (_hoveredIndex >= _items.Count)
            _hoveredIndex = -1;

        SyncScrollMetrics();
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void ClearItems()
    {
        bool hadChecked = _checkedSet.Count > 0;
        _items.Clear();
        _checkedSet.Clear();
        _hoveredIndex = -1;
        _focusedIndex = -1;
        _scrollOffset = 0f;
        SyncScrollMetrics();
        InvalidateMeasure();
        InvalidateVisual();

        if (hadChecked)
            RaiseCheckedChanged();
    }

    public bool IsChecked(string value) =>
        !string.IsNullOrEmpty(value) && _checkedSet.Contains(value);

    /// <summary>
    /// Toggles the checked state of the item matching <paramref name="value"/> and raises <see cref="CheckedChanged"/>.
    /// </summary>
    public void ToggleItem(string value)
    {
        if (string.IsNullOrEmpty(value))
            return;

        MacCheckBoxListItem? item = FindItem(value);
        if (item != null && !item.IsEnabled)
            return;

        if (_checkedSet.Contains(value))
            _checkedSet.Remove(value);
        else
            _checkedSet.Add(value);

        InvalidateVisual();
        RaiseCheckedChanged();
    }

    /// <summary>
    /// Checks every enabled item in the list and raises <see cref="CheckedChanged"/> if the selection changed.
    /// </summary>
    public void SelectAll()
    {
        bool changed = false;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].IsEnabled && _checkedSet.Add(_items[i].Value))
                changed = true;
        }

        if (changed)
        {
            InvalidateVisual();
            RaiseCheckedChanged();
        }
    }

    /// <summary>
    /// Unchecks all items in the list and raises <see cref="CheckedChanged"/> if any items were checked.
    /// </summary>
    public void ClearAll()
    {
        if (_checkedSet.Count == 0)
            return;

        _checkedSet.Clear();
        InvalidateVisual();
        RaiseCheckedChanged();
    }

    private void SetCheckedValues(IEnumerable<string>? values)
    {
        var next = new HashSet<string>(StringComparer.Ordinal);
        if (values != null)
        {
            foreach (string v in values)
            {
                if (!string.IsNullOrEmpty(v))
                    next.Add(v);
            }
        }

        if (next.SetEquals(_checkedSet))
            return;

        _checkedSet.Clear();
        foreach (string v in next)
            _checkedSet.Add(v);

        InvalidateVisual();
        RaiseCheckedChanged();
    }

    private IReadOnlyList<string> GetOrderedCheckedValues()
    {
        if (_checkedSet.Count == 0)
            return Array.Empty<string>();

        var ordered = new List<string>(_checkedSet.Count);
        var emitted = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < _items.Count; i++)
        {
            string val = _items[i].Value;
            if (_checkedSet.Contains(val) && emitted.Add(val))
                ordered.Add(val);
        }

        // Include any pre-populated values not yet in _items
        foreach (string val in _checkedSet)
        {
            if (emitted.Add(val))
                ordered.Add(val);
        }

        return ordered;
    }

    private void RaiseCheckedChanged()
    {
        CheckedChanged?.Invoke(GetOrderedCheckedValues());
    }

    private MacCheckBoxListItem? FindItem(string value)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Value, value, StringComparison.Ordinal))
                return _items[i];
        }
        return null;
    }

    private (int CheckedEnabled, int TotalEnabled) ComputeSelectAllStats()
    {
        int totalEnabled = 0;
        int checkedEnabled = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            if (!_items[i].IsEnabled)
                continue;
            totalEnabled++;
            if (_checkedSet.Contains(_items[i].Value))
                checkedEnabled++;
        }
        return (checkedEnabled, totalEnabled);
    }

    private float GetEffectiveRowHeight()
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(_items[i].Subtitle))
                return Math.Max(_rowHeight, 46f);
        }
        return _rowHeight;
    }

    private MacRect GetHeaderRect()
    {
        if (!_showSelectAll || Bounds.IsEmpty)
            return MacRect.Empty;

        return new MacRect(Bounds.X, Bounds.Y, Bounds.Width, Math.Min(SelectAllHeaderHeight, Bounds.Height));
    }

    private MacRect GetListViewportRect()
    {
        if (Bounds.IsEmpty)
            return MacRect.Empty;

        float headerH = _showSelectAll ? SelectAllHeaderHeight : 0f;
        float top = Bounds.Y + headerH + Padding.Top;
        float height = Math.Max(0f, Bounds.Height - headerH - Padding.Vertical);
        float rightScrollReserve = _scrollBar.CanScroll ? 10f : 0f;
        float width = Math.Max(0f, Bounds.Width - Padding.Horizontal - rightScrollReserve);
        return new MacRect(Bounds.X + Padding.Left, top, width, height);
    }

    private float GetTotalContentHeight() => _items.Count * GetEffectiveRowHeight();

    private void SyncScrollMetrics()
    {
        float headerH = _showSelectAll ? SelectAllHeaderHeight : 0f;
        float viewportH = Bounds.IsEmpty ? 0f : Math.Max(0f, Bounds.Height - headerH - Padding.Vertical);
        float extentH = GetTotalContentHeight();

        _scrollBar.ViewportSize = viewportH;
        _scrollBar.ExtentSize = extentH;
        float maxOffset = Math.Max(0f, extentH - viewportH);
        _scrollOffset = MathHelper.Clamp(_scrollOffset, 0f, maxOffset);
        _scrollBar.Offset = _scrollOffset;
    }

    private void SetScrollOffset(float next)
    {
        float headerH = _showSelectAll ? SelectAllHeaderHeight : 0f;
        float viewportH = Math.Max(0f, Bounds.Height - headerH - Padding.Vertical);
        float maxOffset = Math.Max(0f, GetTotalContentHeight() - viewportH);
        float clamped = MathHelper.Clamp(next, 0f, maxOffset);
        if (MathHelper.Approximately(_scrollOffset, clamped))
            return;

        _scrollOffset = clamped;
        _scrollBar.Offset = _scrollOffset;
        InvalidateVisual();
    }

    private void EnsureRowVisible(int index)
    {
        if (index < 0 || index >= _items.Count || Bounds.IsEmpty)
            return;

        MacRect viewport = GetListViewportRect();
        if (viewport.Height <= 0f)
            return;

        float rh = GetEffectiveRowHeight();
        float rowTop = index * rh;
        float rowBottom = rowTop + rh;

        if (rowTop < _scrollOffset)
            SetScrollOffset(rowTop);
        else if (rowBottom > _scrollOffset + viewport.Height)
            SetScrollOffset(rowBottom - viewport.Height);
    }

    private int HitTestRow(MacPoint point)
    {
        MacRect viewport = GetListViewportRect();
        if (!viewport.Contains(point) || _items.Count == 0)
            return -1;

        float rh = GetEffectiveRowHeight();
        int idx = (int)((point.Y - viewport.Y + _scrollOffset) / rh);
        return idx >= 0 && idx < _items.Count ? idx : -1;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        bool overHeader = _showSelectAll && GetHeaderRect().Contains(e.Position);
        int rowIdx = overHeader ? -1 : HitTestRow(e.Position);
        bool clickable = overHeader || (rowIdx >= 0 && _items[rowIdx].IsEnabled);
        Cursor = clickable ? MacCursorType.Hand : MacCursorType.Arrow;

        if (_isHeaderHovered != overHeader || _hoveredIndex != rowIdx)
        {
            _isHeaderHovered = overHeader;
            _hoveredIndex = rowIdx;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_isHeaderHovered || _hoveredIndex != -1)
        {
            _isHeaderHovered = false;
            _hoveredIndex = -1;
            InvalidateVisual();
        }
        Cursor = MacCursorType.Arrow;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (_showSelectAll && GetHeaderRect().Contains(e.Position))
        {
            _isHeaderPressed = true;
            _pressedRowIndex = -1;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        int idx = HitTestRow(e.Position);
        if (idx >= 0)
        {
            _focusedIndex = idx;
            if (_items[idx].IsEnabled)
            {
                _pressedRowIndex = idx;
            }
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isHeaderPressed)
        {
            _isHeaderPressed = false;
            e.Handled = true;
            InvalidateVisual();

            if (IsEnabled && _showSelectAll && GetHeaderRect().Contains(e.Position))
            {
                (int checkedEnabled, int totalEnabled) = ComputeSelectAllStats();
                if (totalEnabled > 0 && checkedEnabled == totalEnabled)
                    ClearAll();
                else
                    SelectAll();
            }
            return;
        }

        if (_pressedRowIndex < 0)
            return;

        int idx = _pressedRowIndex;
        _pressedRowIndex = -1;
        e.Handled = true;
        InvalidateVisual();

        if (IsEnabled && idx < _items.Count && HitTestRow(e.Position) == idx && _items[idx].IsEnabled)
        {
            ToggleItem(_items[idx].Value);
        }
    }

    public override void OnPointerCaptureLost()
    {
        if (_isHeaderPressed || _pressedRowIndex != -1)
        {
            _isHeaderPressed = false;
            _pressedRowIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || !_scrollBar.CanScroll)
            return;

        float before = _scrollOffset;
        SetScrollOffset(_scrollOffset - e.DeltaY * 32f);
        if (!MathHelper.Approximately(before, _scrollOffset))
        {
            _scrollBar.WakeOverlay();
            e.Handled = true;
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _items.Count == 0)
            return;

        if (e.Key == MacKey.A && (e.Modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) != 0)
        {
            SelectAll();
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case MacKey.Down:
                _focusedIndex = _focusedIndex < 0 ? 0 : Math.Min(_items.Count - 1, _focusedIndex + 1);
                EnsureRowVisible(_focusedIndex);
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Up:
                _focusedIndex = _focusedIndex <= 0 ? 0 : _focusedIndex - 1;
                EnsureRowVisible(_focusedIndex);
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Home:
                _focusedIndex = 0;
                EnsureRowVisible(_focusedIndex);
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.End:
                _focusedIndex = _items.Count - 1;
                EnsureRowVisible(_focusedIndex);
                InvalidateVisual();
                e.Handled = true;
                break;

            case MacKey.Space:
            case MacKey.Enter:
                if (_focusedIndex >= 0 && _focusedIndex < _items.Count && _items[_focusedIndex].IsEnabled)
                    ToggleItem(_items[_focusedIndex].Value);
                e.Handled = true;
                break;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float rh = GetEffectiveRowHeight();
        float headerH = _showSelectAll ? SelectAllHeaderHeight : 0f;
        float contentH = Math.Max(rh, _items.Count * rh);
        float totalH = headerH + contentH + Padding.Vertical;
        float w = float.IsInfinity(availableSize.Width) ? 300f : availableSize.Width;

        float finalH = float.IsInfinity(availableSize.Height)
            ? totalH
            : Math.Min(availableSize.Height, totalH);

        _scrollBar.Measure(new MacSize(10f, Math.Max(0f, finalH - headerH - Padding.Vertical)));
        return new MacSize(Math.Max(140f, w), Math.Max(rh + headerH + Padding.Vertical, finalH));
    }

    public override void InvalidateMeasure()
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateMeasure();
    }

    public override void InvalidateArrange()
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateArrange();
    }

    public override void InvalidateVisual(MacRect? dirtyBounds)
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateVisual(dirtyBounds);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        _suppressChildLayoutInvalidation = true;
        try
        {
            SyncScrollMetrics();

            float headerH = _showSelectAll ? SelectAllHeaderHeight : 0f;
            float trackH = Math.Max(0f, bounds.Height - headerH - Padding.Vertical);

            if (_scrollBar.CanScroll && trackH > 0f)
            {
                MacRect barRect = new(bounds.Right - 11f, bounds.Y + headerH + Padding.Top, 10f, trackH);
                _scrollBar.IsVisible = true;
                if (_scrollBar.IsMeasureDirty)
                    _scrollBar.Measure(barRect.Size);
                _scrollBar.Arrange(barRect);
            }
            else
            {
                _scrollBar.IsVisible = false;
                _scrollBar.Arrange(MacRect.Empty);
            }
        }
        finally
        {
            _suppressChildLayoutInvalidation = false;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass ? 12f : 8f;
        MacCornerRadius containerCorner = new(radius);

        if (IsFocused && IsEnabled)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                radius,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: true);
        }

        // Finder-style container surface
        MacColor bg = theme.IsDark ? MacColor.FromRgba(30, 30, 32, 0.85) : theme.InputBackground;
        MacColor borderColor = IsFocused && IsEnabled
            ? theme.AccentColor.WithOpacity(0.75)
            : theme.BorderLow;

        canvas.DrawRoundRect(
            Bounds,
            containerCorner,
            new MacSolidBrush(ApplyElementOpacity(bg)),
            stroke: ApplyElementOpacity(borderColor),
            strokeWidth: 1f,
            squircle: true);

        canvas.Save();
        canvas.ClipRoundRect(Bounds.Deflate(0.5f), new MacCornerRadius(Math.Max(0f, radius - 0.5f)), squircle: true);

        // Optional sticky "Select All" Finder header strip
        if (_showSelectAll)
        {
            MacRect headerRect = GetHeaderRect();
            MacColor headerBg = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, _isHeaderHovered ? 0.065 : 0.035)
                : MacColor.FromRgba(0, 0, 0, _isHeaderHovered ? 0.045 : 0.024);

            canvas.DrawRect(headerRect, new MacSolidBrush(ApplyElementOpacity(headerBg)));

            (int checkedEnabled, int totalEnabled) = ComputeSelectAllStats();
            bool allChecked = totalEnabled > 0 && checkedEnabled == totalEnabled;
            bool indeterminate = checkedEnabled > 0 && checkedEnabled < totalEnabled;

            float cbSize = 15f;
            MacRect cbRect = new(
                headerRect.X + Padding.Left + 8f,
                headerRect.Y + (headerRect.Height - cbSize) * 0.5f,
                cbSize,
                cbSize);

            MacSelectorChrome.DrawNativeCheckBox(
                canvas,
                cbRect,
                theme,
                isChecked: allChecked,
                isIndeterminate: indeterminate,
                isHovered: _isHeaderHovered,
                isPressed: _isHeaderPressed,
                applyOpacity: ApplyElementOpacity);

            string countText = $"{checkedEnabled} / {totalEnabled}";
            MacTextStyle countStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.End) with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.Medium,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            float countW = Math.Min(80f, MacTextMetrics.MeasureSingleLineWidth(countText, countStyle) + 8f);
            MacRect countRect = new(headerRect.Right - Padding.Right - 8f - countW, headerRect.Y, countW, headerRect.Height);
            canvas.DrawText(countText, countRect, countStyle);

            MacTextStyle headerLabelStyle = theme.Typography.GetStyle(
                MacTypographyRole.Body,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 12.5f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            float labelX = cbRect.Right + 9f;
            canvas.DrawText(
                _selectAllLabel,
                new MacRect(labelX, headerRect.Y, Math.Max(0f, countRect.Left - labelX - 6f), headerRect.Height),
                headerLabelStyle);

            canvas.DrawLine(
                new MacPoint(headerRect.Left, headerRect.Bottom - 0.5f),
                new MacPoint(headerRect.Right, headerRect.Bottom - 0.5f),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: false);
        }

        // Scrollable checkbox rows
        MacRect viewport = GetListViewportRect();
        if (!viewport.IsEmpty)
        {
            canvas.Save();
            canvas.ClipRect(new MacRect(Bounds.X + 1f, viewport.Y - 1f, Math.Max(0f, Bounds.Width - 2f), viewport.Height + 2f));

            float rh = GetEffectiveRowHeight();
            float rowRadius = theme.IsLiquidGlass ? 8f : 6f;

            for (int i = 0; i < _items.Count; i++)
            {
                float rowY = viewport.Y + i * rh - _scrollOffset;
                if (rowY + rh < viewport.Top - 2f)
                    continue;
                if (rowY > viewport.Bottom + 2f)
                    break;

                MacRect rowRect = new(viewport.X, rowY, viewport.Width, rh);
                MacCheckBoxListItem item = _items[i];
                bool isChecked = _checkedSet.Contains(item.Value);
                bool hovered = i == _hoveredIndex && item.IsEnabled;
                bool focusedRow = IsFocused && i == _focusedIndex;
                bool pressed = i == _pressedRowIndex;

                float itemAlpha = item.IsEnabled ? 1f : 0.45f;
                Func<MacColor, MacColor> rowOpacity = c => ApplyElementOpacity(itemAlpha < 0.999f ? c.MultiplyOpacity(itemAlpha) : c);

                if (focusedRow)
                {
                    canvas.DrawRoundRect(
                        rowRect,
                        new MacCornerRadius(rowRadius),
                        new MacSolidBrush(ApplyElementOpacity(theme.AccentSelection)),
                        squircle: true);
                }
                else if (hovered)
                {
                    MacColor hoverBg = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.065)
                        : MacColor.FromRgba(0, 0, 0, 0.045);
                    canvas.DrawRoundRect(
                        rowRect,
                        new MacCornerRadius(rowRadius),
                        new MacSolidBrush(ApplyElementOpacity(hoverBg)),
                        squircle: true);
                }
                else if (_showAlternatingRows && (i % 2 == 1))
                {
                    MacColor stripeBg = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.025)
                        : MacColor.FromRgba(0, 0, 0, 0.022);
                    canvas.DrawRoundRect(
                        rowRect,
                        new MacCornerRadius(rowRadius),
                        new MacSolidBrush(ApplyElementOpacity(stripeBg)),
                        squircle: true);
                }

                // Native macOS checkbox
                float cbSize = 15.5f;
                MacRect cbRect = new(
                    rowRect.X + 8f,
                    rowRect.Y + (rowRect.Height - cbSize) * 0.5f,
                    cbSize,
                    cbSize);

                MacSelectorChrome.DrawNativeCheckBox(
                    canvas,
                    cbRect,
                    theme,
                    isChecked: isChecked,
                    isIndeterminate: false,
                    isHovered: hovered,
                    isPressed: pressed,
                    applyOpacity: rowOpacity);

                float x = cbRect.Right + 9f;
                float textRight = rowRect.Right - 8f;

                if (item.Icon != MacIconGlyph.None && textRight - x > 18f)
                {
                    MacRect iconRect = new(x, rowRect.Y + (rowRect.Height - 15f) * 0.5f, 15f, 15f);
                    MacColor iconColor = isChecked ? theme.AccentColor : theme.SecondaryLabelColor;
                    MacGlyphPaths.DrawGlyph(canvas, item.Icon, iconRect, rowOpacity(iconColor), 1.55f);
                    x = iconRect.Right + 8f;
                }

                float availW = Math.Max(0f, textRight - x);
                if (availW <= 0f)
                    continue;

                if (!string.IsNullOrWhiteSpace(item.Subtitle))
                {
                    MacTextStyle titleStyle = theme.Typography.GetStyle(
                        MacTypographyRole.Body,
                        rowOpacity(theme.LabelColor),
                        MacTextAlignment.Start) with
                    {
                        FontSize = 13f,
                        Weight = isChecked ? MacFontWeight.Medium : MacFontWeight.Regular,
                        VerticalAlignment = MacVerticalAlignment.Bottom,
                        Trimming = MacTextTrimming.CharacterEllipsis
                    };
                    MacTextStyle subStyle = theme.Typography.GetStyle(
                        MacTypographyRole.Subheadline,
                        rowOpacity(theme.SecondaryLabelColor),
                        MacTextAlignment.Start) with
                    {
                        FontSize = 11f,
                        VerticalAlignment = MacVerticalAlignment.Top,
                        Trimming = MacTextTrimming.CharacterEllipsis
                    };

                    canvas.DrawText(item.Label, new MacRect(x, rowRect.Y + 5f, availW, 18f), titleStyle);
                    canvas.DrawText(item.Subtitle!, new MacRect(x, rowRect.Y + 24f, availW, 16f), subStyle);
                }
                else
                {
                    MacTextStyle titleStyle = theme.Typography.GetStyle(
                        MacTypographyRole.Body,
                        rowOpacity(theme.LabelColor),
                        MacTextAlignment.Start) with
                    {
                        FontSize = 13f,
                        Weight = isChecked ? MacFontWeight.Medium : MacFontWeight.Regular,
                        VerticalAlignment = MacVerticalAlignment.Center,
                        Trimming = MacTextTrimming.CharacterEllipsis
                    };
                    canvas.DrawText(item.Label, new MacRect(x, rowRect.Y, availW, rowRect.Height), titleStyle);
                }
            }

            canvas.Restore();
        }

        canvas.Restore();
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.List;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "CheckBox List";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        string.Format(CultureInfo.InvariantCulture, "{0} of {1} selected", _checkedSet.Count, _items.Count);
}
