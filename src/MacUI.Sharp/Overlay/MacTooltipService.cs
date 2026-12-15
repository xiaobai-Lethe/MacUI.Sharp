using System.Diagnostics;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Overlay;

/// <summary>
/// Preferred placement of a managed hover tooltip bubble relative to its target element.
/// </summary>
public enum MacTooltipPlacement
{
    /// <summary>
    /// Prefers placing the tooltip below the target/cursor and automatically flips above if clipped by the viewport.
    /// </summary>
    Auto = 0,

    /// <summary>
    /// Places the tooltip above the target element, flipping below when clipped by the top viewport edge.
    /// </summary>
    Top = 1,

    /// <summary>
    /// Places the tooltip below the target element, flipping above when clipped by the bottom viewport edge.
    /// </summary>
    Bottom = 2,

    /// <summary>
    /// Places the tooltip to the left of the target element, flipping right when clipped by the left viewport edge.
    /// </summary>
    Left = 3,

    /// <summary>
    /// Places the tooltip to the right of the target element, flipping left when clipped by the right viewport edge.
    /// </summary>
    Right = 4
}

/// <summary>
/// Window-level hover tooltip coordinator providing macOS-authentic hover delay, warm-window instant
/// transitions across neighboring controls, smooth fade-in/out opacity, viewport-clamped placement,
/// and zero-idle-CPU wakeup scheduling.
/// </summary>
public sealed class MacTooltipService
{
    private const double DefaultShowDelaySeconds = 0.45;
    private const double DefaultHideDelaySeconds = 0.10;
    private const double DefaultWarmWindowSeconds = 0.30;
    private const double FadeInDurationSeconds = 0.12;
    private const float MinVisibleFadeInOpacity = 0.05f;
    private const float ViewportMargin = 8f;
    private const float TargetGap = 6f;
    private const float PointerBelowOffset = 18f;
    private const float LargeTargetWidthThreshold = 200f;
    private const float LargeTargetHeightThreshold = 80f;

    private enum TooltipState
    {
        Hidden = 0,
        PendingShow = 1,
        Visible = 2,
        Hiding = 3
    }

    private readonly MacTooltip _tooltipControl = new();

    private double _showDelaySeconds = DefaultShowDelaySeconds;
    private double _hideDelaySeconds = DefaultHideDelaySeconds;
    private double _warmWindowSeconds = DefaultWarmWindowSeconds;

    private TooltipState _state = TooltipState.Hidden;
    private MacElement? _activeTarget;
    private string? _activeText;
    private string? _activeShortcut;
    private MacPoint _anchorPoint = MacPoint.Zero;
    private MacRect _tooltipBounds = MacRect.Empty;
    private MacRect _lastViewportBounds = MacRect.Empty;
    private float _opacity;

    private MacElement? _pendingTarget;
    private string? _pendingText;
    private string? _pendingShortcut;
    private MacPoint _pendingPointerPoint = MacPoint.Zero;
    private double _showTimerRemaining;

    private bool _isFadingIn;
    private double _fadeInElapsed;

    private double _hideDuration;
    private double _hideElapsed;
    private float _hideStartOpacity;

    private bool _warmWindowActive;
    private double _warmElapsedByStep;
    private long _warmStartTicks;

    /// <summary>
    /// Initializes a new <see cref="MacTooltipService"/> with default hover show, hide, and warm-transition timings.
    /// </summary>
    public MacTooltipService()
    {
    }

    /// <summary>
    /// Optional internal notification raised by <see cref="MacTooltipService"/> whenever visual state
    /// (<c>true</c>) or timed hover wake scheduling (<c>false</c>) changes.
    /// </summary>
    internal Action<bool>? StateChanged { get; set; }

    /// <summary>
    /// Hover delay in seconds before showing a tooltip when cold (default <c>0.45</c>).
    /// </summary>
    public double ShowDelaySeconds
    {
        get => _showDelaySeconds;
        set => _showDelaySeconds = SanitizeDuration(value, DefaultShowDelaySeconds);
    }

    /// <summary>
    /// Delay / fade-out duration in seconds when moving the pointer away from a tooltip target (default <c>0.10</c>).
    /// </summary>
    public double HideDelaySeconds
    {
        get => _hideDelaySeconds;
        set => _hideDelaySeconds = SanitizeDuration(value, DefaultHideDelaySeconds);
    }

    /// <summary>
    /// Grace window in seconds after a tooltip was visible during which moving to another tooltip target
    /// displays the next tooltip immediately without waiting <see cref="ShowDelaySeconds"/> (default <c>0.30</c>).
    /// </summary>
    public double WarmWindowSeconds
    {
        get => _warmWindowSeconds;
        set => _warmWindowSeconds = SanitizeDuration(value, DefaultWarmWindowSeconds);
    }

