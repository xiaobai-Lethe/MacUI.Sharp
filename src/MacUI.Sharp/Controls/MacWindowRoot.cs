using System.Diagnostics;
using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Input;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Complete Apple macOS window shell hosting the unified <see cref="MacTitleBar"/>,
/// optional frosted <see cref="MacSidebar"/>, main <see cref="Content"/> surface, modal overlays,
/// input routing, focus navigation, animation clock, and outer Squircle chrome.
/// </summary>
public class MacWindowRoot : MacElement
{
    private const float ResizeBorderThickness = 6f;
    private const double OverlayEnterDurationSeconds = 0.22;
    private const double OverlayExitDurationSeconds = 0.15;
    private const double ThemeTransitionDurationSeconds = 0.22;

    private MacTheme _theme;
    private bool _syncingTheme;
    private MacSidebar? _sidebar;
    private MacElement? _content;
    private MacElement? _activeOverlay;
    private MacElement? _exitingOverlay;
    private MacElement? _feedbackOverlay;
    private MacDevToolsOverlay? _devToolsOverlay;
    private bool _suppressDirtyHeatmapRecording;
    private int _frameDirtyRectCount;
    private bool _isWindowActive = true;
    private string _activeBackendLabel = "Software";

    private IPlatformWindow? _attachedWindow;
    private IMacClipboard? _attachedWindowClipboard;
    private IMacClipboard? _preAttachClipboard;
    private Action? _detachWindowHandlers;
    private Action? _detachOverlayDismiss;
    private readonly List<MacPopupEntry> _modalPopupFocusEntries = new();
    private int _sidebarGeneration;
    private int _contentGeneration;
    private int _feedbackOverlayGeneration;
    private int _overlayGeneration;
    private bool _hasSavedOverlayFocus;
    private bool _isDetachingPlatformWindow;
    private bool _isClosingAllPopups;
    private bool _isClearingTransientState;

    private readonly Stopwatch _frameWatch = new();
    private readonly MacDirtyRectTracker _dirtyTracker = new();
    private readonly List<MacElement> _tickSnapshot = new(64);
    private bool _isSteppingAnimations;
    private long _lastFrameTicks;
    private bool _wasAnimatingLastFrame;
    private bool _hadContinuousAnimationLastFrame;
    private bool _visualInvalidated = true;
    private bool _layoutDirty = true;
    private bool _hasRenderedFirstFrame;
    private MacSize _lastViewportSize = MacSize.Zero;
    private MacRect? _lastReportedImeRect;
    private MacWindowBackdropType _backdrop = MacWindowBackdropType.None;
    private MacImageSource? _windowIcon;

    private bool _topMost;
    private bool _topMostSet;
    private bool _showInTaskbar = true;
    private bool _showInTaskbarSet;
    private float _windowOpacity = 1f;
    private bool _windowOpacitySet;
    private bool _clickThrough;
    private bool _clickThroughSet;
    private bool _canMinimize = true;
    private bool _canMinimizeSet;
    private bool _canMaximize = true;
    private bool _canMaximizeSet;
    private bool _resizable = true;
    private bool _enableSnapLayoutHitTest = true;
    private bool _isZoomButtonHoveredFromOs;

    private int _totalRenderedFrames;
    private long _lastRenderCompletedTimestamp;
    private float _smoothedFps;
    private double _averageFrameCpuMs;
    private int _lastActiveAnimationCount;
    private int _lastScheduledWakeCount;
    private double? _lastNextWakeDelaySeconds;

    private bool _overlayAnimating;
    private double _overlayAnimElapsed;
    private float _overlayAnimProgress = 1f;
    private double _exitingOverlayElapsed;
    private float _exitingOverlayStartProgress = 1f;

    private bool _themeTransitionActive;
    private double _themeTransitionElapsed;
    private float _themeTransitionProgress = 1f;
    private MacColor _themeTransitionFromBg = MacColor.Transparent;

    public event Action<MacTheme>? ThemeChanged;
    public event Action<MacWindowClosingEventArgs>? Closing;
    public event Action<MacFileDropEventArgs>? FilesDropped;

    public MacWindowRoot(MacTheme? theme = null)
    {
        _theme = theme ?? MacTheme.Light();
        _syncingTheme = true;
        try
        {
            base.LocalTheme = _theme;
        }
        finally
        {
            _syncingTheme = false;
        }

        SetVisualTreeAttached(true);

        TitleBar = new MacTitleBar();
        AddChild(TitleBar);

        PopupLayer = new MacPopupLayer();
        AddChild(PopupLayer);

        PointerRouter = new PointerRouter();
        FocusManager = new FocusManager();
        DragDropManager = new MacDragDropManager();
        PointerRouter.DragDropManager = DragDropManager;
        AnimationClock = new AnimationClock();
        AnimationClock.AnimationRegistered += OnAnimationClockRegistered;
        Hotkeys = new MacHotkeyManager();
        TooltipService = new MacTooltipService();
        TooltipService.StateChanged = OnTooltipServiceStateChanged;

        PopupLayer.PopupOpened += OnPopupOpened;
        PopupLayer.PopupClosed += OnPopupClosed;

        _dirtyTracker.MarkFullDirty();
        _frameDirtyRectCount = 1;
    }

    private void OnPopupOpened(MacPopupEntry entry)
    {
        if (entry == null)
            return;

        TooltipService.Hide();

        if (_isZoomButtonHoveredFromOs)
            SetOsMaximizeButtonHover(false);

        if (entry.IsModal && entry.IsOpen)
        {
            if (!_modalPopupFocusEntries.Contains(entry))
            {
                _modalPopupFocusEntries.Add(entry);
                FocusManager.SaveFocus();
            }

            FocusManager.ClearFocus();
        }
    }

    private void OnPopupClosed(MacPopupEntry entry)
    {
        if (entry == null)
            return;

        CleanupDetachedSubtreeState(entry.Content, validateFocus: false);

        if (_modalPopupFocusEntries.Remove(entry))
        {
            if (!FocusManager.RestoreSavedFocus(this))
                FocusManager.ValidateFocus(this);
        }
        else
        {
            FocusManager.ValidateFocus(this);
        }

        if (FocusManager.FocusedElement == null)
            _lastReportedImeRect = null;
    }

