using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Tab page definition hosted inside a <see cref="MacTabView"/>.
/// </summary>
public sealed record MacTabItem(string Id, string Title, MacElement Content);

/// <summary>
/// Authentic Apple macOS segmented tab view pairing an embedded <see cref="MacSegmentedControl"/>
/// header with an active content presenter.
/// </summary>
public class MacTabView : MacElement
{
    private readonly List<MacTabItem> _tabs = new();
    private readonly MacSegmentedControl _segmentedHeader;
    private int _selectedIndex = -1;
    private float _headerSpacing = 14f;
    private bool _centerHeader = true;

    public event Action<MacTabItem>? SelectedTabChanged;

    public MacTabView()
    {
        _segmentedHeader = new MacSegmentedControl();
        _segmentedHeader.SelectedIndexChanged += OnHeaderSelectionChanged;
        AddChild(_segmentedHeader);
    }

    public IReadOnlyList<MacTabItem> Tabs => _tabs;

    public MacSegmentedControl Header => _segmentedHeader;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set => SelectTab(value);
    }

    public MacTabItem? SelectedTab =>
        _selectedIndex >= 0 && _selectedIndex < _tabs.Count ? _tabs[_selectedIndex] : null;

    public float HeaderSpacing
    {
        get => _headerSpacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_headerSpacing, clamped)) return;
            _headerSpacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool CenterHeader
    {
        get => _centerHeader;
        set
        {
            if (_centerHeader == value) return;
            _centerHeader = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacTabView AddTab(MacTabItem tab)
    {
        if (tab == null) throw new ArgumentNullException(nameof(tab));
        _tabs.Add(tab);

        bool isFirst = _tabs.Count == 1;
        tab.Content.IsVisible = isFirst;
        AddChild(tab.Content);

        SyncHeaderSegments();
        if (isFirst)
        {
            _selectedIndex = 0;
            _segmentedHeader.Select(0);
            _segmentedHeader.SnapAnimation();
        }

        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacTabView AddTab(string id, string title, MacElement content) =>
        AddTab(new MacTabItem(id, title, content));

    public void ClearTabs()
    {
        for (int i = 0; i < _tabs.Count; i++)
            RemoveChild(_tabs[i].Content);

        _tabs.Clear();
        _selectedIndex = -1;
        _segmentedHeader.SetSegments(Array.Empty<string>());
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void SelectTab(int index)
    {
        if (_tabs.Count == 0)
            return;

        int clamped = MathHelper.Clamp(index, 0, _tabs.Count - 1);
        if (_selectedIndex == clamped)
            return;

        _selectedIndex = clamped;
        UpdateTabVisibility();
        _segmentedHeader.Select(clamped);
        InvalidateMeasure();
        InvalidateVisual();
        SelectedTabChanged?.Invoke(_tabs[_selectedIndex]);
    }

    public bool SelectTab(string id)
    {
        for (int i = 0; i < _tabs.Count; i++)
        {
            if (string.Equals(_tabs[i].Id, id, StringComparison.Ordinal))
            {
                SelectTab(i);
                return true;
            }
        }
        return false;
    }

    private void OnHeaderSelectionChanged(int index)
    {
        if (index == _selectedIndex || index < 0 || index >= _tabs.Count)
            return;

        _selectedIndex = index;
        UpdateTabVisibility();
        InvalidateMeasure();
        InvalidateVisual();
        SelectedTabChanged?.Invoke(_tabs[_selectedIndex]);
    }

    private void UpdateTabVisibility()
    {
        for (int i = 0; i < _tabs.Count; i++)
            _tabs[i].Content.IsVisible = i == _selectedIndex;
    }

    private void SyncHeaderSegments()
    {
        var labels = new string[_tabs.Count];
        for (int i = 0; i < _tabs.Count; i++)
            labels[i] = _tabs[i].Title;

        _segmentedHeader.SetSegments(labels);
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        MacSize headerSize = _segmentedHeader.Measure(new MacSize(inner.Width, float.PositiveInfinity));

        float contentW = 0f;
        float contentH = 0f;
        MacTabItem? active = SelectedTab;
        if (active != null && active.Content.IsVisible)
        {
            float remH = float.IsInfinity(inner.Height)
                ? float.PositiveInfinity
                : Math.Max(0f, inner.Height - headerSize.Height - _headerSpacing);
            MacSize measured = active.Content.Measure(new MacSize(inner.Width, remH));
            contentW = measured.Width;
            contentH = measured.Height;
        }

        float w = float.IsInfinity(inner.Width)
            ? Math.Max(headerSize.Width, contentW)
            : inner.Width;
        float h = headerSize.Height + (active != null ? _headerSpacing + contentH : 0f);
        return new MacSize(w + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float headerH = _segmentedHeader.DesiredSize.Height;
        float headerW = _centerHeader
            ? Math.Min(inner.Width, _segmentedHeader.DesiredSize.Width)
            : inner.Width;
        float headerX = _centerHeader
            ? inner.X + (inner.Width - headerW) * 0.5f
            : inner.X;

        _segmentedHeader.Arrange(new MacRect(headerX, inner.Y, headerW, headerH));

        MacTabItem? active = SelectedTab;
        if (active != null && active.Content.IsVisible)
        {
            float contentY = inner.Y + headerH + _headerSpacing;
            float contentH = Math.Max(0f, inner.Bottom - contentY);
            active.Content.Arrange(new MacRect(inner.X, contentY, inner.Width, contentH));
        }
    }
}
