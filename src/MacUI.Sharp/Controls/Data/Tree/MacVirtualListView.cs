using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// High-performance virtualized Apple macOS list view powered by
/// <see cref="MacVirtualizingViewport.ComputeFixedHeightRange"/> (strict O(1) fixed-height fast path)
/// and O(log N) prefix-sum binary search when <see cref="ItemHeightProvider"/> supplies variable row heights,
/// paired with <see cref="MacSelectionModel"/>.
/// Smoothly renders datasets scaling to 1,000,000+ rows with alternating Finder stripes, rounded
/// accent selection pills, single/multi/range selection, keyboard navigation, overlay
/// <see cref="MacScrollBar"/>, and optional custom row rendering.
/// </summary>
public sealed class MacVirtualListView : MacElement
{
    private const float RowHorizontalInset = 4f;

    private readonly MacScrollBar _scrollBar;
    private int _itemCount;
    private float _itemHeight = 36f;
    private float _minVariableItemHeight = 24f;
    private Func<int, float>? _itemHeightProvider;
    private double[] _cumulativeBottoms = Array.Empty<double>();
    private int _prefixSumsItemCount;
    private bool _prefixSumsDirty;
    private float _scrollOffsetY;
    private bool _alternatingRows = true;
    private string? _emptyText;

    private int _hoveredIndex = -1;
    private bool _suppressChildLayoutInvalidation;

    /// <summary>
    /// Raised when an item is activated via double-click or Enter/Space key.
    /// </summary>
    public event Action<int>? ItemActivated;

    public MacVirtualListView()
    {
        IsFocusable = true;
        ClipToBounds = false;
        Padding = new MacThickness(4f);

        Selection = new MacSelectionModel(MacSelectionMode.Single);
        Selection.SelectionChanged += OnSelectionChanged;

        _scrollBar = new MacScrollBar();
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;
        AddChild(_scrollBar);
    }

