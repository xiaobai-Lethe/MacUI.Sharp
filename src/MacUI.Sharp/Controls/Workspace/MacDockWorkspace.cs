using System.Globalization;
#if NET8_0_OR_GREATER
using System.IO;
using System.Text.Json;
#endif
using System.Text;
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

    /// <summary>
    /// Controls whether this pane can be dragged interactively to another <see cref="MacDockZone"/>
    /// when <see cref="MacDockWorkspace.AllowDragDocking"/> is enabled. Defaults to <see langword="true"/>.
    /// </summary>
    public bool CanDrag { get; set; } = true;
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
    private const float DragStartThreshold = 6f;
    private const float MaxRestoredPaneSize = 4096f;
    private const int LayoutJsonVersion = 1;
    private const int MaxLayoutJsonDepth = 32;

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

    // Interactive drag-docking state
    private bool _allowDragDocking = true;
    private MacDockPane? _pendingDragPane;
    private MacDockPane? _activeDragPane;
    private MacDockZone? _activeDropZone;
    private MacPoint _dragPressPoint;
    private MacPoint _dragPointerPos;
    private MacPoint _dragGrabOffset;

    public event Action<MacDockPane>? ActivePaneChanged;
    public event Action<MacDockPane>? PaneClosed;
    public event Action<MacDockZone, bool>? ZoneVisibilityChanged;

    /// <summary>
    /// Raised after a <see cref="MacDockPane"/> is docked into a <see cref="MacDockZone"/>
    /// via interactive drag-docking or <see cref="DockPane(MacDockPane, MacDockZone)"/>.
    /// </summary>
    public event Action<MacDockPane, MacDockZone>? PaneDocked;

    /// <summary>
    /// Raised whenever the workspace layout changes (pane docked, split size adjusted,
    /// zone visibility toggled, panes added/closed, active tab changed, or layout restored).
    /// </summary>
    public event Action? LayoutChanged;

    public MacDockWorkspace()
    {
        ClipToBounds = true;
        IsFocusable = true;
        ShowFocusRing = false;
        IsTabStop = false;
    }

    /// <summary>
    /// Controls whether users can drag pane headers and tab pills interactively between dock zones.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool AllowDragDocking
    {
        get => _allowDragDocking;
        set
        {
            if (_allowDragDocking == value)
                return;

            _allowDragDocking = value;
            if (!_allowDragDocking)
            {
                CancelDragDocking();
            }
        }
    }

    /// <summary>
    /// Gets the <see cref="MacDockPane"/> currently being dragged interactively across dock zones,
    /// or <see langword="null"/> when no drag-docking session is active.
    /// </summary>
    public MacDockPane? ActiveDragPane => _activeDragPane;

    /// <summary>
    /// Gets the target <see cref="MacDockZone"/> currently highlighted beneath the pointer during an
    /// active drag-docking gesture, or <see langword="null"/> when outside a valid drop region.
    /// </summary>
    public MacDockZone? ActiveDropZone => _activeDropZone;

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
                if (ReferenceEquals(_activeDragPane, existing) || ReferenceEquals(_pendingDragPane, existing))
                {
                    CancelDragDocking();
                }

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

        LayoutChanged?.Invoke();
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

        bool visibilityRestored = !pane.IsVisible;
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

        if (zoneChanged || activeChanged || visibilityRestored)
        {
            LayoutChanged?.Invoke();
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

        if (ReferenceEquals(_activeDragPane, pane) || ReferenceEquals(_pendingDragPane, pane))
        {
            CancelDragDocking();
        }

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

        LayoutChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Moves the specified registered <paramref name="pane"/> into <paramref name="targetZone"/>,
    /// expanding the target zone if collapsed, activating the moved pane inside the target zone,
    /// and raising <see cref="PaneDocked"/> and <see cref="LayoutChanged"/>.
    /// </summary>
    /// <param name="pane">Registered pane instance to dock.</param>
    /// <param name="targetZone">Destination dock zone.</param>
    /// <returns><see langword="true"/> when the pane was docked or revealed; otherwise <see langword="false"/>.</returns>
    public bool DockPane(MacDockPane pane, MacDockZone targetZone)
    {
        if (pane == null || !_panes.Contains(pane))
            return false;

        if (ReferenceEquals(_activeDragPane, pane) || ReferenceEquals(_pendingDragPane, pane))
        {
            ClearDragDockingState();
        }

        MacDockZone sourceZone = pane.Zone;
        bool zoneWasVisible = IsZoneVisible(targetZone);
        bool paneWasVisible = pane.IsVisible;
        bool alreadyActiveInTarget = sourceZone == targetZone &&
                                     zoneWasVisible &&
                                     paneWasVisible &&
                                     ReferenceEquals(FindActivePaneInZone(targetZone), pane);
        if (alreadyActiveInTarget)
            return false;

        bool wasActiveInSource = false;
        MacDockPane? fallbackSourceActive = null;

        if (sourceZone != targetZone)
        {
            List<MacDockPane> sourceList = GetZoneList(sourceZone);
            int sourceIndex = sourceList.IndexOf(pane);
            wasActiveInSource = string.Equals(GetActivePaneId(sourceZone), pane.Id, StringComparison.Ordinal);

            sourceList.Remove(pane);
            if (wasActiveInSource)
            {
                fallbackSourceActive = PickFallbackActivePane(sourceList, sourceIndex);
                SetActivePaneId(sourceZone, fallbackSourceActive?.Id);
            }

            pane.Zone = targetZone;
            List<MacDockPane> targetList = GetZoneList(targetZone);
            if (!targetList.Contains(pane))
            {
                targetList.Add(pane);
            }
        }

        pane.IsVisible = true;

        bool zoneRevealed = false;
        if (!IsZoneVisible(targetZone))
        {
            SetZoneVisibleFlag(targetZone, true);
            zoneRevealed = true;
        }

        string? previousTargetActive = GetActivePaneId(targetZone);
        bool targetActiveChanged = !string.Equals(previousTargetActive, pane.Id, StringComparison.Ordinal);
        SetActivePaneId(targetZone, pane.Id);

        SyncPaneVisibility();
        RelayoutIfArranged();
        InvalidateMeasure();
        InvalidateVisual();

        if (zoneRevealed)
        {
            ZoneVisibilityChanged?.Invoke(targetZone, true);
        }

        if (wasActiveInSource && fallbackSourceActive != null)
        {
            ActivePaneChanged?.Invoke(fallbackSourceActive);
        }

        if (targetActiveChanged)
        {
            ActivePaneChanged?.Invoke(pane);
        }

        PaneDocked?.Invoke(pane, targetZone);
        LayoutChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Moves the registered pane with identifier <paramref name="id"/> into <paramref name="targetZone"/>.
    /// </summary>
    /// <param name="id">Identifier of the registered pane.</param>
    /// <param name="targetZone">Destination dock zone.</param>
    /// <returns><see langword="true"/> when the pane was found and docked; otherwise <see langword="false"/>.</returns>
    public bool DockPane(string id, MacDockZone targetZone)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        MacDockPane? pane = FindPaneById(id);
        return pane != null && DockPane(pane, targetZone);
    }

    /// <summary>
    /// Resolves which <see cref="MacDockZone"/> corresponds to <paramref name="point"/> during drag-docking
    /// by dividing the workspace into intuitive edge regions: Left 25%, Right 25%, Bottom 25% of the middle
    /// band, and Center 50%. Returns <see langword="null"/> when <paramref name="point"/> is outside the workspace.
    /// </summary>
    /// <param name="point">Pointer coordinates in workspace DIP space.</param>
    public MacDockZone? HitTestDockDropZone(MacPoint point)
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty || !inner.Contains(point))
            return null;

        float nx = (point.X - inner.X) / inner.Width;
        float ny = (point.Y - inner.Y) / inner.Height;

        if (nx < 0.25f)
            return MacDockZone.Left;

        if (nx > 0.75f)
            return MacDockZone.Right;

        if (ny > 0.75f)
            return MacDockZone.Bottom;

        return MacDockZone.Center;
    }

    /// <summary>
    /// Serializes the current workspace layout (split sizes, zone collapse states, active pane identifiers,
    /// and ordered pane zone assignments) to a NativeAOT-safe versioned JSON string.
    /// </summary>
    /// <returns>Versioned JSON representation of the workspace layout.</returns>
    public string SaveLayoutJson()
    {
        float leftWidth = SanitizeFiniteFloat(_leftWidth, _minPaneSize);
        float rightWidth = SanitizeFiniteFloat(_rightWidth, _minPaneSize);
        float bottomHeight = SanitizeFiniteFloat(_bottomHeight, _minPaneSize);

        bool isLeftCollapsed = !_leftZoneVisible;
        bool isRightCollapsed = !_rightZoneVisible;
        bool isBottomCollapsed = !_bottomZoneVisible;
        bool isCenterCollapsed = !_centerZoneVisible;

        string? activeCenterId = FindActivePaneInZone(MacDockZone.Center)?.Id;
        string? activeLeftId = FindActivePaneInZone(MacDockZone.Left)?.Id;
        string? activeRightId = FindActivePaneInZone(MacDockZone.Right)?.Id;
        string? activeBottomId = FindActivePaneInZone(MacDockZone.Bottom)?.Id;

#if NET8_0_OR_GREATER
        using var stream = new MemoryStream(512);
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", LayoutJsonVersion);
            writer.WriteNumber("leftWidth", leftWidth);
            writer.WriteNumber("rightWidth", rightWidth);
            writer.WriteNumber("bottomHeight", bottomHeight);
            writer.WriteBoolean("isLeftCollapsed", isLeftCollapsed);
            writer.WriteBoolean("isRightCollapsed", isRightCollapsed);
            writer.WriteBoolean("isBottomCollapsed", isBottomCollapsed);
            writer.WriteBoolean("isCenterCollapsed", isCenterCollapsed);

            writer.WriteStartObject("activePanelIds");
            WriteNullableStringProperty(writer, "Center", activeCenterId);
            WriteNullableStringProperty(writer, "Left", activeLeftId);
            WriteNullableStringProperty(writer, "Right", activeRightId);
            WriteNullableStringProperty(writer, "Bottom", activeBottomId);
            writer.WriteEndObject();

            writer.WriteStartArray("panels");
            WriteZonePanelsJson(writer, MacDockZone.Center, _centerPanes);
            WriteZonePanelsJson(writer, MacDockZone.Left, _leftPanes);
            WriteZonePanelsJson(writer, MacDockZone.Right, _rightPanes);
            WriteZonePanelsJson(writer, MacDockZone.Bottom, _bottomPanes);
            writer.WriteEndArray();

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
#else
        var sb = new StringBuilder(512);
        sb.Append('{');
        sb.Append("\"version\":").Append(LayoutJsonVersion);
        sb.Append(",\"leftWidth\":").Append(FormatJsonFloat(leftWidth));
        sb.Append(",\"rightWidth\":").Append(FormatJsonFloat(rightWidth));
        sb.Append(",\"bottomHeight\":").Append(FormatJsonFloat(bottomHeight));
        sb.Append(",\"isLeftCollapsed\":").Append(isLeftCollapsed ? "true" : "false");
        sb.Append(",\"isRightCollapsed\":").Append(isRightCollapsed ? "true" : "false");
        sb.Append(",\"isBottomCollapsed\":").Append(isBottomCollapsed ? "true" : "false");
        sb.Append(",\"isCenterCollapsed\":").Append(isCenterCollapsed ? "true" : "false");

        sb.Append(",\"activePanelIds\":{");
        AppendJsonStringProp(sb, "Center", activeCenterId, first: true);
        AppendJsonStringProp(sb, "Left", activeLeftId, first: false);
        AppendJsonStringProp(sb, "Right", activeRightId, first: false);
        AppendJsonStringProp(sb, "Bottom", activeBottomId, first: false);
        sb.Append('}');

        sb.Append(",\"panels\":[");
        bool firstPanel = true;
        AppendZonePanelsJson(sb, MacDockZone.Center, _centerPanes, ref firstPanel);
        AppendZonePanelsJson(sb, MacDockZone.Left, _leftPanes, ref firstPanel);
        AppendZonePanelsJson(sb, MacDockZone.Right, _rightPanes, ref firstPanel);
        AppendZonePanelsJson(sb, MacDockZone.Bottom, _bottomPanes, ref firstPanel);
        sb.Append("]}");

        return sb.ToString();
#endif
    }

    /// <summary>
    /// Restores workspace split sizes, collapsed zone flags, pane zone assignments, ordering, visibility,
    /// and active tabs from a JSON string previously produced by <see cref="SaveLayoutJson"/>.
    /// Returns <see langword="false"/> without throwing or mutating state when <paramref name="json"/> is
    /// null, whitespace, or malformed.
    /// </summary>
    /// <param name="json">JSON payload describing the workspace layout.</param>
    /// <returns><see langword="true"/> when the layout was parsed and applied; otherwise <see langword="false"/>.</returns>
    public bool RestoreLayoutJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return false;

        if (!TryParseLayoutSnapshot(json, out DockLayoutSnapshot snapshot) || !snapshot.HasAnyRecognizedField)
            return false;

        CancelDragDocking();
        _draggingSplitter = SplitterKind.None;
        _hoveredSplitter = SplitterKind.None;
        _hoveredTabPaneId = null;
        _hoveredClosePaneId = null;
        _pressedTabPaneId = null;
        _pressedClosePaneId = null;
        Cursor = MacCursorType.Arrow;

        bool prevLeftVis = _leftZoneVisible;
        bool prevRightVis = _rightZoneVisible;
        bool prevBottomVis = _bottomZoneVisible;
        bool prevCenterVis = _centerZoneVisible;

        string? prevActiveCenter = FindActivePaneInZone(MacDockZone.Center)?.Id;
        string? prevActiveLeft = FindActivePaneInZone(MacDockZone.Left)?.Id;
        string? prevActiveRight = FindActivePaneInZone(MacDockZone.Right)?.Id;
        string? prevActiveBottom = FindActivePaneInZone(MacDockZone.Bottom)?.Id;

        float maxSize = Math.Max(_minPaneSize, MaxRestoredPaneSize);
        if (snapshot.LeftWidth.HasValue)
            _leftWidth = MathHelper.Clamp(snapshot.LeftWidth.Value, _minPaneSize, maxSize);
        if (snapshot.RightWidth.HasValue)
            _rightWidth = MathHelper.Clamp(snapshot.RightWidth.Value, _minPaneSize, maxSize);
        if (snapshot.BottomHeight.HasValue)
            _bottomHeight = MathHelper.Clamp(snapshot.BottomHeight.Value, _minPaneSize, maxSize);

        if (snapshot.IsLeftCollapsed.HasValue)
            _leftZoneVisible = !snapshot.IsLeftCollapsed.Value;
        if (snapshot.IsRightCollapsed.HasValue)
            _rightZoneVisible = !snapshot.IsRightCollapsed.Value;
        if (snapshot.IsBottomCollapsed.HasValue)
            _bottomZoneVisible = !snapshot.IsBottomCollapsed.Value;
        if (snapshot.IsCenterCollapsed.HasValue)
            _centerZoneVisible = !snapshot.IsCenterCollapsed.Value;

        // Match registered panes in two passes: exact Id match first, then Title fallback.
        var matchedMeta = new Dictionary<MacDockPane, RestoredPaneMeta>();
        var savedIdToPane = new Dictionary<string, MacDockPane>(StringComparer.Ordinal);
        var entryMatched = new bool[snapshot.Panels.Count];

        // Pass 1: Match by exact Pane.Id
        for (int i = 0; i < snapshot.Panels.Count; i++)
        {
            DockPaneLayoutSnapshot entry = snapshot.Panels[i];
            if (string.IsNullOrEmpty(entry.Id))
                continue;

            MacDockPane? pane = FindPaneById(entry.Id!);
            if (pane != null && !matchedMeta.ContainsKey(pane))
            {
                matchedMeta[pane] = new RestoredPaneMeta(entry, i);
                savedIdToPane[entry.Id!] = pane;
                entryMatched[i] = true;
            }
        }

        // Pass 2: Fallback match by Pane.Title
        for (int i = 0; i < snapshot.Panels.Count; i++)
        {
            if (entryMatched[i])
                continue;

            DockPaneLayoutSnapshot entry = snapshot.Panels[i];
            string? candidateTitle = !string.IsNullOrEmpty(entry.Title) ? entry.Title : entry.Id;
            if (string.IsNullOrEmpty(candidateTitle))
                continue;

            MacDockPane? pane = FindUnmatchedPaneByTitle(candidateTitle!, matchedMeta);
            if (pane != null)
            {
                matchedMeta[pane] = new RestoredPaneMeta(entry, i);
                if (!string.IsNullOrEmpty(entry.Id) && !savedIdToPane.ContainsKey(entry.Id!))
                {
                    savedIdToPane[entry.Id!] = pane;
                }
                entryMatched[i] = true;
            }
        }

        // Preserve existing relative zone ordering for unmentioned panes.
        var fallbackOrder = new Dictionary<MacDockPane, int>();
        int nextFallback = 0;
        RecordZoneFallbackOrder(_centerPanes, fallbackOrder, ref nextFallback);
        RecordZoneFallbackOrder(_leftPanes, fallbackOrder, ref nextFallback);
        RecordZoneFallbackOrder(_rightPanes, fallbackOrder, ref nextFallback);
        RecordZoneFallbackOrder(_bottomPanes, fallbackOrder, ref nextFallback);
        for (int i = 0; i < _panes.Count; i++)
        {
            if (!fallbackOrder.ContainsKey(_panes[i]))
            {
                fallbackOrder[_panes[i]] = nextFallback++;
            }
        }

        // Apply zone & visibility updates and bucket into zone sort lists.
        var centerSort = new List<PaneSortEntry>();
        var leftSort = new List<PaneSortEntry>();
        var rightSort = new List<PaneSortEntry>();
        var bottomSort = new List<PaneSortEntry>();

        for (int i = 0; i < _panes.Count; i++)
        {
            MacDockPane pane = _panes[i];
            bool hasSavedOrder = false;
            int savedOrder = int.MaxValue;
            int seqIdx = int.MaxValue;

            if (matchedMeta.TryGetValue(pane, out RestoredPaneMeta meta))
            {
                if (meta.Entry.Zone.HasValue)
                    pane.Zone = meta.Entry.Zone.Value;
                if (meta.Entry.IsVisible.HasValue)
                    pane.IsVisible = meta.Entry.IsVisible.Value;

                hasSavedOrder = true;
                savedOrder = meta.Entry.Order ?? meta.SequenceIndex;
                seqIdx = meta.SequenceIndex;
            }

            int fb = fallbackOrder.TryGetValue(pane, out int fbIdx) ? fbIdx : i;
            var sortEntry = new PaneSortEntry(pane, hasSavedOrder, savedOrder, seqIdx, fb);
            switch (pane.Zone)
            {
                case MacDockZone.Left:
                    leftSort.Add(sortEntry);
                    break;
                case MacDockZone.Right:
                    rightSort.Add(sortEntry);
                    break;
                case MacDockZone.Bottom:
                    bottomSort.Add(sortEntry);
                    break;
                default:
                    centerSort.Add(sortEntry);
                    break;
            }
        }

        ApplySortedZoneList(_centerPanes, centerSort);
        ApplySortedZoneList(_leftPanes, leftSort);
        ApplySortedZoneList(_rightPanes, rightSort);
        ApplySortedZoneList(_bottomPanes, bottomSort);

        // Restore active pane selection per zone (matched by Id, remapped saved Id, or Title fallback).
        RestoreActivePaneForZone(MacDockZone.Center, snapshot.ActivePaneIds, savedIdToPane);
        RestoreActivePaneForZone(MacDockZone.Left, snapshot.ActivePaneIds, savedIdToPane);
        RestoreActivePaneForZone(MacDockZone.Right, snapshot.ActivePaneIds, savedIdToPane);
        RestoreActivePaneForZone(MacDockZone.Bottom, snapshot.ActivePaneIds, savedIdToPane);

        SyncPaneVisibility();
        RelayoutIfArranged();
        InvalidateMeasure();
        InvalidateVisual();

        if (_leftZoneVisible != prevLeftVis)
            ZoneVisibilityChanged?.Invoke(MacDockZone.Left, _leftZoneVisible);
        if (_rightZoneVisible != prevRightVis)
            ZoneVisibilityChanged?.Invoke(MacDockZone.Right, _rightZoneVisible);
        if (_bottomZoneVisible != prevBottomVis)
            ZoneVisibilityChanged?.Invoke(MacDockZone.Bottom, _bottomZoneVisible);
        if (_centerZoneVisible != prevCenterVis)
            ZoneVisibilityChanged?.Invoke(MacDockZone.Center, _centerZoneVisible);

        RaiseActivePaneChangedIfUpdated(MacDockZone.Center, prevActiveCenter);
        RaiseActivePaneChangedIfUpdated(MacDockZone.Left, prevActiveLeft);
        RaiseActivePaneChangedIfUpdated(MacDockZone.Right, prevActiveRight);
        RaiseActivePaneChangedIfUpdated(MacDockZone.Bottom, prevActiveBottom);

        LayoutChanged?.Invoke();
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
        LayoutChanged?.Invoke();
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
        LayoutChanged?.Invoke();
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

        if (_activeDragPane != null)
        {
            Cursor = _activeDropZone.HasValue ? MacCursorType.Grabbing : MacCursorType.NotAllowed;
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

        if (_activeDragPane != null)
        {
            if (!_allowDragDocking || !_activeDragPane.CanDrag || !_panes.Contains(_activeDragPane))
            {
                CancelDragDocking();
                e.Handled = true;
                return;
            }

            _dragPointerPos = e.Position;
            _activeDropZone = HitTestDockDropZone(e.Position);
            Cursor = _activeDropZone.HasValue ? MacCursorType.Grabbing : MacCursorType.NotAllowed;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (_pendingDragPane != null)
        {
            if (!_allowDragDocking || !_pendingDragPane.CanDrag || !_panes.Contains(_pendingDragPane))
            {
                CancelDragDocking();
                return;
            }

            _dragPointerPos = e.Position;
            float dx = e.Position.X - _dragPressPoint.X;
            float dy = e.Position.Y - _dragPressPoint.Y;
            if ((dx * dx) + (dy * dy) > DragStartThreshold * DragStartThreshold)
            {
                _activeDragPane = _pendingDragPane;
                _pendingDragPane = null;
                _activeDropZone = HitTestDockDropZone(e.Position);
                _hoveredTabPaneId = null;
                _hoveredClosePaneId = null;
                _pressedTabPaneId = null;
                Cursor = _activeDropZone.HasValue ? MacCursorType.Grabbing : MacCursorType.NotAllowed;
                e.Handled = true;
                InvalidateVisual();
                return;
            }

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
        if (_draggingSplitter != SplitterKind.None || _activeDragPane != null || _pendingDragPane != null)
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

        if (_tabHits.Count == 0 && _panes.Count > 0 && !Bounds.IsEmpty)
        {
            ComputeLayout(Bounds);
        }

        SplitterKind splitter = HitTestSplitter(e.Position);
        if (splitter != SplitterKind.None)
        {
            ClearDragDockingState();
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
            ClearDragDockingState();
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

                if (_allowDragDocking && hit.Pane.CanDrag && _panes.Contains(hit.Pane))
                {
                    _pendingDragPane = hit.Pane;
                    _dragPressPoint = e.Position;
                    _dragPointerPos = e.Position;
                    _dragGrabOffset = new MacPoint(
                        e.Position.X - hit.TabRect.X,
                        e.Position.Y - hit.TabRect.Y);
                }
            }

            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (_allowDragDocking && TryHitTestZoneHeaderDragPane(e.Position, out MacDockPane? headerPane, out MacRect headerRect) &&
            headerPane != null && headerPane.CanDrag)
        {
            ClearDragDockingState();
            _pressedTabPaneId = headerPane.Id;
            _pressedClosePaneId = null;
            _pendingDragPane = headerPane;
            _dragPressPoint = e.Position;
            _dragPointerPos = e.Position;
            _dragGrabOffset = new MacPoint(
                Math.Min(48f, Math.Max(14f, e.Position.X - headerRect.X)),
                e.Position.Y - headerRect.Y);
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

        if (_activeDragPane != null)
        {
            MacDockPane dragged = _activeDragPane;
            MacDockZone? dropZone = HitTestDockDropZone(e.Position);
            ClearDragDockingState();
            _pressedTabPaneId = null;
            _pressedClosePaneId = null;

            if (dropZone.HasValue)
            {
                DockPane(dragged, dropZone.Value);
            }

            SplitterKind nextSplitter = HitTestSplitter(e.Position);
            if (nextSplitter != SplitterKind.None)
                Cursor = GetCursorForSplitter(nextSplitter);
            else if (TryHitTestTab(e.Position, out _, out _))
                Cursor = MacCursorType.Hand;
            else
                Cursor = MacCursorType.Arrow;

            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (_pendingDragPane != null)
        {
            _pendingDragPane = null;
            _pressedTabPaneId = null;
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
                       _hoveredClosePaneId != null ||
                       _activeDragPane != null ||
                       _pendingDragPane != null ||
                       _activeDropZone.HasValue;

        _draggingSplitter = SplitterKind.None;
        _hoveredSplitter = SplitterKind.None;
        _dragStartCoord = 0f;
        _dragStartSize = 0f;
        _pressedTabPaneId = null;
        _pressedClosePaneId = null;
        _hoveredTabPaneId = null;
        _hoveredClosePaneId = null;
        ClearDragDockingState();
        Cursor = MacCursorType.Arrow;

        if (changed)
            InvalidateVisual();
    }

    public override void OnPreviewKeyDown(MacKeyEventArgs e)
    {
        if (e != null && !e.Handled && e.Key == MacKey.Escape && (_activeDragPane != null || _pendingDragPane != null))
        {
            CancelDragDocking();
            e.Handled = true;
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e != null && !e.Handled && e.Key == MacKey.Escape && (_activeDragPane != null || _pendingDragPane != null))
        {
            CancelDragDocking();
            e.Handled = true;
        }
    }

    protected override void OnVisibilityChanged(bool isVisible)
    {
        base.OnVisibilityChanged(isVisible);
        if (!isVisible)
        {
            _draggingSplitter = SplitterKind.None;
            CancelDragDocking();
        }
    }

    private void ClearDragDockingState()
    {
        _pendingDragPane = null;
        _activeDragPane = null;
        _activeDropZone = null;
        _dragPressPoint = MacPoint.Zero;
        _dragPointerPos = MacPoint.Zero;
        _dragGrabOffset = MacPoint.Zero;
    }

    private void CancelDragDocking()
    {
        bool hadDrag = _activeDragPane != null || _pendingDragPane != null || _activeDropZone.HasValue;
        ClearDragDockingState();
        _pressedTabPaneId = null;
        if (hadDrag)
        {
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    private bool TryHitTestZoneHeaderDragPane(MacPoint point, out MacDockPane? pane, out MacRect headerRect)
    {
        if (_hasLeftRendered && !_leftHeaderRect.IsEmpty && _leftHeaderRect.Contains(point))
        {
            pane = FindActivePaneInZone(MacDockZone.Left);
            headerRect = _leftHeaderRect;
            return pane != null;
        }

        if (_hasRightRendered && !_rightHeaderRect.IsEmpty && _rightHeaderRect.Contains(point))
        {
            pane = FindActivePaneInZone(MacDockZone.Right);
            headerRect = _rightHeaderRect;
            return pane != null;
        }

        if (_hasBottomRendered && !_bottomHeaderRect.IsEmpty && _bottomHeaderRect.Contains(point))
        {
            pane = FindActivePaneInZone(MacDockZone.Bottom);
            headerRect = _bottomHeaderRect;
            return pane != null;
        }

        pane = null;
        headerRect = MacRect.Empty;
        return false;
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

        MacTheme theme = EffectiveTheme;

        // Draw crisp macOS hairline splitters above content so edges never bleed
        RenderSplitters(canvas, theme);

        // Draw translucent macOS drop-zone highlight & floating ghost tab pill during active drag-docking
        if (_activeDragPane != null)
        {
            RenderDragDockOverlay(canvas, theme);
        }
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

            if (ReferenceEquals(hit.Pane, _activeDragPane))
            {
                MacColor liftedTint = theme.IsDark
                    ? MacColor.FromRgba(0, 0, 0, 0.30)
                    : MacColor.FromRgba(255, 255, 255, 0.45);
                canvas.DrawRoundRect(
                    hit.TabRect,
                    new MacCornerRadius(theme.IsLiquidGlass ? 7f : 5.5f),
                    new MacSolidBrush(ApplyElementOpacity(liftedTint)),
                    stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(0.45)),
                    strokeWidth: 1f,
                    squircle: true);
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

    private void RenderDragDockOverlay(IMacCanvas canvas, MacTheme theme)
    {
        MacDockPane? dragged = _activeDragPane;
        if (dragged == null || Bounds.IsEmpty)
            return;

        canvas.Save();
        try
        {
            canvas.ClipRect(Bounds);

            if (_activeDropZone.HasValue)
            {
                RenderDropZoneHighlight(canvas, theme, _activeDropZone.Value);
            }

            RenderGhostTabPill(canvas, theme, dragged);
        }
        finally
        {
            canvas.Restore();
        }
    }

    private MacRect GetDropZonePreviewRect(MacDockZone zone)
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return MacRect.Empty;

        switch (zone)
        {
            case MacDockZone.Left:
                if (_hasLeftRendered && !_leftPaneRect.IsEmpty)
                    return _leftPaneRect;
                float leftPreviewW = MathHelper.Clamp(
                    _leftWidth,
                    Math.Min(_minPaneSize, inner.Width * 0.25f),
                    Math.Max(Math.Min(_minPaneSize, inner.Width * 0.25f), inner.Width * 0.35f));
                return new MacRect(inner.X, inner.Y, leftPreviewW, inner.Height);

            case MacDockZone.Right:
                if (_hasRightRendered && !_rightPaneRect.IsEmpty)
                    return _rightPaneRect;
                float rightPreviewW = MathHelper.Clamp(
                    _rightWidth,
                    Math.Min(_minPaneSize, inner.Width * 0.25f),
                    Math.Max(Math.Min(_minPaneSize, inner.Width * 0.25f), inner.Width * 0.35f));
                return new MacRect(inner.Right - rightPreviewW, inner.Y, rightPreviewW, inner.Height);

            case MacDockZone.Bottom:
                if (_hasBottomRendered && !_bottomPaneRect.IsEmpty)
                    return _bottomPaneRect;
                float leftEdge = _hasLeftRendered && !_leftPaneRect.IsEmpty
                    ? _leftPaneRect.Right + DividerThickness
                    : inner.X;
                float rightEdge = _hasRightRendered && !_rightPaneRect.IsEmpty
                    ? _rightPaneRect.Left - DividerThickness
                    : inner.Right;
                float midW = Math.Max(0f, rightEdge - leftEdge);
                float bottomPreviewH = MathHelper.Clamp(
                    _bottomHeight,
                    Math.Min(_minPaneSize, inner.Height * 0.25f),
                    Math.Max(Math.Min(_minPaneSize, inner.Height * 0.25f), inner.Height * 0.35f));
                return new MacRect(leftEdge, inner.Bottom - bottomPreviewH, midW, bottomPreviewH);

            default:
                if (_hasCenterRendered && !_centerPaneRect.IsEmpty)
                    return _centerPaneRect;
                float centerLeft = _hasLeftRendered && !_leftPaneRect.IsEmpty
                    ? _leftPaneRect.Right + DividerThickness
                    : inner.X;
                float centerRight = _hasRightRendered && !_rightPaneRect.IsEmpty
                    ? _rightPaneRect.Left - DividerThickness
                    : inner.Right;
                float centerBottom = _hasBottomRendered && !_bottomPaneRect.IsEmpty
                    ? _bottomPaneRect.Top - DividerThickness
                    : inner.Bottom;
                return new MacRect(
                    centerLeft,
                    inner.Y,
                    Math.Max(0f, centerRight - centerLeft),
                    Math.Max(0f, centerBottom - inner.Y));
        }
    }

    private void RenderDropZoneHighlight(IMacCanvas canvas, MacTheme theme, MacDockZone zone)
    {
        MacRect previewRect = GetDropZonePreviewRect(zone);
        if (previewRect.IsEmpty)
            return;

        MacRect highlightRect = previewRect.Width > 16f && previewRect.Height > 16f
            ? previewRect.Deflate(4f)
            : previewRect;
        MacCornerRadius corner = new(theme.IsLiquidGlass ? 10f : 8f);

        MacColor fill = theme.AccentColor.WithOpacity(theme.IsDark ? 0.22 : 0.16);
        MacColor stroke = theme.AccentColor.WithOpacity(0.88);
        canvas.DrawRoundRect(
            highlightRect,
            corner,
            new MacSolidBrush(ApplyElementOpacity(fill)),
            stroke: ApplyElementOpacity(stroke),
            strokeWidth: 2f,
            squircle: true);

        // Crisp centered macOS drop-target capsule pill when space permits
        if (highlightRect.Width >= 96f && highlightRect.Height >= 44f)
        {
            string label = GetDropZoneBadgeLabel(zone);
            MacTextStyle badgeStyle = theme.Typography.Body with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyElementOpacity(MacColor.White),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            float textW = MacTextMetrics.MeasureSingleLineWidth(label, badgeStyle);
            float pillW = MathHelper.Clamp(textW + 24f, 76f, highlightRect.Width - 16f);
            float pillH = 26f;
            MacRect pillRect = new(
                highlightRect.CenterX - pillW * 0.5f,
                highlightRect.CenterY - pillH * 0.5f,
                pillW,
                pillH);
            MacCornerRadius pillCorner = new(pillH * 0.5f);
            MacBoxShadow pillShadow = new(0f, 3f, 10f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.40 : 0.18));
            canvas.DrawShadow(pillRect, pillCorner, pillShadow, squircle: true);
            canvas.DrawRoundRect(
                pillRect,
                pillCorner,
                new MacSolidBrush(ApplyElementOpacity(theme.AccentColor.WithOpacity(0.92))),
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.35)),
                strokeWidth: 0.75f,
                squircle: true);
            canvas.DrawText(label, pillRect, badgeStyle);
        }
    }

    private void RenderGhostTabPill(IMacCanvas canvas, MacTheme theme, MacDockPane pane)
    {
        MacTextStyle titleStyle = theme.Typography.Body with
        {
            FontSize = 12f,
            Weight = MacFontWeight.SemiBold,
            Color = ApplyElementOpacity(theme.LabelColor),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        string title = string.IsNullOrEmpty(pane.Title) ? pane.Id : pane.Title;
        float textW = MacTextMetrics.MeasureSingleLineWidth(title, titleStyle);
        float iconW = pane.Icon != MacIconGlyph.None ? 19f : 0f;
        float pillW = MathHelper.Clamp(textW + iconW + 24f, 84f, 220f);
        float pillH = 28f;

        float grabX = MathHelper.Clamp(_dragGrabOffset.X, 14f, Math.Max(14f, pillW - 14f));
        float gx = _dragPointerPos.X - grabX;
        float gy = _dragPointerPos.Y - pillH * 0.5f;

        if (Bounds.Width > pillW + 4f)
            gx = MathHelper.Clamp(gx, Bounds.Left + 2f, Bounds.Right - pillW - 2f);
        if (Bounds.Height > pillH + 4f)
            gy = MathHelper.Clamp(gy, Bounds.Top + 2f, Bounds.Bottom - pillH - 2f);

        MacRect ghostRect = new(gx, gy, pillW, pillH);
        MacCornerRadius ghostCorner = new(8f);
        MacBoxShadow ghostShadow = new(0f, 6f, 16f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.46 : 0.22));
        canvas.DrawShadow(ghostRect, ghostCorner, ghostShadow, squircle: true);

        MacColor fill = theme.IsDark
            ? MacColor.FromRgba(44, 44, 48, 0.92)
            : MacColor.FromRgba(255, 255, 255, 0.94);
        MacColor border = theme.AccentColor.WithOpacity(0.75);
        canvas.DrawRoundRect(
            ghostRect,
            ghostCorner,
            new MacSolidBrush(ApplyElementOpacity(fill)),
            stroke: ApplyElementOpacity(border),
            strokeWidth: 1.25f,
            squircle: true);

        float contentLeft = ghostRect.X + 10f;
        float contentRight = ghostRect.Right - 10f;
        if (pane.Icon != MacIconGlyph.None && contentLeft + 13f <= contentRight)
        {
            float iconSize = 13f;
            MacRect iconRect = new(
                contentLeft,
                ghostRect.Y + (ghostRect.Height - iconSize) * 0.5f,
                iconSize,
                iconSize);
            MacGlyphPaths.DrawGlyph(canvas, pane.Icon, iconRect, ApplyElementOpacity(theme.AccentColor), 1.55f);
            contentLeft = iconRect.Right + 6f;
        }

        float availTextW = Math.Max(0f, contentRight - contentLeft);
        if (availTextW > 4f)
        {
            canvas.DrawText(title, new MacRect(contentLeft, ghostRect.Y, availTextW, ghostRect.Height), titleStyle);
        }
    }

    private static string GetDropZoneBadgeLabel(MacDockZone zone) =>
        zone switch
        {
            MacDockZone.Left => "Dock Left",
            MacDockZone.Right => "Dock Right",
            MacDockZone.Bottom => "Dock Bottom",
            _ => "Dock Center"
        };

    // -------------------------------------------------------------------------
    // NativeAOT-Safe JSON Layout Persistence Helpers
    // -------------------------------------------------------------------------

    private static float SanitizeFiniteFloat(float value, float fallback) =>
        !float.IsNaN(value) && !float.IsInfinity(value) ? value : fallback;

    private static string FormatZoneName(MacDockZone zone) =>
        zone switch
        {
            MacDockZone.Center => "Center",
            MacDockZone.Left => "Left",
            MacDockZone.Right => "Right",
            MacDockZone.Bottom => "Bottom",
            _ => "Center"
        };

    private static bool TryParseZoneName(string? value, out MacDockZone zone)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            zone = MacDockZone.Center;
            return false;
        }

        string trimmed = value!.Trim();
        if (string.Equals(trimmed, "Center", StringComparison.OrdinalIgnoreCase) || string.Equals(trimmed, "0", StringComparison.Ordinal))
        {
            zone = MacDockZone.Center;
            return true;
        }

        if (string.Equals(trimmed, "Left", StringComparison.OrdinalIgnoreCase) || string.Equals(trimmed, "1", StringComparison.Ordinal))
        {
            zone = MacDockZone.Left;
            return true;
        }

        if (string.Equals(trimmed, "Right", StringComparison.OrdinalIgnoreCase) || string.Equals(trimmed, "2", StringComparison.Ordinal))
        {
            zone = MacDockZone.Right;
            return true;
        }

        if (string.Equals(trimmed, "Bottom", StringComparison.OrdinalIgnoreCase) || string.Equals(trimmed, "3", StringComparison.Ordinal))
        {
            zone = MacDockZone.Bottom;
            return true;
        }

        zone = MacDockZone.Center;
        return false;
    }

    private static bool TryParseZoneInt(int value, out MacDockZone zone)
    {
        switch (value)
        {
            case 0:
                zone = MacDockZone.Center;
                return true;
            case 1:
                zone = MacDockZone.Left;
                return true;
            case 2:
                zone = MacDockZone.Right;
                return true;
            case 3:
                zone = MacDockZone.Bottom;
                return true;
            default:
                zone = MacDockZone.Center;
                return false;
        }
    }

    private MacDockPane? FindUnmatchedPaneByTitle(string title, Dictionary<MacDockPane, RestoredPaneMeta> matched)
    {
        for (int i = 0; i < _panes.Count; i++)
        {
            MacDockPane candidate = _panes[i];
            if (!matched.ContainsKey(candidate) && string.Equals(candidate.Title, title, StringComparison.Ordinal))
                return candidate;
        }

        return null;
    }

    private static void RecordZoneFallbackOrder(
        List<MacDockPane> zoneList,
        Dictionary<MacDockPane, int> map,
        ref int nextOrder)
    {
        for (int i = 0; i < zoneList.Count; i++)
        {
            MacDockPane pane = zoneList[i];
            if (!map.ContainsKey(pane))
            {
                map[pane] = nextOrder++;
            }
        }
    }

    private static void ApplySortedZoneList(List<MacDockPane> target, List<PaneSortEntry> entries)
    {
        entries.Sort(static (a, b) =>
        {
            if (a.HasSavedOrder != b.HasSavedOrder)
                return a.HasSavedOrder ? -1 : 1;

            if (a.HasSavedOrder)
            {
                int cmp = a.SavedOrder.CompareTo(b.SavedOrder);
                if (cmp != 0)
                    return cmp;

                cmp = a.SequenceIndex.CompareTo(b.SequenceIndex);
                if (cmp != 0)
                    return cmp;
            }

            return a.FallbackIndex.CompareTo(b.FallbackIndex);
        });

        target.Clear();
        for (int i = 0; i < entries.Count; i++)
        {
            target.Add(entries[i].Pane);
        }
    }

    private void RestoreActivePaneForZone(
        MacDockZone zone,
        Dictionary<MacDockZone, string?> activePaneIds,
        Dictionary<string, MacDockPane> savedIdToPane)
    {
        if (!activePaneIds.TryGetValue(zone, out string? savedId))
            return;

        if (string.IsNullOrWhiteSpace(savedId))
        {
            SetActivePaneId(zone, null);
            return;
        }

        List<MacDockPane> zoneList = GetZoneList(zone);

        // 1. Exact Id match inside this zone
        for (int i = 0; i < zoneList.Count; i++)
        {
            if (string.Equals(zoneList[i].Id, savedId, StringComparison.Ordinal))
            {
                SetActivePaneId(zone, zoneList[i].Id);
                return;
            }
        }

        // 2. Saved Id remapped via Title fallback during panel restoration
        if (savedIdToPane.TryGetValue(savedId!, out MacDockPane? remapped) &&
            remapped.Zone == zone &&
            zoneList.Contains(remapped))
        {
            SetActivePaneId(zone, remapped.Id);
            return;
        }

        // 3. Direct Title fallback inside this zone
        for (int i = 0; i < zoneList.Count; i++)
        {
            if (string.Equals(zoneList[i].Title, savedId, StringComparison.Ordinal))
            {
                SetActivePaneId(zone, zoneList[i].Id);
                return;
            }
        }
    }

    private void RaiseActivePaneChangedIfUpdated(MacDockZone zone, string? previousActiveId)
    {
        MacDockPane? current = FindActivePaneInZone(zone);
        if (current != null && !string.Equals(current.Id, previousActiveId, StringComparison.Ordinal))
        {
            ActivePaneChanged?.Invoke(current);
        }
    }

#if NET8_0_OR_GREATER
    private static void WriteNullableStringProperty(Utf8JsonWriter writer, string propertyName, string? value)
    {
        if (value == null)
            writer.WriteNull(propertyName);
        else
            writer.WriteString(propertyName, value);
    }

    private static void WriteZonePanelsJson(Utf8JsonWriter writer, MacDockZone zone, List<MacDockPane> zonePanes)
    {
        string zoneName = FormatZoneName(zone);
        for (int i = 0; i < zonePanes.Count; i++)
        {
            MacDockPane pane = zonePanes[i];
            writer.WriteStartObject();
            writer.WriteString("id", pane.Id ?? string.Empty);
            writer.WriteString("title", pane.Title ?? string.Empty);
            writer.WriteString("zone", zoneName);
            writer.WriteBoolean("isVisible", pane.IsVisible);
            writer.WriteNumber("order", i);
            writer.WriteEndObject();
        }
    }

    private static bool TryParseLayoutSnapshot(string json, out DockLayoutSnapshot snapshot)
    {
        snapshot = new DockLayoutSnapshot();
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = MaxLayoutJsonDepth
            });

            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return false;

            foreach (JsonProperty prop in root.EnumerateObject())
            {
                string name = prop.Name;
                JsonElement val = prop.Value;

                if (string.Equals(name, "version", StringComparison.OrdinalIgnoreCase))
                {
                    if (val.ValueKind != JsonValueKind.Number || !val.TryGetInt32(out int version) || version != LayoutJsonVersion)
                        return false;
                    snapshot.HasVersion = true;
                }
                else if (string.Equals(name, "leftWidth", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryReadFiniteFloat(val, out float leftW))
                        return false;
                    snapshot.LeftWidth = leftW;
                }
                else if (string.Equals(name, "rightWidth", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryReadFiniteFloat(val, out float rightW))
                        return false;
                    snapshot.RightWidth = rightW;
                }
                else if (string.Equals(name, "bottomHeight", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryReadFiniteFloat(val, out float bottomH))
                        return false;
                    snapshot.BottomHeight = bottomH;
                }
                else if (string.Equals(name, "isLeftCollapsed", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryReadBool(val, out bool collapsed))
                        return false;
                    snapshot.IsLeftCollapsed = collapsed;
                }
                else if (string.Equals(name, "isRightCollapsed", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryReadBool(val, out bool collapsed))
                        return false;
                    snapshot.IsRightCollapsed = collapsed;
                }
                else if (string.Equals(name, "isBottomCollapsed", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryReadBool(val, out bool collapsed))
                        return false;
                    snapshot.IsBottomCollapsed = collapsed;
                }
                else if (string.Equals(name, "isCenterCollapsed", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryReadBool(val, out bool collapsed))
                        return false;
                    snapshot.IsCenterCollapsed = collapsed;
                }
                else if (string.Equals(name, "activePanelIds", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(name, "activePaneIds", StringComparison.OrdinalIgnoreCase))
                {
                    snapshot.HasActivePanelIds = true;
                    if (val.ValueKind == JsonValueKind.Null)
                        continue;
                    if (val.ValueKind != JsonValueKind.Object)
                        return false;

                    foreach (JsonProperty activeProp in val.EnumerateObject())
                    {
                        if (!TryParseZoneName(activeProp.Name, out MacDockZone activeZone))
                            continue;

                        if (activeProp.Value.ValueKind == JsonValueKind.String)
                        {
                            snapshot.ActivePaneIds[activeZone] = activeProp.Value.GetString();
                        }
                        else if (activeProp.Value.ValueKind == JsonValueKind.Null)
                        {
                            snapshot.ActivePaneIds[activeZone] = null;
                        }
                        else
                        {
                            return false;
                        }
                    }
                }
                else if (string.Equals(name, "panels", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(name, "panes", StringComparison.OrdinalIgnoreCase))
                {
                    snapshot.HasPanels = true;
                    if (val.ValueKind == JsonValueKind.Null)
                        continue;
                    if (val.ValueKind != JsonValueKind.Array)
                        return false;

                    foreach (JsonElement item in val.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object)
                            return false;

                        var paneSnap = new DockPaneLayoutSnapshot();
                        foreach (JsonProperty itemProp in item.EnumerateObject())
                        {
                            string pName = itemProp.Name;
                            JsonElement pVal = itemProp.Value;

                            if (string.Equals(pName, "id", StringComparison.OrdinalIgnoreCase))
                            {
                                if (pVal.ValueKind == JsonValueKind.String)
                                    paneSnap.Id = pVal.GetString();
                                else if (pVal.ValueKind != JsonValueKind.Null)
                                    return false;
                            }
                            else if (string.Equals(pName, "title", StringComparison.OrdinalIgnoreCase))
                            {
                                if (pVal.ValueKind == JsonValueKind.String)
                                    paneSnap.Title = pVal.GetString();
                                else if (pVal.ValueKind != JsonValueKind.Null)
                                    return false;
                            }
                            else if (string.Equals(pName, "zone", StringComparison.OrdinalIgnoreCase))
                            {
                                if (pVal.ValueKind == JsonValueKind.String)
                                {
                                    if (!TryParseZoneName(pVal.GetString(), out MacDockZone z))
                                        return false;
                                    paneSnap.Zone = z;
                                }
                                else if (pVal.ValueKind == JsonValueKind.Number && pVal.TryGetInt32(out int zi))
                                {
                                    if (!TryParseZoneInt(zi, out MacDockZone z))
                                        return false;
                                    paneSnap.Zone = z;
                                }
                                else
                                {
                                    return false;
                                }
                            }
                            else if (string.Equals(pName, "isVisible", StringComparison.OrdinalIgnoreCase))
                            {
                                if (!TryReadBool(pVal, out bool vis))
                                    return false;
                                paneSnap.IsVisible = vis;
                            }
                            else if (string.Equals(pName, "order", StringComparison.OrdinalIgnoreCase))
                            {
                                if (pVal.ValueKind != JsonValueKind.Number || !pVal.TryGetInt32(out int order))
                                    return false;
                                paneSnap.Order = order;
                            }
                        }

                        snapshot.Panels.Add(paneSnap);
                    }
                }
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool TryReadFiniteFloat(JsonElement element, out float value)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out double d) &&
            !double.IsNaN(d) && !double.IsInfinity(d))
        {
            if (d > float.MaxValue)
                value = float.MaxValue;
            else if (d < float.MinValue)
                value = float.MinValue;
            else
                value = (float)d;
            return true;
        }

        value = 0f;
        return false;
    }

    private static bool TryReadBool(JsonElement element, out bool value)
    {
        if (element.ValueKind == JsonValueKind.True)
        {
            value = true;
            return true;
        }

        if (element.ValueKind == JsonValueKind.False)
        {
            value = false;
            return true;
        }

        value = false;
        return false;
    }
