using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Input;

/// <summary>
/// Routes pointer movement, hover chains, button press/release capture, cursor resolution,
/// and scroll wheel events across the MacUI.Sharp visual tree.
/// </summary>
public sealed class PointerRouter
{
    private readonly List<MacElement> _hoveredChain = new();
    private readonly List<MacElement> _hoverNewChainScratch = new();
    private readonly List<MacElement> _hoverExitScratch = new();
    private readonly List<MacElement> _hoverEnterScratch = new();
    private bool _isUpdatingHover;
    private int _hoverGeneration;
    private MacElement? _pressedElement;
    private MacPointerButton _pressedButton = MacPointerButton.None;
    private int _captureGeneration;
    private MacDragDropManager? _dragDropManager;
    private bool _isCancellingCapture;

    /// <summary>
    /// Innermost element currently under the pointer.
    /// </summary>
    public MacElement? HoveredElement { get; private set; }

    /// <summary>
    /// Element that currently holds pointer capture (for example during button press, slider drag, or pane resize).
    /// </summary>
    public MacElement? CapturedElement { get; private set; }

    /// <summary>
    /// Most recently observed pointer coordinates in window DIP space.
    /// </summary>
    public MacPoint LastPointerPosition { get; private set; } = MacPoint.Zero;

    /// <summary>
    /// Optional drag-and-drop session coordinator synchronized during pointer moves, releases, and capture loss.
    /// </summary>
    public MacDragDropManager? DragDropManager
    {
        get => _dragDropManager;
        set
        {
            if (ReferenceEquals(_dragDropManager, value))
                return;

            if (_dragDropManager != null && ReferenceEquals(_dragDropManager.AttachedPointerRouter, this))
                _dragDropManager.AttachedPointerRouter = null;

            _dragDropManager = value;

            if (_dragDropManager != null)
                _dragDropManager.AttachedPointerRouter = this;
        }
    }

    /// <summary>
    /// Resolved cursor icon for the current pointer target.
    /// </summary>
    public MacCursorType CurrentCursor { get; private set; } = MacCursorType.Arrow;

    /// <summary>
    /// Raised whenever <see cref="CurrentCursor"/> changes.
    /// </summary>
    public event Action<MacCursorType>? CursorChanged;

    /// <summary>
    /// Forcefully cancels active pointer capture and pressed state (for example when OS capture is lost,
    /// a modal overlay opens, or the captured element is detached or disabled), invokes
    /// <see cref="MacElement.OnPointerCaptureLost"/>, cancels any active drag session, clears hover states,
    /// and resets the cursor to <see cref="MacCursorType.Arrow"/>.
    /// </summary>
    public void CancelCapture()
    {
        CancelCaptureInternal(cancelDrag: true);
    }

    internal void CancelCaptureInternal(bool cancelDrag)
    {
        if (_isCancellingCapture)
            return;

        _isCancellingCapture = true;
        try
        {
            _captureGeneration++;
            _hoverGeneration++;

            MacElement? captured = CapturedElement;
            MacElement? pressed = _pressedElement;

            // Clear fields BEFORE invoking callbacks so re-entrant calls observe clean state.
            CapturedElement = null;
            _pressedElement = null;
            _pressedButton = MacPointerButton.None;

            if (cancelDrag)
                _dragDropManager?.CancelDrag();

            if (captured != null)
            {
                if (captured.IsPressed)
                    captured.IsPressed = false;
                captured.OnPointerCaptureLost();
                captured.InvalidateVisual();
            }

            if (pressed != null && !ReferenceEquals(pressed, captured))
            {
                if (pressed.IsPressed)
                    pressed.IsPressed = false;
                pressed.OnPointerCaptureLost();
                pressed.InvalidateVisual();
            }

            if (_hoveredChain.Count > 0 || HoveredElement != null)
            {
                MacElement[] toExit = _hoveredChain.ToArray();
                _hoveredChain.Clear();
                HoveredElement = null;

                var exitArgs = new MacPointerEventArgs(new MacPoint(-1f, -1f));
                for (int i = 0; i < toExit.Length; i++)
                {
                    MacElement elem = toExit[i];
                    if (elem.IsHovered)
                    {
                        elem.IsHovered = false;
                        MacPointerEventArgs localArgs = ToElementArgs(elem, exitArgs);
                        elem.OnPointerExited(localArgs);
                        if (!ReferenceEquals(localArgs, exitArgs))
                            exitArgs.Handled = localArgs.Handled;
                        elem.InvalidateVisual();
                    }
                }
            }

            SetCursor(MacCursorType.Arrow);
        }
        finally
        {
            _isCancellingCapture = false;
        }
    }

