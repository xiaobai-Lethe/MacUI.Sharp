using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Row model displayed inside a <see cref="MacListView"/>.
/// </summary>
public sealed record MacListItem(
    string Id,
    string Title,
    string? Subtitle = null,
    string? TrailingText = null,
    MacIconGlyph Icon = MacIconGlyph.None);

/// <summary>
/// Authentic Apple macOS Finder-style list view featuring alternating row stripes,
/// rounded 6px accent selection pills, hover feedback, leading icons, subtitles, trailing metadata,
/// and keyboard arrow navigation.
/// </summary>
public class MacListView : MacElement
{
    private readonly List<MacListItem> _items = new();
    private int _selectedIndex = -1;
    private int _hoveredIndex = -1;
    private float _rowHeight = 36f;
    private bool _showAlternatingRows = true;

    public event Action<MacListItem?>? SelectionChanged;

    public MacListView()
    {
        IsFocusable = true;
        ClipToBounds = true;
        Padding = new MacThickness(6f);
    }

    public IReadOnlyList<MacListItem> Items => _items;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int clamped = _items.Count == 0 ? -1 : MathHelper.Clamp(value, -1, _items.Count - 1);
            if (_selectedIndex == clamped) return;
            _selectedIndex = clamped;
            InvalidateVisual();
            SelectionChanged?.Invoke(SelectedItem);
        }
    }

    public MacListItem? SelectedItem =>
        _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;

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

    public MacListView AddItem(MacListItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        _items.Add(item);
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacListView AddItems(IEnumerable<MacListItem> items)
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        _items.AddRange(items);
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public void ClearItems()
    {
        _items.Clear();
        _selectedIndex = -1;
        _hoveredIndex = -1;
        InvalidateMeasure();
        InvalidateVisual();
    }

    public bool Select(string id)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Id, id, StringComparison.Ordinal))
            {
                SelectedIndex = i;
                return true;
            }
        }
        return false;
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

    private int HitTestRow(MacPoint point)
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (!inner.Contains(point))
            return -1;

        float rh = GetEffectiveRowHeight();
        int idx = (int)((point.Y - inner.Y) / rh);
        return idx >= 0 && idx < _items.Count ? idx : -1;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        int idx = HitTestRow(e.Position);
        Cursor = idx >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
        if (_hoveredIndex != idx)
        {
            _hoveredIndex = idx;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredIndex != -1)
        {
            _hoveredIndex = -1;
            InvalidateVisual();
        }
        Cursor = MacCursorType.Arrow;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        int idx = HitTestRow(e.Position);
        if (idx >= 0)
        {
            SelectedIndex = idx;
            e.Handled = true;
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _items.Count == 0)
            return;

        switch (e.Key)
        {
            case MacKey.Down:
                SelectedIndex = _selectedIndex < 0 ? 0 : Math.Min(_items.Count - 1, _selectedIndex + 1);
                e.Handled = true;
                break;
            case MacKey.Up:
                SelectedIndex = _selectedIndex <= 0 ? 0 : _selectedIndex - 1;
                e.Handled = true;
                break;
            case MacKey.Home:
                SelectedIndex = 0;
                e.Handled = true;
                break;
            case MacKey.End:
                SelectedIndex = _items.Count - 1;
                e.Handled = true;
                break;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float rh = GetEffectiveRowHeight();
        float totalH = _items.Count * rh + Padding.Vertical;
        float w = float.IsInfinity(availableSize.Width) ? 320f : availableSize.Width;
        return new MacSize(w, Math.Max(rh + Padding.Vertical, totalH));
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacCornerRadius containerRadius = new(theme.IsLiquidGlass ? 12f : 8f);

        // Recessed Finder list container background
        MacColor bg = theme.IsDark ? MacColor.FromRgba(30, 30, 32, 0.85) : theme.InputBackground;
        canvas.DrawRoundRect(
            Bounds,
            containerRadius,
            new MacSolidBrush(ApplyElementOpacity(bg)),
            stroke: ApplyElementOpacity(theme.BorderLow),
            strokeWidth: 1f,
            squircle: true);

        MacRect inner = Bounds.Deflate(Padding);
        float rh = GetEffectiveRowHeight();
        float rowRadius = theme.IsLiquidGlass ? 8f : 6f;

        for (int i = 0; i < _items.Count; i++)
        {
            float rowY = inner.Y + i * rh;
            if (rowY > Bounds.Bottom)
                break;

            MacRect rowRect = new(inner.X, rowY, inner.Width, rh);
            MacListItem item = _items[i];
            bool selected = i == _selectedIndex;
            bool hovered = i == _hoveredIndex;

            if (selected)
            {
                MacBrush selBrush = MacLinearGradientBrush.Vertical(
                    ApplyElementOpacity(theme.AccentLight),
                    ApplyElementOpacity(theme.AccentColor));
                canvas.DrawRoundRect(rowRect, new MacCornerRadius(rowRadius), selBrush, squircle: true);
            }
            else if (hovered)
            {
                MacColor hoverBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.06)
                    : MacColor.FromRgba(0, 0, 0, 0.045);
                canvas.DrawRoundRect(rowRect, new MacCornerRadius(rowRadius), new MacSolidBrush(ApplyElementOpacity(hoverBg)), squircle: true);
            }
            else if (_showAlternatingRows && (i % 2 == 1))
            {
                MacColor stripeBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.025)
                    : MacColor.FromRgba(0, 0, 0, 0.022);
                canvas.DrawRoundRect(rowRect, new MacCornerRadius(rowRadius), new MacSolidBrush(ApplyElementOpacity(stripeBg)), squircle: true);
            }

            float textLeft = rowRect.X + 10f;
            float textRight = rowRect.Right - 10f;

            if (item.Icon != MacIconGlyph.None)
            {
                MacRect iconRect = new(rowRect.X + 10f, rowRect.Y + (rowRect.Height - 16f) * 0.5f, 16f, 16f);
                MacColor iconColor = selected ? MacColor.White : theme.AccentColor;
                MacGlyphPaths.DrawGlyph(canvas, item.Icon, iconRect, ApplyElementOpacity(iconColor), 1.6f);
                textLeft = iconRect.Right + 10f;
            }

            if (!string.IsNullOrWhiteSpace(item.TrailingText))
            {
                MacColor trailColor = selected
                    ? MacColor.FromRgba(255, 255, 255, 0.85)
                    : theme.SecondaryLabelColor;
                MacTextStyle trailStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    ApplyElementOpacity(trailColor),
                    MacTextAlignment.End) with
                {
                    FontSize = 12f,
                    VerticalAlignment = MacVerticalAlignment.Center
                };

                float trailW = Math.Min(rowRect.Width * 0.4f, MacTextMetrics.MeasureSingleLineWidth(item.TrailingText!, trailStyle) + 6f);
                MacRect trailRect = new(rowRect.Right - 10f - trailW, rowRect.Y, trailW, rowRect.Height);
                canvas.DrawText(item.TrailingText!, trailRect, trailStyle);
                textRight = trailRect.Left - 8f;
            }

            float availTextW = Math.Max(0f, textRight - textLeft);
            if (availTextW <= 0f)
                continue;

            MacColor titleColor = selected ? MacColor.White : theme.LabelColor;
            if (!string.IsNullOrWhiteSpace(item.Subtitle))
            {
                MacTextStyle titleStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    ApplyElementOpacity(titleColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13f,
                    Weight = MacFontWeight.Medium,
                    VerticalAlignment = MacVerticalAlignment.Bottom
                };
                MacColor subColor = selected
                    ? MacColor.FromRgba(255, 255, 255, 0.80)
                    : theme.SecondaryLabelColor;
                MacTextStyle subStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    ApplyElementOpacity(subColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 11f,
                    VerticalAlignment = MacVerticalAlignment.Top
                };

                canvas.DrawText(item.Title, new MacRect(textLeft, rowRect.Y + 6f, availTextW, 18f), titleStyle);
                canvas.DrawText(item.Subtitle!, new MacRect(textLeft, rowRect.Y + 25f, availTextW, 15f), subStyle);
            }
            else
            {
                MacTextStyle titleStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    ApplyElementOpacity(titleColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13f,
                    Weight = selected ? MacFontWeight.Medium : MacFontWeight.Regular,
                    VerticalAlignment = MacVerticalAlignment.Center
                };
                canvas.DrawText(item.Title, new MacRect(textLeft, rowRect.Y, availTextW, rowRect.Height), titleStyle);
            }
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
        return "List View";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        MacListItem? selected = SelectedItem;
        if (selected != null && !string.IsNullOrEmpty(selected.Title))
            return selected.Title;

        int count = _items.Count;
        return count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " item" : " items");
    }
}