    public MacTheme Theme
    {
        get
        {
            SyncThemeFromLocalTheme();
            return _theme;
        }
        set
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (ReferenceEquals(_theme, value) && ReferenceEquals(base.LocalTheme, value)) return;

            ApplyThemeCore(value, syncBaseLocalTheme: true);
        }
    }

    /// <summary>
    /// Gets or sets the theme scoped to this window root and its subtree, staying synchronized with <see cref="Theme"/>.
    /// </summary>
    public new MacTheme? LocalTheme
    {
        get => base.LocalTheme;
        set
        {
            if (value != null)
            {
                Theme = value;
                return;
            }

            MacTheme fallback = MacTheme.Light();
            bool hadLocal = base.LocalTheme != null;
            bool themeRefChanged = !ReferenceEquals(_theme, fallback);
            if (!hadLocal && !themeRefChanged)
                return;

            _syncingTheme = true;
            try
            {
                base.LocalTheme = null;
                _theme = fallback;
            }
            finally
            {
                _syncingTheme = false;
            }

            if (!hadLocal)
                InvalidateVisual();
            if (themeRefChanged)
                ThemeChanged?.Invoke(_theme);
        }
    }

    private void SyncThemeFromLocalTheme()
    {
        if (_syncingTheme)
            return;

        MacTheme? local = base.LocalTheme;
        if (local != null)
        {
            if (!ReferenceEquals(local, _theme))
                ApplyThemeCore(local, syncBaseLocalTheme: false);
        }
        else if (!ReferenceEquals(_theme, MacTheme.Light()))
        {
            ApplyThemeCore(MacTheme.Light(), syncBaseLocalTheme: false);
        }
    }

    private void ApplyThemeCore(MacTheme value, bool syncBaseLocalTheme)
    {
        MacTheme oldTheme = _theme;
        bool themeChanged =
            oldTheme.Mode != value.Mode ||
            oldTheme.Style != value.Style ||
            oldTheme.Accent != value.Accent;
        bool baseLocalChanged = syncBaseLocalTheme && !ReferenceEquals(base.LocalTheme, value);

        _syncingTheme = true;
        try
        {
            _theme = value;

            if (themeChanged &&
                _hasRenderedFirstFrame &&
                !MacConfig.ReduceMotion &&
                MacConfig.AnimationEnabled &&
                MacConfig.EnableThemeTransition)
            {
                _themeTransitionFromBg = oldTheme.WindowBackground;
                _themeTransitionActive = true;
                _themeTransitionElapsed = 0.0;
                _themeTransitionProgress = 0f;
            }

            if (syncBaseLocalTheme)
                base.LocalTheme = _theme;
        }
        finally
        {
            _syncingTheme = false;
        }

        if (!baseLocalChanged)
            InvalidateVisual();

        ThemeChanged?.Invoke(_theme);
    }

    private void OnAnimationClockRegistered()
    {
        _attachedWindow?.Invalidate();
    }

    private void OnTooltipServiceStateChanged(bool visualChanged)
    {
        if (visualChanged)
        {
            InvalidateVisual();
            return;
        }

        if (!_wasAnimatingLastFrame && TooltipService.HasActiveAnimation)
        {
            _lastFrameTicks = _frameWatch.ElapsedTicks;
            _attachedWindow?.Invalidate();
        }
    }

    public MacTitleBar TitleBar { get; }

    public MacSidebar? Sidebar
    {
        get => _sidebar;
        set
        {
            if (ReferenceEquals(_sidebar, value)) return;

            int generation = ++_sidebarGeneration;
            MacSidebar? previous = _sidebar;
            _sidebar = null;

            if (previous != null)
            {
                RemoveChild(previous);
                if (_sidebarGeneration != generation)
                    return;
            }

            if (value != null && ReferenceEquals(value.Parent, this))
            {
                RemoveChild(value);
                if (_sidebarGeneration != generation)
                    return;
            }

            _sidebar = value;
            if (value != null)
            {
                InsertChild(0, value);
                if (_sidebarGeneration != generation)
                {
                    if (!ReferenceEquals(_sidebar, value) && ReferenceEquals(value.Parent, this) && !IsManagedSlotChild(value))
                        RemoveChild(value);
                    return;
                }
            }

            TitleBar.SidebarInset = _sidebar != null && _sidebar.IsVisible ? (_sidebar.Width ?? 228f) : 0f;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? Content
    {
        get => _content;
        set
        {
            if (ReferenceEquals(_content, value)) return;

            int generation = ++_contentGeneration;
            MacElement? previous = _content;
            _content = null;

            if (previous != null)
            {
                RemoveChild(previous);
                if (_contentGeneration != generation)
                    return;
            }

            if (value != null && ReferenceEquals(value.Parent, this))
            {
                RemoveChild(value);
                if (_contentGeneration != generation)
                    return;
            }

            _content = value;
            if (value != null)
            {
                int insertIdx = _activeOverlay != null ? Math.Max(0, Children.Count - 1) : Children.Count;
                InsertChild(insertIdx, value);
                if (_contentGeneration != generation)
                {
                    if (!ReferenceEquals(_content, value) && ReferenceEquals(value.Parent, this) && !IsManagedSlotChild(value))
                        RemoveChild(value);
                    return;
                }
            }

            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? ActiveOverlay => _activeOverlay;

    /// <summary>
    /// Optional top-level feedback overlay layer (such as <see cref="MacFeedbackHost"/>,
    /// <see cref="MacToastManager"/>, <see cref="MacNotificationCenter"/>, or <see cref="MacDrawer"/>)
    /// laid out over full window bounds and rendered and hit-tested above <see cref="TitleBar"/>,
    /// <see cref="Sidebar"/>, <see cref="Content"/>, and modal overlays, and below <see cref="PopupLayer"/>.
    /// </summary>
    public MacElement? FeedbackOverlay
    {
        get => _feedbackOverlay;
        set
        {
            if (ReferenceEquals(_feedbackOverlay, value)) return;

            int generation = ++_feedbackOverlayGeneration;
            MacElement? previous = _feedbackOverlay;
            _feedbackOverlay = null;

            if (previous != null)
            {
                RemoveChild(previous);
                if (_feedbackOverlayGeneration != generation)
                    return;
            }

            if (value != null && ReferenceEquals(value.Parent, this))
            {
                RemoveChild(value);
                if (_feedbackOverlayGeneration != generation)
                    return;
            }

            _feedbackOverlay = value;
            if (value != null)
            {
                AddChild(value);
                if (_feedbackOverlayGeneration != generation)
                {
                    if (!ReferenceEquals(_feedbackOverlay, value) && ReferenceEquals(value.Parent, this) && !IsManagedSlotChild(value))
                        RemoveChild(value);
                    return;
                }
            }

            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool IsWindowActive
    {
        get => _isWindowActive;
        set
        {
            if (_isWindowActive == value) return;
            _isWindowActive = value;
            TitleBar.IsWindowActive = value;
            if (!value)
                TooltipService.OnWindowDeactivated();
            InvalidateVisual();
        }
    }

    public string ActiveBackendLabel
    {
        get => _activeBackendLabel;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_activeBackendLabel, next, StringComparison.Ordinal)) return;
            _activeBackendLabel = next;
            InvalidateVisual();
        }
    }

    public bool DismissOverlayOnBackdropClick { get; set; } = true;

    /// <summary>
    /// Controls whether modal overlays (<see cref="MacAlertDialog"/>, <see cref="MacSheet"/>, and custom overlays)
    /// play smooth Apple-style enter and exit animations (default <see langword="true"/>).
    /// </summary>
    public bool EnableOverlayAnimations { get; set; } = true;

    public PointerRouter PointerRouter { get; }
    public FocusManager FocusManager { get; }
    public MacDragDropManager DragDropManager { get; }
    public AnimationClock AnimationClock { get; }
    public MacHotkeyManager Hotkeys { get; }
    public MacPopupLayer PopupLayer { get; }

    /// <summary>
    /// Window-level hover tooltip coordinator managing hover delays, warm-window transitions,
    /// viewport-clamped placement, and top-most tooltip rendering.
    /// </summary>
    public MacTooltipService TooltipService { get; }
    public IMacClipboard Clipboard { get; set; } = new InMemoryClipboard();

    /// <summary>
    /// Optional built-in developer tools overlay (<c>F12</c> visual tree inspector, element picker,
    /// live performance HUD, layout bounds visualizer, dirty-rect heatmap, event log, and accessibility preview).
    /// </summary>
    public MacDevToolsOverlay? DevToolsOverlay
    {
        get => _devToolsOverlay;
        set
        {
            if (ReferenceEquals(_devToolsOverlay, value))
                return;

            _devToolsOverlay = value;
            InvalidateVisualForDevTools();
        }
    }

    /// <summary>
    /// Creates, configures, and attaches a built-in <see cref="MacDevToolsOverlay"/> to this window root.
    /// </summary>
    /// <param name="toggleKey">Keyboard shortcut that toggles the DevTools inspector overlay (default <see cref="MacKey.F12"/>).</param>
    /// <param name="configure">Optional callback to customize <see cref="MacDevToolsOptions"/> before creating the overlay.</param>
    /// <returns>The newly attached <see cref="MacDevToolsOverlay"/> instance.</returns>
    public MacDevToolsOverlay EnableDevTools(
        MacKey toggleKey = MacKey.F12,
        Action<MacDevToolsOptions>? configure = null)
    {
        var options = new MacDevToolsOptions
        {
            ToggleKey = toggleKey
        };
        configure?.Invoke(options);

        var overlay = new MacDevToolsOverlay(options);
        DevToolsOverlay = overlay;
        return overlay;
    }

    /// <summary>
    /// Currently attached native desktop window, or <see langword="null"/> when running headless.
    /// </summary>
    public IPlatformWindow? AttachedWindow => _attachedWindow;

    /// <summary>
    /// Gets or sets the window's virtual desktop position in logical DIPs when the attached platform window
    /// implements <see cref="IAdvancedWindowCapability"/>.
    /// </summary>
    public MacPoint WindowPosition
    {
        get => (_attachedWindow as IAdvancedWindowCapability)?.Position ?? MacPoint.Zero;
        set
        {
            if (_attachedWindow is IAdvancedWindowCapability adv)
                adv.Position = value;
        }
    }

    /// <summary>
    /// Gets whether the attached window is currently in borderless monitor fullscreen mode.
    /// </summary>
    public bool IsFullscreen =>
        (_attachedWindow as IAdvancedWindowCapability)?.IsFullscreen
        ?? (_attachedWindow?.WindowState == MacWindowState.Fullscreen);

    /// <summary>
    /// Gets or sets whether this window stays above normal non-topmost desktop windows.
    /// </summary>
    public bool TopMost
    {
        get => (_attachedWindow as IAdvancedWindowCapability)?.TopMost ?? _topMost;
        set
        {
            _topMost = value;
            _topMostSet = true;
            if (_attachedWindow is IAdvancedWindowCapability adv)
                adv.TopMost = value;
        }
    }

    /// <summary>
    /// Gets or sets whether this window appears in the OS taskbar / panel.
    /// </summary>
    public bool ShowInTaskbar
    {
        get => (_attachedWindow as IAdvancedWindowCapability)?.ShowInTaskbar ?? _showInTaskbar;
        set
        {
            _showInTaskbar = value;
            _showInTaskbarSet = true;
            if (_attachedWindow is IAdvancedWindowCapability adv)
                adv.ShowInTaskbar = value;
        }
    }

    /// <summary>
    /// Gets or sets the overall OS window opacity in <c>[0.0..1.0]</c>.
    /// </summary>
    public float WindowOpacity
    {
        get => (_attachedWindow as IAdvancedWindowCapability)?.WindowOpacity ?? _windowOpacity;
        set
        {
            float clamped = float.IsNaN(value) || float.IsInfinity(value)
                ? 1f
                : MathHelper.Clamp(value, 0f, 1f);
            _windowOpacity = clamped;
            _windowOpacitySet = true;
            if (_attachedWindow is IAdvancedWindowCapability adv)
                adv.WindowOpacity = clamped;
        }
    }

    /// <summary>
    /// Gets or sets whether pointer input passes through this window to windows beneath it.
    /// </summary>
    public bool ClickThrough
    {
        get => (_attachedWindow as IAdvancedWindowCapability)?.ClickThrough ?? _clickThrough;
        set
        {
            _clickThrough = value;
            _clickThroughSet = true;
            if (_attachedWindow is IAdvancedWindowCapability adv)
                adv.ClickThrough = value;
        }
    }

    /// <summary>
    /// Gets or sets whether minimizing this window is permitted (synchronized with the attached
    /// <see cref="IAdvancedWindowCapability"/> and traffic-light minimize handling).
    /// </summary>
    public bool CanMinimize
    {
        get => _canMinimize;
        set
        {
            _canMinimize = value;
            _canMinimizeSet = true;
            if (_attachedWindow is IAdvancedWindowCapability adv)
                adv.CanMinimize = value;
            TitleBar.TrafficLights.InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether maximizing this window is permitted (synchronized with the attached
    /// <see cref="IAdvancedWindowCapability"/> and traffic-light maximize handling).
    /// </summary>
    public bool CanMaximize
    {
        get => _canMaximize;
        set
        {
            _canMaximize = value;
            _canMaximizeSet = true;
            if (_attachedWindow is IAdvancedWindowCapability adv)
                adv.CanMaximize = value;
            if (!value && _isZoomButtonHoveredFromOs)
                SetOsMaximizeButtonHover(false);
            TitleBar.TrafficLights.InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether interactive border resizing is permitted on this window
    /// (default <see langword="true"/>). When <see langword="false"/>, window edge hit-testing
    /// never returns resize border results.
    /// </summary>
    public bool Resizable
    {
        get => _resizable;
        set
        {
            _resizable = value;
            if (!value && _isZoomButtonHoveredFromOs)
                SetOsMaximizeButtonHover(false);
        }
    }

    /// <summary>
    /// Gets or sets whether <see cref="HitTestWindowChrome(MacPoint)"/> returns
    /// <see cref="MacHitTestResult.MaximizeButton"/> over the green maximize/zoom traffic-light button
    /// when maximizing is allowed, enabling native Windows 11 Snap Layouts flyout support
    /// (default <see langword="true"/>).
    /// </summary>
    public bool EnableSnapLayoutHitTest
    {
        get => _enableSnapLayoutHitTest;
        set
        {
            if (_enableSnapLayoutHitTest == value)
                return;

            _enableSnapLayoutHitTest = value;
            if (!value && _isZoomButtonHoveredFromOs)
                SetOsMaximizeButtonHover(false);
        }
    }

    /// <summary>
    /// Gets or sets whether the host OS is currently hovering the non-client maximize/zoom button
    /// (for example Win32 <c>WM_NCMOUSEMOVE</c> / <c>WM_NCMOUSELEAVE</c> on <c>HTMAXBUTTON</c>),
    /// keeping <see cref="MacTitleBar.TrafficLights"/> hover visuals illuminated seamlessly.
    /// </summary>
    public bool IsZoomButtonHoveredFromOs
    {
        get => _isZoomButtonHoveredFromOs;
        set => SetOsMaximizeButtonHover(value);
    }

    /// <summary>
    /// Synchronizes OS non-client hover state over the green maximize/zoom traffic-light button
    /// (such as Win32 <c>WM_NCMOUSEMOVE</c> / <c>WM_NCMOUSELEAVE</c> on <c>HTMAXBUTTON</c>)
    /// with <see cref="MacTitleBar.TrafficLights"/> hover visuals without disrupting normal client hover tracking.
    /// </summary>
    public void SetOsMaximizeButtonHover(bool hovered)
    {
        bool effectiveHover = hovered &&
            TitleBar.IsVisible &&
            TitleBar.ShowTrafficLights &&
            TitleBar.TrafficLights.IsVisible &&
            TitleBar.TrafficLights.IsEffectivelyEnabled;

        if (_isZoomButtonHoveredFromOs == effectiveHover)
        {
            if (effectiveHover && !TitleBar.TrafficLights.IsHovered)
            {
                TitleBar.TrafficLights.IsHovered = true;
                TitleBar.TrafficLights.InvalidateVisual();
            }
            return;
        }

        _isZoomButtonHoveredFromOs = effectiveHover;

        if (effectiveHover)
        {
            if (!TitleBar.TrafficLights.IsHovered)
                TitleBar.TrafficLights.IsHovered = true;
            TitleBar.TrafficLights.InvalidateVisual();
        }
        else if (!IsDescendantOrSelf(PointerRouter.HoveredElement, TitleBar.TrafficLights) &&
                 TitleBar.TrafficLights.IsHovered)
        {
            TitleBar.TrafficLights.IsHovered = false;
            TitleBar.TrafficLights.InvalidateVisual();
        }
    }

    /// <summary>
    /// Resizes the attached desktop window to the requested logical DIP dimensions.
    /// </summary>
    public void ResizeWindow(double logicalWidth, double logicalHeight)
    {
        if (_attachedWindow is IAdvancedWindowCapability adv)
            adv.Resize(logicalWidth, logicalHeight);
    }

    /// <summary>
    /// Enters or exits borderless monitor fullscreen mode on the attached desktop window.
    /// </summary>
    public void SetFullscreen(bool fullscreen)
    {
        if (_attachedWindow is IAdvancedWindowCapability adv)
            adv.SetFullscreen(fullscreen);
    }

    /// <summary>
    /// Brings the attached desktop window to the foreground and activates it.
    /// </summary>
    public void ActivateWindow()
    {
        if (_attachedWindow is IAdvancedWindowCapability adv)
            adv.Activate();
    }

    /// <summary>
    /// Restores the attached desktop window from minimized or maximized state.
    /// </summary>
    public void RestoreWindow()
    {
        if (_attachedWindow is IAdvancedWindowCapability adv)
            adv.Restore();
    }

    /// <summary>
    /// Hides the attached desktop window without destroying it.
    /// </summary>
    public void HideWindow()
    {
        if (_attachedWindow is IAdvancedWindowCapability adv)
            adv.Hide();
    }

    /// <summary>
    /// Gets or sets the OS-level translucent window backdrop material (e.g. Mica/Acrylic).
    /// </summary>
    public MacWindowBackdropType Backdrop
    {
        get => _backdrop;
        set => SetBackdrop(value);
    }

    /// <summary>
    /// Resolves the window base surface fill color for the requested OS backdrop material so native
    /// Mica, MicaAlt/Tabbed, and Acrylic translucency shines through with balanced theme tinting.
    /// </summary>
    public static MacColor ResolveBackdropSurfaceColor(
        MacColor baseBackground,
        MacWindowBackdropType backdrop,
        MacThemeMode mode)
    {
        switch (backdrop)
        {
            case MacWindowBackdropType.Mica:
                return baseBackground.WithAlpha((byte)(mode == MacThemeMode.Dark ? 204 : 210));

            case MacWindowBackdropType.MicaAlt:
            case MacWindowBackdropType.Tabbed:
                return baseBackground.WithAlpha((byte)(mode == MacThemeMode.Dark ? 192 : 198));

            case MacWindowBackdropType.Acrylic:
                return baseBackground.WithAlpha((byte)(mode == MacThemeMode.Dark ? 156 : 168));

            case MacWindowBackdropType.None:
            default:
                return baseBackground;
        }
    }

    /// <summary>
    /// Gets or sets the OS taskbar and titlebar window icon.
    /// </summary>
    public MacImageSource? WindowIcon
    {
        get => _windowIcon;
        set => SetWindowIcon(value);
    }

    /// <summary>
    /// Enables retained dirty-rect partial repainting on surfaces that preserve back-buffer contents
    /// across frames (such as single-buffer CPU software rasterizers or offscreen canvases).
    /// Multi-buffered GPU swap-chain backends (WGL, ANGLE EGL, EGL, GLX, Vulkan, Wayland) automatically
    /// render full frames so stale swap-chain buffers never flicker (default <see langword="true"/>).
    /// </summary>
    public bool EnablePartialRepaint { get; set; } = true;

    /// <summary>
    /// Returns <see langword="true"/> if the attached surface (or headless offscreen canvas)
    /// preserves its previous frame pixels across presents and can safely use dirty-rect partial clipping.
    /// </summary>
    public bool SupportsPartialRepaint =>
        _attachedWindow == null ||
        (_attachedWindow is IPerformanceWindowCapability perfWin
            ? perfWin.SupportsPreservedBackBuffer
            : SupportsPreservedBackBuffer(_attachedWindow.ActiveBackend));

    /// <summary>
    /// Determines whether the given <see cref="RenderBackendType"/> maintains a single persistent
    /// backing surface across frames. Multi-buffered GPU swap chains rotate or discard back buffers on
    /// present and therefore must always render full frames to avoid A/B buffer strobing/flicker.
    /// </summary>
    public static bool SupportsPreservedBackBuffer(RenderBackendType backend) =>
        backend == RenderBackendType.Software;

    /// <summary>
    /// Dirty rectangle rasterized during the most recent <see cref="RenderToCanvas"/> pass.
    /// </summary>
    public MacRect? LastFrameDirtyRect { get; private set; }

    /// <summary>
    /// Indicates whether the most recent <see cref="RenderToCanvas"/> pass executed as a partial dirty-rect repaint.
    /// </summary>
    public bool LastFrameWasPartialRepaint { get; private set; }

    /// <summary>
    /// Cumulative number of frames rasterized using partial dirty-rect clipping since creation.
    /// </summary>
    public int PartialRepaintFrameCount { get; private set; }

    /// <summary>
    /// Zero-allocation snapshot of real-time frame rendering, partial repaint efficiency,
    /// animation wakeup scheduling, element culling, and GPU resource cache telemetry.
    /// </summary>
    public MacFrameTelemetry Telemetry { get; private set; }

    /// <summary>
    /// Applies a native OS window icon to this window root and any attached <see cref="IPlatformWindow"/>.
    /// </summary>
    public void SetWindowIcon(MacImageSource? icon)
    {
        _windowIcon = icon;
        _attachedWindow?.SetWindowIcon(icon);
    }

    /// <summary>
    /// Applies an OS-level translucent backdrop material to this window root and any attached <see cref="IPlatformWindow"/>.
    /// </summary>
    public void SetBackdrop(MacWindowBackdropType backdrop)
    {
        if (_backdrop != backdrop)
        {
            _backdrop = backdrop;
            _dirtyTracker.MarkFullDirty();
            InvalidateVisual();
        }

        _attachedWindow?.SetBackdrop(backdrop);
    }

    /// <summary>
    /// Updates the OS taskbar / dock progress indicator state and normalized progress value (<c>0.0..1.0</c>).
    /// </summary>
    public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0)
    {
        double clamped = double.IsNaN(progress) || double.IsInfinity(progress)
            ? 0.0
            : MathHelper.Clamp(progress, 0.0, 1.0);
        _attachedWindow?.SetTaskbarProgress(state, clamped);
    }

    /// <summary>
    /// Routes an OS file drop payload by hit-testing at <see cref="MacFileDropEventArgs.Position"/>,
    /// bubbling <see cref="MacElement.OnFilesDropped"/> up the parent chain until <see cref="MacFileDropEventArgs.Handled"/>
    /// is set, and raising the window-level <see cref="FilesDropped"/> event.
    /// </summary>
    public void HandleFilesDropped(MacFileDropEventArgs e)
    {
        if (e == null)
            return;

        MacElement? current = HitTest(e.Position);
        while (current != null && !e.Handled)
        {
            current.OnFilesDropped(e);
            current = current.Parent;
        }

        FilesDropped?.Invoke(e);
    }

    /// <summary>
    /// Dispatches a pointer move event in window DIP coordinates through the exact same
    /// DevTools, pointer routing, traffic-light hover, and tooltip pipeline as native platform events.
    /// </summary>
    public void DispatchPointerMove(MacPoint position, MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        HandlePointerMovedCore(new MacPointerEventArgs(position, MacPointerButton.None, modifiers, clickCount: 1));
    }

    /// <summary>
    /// Dispatches a pointer button press event in window DIP coordinates through the exact same
    /// DevTools, popup light-dismiss, modal backdrop, pointer capture, focus, and IME pipeline as native platform events.
    /// </summary>
    public void DispatchPointerDown(
        MacPoint position,
        MacPointerButton button = MacPointerButton.Left,
        MacKeyModifiers modifiers = MacKeyModifiers.None,
        int clickCount = 1)
    {
        HandlePointerPressedCore(new MacPointerEventArgs(position, button, modifiers, clickCount));
    }

    /// <summary>
    /// Dispatches a pointer button release event in window DIP coordinates through the exact same
    /// DevTools and pointer routing pipeline as native platform events.
    /// </summary>
    public void DispatchPointerUp(
        MacPoint position,
        MacPointerButton button = MacPointerButton.Left,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        HandlePointerReleasedCore(new MacPointerEventArgs(position, button, modifiers, clickCount: 1));
    }

    /// <summary>
    /// Dispatches a scroll wheel event in window DIP coordinates through the exact same
    /// tooltip, DevTools, and pointer scroll routing pipeline as native platform events.
    /// </summary>
    public void DispatchPointerWheel(
        MacPoint position,
        float deltaX,
        float deltaY,
        MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        HandleScrollWheelCore(new MacScrollEventArgs(position, deltaX, deltaY, modifiers));
    }

    /// <summary>
    /// Dispatches a key press event through the exact same DevTools, tunnel/bubble keyboard routing,
    /// focus traversal, modal dismissal, hotkey, and IME caret synchronization pipeline as native platform events.
    /// </summary>
    public void DispatchKeyDown(MacKey key, MacKeyModifiers modifiers = MacKeyModifiers.None, bool isRepeat = false)
    {
        HandleKeyDownFromPlatform(new MacKeyEventArgs(key, modifiers, isRepeat));
    }

    /// <summary>
    /// Dispatches a key release event through the exact same focus-scoped keyboard routing pipeline
    /// as native platform events.
    /// </summary>
    public void DispatchKeyUp(MacKey key, MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        HandleKeyUpCore(new MacKeyEventArgs(key, modifiers, isRepeat: false));
    }

    /// <summary>
    /// Dispatches committed text input characters to the currently focused element in the active input scope,
    /// synchronizing IME caret bounds through the exact same pipeline as native platform events.
    /// </summary>
    public void DispatchTextInput(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        HandleTextInputCore(new MacTextInputEventArgs(text));
    }

    /// <summary>
    /// Dispatches an IME composition update or commit event to the currently focused element in the active
    /// input scope, synchronizing IME caret bounds through the exact same pipeline as native platform events.
    /// </summary>
    public void DispatchImeComposition(MacImeCompositionEventArgs args)
    {
        if (args == null)
            return;

        HandleImeCompositionCore(args);
    }

    /// <summary>
    /// Dispatches a window activation or deactivation transition through the exact same pipeline
    /// as native platform activation events, dismissing light-dismiss popups, tooltips, and pointer capture on deactivation.
    /// </summary>
    public void DispatchWindowActivation(bool isActive)
    {
        HandleWindowActivationCore(isActive);
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Window;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(TitleBar.Title))
            return TitleBar.Title;
        return !string.IsNullOrEmpty(Name) ? Name! : "Window";
    }

    /// <inheritdoc />
    protected override bool CanCullSubtreeByBounds => false;

    /// <inheritdoc />
    public override bool HasActiveAnimation =>
        _overlayAnimating ||
        _exitingOverlay != null ||
        _themeTransitionActive ||
        TooltipService.HasActiveAnimation ||
        (_devToolsOverlay != null && _devToolsOverlay.HasActiveAnimation) ||
        base.HasActiveAnimation;

    /// <summary>
    /// Aggregates animation wakeup requirements across the entire visible visual tree without heap allocations.
    /// Returns <c>0.0</c> if any continuous full-rate animation is active, a positive delay in seconds if only
    /// event-driven timed wakeups (carets, spinners, toasts, low-frequency indicators) are pending,
    /// or <see langword="null"/> when completely idle.
    /// </summary>
    public override double? GetNextAnimationWakeDelaySeconds()
    {
        int activeContinuousCount = 0;
        int scheduledWakeCount = 0;
        double? minDelay = null;

        if (AnimationClock.HasActiveAnimations ||
            _overlayAnimating ||
            _exitingOverlay != null ||
            _themeTransitionActive ||
            (_devToolsOverlay != null && _devToolsOverlay.HasActiveAnimation))
        {
            activeContinuousCount++;
            minDelay = 0.0;
        }

        double? tooltipDelay = TooltipService.GetNextWakeDelaySeconds();
        if (tooltipDelay.HasValue)
        {
            double d = tooltipDelay.Value;
            if (double.IsNaN(d) || double.IsInfinity(d) || d <= 0.0001)
            {
                activeContinuousCount++;
                minDelay = 0.0;
            }
            else
            {
                scheduledWakeCount++;
                if (!minDelay.HasValue || d < minDelay.Value)
                    minDelay = d;
            }
        }

        IReadOnlyList<MacElement> children = Children;
        for (int i = 0; i < children.Count; i++)
        {
            AggregateWakeDelays(children[i], ref activeContinuousCount, ref scheduledWakeCount, ref minDelay);
        }

        _lastActiveAnimationCount = activeContinuousCount;
        _lastScheduledWakeCount = scheduledWakeCount;
        _lastNextWakeDelaySeconds = minDelay;
        return minDelay;
    }

    private static void AggregateWakeDelays(
        MacElement element,
        ref int activeContinuousCount,
        ref int scheduledWakeCount,
        ref double? minDelay)
    {
        if (!element.IsVisible)
            return;

        double? delay = element.GetNextAnimationWakeDelaySeconds();
        if (delay.HasValue)
        {
            double d = delay.Value;
            if (double.IsNaN(d) || double.IsInfinity(d) || d <= 0.0001)
            {
                activeContinuousCount++;
                minDelay = 0.0;
            }
            else
            {
                scheduledWakeCount++;
                if (!minDelay.HasValue || d < minDelay.Value)
                    minDelay = d;
            }
        }

        IReadOnlyList<MacElement> children = element.Children;
        for (int i = 0; i < children.Count; i++)
        {
            AggregateWakeDelays(children[i], ref activeContinuousCount, ref scheduledWakeCount, ref minDelay);
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> when a visual repaint, layout pass, animation clock entry,
    /// or active element animation requires rendering another frame.
    /// </summary>
    public bool HasPendingRender =>
        _visualInvalidated ||
        _layoutDirty ||
        _overlayAnimating ||
        _exitingOverlay != null ||
        _themeTransitionActive ||
        TooltipService.HasActiveAnimation ||
        (_devToolsOverlay != null && _devToolsOverlay.HasActiveAnimation) ||
        AnimationClock.HasActiveAnimations ||
        HasAnyActiveElementAnimations();

    public static MacWindowRoot? FindFor(MacElement? element)
    {
        MacElement? cursor = element;
        while (cursor != null)
        {
            if (cursor is MacWindowRoot root)
                return root;
            cursor = cursor.Parent;
        }
        return null;
    }

    /// <summary>
    /// Displays a modal dialog (<see cref="MacAlertDialog"/>), sheet (<see cref="MacSheet"/>),
    /// or custom overlay element over a translucent macOS dimming scrim.
    /// </summary>
    public void ShowOverlay(MacElement overlay)
    {
        if (overlay == null) throw new ArgumentNullException(nameof(overlay));

        int generation = ++_overlayGeneration;

        PopupLayer.DismissAllLightDismiss();
        if (_overlayGeneration != generation)
            return;

        TooltipService.Hide();
        PointerRouter.CancelCapture();
        if (_overlayGeneration != generation)
            return;

        if (_isZoomButtonHoveredFromOs)
            SetOsMaximizeButtonHover(false);

        // Immediately cancel any fading-out overlay before presenting a new one.
        CancelExitingOverlay();
        if (_overlayGeneration != generation)
            return;

        if (_activeOverlay != null)
        {
            Action? detachPrev = _detachOverlayDismiss;
            _detachOverlayDismiss = null;
            detachPrev?.Invoke();

            MacElement previous = _activeOverlay;
            _activeOverlay = null;
            RemoveChild(previous);
            if (_overlayGeneration != generation)
                return;
        }

        bool savedFocusInThisCall = false;
        if (!_hasSavedOverlayFocus)
        {
            FocusManager.SaveFocus();
            _hasSavedOverlayFocus = true;
            savedFocusInThisCall = true;
        }

        _activeOverlay = overlay;

        if (overlay is MacAlertDialog alert)
        {
            alert.ResetDismissState();
            Action onDismiss = () =>
            {
                if (ReferenceEquals(_activeOverlay, alert))
                    DismissOverlay();
            };
            alert.Dismissed += onDismiss;
            _detachOverlayDismiss = () => alert.Dismissed -= onDismiss;
        }
        else if (overlay is MacSheet sheet)
        {
            sheet.ResetDismissState();
            Action onDismiss = () =>
            {
                if (ReferenceEquals(_activeOverlay, sheet))
                    DismissOverlay();
            };
            sheet.DismissRequested += onDismiss;
            _detachOverlayDismiss = () => sheet.DismissRequested -= onDismiss;
        }

        if (EnableOverlayAnimations &&
            !MacConfig.ReduceMotion &&
            MacConfig.AnimationEnabled &&
            _hasRenderedFirstFrame)
        {
            _overlayAnimating = true;
            _overlayAnimElapsed = 0.0;
            _overlayAnimProgress = 0f;
        }
        else
        {
            _overlayAnimating = false;
            _overlayAnimElapsed = OverlayEnterDurationSeconds;
            _overlayAnimProgress = 1f;
        }

        try
        {
            AddChild(overlay);
        }
        catch
        {
            if (ReferenceEquals(_activeOverlay, overlay))
            {
                Action? detachFailed = _detachOverlayDismiss;
                _detachOverlayDismiss = null;
                detachFailed?.Invoke();

                _activeOverlay = null;
                _overlayAnimating = false;
                _overlayAnimElapsed = OverlayEnterDurationSeconds;
                _overlayAnimProgress = 1f;
            }

            if (savedFocusInThisCall && _hasSavedOverlayFocus)
            {
                _hasSavedOverlayFocus = false;
                if (!FocusManager.RestoreSavedFocus(this))
                    FocusManager.ValidateFocus(this);
            }

            throw;
        }

        if (_overlayGeneration != generation || !ReferenceEquals(_activeOverlay, overlay))
        {
            if (!ReferenceEquals(_activeOverlay, overlay) &&
                !ReferenceEquals(_exitingOverlay, overlay) &&
                ReferenceEquals(overlay.Parent, this) &&
                !IsManagedSlotChild(overlay))
            {
                RemoveChild(overlay);
            }
            return;
        }

        FocusManager.ClearFocus();
        if (_overlayGeneration != generation)
            return;

        FocusManager.ValidateFocus(this);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Dismisses the currently displayed modal overlay, if any.
    /// </summary>
    public void DismissOverlay()
    {
        if (_activeOverlay == null)
            return;

        int generation = ++_overlayGeneration;

        Action? detach = _detachOverlayDismiss;
        _detachOverlayDismiss = null;
        detach?.Invoke();

        MacElement removed = _activeOverlay;
        _activeOverlay = null;

        float currentProgress = _overlayAnimating ? _overlayAnimProgress : 1f;
        _overlayAnimating = false;
        _overlayAnimElapsed = OverlayEnterDurationSeconds;
        _overlayAnimProgress = 1f;

        PopupLayer.DismissAllLightDismiss();
        TooltipService.Hide();
        PointerRouter.CancelCapture();
        if (_isZoomButtonHoveredFromOs)
            SetOsMaximizeButtonHover(false);

        if (_overlayGeneration != generation)
        {
            if (!ReferenceEquals(_activeOverlay, removed) &&
                !ReferenceEquals(_exitingOverlay, removed) &&
                ReferenceEquals(removed.Parent, this) &&
                !IsManagedSlotChild(removed))
            {
                RemoveChild(removed);
            }
            return;
        }

        if (EnableOverlayAnimations &&
            !MacConfig.ReduceMotion &&
            MacConfig.AnimationEnabled &&
            _hasRenderedFirstFrame)
        {
            CancelExitingOverlay();
            if (_overlayGeneration != generation)
            {
                if (!ReferenceEquals(_activeOverlay, removed) &&
                    !ReferenceEquals(_exitingOverlay, removed) &&
                    ReferenceEquals(removed.Parent, this) &&
                    !IsManagedSlotChild(removed))
                {
                    RemoveChild(removed);
                }
                return;
            }

            if (ReferenceEquals(removed.Parent, this))
            {
                _exitingOverlay = removed;
                _exitingOverlayElapsed = 0.0;
                _exitingOverlayStartProgress = MathHelper.Clamp(currentProgress, 0.05f, 1f);
            }
        }
        else
        {
            if (ReferenceEquals(removed.Parent, this))
                RemoveChild(removed);
            if (_overlayGeneration != generation)
                return;
        }

        if (_hasSavedOverlayFocus)
        {
            _hasSavedOverlayFocus = false;
            if (!FocusManager.RestoreSavedFocus(this))
                FocusManager.ClearFocus();
        }
        else
        {
            FocusManager.ClearFocus();
        }

        FocusManager.ValidateFocus(this);
        if (FocusManager.FocusedElement == null)
            _lastReportedImeRect = null;

        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Closes all currently open floating and modal popups hosted in <see cref="PopupLayer"/>
    /// and validates focus state cleanly. Idempotent and safe to invoke repeatedly or re-entrantly.
    /// </summary>
    public void CloseAllPopups()
    {
        if (_isClosingAllPopups)
            return;

        _isClosingAllPopups = true;
        try
        {
            PopupLayer.CloseAll();
            FocusManager.ValidateFocus(this);
            if (FocusManager.FocusedElement == null)
                _lastReportedImeRect = null;
        }
        finally
        {
            _isClosingAllPopups = false;
        }
    }

    /// <summary>
    /// Clears all transient window interaction state — closing open popups in <see cref="PopupLayer"/>,
    /// dismissing any active or exiting modal overlay, snapping active transitions, hiding tooltips in
    /// <see cref="TooltipService"/>, cancelling drag-and-drop in <see cref="DragDropManager"/> and pointer
    /// capture/hover in <see cref="PointerRouter"/>, clearing focus and saved focus history in
    /// <see cref="FocusManager"/>, and pruning detached references in <see cref="DevToolsOverlay"/> —
    /// without removing structural slots (<see cref="TitleBar"/>, <see cref="Sidebar"/>, <see cref="Content"/>,
    /// <see cref="FeedbackOverlay"/>). Idempotent and safe to invoke repeatedly or re-entrantly.
    /// </summary>
    public void ClearTransientState()
    {
        if (_isClearingTransientState)
            return;

        _isClearingTransientState = true;
        try
        {
            TooltipService.Hide();
            DragDropManager.CancelDrag();
            PointerRouter.CancelCapture();
            PointerRouter.RouteExit(this);

            if (_isZoomButtonHoveredFromOs)
                SetOsMaximizeButtonHover(false);

            CloseAllPopups();

            if (_activeOverlay != null)
                DismissOverlay();

            CancelExitingOverlay();
            SnapTransitions();

            _modalPopupFocusEntries.Clear();
            _hasSavedOverlayFocus = false;
            FocusManager.ClearSavedFocus();
            FocusManager.ClearFocus();
            _lastReportedImeRect = null;

            // Ensure callbacks triggered by popup/overlay dismissal left no lingering tooltip or drag state.
            TooltipService.Hide();
            DragDropManager.CancelDrag();
            PointerRouter.CancelCapture();
            PointerRouter.RouteExit(this);

            MacDevToolsOverlay? devTools = _devToolsOverlay;
            if (devTools != null)
            {
                if (devTools.IsPickerMode)
                    devTools.IsPickerMode = false;
                PruneDevToolsDetachedReferences(removedSubtree: null);
            }

            InvalidateVisual();
        }
        finally
        {
            _isClearingTransientState = false;
        }
    }

    private void RequestDismissActiveOverlay(bool fromEscape)
    {
        MacElement? overlay = _activeOverlay;
        if (overlay == null)
            return;

        if (overlay is MacAlertDialog alert)
        {
            if (fromEscape)
                alert.TriggerEscapeDismiss();
            else
                alert.RequestDismiss();

            if (ReferenceEquals(_activeOverlay, overlay))
                DismissOverlay();
        }
        else if (overlay is MacSheet sheet)
        {
            sheet.RequestDismiss();

            if (ReferenceEquals(_activeOverlay, overlay))
                DismissOverlay();
        }
        else
        {
            DismissOverlay();
        }
    }

    /// <summary>
    /// Immediately snaps any active overlay enter/exit animations and theme switch veil transition
    /// to their final settled state.
    /// </summary>
    public void SnapTransitions()
    {
        bool changed = false;

        if (_overlayAnimating)
        {
            _overlayAnimating = false;
            _overlayAnimElapsed = OverlayEnterDurationSeconds;
            _overlayAnimProgress = 1f;
            changed = true;
        }

        if (_exitingOverlay != null)
        {
            CancelExitingOverlay();
            changed = true;
        }

        if (_themeTransitionActive)
        {
            _themeTransitionActive = false;
            _themeTransitionElapsed = ThemeTransitionDurationSeconds;
            _themeTransitionProgress = 1f;
            changed = true;
        }

        if (changed)
        {
            InvalidateVisual();
        }
    }

    private void CancelExitingOverlay()
    {
        if (_exitingOverlay == null)
            return;

        MacElement toRemove = _exitingOverlay;
        _exitingOverlay = null;
        _exitingOverlayElapsed = 0.0;
        RemoveChild(toRemove);
    }

    /// <inheritdoc />
    public override void OnAnimationTick(double deltaTime)
    {
        base.OnAnimationTick(deltaTime);

        if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        bool changed = false;

        if (_overlayAnimating)
        {
            _overlayAnimElapsed += deltaTime;
            if (_overlayAnimElapsed >= OverlayEnterDurationSeconds)
            {
                _overlayAnimElapsed = OverlayEnterDurationSeconds;
                _overlayAnimProgress = 1f;
                _overlayAnimating = false;
            }
            else
            {
                _overlayAnimProgress = MathHelper.Clamp(
                    (float)(_overlayAnimElapsed / OverlayEnterDurationSeconds),
                    0f,
                    1f);
            }
            changed = true;
        }

        if (_exitingOverlay != null)
        {
            _exitingOverlayElapsed += deltaTime;
            if (_exitingOverlayElapsed >= OverlayExitDurationSeconds)
            {
                CancelExitingOverlay();
            }
            changed = true;
        }

        if (_themeTransitionActive)
        {
            _themeTransitionElapsed += deltaTime;
            if (_themeTransitionElapsed >= ThemeTransitionDurationSeconds)
            {
                _themeTransitionElapsed = ThemeTransitionDurationSeconds;
                _themeTransitionProgress = 1f;
                _themeTransitionActive = false;
            }
            else
            {
                _themeTransitionProgress = MathHelper.Clamp(
                    (float)(_themeTransitionElapsed / ThemeTransitionDurationSeconds),
                    0f,
                    1f);
            }
            changed = true;
        }

        if (changed)
        {
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnChildRemoved(MacElement child)
    {
        if (ReferenceEquals(_activeOverlay, child))
        {
            _overlayGeneration++;
            Action? detach = _detachOverlayDismiss;
            _detachOverlayDismiss = null;
            detach?.Invoke();

            _activeOverlay = null;
            _overlayAnimating = false;
            _overlayAnimElapsed = OverlayEnterDurationSeconds;
            _overlayAnimProgress = 1f;

            if (_hasSavedOverlayFocus)
            {
                _hasSavedOverlayFocus = false;
                if (!FocusManager.RestoreSavedFocus(this))
                    FocusManager.ValidateFocus(this);
            }
        }
        if (ReferenceEquals(_exitingOverlay, child))
        {
            _exitingOverlay = null;
            _exitingOverlayElapsed = 0.0;
        }
        if (ReferenceEquals(_feedbackOverlay, child))
        {
            _feedbackOverlay = null;
        }
        if (ReferenceEquals(_sidebar, child))
        {
            _sidebar = null;
            TitleBar.SidebarInset = 0f;
        }
        if (ReferenceEquals(_content, child))
        {
            _content = null;
        }

        CleanupDetachedSubtreeState(child, validateFocus: true);
    }

    /// <inheritdoc />
    protected override void OnChildrenCleared()
    {
        _contentGeneration++;
        _sidebarGeneration++;
        _feedbackOverlayGeneration++;
        _overlayGeneration++;

        Action? detach = _detachOverlayDismiss;
        _detachOverlayDismiss = null;
        detach?.Invoke();

        _activeOverlay = null;
        _exitingOverlay = null;
        _exitingOverlayElapsed = 0.0;
        _overlayAnimating = false;
        _overlayAnimElapsed = OverlayEnterDurationSeconds;
        _overlayAnimProgress = 1f;
        _feedbackOverlay = null;
        _sidebar = null;
        _content = null;
        TitleBar.SidebarInset = 0f;

        _hasSavedOverlayFocus = false;
        _modalPopupFocusEntries.Clear();

        TooltipService.Hide();
        DragDropManager.CancelDrag();
        PointerRouter.CancelCapture();
        PointerRouter.RouteExit(this);
        if (_isZoomButtonHoveredFromOs)
            SetOsMaximizeButtonHover(false);

        FocusManager.ClearSavedFocus();
        FocusManager.ClearFocus();
        _lastReportedImeRect = null;

        PruneDevToolsDetachedReferences(removedSubtree: null);
    }

    private void CleanupDetachedSubtreeState(MacElement detachedSubtree, bool validateFocus)
    {
        if (detachedSubtree == null)
            return;

        TooltipService.OnElementDetached(detachedSubtree);

        if (DragDropManager.IsDragging)
        {
            MacElement? dragSource = DragDropManager.DragSourceElement;
            MacElement? dragTarget = DragDropManager.CurrentTarget;
            if ((dragSource != null && (IsDescendantOrSelf(dragSource, detachedSubtree) || !IsDescendantOrSelf(dragSource, this))) ||
                (dragTarget != null && (IsDescendantOrSelf(dragTarget, detachedSubtree) || !IsDescendantOrSelf(dragTarget, this))))
            {
                DragDropManager.CancelDrag();
            }
        }
        else if (DragDropManager.HasPendingDrag)
        {
            MacElement? currentCaptured = PointerRouter.CapturedElement;
            if (currentCaptured == null ||
                IsDescendantOrSelf(currentCaptured, detachedSubtree) ||
                !IsDescendantOrSelf(currentCaptured, this))
            {
                DragDropManager.CancelPendingDrag();
            }
        }

        MacElement? captured = PointerRouter.CapturedElement;
        bool capturedDetached = captured != null &&
                                (IsDescendantOrSelf(captured, detachedSubtree) || !IsDescendantOrSelf(captured, this));
        MacElement? hovered = PointerRouter.HoveredElement;
        bool hoveredDetached = hovered != null &&
                               (IsDescendantOrSelf(hovered, detachedSubtree) || !IsDescendantOrSelf(hovered, this));

        if (capturedDetached || SubtreeHasPressedElement(detachedSubtree))
        {
            PointerRouter.CancelCapture();
        }
        else if (hoveredDetached)
        {
            PointerRouter.RouteExit(this);
        }

        if (validateFocus)
        {
            FocusManager.ValidateFocus(this);
            if (FocusManager.FocusedElement == null)
                _lastReportedImeRect = null;
        }

        PruneDevToolsDetachedReferences(detachedSubtree);
    }

    private static bool SubtreeHasPressedElement(MacElement element)
    {
        if (element.IsPressed)
            return true;

        IReadOnlyList<MacElement> children = element.Children;
        for (int i = 0; i < children.Count; i++)
        {
            if (SubtreeHasPressedElement(children[i]))
                return true;
        }

        return false;
    }

    private void PruneDevToolsDetachedReferences(MacElement? removedSubtree)
    {
        MacDevToolsOverlay? devTools = _devToolsOverlay;
        if (devTools == null)
            return;

        bool changed = false;

        MacElement? selected = devTools.SelectedElement;
        if (selected != null &&
            ((removedSubtree != null && IsDescendantOrSelf(selected, removedSubtree)) ||
             !IsDescendantOrSelf(selected, this)))
        {
            devTools.SelectElement(null);
            changed = true;
        }

        MacElement? hovered = devTools.HoveredElement;
        if (hovered != null &&
            ((removedSubtree != null && IsDescendantOrSelf(hovered, removedSubtree)) ||
             !IsDescendantOrSelf(hovered, this)))
        {
            if (devTools.IsPickerMode)
            {
                devTools.IsPickerMode = false;
                changed = true;
            }
        }

        IReadOnlyList<MacDevToolsVisualNode> visualTree = devTools.LastVisualTree;
        if (visualTree.Count > 0)
        {
            bool hasDetachedNode = false;
            for (int i = 0; i < visualTree.Count; i++)
            {
                MacElement? nodeElement = visualTree[i].Element;
                if (nodeElement == null)
                    continue;

                if ((removedSubtree != null && IsDescendantOrSelf(nodeElement, removedSubtree)) ||
                    !IsDescendantOrSelf(nodeElement, this))
                {
                    hasDetachedNode = true;
                    break;
                }
            }

            if (hasDetachedNode)
            {
                devTools.RefreshSnapshot(this);
                changed = true;
            }
        }

        if (changed && devTools.HasVisualOverlay)
        {
            InvalidateVisualForDevTools();
        }
    }

    /// <summary>
    /// Detaches this window root from its currently attached <see cref="IPlatformWindow"/> (if any),
    /// unsubscribing all event and capability handlers, clearing window callbacks, and detaching
    /// the visual tree so child controls release bindings, command listeners, and native child handles.
    /// Safe to call multiple times.
    /// </summary>
    public void DetachPlatformWindow()
    {
        DetachPlatformWindowCore(detachVisualTree: true);
    }

    private void DetachPlatformWindowCore(bool detachVisualTree)
    {
        if (_isDetachingPlatformWindow)
            return;

        _isDetachingPlatformWindow = true;
        try
        {
            Action? detach = _detachWindowHandlers;
            _detachWindowHandlers = null;
            detach?.Invoke();

            if (_attachedWindowClipboard != null)
            {
                if (ReferenceEquals(Clipboard, _attachedWindowClipboard))
                {
                    Clipboard = _preAttachClipboard ?? new InMemoryClipboard();
                }

                _attachedWindowClipboard = null;
                _preAttachClipboard = null;
            }

            PopupLayer.AttachOsPopupHost(null);
            TooltipService.OnWindowDeactivated();
            DragDropManager.CancelDrag();
            _attachedWindow = null;
            _lastReportedImeRect = null;
            PointerRouter.CancelCapture();
            if (_isZoomButtonHoveredFromOs)
                SetOsMaximizeButtonHover(false);

            if (detachVisualTree)
            {
                _frameWatch.Stop();
                CancelExitingOverlay();
                SnapTransitions();
                PopupLayer.DismissAllLightDismiss();
                FocusManager.ClearFocus();
                FocusManager.ClearSavedFocus();
                _modalPopupFocusEntries.Clear();
                _hasSavedOverlayFocus = false;

                MacDevToolsOverlay? devTools = _devToolsOverlay;
                if (devTools != null && devTools.IsPickerMode)
                    devTools.IsPickerMode = false;

                SetVisualTreeAttached(false);
                PruneDevToolsDetachedReferences(removedSubtree: null);
            }
        }
        finally
        {
            _isDetachingPlatformWindow = false;
        }
    }

    /// <summary>
    /// Binds this window root to a native desktop <see cref="IPlatformWindow"/> (Win32 or Linux X11),
    /// connecting render frames, custom chrome hit-testing, traffic lights, pointer/keyboard input, and cursor updates.
    /// </summary>
    public void AttachPlatformWindow(IPlatformWindow window)
    {
        if (window == null) throw new ArgumentNullException(nameof(window));

        DetachPlatformWindowCore(detachVisualTree: false);

        Action onClose = window.Close;
        Action onMinimize = () =>
        {
            if (_canMinimize)
                window.Minimize();
        };
        Action onMaximize = () =>
        {
            if (_canMaximize)
                window.ToggleMaximize();
        };
        Action<MacCursorType> onCursor = window.SetCursor;
        Action<string> onTitleChanged = title => window.Title = title;
        Action<MacElement?, MacElement?> onFocusChanged = (_, _) =>
        {
            SyncImeCaretRect();
            if (_attachedWindow is IImeCompositionRefreshCapability imeRefresh)
                imeRefresh.RefreshImeCompositionMode();
        };

        Action? onCaptureLost = null;
        if (window is IPointerCaptureLossCapability)
        {
            onCaptureLost = () =>
            {
                PointerRouter.CancelCapture();
                if (_isZoomButtonHoveredFromOs)
                    SetOsMaximizeButtonHover(false);
                InvalidateVisual();
            };
        }

        Action<MacDragEventArgs>? onOsDragEntered = null;
        Action<MacDragEventArgs>? onOsDragOver = null;
        Action? onOsDragLeft = null;
        Action<MacDragEventArgs>? onOsDropped = null;
        if (window is IOsDragDropCapability)
        {
            onOsDragEntered = e =>
            {
                if (e == null) return;
                DragDropManager.BeginDrag(
                    source: null,
                    e.Data,
                    e.AllowedEffects,
                    e.Position,
                    previewLabel: null,
                    isExternalOsDrag: true);
                e.Effects = DragDropManager.UpdateDrag(this, e.Position, e.Modifiers);
                e.Handled = e.Effects != MacDragDropEffects.None;
                InvalidateVisual();
            };
            onOsDragOver = e =>
            {
                if (e == null) return;
                if (!DragDropManager.IsDragging)
                {
                    DragDropManager.BeginDrag(
                        source: null,
                        e.Data,
                        e.AllowedEffects,
                        e.Position,
                        previewLabel: null,
                        isExternalOsDrag: true);
                }
                e.Effects = DragDropManager.UpdateDrag(this, e.Position, e.Modifiers);
                e.Handled = e.Effects != MacDragDropEffects.None;
            };
            onOsDragLeft = () =>
            {
                DragDropManager.CancelDrag();
                InvalidateVisual();
            };
            onOsDropped = e =>
            {
                if (e == null) return;
                if (!DragDropManager.IsDragging)
                {
                    DragDropManager.BeginDrag(
                        source: null,
                        e.Data,
                        e.AllowedEffects,
                        e.Position,
                        previewLabel: null,
                        isExternalOsDrag: true);
                }
                e.Effects = DragDropManager.CompleteDrop(this, e.Position, e.Modifiers);
                e.Handled = e.Effects != MacDragDropEffects.None;
                InvalidateVisual();
            };
        }

        Action<IMacCanvas, MacSize, float> onRenderFrame = (canvas, size, _) =>
        {
            long now = _frameWatch.ElapsedTicks;
            double rawDt = (now - _lastFrameTicks) / (double)Stopwatch.Frequency;
            _lastFrameTicks = now;

            bool wasAnimating = _wasAnimatingLastFrame;
            bool hadContinuous = _hadContinuousAnimationLastFrame;
            if (wasAnimating && rawDt > 0.0)
            {
                double timedDt = Math.Min(rawDt, 60.0);
                if (hadContinuous)
                {
                    // Clamp single-frame continuous step to 1/30s so snapshot capture or transient spikes never
                    // teleport transitions, while keeping timed wakeups (toasts, carets, timers) real-time.
                    double continuousDt = Math.Min(rawDt, 1.0 / 30.0);
                    StepAnimationsInternal(timedDt: timedDt, continuousDt: continuousDt);
                }
                else
                {
                    // Only event-driven timed wakeups (caret blink, progress ring, toast countdown) were pending;
                    // preserve real elapsed sleep duration for timed controls while keeping newly triggered
                    // continuous transitions on frame 0 so they never teleport.
                    StepAnimationsInternal(timedDt: timedDt, continuousDt: 0.0);
                }
            }

            RenderToCanvas(canvas, size);

            double? nextWake = _lastNextWakeDelaySeconds;
            bool stillAnimating = nextWake.HasValue;
            bool hasContinuous = nextWake.HasValue && nextWake.Value <= 0.0001;
            _wasAnimatingLastFrame = stillAnimating;
            _hadContinuousAnimationLastFrame = hasContinuous;

            // Reset frame clock right after frame 0 of a newly started animation so frame 1 advances
            // smoothly by one monitor refresh interval instead of jumping over the idle gap or capture time.
            if ((!wasAnimating && stillAnimating) || (!hadContinuous && hasContinuous))
            {
                _lastFrameTicks = _frameWatch.ElapsedTicks;
            }
        };

        Action<MacSize> onResized = _ =>
        {
            InvalidateMeasure();
            InvalidateVisual();
        };

        Action<float> onDpiChanged = _ =>
        {
            _lastReportedImeRect = null;
            _dirtyTracker.MarkFullDirty();
            InvalidateMeasure();
            InvalidateVisual(null);
        };

        Action<MacPointerEventArgs> onMove = HandlePointerMovedCore;
        Action<MacPointerEventArgs> onPress = HandlePointerPressedCore;
        Action<MacPointerEventArgs> onRelease = HandlePointerReleasedCore;
        Action onExit = HandlePointerExitedCore;
        Action<MacScrollEventArgs> onScroll = HandleScrollWheelCore;

        Action<MacKeyEventArgs> onKeyDown = HandleKeyDownFromPlatform;
        Action<MacKeyEventArgs> onKeyUp = HandleKeyUpCore;
        Action<MacTextInputEventArgs> onTextInput = HandleTextInputCore;
        Action<MacImeCompositionEventArgs> onImeComposition = HandleImeCompositionCore;
        Action<bool> onActivation = HandleWindowActivationCore;
        Action<MacWindowClosingEventArgs> onClosing = e => Closing?.Invoke(e);
        Action<MacFileDropEventArgs> onFilesDropped = HandleFilesDropped;
        Action<MacThemeMode> onSystemThemeChanged = mode =>
        {
            if (MacConfig.FollowSystemTheme)
                MacConfig.SetDarkMode(mode == MacThemeMode.Dark);
        };
        Action onClosed = DetachPlatformWindow;

        _detachWindowHandlers = () =>
        {
            TitleBar.TrafficLights.CloseClicked -= onClose;
            TitleBar.TrafficLights.MinimizeClicked -= onMinimize;
            TitleBar.TrafficLights.MaximizeClicked -= onMaximize;
            TitleBar.TitleChanged -= onTitleChanged;
            PointerRouter.CursorChanged -= onCursor;
            FocusManager.FocusChanged -= onFocusChanged;

            window.HitTestCallback = null;
            window.HasPendingRenderCallback = null;
            if (window is IPerformanceWindowCapability detachPerfWin)
                detachPerfWin.NextWakeDelayProvider = null;
            if (window is IImeCompositionCapability detachImeCap)
                detachImeCap.SupportsInlineImeCompositionProvider = null;
            if (window is IPointerCaptureLossCapability detachCaptureCap && onCaptureLost != null)
                detachCaptureCap.PointerCaptureLost -= onCaptureLost;
            if (window is IOsDragDropCapability detachOsDragCap)
            {
                if (onOsDragEntered != null) detachOsDragCap.OsDragEntered -= onOsDragEntered;
                if (onOsDragOver != null) detachOsDragCap.OsDragOver -= onOsDragOver;
                if (onOsDragLeft != null) detachOsDragCap.OsDragLeft -= onOsDragLeft;
                if (onOsDropped != null) detachOsDragCap.OsDropped -= onOsDropped;
            }
            PopupLayer.AttachOsPopupHost(null);
            window.AccessibilityProvider = null;
            window.RenderFrame -= onRenderFrame;
            window.Resized -= onResized;
            window.DpiChanged -= onDpiChanged;
            window.PointerMoved -= onMove;
            window.PointerPressed -= onPress;
            window.PointerReleased -= onRelease;
            window.PointerExited -= onExit;
            window.ScrollWheel -= onScroll;
            window.KeyDown -= onKeyDown;
            window.KeyUp -= onKeyUp;
            window.TextInput -= onTextInput;
            window.ImeComposition -= onImeComposition;
            window.ActivationChanged -= onActivation;
            window.Closing -= onClosing;
            window.FilesDropped -= onFilesDropped;
            window.SystemThemeChanged -= onSystemThemeChanged;
            window.Closed -= onClosed;

            if (ReferenceEquals(_attachedWindow, window))
                _attachedWindow = null;
        };

        try
        {
            _attachedWindow = window;
            _lastReportedImeRect = null;
            _hasRenderedFirstFrame = false;
            _dirtyTracker.MarkFullDirty();

            IMacClipboard? windowClipboard = window.Clipboard;
            if (windowClipboard != null)
            {
                _preAttachClipboard = Clipboard;
                _attachedWindowClipboard = windowClipboard;
                Clipboard = windowClipboard;
            }

            if (!IsAttachedToVisualTree)
            {
                SetVisualTreeAttached(true);
            }

            IsWindowActive = window.IsActive;
            ActiveBackendLabel = string.IsNullOrWhiteSpace(window.RendererDescription)
                ? window.ActiveBackend.ToString()
                : $"{window.ActiveBackend} ({window.RendererDescription})";

            if (!string.IsNullOrWhiteSpace(TitleBar.Title))
                window.Title = TitleBar.Title;

            if (_windowIcon != null)
                window.SetWindowIcon(_windowIcon);
            if (_backdrop != MacWindowBackdropType.None)
                window.SetBackdrop(_backdrop);

            if (window is IAdvancedWindowCapability advWin)
            {
                if (_topMostSet) advWin.TopMost = _topMost; else _topMost = advWin.TopMost;
                if (_showInTaskbarSet) advWin.ShowInTaskbar = _showInTaskbar; else _showInTaskbar = advWin.ShowInTaskbar;
                if (_windowOpacitySet) advWin.WindowOpacity = _windowOpacity; else _windowOpacity = advWin.WindowOpacity;
                if (_clickThroughSet) advWin.ClickThrough = _clickThrough; else _clickThrough = advWin.ClickThrough;
                if (_canMinimizeSet) advWin.CanMinimize = _canMinimize; else _canMinimize = advWin.CanMinimize;
                if (_canMaximizeSet) advWin.CanMaximize = _canMaximize; else _canMaximize = advWin.CanMaximize;

                if (MacConfig.FollowSystemTheme)
                {
                    MacThemeMode systemMode = advWin.QueryCurrentSystemThemeMode();
                    MacConfig.SetDarkMode(systemMode == MacThemeMode.Dark);
                    MacTheme currentTheme = Theme;
                    if (currentTheme.Mode != systemMode)
                        Theme = currentTheme.WithMode(systemMode);
                }

                TitleBar.TrafficLights.InvalidateVisual();
            }

            PopupLayer.AttachOsPopupHost(window as IOsPopupHostCapability);

            window.AccessibilityProvider = new MacAccessibilityTreeBuilder(this);

            _frameWatch.Restart();
            _lastFrameTicks = _frameWatch.ElapsedTicks;
            _wasAnimatingLastFrame = false;
            _hadContinuousAnimationLastFrame = false;

            TitleBar.TrafficLights.CloseClicked += onClose;
            TitleBar.TrafficLights.MinimizeClicked += onMinimize;
            TitleBar.TrafficLights.MaximizeClicked += onMaximize;
            TitleBar.TitleChanged += onTitleChanged;
            PointerRouter.CursorChanged += onCursor;
            FocusManager.FocusChanged += onFocusChanged;

            window.HitTestCallback = point => EvaluateWindowHitTest(window, point);
            window.HasPendingRenderCallback = () => HasPendingRender;

            if (window is IPerformanceWindowCapability perfWin)
            {
                perfWin.NextWakeDelayProvider = GetNextAnimationWakeDelaySeconds;
                perfWin.ApplyPerformanceMode(MacConfig.PerformanceMode);
                perfWin.ApplyFrameRatePolicy(MacConfig.FrameRateMode, MacConfig.TargetFps);
            }

            if (window is IImeCompositionCapability imeCap)
            {
                imeCap.SupportsInlineImeCompositionProvider = () =>
                {
                    FocusManager.ValidateFocus(this);
                    return FocusManager.FocusedElement?.SupportsInlineImeComposition == true;
                };
            }

            if (window is IPointerCaptureLossCapability captureCap && onCaptureLost != null)
            {
                captureCap.PointerCaptureLost += onCaptureLost;
            }

            if (window is IOsDragDropCapability osDragCap &&
                onOsDragEntered != null &&
                onOsDragOver != null &&
                onOsDragLeft != null &&
                onOsDropped != null)
            {
                osDragCap.OsDragEntered += onOsDragEntered;
                osDragCap.OsDragOver += onOsDragOver;
                osDragCap.OsDragLeft += onOsDragLeft;
                osDragCap.OsDropped += onOsDropped;
            }

            window.RenderFrame += onRenderFrame;
            window.Resized += onResized;
            window.DpiChanged += onDpiChanged;
            window.PointerMoved += onMove;
            window.PointerPressed += onPress;
            window.PointerReleased += onRelease;
            window.PointerExited += onExit;
            window.ScrollWheel += onScroll;
            window.KeyDown += onKeyDown;
            window.KeyUp += onKeyUp;
            window.TextInput += onTextInput;
            window.ImeComposition += onImeComposition;
            window.ActivationChanged += onActivation;
            window.Closing += onClosing;
            window.FilesDropped += onFilesDropped;
            window.SystemThemeChanged += onSystemThemeChanged;
            window.Closed += onClosed;

            window.Invalidate();
        }
        catch
        {
            DetachPlatformWindowCore(detachVisualTree: false);
            throw;
        }
    }

    /// <summary>
    /// Advances the <see cref="AnimationClock"/> and notifies every visible element in the visual tree
    /// using a reusable zero-allocation element snapshot.
    /// Returns <see langword="true"/> if any animation ticked or visual invalidation was requested.
    /// </summary>
    public bool StepAnimations(double deltaTime)
    {
        if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return false;

        return StepAnimationsInternal(timedDt: deltaTime, continuousDt: deltaTime);
    }

    private bool StepAnimationsInternal(double timedDt, double continuousDt)
    {
        bool wasInvalidated = _visualInvalidated;
        _visualInvalidated = false;
        bool clockTicked = continuousDt > 0.0 && AnimationClock.Tick(continuousDt);

        // Snapshot tree using reusable list to avoid per-frame allocations while remaining safe if
        // an animation callback mutates children.
        bool useSharedBuffer = !_isSteppingAnimations;
        List<MacElement> snapshot = useSharedBuffer ? _tickSnapshot : new List<MacElement>(32);
        if (useSharedBuffer)
            _isSteppingAnimations = true;

        try
        {
            snapshot.Clear();
            CollectVisibleElements(this, snapshot);

            bool hasContinuousDt = continuousDt > 0.0;
            bool hasTimedDt = timedDt > 0.0;
            bool distinctTimedDt = hasContinuousDt && hasTimedDt && Math.Abs(timedDt - continuousDt) > 1e-6;

            for (int i = 0; i < snapshot.Count; i++)
            {
                MacElement element = snapshot[i];
                if (!element.IsVisible || !element.IsAttachedToVisualTree || !element.IsEffectivelyVisible)
                    continue;

                if (hasContinuousDt)
                {
                    if (distinctTimedDt && !ReferenceEquals(element, this))
                    {
                        double? wakeDelay = element.GetNextAnimationWakeDelaySeconds();
                        if (wakeDelay.HasValue &&
                            !double.IsNaN(wakeDelay.Value) &&
                            !double.IsInfinity(wakeDelay.Value) &&
                            wakeDelay.Value > 0.0001)
                        {
                            element.OnAnimationTick(timedDt);
                            continue;
                        }
                    }

                    element.OnAnimationTick(continuousDt);
                }
                else if (hasTimedDt)
                {
                    if (ReferenceEquals(element, this))
                        continue;

                    double? wakeDelay = element.GetNextAnimationWakeDelaySeconds();
                    if (wakeDelay.HasValue &&
                        !double.IsNaN(wakeDelay.Value) &&
                        !double.IsInfinity(wakeDelay.Value) &&
                        wakeDelay.Value > 0.0001)
                    {
                        element.OnAnimationTick(timedDt);
                    }
                }
            }
        }
        finally
        {
            snapshot.Clear();
            if (useSharedBuffer)
            {
                if (_tickSnapshot.Capacity > 512)
                    _tickSnapshot.Capacity = 64;
                _isSteppingAnimations = false;
            }
        }

        double? tooltipWake = TooltipService.GetNextWakeDelaySeconds();
        bool tooltipIsContinuous = tooltipWake.HasValue &&
                                   (double.IsNaN(tooltipWake.Value) ||
                                    double.IsInfinity(tooltipWake.Value) ||
                                    tooltipWake.Value <= 0.0001);
        double tooltipDt = tooltipIsContinuous ? continuousDt : timedDt;
        bool tooltipTicked = tooltipDt > 0.0 && TooltipService.Step(tooltipDt);
        if (tooltipTicked)
        {
            InvalidateVisual();
        }

        bool devToolsTicked = false;
        MacDevToolsOverlay? devTools = _devToolsOverlay;
        if (devTools != null)
        {
            double devToolsDt = continuousDt > 0.0 ? continuousDt : timedDt;
            if (devToolsDt > 0.0 && devTools.Step(devToolsDt))
            {
                devToolsTicked = true;
                InvalidateVisualForDevTools();
            }
        }

        bool tickInvalidated = _visualInvalidated;
        _visualInvalidated = wasInvalidated || tickInvalidated;
        return clockTicked || tooltipTicked || devToolsTicked || tickInvalidated;
    }

    private static void CollectVisibleElements(MacElement node, List<MacElement> target)
    {
        if (!node.IsVisible)
            return;

        target.Add(node);

        IReadOnlyList<MacElement> children = node.Children;
        for (int i = 0; i < children.Count; i++)
        {
            CollectVisibleElements(children[i], target);
        }
    }

    /// <summary>
    /// Performs retained layout (Measure &amp; Arrange only when dirty or viewport resized) for
    /// <paramref name="viewportSize"/> and renders the complete macOS window chrome, sidebar,
    /// content, titlebar, modal overlay, and outer specular rim, using dirty-rect partial repaint
    /// clipping whenever safe and enabled via <see cref="EnablePartialRepaint"/>.
    /// </summary>
    public void RenderToCanvas(IMacCanvas canvas, MacSize viewportSize)
    {
        if (canvas == null || viewportSize.IsEmpty)
            return;

        long frameStartTimestamp = Stopwatch.GetTimestamp();

        bool resized = !ApproximatelySize(_lastViewportSize, viewportSize);
        bool hadLayoutPass = false;
        if (_layoutDirty || resized)
        {
            Measure(viewportSize);
            Arrange(new MacRect(0f, 0f, viewportSize.Width, viewportSize.Height));
            _lastViewportSize = viewportSize;
            _layoutDirty = false;
            hadLayoutPass = true;
        }

        if (hadLayoutPass || resized)
            _dirtyTracker.MarkFullDirty();

        FocusManager.ValidateFocus(this);

        MacTheme theme = Theme;
        MacRect viewportRect = new(0f, 0f, viewportSize.Width, viewportSize.Height);
        MacRect? rawDirty = _dirtyTracker.ConsumeDirtyRect(viewportSize);
        int frameDirtyRectCount = _frameDirtyRectCount;
        _frameDirtyRectCount = 0;
        if (frameDirtyRectCount == 0 && !(rawDirty.HasValue && rawDirty.Value.IsEmpty))
            frameDirtyRectCount = 1;

        bool hasOpenOverlayOrPopup =
            (_activeOverlay != null && _activeOverlay.IsVisible) ||
            (_exitingOverlay != null && _exitingOverlay.IsVisible) ||
            _themeTransitionActive ||
            DragDropManager.IsDragging ||
            TooltipService.IsTooltipVisible ||
            TooltipService.Opacity > 0.001f ||
            (PopupLayer.HasOpenPopups && PopupLayer.IsVisible) ||
            (_devToolsOverlay != null && _devToolsOverlay.HasVisualOverlay);
        bool hasTranslucentWindowBackdrop =
            _backdrop != MacWindowBackdropType.None ||
            theme.WindowBackground.A < 255;

        bool transparentCorners = _attachedWindow == null || _attachedWindow.SupportsPerPixelTransparency;
        bool maximized = _attachedWindow?.WindowState == MacWindowState.Maximized ||
                         _attachedWindow?.WindowState == MacWindowState.Fullscreen;
        float activeCornerRadius = (maximized || !transparentCorners) ? 0f : theme.WindowCornerRadius;

        MacRect? paddedClip = null;
        if (EnablePartialRepaint &&
            SupportsPartialRepaint &&
            _hasRenderedFirstFrame &&
            rawDirty.HasValue &&
            !hadLayoutPass &&
            !resized &&
            !hasOpenOverlayOrPopup)
        {
            float clipPad = theme.IsLiquidGlass
                ? Math.Max(32f, theme.CardGlass.BlurRadius + 6f)
                : 20f;
            MacRect inflated = rawDirty.Value.Inflate(clipPad, clipPad).Intersect(viewportRect);
            float viewportArea = viewportSize.Width * viewportSize.Height;
            if (!inflated.IsEmpty && viewportArea > 0f && (inflated.Width * inflated.Height) < (viewportArea * 0.90f))
            {
                paddedClip = inflated;
            }
        }

        int culledCount;

        using (MacRenderCullContext.BeginFrame(paddedClip ?? viewportRect, isPartialDirtyClip: paddedClip.HasValue))
        {
            if (paddedClip.HasValue)
            {
                LastFrameDirtyRect = paddedClip.Value;
                LastFrameWasPartialRepaint = true;
                PartialRepaintFrameCount++;

                bool touchesRoundedCorner = false;
                if (activeCornerRadius > 0.5f)
                {
                    // Apple continuous squircle curve extends ~1.52x corner radius along both edges.
                    float cornerSpan = (activeCornerRadius * 1.55f) + 2f;
                    MacRect clip = paddedClip.Value;
                    bool nearLeft = clip.Left < cornerSpan;
                    bool nearRight = clip.Right > viewportRect.Right - cornerSpan;
                    bool nearTop = clip.Top < cornerSpan;
                    bool nearBottom = clip.Bottom > viewportRect.Bottom - cornerSpan;
                    touchesRoundedCorner = (nearLeft || nearRight) && (nearTop || nearBottom);
                }

                canvas.Save();
                try
                {
                    canvas.ClipRect(paddedClip.Value);
                    if (hasTranslucentWindowBackdrop || touchesRoundedCorner)
                        canvas.Clear(MacColor.Transparent);
                    Render(canvas);
                }
                finally
                {
                    canvas.Restore();
                }
            }
            else
            {
                LastFrameDirtyRect = viewportRect;
                LastFrameWasPartialRepaint = false;
                bool clearTransparent = transparentCorners || _backdrop != MacWindowBackdropType.None;
                canvas.Clear(clearTransparent ? MacColor.Transparent : theme.WindowBackground);
                Render(canvas);
            }

            // Render active drag-and-drop ghost pill above all window content, overlays, and popups.
            if (DragDropManager.IsDragging)
            {
                DragDropManager.RenderOverlay(canvas, theme);
            }

            culledCount = MacRenderCullContext.CulledCount;
        }

        _hasRenderedFirstFrame = true;
        _layoutDirty = false;
        _visualInvalidated = false;
        SyncImeCaretRect();

        if (_attachedWindow is IDirtyRectPresentCapability dirtyPresent)
        {
            dirtyPresent.SetFrameDirtyRect(LastFrameWasPartialRepaint ? paddedClip : null);
        }

        long frameEndTimestamp = Stopwatch.GetTimestamp();
        double lastFrameCpuMs = Math.Max(0.0, (frameEndTimestamp - frameStartTimestamp) * 1000.0 / Stopwatch.Frequency);

        _devToolsOverlay?.RecordFrameTiming(lastFrameCpuMs, frameDirtyRectCount);

        _totalRenderedFrames++;
        _averageFrameCpuMs = _totalRenderedFrames == 1
            ? lastFrameCpuMs
            : (_averageFrameCpuMs * 0.85) + (lastFrameCpuMs * 0.15);

        if (_lastRenderCompletedTimestamp != 0)
        {
            double intervalSeconds = (frameEndTimestamp - _lastRenderCompletedTimestamp) / (double)Stopwatch.Frequency;
            if (intervalSeconds > 1.5)
            {
                _smoothedFps = 0f;
            }
            else if (intervalSeconds > 0.00005)
            {
                float instantFps = (float)Math.Min(10000.0, 1.0 / intervalSeconds);
                _smoothedFps = _smoothedFps <= 0.01f
                    ? instantFps
                    : (_smoothedFps * 0.82f) + (instantFps * 0.18f);
            }
        }
        _lastRenderCompletedTimestamp = frameEndTimestamp;

        float totalViewportArea = viewportSize.Width * viewportSize.Height;
        MacRect renderedDirty = LastFrameDirtyRect ?? viewportRect;
        float dirtyAreaPercent = totalViewportArea > 0f
            ? MathHelper.Clamp((renderedDirty.Width * renderedDirty.Height) * 100f / totalViewportArea, 0f, 100f)
            : 100f;
        float partialRatio = _totalRenderedFrames > 0
            ? MathHelper.Clamp(PartialRepaintFrameCount / (float)_totalRenderedFrames, 0f, 1f)
            : 0f;

        GetNextAnimationWakeDelaySeconds();

        IPerformanceWindowCapability? perfWindow = _attachedWindow as IPerformanceWindowCapability;
        Telemetry = new MacFrameTelemetry(
            fps: _smoothedFps,
            lastFrameCpuMs: lastFrameCpuMs,
            averageFrameCpuMs: _averageFrameCpuMs,
            lastFrameWasPartialRepaint: LastFrameWasPartialRepaint,
            partialRepaintRatio: partialRatio,
            lastDirtyAreaPercent: dirtyAreaPercent,
            activeAnimationCount: _lastActiveAnimationCount,
            scheduledWakeCount: _lastScheduledWakeCount,
            nextWakeDelaySeconds: _lastNextWakeDelaySeconds,
            culledElementCount: culledCount,
            gpuResourceCacheBytes: perfWindow?.GpuResourceCacheBytes ?? 0L,
            performanceMode: MacConfig.PerformanceMode,
            frameRateMode: MacConfig.FrameRateMode,
            targetFps: MacConfig.TargetFps,
            activeBackend: _activeBackendLabel,
            retainedGpuLayerActive: perfWindow?.IsRetainedGpuLayerActive ?? false);
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        MacTheme theme = Theme;
        MacRect windowRect = Bounds;
        bool maximized = _attachedWindow?.WindowState == MacWindowState.Maximized ||
                         _attachedWindow?.WindowState == MacWindowState.Fullscreen;
        bool transparentCorners = _attachedWindow == null || _attachedWindow.SupportsPerPixelTransparency;
        float radius = (maximized || !transparentCorners) ? 0f : theme.WindowCornerRadius;
        MacCornerRadius windowCorner = new(radius);

        canvas.Save();
        try
        {
            if (radius > 0.5f)
                canvas.ClipRoundRect(windowRect, windowCorner, squircle: true);

            // 1. Window base surface
            MacColor baseSurfaceColor = ResolveBackdropSurfaceColor(theme.WindowBackground, _backdrop, theme.Mode);
            canvas.DrawRect(windowRect, new MacSolidBrush(baseSurfaceColor));

            // 2. Sidebar + crisp vertical divider
            if (_sidebar != null && _sidebar.IsVisible)
            {
                _sidebar.Render(canvas);

                float sepX = _sidebar.Bounds.Right + 0.5f;
                canvas.DrawLine(
                    new MacPoint(sepX, _sidebar.Bounds.Top),
                    new MacPoint(sepX, _sidebar.Bounds.Bottom),
                    theme.SeparatorColor,
                    1f,
                    roundCap: false);
            }

            // 3. Main Content surface
            if (_content != null && _content.IsVisible)
            {
                _content.Render(canvas);
            }

            // 3b. Any extra custom children added directly via AddChild(...)
            IReadOnlyList<MacElement> children = Children;
            for (int i = 0; i < children.Count; i++)
            {
                MacElement child = children[i];
                if (child.IsVisible && !IsManagedSlotChild(child))
                {
                    child.Render(canvas);
                }
            }

            // 4. Unified macOS TitleBar across top
            if (TitleBar.IsVisible)
            {
                TitleBar.Render(canvas);
            }

            // 5. Modal overlay scrim + dialog/sheet (with smooth enter & exit animations)
            if (_activeOverlay != null && _activeOverlay.IsVisible)
            {
                RenderActiveOverlay(canvas, windowRect, theme, _activeOverlay);
            }
            else if (_exitingOverlay != null && _exitingOverlay.IsVisible)
            {
                RenderExitingOverlay(canvas, windowRect, theme, _exitingOverlay);
            }

            // 5a. Top-level feedback overlay layer (above TitleBar/Sidebar/Content/Overlays, below PopupLayer)
            if (_feedbackOverlay != null && _feedbackOverlay.IsVisible)
            {
                _feedbackOverlay.Render(canvas);
            }

            // 5b. Floating popup layer (menus, popovers, dropdowns, tooltips)
            if (PopupLayer.HasOpenPopups && PopupLayer.IsVisible)
            {
                PopupLayer.Render(canvas);
            }

            // 5b2. Top-most managed hover tooltip overlay
            if (TooltipService.IsTooltipVisible || TooltipService.Opacity > 0.001f)
            {
                TooltipService.Render(canvas, windowRect, theme);
            }

            // 5c. Smooth theme switch veil (softens Light<->Dark and Classic<->LiquidGlass transitions)
            if (_themeTransitionActive)
            {
                float easeOut = (float)EasingCurves.Evaluate(_themeTransitionProgress, MacEasingType.EaseOutCubic);
                float veilOpacity = MathHelper.Clamp((1f - easeOut) * 0.45f, 0f, 1f);
                if (veilOpacity > 0.001f)
                {
                    MacColor veilColor = _themeTransitionFromBg.MultiplyOpacity(veilOpacity);
                    canvas.DrawRect(windowRect, new MacSolidBrush(veilColor));
                }
            }

            // 6. Outer subtle macOS specular window rim border
            MacColor outerBorder = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, theme.IsLiquidGlass ? 0.22 : 0.14)
                : MacColor.FromRgba(0, 0, 0, theme.IsLiquidGlass ? 0.12 : 0.14);

            if (radius > 0.5f)
            {
                canvas.DrawRoundRect(
                    windowRect.Deflate(0.5f),
                    new MacCornerRadius(Math.Max(0f, radius - 0.5f)),
                    fill: null,
                    stroke: outerBorder,
                    strokeWidth: 1f,
                    squircle: true);

                if (theme.IsLiquidGlass)
                {
                    MacColor glint = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.26)
                        : MacColor.FromRgba(255, 255, 255, 0.85);
                    canvas.DrawLine(
                        new MacPoint(windowRect.Left + radius, windowRect.Top + 1f),
                        new MacPoint(windowRect.Right - radius, windowRect.Top + 1f),
                        glint,
                        1f,
                        roundCap: true);
                }
            }
            else
            {
                if (transparentCorners)
                {
                    canvas.DrawRect(windowRect.Deflate(0.5f), fill: null, stroke: outerBorder, strokeWidth: 1f);
                }
                else if (theme.IsLiquidGlass && !maximized)
                {
                    // On opaque DWM-rounded windows (e.g. Windows 11 DWMWCP_ROUND), DWM renders the outer rounded border;
                    // draw only a subtle top specular glint inset cleanly past the native 8px corner radius.
                    MacColor glint = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.22)
                        : MacColor.FromRgba(255, 255, 255, 0.80);
                    canvas.DrawLine(
                        new MacPoint(windowRect.Left + 10f, windowRect.Top + 0.5f),
                        new MacPoint(windowRect.Right - 10f, windowRect.Top + 0.5f),
                        glint,
                        1f,
                        roundCap: true);
                }
            }

            // 7. Built-in F12 DevTools overlay (performance HUD, layout bounds, dirty-rect heatmap, inspector panel)
            MacDevToolsOverlay? devTools = _devToolsOverlay;
            if (devTools != null && devTools.HasVisualOverlay)
            {
                canvas.Save();
                try
                {
                    devTools.Render(canvas, this, Bounds, EffectiveTheme);
                }
                finally
                {
                    canvas.Restore();
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderActiveOverlay(IMacCanvas canvas, MacRect windowRect, MacTheme theme, MacElement overlay)
    {
        double baseScrimAlpha = theme.IsDark ? 0.44 : 0.22;

        if (!_overlayAnimating)
        {
            canvas.DrawRect(windowRect, new MacSolidBrush(MacColor.FromRgba(0, 0, 0, baseScrimAlpha)));
            overlay.Render(canvas);
            return;
        }

        float t = MathHelper.Clamp(_overlayAnimProgress, 0f, 1f);
        float easeOut = (float)EasingCurves.Evaluate(t, MacEasingType.EaseOutCubic);
        double scrimAlpha = baseScrimAlpha * easeOut;
        if (scrimAlpha > 0.001)
        {
            canvas.DrawRect(windowRect, new MacSolidBrush(MacColor.FromRgba(0, 0, 0, scrimAlpha)));
        }

        float renderOpacity = Math.Max(0.02f, easeOut);
        if (overlay is MacSheet)
        {
            float dy = -36f * (1f - easeOut);
            MacRect layerBounds = overlay.Bounds.IsEmpty ? windowRect : overlay.Bounds;
            MacPageTransitionEvaluator.ApplyLayerTransform(
                canvas,
                layerBounds,
                renderOpacity,
                0f,
                dy,
                1f,
                1f,
                () => overlay.Render(canvas));
        }
        else
        {
            float spring = MacPageTransitionEvaluator.EaseOutBack(t, overshoot: 0.55f);
            float scale = 0.93f + 0.07f * spring;
            MacPageTransitionEvaluator.ApplyLayerTransform(
                canvas,
                windowRect,
                renderOpacity,
                0f,
                0f,
                scale,
                scale,
                () => overlay.Render(canvas));
        }
    }

    private void RenderExitingOverlay(IMacCanvas canvas, MacRect windowRect, MacTheme theme, MacElement overlay)
    {
        float exitFraction = MathHelper.Clamp(
            (float)(_exitingOverlayElapsed / OverlayExitDurationSeconds),
            0f,
            1f);
        float easedExit = (float)EasingCurves.Evaluate(exitFraction, MacEasingType.EaseOutCubic);
        float remaining = MathHelper.Clamp(_exitingOverlayStartProgress * (1f - easedExit), 0f, 1f);
        if (remaining <= 0.001f)
            return;

        double baseScrimAlpha = theme.IsDark ? 0.44 : 0.22;
        canvas.DrawRect(windowRect, new MacSolidBrush(MacColor.FromRgba(0, 0, 0, baseScrimAlpha * remaining)));

        if (overlay is MacSheet)
        {
            float dy = -36f * (1f - remaining);
            MacRect layerBounds = overlay.Bounds.IsEmpty ? windowRect : overlay.Bounds;
            MacPageTransitionEvaluator.ApplyLayerTransform(
                canvas,
                layerBounds,
                remaining,
                0f,
                dy,
                1f,
                1f,
                () => overlay.Render(canvas));
        }
        else
        {
            float scale = 0.93f + 0.07f * remaining;
            MacPageTransitionEvaluator.ApplyLayerTransform(
                canvas,
                windowRect,
                remaining,
                0f,
                0f,
                scale,
                scale,
                () => overlay.Render(canvas));
        }
    }

    public override void InvalidateVisual()
    {
        InvalidateVisual(null);
    }

    public override void InvalidateVisual(MacRect? dirtyBounds)
    {
        if (!_syncingTheme)
        {
            MacTheme? local = base.LocalTheme;
            if (local != null && !ReferenceEquals(local, _theme))
            {
                ApplyThemeCore(local, syncBaseLocalTheme: false);
                return;
            }
            if (local == null && !ReferenceEquals(_theme, MacTheme.Light()))
            {
                ApplyThemeCore(MacTheme.Light(), syncBaseLocalTheme: false);
                return;
            }
        }

        _visualInvalidated = true;
        if (dirtyBounds.HasValue && !dirtyBounds.Value.IsEmpty)
        {
            _dirtyTracker.MarkDirty(dirtyBounds.Value);
            if (!_suppressDirtyHeatmapRecording)
            {
                _frameDirtyRectCount++;
                MacDevToolsOverlay? devTools = _devToolsOverlay;
                if (devTools != null && devTools.ShowDirtyRectHeatmap)
                    devTools.RecordDirtyRect(dirtyBounds.Value);
            }
        }
        else
        {
            _dirtyTracker.MarkFullDirty();
            if (!_suppressDirtyHeatmapRecording)
            {
                _frameDirtyRectCount++;
                MacDevToolsOverlay? devTools = _devToolsOverlay;
                if (devTools != null && devTools.ShowDirtyRectHeatmap && !Bounds.IsEmpty)
                    devTools.RecordDirtyRect(Bounds);
            }
        }

        _attachedWindow?.Invalidate();
    }

    private void InvalidateVisualForDevTools()
    {
        bool previous = _suppressDirtyHeatmapRecording;
        _suppressDirtyHeatmapRecording = true;
        try
        {
            InvalidateVisual(null);
        }
        finally
        {
            _suppressDirtyHeatmapRecording = previous;
        }
    }

    public override void InvalidateMeasure()
    {
        base.InvalidateMeasure();
        _layoutDirty = true;
        InvalidateVisual();
    }

    public override void InvalidateArrange()
    {
        base.InvalidateArrange();
        _layoutDirty = true;
        InvalidateVisual();
    }

    private bool HasActiveFrameAnimations =>
        _overlayAnimating ||
        _exitingOverlay != null ||
        _themeTransitionActive ||
        TooltipService.HasActiveAnimation ||
        (_devToolsOverlay != null && _devToolsOverlay.HasActiveAnimation) ||
        AnimationClock.HasActiveAnimations ||
        HasAnyActiveElementAnimations();

    private bool HasAnyActiveElementAnimations() => HasActiveAnimationInSubtree(this);

    private static bool HasActiveAnimationInSubtree(MacElement element)
    {
        if (!element.IsVisible)
            return false;

        if (element.HasActiveAnimation)
            return true;

        IReadOnlyList<MacElement> children = element.Children;
        for (int i = 0; i < children.Count; i++)
        {
            if (HasActiveAnimationInSubtree(children[i]))
                return true;
        }

        return false;
    }

    private void SyncImeCaretRect()
    {
        IPlatformWindow? window = _attachedWindow;
        if (window == null)
            return;

        if (!FocusManager.ValidateFocus(this))
        {
            _lastReportedImeRect = null;
            return;
        }

        MacRect? caretRect = FocusManager.FocusedElement?.GetImeCaretRect();
        if (!caretRect.HasValue)
        {
            _lastReportedImeRect = null;
            return;
        }

        MacRect rect = caretRect.Value;
        if (rect.IsEmpty)
            return;

        if (_lastReportedImeRect.HasValue && ApproximatelyRect(_lastReportedImeRect.Value, rect))
            return;

        _lastReportedImeRect = rect;
        window.SetImeCaretRect(rect);
    }

    private bool IsManagedSlotChild(MacElement child) =>
        ReferenceEquals(child, TitleBar) ||
        ReferenceEquals(child, _sidebar) ||
        ReferenceEquals(child, _content) ||
        ReferenceEquals(child, _activeOverlay) ||
        ReferenceEquals(child, _exitingOverlay) ||
        ReferenceEquals(child, _feedbackOverlay) ||
        ReferenceEquals(child, PopupLayer);

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (PopupLayer.HasOpenPopups && PopupLayer.IsVisible)
        {
            MacElement? popupHit = PopupLayer.HitTest(localPoint);
            if (popupHit != null)
                return popupHit;
        }

        if (_feedbackOverlay != null && _feedbackOverlay.IsVisible)
        {
            MacElement? feedbackHit = _feedbackOverlay.HitTest(localPoint);
            if (feedbackHit != null)
                return feedbackHit;
        }

        // Modal isolation: when an overlay is open, underlying controls are shielded from pointer input
        if (_activeOverlay != null && _activeOverlay.IsVisible)
        {
            return _activeOverlay.HitTest(localPoint) ?? this;
        }

        if (TitleBar.IsVisible)
        {
            MacElement? titleHit = TitleBar.HitTest(localPoint);
            if (titleHit != null)
                return titleHit;
        }

        IReadOnlyList<MacElement> children = Children;
        for (int i = children.Count - 1; i >= 0; i--)
        {
            MacElement child = children[i];
            if (child.IsVisible && !IsManagedSlotChild(child))
            {
                MacElement? extraHit = child.HitTest(localPoint);
                if (extraHit != null)
                    return extraHit;
            }
        }

        if (_content != null && _content.IsVisible)
        {
            MacElement? contentHit = _content.HitTest(localPoint);
            if (contentHit != null)
                return contentHit;
        }

        if (_sidebar != null && _sidebar.IsVisible)
        {
            MacElement? sideHit = _sidebar.HitTest(localPoint);
            if (sideHit != null)
                return sideHit;
        }

        return HitTestSelf(localPoint) ? this : null;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 1120f : availableSize.Width;
        float h = float.IsInfinity(availableSize.Height) ? 740f : availableSize.Height;

        float estimatedTitleH = TitleBar.IsVisible
            ? MathHelper.Clamp(TitleBar.Height ?? MacTitleBar.DefaultHeight, TitleBar.MinHeight, TitleBar.MaxHeight) + TitleBar.Margin.Vertical
            : 0f;
        float titleMeasureH = Math.Max(MacTitleBar.DefaultHeight, estimatedTitleH);
        float bodyH = Math.Max(0f, h - estimatedTitleH);

        float sideW = 0f;
        if (_sidebar != null && _sidebar.IsVisible)
        {
            sideW = _sidebar.Measure(new MacSize(Math.Min(320f, w * 0.4f), bodyH)).Width;
        }

        // Compute SidebarInset BEFORE measuring TitleBar so TitleBar measures with accurate inset and stays clean.
        TitleBar.SidebarInset = sideW;

        float titleH = TitleBar.IsVisible
            ? TitleBar.Measure(new MacSize(w, titleMeasureH)).Height
            : TitleBar.Measure(MacSize.Zero).Height;
        float actualBodyH = Math.Max(0f, h - titleH);

        if (_sidebar != null && _sidebar.IsVisible && Math.Abs(actualBodyH - bodyH) > 0.01f)
        {
            sideW = _sidebar.Measure(new MacSize(Math.Min(320f, w * 0.4f), actualBodyH)).Width;
            if (Math.Abs(TitleBar.SidebarInset - sideW) > 0.01f)
            {
                TitleBar.SidebarInset = sideW;
                if (TitleBar.IsVisible)
                    titleH = TitleBar.Measure(new MacSize(w, titleMeasureH)).Height;
            }
        }
        bodyH = actualBodyH;

        if (_content != null && _content.IsVisible)
        {
            float contentW = Math.Max(0f, w - sideW - (sideW > 0f ? 1f : 0f));
            _content.Measure(new MacSize(contentW, bodyH));
        }

        IReadOnlyList<MacElement> children = Children;
        for (int i = 0; i < children.Count; i++)
        {
            MacElement child = children[i];
            if (child.IsVisible && !IsManagedSlotChild(child))
            {
                child.Measure(new MacSize(w, bodyH));
            }
        }

        if (_activeOverlay != null && _activeOverlay.IsVisible)
        {
            _activeOverlay.Measure(new MacSize(Math.Max(0f, w - 48f), Math.Max(0f, h - 48f)));
        }

        if (_exitingOverlay != null && _exitingOverlay.IsVisible)
        {
            _exitingOverlay.Measure(new MacSize(Math.Max(0f, w - 48f), Math.Max(0f, h - 48f)));
        }

        if (_feedbackOverlay != null && _feedbackOverlay.IsVisible)
        {
            _feedbackOverlay.Measure(new MacSize(w, h));
        }

        PopupLayer.Measure(new MacSize(w, h));

        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        float titleH = TitleBar.IsVisible ? TitleBar.DesiredSize.Height : 0f;
        if (TitleBar.IsVisible)
        {
            TitleBar.Arrange(new MacRect(bounds.X, bounds.Y, bounds.Width, titleH));
        }

        float bodyY = bounds.Y + titleH;
        float bodyH = Math.Max(0f, bounds.Height - titleH);
        float sideW = 0f;

        if (_sidebar != null && _sidebar.IsVisible)
        {
            sideW = Math.Min(_sidebar.DesiredSize.Width, bounds.Width * 0.45f);
            _sidebar.Arrange(new MacRect(bounds.X, bodyY, sideW, bodyH));
        }

        if (_content != null && _content.IsVisible)
        {
            float contentX = bounds.X + sideW + (sideW > 0f ? 1f : 0f);
            float contentW = Math.Max(0f, bounds.Right - contentX);
            _content.Arrange(new MacRect(contentX, bodyY, contentW, bodyH));
        }

        MacRect bodyRect = new(bounds.X, bodyY, bounds.Width, bodyH);
        IReadOnlyList<MacElement> children = Children;
        for (int i = 0; i < children.Count; i++)
        {
            MacElement child = children[i];
            if (child.IsVisible && !IsManagedSlotChild(child))
            {
                child.Arrange(bodyRect);
            }
        }

        if (_activeOverlay != null && _activeOverlay.IsVisible)
        {
            ArrangeOverlayElement(_activeOverlay, bounds, titleH);
        }

        if (_exitingOverlay != null && _exitingOverlay.IsVisible)
        {
            ArrangeOverlayElement(_exitingOverlay, bounds, titleH);
        }

        if (_feedbackOverlay != null && _feedbackOverlay.IsVisible)
        {
            _feedbackOverlay.Arrange(bounds);
        }

        PopupLayer.Arrange(bounds);
        TooltipService.UpdateViewportBounds(bounds);
    }

    private static void ArrangeOverlayElement(MacElement overlay, MacRect bounds, float titleH)
    {
        MacSize ovSize = overlay.DesiredSize;
        float ovW = Math.Min(bounds.Width - 32f, ovSize.Width);
        float ovH = Math.Min(bounds.Height - 32f, ovSize.Height);
        float ovX = bounds.X + (bounds.Width - ovW) * 0.5f;

        // Sheets attach cleanly right under the titlebar; alerts & generic overlays center vertically
        float ovY = overlay is MacSheet
            ? bounds.Y + titleH + 10f
            : bounds.Y + (bounds.Height - ovH) * 0.5f;

        overlay.Arrange(new MacRect(ovX, ovY, Math.Max(0f, ovW), Math.Max(0f, ovH)));
    }

    private void HandlePointerMovedCore(MacPointerEventArgs e)
    {
        if (e == null)
            return;

        bool wasOsZoomHovered = _isZoomButtonHoveredFromOs;
        if (wasOsZoomHovered)
            _isZoomButtonHoveredFromOs = false;

        MacDevToolsOverlay? devTools = _devToolsOverlay;
        if (devTools != null && devTools.HandlePointerMove(this, e.Position))
        {
            SyncTrafficLightsHoverAfterClientPointer(wasOsZoomHovered);
            TooltipService.OnPointerMoved(null, new MacPoint(-1f, -1f));
            e.Handled = true;
            InvalidateVisualForDevTools();
            return;
        }

        PointerRouter.RouteMove(this, e);
        SyncTrafficLightsHoverAfterClientPointer(wasOsZoomHovered);

        if (DragDropManager.IsDragging || PointerRouter.CapturedElement != null)
        {
            TooltipService.OnPointerPressed();
        }
        else
        {
            TooltipService.OnPointerMoved(PointerRouter.HoveredElement, e.Position);
        }
    }

    private void HandlePointerPressedCore(MacPointerEventArgs e)
    {
        if (e == null)
            return;

        TooltipService.OnPointerPressed();

        bool wasOsZoomHovered = _isZoomButtonHoveredFromOs;
        if (wasOsZoomHovered)
            _isZoomButtonHoveredFromOs = false;

        MacDevToolsOverlay? devTools = _devToolsOverlay;
        bool interceptedByDevTools = false;
        MacElement? clickSource = null;

        try
        {
            if (devTools != null && devTools.HandlePointerDown(this, e.Position, e.Button))
            {
                interceptedByDevTools = true;
                PointerRouter.CancelCapture();
                e.Handled = true;
                InvalidateVisualForDevTools();
                return;
            }

            if (devTools != null)
            {
                clickSource = HitTest(e.Position);
            }

            bool clickedPopupContent = false;
            if (PopupLayer.HasOpenPopups && PopupLayer.IsVisible)
            {
                MacElement? popupHit = PopupLayer.HitTest(e.Position);
                clickedPopupContent = popupHit != null && !ReferenceEquals(popupHit, PopupLayer);
                if (!clickedPopupContent)
                {
                    // Click landed outside all open popup contents (null or PopupLayer light-dismiss backdrop).
                    // Dismiss light-dismiss popups FIRST and consume the click cleanly without dismissing _activeOverlay.
                    if (PopupLayer.HandlePointerPressed(e.Position))
                    {
                        PointerRouter.CancelCapture();
                        e.Handled = true;
                        SyncImeCaretRect();
                        return;
                    }

                    if (ReferenceEquals(popupHit, PopupLayer))
                    {
                        // Modal non-light-dismiss popup backdrop consumes clicks outside its bounds.
                        e.Handled = true;
                        return;
                    }
                }
                else
                {
                    // Click landed inside a lower nested popup; dismiss light-dismiss popups stacked above it
                    // before RoutePress runs (in case the clicked item sets e.Handled = true).
                    PopupLayer.TrimLightDismissPopupsAbove(e.Position);
                }
            }

            bool clickedFeedbackOverlay = _feedbackOverlay != null &&
                                          _feedbackOverlay.IsVisible &&
                                          _feedbackOverlay.HitTest(e.Position) != null;

            if (!clickedPopupContent && !clickedFeedbackOverlay && _activeOverlay != null && !_activeOverlay.Bounds.Contains(e.Position))
            {
                if (DismissOverlayOnBackdropClick && _activeOverlay is not MacAlertDialog)
                    RequestDismissActiveOverlay(fromEscape: false);
                e.Handled = true;
                return;
            }

            PointerRouter.RoutePress(this, e, FocusManager);
            SyncImeCaretRect();
        }
        finally
        {
            if (devTools != null && !interceptedByDevTools)
            {
                devTools.RecordEvent(
                    "PointerDown",
                    clickSource ?? PointerRouter.CapturedElement ?? PointerRouter.HoveredElement ?? this,
                    FormatPointerEventDetail(e),
                    e.Handled);
            }

            SyncTrafficLightsHoverAfterClientPointer(wasOsZoomHovered);
        }
    }

    private void HandlePointerReleasedCore(MacPointerEventArgs e)
    {
        if (e == null)
            return;

        MacDevToolsOverlay? devTools = _devToolsOverlay;
        if (devTools != null && devTools.HandlePointerUp(this, e.Position, e.Button))
        {
            if (PointerRouter.CapturedElement != null)
                PointerRouter.CancelCapture();
            e.Handled = true;
            InvalidateVisualForDevTools();
            return;
        }

        PointerRouter.RouteRelease(this, e);
    }

    private void HandlePointerExitedCore()
    {
        PointerRouter.RouteExit(this);
        TooltipService.OnPointerMoved(null, new MacPoint(-1f, -1f));
        if (_isZoomButtonHoveredFromOs &&
            TitleBar.IsVisible &&
            TitleBar.ShowTrafficLights &&
            TitleBar.TrafficLights.IsVisible &&
            TitleBar.TrafficLights.IsEffectivelyEnabled)
        {
            if (!TitleBar.TrafficLights.IsHovered)
                TitleBar.TrafficLights.IsHovered = true;
            TitleBar.TrafficLights.InvalidateVisual();
        }
    }

    private void HandleScrollWheelCore(MacScrollEventArgs e)
    {
        if (e == null)
            return;

        if (TooltipService.IsTooltipVisible || TooltipService.HasActiveAnimation)
            TooltipService.Hide();

        MacDevToolsOverlay? devTools = _devToolsOverlay;
        if (devTools != null && devTools.HandlePointerWheel(this, e.Position, e.DeltaX, e.DeltaY))
        {
            e.Handled = true;
            InvalidateVisualForDevTools();
            return;
        }

        PointerRouter.RouteScroll(this, e);
    }

    private void HandleKeyDownFromPlatform(MacKeyEventArgs e)
    {
        HandleKeyDown(e);
        SyncImeCaretRect();
    }

    private void HandleKeyUpCore(MacKeyEventArgs e)
    {
        if (e == null)
            return;

        if (FocusManager.ValidateFocus(this) && IsFocusedElementInActiveInputScope(FocusManager.FocusedElement))
            FocusManager.FocusedElement?.OnKeyUp(e);
    }

    private void HandleTextInputCore(MacTextInputEventArgs e)
    {
        if (e == null)
            return;

        if (FocusManager.ValidateFocus(this) && IsFocusedElementInActiveInputScope(FocusManager.FocusedElement))
        {
            MacElement? target = FocusManager.FocusedElement;
            target?.OnTextInput(e);
            if (_devToolsOverlay != null && !string.IsNullOrEmpty(e.Text))
            {
                _devToolsOverlay.RecordEvent("TextInput", target, e.Text, e.Handled);
            }
        }
        SyncImeCaretRect();
    }

    private void HandleImeCompositionCore(MacImeCompositionEventArgs e)
    {
        if (e == null)
            return;

        if (FocusManager.ValidateFocus(this) && IsFocusedElementInActiveInputScope(FocusManager.FocusedElement))
        {
            MacElement? target = FocusManager.FocusedElement;
            target?.OnImeComposition(e);
            if (_devToolsOverlay != null)
            {
                string phase = e.IsCommitted ? "commit" : (e.IsActive ? "compose" : "end");
                _devToolsOverlay.RecordEvent(
                    "ImeComposition",
                    target,
                    string.Format(CultureInfo.InvariantCulture, "{0}: \"{1}\"", phase, e.CompositionText),
                    e.Handled);
            }
        }
        SyncImeCaretRect();
    }

    private void HandleWindowActivationCore(bool active)
    {
        IsWindowActive = active;
        if (!active)
        {
            TooltipService.OnWindowDeactivated();
            PopupLayer.DismissAllLightDismiss();
            if (!DragDropManager.IsExternalOsDrag)
                DragDropManager.CancelDrag();
            PointerRouter.CancelCapture();
            InvalidateVisual();
        }
    }

    private static string FormatPointerEventDetail(MacPointerEventArgs e)
    {
        string detail = string.Format(
            CultureInfo.InvariantCulture,
            "{0} ({1:0},{2:0})",
            e.Button,
            e.Position.X,
            e.Position.Y);

        if (e.ClickCount > 1)
            detail = string.Format(CultureInfo.InvariantCulture, "{0} x{1}", detail, e.ClickCount);

        if (e.Modifiers != MacKeyModifiers.None)
            detail = string.Format(CultureInfo.InvariantCulture, "{0} [{1}]", detail, e.Modifiers);

        return detail;
    }

    private static string FormatKeyEventDetail(MacKeyEventArgs e)
    {
        string detail = e.Modifiers != MacKeyModifiers.None
            ? string.Format(CultureInfo.InvariantCulture, "{0}+{1}", e.Modifiers, e.Key)
            : e.Key.ToString();

        if (e.IsRepeat)
            detail += " (repeat)";

        return detail;
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        HandleKeyDown(e);
    }

    private void HandleKeyDown(MacKeyEventArgs e)
    {
        if (e == null)
            return;

        MacDevToolsOverlay? devTools = _devToolsOverlay;
        if (devTools != null && devTools.HandleKeyDown(this, e))
        {
            e.Handled = true;
            InvalidateVisualForDevTools();
            return;
        }

        MacElement? initialTarget = devTools != null ? (FocusManager.FocusedElement ?? this) : null;
        try
        {
            HandleKeyDownCore(e);
        }
        finally
        {
            if (devTools != null)
            {
                devTools.RecordEvent(
                    "KeyDown",
                    FocusManager.FocusedElement ?? initialTarget ?? this,
                    FormatKeyEventDetail(e),
                    e.Handled);
            }
        }
    }

    private void HandleKeyDownCore(MacKeyEventArgs e)
    {
        TooltipService.OnKeyDown();

        if (DragDropManager.IsDragging && e.Key == MacKey.Escape)
        {
            DragDropManager.CancelDrag();
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (PopupLayer.HasOpenPopups && e.Key == MacKey.Escape)
        {
            PopupLayer.OnKeyDown(e);
            if (e.Handled)
                return;
        }

        FocusManager.ValidateFocus(this);

        MacElement? modalPopup = PopupLayer.IsVisible ? PopupLayer.ActiveModalPopupContent : null;
        MacElement? activeModalScope = modalPopup ?? _activeOverlay;
        MacElement? focused = FocusManager.FocusedElement;
        bool focusedInScope = focused != null && IsFocusedElementInActiveInputScope(focused);
        bool overlayVisitedInBubble = false;

        if (focusedInScope && focused != null)
        {
            // Build ancestor path from MacWindowRoot down to FocusedElement.
            var path = new List<MacElement>(12);
            MacElement? cursor = focused;
            while (cursor != null)
            {
                path.Add(cursor);
                if (ReferenceEquals(cursor, this))
                    break;
                cursor = cursor.Parent;
            }
            path.Reverse();

            // 1. Tunnel phase (top-down OnPreviewKeyDown from root down to focused element).
            for (int i = 0; i < path.Count && !e.Handled; i++)
            {
                MacElement node = path[i];
                if (node.IsEffectivelyEnabled)
                    node.OnPreviewKeyDown(e);
            }

            // 2. Bubble phase (bottom-up OnKeyDown from focused element up to Parent within modal scope;
            // skip MacWindowRoot itself to avoid recursion).
            if (!e.Handled)
            {
                for (int i = path.Count - 1; i >= 0 && !e.Handled; i--)
                {
                    MacElement node = path[i];
                    if (ReferenceEquals(node, this))
                        break;

                    if (node.IsEffectivelyEnabled)
                    {
                        node.OnKeyDown(e);
                        if (_activeOverlay != null && ReferenceEquals(node, _activeOverlay))
                            overlayVisitedInBubble = true;
                    }

                    if (activeModalScope != null && ReferenceEquals(node, activeModalScope))
                        break;
                }
            }

            FocusManager.ValidateFocus(this);
        }
        else
        {
            // No focused element in active scope: still tunnel preview key to root and active modal scope.
            if (IsEffectivelyEnabled)
                OnPreviewKeyDown(e);

            if (!e.Handled && activeModalScope != null && activeModalScope.IsEffectivelyEnabled)
                activeModalScope.OnPreviewKeyDown(e);

            if (!e.Handled && modalPopup != null && modalPopup.IsEffectivelyEnabled)
                modalPopup.OnKeyDown(e);
        }

        MacElement? currentModalPopup = PopupLayer.IsVisible ? PopupLayer.ActiveModalPopupContent : null;
        bool hasCommandModifier = (e.Modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Alt | MacKeyModifiers.Meta)) != 0;
        if (!e.Handled && e.Key == MacKey.Tab && !hasCommandModifier)
        {
            MacElement focusScope = currentModalPopup ?? _activeOverlay ?? (MacElement)this;
            bool shift = (e.Modifiers & MacKeyModifiers.Shift) != 0;
            if (shift)
                FocusManager.FocusPrevious(focusScope);
            else
                FocusManager.FocusNext(focusScope);
            e.Handled = true;
            return;
        }

        // Stacked modal guard: when a visible modal popup sits above _activeOverlay, do not leak
        // unhandled keys or Escape down to _activeOverlay behind it.
        if (!e.Handled && currentModalPopup == null && _activeOverlay != null && _activeOverlay.IsVisible && _activeOverlay.IsEffectivelyEnabled)
        {
            if (!overlayVisitedInBubble && !ReferenceEquals(focused, _activeOverlay))
                _activeOverlay.OnKeyDown(e);

            if (!e.Handled && e.Key == MacKey.Escape && _activeOverlay != null && _activeOverlay.IsEffectivelyEnabled)
            {
                RequestDismissActiveOverlay(fromEscape: true);
                e.Handled = true;
            }
        }

        bool hasActiveModal = _activeOverlay != null || HasModalPopupEntry();
        if (!e.Handled && !hasActiveModal)
        {
            bool textInputActive = IsTextInputFocused(FocusManager.FocusedElement);
            bool isGlobalTrigger = hasCommandModifier || (e.Key >= MacKey.F1 && e.Key <= MacKey.F12);
            if (!textInputActive || isGlobalTrigger)
            {
                Hotkeys.TryHandle(e);
            }
        }
    }

    private bool HasModalPopupEntry()
    {
        if (!PopupLayer.IsVisible || !PopupLayer.HasOpenPopups)
            return false;

        if (PopupLayer.ActiveModalPopupContent != null)
            return true;

        IReadOnlyList<MacPopupEntry> entries = PopupLayer.Entries;
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].IsModal)
                return true;
        }

        return false;
    }

    private bool IsFocusedElementInActiveInputScope(MacElement? element)
    {
        if (element == null)
            return false;

        MacElement? modalPopup = PopupLayer.IsVisible ? PopupLayer.ActiveModalPopupContent : null;
        if (modalPopup != null)
            return IsDescendantOrSelf(element, modalPopup) || IsDescendantOrSelf(element, PopupLayer);

        if (_activeOverlay == null)
            return true;

        return IsDescendantOrSelf(element, _activeOverlay) || IsDescendantOrSelf(element, PopupLayer);
    }

    private static bool IsDescendantOrSelf(MacElement? element, MacElement ancestor)
    {
        MacElement? current = element;
        while (current != null)
        {
            if (ReferenceEquals(current, ancestor))
                return true;
            current = current.Parent;
        }

        return false;
    }

    private static bool IsTextInputFocused(MacElement? element)
    {
        if (element == null)
            return false;

        if (element.IsAcceptingTextInput)
            return true;

        if (element is MacKeyRecorder recorder)
            return recorder.IsRecording;

        return element is MacTextField
            or MacTextArea
            or MacCodeEditor
            or MacEditableComboBox
            or MacAutoCompleteBox
            or MacOtpInput
            or MacTagInput
            or MacNumericUpDown;
    }

    /// <summary>
    /// Evaluates custom window chrome hit-testing (resize borders, Windows 11 Snap Layouts
    /// maximize/zoom button, draggable titlebar caption, or client surface) for a point in window DIP coordinates.
    /// </summary>
    public MacHitTestResult HitTestWindowChrome(MacPoint dipPoint) =>
        EvaluateWindowHitTest(_attachedWindow, dipPoint);

    private void SyncTrafficLightsHoverAfterClientPointer(bool wasOsZoomHovered)
    {
        if (wasOsZoomHovered &&
            !_isZoomButtonHoveredFromOs &&
            !IsDescendantOrSelf(PointerRouter.HoveredElement, TitleBar.TrafficLights) &&
            TitleBar.TrafficLights.IsHovered)
        {
            TitleBar.TrafficLights.IsHovered = false;
            TitleBar.TrafficLights.InvalidateVisual();
        }
    }

    private MacHitTestResult EvaluateWindowHitTest(IPlatformWindow? window, MacPoint point)
    {
        if (float.IsNaN(point.X) || float.IsNaN(point.Y) || float.IsInfinity(point.X) || float.IsInfinity(point.Y))
            return MacHitTestResult.Client;

        bool isFullscreen = window != null &&
            ((window as IAdvancedWindowCapability)?.IsFullscreen ?? (window.WindowState == MacWindowState.Fullscreen));
        MacWindowState windowState = window?.WindowState ?? MacWindowState.Normal;

        if (_resizable && !isFullscreen && windowState == MacWindowState.Normal && !Bounds.IsEmpty)
        {
            bool left = point.X <= Bounds.Left + ResizeBorderThickness;
            bool right = point.X >= Bounds.Right - ResizeBorderThickness;
            bool top = point.Y <= Bounds.Top + ResizeBorderThickness;
            bool bottom = point.Y >= Bounds.Bottom - ResizeBorderThickness;

            if (top && left) return MacHitTestResult.ResizeTopLeft;
            if (top && right) return MacHitTestResult.ResizeTopRight;
            if (bottom && left) return MacHitTestResult.ResizeBottomLeft;
            if (bottom && right) return MacHitTestResult.ResizeBottomRight;
            if (left) return MacHitTestResult.ResizeLeft;
            if (right) return MacHitTestResult.ResizeRight;
            if (top) return MacHitTestResult.ResizeTop;
            if (bottom) return MacHitTestResult.ResizeBottom;
        }

        bool chromeUnobstructed =
            _activeOverlay == null &&
            !PopupLayer.HasOpenPopups &&
            (_devToolsOverlay == null || !_devToolsOverlay.IsOpen) &&
            (_feedbackOverlay == null || !_feedbackOverlay.IsVisible || _feedbackOverlay.HitTest(point) == null);

        if (chromeUnobstructed)
        {
            bool allowMaximize =
                _enableSnapLayoutHitTest &&
                _resizable &&
                _canMaximize &&
                !isFullscreen &&
                windowState != MacWindowState.Minimized &&
                ((window as IAdvancedWindowCapability)?.CanMaximize ?? true);

            if (allowMaximize && IsPointInMaximizeTrafficLight(point))
            {
                return MacHitTestResult.MaximizeButton;
            }

            if (TitleBar.IsPointInDraggableCaption(point))
            {
                return MacHitTestResult.Caption;
            }
        }

        return MacHitTestResult.Client;
    }

    private bool IsPointInMaximizeTrafficLight(MacPoint dipPoint)
    {
        if (!TitleBar.IsVisible ||
            !TitleBar.IsHitTestVisible ||
            !TitleBar.ShowTrafficLights ||
            TitleBar.Bounds.IsEmpty)
        {
            return false;
        }

        MacTrafficLights lights = TitleBar.TrafficLights;
        if (!lights.IsVisible ||
            !lights.IsHitTestVisible ||
            !lights.IsEffectivelyEnabled ||
            !lights.CanMaximize ||
            lights.Bounds.IsEmpty)
        {
            return false;
        }

        MacElement? titleHit = TitleBar.HitTest(dipPoint);
        if (titleHit == null || (!ReferenceEquals(titleHit, TitleBar) && !ReferenceEquals(titleHit, lights)))
        {
            return false;
        }

        if (!lights.TryPointFromWindow(dipPoint, out MacPoint localPoint))
        {
            return false;
        }

        MacRect tlBounds = lights.Bounds;
        float diameter = MacTrafficLights.CircleDiameter;
        float spacing = MacTrafficLights.CircleSpacing;
        float y = tlBounds.Y + (tlBounds.Height - diameter) * 0.5f;
        float x = tlBounds.X + 2f * (diameter + spacing);
        MacRect zoomHitRect = new MacRect(x, y, diameter, diameter).Inflate(2f, 2f);
        return zoomHitRect.Contains(localPoint);
    }
}
