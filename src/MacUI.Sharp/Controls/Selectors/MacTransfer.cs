using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Authentic Apple macOS dual-pane Finder transfer control inspired by AntdUI <c>Transfer</c>:
/// pairs a left Source pane and right Target pane with center <c>&gt;</c> / <c>&lt;</c> circular macOS
/// action buttons, optional per-pane search filtering, tri-state Select-All headers with item counts,
/// native macOS checkboxes, and independent overlay scrolling.
/// </summary>
public class MacTransfer : MacElement
{
    private const float CenterGutterWidth = 52f;
    private const float ActionButtonSize = 32f;
    private const float ActionButtonGap = 10f;
    private const float PaneHeaderHeight = 36f;
    private const float SearchBarHeight = 34f;
    private const float RowHeight = 30f;
    private const float ListPad = 6f;

    private readonly List<MacSelectOption> _sourceItems = new();
    private readonly List<MacSelectOption> _targetItems = new();
    private readonly List<MacSelectOption> _filteredSource = new();
    private readonly List<MacSelectOption> _filteredTarget = new();
    private readonly HashSet<string> _sourceChecked = new(StringComparer.Ordinal);
    private readonly HashSet<string> _targetChecked = new(StringComparer.Ordinal);

    private readonly MacSearchField _sourceSearch;
    private readonly MacSearchField _targetSearch;
    private readonly MacScrollBar _sourceScrollBar;
    private readonly MacScrollBar _targetScrollBar;

    private string _sourceTitle = "Available";
    private string _targetTitle = "Selected";
    private string _searchPlaceholder = "Filter...";
    private bool _showSearch = true;
    private bool _showAlternatingRows = true;

    private float _sourceScrollOffset;
    private float _targetScrollOffset;

    private MacRect _sourcePaneRect = MacRect.Empty;
    private MacRect _targetPaneRect = MacRect.Empty;
    private MacRect _sourceHeaderRect = MacRect.Empty;
    private MacRect _targetHeaderRect = MacRect.Empty;
    private MacRect _sourceListRect = MacRect.Empty;
    private MacRect _targetListRect = MacRect.Empty;
    private MacRect _toTargetButtonRect = MacRect.Empty;
    private MacRect _toSourceButtonRect = MacRect.Empty;

    private int _hoveredSourceRow = -1;
    private int _hoveredTargetRow = -1;
    private bool _hoveredSourceHeader;
    private bool _hoveredTargetHeader;
    private bool _hoveredToTargetBtn;
    private bool _hoveredToSourceBtn;

    private int _pressedSourceRow = -1;
    private int _pressedTargetRow = -1;
    private bool _pressedSourceHeader;
    private bool _pressedTargetHeader;
    private bool _pressedToTargetBtn;
    private bool _pressedToSourceBtn;
    private bool _suppressChildLayoutInvalidation;

    public event Action<IReadOnlyList<MacSelectOption>, IReadOnlyList<MacSelectOption>>? Transferred;

    public MacTransfer(string sourceTitle = "Available", string targetTitle = "Selected")
    {
        _sourceTitle = sourceTitle ?? string.Empty;
        _targetTitle = targetTitle ?? string.Empty;
        IsFocusable = false;
        ClipToBounds = false;

        _sourceSearch = new MacSearchField(_searchPlaceholder) { Size = Theme.ControlSize.Small };
        _sourceSearch.TextChanged += _ =>
        {
            RebuildFilteredLists();
            SyncScrollMetrics();
            InvalidateVisual();
        };

        _targetSearch = new MacSearchField(_searchPlaceholder) { Size = Theme.ControlSize.Small };
        _targetSearch.TextChanged += _ =>
        {
            RebuildFilteredLists();
            SyncScrollMetrics();
            InvalidateVisual();
        };

        _sourceScrollBar = new MacScrollBar();
        _sourceScrollBar.OffsetChanged += offset =>
        {
            _sourceScrollOffset = offset;
            InvalidateVisual();
        };

        _targetScrollBar = new MacScrollBar();
        _targetScrollBar.OffsetChanged += offset =>
        {
            _targetScrollOffset = offset;
            InvalidateVisual();
        };

        AddChild(_sourceSearch);
        AddChild(_targetSearch);
        AddChild(_sourceScrollBar);
        AddChild(_targetScrollBar);
    }