#else
    private static string FormatJsonFloat(float value) =>
        value.ToString("G9", CultureInfo.InvariantCulture);

    private static void AppendJsonString(StringBuilder sb, string value)
    {
        sb.Append('"');
        for (int i = 0; i < value.Length; i++)
        {
            char ch = value[i];
            switch (ch)
            {
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '\b':
                    sb.Append("\\b");
                    break;
                case '\f':
                    sb.Append("\\f");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    if (ch < 0x20)
                    {
                        sb.Append("\\u");
                        sb.Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(ch);
                    }
                    break;
            }
        }

        sb.Append('"');
    }

    private static void AppendJsonStringProp(StringBuilder sb, string name, string? value, bool first)
    {
        if (!first)
            sb.Append(',');
        AppendJsonString(sb, name);
        sb.Append(':');
        if (value == null)
            sb.Append("null");
        else
            AppendJsonString(sb, value);
    }

    private static void AppendZonePanelsJson(
        StringBuilder sb,
        MacDockZone zone,
        List<MacDockPane> zonePanes,
        ref bool firstPanel)
    {
        string zoneName = FormatZoneName(zone);
        for (int i = 0; i < zonePanes.Count; i++)
        {
            MacDockPane pane = zonePanes[i];
            if (!firstPanel)
                sb.Append(',');
            firstPanel = false;

            sb.Append('{');
            sb.Append("\"id\":");
            AppendJsonString(sb, pane.Id ?? string.Empty);
            sb.Append(",\"title\":");
            AppendJsonString(sb, pane.Title ?? string.Empty);
            sb.Append(",\"zone\":");
            AppendJsonString(sb, zoneName);
            sb.Append(",\"isVisible\":").Append(pane.IsVisible ? "true" : "false");
            sb.Append(",\"order\":").Append(i.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');
        }
    }

    private static bool TryParseLayoutSnapshot(string json, out DockLayoutSnapshot snapshot)
    {
        var parser = new DockLayoutJsonParser(json);
        return parser.TryParseRoot(out snapshot);
    }

    private struct DockLayoutJsonParser
    {
        private readonly string _json;
        private int _pos;

        public DockLayoutJsonParser(string json)
        {
            _json = json;
            _pos = 0;
        }

        public bool TryParseRoot(out DockLayoutSnapshot snapshot)
        {
            snapshot = new DockLayoutSnapshot();
            SkipWhitespace();
            if (_pos >= _json.Length || _json[_pos] != '{')
                return false;

            if (!TryParseRootObject(snapshot, depth: 0))
                return false;

            SkipWhitespace();
            return _pos == _json.Length;
        }

        private bool TryParseRootObject(DockLayoutSnapshot snapshot, int depth)
        {
            if (depth > MaxLayoutJsonDepth || _pos >= _json.Length || _json[_pos] != '{')
                return false;

            _pos++;
            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == '}')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TryParseString(out string name))
                    return false;

                SkipWhitespace();
                if (_pos >= _json.Length || _json[_pos] != ':')
                    return false;
                _pos++;
                SkipWhitespace();

                if (string.Equals(name, "version", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseInt32(out int version) || version != LayoutJsonVersion)
                        return false;
                    snapshot.HasVersion = true;
                }
                else if (string.Equals(name, "leftWidth", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseFiniteFloat(out float leftW))
                        return false;
                    snapshot.LeftWidth = leftW;
                }
                else if (string.Equals(name, "rightWidth", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseFiniteFloat(out float rightW))
                        return false;
                    snapshot.RightWidth = rightW;
                }
                else if (string.Equals(name, "bottomHeight", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseFiniteFloat(out float bottomH))
                        return false;
                    snapshot.BottomHeight = bottomH;
                }
                else if (string.Equals(name, "isLeftCollapsed", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseBool(out bool collapsed))
                        return false;
                    snapshot.IsLeftCollapsed = collapsed;
                }
                else if (string.Equals(name, "isRightCollapsed", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseBool(out bool collapsed))
                        return false;
                    snapshot.IsRightCollapsed = collapsed;
                }
                else if (string.Equals(name, "isBottomCollapsed", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseBool(out bool collapsed))
                        return false;
                    snapshot.IsBottomCollapsed = collapsed;
                }
                else if (string.Equals(name, "isCenterCollapsed", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseBool(out bool collapsed))
                        return false;
                    snapshot.IsCenterCollapsed = collapsed;
                }
                else if (string.Equals(name, "activePanelIds", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(name, "activePaneIds", StringComparison.OrdinalIgnoreCase))
                {
                    snapshot.HasActivePanelIds = true;
                    if (!TryConsumeNull())
                    {
                        if (!TryParseActivePaneIdsObject(snapshot.ActivePaneIds, depth + 1))
                            return false;
                    }
                }
                else if (string.Equals(name, "panels", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(name, "panes", StringComparison.OrdinalIgnoreCase))
                {
                    snapshot.HasPanels = true;
                    if (!TryConsumeNull())
                    {
                        if (!TryParsePanelsArray(snapshot.Panels, depth + 1))
                            return false;
                    }
                }
                else
                {
                    if (!TrySkipValue(depth + 1))
                        return false;
                }

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                if (_json[_pos] == ',')
                {
                    _pos++;
                    SkipWhitespace();
                    if (_pos >= _json.Length || _json[_pos] == '}')
                        return false;
                    continue;
                }

                if (_json[_pos] == '}')
                {
                    _pos++;
                    return true;
                }

                return false;
            }
        }

        private bool TryParseActivePaneIdsObject(Dictionary<MacDockZone, string?> target, int depth)
        {
            if (depth > MaxLayoutJsonDepth || _pos >= _json.Length || _json[_pos] != '{')
                return false;

            _pos++;
            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == '}')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TryParseString(out string zoneKey))
                    return false;

                SkipWhitespace();
                if (_pos >= _json.Length || _json[_pos] != ':')
                    return false;
                _pos++;
                SkipWhitespace();

                string? activeId;
                if (TryConsumeNull())
                {
                    activeId = null;
                }
                else if (TryParseString(out string parsedId))
                {
                    activeId = parsedId;
                }
                else
                {
                    return false;
                }

                if (TryParseZoneName(zoneKey, out MacDockZone zone))
                {
                    target[zone] = activeId;
                }

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                if (_json[_pos] == ',')
                {
                    _pos++;
                    SkipWhitespace();
                    if (_pos >= _json.Length || _json[_pos] == '}')
                        return false;
                    continue;
                }

                if (_json[_pos] == '}')
                {
                    _pos++;
                    return true;
                }

                return false;
            }
        }

        private bool TryParsePanelsArray(List<DockPaneLayoutSnapshot> panels, int depth)
        {
            if (depth > MaxLayoutJsonDepth || _pos >= _json.Length || _json[_pos] != '[')
                return false;

            _pos++;
            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == ']')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TryParsePaneObject(out DockPaneLayoutSnapshot paneSnap, depth + 1))
                    return false;

                panels.Add(paneSnap);

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                if (_json[_pos] == ',')
                {
                    _pos++;
                    SkipWhitespace();
                    if (_pos >= _json.Length || _json[_pos] == ']')
                        return false;
                    continue;
                }

                if (_json[_pos] == ']')
                {
                    _pos++;
                    return true;
                }

                return false;
            }
        }

        private bool TryParsePaneObject(out DockPaneLayoutSnapshot paneSnap, int depth)
        {
            paneSnap = new DockPaneLayoutSnapshot();
            if (depth > MaxLayoutJsonDepth || _pos >= _json.Length || _json[_pos] != '{')
                return false;

            _pos++;
            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == '}')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TryParseString(out string propName))
                    return false;

                SkipWhitespace();
                if (_pos >= _json.Length || _json[_pos] != ':')
                    return false;
                _pos++;
                SkipWhitespace();

                if (string.Equals(propName, "id", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryConsumeNull())
                        paneSnap.Id = null;
                    else if (TryParseString(out string idStr))
                        paneSnap.Id = idStr;
                    else
                        return false;
                }
                else if (string.Equals(propName, "title", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryConsumeNull())
                        paneSnap.Title = null;
                    else if (TryParseString(out string titleStr))
                        paneSnap.Title = titleStr;
                    else
                        return false;
                }
                else if (string.Equals(propName, "zone", StringComparison.OrdinalIgnoreCase))
                {
                    if (_pos < _json.Length && _json[_pos] == '"')
                    {
                        if (!TryParseString(out string zoneStr) || !TryParseZoneName(zoneStr, out MacDockZone z))
                            return false;
                        paneSnap.Zone = z;
                    }
                    else
                    {
                        if (!TryParseInt32(out int zi) || !TryParseZoneInt(zi, out MacDockZone z))
                            return false;
                        paneSnap.Zone = z;
                    }
                }
                else if (string.Equals(propName, "isVisible", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseBool(out bool vis))
                        return false;
                    paneSnap.IsVisible = vis;
                }
                else if (string.Equals(propName, "order", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseInt32(out int order))
                        return false;
                    paneSnap.Order = order;
                }
                else
                {
                    if (!TrySkipValue(depth + 1))
                        return false;
                }

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                if (_json[_pos] == ',')
                {
                    _pos++;
                    SkipWhitespace();
                    if (_pos >= _json.Length || _json[_pos] == '}')
                        return false;
                    continue;
                }

                if (_json[_pos] == '}')
                {
                    _pos++;
                    return true;
                }

                return false;
            }
        }

        private bool TrySkipValue(int depth)
        {
            if (depth > MaxLayoutJsonDepth)
                return false;

            SkipWhitespace();
            if (_pos >= _json.Length)
                return false;

            char ch = _json[_pos];
            if (ch == '{')
                return TrySkipObject(depth + 1);
            if (ch == '[')
                return TrySkipArray(depth + 1);
            if (ch == '"')
                return TryParseString(out _);
            if (ch == 't')
                return TryConsumeLiteral("true");
            if (ch == 'f')
                return TryConsumeLiteral("false");
            if (ch == 'n')
                return TryConsumeLiteral("null");
            return TryParseNumberToken(out _, out _);
        }

        private bool TrySkipObject(int depth)
        {
            if (depth > MaxLayoutJsonDepth || _pos >= _json.Length || _json[_pos] != '{')
                return false;

            _pos++;
            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == '}')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TryParseString(out _))
                    return false;

                SkipWhitespace();
                if (_pos >= _json.Length || _json[_pos] != ':')
                    return false;
                _pos++;
                SkipWhitespace();

                if (!TrySkipValue(depth + 1))
                    return false;

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                if (_json[_pos] == ',')
                {
                    _pos++;
                    SkipWhitespace();
                    if (_pos >= _json.Length || _json[_pos] == '}')
                        return false;
                    continue;
                }

                if (_json[_pos] == '}')
                {
                    _pos++;
                    return true;
                }

                return false;
            }
        }

        private bool TrySkipArray(int depth)
        {
            if (depth > MaxLayoutJsonDepth || _pos >= _json.Length || _json[_pos] != '[')
                return false;

            _pos++;
            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == ']')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TrySkipValue(depth + 1))
                    return false;

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                if (_json[_pos] == ',')
                {
                    _pos++;
                    SkipWhitespace();
                    if (_pos >= _json.Length || _json[_pos] == ']')
                        return false;
                    continue;
                }

                if (_json[_pos] == ']')
                {
                    _pos++;
                    return true;
                }

                return false;
            }
        }

        private bool TryParseString(out string value)
        {
            value = string.Empty;
            if (_pos >= _json.Length || _json[_pos] != '"')
                return false;

            _pos++;
            var sb = new StringBuilder();
            while (_pos < _json.Length)
            {
                char ch = _json[_pos++];
                if (ch == '"')
                {
                    value = sb.ToString();
                    return true;
                }

                if (ch < 0x20)
                    return false;

                if (ch == '\\')
                {
                    if (_pos >= _json.Length)
                        return false;

                    char esc = _json[_pos++];
                    switch (esc)
                    {
                        case '"':
                            sb.Append('"');
                            break;
                        case '\\':
                            sb.Append('\\');
                            break;
                        case '/':
                            sb.Append('/');
                            break;
                        case 'b':
                            sb.Append('\b');
                            break;
                        case 'f':
                            sb.Append('\f');
                            break;
                        case 'n':
                            sb.Append('\n');
                            break;
                        case 'r':
                            sb.Append('\r');
                            break;
                        case 't':
                            sb.Append('\t');
                            break;
                        case 'u':
                            if (!TryParseHex4(out int codeUnit))
                                return false;
                            sb.Append((char)codeUnit);
                            break;
                        default:
                            return false;
                    }
                }
                else
                {
                    sb.Append(ch);
                }
            }

            return false;
        }

        private bool TryParseHex4(out int value)
        {
            value = 0;
            if (_pos + 4 > _json.Length)
                return false;

            int acc = 0;
            for (int i = 0; i < 4; i++)
            {
                char c = _json[_pos + i];
                int digit;
                if (c >= '0' && c <= '9')
                    digit = c - '0';
                else if (c >= 'a' && c <= 'f')
                    digit = c - 'a' + 10;
                else if (c >= 'A' && c <= 'F')
                    digit = c - 'A' + 10;
                else
                    return false;

                acc = (acc << 4) | digit;
            }

            _pos += 4;
            value = acc;
            return true;
        }

        private bool TryParseNumberToken(out string token, out bool isInteger)
        {
            token = string.Empty;
            isInteger = true;
            int start = _pos;

            if (_pos < _json.Length && _json[_pos] == '-')
                _pos++;

            if (_pos >= _json.Length)
                return false;

            if (_json[_pos] == '0')
            {
                _pos++;
                if (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    return false;
            }
            else if (_json[_pos] >= '1' && _json[_pos] <= '9')
            {
                _pos++;
                while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    _pos++;
            }
            else
            {
                return false;
            }

            if (_pos < _json.Length && _json[_pos] == '.')
            {
                isInteger = false;
                _pos++;
                if (_pos >= _json.Length || _json[_pos] < '0' || _json[_pos] > '9')
                    return false;
                while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    _pos++;
            }

            if (_pos < _json.Length && (_json[_pos] == 'e' || _json[_pos] == 'E'))
            {
                isInteger = false;
                _pos++;
                if (_pos < _json.Length && (_json[_pos] == '+' || _json[_pos] == '-'))
                    _pos++;
                if (_pos >= _json.Length || _json[_pos] < '0' || _json[_pos] > '9')
                    return false;
                while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    _pos++;
            }

            token = _json.Substring(start, _pos - start);
            return true;
        }

        private bool TryParseInt32(out int value)
        {
            value = 0;
            if (!TryParseNumberToken(out string token, out bool isInteger) || !isInteger)
                return false;

            return int.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }

        private bool TryParseFiniteFloat(out float value)
        {
            value = 0f;
            if (!TryParseNumberToken(out string token, out _))
                return false;

            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ||
                double.IsNaN(d) || double.IsInfinity(d))
                return false;

            if (d > float.MaxValue)
                value = float.MaxValue;
            else if (d < float.MinValue)
                value = float.MinValue;
            else
                value = (float)d;
            return true;
        }

        private bool TryParseBool(out bool value)
        {
            if (TryConsumeLiteral("true"))
            {
                value = true;
                return true;
            }

            if (TryConsumeLiteral("false"))
            {
                value = false;
                return true;
            }

            value = false;
            return false;
        }

        private bool TryConsumeNull() => TryConsumeLiteral("null");

        private bool TryConsumeLiteral(string literal)
        {
            if (_pos + literal.Length > _json.Length)
                return false;

            for (int i = 0; i < literal.Length; i++)
            {
                if (_json[_pos + i] != literal[i])
                    return false;
            }

            _pos += literal.Length;
            return true;
        }

        private void SkipWhitespace()
        {
            while (_pos < _json.Length)
            {
                char ch = _json[_pos];
                if (ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n')
                    _pos++;
                else
                    break;
            }
        }
    }