    /// <summary>
    /// Indicates whether a tooltip bubble is currently visible (including fade-in and fade-out transitions).
    /// </summary>
    public bool IsTooltipVisible => _state == TooltipState.Visible || _state == TooltipState.Hiding;

    /// <summary>
    /// Visual element currently owning the displayed tooltip, or <see langword="null"/> when hidden.
    /// </summary>
    public MacElement? ActiveTarget => _activeTarget;

    /// <summary>
    /// Text currently displayed by the active tooltip, or <see langword="null"/> when hidden.
    /// </summary>
    public string? ActiveText => _activeText;

    /// <summary>
    /// Optional keyboard shortcut hint displayed by the active tooltip, or <see langword="null"/> when none.
    /// </summary>
    public string? ActiveShortcut => _activeShortcut;

    /// <summary>
    /// Most recently computed tooltip rectangle in window DIP coordinates, or <see cref="MacRect.Empty"/> when hidden.
    /// </summary>
    public MacRect TooltipBounds => _tooltipBounds;

    /// <summary>
    /// Current tooltip render opacity in <c>[0.0..1.0]</c>.
    /// </summary>
    public float Opacity => _opacity;

    /// <summary>
    /// Returns <see langword="true"/> when waiting on a pending hover delay or actively animating fade-in/out opacity,
    /// and <see langword="false"/> when completely idle or steadily visible at full opacity.
    /// </summary>
    public bool HasActiveAnimation =>
        _state == TooltipState.PendingShow ||
        _state == TooltipState.Hiding ||
        (_state == TooltipState.Visible && _isFadingIn);

    /// <summary>
    /// Records the latest host viewport rectangle so preliminary <see cref="TooltipBounds"/> calculations
    /// stay viewport-clamped even prior to the next <see cref="Render"/> pass.
    /// </summary>
    internal void UpdateViewportBounds(MacRect viewportBounds)
    {
        if (IsFiniteNonEmpty(viewportBounds))
            _lastViewportBounds = viewportBounds;
    }

    /// <summary>
    /// Updates hover tooltip state for the hit-tested element at <paramref name="windowPoint"/>.
    /// Walks up the parent chain calling <see cref="MacElement.ResolveTooltipText"/> to locate the nearest tooltip.
    /// </summary>
    /// <param name="hitElement">The deepest visual element under the pointer, or <see langword="null"/> if outside content.</param>
    /// <param name="windowPoint">The pointer position in window DIP coordinates.</param>
    public void OnPointerMoved(MacElement? hitElement, MacPoint windowPoint)
    {
        if (!TryResolveTooltip(hitElement, windowPoint, out MacElement? resolvedTarget, out string? resolvedText, out string? resolvedShortcut) ||
            resolvedTarget == null ||
            string.IsNullOrWhiteSpace(resolvedText))
        {
            HandlePointerMovedOffTooltip();
            return;
        }

        if (_state == TooltipState.Visible)
        {
            if (ReferenceEquals(_activeTarget, resolvedTarget) &&
                string.Equals(_activeText, resolvedText, StringComparison.Ordinal) &&
                string.Equals(_activeShortcut, resolvedShortcut, StringComparison.Ordinal))
            {
                return;
            }

            // Already visible: warm switch immediately to the new target/item.
            ActivateVisible(resolvedTarget, resolvedText!, resolvedShortcut, windowPoint, immediateFullOpacity: true);
            StateChanged?.Invoke(true);
            return;
        }

        if (_state == TooltipState.Hiding)
        {
            if (ReferenceEquals(_activeTarget, resolvedTarget) &&
                string.Equals(_activeText, resolvedText, StringComparison.Ordinal) &&
                string.Equals(_activeShortcut, resolvedShortcut, StringComparison.Ordinal))
            {
                // Pointer returned to the same target before hide completed.
                _state = TooltipState.Visible;
                _opacity = 1f;
                _isFadingIn = false;
                _fadeInElapsed = FadeInDurationSeconds;
                _hideElapsed = 0.0;
                _hideDuration = 0.0;
                _hideStartOpacity = 0f;
                _warmWindowActive = false;
                _warmElapsedByStep = 0.0;
                _warmStartTicks = 0L;
                StateChanged?.Invoke(true);
                return;
            }

            // Moving directly from a fading-out tooltip to a new target is within the warm window.
            ActivateVisible(resolvedTarget, resolvedText!, resolvedShortcut, windowPoint, immediateFullOpacity: true);
            StateChanged?.Invoke(true);
            return;
        }

        if (_state == TooltipState.PendingShow)
        {
            if (ReferenceEquals(_pendingTarget, resolvedTarget) &&
                string.Equals(_pendingText, resolvedText, StringComparison.Ordinal) &&
                string.Equals(_pendingShortcut, resolvedShortcut, StringComparison.Ordinal))
            {
                if (IsFinitePoint(windowPoint))
                    _pendingPointerPoint = windowPoint;
                return;
            }

            ArmPendingOrShowImmediate(resolvedTarget, resolvedText!, resolvedShortcut, windowPoint);
            return;
        }

        // Currently Hidden: check warm window first.
        if (IsWithinWarmWindow())
        {
            ActivateVisible(resolvedTarget, resolvedText!, resolvedShortcut, windowPoint, immediateFullOpacity: true);
            StateChanged?.Invoke(true);
            return;
        }

        _warmWindowActive = false;
        ArmPendingOrShowImmediate(resolvedTarget, resolvedText!, resolvedShortcut, windowPoint);
    }

