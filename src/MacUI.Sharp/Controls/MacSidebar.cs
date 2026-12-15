using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Immutable navigation entry displayed inside a <see cref="MacSidebar"/>.
/// </summary>
public sealed record MacSidebarItem(
    string Id,
    string Title,
    MacIconGlyph Icon = MacIconGlyph.None,
    string? Badge = null,
    string? Section = null);

/// <summary>
/// Authentic Apple macOS Finder/System Settings source-list sidebar with frosted vibrancy backdrop,
/// section headers, rounded selection capsules, accent icons, count badges, vertical scrolling with
/// an overlay <see cref="MacScrollBar"/>, and pinned header/footer slots.
/// </summary>
public class MacSidebar : MacElement
{
    private const float RowHeight = 32f;
    private const float RowSpacing = 2f;
    private const float SectionHeaderHeight = 26f;
    private const float WheelStep = RowHeight * 1.5f;

    private readonly List<MacSidebarItem> _items = new();
    private readonly List<(MacSidebarItem Item, MacRect Rect)> _itemRects = new();
    private readonly List<(string Section, MacRect Rect)> _sectionRects = new();
    private readonly MacScrollBar _scrollBar;

    private string? _selectedId;
    private string? _hoveredId;
    private string? _pressedId;
    private MacElement? _header;
    private MacElement? _footer;

    private MacRect _viewportRect = MacRect.Empty;
    private float _contentHeight;
    private float _scrollOffsetY;
    private float _maxScrollOffsetY;
    private bool _syncingScrollBar;
    private bool _suppressChildLayoutInvalidation;
    private bool _forwardingToScrollBar;

    public event Action<MacSidebarItem>? SelectionChanged;

    public MacSidebar()
    {
        Width = 228f;
        Padding = new MacThickness(10f, 10f, 10f, 10f);
        ClipToBounds = true;
        IsFocusable = true;

        _scrollBar = new MacScrollBar
        {
            Orientation = MacOrientation.Vertical,
            IsVisible = false
        };
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;
        AddChild(_scrollBar);
    }

    public IReadOnlyList<MacSidebarItem> Items => _items;

    /// <summary>
    /// Internal vertical overlay scrollbar displayed along the trailing edge when sidebar items exceed the viewport height.
    /// </summary>
    public MacScrollBar ScrollBar => _scrollBar;

    /// <summary>
    /// Gets or sets the vertical scroll offset in DIP, clamped to <c>[0 .. MaxScrollOffsetY]</c>.
    /// </summary>
    public float ScrollOffsetY
    {
        get => _scrollOffsetY;
        set => SetScrollOffsetY(value, wakeOverlay: true);
    }

    /// <summary>
    /// Gets the maximum vertical scroll offset in DIP for the current viewport and item list.
    /// </summary>
    public float MaxScrollOffsetY => ComputeMaxScrollOffsetY();

    public string? SelectedId
    {
        get => _selectedId;
        set => Select(value);
    }

