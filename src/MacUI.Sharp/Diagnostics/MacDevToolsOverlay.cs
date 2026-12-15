using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Diagnostics;

/// <summary>
/// Built-in in-app developer tools overlay (<c>F12</c> by default) providing a docked macOS Sequoia / Liquid Glass
/// inspector panel (Visual Tree, zero-reflection Properties, live Event Log, Accessibility preview, and Performance
/// dashboard), interactive Element Picker, Layout Bounds visualizer, decaying Dirty-Rect Heatmap, and floating
/// Apple Liquid Glass Performance HUD.
/// </summary>
public sealed class MacDevToolsOverlay : IDisposable
{
    private const float HeaderHeight = 38f;
    private const float TabBarHeight = 32f;
    private const float FooterHeight = 22f;
    private const float VisualTreeRowHeight = 22f;
    private const float PropertyCategoryHeight = 22f;
    private const float PropertyRowHeight = 21f;
    private const float EventHeaderHeight = 26f;
    private const float EventRowHeight = 26f;
    private const float A11yHeaderHeight = 24f;
    private const float A11yRowHeight = 22f;
    private const float ScrollWheelStep = 40f;
    private const int TabCount = 5;
    private const int ToolbarButtonCount = 5;
    private const int MaxLayoutBoundRects = 512;

    private static readonly MacDevToolsTab[] AllTabs =
    {
        MacDevToolsTab.VisualTree,
        MacDevToolsTab.Properties,
        MacDevToolsTab.Events,
        MacDevToolsTab.Accessibility,
        MacDevToolsTab.Performance
    };

    private static readonly string[] TabLabels =
    {
        "Tree",
        "Props",
        "Events",
        "A11y",
        "Perf"
    };

    private static readonly string[] ToolbarLabels =
    {
        "Pick",
        "Box",
        "Heat",
        "HUD",
        "\u00D7"
    };

    private static readonly float[] ToolbarWidths =
    {
        38f,
        34f,
        38f,
        34f,
        24f
    };

    private enum ToolbarButtonId
    {
        None = -1,
        Picker = 0,
        Bounds = 1,
        Heatmap = 2,
        Hud = 3,
        Close = 4
    }

    private readonly HashSet<MacElement> _collapsedElements = new(ReferenceComparer<MacElement>.Instance);
    private readonly float[] _scrollOffsets = new float[TabCount];
    private readonly MacRect[] _toolbarButtonRects = new MacRect[ToolbarButtonCount];
    private readonly MacRect[] _tabPillRects = new MacRect[TabCount];

    private MacDevToolsTab _activeTab = MacDevToolsTab.VisualTree;
    private bool _isPickerMode;
    private bool _showLayoutBounds;
    private bool _showDirtyRectHeatmap;
    private bool _showPerformanceHud;

    private MacRect _lastViewportBounds = MacRect.Empty;
    private MacRect _headerRect = MacRect.Empty;
    private MacRect _tabBarRect = MacRect.Empty;
    private MacRect _bodyRect = MacRect.Empty;
    private MacRect _footerRect = MacRect.Empty;
    private MacRect _eventsClearButtonRect = MacRect.Empty;

    private ToolbarButtonId _hoveredToolbarButton = ToolbarButtonId.None;
    private MacDevToolsTab? _hoveredTab;
    private int _hoveredRowIndex = -1;
    private int _selectedA11yRuntimeId;
    private bool _pointerCapturedInPanel;

    /// <summary>
    /// Initializes a new <see cref="MacDevToolsOverlay"/> instance configured with <paramref name="options"/>.
    /// </summary>
    /// <param name="options">Optional configuration controlling toggle key, dock placement, initial overlays, and telemetry capacity.</param>
    public MacDevToolsOverlay(MacDevToolsOptions? options = null)
    {
        Options = options ?? new MacDevToolsOptions();
        Telemetry = new MacDevToolsTelemetry(Options.MaxEventLogEntries, Options.MaxFrameSamples);

        _showLayoutBounds = Options.ShowLayoutBounds;
        _showDirtyRectHeatmap = Options.ShowDirtyRectHeatmap;
        _showPerformanceHud = Options.ShowPerformanceHud;

        PanelBounds = MacRect.Empty;
        LastVisualTree = Array.Empty<MacDevToolsVisualNode>();
        LastInspectedProperties = Array.Empty<MacDevToolsPropertyRow>();
        LastAccessibilityTree = Array.Empty<MacDevToolsA11yRow>();
    }

    /// <summary>
    /// Gets the configuration options controlling toggle shortcut, dock placement, and telemetry capacity.
    /// </summary>
    public MacDevToolsOptions Options { get; }

    /// <summary>
    /// Gets the bounded telemetry store recording frame timing samples, event logs, and dirty-rect heatmaps.
    /// </summary>
    public MacDevToolsTelemetry Telemetry { get; }

    /// <summary>
    /// Gets a value indicating whether the docked DevTools inspector panel is currently open.
    /// </summary>
    public bool IsOpen { get; private set; }

    /// <summary>
    /// Gets or sets the active tab displayed inside the DevTools inspector panel.
    /// </summary>
    public MacDevToolsTab ActiveTab
    {
        get => _activeTab;
        set
        {
            if (_activeTab == value)
                return;

            _activeTab = value;
            _hoveredRowIndex = -1;
            RaiseStateChanged();
        }
    }

    /// <summary>
    /// Gets the currently selected element being inspected, or <see langword="null"/> when none is selected.
    /// </summary>
    public MacElement? SelectedElement { get; private set; }

    /// <summary>
    /// Gets the element currently hovered while <see cref="IsPickerMode"/> is active, or <see langword="null"/>.
    /// </summary>
    public MacElement? HoveredElement { get; private set; }

    /// <summary>
    /// Gets or sets whether interactive canvas element picking is currently active.
    /// </summary>
    public bool IsPickerMode
    {
        get => _isPickerMode;
        set
        {
            if (_isPickerMode == value)
                return;

            _isPickerMode = value;
            if (!_isPickerMode)
                HoveredElement = null;

            RaiseStateChanged();
        }
    }

    /// <summary>
    /// Gets or sets whether the layout bounds visualizer overlay is active.
    /// </summary>
    public bool ShowLayoutBounds
    {
        get => _showLayoutBounds;
        set
        {
            if (_showLayoutBounds == value)
                return;

            _showLayoutBounds = value;
            Options.ShowLayoutBounds = value;
            RaiseStateChanged();
        }
    }

    /// <summary>
    /// Gets or sets whether the decaying dirty-rect repaint heatmap overlay is active.
    /// </summary>
    public bool ShowDirtyRectHeatmap
    {
        get => _showDirtyRectHeatmap;
        set
        {
            if (_showDirtyRectHeatmap == value)
                return;

            _showDirtyRectHeatmap = value;
            Options.ShowDirtyRectHeatmap = value;
            RaiseStateChanged();
        }
    }

    /// <summary>
    /// Gets or sets whether the floating Liquid Glass Performance HUD pill is visible.
    /// </summary>
    public bool ShowPerformanceHud
    {
        get => _showPerformanceHud;
        set
        {
            if (_showPerformanceHud == value)
                return;

            _showPerformanceHud = value;
            Options.ShowPerformanceHud = value;
            RaiseStateChanged();
        }
    }

    /// <summary>
    /// Gets a value indicating whether any DevTools visual layer currently needs to be painted.
    /// </summary>
    public bool HasVisualOverlay =>
        IsOpen || IsPickerMode || ShowPerformanceHud || ShowLayoutBounds || ShowDirtyRectHeatmap;

    /// <summary>
    /// Gets a value indicating whether an active DevTools animation (such as decaying dirty-rect heatmap intensity)
    /// requires continuous frame ticks.
    /// </summary>
    public bool HasActiveAnimation => ShowDirtyRectHeatmap && Telemetry.HasActiveDirtyHeat;

    /// <summary>
    /// Gets the arranged bounds of the docked inspector panel in window DIP coordinates,
    /// or <see cref="MacRect.Empty"/> when the panel is closed.
    /// </summary>
    public MacRect PanelBounds { get; private set; }

    /// <summary>
    /// Gets the most recently captured flattened visual tree snapshot.
    /// </summary>
    public IReadOnlyList<MacDevToolsVisualNode> LastVisualTree { get; private set; }

    /// <summary>
    /// Gets the most recently inspected zero-reflection property rows for <see cref="SelectedElement"/>.
    /// </summary>
    public IReadOnlyList<MacDevToolsPropertyRow> LastInspectedProperties { get; private set; }

    /// <summary>
    /// Gets the most recently captured flattened accessibility tree preview snapshot.
    /// </summary>
    public IReadOnlyList<MacDevToolsA11yRow> LastAccessibilityTree { get; private set; }

    /// <summary>
    /// Raised whenever <see cref="IsOpen"/> transitions between open and closed states.
    /// </summary>
    public event Action<bool>? OpenChanged;

    /// <summary>
    /// Raised whenever <see cref="SelectedElement"/> changes.
    /// </summary>
    public event Action<MacElement?>? SelectedElementChanged;

    /// <summary>
    /// Raised whenever interactive DevTools state (open state, active tab, overlays, picker, or selection) changes.
    /// </summary>
    public event Action? StateChanged;