    /// <summary>
    /// Dismisses any active or pending tooltip cleanly when a pointer button is pressed.
    /// </summary>
    public void OnPointerPressed()
    {
        DismissImmediately(clearWarmWindow: true);
    }

    /// <summary>
    /// Dismisses any active or pending tooltip cleanly when a key is pressed.
    /// </summary>
    public void OnKeyDown()
    {
        DismissImmediately(clearWarmWindow: true);
    }

    /// <summary>
    /// Dismisses any active or pending tooltip cleanly when the host window loses activation or focus.
    /// </summary>
    public void OnWindowDeactivated()
    {
        DismissImmediately(clearWarmWindow: true);
    }

    /// <summary>
    /// Dismisses any active or pending tooltip belonging to <paramref name="element"/> or any of its descendants
    /// when detached from the visual tree or hidden.
    /// </summary>
    /// <param name="element">The element being detached or hidden; ignored if <see langword="null"/>.</param>
    public void OnElementDetached(MacElement element)
    {
        if (element == null)
            return;

        if (_activeTarget != null && IsSelfOrDescendant(_activeTarget, element))
        {
            DismissImmediately(clearWarmWindow: true);
            return;
        }

        if (_pendingTarget != null && IsSelfOrDescendant(_pendingTarget, element))
        {
            ClearPendingState();
            if (_state == TooltipState.PendingShow)
                _state = TooltipState.Hidden;
        }
    }

    /// <summary>
    /// Immediately displays a tooltip for <paramref name="target"/> at full opacity without waiting for
    /// <see cref="ShowDelaySeconds"/>. Passing a <see langword="null"/> target or empty text hides any active tooltip.
    /// </summary>
    /// <param name="target">The visual element that owns the tooltip.</param>
    /// <param name="text">The tooltip text to display.</param>
    /// <param name="shortcut">Optional keyboard shortcut hint rendered alongside <paramref name="text"/>.</param>
    /// <param name="anchorPoint">Optional anchor position in window DIP coordinates; when <see langword="null"/>, defaults to the bottom center of <paramref name="target"/>.</param>
    public void ShowImmediate(
        MacElement target,
        string text,
        string? shortcut = null,
        MacPoint? anchorPoint = null)
    {
        if (target == null || !target.IsEffectivelyVisible || string.IsNullOrWhiteSpace(text))
        {
            Hide();
            return;
        }

        string? normalizedShortcut = string.IsNullOrWhiteSpace(shortcut) ? null : shortcut;
        MacPoint resolvedAnchor;
        if (anchorPoint.HasValue && IsFinitePoint(anchorPoint.Value))
        {
            resolvedAnchor = anchorPoint.Value;
        }
        else
        {
            MacRect bounds = target.GetTransformedBounds();
            resolvedAnchor = IsFiniteNonEmpty(bounds)
                ? new MacPoint(bounds.CenterX, bounds.Bottom)
                : MacPoint.Zero;
        }

        ActivateVisible(target, text, normalizedShortcut, resolvedAnchor, immediateFullOpacity: true);
        StateChanged?.Invoke(true);
    }

    /// <summary>
    /// Immediately hides any active or pending tooltip and clears the warm-transition window.
    /// </summary>
    public void Hide()
    {
        DismissImmediately(clearWarmWindow: true);
    }

    /// <summary>
    /// Immediately dismisses any active or pending tooltip, cancels pending timers and warm-window state,
    /// clears cached viewport bounds, and releases all referenced target elements and theme snapshots.
    /// </summary>
    public void Reset()
    {
        _lastViewportBounds = MacRect.Empty;
        DismissImmediately(clearWarmWindow: true);
    }