    private void ReleaseActiveCapture()
    {
        MacElement? previousCaptured = CapturedElement;
        if (previousCaptured == null)
            return;

        bool wasPressed = ReferenceEquals(_pressedElement, previousCaptured);
        CapturedElement = null;
        if (wasPressed)
        {
            _pressedElement = null;
            _pressedButton = MacPointerButton.None;
        }

        if (previousCaptured.IsPressed)
            previousCaptured.IsPressed = false;
        previousCaptured.OnPointerCaptureLost();
        previousCaptured.InvalidateVisual();
    }

    /// <summary>
    /// Routes a pointer move event, updating hover enter/exit states, active drag sessions, and cursor type.
    /// </summary>
    public void RouteMove(MacElement root, MacPointerEventArgs args)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (args == null)
            throw new ArgumentNullException(nameof(args));

        LastPointerPosition = args.Position;

        MacDragDropManager? drag = DragDropManager;
        if (drag != null)
        {
            if (!drag.IsDragging && drag.HasPendingDrag)
            {
                if (drag.TryPromotePendingDrag(root, args.Position, args.Modifiers))
                {
                    // Release element capture cleanly without cancelling the newly promoted drag session.
                    CancelCaptureInternal(cancelDrag: false);
                    SetCursor(drag.CurrentEffects != MacDragDropEffects.None ? MacCursorType.Hand : MacCursorType.Arrow);
                    return;
                }
            }

            if (drag.IsDragging)
            {
                MacDragDropEffects effect = drag.UpdateDrag(root, args.Position, args.Modifiers);
                SetCursor(effect != MacDragDropEffects.None ? MacCursorType.Hand : MacCursorType.Arrow);
                return;
            }
        }

        if (CapturedElement != null &&
            (!IsAttachedToRoot(CapturedElement, root) || !IsEffectivelyEnabled(CapturedElement)))
        {
            CancelCapture();
        }

        if (CapturedElement != null)
        {
            // While captured, reflect hover accurately based on whether the pointer is inside
            // CapturedElement's bounds rather than forcing IsHovered = true when dragged outside.
            MacElement? hoverTarget = IsPointInsideCapturedElement(CapturedElement, args.Position)
                ? CapturedElement
                : null;
            UpdateHoverChain(hoverTarget, args);

            // Re-check CapturedElement in case OnPointerExited/OnPointerEntered cancelled capture.
            MacElement? capturedTarget = CapturedElement;
            if (capturedTarget == null)
                return;

            MacPointerEventArgs capturedArgs = ToElementArgs(capturedTarget, args);
            capturedTarget.OnPointerMoved(capturedArgs);
            if (!ReferenceEquals(capturedArgs, args))
                args.Handled = capturedArgs.Handled;

            if (CapturedElement != null &&
                (!IsAttachedToRoot(CapturedElement, root) || !IsEffectivelyEnabled(CapturedElement)))
            {
                CancelCapture();
                MacElement? refreshedHit = root.HitTest(args.Position);
                UpdateHoverChain(refreshedHit, args);
                UpdateCursor(refreshedHit);
                return;
            }

            if (CapturedElement != null)
                UpdateCursor(CapturedElement);
            return;
        }