    /// <summary>
    /// Total number of virtual items in the dataset.
    /// </summary>
    public int ItemCount
    {
        get => _itemCount;
        set
        {
            int clamped = Math.Max(0, value);
            if (_itemCount == clamped)
                return;

            _itemCount = clamped;
            if (_hoveredIndex >= _itemCount)
                _hoveredIndex = -1;

            if (_itemHeightProvider != null)
                _prefixSumsDirty = true;

            Selection.ClampToCount(_itemCount);
            ClampScrollOffset();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Uniform height of each virtualized row in DIP when <see cref="ItemHeightProvider"/> is <see langword="null"/>.
    /// </summary>
    public float ItemHeight
    {
        get => _itemHeight;
        set
        {
            float clamped = float.IsNaN(value) || float.IsInfinity(value) ? 36f : Math.Max(18f, value);
            if (MathHelper.Approximately(_itemHeight, clamped))
                return;

            _itemHeight = clamped;
            if (_itemHeightProvider != null)
                _prefixSumsDirty = true;

            ClampScrollOffset();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional per-index row height callback enabling variable-height virtualization via a cached
    /// cumulative prefix-sum array and O(log N) binary search. When <see langword="null"/>, the
    /// list uses the zero-allocation O(1) fixed-height fast path with <see cref="ItemHeight"/>.
    /// </summary>
    public Func<int, float>? ItemHeightProvider
    {
        get => _itemHeightProvider;
        set
        {
            if (ReferenceEquals(_itemHeightProvider, value))
                return;

            _itemHeightProvider = value;
            InvalidateItemHeights();
        }
    }

    /// <summary>
    /// Minimum clamped row height in DIP enforced for values returned by <see cref="ItemHeightProvider"/>.
    /// </summary>
    public float MinVariableItemHeight
    {
        get => _minVariableItemHeight;
        set
        {
            float safe = float.IsNaN(value) || float.IsInfinity(value) ? 24f : Math.Max(1f, value);
            if (MathHelper.Approximately(_minVariableItemHeight, safe))
                return;

            _minVariableItemHeight = safe;
            if (_itemHeightProvider != null)
                InvalidateItemHeights();
        }
    }

    /// <summary>
    /// Current vertical scroll offset in DIP.
    /// </summary>
    public float ScrollOffsetY
    {
        get => _scrollOffsetY;
        set => SetScrollOffset(value, wakeOverlay: true);
    }

    /// <summary>
    /// Maximum vertical scroll offset in DIP.
    /// </summary>
    public float MaxScrollOffsetY => ComputeMaxScrollOffset();

    /// <summary>
    /// Selection model managing single, multi, toggle, and Shift+range selections.
    /// </summary>
    public MacSelectionModel Selection { get; }

    /// <summary>
    /// Enables Finder-style alternating row background stripes when using the built-in row renderer.
    /// </summary>
    public bool AlternatingRows
    {
        get => _alternatingRows;
        set
        {
            if (_alternatingRows == value)
                return;
            _alternatingRows = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Supplies the primary display title for item at index <c>i</c> when <see cref="CustomItemRenderer"/> is null.
    /// </summary>
    public Func<int, string>? TextProvider { get; set; }

    /// <summary>
    /// Supplies an optional secondary subtitle or trailing metadata label for item at index <c>i</c>.
    /// </summary>
    public Func<int, string?>? SubtitleProvider { get; set; }

    /// <summary>
    /// Optional custom row drawing callback invoked for each materialized visible row with
    /// <c>(canvas, rowRect, index, isSelected, isHovered, theme)</c>.
    /// </summary>
    public Action<IMacCanvas, MacRect, int, bool, bool, MacTheme>? CustomItemRenderer { get; set; }

    /// <summary>
    /// Exact number of items rendered during the most recent <see cref="OnRender"/> pass.
    /// </summary>
    public int LastRenderedRowCount { get; private set; }

    /// <summary>
    /// Placeholder label displayed when <see cref="ItemCount"/> is zero.
    /// Resolves dynamically from <see cref="MacLocalization.Current"/> unless explicitly overridden.
    /// </summary>
    public string EmptyText
    {
        get => _emptyText ?? MacLocalization.Current.Get("common.noItems", "No Items");
        set
        {
            if (string.Equals(_emptyText, value, StringComparison.Ordinal))
                return;
            _emptyText = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Invalidates the cached variable-height prefix-sum table (if <see cref="ItemHeightProvider"/>
    /// is active), refreshes scroll extents and scrollbar metrics, and schedules layout/repaint.
    /// Call this after backing item heights change without replacing <see cref="ItemHeightProvider"/>.
    /// </summary>
    public void InvalidateItemHeights()
    {
        if (_itemHeightProvider == null)
        {
            _cumulativeBottoms = Array.Empty<double>();
            _prefixSumsItemCount = 0;
            _prefixSumsDirty = false;
        }
        else
        {
            _prefixSumsDirty = true;
        }

        ClampScrollOffset();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Returns the effective height in DIP for item <paramref name="index"/>.
    /// Returns <see cref="ItemHeight"/> on the O(1) fixed-height path, or the cached finite height
    /// clamped to at least <see cref="MinVariableItemHeight"/> when <see cref="ItemHeightProvider"/> is set.
    /// </summary>
    public float GetItemHeight(int index)
    {
        if (_itemHeightProvider == null)
            return index < 0 ? 0f : _itemHeight;

        if (index < 0 || index >= _itemCount)
            return 0f;

        EnsurePrefixSums();
        double prev = index > 0 ? _cumulativeBottoms[index - 1] : 0d;
        return Math.Max(_minVariableItemHeight, (float)(_cumulativeBottoms[index] - prev));
    }

    /// <summary>
    /// Returns the cumulative content-space Y offset in DIP for item <paramref name="index"/>
    /// in O(1) time (prefix-sum lookup when variable-height, or <c>index * ItemHeight</c> when fixed).
    /// </summary>
    public float GetItemOffset(int index) => (float)GetItemOffsetDouble(index);

    /// <summary>
    /// Returns the total scrollable content height in DIP across all <see cref="ItemCount"/> items.
    /// </summary>
    public float GetTotalContentHeight() => (float)ComputeTotalExtentHeightDouble();

    /// <summary>
    /// Resolves the item index spanning content-space vertical offset <paramref name="y"/>,
    /// returning <c>-1</c> if outside <c>[0, GetTotalContentHeight())</c>.
    /// Executes in O(log N) via binary search when variable-height, or O(1) division when fixed.
    /// </summary>
    public int FindIndexAtOffset(float y)
    {
        if (_itemCount <= 0 || float.IsNaN(y) || float.IsInfinity(y) || y < 0f)
            return -1;

        if (_itemHeightProvider == null)
            return MacVirtualizingViewport.ComputeIndexAtOffset(_itemCount, _itemHeight, y);

        EnsurePrefixSums();
        if (y >= (float)_cumulativeBottoms[_itemCount - 1])
            return -1;

        int lo = 0;
        int hi = _itemCount - 1;
        int result = hi;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if ((float)_cumulativeBottoms[mid] > y)
            {
                result = mid;
                hi = mid - 1;
            }
            else
            {
                lo = mid + 1;
            }
        }

        return result;
    }

    /// <summary>
    /// Scrolls the viewport directly to item <paramref name="index"/> (clamped within valid bounds).
    /// </summary>
    public void ScrollToIndex(int index)
    {
        if (_itemCount <= 0)
            return;

        int clampedIdx = MathHelper.Clamp(index, 0, _itemCount - 1);
        float offset = GetItemOffset(clampedIdx);
        SetScrollOffset(offset, wakeOverlay: true);
    }

    private void EnsureIndexVisible(int index)
    {
        if (_itemCount <= 0 || index < 0 || index >= _itemCount)
            return;

        float viewportH = GetViewportRect().Height;
        if (viewportH <= 0f)
        {
            ScrollToIndex(index);
            return;
        }

        double itemTop = GetItemOffsetDouble(index);
        double itemBottom = itemTop + GetItemHeight(index);

        if (itemTop < _scrollOffsetY)
            SetScrollOffset((float)itemTop, wakeOverlay: true);
        else if (itemBottom > _scrollOffsetY + (double)viewportH)
            SetScrollOffset((float)(itemBottom - viewportH), wakeOverlay: true);
    }

    private void OnSelectionChanged()
    {
        InvalidateVisual();
    }

    private MacRect GetViewportRect() => Bounds.Deflate(Padding);

    private float SanitizeVariableHeight(float raw)
    {
        if (float.IsNaN(raw) || float.IsInfinity(raw))
            return Math.Max(_minVariableItemHeight, _itemHeight);

        return raw < _minVariableItemHeight ? _minVariableItemHeight : raw;
    }

    private void EnsurePrefixSums()
    {
        if (_itemHeightProvider == null)
        {
            _prefixSumsDirty = false;
            return;
        }

        int count = _itemCount;
        if (!_prefixSumsDirty && _prefixSumsItemCount == count && _cumulativeBottoms.Length >= count)
            return;

        if (count <= 0)
        {
            _cumulativeBottoms = Array.Empty<double>();
            _prefixSumsItemCount = 0;
            _prefixSumsDirty = false;
            return;
        }

        if (_cumulativeBottoms.Length < count ||
            (_cumulativeBottoms.Length > 1024 && count < _cumulativeBottoms.Length / 4))
        {
            _cumulativeBottoms = new double[count];
        }

        Func<int, float> provider = _itemHeightProvider;
        double cumulative = 0d;
        for (int i = 0; i < count; i++)
        {
            cumulative += SanitizeVariableHeight(provider(i));
            _cumulativeBottoms[i] = cumulative;
        }

        _prefixSumsItemCount = count;
        _prefixSumsDirty = false;
    }

    private double GetItemOffsetDouble(int index)
    {
        if (index <= 0)
            return 0d;

        if (_itemHeightProvider == null)
            return index * (double)_itemHeight;

        if (_itemCount <= 0)
            return 0d;

        EnsurePrefixSums();
        if (index >= _itemCount)
            return _cumulativeBottoms[_itemCount - 1];

        return _cumulativeBottoms[index - 1];
    }

    private double ComputeTotalExtentHeightDouble()
    {
        if (_itemCount <= 0)
            return 0d;

        if (_itemHeightProvider == null)
            return _itemCount * (double)_itemHeight;

        EnsurePrefixSums();
        return _cumulativeBottoms[_itemCount - 1];
    }

    private int FindIndexAtOffsetDouble(double y)
    {
        if (_itemCount <= 0 || double.IsNaN(y) || double.IsInfinity(y) || y < 0d)
            return -1;

        if (_itemHeightProvider == null)
        {
            int index = (int)Math.Floor(y / (double)_itemHeight);
            return index >= 0 && index < _itemCount ? index : -1;
        }

        EnsurePrefixSums();
        if (y >= _cumulativeBottoms[_itemCount - 1])
            return -1;

        return BinarySearchFirstBottomGreater(y);
    }

    private int BinarySearchFirstBottomGreater(double target)
    {
        int lo = 0;
        int hi = _itemCount - 1;
        int result = hi;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_cumulativeBottoms[mid] > target)
            {
                result = mid;
                hi = mid - 1;
            }
            else
            {
                lo = mid + 1;
            }
        }

        return result;
    }

    private int BinarySearchFirstBottomGreaterOrEqual(double target)
    {
        int lo = 0;
        int hi = _itemCount - 1;
        int result = hi;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (_cumulativeBottoms[mid] >= target)
            {
                result = mid;
                hi = mid - 1;
            }
            else
            {
                lo = mid + 1;
            }
        }

        return result;
    }

    private MacVisibleRange ComputeVisibleRange(float viewportHeight, int overscan = 2)
    {
        if (_itemCount <= 0 || float.IsNaN(viewportHeight) || float.IsInfinity(viewportHeight) || viewportHeight <= 0f)
            return MacVisibleRange.Empty;

        if (_itemHeightProvider == null)
        {
            return MacVirtualizingViewport.ComputeFixedHeightRange(
                _itemCount,
                _itemHeight,
                _scrollOffsetY,
                viewportHeight,
                overscan);
        }

        EnsurePrefixSums();
        double totalHeight = _cumulativeBottoms[_itemCount - 1];
        if (totalHeight <= 0d)
            return MacVisibleRange.Empty;

        double maxScroll = Math.Max(0d, totalHeight - viewportHeight);
        double clampedScroll = MathHelper.Clamp((double)_scrollOffsetY, 0d, maxScroll);
        double visibleBottom = clampedScroll + viewportHeight;

        int firstVisible = BinarySearchFirstBottomGreater(clampedScroll);
        int lastVisible = BinarySearchFirstBottomGreaterOrEqual(visibleBottom);
        if (lastVisible < firstVisible)
            lastVisible = firstVisible;

        int safeOverscan = Math.Max(0, overscan);
        int startIndex = Math.Max(0, firstVisible - safeOverscan);
        int endIndex = Math.Min(_itemCount - 1, lastVisible + safeOverscan);
        float offsetY = startIndex > 0 ? (float)_cumulativeBottoms[startIndex - 1] : 0f;
        return new MacVisibleRange(startIndex, endIndex, offsetY, (float)totalHeight);
    }

    private float ComputeMaxScrollOffset()
    {
        if (_itemCount <= 0)
            return 0f;

        double totalH = ComputeTotalExtentHeightDouble();
        float viewportH = GetViewportRect().Height;
        if (viewportH <= 0f)
        {
            float lastH = GetItemHeight(_itemCount - 1);
            return (float)Math.Max(0d, totalH - lastH);
        }

        return (float)Math.Max(0d, totalH - viewportH);
    }

    private void SetScrollOffset(float value, bool wakeOverlay)
    {
        float safe = float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        float clamped = MathHelper.Clamp(safe, 0f, ComputeMaxScrollOffset());
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
        {
            if (wakeOverlay)
                _scrollBar.WakeOverlay();
            return;
        }

        _scrollOffsetY = clamped;
        _scrollBar.Offset = _scrollOffsetY;
        if (wakeOverlay)
            _scrollBar.WakeOverlay();
        InvalidateVisual();
    }

    private void ClampScrollOffset()
    {
        _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, ComputeMaxScrollOffset());
        SyncScrollBarMetrics();
    }

    private void SyncScrollBarMetrics()
    {
        float viewportH = GetViewportRect().Height;
        float extentH = (float)ComputeTotalExtentHeightDouble();
        _scrollBar.ViewportSize = viewportH;
        _scrollBar.ExtentSize = extentH;
        _scrollBar.Offset = _scrollOffsetY;
        _scrollBar.IsVisible = _scrollBar.CanScroll;
    }

    private void OnScrollBarOffsetChanged(float newOffset)
    {
        float clamped = MathHelper.Clamp(newOffset, 0f, ComputeMaxScrollOffset());
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
            return;

        _scrollOffsetY = clamped;
        InvalidateVisual();
    }

    private int HitTestItemIndex(MacPoint point)
    {
        MacRect viewport = GetViewportRect();
        if (viewport.IsEmpty || !viewport.Contains(point) || _itemCount <= 0)
            return -1;

        double contentY = (point.Y - viewport.Y) + (double)_scrollOffsetY;
        if (contentY < 0d)
            return -1;

        return FindIndexAtOffsetDouble(contentY);
    }

    private MacRect GetRowRect(MacRect viewport, int index)
    {
        double itemOffset = GetItemOffsetDouble(index);
        float itemH = GetItemHeight(index);
        float rowY = (float)(viewport.Y + (itemOffset - (double)_scrollOffsetY));
        return new MacRect(
            viewport.X + RowHorizontalInset,
            rowY,
            Math.Max(0f, viewport.Width - RowHorizontalInset * 2f),
            itemH);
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

        return this;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled)
            return;

        int idx = HitTestItemIndex(e.Position);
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

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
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

        int idx = HitTestItemIndex(e.Position);
        if (idx < 0)
            return;

        if (Selection.SelectionMode == MacSelectionMode.Multiple)
        {
            bool toggleMod = (e.Modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) != 0;
            bool shiftMod = (e.Modifiers & MacKeyModifiers.Shift) != 0;

            if (shiftMod)
            {
                int anchor = Selection.AnchorIndex >= 0 ? Selection.AnchorIndex : idx;
                Selection.SelectRange(anchor, idx);
            }
            else if (toggleMod)
            {
                Selection.Toggle(idx);
            }
            else
            {
                Selection.Select(idx);
            }
        }
        else if (Selection.SelectionMode == MacSelectionMode.Single)
        {
            Selection.Select(idx);
        }

        EnsureIndexVisible(idx);

        if (e.ClickCount >= 2)
        {
            ItemActivated?.Invoke(idx);
        }

        e.Handled = true;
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

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || Math.Abs(e.DeltaY) < 0.001f || ComputeMaxScrollOffset() <= 0.5f)
            return;

        float baseStep = _itemHeightProvider != null
            ? Math.Max(_minVariableItemHeight, _itemHeight)
            : _itemHeight;
        float step = baseStep * 1.5f;
        float before = _scrollOffsetY;
        SetScrollOffset(_scrollOffsetY - e.DeltaY * step, wakeOverlay: false);

        if (!MathHelper.Approximately(before, _scrollOffsetY))
        {
            _scrollBar.WakeOverlay();
            e.Handled = true;
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _itemCount <= 0)
            return;

        bool shift = (e.Modifiers & MacKeyModifiers.Shift) != 0;
        bool accel = (e.Modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) != 0;

        if (accel && e.Key == MacKey.A && Selection.SelectionMode == MacSelectionMode.Multiple)
        {
            Selection.SelectAll(_itemCount);
            e.Handled = true;
            return;
        }

        int current = Selection.PrimaryIndex;

        switch (e.Key)
        {
            case MacKey.Down:
                ApplyNavigationSelection(current < 0 ? 0 : Math.Min(_itemCount - 1, current + 1), shift);
                e.Handled = true;
                break;

            case MacKey.Up:
                ApplyNavigationSelection(current <= 0 ? 0 : current - 1, shift);
                e.Handled = true;
                break;

            case MacKey.Home:
                ApplyNavigationSelection(0, shift);
                e.Handled = true;
                break;

            case MacKey.End:
                ApplyNavigationSelection(_itemCount - 1, shift);
                e.Handled = true;
                break;

            case MacKey.PageDown:
            {
                int next = ComputePageTargetIndex(current, direction: +1);
                ApplyNavigationSelection(next, shift);
                e.Handled = true;
                break;
            }

            case MacKey.PageUp:
            {
                int next = ComputePageTargetIndex(current, direction: -1);
                ApplyNavigationSelection(next, shift);
                e.Handled = true;
                break;
            }

            case MacKey.Enter:
            case MacKey.Space:
                if (current >= 0 && current < _itemCount)
                {
                    ItemActivated?.Invoke(current);
                    e.Handled = true;
                }
                break;
        }
    }

    private int ComputePageTargetIndex(int current, int direction)
    {
        int cur = current < 0 ? 0 : MathHelper.Clamp(current, 0, _itemCount - 1);
        float viewportH = GetViewportRect().Height;

        if (_itemHeightProvider == null)
        {
            int page = Math.Max(1, (int)(viewportH / _itemHeight));
            return direction > 0
                ? Math.Min(_itemCount - 1, cur + page)
                : Math.Max(0, cur - page);
        }

        if (viewportH <= 0f)
            return direction > 0 ? Math.Min(_itemCount - 1, cur + 1) : Math.Max(0, cur - 1);

        double curOffset = GetItemOffsetDouble(cur);
        if (direction > 0)
        {
            int found = FindIndexAtOffsetDouble(curOffset + viewportH);
            int next = found >= 0 ? found : _itemCount - 1;
            if (next <= cur && cur < _itemCount - 1)
                next = cur + 1;
            return next;
        }
        else
        {
            double targetY = Math.Max(0d, curOffset - viewportH);
            int found = FindIndexAtOffsetDouble(targetY);
            int next = found >= 0 ? found : 0;
            if (next >= cur && cur > 0)
                next = cur - 1;
            return next;
        }
    }

    private void ApplyNavigationSelection(int targetIndex, bool extendRange)
    {
        int clamped = MathHelper.Clamp(targetIndex, 0, _itemCount - 1);
        if (extendRange && Selection.SelectionMode == MacSelectionMode.Multiple)
        {
            int anchor = Selection.AnchorIndex >= 0
                ? Selection.AnchorIndex
                : (Selection.PrimaryIndex >= 0 ? Selection.PrimaryIndex : 0);
            Selection.SelectRange(anchor, clamped);
        }
        else if (Selection.SelectionMode != MacSelectionMode.None)
        {
            Selection.Select(clamped);
        }

        EnsureIndexVisible(clamped);
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 340f : availableSize.Width;

        double totalH = Math.Max(_itemHeight, ComputeTotalExtentHeightDouble()) + Padding.Vertical;
        float h = float.IsInfinity(availableSize.Height)
            ? (float)Math.Min(360d, totalH)
            : availableSize.Height;

        _scrollBar.Measure(new MacSize(10f, Math.Max(0f, h - 6f)));
        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        _suppressChildLayoutInvalidation = true;
        try
        {
            ClampScrollOffset();
            var barRect = new MacRect(
                bounds.Right - 11f,
                bounds.Top + 3f,
                10f,
                Math.Max(0f, bounds.Height - 6f));
            if (_scrollBar.IsVisible && _scrollBar.IsMeasureDirty)
                _scrollBar.Measure(barRect.Size);
            _scrollBar.Arrange(barRect);
        }
        finally
        {
            _suppressChildLayoutInvalidation = false;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        LastRenderedRowCount = 0;
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float containerRadiusVal = theme.IsLiquidGlass ? 12f : 8f;
        MacCornerRadius containerRadius = new(containerRadiusVal);

        if (IsFocused && IsEnabled && ShowFocusRing)
        {
            MacButtonChrome.DrawFocusRing(
                canvas,
                Bounds,
                containerRadiusVal,
                ApplyElementOpacity(theme.FocusRingColor),
                squircle: true);
        }

        MacColor bg = theme.IsDark
            ? MacColor.FromRgba(30, 30, 32, 0.88)
            : theme.InputBackground;

        canvas.DrawRoundRect(
            Bounds,
            containerRadius,
            new MacSolidBrush(ApplyElementOpacity(bg)),
            stroke: ApplyElementOpacity(IsFocused && IsEnabled ? theme.AccentColor.WithOpacity(0.65) : theme.BorderLow),
            strokeWidth: 1f,
            squircle: true);

        MacRect viewport = GetViewportRect();
        if (viewport.IsEmpty)
            return;

        if (_itemCount <= 0)
        {
            string emptyText = EmptyText;
            if (!string.IsNullOrEmpty(emptyText))
            {
                MacTextStyle emptyStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    ApplyElementOpacity(theme.TertiaryLabelColor),
                    MacTextAlignment.Center) with
                {
                    FontSize = 12f,
                    VerticalAlignment = MacVerticalAlignment.Center
                };
                canvas.DrawText(emptyText, viewport, emptyStyle);
            }
            return;
        }

        MacVisibleRange range = ComputeVisibleRange(viewport.Height, overscan: 2);

        if (range.IsEmpty)
            return;

        float rowRadius = theme.IsLiquidGlass ? 8f : 6f;
        MacCornerRadius rowCorner = new(rowRadius);
        float rightContentPad = _scrollBar.CanScroll ? 16f : 10f;
        Action<IMacCanvas, MacRect, int, bool, bool, MacTheme>? customRenderer = CustomItemRenderer;

        canvas.Save();
        int rendered = 0;
        try
        {
            canvas.ClipRect(viewport);

            for (int i = range.StartIndex; i <= range.EndIndex; i++)
            {
                MacRect rowRect = GetRowRect(viewport, i);
                bool isSelected = Selection.IsSelected(i);
                bool isHovered = i == _hoveredIndex;
                rendered++;

                if (customRenderer != null)
                {
                    customRenderer(canvas, rowRect, i, isSelected, isHovered, theme);
                    continue;
                }

                RenderDefaultRow(canvas, rowRect, rowCorner, rowRadius, i, isSelected, isHovered, rightContentPad, theme);
            }
        }
        finally
        {
            canvas.Restore();
        }

        LastRenderedRowCount = rendered;
    }

    private void RenderDefaultRow(
        IMacCanvas canvas,
        MacRect rowRect,
        MacCornerRadius rowCorner,
        float rowRadius,
        int index,
        bool isSelected,
        bool isHovered,
        float rightContentPad,
        MacTheme theme)
    {
        if (isSelected)
        {
            MacBrush selBrush = MacLinearGradientBrush.Vertical(
                ApplyElementOpacity(theme.AccentLight),
                ApplyElementOpacity(theme.AccentColor));
            canvas.DrawRoundRect(rowRect, rowCorner, selBrush, squircle: true);

            MacRect innerRim = rowRect.Deflate(0.75f);
            if (!innerRim.IsEmpty)
            {
                canvas.DrawRoundRect(
                    innerRim,
                    new MacCornerRadius(Math.Max(1f, rowRadius - 0.75f)),
                    fill: null,
                    stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.18)),
                    strokeWidth: 0.75f,
                    squircle: true);
            }
        }
        else if (isHovered)
        {
            MacColor hoverBg = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.06)
                : MacColor.FromRgba(0, 0, 0, 0.045);
            canvas.DrawRoundRect(
                rowRect,
                rowCorner,
                new MacSolidBrush(ApplyElementOpacity(hoverBg)),
                squircle: true);
        }
        else if (_alternatingRows && (index % 2 == 1))
        {
            MacColor stripeBg = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.025)
                : MacColor.FromRgba(0, 0, 0, 0.022);
            canvas.DrawRoundRect(
                rowRect,
                rowCorner,
                new MacSolidBrush(ApplyElementOpacity(stripeBg)),
                squircle: true);
        }

