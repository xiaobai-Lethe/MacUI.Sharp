using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Hierarchical item model displayed inside a <see cref="MacColumnView"/> (macOS Finder Miller Columns).
/// </summary>
public sealed class MacColumnItem
{
    private List<MacColumnItem> _children = new();
    private Dictionary<string, string> _detailMetadata = new(StringComparer.Ordinal);
    private bool _isFolder;

    public MacColumnItem()
    {
    }

    public MacColumnItem(
        string id,
        string title,
        string? subtitle = null,
        MacIconGlyph icon = MacIconGlyph.None,
        bool isFolder = false,
        MacColor? accentTag = null,
        IReadOnlyDictionary<string, string>? detailMetadata = null)
    {
        Id = id ?? string.Empty;
        Title = title ?? string.Empty;
        Subtitle = subtitle;
        Icon = icon;
        _isFolder = isFolder;
        AccentTag = accentTag;

        if (detailMetadata != null)
        {
            foreach (KeyValuePair<string, string> kv in detailMetadata)
            {
                _detailMetadata[kv.Key] = kv.Value;
            }
        }
    }

    public string Id { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Subtitle { get; set; }

    public MacIconGlyph Icon { get; set; } = MacIconGlyph.None;

    public Dictionary<string, string> DetailMetadata
    {
        get => _detailMetadata;
        set => _detailMetadata = value ?? new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public List<MacColumnItem> Children
    {
        get => _children;
        set => _children = value ?? new List<MacColumnItem>();
    }

    public bool IsFolder
    {
        get => _isFolder || _children.Count > 0;
        set => _isFolder = value;
    }

    public MacColor? AccentTag { get; set; }

    public MacColumnItem AddChild(MacColumnItem child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));
        _children.Add(child);
        return this;
    }

    public MacColumnItem AddChildren(IEnumerable<MacColumnItem> children)
    {
        if (children == null)
            throw new ArgumentNullException(nameof(children));
        foreach (MacColumnItem child in children)
        {
            if (child != null)
                _children.Add(child);
        }
        return this;
    }

    public MacColumnItem WithMetadata(string key, string value)
    {
        if (!string.IsNullOrEmpty(key))
            _detailMetadata[key] = value ?? string.Empty;
        return this;
    }
}

/// <summary>
/// Authentic Apple macOS Finder Miller Columns (<c>NSBrowser</c>) control rendering side-by-side
/// scrollable hierarchy columns separated by crisp 1px dividers, muted secondary parent trail highlights,
/// vibrant accent selection in the active column, full arrow-key navigation, horizontal scrolling,
/// and an optional trailing Finder preview inspector column for leaf items.
/// </summary>
public class MacColumnView : MacElement
{
    private const float ColumnPadX = 6f;
    private const float ColumnPadY = 6f;
    private const float HorizontalScrollBarHeight = 8f;

    private readonly List<MacColumnItem> _rootItems = new();
    private readonly List<MacColumnItem> _selectedPath = new();
    private readonly List<float> _columnScrollY = new();

    private float _columnWidth = 190f;
    private float _previewColumnWidth = 240f;
    private float _rowHeight = 26f;
    private bool _showPreviewColumn = true;
    private float _horizontalScrollOffset;
    private int _activeColumnIndex;

    private int _hoveredColumn = -1;
    private int _hoveredRow = -1;

    /// <summary>
    /// Raised whenever <see cref="SelectedPath"/> changes.
    /// </summary>
    public event Action<IReadOnlyList<MacColumnItem>>? SelectionChanged;

    /// <summary>
    /// Raised when a leaf item is double-clicked or activated via the Enter key.
    /// </summary>
    public event Action<MacColumnItem>? ItemActivated;

    public MacColumnView()
    {
        IsFocusable = true;
        Cursor = MacCursorType.Arrow;
    }

    public IReadOnlyList<MacColumnItem> RootItems
    {
        get => _rootItems;
        set => SetRootItems(value);
    }

