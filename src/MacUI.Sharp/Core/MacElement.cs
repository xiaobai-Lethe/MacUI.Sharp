using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Input;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Core;

/// <summary>
/// Base class for all visual elements and controls in the MacUI.Sharp retained visual tree.
/// Handles layout measurement/arrangement, rendering, hit-testing, theme inheritance, and input routing hooks.
/// </summary>
public abstract class MacElement
{
    private const float RenderCullSafetyMargin = 36f;

    private readonly struct RoutedEventHandlerEntry
    {
        public RoutedEventHandlerEntry(
            Delegate originalHandler,
            Action<object, MacRoutedEventArgs> invoker,
            bool handledEventsToo)
        {
            OriginalHandler = originalHandler;
            Invoker = invoker;
            HandledEventsToo = handledEventsToo;
        }

        public Delegate OriginalHandler { get; }
        public Action<object, MacRoutedEventArgs> Invoker { get; }
        public bool HandledEventsToo { get; }
    }

    private readonly List<MacElement> _children = new();
    private float _opacity = 1f;
    private int _opacityLayerThreadId;
    private bool _isVisible = true;
    private bool _isEnabled = true;
    private MacTheme? _localTheme;
    private MacStyleSheet? _styleSheet;
    private List<string>? _classes;
    private List<MacInputBinding>? _inputBindings;
    private Dictionary<MacRoutedEvent, List<RoutedEventHandlerEntry>>? _routedEventHandlers;

    private MacThickness _margin = MacThickness.Zero;
    private MacThickness _padding = MacThickness.Zero;
    private float? _width;
    private float? _height;
    private float _minWidth;
    private float _minHeight;
    private float _maxWidth = float.PositiveInfinity;
    private float _maxHeight = float.PositiveInfinity;

    private bool _hasMeasured;
    private bool _hasArranged;
    private MacSize _lastMeasureAvailable;
    private MacRect _lastArrangeRect;

    private MacLayoutHorizontalAlignment _horizontalAlignment =
        MacLayoutHorizontalAlignment.Stretch;
    private MacLayoutVerticalAlignment _verticalAlignment =
        MacLayoutVerticalAlignment.Stretch;
    private int _zIndex;
    private MacTransform2D _renderTransform = MacTransform2D.Identity;
    private MacPoint _renderTransformOrigin = new(0.5f, 0.5f);

    /// <summary>
    /// Raised after this element is attached to a live visual tree rooted at a <c>MacWindowRoot</c>.
    /// </summary>
    public event Action? AttachedToVisualTree;

    /// <summary>
    /// Raised after this element is detached from a live visual tree.
    /// </summary>
    public event Action? DetachedFromVisualTree;

    /// <summary>
    /// Optional identifier for debugging, lookup, and UI automation.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Optional arbitrary user-defined payload associated with this element.
    /// </summary>
    public object? Tag { get; set; }

    /// <summary>
    /// Indicates whether this element is currently attached to a live visual tree rooted at a <c>MacWindowRoot</c>.
    /// </summary>
    public bool IsAttachedToVisualTree { get; private set; }

    /// <summary>
    /// Parent element in the visual tree, or null for the root element.
    /// </summary>
    public MacElement? Parent { get; private set; }

    /// <summary>
    /// Ordered child elements (rendered back-to-front, hit-tested front-to-back).
    /// </summary>
    public IReadOnlyList<MacElement> Children => _children;

    /// <summary>
    /// Final arranged rectangle in window DIP coordinates.
    /// </summary>
    public MacRect Bounds { get; protected set; } = MacRect.Empty;

    /// <summary>
    /// Size requested during the most recent Measure pass (including Margin).
    /// </summary>
    public MacSize DesiredSize { get; protected set; } = MacSize.Zero;

    /// <summary>
    /// Indicates whether this element requires a fresh <see cref="Measure"/> pass.
    /// </summary>
    public bool IsMeasureDirty { get; private set; } = true;

    /// <summary>
    /// Indicates whether this element requires a fresh <see cref="Arrange"/> pass.
    /// </summary>
    public bool IsArrangeDirty { get; private set; } = true;

    public MacThickness Margin
    {
        get => _margin;
        set
        {
            if (_margin == value)
                return;
            _margin = value;
            InvalidateMeasure();
        }
    }

    public MacThickness Padding
    {
        get => _padding;
        set
        {
            if (_padding == value)
                return;
            _padding = value;
            InvalidateMeasure();
        }
    }

    public float? Width
    {
        get => _width;
        set
        {
            if (ApproximatelyNullableFloat(_width, value))
                return;
            _width = value;
            InvalidateMeasure();
        }
    }

    public float? Height
    {
        get => _height;
        set
        {
            if (ApproximatelyNullableFloat(_height, value))
                return;
            _height = value;
            InvalidateMeasure();
        }
    }

    public float MinWidth
    {
        get => _minWidth;
        set
        {
            if (ApproximatelyFloat(_minWidth, value))
                return;
            _minWidth = value;
            InvalidateMeasure();
        }
    }

    public float MinHeight
    {
        get => _minHeight;
        set
        {
            if (ApproximatelyFloat(_minHeight, value))
                return;
            _minHeight = value;
            InvalidateMeasure();
        }
    }

    public float MaxWidth
    {
        get => _maxWidth;
        set
        {
            if (ApproximatelyFloat(_maxWidth, value))
                return;
            _maxWidth = value;
            InvalidateMeasure();
        }
    }

    public float MaxHeight
    {
        get => _maxHeight;
        set
        {
            if (ApproximatelyFloat(_maxHeight, value))
                return;
            _maxHeight = value;
            InvalidateMeasure();
        }
    }

    public MacLayoutHorizontalAlignment HorizontalAlignment
    {
        get => _horizontalAlignment;
        set
        {
            if (_horizontalAlignment == value)
                return;
            _horizontalAlignment = value;
            InvalidateMeasure();
        }
    }

    public MacLayoutVerticalAlignment VerticalAlignment
    {
        get => _verticalAlignment;
        set
        {
            if (_verticalAlignment == value)
                return;
            _verticalAlignment = value;
            InvalidateMeasure();
        }
    }

