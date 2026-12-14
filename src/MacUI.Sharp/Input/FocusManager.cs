using MacUI.Sharp.Core;

namespace MacUI.Sharp.Input;

/// <summary>
/// Manages keyboard focus and Tab / Shift+Tab navigation across a MacUI.Sharp visual tree.
/// </summary>
public sealed class FocusManager
{
    /// <summary>
    /// Currently focused element, or null if no element has keyboard focus.
    /// </summary>
    public MacElement? FocusedElement { get; private set; }

    /// <summary>
    /// Raised when focus moves from the previous element to the new element.
    /// </summary>
    public event Action<MacElement?, MacElement?>? FocusChanged;

    /// <summary>
    /// Moves keyboard focus to <paramref name="element"/>, or clears focus when null.
    /// </summary>
    public bool SetFocus(MacElement? element)
    {
        if (element != null && !IsEffectivelyFocusable(element))
            return false;

        if (ReferenceEquals(FocusedElement, element))
            return true;

        MacElement? previous = FocusedElement;
        if (previous != null)
        {
            previous.IsFocused = false;
            previous.OnFocusChanged(false);
            previous.InvalidateVisual();
        }

        FocusedElement = element;

        if (element != null)
        {
            element.IsFocused = true;
            element.OnFocusChanged(true);
            element.InvalidateVisual();
        }

        FocusChanged?.Invoke(previous, element);
        return true;
    }

    /// <summary>
    /// Clears keyboard focus from the active element.
    /// </summary>
    public void ClearFocus()
    {
        SetFocus(null);
    }

    /// <summary>
    /// Verifies that <see cref="FocusedElement"/> is still attached to <paramref name="root"/>,
    /// visible, focusable, and effectively enabled. Clears focus cleanly and returns <see langword="false"/>
    /// when no valid focused element remains.
    /// </summary>
    public bool ValidateFocus(MacElement root)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        MacElement? focused = FocusedElement;
        if (focused == null)
            return false;

        if (!focused.IsFocused || !IsAttachedToRoot(focused, root) || !IsEffectivelyFocusable(focused))
        {
            ClearFocus();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Advances keyboard focus to the next focusable element in visual tree order.
    /// </summary>
    public MacElement? FocusNext(MacElement root)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        List<MacElement> focusables = CollectFocusables(root);
        if (focusables.Count == 0)
        {
            ClearFocus();
            return null;
        }

        int currentIndex = FocusedElement != null ? focusables.IndexOf(FocusedElement) : -1;
        int nextIndex = currentIndex < 0 ? 0 : (currentIndex + 1) % focusables.Count;
        MacElement next = focusables[nextIndex];
        SetFocus(next);
        return next;
    }

    /// <summary>
    /// Moves keyboard focus to the previous focusable element in visual tree order.
    /// </summary>
    public MacElement? FocusPrevious(MacElement root)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        List<MacElement> focusables = CollectFocusables(root);
        if (focusables.Count == 0)
        {
            ClearFocus();
            return null;
        }

        int currentIndex = FocusedElement != null ? focusables.IndexOf(FocusedElement) : -1;
        int prevIndex = currentIndex < 0
            ? focusables.Count - 1
            : (currentIndex - 1 + focusables.Count) % focusables.Count;

        MacElement prev = focusables[prevIndex];
        SetFocus(prev);
        return prev;
    }

    private static List<MacElement> CollectFocusables(MacElement root)
    {
        var result = new List<MacElement>();
        foreach (MacElement element in root.WalkVisualTree())
        {
            if (IsEffectivelyFocusable(element))
            {
                result.Add(element);
            }
        }

        return result;
    }

    private static bool IsEffectivelyFocusable(MacElement element) =>
        element.IsFocusable && element.IsEffectivelyEnabled;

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
