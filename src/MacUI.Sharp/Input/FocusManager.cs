using MacUI.Sharp.Core;

namespace MacUI.Sharp.Input;

/// <summary>
/// Optional interface implemented by scrollable ancestor containers (such as <c>MacScrollViewer</c>)
/// so <see cref="FocusManager"/> automatically brings newly focused descendants into view.
/// </summary>
public interface IMacScrollIntoViewHost
{
    void ScrollElementIntoView(MacElement element);
}

/// <summary>
/// Manages keyboard focus, <see cref="MacElement.TabIndex"/> / <see cref="MacElement.IsTabStop"/> traversal,
/// <c>:focus-visible</c> tracking, nested overlay focus restoration, and scroll-into-view notifications
/// across a MacUI.Sharp visual tree.
/// </summary>
public sealed class FocusManager
{
    private readonly struct FocusableEntry
    {
        public FocusableEntry(MacElement element, int tabIndex, int treeOrder)
        {
            Element = element;
            TabIndex = tabIndex;
            TreeOrder = treeOrder;
        }

        public MacElement Element { get; }
        public int TabIndex { get; }
        public int TreeOrder { get; }
    }

    private readonly struct SavedFocusEntry
    {
        public SavedFocusEntry(WeakReference<MacElement>? elementRef, bool wasKeyboardFocus)
        {
            ElementRef = elementRef;
            WasKeyboardFocus = wasKeyboardFocus;
        }

        public WeakReference<MacElement>? ElementRef { get; }
        public bool WasKeyboardFocus { get; }
    }

    private readonly Stack<SavedFocusEntry> _savedFocusStack = new();
    private int _focusRevision;
    private int _focusEventRevision;

    /// <summary>
    /// Currently focused element, or null if no element has keyboard focus.
    /// </summary>
    public MacElement? FocusedElement { get; private set; }

    /// <summary>
    /// Indicates whether the current focus state was established via keyboard navigation or programmatic
    /// focus (<see langword="true"/>) rather than pointer click (<see langword="false"/>),
    /// enabling <c>:focus-visible</c> styling in controls and <see cref="MacElement.DrawFocusRing"/>.
    /// </summary>
    public bool IsKeyboardFocusActive { get; private set; }

    /// <summary>
    /// Number of saved focus entries currently stored on the focus restoration stack.
    /// </summary>
    public int SavedFocusDepth => _savedFocusStack.Count;

    /// <summary>
    /// Optional callback invoked whenever a non-null element receives focus so scrollable containers
    /// can scroll the focused element into view.
    /// </summary>
    public Action<MacElement>? ScrollElementIntoViewCallback { get; set; }

    /// <summary>
    /// Raised when focus moves from the previous element to the new element.
    /// </summary>
    public event Action<MacElement?, MacElement?>? FocusChanged;

    /// <summary>
    /// Raised whenever a non-null element acquires focus and should be scrolled into view if inside a scroll viewport.
    /// </summary>
    public event Action<MacElement>? FocusScrollRequested;

    /// <summary>
    /// Moves keyboard focus to <paramref name="element"/>, or clears focus when null.
    /// Sets <see cref="IsKeyboardFocusActive"/> to <see langword="true"/> when <paramref name="element"/> is non-null.
    /// </summary>
    public bool SetFocus(MacElement? element) => SetFocus(element, fromPointer: false);

    /// <summary>
    /// Moves focus to <paramref name="element"/> (or clears focus when null), recording whether the transition
    /// originated from a pointer click (<paramref name="fromPointer"/> = <see langword="true"/>)
    /// or keyboard/programmatic navigation (<paramref name="fromPointer"/> = <see langword="false"/>).
    /// </summary>
    public bool SetFocus(MacElement? element, bool fromPointer)
    {
        if (element != null && !IsEffectivelyFocusable(element))
            return false;

        bool keyboardFocus = element != null && !fromPointer;
        bool focusVisible = element != null && (keyboardFocus || element.IsAcceptingTextInput);

        if (ReferenceEquals(FocusedElement, element))
        {
            // Bump revision even on same-target/ClearFocus calls so an outer SetFocus in mid-blur
            // detects an explicit re-entrant ClearFocus() and does not overwrite it.
            _focusRevision++;
            IsKeyboardFocusActive = keyboardFocus;
            if (element != null && element.IsFocusVisible != focusVisible)
            {
                element.IsFocusVisible = focusVisible;
                element.InvalidateVisual();
            }

            return true;
        }

        int revision = ++_focusRevision;
        int eventRevision = _focusEventRevision;
        MacElement? previous = FocusedElement;

        // Clear FocusedElement BEFORE invoking previous.OnFocusChanged(false) so re-entrant
        // SetFocus/ClearFocus calls never observe stale focus or double-blur 'previous'.
        FocusedElement = null;
        IsKeyboardFocusActive = false;

        if (previous != null)
        {
            previous.IsFocused = false;
            previous.IsFocusVisible = false;
            previous.OnFocusChanged(false);
            previous.InvalidateVisual();

            // If the blur callback re-entrantly called SetFocus or ClearFocus, let that newer
            // transition win without overwriting FocusedElement or leaving two controls focused.
            if (_focusRevision != revision)
            {
                if (_focusEventRevision == eventRevision && FocusedElement == null)
                {
                    _focusEventRevision++;
                    FocusChanged?.Invoke(previous, null);
                }

                return ReferenceEquals(FocusedElement, element);
            }
        }

        // Re-validate target in case previous.OnFocusChanged(false) disabled or hid it.
        if (element != null && !IsEffectivelyFocusable(element))
        {
            _focusEventRevision++;
            FocusChanged?.Invoke(previous, null);
            return false;
        }

        FocusedElement = element;
        IsKeyboardFocusActive = keyboardFocus;

        if (element != null)
        {
            element.IsFocused = true;
            element.IsFocusVisible = focusVisible;
            element.OnFocusChanged(true);

            if (_focusRevision != revision)
                return ReferenceEquals(FocusedElement, element);

            element.InvalidateVisual();
            NotifyScrollIntoView(element);

            if (_focusRevision != revision)
                return ReferenceEquals(FocusedElement, element);
        }

        _focusEventRevision++;
        FocusChanged?.Invoke(previous, element);
        return true;
    }