    /// <summary>
    /// Controls sibling rendering and hit-testing order within the parent element.
    /// Elements with higher <see cref="ZIndex"/> values render on top and receive hit-tests first;
    /// ties preserve visual tree insertion order.
    /// </summary>
    public int ZIndex
    {
        get => _zIndex;
        set
        {
            if (_zIndex == value)
                return;
            _zIndex = value;
            Parent?.InvalidateVisual();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// 2D affine render transform applied around <see cref="RenderTransformOrigin"/> during painting
    /// and inverted automatically during pointer hit-testing.
    /// </summary>
    public MacTransform2D RenderTransform
    {
        get => _renderTransform;
        set
        {
            if (_renderTransform == value)
                return;
            _renderTransform = value;
            if (Parent != null)
                Parent.InvalidateVisual(null);
            else
                InvalidateVisual(null);
        }
    }

    /// <summary>
    /// Normalized pivot point in <c>[0..1]</c> relative to <see cref="Bounds"/> around which
    /// <see cref="RenderTransform"/> scales and rotates (defaults to center <c>(0.5, 0.5)</c>).
    /// </summary>
    public MacPoint RenderTransformOrigin
    {
        get => _renderTransformOrigin;
        set
        {
            if (_renderTransformOrigin == value)
                return;
            _renderTransformOrigin = value;
            if (!_renderTransform.IsIdentity)
            {
                if (Parent != null)
                    Parent.InvalidateVisual(null);
                else
                    InvalidateVisual(null);
            }
        }
    }

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value)
                return;
            bool ancestorsVisible = Parent == null || Parent.IsEffectivelyVisible;
            _isVisible = value;
            if (!_isVisible)
                ClearInputStateForSubtree();
            OnVisibilityChanged(_isVisible);
            if (ancestorsVisible)
                NotifyEffectiveVisibilityChanged(_isVisible);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> only when this element and every ancestor in its parent chain
    /// have <see cref="IsVisible"/> set to <see langword="true"/>.
    /// </summary>
    public bool IsEffectivelyVisible
    {
        get
        {
            MacElement? current = this;
            while (current != null)
            {
                if (!current._isVisible)
                    return false;
                current = current.Parent;
            }

            return true;
        }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value)
                return;
            _isEnabled = value;
            if (!_isEnabled)
            {
                ClearInputStateForSubtree();
            }
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> only when this element and every ancestor in its parent chain
    /// are both visible (<see cref="IsVisible"/>) and enabled (<see cref="IsEnabled"/>).
    /// </summary>
    public bool IsEffectivelyEnabled
    {
        get
        {
            MacElement? current = this;
            while (current != null)
            {
                if (!current._isVisible || !current._isEnabled)
                    return false;
                current = current.Parent;
            }

            return true;
        }
    }

    public bool IsHitTestVisible { get; set; } = true;
    public bool IsFocusable { get; set; }

    /// <summary>
    /// Keyboard Tab navigation order (default <c>0</c>). Lower values are visited first;
    /// ties preserve depth-first visual tree order.
    /// </summary>
    public int TabIndex { get; set; }

    /// <summary>
    /// Controls whether this element participates in Tab / Shift+Tab keyboard focus traversal
    /// (defaults to <see langword="true"/>).
    /// </summary>
    public bool IsTabStop { get; set; } = true;

    /// <summary>
    /// Enables this element to act as a drop target for in-app and OS drag-and-drop operations.
    /// </summary>
    public bool AllowDrop { get; set; }

    /// <summary>
    /// Controls whether Apple's soft outer keyboard focus ring halo is rendered when this element has focus.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool ShowFocusRing { get; set; } = true;

    /// <summary>
    /// Default corner radius (in DIP) used by <see cref="DrawFocusRing"/> when rendering the keyboard focus halo.
    /// Defaults to <c>7</c>.
    /// </summary>
    public float FocusRingCornerRadius { get; set; } = 7f;

    /// <summary>
    /// Optional explicit screen-reader accessible name overriding the control's inferred text/label.
    /// </summary>
    public string? AccessibilityName { get; set; }

    /// <summary>
    /// Optional screen-reader help description exposed to OS accessibility frameworks.
    /// </summary>
    public string? AccessibilityHelpText { get; set; }

    /// <summary>
    /// Optional stable automation identifier exposed to OS accessibility frameworks and UI test harnesses.
    /// </summary>
    public string? AutomationId { get; set; }

    /// <summary>
    /// Optional live-region politeness hint (for example <c>"polite"</c> or <c>"assertive"</c>) indicating
    /// how screen readers should announce dynamic status or content updates on this element.
    /// </summary>
    public string? AccessibilityLiveRegion { get; set; }

    /// <summary>
    /// Optional tooltip text displayed automatically by <see cref="MacTooltipService"/> when the pointer hovers over this element.
    /// </summary>
    public string? Tooltip { get; set; }

    /// <summary>
    /// Optional keyboard shortcut hint (for example <c>"⌘S"</c> or <c>"Ctrl+S"</c>) shown alongside <see cref="Tooltip"/>.
    /// </summary>
    public string? TooltipShortcut { get; set; }

    /// <summary>
    /// Preferred placement of the hover tooltip bubble relative to this element
    /// (defaults to <see cref="MacTooltipPlacement.Auto"/>).
    /// </summary>
    public MacTooltipPlacement TooltipPlacement { get; set; } = MacTooltipPlacement.Auto;

    public bool IsHovered { get; internal set; }
    public bool IsPressed { get; internal set; }
    public bool IsFocused { get; internal set; }

    /// <summary>
    /// Indicates whether keyboard focus visuals (<c>:focus-visible</c>) should currently be shown on this element.
    /// </summary>
    public bool IsFocusVisible { get; internal set; }

    public float Opacity
    {
        get => _opacity;
        set
        {
            float clamped = MathHelper.Clamp(value, 0f, 1f);
            if (MathHelper.Approximately(_opacity, clamped))
                return;
            _opacity = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets a value indicating whether this element currently owns an active group-opacity
    /// <see cref="IMacCanvas.SaveLayer"/> pass on the calling thread.
    /// </summary>
    internal bool IsInOpacityLayer
    {
        get
        {
            int layerThreadId = Volatile.Read(ref _opacityLayerThreadId);
            return layerThreadId != 0 && layerThreadId == Environment.CurrentManagedThreadId;
        }
    }

    /// <summary>
    /// Effective opacity including ancestor opacities and disabled dimming (applied once when self or any ancestor is disabled).
    /// While rendering inside a composite element's group <see cref="IMacCanvas.SaveLayer"/> pass on the current thread,
    /// that element's own <see cref="Opacity"/> is already applied by the compositing layer and is excluded
    /// so group opacity is never double-multiplied on the container or its descendants.
    /// </summary>
    public float EffectiveOpacity
    {
        get
        {
            float opacity = 1f;
            bool anyDisabled = false;
            int currentThreadId = 0;

            MacElement? current = this;
            while (current != null)
            {
                bool inOpacityLayer = false;
                int layerThreadId = Volatile.Read(ref current._opacityLayerThreadId);
                if (layerThreadId != 0)
                {
                    if (currentThreadId == 0)
                        currentThreadId = Environment.CurrentManagedThreadId;
                    inOpacityLayer = layerThreadId == currentThreadId;
                }

                if (!inOpacityLayer)
                    opacity *= current._opacity;
                if (!current._isEnabled)
                    anyDisabled = true;
                current = current.Parent;
            }

            if (anyDisabled)
                opacity *= 0.45f;

            return MathHelper.Clamp(opacity, 0f, 1f);
        }
    }

    public bool ClipToBounds { get; set; }
    public MacCursorType Cursor { get; set; } = MacCursorType.Arrow;

    /// <summary>
    /// Optional theme override scoped to this element and its subtree.
    /// </summary>
    public MacTheme? LocalTheme
    {
        get => _localTheme;
        set
        {
            if (ReferenceEquals(_localTheme, value))
                return;
            _localTheme = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Resolves the active theme by walking up the parent chain, defaulting to <see cref="MacTheme.Light"/>.
    /// </summary>
    public MacTheme EffectiveTheme
    {
        get
        {
            MacElement? current = this;
            while (current != null)
            {
                if (current._localTheme != null)
                    return current._localTheme;
                current = current.Parent;
            }

            return MacTheme.Light();
        }
    }

    /// <summary>
    /// Gets the ordered list of style classes currently attached to this element.
    /// </summary>
    public IReadOnlyList<string> Classes => _classes != null ? _classes : Array.Empty<string>();

    /// <summary>
    /// Optional scoped <see cref="MacStyleSheet"/> applied automatically to this element and its subtree.
    /// Assigning a non-null stylesheet immediately applies matching rules across this subtree.
    /// </summary>
    public MacStyleSheet? StyleSheet
    {
        get => _styleSheet;
        set
        {
            if (ReferenceEquals(_styleSheet, value))
                return;
            _styleSheet = value;
            if (_styleSheet != null)
                _styleSheet.ApplyToSubtree(this);
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets a value indicating whether this element has one or more registered <see cref="MacInputBinding"/> entries
    /// without forcing allocation of <see cref="InputBindings"/>.
    /// </summary>
    public bool HasInputBindings => _inputBindings != null && _inputBindings.Count > 0;

    /// <summary>
    /// Gets the lazily allocated list of element-scoped <see cref="MacInputBinding"/> entries.
    /// </summary>
    public IList<MacInputBinding> InputBindings => _inputBindings ??= new List<MacInputBinding>();

    /// <summary>
    /// Attaches <paramref name="className"/> to this element using case-insensitive ordinal matching
    /// (no-op if null/whitespace or already present), re-applying any scoped ancestor <see cref="StyleSheet"/> on change.
    /// </summary>
    public MacElement AddClass(string className)
    {
        if (string.IsNullOrWhiteSpace(className))
            return this;

        string normalized = className.Trim();
        if (HasClassCore(normalized))
            return this;

        _classes ??= new List<string>(2);
        _classes.Add(normalized);
        ApplyAncestorStyleSheets();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Removes <paramref name="className"/> from this element using case-insensitive ordinal matching,
    /// re-applying any scoped ancestor <see cref="StyleSheet"/> on change.
    /// </summary>
    public bool RemoveClass(string className)
    {
        if (string.IsNullOrWhiteSpace(className) || _classes == null || _classes.Count == 0)
            return false;

        string normalized = className.Trim();
        for (int i = 0; i < _classes.Count; i++)
        {
            if (string.Equals(_classes[i], normalized, StringComparison.OrdinalIgnoreCase))
            {
                _classes.RemoveAt(i);
                ApplyAncestorStyleSheets();
                InvalidateVisual();
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Adds <paramref name="className"/> when <paramref name="enabled"/> is <see langword="true"/>,
    /// or removes it when <paramref name="enabled"/> is <see langword="false"/>.
    /// </summary>
    public void ToggleClass(string className, bool enabled)
    {
        if (enabled)
            AddClass(className);
        else
            RemoveClass(className);
    }

    /// <summary>
    /// Returns <see langword="true"/> if this element currently carries <paramref name="className"/>
    /// (case-insensitive ordinal matching).
    /// </summary>
    public bool HasClass(string className)
    {
        if (string.IsNullOrWhiteSpace(className) || _classes == null || _classes.Count == 0)
            return false;

        return HasClassCore(className.Trim());
    }

    private bool HasClassCore(string normalizedClassName)
    {
        if (_classes == null)
            return false;

        for (int i = 0; i < _classes.Count; i++)
        {
            if (string.Equals(_classes[i], normalizedClassName, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void ApplyAncestorStyleSheets()
    {
        List<MacStyleSheet>? sheets = null;
        for (MacElement? current = this; current != null; current = current.Parent)
        {
            if (current._styleSheet != null)
            {
                sheets ??= new List<MacStyleSheet>(2);
                sheets.Add(current._styleSheet);
            }
        }

        if (sheets == null)
            return;

        for (int i = sheets.Count - 1; i >= 0; i--)
        {
            sheets[i].ApplyTo(this);
        }
    }

    private void ApplyOuterStyleSheetsToSubtree(MacElement subtreeRoot)
    {
        bool hasOuterSheet = false;
        for (MacElement? current = this; current != null; current = current.Parent)
        {
            if (current._styleSheet != null)
            {
                hasOuterSheet = true;
                break;
            }
        }

        if (!hasOuterSheet)
            return;

        foreach (MacElement node in subtreeRoot.WalkVisualTree())
        {
            node.ApplyAncestorStyleSheets();
        }
    }

    /// <summary>
    /// Registers a strongly typed routed event handler for <paramref name="routedEvent"/> on this element.
    /// </summary>
    public void AddHandler<TArgs>(
        MacRoutedEvent<TArgs> routedEvent,
        Action<object, TArgs> handler,
        bool handledEventsToo = false)
        where TArgs : MacRoutedEventArgs
    {
        if (routedEvent == null)
            throw new ArgumentNullException(nameof(routedEvent));
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        _routedEventHandlers ??= new Dictionary<MacRoutedEvent, List<RoutedEventHandlerEntry>>();
        if (!_routedEventHandlers.TryGetValue(routedEvent, out List<RoutedEventHandlerEntry>? handlers) ||
            handlers == null)
        {
            handlers = new List<RoutedEventHandlerEntry>(2);
            _routedEventHandlers[routedEvent] = handlers;
        }

        handlers.Add(new RoutedEventHandlerEntry(
            handler,
            (sender, e) =>
            {
                if (e is TArgs typedArgs)
                    handler(sender, typedArgs);
            },
            handledEventsToo));
    }

    /// <summary>
    /// Unregisters the most recently registered matching handler for <paramref name="routedEvent"/> on this element.
    /// </summary>
    public bool RemoveHandler<TArgs>(
        MacRoutedEvent<TArgs> routedEvent,
        Action<object, TArgs> handler)
        where TArgs : MacRoutedEventArgs
    {
        if (routedEvent == null)
            throw new ArgumentNullException(nameof(routedEvent));
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        if (_routedEventHandlers == null ||
            !_routedEventHandlers.TryGetValue(routedEvent, out List<RoutedEventHandlerEntry>? handlers) ||
            handlers == null)
        {
            return false;
        }

        for (int i = handlers.Count - 1; i >= 0; i--)
        {
            if (object.Equals(handlers[i].OriginalHandler, handler))
            {
                handlers.RemoveAt(i);
                if (handlers.Count == 0)
                    _routedEventHandlers.Remove(routedEvent);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Dispatches a routed event through the visual tree according to <see cref="MacRoutedEvent.RoutingStrategy"/>
    /// (<see cref="MacRoutingStrategy.Tunnel"/>, <see cref="MacRoutingStrategy.Direct"/>, or <see cref="MacRoutingStrategy.Bubble"/>).
    /// </summary>
    public void RaiseEvent(MacRoutedEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));

        MacRoutedEvent? routedEvent = args.RoutedEvent;
        if (routedEvent == null)
            throw new InvalidOperationException("Cannot raise a routed event when args.RoutedEvent is null.");

        args.OriginalSource ??= this;
        args.Source = this;
        args.Route = routedEvent.RoutingStrategy;

        if (routedEvent.RoutingStrategy == MacRoutingStrategy.Direct)
        {
            InvokeRoutedEventHandlers(routedEvent, args);
            return;
        }

        var route = new List<MacElement>(8);
        for (MacElement? current = this; current != null; current = current.Parent)
        {
            route.Add(current);
        }

        if (routedEvent.RoutingStrategy == MacRoutingStrategy.Tunnel)
        {
            for (int i = route.Count - 1; i >= 0; i--)
            {
                route[i].InvokeRoutedEventHandlers(routedEvent, args);
            }
        }
        else
        {
            for (int i = 0; i < route.Count; i++)
            {
                route[i].InvokeRoutedEventHandlers(routedEvent, args);
            }
        }
    }

    private void InvokeRoutedEventHandlers(MacRoutedEvent routedEvent, MacRoutedEventArgs args)
    {
        if (_routedEventHandlers == null ||
            !_routedEventHandlers.TryGetValue(routedEvent, out List<RoutedEventHandlerEntry>? handlers) ||
            handlers == null ||
            handlers.Count == 0)
        {
            return;
        }

        RoutedEventHandlerEntry[] snapshot = handlers.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
        {
            RoutedEventHandlerEntry entry = snapshot[i];
            if (args.Handled && !entry.HandledEventsToo)
                continue;

            entry.Invoker(this, args);
        }
    }

    /// <summary>
    /// Adds a child element to the visual tree.
    /// </summary>
    public void AddChild(MacElement child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));
        for (MacElement? p = this; p != null; p = p.Parent)
        {
            if (ReferenceEquals(p, child))
                throw new InvalidOperationException("Cannot add an ancestor or self as a child element (visual tree cycle detected).");
        }

        child.Parent?.RemoveChild(child);
        child.Parent = this;
        child.IsMeasureDirty = true;
        child.IsArrangeDirty = true;
        _children.Add(child);
        if (IsAttachedToVisualTree)
            child.SetVisualTreeAttached(true);
        else
            ApplyOuterStyleSheetsToSubtree(child);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Inserts a child element at the specified index in the visual tree.
    /// </summary>
    public void InsertChild(int index, MacElement child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));
        for (MacElement? p = this; p != null; p = p.Parent)
        {
            if (ReferenceEquals(p, child))
                throw new InvalidOperationException("Cannot add an ancestor or self as a child element (visual tree cycle detected).");
        }

        child.Parent?.RemoveChild(child);
        child.Parent = this;
        child.IsMeasureDirty = true;
        child.IsArrangeDirty = true;
        int clampedIndex = MathHelper.Clamp(index, 0, _children.Count);
        _children.Insert(clampedIndex, child);
        if (IsAttachedToVisualTree)
            child.SetVisualTreeAttached(true);
        else
            ApplyOuterStyleSheetsToSubtree(child);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Removes a child element from the visual tree.
    /// </summary>
    public bool RemoveChild(MacElement child)
    {
        if (child == null)
            return false;

        if (!_children.Remove(child))
            return false;

        bool wasAttached = child.IsAttachedToVisualTree;
        try
        {
            if (wasAttached)
                child.SetVisualTreeAttached(false);
        }
        finally
        {
            if (ReferenceEquals(child.Parent, this))
                child.Parent = null;
        }

        OnChildRemoved(child);
        InvalidateMeasure();
        InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Removes all child elements from the visual tree.
    /// </summary>
    public void ClearChildren()
    {
        if (_children.Count == 0)
            return;

        MacElement[] snapshot = _children.ToArray();
        _children.Clear();

        for (int i = 0; i < snapshot.Length; i++)
        {
            MacElement child = snapshot[i];
            bool wasAttached = child.IsAttachedToVisualTree;
            try
            {
                if (wasAttached)
                    child.SetVisualTreeAttached(false);
            }
            finally
            {
                if (ReferenceEquals(child.Parent, this))
                    child.Parent = null;
            }
        }

        OnChildrenCleared();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Recursively marks this element and its descendants as attached to or detached from a live visual tree.
    /// </summary>
    internal void SetVisualTreeAttached(bool attached)
    {
        if (IsAttachedToVisualTree == attached)
            return;

        if (attached)
        {
            IsAttachedToVisualTree = true;
            OnAttachedToVisualTree();
            AttachedToVisualTree?.Invoke();

            if (_children.Count > 0)
            {
                MacElement[] snapshot = _children.ToArray();
                for (int i = 0; i < snapshot.Length; i++)
                {
                    if (ReferenceEquals(snapshot[i].Parent, this))
                        snapshot[i].SetVisualTreeAttached(true);
                }
            }
        }
        else
        {
            IsAttachedToVisualTree = false;

            if (_children.Count > 0)
            {
                MacElement[] snapshot = _children.ToArray();
                for (int i = 0; i < snapshot.Length; i++)
                {
                    if (ReferenceEquals(snapshot[i].Parent, this))
                        snapshot[i].SetVisualTreeAttached(false);
                }
            }

            OnDetachedFromVisualTree();
            MacWindowRoot.FindFor(this)?.TooltipService.OnElementDetached(this);
            DetachedFromVisualTree?.Invoke();
        }
    }

    /// <summary>
    /// Called immediately after this element becomes attached to a live visual tree rooted at a <c>MacWindowRoot</c>.
    /// Walks ancestor <see cref="StyleSheet"/> definitions and applies matching styles to this element.
    /// </summary>
    protected virtual void OnAttachedToVisualTree()
    {
        ApplyAncestorStyleSheets();
    }

    /// <summary>
    /// Called immediately after this element is detached from a live visual tree.
    /// </summary>
    protected virtual void OnDetachedFromVisualTree()
    {
        MacWindowRoot.FindFor(this)?.TooltipService.OnElementDetached(this);
    }

    /// <summary>
    /// Called whenever this element's effective visibility (<see cref="IsEffectivelyVisible"/>) changes
    /// due to toggling <see cref="IsVisible"/> on either this element or any ancestor.
    /// </summary>
    protected virtual void OnEffectiveVisibilityChanged(bool isEffectivelyVisible)
    {
    }

    private void NotifyEffectiveVisibilityChanged(bool isEffectivelyVisible)
    {
        OnEffectiveVisibilityChanged(isEffectivelyVisible);
        if (_children.Count == 0)
            return;

        for (int i = 0; i < _children.Count; i++)
        {
            MacElement child = _children[i];
            if (child._isVisible)
                child.NotifyEffectiveVisibilityChanged(isEffectivelyVisible);
        }
    }

    private void ClearInputStateForSubtree()
    {
        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root != null)
        {
            if (!_isVisible)
                root.TooltipService.OnElementDetached(this);

            FocusManager? focusManager = root.FocusManager;
            if (focusManager != null &&
                focusManager.FocusedElement != null &&
                IsDescendantOrSelf(focusManager.FocusedElement, this))
            {
                focusManager.ClearFocus();
            }

            PointerRouter? pointerRouter = root.PointerRouter;
            if (pointerRouter != null &&
                pointerRouter.CapturedElement != null &&
                IsDescendantOrSelf(pointerRouter.CapturedElement, this))
            {
                pointerRouter.CancelCapture();
            }
        }

        ClearSubtreeInputFlags(this);
    }

    private static void ClearSubtreeInputFlags(MacElement node)
    {
        node.IsHovered = false;
        node.IsPressed = false;
        node.IsFocusVisible = false;

        List<MacElement> children = node._children;
        for (int i = 0; i < children.Count; i++)
        {
            ClearSubtreeInputFlags(children[i]);
        }
    }

    private static bool IsDescendantOrSelf(MacElement element, MacElement ancestor)
    {
        MacElement? cursor = element;
        while (cursor != null)
        {
            if (ReferenceEquals(cursor, ancestor))
                return true;
            cursor = cursor.Parent;
        }

        return false;
    }

    /// <summary>
    /// Called after a child element is removed from this element.
    /// </summary>
    protected virtual void OnChildRemoved(MacElement child)
    {
    }

    /// <summary>
    /// Called after all child elements are cleared from this element.
    /// </summary>
    protected virtual void OnChildrenCleared()
    {
    }

    /// <summary>
    /// Computes the desired size of this element given the available space.
    /// Uses retained layout caching when clean and the available constraint is unchanged.
    /// </summary>
    public MacSize Measure(MacSize availableSize)
    {
        if (!IsVisible)
        {
            DesiredSize = MacSize.Zero;
            IsMeasureDirty = false;
            _hasMeasured = true;
            _lastMeasureAvailable = availableSize;
            return DesiredSize;
        }

        if (!IsMeasureDirty && _hasMeasured && ApproximatelySize(_lastMeasureAvailable, availableSize))
            return DesiredSize;

        MacSize innerAvailable = availableSize.Deflate(Margin);

        float availW = Width.HasValue ? Width.Value : innerAvailable.Width;
        float availH = Height.HasValue ? Height.Value : innerAvailable.Height;

        if (!float.IsInfinity(availW))
            availW = MathHelper.Clamp(availW, MinWidth, MaxWidth);
        else if (!float.IsInfinity(MaxWidth))
            availW = MaxWidth;

        if (!float.IsInfinity(availH))
            availH = MathHelper.Clamp(availH, MinHeight, MaxHeight);
        else if (!float.IsInfinity(MaxHeight))
            availH = MaxHeight;

        MacSize contentDesired = MeasureOverride(new MacSize(Math.Max(0f, availW), Math.Max(0f, availH)));

        float desiredW = Width.HasValue ? Width.Value : contentDesired.Width;
        float desiredH = Height.HasValue ? Height.Value : contentDesired.Height;

        desiredW = MathHelper.Clamp(desiredW, MinWidth, MaxWidth);
        desiredH = MathHelper.Clamp(desiredH, MinHeight, MaxHeight);

        if (float.IsNaN(desiredW) || float.IsInfinity(desiredW))
            desiredW = MinWidth;
        if (float.IsNaN(desiredH) || float.IsInfinity(desiredH))
            desiredH = MinHeight;

        DesiredSize = new MacSize(
            Math.Max(0f, desiredW) + Margin.Horizontal,
            Math.Max(0f, desiredH) + Margin.Vertical);

        IsMeasureDirty = false;
        IsArrangeDirty = true;
        _hasMeasured = true;
        _lastMeasureAvailable = availableSize;

        return DesiredSize;
    }

    /// <summary>
    /// Override in derived controls to measure content excluding Margin.
    /// </summary>
    protected virtual MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize contentAvailable = availableSize.Deflate(Padding);
        float maxW = 0f;
        float maxH = 0f;

        for (int i = 0; i < _children.Count; i++)
        {
            MacElement child = _children[i];
            if (!child.IsVisible)
                continue;

            MacSize childSize = child.Measure(contentAvailable);
            if (childSize.Width > maxW) maxW = childSize.Width;
            if (childSize.Height > maxH) maxH = childSize.Height;
        }

        return new MacSize(maxW + Padding.Horizontal, maxH + Padding.Vertical);
    }

    /// <summary>
    /// Positions and sizes this element within the slot allocated by its parent.
    /// Skips re-arrangement when clean and the final slot rectangle is unchanged.
    /// </summary>
    public void Arrange(MacRect finalRect)
    {
        if (!IsVisible)
        {
            Bounds = MacRect.Empty;
            IsArrangeDirty = false;
            _hasArranged = true;
            _lastArrangeRect = finalRect;
            return;
        }

        if (!IsArrangeDirty && _hasArranged && ApproximatelyRect(_lastArrangeRect, finalRect))
            return;

        MacRect inner = finalRect.Deflate(Margin);

        float width;
        if (Width.HasValue)
        {
            width = Width.Value;
        }
        else if (_horizontalAlignment != MacLayoutHorizontalAlignment.Stretch && _hasMeasured)
        {
            float desiredInnerW = Math.Max(0f, DesiredSize.Width - Margin.Horizontal);
            width = Math.Min(inner.Width, desiredInnerW);
        }
        else
        {
            width = inner.Width;
        }

        float height;
        if (Height.HasValue)
        {
            height = Height.Value;
        }
        else if (_verticalAlignment != MacLayoutVerticalAlignment.Stretch && _hasMeasured)
        {
            float desiredInnerH = Math.Max(0f, DesiredSize.Height - Margin.Vertical);
            height = Math.Min(inner.Height, desiredInnerH);
        }
        else
        {
            height = inner.Height;
        }

        width = MathHelper.Clamp(width, MinWidth, MaxWidth);
        height = MathHelper.Clamp(height, MinHeight, MaxHeight);

        if (float.IsNaN(width) || float.IsInfinity(width))
            width = inner.Width;
        if (float.IsNaN(height) || float.IsInfinity(height))
            height = inner.Height;

        float finalWidth = Math.Max(0f, width);
        float finalHeight = Math.Max(0f, height);

        float finalX = _horizontalAlignment switch
        {
            MacLayoutHorizontalAlignment.Center => inner.X + (inner.Width - finalWidth) * 0.5f,
            MacLayoutHorizontalAlignment.Right => inner.Right - finalWidth,
            _ => inner.X
        };

        float finalY = _verticalAlignment switch
        {
            MacLayoutVerticalAlignment.Center => inner.Y + (inner.Height - finalHeight) * 0.5f,
            MacLayoutVerticalAlignment.Bottom => inner.Bottom - finalHeight,
            _ => inner.Y
        };

        Bounds = new MacRect(finalX, finalY, finalWidth, finalHeight);
        ArrangeOverride(Bounds);

        IsArrangeDirty = false;
        _hasArranged = true;
        _lastArrangeRect = finalRect;
    }

    /// <summary>
    /// Override in derived containers to arrange child elements within <paramref name="bounds"/>.
    /// </summary>
    protected virtual void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        for (int i = 0; i < _children.Count; i++)
        {
            MacElement child = _children[i];
            if (child.IsVisible)
                child.Arrange(inner);
        }
    }

    /// <summary>
    /// Gets whether this container establishes an additional coordinate transform between its own local space
    /// and its children's local coordinate spaces (for example <c>MacViewbox</c> or a canvas-translated <c>MacScrollViewer</c>).
    /// </summary>
    protected internal virtual bool HasChildCoordinateTransform => false;

    /// <summary>
    /// Maps a point from this parent's local coordinate space into <paramref name="child"/>'s local coordinate space.
    /// Override alongside <see cref="HasChildCoordinateTransform"/> and <see cref="TransformPointFromChild"/>.
    /// </summary>
    protected internal virtual MacPoint TransformPointToChild(MacElement child, MacPoint parentLocalPoint) => parentLocalPoint;

    /// <summary>
    /// Maps a point from <paramref name="child"/>'s local coordinate space into this parent's local coordinate space.
    /// Override alongside <see cref="HasChildCoordinateTransform"/> and <see cref="TransformPointToChild"/>.
    /// </summary>
    protected internal virtual MacPoint TransformPointFromChild(MacElement child, MacPoint childLocalPoint) => childLocalPoint;

    /// <summary>
    /// Gets a value indicating whether this element has a non-identity <see cref="RenderTransform"/>
    /// or any ancestor has a non-identity <see cref="RenderTransform"/> or a child coordinate transform
    /// (<see cref="HasChildCoordinateTransform"/>).
    /// </summary>
    public bool HasTransformInAncestorChain
    {
        get
        {
            if (!_renderTransform.IsIdentity)
                return true;

            MacElement? ancestor = Parent;
            while (ancestor != null)
            {
                if (!ancestor._renderTransform.IsIdentity || ancestor.HasChildCoordinateTransform)
                    return true;
                ancestor = ancestor.Parent;
            }

            return false;
        }
    }

    /// <summary>
    /// Maps a point from window DIP coordinates into this element's local coordinate space,
    /// traversing nested <see cref="RenderTransform"/> and <see cref="HasChildCoordinateTransform"/> ancestors.
    /// Returns <paramref name="windowPoint"/> directly with zero allocations when <see cref="HasTransformInAncestorChain"/> is <see langword="false"/>.
    /// </summary>
    public MacPoint PointFromWindow(MacPoint windowPoint)
    {
        if (!HasTransformInAncestorChain)
            return windowPoint;

        return TryPointFromWindowRecursive(windowPoint, out MacPoint localPoint)
            ? localPoint
            : new MacPoint(float.NaN, float.NaN);
    }

    /// <summary>
    /// Attempts to map a point from window DIP coordinates into this element's local coordinate space.
    /// Returns <see langword="false"/> if any <see cref="RenderTransform"/> in the ancestor chain is singular (non-invertible).
    /// </summary>
    public bool TryPointFromWindow(MacPoint windowPoint, out MacPoint localPoint)
    {
        if (!HasTransformInAncestorChain)
        {
            localPoint = windowPoint;
            return true;
        }

        return TryPointFromWindowRecursive(windowPoint, out localPoint);
    }

    private bool TryPointFromWindowRecursive(MacPoint windowPoint, out MacPoint localPoint)
    {
        MacPoint pt = windowPoint;
        MacElement? parent = Parent;
        if (parent != null)
        {
            if (!parent.TryPointFromWindowRecursive(windowPoint, out pt))
            {
                localPoint = new MacPoint(float.NaN, float.NaN);
                return false;
            }

            if (parent.HasChildCoordinateTransform)
            {
                pt = parent.TransformPointToChild(this, pt);
            }
        }

        if (!_renderTransform.IsIdentity)
        {
            if (!_renderTransform.TryInverseTransformPoint(pt, GetRenderTransformOriginPoint(), out pt))
            {
                localPoint = new MacPoint(float.NaN, float.NaN);
                return false;
            }
        }

        localPoint = pt;
        return true;
    }

    /// <summary>
    /// Maps a point from this element's local coordinate space into window DIP coordinates,
    /// traversing nested <see cref="RenderTransform"/> and <see cref="HasChildCoordinateTransform"/> ancestors.
    /// Returns <paramref name="localPoint"/> directly when <see cref="HasTransformInAncestorChain"/> is <see langword="false"/>.
    /// </summary>
    public MacPoint PointToWindow(MacPoint localPoint)
    {
        if (!HasTransformInAncestorChain)
            return localPoint;

        MacPoint pt = localPoint;
        MacElement? current = this;
        while (current != null)
        {
            if (!current._renderTransform.IsIdentity)
            {
                pt = current._renderTransform.TransformPoint(pt, current.GetRenderTransformOriginPoint());
            }

            MacElement? parent = current.Parent;
            if (parent != null && parent.HasChildCoordinateTransform)
            {
                pt = parent.TransformPointFromChild(current, pt);
            }

            current = parent;
        }

        return pt;
    }

    /// <summary>
    /// Transforms a local-space rectangle into the minimal enclosing axis-aligned rectangle in window DIP coordinates.
    /// </summary>
    public MacRect TransformRectToWindow(MacRect localRect)
    {
        if (localRect.IsEmpty || !HasTransformInAncestorChain)
            return localRect;

        MacPoint p0 = PointToWindow(new MacPoint(localRect.Left, localRect.Top));
        MacPoint p1 = PointToWindow(new MacPoint(localRect.Right, localRect.Top));
        MacPoint p2 = PointToWindow(new MacPoint(localRect.Right, localRect.Bottom));
        MacPoint p3 = PointToWindow(new MacPoint(localRect.Left, localRect.Bottom));

        float minX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X));
        float minY = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
        float maxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
        float maxY = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));

        return new MacRect(minX, minY, Math.Max(0f, maxX - minX), Math.Max(0f, maxY - minY));
    }

    /// <summary>
    /// Returns the enclosing axis-aligned bounding rectangle of this element in window DIP coordinates,
    /// accounting for all ancestor transforms.
    /// </summary>
    public MacRect GetTransformedBounds() => TransformRectToWindow(Bounds);

    /// <summary>
    /// Maps a point from this element's local coordinate space into <paramref name="target"/>'s local coordinate space.
    /// </summary>
    public MacPoint TransformToVisual(MacElement target, MacPoint localPoint)
    {
        if (target == null)
            throw new ArgumentNullException(nameof(target));
        if (ReferenceEquals(target, this))
            return localPoint;

        return target.PointFromWindow(PointToWindow(localPoint));
    }

    /// <summary>
    /// Gets whether this element and its entire visual subtree can be safely culled during rendering
    /// when its inflated <see cref="Bounds"/> do not intersect the active render clip rectangle.
    /// Override to return <see langword="false"/> for root shells or overlay hosts whose children may
    /// paint outside this element's own arranged bounds.
    /// </summary>
    protected virtual bool CanCullSubtreeByBounds => true;

    /// <summary>
    /// Renders this element and its subtree onto the provided canvas.
    /// Composite containers (<see cref="Children"/> count &gt; 0) with <see cref="Opacity"/> &lt; <c>0.999</c>
    /// composite via a single group <see cref="IMacCanvas.SaveLayer"/> pass so overlapping children blend cleanly
    /// without double-applying ancestor opacity, while leaf controls retain the zero-layer fast path.
    /// </summary>
    public void Render(IMacCanvas canvas)
    {
        float layerOpacity = _opacity;
        if (canvas == null || !IsVisible || layerOpacity <= 0.001f || Bounds.IsEmpty)
            return;

        bool hasTransform = !_renderTransform.IsIdentity;
        bool hasChildTransform = HasChildCoordinateTransform;
        if (CanCullSubtreeByBounds)
        {
            if (!hasTransform && !hasChildTransform)
            {
                if (MacRenderCullContext.ShouldCull(Bounds, RenderCullSafetyMargin))
                    return;
            }
            else if (hasTransform && !hasChildTransform)
            {
                if (MacRenderCullContext.ShouldCull(GetTransformedBounds(), RenderCullSafetyMargin))
                    return;
            }
            else if (ClipToBounds)
            {
                MacRect cullBounds = hasTransform ? GetTransformedBounds() : Bounds;
                if (MacRenderCullContext.ShouldCull(cullBounds, RenderCullSafetyMargin))
                    return;
            }
        }

        bool useOpacityLayer = layerOpacity < 0.999f && _children.Count > 0;
        bool saved = false;
        bool opacityLayerSaved = false;
        int previousOpacityLayerThreadId = 0;
        MacRenderCullScope transformCullScope = default;
        MacRenderCullScope clipCullScope = default;
        try
        {
            if (hasTransform)
            {
                transformCullScope = MacRenderCullContext.SuspendCulling();
                canvas.Save();
                saved = true;
                _renderTransform.ApplyToCanvas(canvas, GetRenderTransformOriginPoint());
            }

            if (ClipToBounds)
            {
                if (!saved)
                {
                    canvas.Save();
                    saved = true;
                }
                canvas.ClipRect(Bounds);
                clipCullScope = MacRenderCullContext.PushClipRect(Bounds);
            }

            if (useOpacityLayer)
            {
                canvas.SaveLayer(layerOpacity, Bounds);
                opacityLayerSaved = true;
                previousOpacityLayerThreadId = Volatile.Read(ref _opacityLayerThreadId);
                Volatile.Write(ref _opacityLayerThreadId, Environment.CurrentManagedThreadId);
            }

            OnRender(canvas);

            RenderChildren(canvas);
        }
        finally
        {
            if (opacityLayerSaved)
            {
                Volatile.Write(ref _opacityLayerThreadId, previousOpacityLayerThreadId);
                canvas.Restore();
            }

            clipCullScope.Dispose();
            if (saved)
                canvas.Restore();
            transformCullScope.Dispose();
        }
    }

    /// <summary>
    /// Override in derived controls to draw visual chrome and content.
    /// </summary>
    protected virtual void OnRender(IMacCanvas canvas)
    {
    }

    /// <summary>
    /// Renders child elements in ascending <see cref="ZIndex"/> order (preserving tree order for ties).
    /// Override to insert custom clipping or transforms.
    /// </summary>
    protected virtual void RenderChildren(IMacCanvas canvas)
    {
        if (_children.Count == 0)
            return;

        if (!HasNonZeroChildZIndex())
        {
            for (int i = 0; i < _children.Count; i++)
            {
                _children[i].Render(canvas);
            }
            return;
        }

        MacElement[] ordered = GetZOrderedChildrenSnapshot();
        for (int i = 0; i < ordered.Length; i++)
        {
            ordered[i].Render(canvas);
        }
    }

    /// <summary>
    /// Performs top-down hit testing at the specified point in this element's parent coordinate space,
    /// checking visibility, hit-test visibility, and inverting <see cref="RenderTransform"/> before
    /// delegating to <see cref="HitTestCore"/>.
    /// </summary>
    public MacElement? HitTest(MacPoint point)
    {
        if (!IsVisible || !IsHitTestVisible)
            return null;

        MacPoint localPoint = point;
        if (!_renderTransform.IsIdentity)
        {
            if (!_renderTransform.TryInverseTransformPoint(point, GetRenderTransformOriginPoint(), out localPoint))
                return null;
        }

        return HitTestCore(localPoint);
    }

    /// <summary>
    /// Performs local-space hit testing after <see cref="HitTest"/> has checked visibility and inverted
    /// <see cref="RenderTransform"/>. Iterates children in reverse <see cref="ZIndex"/> order (applying
    /// <see cref="TransformPointToChild"/> when <see cref="HasChildCoordinateTransform"/> is <see langword="true"/>)
    /// before checking <see cref="Bounds"/> and <see cref="HitTestSelf"/>.
    /// </summary>
    protected virtual MacElement? HitTestCore(MacPoint localPoint)
    {
        if (ClipToBounds && (Bounds.IsEmpty || !Bounds.Contains(localPoint)))
            return null;

        if (_children.Count > 0)
        {
            bool hasChildTransform = HasChildCoordinateTransform;
            if (!HasNonZeroChildZIndex())
            {
                for (int i = _children.Count - 1; i >= 0; i--)
                {
                    MacElement child = _children[i];
                    MacPoint childPoint = hasChildTransform
                        ? TransformPointToChild(child, localPoint)
                        : localPoint;
                    MacElement? hit = child.HitTest(childPoint);
                    if (hit != null)
                        return hit;
                }
            }
            else
            {
                MacElement[] ordered = GetZOrderedChildrenSnapshot();
                for (int i = ordered.Length - 1; i >= 0; i--)
                {
                    MacElement child = ordered[i];
                    MacPoint childPoint = hasChildTransform
                        ? TransformPointToChild(child, localPoint)
                        : localPoint;
                    MacElement? hit = child.HitTest(childPoint);
                    if (hit != null)
                        return hit;
                }
            }
        }

        return !Bounds.IsEmpty && Bounds.Contains(localPoint) && HitTestSelf(localPoint) ? this : null;
    }

    private MacPoint GetRenderTransformOriginPoint() =>
        new(Bounds.X + Bounds.Width * _renderTransformOrigin.X,
            Bounds.Y + Bounds.Height * _renderTransformOrigin.Y);

    private bool HasNonZeroChildZIndex()
    {
        for (int i = 0; i < _children.Count; i++)
        {
            if (_children[i]._zIndex != 0)
                return true;
        }

        return false;
    }

    private MacElement[] GetZOrderedChildrenSnapshot()
    {
        int count = _children.Count;
        var ordered = new MacElement[count];
        for (int i = 0; i < count; i++)
            ordered[i] = _children[i];

        // Stable insertion sort ascending by ZIndex (preserves visual tree order for equal ZIndex values).
        for (int i = 1; i < count; i++)
        {
            MacElement key = ordered[i];
            int keyZ = key._zIndex;
            int j = i - 1;
            while (j >= 0 && ordered[j]._zIndex > keyZ)
            {
                ordered[j + 1] = ordered[j];
                j--;
            }
            ordered[j + 1] = key;
        }

        return ordered;
    }

    /// <summary>
    /// Determines whether this element itself responds to hit tests at <paramref name="point"/>
    /// when no child element was hit.
    /// </summary>
    protected virtual bool HitTestSelf(MacPoint point) => true;

    /// <summary>
    /// Requests a repaint of this element's arranged <see cref="Bounds"/> (or full window if not yet arranged)
    /// and bubbles the dirty region to the window root.
    /// </summary>
    public virtual void InvalidateVisual()
    {
        InvalidateVisual(Bounds.IsEmpty ? (MacRect?)null : Bounds);
    }

    /// <summary>
    /// Transforms and optionally clips a child's dirty rectangle into this parent's local coordinate space
    /// during <see cref="InvalidateVisual(MacRect?)"/> propagation.
    /// Returns <see langword="false"/> if the resulting dirty rectangle is completely clipped off-screen
    /// so visual invalidation stops cleanly without forcing a full-window repaint.
    /// </summary>
    protected internal virtual bool TransformChildDirtyRect(MacElement child, ref MacRect dirtyRect)
    {
        if (HasChildCoordinateTransform)
        {
            dirtyRect = TransformRectFromChild(child, dirtyRect);
            if (dirtyRect.IsEmpty)
                return false;
        }

        if (ClipToBounds && !Bounds.IsEmpty)
        {
            dirtyRect = dirtyRect.Intersect(Bounds);
            if (dirtyRect.IsEmpty)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Requests a partial or full repaint and propagates <paramref name="dirtyBounds"/> up to the owning
    /// window root, transforming non-empty rectangles through <see cref="RenderTransform"/> and each
    /// parent's <see cref="TransformChildDirtyRect"/>. Passing <see langword="null"/> or an empty rectangle
    /// marks the entire viewport dirty.
    /// </summary>
    public virtual void InvalidateVisual(MacRect? dirtyBounds)
    {
        MacElement? parent = Parent;
        if (parent == null)
            return;

        if (!dirtyBounds.HasValue || dirtyBounds.Value.IsEmpty)
        {
            parent.InvalidateVisual(dirtyBounds);
            return;
        }

        MacRect rect = dirtyBounds.Value;
        if (!_renderTransform.IsIdentity)
        {
            rect = TransformRectByRenderTransform(rect, _renderTransform, GetRenderTransformOriginPoint());
            if (rect.IsEmpty)
                return;
        }

        if (!parent.TransformChildDirtyRect(this, ref rect) || rect.IsEmpty)
            return;

        parent.InvalidateVisual(rect);
    }

    private static MacRect TransformRectByRenderTransform(MacRect rect, MacTransform2D transform, MacPoint origin)
    {
        MacPoint p0 = transform.TransformPoint(new MacPoint(rect.Left, rect.Top), origin);
        MacPoint p1 = transform.TransformPoint(new MacPoint(rect.Right, rect.Top), origin);
        MacPoint p2 = transform.TransformPoint(new MacPoint(rect.Right, rect.Bottom), origin);
        MacPoint p3 = transform.TransformPoint(new MacPoint(rect.Left, rect.Bottom), origin);

        float minX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X));
        float minY = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
        float maxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
        float maxY = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));

        return new MacRect(minX, minY, Math.Max(0f, maxX - minX), Math.Max(0f, maxY - minY));
    }

    private MacRect TransformRectFromChild(MacElement child, MacRect rect)
    {
        MacPoint p0 = TransformPointFromChild(child, new MacPoint(rect.Left, rect.Top));
        MacPoint p1 = TransformPointFromChild(child, new MacPoint(rect.Right, rect.Top));
        MacPoint p2 = TransformPointFromChild(child, new MacPoint(rect.Right, rect.Bottom));
        MacPoint p3 = TransformPointFromChild(child, new MacPoint(rect.Left, rect.Bottom));

        float minX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X));
        float minY = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
        float maxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
        float maxY = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));

        return new MacRect(minX, minY, Math.Max(0f, maxX - minX), Math.Max(0f, maxY - minY));
    }

    /// <summary>
    /// Marks measure and arrange layout state as dirty and bubbles the invalidation to the window root.
    /// </summary>
    public virtual void InvalidateMeasure()
    {
        IsMeasureDirty = true;
        IsArrangeDirty = true;
        Parent?.InvalidateMeasure();
    }

    /// <summary>
    /// Marks arrange layout state as dirty and bubbles the invalidation to the window root.
    /// </summary>
    public virtual void InvalidateArrange()
    {
        IsArrangeDirty = true;
        Parent?.InvalidateArrange();
    }

    /// <summary>
    /// Returns <see langword="true"/> when this element has an ongoing frame-driven animation
    /// (such as a blinking caret, active spring, smooth scroll damping, or overlay fade)
    /// that requires continuous frame ticks from the window host.
    /// </summary>
    public virtual bool HasActiveAnimation => false;

    /// <summary>
    /// Returns the delay in seconds until this element next requires an animation tick:
    /// <c>0.0</c> for continuous full-rate animation, a positive value for an event-driven timed wakeup
    /// (e.g. 530 ms caret blink, toast countdown, or throttled spinner), or <see langword="null"/> when idle.
    /// </summary>
    public virtual double? GetNextAnimationWakeDelaySeconds() => HasActiveAnimation ? 0.0 : (double?)null;

    /// <summary>
    /// Computes the remaining time in seconds before the next periodic interval boundary is reached,
    /// clamped to <c>[minDelaySeconds .. intervalSeconds]</c> for event-driven wakeup scheduling.
    /// </summary>
    protected static double ComputePeriodicWakeDelay(double elapsedSeconds, double intervalSeconds, double minDelaySeconds = 0.02)
    {
        if (intervalSeconds <= 0.0 || double.IsNaN(intervalSeconds) || double.IsInfinity(intervalSeconds))
            return 0.0;

        double safeElapsed = elapsedSeconds >= 0.0 && !double.IsNaN(elapsedSeconds) && !double.IsInfinity(elapsedSeconds)
            ? elapsedSeconds
            : 0.0;
        double mod = safeElapsed % intervalSeconds;
        double remaining = intervalSeconds - mod;
        double clampedMin = Math.Min(Math.Max(0.001, minDelaySeconds), intervalSeconds);
        return MathHelper.Clamp(remaining, clampedMin, intervalSeconds);
    }

    /// <summary>
    /// Invalidates only the active caret rectangle (inflated slightly for anti-aliased edge coverage)
    /// when available, falling back to this element's arranged <see cref="Bounds"/>.
    /// </summary>
    protected void InvalidateCaretVisual()
    {
        MacRect? caret = GetImeCaretRect();
        if (caret.HasValue && !caret.Value.IsEmpty)
            InvalidateVisual(caret.Value.Inflate(8f, 6f));
        else
            InvalidateVisual();
    }

    protected static bool ApproximatelySize(MacSize a, MacSize b) =>
        ApproximatelyFloat(a.Width, b.Width) && ApproximatelyFloat(a.Height, b.Height);

    protected static bool ApproximatelyRect(MacRect a, MacRect b) =>
        ApproximatelyFloat(a.X, b.X) &&
        ApproximatelyFloat(a.Y, b.Y) &&
        ApproximatelyFloat(a.Width, b.Width) &&
        ApproximatelyFloat(a.Height, b.Height);

    private static bool ApproximatelyFloat(float a, float b)
    {
        if (a == b)
            return true;
        if (float.IsNaN(a) && float.IsNaN(b))
            return true;
        if (float.IsInfinity(a) || float.IsInfinity(b) || float.IsNaN(a) || float.IsNaN(b))
            return false;
        return Math.Abs(a - b) <= 0.0001f;
    }

    private static bool ApproximatelyNullableFloat(float? a, float? b)
    {
        if (!a.HasValue && !b.HasValue)
            return true;
        if (!a.HasValue || !b.HasValue)
            return false;
        return ApproximatelyFloat(a.Value, b.Value);
    }

    /// <summary>
    /// Enumerates this element followed by all descendants in depth-first pre-order.
    /// </summary>
    public IEnumerable<MacElement> WalkVisualTree()
    {
        yield return this;

        for (int i = 0; i < _children.Count; i++)
        {
            foreach (MacElement descendant in _children[i].WalkVisualTree())
            {
                yield return descendant;
            }
        }
    }

    /// <summary>
    /// Finds the first element in this subtree matching <paramref name="name"/>.
    /// </summary>
    public MacElement? FindByName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return null;

        foreach (MacElement element in WalkVisualTree())
        {
            if (string.Equals(element.Name, name, StringComparison.Ordinal))
                return element;
        }

        return null;
    }

    /// <summary>
    /// Multiplies <paramref name="color"/>'s alpha by this element's effective opacity.
    /// </summary>
    protected MacColor ApplyElementOpacity(MacColor color)
    {
        float opacity = EffectiveOpacity;
        return opacity >= 0.999f ? color : color.MultiplyOpacity(opacity);
    }

    /// <summary>
    /// Draws Apple's signature 3px translucent outer keyboard focus ring halo around <paramref name="rect"/>
    /// when this element is focused, enabled, focusable, and <see cref="ShowFocusRing"/> is <see langword="true"/>.
    /// </summary>
    protected void DrawFocusRing(IMacCanvas canvas, MacRect rect, float cornerRadius)
    {
        if (canvas == null || !IsFocused || !IsEffectivelyEnabled || !ShowFocusRing || !IsFocusable || rect.IsEmpty)
            return;

        if (!IsFocusVisible && !IsAcceptingTextInput)
            return;

        MacTheme theme = EffectiveTheme;
        float safeRadius = Math.Max(0f, cornerRadius);
        MacRect haloRect = rect.Inflate(2.5f, 2.5f);
        MacCornerRadius haloCorner = new(safeRadius + 2.5f);

        canvas.DrawRoundRect(
            haloRect,
            haloCorner,
            fill: null,
            stroke: ApplyElementOpacity(theme.FocusRingColor),
            strokeWidth: 3f,
            squircle: true);
    }

    /// <summary>
    /// Resolves the tooltip text and optional keyboard shortcut hint for the given pointer position
    /// in window DIP coordinates. Override in composite controls (such as status bars or toolbars)
    /// to return item-specific tooltips based on <paramref name="windowPoint"/>.
    /// </summary>
    public virtual string? ResolveTooltipText(MacPoint windowPoint, out string? shortcut)
    {
        shortcut = TooltipShortcut;
        return Tooltip;
    }

    /// <summary>
    /// Returns the semantic accessibility role reported to OS screen readers (Windows UIA, Linux AT-SPI2).
    /// </summary>
    public virtual MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Custom;

    /// <summary>
    /// Returns the accessible display name reported to OS screen readers.
    /// </summary>
    public virtual string GetAccessibilityName() =>
        !string.IsNullOrEmpty(AccessibilityName) ? AccessibilityName! : (Name ?? string.Empty);

    /// <summary>
    /// Returns the current accessible value string (such as input text, slider value, or selection label),
    /// or <see langword="null"/> when not applicable.
    /// </summary>
    public virtual string? GetAccessibilityValue() => null;

    /// <summary>
    /// Returns the toggle/checked state for checkable controls (<see langword="true"/>, <see langword="false"/>,
    /// or <see langword="null"/> when indeterminate or not checkable).
    /// </summary>
    public virtual bool? GetAccessibilityCheckedState() => null;

    /// <summary>
    /// Returns the expansion state for expandable/collapsible controls (<see langword="true"/> when expanded,
    /// <see langword="false"/> when collapsed, or <see langword="null"/> when not expandable).
    /// </summary>
    public virtual bool? GetAccessibilityExpandedState() => null;

    /// <summary>
    /// Returns <see langword="true"/> when this element is currently selected inside a selectable container or group.
    /// </summary>
    public virtual bool GetAccessibilitySelectedState() => false;

    /// <summary>
    /// Returns <see langword="true"/> when this element's accessible value cannot be modified by assistive technologies.
    /// </summary>
    public virtual bool GetAccessibilityReadOnlyState() => false;

    /// <summary>
    /// Called immediately after <see cref="IsVisible"/> changes.
    /// </summary>
    protected virtual void OnVisibilityChanged(bool isVisible)
    {
    }

    public virtual void OnPointerEntered(MacPointerEventArgs e)
    {
    }

    public virtual void OnPointerExited(MacPointerEventArgs e)
    {
    }

    public virtual void OnPointerMoved(MacPointerEventArgs e)
    {
    }

    public virtual void OnPointerPressed(MacPointerEventArgs e)
    {
    }

    public virtual void OnPointerReleased(MacPointerEventArgs e)
    {
    }

    /// <summary>
    /// Called when active pointer capture is forcefully revoked (for example via OS capture loss,
    /// window deactivation, modal overlay activation, or element detachment) so dragging controls
    /// can cleanly reset internal drag flags.
    /// </summary>
    public virtual void OnPointerCaptureLost()
    {
    }

    public virtual void OnScrollWheel(MacScrollEventArgs e)
    {
    }

    /// <summary>
    /// Tunneled top-down from the window root to the focused element before <see cref="OnKeyDown"/> runs.
    /// Set <see cref="MacKeyEventArgs.Handled"/> to <see langword="true"/> to intercept the keystroke.
    /// </summary>
    public virtual void OnPreviewKeyDown(MacKeyEventArgs e)
    {
    }

    public virtual void OnKeyDown(MacKeyEventArgs e)
    {
    }

    public virtual void OnKeyUp(MacKeyEventArgs e)
    {
    }

    public virtual void OnTextInput(MacTextInputEventArgs e)
    {
    }

    /// <summary>
    /// Receives native IME composition updates (pre-edit, commit, or cancel) while this element has focus.
    /// </summary>
    public virtual void OnImeComposition(MacImeCompositionEventArgs e)
    {
    }

    /// <summary>
    /// Returns <see langword="true"/> when this element renders inline IME pre-edit composition text itself.
    /// When <see langword="false"/>, the OS keeps its native composition popup visible while composing.
    /// </summary>
    public virtual bool SupportsInlineImeComposition => false;

    /// <summary>
    /// Returns <see langword="true"/> when this element is actively accepting text input
    /// (used to prevent bare-key global hotkeys from hijacking typing).
    /// </summary>
    public virtual bool IsAcceptingTextInput => false;

    /// <summary>
    /// Returns the active caret rectangle in window DIP coordinates for native IME candidate window positioning,
    /// or <see langword="null"/> if this element does not accept IME text input.
    /// </summary>
    public virtual MacRect? GetImeCaretRect() => null;

    public virtual void OnFocusChanged(bool isFocused)
    {
    }

    /// <summary>
    /// Receives OS file drag-and-drop notifications routed to this element or bubbled from a descendant.
    /// Set <see cref="MacFileDropEventArgs.Handled"/> to <see langword="true"/> to stop further bubbling.
    /// </summary>
    public virtual void OnFilesDropped(MacFileDropEventArgs e)
    {
    }

    /// <summary>
    /// Called when an active in-app or OS drag operation enters this drop target (<see cref="AllowDrop"/> is <see langword="true"/>).
    /// </summary>
    public virtual void OnDragEnter(MacDragEventArgs e)
    {
    }

    /// <summary>
    /// Called continuously while an active in-app or OS drag operation moves over this drop target.
    /// Set <see cref="MacDragEventArgs.Effects"/> to advertise accepted drop operations.
    /// </summary>
    public virtual void OnDragOver(MacDragEventArgs e)
    {
    }

    /// <summary>
    /// Called when an active in-app or OS drag operation leaves this drop target or is cancelled.
    /// </summary>
    public virtual void OnDragLeave()
    {
    }

    /// <summary>
    /// Called when an active in-app or OS drag payload is dropped onto this target.
    /// </summary>
    public virtual void OnDrop(MacDragEventArgs e)
    {
    }

    public virtual void OnAnimationTick(double deltaTime)
    {
    }
}