    public string SourceTitle
    {
        get => _sourceTitle;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_sourceTitle, next, StringComparison.Ordinal)) return;
            _sourceTitle = next;
            InvalidateVisual();
        }
    }

    public string TargetTitle
    {
        get => _targetTitle;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_targetTitle, next, StringComparison.Ordinal)) return;
            _targetTitle = next;
            InvalidateVisual();
        }
    }

    public IReadOnlyList<MacSelectOption> SourceItems
    {
        get => _sourceItems;
        set => SetSourceItems(value);
    }

    public IReadOnlyList<MacSelectOption> TargetItems
    {
        get => _targetItems;
        set => SetTargetItems(value);
    }

    public bool ShowSearch
    {
        get => _showSearch;
        set
        {
            if (_showSearch == value) return;
            _showSearch = value;
            _sourceSearch.IsVisible = value;
            _targetSearch.IsVisible = value;
            if (!value)
            {
                _sourceSearch.Text = string.Empty;
                _targetSearch.Text = string.Empty;
            }
            RebuildFilteredLists();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string SearchPlaceholder
    {
        get => _searchPlaceholder;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_searchPlaceholder, next, StringComparison.Ordinal)) return;
            _searchPlaceholder = next;
            _sourceSearch.Placeholder = next;
            _targetSearch.Placeholder = next;
        }
    }

    public string SourceSearchText
    {
        get => _sourceSearch.Text;
        set => _sourceSearch.Text = value ?? string.Empty;
    }

    public string TargetSearchText
    {
        get => _targetSearch.Text;
        set => _targetSearch.Text = value ?? string.Empty;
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

    public IReadOnlyList<string> SourceCheckedValues => CollectOrderedChecked(_sourceItems, _sourceChecked);

    public IReadOnlyList<string> TargetCheckedValues => CollectOrderedChecked(_targetItems, _targetChecked);

    public void SetSourceItems(IEnumerable<MacSelectOption>? items)
    {
        _sourceItems.Clear();
        _sourceChecked.Clear();
        if (items != null)
        {
            foreach (MacSelectOption opt in items)
            {
                if (opt != null)
                    _sourceItems.Add(opt);
            }
        }
        RebuildFilteredLists();
        SyncScrollMetrics();
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void SetTargetItems(IEnumerable<MacSelectOption>? items)
    {
        _targetItems.Clear();
        _targetChecked.Clear();
        if (items != null)
        {
            foreach (MacSelectOption opt in items)
            {
                if (opt != null)
                    _targetItems.Add(opt);
            }
        }
        RebuildFilteredLists();
        SyncScrollMetrics();
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void ToggleSourceChecked(string value)
    {
        if (string.IsNullOrEmpty(value))
            return;
        if (!IsEnabledOptionIn(_sourceItems, value))
            return;

        if (!_sourceChecked.Remove(value))
            _sourceChecked.Add(value);
        InvalidateVisual();
    }

    public void ToggleTargetChecked(string value)
    {
        if (string.IsNullOrEmpty(value))
            return;
        if (!IsEnabledOptionIn(_targetItems, value))
            return;

        if (!_targetChecked.Remove(value))
            _targetChecked.Add(value);
        InvalidateVisual();
    }

    /// <summary>
    /// Moves all enabled items matching <paramref name="values"/> from <see cref="SourceItems"/>
    /// to <see cref="TargetItems"/> and raises <see cref="Transferred"/> if any items moved.
    /// </summary>
    public void MoveToTarget(IEnumerable<string> values)
    {
        if (values == null)
            return;

        var requested = new HashSet<string>(StringComparer.Ordinal);
        foreach (string v in values)
        {
            if (!string.IsNullOrEmpty(v))
                requested.Add(v);
        }

        if (requested.Count == 0)
            return;

        var moved = new List<MacSelectOption>();
        for (int i = 0; i < _sourceItems.Count; i++)
        {
            MacSelectOption opt = _sourceItems[i];
            if (opt.IsEnabled && requested.Contains(opt.Value))
                moved.Add(opt);
        }

        if (moved.Count == 0)
            return;

        for (int i = 0; i < moved.Count; i++)
        {
            MacSelectOption opt = moved[i];
            _sourceItems.Remove(opt);
            _sourceChecked.Remove(opt.Value);
            _targetItems.Add(opt);
        }

        RebuildFilteredLists();
        SyncScrollMetrics();
        InvalidateVisual();
        Transferred?.Invoke(_sourceItems.ToArray(), _targetItems.ToArray());
    }

    /// <summary>
    /// Moves all enabled items matching <paramref name="values"/> from <see cref="TargetItems"/>
    /// to <see cref="SourceItems"/> and raises <see cref="Transferred"/> if any items moved.
    /// </summary>
    public void MoveToSource(IEnumerable<string> values)
    {
        if (values == null)
            return;

        var requested = new HashSet<string>(StringComparer.Ordinal);
        foreach (string v in values)
        {
            if (!string.IsNullOrEmpty(v))
                requested.Add(v);
        }

        if (requested.Count == 0)
            return;

        var moved = new List<MacSelectOption>();
        for (int i = 0; i < _targetItems.Count; i++)
        {
            MacSelectOption opt = _targetItems[i];
            if (opt.IsEnabled && requested.Contains(opt.Value))
                moved.Add(opt);
        }

        if (moved.Count == 0)
            return;

        for (int i = 0; i < moved.Count; i++)
        {
            MacSelectOption opt = moved[i];
            _targetItems.Remove(opt);
            _targetChecked.Remove(opt.Value);
            _sourceItems.Add(opt);
        }

        RebuildFilteredLists();
        SyncScrollMetrics();
        InvalidateVisual();
        Transferred?.Invoke(_sourceItems.ToArray(), _targetItems.ToArray());
    }

    public void MoveCheckedToTarget()
    {
        if (_sourceChecked.Count > 0)
            MoveToTarget(_sourceChecked.ToArray());
    }

    public void MoveCheckedToSource()
    {
        if (_targetChecked.Count > 0)
            MoveToSource(_targetChecked.ToArray());
    }

    private static bool IsEnabledOptionIn(List<MacSelectOption> list, string value)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i].Value, value, StringComparison.Ordinal))
                return list[i].IsEnabled;
        }
        return false;
    }

    private static IReadOnlyList<string> CollectOrderedChecked(List<MacSelectOption> list, HashSet<string> set)
    {
        if (set.Count == 0)
            return Array.Empty<string>();

        var result = new List<string>(set.Count);
        for (int i = 0; i < list.Count; i++)
        {
            if (set.Contains(list[i].Value))
                result.Add(list[i].Value);
        }
        return result;
    }

    private void RebuildFilteredLists()
    {
        FilterInto(_sourceItems, _showSearch ? _sourceSearch.Text : string.Empty, _filteredSource);
        FilterInto(_targetItems, _showSearch ? _targetSearch.Text : string.Empty, _filteredTarget);
    }

    private static void FilterInto(List<MacSelectOption> all, string query, List<MacSelectOption> target)
    {
        target.Clear();
        bool hasQuery = !string.IsNullOrWhiteSpace(query);
        string trimmed = hasQuery ? query.Trim() : string.Empty;

        for (int i = 0; i < all.Count; i++)
        {
            MacSelectOption opt = all[i];
            if (!hasQuery ||
                MacSelectorChrome.ContainsIgnoreCase(opt.Label, trimmed) ||
                MacSelectorChrome.ContainsIgnoreCase(opt.Value, trimmed) ||
                (!string.IsNullOrEmpty(opt.Group) && MacSelectorChrome.ContainsIgnoreCase(opt.Group, trimmed)))
            {
                target.Add(opt);
            }
        }
    }

    private static (int CheckedVisible, int TotalEnabledVisible) ComputeHeaderStats(
        List<MacSelectOption> visible,
        HashSet<string> checkedSet)
    {
        int totalEnabled = 0;
        int checkedCount = 0;
        for (int i = 0; i < visible.Count; i++)
        {
            if (!visible[i].IsEnabled)
                continue;
            totalEnabled++;
            if (checkedSet.Contains(visible[i].Value))
                checkedCount++;
        }
        return (checkedCount, totalEnabled);
    }

    private static void ToggleSelectAllForPane(List<MacSelectOption> visible, HashSet<string> checkedSet)
    {
        (int checkedVisible, int totalEnabled) = ComputeHeaderStats(visible, checkedSet);
        if (totalEnabled == 0)
            return;

        bool select = checkedVisible < totalEnabled;
        for (int i = 0; i < visible.Count; i++)
        {
            if (!visible[i].IsEnabled)
                continue;

            if (select)
                checkedSet.Add(visible[i].Value);
            else
                checkedSet.Remove(visible[i].Value);
        }
    }

    private bool CanMoveToTarget()
    {
        for (int i = 0; i < _sourceItems.Count; i++)
        {
            if (_sourceItems[i].IsEnabled && _sourceChecked.Contains(_sourceItems[i].Value))
                return true;
        }
        return false;
    }

    private bool CanMoveToSource()
    {
        for (int i = 0; i < _targetItems.Count; i++)
        {
            if (_targetItems[i].IsEnabled && _targetChecked.Contains(_targetItems[i].Value))
                return true;
        }
        return false;
    }

    private void ComputeLayoutRects(MacRect bounds)
    {
        if (bounds.IsEmpty)
        {
            _sourcePaneRect = MacRect.Empty;
            _targetPaneRect = MacRect.Empty;
            _sourceHeaderRect = MacRect.Empty;
            _targetHeaderRect = MacRect.Empty;
            _sourceListRect = MacRect.Empty;
            _targetListRect = MacRect.Empty;
            _toTargetButtonRect = MacRect.Empty;
            _toSourceButtonRect = MacRect.Empty;
            return;
        }

        float paneW = Math.Max(80f, (bounds.Width - CenterGutterWidth) * 0.5f);
        float gutterX = bounds.X + paneW;

        _sourcePaneRect = new MacRect(bounds.X, bounds.Y, paneW, bounds.Height);
        _targetPaneRect = new MacRect(gutterX + CenterGutterWidth, bounds.Y, Math.Max(80f, bounds.Right - (gutterX + CenterGutterWidth)), bounds.Height);

        _sourceHeaderRect = new MacRect(_sourcePaneRect.X, _sourcePaneRect.Y, _sourcePaneRect.Width, Math.Min(PaneHeaderHeight, _sourcePaneRect.Height));
        _targetHeaderRect = new MacRect(_targetPaneRect.X, _targetPaneRect.Y, _targetPaneRect.Width, Math.Min(PaneHeaderHeight, _targetPaneRect.Height));

        float listTopOffset = PaneHeaderHeight + (_showSearch ? SearchBarHeight : 0f);
        float listH = Math.Max(0f, bounds.Height - listTopOffset - ListPad * 2f);

        float sourceScrollReserve = _sourceScrollBar.CanScroll ? 10f : 0f;
        float targetScrollReserve = _targetScrollBar.CanScroll ? 10f : 0f;

        _sourceListRect = new MacRect(
            _sourcePaneRect.X + ListPad,
            _sourcePaneRect.Y + listTopOffset + ListPad,
            Math.Max(0f, _sourcePaneRect.Width - ListPad * 2f - sourceScrollReserve),
            listH);

        _targetListRect = new MacRect(
            _targetPaneRect.X + ListPad,
            _targetPaneRect.Y + listTopOffset + ListPad,
            Math.Max(0f, _targetPaneRect.Width - ListPad * 2f - targetScrollReserve),
            listH);

        float btnX = gutterX + (CenterGutterWidth - ActionButtonSize) * 0.5f;
        float groupH = ActionButtonSize * 2f + ActionButtonGap;
        float btnStartY = bounds.Y + (bounds.Height - groupH) * 0.5f;

        _toTargetButtonRect = new MacRect(btnX, btnStartY, ActionButtonSize, ActionButtonSize);
        _toSourceButtonRect = new MacRect(btnX, btnStartY + ActionButtonSize + ActionButtonGap, ActionButtonSize, ActionButtonSize);
    }

    private void SyncScrollMetrics()
    {
        if (Bounds.IsEmpty)
            return;

        float listTopOffset = PaneHeaderHeight + (_showSearch ? SearchBarHeight : 0f);
        float viewportH = Math.Max(0f, Bounds.Height - listTopOffset - ListPad * 2f);

        bool wasSuppressed = _suppressChildLayoutInvalidation;
        _suppressChildLayoutInvalidation = true;
        try
        {
            float sourceExtent = _filteredSource.Count * RowHeight;
            _sourceScrollBar.ViewportSize = viewportH;
            _sourceScrollBar.ExtentSize = sourceExtent;
            _sourceScrollOffset = MathHelper.Clamp(_sourceScrollOffset, 0f, Math.Max(0f, sourceExtent - viewportH));
            _sourceScrollBar.Offset = _sourceScrollOffset;

            float targetExtent = _filteredTarget.Count * RowHeight;
            _targetScrollBar.ViewportSize = viewportH;
            _targetScrollBar.ExtentSize = targetExtent;
            _targetScrollOffset = MathHelper.Clamp(_targetScrollOffset, 0f, Math.Max(0f, targetExtent - viewportH));
            _targetScrollBar.Offset = _targetScrollOffset;

            ComputeLayoutRects(Bounds);

            if (_sourceScrollBar.CanScroll && viewportH > 0f)
            {
                MacRect sourceBarRect = new(_sourcePaneRect.Right - 11f, _sourcePaneRect.Y + listTopOffset + ListPad, 10f, viewportH);
                _sourceScrollBar.IsVisible = true;
                if (_sourceScrollBar.IsMeasureDirty)
                    _sourceScrollBar.Measure(sourceBarRect.Size);
                _sourceScrollBar.Arrange(sourceBarRect);
            }
            else
            {
                _sourceScrollBar.IsVisible = false;
                _sourceScrollBar.Arrange(MacRect.Empty);
            }

            if (_targetScrollBar.CanScroll && viewportH > 0f)
            {
                MacRect targetBarRect = new(_targetPaneRect.Right - 11f, _targetPaneRect.Y + listTopOffset + ListPad, 10f, viewportH);
                _targetScrollBar.IsVisible = true;
                if (_targetScrollBar.IsMeasureDirty)
                    _targetScrollBar.Measure(targetBarRect.Size);
                _targetScrollBar.Arrange(targetBarRect);
            }
            else
            {
                _targetScrollBar.IsVisible = false;
                _targetScrollBar.Arrange(MacRect.Empty);
            }
        }
        finally
        {
            _suppressChildLayoutInvalidation = wasSuppressed;
        }
    }

    private static int HitTestPaneRow(MacRect listRect, float scrollOffset, int count, MacPoint point)
    {
        if (count == 0 || listRect.IsEmpty || !listRect.Contains(point))
            return -1;

        int idx = (int)((point.Y - listRect.Y + scrollOffset) / RowHeight);
        return idx >= 0 && idx < count ? idx : -1;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        bool hSrcHdr = _sourceHeaderRect.Contains(e.Position);
        bool hTgtHdr = _targetHeaderRect.Contains(e.Position);
        bool hToTgt = _toTargetButtonRect.Contains(e.Position);
        bool hToSrc = _toSourceButtonRect.Contains(e.Position);
        int hSrcRow = HitTestPaneRow(_sourceListRect, _sourceScrollOffset, _filteredSource.Count, e.Position);
        int hTgtRow = HitTestPaneRow(_targetListRect, _targetScrollOffset, _filteredTarget.Count, e.Position);

        bool hand =
            hSrcHdr || hTgtHdr ||
            (hToTgt && CanMoveToTarget()) ||
            (hToSrc && CanMoveToSource()) ||
            (hSrcRow >= 0 && _filteredSource[hSrcRow].IsEnabled) ||
            (hTgtRow >= 0 && _filteredTarget[hTgtRow].IsEnabled);

        Cursor = hand ? MacCursorType.Hand : MacCursorType.Arrow;

        if (_hoveredSourceHeader != hSrcHdr ||
            _hoveredTargetHeader != hTgtHdr ||
            _hoveredToTargetBtn != hToTgt ||
            _hoveredToSourceBtn != hToSrc ||
            _hoveredSourceRow != hSrcRow ||
            _hoveredTargetRow != hTgtRow)
        {
            _hoveredSourceHeader = hSrcHdr;
            _hoveredTargetHeader = hTgtHdr;
            _hoveredToTargetBtn = hToTgt;
            _hoveredToSourceBtn = hToSrc;
            _hoveredSourceRow = hSrcRow;
            _hoveredTargetRow = hTgtRow;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        _hoveredSourceHeader = false;
        _hoveredTargetHeader = false;
        _hoveredToTargetBtn = false;
        _hoveredToSourceBtn = false;
        _hoveredSourceRow = -1;
        _hoveredTargetRow = -1;
        Cursor = MacCursorType.Arrow;
        InvalidateVisual();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        _pressedSourceHeader = false;
        _pressedTargetHeader = false;
        _pressedToTargetBtn = false;
        _pressedToSourceBtn = false;
        _pressedSourceRow = -1;
        _pressedTargetRow = -1;

        if (_toTargetButtonRect.Contains(e.Position))
        {
            if (CanMoveToTarget())
            {
                _pressedToTargetBtn = true;
                e.Handled = true;
                InvalidateVisual();
            }
            return;
        }

        if (_toSourceButtonRect.Contains(e.Position))
        {
            if (CanMoveToSource())
            {
                _pressedToSourceBtn = true;
                e.Handled = true;
                InvalidateVisual();
            }
            return;
        }

        if (_sourceHeaderRect.Contains(e.Position))
        {
            _pressedSourceHeader = true;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (_targetHeaderRect.Contains(e.Position))
        {
            _pressedTargetHeader = true;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        int srcRow = HitTestPaneRow(_sourceListRect, _sourceScrollOffset, _filteredSource.Count, e.Position);
        if (srcRow >= 0 && _filteredSource[srcRow].IsEnabled)
        {
            if (e.ClickCount >= 2)
            {
                MoveToTarget(new[] { _filteredSource[srcRow].Value });
            }
            else
            {
                _pressedSourceRow = srcRow;
                InvalidateVisual();
            }
            e.Handled = true;
            return;
        }

        int tgtRow = HitTestPaneRow(_targetListRect, _targetScrollOffset, _filteredTarget.Count, e.Position);
        if (tgtRow >= 0 && _filteredTarget[tgtRow].IsEnabled)
        {
            if (e.ClickCount >= 2)
            {
                MoveToSource(new[] { _filteredTarget[tgtRow].Value });
            }
            else
            {
                _pressedTargetRow = tgtRow;
                InvalidateVisual();
            }
            e.Handled = true;
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_pressedToTargetBtn)
        {
            _pressedToTargetBtn = false;
            e.Handled = true;
            if (IsEnabled && _toTargetButtonRect.Contains(e.Position))
                MoveCheckedToTarget();
            InvalidateVisual();
            return;
        }

        if (_pressedToSourceBtn)
        {
            _pressedToSourceBtn = false;
            e.Handled = true;
            if (IsEnabled && _toSourceButtonRect.Contains(e.Position))
                MoveCheckedToSource();
            InvalidateVisual();
            return;
        }

        if (_pressedSourceHeader)
        {
            _pressedSourceHeader = false;
            e.Handled = true;
            if (IsEnabled && _sourceHeaderRect.Contains(e.Position))
                ToggleSelectAllForPane(_filteredSource, _sourceChecked);
            InvalidateVisual();
            return;
        }

        if (_pressedTargetHeader)
        {
            _pressedTargetHeader = false;
            e.Handled = true;
            if (IsEnabled && _targetHeaderRect.Contains(e.Position))
                ToggleSelectAllForPane(_filteredTarget, _targetChecked);
            InvalidateVisual();
            return;
        }

        if (_pressedSourceRow >= 0)
        {
            int idx = _pressedSourceRow;
            _pressedSourceRow = -1;
            e.Handled = true;
            if (IsEnabled && idx < _filteredSource.Count &&
                HitTestPaneRow(_sourceListRect, _sourceScrollOffset, _filteredSource.Count, e.Position) == idx)
            {
                ToggleSourceChecked(_filteredSource[idx].Value);
            }
            InvalidateVisual();
            return;
        }

        if (_pressedTargetRow >= 0)
        {
            int idx = _pressedTargetRow;
            _pressedTargetRow = -1;
            e.Handled = true;
            if (IsEnabled && idx < _filteredTarget.Count &&
                HitTestPaneRow(_targetListRect, _targetScrollOffset, _filteredTarget.Count, e.Position) == idx)
            {
                ToggleTargetChecked(_filteredTarget[idx].Value);
            }
            InvalidateVisual();
        }
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled)
            return;

        if (_sourcePaneRect.Contains(e.Position) && _sourceScrollBar.CanScroll)
        {
            float next = MathHelper.Clamp(_sourceScrollOffset - e.DeltaY * 30f, 0f, _sourceScrollBar.MaxOffset);
            if (!MathHelper.Approximately(_sourceScrollOffset, next))
            {
                _sourceScrollOffset = next;
                _sourceScrollBar.Offset = _sourceScrollOffset;
                _sourceScrollBar.WakeOverlay();
                e.Handled = true;
                InvalidateVisual();
            }
            return;
        }

        if (_targetPaneRect.Contains(e.Position) && _targetScrollBar.CanScroll)
        {
            float next = MathHelper.Clamp(_targetScrollOffset - e.DeltaY * 30f, 0f, _targetScrollBar.MaxOffset);
            if (!MathHelper.Approximately(_targetScrollOffset, next))
            {
                _targetScrollOffset = next;
                _targetScrollBar.Offset = _targetScrollOffset;
                _targetScrollBar.WakeOverlay();
                e.Handled = true;
                InvalidateVisual();
            }
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 540f : Math.Max(320f, availableSize.Width);
        float h = float.IsInfinity(availableSize.Height) ? 280f : Math.Max(180f, availableSize.Height);

        float paneW = Math.Max(80f, (w - CenterGutterWidth) * 0.5f);
        if (_showSearch)
        {
            MacSize searchAvail = new(Math.Max(60f, paneW - 14f), 24f);
            _sourceSearch.Measure(searchAvail);
            _targetSearch.Measure(searchAvail);
        }

        float listH = Math.Max(40f, h - PaneHeaderHeight - (_showSearch ? SearchBarHeight : 0f) - ListPad * 2f);
        _sourceScrollBar.Measure(new MacSize(10f, listH));
        _targetScrollBar.Measure(new MacSize(10f, listH));

        return new MacSize(w, h);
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
            ComputeLayoutRects(bounds);
            SyncScrollMetrics();

            if (_showSearch)
            {
                _sourceSearch.IsVisible = true;
                _targetSearch.IsVisible = true;

                float searchY = bounds.Y + PaneHeaderHeight + (SearchBarHeight - 24f) * 0.5f;
                MacRect sourceSearchRect = new(_sourcePaneRect.X + 7f, searchY, Math.Max(0f, _sourcePaneRect.Width - 14f), 24f);
                MacRect targetSearchRect = new(_targetPaneRect.X + 7f, searchY, Math.Max(0f, _targetPaneRect.Width - 14f), 24f);
                if (_sourceSearch.IsMeasureDirty)
                    _sourceSearch.Measure(sourceSearchRect.Size);
                if (_targetSearch.IsMeasureDirty)
                    _targetSearch.Measure(targetSearchRect.Size);
                _sourceSearch.Arrange(sourceSearchRect);
                _targetSearch.Arrange(targetSearchRect);
            }
            else
            {
                _sourceSearch.IsVisible = false;
                _targetSearch.IsVisible = false;
                _sourceSearch.Arrange(MacRect.Empty);
                _targetSearch.Arrange(MacRect.Empty);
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

        RenderPane(
            canvas,
            theme,
            _sourcePaneRect,
            _sourceHeaderRect,
            _sourceListRect,
            _sourceTitle,
            _sourceItems,
            _filteredSource,
            _sourceChecked,
            _sourceScrollOffset,
            _hoveredSourceHeader,
            _pressedSourceHeader,
            _hoveredSourceRow,
            _pressedSourceRow,
            hasSearchFilter: _showSearch && !string.IsNullOrWhiteSpace(_sourceSearch.Text));

        RenderPane(
            canvas,
            theme,
            _targetPaneRect,
            _targetHeaderRect,
            _targetListRect,
            _targetTitle,
            _targetItems,
            _filteredTarget,
            _targetChecked,
            _targetScrollOffset,
            _hoveredTargetHeader,
            _pressedTargetHeader,
            _hoveredTargetRow,
            _pressedTargetRow,
            hasSearchFilter: _showSearch && !string.IsNullOrWhiteSpace(_targetSearch.Text));

        // Center circular '>' and '<' macOS action buttons
        RenderTransferButton(
            canvas,
            theme,
            _toTargetButtonRect,
            MacChevronDirection.Right,
            canActivate: IsEnabled && CanMoveToTarget(),
            isHovered: _hoveredToTargetBtn,
            isPressed: _pressedToTargetBtn);

        RenderTransferButton(
            canvas,
            theme,
            _toSourceButtonRect,
            MacChevronDirection.Left,
            canActivate: IsEnabled && CanMoveToSource(),
            isHovered: _hoveredToSourceBtn,
            isPressed: _pressedToSourceBtn);
    }

    private void RenderPane(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect paneRect,
        MacRect headerRect,
        MacRect listRect,
        string title,
        List<MacSelectOption> allItems,
        List<MacSelectOption> visibleItems,
        HashSet<string> checkedSet,
        float scrollOffset,
        bool headerHovered,
        bool headerPressed,
        int hoveredRow,
        int pressedRow,
        bool hasSearchFilter)
    {
        if (paneRect.IsEmpty)
            return;

        float radius = theme.IsLiquidGlass ? 12f : 8f;
        MacCornerRadius corner = new(radius);

        // Soft elevation shadow & Finder pane surface
        canvas.DrawShadow(paneRect, corner, theme.CardShadow, squircle: true);

        MacColor paneBg = theme.IsDark
            ? MacColor.FromRgba(30, 31, 35, 0.90)
            : theme.InputBackground;

        canvas.DrawRoundRect(
            paneRect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(paneBg)),
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 0.95f,
            squircle: true);

        canvas.Save();
        canvas.ClipRoundRect(paneRect.Deflate(0.5f), new MacCornerRadius(Math.Max(0f, radius - 0.5f)), squircle: true);

        // Header bar
        MacColor headerBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, headerHovered ? 0.075 : 0.045)
            : MacColor.FromRgba(0, 0, 0, headerHovered ? 0.048 : 0.028);
        canvas.DrawRect(headerRect, new MacSolidBrush(ApplyElementOpacity(headerBg)));

        (int checkedVisible, int totalEnabledVisible) = ComputeHeaderStats(visibleItems, checkedSet);
        bool allChecked = totalEnabledVisible > 0 && checkedVisible == totalEnabledVisible;
        bool indeterminate = checkedVisible > 0 && checkedVisible < totalEnabledVisible;

        float cbSize = 15f;
        MacRect hdrCbRect = new(
            headerRect.X + 10f,
            headerRect.Y + (headerRect.Height - cbSize) * 0.5f,
            cbSize,
            cbSize);

        MacSelectorChrome.DrawNativeCheckBox(
            canvas,
            hdrCbRect,
            theme,
            isChecked: allChecked,
            isIndeterminate: indeterminate,
            isHovered: headerHovered,
            isPressed: headerPressed,
            applyOpacity: ApplyElementOpacity);

        // Right-aligned counts pill badge
        int totalCount = allItems.Count;
        int totalCheckedInPane = 0;
        for (int i = 0; i < allItems.Count; i++)
        {
            if (checkedSet.Contains(allItems[i].Value))
                totalCheckedInPane++;
        }

        string countLabel = totalCheckedInPane > 0
            ? $"{totalCheckedInPane}/{totalCount}"
            : $"{totalCount}";

        MacTextStyle countStyle = theme.Typography.GetStyle(
            MacTypographyRole.Caption1,
            ApplyElementOpacity(totalCheckedInPane > 0 ? theme.AccentColor : theme.SecondaryLabelColor),
            MacTextAlignment.Center) with
        {
            FontSize = 11f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        float pillW = Math.Max(26f, MacTextMetrics.MeasureSingleLineWidth(countLabel, countStyle) + 12f);
        float pillH = 19f;
        MacRect pillRect = new(
            headerRect.Right - 10f - pillW,
            headerRect.Y + (headerRect.Height - pillH) * 0.5f,
            pillW,
            pillH);

        MacColor pillBg = totalCheckedInPane > 0
            ? theme.AccentSelection
            : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.08) : MacColor.FromRgba(0, 0, 0, 0.06));

        canvas.DrawRoundRect(
            pillRect,
            new MacCornerRadius(pillH * 0.5f),
            new MacSolidBrush(ApplyElementOpacity(pillBg)),
            squircle: false);

        canvas.DrawText(countLabel, pillRect, countStyle);

        // Pane title
        float titleLeft = hdrCbRect.Right + 8f;
        MacTextStyle titleStyle = theme.Typography.GetStyle(
            MacTypographyRole.Headline,
            ApplyElementOpacity(theme.LabelColor),
            MacTextAlignment.Start) with
        {
            FontSize = 12.5f,
            Weight = MacFontWeight.SemiBold,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };
        canvas.DrawText(
            title,
            new MacRect(titleLeft, headerRect.Y, Math.Max(0f, pillRect.Left - titleLeft - 6f), headerRect.Height),
            titleStyle);

        // Header bottom separator
        canvas.DrawLine(
            new MacPoint(headerRect.Left, headerRect.Bottom - 0.5f),
            new MacPoint(headerRect.Right, headerRect.Bottom - 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        // Optional search divider line
        if (_showSearch)
        {
            float searchBottom = paneRect.Y + PaneHeaderHeight + SearchBarHeight;
            canvas.DrawLine(
                new MacPoint(paneRect.Left + 8f, searchBottom - 0.5f),
                new MacPoint(paneRect.Right - 8f, searchBottom - 0.5f),
                ApplyElementOpacity(theme.SeparatorColor.MultiplyOpacity(0.65)),
                1f,
                roundCap: false);
        }

        // Scrollable item rows
        if (!listRect.IsEmpty)
        {
            canvas.Save();
            canvas.ClipRect(new MacRect(paneRect.X + 1f, listRect.Y - 1f, Math.Max(0f, paneRect.Width - 2f), listRect.Height + 2f));

            if (visibleItems.Count == 0)
            {
                string emptyMsg = hasSearchFilter ? "No matching items" : "No items";
                MacTextStyle emptyStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    ApplyElementOpacity(theme.TertiaryLabelColor),
                    MacTextAlignment.Center) with
                {
                    FontSize = 12f,
                    VerticalAlignment = MacVerticalAlignment.Center
                };
                canvas.DrawText(emptyMsg, listRect, emptyStyle);
            }
            else
            {
                float rowRadius = theme.IsLiquidGlass ? 7f : 5.5f;

                for (int i = 0; i < visibleItems.Count; i++)
                {
                    float rowY = listRect.Y + i * RowHeight - scrollOffset;
                    if (rowY + RowHeight < listRect.Top - 2f)
                        continue;
                    if (rowY > listRect.Bottom + 2f)
                        break;

                    MacSelectOption opt = visibleItems[i];
                    MacRect rowRect = new(listRect.X, rowY, listRect.Width, RowHeight);
                    bool isChecked = checkedSet.Contains(opt.Value);
                    bool isHovered = i == hoveredRow && opt.IsEnabled;
                    bool isPressed = i == pressedRow;

                    float alpha = opt.IsEnabled ? 1f : 0.45f;
                    Func<MacColor, MacColor> rowOpacity = c => ApplyElementOpacity(alpha < 0.999f ? c.MultiplyOpacity(alpha) : c);

                    if (isChecked)
                    {
                        canvas.DrawRoundRect(
                            rowRect,
                            new MacCornerRadius(rowRadius),
                            new MacSolidBrush(ApplyElementOpacity(theme.AccentSelection.MultiplyOpacity(isHovered ? 1.15 : 0.72))),
                            squircle: true);
                    }
                    else if (isHovered)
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

                    float rowCbSize = 14.5f;
                    MacRect rowCbRect = new(
                        rowRect.X + 7f,
                        rowRect.Y + (rowRect.Height - rowCbSize) * 0.5f,
                        rowCbSize,
                        rowCbSize);

                    MacSelectorChrome.DrawNativeCheckBox(
                        canvas,
                        rowCbRect,
                        theme,
                        isChecked: isChecked,
                        isIndeterminate: false,
                        isHovered: isHovered,
                        isPressed: isPressed,
                        applyOpacity: rowOpacity);

                    float x = rowCbRect.Right + 8f;
                    float textRight = rowRect.Right - 8f;

                    if (opt.Icon != MacIconGlyph.None && textRight - x > 18f)
                    {
                        MacRect iconRect = new(x, rowRect.Y + (rowRect.Height - 13.5f) * 0.5f, 13.5f, 13.5f);
                        MacColor iconColor = isChecked ? theme.AccentColor : theme.SecondaryLabelColor;
                        MacGlyphPaths.DrawGlyph(canvas, opt.Icon, iconRect, rowOpacity(iconColor), 1.5f);
                        x = iconRect.Right + 6f;
                    }

                    if (!string.IsNullOrWhiteSpace(opt.Group) && textRight - x > 60f)
                    {
                        MacTextStyle groupStyle = theme.Typography.GetStyle(
                            MacTypographyRole.Caption1,
                            rowOpacity(theme.TertiaryLabelColor),
                            MacTextAlignment.End) with
                        {
                            FontSize = 10.5f,
                            VerticalAlignment = MacVerticalAlignment.Center,
                            Trimming = MacTextTrimming.CharacterEllipsis
                        };
                        float gw = Math.Min(70f, MacTextMetrics.MeasureSingleLineWidth(opt.Group!, groupStyle) + 4f);
                        MacRect groupRect = new(textRight - gw, rowRect.Y, gw, rowRect.Height);
                        canvas.DrawText(opt.Group!, groupRect, groupStyle);
                        textRight = groupRect.Left - 6f;
                    }

                    if (textRight > x)
                    {
                        MacTextStyle labelStyle = theme.Typography.GetStyle(
                            MacTypographyRole.Body,
                            rowOpacity(theme.LabelColor),
                            MacTextAlignment.Start) with
                        {
                            FontSize = 12.5f,
                            Weight = isChecked ? MacFontWeight.Medium : MacFontWeight.Regular,
                            VerticalAlignment = MacVerticalAlignment.Center,
                            Trimming = MacTextTrimming.CharacterEllipsis
                        };
                        canvas.DrawText(opt.Label, new MacRect(x, rowRect.Y, textRight - x, rowRect.Height), labelStyle);
                    }
                }
            }

            canvas.Restore();
        }

        canvas.Restore();
    }

    private void RenderTransferButton(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect rect,
        MacChevronDirection direction,
        bool canActivate,
        bool isHovered,
        bool isPressed)
    {
        if (rect.IsEmpty)
            return;

        MacCornerRadius circleCorner = new(rect.Height * 0.5f);
        if (canActivate)
        {
            MacColor fg = MacButtonChrome.DrawIlluminatedAccentSurface(
                canvas,
                rect,
                circleCorner,
                theme,
                isHovered: isHovered,
                isPressed: isPressed,
                applyOpacity: ApplyElementOpacity,
                squircle: false,
                drawOuterShadow: true);

            MacButtonChrome.DrawChevron(
                canvas,
                rect.Deflate(7.5f),
                direction,
                ApplyElementOpacity(fg),
                1.85f);
        }
        else
        {
            Func<MacColor, MacColor> mutedOpacity = c => ApplyElementOpacity(c.MultiplyOpacity(0.55f));
            MacButtonChrome.DrawButtonSurface(
                canvas,
                rect,
                circleCorner,
                theme,
                MacButtonVariant.Secondary,
                isHovered: false,
                isPressed: false,
                applyOpacity: mutedOpacity,
                squircle: false,
                drawOuterShadow: false);

            MacButtonChrome.DrawChevron(
                canvas,
                rect.Deflate(7.5f),
                direction,
                ApplyElementOpacity(theme.TertiaryLabelColor),
                1.65f);
        }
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
        if (!string.IsNullOrWhiteSpace(_sourceTitle) && !string.IsNullOrWhiteSpace(_targetTitle))
            return string.Concat(_sourceTitle, " / ", _targetTitle);
        return "Transfer List";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue() =>
        string.Format(
            CultureInfo.InvariantCulture,
            "{0}: {1}, {2}: {3}",
            !string.IsNullOrWhiteSpace(_sourceTitle) ? _sourceTitle : "Source",
            _sourceItems.Count,
            !string.IsNullOrWhiteSpace(_targetTitle) ? _targetTitle : "Target",
            _targetItems.Count);
}
