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
    private MacElement? _pressedElement;
    private int _captureGeneration;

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
    public MacDragDropManager? DragDropManager { get; set; }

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

    private void CancelCaptureInternal(bool cancelDrag)
    {
        _captureGeneration++;

        MacElement? captured = CapturedElement;
        MacElement? pressed = _pressedElement;

        // Clear fields BEFORE invoking callbacks so re-entrant calls observe clean state.
        CapturedElement = null;
        _pressedElement = null;

        if (cancelDrag)
            DragDropManager?.CancelDrag();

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
            var exitArgs = new MacPointerEventArgs(new MacPoint(-1f, -1f));
            for (int i = 0; i < _hoveredChain.Count; i++)
            {
                MacElement elem = _hoveredChain[i];
                if (elem.IsHovered)
                {
                    elem.IsHovered = false;
                    elem.OnPointerExited(exitArgs);
                    elem.InvalidateVisual();
                }
            }

            _hoveredChain.Clear();
            HoveredElement = null;
        }

        SetCursor(MacCursorType.Arrow);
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

        MacElement? hit = CapturedElement ?? root.HitTest(args.Position);
        UpdateHoverChain(hit, args);

        if (CapturedElement != null)
        {
            CapturedElement.OnPointerMoved(args);
            if (CapturedElement != null &&
                (!IsAttachedToRoot(CapturedElement, root) || !IsEffectivelyEnabled(CapturedElement)))
            {
                CancelCapture();
                MacElement? refreshedHit = root.HitTest(args.Position);
                UpdateHoverChain(refreshedHit, args);
                UpdateCursor(refreshedHit);
                return;
            }

            UpdateCursor(CapturedElement);
            return;
        }

        MacElement? current = hit;
        while (current != null && !args.Handled)
        {
            if (IsEffectivelyEnabled(current))
                current.OnPointerMoved(args);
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

        MacElement? hit = root.HitTest(args.Position);
        UpdateHoverChain(hit, args);

        if (focusManager != null)
        {
            MacElement? focusTarget = FindFocusableAncestor(hit);
            focusManager.SetFocus(focusTarget, fromPointer: true);
        }

        if (hit == null)
        {
            if (_pressedElement != null)
            {
                _pressedElement.IsPressed = false;
                _pressedElement.InvalidateVisual();
                _pressedElement = null;
            }

            CapturedElement = null;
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
                current.IsPressed = true;
                current.InvalidateVisual();
                current.OnPointerPressed(args);

                if (args.Handled)
                {
                    handler = current;
                    break;
                }

                current.IsPressed = false;
                current.InvalidateVisual();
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

        if (handler == null && IsEffectivelyEnabled(hit))
        {
            handler = hit;
            handler.IsPressed = true;
            handler.InvalidateVisual();
        }

        if (_pressedElement != null && !ReferenceEquals(_pressedElement, handler))
        {
            _pressedElement.IsPressed = false;
            _pressedElement.InvalidateVisual();
        }

        if (handler != null && (!IsAttachedToRoot(handler, root) || !IsEffectivelyEnabled(handler)))
        {
            handler.IsPressed = false;
            handler.InvalidateVisual();
            handler = null;
        }

        _pressedElement = handler;
        CapturedElement = args.Button == MacPointerButton.Left ? handler : null;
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

        MacElement? captured = CapturedElement;
        MacElement? pressed = _pressedElement;

        CapturedElement = null;
        _pressedElement = null;

        if (pressed != null)
        {
            pressed.IsPressed = false;
            pressed.InvalidateVisual();
        }

        MacElement? target = captured ?? root.HitTest(args.Position);
        MacElement? current = target;
        while (current != null && !args.Handled)
        {
            if (IsEffectivelyEnabled(current))
                current.OnPointerReleased(args);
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

        var exitArgs = new MacPointerEventArgs(new MacPoint(-1f, -1f));
        for (int i = 0; i < _hoveredChain.Count; i++)
        {
            MacElement elem = _hoveredChain[i];
            elem.IsHovered = false;
            elem.OnPointerExited(exitArgs);
            elem.InvalidateVisual();
        }

        _hoveredChain.Clear();
        HoveredElement = null;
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
                current.OnScrollWheel(args);
            current = current.Parent;
        }
    }

    private void UpdateHoverChain(MacElement? hit, MacPointerEventArgs args)
    {
        var newChain = new List<MacElement>();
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
            {
                oldElem.IsHovered = false;
                oldElem.OnPointerExited(args);
                oldElem.InvalidateVisual();
            }
        }

        for (int i = 0; i < newChain.Count; i++)
        {
            MacElement newElem = newChain[i];
            if (!_hoveredChain.Contains(newElem))
            {
                newElem.IsHovered = true;
                newElem.OnPointerEntered(args);
                newElem.InvalidateVisual();
            }
        }

        _hoveredChain.Clear();
        _hoveredChain.AddRange(newChain);
        HoveredElement = newChain.Count > 0 ? newChain[0] : null;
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
