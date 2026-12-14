using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Dock region inside a <see cref="MacDockWorkspace"/> modeled after Apple Xcode's workspace architecture
/// (Left Navigator, Center Document Editor Group, Right Inspector, and Bottom Debug/Console area).
/// </summary>
public enum MacDockZone
{
    Center = 0,
    Left = 1,
    Right = 2,
    Bottom = 3
}

/// <summary>
/// Dockable workspace pane hosted inside a <see cref="MacDockWorkspace"/> zone.
/// </summary>
public sealed class MacDockPane
{
    public MacDockPane()
    {
    }

    public MacDockPane(
        string id,
        string title,
        MacElement content,
        MacDockZone zone = MacDockZone.Center,
        MacIconGlyph icon = MacIconGlyph.None,
        bool canClose = true,
        bool isVisible = true)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Pane identifier cannot be null or whitespace.", nameof(id));
        if (content == null)
            throw new ArgumentNullException(nameof(content));

        Id = id;
        Title = title ?? string.Empty;
        Content = content;
        Zone = zone;
        Icon = icon;
        CanClose = canClose;
        IsVisible = isVisible;
    }

    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public MacElement Content { get; set; } = null!;
    public MacIconGlyph Icon { get; set; } = MacIconGlyph.None;
    public MacDockZone Zone { get; set; } = MacDockZone.Center;
    public bool CanClose { get; set; } = true;
    public bool IsVisible { get; set; } = true;
}

/// <summary>
/// Authentic Apple Xcode-inspired multi-pane workspace container managing a collapsible Left Navigator,
/// Center tabbed document editor group, collapsible Right Inspector, and collapsible Bottom Console/Diagnostics
/// region separated by interactive draggable macOS hairline splitters.
/// </summary>
public sealed class MacDockWorkspace : MacElement
{
    private const float CenterTabBarHeight = 34f;
    private const float SideHeaderHeight = 32f;
    private const float BottomHeaderHeight = 30f;
    private const float DividerThickness = 1f;
    private const float SplitterHitThickness = 8f;
    private const float TabClosePillSize = 16f;
    private const float MinTabWidth = 88f;
    private const float MaxTabWidth = 220f;

    private readonly List<MacDockPane> _panes = new();
    private readonly List<MacDockPane> _centerPanes = new();
    private readonly List<MacDockPane> _leftPanes = new();
    private readonly List<MacDockPane> _rightPanes = new();
    private readonly List<MacDockPane> _bottomPanes = new();
    private readonly List<TabHeaderHit> _tabHits = new();

    private float _leftWidth = 220f;
    private float _rightWidth = 260f;
    private float _bottomHeight = 180f;
    private float _minPaneSize = 120f;

    private bool _centerZoneVisible = true;
    private bool _leftZoneVisible = true;
    private bool _rightZoneVisible = true;
    private bool _bottomZoneVisible = true;

    private string? _activeCenterPaneId;
    private string? _activeLeftPaneId;
    private string? _activeRightPaneId;
    private string? _activeBottomPaneId;

    // Computed layout geometry
    private bool _hasLeftRendered;
    private bool _hasRightRendered;
    private bool _hasBottomRendered;
    private bool _hasCenterRendered;

    private MacRect _leftPaneRect = MacRect.Empty;
    private MacRect _leftHeaderRect = MacRect.Empty;
    private MacRect _leftContentRect = MacRect.Empty;

    private MacRect _rightPaneRect = MacRect.Empty;
    private MacRect _rightHeaderRect = MacRect.Empty;
    private MacRect _rightContentRect = MacRect.Empty;

    private MacRect _bottomPaneRect = MacRect.Empty;
    private MacRect _bottomHeaderRect = MacRect.Empty;
    private MacRect _bottomContentRect = MacRect.Empty;

    private MacRect _centerPaneRect = MacRect.Empty;
    private MacRect _centerHeaderRect = MacRect.Empty;
    private MacRect _centerContentRect = MacRect.Empty;

    private float _leftSplitterX;
    private float _rightSplitterX;
    private float _bottomSplitterY;
    private MacRect _leftSplitterHitRect = MacRect.Empty;
    private MacRect _rightSplitterHitRect = MacRect.Empty;
    private MacRect _bottomSplitterHitRect = MacRect.Empty;

    // Pointer interaction state
    private SplitterKind _draggingSplitter = SplitterKind.None;
    private SplitterKind _hoveredSplitter = SplitterKind.None;
    private float _dragStartCoord;
    private float _dragStartSize;

    private string? _hoveredTabPaneId;
    private string? _hoveredClosePaneId;
    private string? _pressedTabPaneId;
    private string? _pressedClosePaneId;

    public event Action<MacDockPane>? ActivePaneChanged;
    public event Action<MacDockPane>? PaneClosed;
    public event Action<MacDockZone, bool>? ZoneVisibilityChanged;

    public MacDockWorkspace()
    {
        ClipToBounds = true;
    }

    public IReadOnlyList<MacDockPane> Panes => _panes;

    public IReadOnlyList<MacDockPane> CenterPanes => _centerPanes;

    public IReadOnlyList<MacDockPane> LeftPanes => _leftPanes;

    public IReadOnlyList<MacDockPane> RightPanes => _rightPanes;

    public IReadOnlyList<MacDockPane> BottomPanes => _bottomPanes;