    /// <summary>
    /// Advances the hover show timer, smooth fade-in/out opacity transitions, and warm-window elapsed time.
    /// </summary>
    /// <param name="deltaSeconds">Elapsed time in seconds since the previous step; non-positive or non-finite values are ignored.</param>
    /// <returns><see langword="true"/> when visual appearance changed and requires a repaint; otherwise, <see langword="false"/>.</returns>
    public bool Step(double deltaSeconds)
    {
        if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            return false;

        switch (_state)
        {
            case TooltipState.Hidden:
            {
                if (_warmWindowActive)
                {
                    _warmElapsedByStep += deltaSeconds;
                    if (_warmElapsedByStep > _warmWindowSeconds || double.IsNaN(_warmElapsedByStep) || double.IsInfinity(_warmElapsedByStep))
                    {
                        _warmWindowActive = false;
                        _warmElapsedByStep = 0.0;
                        _warmStartTicks = 0L;
                    }
                }
                return false;
            }

            case TooltipState.PendingShow:
            {
                if (_pendingTarget == null || string.IsNullOrWhiteSpace(_pendingText) || !_pendingTarget.IsEffectivelyVisible)
                {
                    ClearPendingState();
                    _state = TooltipState.Hidden;
                    return false;
                }

                _showTimerRemaining -= deltaSeconds;
                if (_showTimerRemaining > 0.0)
                    return false;

                double leftover = -_showTimerRemaining;
                if (double.IsNaN(leftover) || double.IsInfinity(leftover) || leftover < 0.0)
                    leftover = 0.0;

                MacElement target = _pendingTarget;
                string text = _pendingText!;
                string? shortcut = _pendingShortcut;
                MacPoint pointer = _pendingPointerPoint;

                ClearPendingState();

                if (!ShouldAnimateFade())
                {
                    ActivateVisible(target, text, shortcut, pointer, immediateFullOpacity: true);
                }
                else
                {
                    ActivateVisible(target, text, shortcut, pointer, immediateFullOpacity: false);
                    AdvanceFadeIn(leftover);
                }

                return true;
            }

            case TooltipState.Visible:
            {
                if (_activeTarget == null || string.IsNullOrWhiteSpace(_activeText) || !_activeTarget.IsEffectivelyVisible)
                {
                    DismissImmediately(clearWarmWindow: true);
                    return true;
                }

                if (!_isFadingIn)
                    return false;

                float prevOpacity = _opacity;
                AdvanceFadeIn(deltaSeconds);
                return !MathHelper.Approximately(prevOpacity, _opacity) || !_isFadingIn;
            }

            case TooltipState.Hiding:
            {
                if (_activeTarget == null || string.IsNullOrWhiteSpace(_activeText) || !_activeTarget.IsEffectivelyVisible)
                {
                    DismissImmediately(clearWarmWindow: true);
                    return true;
                }

                _hideElapsed += deltaSeconds;
                if (_hideElapsed >= _hideDuration)
                {
                    double excess = _hideElapsed - _hideDuration;
                    CompleteHideAndStartWarmWindow(excess);
                    return true;
                }

                if (!ShouldAnimateFade())
                    return false;

                float t = _hideDuration > 0.0
                    ? MathHelper.Clamp((float)(_hideElapsed / _hideDuration), 0f, 1f)
                    : 1f;
                float eased = (float)EasingCurves.Evaluate(t, MacEasingType.EaseOutCubic);
                float nextOpacity = MathHelper.Clamp(_hideStartOpacity * (1f - eased), 0f, 1f);
                bool changed = !MathHelper.Approximately(_opacity, nextOpacity);
                _opacity = nextOpacity;
                return changed;
            }

            default:
                return false;
        }
    }

    /// <summary>
    /// Returns the delay in seconds until the next tooltip timer or fade tick is needed:
    /// <c>0.0</c> during continuous fade animations, a positive delay while waiting on a hover timer,
    /// or <see langword="null"/> when completely idle (zero idle CPU).
    /// </summary>
    /// <returns>The wake delay in seconds, <c>0.0</c> for continuous animation, or <see langword="null"/> when idle.</returns>
    public double? GetNextWakeDelaySeconds()
    {
        switch (_state)
        {
            case TooltipState.PendingShow:
                return _showTimerRemaining <= 0.0 ? 0.0 : Math.Max(0.001, _showTimerRemaining);

            case TooltipState.Visible:
                return _isFadingIn ? 0.0 : (double?)null;

            case TooltipState.Hiding:
            {
                if (ShouldAnimateFade())
                    return 0.0;
                double remaining = _hideDuration - _hideElapsed;
                return remaining <= 0.0 ? 0.0 : Math.Max(0.001, remaining);
            }

            case TooltipState.Hidden:
            default:
                return null;
        }
    }