    /// <summary>
    /// Toggles the docked DevTools inspector panel between open and closed states.
    /// </summary>
    public void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open();
    }

    /// <summary>
    /// Opens the docked DevTools inspector panel, optionally activating <paramref name="tab"/>.
    /// </summary>
    /// <param name="tab">Optional inspector tab to activate immediately.</param>
    public void Open(MacDevToolsTab? tab = null)
    {
        bool tabChanged = false;
        if (tab.HasValue && _activeTab != tab.Value)
        {
            _activeTab = tab.Value;
            _hoveredRowIndex = -1;
            tabChanged = true;
        }

        if (!IsOpen)
        {
            IsOpen = true;
            if (!_lastViewportBounds.IsEmpty)
                UpdateLayoutMetrics(_lastViewportBounds);

            OpenChanged?.Invoke(true);
            RaiseStateChanged();
            return;
        }

        if (tabChanged)
            RaiseStateChanged();
    }

    /// <summary>
    /// Closes the docked DevTools inspector panel, cancels any active element picking session,
    /// and clears all transient <see cref="MacElement"/> selection, hover, collapsed-container, and
    /// tree/property/accessibility snapshot references so closed or detached window trees are immediately
    /// eligible for garbage collection.
    /// </summary>
    public void Close()
    {
        bool wasOpen = IsOpen;
        bool wasPicker = _isPickerMode;
        bool hadHover = HoveredElement != null;
        bool hadSelection = SelectedElement != null;

        IsOpen = false;
        bool hadTransientData = ClearTransientStateCore(clearViewportBounds: false);

        if (wasOpen)
            OpenChanged?.Invoke(false);

        if (hadSelection)
            SelectedElementChanged?.Invoke(null);

        if (wasOpen || wasPicker || hadHover || hadSelection || hadTransientData)
            RaiseStateChanged();
    }

    /// <summary>
    /// Detaches this DevTools overlay from its host window by closing the panel, canceling element picking,
    /// clearing all transient <see cref="MacElement"/> references and snapshots, resetting cached viewport bounds,
    /// and clearing active dirty-rect heatmap entries. Safe to call multiple times and safe to reattach later.
    /// </summary>
    public void Detach()
    {
        bool wasOpen = IsOpen;
        bool wasPicker = _isPickerMode;
        bool hadHover = HoveredElement != null;
        bool hadSelection = SelectedElement != null;
        bool hadDirtyRects = Telemetry.DirtyRects.Count > 0;

        IsOpen = false;
        bool hadTransientData = ClearTransientStateCore(clearViewportBounds: true);
        if (hadDirtyRects)
            Telemetry.ClearDirtyRects();

        if (wasOpen)
            OpenChanged?.Invoke(false);

        if (hadSelection)
            SelectedElementChanged?.Invoke(null);

        if (wasOpen || wasPicker || hadHover || hadSelection || hadTransientData || hadDirtyRects)
            RaiseStateChanged();
    }

    /// <summary>
    /// Releases all transient <see cref="MacElement"/> references, tree/property/accessibility snapshots,
    /// telemetry buffers, active visual overlay toggles, and event subscriber delegates so closed window trees
    /// and event listeners become immediately eligible for garbage collection. Safe to call multiple times.
    /// </summary>
    public void Dispose()
    {
        IsOpen = false;
        _showLayoutBounds = false;
        _showDirtyRectHeatmap = false;
        _showPerformanceHud = false;
        ClearTransientStateCore(clearViewportBounds: true);

        Telemetry.ClearDirtyRects();
        Telemetry.ClearEvents();
        Telemetry.ClearFrameSamples();

        OpenChanged = null;
        SelectedElementChanged = null;
        StateChanged = null;
    }

    /// <summary>
    /// Selects <paramref name="element"/> for inspection and immediately refreshes <see cref="LastInspectedProperties"/>.
    /// </summary>
    /// <param name="element">Element to inspect, or <see langword="null"/> to clear selection.</param>
    public void SelectElement(MacElement? element)
    {
        MacElement? previous = SelectedElement;
        SelectedElement = element;
        LastInspectedProperties = element != null
            ? MacDevToolsInspector.ExtractProperties(element)
            : Array.Empty<MacDevToolsPropertyRow>();

        if (!ReferenceEquals(previous, element))
        {
            _scrollOffsets[(int)MacDevToolsTab.Properties] = 0f;
            SelectedElementChanged?.Invoke(element);
            RaiseStateChanged();
        }
    }

    /// <summary>
    /// Toggles <see cref="ShowLayoutBounds"/>.
    /// </summary>
    public void ToggleLayoutBounds() => ShowLayoutBounds = !ShowLayoutBounds;

    /// <summary>
    /// Toggles <see cref="ShowDirtyRectHeatmap"/>.
    /// </summary>
    public void ToggleDirtyRectHeatmap() => ShowDirtyRectHeatmap = !ShowDirtyRectHeatmap;

    /// <summary>
    /// Toggles <see cref="ShowPerformanceHud"/>.
    /// </summary>
    public void TogglePerformanceHud() => ShowPerformanceHud = !ShowPerformanceHud;

    /// <summary>
    /// Toggles <see cref="IsPickerMode"/>.
    /// </summary>
    public void TogglePickerMode() => IsPickerMode = !IsPickerMode;

    /// <summary>
    /// Rebuilds the visual tree, selected element properties, and accessibility tree snapshots for <paramref name="root"/>.
    /// </summary>
    /// <param name="root">The live window root to inspect.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public void RefreshSnapshot(MacWindowRoot root)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        RefreshVisualTreeSnapshot(root);
        MacElement? selected = SelectedElement;
        LastInspectedProperties = selected != null
            ? MacDevToolsInspector.ExtractProperties(selected)
            : Array.Empty<MacDevToolsPropertyRow>();
        LastAccessibilityTree = MacDevToolsInspector.BuildAccessibilityPreview(root);

        if (IsOpen)
        {
            MacRect viewport = ResolveViewportBounds(root);
            if (!viewport.IsEmpty)
                UpdateLayoutMetrics(viewport);
        }
    }

    /// <summary>
    /// Records an input or routed event into <see cref="Telemetry"/> for inspection in the Events tab.
    /// </summary>
    /// <param name="eventType">Event category or name (for example <c>"PointerDown"</c> or <c>"KeyDown"</c>).</param>
    /// <param name="source">Optional originating visual element.</param>
    /// <param name="detail">Human-readable event payload summary.</param>
    /// <param name="handled">Whether the event was marked as handled during routing.</param>
    public void RecordEvent(string eventType, MacElement? source, string detail, bool handled)
    {
        string sourceType = source != null ? MacDevToolsInspector.FormatTypeName(source) : string.Empty;
        string sourceName = ResolveElementLabel(source);
        Telemetry.RecordEvent(
            eventType ?? string.Empty,
            sourceType,
            sourceName,
            detail ?? string.Empty,
            handled);
    }

    /// <summary>
    /// Records a single frame timing sample into <see cref="Telemetry"/>.
    /// </summary>
    /// <param name="frameTimeMs">Measured frame CPU duration in milliseconds.</param>
    /// <param name="dirtyRectCount">Number of dirty rectangles processed during the frame.</param>
    /// <param name="drawCommandCount">Optional number of draw commands recorded during the frame.</param>
    public void RecordFrameTiming(double frameTimeMs, int dirtyRectCount, int drawCommandCount = 0)
    {
        Telemetry.RecordFrame(frameTimeMs, dirtyRectCount, drawCommandCount);
    }

    /// <summary>
    /// Records an invalidated rectangle in window DIP coordinates for the dirty-rect heatmap overlay.
    /// </summary>
    /// <param name="rect">The invalidated rectangle in window DIP coordinates.</param>
    public void RecordDirtyRect(MacRect rect)
    {
        Telemetry.RecordDirtyRect(rect);
    }

    /// <summary>
    /// Advances decaying heatmap animations by <paramref name="deltaSeconds"/>.
    /// </summary>
    /// <param name="deltaSeconds">Elapsed time in seconds since the previous tick.</param>
    /// <returns><see langword="true"/> when active heatmap state changed and requires repainting; otherwise <see langword="false"/>.</returns>
    public bool Step(double deltaSeconds)
    {
        return Telemetry.StepDecay(deltaSeconds);
    }

    /// <summary>
    /// Processes a window-level key press before normal application routing to handle the configured toggle shortcut
    /// and <see cref="MacKey.Escape"/> cancellation while picking elements.
    /// </summary>
    /// <param name="root">Owning <see cref="MacWindowRoot"/>.</param>
    /// <param name="e">Keyboard event payload.</param>
    /// <returns><see langword="true"/> if the DevTools overlay consumed the key event; otherwise <see langword="false"/>.</returns>
    public bool HandleKeyDown(MacWindowRoot root, MacKeyEventArgs e)
    {
        if (root == null || e == null)
            return false;

        if (e.Key == Options.ToggleKey && e.Modifiers == Options.ToggleModifiers)
        {
            if (!e.IsRepeat)
            {
                Toggle();
                if (IsOpen)
                    RefreshSnapshot(root);
            }

            e.Handled = true;
            return true;
        }

        if (_isPickerMode && e.Key == MacKey.Escape)
        {
            IsPickerMode = false;
            e.Handled = true;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Processes pointer movement for DevTools panel hover states and interactive element picking.
    /// </summary>
    /// <param name="root">Owning <see cref="MacWindowRoot"/>.</param>
    /// <param name="position">Pointer position in window DIP coordinates.</param>
    /// <returns><see langword="true"/> if the DevTools overlay intercepted the pointer move; otherwise <see langword="false"/>.</returns>
    public bool HandlePointerMove(MacWindowRoot root, MacPoint position)
    {
        if (root == null || !IsFinitePoint(position))
            return false;

        if (IsOpen)
        {
            EnsureLayoutMetrics(root);
            if (!PanelBounds.IsEmpty && PanelBounds.Contains(position))
            {
                if (HoveredElement != null)
                    HoveredElement = null;

                UpdatePanelHoverState(position);
                return true;
            }
        }

        ClearPanelHoverState();

        if (_isPickerMode)
        {
            MacElement? hit = root.HitTest(position);
            if (!ReferenceEquals(HoveredElement, hit))
            {
                HoveredElement = hit;
                RaiseStateChanged();
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Processes pointer button presses for toolbar toggles, tab switching, visual tree row selection,
    /// event clearing, and interactive canvas element picking.
    /// </summary>
    /// <param name="root">Owning <see cref="MacWindowRoot"/>.</param>
    /// <param name="position">Pointer position in window DIP coordinates.</param>
    /// <param name="button">Pressed mouse button.</param>
    /// <returns><see langword="true"/> if the DevTools overlay consumed the pointer press; otherwise <see langword="false"/>.</returns>
    public bool HandlePointerDown(MacWindowRoot root, MacPoint position, MacPointerButton button)
    {
        if (root == null || !IsFinitePoint(position))
            return false;

        if (IsOpen)
        {
            EnsureLayoutMetrics(root);
            if (!PanelBounds.IsEmpty && PanelBounds.Contains(position))
            {
                _pointerCapturedInPanel = true;
                if (button == MacPointerButton.Left)
                {
                    HandlePanelLeftClick(root, position);
                }

                return true;
            }
        }

        if (_isPickerMode)
        {
            if (button == MacPointerButton.Left)
            {
                MacElement? picked = root.HitTest(position);
                bool selectionChanged = !ReferenceEquals(SelectedElement, picked);
                HoveredElement = null;
                _isPickerMode = false;
                _activeTab = MacDevToolsTab.Properties;
                _hoveredRowIndex = -1;
                SelectElement(picked);
                if (IsOpen && LastVisualTree.Count == 0)
                    RefreshVisualTreeSnapshot(root);

                if (!selectionChanged)
                    RaiseStateChanged();
                return true;
            }

            if (button == MacPointerButton.Right)
            {
                IsPickerMode = false;
                return true;
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Processes pointer button releases associated with DevTools panel interaction or element picking.
    /// </summary>
    /// <param name="root">Owning <see cref="MacWindowRoot"/>.</param>
    /// <param name="position">Pointer position in window DIP coordinates.</param>
    /// <param name="button">Released mouse button.</param>
    /// <returns><see langword="true"/> if the DevTools overlay consumed the pointer release; otherwise <see langword="false"/>.</returns>
    public bool HandlePointerUp(MacWindowRoot root, MacPoint position, MacPointerButton button)
    {
        if (root == null)
            return false;

        if (_pointerCapturedInPanel)
        {
            _pointerCapturedInPanel = false;
            return true;
        }

        if (!IsFinitePoint(position))
            return _isPickerMode;

        if (IsOpen)
        {
            EnsureLayoutMetrics(root);
            if (!PanelBounds.IsEmpty && PanelBounds.Contains(position))
                return true;
        }

        return _isPickerMode;
    }

    /// <summary>
    /// Processes mouse wheel / trackpad scrolling inside <see cref="PanelBounds"/> to scroll the active tab list.
    /// </summary>
    /// <param name="root">Owning <see cref="MacWindowRoot"/>.</param>
    /// <param name="position">Pointer position in window DIP coordinates.</param>
    /// <param name="deltaX">Horizontal scroll wheel delta.</param>
    /// <param name="deltaY">Vertical scroll wheel delta (positive scrolls up, negative scrolls down).</param>
    /// <returns><see langword="true"/> if the wheel event occurred inside <see cref="PanelBounds"/> and was consumed; otherwise <see langword="false"/>.</returns>
    public bool HandlePointerWheel(MacWindowRoot root, MacPoint position, float deltaX, float deltaY)
    {
        if (root == null || !IsOpen || !IsFinitePoint(position))
            return false;

        EnsureLayoutMetrics(root);
        if (PanelBounds.IsEmpty || !PanelBounds.Contains(position))
            return false;

        EnsureActiveTabData(root);

        int tabIndex = GetTabIndex(_activeTab);
        float maxScroll = ComputeMaxScrollOffset(_activeTab, _bodyRect.Height);

        _ = deltaX;
        float effectiveDeltaY = IsFinite(deltaY) ? deltaY : 0f;

        if (Math.Abs(effectiveDeltaY) > 0.0001f && maxScroll > 0f)
        {
            float nextOffset = MathHelper.Clamp(
                _scrollOffsets[tabIndex] - effectiveDeltaY * ScrollWheelStep,
                0f,
                maxScroll);

            if (!MathHelper.Approximately(_scrollOffsets[tabIndex], nextOffset))
            {
                _scrollOffsets[tabIndex] = nextOffset;
                RaiseStateChanged();
            }
        }

        return true;
    }

    /// <summary>
    /// Renders all active DevTools overlays (dirty-rect heatmap, layout bounds and picker highlights,
    /// floating Liquid Glass Performance HUD, and docked inspector panel) with strictly balanced
    /// <see cref="IMacCanvas.Save"/> / <see cref="IMacCanvas.Restore"/> calls.
    /// </summary>
    /// <param name="canvas">Target drawing canvas.</param>
    /// <param name="root">Owning <see cref="MacWindowRoot"/>.</param>
    /// <param name="viewportBounds">Window viewport rectangle in logical DIP coordinates.</param>
    /// <param name="theme">Active <see cref="MacTheme"/> used to harmonize Light/Dark Sequoia and Liquid Glass visuals.</param>
    public void Render(IMacCanvas canvas, MacWindowRoot root, MacRect viewportBounds, MacTheme theme)
    {
        if (canvas == null || root == null)
            return;

        if (viewportBounds.IsEmpty || !IsFiniteRect(viewportBounds))
        {
            PanelBounds = MacRect.Empty;
            return;
        }

        _lastViewportBounds = viewportBounds;
        if (!HasVisualOverlay)
        {
            PanelBounds = MacRect.Empty;
            return;
        }

        MacTheme effectiveTheme = theme ?? root.Theme;

        if (IsOpen)
        {
            UpdateLayoutMetrics(viewportBounds);
            RefreshLiveDataForRender(root);
        }
        else
        {
            PanelBounds = MacRect.Empty;
        }

        canvas.Save();
        try
        {
            canvas.ClipRect(viewportBounds);

            // 1. Dirty-Rect Heatmap (translucent amber-to-crimson overlays weighted by intensity)
            if (_showDirtyRectHeatmap)
            {
                RenderDirtyRectHeatmap(canvas, viewportBounds);
            }

            // 2. Layout Bounds & Active Element Highlight (cyan content box + coral margin + floating dimension badge)
            if (_showLayoutBounds)
            {
                RenderLayoutBoundsOverlay(canvas, root, viewportBounds, effectiveTheme);
            }

            if (IsOpen || _isPickerMode || _showLayoutBounds)
            {
                RenderSelectionAndHoverHighlights(canvas, viewportBounds, effectiveTheme);
            }

            // 3. Floating Apple Liquid Glass Performance HUD pill at top-left
            if (_showPerformanceHud)
            {
                RenderPerformanceHud(canvas, root, viewportBounds, effectiveTheme);
            }

            // 4. Docked macOS Sequoia / Liquid Glass DevTools Inspector Panel
            if (IsOpen && !PanelBounds.IsEmpty)
            {
                RenderDockedPanel(canvas, root, effectiveTheme);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    // -------------------------------------------------------------------------
    // Snapshot & Layout Helpers
    // -------------------------------------------------------------------------

    private bool ClearTransientStateCore(bool clearViewportBounds)
    {
        bool hadTransient =
            _isPickerMode ||
            HoveredElement != null ||
            SelectedElement != null ||
            LastVisualTree.Count > 0 ||
            LastInspectedProperties.Count > 0 ||
            LastAccessibilityTree.Count > 0 ||
            _collapsedElements.Count > 0 ||
            _selectedA11yRuntimeId != 0 ||
            _hoveredToolbarButton != ToolbarButtonId.None ||
            _hoveredTab.HasValue ||
            _hoveredRowIndex != -1 ||
            _pointerCapturedInPanel ||
            !PanelBounds.IsEmpty;

        _isPickerMode = false;
        HoveredElement = null;
        SelectedElement = null;
        LastVisualTree = Array.Empty<MacDevToolsVisualNode>();
        LastInspectedProperties = Array.Empty<MacDevToolsPropertyRow>();
        LastAccessibilityTree = Array.Empty<MacDevToolsA11yRow>();
        _collapsedElements.Clear();
        _selectedA11yRuntimeId = 0;

        _hoveredToolbarButton = ToolbarButtonId.None;
        _hoveredTab = null;
        _hoveredRowIndex = -1;
        _pointerCapturedInPanel = false;

        ResetPanelLayoutRects();
        Array.Clear(_scrollOffsets, 0, _scrollOffsets.Length);

        if (clearViewportBounds)
            _lastViewportBounds = MacRect.Empty;

        return hadTransient;
    }

    private void ResetPanelLayoutRects()
    {
        PanelBounds = MacRect.Empty;
        _headerRect = MacRect.Empty;
        _tabBarRect = MacRect.Empty;
        _bodyRect = MacRect.Empty;
        _footerRect = MacRect.Empty;
        _eventsClearButtonRect = MacRect.Empty;
        Array.Clear(_toolbarButtonRects, 0, _toolbarButtonRects.Length);
        Array.Clear(_tabPillRects, 0, _tabPillRects.Length);
    }

    private void RefreshVisualTreeSnapshot(MacWindowRoot root)
    {
        if (_collapsedElements.Count > 0)
            PruneDetachedCollapsedElements(root);

        LastVisualTree = MacDevToolsInspector.FlattenVisualTree(
            root,
            searchFilter: null,
            collapsed: _collapsedElements.Count > 0 ? _collapsedElements : null);
    }

    private void PruneDetachedCollapsedElements(MacWindowRoot root)
    {
        List<MacElement>? stale = null;
        foreach (MacElement candidate in _collapsedElements)
        {
            if (!IsElementAttachedToRoot(root, candidate))
            {
                stale ??= new List<MacElement>(4);
                stale.Add(candidate);
            }
        }

        if (stale != null)
        {
            for (int i = 0; i < stale.Count; i++)
            {
                _collapsedElements.Remove(stale[i]);
            }
        }
    }

    private static bool IsElementAttachedToRoot(MacWindowRoot root, MacElement candidate)
    {
        if (ReferenceEquals(candidate, root))
            return true;

        MacElement? cursor = candidate.Parent;
        int steps = 0;
        while (cursor != null && steps < MacDevToolsInspector.MaxTraversalDepth)
        {
            if (ReferenceEquals(cursor, root))
                return true;

            cursor = cursor.Parent;
            steps++;
        }

        IReadOnlyList<MacPopupEntry> popupEntries = root.PopupLayer.Entries;
        for (int i = 0; i < popupEntries.Count; i++)
        {
            MacPopupEntry? entry = popupEntries[i];
            MacElement? popupContent = entry?.Content;
            if (popupContent == null)
                continue;

            if (ReferenceEquals(popupContent, candidate))
                return true;

            cursor = candidate.Parent;
            steps = 0;
            while (cursor != null && steps < MacDevToolsInspector.MaxTraversalDepth)
            {
                if (ReferenceEquals(cursor, popupContent))
                    return true;

                cursor = cursor.Parent;
                steps++;
            }
        }

        return false;
    }

    private void RefreshLiveDataForRender(MacWindowRoot root)
    {
        if (_activeTab == MacDevToolsTab.VisualTree || LastVisualTree.Count == 0)
            RefreshVisualTreeSnapshot(root);

        MacElement? selected = SelectedElement;
        if (selected != null)
            LastInspectedProperties = MacDevToolsInspector.ExtractProperties(selected);
        else if (LastInspectedProperties.Count > 0)
            LastInspectedProperties = Array.Empty<MacDevToolsPropertyRow>();

        if (_activeTab == MacDevToolsTab.Accessibility || LastAccessibilityTree.Count == 0)
            LastAccessibilityTree = MacDevToolsInspector.BuildAccessibilityPreview(root);
    }

    private void EnsureActiveTabData(MacWindowRoot root)
    {
        switch (_activeTab)
        {
            case MacDevToolsTab.VisualTree:
                if (LastVisualTree.Count == 0)
                    RefreshVisualTreeSnapshot(root);
                break;

            case MacDevToolsTab.Properties:
            {
                MacElement? selected = SelectedElement;
                if (selected != null && LastInspectedProperties.Count == 0)
                    LastInspectedProperties = MacDevToolsInspector.ExtractProperties(selected);
                break;
            }

            case MacDevToolsTab.Accessibility:
                if (LastAccessibilityTree.Count == 0)
                    LastAccessibilityTree = MacDevToolsInspector.BuildAccessibilityPreview(root);
                break;
        }
    }

    private MacRect ResolveViewportBounds(MacWindowRoot root)
    {
        if (!root.Bounds.IsEmpty && IsFiniteRect(root.Bounds))
            return root.Bounds;

        return _lastViewportBounds;
    }

    private void EnsureLayoutMetrics(MacWindowRoot root)
    {
        MacRect viewport = ResolveViewportBounds(root);
        if (!viewport.IsEmpty)
            UpdateLayoutMetrics(viewport);
    }

    private void UpdateLayoutMetrics(MacRect viewportBounds)
    {
        if (!IsOpen || viewportBounds.IsEmpty || !IsFiniteRect(viewportBounds))
        {
            ResetPanelLayoutRects();
            return;
        }

        float requestedSize = IsFinite(Options.PanelWidth) && Options.PanelWidth > 0f
            ? Options.PanelWidth
            : 360f;

        if (Options.DockPosition == MacDevToolsDockPosition.Bottom)
        {
            float minH = Math.Min(180f, viewportBounds.Height);
            float maxH = Math.Max(minH, viewportBounds.Height * 0.68f);
            float panelH = MathHelper.Clamp(requestedSize, minH, Math.Min(maxH, viewportBounds.Height));
            PanelBounds = new MacRect(
                viewportBounds.X,
                viewportBounds.Bottom - panelH,
                viewportBounds.Width,
                panelH);
        }
        else
        {
            float minW = Math.Min(260f, viewportBounds.Width);
            float maxW = Math.Max(minW, viewportBounds.Width * 0.72f);
            float panelW = MathHelper.Clamp(requestedSize, minW, Math.Min(maxW, viewportBounds.Width));
            PanelBounds = new MacRect(
                viewportBounds.Right - panelW,
                viewportBounds.Y,
                panelW,
                viewportBounds.Height);
        }

        _headerRect = new MacRect(PanelBounds.X, PanelBounds.Y, PanelBounds.Width, Math.Min(HeaderHeight, PanelBounds.Height));
        float tabY = _headerRect.Bottom;
        float tabH = Math.Min(TabBarHeight, Math.Max(0f, PanelBounds.Bottom - tabY));
        _tabBarRect = new MacRect(PanelBounds.X, tabY, PanelBounds.Width, tabH);

        float footerH = PanelBounds.Height >= HeaderHeight + TabBarHeight + FooterHeight + 24f ? FooterHeight : 0f;
        _footerRect = footerH > 0f
            ? new MacRect(PanelBounds.X, PanelBounds.Bottom - footerH, PanelBounds.Width, footerH)
            : MacRect.Empty;

        float bodyTop = _tabBarRect.Bottom;
        float bodyHeight = Math.Max(0f, PanelBounds.Bottom - footerH - bodyTop);
        _bodyRect = new MacRect(PanelBounds.X, bodyTop, PanelBounds.Width, bodyHeight);

        // Toolbar buttons right-to-left inside header: Close, HUD, Heatmap, Bounds, Picker
        float btnH = Math.Min(22f, Math.Max(0f, _headerRect.Height));
        float btnY = _headerRect.Y + (_headerRect.Height - btnH) * 0.5f;
        float rightCursor = _headerRect.Right - 8f;
        const float btnGap = 4f;
        for (int i = ToolbarButtonCount - 1; i >= 0; i--)
        {
            float bw = ToolbarWidths[i];
            float bx = rightCursor - bw;
            _toolbarButtonRects[i] = btnH > 0f ? new MacRect(bx, btnY, bw, btnH) : MacRect.Empty;
            rightCursor = bx - btnGap;
        }

        // 5 evenly spaced tab pills inside tab bar
        MacRect stripInner = new(
            _tabBarRect.X + 10f,
            _tabBarRect.Y + 4f,
            Math.Max(0f, _tabBarRect.Width - 20f),
            Math.Max(0f, _tabBarRect.Height - 8f));
        float pillW = stripInner.Width > 0f ? stripInner.Width / TabCount : 0f;
        for (int i = 0; i < TabCount; i++)
        {
            _tabPillRects[i] = new MacRect(
                stripInner.X + i * pillW,
                stripInner.Y,
                pillW,
                stripInner.Height);
        }

        // Events clear button inside top-right of events subheader
        float clearW = 46f;
        float clearH = 18f;
        _eventsClearButtonRect = !_bodyRect.IsEmpty && _bodyRect.Height >= clearH && _bodyRect.Width >= clearW + 12f
            ? new MacRect(
                _bodyRect.Right - clearW - 10f,
                _bodyRect.Y + (EventHeaderHeight - clearH) * 0.5f,
                clearW,
                clearH)
            : MacRect.Empty;
    }

    // -------------------------------------------------------------------------
    // Panel Input Handling
    // -------------------------------------------------------------------------

    private void UpdatePanelHoverState(MacPoint position)
    {
        ToolbarButtonId nextBtn = HitTestToolbarButton(position);
        MacDevToolsTab? nextTab = HitTestTabPill(position);
        int nextRow = HitTestBodyRow(position);

        if (nextBtn != _hoveredToolbarButton ||
            nextTab != _hoveredTab ||
            nextRow != _hoveredRowIndex)
        {
            _hoveredToolbarButton = nextBtn;
            _hoveredTab = nextTab;
            _hoveredRowIndex = nextRow;
        }
    }

    private void ClearPanelHoverState()
    {
        _hoveredToolbarButton = ToolbarButtonId.None;
        _hoveredTab = null;
        _hoveredRowIndex = -1;
    }

    private void HandlePanelLeftClick(MacWindowRoot root, MacPoint position)
    {
        ToolbarButtonId hitBtn = HitTestToolbarButton(position);
        if (hitBtn != ToolbarButtonId.None)
        {
            switch (hitBtn)
            {
                case ToolbarButtonId.Picker:
                    TogglePickerMode();
                    break;
                case ToolbarButtonId.Bounds:
                    ToggleLayoutBounds();
                    break;
                case ToolbarButtonId.Heatmap:
                    ToggleDirtyRectHeatmap();
                    break;
                case ToolbarButtonId.Hud:
                    TogglePerformanceHud();
                    break;
                case ToolbarButtonId.Close:
                    Close();
                    break;
            }

            return;
        }

        MacDevToolsTab? hitTab = HitTestTabPill(position);
        if (hitTab.HasValue)
        {
            ActiveTab = hitTab.Value;
            RefreshSnapshot(root);
            return;
        }

        if (_bodyRect.IsEmpty || !_bodyRect.Contains(position))
            return;

        if (_activeTab == MacDevToolsTab.VisualTree)
        {
            if (LastVisualTree.Count == 0)
                RefreshVisualTreeSnapshot(root);

            int rowIndex = HitTestVisualTreeRow(position);
            if (rowIndex >= 0 && rowIndex < LastVisualTree.Count)
            {
                MacDevToolsVisualNode node = LastVisualTree[rowIndex];
                float indent = Math.Min(node.Depth, 12) * 12f + 8f;
                float chevronLeft = _bodyRect.X + indent - 2f;
                float chevronRight = chevronLeft + 14f;

                bool clickedChevron = node.ChildCount > 0 &&
                                      position.X >= chevronLeft &&
                                      position.X <= chevronRight &&
                                      ReferenceEquals(SelectedElement, node.Element);

                SelectElement(node.Element);

                if (clickedChevron)
                {
                    if (!_collapsedElements.Add(node.Element))
                        _collapsedElements.Remove(node.Element);
                    RefreshVisualTreeSnapshot(root);
                    RaiseStateChanged();
                }
            }

            return;
        }

        if (_activeTab == MacDevToolsTab.Events)
        {
            if (!_eventsClearButtonRect.IsEmpty && _eventsClearButtonRect.Contains(position))
            {
                Telemetry.ClearEvents();
                _scrollOffsets[(int)MacDevToolsTab.Events] = 0f;
                RaiseStateChanged();
            }

            return;
        }

        if (_activeTab == MacDevToolsTab.Accessibility)
        {
            if (LastAccessibilityTree.Count == 0)
                LastAccessibilityTree = MacDevToolsInspector.BuildAccessibilityPreview(root);

            int rowIndex = HitTestA11yRow(position);
            if (rowIndex >= 0 && rowIndex < LastAccessibilityTree.Count)
            {
                _selectedA11yRuntimeId = LastAccessibilityTree[rowIndex].Node.RuntimeId;
                RaiseStateChanged();
            }
        }
    }

    private ToolbarButtonId HitTestToolbarButton(MacPoint position)
    {
        for (int i = 0; i < ToolbarButtonCount; i++)
        {
            if (!_toolbarButtonRects[i].IsEmpty && _toolbarButtonRects[i].Contains(position))
                return (ToolbarButtonId)i;
        }

        return ToolbarButtonId.None;
    }

    private MacDevToolsTab? HitTestTabPill(MacPoint position)
    {
        for (int i = 0; i < TabCount; i++)
        {
            if (!_tabPillRects[i].IsEmpty && _tabPillRects[i].Contains(position))
                return AllTabs[i];
        }

        return null;
    }

    private int HitTestBodyRow(MacPoint position)
    {
        if (_bodyRect.IsEmpty || !_bodyRect.Contains(position))
            return -1;

        return _activeTab switch
        {
            MacDevToolsTab.VisualTree => HitTestVisualTreeRow(position),
            MacDevToolsTab.Accessibility => HitTestA11yRow(position),
            _ => -1
        };
    }

    private int HitTestVisualTreeRow(MacPoint position)
    {
        float scroll = _scrollOffsets[(int)MacDevToolsTab.VisualTree];
        float localY = (position.Y - _bodyRect.Y - 4f) + scroll;
        if (localY < 0f)
            return -1;

        int index = (int)Math.Floor(localY / VisualTreeRowHeight);
        return index >= 0 && index < LastVisualTree.Count ? index : -1;
    }

    private int HitTestA11yRow(MacPoint position)
    {
        float listTop = _bodyRect.Y + A11yHeaderHeight;
        if (position.Y < listTop)
            return -1;

        float scroll = _scrollOffsets[(int)MacDevToolsTab.Accessibility];
        float localY = (position.Y - listTop) + scroll;
        if (localY < 0f)
            return -1;

        int index = (int)Math.Floor(localY / A11yRowHeight);
        return index >= 0 && index < LastAccessibilityTree.Count ? index : -1;
    }

    // -------------------------------------------------------------------------
    // Layer 1: Dirty-Rect Heatmap
    // -------------------------------------------------------------------------

    private void RenderDirtyRectHeatmap(IMacCanvas canvas, MacRect viewportBounds)
    {
        IReadOnlyList<MacDevToolsDirtyRectEntry> entries = Telemetry.DirtyRects;
        if (entries.Count == 0)
            return;

        MacColor amber = MacColor.FromRgb(255, 168, 24);
        MacColor crimson = MacColor.FromRgb(255, 45, 85);

        MacTextStyle? badgeStyle = null;

        for (int i = 0; i < entries.Count; i++)
        {
            MacDevToolsDirtyRectEntry entry = entries[i];
            float intensity = entry.Intensity;
            if (intensity <= 0.01f || entry.Bounds.IsEmpty || !IsFiniteRect(entry.Bounds))
                continue;

            MacRect drawRect = entry.Bounds.Intersect(viewportBounds);
            if (drawRect.IsEmpty)
                continue;

            double heatT = MathHelper.Clamp(
                intensity * 0.65 + Math.Min(Math.Max(0, entry.HitCount - 1), 5) * 0.07,
                0.0,
                1.0);
            MacColor heatColor = MacColor.Lerp(amber, crimson, heatT);
            MacColor fillColor = heatColor.WithOpacity(0.10 + 0.26 * intensity);
            MacColor strokeColor = heatColor.WithOpacity(0.38 + 0.54 * intensity);

            canvas.DrawRect(drawRect, new MacSolidBrush(fillColor), strokeColor, strokeWidth: 1f);

            if (entry.HitCount > 1 && drawRect.Width >= 34f && drawRect.Height >= 18f)
            {
                badgeStyle ??= new MacTextStyle(
                    MacTheme.DefaultMonospaceFontFamily,
                    9.5f,
                    MacFontWeight.SemiBold,
                    Color: MacColor.White,
                    Alignment: MacTextAlignment.Center,
                    VerticalAlignment: MacVerticalAlignment.Center,
                    Trimming: MacTextTrimming.None);

                string hitLabel = string.Format(CultureInfo.InvariantCulture, "\u00D7{0}", entry.HitCount);
                float pillW = Math.Min(drawRect.Width - 6f, Math.Max(22f, hitLabel.Length * 6.5f + 8f));
                MacRect pillRect = new(drawRect.Right - pillW - 3f, drawRect.Top + 3f, pillW, 14f);
                canvas.DrawRoundRect(
                    pillRect,
                    new MacCornerRadius(4f),
                    new MacSolidBrush(heatColor.WithOpacity(0.85 * intensity)),
                    stroke: null,
                    squircle: true);
                canvas.DrawText(hitLabel, pillRect, badgeStyle);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Layer 2: Layout Bounds & Element Selection / Picker Highlight
    // -------------------------------------------------------------------------

    private void RenderLayoutBoundsOverlay(
        IMacCanvas canvas,
        MacWindowRoot root,
        MacRect viewportBounds,
        MacTheme theme)
    {
        MacColor strokeColor = MacColor.FromRgba(10, 180, 255, theme.IsDark ? 0.44 : 0.52);
        MacColor fillColor = MacColor.FromRgba(10, 180, 255, 0.04);
        MacColor marginColor = MacColor.FromRgba(255, 114, 94, 0.16);
        MacSolidBrush fillBrush = new(fillColor);
        MacSolidBrush marginBrush = new(marginColor);

        var visited = new HashSet<MacElement>(ReferenceComparer<MacElement>.Instance);
        var stack = new Stack<LayoutBoundsFrame>(32);
        stack.Push(new LayoutBoundsFrame(root, 0));

        int drawn = 0;
        while (stack.Count > 0 &&
               drawn < MaxLayoutBoundRects &&
               visited.Count < MacDevToolsInspector.MaxVisitedNodes)
        {
            LayoutBoundsFrame frame = stack.Pop();
            MacElement element = frame.Element;
            if (!element.IsVisible || !visited.Add(element))
                continue;

            if (element is not MacWindowRoot)
            {
                MacRect wb = ComputeWindowBounds(element);
                if (!wb.IsEmpty && wb.IntersectsWith(viewportBounds))
                {
                    DrawMarginStrips(canvas, wb, element.Margin, marginBrush, outerBorder: null);
                    canvas.DrawRect(wb, fillBrush, strokeColor, strokeWidth: 1f);
                    drawn++;
                    if (drawn >= MaxLayoutBoundRects)
                        break;
                }
            }

            if (frame.Depth >= MacDevToolsInspector.MaxTraversalDepth)
                continue;

            IReadOnlyList<MacElement> children = element.Children;
            int nextDepth = frame.Depth + 1;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                MacElement? child = children[i];
                if (child != null && child.IsVisible && !visited.Contains(child))
                    stack.Push(new LayoutBoundsFrame(child, nextDepth));
            }
        }
    }

    private void RenderSelectionAndHoverHighlights(IMacCanvas canvas, MacRect viewportBounds, MacTheme theme)
    {
        MacElement? selected = SelectedElement;
        MacElement? hovered = HoveredElement;

        if (selected != null && !ReferenceEquals(selected, hovered) && selected.IsVisible)
        {
            RenderElementHighlight(canvas, selected, viewportBounds, theme, isSelected: true);
        }

        if (hovered != null && hovered.IsVisible)
        {
            RenderElementHighlight(canvas, hovered, viewportBounds, theme, isSelected: false);
        }
    }

    private void RenderElementHighlight(
        IMacCanvas canvas,
        MacElement element,
        MacRect viewportBounds,
        MacTheme theme,
        bool isSelected)
    {
        MacRect contentBox = ComputeWindowBounds(element);
        if (contentBox.IsEmpty)
            return;

        // Coral margin overlay outside contentBox
        MacThickness margin = element.Margin;
        if (margin.Left > 0f || margin.Top > 0f || margin.Right > 0f || margin.Bottom > 0f)
        {
            MacSolidBrush coralBrush = new(MacColor.FromRgba(255, 105, 82, 0.28));
            MacColor coralBorder = MacColor.FromRgba(255, 105, 82, 0.72);
            DrawMarginStrips(canvas, contentBox, margin, coralBrush, coralBorder);
        }

        // Subtle emerald padding inset inside contentBox
        MacThickness padding = element.Padding;
        if (padding.Left > 0f || padding.Top > 0f || padding.Right > 0f || padding.Bottom > 0f)
        {
            MacSolidBrush paddingBrush = new(MacColor.FromRgba(52, 199, 89, 0.16));
            DrawPaddingStrips(canvas, contentBox, padding, paddingBrush);
        }

        // Translucent cyan content box
        MacColor contentFill = isSelected
            ? MacColor.FromRgba(10, 175, 255, 0.22)
            : MacColor.FromRgba(56, 210, 255, 0.20);
        MacColor contentStroke = isSelected
            ? MacColor.FromRgba(10, 185, 255, 0.96)
            : MacColor.FromRgba(56, 214, 255, 0.94);

        canvas.DrawRect(contentBox, new MacSolidBrush(contentFill), contentStroke, strokeWidth: 1.5f);

        // Compact floating dimension badge (e.g. "Label 120×24")
        string badgeText = FormatDimensionBadge(element, contentBox);
        MacTextStyle badgeStyle = new(
            theme.MonospaceFontFamily,
            10.5f,
            MacFontWeight.SemiBold,
            Color: MacColor.White,
            Alignment: MacTextAlignment.Center,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        MacSize measured = canvas.MeasureText(badgeText, badgeStyle);
        float textW = Math.Max(SanitizeNonNegativeFinite(measured.Width), badgeText.Length * 6.4f);
        float badgeW = Math.Min(Math.Max(56f, textW + 14f), Math.Max(56f, viewportBounds.Width - 16f));
        float badgeH = 20f;

        float maxBadgeRight = IsOpen && Options.DockPosition == MacDevToolsDockPosition.Right && !PanelBounds.IsEmpty
            ? Math.Max(viewportBounds.X + badgeW + 6f, PanelBounds.Left - 6f)
            : viewportBounds.Right - 6f;

        float badgeX = MathHelper.Clamp(contentBox.Left, viewportBounds.X + 6f, Math.Max(viewportBounds.X + 6f, maxBadgeRight - badgeW));
        float badgeY = contentBox.Top - badgeH - 4f;
        if (badgeY < viewportBounds.Y + 4f)
            badgeY = contentBox.Bottom + 4f;
        if (badgeY + badgeH > viewportBounds.Bottom - 4f)
            badgeY = Math.Max(viewportBounds.Y + 4f, contentBox.Top + 4f);

        MacRect badgeRect = new(badgeX, badgeY, badgeW, badgeH);
        MacCornerRadius badgeCorner = new(6f);

        canvas.DrawShadow(
            badgeRect,
            badgeCorner,
            new MacBoxShadow(0f, 3f, 10f, 0f, MacColor.FromRgba(0, 0, 0, 0.34)),
            squircle: true);
        canvas.DrawRoundRect(
            badgeRect,
            badgeCorner,
            new MacSolidBrush(MacColor.FromRgba(18, 22, 30, 0.92)),
            contentStroke.WithOpacity(0.85),
            strokeWidth: 1f,
            squircle: true);
        canvas.DrawText(badgeText, badgeRect.Deflate(new MacThickness(6f, 0f)), badgeStyle);
    }

    private static void DrawMarginStrips(
        IMacCanvas canvas,
        MacRect contentBox,
        MacThickness margin,
        MacSolidBrush fillBrush,
        MacColor? outerBorder)
    {
        float left = SanitizeNonNegativeFinite(margin.Left);
        float top = SanitizeNonNegativeFinite(margin.Top);
        float right = SanitizeNonNegativeFinite(margin.Right);
        float bottom = SanitizeNonNegativeFinite(margin.Bottom);
        if (left <= 0f && top <= 0f && right <= 0f && bottom <= 0f)
            return;

        MacRect outer = new(
            contentBox.X - left,
            contentBox.Y - top,
            contentBox.Width + left + right,
            contentBox.Height + top + bottom);
        if (!IsFiniteRect(outer))
            return;

        if (top > 0f)
            canvas.DrawRect(new MacRect(outer.X, outer.Y, outer.Width, top), fillBrush);
        if (bottom > 0f)
            canvas.DrawRect(new MacRect(outer.X, contentBox.Bottom, outer.Width, bottom), fillBrush);
        if (left > 0f)
            canvas.DrawRect(new MacRect(outer.X, contentBox.Top, left, contentBox.Height), fillBrush);
        if (right > 0f)
            canvas.DrawRect(new MacRect(contentBox.Right, contentBox.Top, right, contentBox.Height), fillBrush);

        if (outerBorder.HasValue)
            canvas.DrawRect(outer, fill: null, stroke: outerBorder.Value, strokeWidth: 1f);
    }

    private static void DrawPaddingStrips(
        IMacCanvas canvas,
        MacRect contentBox,
        MacThickness padding,
        MacSolidBrush fillBrush)
    {
        float left = MathHelper.Clamp(SanitizeNonNegativeFinite(padding.Left), 0f, contentBox.Width);
        float top = MathHelper.Clamp(SanitizeNonNegativeFinite(padding.Top), 0f, contentBox.Height);
        float right = MathHelper.Clamp(SanitizeNonNegativeFinite(padding.Right), 0f, Math.Max(0f, contentBox.Width - left));
        float bottom = MathHelper.Clamp(SanitizeNonNegativeFinite(padding.Bottom), 0f, Math.Max(0f, contentBox.Height - top));
        if (left <= 0f && top <= 0f && right <= 0f && bottom <= 0f)
            return;

        float innerH = Math.Max(0f, contentBox.Height - top - bottom);
        if (top > 0f)
            canvas.DrawRect(new MacRect(contentBox.X, contentBox.Y, contentBox.Width, top), fillBrush);
        if (bottom > 0f)
            canvas.DrawRect(new MacRect(contentBox.X, contentBox.Bottom - bottom, contentBox.Width, bottom), fillBrush);
        if (left > 0f && innerH > 0f)
            canvas.DrawRect(new MacRect(contentBox.X, contentBox.Y + top, left, innerH), fillBrush);
        if (right > 0f && innerH > 0f)
            canvas.DrawRect(new MacRect(contentBox.Right - right, contentBox.Y + top, right, innerH), fillBrush);
    }

    private static string FormatDimensionBadge(MacElement element, MacRect box)
    {
        string typeName = MacDevToolsInspector.FormatTypeName(element);
        string shortType = typeName.Length > 3 && typeName.StartsWith("Mac", StringComparison.Ordinal)
            ? typeName.Substring(3)
            : typeName;

        string sizeText = string.Format(
            CultureInfo.InvariantCulture,
            "{0:0}\u00D7{1:0}",
            Math.Round(box.Width),
            Math.Round(box.Height));

        if (!string.IsNullOrWhiteSpace(element.Name))
        {
            string trimmedName = TrimSingleLine(element.Name!.Trim(), 18);
            return string.Format(CultureInfo.InvariantCulture, "{0}#{1} {2}", shortType, trimmedName, sizeText);
        }

        return string.Format(CultureInfo.InvariantCulture, "{0} {1}", shortType, sizeText);
    }

    // -------------------------------------------------------------------------
    // Layer 3: Floating Frosted Apple Liquid Glass Performance HUD
    // -------------------------------------------------------------------------

    private void RenderPerformanceHud(
        IMacCanvas canvas,
        MacWindowRoot root,
        MacRect viewportBounds,
        MacTheme theme)
    {
        float topOffset = root.TitleBar.IsVisible &&
                          !root.TitleBar.Bounds.IsEmpty &&
                          IsFiniteRect(root.TitleBar.Bounds)
            ? Math.Max(viewportBounds.Y + 12f, root.TitleBar.Bounds.Bottom + 8f)
            : viewportBounds.Y + 12f;

        float availableW = Math.Max(180f, viewportBounds.Width - 24f);
        float hudW = Math.Min(312f, availableW);
        float hudH = 72f;
        MacRect hudRect = new(viewportBounds.X + 12f, topOffset, hudW, hudH);
        MacCornerRadius corner = new(14f);

        MacBoxShadow shadow = new(
            0f,
            8f,
            24f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.50 : 0.18));
        MacBackdropBlurStyle hudGlass = theme.IsDark
            ? new MacBackdropBlurStyle(
                BlurRadius: 34f,
                TintColor: MacColor.FromRgba(26, 29, 36, 0.80),
                SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.24),
                BorderThickness: 1f,
                NoiseOpacity: 0.025f,
                TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.34))
            : new MacBackdropBlurStyle(
                BlurRadius: 34f,
                TintColor: MacColor.FromRgba(250, 251, 254, 0.84),
                SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.86),
                BorderThickness: 1f,
                NoiseOpacity: 0.02f,
                TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.96));

        canvas.DrawShadow(hudRect, corner, shadow, squircle: true);
        canvas.DrawBackdropBlur(hudRect, corner, hudGlass, squircle: true);
        canvas.DrawRoundRect(
            hudRect,
            corner,
            fill: null,
            stroke: theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.18) : MacColor.FromRgba(0, 0, 0, 0.12),
            strokeWidth: 1f,
            squircle: true);

        ResolveLivePerformanceMetrics(root, out double fps, out double avgMs, out double p95Ms, out double managedMb);

        MacRect inner = hudRect.Deflate(new MacThickness(12f, 8f));
        MacColor statusColor = ResolveFrameTimeColor(avgMs > 0.0 ? avgMs : (fps > 0.0 ? 1000.0 / fps : 0.0));

        // Status indicator dot
        canvas.DrawEllipse(
            new MacRect(inner.X, inner.Y + 5f, 7f, 7f),
            new MacSolidBrush(statusColor));

        MacTextStyle fpsStyle = new(
            theme.MonospaceFontFamily,
            12f,
            MacFontWeight.Bold,
            Color: theme.LabelColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.None);

        MacTextStyle detailStyle = new(
            theme.MonospaceFontFamily,
            10f,
            MacFontWeight.Medium,
            Color: theme.SecondaryLabelColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        MacTextStyle memStyle = detailStyle with
        {
            Alignment = MacTextAlignment.End,
            Color = theme.LabelColor
        };

        string fpsText = string.Format(CultureInfo.InvariantCulture, "{0:0} FPS", fps);
        string timingText = string.Format(CultureInfo.InvariantCulture, "Avg {0:0.1}ms \u00B7 P95 {1:0.1}ms", avgMs, p95Ms);
        string memText = string.Format(CultureInfo.InvariantCulture, "{0:0.1} MB", managedMb);

        float row1H = 18f;
        canvas.DrawText(fpsText, new MacRect(inner.X + 12f, inner.Y, 64f, row1H), fpsStyle);
        canvas.DrawText(timingText, new MacRect(inner.X + 76f, inner.Y, Math.Max(0f, inner.Width - 134f), row1H), detailStyle);
        canvas.DrawText(memText, new MacRect(inner.Right - 58f, inner.Y, 58f, row1H), memStyle);

        // Mini frame-time bar sparkline
        MacRect sparkRect = new(inner.X, inner.Y + row1H + 6f, inner.Width, Math.Max(14f, inner.Height - row1H - 6f));
        RenderFrameSparkline(canvas, sparkRect, theme, maxBars: 48, showReferenceLabels: false);
    }

    private void RenderFrameSparkline(
        IMacCanvas canvas,
        MacRect sparkRect,
        MacTheme theme,
        int maxBars,
        bool showReferenceLabels)
    {
        if (sparkRect.IsEmpty || !IsFiniteRect(sparkRect))
            return;

        MacCornerRadius trackCorner = new(6f);
        MacColor trackFill = theme.IsDark
            ? MacColor.FromRgba(0, 0, 0, 0.28)
            : MacColor.FromRgba(0, 0, 0, 0.06);
        canvas.DrawRoundRect(sparkRect, trackCorner, new MacSolidBrush(trackFill), stroke: null, squircle: true);

        IReadOnlyList<MacDevToolsFrameSample> samples = Telemetry.FrameSamples;
        int totalSamples = samples.Count;
        if (totalSamples == 0)
        {
            MacTextStyle emptyStyle = new(
                theme.FontFamily,
                9.5f,
                MacFontWeight.Regular,
                Color: theme.TertiaryLabelColor,
                Alignment: MacTextAlignment.Center,
                VerticalAlignment: MacVerticalAlignment.Center);
            canvas.DrawText("Awaiting frame samples\u2026", sparkRect, emptyStyle);
            return;
        }

        int count = Math.Min(totalSamples, Math.Max(1, maxBars));
        int startIndex = totalSamples - count;
        double maxMs = 16.67;
        for (int i = startIndex; i < totalSamples; i++)
        {
            double ms = SanitizeNonNegativeFinite(samples[i].FrameTimeMs);
            if (ms > maxMs)
                maxMs = ms;
        }

        double scaleMaxMs = Math.Min(100.0, Math.Max(16.67, maxMs * 1.15));
        MacRect plot = sparkRect.Deflate(new MacThickness(4f, 3f));
        if (plot.IsEmpty)
            return;

        // 16.67ms (60fps) reference guide line
        float guide60Y = plot.Bottom - (float)MathHelper.Clamp(16.67 / scaleMaxMs, 0.0, 1.0) * plot.Height;
        canvas.DrawLine(
            new MacPoint(plot.Left, guide60Y),
            new MacPoint(plot.Right, guide60Y),
            theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.14) : MacColor.FromRgba(0, 0, 0, 0.12),
            strokeWidth: 0.75f,
            roundCap: false);

        float slotW = plot.Width / Math.Max(1, maxBars);
        float barW = Math.Max(1.5f, slotW - 1.2f);
        float rightEdge = plot.Right;

        for (int i = 0; i < count; i++)
        {
            MacDevToolsFrameSample sample = samples[startIndex + i];
            double sampleMs = SanitizeNonNegativeFinite(sample.FrameTimeMs);
            double ratio = MathHelper.Clamp(sampleMs / scaleMaxMs, 0.0, 1.0);
            float barH = Math.Max(2f, (float)(ratio * plot.Height));
            float barX = rightEdge - (count - i) * slotW;
            MacRect barRect = new(barX, plot.Bottom - barH, barW, barH);
            MacColor barColor = ResolveFrameTimeColor(sampleMs);
            canvas.DrawRoundRect(
                barRect,
                new MacCornerRadius(Math.Min(1.5f, barW * 0.5f)),
                new MacSolidBrush(barColor),
                stroke: null,
                squircle: false);
        }

        if (showReferenceLabels)
        {
            MacTextStyle refStyle = new(
                theme.MonospaceFontFamily,
                9f,
                MacFontWeight.Medium,
                Color: theme.TertiaryLabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Top);
            string peakLabel = string.Format(CultureInfo.InvariantCulture, "Peak {0:0.1}ms", maxMs);
            canvas.DrawText(peakLabel, new MacRect(plot.X + 2f, plot.Y, 96f, 12f), refStyle);
            canvas.DrawText(
                "16.7ms",
                new MacRect(plot.Right - 44f, Math.Max(plot.Y, guide60Y - 11f), 42f, 11f),
                refStyle with { Alignment = MacTextAlignment.End });
        }
    }

    // -------------------------------------------------------------------------
    // Layer 4: Docked macOS Sequoia / Liquid Glass Inspector Panel
    // -------------------------------------------------------------------------

    private void RenderDockedPanel(IMacCanvas canvas, MacWindowRoot root, MacTheme theme)
    {
        bool isRightDock = Options.DockPosition == MacDevToolsDockPosition.Right;

        // Soft directional dock shadow
        MacBoxShadow panelShadow = isRightDock
            ? new MacBoxShadow(-6f, 0f, 22f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.48 : 0.16))
            : new MacBoxShadow(0f, -6f, 22f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.48 : 0.16));
        canvas.DrawShadow(PanelBounds, MacCornerRadius.Zero, panelShadow, squircle: false);

        // Frosted Sequoia / Liquid Glass panel surface
        MacBackdropBlurStyle panelGlass = theme.IsDark
            ? new MacBackdropBlurStyle(
                BlurRadius: theme.IsLiquidGlass ? 36f : 24f,
                TintColor: MacColor.FromRgba(26, 28, 34, theme.IsLiquidGlass ? 0.88 : 0.94),
                SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.16),
                BorderThickness: 1f,
                NoiseOpacity: 0.02f,
                TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.18))
            : new MacBackdropBlurStyle(
                BlurRadius: theme.IsLiquidGlass ? 36f : 24f,
                TintColor: MacColor.FromRgba(248, 249, 252, theme.IsLiquidGlass ? 0.90 : 0.96),
                SpecularBorderColor: MacColor.FromRgba(0, 0, 0, 0.10),
                BorderThickness: 1f,
                NoiseOpacity: 0.015f,
                TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.85));

        canvas.DrawBackdropBlur(PanelBounds, MacCornerRadius.Zero, panelGlass, squircle: false);

        // Subtle high-legibility surface veil so text stays sharp even on software canvases
        MacColor panelVeil = theme.IsDark
            ? MacColor.FromRgba(24, 26, 32, 0.42)
            : MacColor.FromRgba(250, 251, 254, 0.46);
        canvas.DrawRect(PanelBounds, new MacSolidBrush(panelVeil));

        // Crisp 1px dock seam separator
        MacColor seamColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.16)
            : MacColor.FromRgba(0, 0, 0, 0.14);
        if (isRightDock)
        {
            canvas.DrawLine(
                new MacPoint(PanelBounds.Left + 0.5f, PanelBounds.Top),
                new MacPoint(PanelBounds.Left + 0.5f, PanelBounds.Bottom),
                seamColor,
                strokeWidth: 1f,
                roundCap: false);
        }
        else
        {
            canvas.DrawLine(
                new MacPoint(PanelBounds.Left, PanelBounds.Top + 0.5f),
                new MacPoint(PanelBounds.Right, PanelBounds.Top + 0.5f),
                seamColor,
                strokeWidth: 1f,
                roundCap: false);
        }

        canvas.Save();
        try
        {
            canvas.ClipRect(PanelBounds);

            RenderPanelHeader(canvas, theme);
            RenderTabBar(canvas, theme);
            RenderPanelBody(canvas, root, theme);
            if (!_footerRect.IsEmpty)
                RenderPanelFooter(canvas, root, theme);
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderPanelHeader(IMacCanvas canvas, MacTheme theme)
    {
        if (_headerRect.IsEmpty)
            return;

        // Header subtle tint band
        MacColor headerFill = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.03)
            : MacColor.FromRgba(0, 0, 0, 0.025);
        canvas.DrawRect(_headerRect, new MacSolidBrush(headerFill));

        // Status accent dot + "MacUI DevTools" title
        MacColor dotColor = _isPickerMode
            ? MacColor.FromRgb(10, 185, 255)
            : theme.AccentColor;
        canvas.DrawEllipse(
            new MacRect(_headerRect.X + 10f, _headerRect.CenterY - 3.5f, 7f, 7f),
            new MacSolidBrush(dotColor));

        float titleRightLimit = !_toolbarButtonRects[0].IsEmpty
            ? _toolbarButtonRects[0].Left - 6f
            : _headerRect.Right - 8f;
        float titleX = _headerRect.X + 22f;
        float titleW = Math.Max(0f, titleRightLimit - titleX);
        if (titleW > 12f)
        {
            MacTextStyle titleStyle = new(
                theme.FontFamily,
                12f,
                MacFontWeight.SemiBold,
                Color: theme.LabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.CharacterEllipsis);
            canvas.DrawText("MacUI DevTools", new MacRect(titleX, _headerRect.Y, titleW, _headerRect.Height), titleStyle);
        }

        // Toolbar pills: Pick, Box, Heat, HUD, ×
        for (int i = 0; i < ToolbarButtonCount; i++)
        {
            ToolbarButtonId id = (ToolbarButtonId)i;
            MacRect rect = _toolbarButtonRects[i];
            if (rect.IsEmpty)
                continue;
            bool isActive = id switch
            {
                ToolbarButtonId.Picker => _isPickerMode,
                ToolbarButtonId.Bounds => _showLayoutBounds,
                ToolbarButtonId.Heatmap => _showDirtyRectHeatmap,
                ToolbarButtonId.Hud => _showPerformanceHud,
                _ => false
            };
            bool isHovered = _hoveredToolbarButton == id;

            MacColor activeColor = id switch
            {
                ToolbarButtonId.Bounds => MacColor.FromRgb(10, 175, 240),
                ToolbarButtonId.Heatmap => MacColor.FromRgb(245, 118, 36),
                _ => theme.AccentColor
            };

            MacColor fill;
            MacColor textColor;
            MacColor border;

            if (id == ToolbarButtonId.Close && isHovered)
            {
                fill = theme.DestructiveColor.WithOpacity(0.88);
                textColor = MacColor.White;
                border = theme.DestructiveColor;
            }
            else if (isActive)
            {
                fill = activeColor;
                textColor = MacColor.White;
                border = activeColor.Darken(12);
            }
            else
            {
                fill = isHovered
                    ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.14) : MacColor.FromRgba(0, 0, 0, 0.09))
                    : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.07) : MacColor.FromRgba(0, 0, 0, 0.05));
                textColor = theme.LabelColor;
                border = theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.12) : MacColor.FromRgba(0, 0, 0, 0.10);
            }

            MacCornerRadius pillCorner = new(theme.IsLiquidGlass ? 7f : 5.5f);
            canvas.DrawRoundRect(rect, pillCorner, new MacSolidBrush(fill), border, strokeWidth: 0.75f, squircle: true);

            MacTextStyle pillStyle = new(
                theme.FontFamily,
                id == ToolbarButtonId.Close ? 13f : 10f,
                isActive ? MacFontWeight.SemiBold : MacFontWeight.Medium,
                Color: textColor,
                Alignment: MacTextAlignment.Center,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.None);
            canvas.DrawText(ToolbarLabels[i], rect, pillStyle);
        }
    }

    private void RenderTabBar(IMacCanvas canvas, MacTheme theme)
    {
        if (_tabBarRect.IsEmpty)
            return;

        MacRect stripBounds = new(
            _tabBarRect.X + 10f,
            _tabBarRect.Y + 4f,
            Math.Max(0f, _tabBarRect.Width - 20f),
            Math.Max(0f, _tabBarRect.Height - 8f));

        MacColor trackBg = theme.IsDark
            ? MacColor.FromRgba(0, 0, 0, 0.28)
            : MacColor.FromRgba(0, 0, 0, 0.06);
        MacCornerRadius trackCorner = new(theme.IsLiquidGlass ? 8f : 6.5f);
        canvas.DrawRoundRect(stripBounds, trackCorner, new MacSolidBrush(trackBg), stroke: null, squircle: true);

        for (int i = 0; i < TabCount; i++)
        {
            MacDevToolsTab tab = AllTabs[i];
            MacRect pill = _tabPillRects[i].Deflate(1.5f);
            bool isActive = _activeTab == tab;
            bool isHovered = _hoveredTab == tab;

            if (isActive)
            {
                MacColor activeFill = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.16)
                    : MacColor.White;
                MacColor activeBorder = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.18)
                    : MacColor.FromRgba(0, 0, 0, 0.10);
                MacCornerRadius activeCorner = new(theme.IsLiquidGlass ? 6.5f : 5f);
                canvas.DrawRoundRect(pill, activeCorner, new MacSolidBrush(activeFill), activeBorder, strokeWidth: 0.75f, squircle: true);
            }
            else if (isHovered)
            {
                MacColor hoverFill = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.07)
                    : MacColor.FromRgba(0, 0, 0, 0.04);
                canvas.DrawRoundRect(pill, new MacCornerRadius(5f), new MacSolidBrush(hoverFill), stroke: null, squircle: true);
            }

            MacTextStyle tabStyle = new(
                theme.FontFamily,
                10.5f,
                isActive ? MacFontWeight.SemiBold : MacFontWeight.Medium,
                Color: isActive ? theme.LabelColor : theme.SecondaryLabelColor,
                Alignment: MacTextAlignment.Center,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.None);
            canvas.DrawText(TabLabels[i], pill, tabStyle);
        }

        // Crisp hairline divider beneath tab bar
        canvas.DrawLine(
            new MacPoint(_tabBarRect.Left, _tabBarRect.Bottom - 0.5f),
            new MacPoint(_tabBarRect.Right, _tabBarRect.Bottom - 0.5f),
            theme.SeparatorColor,
            strokeWidth: 1f,
            roundCap: false);
    }

    private void RenderPanelBody(IMacCanvas canvas, MacWindowRoot root, MacTheme theme)
    {
        if (_bodyRect.IsEmpty)
            return;

        int tabIndex = GetTabIndex(_activeTab);
        float contentHeight = ComputeTabContentHeight(_activeTab);
        float maxScroll = Math.Max(0f, contentHeight - _bodyRect.Height);
        float currentScroll = IsFinite(_scrollOffsets[tabIndex]) ? _scrollOffsets[tabIndex] : 0f;
        _scrollOffsets[tabIndex] = MathHelper.Clamp(currentScroll, 0f, maxScroll);
        float scrollOffset = _scrollOffsets[tabIndex];

        canvas.Save();
        try
        {
            canvas.ClipRect(_bodyRect);

            switch (_activeTab)
            {
                case MacDevToolsTab.VisualTree:
                    RenderVisualTreeTab(canvas, theme, scrollOffset);
                    break;
                case MacDevToolsTab.Properties:
                    RenderPropertiesTab(canvas, theme, scrollOffset);
                    break;
                case MacDevToolsTab.Events:
                    RenderEventsTab(canvas, theme, scrollOffset);
                    break;
                case MacDevToolsTab.Accessibility:
                    RenderAccessibilityTab(canvas, theme, scrollOffset);
                    break;
                case MacDevToolsTab.Performance:
                    RenderPerformanceTab(canvas, root, theme, scrollOffset);
                    break;
            }

            if (maxScroll > 0.5f)
            {
                RenderScrollbarThumb(canvas, theme, contentHeight, scrollOffset, maxScroll);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    // -------------------------------------------------------------------------
    // Tab 1: Visual Tree
    // -------------------------------------------------------------------------

    private void RenderVisualTreeTab(IMacCanvas canvas, MacTheme theme, float scrollOffset)
    {
        IReadOnlyList<MacDevToolsVisualNode> nodes = LastVisualTree;
        if (nodes.Count == 0)
        {
            DrawEmptyState(canvas, _bodyRect, theme, "Visual tree is empty", "Attach content to the window root to inspect elements.");
            return;
        }

        int firstVisible = Math.Max(0, (int)Math.Floor((scrollOffset - 4f) / VisualTreeRowHeight));
        int lastVisible = Math.Min(nodes.Count - 1, (int)Math.Ceiling((scrollOffset + _bodyRect.Height) / VisualTreeRowHeight));

        MacTextStyle chevronStyle = new(
            theme.FontFamily,
            10f,
            MacFontWeight.Regular,
            Color: theme.TertiaryLabelColor,
            Alignment: MacTextAlignment.Center,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.None);

        MacTextStyle typeStyleBase = new(
            theme.MonospaceFontFamily,
            11f,
            MacFontWeight.SemiBold,
            Color: theme.LabelColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        MacTextStyle sizeStyleBase = new(
            theme.MonospaceFontFamily,
            9.5f,
            MacFontWeight.Regular,
            Color: theme.TertiaryLabelColor,
            Alignment: MacTextAlignment.End,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.None);

        MacColor hoverRowFill = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.06)
            : MacColor.FromRgba(0, 0, 0, 0.045);

        for (int i = firstVisible; i <= lastVisible; i++)
        {
            MacDevToolsVisualNode node = nodes[i];
            float rowY = _bodyRect.Y + 4f + i * VisualTreeRowHeight - scrollOffset;
            MacRect rowRect = new(_bodyRect.X + 4f, rowY, Math.Max(0f, _bodyRect.Width - 12f), VisualTreeRowHeight);

            bool isSelected = ReferenceEquals(node.Element, SelectedElement);
            bool isHovered = i == _hoveredRowIndex;

            if (isSelected)
            {
                canvas.DrawRoundRect(
                    rowRect,
                    new MacCornerRadius(5f),
                    new MacSolidBrush(theme.AccentColor),
                    stroke: null,
                    squircle: true);
            }
            else if (isHovered)
            {
                canvas.DrawRoundRect(
                    rowRect,
                    new MacCornerRadius(5f),
                    new MacSolidBrush(hoverRowFill),
                    stroke: null,
                    squircle: true);
            }

            float indent = Math.Min(node.Depth, 12) * 12f + 4f;
            float x = rowRect.X + indent;

            string chevron = node.ChildCount > 0
                ? (_collapsedElements.Contains(node.Element) ? "\u25B8" : "\u25BE")
                : "\u00B7";

            MacColor primaryFg = isSelected
                ? theme.AccentForegroundColor
                : (node.IsVisible ? theme.LabelColor : theme.TertiaryLabelColor);
            MacColor secondaryFg = isSelected
                ? theme.AccentForegroundColor.WithOpacity(0.84)
                : theme.SecondaryLabelColor;

            canvas.DrawText(
                chevron,
                new MacRect(x, rowRect.Y, 12f, rowRect.Height),
                chevronStyle with { Color = isSelected ? theme.AccentForegroundColor : theme.TertiaryLabelColor });

            float sizeW = 62f;
            float labelX = x + 13f;
            float labelW = Math.Max(0f, rowRect.Right - sizeW - labelX - 6f);

            string rowTitle = string.IsNullOrWhiteSpace(node.DisplayName)
                ? node.TypeName
                : string.Format(CultureInfo.InvariantCulture, "{0} #{1}", node.TypeName, node.DisplayName);

            if (node.IsFocused)
                rowTitle += " [F]";

            canvas.DrawText(
                rowTitle,
                new MacRect(labelX, rowRect.Y, labelW, rowRect.Height),
                typeStyleBase with { Color = primaryFg });

            string dimText = string.Format(
                CultureInfo.InvariantCulture,
                "{0:0}\u00D7{1:0}",
                Math.Round(node.WindowBounds.Width),
                Math.Round(node.WindowBounds.Height));
            canvas.DrawText(
                dimText,
                new MacRect(rowRect.Right - sizeW - 4f, rowRect.Y, sizeW, rowRect.Height),
                sizeStyleBase with { Color = secondaryFg });
        }
    }

    // -------------------------------------------------------------------------
    // Tab 2: Properties (Zero-Reflection)
    // -------------------------------------------------------------------------

    private void RenderPropertiesTab(IMacCanvas canvas, MacTheme theme, float scrollOffset)
    {
        MacElement? selected = SelectedElement;
        if (selected == null)
        {
            DrawEmptyState(
                canvas,
                _bodyRect,
                theme,
                "No element selected",
                "Click Pick in the header or choose a node in the Tree tab.");
            return;
        }

        IReadOnlyList<MacDevToolsPropertyRow> rows = LastInspectedProperties;
        float y = _bodyRect.Y + 6f - scrollOffset;

        // Selected element summary card
        MacRect bannerRect = new(_bodyRect.X + 8f, y, Math.Max(0f, _bodyRect.Width - 20f), 36f);
        if (bannerRect.Bottom >= _bodyRect.Top && bannerRect.Top <= _bodyRect.Bottom)
        {
            MacColor cardBg = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.06)
                : MacColor.FromRgba(0, 0, 0, 0.04);
            canvas.DrawRoundRect(
                bannerRect,
                new MacCornerRadius(7f),
                new MacSolidBrush(cardBg),
                theme.SeparatorColor,
                strokeWidth: 0.75f,
                squircle: true);

            string typeName = MacDevToolsInspector.FormatTypeName(selected);
            MacRect wb = ComputeWindowBounds(selected);
            string summarySub = string.Format(
                CultureInfo.InvariantCulture,
                "Bounds ({0:0}, {1:0}) \u00B7 {2:0}\u00D7{3:0}",
                Math.Round(wb.X),
                Math.Round(wb.Y),
                Math.Round(wb.Width),
                Math.Round(wb.Height));

            MacTextStyle headerTitleStyle = new(
                theme.MonospaceFontFamily,
                11.5f,
                MacFontWeight.SemiBold,
                Color: theme.AccentColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.CharacterEllipsis);
            MacTextStyle headerSubStyle = new(
                theme.MonospaceFontFamily,
                9.5f,
                MacFontWeight.Regular,
                Color: theme.SecondaryLabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.CharacterEllipsis);

            string titleLine = !string.IsNullOrWhiteSpace(selected.Name)
                ? string.Format(CultureInfo.InvariantCulture, "{0}  #{1}", typeName, selected.Name)
                : typeName;

            canvas.DrawText(titleLine, new MacRect(bannerRect.X + 8f, bannerRect.Y + 3f, Math.Max(0f, bannerRect.Width - 16f), 16f), headerTitleStyle);
            canvas.DrawText(summarySub, new MacRect(bannerRect.X + 8f, bannerRect.Y + 18f, Math.Max(0f, bannerRect.Width - 16f), 15f), headerSubStyle);
        }

        y += 42f;

        MacTextStyle categoryStyle = new(
            theme.FontFamily,
            10f,
            MacFontWeight.Bold,
            Color: theme.SecondaryLabelColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        MacTextStyle keyStyle = new(
            theme.FontFamily,
            10.5f,
            MacFontWeight.Medium,
            Color: theme.SecondaryLabelColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        MacTextStyle valStyle = new(
            theme.MonospaceFontFamily,
            10.5f,
            MacFontWeight.Regular,
            Color: theme.LabelColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        MacColor zebraFill = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.025)
            : MacColor.FromRgba(0, 0, 0, 0.02);

        string? currentCategory = null;
        int rowIndexInSection = 0;

        for (int i = 0; i < rows.Count; i++)
        {
            MacDevToolsPropertyRow row = rows[i];
            if (!string.Equals(currentCategory, row.Category, StringComparison.Ordinal))
            {
                currentCategory = row.Category;
                rowIndexInSection = 0;

                if (y + PropertyCategoryHeight >= _bodyRect.Top && y <= _bodyRect.Bottom)
                {
                    MacRect catRect = new(_bodyRect.X + 10f, y, Math.Max(0f, _bodyRect.Width - 24f), PropertyCategoryHeight);
                    canvas.DrawText(currentCategory.ToUpperInvariant(), catRect, categoryStyle);
                    canvas.DrawLine(
                        new MacPoint(catRect.Left, catRect.Bottom - 0.5f),
                        new MacPoint(catRect.Right, catRect.Bottom - 0.5f),
                        theme.SeparatorColor,
                        strokeWidth: 0.75f,
                        roundCap: false);
                }

                y += PropertyCategoryHeight;
            }

            if (y + PropertyRowHeight >= _bodyRect.Top && y <= _bodyRect.Bottom)
            {
                MacRect propRect = new(_bodyRect.X + 6f, y, Math.Max(0f, _bodyRect.Width - 16f), PropertyRowHeight);
                if ((rowIndexInSection & 1) == 1)
                    canvas.DrawRect(propRect, new MacSolidBrush(zebraFill));

                float keyW = Math.Max(80f, propRect.Width * 0.42f);
                float valX = propRect.X + keyW + 6f;
                float valW = Math.Max(0f, propRect.Right - valX - 4f);

                canvas.DrawText(row.Name, new MacRect(propRect.X + 6f, propRect.Y, keyW - 6f, propRect.Height), keyStyle);
                canvas.DrawText(row.Value, new MacRect(valX, propRect.Y, valW, propRect.Height), valStyle);
            }

            rowIndexInSection++;
            y += PropertyRowHeight;
        }
    }

    // -------------------------------------------------------------------------
    // Tab 3: Events Log
    // -------------------------------------------------------------------------

    private void RenderEventsTab(IMacCanvas canvas, MacTheme theme, float scrollOffset)
    {
        IReadOnlyList<MacDevToolsEventEntry> events = Telemetry.EventLog;

        // Pinned summary subheader with Clear pill
        MacRect subHeader = new(_bodyRect.X, _bodyRect.Y, _bodyRect.Width, EventHeaderHeight);
        MacColor subBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.03)
            : MacColor.FromRgba(0, 0, 0, 0.025);
        canvas.DrawRect(subHeader, new MacSolidBrush(subBg));

        MacTextStyle countStyle = new(
            theme.FontFamily,
            10f,
            MacFontWeight.Medium,
            Color: theme.SecondaryLabelColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        string summary = string.Format(
            CultureInfo.InvariantCulture,
            "{0} shown \u00B7 {1} total",
            events.Count,
            Telemetry.TotalEventsRecorded);
        float summaryRight = !_eventsClearButtonRect.IsEmpty
            ? _eventsClearButtonRect.Left - 6f
            : subHeader.Right - 10f;
        canvas.DrawText(
            summary,
            new MacRect(subHeader.X + 10f, subHeader.Y, Math.Max(0f, summaryRight - (subHeader.X + 10f)), subHeader.Height),
            countStyle);

        // Clear pill
        if (!_eventsClearButtonRect.IsEmpty)
        {
            MacColor clearBg = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.08)
                : MacColor.FromRgba(0, 0, 0, 0.06);
            canvas.DrawRoundRect(
                _eventsClearButtonRect,
                new MacCornerRadius(5f),
                new MacSolidBrush(clearBg),
                theme.SeparatorColor,
                strokeWidth: 0.75f,
                squircle: true);
            canvas.DrawText(
                "Clear",
                _eventsClearButtonRect,
                new MacTextStyle(
                    theme.FontFamily,
                    9.5f,
                    MacFontWeight.Medium,
                    Color: theme.LabelColor,
                    Alignment: MacTextAlignment.Center,
                    VerticalAlignment: MacVerticalAlignment.Center));
        }

        canvas.DrawLine(
            new MacPoint(subHeader.Left, subHeader.Bottom - 0.5f),
            new MacPoint(subHeader.Right, subHeader.Bottom - 0.5f),
            theme.SeparatorColor,
            strokeWidth: 0.75f,
            roundCap: false);

        MacRect listRect = new(_bodyRect.X, subHeader.Bottom, _bodyRect.Width, Math.Max(0f, _bodyRect.Bottom - subHeader.Bottom));
        if (listRect.IsEmpty)
            return;

        if (events.Count == 0)
        {
            DrawEmptyState(canvas, listRect, theme, "No events recorded", "Pointer, keyboard, and IME events appear here in real time.");
            return;
        }

        canvas.Save();
        try
        {
            canvas.ClipRect(listRect);

            int firstRow = Math.Max(0, (int)Math.Floor(scrollOffset / EventRowHeight));
            int lastRow = Math.Min(events.Count - 1, (int)Math.Ceiling((scrollOffset + listRect.Height) / EventRowHeight));

            MacTextStyle timeStyle = new(
                theme.MonospaceFontFamily,
                9.5f,
                MacFontWeight.Regular,
                Color: theme.TertiaryLabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.None);

            MacTextStyle badgeStyle = new(
                theme.MonospaceFontFamily,
                9f,
                MacFontWeight.SemiBold,
                Color: MacColor.White,
                Alignment: MacTextAlignment.Center,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.CharacterEllipsis);

            MacTextStyle detailStyle = new(
                theme.MonospaceFontFamily,
                10f,
                MacFontWeight.Regular,
                Color: theme.LabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.CharacterEllipsis);

            MacColor altFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.025)
                : MacColor.FromRgba(0, 0, 0, 0.02);

            for (int row = firstRow; row <= lastRow; row++)
            {
                // Display newest events first
                MacDevToolsEventEntry entry = events[events.Count - 1 - row];
                float y = listRect.Y + row * EventRowHeight - scrollOffset;
                MacRect rowRect = new(listRect.X + 4f, y, Math.Max(0f, listRect.Width - 12f), EventRowHeight);

                if ((row & 1) == 1)
                    canvas.DrawRect(rowRect, new MacSolidBrush(altFill));

                string timeText = entry.TimestampUtc.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                canvas.DrawText(timeText, new MacRect(rowRect.X + 6f, rowRect.Y, 50f, rowRect.Height), timeStyle);

                MacColor typeBadgeColor = ResolveEventBadgeColor(entry.EventType, theme);
                MacRect typeBadgeRect = new(rowRect.X + 58f, rowRect.Y + 5f, 68f, 16f);
                canvas.DrawRoundRect(
                    typeBadgeRect,
                    new MacCornerRadius(4f),
                    new MacSolidBrush(typeBadgeColor),
                    stroke: null,
                    squircle: true);
                canvas.DrawText(entry.EventType, typeBadgeRect.Deflate(new MacThickness(3f, 0f)), badgeStyle);

                float handledW = entry.Handled ? 20f : 0f;
                float textX = typeBadgeRect.Right + 6f;
                float textW = Math.Max(0f, rowRect.Right - handledW - textX - 4f);

                string sourceSegment = string.IsNullOrWhiteSpace(entry.SourceName)
                    ? entry.SourceType
                    : string.Format(CultureInfo.InvariantCulture, "{0}#{1}", entry.SourceType, entry.SourceName);
                string bodyText = string.IsNullOrWhiteSpace(sourceSegment)
                    ? entry.Detail
                    : (string.IsNullOrWhiteSpace(entry.Detail)
                        ? sourceSegment
                        : string.Format(CultureInfo.InvariantCulture, "{0} \u2014 {1}", sourceSegment, entry.Detail));

                canvas.DrawText(bodyText, new MacRect(textX, rowRect.Y, textW, rowRect.Height), detailStyle);

                if (entry.Handled)
                {
                    MacRect handledRect = new(rowRect.Right - 18f, rowRect.Y + 5f, 16f, 16f);
                    canvas.DrawRoundRect(
                        handledRect,
                        new MacCornerRadius(4f),
                        new MacSolidBrush(MacSystemColors.SystemGreen.Resolve(theme.IsDark).WithOpacity(0.85)),
                        stroke: null,
                        squircle: true);
                    canvas.DrawText("H", handledRect, badgeStyle);
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    // -------------------------------------------------------------------------
    // Tab 4: Accessibility Tree Preview
    // -------------------------------------------------------------------------

    private void RenderAccessibilityTab(IMacCanvas canvas, MacTheme theme, float scrollOffset)
    {
        IReadOnlyList<MacDevToolsA11yRow> rows = LastAccessibilityTree;

        MacRect subHeader = new(_bodyRect.X, _bodyRect.Y, _bodyRect.Width, A11yHeaderHeight);
        MacColor subBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.03)
            : MacColor.FromRgba(0, 0, 0, 0.025);
        canvas.DrawRect(subHeader, new MacSolidBrush(subBg));

        string headerText = string.Format(CultureInfo.InvariantCulture, "{0} accessible nodes (UIA / AT-SPI2)", rows.Count);
        canvas.DrawText(
            headerText,
            new MacRect(subHeader.X + 10f, subHeader.Y, Math.Max(0f, subHeader.Width - 20f), subHeader.Height),
            new MacTextStyle(
                theme.FontFamily,
                10f,
                MacFontWeight.Medium,
                Color: theme.SecondaryLabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.CharacterEllipsis));

        canvas.DrawLine(
            new MacPoint(subHeader.Left, subHeader.Bottom - 0.5f),
            new MacPoint(subHeader.Right, subHeader.Bottom - 0.5f),
            theme.SeparatorColor,
            strokeWidth: 0.75f,
            roundCap: false);

        MacRect listRect = new(_bodyRect.X, subHeader.Bottom, _bodyRect.Width, Math.Max(0f, _bodyRect.Bottom - subHeader.Bottom));
        if (listRect.IsEmpty)
            return;

        if (rows.Count == 0)
        {
            DrawEmptyState(canvas, listRect, theme, "No accessibility nodes", "Accessibility tree nodes appear when controls are attached.");
            return;
        }

        canvas.Save();
        try
        {
            canvas.ClipRect(listRect);

            int firstRow = Math.Max(0, (int)Math.Floor(scrollOffset / A11yRowHeight));
            int lastRow = Math.Min(rows.Count - 1, (int)Math.Ceiling((scrollOffset + listRect.Height) / A11yRowHeight));

            MacTextStyle roleStyle = new(
                theme.MonospaceFontFamily,
                9f,
                MacFontWeight.SemiBold,
                Color: theme.AccentColor,
                Alignment: MacTextAlignment.Center,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.CharacterEllipsis);

            MacTextStyle nameStyle = new(
                theme.FontFamily,
                10.5f,
                MacFontWeight.Regular,
                Color: theme.LabelColor,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Center,
                Trimming: MacTextTrimming.CharacterEllipsis);

            MacColor hoverFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.06)
                : MacColor.FromRgba(0, 0, 0, 0.045);

            for (int i = firstRow; i <= lastRow; i++)
            {
                MacDevToolsA11yRow row = rows[i];
                MacAccessibilityNode node = row.Node;
                float y = listRect.Y + i * A11yRowHeight - scrollOffset;
                MacRect rowRect = new(listRect.X + 4f, y, Math.Max(0f, listRect.Width - 12f), A11yRowHeight);

                bool isSelected = _selectedA11yRuntimeId != 0 && node.RuntimeId == _selectedA11yRuntimeId;
                if (isSelected)
                {
                    canvas.DrawRoundRect(rowRect, new MacCornerRadius(5f), new MacSolidBrush(theme.AccentSelection), stroke: null, squircle: true);
                }
                else if (i == _hoveredRowIndex)
                {
                    canvas.DrawRoundRect(rowRect, new MacCornerRadius(5f), new MacSolidBrush(hoverFill), stroke: null, squircle: true);
                }

                float indent = Math.Min(row.Depth, 12) * 11f + 6f;
                string roleText = node.Role.ToString();
                float roleW = MathHelper.Clamp(roleText.Length * 6.0f + 10f, 38f, 82f);
                MacRect roleRect = new(rowRect.X + indent, rowRect.Y + 3f, roleW, 16f);

                MacColor roleTint = node.IsFocused
                    ? theme.AccentColor
                    : theme.AccentTint;
                MacColor roleFg = node.IsFocused
                    ? theme.AccentForegroundColor
                    : theme.AccentColor;

                canvas.DrawRoundRect(roleRect, new MacCornerRadius(4f), new MacSolidBrush(roleTint), stroke: null, squircle: true);
                canvas.DrawText(roleText, roleRect.Deflate(new MacThickness(3f, 0f)), roleStyle with { Color = roleFg });

                string info = FormatA11yRowSummary(node);
                float infoX = roleRect.Right + 6f;
                float infoW = Math.Max(0f, rowRect.Right - infoX - 4f);
                canvas.DrawText(
                    info,
                    new MacRect(infoX, rowRect.Y, infoW, rowRect.Height),
                    nameStyle with { Color = node.IsEnabled ? theme.LabelColor : theme.TertiaryLabelColor });
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private static string FormatA11yRowSummary(MacAccessibilityNode node)
    {
        var sb = new StringBuilder(64);
        sb.Append(string.IsNullOrWhiteSpace(node.Name) ? "(unnamed)" : node.Name);

        if (!string.IsNullOrWhiteSpace(node.Value))
        {
            sb.Append(" = \"");
            sb.Append(node.Value);
            sb.Append('"');
        }

        if (node.IsFocused)
            sb.Append(" [focused]");
        if (!node.IsEnabled)
            sb.Append(" [disabled]");
        if (node.IsChecked.HasValue)
            sb.Append(node.IsChecked.Value ? " [checked]" : " [unchecked]");
        if (node.IsExpanded.HasValue)
            sb.Append(node.IsExpanded.Value ? " [expanded]" : " [collapsed]");
        if (node.IsSelected)
            sb.Append(" [selected]");
        if (!string.IsNullOrWhiteSpace(node.LiveRegionPoliteness))
        {
            sb.Append(" [live:");
            sb.Append(node.LiveRegionPoliteness);
            sb.Append(']');
        }

        return sb.ToString();
    }

    // -------------------------------------------------------------------------
    // Tab 5: Performance Dashboard
    // -------------------------------------------------------------------------

    private void RenderPerformanceTab(IMacCanvas canvas, MacWindowRoot root, MacTheme theme, float scrollOffset)
    {
        ResolveLivePerformanceMetrics(root, out double fps, out double avgMs, out double p95Ms, out double managedMb);

        float pad = 10f;
        float contentW = Math.Max(0f, _bodyRect.Width - pad * 2f - 4f);
        float y = _bodyRect.Y + pad - scrollOffset;

        // 2x2 Metric Cards Grid
        float gap = 8f;
        float cardW = Math.Max(60f, (contentW - gap) * 0.5f);
        float cardH = 50f;

        MacColor fpsColor = ResolveFrameTimeColor(avgMs > 0.0 ? avgMs : (fps > 0.0 ? 1000.0 / fps : 0.0));
        DrawMetricCard(canvas, new MacRect(_bodyRect.X + pad, y, cardW, cardH), theme, "LIVE FPS", string.Format(CultureInfo.InvariantCulture, "{0:0.0}", fps), fpsColor);
        DrawMetricCard(canvas, new MacRect(_bodyRect.X + pad + cardW + gap, y, cardW, cardH), theme, "AVG FRAME", string.Format(CultureInfo.InvariantCulture, "{0:0.2} ms", avgMs), theme.LabelColor);
        y += cardH + gap;

        DrawMetricCard(canvas, new MacRect(_bodyRect.X + pad, y, cardW, cardH), theme, "P95 LATENCY", string.Format(CultureInfo.InvariantCulture, "{0:0.2} ms", p95Ms), ResolveFrameTimeColor(p95Ms));
        DrawMetricCard(canvas, new MacRect(_bodyRect.X + pad + cardW + gap, y, cardW, cardH), theme, "MANAGED HEAP", string.Format(CultureInfo.InvariantCulture, "{0:0.1} MB", managedMb), theme.LabelColor);
        y += cardH + 12f;

        // Frame-time history sparkline card
        float chartCardH = 88f;
        MacRect chartCard = new(_bodyRect.X + pad, y, contentW, chartCardH);
        MacColor cardBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.05)
            : MacColor.FromRgba(0, 0, 0, 0.035);
        canvas.DrawRoundRect(chartCard, new MacCornerRadius(8f), new MacSolidBrush(cardBg), theme.SeparatorColor, strokeWidth: 0.75f, squircle: true);

        MacTextStyle sectionTitleStyle = new(
            theme.FontFamily,
            10f,
            MacFontWeight.Bold,
            Color: theme.SecondaryLabelColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center);
        canvas.DrawText(
            string.Format(CultureInfo.InvariantCulture, "FRAME TIME HISTORY ({0} samples)", Telemetry.FrameSamples.Count),
            new MacRect(chartCard.X + 8f, chartCard.Y + 4f, Math.Max(0f, chartCard.Width - 16f), 16f),
            sectionTitleStyle);

        MacRect sparkRect = new(chartCard.X + 8f, chartCard.Y + 22f, Math.Max(0f, chartCard.Width - 16f), chartCardH - 30f);
        RenderFrameSparkline(canvas, sparkRect, theme, maxBars: 96, showReferenceLabels: true);
        y += chartCardH + 12f;

        // Runtime & Renderer Telemetry Table
        MacFrameTelemetry ft = root.Telemetry;
        string backendName = !string.IsNullOrWhiteSpace(ft.ActiveBackend)
            ? ft.ActiveBackend
            : root.ActiveBackendLabel;
        string frameRatePolicy = ft.TargetFps > 0
            ? string.Format(CultureInfo.InvariantCulture, "{0} ({1} FPS)", ft.FrameRateMode, ft.TargetFps)
            : ft.FrameRateMode.ToString();

        DrawPerfStatRow(canvas, _bodyRect.X + pad, ref y, contentW, theme, "Render Backend", backendName, 0);
        DrawPerfStatRow(canvas, _bodyRect.X + pad, ref y, contentW, theme, "Performance Mode", ft.PerformanceMode.ToString(), 1);
        DrawPerfStatRow(canvas, _bodyRect.X + pad, ref y, contentW, theme, "Frame Rate Policy", frameRatePolicy, 2);
        DrawPerfStatRow(canvas, _bodyRect.X + pad, ref y, contentW, theme, "Total Frames", Telemetry.TotalFramesRecorded.ToString(CultureInfo.InvariantCulture), 3);
        DrawPerfStatRow(
            canvas,
            _bodyRect.X + pad,
            ref y,
            contentW,
            theme,
            "Partial Repaint",
            string.Format(CultureInfo.InvariantCulture, "{0:0%} ({1:0.0}% area)", ft.PartialRepaintRatio, ft.LastDirtyAreaPercent),
            4);
        DrawPerfStatRow(
            canvas,
            _bodyRect.X + pad,
            ref y,
            contentW,
            theme,
            "Active Dirty Heat",
            Telemetry.DirtyRects.Count.ToString(CultureInfo.InvariantCulture),
            5);
        DrawPerfStatRow(
            canvas,
            _bodyRect.X + pad,
            ref y,
            contentW,
            theme,
            "Culled Elements",
            ft.CulledElementCount.ToString(CultureInfo.InvariantCulture),
            6);
        DrawPerfStatRow(
            canvas,
            _bodyRect.X + pad,
            ref y,
            contentW,
            theme,
            "Animations / Wakes",
            string.Format(CultureInfo.InvariantCulture, "{0} active / {1} wakes", ft.ActiveAnimationCount, ft.ScheduledWakeCount),
            7);
        DrawPerfStatRow(
            canvas,
            _bodyRect.X + pad,
            ref y,
            contentW,
            theme,
            "GPU Resource Cache",
            string.Format(CultureInfo.InvariantCulture, "{0:0.1} MB", ft.GpuResourceCacheMegabytes),
            8);
        DrawPerfStatRow(
            canvas,
            _bodyRect.X + pad,
            ref y,
            contentW,
            theme,
            "Retained GPU Layer",
            ft.RetainedGpuLayerActive ? "Active" : "Off",
            9);
    }

    private static void DrawMetricCard(
        IMacCanvas canvas,
        MacRect rect,
        MacTheme theme,
        string label,
        string value,
        MacColor valueColor)
    {
        MacColor cardBg = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.055)
            : MacColor.FromRgba(0, 0, 0, 0.035);
        canvas.DrawRoundRect(rect, new MacCornerRadius(8f), new MacSolidBrush(cardBg), theme.SeparatorColor, strokeWidth: 0.75f, squircle: true);

        MacTextStyle labelStyle = new(
            theme.FontFamily,
            9f,
            MacFontWeight.Bold,
            Color: theme.TertiaryLabelColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        MacTextStyle valueStyle = new(
            theme.MonospaceFontFamily,
            15f,
            MacFontWeight.Bold,
            Color: valueColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        canvas.DrawText(label, new MacRect(rect.X + 9f, rect.Y + 6f, Math.Max(0f, rect.Width - 18f), 13f), labelStyle);
        canvas.DrawText(value, new MacRect(rect.X + 9f, rect.Y + 21f, Math.Max(0f, rect.Width - 18f), 22f), valueStyle);
    }

    private static void DrawPerfStatRow(
        IMacCanvas canvas,
        float x,
        ref float y,
        float width,
        MacTheme theme,
        string name,
        string value,
        int index)
    {
        MacRect rowRect = new(x, y, width, PropertyRowHeight);
        if ((index & 1) == 1)
        {
            MacColor zebra = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.025)
                : MacColor.FromRgba(0, 0, 0, 0.02);
            canvas.DrawRect(rowRect, new MacSolidBrush(zebra));
        }

        float nameW = Math.Max(90f, width * 0.48f);
        MacTextStyle keyStyle = new(
            theme.FontFamily,
            10.5f,
            MacFontWeight.Medium,
            Color: theme.SecondaryLabelColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);
        MacTextStyle valStyle = new(
            theme.MonospaceFontFamily,
            10.5f,
            MacFontWeight.Regular,
            Color: theme.LabelColor,
            Alignment: MacTextAlignment.End,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        canvas.DrawText(name, new MacRect(rowRect.X + 4f, rowRect.Y, nameW - 4f, rowRect.Height), keyStyle);
        canvas.DrawText(value, new MacRect(rowRect.X + nameW, rowRect.Y, Math.Max(0f, width - nameW - 4f), rowRect.Height), valStyle);

        y += PropertyRowHeight;
    }

    // -------------------------------------------------------------------------
    // Panel Footer & Scrollbar
    // -------------------------------------------------------------------------

    private void RenderPanelFooter(IMacCanvas canvas, MacWindowRoot root, MacTheme theme)
    {
        canvas.DrawLine(
            new MacPoint(_footerRect.Left, _footerRect.Top + 0.5f),
            new MacPoint(_footerRect.Right, _footerRect.Top + 0.5f),
            theme.SeparatorColor,
            strokeWidth: 0.75f,
            roundCap: false);

        MacElement? hovered = HoveredElement;
        MacElement? selected = SelectedElement;
        string leftText;
        if (_isPickerMode)
        {
            leftText = hovered != null
                ? string.Format(CultureInfo.InvariantCulture, "Picking: {0}", MacDevToolsInspector.FormatTypeName(hovered))
                : "Picker active \u2014 click any element (Esc to cancel)";
        }
        else if (selected != null)
        {
            leftText = string.Format(
                CultureInfo.InvariantCulture,
                "Selected: {0}",
                MacDevToolsInspector.FormatTypeName(selected));
        }
        else
        {
            leftText = string.Format(
                CultureInfo.InvariantCulture,
                "{0} nodes \u00B7 {1} to toggle",
                LastVisualTree.Count,
                Options.ToggleKey);
        }

        ResolveLivePerformanceMetrics(root, out double fps, out _, out _, out _);
        string rightText = string.Format(CultureInfo.InvariantCulture, "{0:0} FPS", fps);

        MacTextStyle footerStyle = new(
            theme.FontFamily,
            9.5f,
            MacFontWeight.Regular,
            Color: _isPickerMode ? theme.AccentColor : theme.SecondaryLabelColor,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);

        canvas.DrawText(
            leftText,
            new MacRect(_footerRect.X + 10f, _footerRect.Y, Math.Max(0f, _footerRect.Width - 68f), _footerRect.Height),
            footerStyle);
        canvas.DrawText(
            rightText,
            new MacRect(_footerRect.Right - 56f, _footerRect.Y, 46f, _footerRect.Height),
            footerStyle with
            {
                FontFamily = theme.MonospaceFontFamily,
                Color = theme.TertiaryLabelColor,
                Alignment = MacTextAlignment.End
            });
    }

    private void RenderScrollbarThumb(
        IMacCanvas canvas,
        MacTheme theme,
        float contentHeight,
        float scrollOffset,
        float maxScroll)
    {
        if (_bodyRect.Height <= 8f || contentHeight <= 0f || maxScroll <= 0f)
            return;

        float trackTop = _bodyRect.Y + 4f;
        float trackH = Math.Max(12f, _bodyRect.Height - 8f);
        float thumbH = MathHelper.Clamp(trackH * (_bodyRect.Height / contentHeight), 20f, trackH);
        float progress = MathHelper.Clamp(scrollOffset / maxScroll, 0f, 1f);
        float thumbY = trackTop + (trackH - thumbH) * progress;

        MacRect thumbRect = new(_bodyRect.Right - 6f, thumbY, 3.5f, thumbH);
        MacColor thumbColor = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.28)
            : MacColor.FromRgba(0, 0, 0, 0.24);
        canvas.DrawRoundRect(thumbRect, new MacCornerRadius(1.75f), new MacSolidBrush(thumbColor), stroke: null, squircle: false);
    }

    private static void DrawEmptyState(
        IMacCanvas canvas,
        MacRect rect,
        MacTheme theme,
        string title,
        string subtitle)
    {
        if (rect.IsEmpty)
            return;

        float centerY = rect.Y + Math.Min(rect.Height * 0.36f, 96f);
        MacTextStyle titleStyle = new(
            theme.FontFamily,
            12f,
            MacFontWeight.SemiBold,
            Color: theme.SecondaryLabelColor,
            Alignment: MacTextAlignment.Center,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.CharacterEllipsis);
        MacTextStyle subStyle = new(
            theme.FontFamily,
            10.5f,
            MacFontWeight.Regular,
            Color: theme.TertiaryLabelColor,
            Alignment: MacTextAlignment.Center,
            VerticalAlignment: MacVerticalAlignment.Top,
            Trimming: MacTextTrimming.CharacterEllipsis,
            WordWrap: true);

        canvas.DrawText(title, new MacRect(rect.X + 16f, centerY, Math.Max(0f, rect.Width - 32f), 18f), titleStyle);
        canvas.DrawText(subtitle, new MacRect(rect.X + 16f, centerY + 22f, Math.Max(0f, rect.Width - 32f), 38f), subStyle);
    }

    // -------------------------------------------------------------------------
    // Content Height & Telemetry Calculation Helpers
    // -------------------------------------------------------------------------

    private float ComputeMaxScrollOffset(MacDevToolsTab tab, float viewportHeight)
    {
        if (viewportHeight <= 0f)
            return 0f;

        float contentH = ComputeTabContentHeight(tab);
        return Math.Max(0f, contentH - viewportHeight);
    }

    private float ComputeTabContentHeight(MacDevToolsTab tab)
    {
        switch (tab)
        {
            case MacDevToolsTab.VisualTree:
                return LastVisualTree.Count * VisualTreeRowHeight + 12f;

            case MacDevToolsTab.Properties:
            {
                if (SelectedElement == null)
                    return 0f;

                float height = 48f; // summary banner + spacing
                string? currentCategory = null;
                IReadOnlyList<MacDevToolsPropertyRow> rows = LastInspectedProperties;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (!string.Equals(currentCategory, rows[i].Category, StringComparison.Ordinal))
                    {
                        currentCategory = rows[i].Category;
                        height += PropertyCategoryHeight;
                    }

                    height += PropertyRowHeight;
                }

                return height + 10f;
            }

            case MacDevToolsTab.Events:
                return EventHeaderHeight + Telemetry.EventLog.Count * EventRowHeight + 8f;

            case MacDevToolsTab.Accessibility:
                return A11yHeaderHeight + LastAccessibilityTree.Count * A11yRowHeight + 8f;

            case MacDevToolsTab.Performance:
                return 10f + (50f * 2f + 8f) + 12f + 88f + 12f + (10 * PropertyRowHeight) + 14f;

            default:
                return 0f;
        }
    }

    private void ResolveLivePerformanceMetrics(
        MacWindowRoot root,
        out double fps,
        out double avgMs,
        out double p95Ms,
        out double managedMb)
    {
        IReadOnlyList<MacDevToolsFrameSample> samples = Telemetry.FrameSamples;
        if (samples.Count > 0)
        {
            fps = SanitizeNonNegativeFinite(Telemetry.AverageFps);
            avgMs = SanitizeNonNegativeFinite(Telemetry.AverageFrameTimeMs);
            p95Ms = SanitizeNonNegativeFinite(Telemetry.P95FrameTimeMs);
            managedMb = SanitizeNonNegativeFinite(samples[samples.Count - 1].ManagedMemoryBytes / (1024.0 * 1024.0));
        }
        else
        {
            MacFrameTelemetry ft = root.Telemetry;
            fps = SanitizeNonNegativeFinite(ft.Fps);
            avgMs = SanitizeNonNegativeFinite(ft.AverageFrameCpuMs);
            p95Ms = SanitizeNonNegativeFinite(ft.LastFrameCpuMs);
            managedMb = SanitizeNonNegativeFinite(GC.GetTotalMemory(forceFullCollection: false) / (1024.0 * 1024.0));
        }
    }

    private static MacColor ResolveFrameTimeColor(double frameTimeMs)
    {
        if (frameTimeMs <= 0.0 || frameTimeMs <= 16.7)
            return MacColor.FromRgb(48, 209, 88); // Apple SystemGreen
        if (frameTimeMs <= 33.3)
            return MacColor.FromRgb(255, 159, 10); // Apple SystemOrange
        return MacColor.FromRgb(255, 69, 58); // Apple SystemRed
    }

    private static MacColor ResolveEventBadgeColor(string eventType, MacTheme theme)
    {
        if (string.IsNullOrEmpty(eventType))
            return MacSystemColors.SystemGray.Resolve(theme.IsDark);

        if (eventType.IndexOf("Pointer", StringComparison.OrdinalIgnoreCase) >= 0)
            return MacSystemColors.SystemBlue.Resolve(theme.IsDark);
        if (eventType.IndexOf("Key", StringComparison.OrdinalIgnoreCase) >= 0)
            return MacSystemColors.SystemPurple.Resolve(theme.IsDark);
        if (eventType.IndexOf("Text", StringComparison.OrdinalIgnoreCase) >= 0 ||
            eventType.IndexOf("Ime", StringComparison.OrdinalIgnoreCase) >= 0)
            return MacSystemColors.SystemTeal.Resolve(theme.IsDark);
        if (eventType.IndexOf("Focus", StringComparison.OrdinalIgnoreCase) >= 0)
            return MacSystemColors.SystemOrange.Resolve(theme.IsDark);

        return MacSystemColors.SystemIndigo.Resolve(theme.IsDark);
    }

    private static MacRect ComputeWindowBounds(MacElement element)
    {
        MacRect localBounds = element.Bounds;
        if (localBounds.IsEmpty || !IsFiniteRect(localBounds))
            return MacRect.Empty;

        try
        {
            MacRect transformed = element.TransformRectToWindow(localBounds);
            return IsFiniteRect(transformed) ? transformed : localBounds;
        }
        catch
        {
            return localBounds;
        }
    }

    private static string ResolveElementLabel(MacElement? element)
    {
        if (element == null)
            return string.Empty;

        if (!string.IsNullOrWhiteSpace(element.Name))
            return TrimSingleLine(element.Name!.Trim(), 64);

        if (!string.IsNullOrWhiteSpace(element.AutomationId))
            return TrimSingleLine(element.AutomationId!.Trim(), 64);

        try
        {
            string a11yName = element.GetAccessibilityName();
            if (!string.IsNullOrWhiteSpace(a11yName))
                return TrimSingleLine(a11yName.Trim(), 64);
        }
        catch
        {
            // Ignore custom accessibility overrides that throw on detached controls.
        }

        return string.Empty;
    }

    private static string TrimSingleLine(string text, int maxLength)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        string cleaned = text.Replace('\r', ' ').Replace('\n', ' ');
        return cleaned.Length > maxLength
            ? cleaned.Substring(0, Math.Max(0, maxLength - 1)) + "\u2026"
            : cleaned;
    }

    private static int GetTabIndex(MacDevToolsTab tab)
    {
        int idx = (int)tab;
        return idx >= 0 && idx < TabCount ? idx : 0;
    }

    private static bool IsFiniteRect(MacRect rect) =>
        IsFinite(rect.X) && IsFinite(rect.Y) && IsFinite(rect.Width) && IsFinite(rect.Height);

    private static bool IsFinitePoint(MacPoint point) =>
        IsFinite(point.X) && IsFinite(point.Y);

    private static bool IsFinite(float value) =>
        !float.IsNaN(value) && !float.IsInfinity(value);

    private static float SanitizeNonNegativeFinite(float value) =>
        !float.IsNaN(value) && !float.IsInfinity(value) && value > 0f ? value : 0f;

    private static double SanitizeNonNegativeFinite(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value > 0.0 ? value : 0.0;

    private void RaiseStateChanged() => StateChanged?.Invoke();

    private readonly struct LayoutBoundsFrame
    {
        public LayoutBoundsFrame(MacElement element, int depth)
        {
            Element = element;
            Depth = depth;
        }

        public MacElement Element { get; }
        public int Depth { get; }
    }

    private sealed class ReferenceComparer<T> : IEqualityComparer<T>
        where T : class
    {
        public static ReferenceComparer<T> Instance { get; } = new();

        public bool Equals(T? x, T? y) => ReferenceEquals(x, y);

        public int GetHashCode(T obj) => RuntimeHelpers.GetHashCode(obj);
    }
}