        string title = TextProvider?.Invoke(index)
            ?? MacLocalization.Current.Format("common.itemFormat", index + 1);
        string? subtitle = SubtitleProvider?.Invoke(index);

        float textLeft = rowRect.X + 10f;
        float textRight = rowRect.Right - rightContentPad;
        float availW = Math.Max(0f, textRight - textLeft);
        if (availW <= 1f)
            return;

        MacColor titleColor = isSelected ? MacColor.White : theme.LabelColor;
        MacColor subColor = isSelected
            ? MacColor.FromRgba(255, 255, 255, 0.80)
            : theme.SecondaryLabelColor;

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            if (rowRect.Height >= 40f)
            {
                MacTextStyle titleStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    ApplyElementOpacity(titleColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13f,
                    Weight = MacFontWeight.Medium,
                    VerticalAlignment = MacVerticalAlignment.Bottom,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                MacTextStyle subStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    ApplyElementOpacity(subColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 11f,
                    VerticalAlignment = MacVerticalAlignment.Top,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                float halfH = rowRect.Height * 0.5f;
                canvas.DrawText(title, new MacRect(textLeft, rowRect.Y + 3f, availW, halfH - 2f), titleStyle);
                canvas.DrawText(subtitle!, new MacRect(textLeft, rowRect.Y + halfH + 1f, availW, halfH - 4f), subStyle);
            }
            else
            {
                MacTextStyle subStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    ApplyElementOpacity(subColor),
                    MacTextAlignment.End) with
                {
                    FontSize = 11.5f,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                float subW = Math.Min(availW * 0.42f, MacTextMetrics.MeasureSingleLineWidth(subtitle!, subStyle) + 6f);
                float titleW = availW;
                if (availW - subW > 48f)
                {
                    MacRect subRect = new(textRight - subW, rowRect.Y, subW, rowRect.Height);
                    canvas.DrawText(subtitle!, subRect, subStyle);
                    titleW = Math.Max(0f, subRect.Left - textLeft - 8f);
                }

                MacTextStyle titleStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Body,
                    ApplyElementOpacity(titleColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 13f,
                    Weight = isSelected ? MacFontWeight.Medium : MacFontWeight.Regular,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                canvas.DrawText(title, new MacRect(textLeft, rowRect.Y, titleW, rowRect.Height), titleStyle);
            }
        }
        else
        {
            MacTextStyle titleStyle = theme.Typography.GetStyle(
                MacTypographyRole.Body,
                ApplyElementOpacity(titleColor),
                MacTextAlignment.Start) with
            {
                FontSize = 13f,
                Weight = isSelected ? MacFontWeight.Medium : MacFontWeight.Regular,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            canvas.DrawText(title, new MacRect(textLeft, rowRect.Y, availW, rowRect.Height), titleStyle);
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
        return "Virtual List";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        int count = _itemCount;
        string itemsText = count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " item" : " items");
        if (Selection.HasSelection)
        {
            int primary = Selection.PrimaryIndex;
            int selectedCount = Selection.SelectedCount;
            if (primary >= 0 && primary < count)
            {
                return selectedCount > 1
                    ? itemsText + ", selected index " + primary.ToString(CultureInfo.InvariantCulture) + " (" + selectedCount.ToString(CultureInfo.InvariantCulture) + " selected)"
                    : itemsText + ", selected index " + primary.ToString(CultureInfo.InvariantCulture);
            }

            if (selectedCount > 0)
                return itemsText + ", " + selectedCount.ToString(CultureInfo.InvariantCulture) + " selected";
        }

        return itemsText;
    }
}
