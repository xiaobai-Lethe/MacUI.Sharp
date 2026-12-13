using System.Diagnostics;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Core;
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

    private MacTheme _theme;
    private MacSidebar? _sidebar;
    private MacElement? _content;
    private MacElement? _activeOverlay;
    private bool _isWindowActive = true;
    private string _activeBackendLabel = "Software";

    private IPlatformWindow? _attachedWindow;
    private Action? _detachWindowHandlers;
    private Action? _detachOverlayDismiss;

    private readonly Stopwatch _frameWatch = new();
    private long _lastFrameTicks;
    private bool _visualInvalidated = true;
    private bool _layoutDirty = true;
    private MacSize _lastViewportSize = MacSize.Zero;
    private MacRect? _lastReportedImeRect;

    public event Action<MacTheme>? ThemeChanged;

    public MacWindowRoot(MacTheme? theme = null)
    {
        _theme = theme ?? MacTheme.Light();
        LocalTheme = _theme;

        TitleBar = new MacTitleBar();
        AddChild(TitleBar);

        PopupLayer = new MacPopupLayer();
        AddChild(PopupLayer);

        PointerRouter = new PointerRouter();
        FocusManager = new FocusManager();
        AnimationClock = new AnimationClock();
    }

    public MacTheme Theme
    {
        get => _theme;
        set
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (ReferenceEquals(_theme, value)) return;
            _theme = value;
            LocalTheme = _theme;
            InvalidateVisual();
            ThemeChanged?.Invoke(_theme);
        }
    }

    public MacTitleBar TitleBar { get; }

    public MacSidebar? Sidebar
    {
        get => _sidebar;
        set
        {
            if (ReferenceEquals(_sidebar, value)) return;
            if (_sidebar != null) RemoveChild(_sidebar);
            _sidebar = value;
            if (_sidebar != null) InsertChild(0, _sidebar);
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
            if (_content != null) RemoveChild(_content);
            _content = value;
            if (_content != null)
            {
                int insertIdx = _activeOverlay != null ? Math.Max(0, Children.Count - 1) : Children.Count;
                InsertChild(insertIdx, _content);
            }
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacElement? ActiveOverlay => _activeOverlay;

    public bool IsWindowActive
    {
        get => _isWindowActive;
        set
        {
            if (_isWindowActive == value) return;
            _isWindowActive = value;
            TitleBar.IsWindowActive = value;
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

    public PointerRouter PointerRouter { get; }
    public FocusManager FocusManager { get; }
    public AnimationClock AnimationClock { get; }
    public MacPopupLayer PopupLayer { get; }
    public IMacClipboard Clipboard { get; set; } = new InMemoryClipboard();

    /// <summary>
    /// Returns <see langword="true"/> when a visual repaint, layout pass, animation clock entry,
    /// or active element animation requires rendering another frame.
    /// </summary>
    public bool HasPendingRender =>
        _visualInvalidated ||
        _layoutDirty ||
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

        DismissOverlay();

        _activeOverlay = overlay;
        AddChild(overlay);

        if (overlay is MacAlertDialog alert)
        {
            Action onDismiss = DismissOverlay;
            alert.Dismissed += onDismiss;
            _detachOverlayDismiss = () => alert.Dismissed -= onDismiss;
        }
        else if (overlay is MacSheet sheet)
        {
            Action onDismiss = DismissOverlay;
            sheet.DismissRequested += onDismiss;
            _detachOverlayDismiss = () => sheet.DismissRequested -= onDismiss;
        }

        FocusManager.ClearFocus();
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

        _detachOverlayDismiss?.Invoke();
        _detachOverlayDismiss = null;

        MacElement removed = _activeOverlay;
        _activeOverlay = null;
        RemoveChild(removed);

        FocusManager.ClearFocus();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Binds this window root to a native desktop <see cref="IPlatformWindow"/> (Win32 or Linux X11),
    /// connecting render frames, custom chrome hit-testing, traffic lights, pointer/keyboard input, and cursor updates.
    /// </summary>
    public void AttachPlatformWindow(IPlatformWindow window)
    {
        if (window == null) throw new ArgumentNullException(nameof(window));

        _detachWindowHandlers?.Invoke();
        _detachWindowHandlers = null;

        _attachedWindow = window;
        _lastReportedImeRect = null;
        Clipboard = window.Clipboard;
        IsWindowActive = window.IsActive;
        ActiveBackendLabel = string.IsNullOrWhiteSpace(window.RendererDescription)
            ? window.ActiveBackend.ToString()
            : $"{window.ActiveBackend} ({window.RendererDescription})";

        if (!string.IsNullOrWhiteSpace(TitleBar.Title))
            window.Title = TitleBar.Title;

        _frameWatch.Restart();
        _lastFrameTicks = _frameWatch.ElapsedTicks;

        Action onClose = window.Close;
        Action onMinimize = window.Minimize;
        Action onMaximize = window.ToggleMaximize;
        Action<MacCursorType> onCursor = window.SetCursor;
        Action<string> onTitleChanged = title => window.Title = title;
        Action<MacElement?, MacElement?> onFocusChanged = (_, _) => SyncImeCaretRect();

        TitleBar.TrafficLights.CloseClicked += onClose;
        TitleBar.TrafficLights.MinimizeClicked += onMinimize;
        TitleBar.TrafficLights.MaximizeClicked += onMaximize;
        TitleBar.TitleChanged += onTitleChanged;
        PointerRouter.CursorChanged += onCursor;
        FocusManager.FocusChanged += onFocusChanged;

        window.HitTestCallback = point => EvaluateWindowHitTest(window, point);
        window.HasPendingRenderCallback = () => HasPendingRender;

        Action<IMacCanvas, MacSize, float> onRenderFrame = (canvas, size, _) =>
        {
            long now = _frameWatch.ElapsedTicks;
            double dt = (now - _lastFrameTicks) / (double)Stopwatch.Frequency;
            _lastFrameTicks = now;
            if (dt > 0.0 && dt < 0.25)
                StepAnimations(dt);

            RenderToCanvas(canvas, size);
        };

        Action<MacSize> onResized = _ =>
        {
            InvalidateMeasure();
            InvalidateVisual();
        };

        Action<MacPointerEventArgs> onMove = e => PointerRouter.RouteMove(this, e);
        Action<MacPointerEventArgs> onPress = e =>
        {
            if (PopupLayer.HasOpenPopups)
            {
                MacElement? popupHit = PopupLayer.HitTest(e.Position);
                if (popupHit == null)
                {
                    PopupLayer.OnPointerPressed(e);
                    if (e.Handled)
                        return;
                }
            }

            if (_activeOverlay != null && !_activeOverlay.Bounds.Contains(e.Position))
            {
                if (DismissOverlayOnBackdropClick && _activeOverlay is not MacAlertDialog)
                    DismissOverlay();
                e.Handled = true;
                return;
            }

            PointerRouter.RoutePress(this, e, FocusManager);
            SyncImeCaretRect();
        };
        Action<MacPointerEventArgs> onRelease = e => PointerRouter.RouteRelease(this, e);
        Action onExit = () => PointerRouter.RouteExit(this);
        Action<MacScrollEventArgs> onScroll = e => PointerRouter.RouteScroll(this, e);

        Action<MacKeyEventArgs> onKeyDown = e =>
        {
            HandleKeyDown(e);
            SyncImeCaretRect();
        };
        Action<MacKeyEventArgs> onKeyUp = e => FocusManager.FocusedElement?.OnKeyUp(e);
        Action<MacTextInputEventArgs> onTextInput = e =>
        {
            FocusManager.FocusedElement?.OnTextInput(e);
            SyncImeCaretRect();
        };
        Action<MacImeCompositionEventArgs> onImeComposition = e =>
        {
            FocusManager.FocusedElement?.OnImeComposition(e);
            SyncImeCaretRect();
        };
        Action<bool> onActivation = active => IsWindowActive = active;

        window.RenderFrame += onRenderFrame;
        window.Resized += onResized;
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
            window.RenderFrame -= onRenderFrame;
            window.Resized -= onResized;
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
        };

        window.Invalidate();
    }

    /// <summary>
    /// Advances the <see cref="AnimationClock"/> and notifies every visible element in the visual tree.
    /// Returns <see langword="true"/> if any animation ticked or visual invalidation was requested.
    /// </summary>
    public bool StepAnimations(double deltaTime)
    {
        if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return false;

        bool wasInvalidated = _visualInvalidated;
        _visualInvalidated = false;
        bool clockTicked = AnimationClock.Tick(deltaTime);

        // Snapshot tree in case an animation callback modifies children
        var snapshot = new List<MacElement>();
        foreach (MacElement element in WalkVisualTree())
        {
            if (element.IsVisible)
                snapshot.Add(element);
        }

        for (int i = 0; i < snapshot.Count; i++)
        {
            snapshot[i].OnAnimationTick(deltaTime);
        }

        bool tickInvalidated = _visualInvalidated;
        _visualInvalidated = wasInvalidated || tickInvalidated;
        return clockTicked || tickInvalidated;
    }

    /// <summary>
    /// Performs retained layout (Measure &amp; Arrange only when dirty or viewport resized) for
    /// <paramref name="viewportSize"/> and renders the complete macOS window chrome, sidebar,
    /// content, titlebar, modal overlay, and outer specular rim.
    /// </summary>
    public void RenderToCanvas(IMacCanvas canvas, MacSize viewportSize)
    {
        if (canvas == null || viewportSize.IsEmpty)
            return;

        if (_layoutDirty || !ApproximatelySize(_lastViewportSize, viewportSize))
        {
            Measure(viewportSize);
            Arrange(new MacRect(0f, 0f, viewportSize.Width, viewportSize.Height));
            _lastViewportSize = viewportSize;
            _layoutDirty = false;
        }

        bool transparentCorners = _attachedWindow == null || _attachedWindow.SupportsPerPixelTransparency;
        canvas.Clear(transparentCorners ? MacColor.Transparent : _theme.WindowBackground);
        Render(canvas);

        _layoutDirty = false;
        _visualInvalidated = false;
        SyncImeCaretRect();
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        MacTheme theme = _theme;
        MacRect windowRect = Bounds;
        bool maximized = _attachedWindow?.WindowState == MacWindowState.Maximized ||
                         _attachedWindow?.WindowState == MacWindowState.Fullscreen;
        bool transparentCorners = _attachedWindow == null || _attachedWindow.SupportsPerPixelTransparency;
        float radius = (maximized || !transparentCorners) ? 0f : theme.WindowCornerRadius;
        MacCornerRadius windowCorner = new(radius);

        canvas.Save();

        if (radius > 0.5f)
            canvas.ClipRoundRect(windowRect, windowCorner, squircle: true);

        // 1. Window base surface
        canvas.DrawRect(windowRect, new MacSolidBrush(theme.WindowBackground));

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

        // 4. Unified macOS TitleBar across top
        if (TitleBar.IsVisible)
        {
            TitleBar.Render(canvas);
        }

        // 5. Modal overlay scrim + dialog/sheet
        if (_activeOverlay != null && _activeOverlay.IsVisible)
        {
            MacColor scrim = theme.IsDark
                ? MacColor.FromRgba(0, 0, 0, 0.44)
                : MacColor.FromRgba(0, 0, 0, 0.22);
            canvas.DrawRect(windowRect, new MacSolidBrush(scrim));
            _activeOverlay.Render(canvas);
        }

        // 5b. Floating popup layer (menus, popovers, dropdowns, tooltips, toasts)
        if (PopupLayer.HasOpenPopups && PopupLayer.IsVisible)
        {
            PopupLayer.Render(canvas);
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

        canvas.Restore();
    }

    public override void InvalidateVisual()
    {
        _visualInvalidated = true;
        _attachedWindow?.Invalidate();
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

    public override MacElement? HitTest(MacPoint point)
    {
        if (!IsVisible || Bounds.IsEmpty || !Bounds.Contains(point))
            return null;

        if (PopupLayer.HasOpenPopups && PopupLayer.IsVisible)
        {
            MacElement? popupHit = PopupLayer.HitTest(point);
            if (popupHit != null)
                return popupHit;
        }

        // Modal isolation: when an overlay is open, underlying controls are shielded from pointer input
        if (_activeOverlay != null && _activeOverlay.IsVisible)
        {
            return _activeOverlay.HitTest(point) ?? this;
        }

        if (TitleBar.IsVisible)
        {
            MacElement? titleHit = TitleBar.HitTest(point);
            if (titleHit != null)
                return titleHit;
        }

        if (_content != null && _content.IsVisible)
        {
            MacElement? contentHit = _content.HitTest(point);
            if (contentHit != null)
                return contentHit;
        }

        if (_sidebar != null && _sidebar.IsVisible)
        {
            MacElement? sideHit = _sidebar.HitTest(point);
            if (sideHit != null)
                return sideHit;
        }

        return this;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 1120f : availableSize.Width;
        float h = float.IsInfinity(availableSize.Height) ? 740f : availableSize.Height;

        float titleH = TitleBar.IsVisible ? TitleBar.Measure(new MacSize(w, MacTitleBar.DefaultHeight)).Height : 0f;
        float bodyH = Math.Max(0f, h - titleH);

        float sideW = 0f;
        if (_sidebar != null && _sidebar.IsVisible)
        {
            sideW = _sidebar.Measure(new MacSize(Math.Min(320f, w * 0.4f), bodyH)).Width;
            TitleBar.SidebarInset = sideW;
        }
        else
        {
            TitleBar.SidebarInset = 0f;
        }

        if (_content != null && _content.IsVisible)
        {
            float contentW = Math.Max(0f, w - sideW - (sideW > 0f ? 1f : 0f));
            _content.Measure(new MacSize(contentW, bodyH));
        }

        if (_activeOverlay != null && _activeOverlay.IsVisible)
        {
            _activeOverlay.Measure(new MacSize(Math.Max(0f, w - 48f), Math.Max(0f, h - 48f)));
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

        if (_activeOverlay != null && _activeOverlay.IsVisible)
        {
            MacSize ovSize = _activeOverlay.DesiredSize;
            float ovW = Math.Min(bounds.Width - 32f, ovSize.Width);
            float ovH = Math.Min(bounds.Height - 32f, ovSize.Height);
            float ovX = bounds.X + (bounds.Width - ovW) * 0.5f;

            // Sheets attach cleanly right under the titlebar; alerts & generic overlays center vertically
            float ovY = _activeOverlay is MacSheet
                ? bounds.Y + titleH + 10f
                : bounds.Y + (bounds.Height - ovH) * 0.5f;

            _activeOverlay.Arrange(new MacRect(ovX, ovY, Math.Max(0f, ovW), Math.Max(0f, ovH)));
        }

        PopupLayer.Arrange(bounds);
    }

    private void HandleKeyDown(MacKeyEventArgs e)
    {
        if (PopupLayer.HasOpenPopups && e.Key == MacKey.Escape)
        {
            PopupLayer.OnKeyDown(e);
            if (e.Handled)
                return;
        }
        if (e.Key == MacKey.Tab)
        {
            MacElement focusScope = _activeOverlay ?? (MacElement)this;
            bool shift = (e.Modifiers & MacKeyModifiers.Shift) != 0;
            if (shift)
                FocusManager.FocusPrevious(focusScope);
            else
                FocusManager.FocusNext(focusScope);
            e.Handled = true;
            return;
        }

        FocusManager.FocusedElement?.OnKeyDown(e);

        if (FocusManager.FocusedElement != null && !FocusManager.FocusedElement.IsFocused)
        {
            FocusManager.ClearFocus();
        }

        if (!e.Handled && _activeOverlay != null)
        {
            _activeOverlay.OnKeyDown(e);
            if (!e.Handled && e.Key == MacKey.Escape)
            {
                DismissOverlay();
                e.Handled = true;
            }
        }
    }

    private MacHitTestResult EvaluateWindowHitTest(IPlatformWindow window, MacPoint point)
    {
        if (window.WindowState == MacWindowState.Normal && !Bounds.IsEmpty)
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

        if (_activeOverlay == null && TitleBar.IsPointInDraggableCaption(point))
            return MacHitTestResult.Caption;

        return MacHitTestResult.Client;
    }
}