    public float ColumnWidth
    {
        get => _columnWidth;
        set
        {
            float clamped = Math.Max(120f, value);
            if (MathHelper.Approximately(_columnWidth, clamped))
                return;
            _columnWidth = clamped;
            ClampHorizontalScroll();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float PreviewColumnWidth
    {
        get => _previewColumnWidth;
        set
        {
            float clamped = Math.Max(160f, value);
            if (MathHelper.Approximately(_previewColumnWidth, clamped))
                return;
            _previewColumnWidth = clamped;
            ClampHorizontalScroll();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float RowHeight
    {
        get => _rowHeight;
        set
        {
            float clamped = Math.Max(22f, value);
            if (MathHelper.Approximately(_rowHeight, clamped))
                return;
            _rowHeight = clamped;
            InvalidateVisual();
        }
    }

    public bool ShowPreviewColumn
    {
        get => _showPreviewColumn;
        set
        {
            if (_showPreviewColumn == value)
                return;
            _showPreviewColumn = value;
            ClampHorizontalScroll();
            InvalidateVisual();
        }
    }

    public float HorizontalScrollOffset
    {
        get => _horizontalScrollOffset;
        set
        {
            float clamped = MathHelper.Clamp(value, 0f, MaxHorizontalScrollOffset);
            if (MathHelper.Approximately(_horizontalScrollOffset, clamped))
                return;
            _horizontalScrollOffset = clamped;
            InvalidateVisual();
        }
    }

    public float MaxHorizontalScrollOffset
    {
        get
        {
            float viewportW = Bounds.IsEmpty ? 0f : Bounds.Deflate(Padding).Width;
            if (viewportW <= 0f)
                return 0f;

            float contentW = ComputeTotalContentWidth();
            return Math.Max(0f, contentW - viewportW);
        }
    }

    public int ActiveColumnIndex => _activeColumnIndex;

    public IReadOnlyList<MacColumnItem> SelectedPath => _selectedPath;

    public MacColumnItem? SelectedItem =>
        _selectedPath.Count > 0 ? _selectedPath[_selectedPath.Count - 1] : null;

    public int VisibleColumnCount => ResolveItemColumns().Count;

    public MacColumnView AddRootItem(MacColumnItem item)
    {
        if (item == null)
            throw new ArgumentNullException(nameof(item));
        _rootItems.Add(item);
        EnsureColumnScrollCapacity();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacColumnView AddRootItems(IEnumerable<MacColumnItem> items)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));
        foreach (MacColumnItem item in items)
        {
            if (item != null)
                _rootItems.Add(item);
        }
        EnsureColumnScrollCapacity();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public void SetRootItems(IEnumerable<MacColumnItem>? items)
    {
        _rootItems.Clear();
        if (items != null)
        {
            foreach (MacColumnItem item in items)
            {
                if (item != null)
                    _rootItems.Add(item);
            }
        }

        bool hadSelection = _selectedPath.Count > 0;
        _selectedPath.Clear();
        _activeColumnIndex = 0;
        _horizontalScrollOffset = 0f;
        _columnScrollY.Clear();
        EnsureColumnScrollCapacity();
        InvalidateMeasure();
        InvalidateVisual();

        if (hadSelection)
            SelectionChanged?.Invoke(Array.Empty<MacColumnItem>());
    }

    public void ClearItems()
    {
        SetRootItems(null);
    }

    public void SelectPath(IEnumerable<MacColumnItem>? path)
    {
        var next = new List<MacColumnItem>();
        if (path != null)
        {
            IReadOnlyList<MacColumnItem> level = _rootItems;
            foreach (MacColumnItem item in path)
            {
                if (item == null)
                    return;

                bool found = false;
                for (int i = 0; i < level.Count; i++)
                {
                    if (ReferenceEquals(level[i], item))
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                    return;

                next.Add(item);
                level = item.Children;
            }
        }

        if (PathsEqual(_selectedPath, next))
            return;

        _selectedPath.Clear();
        _selectedPath.AddRange(next);
        _activeColumnIndex = Math.Max(0, _selectedPath.Count - 1);
        EnsureColumnScrollCapacity();
        ScrollToRevealRightmostColumn();
        InvalidateVisual();
        SelectionChanged?.Invoke(_selectedPath.ToArray());
    }

    public void SelectByIds(IEnumerable<string>? ids)
    {
        if (ids == null)
        {
            ClearSelection();
            return;
        }

        var resolved = new List<MacColumnItem>();
        IReadOnlyList<MacColumnItem> level = _rootItems;
        foreach (string id in ids)
        {
            MacColumnItem? match = null;
            for (int i = 0; i < level.Count; i++)
            {
                if (string.Equals(level[i].Id, id, StringComparison.Ordinal))
                {
                    match = level[i];
                    break;
                }
            }
            if (match == null)
                return;

            resolved.Add(match);
            level = match.Children;
        }

        SelectPath(resolved);
    }

    public void ClearSelection()
    {
        if (_selectedPath.Count == 0)
            return;

        _selectedPath.Clear();
        _activeColumnIndex = 0;
        _horizontalScrollOffset = 0f;
        EnsureColumnScrollCapacity();
        InvalidateVisual();
        SelectionChanged?.Invoke(Array.Empty<MacColumnItem>());
    }

    private List<IReadOnlyList<MacColumnItem>> ResolveItemColumns()
    {
        var columns = new List<IReadOnlyList<MacColumnItem>> { _rootItems };
        for (int i = 0; i < _selectedPath.Count; i++)
        {
            if (_selectedPath[i].IsFolder)
                columns.Add(_selectedPath[i].Children);
            else
                break;
        }
        return columns;
    }

    private bool HasActivePreviewColumn() =>
        _showPreviewColumn && SelectedItem != null && !SelectedItem.IsFolder;

    private float ComputeTotalContentWidth()
    {
        List<IReadOnlyList<MacColumnItem>> columns = ResolveItemColumns();
        int itemColCount = columns.Count;
        bool hasPreview = HasActivePreviewColumn();

        float width = itemColCount * _columnWidth + Math.Max(0, itemColCount - 1);
        if (hasPreview)
            width += 1f + _previewColumnWidth;
        return width;
    }

    private void EnsureColumnScrollCapacity()
    {
        int count = Math.Max(1, ResolveItemColumns().Count);
        while (_columnScrollY.Count < count)
            _columnScrollY.Add(0f);
        while (_columnScrollY.Count > count)
            _columnScrollY.RemoveAt(_columnScrollY.Count - 1);
    }

    private void ClampHorizontalScroll()
    {
        _horizontalScrollOffset = MathHelper.Clamp(_horizontalScrollOffset, 0f, MaxHorizontalScrollOffset);
    }

    private void ScrollToRevealRightmostColumn()
    {
        float maxH = MaxHorizontalScrollOffset;
        if (maxH > 0f)
            _horizontalScrollOffset = maxH;
        else
            _horizontalScrollOffset = 0f;
    }

    private void EnsureItemVisibleInColumn(int columnIndex, int itemIndex)
    {
        if (columnIndex < 0 || columnIndex >= _columnScrollY.Count || itemIndex < 0 || Bounds.IsEmpty)
            return;

        MacRect inner = Bounds.Deflate(Padding);
        float scrollBarReserve = MaxHorizontalScrollOffset > 0.5f ? HorizontalScrollBarHeight : 0f;
        float viewportH = Math.Max(1f, inner.Height - ColumnPadY * 2f - scrollBarReserve);

        float itemTop = itemIndex * _rowHeight;
        float itemBottom = itemTop + _rowHeight;
        float scrollY = _columnScrollY[columnIndex];

        if (itemTop < scrollY)
            _columnScrollY[columnIndex] = itemTop;
        else if (itemBottom > scrollY + viewportH)
            _columnScrollY[columnIndex] = itemBottom - viewportH;
    }

    private void SelectItemAt(int columnIndex, MacColumnItem item)
    {
        while (_selectedPath.Count > columnIndex)
            _selectedPath.RemoveAt(_selectedPath.Count - 1);

        _selectedPath.Add(item);
        _activeColumnIndex = columnIndex;

        // Reset vertical scroll for any newly opened deeper columns
        EnsureColumnScrollCapacity();
        for (int i = columnIndex + 1; i < _columnScrollY.Count; i++)
            _columnScrollY[i] = 0f;

        ScrollToRevealRightmostColumn();
        InvalidateVisual();
        SelectionChanged?.Invoke(_selectedPath.ToArray());
    }

    private static bool PathsEqual(IReadOnlyList<MacColumnItem> a, IReadOnlyList<MacColumnItem> b)
    {
        if (a.Count != b.Count)
            return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (!ReferenceEquals(a[i], b[i]))
                return false;
        }
        return true;
    }

    private bool HitTestItem(MacPoint point, out int columnIndex, out int rowIndex)
    {
        columnIndex = -1;
        rowIndex = -1;
        if (Bounds.IsEmpty)
            return false;

        MacRect inner = Bounds.Deflate(Padding);
        if (!inner.Contains(point))
            return false;

        List<IReadOnlyList<MacColumnItem>> columns = ResolveItemColumns();
        float contentX = point.X - inner.X + _horizontalScrollOffset;
        if (contentX < 0f)
            return false;

        int col = (int)Math.Floor(contentX / (_columnWidth + 1f));
        if (col < 0 || col >= columns.Count)
            return false;

        float localColX = contentX - col * (_columnWidth + 1f);
        if (localColX > _columnWidth)
            return false;

        EnsureColumnScrollCapacity();
        float scrollY = _columnScrollY[col];
        float localY = point.Y - (inner.Y + ColumnPadY) + scrollY;
        if (localY < 0f)
            return false;

        int row = (int)Math.Floor(localY / _rowHeight);
        if (row < 0 || row >= columns[col].Count)
            return false;

        columnIndex = col;
        rowIndex = row;
        return true;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (HitTestItem(e.Position, out int col, out int row))
        {
            if (_hoveredColumn != col || _hoveredRow != row)
            {
                _hoveredColumn = col;
                _hoveredRow = row;
                InvalidateVisual();
            }
        }
        else if (_hoveredColumn != -1 || _hoveredRow != -1)
        {
            _hoveredColumn = -1;
            _hoveredRow = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_hoveredColumn != -1 || _hoveredRow != -1)
        {
            _hoveredColumn = -1;
            _hoveredRow = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (HitTestItem(e.Position, out int col, out int row))
        {
            List<IReadOnlyList<MacColumnItem>> columns = ResolveItemColumns();
            MacColumnItem item = columns[col][row];
            SelectItemAt(col, item);
            EnsureItemVisibleInColumn(col, row);

            if (e.ClickCount >= 2 && !item.IsFolder)
            {
                ItemActivated?.Invoke(item);
            }

            e.Handled = true;
            return;
        }

        // Clicking empty column area focuses that column
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.Contains(e.Position))
        {
            List<IReadOnlyList<MacColumnItem>> columns = ResolveItemColumns();
            float contentX = e.Position.X - inner.X + _horizontalScrollOffset;
            int colIdx = (int)Math.Floor(contentX / (_columnWidth + 1f));
            if (colIdx >= 0 && colIdx < columns.Count)
            {
                _activeColumnIndex = colIdx;
                InvalidateVisual();
            }
            e.Handled = true;
        }
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || Bounds.IsEmpty)
            return;

        MacRect inner = Bounds.Deflate(Padding);
        if (!inner.Contains(e.Position))
            return;

        bool shiftHeld = (e.Modifiers & MacKeyModifiers.Shift) != 0;
        float horizDelta = Math.Abs(e.DeltaX) > 0.001f ? e.DeltaX : (shiftHeld ? e.DeltaY : 0f);
        if (Math.Abs(horizDelta) > 0.001f)
        {
            if (MaxHorizontalScrollOffset > 0.5f)
            {
                float beforeH = _horizontalScrollOffset;
                HorizontalScrollOffset = _horizontalScrollOffset - horizDelta * 36f;
                if (!MathHelper.Approximately(beforeH, _horizontalScrollOffset))
                {
                    e.Handled = true;
                    return;
                }
            }

            if (shiftHeld || Math.Abs(e.DeltaY) <= 0.001f)
                return;
        }

        if (Math.Abs(e.DeltaY) <= 0.001f)
            return;

        List<IReadOnlyList<MacColumnItem>> columns = ResolveItemColumns();
        float contentX = e.Position.X - inner.X + _horizontalScrollOffset;
        int col = (int)Math.Floor(contentX / (_columnWidth + 1f));
        if (col >= 0 && col < columns.Count)
        {
            EnsureColumnScrollCapacity();
            float scrollBarReserve = MaxHorizontalScrollOffset > 0.5f ? HorizontalScrollBarHeight : 0f;
            float viewportH = Math.Max(1f, inner.Height - ColumnPadY * 2f - scrollBarReserve);
            float maxY = Math.Max(0f, columns[col].Count * _rowHeight - viewportH);
            if (maxY > 0.5f)
            {
                float beforeY = _columnScrollY[col];
                float nextY = MathHelper.Clamp(beforeY - e.DeltaY * 32f, 0f, maxY);
                if (!MathHelper.Approximately(beforeY, nextY))
                {
                    _columnScrollY[col] = nextY;
                    InvalidateVisual();
                    e.Handled = true;
                }
            }
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        List<IReadOnlyList<MacColumnItem>> columns = ResolveItemColumns();
        if (columns.Count == 0)
            return;

        int activeCol = MathHelper.Clamp(_activeColumnIndex, 0, columns.Count - 1);
        IReadOnlyList<MacColumnItem> activeItems = columns[activeCol];

        switch (e.Key)
        {
            case MacKey.Down:
                MoveVerticalSelection(activeCol, activeItems, +1);
                e.Handled = true;
                break;

            case MacKey.Up:
                MoveVerticalSelection(activeCol, activeItems, -1);
                e.Handled = true;
                break;

            case MacKey.Home:
                if (activeItems.Count > 0)
                {
                    SelectItemAt(activeCol, activeItems[0]);
                    EnsureItemVisibleInColumn(activeCol, 0);
                }
                e.Handled = true;
                break;

            case MacKey.End:
                if (activeItems.Count > 0)
                {
                    int last = activeItems.Count - 1;
                    SelectItemAt(activeCol, activeItems[last]);
                    EnsureItemVisibleInColumn(activeCol, last);
                }
                e.Handled = true;
                break;

            case MacKey.Right:
                StepIntoChildColumn(activeCol);
                e.Handled = true;
                break;

            case MacKey.Left:
                StepToParentColumn(activeCol);
                e.Handled = true;
                break;

            case MacKey.Enter:
                if (activeCol < _selectedPath.Count)
                {
                    MacColumnItem current = _selectedPath[activeCol];
                    if (current.IsFolder)
                        StepIntoChildColumn(activeCol);
                    else
                        ItemActivated?.Invoke(current);
                }
                e.Handled = true;
                break;
        }
    }

    private void MoveVerticalSelection(int columnIndex, IReadOnlyList<MacColumnItem> items, int step)
    {
        if (items.Count == 0)
            return;

        int currentIdx = -1;
        if (columnIndex < _selectedPath.Count)
        {
            MacColumnItem current = _selectedPath[columnIndex];
            for (int i = 0; i < items.Count; i++)
            {
                if (ReferenceEquals(items[i], current))
                {
                    currentIdx = i;
                    break;
                }
            }
        }

        int nextIdx = currentIdx < 0
            ? (step > 0 ? 0 : items.Count - 1)
            : MathHelper.Clamp(currentIdx + step, 0, items.Count - 1);

        if (nextIdx != currentIdx)
        {
            SelectItemAt(columnIndex, items[nextIdx]);
            EnsureItemVisibleInColumn(columnIndex, nextIdx);
        }
    }

    private void StepIntoChildColumn(int activeCol)
    {
        if (activeCol >= _selectedPath.Count)
            return;

        MacColumnItem current = _selectedPath[activeCol];
        if (!current.IsFolder || current.Children.Count == 0)
            return;

        int childCol = activeCol + 1;
        MacColumnItem firstChild = current.Children[0];
        SelectItemAt(childCol, firstChild);
        EnsureItemVisibleInColumn(childCol, 0);
    }

    private void StepToParentColumn(int activeCol)
    {
        if (activeCol <= 0)
            return;

        int parentCol = activeCol - 1;
        while (_selectedPath.Count > parentCol + 1)
            _selectedPath.RemoveAt(_selectedPath.Count - 1);

        _activeColumnIndex = parentCol;
        EnsureColumnScrollCapacity();
        ClampHorizontalScroll();
        InvalidateVisual();
        SelectionChanged?.Invoke(_selectedPath.ToArray());
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float contentW = Math.Max(_columnWidth * 2f, ComputeTotalContentWidth());
        float w = float.IsInfinity(availableSize.Width) ? contentW : availableSize.Width;
        float h = float.IsInfinity(availableSize.Height) ? 340f : availableSize.Height;
        return new MacSize(Math.Max(220f, w), Math.Max(140f, h));
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        base.ArrangeOverride(bounds);
        ClampHorizontalScroll();
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float radius = theme.IsLiquidGlass ? 12f : 8f;
        MacCornerRadius corner = new(radius);

        // Outer macOS Finder surface chrome
        if (theme.IsLiquidGlass)
        {
            canvas.DrawShadow(Bounds, corner, theme.CardShadow, squircle: true);
            canvas.DrawBackdropBlur(Bounds, corner, theme.CardGlass, squircle: true);
            canvas.DrawRoundRect(
                Bounds,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(IsFocused ? theme.AccentColor.WithOpacity(0.65) : theme.BorderMid),
                strokeWidth: 0.9f,
                squircle: true);
        }
        else
        {
            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(theme.CardBackground)),
                stroke: ApplyElementOpacity(IsFocused ? theme.AccentColor.WithOpacity(0.65) : theme.BorderMid),
                strokeWidth: 0.9f,
                squircle: true);
        }

        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        canvas.Save();
        canvas.ClipRoundRect(inner, new MacCornerRadius(Math.Max(0f, radius - 1f)), squircle: true);

        List<IReadOnlyList<MacColumnItem>> columns = ResolveItemColumns();
        EnsureColumnScrollCapacity();

        float maxHoriz = MaxHorizontalScrollOffset;
        bool showHorizBar = maxHoriz > 0.5f;
        float columnsHeight = Math.Max(0f, inner.Height - (showHorizBar ? HorizontalScrollBarHeight : 0f));

        float x = inner.X - _horizontalScrollOffset;
        for (int c = 0; c < columns.Count; c++)
        {
            MacRect colRect = new(x, inner.Y, _columnWidth, columnsHeight);
            if (colRect.Right >= inner.Left && colRect.Left <= inner.Right)
            {
                RenderItemColumn(canvas, colRect, c, columns[c], theme);
            }

            float sepX = x + _columnWidth + 0.5f;
            if (sepX >= inner.Left && sepX <= inner.Right)
            {
                canvas.DrawLine(
                    new MacPoint(sepX, inner.Top),
                    new MacPoint(sepX, inner.Top + columnsHeight),
                    ApplyElementOpacity(theme.SeparatorColor),
                    1f,
                    roundCap: false);
            }

            x += _columnWidth + 1f;
        }

        // Optional trailing Finder preview inspector column for selected leaf
        if (HasActivePreviewColumn() && SelectedItem != null)
        {
            float remainingW = Math.Max(_previewColumnWidth, inner.Right - x);
            MacRect previewRect = new(x, inner.Y, remainingW, columnsHeight);
            if (previewRect.Right >= inner.Left && previewRect.Left <= inner.Right)
            {
                RenderPreviewInspector(canvas, previewRect, SelectedItem, theme);
            }
        }

        // Slim horizontal overlay scrollbar when columns exceed viewport
        if (showHorizBar)
        {
            MacRect barTrack = new(
                inner.X + 4f,
                inner.Bottom - HorizontalScrollBarHeight + 1.5f,
                Math.Max(0f, inner.Width - 8f),
                5f);

            float totalW = ComputeTotalContentWidth();
            float ratio = MathHelper.Clamp(inner.Width / Math.Max(1f, totalW), 0.1f, 1f);
            float thumbW = Math.Max(28f, barTrack.Width * ratio);
            float t = MathHelper.Clamp(_horizontalScrollOffset / maxHoriz, 0f, 1f);
            MacRect thumbRect = new(
                barTrack.X + (barTrack.Width - thumbW) * t,
                barTrack.Y,
                thumbW,
                barTrack.Height);

            MacColor thumbColor = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.30)
                : MacColor.FromRgba(0, 0, 0, 0.24);

            canvas.DrawRoundRect(
                thumbRect,
                new MacCornerRadius(thumbRect.Height * 0.5f),
                new MacSolidBrush(ApplyElementOpacity(thumbColor)),
                squircle: false);
        }

        canvas.Restore();
    }