    /// <summary>
    /// Computes the viewport-safe tooltip rectangle for a bubble of size <paramref name="tooltipSize"/>
    /// anchored to <paramref name="targetBounds"/> and <paramref name="pointerPoint"/> within
    /// <paramref name="viewportBounds"/>. <see cref="MacTooltipPlacement.Auto"/> prefers placing the tooltip
    /// below the target/cursor, flips above when clipped, and clamps strictly inside
    /// <paramref name="viewportBounds"/> with an 8 DIP margin.
    /// </summary>
    /// <param name="tooltipSize">The measured size of the tooltip bubble in DIPs.</param>
    /// <param name="targetBounds">The bounding rectangle of the target element in window DIP coordinates.</param>
    /// <param name="pointerPoint">The pointer or anchor position in window DIP coordinates.</param>
    /// <param name="viewportBounds">The host viewport rectangle in window DIP coordinates used for flipping and clamping.</param>
    /// <param name="placement">Preferred placement relative to the target (default <see cref="MacTooltipPlacement.Auto"/>).</param>
    /// <returns>The computed viewport-clamped tooltip rectangle in window DIP coordinates.</returns>
    public MacRect ComputePlacement(
        MacSize tooltipSize,
        MacRect targetBounds,
        MacPoint pointerPoint,
        MacRect viewportBounds,
        MacTooltipPlacement placement = MacTooltipPlacement.Auto)
    {
        float w = float.IsNaN(tooltipSize.Width) || float.IsInfinity(tooltipSize.Width)
            ? 0f
            : Math.Max(0f, tooltipSize.Width);
        float h = float.IsNaN(tooltipSize.Height) || float.IsInfinity(tooltipSize.Height)
            ? 0f
            : Math.Max(0f, tooltipSize.Height);

        bool hasViewport = IsFiniteNonEmpty(viewportBounds);
        float minX = 0f;
        float maxX = 0f;
        float minY = 0f;
        float maxY = 0f;

        if (hasViewport)
        {
            float usableW = viewportBounds.Width - ViewportMargin * 2f;
            float usableH = viewportBounds.Height - ViewportMargin * 2f;
            minX = usableW > 0f ? viewportBounds.Left + ViewportMargin : viewportBounds.Left;
            maxX = usableW > 0f ? viewportBounds.Right - ViewportMargin : viewportBounds.Right;
            minY = usableH > 0f ? viewportBounds.Top + ViewportMargin : viewportBounds.Top;
            maxY = usableH > 0f ? viewportBounds.Bottom - ViewportMargin : viewportBounds.Bottom;

            float maxAllowedW = Math.Max(0f, maxX - minX);
            float maxAllowedH = Math.Max(0f, maxY - minY);
            if (w > maxAllowedW)
                w = maxAllowedW;
            if (h > maxAllowedH)
                h = maxAllowedH;
        }

        bool hasTarget = IsFiniteNonEmpty(targetBounds);
        bool pointerValid = !float.IsNaN(pointerPoint.X) && !float.IsInfinity(pointerPoint.X) &&
                            !float.IsNaN(pointerPoint.Y) && !float.IsInfinity(pointerPoint.Y);
        MacPoint safePointer = pointerValid
            ? pointerPoint
            : (hasTarget ? targetBounds.Center : MacPoint.Zero);

        float anchorCenterX = hasTarget
            ? (targetBounds.Width > LargeTargetWidthThreshold &&
               pointerValid &&
               safePointer.X >= targetBounds.Left &&
               safePointer.X <= targetBounds.Right
                ? safePointer.X
                : targetBounds.CenterX)
            : safePointer.X;

        float anchorCenterY = hasTarget
            ? (targetBounds.Height > LargeTargetHeightThreshold &&
               pointerValid &&
               safePointer.Y >= targetBounds.Top &&
               safePointer.Y <= targetBounds.Bottom
                ? safePointer.Y
                : targetBounds.CenterY)
            : safePointer.Y;

        bool usePointerVertical = !hasTarget ||
                                  (targetBounds.Height > LargeTargetHeightThreshold &&
                                   pointerValid &&
                                   targetBounds.Contains(safePointer));
        float belowY = usePointerVertical
            ? safePointer.Y + PointerBelowOffset
            : targetBounds.Bottom + TargetGap;
        float aboveY = usePointerVertical
            ? safePointer.Y - TargetGap - h
            : targetBounds.Top - TargetGap - h;

        bool usePointerHorizontal = !hasTarget ||
                                    (targetBounds.Width > LargeTargetWidthThreshold &&
                                     pointerValid &&
                                     targetBounds.Contains(safePointer));
        float rightX = usePointerHorizontal
            ? safePointer.X + TargetGap * 2f
            : targetBounds.Right + TargetGap;
        float leftX = usePointerHorizontal
            ? safePointer.X - TargetGap - w
            : targetBounds.Left - TargetGap - w;

        float rawX;
        float rawY;

        switch (placement)
        {
            case MacTooltipPlacement.Top:
            {
                rawX = anchorCenterX - w * 0.5f;
                if (hasViewport && aboveY < minY)
                {
                    float spaceAbove = (aboveY + h) - minY;
                    float spaceBelow = maxY - belowY;
                    rawY = (belowY + h <= maxY || spaceBelow > spaceAbove) ? belowY : aboveY;
                }
                else
                {
                    rawY = aboveY;
                }
                break;
            }

            case MacTooltipPlacement.Left:
            {
                rawY = anchorCenterY - h * 0.5f;
                if (hasViewport && leftX < minX)
                {
                    float spaceLeft = (leftX + w) - minX;
                    float spaceRight = maxX - rightX;
                    rawX = (rightX + w <= maxX || spaceRight > spaceLeft) ? rightX : leftX;
                }
                else
                {
                    rawX = leftX;
                }
                break;
            }

            case MacTooltipPlacement.Right:
            {
                rawY = anchorCenterY - h * 0.5f;
                if (hasViewport && rightX + w > maxX)
                {
                    float spaceRight = maxX - rightX;
                    float spaceLeft = (leftX + w) - minX;
                    rawX = (leftX >= minX || spaceLeft > spaceRight) ? leftX : rightX;
                }
                else
                {
                    rawX = rightX;
                }
                break;
            }

            case MacTooltipPlacement.Bottom:
            case MacTooltipPlacement.Auto:
            default:
            {
                rawX = anchorCenterX - w * 0.5f;
                if (hasViewport && belowY + h > maxY)
                {
                    float spaceBelow = maxY - belowY;
                    float spaceAbove = (aboveY + h) - minY;
                    rawY = (aboveY >= minY || spaceAbove > spaceBelow) ? aboveY : belowY;
                }
                else
                {
                    rawY = belowY;
                }
                break;
            }
        }

        if (hasViewport)
        {
            float maxLeft = Math.Max(minX, maxX - w);
            float maxTop = Math.Max(minY, maxY - h);
            rawX = ClampFinite(rawX, minX, maxLeft);
            rawY = ClampFinite(rawY, minY, maxTop);

            if (rawX + w > maxX)
                w = Math.Max(0f, maxX - rawX);
            if (rawY + h > maxY)
                h = Math.Max(0f, maxY - rawY);
        }
        else
        {
            if (float.IsNaN(rawX) || float.IsInfinity(rawX))
                rawX = 0f;
            if (float.IsNaN(rawY) || float.IsInfinity(rawY))
                rawY = 0f;
        }

        return new MacRect(rawX, rawY, w, h);
    }

