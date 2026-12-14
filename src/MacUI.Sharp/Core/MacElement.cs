using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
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

    private readonly List<MacElement> _children = new();
    private float _opacity = 1f;
    private bool _isVisible = true;
    private bool _isEnabled = true;
    private MacTheme? _localTheme;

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

    /// <summary>
    /// Optional identifier for debugging, lookup, and UI automation.
    /// </summary>
    public string? Name { get; set; }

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

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value)
                return;
            _isVisible = value;
            OnVisibilityChanged(_isVisible);
            InvalidateMeasure();
            InvalidateVisual();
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
                IsPressed = false;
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

    public bool IsHovered { get; internal set; }
    public bool IsPressed { get; internal set; }
    public bool IsFocused { get; internal set; }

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
    /// Effective opacity including ancestor opacities and disabled dimming (applied once when self or any ancestor is disabled).
    /// </summary>
    public float EffectiveOpacity
    {
        get
        {
            float opacity = 1f;
            bool anyDisabled = false;

            MacElement? current = this;
            while (current != null)
            {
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
    /// Adds a child element to the visual tree.
    /// </summary>
    public void AddChild(MacElement child)
    {
        if (child == null)
            throw new ArgumentNullException(nameof(child));
        if (ReferenceEquals(child, this))
            throw new InvalidOperationException("Cannot add an element as a child of itself.");

        child.Parent?.RemoveChild(child);
        child.Parent = this;
        child.IsMeasureDirty = true;
        child.IsArrangeDirty = true;
        _children.Add(child);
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
        if (ReferenceEquals(child, this))
            throw new InvalidOperationException("Cannot add an element as a child of itself.");

        child.Parent?.RemoveChild(child);
        child.Parent = this;
        child.IsMeasureDirty = true;
        child.IsArrangeDirty = true;
        int clampedIndex = MathHelper.Clamp(index, 0, _children.Count);
        _children.Insert(clampedIndex, child);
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

        child.Parent = null;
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

        for (int i = 0; i < _children.Count; i++)
        {
            _children[i].Parent = null;
        }

        _children.Clear();
        OnChildrenCleared();
        InvalidateMeasure();
        InvalidateVisual();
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

        float width = Width.HasValue ? Width.Value : inner.Width;
        float height = Height.HasValue ? Height.Value : inner.Height;

        width = MathHelper.Clamp(width, MinWidth, MaxWidth);
        height = MathHelper.Clamp(height, MinHeight, MaxHeight);

        if (float.IsNaN(width) || float.IsInfinity(width))
            width = inner.Width;
        if (float.IsNaN(height) || float.IsInfinity(height))
            height = inner.Height;

        Bounds = new MacRect(inner.X, inner.Y, Math.Max(0f, width), Math.Max(0f, height));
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
    /// Gets whether this element and its entire visual subtree can be safely culled during rendering
    /// when its inflated <see cref="Bounds"/> do not intersect the active render clip rectangle.
    /// Override to return <see langword="false"/> for root shells or overlay hosts whose children may
    /// paint outside this element's own arranged bounds.
    /// </summary>
    protected virtual bool CanCullSubtreeByBounds => true;

    /// <summary>
    /// Renders this element and its subtree onto the provided canvas.
    /// </summary>
    public void Render(IMacCanvas canvas)
    {
        if (canvas == null || !IsVisible || Opacity <= 0.001f || Bounds.IsEmpty)
            return;

        if (CanCullSubtreeByBounds && MacRenderCullContext.ShouldCull(Bounds, RenderCullSafetyMargin))
            return;

        if (ClipToBounds)
        {
            canvas.Save();
            canvas.ClipRect(Bounds);
        }

        OnRender(canvas);
        RenderChildren(canvas);

        if (ClipToBounds)
        {
            canvas.Restore();
        }
    }

    /// <summary>
    /// Override in derived controls to draw visual chrome and content.
    /// </summary>
    protected virtual void OnRender(IMacCanvas canvas)
    {
    }

    /// <summary>
    /// Renders child elements in tree order. Override to insert custom clipping or transforms.
    /// </summary>
    protected virtual void RenderChildren(IMacCanvas canvas)
    {
        for (int i = 0; i < _children.Count; i++)
        {
            _children[i].Render(canvas);
        }
    }

    /// <summary>
    /// Performs top-down hit testing at the specified point in window coordinates.
    /// </summary>
    public virtual MacElement? HitTest(MacPoint point)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(point))
            return null;

        for (int i = _children.Count - 1; i >= 0; i--)
        {
            MacElement? hit = _children[i].HitTest(point);
            if (hit != null)
                return hit;
        }

        return HitTestSelf(point) ? this : null;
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
    /// Requests a partial or full repaint and propagates <paramref name="dirtyBounds"/> up to the owning
    /// window root. Passing <see langword="null"/> or an empty rectangle marks the entire viewport dirty.
    /// </summary>
    public virtual void InvalidateVisual(MacRect? dirtyBounds)
    {
        Parent?.InvalidateVisual(dirtyBounds);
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

    public virtual void OnScrollWheel(MacScrollEventArgs e)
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

    public virtual void OnAnimationTick(double deltaTime)
    {
    }
}

/// <summary>
/// Zero-allocation stack-resident scope restoring thread-local render culling state on disposal.
/// </summary>
internal readonly struct MacRenderCullScope : IDisposable
{
    private readonly bool _isActive;
    private readonly bool _hasPreviousClip;
    private readonly MacRect _previousClip;
    private readonly bool _wasSuspended;
    private readonly bool _wasFrameActive;
    private readonly bool _restoreCulledCount;
    private readonly int _previousCulledCount;

    internal MacRenderCullScope(
        bool isActive,
        bool hasPreviousClip,
        MacRect previousClip,
        bool wasSuspended,
        bool wasFrameActive,
        bool restoreCulledCount = false,
        int previousCulledCount = 0)
    {
        _isActive = isActive;
        _hasPreviousClip = hasPreviousClip;
        _previousClip = previousClip;
        _wasSuspended = wasSuspended;
        _wasFrameActive = wasFrameActive;
        _restoreCulledCount = restoreCulledCount;
        _previousCulledCount = previousCulledCount;
    }

    public void Dispose()
    {
        if (_isActive)
        {
            MacRenderCullContext.Restore(
                _hasPreviousClip,
                _previousClip,
                _wasSuspended,
                _wasFrameActive,
                _restoreCulledCount,
                _previousCulledCount);
        }
    }
}

/// <summary>
/// Zero-allocation thread-local render culling context tracking the active window/viewport clip
/// rectangle and skipping offscreen visual subtrees during <see cref="MacElement.Render"/>.
/// </summary>
internal static class MacRenderCullContext
{
    [ThreadStatic] private static bool _isFrameActive;
    [ThreadStatic] private static bool _hasActiveClip;
    [ThreadStatic] private static MacRect _activeClipRect;
    [ThreadStatic] private static bool _isSuspended;
    [ThreadStatic] private static int _culledCount;

    internal static MacRect? ActiveClipRect => _hasActiveClip ? _activeClipRect : (MacRect?)null;

    internal static bool IsSuspended => _isSuspended;

    internal static int CulledCount => _culledCount;

    internal static MacRenderCullScope BeginFrame(MacRect initialClip)
    {
        var scope = new MacRenderCullScope(
            isActive: true,
            hasPreviousClip: _hasActiveClip,
            previousClip: _activeClipRect,
            wasSuspended: _isSuspended,
            wasFrameActive: _isFrameActive,
            restoreCulledCount: true,
            previousCulledCount: _culledCount);

        _culledCount = 0;
        _isSuspended = false;
        if (!initialClip.IsEmpty)
        {
            _activeClipRect = initialClip;
            _hasActiveClip = true;
            _isFrameActive = true;
        }
        else
        {
            _activeClipRect = MacRect.Empty;
            _hasActiveClip = false;
            _isFrameActive = false;
        }

        return scope;
    }

    internal static int ResetAndBeginFrame(MacRect initialClip)
    {
        _culledCount = 0;
        _isSuspended = false;
        if (!initialClip.IsEmpty)
        {
            _activeClipRect = initialClip;
            _hasActiveClip = true;
            _isFrameActive = true;
        }
        else
        {
            _activeClipRect = MacRect.Empty;
            _hasActiveClip = false;
            _isFrameActive = false;
        }

        return 0;
    }

    internal static int EndFrame()
    {
        int count = _culledCount;
        _culledCount = 0;
        _isFrameActive = false;
        _hasActiveClip = false;
        _activeClipRect = MacRect.Empty;
        _isSuspended = false;
        return count;
    }

    internal static MacRenderCullScope PushClipRect(MacRect clipRect)
    {
        if (_isSuspended)
            return default;

        var scope = new MacRenderCullScope(
            isActive: true,
            hasPreviousClip: _hasActiveClip,
            previousClip: _activeClipRect,
            wasSuspended: _isSuspended,
            wasFrameActive: _isFrameActive);

        _activeClipRect = _hasActiveClip ? _activeClipRect.Intersect(clipRect) : clipRect;
        _hasActiveClip = true;
        _isFrameActive = true;
        return scope;
    }

    internal static MacRenderCullScope SuspendCulling()
    {
        if (_isSuspended)
            return default;

        var scope = new MacRenderCullScope(
            isActive: true,
            hasPreviousClip: _hasActiveClip,
            previousClip: _activeClipRect,
            wasSuspended: _isSuspended,
            wasFrameActive: _isFrameActive);

        _isSuspended = true;
        return scope;
    }

    internal static bool ShouldCull(MacRect bounds, float safetyMargin)
    {
        if (!_isFrameActive || _isSuspended || !_hasActiveClip)
            return false;

        if (_activeClipRect.IsEmpty)
        {
            _culledCount++;
            return true;
        }

        MacRect padded = bounds.Inflate(safetyMargin, safetyMargin);
        if (!padded.IntersectsWith(_activeClipRect))
        {
            _culledCount++;
            return true;
        }

        return false;
    }

    internal static void Restore(
        bool hasPreviousClip,
        MacRect previousClip,
        bool wasSuspended,
        bool wasFrameActive,
        bool restoreCulledCount,
        int previousCulledCount)
    {
        _hasActiveClip = hasPreviousClip;
        _activeClipRect = previousClip;
        _isSuspended = wasSuspended;
        _isFrameActive = wasFrameActive;
        if (restoreCulledCount)
            _culledCount = previousCulledCount;
    }
}