    private void RenderItemColumn(
        IMacCanvas canvas,
        MacRect colRect,
        int columnIndex,
        IReadOnlyList<MacColumnItem> items,
        MacTheme theme)
    {
        canvas.Save();
        canvas.ClipRect(colRect);

        if (items.Count == 0)
        {
            string emptyText = columnIndex == 0
                ? MacLocalization.Current.Pick("暂无项目", "No Items")
                : MacLocalization.Current.Pick("空文件夹", "Empty Folder");
            MacTextStyle emptyStyle = theme.Typography.GetStyle(
                MacTypographyRole.Callout,
                ApplyElementOpacity(theme.TertiaryLabelColor),
                MacTextAlignment.Center) with
            {
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText(emptyText, colRect, emptyStyle);
            canvas.Restore();
            return;
        }

        float scrollY = _columnScrollY[columnIndex];
        MacColumnItem? selectedAtLevel = columnIndex < _selectedPath.Count ? _selectedPath[columnIndex] : null;
        bool isActiveCol = columnIndex == _activeColumnIndex;

        for (int r = 0; r < items.Count; r++)
        {
            float rowTop = colRect.Y + ColumnPadY + r * _rowHeight - scrollY;
            if (rowTop + _rowHeight < colRect.Top || rowTop > colRect.Bottom)
                continue;

            MacColumnItem item = items[r];
            MacRect rowRect = new(
                colRect.X + ColumnPadX,
                rowTop + 1f,
                Math.Max(0f, colRect.Width - ColumnPadX * 2f),
                Math.Max(0f, _rowHeight - 2f));

            bool isSelected = ReferenceEquals(item, selectedAtLevel);
            bool isPrimarySelection = isSelected && isActiveCol;
            bool isSecondarySelection = isSelected && !isActiveCol;
            bool isHovered = _hoveredColumn == columnIndex && _hoveredRow == r;

            float pillRadius = theme.IsLiquidGlass ? 7f : 5f;
            if (isPrimarySelection)
            {
                MacSelectorChrome.DrawMenuSelectionPill(canvas, rowRect, theme, ApplyElementOpacity);
            }
            else if (isSecondarySelection)
            {
                // Authentic macOS Finder muted gray secondary selection trail for parent columns
                MacColor secondarySelection = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.14)
                    : MacColor.FromRgba(0, 0, 0, 0.10);
                canvas.DrawRoundRect(
                    rowRect,
                    new MacCornerRadius(pillRadius),
                    new MacSolidBrush(ApplyElementOpacity(secondarySelection)),
                    squircle: true);
            }
            else if (isHovered)
            {
                MacButtonChrome.DrawSoftHoverPill(
                    canvas,
                    rowRect,
                    new MacCornerRadius(pillRadius),
                    theme,
                    isHovered: true,
                    isPressed: false,
                    ApplyElementOpacity,
                    squircle: true);
            }

            float leftX = rowRect.X + 7f;
            float rightX = rowRect.Right - 7f;

            // Trailing folder disclosure chevron
            if (item.IsFolder)
            {
                MacRect chevRect = new(rightX - 10f, rowRect.Y + (rowRect.Height - 10f) * 0.5f, 10f, 10f);
                MacColor chevCol = isPrimarySelection
                    ? theme.AccentForegroundColor
                    : theme.SecondaryLabelColor;
                MacButtonChrome.DrawChevron(canvas, chevRect, MacChevronDirection.Right, ApplyElementOpacity(chevCol), 1.45f);
                rightX = chevRect.Left - 5f;
            }

            // Optional Finder color tag dot
            if (item.AccentTag.HasValue && rightX - leftX > 28f)
            {
                const float dotSize = 7f;
                MacRect dotRect = new(rightX - dotSize, rowRect.Y + (rowRect.Height - dotSize) * 0.5f, dotSize, dotSize);
                MacColor dotRim = isPrimarySelection
                    ? MacColor.FromRgba(255, 255, 255, 0.72)
                    : MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.35 : 0.16);
                canvas.DrawEllipse(dotRect, new MacSolidBrush(ApplyElementOpacity(item.AccentTag.Value)), ApplyElementOpacity(dotRim), 0.75f);
                rightX = dotRect.Left - 6f;
            }

            // Leading icon (folder / explicit icon / document glyph)
            const float iconSize = 14f;
            if (rightX - leftX > iconSize + 6f)
            {
                MacRect iconRect = new(leftX, rowRect.Y + (rowRect.Height - iconSize) * 0.5f, iconSize, iconSize);
                if (item.Icon != MacIconGlyph.None)
                {
                    MacColor iconColor = isPrimarySelection
                        ? theme.AccentForegroundColor
                        : item.IsFolder
                            ? theme.AccentColor
                            : theme.SecondaryLabelColor;
                    MacGlyphPaths.DrawGlyph(canvas, item.Icon, iconRect, ApplyElementOpacity(iconColor), 1.5f);
                }
                else if (item.IsFolder)
                {
                    MacColor folderColor = isPrimarySelection ? theme.AccentForegroundColor : theme.AccentColor;
                    MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Folder, iconRect, ApplyElementOpacity(folderColor), 1.55f);
                }
                else
                {
                    MacColor docColor = isPrimarySelection ? theme.AccentForegroundColor : theme.SecondaryLabelColor;
                    MacInputHelpers.DrawDocumentGlyph(canvas, iconRect, ApplyElementOpacity(docColor), 1.35f);
                }
                leftX = iconRect.Right + 6f;
            }