    public MacSidebarItem? SelectedItem
    {
        get
        {
            if (string.IsNullOrEmpty(_selectedId))
                return null;

            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Id, _selectedId, StringComparison.Ordinal))
                    return _items[i];
            }

            return null;
        }
    }

    public MacElement? Header
    {
        get => _header;
        set
        {
            if (ReferenceEquals(_header, value)) return;
            if (_header != null) RemoveChild(_header);
            _header = value;
            if (_header != null) InsertChild(0, _header);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? Footer
    {
        get => _footer;
        set
        {
            if (ReferenceEquals(_footer, value)) return;
            if (_footer != null) RemoveChild(_footer);
            _footer = value;
            if (_footer != null)
            {
                int insertIndex = Children.Count > 0 && ReferenceEquals(Children[Children.Count - 1], _scrollBar)
                    ? Children.Count - 1
                    : Children.Count;
                InsertChild(insertIndex, _footer);
            }
            InvalidateMeasure();
            InvalidateVisual();
        }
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

    public MacSidebar AddItem(MacSidebarItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        _items.Add(item);
        if (_selectedId == null)
            _selectedId = item.Id;
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacSidebar AddItems(IEnumerable<MacSidebarItem> items)
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        foreach (MacSidebarItem item in items)
        {
            if (item == null) continue;
            _items.Add(item);
            if (_selectedId == null)
                _selectedId = item.Id;
        }
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public void ClearItems()
    {
        _items.Clear();
        _itemRects.Clear();
        _sectionRects.Clear();
        _selectedId = null;
        _hoveredId = null;
        _pressedId = null;
        _forwardingToScrollBar = false;
        _contentHeight = 0f;
        _scrollOffsetY = 0f;
        _maxScrollOffsetY = 0f;

        _suppressChildLayoutInvalidation = true;
        _syncingScrollBar = true;
        try
        {
            _scrollBar.ExtentSize = 0f;
            _scrollBar.Offset = 0f;
            _scrollBar.IsVisible = false;
        }
        finally
        {
            _syncingScrollBar = false;
            _suppressChildLayoutInvalidation = false;
        }

        InvalidateMeasure();
        InvalidateVisual();
    }

    public bool Select(string? id)
    {
        if (string.Equals(_selectedId, id, StringComparison.Ordinal))
            return false;

        if (id == null)
        {
            _selectedId = null;
            InvalidateVisual();
            return true;
        }

        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Id, id, StringComparison.Ordinal))
            {
                _selectedId = id;
                InvalidateVisual();
                SelectionChanged?.Invoke(_items[i]);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Adjusts <see cref="ScrollOffsetY"/> so the currently selected item row is completely visible inside the sidebar viewport.
    /// </summary>
    public void EnsureSelectedItemVisible()
    {
        if (string.IsNullOrEmpty(_selectedId) || _items.Count == 0)
            return;

        float viewportH = _viewportRect.Height;
        if (viewportH <= 0f)
            return;

        if (!TryGetItemContentVerticalRange(_selectedId!, out int itemIndex, out float itemTop, out float itemBottom, out float totalContentH))
            return;

        float maxScroll = Math.Max(0f, totalContentH - viewportH);
        if (maxScroll <= 0.5f)
        {
            SetScrollOffsetY(0f, wakeOverlay: false);
            return;
        }

        float current = MathHelper.Clamp(_scrollOffsetY, 0f, maxScroll);
        float next = current;

        if (itemTop < current)
        {
            // When returning to the very first item, reveal its leading section header too if both fit in the viewport.
            next = itemIndex == 0 && itemBottom <= viewportH ? 0f : itemTop;
        }
        else if (itemBottom > current + viewportH)
        {
            next = itemBottom - viewportH;
        }

        next = MathHelper.Clamp(next, 0f, maxScroll);
        if (!MathHelper.Approximately(_scrollOffsetY, next))
        {
            SetScrollOffsetY(next, wakeOverlay: true);
        }
    }

    private float ComputeContentHeight()
    {
        float y = 0f;
        string? lastSection = null;
        for (int i = 0; i < _items.Count; i++)
        {
            MacSidebarItem item = _items[i];
            if (!string.IsNullOrWhiteSpace(item.Section) &&
                !string.Equals(item.Section, lastSection, StringComparison.Ordinal))
            {
                if (i > 0) y += 6f;
                y += SectionHeaderHeight;
                lastSection = item.Section;
            }

            y += RowHeight;
            if (i + 1 < _items.Count)
                y += RowSpacing;
        }

        return y;
    }

    private bool TryGetItemContentVerticalRange(
        string id,
        out int itemIndex,
        out float itemTop,
        out float itemBottom,
        out float totalContentH)
    {
        itemIndex = -1;
        itemTop = 0f;
        itemBottom = 0f;

        float y = 0f;
        string? lastSection = null;
        for (int i = 0; i < _items.Count; i++)
        {
            MacSidebarItem item = _items[i];
            if (!string.IsNullOrWhiteSpace(item.Section) &&
                !string.Equals(item.Section, lastSection, StringComparison.Ordinal))
            {
                if (i > 0) y += 6f;
                y += SectionHeaderHeight;
                lastSection = item.Section;
            }

            if (itemIndex < 0 && string.Equals(item.Id, id, StringComparison.Ordinal))
            {
                itemIndex = i;
                itemTop = y;
                itemBottom = y + RowHeight;
            }

            y += RowHeight;
            if (i + 1 < _items.Count)
                y += RowSpacing;
        }

        totalContentH = y;
        return itemIndex >= 0;
    }

    private float ComputeMaxScrollOffsetY()
    {
        if (_viewportRect.Height <= 0f)
            return _maxScrollOffsetY;

        float contentH = ComputeContentHeight();
        return Math.Max(0f, contentH - _viewportRect.Height);
    }

    private bool SetScrollOffsetY(float value, bool wakeOverlay)
    {
        float safe = float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        float maxScroll = ComputeMaxScrollOffsetY();
        float clamped = MathHelper.Clamp(safe, 0f, maxScroll);
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
        {
            if (wakeOverlay && _scrollBar.CanScroll)
                _scrollBar.WakeOverlay();
            return false;
        }

        _scrollOffsetY = clamped;
        _syncingScrollBar = true;
        try
        {
            _scrollBar.Offset = _scrollOffsetY;
            if (wakeOverlay && _scrollBar.CanScroll)
                _scrollBar.WakeOverlay();
        }
        finally
        {
            _syncingScrollBar = false;
        }

        InvalidateVisual();
        return true;
    }

    private void OnScrollBarOffsetChanged(float newOffset)
    {
        if (_syncingScrollBar)
            return;

        float clamped = MathHelper.Clamp(newOffset, 0f, ComputeMaxScrollOffsetY());
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
            return;

        _scrollOffsetY = clamped;
        InvalidateVisual();
    }

    private MacSidebarItem? HitTestItem(MacPoint point)
    {
        if (_viewportRect.IsEmpty || !_viewportRect.Contains(point))
            return null;

        if (_scrollBar.IsVisible && _scrollBar.CanScroll && _scrollBar.Bounds.Contains(point))
            return null;

        float contentY = (point.Y - _viewportRect.Top) + _scrollOffsetY;
        for (int i = 0; i < _itemRects.Count; i++)
        {
            MacRect rect = _itemRects[i].Rect;
            if (point.X >= rect.Left && point.X <= rect.Right &&
                contentY >= rect.Top && contentY <= rect.Bottom)
            {
                return _itemRects[i].Item;
            }
        }

        return null;
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        if (_scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            MacElement? barHit = _scrollBar.HitTest(localPoint);
            if (barHit != null)
                return barHit;
        }

        if (_header != null && _header.IsVisible)
        {
            MacElement? headerHit = _header.HitTest(localPoint);
            if (headerHit != null)
                return headerHit;
        }

        if (_footer != null && _footer.IsVisible)
        {
            MacElement? footerHit = _footer.HitTest(localPoint);
            if (footerHit != null)
                return footerHit;
        }

        for (int i = Children.Count - 1; i >= 0; i--)
        {
            MacElement child = Children[i];
            if (ReferenceEquals(child, _scrollBar) ||
                ReferenceEquals(child, _header) ||
                ReferenceEquals(child, _footer))
                continue;

            MacElement? childHit = child.HitTest(localPoint);
            if (childHit != null)
                return childHit;
        }

        return HitTestSelf(localPoint) ? this : null;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (e == null)
            return;

        if (_forwardingToScrollBar)
        {
            _scrollBar.OnPointerMoved(e);
            return;
        }

        MacSidebarItem? hit = HitTestItem(e.Position);
        string? nextHover = hit?.Id;
        Cursor = hit != null ? MacCursorType.Hand : MacCursorType.Arrow;
        if (!string.Equals(_hoveredId, nextHover, StringComparison.Ordinal))
        {
            _hoveredId = nextHover;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredId != null)
        {
            _hoveredId = null;
            InvalidateVisual();
        }
        Cursor = MacCursorType.Arrow;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (_scrollBar.IsVisible && _scrollBar.CanScroll && _scrollBar.Bounds.Contains(e.Position))
        {
            _forwardingToScrollBar = true;
            _scrollBar.OnPointerPressed(e);
            return;
        }

        MacSidebarItem? hit = HitTestItem(e.Position);
        if (hit != null)
        {
            _pressedId = hit.Id;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_forwardingToScrollBar)
        {
            _forwardingToScrollBar = false;
            if (e != null)
                _scrollBar.OnPointerReleased(e);
            return;
        }

        if (_pressedId == null)
            return;

        string pressed = _pressedId;
        _pressedId = null;

        if (e != null)
        {
            MacSidebarItem? hit = HitTestItem(e.Position);
            if (hit != null && string.Equals(hit.Id, pressed, StringComparison.Ordinal))
            {
                Select(hit.Id);
            }

            e.Handled = true;
        }

        InvalidateVisual();
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();

        bool changed = false;
        if (_pressedId != null)
        {
            _pressedId = null;
            changed = true;
        }

        if (_forwardingToScrollBar)
        {
            _forwardingToScrollBar = false;
            _scrollBar.OnPointerCaptureLost();
            changed = true;
        }
        else if (_scrollBar.IsDragging)
        {
            _scrollBar.OnPointerCaptureLost();
            changed = true;
        }

        if (changed)
            InvalidateVisual();
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        float maxScroll = ComputeMaxScrollOffsetY();
        if (maxScroll <= 0.5f || Math.Abs(e.DeltaY) < 0.001f)
            return;

        float before = _scrollOffsetY;
        float next = MathHelper.Clamp(_scrollOffsetY - e.DeltaY * WheelStep, 0f, maxScroll);
        if (MathHelper.Approximately(before, next))
            return;

        SetScrollOffsetY(next, wakeOverlay: true);

        MacSidebarItem? hit = HitTestItem(e.Position);
        string? nextHover = hit?.Id;
        if (!string.Equals(_hoveredId, nextHover, StringComparison.Ordinal))
        {
            _hoveredId = nextHover;
            InvalidateVisual();
        }

        e.Handled = true;
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        MacElement? focused = MacWindowRoot.FindFor(this)?.FocusManager.FocusedElement;
        if (focused != null && !ReferenceEquals(focused, this))
            return;

        int count = _items.Count;
        if (count == 0)
            return;

        int currentIndex = -1;
        if (!string.IsNullOrEmpty(_selectedId))
        {
            for (int i = 0; i < count; i++)
            {
                if (string.Equals(_items[i].Id, _selectedId, StringComparison.Ordinal))
                {
                    currentIndex = i;
                    break;
                }
            }
        }

        switch (e.Key)
        {
            case MacKey.Down:
            {
                int nextIndex = currentIndex < 0 ? 0 : Math.Min(count - 1, currentIndex + 1);
                Select(_items[nextIndex].Id);
                EnsureSelectedItemVisible();
                e.Handled = true;
                break;
            }

            case MacKey.Up:
            {
                int prevIndex = currentIndex < 0 ? count - 1 : Math.Max(0, currentIndex - 1);
                Select(_items[prevIndex].Id);
                EnsureSelectedItemVisible();
                e.Handled = true;
                break;
            }

            case MacKey.Home:
                Select(_items[0].Id);
                EnsureSelectedItemVisible();
                e.Handled = true;
                break;

            case MacKey.End:
                Select(_items[count - 1].Id);
                EnsureSelectedItemVisible();
                e.Handled = true;
                break;

            case MacKey.PageDown:
            {
                int pageStep = Math.Max(1, (int)(Math.Max(RowHeight, _viewportRect.Height) / (RowHeight + RowSpacing)));
                int nextIndex = currentIndex < 0 ? 0 : Math.Min(count - 1, currentIndex + pageStep);
                Select(_items[nextIndex].Id);
                EnsureSelectedItemVisible();
                e.Handled = true;
                break;
            }

            case MacKey.PageUp:
            {
                int pageStep = Math.Max(1, (int)(Math.Max(RowHeight, _viewportRect.Height) / (RowHeight + RowSpacing)));
                int prevIndex = currentIndex < 0 ? count - 1 : Math.Max(0, currentIndex - pageStep);
                Select(_items[prevIndex].Id);
                EnsureSelectedItemVisible();
                e.Handled = true;
                break;
            }

            case MacKey.Enter:
            {
                if (currentIndex >= 0)
                {
                    SelectionChanged?.Invoke(_items[currentIndex]);
                }
                else
                {
                    Select(_items[0].Id);
                }
                EnsureSelectedItemVisible();
                e.Handled = true;
                break;
            }
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        float w = float.IsInfinity(inner.Width) ? 210f : inner.Width;
        float headerReserve = 0f;
        float footerReserve = 0f;

        if (_header != null && _header.IsVisible)
            headerReserve = _header.Measure(new MacSize(w, float.PositiveInfinity)).Height + 10f;

        float contentH = ComputeContentHeight();
        _contentHeight = contentH;

        if (_footer != null && _footer.IsVisible)
            footerReserve = _footer.Measure(new MacSize(w, float.PositiveInfinity)).Height + 10f;

        float totalH = headerReserve + contentH + footerReserve;
        float finalH = float.IsInfinity(availableSize.Height) ? totalH + Padding.Vertical : availableSize.Height;

        float estViewportH = Math.Max(0f, (finalH - Padding.Vertical) - headerReserve - footerReserve);
        _maxScrollOffsetY = Math.Max(0f, contentH - estViewportH);
        _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, _maxScrollOffsetY);

        _scrollBar.Measure(new MacSize(10f, Math.Max(0f, estViewportH - 4f)));

        return new MacSize(w + Padding.Horizontal, finalH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float topY = inner.Top;
        float bottomY = inner.Bottom;

        if (_header != null && _header.IsVisible)
        {
            if (_header.IsMeasureDirty)
                _header.Measure(new MacSize(inner.Width, float.PositiveInfinity));
            float hh = _header.DesiredSize.Height;
            _header.Arrange(new MacRect(inner.X, topY, inner.Width, hh));
            topY += hh + 10f;
        }

        if (_footer != null && _footer.IsVisible)
        {
            if (_footer.IsMeasureDirty)
                _footer.Measure(new MacSize(inner.Width, float.PositiveInfinity));
            float fh = _footer.DesiredSize.Height;
            _footer.Arrange(new MacRect(inner.X, Math.Max(topY, bottomY - fh), inner.Width, fh));
            bottomY -= fh + 10f;
        }

        float viewportH = Math.Max(0f, bottomY - topY);
        _viewportRect = new MacRect(inner.X, topY, inner.Width, viewportH);

        _itemRects.Clear();
        _sectionRects.Clear();

        float contentY = 0f;
        string? lastSection = null;

        for (int i = 0; i < _items.Count; i++)
        {
            MacSidebarItem item = _items[i];
            if (!string.IsNullOrWhiteSpace(item.Section) &&
                !string.Equals(item.Section, lastSection, StringComparison.Ordinal))
            {
                if (i > 0) contentY += 6f;
                _sectionRects.Add((item.Section!, new MacRect(inner.X + 8f, contentY, Math.Max(0f, inner.Width - 16f), SectionHeaderHeight)));
                contentY += SectionHeaderHeight;
                lastSection = item.Section;
            }

            _itemRects.Add((item, new MacRect(inner.X, contentY, inner.Width, RowHeight)));
            contentY += RowHeight;
            if (i + 1 < _items.Count)
                contentY += RowSpacing;
        }

        _contentHeight = contentY;
        _maxScrollOffsetY = Math.Max(0f, _contentHeight - _viewportRect.Height);
        _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, _maxScrollOffsetY);

        _suppressChildLayoutInvalidation = true;
        _syncingScrollBar = true;
        try
        {
            _scrollBar.ViewportSize = _viewportRect.Height;
            _scrollBar.ExtentSize = _contentHeight;
            _scrollBar.Offset = _scrollOffsetY;

            bool showScrollBar = _maxScrollOffsetY > 0.5f && _viewportRect.Height > 4f;
            _scrollBar.IsVisible = showScrollBar;

            MacRect barRect = showScrollBar
                ? new MacRect(
                    bounds.Right - 11f,
                    _viewportRect.Top + 2f,
                    10f,
                    Math.Max(0f, _viewportRect.Height - 4f))
                : MacRect.Empty;

            if (showScrollBar && _scrollBar.IsMeasureDirty)
                _scrollBar.Measure(barRect.Size);
            _scrollBar.Arrange(barRect);
        }
        finally
        {
            _syncingScrollBar = false;
            _suppressChildLayoutInvalidation = false;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;

        // Frosted vibrancy / Liquid Glass backdrop
        canvas.DrawBackdropBlur(Bounds, MacCornerRadius.Zero, theme.SidebarGlass, squircle: false);

        if (_viewportRect.IsEmpty)
            return;

        float scrollClearance = (_scrollBar.IsVisible && _scrollBar.CanScroll && Padding.Right < 8f)
            ? (8f - Padding.Right)
            : 0f;

        canvas.Save();
        try
        {
            canvas.ClipRect(_viewportRect);

            // Section headers
            MacTextStyle sectionStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 11f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Center
            };

            for (int i = 0; i < _sectionRects.Count; i++)
            {
                (string section, MacRect contentRect) = _sectionRects[i];
                MacRect rect = new(
                    contentRect.X,
                    _viewportRect.Top + contentRect.Y - _scrollOffsetY,
                    contentRect.Width,
                    contentRect.Height);

                if (rect.Bottom < _viewportRect.Top || rect.Top > _viewportRect.Bottom)
                    continue;

                canvas.DrawText(section, rect, sectionStyle);
            }

            float cornerRadius = theme.IsLiquidGlass ? 10f : 7f;

            // Sidebar navigation rows
            for (int i = 0; i < _itemRects.Count; i++)
            {
                (MacSidebarItem item, MacRect contentRect) = _itemRects[i];
                MacRect rect = new(
                    contentRect.X,
                    _viewportRect.Top + contentRect.Y - _scrollOffsetY,
                    contentRect.Width,
                    contentRect.Height);

                if (rect.Bottom < _viewportRect.Top || rect.Top > _viewportRect.Bottom)
                    continue;

                bool isSelected = string.Equals(item.Id, _selectedId, StringComparison.Ordinal);
                bool isHovered = string.Equals(item.Id, _hoveredId, StringComparison.Ordinal);
                bool isPressed = string.Equals(item.Id, _pressedId, StringComparison.Ordinal);

                if (isSelected)
                {
                    if (theme.IsLiquidGlass)
                    {
                        MacColor glassFill = theme.IsDark
                            ? MacColor.AlphaBlend(theme.AccentColor.WithOpacity(0.28), MacColor.FromRgba(255, 255, 255, 0.10))
                            : MacColor.AlphaBlend(theme.AccentColor.WithOpacity(0.18), MacColor.FromRgba(255, 255, 255, 0.72));
                        MacColor rim = theme.IsDark
                            ? MacColor.FromRgba(255, 255, 255, 0.24)
                            : MacColor.FromRgba(255, 255, 255, 0.90);

                        canvas.DrawRoundRect(
                            rect,
                            new MacCornerRadius(cornerRadius),
                            new MacSolidBrush(ApplyElementOpacity(glassFill)),
                            stroke: ApplyElementOpacity(rim),
                            strokeWidth: 1f,
                            squircle: true);
                    }
                    else
                    {
                        MacColor pillFill = isPressed
                            ? theme.AccentSelection.Darken(6)
                            : theme.AccentSelection;
                        canvas.DrawRoundRect(
                            rect,
                            new MacCornerRadius(cornerRadius),
                            new MacSolidBrush(ApplyElementOpacity(pillFill)),
                            squircle: true);
                    }

                    // Inset focus ring drawn inside the selected item rect (clamped to viewport)
                    // so ClipToBounds never clips the halo at the sidebar edges.
                    if (IsFocused && IsEffectivelyEnabled && ShowFocusRing && IsFocusable && IsFocusVisible)
                    {
                        MacRect focusRect = rect.Intersect(_viewportRect).Deflate(1.5f);
                        if (!focusRect.IsEmpty)
                        {
                            canvas.DrawRoundRect(
                                focusRect,
                                new MacCornerRadius(Math.Max(0f, cornerRadius - 1.5f)),
                                fill: null,
                                stroke: ApplyElementOpacity(theme.FocusRingColor),
                                strokeWidth: 3f,
                                squircle: true);
                        }
                    }
                }
                else if (isPressed || isHovered)
                {
                    MacColor hoverFill = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, isPressed ? 0.11 : 0.06)
                        : MacColor.FromRgba(0, 0, 0, isPressed ? 0.08 : 0.045);

                    canvas.DrawRoundRect(
                        rect,
                        new MacCornerRadius(cornerRadius),
                        new MacSolidBrush(ApplyElementOpacity(hoverFill)),
                        squircle: true);
                }

                bool solidAccentSelection = isSelected && !theme.IsLiquidGlass;

                float textLeft = rect.X + 10f;
                if (item.Icon != MacIconGlyph.None)
                {
                    MacRect iconRect = new(rect.X + 10f, rect.Y + (rect.Height - 16f) * 0.5f, 16f, 16f);
                    MacColor iconColor = solidAccentSelection
                        ? theme.AccentForegroundColor
                        : isSelected
                            ? theme.AccentColor
                            : theme.AccentColor.MultiplyOpacity(0.88);
                    MacGlyphPaths.DrawGlyph(canvas, item.Icon, iconRect, ApplyElementOpacity(iconColor), 1.65f);
                    textLeft = iconRect.Right + 9f;
                }

                float textRight = rect.Right - 10f - scrollClearance;
                if (!string.IsNullOrWhiteSpace(item.Badge))
                {
                    MacColor badgeFg = solidAccentSelection
                        ? theme.AccentForegroundColor
                        : isSelected
                            ? theme.AccentColor
                            : theme.SecondaryLabelColor;

                    MacTextStyle badgeStyle = theme.Typography.GetStyle(
                        MacTypographyRole.Caption1,
                        ApplyElementOpacity(badgeFg),
                        MacTextAlignment.Center) with
                    {
                        FontSize = 10.5f,
                        Weight = MacFontWeight.SemiBold,
                        VerticalAlignment = MacVerticalAlignment.Center
                    };

                    float badgeTextW = canvas.MeasureText(item.Badge!, badgeStyle).Width;
                    float badgeW = Math.Max(20f, badgeTextW + 12f);
                    float badgeH = 18f;
                    MacRect badgeRect = new(
                        rect.Right - 8f - scrollClearance - badgeW,
                        rect.Y + (rect.Height - badgeH) * 0.5f,
                        badgeW,
                        badgeH);

                    MacColor badgeBg = solidAccentSelection
                        ? MacColor.FromRgba(255, 255, 255, 0.24)
                        : isSelected
                            ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.15)
                            : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.10) : MacColor.FromRgba(0, 0, 0, 0.07));

                    canvas.DrawRoundRect(
                        badgeRect,
                        new MacCornerRadius(badgeH * 0.5f),
                        new MacSolidBrush(ApplyElementOpacity(badgeBg)),
                        squircle: false);
                    canvas.DrawText(item.Badge!, badgeRect, badgeStyle);
                    textRight = badgeRect.Left - 6f;
                }

                MacColor labelColor = solidAccentSelection
                    ? theme.AccentForegroundColor
                    : isSelected
                        ? theme.LabelColor
                        : theme.LabelColor.MultiplyOpacity(0.92);
                MacTextStyle itemStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    ApplyElementOpacity(labelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13f,
                    Weight = isSelected ? MacFontWeight.SemiBold : MacFontWeight.Regular,
                    VerticalAlignment = MacVerticalAlignment.Center
                };

                if (textRight > textLeft)
                {
                    canvas.DrawText(item.Title, new MacRect(textLeft, rect.Y, textRight - textLeft, rect.Height), itemStyle);
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        for (int i = 0; i < Children.Count; i++)
        {
            MacElement child = Children[i];
            if (ReferenceEquals(child, _scrollBar))
                continue;
            child.Render(canvas);
        }

        if (_scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            _scrollBar.Render(canvas);
        }
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.List;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(Name))
            return Name!;
        return "Sidebar";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        MacSidebarItem? selected = SelectedItem;
        return selected != null && !string.IsNullOrEmpty(selected.Title) ? selected.Title : null;
    }
}
