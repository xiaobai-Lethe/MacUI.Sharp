using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Headless;

/// <summary>
/// Reflection-free visual tree query and diagnostic dump extension methods for <see cref="MacElement"/>,
/// <see cref="MacWindowRoot"/>, and <see cref="MacTestSession"/>.
/// </summary>
public static class MacVisualTreeQuery
{
    /// <summary>
    /// Finds the first element in the visual subtree rooted at <paramref name="root"/> whose
    /// <see cref="MacElement.Name"/> matches <paramref name="name"/> using ordinal comparison.
    /// </summary>
    /// <param name="root">The root element from which to start depth-first traversal.</param>
    /// <param name="name">The element name to match.</param>
    /// <returns>The first matching <see cref="MacElement"/>, or <see langword="null"/> if not found.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static MacElement? FindByName(this MacElement root, string name)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (string.IsNullOrEmpty(name))
            return null;

        foreach (MacElement element in EnumerateDepthFirst(root))
        {
            if (string.Equals(element.Name, name, StringComparison.Ordinal))
                return element;
        }

        return null;
    }

    /// <summary>
    /// Finds the first element of type <typeparamref name="T"/> in the visual subtree rooted at
    /// <paramref name="root"/> whose <see cref="MacElement.Name"/> matches <paramref name="name"/>
    /// using ordinal comparison.
    /// </summary>
    /// <typeparam name="T">The expected element type.</typeparam>
    /// <param name="root">The root element from which to start depth-first traversal.</param>
    /// <param name="name">The element name to match.</param>
    /// <returns>The first matching element of type <typeparamref name="T"/>, or <see langword="null"/> if not found.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static T? FindByName<T>(this MacElement root, string name) where T : MacElement
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (string.IsNullOrEmpty(name))
            return null;

        foreach (MacElement element in EnumerateDepthFirst(root))
        {
            if (element is T typed && string.Equals(typed.Name, name, StringComparison.Ordinal))
                return typed;
        }

        return null;
    }

    /// <summary>
    /// Finds the first element in the visual subtree rooted at <paramref name="root"/> whose
    /// <see cref="MacElement.AutomationId"/> matches <paramref name="automationId"/> using ordinal comparison.
    /// </summary>
    /// <param name="root">The root element from which to start depth-first traversal.</param>
    /// <param name="automationId">The automation identifier to match.</param>
    /// <returns>The first matching <see cref="MacElement"/>, or <see langword="null"/> if not found.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static MacElement? FindByAutomationId(this MacElement root, string automationId)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (string.IsNullOrEmpty(automationId))
            return null;

        foreach (MacElement element in EnumerateDepthFirst(root))
        {
            if (string.Equals(element.AutomationId, automationId, StringComparison.Ordinal))
                return element;
        }

        return null;
    }

    /// <summary>
    /// Finds the first element of type <typeparamref name="T"/> in the visual subtree rooted at
    /// <paramref name="root"/> whose <see cref="MacElement.AutomationId"/> matches
    /// <paramref name="automationId"/> using ordinal comparison.
    /// </summary>
    /// <typeparam name="T">The expected element type.</typeparam>
    /// <param name="root">The root element from which to start depth-first traversal.</param>
    /// <param name="automationId">The automation identifier to match.</param>
    /// <returns>The first matching element of type <typeparamref name="T"/>, or <see langword="null"/> if not found.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static T? FindByAutomationId<T>(this MacElement root, string automationId) where T : MacElement
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (string.IsNullOrEmpty(automationId))
            return null;

        foreach (MacElement element in EnumerateDepthFirst(root))
        {
            if (element is T typed && string.Equals(typed.AutomationId, automationId, StringComparison.Ordinal))
                return typed;
        }

        return null;
    }

    /// <summary>
    /// Finds all elements of type <typeparamref name="T"/> in the visual subtree rooted at
    /// <paramref name="root"/> that satisfy the optional <paramref name="predicate"/> in depth-first order.
    /// </summary>
    /// <typeparam name="T">The element type to match.</typeparam>
    /// <param name="root">The root element from which to start depth-first traversal.</param>
    /// <param name="predicate">Optional filter predicate evaluated for each matching element.</param>
    /// <returns>An ordered read-only list of all matching elements.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<T> FindAll<T>(this MacElement root, Func<T, bool>? predicate = null)
        where T : MacElement
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        List<T>? results = null;
        foreach (MacElement element in EnumerateDepthFirst(root))
        {
            if (element is T typed && (predicate == null || predicate(typed)))
            {
                results ??= new List<T>();
                results.Add(typed);
            }
        }

        return results ?? (IReadOnlyList<T>)Array.Empty<T>();
    }

    /// <summary>
    /// Finds the first element of type <typeparamref name="T"/> in the visual subtree rooted at
    /// <paramref name="root"/> that satisfies the optional <paramref name="predicate"/> in depth-first order.
    /// </summary>
    /// <typeparam name="T">The element type to match.</typeparam>
    /// <param name="root">The root element from which to start depth-first traversal.</param>
    /// <param name="predicate">Optional filter predicate evaluated for each matching element.</param>
    /// <returns>The first matching element of type <typeparamref name="T"/>, or <see langword="null"/> if none match.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static T? FindFirst<T>(this MacElement root, Func<T, bool>? predicate = null)
        where T : MacElement
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        foreach (MacElement element in EnumerateDepthFirst(root))
        {
            if (element is T typed && (predicate == null || predicate(typed)))
                return typed;
        }

        return null;
    }

    /// <summary>
    /// Finds all elements in the visual subtree rooted at <paramref name="root"/> that carry
    /// the style class <paramref name="className"/> (trimmed, case-insensitive ordinal matching).
    /// </summary>
    /// <param name="root">The root element from which to start depth-first traversal.</param>
    /// <param name="className">The style class name to match.</param>
    /// <returns>An ordered read-only list of matching elements.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<MacElement> FindByClass(this MacElement root, string className)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (string.IsNullOrWhiteSpace(className))
            return Array.Empty<MacElement>();

        string normalized = className.Trim();
        List<MacElement>? results = null;
        foreach (MacElement element in EnumerateDepthFirst(root))
        {
            if (element.HasClass(normalized))
            {
                results ??= new List<MacElement>();
                results.Add(element);
            }
        }

        return results ?? (IReadOnlyList<MacElement>)Array.Empty<MacElement>();
    }

    /// <summary>
    /// Finds all elements of type <typeparamref name="T"/> in the visual subtree rooted at
    /// <paramref name="root"/> that carry the style class <paramref name="className"/>
    /// (trimmed, case-insensitive ordinal matching).
    /// </summary>
    /// <typeparam name="T">The element type to match.</typeparam>
    /// <param name="root">The root element from which to start depth-first traversal.</param>
    /// <param name="className">The style class name to match.</param>
    /// <returns>An ordered read-only list of matching elements of type <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<T> FindByClass<T>(this MacElement root, string className)
        where T : MacElement
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (string.IsNullOrWhiteSpace(className))
            return Array.Empty<T>();

        string normalized = className.Trim();
        List<T>? results = null;
        foreach (MacElement element in EnumerateDepthFirst(root))
        {
            if (element is T typed && typed.HasClass(normalized))
            {
                results ??= new List<T>();
                results.Add(typed);
            }
        }

        return results ?? (IReadOnlyList<T>)Array.Empty<T>();
    }

    /// <summary>
    /// Finds all elements in the visual subtree rooted at <paramref name="root"/> whose
    /// <see cref="MacElement.GetAccessibilityRole"/> returns <paramref name="role"/>.
    /// </summary>
    /// <param name="root">The root element from which to start depth-first traversal.</param>
    /// <param name="role">The semantic accessibility role to match.</param>
    /// <returns>An ordered read-only list of elements reporting <paramref name="role"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<MacElement> FindByAccessibilityRole(
        this MacElement root,
        MacAccessibilityRole role)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        List<MacElement>? results = null;
        foreach (MacElement element in EnumerateDepthFirst(root))
        {
            if (element.GetAccessibilityRole() == role)
            {
                results ??= new List<MacElement>();
                results.Add(element);
            }
        }

        return results ?? (IReadOnlyList<MacElement>)Array.Empty<MacElement>();
    }

    /// <summary>
    /// Performs visual hit-testing on <paramref name="root"/> at <paramref name="windowPoint"/>
    /// in window DIP coordinates, honoring popup, feedback overlay, modal overlay, title bar,
    /// content, sidebar, visibility, and transform rules.
    /// </summary>
    /// <param name="root">The window root to hit-test.</param>
    /// <param name="windowPoint">The point in window logical DIP coordinates.</param>
    /// <returns>The topmost hit-testable <see cref="MacElement"/> at <paramref name="windowPoint"/>, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static MacElement? FindAtPoint(this MacWindowRoot root, MacPoint windowPoint)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        if (float.IsNaN(windowPoint.X) || float.IsNaN(windowPoint.Y) ||
            float.IsInfinity(windowPoint.X) || float.IsInfinity(windowPoint.Y))
        {
            return null;
        }

        if (!root.IsVisible || !root.IsHitTestVisible)
            return null;

        if (!root.TryPointFromWindow(windowPoint, out MacPoint rootLocal))
            return null;

        if (!root.Bounds.IsEmpty && !root.Bounds.Contains(rootLocal))
            return null;

        MacElement? hit = root.HitTest(windowPoint);
        if (ReferenceEquals(hit, root) && root.Bounds.IsEmpty)
            return null;

        return hit;
    }

    /// <summary>
    /// Builds a human-readable indented visual tree diagnostic dump rooted at <paramref name="root"/>,
    /// displaying each element's type name, <see cref="MacElement.Name"/>, <see cref="MacElement.AutomationId"/>,
    /// <see cref="MacElement.Bounds"/>, <see cref="MacElement.IsVisible"/>, <see cref="MacElement.IsFocused"/>,
    /// <see cref="MacElement.Classes"/>, and <see cref="MacElement.GetAccessibilityRole"/>.
    /// </summary>
    /// <param name="root">The root element to dump.</param>
    /// <param name="maxDepth">Maximum traversal depth below <paramref name="root"/> (defaults to <c>32</c>).</param>
    /// <returns>An indented multi-line textual representation of the visual tree.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static string DumpVisualTree(this MacElement root, int maxDepth = 32)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        int effectiveMaxDepth = maxDepth < 0 ? 0 : maxDepth;
        var visited = new HashSet<MacElement>(ElementReferenceComparer.Instance);
        var stack = new Stack<TraversalFrame>(16);
        var childBuffer = new List<MacElement>(8);
        var sb = new StringBuilder(256);

        stack.Push(new TraversalFrame(root, 0));
        while (stack.Count > 0)
        {
            TraversalFrame frame = stack.Pop();
            MacElement current = frame.Element;
            if (!visited.Add(current))
                continue;

            if (sb.Length > 0)
                sb.AppendLine();

            if (frame.Depth > 0)
                sb.Append(' ', frame.Depth * 2);

            AppendElementSummary(sb, current);

            CollectDirectChildren(current, childBuffer, visited);
            if (frame.Depth < effectiveMaxDepth)
            {
                for (int i = childBuffer.Count - 1; i >= 0; i--)
                {
                    stack.Push(new TraversalFrame(childBuffer[i], frame.Depth + 1));
                }
            }
            else if (childBuffer.Count > 0)
            {
                sb.Append(" ... (+");
                sb.Append(childBuffer.Count.ToString(CultureInfo.InvariantCulture));
                sb.Append(childBuffer.Count == 1 ? " child)" : " children)");
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Finds the first element in <paramref name="session"/>'s visual tree whose
    /// <see cref="MacElement.Name"/> matches <paramref name="name"/> using ordinal comparison.
    /// </summary>
    /// <param name="session">The headless test session whose <see cref="MacTestSession.Root"/> is queried.</param>
    /// <param name="name">The element name to match.</param>
    /// <returns>The first matching <see cref="MacElement"/>, or <see langword="null"/> if not found.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
    public static MacElement? FindByName(this MacTestSession session, string name)
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        return FindByName((MacElement)session.Root, name);
    }

    /// <summary>
    /// Finds the first element of type <typeparamref name="T"/> in <paramref name="session"/>'s visual tree
    /// whose <see cref="MacElement.Name"/> matches <paramref name="name"/> using ordinal comparison.
    /// </summary>
    /// <typeparam name="T">The expected element type.</typeparam>
    /// <param name="session">The headless test session whose <see cref="MacTestSession.Root"/> is queried.</param>
    /// <param name="name">The element name to match.</param>
    /// <returns>The first matching element of type <typeparamref name="T"/>, or <see langword="null"/> if not found.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
    public static T? FindByName<T>(this MacTestSession session, string name) where T : MacElement
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        return FindByName<T>((MacElement)session.Root, name);
    }

    /// <summary>
    /// Finds the first element in <paramref name="session"/>'s visual tree whose
    /// <see cref="MacElement.AutomationId"/> matches <paramref name="automationId"/> using ordinal comparison.
    /// </summary>
    /// <param name="session">The headless test session whose <see cref="MacTestSession.Root"/> is queried.</param>
    /// <param name="automationId">The automation identifier to match.</param>
    /// <returns>The first matching <see cref="MacElement"/>, or <see langword="null"/> if not found.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
    public static MacElement? FindByAutomationId(this MacTestSession session, string automationId)
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        return FindByAutomationId((MacElement)session.Root, automationId);
    }

    /// <summary>
    /// Finds the first element of type <typeparamref name="T"/> in <paramref name="session"/>'s visual tree
    /// whose <see cref="MacElement.AutomationId"/> matches <paramref name="automationId"/> using ordinal comparison.
    /// </summary>
    /// <typeparam name="T">The expected element type.</typeparam>
    /// <param name="session">The headless test session whose <see cref="MacTestSession.Root"/> is queried.</param>
    /// <param name="automationId">The automation identifier to match.</param>
    /// <returns>The first matching element of type <typeparamref name="T"/>, or <see langword="null"/> if not found.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
    public static T? FindByAutomationId<T>(this MacTestSession session, string automationId)
        where T : MacElement
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        return FindByAutomationId<T>((MacElement)session.Root, automationId);
    }

    /// <summary>
    /// Finds all elements of type <typeparamref name="T"/> in <paramref name="session"/>'s visual tree
    /// that satisfy the optional <paramref name="predicate"/> in depth-first order.
    /// </summary>
    /// <typeparam name="T">The element type to match.</typeparam>
    /// <param name="session">The headless test session whose <see cref="MacTestSession.Root"/> is queried.</param>
    /// <param name="predicate">Optional filter predicate evaluated for each matching element.</param>
    /// <returns>An ordered read-only list of all matching elements.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<T> FindAll<T>(this MacTestSession session, Func<T, bool>? predicate = null)
        where T : MacElement
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        return FindAll((MacElement)session.Root, predicate);
    }

    /// <summary>
    /// Finds the first element of type <typeparamref name="T"/> in <paramref name="session"/>'s visual tree
    /// that satisfies the optional <paramref name="predicate"/> in depth-first order.
    /// </summary>
    /// <typeparam name="T">The element type to match.</typeparam>
    /// <param name="session">The headless test session whose <see cref="MacTestSession.Root"/> is queried.</param>
    /// <param name="predicate">Optional filter predicate evaluated for each matching element.</param>
    /// <returns>The first matching element of type <typeparamref name="T"/>, or <see langword="null"/> if none match.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
    public static T? FindFirst<T>(this MacTestSession session, Func<T, bool>? predicate = null)
        where T : MacElement
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        return FindFirst((MacElement)session.Root, predicate);
    }

    /// <summary>
    /// Finds all elements in <paramref name="session"/>'s visual tree that carry
    /// the style class <paramref name="className"/> (trimmed, case-insensitive ordinal matching).
    /// </summary>
    /// <param name="session">The headless test session whose <see cref="MacTestSession.Root"/> is queried.</param>
    /// <param name="className">The style class name to match.</param>
    /// <returns>An ordered read-only list of matching elements.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<MacElement> FindByClass(this MacTestSession session, string className)
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        return FindByClass((MacElement)session.Root, className);
    }

    /// <summary>
    /// Finds all elements of type <typeparamref name="T"/> in <paramref name="session"/>'s visual tree
    /// that carry the style class <paramref name="className"/> (trimmed, case-insensitive ordinal matching).
    /// </summary>
    /// <typeparam name="T">The element type to match.</typeparam>
    /// <param name="session">The headless test session whose <see cref="MacTestSession.Root"/> is queried.</param>
    /// <param name="className">The style class name to match.</param>
    /// <returns>An ordered read-only list of matching elements of type <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<T> FindByClass<T>(this MacTestSession session, string className)
        where T : MacElement
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        return FindByClass<T>((MacElement)session.Root, className);
    }

    /// <summary>
    /// Finds all elements in <paramref name="session"/>'s visual tree whose
    /// <see cref="MacElement.GetAccessibilityRole"/> returns <paramref name="role"/>.
    /// </summary>
    /// <param name="session">The headless test session whose <see cref="MacTestSession.Root"/> is queried.</param>
    /// <param name="role">The semantic accessibility role to match.</param>
    /// <returns>An ordered read-only list of elements reporting <paramref name="role"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<MacElement> FindByAccessibilityRole(
        this MacTestSession session,
        MacAccessibilityRole role)
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        return FindByAccessibilityRole((MacElement)session.Root, role);
    }

    /// <summary>
    /// Performs visual hit-testing on <paramref name="session"/>'s <see cref="MacTestSession.Root"/>
    /// at <paramref name="windowPoint"/> in window DIP coordinates.
    /// </summary>
    /// <param name="session">The headless test session whose <see cref="MacTestSession.Root"/> is hit-tested.</param>
    /// <param name="windowPoint">The point in window logical DIP coordinates.</param>
    /// <returns>The topmost hit-testable <see cref="MacElement"/> at <paramref name="windowPoint"/>, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
    public static MacElement? FindAtPoint(this MacTestSession session, MacPoint windowPoint)
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        return FindAtPoint(session.Root, windowPoint);
    }

    /// <summary>
    /// Builds a human-readable indented visual tree diagnostic dump for <paramref name="session"/>'s
    /// <see cref="MacTestSession.Root"/>.
    /// </summary>
    /// <param name="session">The headless test session whose visual tree is dumped.</param>
    /// <param name="maxDepth">Maximum traversal depth below <see cref="MacTestSession.Root"/> (defaults to <c>32</c>).</param>
    /// <returns>An indented multi-line textual representation of the visual tree.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
    public static string DumpVisualTree(this MacTestSession session, int maxDepth = 32)
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        return DumpVisualTree((MacElement)session.Root, maxDepth);
    }

    private static IEnumerable<MacElement> EnumerateDepthFirst(MacElement root)
    {
        var visited = new HashSet<MacElement>(ElementReferenceComparer.Instance);
        var stack = new Stack<MacElement>(16);
        var childBuffer = new List<MacElement>(8);

        stack.Push(root);
        while (stack.Count > 0)
        {
            MacElement current = stack.Pop();
            if (!visited.Add(current))
                continue;

            yield return current;

            CollectDirectChildren(current, childBuffer, visited);
            for (int i = childBuffer.Count - 1; i >= 0; i--)
            {
                stack.Push(childBuffer[i]);
            }
        }
    }

    private static void CollectDirectChildren(
        MacElement current,
        List<MacElement> target,
        HashSet<MacElement> visited)
    {
        target.Clear();

        IReadOnlyList<MacElement> children = current.Children;
        for (int i = 0; i < children.Count; i++)
        {
            MacElement child = children[i];
            if (child != null && !visited.Contains(child))
                target.Add(child);
        }

        if (current is MacWindowRoot windowRoot)
        {
            TryAddSlotCandidate(windowRoot.TitleBar, target, visited);
            TryAddSlotCandidate(windowRoot.Sidebar, target, visited);
            TryAddSlotCandidate(windowRoot.Content, target, visited);
            TryAddSlotCandidate(windowRoot.ActiveOverlay, target, visited);
            TryAddSlotCandidate(windowRoot.FeedbackOverlay, target, visited);
            TryAddSlotCandidate(windowRoot.PopupLayer, target, visited);
        }
        else if (current is MacPopupLayer popupLayer)
        {
            IReadOnlyList<MacPopupEntry> entries = popupLayer.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                MacPopupEntry entry = entries[i];
                if (entry != null)
                    TryAddSlotCandidate(entry.Content, target, visited);
            }
        }
    }

    private static void TryAddSlotCandidate(
        MacElement? candidate,
        List<MacElement> target,
        HashSet<MacElement> visited)
    {
        if (candidate == null || visited.Contains(candidate))
            return;

        for (int i = 0; i < target.Count; i++)
        {
            if (ReferenceEquals(target[i], candidate))
                return;
        }

        target.Add(candidate);
    }

    private static void AppendElementSummary(StringBuilder sb, MacElement element)
    {
        sb.Append(element.GetType().Name);

        if (!string.IsNullOrEmpty(element.Name))
        {
            sb.Append(" Name=\"");
            AppendEscaped(sb, element.Name!);
            sb.Append('"');
        }

        if (!string.IsNullOrEmpty(element.AutomationId))
        {
            sb.Append(" AutomationId=\"");
            AppendEscaped(sb, element.AutomationId!);
            sb.Append('"');
        }

        MacRect bounds = element.Bounds;
        sb.Append(" Bounds=(");
        AppendFloat(sb, bounds.X);
        sb.Append(", ");
        AppendFloat(sb, bounds.Y);
        sb.Append(", ");
        AppendFloat(sb, bounds.Width);
        sb.Append(", ");
        AppendFloat(sb, bounds.Height);
        sb.Append(')');

        sb.Append(" Visible=");
        sb.Append(element.IsVisible ? "true" : "false");

        sb.Append(" Focused=");
        sb.Append(element.IsFocused ? "true" : "false");

        IReadOnlyList<string> classes = element.Classes;
        if (classes.Count > 0)
        {
            sb.Append(" Classes=[");
            for (int i = 0; i < classes.Count; i++)
            {
                if (i > 0)
                    sb.Append(", ");
                sb.Append(classes[i]);
            }

            sb.Append(']');
        }

        sb.Append(" AccessibilityRole=");
        sb.Append(element.GetAccessibilityRole().ToString());
    }

    private static void AppendFloat(StringBuilder sb, float value)
    {
        float normalized = value == 0f ? 0f : value;
        sb.Append(normalized.ToString("0.##", CultureInfo.InvariantCulture));
    }

    private static void AppendEscaped(StringBuilder sb, string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }
    }

    private readonly struct TraversalFrame
    {
        public TraversalFrame(MacElement element, int depth)
        {
            Element = element;
            Depth = depth;
        }

        public MacElement Element { get; }
        public int Depth { get; }
    }

    private sealed class ElementReferenceComparer : IEqualityComparer<MacElement>
    {
        public static readonly ElementReferenceComparer Instance = new();

        public bool Equals(MacElement? x, MacElement? y) => ReferenceEquals(x, y);

        public int GetHashCode(MacElement obj) => RuntimeHelpers.GetHashCode(obj);
    }
}