            if (rightX > leftX)
            {
                MacColor textColor = isPrimarySelection ? theme.AccentForegroundColor : theme.LabelColor;
                MacTextStyle style = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    ApplyElementOpacity(textColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 12.5f,
                    Weight = isSelected ? MacFontWeight.Medium : MacFontWeight.Regular,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };
                canvas.DrawText(item.Title, new MacRect(leftX, rowRect.Y, rightX - leftX, rowRect.Height), style);
            }
        }

        // Subtle vertical scrollbar thumb if this column overflows
        float totalH = items.Count * _rowHeight;
        float visibleH = Math.Max(1f, colRect.Height - ColumnPadY * 2f);
        if (totalH > visibleH + 1f && visibleH > 20f)
        {
            float ratio = MathHelper.Clamp(visibleH / totalH, 0.12f, 1f);
            float thumbH = Math.Max(22f, visibleH * ratio);
            float maxScroll = Math.Max(1f, totalH - visibleH);
            float t = MathHelper.Clamp(scrollY / maxScroll, 0f, 1f);
            MacRect thumbRect = new(
                colRect.Right - 5f,
                colRect.Top + ColumnPadY + (visibleH - thumbH) * t,
                3.5f,
                thumbH);
            MacColor thumbCol = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.26)
                : MacColor.FromRgba(0, 0, 0, 0.20);
            canvas.DrawRoundRect(thumbRect, new MacCornerRadius(1.75f), new MacSolidBrush(ApplyElementOpacity(thumbCol)), squircle: false);
        }

        canvas.Restore();
    }

    private void RenderPreviewInspector(IMacCanvas canvas, MacRect previewRect, MacColumnItem item, MacTheme theme)
    {
        canvas.Save();
        canvas.ClipRect(previewRect);

        // Subtle Finder inspector surface tint
        MacColor inspectorBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.025)
            : MacColor.FromRgba(0, 0, 0, 0.018);
        canvas.DrawRect(previewRect, new MacSolidBrush(ApplyElementOpacity(inspectorBg)));

        float padX = 18f;
        float cursorY = previewRect.Y + 22f;
        float contentW = Math.Max(0f, previewRect.Width - padX * 2f);

        // Large macOS squircle preview icon badge
        const float badgeSize = 64f;
        MacRect badgeRect = new(
            previewRect.X + (previewRect.Width - badgeSize) * 0.5f,
            cursorY,
            badgeSize,
            badgeSize);
        MacCornerRadius badgeCorner = new(theme.IsLiquidGlass ? 16f : 14f);

        MacColor badgeTop = item.AccentTag.HasValue
            ? item.AccentTag.Value.WithOpacity(theme.IsDark ? 0.26 : 0.16)
            : theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.14);
        MacColor badgeBottom = item.AccentTag.HasValue
            ? item.AccentTag.Value.WithOpacity(theme.IsDark ? 0.14 : 0.07)
            : theme.AccentColor.WithOpacity(theme.IsDark ? 0.12 : 0.06);

        canvas.DrawRoundRect(
            badgeRect,
            badgeCorner,
            MacLinearGradientBrush.Vertical(ApplyElementOpacity(badgeTop), ApplyElementOpacity(badgeBottom)),
            stroke: ApplyElementOpacity(theme.BorderLow),
            strokeWidth: 0.9f,
            squircle: true);

        MacRect glyphRect = badgeRect.Deflate(16f);
        MacColor glyphColor = item.AccentTag ?? theme.AccentColor;
        if (item.Icon != MacIconGlyph.None)
            MacGlyphPaths.DrawGlyph(canvas, item.Icon, glyphRect, ApplyElementOpacity(glyphColor), 2.1f);
        else
            MacInputHelpers.DrawDocumentGlyph(canvas, glyphRect, ApplyElementOpacity(glyphColor), 2.0f);

        cursorY = badgeRect.Bottom + 14f;

        // Item Title
        MacTextStyle titleStyle = theme.Typography.GetStyle(
            MacTypographyRole.Headline,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Center) with
        {
            FontSize = 14f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Top,
            Trimming = MacTextTrimming.CharacterEllipsis
        };
        canvas.DrawText(item.Title, new MacRect(previewRect.X + padX, cursorY, contentW, 20f), titleStyle);
        cursorY += 20f;

        // Item Subtitle
        if (!string.IsNullOrWhiteSpace(item.Subtitle))
        {
            MacTextStyle subStyle = theme.Typography.GetStyle(
                MacTypographyRole.Callout,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 11.5f,
                VerticalAlignment = MacVerticalAlignment.Top,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(item.Subtitle!, new MacRect(previewRect.X + padX, cursorY, contentW, 18f), subStyle);
            cursorY += 20f;
        }
        else
        {
            cursorY += 6f;
        }

        // Hairline separator
        cursorY += 6f;
        canvas.DrawLine(
            new MacPoint(previewRect.X + padX, cursorY),
            new MacPoint(previewRect.Right - padX, cursorY),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);
        cursorY += 12f;

        // Information header + key-value metadata table
        if (item.DetailMetadata.Count > 0 && cursorY < previewRect.Bottom - 20f)
        {
            string infoHeader = MacLocalization.Current.Pick("信息", "Information");
            MacTextStyle headerStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 11f,
                Weight = MacFontWeight.SemiBold,
                VerticalAlignment = MacVerticalAlignment.Top
            };
            canvas.DrawText(infoHeader, new MacRect(previewRect.X + padX, cursorY, contentW, 16f), headerStyle);
            cursorY += 20f;

            MacTextStyle keyStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                MacTextAlignment.Start) with
            {
                FontSize = 11.5f,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            MacTextStyle valStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.LabelColor),
                MacTextAlignment.End) with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.Medium,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            const float metaRowH = 22f;
            float keyW = contentW * 0.44f;
            float valW = Math.Max(0f, contentW - keyW - 8f);
            int rowIdx = 0;

            foreach (KeyValuePair<string, string> kv in item.DetailMetadata)
            {
                if (cursorY + metaRowH > previewRect.Bottom - 6f)
                    break;

                if (rowIdx > 0)
                {
                    canvas.DrawLine(
                        new MacPoint(previewRect.X + padX, cursorY),
                        new MacPoint(previewRect.Right - padX, cursorY),
                        ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.65)),
                        0.75f,
                        roundCap: false);
                }

                canvas.DrawText(kv.Key, new MacRect(previewRect.X + padX, cursorY, keyW, metaRowH), keyStyle);
                canvas.DrawText(kv.Value, new MacRect(previewRect.X + padX + keyW + 8f, cursorY, valW, metaRowH), valStyle);

                cursorY += metaRowH;
                rowIdx++;
            }
        }

        canvas.Restore();
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.List;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Column View";
    }

    public override string? GetAccessibilityValue()
    {
        int colCount = VisibleColumnCount;
        if (_selectedPath.Count == 0)
        {
            return colCount == 1
                ? "1 column"
                : string.Format(CultureInfo.InvariantCulture, "{0} columns", colCount);
        }

        var parts = new string[_selectedPath.Count];
        for (int i = 0; i < _selectedPath.Count; i++)
            parts[i] = _selectedPath[i].Title;

        string path = string.Join(" / ", parts);
        return string.Format(
            CultureInfo.InvariantCulture,
            "{0} ({1} {2})",
            path,
            colCount,
            colCount == 1 ? "column" : "columns");
    }
}
