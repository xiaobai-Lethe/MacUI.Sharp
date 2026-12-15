using MacUI.Sharp.Core;

namespace MacUI.Sharp.Theme;

/// <summary>
/// Lightweight, NativeAOT-safe code-first style rule targeting <see cref="MacElement"/> instances
/// by optional style class (<c>HasClass</c>) and/or element <see cref="Type"/>.
/// </summary>
public sealed class MacStyle
{
    private readonly List<Action<MacElement>> _setters = new();

    /// <summary>
    /// Initializes a new <see cref="MacStyle"/> with optional style-class and element-type selectors.
    /// </summary>
    /// <param name="selectorClass">
    /// Optional style class name required on target elements. <see langword="null"/> or whitespace
    /// matches elements regardless of style class.
    /// </param>
    /// <param name="targetType">
    /// Optional target element <see cref="Type"/>. <see langword="null"/> matches any <see cref="MacElement"/>.
    /// </param>
    /// <param name="matchDerivedTypes">
    /// When <see langword="true"/> (default), <paramref name="targetType"/> matches derived types via
    /// <see cref="Type.IsInstanceOfType(object)"/>; when <see langword="false"/>, only exact runtime types match.
    /// </param>
    public MacStyle(string? selectorClass = null, Type? targetType = null, bool matchDerivedTypes = true)
    {
        if (selectorClass is null)
        {
            SelectorClass = null;
        }
        else
        {
            string trimmed = selectorClass.Trim();
            SelectorClass = trimmed.Length == 0 ? null : trimmed;
        }

        TargetType = targetType;
        MatchDerivedTypes = matchDerivedTypes;
    }

    /// <summary>
    /// Creates a <see cref="MacStyle"/> matching any <see cref="MacElement"/> carrying <paramref name="className"/>.
    /// </summary>
    /// <param name="className">Non-empty style class name to match.</param>
    /// <returns>A new <see cref="MacStyle"/> targeting elements that carry <paramref name="className"/>.</returns>
    public static MacStyle ForClass(string className)
    {
        if (className is null)
            throw new ArgumentNullException(nameof(className));

        string trimmed = className.Trim();
        if (trimmed.Length == 0)
            throw new ArgumentException("Style class name cannot be empty or whitespace.", nameof(className));

        return new MacStyle(selectorClass: trimmed);
    }

    /// <summary>
    /// Creates a <see cref="MacStyle"/> targeting elements of type <typeparamref name="TElement"/>,
    /// optionally restricted to a specific style class.
    /// </summary>
    /// <typeparam name="TElement">Target <see cref="MacElement"/> type.</typeparam>
    /// <param name="className">Optional style class name filter.</param>
    /// <param name="matchDerivedTypes">
    /// Whether subclasses of <typeparamref name="TElement"/> also match (defaults to <see langword="true"/>).
    /// </param>
    /// <returns>A new <see cref="MacStyle"/> targeting <typeparamref name="TElement"/>.</returns>
    public static MacStyle ForType<TElement>(string? className = null, bool matchDerivedTypes = true)
        where TElement : MacElement
    {
        return new MacStyle(
            selectorClass: className,
            targetType: typeof(TElement),
            matchDerivedTypes: matchDerivedTypes);
    }

    /// <summary>
    /// Gets the required style class name, or <see langword="null"/> if this style is not filtered by class.
    /// </summary>
    public string? SelectorClass { get; }

    /// <summary>
    /// Gets the required target element <see cref="Type"/>, or <see langword="null"/> if any element type matches.
    /// </summary>
    public Type? TargetType { get; }

    /// <summary>
    /// Gets a value indicating whether <see cref="TargetType"/> matches derived types (<see langword="true"/>)
    /// or only exact runtime types (<see langword="false"/>).
    /// </summary>
    public bool MatchDerivedTypes { get; }

    /// <summary>
    /// Gets the number of property setters registered on this style.
    /// </summary>
    public int SetterCount => _setters.Count;

    /// <summary>
    /// Registers a fluent setter invoked on matching <see cref="MacElement"/> instances.
    /// </summary>
    /// <param name="setter">Callback applied to each matching <see cref="MacElement"/>.</param>
    /// <returns>This <see cref="MacStyle"/> instance for fluent chaining.</returns>
    public MacStyle Set(Action<MacElement> setter)
    {
        if (setter is null)
            throw new ArgumentNullException(nameof(setter));

        _setters.Add(setter);
        return this;
    }

    /// <summary>
    /// Registers a strongly typed fluent setter invoked when a matching element is an instance of
    /// <typeparamref name="TElement"/>.
    /// </summary>
    /// <typeparam name="TElement">Target <see cref="MacElement"/> subtype expected by <paramref name="setter"/>.</typeparam>
    /// <param name="setter">Strongly typed callback applied to matching <typeparamref name="TElement"/> instances.</param>
    /// <returns>This <see cref="MacStyle"/> instance for fluent chaining.</returns>
    public MacStyle Set<TElement>(Action<TElement> setter)
        where TElement : MacElement
    {
        if (setter is null)
            throw new ArgumentNullException(nameof(setter));

        _setters.Add(element =>
        {
            if (element is TElement typed)
                setter(typed);
        });
        return this;
    }