    /// <summary>
    /// Measures, places, arranges, and renders the managed <see cref="MacTooltip"/> bubble with the current
    /// fade opacity onto <paramref name="canvas"/> when visible.
    /// </summary>
    /// <param name="canvas">The drawing surface to render onto; no-op if <see langword="null"/>.</param>
    /// <param name="viewportBounds">The current window viewport bounds in DIPs used for layout and clamping.</param>
    /// <param name="theme">The theme used to style the tooltip bubble; falls back to the active target's theme or light theme when <see langword="null"/>.</param>
    public void Render(IMacCanvas canvas, MacRect viewportBounds, MacTheme theme)
    {
        if (canvas == null)
            return;

        if (IsFiniteNonEmpty(viewportBounds))
            _lastViewportBounds = viewportBounds;

        if (!IsTooltipVisible || _opacity <= 0.001f || string.IsNullOrWhiteSpace(_activeText))
            return;

        if (_activeTarget != null && !_activeTarget.IsEffectivelyVisible)
        {
            DismissImmediately(clearWarmWindow: true);
            return;
        }

        MacTheme effectiveTheme = theme ?? _activeTarget?.EffectiveTheme ?? MacTheme.Light();
        MacRect placed = PrepareTooltipLayout(viewportBounds, effectiveTheme);
        if (placed.IsEmpty)
            return;

        _tooltipControl.Opacity = _opacity;
        _tooltipControl.Arrange(placed);
        _tooltipControl.Render(canvas);
    }

    private void ArmPendingOrShowImmediate(
        MacElement target,
        string text,
        string? shortcut,
        MacPoint windowPoint)
    {
        if (_showDelaySeconds <= 0.0)
        {
            bool animate = ShouldAnimateFade();
            ActivateVisible(target, text, shortcut, windowPoint, immediateFullOpacity: !animate);
            StateChanged?.Invoke(true);
            return;
        }

        _state = TooltipState.PendingShow;
        _pendingTarget = target;
        _pendingText = text;
        _pendingShortcut = shortcut;
        _pendingPointerPoint = IsFinitePoint(windowPoint) ? windowPoint : MacPoint.Zero;
        _showTimerRemaining = _showDelaySeconds;
        StateChanged?.Invoke(false);
    }