#endif

    private sealed class DockLayoutSnapshot
    {
        public bool HasVersion { get; set; }
        public float? LeftWidth { get; set; }
        public float? RightWidth { get; set; }
        public float? BottomHeight { get; set; }
        public bool? IsLeftCollapsed { get; set; }
        public bool? IsRightCollapsed { get; set; }
        public bool? IsBottomCollapsed { get; set; }
        public bool? IsCenterCollapsed { get; set; }
        public bool HasActivePanelIds { get; set; }
        public bool HasPanels { get; set; }
        public Dictionary<MacDockZone, string?> ActivePaneIds { get; } = new();
        public List<DockPaneLayoutSnapshot> Panels { get; } = new();

        public bool HasAnyRecognizedField =>
            HasVersion ||
            LeftWidth.HasValue ||
            RightWidth.HasValue ||
            BottomHeight.HasValue ||
            IsLeftCollapsed.HasValue ||
            IsRightCollapsed.HasValue ||
            IsBottomCollapsed.HasValue ||
            IsCenterCollapsed.HasValue ||
            HasActivePanelIds ||
            HasPanels;
    }

    private sealed class DockPaneLayoutSnapshot
    {
        public string? Id { get; set; }
        public string? Title { get; set; }
        public MacDockZone? Zone { get; set; }
        public bool? IsVisible { get; set; }
        public int? Order { get; set; }
    }

    private readonly struct RestoredPaneMeta
    {
        public RestoredPaneMeta(DockPaneLayoutSnapshot entry, int sequenceIndex)
        {
            Entry = entry;
            SequenceIndex = sequenceIndex;
        }

        public DockPaneLayoutSnapshot Entry { get; }
        public int SequenceIndex { get; }
    }

    private readonly struct PaneSortEntry
    {
        public PaneSortEntry(MacDockPane pane, bool hasSavedOrder, int savedOrder, int sequenceIndex, int fallbackIndex)
        {
            Pane = pane;
            HasSavedOrder = hasSavedOrder;
            SavedOrder = savedOrder;
            SequenceIndex = sequenceIndex;
            FallbackIndex = fallbackIndex;
        }

        public MacDockPane Pane { get; }
        public bool HasSavedOrder { get; }
        public int SavedOrder { get; }
        public int SequenceIndex { get; }
        public int FallbackIndex { get; }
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

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Dock Workspace";
    }

    public override string? GetAccessibilityValue()
    {
        MacDockPane? active = ActiveCenterPane ?? ActiveLeftPane ?? ActiveRightPane ?? ActiveBottomPane;
        if (active != null && !string.IsNullOrWhiteSpace(active.Title))
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} ({1} {2})",
                active.Title,
                _panes.Count,
                _panes.Count == 1 ? "pane" : "panes");
        }

        return _panes.Count == 1
            ? "1 pane"
            : string.Format(CultureInfo.InvariantCulture, "{0} panes", _panes.Count);
    }
}