        MacElement? hit = root.HitTest(args.Position);
        UpdateHoverChain(hit, args);

        MacElement? current = hit;
        while (current != null && !args.Handled)
        {
            if (IsEffectivelyEnabled(current))
            {
                MacPointerEventArgs localArgs = ToElementArgs(current, args);
                current.OnPointerMoved(localArgs);
                if (!ReferenceEquals(localArgs, args))
                    args.Handled = localArgs.Handled;
            }
            current = current.Parent;
        }

        UpdateCursor(hit);
    }

    /// <summary>
    /// Routes a pointer button press, updating capture and bubbling through the hit chain.
    /// </summary>
    public void RoutePress(MacElement root, MacPointerEventArgs args)
    {
        RoutePress(root, args, null);
    }

    /// <summary>
    /// Routes a pointer button press and optionally updates keyboard focus via <paramref name="focusManager"/>.
    /// </summary>
    public void RoutePress(MacElement root, MacPointerEventArgs args, FocusManager? focusManager)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (args == null)
            throw new ArgumentNullException(nameof(args));

        LastPointerPosition = args.Position;

        if (DragDropManager != null && DragDropManager.IsDragging)
            DragDropManager.CancelDrag();

        if (CapturedElement != null &&
            (!IsAttachedToRoot(CapturedElement, root) || !IsEffectivelyEnabled(CapturedElement)))
        {
            CancelCapture();
        }

        // If any prior element still holds pointer capture (for example, a right-click arriving
        // mid-drag or a new press after a missed OS release), invoke OnPointerCaptureLost cleanly
        // before clearing capture so dragging controls never remain stuck.
        if (CapturedElement != null)
        {
            ReleaseActiveCapture();
        }

        MacElement? hit = root.HitTest(args.Position);
        UpdateHoverChain(hit, args);

        if (focusManager != null)
        {
            MacElement? focusTarget = FindFocusableAncestor(hit);
            focusManager.SetFocus(focusTarget, fromPointer: true);
        }

        if (hit != null && !IsAttachedToRoot(hit, root))
        {
            hit = root.HitTest(args.Position);
        }

        if (hit == null)
        {
            if (CapturedElement != null)
            {
                ReleaseActiveCapture();
            }

            if (_pressedElement != null)
            {
                if (_pressedElement.IsPressed)
                {
                    _pressedElement.IsPressed = false;
                    _pressedElement.InvalidateVisual();
                }

                _pressedElement = null;
                _pressedButton = MacPointerButton.None;
            }

            UpdateCursor(null);
            return;
        }

        int captureGeneration = _captureGeneration;
        MacElement? handler = null;
        MacElement? current = hit;
        while (current != null && !args.Handled)
        {
            if (IsEffectivelyEnabled(current))
            {
                // Avoid calling InvalidateVisual() on non-handling containers (such as MacWindowRoot
                // or MacStackPanel) so unhandled clicks never mark the entire window full-dirty.
                bool previousPressed = current.IsPressed;
                current.IsPressed = true;
                MacPointerEventArgs localArgs = ToElementArgs(current, args);
                current.OnPointerPressed(localArgs);
                if (!ReferenceEquals(localArgs, args))
                    args.Handled = localArgs.Handled;

                if (args.Handled)
                {
                    handler = current;
                    if (!previousPressed && current.IsPressed)
                        current.InvalidateVisual();
                    break;
                }

                current.IsPressed = previousPressed;
            }

            current = current.Parent;
        }

        if (_captureGeneration != captureGeneration)
        {
            if (handler != null && handler.IsPressed)
            {
                handler.IsPressed = false;
                handler.InvalidateVisual();
            }

            return;
        }

        if (_pressedElement != null && !ReferenceEquals(_pressedElement, handler))
        {
            if (_pressedElement.IsPressed)
            {
                _pressedElement.IsPressed = false;
                _pressedElement.InvalidateVisual();
            }
        }

        if (handler != null && (!IsAttachedToRoot(handler, root) || !IsEffectivelyEnabled(handler)))
        {
            if (handler.IsPressed)
            {
                handler.IsPressed = false;
                handler.InvalidateVisual();
            }
            handler = null;
        }

        MacElement? nextCaptured = args.Button == MacPointerButton.Left ? handler : null;
        if (CapturedElement != null && !ReferenceEquals(CapturedElement, nextCaptured))
        {
            ReleaseActiveCapture();
        }

        _pressedElement = handler;
        _pressedButton = handler != null ? args.Button : MacPointerButton.None;
        CapturedElement = nextCaptured;
        UpdateCursor(handler ?? hit);
    }

    /// <summary>
    /// Routes a pointer button release and releases active pointer capture.
    /// </summary>
    public void RouteRelease(MacElement root, MacPointerEventArgs args)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (args == null)
            throw new ArgumentNullException(nameof(args));

        LastPointerPosition = args.Position;

        MacDragDropManager? drag = DragDropManager;
        if (drag != null)
        {
            if (drag.IsDragging)
            {
                drag.CompleteDrop(root, args.Position, args.Modifiers);
                if (CapturedElement != null || _pressedElement != null)
                    CancelCaptureInternal(cancelDrag: false);
                MacElement? afterDropHit = root.HitTest(args.Position);
                UpdateHoverChain(afterDropHit, args);
                UpdateCursor(afterDropHit);
                return;
            }

            if (drag.HasPendingDrag)
            {
                drag.CancelPendingDrag();
            }
        }

        if (CapturedElement != null &&
            (!IsAttachedToRoot(CapturedElement, root) || !IsEffectivelyEnabled(CapturedElement)))
        {
            CancelCapture();
            MacElement? postCancelHit = root.HitTest(args.Position);
            UpdateHoverChain(postCancelHit, args);
            UpdateCursor(postCancelHit);
            return;
        }

        // Ignore mismatched button releases (e.g., releasing Right while Left holds drag capture)
        // so active press/capture state is not disrupted and unrelated elements never get orphan releases.
        if (_pressedElement != null &&
            _pressedButton != MacPointerButton.None &&
            args.Button != MacPointerButton.None &&
            args.Button != _pressedButton)
        {
            if (CapturedElement == null)
            {
                MacElement? unchangedHit = root.HitTest(args.Position);
                UpdateHoverChain(unchangedHit, args);
                UpdateCursor(unchangedHit);
            }
            return;
        }

        MacElement? captured = CapturedElement;
        MacElement? pressed = _pressedElement;

        CapturedElement = null;
        _pressedElement = null;
        _pressedButton = MacPointerButton.None;

        if (pressed != null && pressed.IsPressed)
        {
            pressed.IsPressed = false;
            pressed.InvalidateVisual();
        }

        // Route release to the captured element (left-button press/drag) or the element that handled
        // the non-left press if still attached and enabled, avoiding orphan releases on unrelated elements.
        MacElement? target = null;
        if (captured != null)
        {
            target = captured;
        }
        else if (pressed != null && IsAttachedToRoot(pressed, root) && IsEffectivelyEnabled(pressed))
        {
            target = pressed;
        }

        MacElement? current = target;
        while (current != null && !args.Handled)
        {
            if (IsEffectivelyEnabled(current))
            {
                MacPointerEventArgs localArgs = ToElementArgs(current, args);
                current.OnPointerReleased(localArgs);
                if (!ReferenceEquals(localArgs, args))
                    args.Handled = localArgs.Handled;
            }
            current = current.Parent;
        }

        MacElement? newHit = root.HitTest(args.Position);
        UpdateHoverChain(newHit, args);
        UpdateCursor(newHit);
    }

    /// <summary>
    /// Clears hover state when the pointer leaves the host window client area.
    /// </summary>
    public void RouteExit(MacElement? root = null)
    {
        if (CapturedElement != null || (DragDropManager?.IsDragging == true))
            return;

        if (_hoveredChain.Count > 0 || HoveredElement != null)
        {
            _hoverGeneration++;
            MacElement[] toExit = _hoveredChain.ToArray();
            _hoveredChain.Clear();
            HoveredElement = null;

            var exitArgs = new MacPointerEventArgs(new MacPoint(-1f, -1f));
            for (int i = 0; i < toExit.Length; i++)
            {
                MacElement elem = toExit[i];
                if (elem.IsHovered)
                {
                    elem.IsHovered = false;
                    MacPointerEventArgs localArgs = ToElementArgs(elem, exitArgs);
                    elem.OnPointerExited(localArgs);
                    if (!ReferenceEquals(localArgs, exitArgs))
                        exitArgs.Handled = localArgs.Handled;
                    elem.InvalidateVisual();
                }
            }
        }

        SetCursor(MacCursorType.Arrow);
    }

    /// <summary>
    /// Routes a mouse wheel or trackpad scroll event starting at the hit element and bubbling upward.
    /// </summary>
    public void RouteScroll(MacElement root, MacScrollEventArgs args)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (args == null)
            throw new ArgumentNullException(nameof(args));

        MacElement? current = root.HitTest(args.Position);
        while (current != null && !args.Handled)
        {
            if (IsEffectivelyEnabled(current))
            {
                MacScrollEventArgs localArgs = ToElementScrollArgs(current, args);
                current.OnScrollWheel(localArgs);
                if (!ReferenceEquals(localArgs, args))
                    args.Handled = localArgs.Handled;
            }
            current = current.Parent;
        }
    }

    private void UpdateHoverChain(MacElement? hit, MacPointerEventArgs args)
    {
        int generation = ++_hoverGeneration;
        int captureGeneration = _captureGeneration;

        bool useSharedScratch = !_isUpdatingHover;
        List<MacElement> newChain = useSharedScratch ? _hoverNewChainScratch : new List<MacElement>();
        List<MacElement> toExit = useSharedScratch ? _hoverExitScratch : new List<MacElement>();
        List<MacElement> toEnter = useSharedScratch ? _hoverEnterScratch : new List<MacElement>();

        if (useSharedScratch)
            _isUpdatingHover = true;

        try
        {
            newChain.Clear();
            toExit.Clear();
            toEnter.Clear();

            MacElement? current = hit;
            while (current != null)
            {
                if (IsEffectivelyEnabled(current))
                    newChain.Add(current);
                current = current.Parent;
            }

            for (int i = 0; i < _hoveredChain.Count; i++)
            {
                MacElement oldElem = _hoveredChain[i];
                if (!newChain.Contains(oldElem))
                    toExit.Add(oldElem);
            }

            for (int i = 0; i < newChain.Count; i++)
            {
                MacElement newElem = newChain[i];
                if (!_hoveredChain.Contains(newElem))
                    toEnter.Add(newElem);
            }

            // Fast path: hover membership unchanged (avoids unnecessary callbacks & list churn).
            if (toExit.Count == 0 && toEnter.Count == 0)
            {
                if (_hoveredChain.Count != newChain.Count ||
                    (newChain.Count > 0 && !ReferenceEquals(_hoveredChain[0], newChain[0])))
                {
                    _hoveredChain.Clear();
                    _hoveredChain.AddRange(newChain);
                }

                HoveredElement = _hoveredChain.Count > 0 ? _hoveredChain[0] : null;
                return;
            }

            for (int i = 0; i < toExit.Count; i++)
            {
                MacElement oldElem = toExit[i];
                if (oldElem.IsHovered)
                {
                    oldElem.IsHovered = false;
                    MacPointerEventArgs localArgs = ToElementArgs(oldElem, args);
                    oldElem.OnPointerExited(localArgs);
                    if (!ReferenceEquals(localArgs, args))
                        args.Handled = localArgs.Handled;
                    oldElem.InvalidateVisual();
                }

                // Abort immediately if an exit handler triggered CancelCapture() or re-entrant hover change.
                if (_hoverGeneration != generation || _captureGeneration != captureGeneration)
                    return;
            }

            _hoveredChain.Clear();
            _hoveredChain.AddRange(newChain);
            HoveredElement = newChain.Count > 0 ? newChain[0] : null;

            for (int i = 0; i < toEnter.Count; i++)
            {
                MacElement newElem = toEnter[i];
                if (!newElem.IsHovered)
                {
                    newElem.IsHovered = true;
                    MacPointerEventArgs localArgs = ToElementArgs(newElem, args);
                    newElem.OnPointerEntered(localArgs);
                    if (!ReferenceEquals(localArgs, args))
                        args.Handled = localArgs.Handled;
                    newElem.InvalidateVisual();
                }

                // Abort immediately if an enter handler triggered CancelCapture() or re-entrant hover change.
                if (_hoverGeneration != generation || _captureGeneration != captureGeneration)
                    return;
            }
        }
        finally
        {
            newChain.Clear();
            toExit.Clear();
            toEnter.Clear();
            if (useSharedScratch)
                _isUpdatingHover = false;
        }
    }

    private static MacPointerEventArgs ToElementArgs(MacElement target, MacPointerEventArgs windowArgs)
    {
        if (!target.HasTransformInAncestorChain)
            return windowArgs;

        return new MacPointerEventArgs(
            target.PointFromWindow(windowArgs.Position),
            windowArgs.Button,
            windowArgs.Modifiers,
            windowArgs.ClickCount)
        {
            Handled = windowArgs.Handled
        };
    }

    private static MacScrollEventArgs ToElementScrollArgs(MacElement target, MacScrollEventArgs windowArgs)
    {
        if (!target.HasTransformInAncestorChain)
            return windowArgs;

        return new MacScrollEventArgs(
            target.PointFromWindow(windowArgs.Position),
            windowArgs.DeltaX,
            windowArgs.DeltaY,
            windowArgs.Modifiers,
            windowArgs.IsPrecisionTouchpad)
        {
            Handled = windowArgs.Handled
        };
    }

    private static bool IsPointInsideCapturedElement(MacElement captured, MacPoint windowPosition)
    {
        if (!captured.IsVisible || captured.Bounds.IsEmpty)
            return false;

        return captured.Bounds.Contains(captured.PointFromWindow(windowPosition));
    }

    private void UpdateCursor(MacElement? target)
    {
        MacCursorType resolved = MacCursorType.Arrow;
        MacElement? current = target;
        while (current != null)
        {
            if (IsEffectivelyEnabled(current) && current.Cursor != MacCursorType.Arrow)
            {
                resolved = current.Cursor;
                break;
            }

            current = current.Parent;
        }

        SetCursor(resolved);
    }

    private void SetCursor(MacCursorType cursor)
    {
        if (CurrentCursor == cursor)
            return;

        CurrentCursor = cursor;
        CursorChanged?.Invoke(cursor);
    }

    private static MacElement? FindFocusableAncestor(MacElement? start)
    {
        MacElement? current = start;
        while (current != null)
        {
            if (current.IsFocusable && IsEffectivelyEnabled(current))
                return current;
            current = current.Parent;
        }

        return null;
    }

    private static bool IsEffectivelyEnabled(MacElement element) => element.IsEffectivelyEnabled;

    private static bool IsAttachedToRoot(MacElement element, MacElement root)
    {
        MacElement? current = element;
        while (current != null)
        {
            if (ReferenceEquals(current, root))
                return true;
            current = current.Parent;
        }

        return false;
    }
}