    /// <summary>
    /// Clears keyboard focus from the active element.
    /// </summary>
    public void ClearFocus()
    {
        SetFocus(null, fromPointer: false);
    }

    /// <summary>
    /// Pushes the currently focused element (and its keyboard-focus flag) onto the focus restoration stack
    /// so closing a modal overlay or popup can seamlessly restore focus to the opener.
    /// </summary>
    public void SaveFocus()
    {
        MacElement? current = FocusedElement;
        _savedFocusStack.Push(new SavedFocusEntry(
            current != null ? new WeakReference<MacElement>(current) : null,
            IsKeyboardFocusActive));
    }

    /// <summary>
    /// Pops the most recently saved focus target and restores focus to it if it is still attached to
    /// <paramref name="root"/> and focusable. Returns <see langword="true"/> if a valid element was restored.
    /// </summary>
    public bool RestoreSavedFocus(MacElement root)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        if (_savedFocusStack.Count == 0)
            return false;

        SavedFocusEntry entry = _savedFocusStack.Pop();
        if (entry.ElementRef != null &&
            entry.ElementRef.TryGetTarget(out MacElement? saved) &&
            saved != null &&
            (!root.IsAttachedToVisualTree || saved.IsAttachedToVisualTree) &&
            IsAttachedToRoot(saved, root) &&
            IsEffectivelyFocusable(saved))
        {
            return SetFocus(saved, fromPointer: !entry.WasKeyboardFocus);
        }

        return false;
    }

    /// <summary>
    /// Clears all entries from the focus restoration stack.
    /// </summary>
    public void ClearSavedFocus()
    {
        _savedFocusStack.Clear();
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

        if (!focused.IsFocused ||
            (root.IsAttachedToVisualTree && !focused.IsAttachedToVisualTree) ||
            !IsAttachedToRoot(focused, root) ||
            !IsEffectivelyFocusable(focused))
        {
            ClearFocus();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Advances keyboard focus to the next tab-stop focusable element ordered stably by
    /// <see cref="MacElement.TabIndex"/> and visual tree order.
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
        SetFocus(next, fromPointer: false);
        return FocusedElement;
    }

    /// <summary>
    /// Moves keyboard focus to the previous tab-stop focusable element ordered stably by
    /// <see cref="MacElement.TabIndex"/> and visual tree order.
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
        SetFocus(prev, fromPointer: false);
        return FocusedElement;
    }

    private void NotifyScrollIntoView(MacElement element)
    {
        MacElement? ancestor = element.Parent;
        while (ancestor != null)
        {
            if (ancestor is IMacScrollIntoViewHost scrollHost)
                scrollHost.ScrollElementIntoView(element);
            ancestor = ancestor.Parent;
        }

        ScrollElementIntoViewCallback?.Invoke(element);
        FocusScrollRequested?.Invoke(element);
    }

    private static List<MacElement> CollectFocusables(MacElement root)
    {
        if (!root.IsEffectivelyVisible || !root.IsEffectivelyEnabled)
            return new List<MacElement>();

        var entries = new List<FocusableEntry>();
        int treeOrder = 0;
        bool hasCustomTabIndex = false;
        bool requireVisualTreeAttachment = root.IsAttachedToVisualTree;

        CollectFocusablesCore(root, requireVisualTreeAttachment, entries, ref treeOrder, ref hasCustomTabIndex);

        if (hasCustomTabIndex && entries.Count > 1)
        {
            entries.Sort(static (a, b) =>
            {
                int cmp = a.TabIndex.CompareTo(b.TabIndex);
                return cmp != 0 ? cmp : a.TreeOrder.CompareTo(b.TreeOrder);
            });
        }

        var result = new List<MacElement>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            result.Add(entries[i].Element);
        }

        return result;
    }

    private static void CollectFocusablesCore(
        MacElement node,
        bool requireVisualTreeAttachment,
        List<FocusableEntry> entries,
        ref int treeOrder,
        ref bool hasCustomTabIndex)
    {
        // Prune hidden, disabled, or detached subtrees immediately.
        if (!node.IsVisible || !node.IsEnabled)
            return;

        if (requireVisualTreeAttachment && !node.IsAttachedToVisualTree)
            return;

        if (node.IsFocusable && node.IsTabStop && IsEffectivelyFocusable(node))
        {
            if (node.TabIndex != 0)
                hasCustomTabIndex = true;
            entries.Add(new FocusableEntry(node, node.TabIndex, treeOrder++));
        }

        IReadOnlyList<MacElement> children = node.Children;
        for (int i = 0; i < children.Count; i++)
        {
            MacElement child = children[i];
            if (!ReferenceEquals(child.Parent, node))
                continue;

            CollectFocusablesCore(child, requireVisualTreeAttachment, entries, ref treeOrder, ref hasCustomTabIndex);
        }
    }

    private static bool IsEffectivelyFocusable(MacElement element) =>
        element.IsFocusable && element.IsEffectivelyVisible && element.IsEffectivelyEnabled;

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