    public float MinPaneSize
    {
        get => _minPaneSize;
        set
        {
            float clamped = Math.Max(48f, value);
            if (MathHelper.Approximately(_minPaneSize, clamped))
                return;

            _minPaneSize = clamped;
            if (_leftWidth < _minPaneSize) _leftWidth = _minPaneSize;
            if (_rightWidth < _minPaneSize) _rightWidth = _minPaneSize;
            if (_bottomHeight < _minPaneSize) _bottomHeight = _minPaneSize;
            RelayoutIfArranged();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public float LeftWidth
    {
        get => _leftWidth;
        set => SetZoneSize(MacDockZone.Left, value);
    }

    public float RightWidth
    {
        get => _rightWidth;
        set => SetZoneSize(MacDockZone.Right, value);
    }

    public float BottomHeight
    {
        get => _bottomHeight;
        set => SetZoneSize(MacDockZone.Bottom, value);
    }

    public string? ActiveCenterPaneId
    {
        get => _activeCenterPaneId;
        set
        {
            if (string.IsNullOrEmpty(value))
                return;
            ActivatePane(value!);
        }
    }

    public MacDockPane? ActiveCenterPane => FindActivePaneInZone(MacDockZone.Center);

    public MacDockPane? ActiveLeftPane => FindActivePaneInZone(MacDockZone.Left);

    public MacDockPane? ActiveRightPane => FindActivePaneInZone(MacDockZone.Right);

    public MacDockPane? ActiveBottomPane => FindActivePaneInZone(MacDockZone.Bottom);

    /// <summary>
    /// Adds a pane to the workspace in its configured <see cref="MacDockPane.Zone"/>.
    /// If a pane with the same <see cref="MacDockPane.Id"/> already exists, it is replaced.
    /// </summary>
    public MacDockWorkspace AddPane(MacDockPane pane)
    {
        if (pane == null)
            throw new ArgumentNullException(nameof(pane));
        if (string.IsNullOrWhiteSpace(pane.Id))
            throw new ArgumentException("Pane identifier cannot be null or whitespace.", nameof(pane));
        if (pane.Content == null)
            throw new ArgumentException("Pane Content cannot be null.", nameof(pane));

        // Replace existing pane with same ID if present
        for (int i = 0; i < _panes.Count; i++)
        {
            if (string.Equals(_panes[i].Id, pane.Id, StringComparison.Ordinal))
            {
                MacDockPane existing = _panes[i];
                RemoveFromZoneList(existing);
                RemoveChild(existing.Content);
                _panes.RemoveAt(i);
                break;
            }
        }

        _panes.Add(pane);
        GetZoneList(pane.Zone).Add(pane);
        AddChild(pane.Content);

        bool activated = false;
        if (pane.IsVisible && string.IsNullOrEmpty(GetActivePaneId(pane.Zone)))
        {
            SetActivePaneId(pane.Zone, pane.Id);
            activated = true;
        }

        SyncPaneVisibility();
        RelayoutIfArranged();
        InvalidateMeasure();
        InvalidateVisual();

        if (activated)
        {
            ActivePaneChanged?.Invoke(pane);
        }

        return this;
    }

    /// <summary>
    /// Activates the pane with the specified <paramref name="id"/>, revealing its zone if collapsed.
    /// </summary>
    public bool ActivatePane(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        MacDockPane? pane = FindPaneById(id);
        if (pane == null)
            return false;

        pane.IsVisible = true;

        bool zoneChanged = false;
        if (!IsZoneVisible(pane.Zone))
        {
            SetZoneVisibleFlag(pane.Zone, true);
            zoneChanged = true;
        }

        string? previousActive = GetActivePaneId(pane.Zone);
        bool activeChanged = !string.Equals(previousActive, pane.Id, StringComparison.Ordinal);
        SetActivePaneId(pane.Zone, pane.Id);

        SyncPaneVisibility();
        RelayoutIfArranged();
        InvalidateMeasure();
        InvalidateVisual();

        if (zoneChanged)
        {
            ZoneVisibilityChanged?.Invoke(pane.Zone, true);
        }

        if (activeChanged)
        {
            ActivePaneChanged?.Invoke(pane);
        }

        return true;
    }

    /// <summary>
    /// Closes and removes the pane with the specified <paramref name="id"/> when <see cref="MacDockPane.CanClose"/> is enabled.
    /// </summary>
    public bool ClosePane(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        MacDockPane? pane = FindPaneById(id);
        if (pane == null || !pane.CanClose)
            return false;

        List<MacDockPane> zoneList = GetZoneList(pane.Zone);
        int zoneIdx = zoneList.IndexOf(pane);
        bool wasActive = string.Equals(GetActivePaneId(pane.Zone), pane.Id, StringComparison.Ordinal);

        zoneList.Remove(pane);
        _panes.Remove(pane);
        RemoveChild(pane.Content);

        if (string.Equals(_hoveredTabPaneId, pane.Id, StringComparison.Ordinal))
            _hoveredTabPaneId = null;
        if (string.Equals(_hoveredClosePaneId, pane.Id, StringComparison.Ordinal))
            _hoveredClosePaneId = null;
        if (string.Equals(_pressedTabPaneId, pane.Id, StringComparison.Ordinal))
            _pressedTabPaneId = null;
        if (string.Equals(_pressedClosePaneId, pane.Id, StringComparison.Ordinal))
            _pressedClosePaneId = null;

        MacDockPane? nextActive = null;
        if (wasActive)
        {
            nextActive = PickFallbackActivePane(zoneList, zoneIdx);
            SetActivePaneId(pane.Zone, nextActive?.Id);
        }

        SyncPaneVisibility();
        RelayoutIfArranged();
        InvalidateMeasure();
        InvalidateVisual();

        PaneClosed?.Invoke(pane);
        if (wasActive && nextActive != null)
        {
            ActivePaneChanged?.Invoke(nextActive);
        }

        return true;
    }

    /// <summary>
    /// Toggles visibility of the specified <paramref name="zone"/> and returns its new visibility state.
    /// </summary>
    public bool ToggleZone(MacDockZone zone)
    {
        bool next = !IsZoneVisible(zone);
        SetZoneVisibility(zone, next);
        return next;
    }

    /// <summary>
    /// Explicitly shows or hides the specified <paramref name="zone"/>.
    /// </summary>
    public void SetZoneVisibility(MacDockZone zone, bool visible)
    {
        if (IsZoneVisible(zone) == visible)
            return;

        SetZoneVisibleFlag(zone, visible);
        if (!visible && MatchesSplitterZone(_draggingSplitter, zone))
        {
            _draggingSplitter = SplitterKind.None;
            Cursor = MacCursorType.Arrow;
        }

        SyncPaneVisibility();
        RelayoutIfArranged();
        InvalidateMeasure();
        InvalidateVisual();
        ZoneVisibilityChanged?.Invoke(zone, visible);
    }

    /// <summary>
    /// Sets the preferred width (Left/Right) or height (Bottom) of <paramref name="zone"/>, clamped to <see cref="MinPaneSize"/>.
    /// </summary>
    public void SetZoneSize(MacDockZone zone, float size)
    {
        if (zone == MacDockZone.Center)
            return;

        float clamped = Math.Max(_minPaneSize, size);
        bool changed = false;

        switch (zone)
        {
            case MacDockZone.Left:
                if (!MathHelper.Approximately(_leftWidth, clamped))
                {
                    _leftWidth = clamped;
                    changed = true;
                }
                break;

            case MacDockZone.Right:
                if (!MathHelper.Approximately(_rightWidth, clamped))
                {
                    _rightWidth = clamped;
                    changed = true;
                }
                break;

            case MacDockZone.Bottom:
                if (!MathHelper.Approximately(_bottomHeight, clamped))
                {
                    _bottomHeight = clamped;
                    changed = true;
                }
                break;
        }

        if (!changed)
            return;

        RelayoutIfArranged();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Gets the current visibility flag of <paramref name="zone"/>.
    /// </summary>
    public bool IsZoneVisible(MacDockZone zone) =>
        zone switch
        {
            MacDockZone.Center => _centerZoneVisible,
            MacDockZone.Left => _leftZoneVisible,
            MacDockZone.Right => _rightZoneVisible,
            MacDockZone.Bottom => _bottomZoneVisible,
            _ => false
        };

    /// <summary>
    /// Gets the preferred size (width for Left/Right, height for Bottom) of <paramref name="zone"/>.
    /// </summary>
    public float GetZoneSize(MacDockZone zone) =>
        zone switch
        {
            MacDockZone.Left => _leftWidth,
            MacDockZone.Right => _rightWidth,
            MacDockZone.Bottom => _bottomHeight,
            _ => 0f
        };

    private void SetZoneVisibleFlag(MacDockZone zone, bool visible)
    {
        switch (zone)
        {
            case MacDockZone.Center:
                _centerZoneVisible = visible;
                break;
            case MacDockZone.Left:
                _leftZoneVisible = visible;
                break;
            case MacDockZone.Right:
                _rightZoneVisible = visible;
                break;
            case MacDockZone.Bottom:
                _bottomZoneVisible = visible;
                break;
        }
    }

    private List<MacDockPane> GetZoneList(MacDockZone zone) =>
        zone switch
        {
            MacDockZone.Left => _leftPanes,
            MacDockZone.Right => _rightPanes,
            MacDockZone.Bottom => _bottomPanes,
            _ => _centerPanes
        };

    private void RemoveFromZoneList(MacDockPane pane)
    {
        _centerPanes.Remove(pane);
        _leftPanes.Remove(pane);
        _rightPanes.Remove(pane);
        _bottomPanes.Remove(pane);
    }

    private string? GetActivePaneId(MacDockZone zone) =>
        zone switch
        {
            MacDockZone.Left => _activeLeftPaneId,
            MacDockZone.Right => _activeRightPaneId,
            MacDockZone.Bottom => _activeBottomPaneId,
            _ => _activeCenterPaneId
        };

    private void SetActivePaneId(MacDockZone zone, string? id)
    {
        switch (zone)
        {
            case MacDockZone.Left:
                _activeLeftPaneId = id;
                break;
            case MacDockZone.Right:
                _activeRightPaneId = id;
                break;
            case MacDockZone.Bottom:
                _activeBottomPaneId = id;
                break;
            default:
                _activeCenterPaneId = id;
                break;
        }
    }

    private MacDockPane? FindPaneById(string id)
    {
        for (int i = 0; i < _panes.Count; i++)
        {
            if (string.Equals(_panes[i].Id, id, StringComparison.Ordinal))
                return _panes[i];
        }

        return null;
    }

    private MacDockPane? FindActivePaneInZone(MacDockZone zone)
    {
        List<MacDockPane> list = GetZoneList(zone);
        if (list.Count == 0)
            return null;

        string? activeId = GetActivePaneId(zone);
        if (!string.IsNullOrEmpty(activeId))
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].IsVisible && string.Equals(list[i].Id, activeId, StringComparison.Ordinal))
                    return list[i];
            }
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].IsVisible)
                return list[i];
        }

        return null;
    }

    private static MacDockPane? PickFallbackActivePane(List<MacDockPane> zoneList, int closedIndex)
    {
        if (zoneList.Count == 0)
            return null;

        int preferred = MathHelper.Clamp(closedIndex, 0, zoneList.Count - 1);
        for (int i = preferred; i < zoneList.Count; i++)
        {
            if (zoneList[i].IsVisible)
                return zoneList[i];
        }

        for (int i = preferred - 1; i >= 0; i--)
        {
            if (zoneList[i].IsVisible)
                return zoneList[i];
        }

        return null;
    }

    private bool HasVisiblePane(MacDockZone zone)
    {
        List<MacDockPane> list = GetZoneList(zone);
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].IsVisible)
                return true;
        }

        return false;
    }

    private void SyncPaneVisibility()
    {
        SyncZoneActiveAndVisibility(MacDockZone.Left);
        SyncZoneActiveAndVisibility(MacDockZone.Right);
        SyncZoneActiveAndVisibility(MacDockZone.Bottom);
        SyncZoneActiveAndVisibility(MacDockZone.Center);
    }

    private void SyncZoneActiveAndVisibility(MacDockZone zone)
    {
        List<MacDockPane> list = GetZoneList(zone);
        bool zoneOn = IsZoneVisible(zone);
        MacDockPane? active = FindActivePaneInZone(zone);
        SetActivePaneId(zone, active?.Id);

        for (int i = 0; i < list.Count; i++)
        {
            MacDockPane p = list[i];
            bool showContent = zoneOn && p.IsVisible && ReferenceEquals(p, active);
            if (p.Content != null)
            {
                p.Content.IsVisible = showContent;
            }
        }
    }

    private void RelayoutIfArranged()
    {
        if (!Bounds.IsEmpty)
        {
            Measure(Bounds.Size);
            ArrangeOverride(Bounds);
        }
    }

    private void ComputeLayout(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        _tabHits.Clear();

        _hasLeftRendered = _leftZoneVisible && HasVisiblePane(MacDockZone.Left);
        _hasRightRendered = _rightZoneVisible && HasVisiblePane(MacDockZone.Right);
        _hasBottomRendered = _bottomZoneVisible && HasVisiblePane(MacDockZone.Bottom);
        _hasCenterRendered = _centerZoneVisible;

        _leftPaneRect = MacRect.Empty;
        _leftHeaderRect = MacRect.Empty;
        _leftContentRect = MacRect.Empty;
        _rightPaneRect = MacRect.Empty;
        _rightHeaderRect = MacRect.Empty;
        _rightContentRect = MacRect.Empty;
        _bottomPaneRect = MacRect.Empty;
        _bottomHeaderRect = MacRect.Empty;
        _bottomContentRect = MacRect.Empty;
        _centerPaneRect = MacRect.Empty;
        _centerHeaderRect = MacRect.Empty;
        _centerContentRect = MacRect.Empty;
        _leftSplitterHitRect = MacRect.Empty;
        _rightSplitterHitRect = MacRect.Empty;
        _bottomSplitterHitRect = MacRect.Empty;

        if (inner.IsEmpty)
            return;

        float totalW = inner.Width;
        float totalH = inner.Height;

        float minCenterW = _hasCenterRendered ? Math.Min(_minPaneSize, totalW * 0.45f) : 0f;
        float divCountH = (_hasLeftRendered ? 1f : 0f) + (_hasRightRendered ? 1f : 0f);
        float availSideBudget = Math.Max(0f, totalW - minCenterW - divCountH * DividerThickness);

        float leftW = _hasLeftRendered ? Math.Max(_minPaneSize, _leftWidth) : 0f;
        float rightW = _hasRightRendered ? Math.Max(_minPaneSize, _rightWidth) : 0f;

        if (leftW + rightW > availSideBudget && (leftW + rightW) > 0.01f)
        {
            if (_hasLeftRendered && _hasRightRendered)
            {
                float scale = availSideBudget / (leftW + rightW);
                leftW *= scale;
                rightW *= scale;
            }
            else if (_hasLeftRendered)
            {
                leftW = availSideBudget;
            }
            else if (_hasRightRendered)
            {
                rightW = availSideBudget;
            }
        }

        float middleX = inner.X;
        if (_hasLeftRendered)
        {
            _leftPaneRect = new MacRect(inner.X, inner.Y, leftW, totalH);
            float headerH = Math.Min(SideHeaderHeight, totalH);
            _leftHeaderRect = new MacRect(_leftPaneRect.X, _leftPaneRect.Y, _leftPaneRect.Width, headerH);
            _leftContentRect = new MacRect(
                _leftPaneRect.X,
                _leftHeaderRect.Bottom + DividerThickness,
                _leftPaneRect.Width,
                Math.Max(0f, _leftPaneRect.Bottom - (_leftHeaderRect.Bottom + DividerThickness)));

            _leftSplitterX = _leftPaneRect.Right;
            _leftSplitterHitRect = new MacRect(
                _leftSplitterX - SplitterHitThickness * 0.5f,
                inner.Y,
                SplitterHitThickness,
                totalH);

            middleX = _leftPaneRect.Right + DividerThickness;
            BuildZoneTabHits(MacDockZone.Left, _leftHeaderRect);
        }

        float middleRight = inner.Right;
        if (_hasRightRendered)
        {
            float rightX = Math.Max(middleX, inner.Right - rightW);
            float clampedRightW = Math.Max(0f, inner.Right - rightX);
            _rightPaneRect = new MacRect(rightX, inner.Y, clampedRightW, totalH);
            float headerH = Math.Min(SideHeaderHeight, totalH);
            _rightHeaderRect = new MacRect(_rightPaneRect.X, _rightPaneRect.Y, _rightPaneRect.Width, headerH);
            _rightContentRect = new MacRect(
                _rightPaneRect.X,
                _rightHeaderRect.Bottom + DividerThickness,
                _rightPaneRect.Width,
                Math.Max(0f, _rightPaneRect.Bottom - (_rightHeaderRect.Bottom + DividerThickness)));

            _rightSplitterX = _rightPaneRect.Left - DividerThickness;
            _rightSplitterHitRect = new MacRect(
                _rightPaneRect.Left - SplitterHitThickness * 0.5f,
                inner.Y,
                SplitterHitThickness,
                totalH);

            middleRight = Math.Max(middleX, _rightPaneRect.Left - DividerThickness);
            BuildZoneTabHits(MacDockZone.Right, _rightHeaderRect);
        }

        float middleW = Math.Max(0f, middleRight - middleX);
        if (middleW <= 0.5f)
            return;

        float bottomH = 0f;
        if (_hasBottomRendered)
        {
            float minCenterH = _hasCenterRendered ? Math.Min(_minPaneSize, totalH * 0.45f) : 0f;
            float maxBottomH = _hasCenterRendered
                ? Math.Max(0f, totalH - minCenterH - DividerThickness)
                : totalH;
            bottomH = MathHelper.Clamp(_bottomHeight, Math.Min(_minPaneSize, maxBottomH), maxBottomH);

            float bottomY = inner.Bottom - bottomH;
            _bottomPaneRect = new MacRect(middleX, bottomY, middleW, bottomH);
            float headerH = Math.Min(BottomHeaderHeight, bottomH);
            _bottomHeaderRect = new MacRect(_bottomPaneRect.X, _bottomPaneRect.Y, _bottomPaneRect.Width, headerH);
            _bottomContentRect = new MacRect(
                _bottomPaneRect.X,
                _bottomHeaderRect.Bottom + DividerThickness,
                _bottomPaneRect.Width,
                Math.Max(0f, _bottomPaneRect.Bottom - (_bottomHeaderRect.Bottom + DividerThickness)));

            if (_hasCenterRendered)
            {
                _bottomSplitterY = _bottomPaneRect.Top - DividerThickness;
                _bottomSplitterHitRect = new MacRect(
                    middleX,
                    _bottomPaneRect.Top - SplitterHitThickness * 0.5f,
                    middleW,
                    SplitterHitThickness);
            }

            BuildZoneTabHits(MacDockZone.Bottom, _bottomHeaderRect);
        }

        if (_hasCenterRendered)
        {
            float centerH = _hasBottomRendered
                ? Math.Max(0f, totalH - bottomH - DividerThickness)
                : totalH;
            _centerPaneRect = new MacRect(middleX, inner.Y, middleW, centerH);
            float tabH = Math.Min(CenterTabBarHeight, centerH);
            _centerHeaderRect = new MacRect(_centerPaneRect.X, _centerPaneRect.Y, _centerPaneRect.Width, tabH);
            _centerContentRect = new MacRect(
                _centerPaneRect.X,
                _centerHeaderRect.Bottom + DividerThickness,
                _centerPaneRect.Width,
                Math.Max(0f, _centerPaneRect.Bottom - (_centerHeaderRect.Bottom + DividerThickness)));

            BuildZoneTabHits(MacDockZone.Center, _centerHeaderRect);
        }
    }

    private void BuildZoneTabHits(MacDockZone zone, MacRect headerRect)
    {
        if (headerRect.IsEmpty)
            return;

        List<MacDockPane> list = GetZoneList(zone);
        var visible = new List<MacDockPane>();
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].IsVisible)
                visible.Add(list[i]);
        }

        if (visible.Count == 0)
            return;

        MacDockPane? active = FindActivePaneInZone(zone);

        if (zone == MacDockZone.Center)
        {
            float availW = Math.Max(0f, headerRect.Width - 8f);
            float perTabW = MathHelper.Clamp(availW / visible.Count, MinTabWidth, MaxTabWidth);
            if (perTabW * visible.Count > availW && visible.Count > 0)
            {
                perTabW = availW / visible.Count;
            }

            float x = headerRect.X + 4f;
            float tabY = headerRect.Y + 4f;
            float tabH = Math.Max(0f, headerRect.Height - 4f);

            for (int i = 0; i < visible.Count; i++)
            {
                MacDockPane pane = visible[i];
                bool isActive = ReferenceEquals(pane, active);
                MacRect tabRect = new(x, tabY, Math.Max(0f, perTabW - 2f), tabH);
                MacRect closeRect = pane.CanClose && tabRect.Width >= 44f
                    ? new MacRect(
                        tabRect.Right - TabClosePillSize - 6f,
                        tabRect.Y + (tabRect.Height - TabClosePillSize) * 0.5f,
                        TabClosePillSize,
                        TabClosePillSize)
                    : MacRect.Empty;

                _tabHits.Add(new TabHeaderHit(pane, zone, tabRect, closeRect, isActive));
                x += perTabW;
            }
        }
        else if (zone == MacDockZone.Bottom)
        {
            float x = headerRect.X + 8f;
            float tabY = headerRect.Y + 4f;
            float tabH = Math.Max(0f, headerRect.Height - 8f);
            MacTextStyle measureStyle = EffectiveTheme.Typography.Body with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.Medium
            };

            for (int i = 0; i < visible.Count; i++)
            {
                MacDockPane pane = visible[i];
                bool isActive = ReferenceEquals(pane, active);
                float textW = MacTextMetrics.MeasureSingleLineWidth(pane.Title, measureStyle);
                float iconW = pane.Icon != MacIconGlyph.None ? 18f : 0f;
                float closeW = pane.CanClose ? 18f : 0f;
                float tabW = MathHelper.Clamp(textW + iconW + closeW + 20f, 68f, 180f);
                if (x + tabW > headerRect.Right - 6f)
                    tabW = Math.Max(40f, headerRect.Right - 6f - x);
                if (tabW <= 12f)
                    break;

                MacRect tabRect = new(x, tabY, tabW, tabH);
                MacRect closeRect = pane.CanClose && tabRect.Width >= 56f
                    ? new MacRect(
                        tabRect.Right - TabClosePillSize - 4f,
                        tabRect.Y + (tabRect.Height - TabClosePillSize) * 0.5f,
                        TabClosePillSize,
                        TabClosePillSize)
                    : MacRect.Empty;

                _tabHits.Add(new TabHeaderHit(pane, zone, tabRect, closeRect, isActive));
                x += tabW + 4f;
            }
        }
        else
        {
            // Left Navigator / Right Inspector compact header tabs
            float availW = Math.Max(0f, headerRect.Width - 12f);
            float perTabW = visible.Count > 0 ? availW / visible.Count : availW;
            float x = headerRect.X + 6f;
            float tabY = headerRect.Y + 4f;
            float tabH = Math.Max(0f, headerRect.Height - 8f);

            for (int i = 0; i < visible.Count; i++)
            {
                MacDockPane pane = visible[i];
                bool isActive = ReferenceEquals(pane, active);
                MacRect tabRect = new(x, tabY, Math.Max(0f, perTabW - (visible.Count > 1 ? 2f : 0f)), tabH);
                MacRect closeRect = pane.CanClose && tabRect.Width >= 72f
                    ? new MacRect(
                        tabRect.Right - TabClosePillSize - 4f,
                        tabRect.Y + (tabRect.Height - TabClosePillSize) * 0.5f,
                        TabClosePillSize,
                        TabClosePillSize)
                    : MacRect.Empty;

                _tabHits.Add(new TabHeaderHit(pane, zone, tabRect, closeRect, isActive));
                x += perTabW;
            }
        }
    }

    private SplitterKind HitTestSplitter(MacPoint point)
    {
        if (_hasLeftRendered && !_leftSplitterHitRect.IsEmpty && _leftSplitterHitRect.Contains(point))
            return SplitterKind.Left;

        if (_hasRightRendered && !_rightSplitterHitRect.IsEmpty && _rightSplitterHitRect.Contains(point))
            return SplitterKind.Right;

        if (_hasBottomRendered && _hasCenterRendered && !_bottomSplitterHitRect.IsEmpty && _bottomSplitterHitRect.Contains(point))
            return SplitterKind.Bottom;

        return SplitterKind.None;
    }

    private bool TryHitTestTab(MacPoint point, out TabHeaderHit hit, out bool onClosePill)
    {
        for (int i = 0; i < _tabHits.Count; i++)
        {
            TabHeaderHit candidate = _tabHits[i];
            if (!candidate.TabRect.Contains(point))
                continue;

            hit = candidate;
            onClosePill = candidate.Pane.CanClose &&
                          !candidate.CloseRect.IsEmpty &&
                          candidate.CloseRect.Inflate(2f, 2f).Contains(point);
            return true;
        }

        hit = default;
        onClosePill = false;
        return false;
    }

    private static MacCursorType GetCursorForSplitter(SplitterKind splitter) =>
        splitter switch
        {
            SplitterKind.Left => MacCursorType.ResizeHorizontal,
            SplitterKind.Right => MacCursorType.ResizeHorizontal,
            SplitterKind.Bottom => MacCursorType.ResizeVertical,
            _ => MacCursorType.Arrow
        };

    private static bool MatchesSplitterZone(SplitterKind splitter, MacDockZone zone) =>
        (splitter == SplitterKind.Left && zone == MacDockZone.Left) ||
        (splitter == SplitterKind.Right && zone == MacDockZone.Right) ||
        (splitter == SplitterKind.Bottom && zone == MacDockZone.Bottom);

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        if (_draggingSplitter != SplitterKind.None)
        {
            Cursor = GetCursorForSplitter(_draggingSplitter);
            return this;
        }

        SplitterKind splitter = HitTestSplitter(localPoint);
        if (splitter != SplitterKind.None)
        {
            Cursor = GetCursorForSplitter(splitter);
            return this;
        }

        if (TryHitTestTab(localPoint, out _, out _))
        {
            Cursor = MacCursorType.Hand;
            return this;
        }

        if ((_hasLeftRendered && _leftHeaderRect.Contains(localPoint)) ||
            (_hasRightRendered && _rightHeaderRect.Contains(localPoint)) ||
            (_hasBottomRendered && _bottomHeaderRect.Contains(localPoint)) ||
            (_hasCenterRendered && _centerHeaderRect.Contains(localPoint)))
        {
            Cursor = MacCursorType.Arrow;
            return this;
        }

        // Hit-test visible active pane content clipped to its own pane rect
        MacElement? contentHit = HitTestZoneContent(MacDockZone.Center, _centerContentRect, _hasCenterRendered, localPoint)
                                 ?? HitTestZoneContent(MacDockZone.Left, _leftContentRect, _hasLeftRendered, localPoint)
                                 ?? HitTestZoneContent(MacDockZone.Right, _rightContentRect, _hasRightRendered, localPoint)
                                 ?? HitTestZoneContent(MacDockZone.Bottom, _bottomContentRect, _hasBottomRendered, localPoint);

        if (contentHit != null)
            return contentHit;

        Cursor = MacCursorType.Arrow;
        return this;
    }

    private MacElement? HitTestZoneContent(MacDockZone zone, MacRect contentRect, bool zoneRendered, MacPoint point)
    {
        if (!zoneRendered || contentRect.IsEmpty || !contentRect.Contains(point))
            return null;

        MacDockPane? active = FindActivePaneInZone(zone);
        if (active?.Content == null || !active.Content.IsVisible)
            return null;

        return active.Content.HitTest(point);
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (_draggingSplitter != SplitterKind.None)
        {
            HandleSplitterDrag(e.Position);
            Cursor = GetCursorForSplitter(_draggingSplitter);
            e.Handled = true;
            return;
        }

        SplitterKind splitter = HitTestSplitter(e.Position);
        if (splitter != SplitterKind.None)
        {
            Cursor = GetCursorForSplitter(splitter);
            bool dirty = _hoveredSplitter != splitter || _hoveredTabPaneId != null || _hoveredClosePaneId != null;
            _hoveredSplitter = splitter;
            _hoveredTabPaneId = null;
            _hoveredClosePaneId = null;
            if (dirty)
                InvalidateVisual();
            return;
        }

        bool changed = false;
        if (_hoveredSplitter != SplitterKind.None)
        {
            _hoveredSplitter = SplitterKind.None;
            changed = true;
        }

        if (TryHitTestTab(e.Position, out TabHeaderHit hit, out bool onClose))
        {
            Cursor = MacCursorType.Hand;
            string? nextTab = hit.Pane.Id;
            string? nextClose = onClose ? hit.Pane.Id : null;
            if (!string.Equals(_hoveredTabPaneId, nextTab, StringComparison.Ordinal) ||
                !string.Equals(_hoveredClosePaneId, nextClose, StringComparison.Ordinal))
            {
                _hoveredTabPaneId = nextTab;
                _hoveredClosePaneId = nextClose;
                changed = true;
            }
        }
        else
        {
            Cursor = MacCursorType.Arrow;
            if (_hoveredTabPaneId != null || _hoveredClosePaneId != null)
            {
                _hoveredTabPaneId = null;
                _hoveredClosePaneId = null;
                changed = true;
            }
        }

        if (changed)
            InvalidateVisual();
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        if (_draggingSplitter != SplitterKind.None)
            return;

        Cursor = MacCursorType.Arrow;
        if (_hoveredSplitter != SplitterKind.None || _hoveredTabPaneId != null || _hoveredClosePaneId != null)
        {
            _hoveredSplitter = SplitterKind.None;
            _hoveredTabPaneId = null;
            _hoveredClosePaneId = null;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        SplitterKind splitter = HitTestSplitter(e.Position);
        if (splitter != SplitterKind.None)
        {
            _draggingSplitter = splitter;
            _hoveredSplitter = splitter;
            _dragStartCoord = splitter == SplitterKind.Bottom ? e.Position.Y : e.Position.X;
            _dragStartSize = splitter switch
            {
                SplitterKind.Left => _leftPaneRect.Width > 0f ? _leftPaneRect.Width : _leftWidth,
                SplitterKind.Right => _rightPaneRect.Width > 0f ? _rightPaneRect.Width : _rightWidth,
                SplitterKind.Bottom => _bottomPaneRect.Height > 0f ? _bottomPaneRect.Height : _bottomHeight,
                _ => _minPaneSize
            };
            Cursor = GetCursorForSplitter(splitter);
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (TryHitTestTab(e.Position, out TabHeaderHit hit, out bool onClose))
        {
            if (onClose)
            {
                _pressedClosePaneId = hit.Pane.Id;
                _pressedTabPaneId = null;
            }
            else
            {
                _pressedTabPaneId = hit.Pane.Id;
                _pressedClosePaneId = null;
                ActivatePane(hit.Pane.Id);
            }

            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_draggingSplitter != SplitterKind.None)
        {
            _draggingSplitter = SplitterKind.None;
            _hoveredSplitter = HitTestSplitter(e.Position);
            Cursor = GetCursorForSplitter(_hoveredSplitter);
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (_pressedClosePaneId != null)
        {
            string targetId = _pressedClosePaneId;
            _pressedClosePaneId = null;
            if (TryHitTestTab(e.Position, out TabHeaderHit hit, out bool onClose) &&
                onClose &&
                string.Equals(hit.Pane.Id, targetId, StringComparison.Ordinal))
            {
                ClosePane(targetId);
            }

            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (_pressedTabPaneId != null)
        {
            _pressedTabPaneId = null;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _draggingSplitter != SplitterKind.None ||
                       _hoveredSplitter != SplitterKind.None ||
                       _pressedTabPaneId != null ||
                       _pressedClosePaneId != null ||
                       _hoveredTabPaneId != null ||
                       _hoveredClosePaneId != null;

        _draggingSplitter = SplitterKind.None;
        _hoveredSplitter = SplitterKind.None;
        _dragStartCoord = 0f;
        _dragStartSize = 0f;
        _pressedTabPaneId = null;
        _pressedClosePaneId = null;
        _hoveredTabPaneId = null;
        _hoveredClosePaneId = null;
        Cursor = MacCursorType.Arrow;

        if (changed)
            InvalidateVisual();
    }

    private void HandleSplitterDrag(MacPoint position)
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        switch (_draggingSplitter)
        {
            case SplitterKind.Left:
            {
                float delta = position.X - _dragStartCoord;
                float rightReserved = _hasRightRendered ? _rightPaneRect.Width + DividerThickness : 0f;
                float minCenter = _hasCenterRendered ? _minPaneSize : 0f;
                float maxLeft = Math.Max(_minPaneSize, inner.Width - rightReserved - minCenter - DividerThickness);
                float next = MathHelper.Clamp(_dragStartSize + delta, _minPaneSize, maxLeft);
                SetZoneSize(MacDockZone.Left, next);
                break;
            }

            case SplitterKind.Right:
            {
                float delta = _dragStartCoord - position.X;
                float leftReserved = _hasLeftRendered ? _leftPaneRect.Width + DividerThickness : 0f;
                float minCenter = _hasCenterRendered ? _minPaneSize : 0f;
                float maxRight = Math.Max(_minPaneSize, inner.Width - leftReserved - minCenter - DividerThickness);
                float next = MathHelper.Clamp(_dragStartSize + delta, _minPaneSize, maxRight);
                SetZoneSize(MacDockZone.Right, next);
                break;
            }

            case SplitterKind.Bottom:
            {
                float delta = _dragStartCoord - position.Y;
                float minCenterH = _hasCenterRendered ? _minPaneSize : 0f;
                float maxBottom = Math.Max(_minPaneSize, inner.Height - minCenterH - DividerThickness);
                float next = MathHelper.Clamp(_dragStartSize + delta, _minPaneSize, maxBottom);
                SetZoneSize(MacDockZone.Bottom, next);
                break;
            }
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        SyncPaneVisibility();
        MacSize inner = availableSize.Deflate(Padding);

        float width = float.IsInfinity(inner.Width) ? 980f : inner.Width;
        float height = float.IsInfinity(inner.Height) ? 640f : inner.Height;
        ComputeLayout(new MacRect(0f, 0f, width + Padding.Horizontal, height + Padding.Vertical));

        MeasureActiveZone(MacDockZone.Left, _leftContentRect, _hasLeftRendered);
        MeasureActiveZone(MacDockZone.Right, _rightContentRect, _hasRightRendered);
        MeasureActiveZone(MacDockZone.Bottom, _bottomContentRect, _hasBottomRendered);
        MeasureActiveZone(MacDockZone.Center, _centerContentRect, _hasCenterRendered);

        return new MacSize(width + Padding.Horizontal, height + Padding.Vertical);
    }

    private void MeasureActiveZone(MacDockZone zone, MacRect contentRect, bool zoneRendered)
    {
        if (!zoneRendered || contentRect.IsEmpty)
            return;

        MacDockPane? active = FindActivePaneInZone(zone);
        if (active?.Content != null && active.Content.IsVisible)
        {
            active.Content.Measure(contentRect.Size);
        }
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        SyncPaneVisibility();
        ComputeLayout(bounds);

        ArrangeActiveZone(MacDockZone.Left, _leftContentRect, _hasLeftRendered);
        ArrangeActiveZone(MacDockZone.Right, _rightContentRect, _hasRightRendered);
        ArrangeActiveZone(MacDockZone.Bottom, _bottomContentRect, _hasBottomRendered);
        ArrangeActiveZone(MacDockZone.Center, _centerContentRect, _hasCenterRendered);
    }

    private void ArrangeActiveZone(MacDockZone zone, MacRect contentRect, bool zoneRendered)
    {
        if (!zoneRendered || contentRect.IsEmpty)
            return;

        MacDockPane? active = FindActivePaneInZone(zone);
        if (active?.Content != null && active.Content.IsVisible)
        {
            active.Content.Arrange(contentRect);
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        if (_tabHits.Count == 0 && _panes.Count > 0)
        {
            ComputeLayout(Bounds);
        }

        // Workspace base canvas
        canvas.DrawRect(
            Bounds,
            new MacSolidBrush(ApplyElementOpacity(theme.UnderPageBackground)),
            stroke: ApplyElementOpacity(theme.BorderLow),
            strokeWidth: 1f);

        // Render Left Navigator chrome
        if (_hasLeftRendered && !_leftPaneRect.IsEmpty)
        {
            RenderSideZoneChrome(canvas, theme, _leftPaneRect, _leftHeaderRect, MacDockZone.Left);
        }

        // Render Right Inspector chrome
        if (_hasRightRendered && !_rightPaneRect.IsEmpty)
        {
            RenderSideZoneChrome(canvas, theme, _rightPaneRect, _rightHeaderRect, MacDockZone.Right);
        }

        // Render Center Editor chrome & Xcode-style tab strip
        if (_hasCenterRendered && !_centerPaneRect.IsEmpty)
        {
            RenderCenterZoneChrome(canvas, theme);
        }

        // Render Bottom Console / Diagnostics chrome
        if (_hasBottomRendered && !_bottomPaneRect.IsEmpty)
        {
            RenderBottomZoneChrome(canvas, theme);
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        RenderActiveZoneContent(canvas, MacDockZone.Left, _leftContentRect, _hasLeftRendered);
        RenderActiveZoneContent(canvas, MacDockZone.Right, _rightContentRect, _hasRightRendered);
        RenderActiveZoneContent(canvas, MacDockZone.Bottom, _bottomContentRect, _hasBottomRendered);
        RenderActiveZoneContent(canvas, MacDockZone.Center, _centerContentRect, _hasCenterRendered);

        // Draw crisp macOS hairline splitters above content so edges never bleed
        RenderSplitters(canvas, EffectiveTheme);
    }

    private void RenderActiveZoneContent(IMacCanvas canvas, MacDockZone zone, MacRect contentRect, bool zoneRendered)
    {
        if (!zoneRendered || contentRect.IsEmpty)
            return;

        MacDockPane? active = FindActivePaneInZone(zone);
        if (active?.Content == null || !active.Content.IsVisible)
            return;

        canvas.Save();
        try
        {
            canvas.ClipRect(contentRect);
            active.Content.Render(canvas);
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderSideZoneChrome(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect paneRect,
        MacRect headerRect,
        MacDockZone zone)
    {
        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(paneRect, MacCornerRadius.Zero, theme.SidebarGlass, squircle: false);
        }
        else
        {
            canvas.DrawRect(paneRect, new MacSolidBrush(ApplyElementOpacity(theme.SidebarBackground)));
        }

        // Subtle header tint & hairline separator
        MacColor headerBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.03)
            : MacColor.FromRgba(0, 0, 0, 0.025);
        canvas.DrawRect(headerRect, new MacSolidBrush(ApplyElementOpacity(headerBg)));

        canvas.DrawLine(
            new MacPoint(paneRect.Left, headerRect.Bottom + 0.5f),
            new MacPoint(paneRect.Right, headerRect.Bottom + 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        RenderZoneTabs(canvas, theme, zone);
    }

    private void RenderCenterZoneChrome(IMacCanvas canvas, MacTheme theme)
    {
        // Editor content backdrop
        MacColor editorBg = theme.IsDark
            ? MacColor.FromHex("#1E1E20")
            : MacColor.White;
        canvas.DrawRect(_centerPaneRect, new MacSolidBrush(ApplyElementOpacity(editorBg)));

        // Xcode-style recessed tab bar strip
        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(_centerHeaderRect, MacCornerRadius.Zero, theme.SidebarGlass, squircle: false);
        }
        else
        {
            MacColor stripBg = theme.IsDark
                ? MacColor.FromHex("#242426")
                : MacColor.FromHex("#EAEAEF");
            canvas.DrawRect(_centerHeaderRect, new MacSolidBrush(ApplyElementOpacity(stripBg)));
        }

        // Bottom hairline beneath tab bar
        canvas.DrawLine(
            new MacPoint(_centerPaneRect.Left, _centerHeaderRect.Bottom + 0.5f),
            new MacPoint(_centerPaneRect.Right, _centerHeaderRect.Bottom + 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        RenderZoneTabs(canvas, theme, MacDockZone.Center);

        // Empty document editor placeholder when no center tabs exist
        if (ActiveCenterPane == null && !_centerContentRect.IsEmpty)
        {
            MacTextStyle emptyStyle = theme.Typography.GetStyle(
                MacTypographyRole.Subheadline,
                ApplyElementOpacity(theme.TertiaryLabelColor),
                MacTextAlignment.Center) with
            {
                FontSize = 13f,
                Weight = MacFontWeight.Medium,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText("No Editor Open", _centerContentRect, emptyStyle);
        }
    }

    private void RenderBottomZoneChrome(IMacCanvas canvas, MacTheme theme)
    {
        MacColor consoleBg = theme.IsDark
            ? MacColor.FromHex("#19191B")
            : MacColor.FromHex("#F9F9FB");
        canvas.DrawRect(_bottomPaneRect, new MacSolidBrush(ApplyElementOpacity(consoleBg)));

        MacColor headerBg = theme.IsDark
            ? MacColor.FromHex("#222224")
            : MacColor.FromHex("#F0F0F4");
        canvas.DrawRect(_bottomHeaderRect, new MacSolidBrush(ApplyElementOpacity(headerBg)));

        canvas.DrawLine(
            new MacPoint(_bottomPaneRect.Left, _bottomHeaderRect.Bottom + 0.5f),
            new MacPoint(_bottomPaneRect.Right, _bottomHeaderRect.Bottom + 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        RenderZoneTabs(canvas, theme, MacDockZone.Bottom);
    }

    private void RenderZoneTabs(IMacCanvas canvas, MacTheme theme, MacDockZone zone)
    {
        for (int i = 0; i < _tabHits.Count; i++)
        {
            TabHeaderHit hit = _tabHits[i];
            if (hit.Zone != zone || hit.TabRect.IsEmpty)
                continue;

            bool isHovered = string.Equals(_hoveredTabPaneId, hit.Pane.Id, StringComparison.Ordinal);
            bool isCloseHovered = string.Equals(_hoveredClosePaneId, hit.Pane.Id, StringComparison.Ordinal);
            bool isClosePressed = string.Equals(_pressedClosePaneId, hit.Pane.Id, StringComparison.Ordinal);

            if (zone == MacDockZone.Center)
            {
                RenderCenterTab(canvas, theme, hit, isHovered, isCloseHovered, isClosePressed);
            }
            else
            {
                RenderUtilityTab(canvas, theme, hit, isHovered, isCloseHovered, isClosePressed);
            }
        }
    }

    private void RenderCenterTab(
        IMacCanvas canvas,
        MacTheme theme,
        TabHeaderHit hit,
        bool isHovered,
        bool isCloseHovered,
        bool isClosePressed)
    {
        MacRect rect = hit.TabRect;
        float topRadius = theme.IsLiquidGlass ? 8f : 6f;
        MacCornerRadius tabCorner = theme.IsLiquidGlass
            ? new MacCornerRadius(topRadius)
            : new MacCornerRadius(topRadius, topRadius, 0f, 0f);

        MacRect drawRect = theme.IsLiquidGlass
            ? new MacRect(rect.X, rect.Y + 1f, rect.Width, Math.Max(0f, rect.Height - 4f))
            : rect;

        if (hit.IsActive)
        {
            MacBoxShadow activeShadow = new(0f, 1f, 3f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.34 : 0.08));
            canvas.DrawShadow(drawRect, tabCorner, activeShadow, squircle: true);

            MacColor activeFill = theme.IsDark
                ? MacColor.FromHex("#2C2C2F")
                : MacColor.White;
            MacColor activeBorder = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.14)
                : theme.BorderLow;

            canvas.DrawRoundRect(
                drawRect,
                tabCorner,
                new MacSolidBrush(ApplyElementOpacity(activeFill)),
                stroke: ApplyElementOpacity(activeBorder),
                strokeWidth: 0.85f,
                squircle: true);

            // Top specular bevel highlight across the active document tab
            float rimInset = Math.Min(topRadius, drawRect.Width * 0.25f);
            MacColor specular = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.20)
                : MacColor.FromRgba(255, 255, 255, 0.90);
            canvas.DrawLine(
                new MacPoint(drawRect.Left + rimInset, drawRect.Top + 0.75f),
                new MacPoint(drawRect.Right - rimInset, drawRect.Top + 0.75f),
                ApplyElementOpacity(specular),
                0.9f,
                roundCap: true);

            // Crisp bottom active accent hairline
            float accentInset = Math.Min(10f, drawRect.Width * 0.18f);
            canvas.DrawLine(
                new MacPoint(drawRect.Left + accentInset, drawRect.Bottom - 1f),
                new MacPoint(drawRect.Right - accentInset, drawRect.Bottom - 1f),
                ApplyElementOpacity(theme.AccentColor),
                1.75f,
                roundCap: true);
        }
        else if (isHovered)
        {
            MacColor hoverBg = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.065)
                : MacColor.FromRgba(0, 0, 0, 0.045);
            canvas.DrawRoundRect(
                drawRect,
                tabCorner,
                new MacSolidBrush(ApplyElementOpacity(hoverBg)),
                squircle: true);
        }
        else
        {
            // Subtle vertical divider between inactive tabs
            canvas.DrawLine(
                new MacPoint(drawRect.Right + 0.5f, drawRect.Top + 6f),
                new MacPoint(drawRect.Right + 0.5f, drawRect.Bottom - 6f),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: false);
        }

        DrawTabContentAndClosePill(canvas, theme, hit, drawRect, isHovered, isCloseHovered, isClosePressed, fontSize: 12.2f);
    }

    private void RenderUtilityTab(
        IMacCanvas canvas,
        MacTheme theme,
        TabHeaderHit hit,
        bool isHovered,
        bool isCloseHovered,
        bool isClosePressed)
    {
        MacRect rect = hit.TabRect;
        MacCornerRadius corner = new(theme.IsLiquidGlass ? 7f : 5.5f);

        if (hit.IsActive)
        {
            MacColor fill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.10)
                : MacColor.FromRgba(0, 0, 0, 0.07);
            MacColor border = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.12)
                : theme.BorderLow;
            canvas.DrawRoundRect(
                rect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: 0.75f,
                squircle: true);
        }
        else if (isHovered)
        {
            MacColor hoverFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.055)
                : MacColor.FromRgba(0, 0, 0, 0.04);
            canvas.DrawRoundRect(
                rect,
                corner,
                new MacSolidBrush(ApplyElementOpacity(hoverFill)),
                squircle: true);
        }

        DrawTabContentAndClosePill(canvas, theme, hit, rect, isHovered, isCloseHovered, isClosePressed, fontSize: 11.5f);
    }

    private void DrawTabContentAndClosePill(
        IMacCanvas canvas,
        MacTheme theme,
        TabHeaderHit hit,
        MacRect rect,
        bool isHovered,
        bool isCloseHovered,
        bool isClosePressed,
        float fontSize)
    {
        float contentLeft = rect.X + 9f;
        bool showClose = hit.Pane.CanClose && !hit.CloseRect.IsEmpty && (isHovered || hit.IsActive);
        float contentRight = showClose ? hit.CloseRect.Left - 4f : rect.Right - 8f;

        if (hit.Pane.Icon != MacIconGlyph.None && contentLeft + 13f <= contentRight)
        {
            float iconSize = 13f;
            MacRect iconRect = new(
                contentLeft,
                rect.Y + (rect.Height - iconSize) * 0.5f,
                iconSize,
                iconSize);
            MacColor iconColor = hit.IsActive ? theme.AccentColor : theme.SecondaryLabelColor;
            MacGlyphPaths.DrawGlyph(canvas, hit.Pane.Icon, iconRect, ApplyElementOpacity(iconColor), 1.55f);
            contentLeft = iconRect.Right + 6f;
        }

        float textW = Math.Max(0f, contentRight - contentLeft);
        if (textW > 4f && !string.IsNullOrEmpty(hit.Pane.Title))
        {
            MacColor fg = hit.IsActive || isHovered ? theme.LabelColor : theme.SecondaryLabelColor;
            MacTextStyle style = theme.Typography.Body with
            {
                FontSize = fontSize,
                Weight = hit.IsActive ? MacFontWeight.SemiBold : MacFontWeight.Regular,
                Color = ApplyElementOpacity(fg),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(hit.Pane.Title, new MacRect(contentLeft, rect.Y, textW, rect.Height), style);
        }

        if (showClose)
        {
            MacRect closeRect = hit.CloseRect;
            if (isCloseHovered || isClosePressed)
            {
                MacColor pillBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, isClosePressed ? 0.24 : 0.15)
                    : MacColor.FromRgba(0, 0, 0, isClosePressed ? 0.16 : 0.09);
                canvas.DrawEllipse(closeRect, new MacSolidBrush(ApplyElementOpacity(pillBg)));
            }

            MacColor xColor = isCloseHovered || isClosePressed
                ? theme.LabelColor
                : theme.SecondaryLabelColor;
            float cx = closeRect.CenterX;
            float cy = closeRect.CenterY;
            float d = 3.1f;
            canvas.DrawLine(new MacPoint(cx - d, cy - d), new MacPoint(cx + d, cy + d), ApplyElementOpacity(xColor), 1.35f, roundCap: true);
            canvas.DrawLine(new MacPoint(cx + d, cy - d), new MacPoint(cx - d, cy + d), ApplyElementOpacity(xColor), 1.35f, roundCap: true);
        }
    }

    private void RenderSplitters(IMacCanvas canvas, MacTheme theme)
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        if (_hasLeftRendered && !_leftPaneRect.IsEmpty)
        {
            DrawVerticalSplitter(canvas, theme, _leftSplitterX + 0.5f, inner.Top, inner.Bottom, SplitterKind.Left);
        }

        if (_hasRightRendered && !_rightPaneRect.IsEmpty)
        {
            DrawVerticalSplitter(canvas, theme, _rightSplitterX + 0.5f, inner.Top, inner.Bottom, SplitterKind.Right);
        }

        if (_hasBottomRendered && _hasCenterRendered && !_bottomPaneRect.IsEmpty)
        {
            DrawHorizontalSplitter(canvas, theme, _bottomPaneRect.Left, _bottomPaneRect.Right, _bottomSplitterY + 0.5f);
        }
    }

    private void DrawVerticalSplitter(
        IMacCanvas canvas,
        MacTheme theme,
        float x,
        float topY,
        float bottomY,
        SplitterKind kind)
    {
        bool dragging = _draggingSplitter == kind;
        bool hovered = _hoveredSplitter == kind;

        MacColor lineColor = dragging
            ? theme.AccentColor.WithOpacity(0.80)
            : hovered
                ? theme.BorderHigh
                : theme.SeparatorColor;

        float thickness = dragging ? 2f : 1f;
        canvas.DrawLine(
            new MacPoint(x, topY),
            new MacPoint(x, bottomY),
            ApplyElementOpacity(lineColor),
            thickness,
            roundCap: false);

        // Subtle tactile pill indicator on hover/drag
        if (hovered || dragging)
        {
            float pillH = Math.Min(28f, (bottomY - topY) * 0.25f);
            float midY = (topY + bottomY) * 0.5f;
            MacRect gripRect = new(x - 1.5f, midY - pillH * 0.5f, 3f, pillH);
            MacColor gripColor = dragging ? theme.AccentColor : theme.SecondaryLabelColor.WithOpacity(0.60);
            canvas.DrawRoundRect(gripRect, new MacCornerRadius(1.5f), new MacSolidBrush(ApplyElementOpacity(gripColor)), squircle: false);
        }
    }

    private void DrawHorizontalSplitter(
        IMacCanvas canvas,
        MacTheme theme,
        float leftX,
        float rightX,
        float y)
    {
        bool dragging = _draggingSplitter == SplitterKind.Bottom;
        bool hovered = _hoveredSplitter == SplitterKind.Bottom;

        MacColor lineColor = dragging
            ? theme.AccentColor.WithOpacity(0.80)
            : hovered
                ? theme.BorderHigh
                : theme.SeparatorColor;

        float thickness = dragging ? 2f : 1f;
        canvas.DrawLine(
            new MacPoint(leftX, y),
            new MacPoint(rightX, y),
            ApplyElementOpacity(lineColor),
            thickness,
            roundCap: false);

        if (hovered || dragging)
        {
            float pillW = Math.Min(32f, (rightX - leftX) * 0.20f);
            float midX = (leftX + rightX) * 0.5f;
            MacRect gripRect = new(midX - pillW * 0.5f, y - 1.5f, pillW, 3f);
            MacColor gripColor = dragging ? theme.AccentColor : theme.SecondaryLabelColor.WithOpacity(0.60);
            canvas.DrawRoundRect(gripRect, new MacCornerRadius(1.5f), new MacSolidBrush(ApplyElementOpacity(gripColor)), squircle: false);
        }
    }

    private enum SplitterKind
    {
        None = 0,
        Left = 1,
        Right = 2,
        Bottom = 3
    }

    private readonly record struct TabHeaderHit(
        MacDockPane Pane,
        MacDockZone Zone,
        MacRect TabRect,
        MacRect CloseRect,
        bool IsActive);
}