    private void HandlePointerMovedOffTooltip()
    {
        switch (_state)
        {
            case TooltipState.PendingShow:
                ClearPendingState();
                _state = TooltipState.Hidden;
                return;

            case TooltipState.Visible:
                if (_hideDelaySeconds <= 0.0)
                {
                    CompleteHideAndStartWarmWindow(initialWarmElapsed: 0.0);
                    StateChanged?.Invoke(true);
                }
                else
                {
                    _state = TooltipState.Hiding;
                    _isFadingIn = false;
                    _hideDuration = _hideDelaySeconds;
                    _hideElapsed = 0.0;
                    _hideStartOpacity = _opacity;
                    StateChanged?.Invoke(true);
                }
                return;

            case TooltipState.Hiding:
            case TooltipState.Hidden:
            default:
                return;
        }
    }

    private void ActivateVisible(
        MacElement target,
        string text,
        string? shortcut,
        MacPoint anchorPoint,
        bool immediateFullOpacity)
    {
        ClearPendingState();
        _warmWindowActive = false;
        _warmElapsedByStep = 0.0;
        _warmStartTicks = 0L;
        _hideElapsed = 0.0;
        _hideDuration = 0.0;

        _state = TooltipState.Visible;
        _activeTarget = target;
        _activeText = text;
        _activeShortcut = shortcut;
        _anchorPoint = IsFinitePoint(anchorPoint) ? anchorPoint : MacPoint.Zero;

        if (immediateFullOpacity)
        {
            _isFadingIn = false;
            _fadeInElapsed = FadeInDurationSeconds;
            _opacity = 1f;
        }
        else
        {
            _isFadingIn = true;
            _fadeInElapsed = 0.0;
            _opacity = MinVisibleFadeInOpacity;
        }

        MacTheme previewTheme = target.EffectiveTheme;
        PrepareTooltipLayout(_lastViewportBounds, previewTheme);
    }

    private void AdvanceFadeIn(double deltaSeconds)
    {
        if (deltaSeconds > 0.0)
            _fadeInElapsed += deltaSeconds;

        if (_fadeInElapsed >= FadeInDurationSeconds)
        {
            _fadeInElapsed = FadeInDurationSeconds;
            _opacity = 1f;
            _isFadingIn = false;
            return;
        }

        float t = MathHelper.Clamp((float)(_fadeInElapsed / FadeInDurationSeconds), 0f, 1f);
        float eased = (float)EasingCurves.Evaluate(t, MacEasingType.EaseOutCubic);
        _opacity = MathHelper.Clamp(Math.Max(MinVisibleFadeInOpacity, eased), 0f, 1f);
    }

    private void CompleteHideAndStartWarmWindow(double initialWarmElapsed)
    {
        _state = TooltipState.Hidden;
        _activeTarget = null;
        _activeText = null;
        _activeShortcut = null;
        _anchorPoint = MacPoint.Zero;
        _tooltipBounds = MacRect.Empty;
        _opacity = 0f;
        _isFadingIn = false;
        _fadeInElapsed = 0.0;
        _hideElapsed = 0.0;
        _hideDuration = 0.0;
        _hideStartOpacity = 0f;
        ClearPendingState();
        ClearTooltipControlState();

        if (_warmWindowSeconds > 0.0 &&
            !double.IsNaN(initialWarmElapsed) &&
            !double.IsInfinity(initialWarmElapsed) &&
            initialWarmElapsed <= _warmWindowSeconds)
        {
            _warmWindowActive = true;
            _warmElapsedByStep = Math.Max(0.0, initialWarmElapsed);
            _warmStartTicks = Stopwatch.GetTimestamp();
        }
        else
        {
            _warmWindowActive = false;
            _warmElapsedByStep = 0.0;
            _warmStartTicks = 0L;
        }
    }

    private void DismissImmediately(bool clearWarmWindow)
    {
        bool wasVisuallyActive = IsTooltipVisible || _opacity > 0.001f;

        _state = TooltipState.Hidden;
        _activeTarget = null;
        _activeText = null;
        _activeShortcut = null;
        _anchorPoint = MacPoint.Zero;
        _tooltipBounds = MacRect.Empty;
        _opacity = 0f;
        _isFadingIn = false;
        _fadeInElapsed = 0.0;
        _hideElapsed = 0.0;
        _hideDuration = 0.0;
        _hideStartOpacity = 0f;
        ClearPendingState();
        ClearTooltipControlState();

        if (clearWarmWindow)
        {
            _warmWindowActive = false;
            _warmElapsedByStep = 0.0;
            _warmStartTicks = 0L;
        }

        if (wasVisuallyActive)
            StateChanged?.Invoke(true);
    }

    private void ClearPendingState()
    {
        _pendingTarget = null;
        _pendingText = null;
        _pendingShortcut = null;
        _pendingPointerPoint = MacPoint.Zero;
        _showTimerRemaining = 0.0;
    }