    /// <summary>
    /// Evaluates whether <paramref name="element"/> satisfies this style's <see cref="TargetType"/>
    /// and <see cref="SelectorClass"/> predicates.
    /// </summary>
    /// <param name="element">Element to test against this style's selectors.</param>
    /// <returns>
    /// <see langword="true"/> if <paramref name="element"/> is non-null and matches all selectors;
    /// otherwise <see langword="false"/>.
    /// </returns>
    public bool Matches(MacElement element)
    {
        if (element is null)
            return false;

        if (TargetType is Type targetType)
        {
            bool typeMatched = MatchDerivedTypes
                ? targetType.IsInstanceOfType(element)
                : element.GetType() == targetType;
            if (!typeMatched)
                return false;
        }

        if (SelectorClass is { Length: > 0 } selectorClass && !element.HasClass(selectorClass))
            return false;

        return true;
    }

    /// <summary>
    /// Invokes all registered setters in insertion order if <see cref="Matches(MacElement)"/> succeeds.
    /// </summary>
    /// <param name="element">Element to evaluate and apply registered setters to.</param>
    /// <returns>
    /// <see langword="true"/> if this style matched <paramref name="element"/> and was applied;
    /// otherwise <see langword="false"/>.
    /// </returns>
    public bool Apply(MacElement element)
    {
        if (!Matches(element))
            return false;

        for (int i = 0; i < _setters.Count; i++)
        {
            _setters[i](element);
        }

        return true;
    }
}

/// <summary>
/// Ordered collection of <see cref="MacStyle"/> rules that can be applied to individual
/// <see cref="MacElement"/> nodes or entire visual subtrees without reflection.
/// </summary>
public sealed class MacStyleSheet
{
    private readonly List<MacStyle> _styles = new();

    /// <summary>
    /// Initializes an empty <see cref="MacStyleSheet"/>.
    /// </summary>
    public MacStyleSheet()
    {
    }

    /// <summary>
    /// Initializes a <see cref="MacStyleSheet"/> populated with <paramref name="styles"/> in enumeration order.
    /// </summary>
    /// <param name="styles">Initial sequence of <see cref="MacStyle"/> rules to append.</param>
    public MacStyleSheet(IEnumerable<MacStyle> styles)
    {
        if (styles is null)
            throw new ArgumentNullException(nameof(styles));

        foreach (MacStyle style in styles)
        {
            Add(style);
        }
    }

    /// <summary>
    /// Gets the ordered styles contained in this stylesheet.
    /// </summary>
    public IReadOnlyList<MacStyle> Styles => _styles;

    /// <summary>
    /// Appends <paramref name="style"/> to this stylesheet in insertion order and returns this instance.
    /// </summary>
    /// <param name="style">Style rule to append to this stylesheet.</param>
    /// <returns>This <see cref="MacStyleSheet"/> instance for fluent chaining.</returns>
    public MacStyleSheet Add(MacStyle style)
    {
        if (style is null)
            throw new ArgumentNullException(nameof(style));

        _styles.Add(style);
        return this;
    }

    /// <summary>
    /// Removes the first occurrence of <paramref name="style"/> from this stylesheet.
    /// </summary>
    /// <param name="style">Style rule to remove.</param>
    /// <returns><see langword="true"/> if <paramref name="style"/> was found and removed; otherwise <see langword="false"/>.</returns>
    public bool Remove(MacStyle style)
    {
        if (style is null)
            return false;

        return _styles.Remove(style);
    }

    /// <summary>
    /// Removes all styles from this stylesheet.
    /// </summary>
    public void Clear()
    {
        _styles.Clear();
    }

    /// <summary>
    /// Applies all matching styles in insertion order to <paramref name="element"/>.
    /// </summary>
    /// <param name="element">Target element to evaluate and style.</param>
    /// <returns>The number of matching styles applied to <paramref name="element"/>.</returns>
    public int ApplyTo(MacElement element)
    {
        if (element is null || _styles.Count == 0)
            return 0;

        int appliedCount = 0;
        for (int i = 0; i < _styles.Count; i++)
        {
            if (_styles[i].Apply(element))
                appliedCount++;
        }

        return appliedCount;
    }

    /// <summary>
    /// Iteratively walks <paramref name="root"/> and all descendants in depth-first pre-order
    /// (without recursion, avoiding stack overflow on deep trees) and applies matching styles to each element.
    /// </summary>
    /// <param name="root">Root element of the visual subtree to style.</param>
    /// <returns>The cumulative number of style applications across the entire subtree.</returns>
    public int ApplyToSubtree(MacElement root)
    {
        if (root is null || _styles.Count == 0)
            return 0;

        int totalApplied = ApplyTo(root);

        IReadOnlyList<MacElement> rootChildren = root.Children;
        if (rootChildren.Count == 0)
            return totalApplied;

        var stack = new Stack<MacElement>(rootChildren.Count);
        for (int i = rootChildren.Count - 1; i >= 0; i--)
        {
            MacElement child = rootChildren[i];
            if (child is not null)
                stack.Push(child);
        }

        while (stack.Count > 0)
        {
            MacElement current = stack.Pop();
            totalApplied += ApplyTo(current);

            IReadOnlyList<MacElement> children = current.Children;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                MacElement child = children[i];
                if (child is not null)
                    stack.Push(child);
            }
        }

        return totalApplied;
    }
}
