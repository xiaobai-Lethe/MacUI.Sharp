using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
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
/// section headers, rounded selection capsules, accent icons, count badges, and header/footer slots.
/// </summary>
public class MacSidebar : MacElement
{
    private const float RowHeight = 32f;
    private const float RowSpacing = 2f;
    private const float SectionHeaderHeight = 26f;

    private readonly List<MacSidebarItem> _items = new();
    private readonly List<(MacSidebarItem Item, MacRect Rect)> _itemRects = new();
    private readonly List<(string Section, MacRect Rect)> _sectionRects = new();

    private string? _selectedId;
    private string? _hoveredId;
    private string? _pressedId;
    private MacElement? _header;
    private MacElement? _footer;

    public event Action<MacSidebarItem>? SelectionChanged;

    public MacSidebar()
    {
        Width = 228f;
        Padding = new MacThickness(10f, 10f, 10f, 10f);
        ClipToBounds = true;
        IsFocusable = true;
    }

    public IReadOnlyList<MacSidebarItem> Items => _items;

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
            if (_footer != null) AddChild(_footer);
            InvalidateMeasure();
            InvalidateVisual();
        }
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

    private MacSidebarItem? HitTestItem(MacPoint point)
    {
        for (int i = 0; i < _itemRects.Count; i++)
        {
            if (_itemRects[i].Rect.Contains(point))
                return _itemRects[i].Item;
        }
        return null;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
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
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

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
        if (_pressedId == null)
            return;

        string pressed = _pressedId;
        _pressedId = null;

        MacSidebarItem? hit = HitTestItem(e.Position);
        if (hit != null && string.Equals(hit.Id, pressed, StringComparison.Ordinal))
        {
            Select(hit.Id);
        }

        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled)
            return;

        MacElement? focused = MacWindowRoot.FindFor(this)?.FocusManager.FocusedElement;
        if (focused != null && !ReferenceEquals(focused, this))
            return;

        int count = _itemRects.Count > 0 ? _itemRects.Count : _items.Count;
        if (count == 0)
            return;

        MacSidebarItem GetItemAt(int index) => _itemRects.Count > 0 ? _itemRects[index].Item : _items[index];

        int currentIndex = -1;
        if (!string.IsNullOrEmpty(_selectedId))
        {
            for (int i = 0; i < count; i++)
            {
                if (string.Equals(GetItemAt(i).Id, _selectedId, StringComparison.Ordinal))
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
                Select(GetItemAt(nextIndex).Id);
                e.Handled = true;
                break;
            }

            case MacKey.Up:
            {
                int prevIndex = currentIndex < 0 ? count - 1 : Math.Max(0, currentIndex - 1);
                Select(GetItemAt(prevIndex).Id);
                e.Handled = true;
                break;
            }

            case MacKey.Home:
                Select(GetItemAt(0).Id);
                e.Handled = true;
                break;

            case MacKey.End:
                Select(GetItemAt(count - 1).Id);
                e.Handled = true;
                break;

            case MacKey.Enter:
            {
                if (currentIndex >= 0)
                {
                    SelectionChanged?.Invoke(GetItemAt(currentIndex));
                }
                else
                {
                    Select(GetItemAt(0).Id);
                }
                e.Handled = true;
                break;
            }
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        float w = float.IsInfinity(inner.Width) ? 210f : inner.Width;
        float h = 0f;

        if (_header != null && _header.IsVisible)
            h += _header.Measure(new MacSize(w, float.PositiveInfinity)).Height + 10f;

        string? lastSection = null;
        for (int i = 0; i < _items.Count; i++)
        {
            MacSidebarItem item = _items[i];
            if (!string.IsNullOrWhiteSpace(item.Section) &&
                !string.Equals(item.Section, lastSection, StringComparison.Ordinal))
            {
                h += SectionHeaderHeight + (i > 0 ? 6f : 0f);
                lastSection = item.Section;
            }
            h += RowHeight + RowSpacing;
        }

        if (_footer != null && _footer.IsVisible)
            h += _footer.Measure(new MacSize(w, float.PositiveInfinity)).Height + 10f;

        float finalH = float.IsInfinity(availableSize.Height) ? h + Padding.Vertical : availableSize.Height;
        return new MacSize(w + Padding.Horizontal, finalH);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float topY = inner.Top;
        float bottomY = inner.Bottom;

        if (_header != null && _header.IsVisible)
        {
            float hh = _header.DesiredSize.Height;
            _header.Arrange(new MacRect(inner.X, topY, inner.Width, hh));
            topY += hh + 10f;
        }

        if (_footer != null && _footer.IsVisible)
        {
            float fh = _footer.DesiredSize.Height;
            _footer.Arrange(new MacRect(inner.X, Math.Max(topY, bottomY - fh), inner.Width, fh));
            bottomY -= fh + 10f;
        }

        _itemRects.Clear();
        _sectionRects.Clear();

        float y = topY;
        string? lastSection = null;

        for (int i = 0; i < _items.Count; i++)
        {
            MacSidebarItem item = _items[i];
            if (!string.IsNullOrWhiteSpace(item.Section) &&
                !string.Equals(item.Section, lastSection, StringComparison.Ordinal))
            {
                if (i > 0) y += 6f;
                _sectionRects.Add((item.Section!, new MacRect(inner.X + 8f, y, Math.Max(0f, inner.Width - 16f), SectionHeaderHeight)));
                y += SectionHeaderHeight;
                lastSection = item.Section;
            }

            if (y + RowHeight <= bottomY + 4f)
            {
                _itemRects.Add((item, new MacRect(inner.X, y, inner.Width, RowHeight)));
            }

            y += RowHeight + RowSpacing;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;

        // Frosted vibrancy / Liquid Glass backdrop
        canvas.DrawBackdropBlur(Bounds, MacCornerRadius.Zero, theme.SidebarGlass, squircle: false);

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
            (string section, MacRect rect) = _sectionRects[i];
            canvas.DrawText(section, rect, sectionStyle);
        }

        float cornerRadius = theme.IsLiquidGlass ? 10f : 7f;

        // Sidebar navigation rows
        for (int i = 0; i < _itemRects.Count; i++)
        {
            (MacSidebarItem item, MacRect rect) = _itemRects[i];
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

                // Inset focus ring drawn inside the selected item rect (clamped to Bounds)
                // so ClipToBounds never clips the halo at the sidebar edges.
                if (IsFocused && IsEffectivelyEnabled && ShowFocusRing && IsFocusable && IsFocusVisible)
                {
                    MacRect focusRect = rect.Intersect(Bounds).Deflate(1.5f);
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

            float textRight = rect.Right - 10f;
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
                MacRect badgeRect = new(rect.Right - 8f - badgeW, rect.Y + (rect.Height - badgeH) * 0.5f, badgeW, badgeH);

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
}