    private void ClearTooltipControlState()
    {
        _tooltipControl.Text = string.Empty;
        _tooltipControl.Shortcut = null;
        _tooltipControl.LocalTheme = null;
        _tooltipControl.Opacity = 0f;
    }

    private MacRect PrepareTooltipLayout(MacRect viewportBounds, MacTheme effectiveTheme)
    {
        if (!ReferenceEquals(_tooltipControl.LocalTheme, effectiveTheme))
        {
            _tooltipControl.LocalTheme = effectiveTheme;
            _tooltipControl.InvalidateMeasure();
        }

        _tooltipControl.Text = _activeText ?? string.Empty;
        _tooltipControl.Shortcut = _activeShortcut;

        bool hasViewport = IsFiniteNonEmpty(viewportBounds);
        float maxMeasureW = hasViewport
            ? Math.Max(28f, viewportBounds.Width - ViewportMargin * 2f)
            : float.PositiveInfinity;
        float maxMeasureH = hasViewport
            ? Math.Max(24f, viewportBounds.Height - ViewportMargin * 2f)
            : float.PositiveInfinity;

        MacSize desired = _tooltipControl.Measure(new MacSize(maxMeasureW, maxMeasureH));
        MacRect targetBounds = _activeTarget != null ? _activeTarget.GetTransformedBounds() : MacRect.Empty;
        MacTooltipPlacement placement = _activeTarget?.TooltipPlacement ?? MacTooltipPlacement.Auto;

        MacRect placed = ComputePlacement(desired, targetBounds, _anchorPoint, viewportBounds, placement);
        _tooltipBounds = placed;
        return placed;
    }

    private bool IsWithinWarmWindow()
    {
        if (!_warmWindowActive || _warmWindowSeconds <= 0.0)
            return false;

        double wallElapsed = 0.0;
        if (_warmStartTicks > 0L)
        {
            long now = Stopwatch.GetTimestamp();
            if (now > _warmStartTicks)
                wallElapsed = (now - _warmStartTicks) / (double)Stopwatch.Frequency;
        }

        double elapsed = Math.Max(_warmElapsedByStep, wallElapsed);
        if (elapsed <= _warmWindowSeconds)
            return true;

        _warmWindowActive = false;
        _warmElapsedByStep = 0.0;
        _warmStartTicks = 0L;
        return false;
    }

    private static bool ShouldAnimateFade() =>
        MacConfig.AnimationEnabled && !MacConfig.ReduceMotion;

    private static bool IsFinitePoint(MacPoint point) =>
        !float.IsNaN(point.X) && !float.IsInfinity(point.X) &&
        !float.IsNaN(point.Y) && !float.IsInfinity(point.Y);

    private static float ClampFinite(float value, float min, float max)
    {
        if (float.IsNaN(value) || float.IsNegativeInfinity(value))
            return min;
        if (float.IsPositiveInfinity(value))
            return max;
        return MathHelper.Clamp(value, min, max);
    }

    private static bool IsFiniteNonEmpty(MacRect rect) =>
        !rect.IsEmpty &&
        rect.Width > 0f &&
        rect.Height > 0f &&
        !float.IsNaN(rect.X) && !float.IsInfinity(rect.X) &&
        !float.IsNaN(rect.Y) && !float.IsInfinity(rect.Y) &&
        !float.IsNaN(rect.Width) && !float.IsInfinity(rect.Width) &&
        !float.IsNaN(rect.Height) && !float.IsInfinity(rect.Height) &&
        !float.IsInfinity(rect.Right) && !float.IsInfinity(rect.Bottom);

    private static double SanitizeDuration(double value, double fallback)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return fallback;
        return Math.Max(0.0, value);
    }

    private static bool TryResolveTooltip(
        MacElement? hitElement,
        MacPoint windowPoint,
        out MacElement? target,
        out string? text,
        out string? shortcut)
    {
        MacElement? current = hitElement;
        while (current != null)
        {
            if (current.IsEffectivelyVisible)
            {
                string? resolvedText = current.ResolveTooltipText(windowPoint, out string? resolvedShortcut);
                if (!string.IsNullOrWhiteSpace(resolvedText))
                {
                    target = current;
                    text = resolvedText;
                    shortcut = string.IsNullOrWhiteSpace(resolvedShortcut) ? null : resolvedShortcut;
                    return true;
                }
            }

            current = current.Parent;
        }

        target = null;
        text = null;
        shortcut = null;
        return false;
    }

    private static bool IsSelfOrDescendant(MacElement candidate, MacElement ancestor)
    {
        MacElement? cursor = candidate;
        while (cursor != null)
        {
            if (ReferenceEquals(cursor, ancestor))
                return true;
            cursor = cursor.Parent;
        }

        return false;
    }
}
