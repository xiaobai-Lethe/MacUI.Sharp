using System.Globalization;
using System.Runtime.CompilerServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Diagnostics;

/// <summary>
/// Represents a single flattened entry from the live accessibility tree paired with its zero-based nesting depth
/// for presentation inside the DevTools Accessibility tab.
/// </summary>
public sealed class MacDevToolsA11yRow
{
    /// <summary>
    /// Initializes a new <see cref="MacDevToolsA11yRow"/> instance.
    /// </summary>
    /// <param name="depth">Zero-based tree depth of <paramref name="node"/> relative to the window root.</param>
    /// <param name="node">The immutable <see cref="MacAccessibilityNode"/> snapshot.</param>
    public MacDevToolsA11yRow(int depth, MacAccessibilityNode node)
    {
        Depth = Math.Max(0, depth);
        Node = node ?? throw new ArgumentNullException(nameof(node));
    }

    /// <summary>
    /// Gets the zero-based indentation depth of this node in the accessibility tree.
    /// </summary>
    public int Depth { get; init; }

    /// <summary>
    /// Gets the underlying <see cref="MacAccessibilityNode"/> snapshot.
    /// </summary>
    public MacAccessibilityNode Node { get; init; }
}

/// <summary>
/// Zero-reflection, NativeAOT-safe visual tree, property, and accessibility tree inspector powering
/// the MacUI.Sharp in-app DevTools panel.
/// </summary>
public static class MacDevToolsInspector
{
    /// <summary>
    /// Maximum tree depth traversed during visual tree and accessibility tree flattening
    /// to prevent unbounded recursion or pathological nesting overhead.
    /// </summary>
    public const int MaxTraversalDepth = 128;

    /// <summary>
    /// Maximum number of unique nodes visited per inspection snapshot to guarantee bounded
    /// execution time and memory consumption on extreme visual trees.
    /// </summary>
    public const int MaxVisitedNodes = 16384;

    private const string CategoryIdentity = "Identity";
    private const string CategoryLayout = "Layout";
    private const string CategoryState = "State";
    private const string CategoryAccessibility = "Accessibility";
    private const string CategoryControl = "Control";

    private static readonly Dictionary<Type, string> KnownTypeNames = new()
    {
        [typeof(MacWindowRoot)] = nameof(MacWindowRoot),
        [typeof(MacTitleBar)] = nameof(MacTitleBar),
        [typeof(MacSidebar)] = nameof(MacSidebar),
        [typeof(MacPopupLayer)] = nameof(MacPopupLayer),
        [typeof(MacStackPanel)] = nameof(MacStackPanel),
        [typeof(MacGrid)] = nameof(MacGrid),
        [typeof(MacDockPanel)] = nameof(MacDockPanel),
        [typeof(MacWrapPanel)] = nameof(MacWrapPanel),
        [typeof(MacCanvas)] = nameof(MacCanvas),
        [typeof(MacUniformGrid)] = nameof(MacUniformGrid),
        [typeof(MacViewbox)] = nameof(MacViewbox),
        [typeof(MacSplitView)] = nameof(MacSplitView),
        [typeof(MacScrollViewer)] = nameof(MacScrollViewer),
        [typeof(MacGridSplitter)] = nameof(MacGridSplitter),
        [typeof(MacResizablePane)] = nameof(MacResizablePane),
        [typeof(MacLabel)] = nameof(MacLabel),
        [typeof(MacPushButton)] = nameof(MacPushButton),
        [typeof(MacToggleButton)] = nameof(MacToggleButton),
        [typeof(MacCheckBox)] = nameof(MacCheckBox),
        [typeof(MacSwitch)] = nameof(MacSwitch),
        [typeof(MacRadioButton)] = nameof(MacRadioButton),
        [typeof(MacTextField)] = nameof(MacTextField),
        [typeof(MacSearchField)] = nameof(MacSearchField),
        [typeof(MacTextArea)] = nameof(MacTextArea),
        [typeof(MacCodeEditor)] = nameof(MacCodeEditor),
        [typeof(MacSlider)] = nameof(MacSlider),
        [typeof(MacProgressBar)] = nameof(MacProgressBar),
        [typeof(MacProgressRing)] = nameof(MacProgressRing),
        [typeof(MacDataGrid)] = nameof(MacDataGrid),
        [typeof(MacTreeView)] = nameof(MacTreeView),
        [typeof(MacListView)] = nameof(MacListView),
        [typeof(MacVirtualListView)] = nameof(MacVirtualListView),
        [typeof(MacCollectionView)] = nameof(MacCollectionView),
        [typeof(MacTabView)] = nameof(MacTabView),
        [typeof(MacTabStrip)] = nameof(MacTabStrip),
        [typeof(MacChart)] = nameof(MacChart),
        [typeof(MacDateTimePicker)] = nameof(MacDateTimePicker),
        [typeof(MacWebView)] = nameof(MacWebView),
        [typeof(MacMarkdownView)] = nameof(MacMarkdownView),
        [typeof(MacDockWorkspace)] = nameof(MacDockWorkspace),
        [typeof(MacPropertyGrid)] = nameof(MacPropertyGrid),
        [typeof(MacCard)] = nameof(MacCard),
        [typeof(MacGlassPanel)] = nameof(MacGlassPanel),
        [typeof(MacBorder)] = nameof(MacBorder),
        [typeof(MacToolbar)] = nameof(MacToolbar),
        [typeof(MacStatusBar)] = nameof(MacStatusBar),
        [typeof(MacSegmentedControl)] = nameof(MacSegmentedControl),
        [typeof(MacPopUpButton)] = nameof(MacPopUpButton),
        [typeof(MacContextMenu)] = nameof(MacContextMenu),
        [typeof(MacMenuBar)] = nameof(MacMenuBar),
        [typeof(MacAlertDialog)] = nameof(MacAlertDialog),
        [typeof(MacSheet)] = nameof(MacSheet),
        [typeof(MacScrollBar)] = nameof(MacScrollBar),
        [typeof(MacImage)] = nameof(MacImage),
        [typeof(MacSvgIcon)] = nameof(MacSvgIcon),
        [typeof(MacDivider)] = nameof(MacDivider),
        [typeof(MacExpander)] = nameof(MacExpander),
        [typeof(MacGroupBox)] = nameof(MacGroupBox)
    };

    /// <summary>
    /// Formats a concise, NativeAOT-safe type name for <paramref name="element"/> without using reflection.
    /// Strips generic arity suffixes (such as <c>`1</c>) for custom generic element types.
    /// </summary>
    /// <param name="element">Visual element whose type name should be formatted.</param>
    /// <returns>The concise type name, or an empty string when <paramref name="element"/> is <see langword="null"/>.</returns>
    public static string FormatTypeName(MacElement? element)
    {
        if (element == null)
            return string.Empty;

        Type runtimeType = element.GetType();
        if (KnownTypeNames.TryGetValue(runtimeType, out string? knownName) && knownName != null)
            return knownName;

        string rawName = runtimeType.Name;
        int backtickIndex = rawName.IndexOf('`');
        return backtickIndex > 0 ? rawName.Substring(0, backtickIndex) : rawName;
    }

    /// <summary>
    /// Performs a cycle-guarded, depth-bounded iterative depth-first flattening of the live visual tree rooted at
    /// <paramref name="root"/>, including <see cref="MacWindowRoot.TitleBar"/>, <see cref="MacWindowRoot.Sidebar"/>,
    /// <see cref="MacWindowRoot.Content"/>, <see cref="MacWindowRoot.ActiveOverlay"/>,
    /// <see cref="MacWindowRoot.FeedbackOverlay"/>, and <see cref="MacWindowRoot.PopupLayer"/>.
    /// Traversal is capped at <see cref="MaxTraversalDepth"/> levels and <see cref="MaxVisitedNodes"/> unique nodes.
    /// </summary>
    /// <param name="root">The live window root to inspect.</param>
    /// <param name="searchFilter">
    /// Optional case-insensitive substring filter matched against each element's type name,
    /// <see cref="MacElement.Name"/>, <see cref="MacElement.AutomationId"/>, or <see cref="MacElement.GetAccessibilityName"/>.
    /// </param>
    /// <param name="collapsed">
    /// Optional collection of collapsed container elements whose descendants are omitted while
    /// <paramref name="searchFilter"/> is empty.
    /// </param>
    /// <returns>An ordered read-only list of flattened <see cref="MacDevToolsVisualNode"/> rows.</returns>
    public static IReadOnlyList<MacDevToolsVisualNode> FlattenVisualTree(
        MacWindowRoot root,
        string? searchFilter = null,
        ICollection<MacElement>? collapsed = null)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        string? normalizedFilter = string.IsNullOrWhiteSpace(searchFilter)
            ? null
            : searchFilter!.Trim();

        MacElement? focusedElement = root.FocusManager?.FocusedElement;
        var results = new List<MacDevToolsVisualNode>(64);
        var visited = new HashSet<MacElement>(ReferenceComparer<MacElement>.Instance);
        var stack = new Stack<VisualTraversalFrame>(32);
        var childBuffer = new List<MacElement>(16);
        var localSeen = new HashSet<MacElement>(ReferenceComparer<MacElement>.Instance);

        stack.Push(new VisualTraversalFrame(root, 0));

        while (stack.Count > 0 && visited.Count < MaxVisitedNodes)
        {
            VisualTraversalFrame frame = stack.Pop();
            MacElement element = frame.Element;
            if (!visited.Add(element))
                continue;

            CollectDirectChildren(element, visited, childBuffer, localSeen);

            string typeName = FormatTypeName(element);
            string a11yName = SafeGetAccessibilityName(element);

            bool shouldEmit = normalizedFilter == null ||
                MatchesSearchFilter(element, typeName, a11yName, normalizedFilter);

            if (shouldEmit)
            {
                string displayName = ResolveDisplayName(element, a11yName);
                MacRect windowBounds = ComputeSafeWindowBounds(element);
                bool isFocused = element.IsFocused || ReferenceEquals(focusedElement, element);

                results.Add(new MacDevToolsVisualNode(
                    element: element,
                    typeName: typeName,
                    displayName: displayName,
                    windowBounds: windowBounds,
                    depth: frame.Depth,
                    isVisible: element.IsVisible,
                    isFocused: isFocused,
                    childCount: childBuffer.Count));
            }

            if (childBuffer.Count == 0 || frame.Depth >= MaxTraversalDepth)
                continue;

            if (normalizedFilter == null && collapsed != null && collapsed.Contains(element))
                continue;

            int nextDepth = frame.Depth + 1;
            for (int i = childBuffer.Count - 1; i >= 0; i--)
            {
                stack.Push(new VisualTraversalFrame(childBuffer[i], nextDepth));
            }
        }

        return results;
    }

    /// <summary>
    /// Extracts structured, categorized property rows for <paramref name="element"/> using static type pattern matching
    /// (zero reflection, 100% NativeAOT/trim-safe).
    /// </summary>
    /// <param name="element">The visual element to inspect.</param>
    /// <returns>An ordered read-only list of <see cref="MacDevToolsPropertyRow"/> entries grouped by category.</returns>
    public static IReadOnlyList<MacDevToolsPropertyRow> ExtractProperties(MacElement element)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        var rows = new List<MacDevToolsPropertyRow>(36);

        ExtractIdentityProperties(element, rows);
        ExtractLayoutProperties(element, rows);
        ExtractStateProperties(element, rows);
        ExtractAccessibilityProperties(element, rows);
        ExtractControlProperties(element, rows);

        return rows;
    }

    /// <summary>
    /// Builds a live accessibility tree snapshot via <see cref="MacAccessibilityTreeBuilder"/> and flattens
    /// all element and virtual child nodes in cycle-guarded, depth-bounded iterative depth-first order for the
    /// DevTools Accessibility tab.
    /// </summary>
    /// <param name="root">The live window root to inspect.</param>
    /// <returns>An ordered read-only list of flattened <see cref="MacDevToolsA11yRow"/> entries.</returns>
    public static IReadOnlyList<MacDevToolsA11yRow> BuildAccessibilityPreview(MacWindowRoot root)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        var builder = new MacAccessibilityTreeBuilder(root);
        MacAccessibilityNode? rootNode;
        try
        {
            rootNode = builder.BuildAccessibilityTree();
        }
        catch
        {
            return Array.Empty<MacDevToolsA11yRow>();
        }

        if (rootNode == null)
            return Array.Empty<MacDevToolsA11yRow>();

        var rows = new List<MacDevToolsA11yRow>(64);
        var visited = new HashSet<MacAccessibilityNode>(ReferenceComparer<MacAccessibilityNode>.Instance);
        var stack = new Stack<A11yTraversalFrame>(32);
        stack.Push(new A11yTraversalFrame(rootNode, 0));

        while (stack.Count > 0 && visited.Count < MaxVisitedNodes)
        {
            A11yTraversalFrame frame = stack.Pop();
            MacAccessibilityNode current = frame.Node;
            if (!visited.Add(current))
                continue;

            rows.Add(new MacDevToolsA11yRow(frame.Depth, current));

            if (frame.Depth >= MaxTraversalDepth)
                continue;

            IReadOnlyList<MacAccessibilityNode> children = current.Children;
            if (children == null || children.Count == 0)
                continue;

            int nextDepth = frame.Depth + 1;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                MacAccessibilityNode? child = children[i];
                if (child != null && !visited.Contains(child))
                    stack.Push(new A11yTraversalFrame(child, nextDepth));
            }
        }

        return rows;
    }

    private static void CollectDirectChildren(
        MacElement element,
        HashSet<MacElement> visited,
        List<MacElement> direct,
        HashSet<MacElement> localSeen)
    {
        direct.Clear();
        localSeen.Clear();

        if (element is not MacWindowRoot &&
            element is not MacPopupLayer &&
            element.Children.Count == 0)
        {
            return;
        }

        if (element is MacWindowRoot windowRoot)
        {
            TryAddChild(element, windowRoot.TitleBar, visited, localSeen, direct);
            TryAddChild(element, windowRoot.Sidebar, visited, localSeen, direct);
            TryAddChild(element, windowRoot.Content, visited, localSeen, direct);

            IReadOnlyList<MacElement> rootChildren = windowRoot.Children;
            for (int i = 0; i < rootChildren.Count; i++)
            {
                MacElement? candidate = rootChildren[i];
                if (candidate == null ||
                    ReferenceEquals(candidate, windowRoot.ActiveOverlay) ||
                    ReferenceEquals(candidate, windowRoot.FeedbackOverlay) ||
                    ReferenceEquals(candidate, windowRoot.PopupLayer))
                {
                    continue;
                }

                TryAddChild(element, candidate, visited, localSeen, direct);
            }

            TryAddChild(element, windowRoot.ActiveOverlay, visited, localSeen, direct);
            TryAddChild(element, windowRoot.FeedbackOverlay, visited, localSeen, direct);
            TryAddChild(element, windowRoot.PopupLayer, visited, localSeen, direct);
            return;
        }

        IReadOnlyList<MacElement> children = element.Children;
        for (int i = 0; i < children.Count; i++)
        {
            TryAddChild(element, children[i], visited, localSeen, direct);
        }

        if (element is MacPopupLayer popupLayer)
        {
            IReadOnlyList<MacPopupEntry> entries = popupLayer.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                MacPopupEntry? entry = entries[i];
                if (entry != null)
                    TryAddChild(element, entry.Content, visited, localSeen, direct);
            }
        }
    }

    private static void TryAddChild(
        MacElement owner,
        MacElement? child,
        HashSet<MacElement> visited,
        HashSet<MacElement> localSeen,
        List<MacElement> direct)
    {
        if (child == null || ReferenceEquals(child, owner))
            return;
        if (visited.Contains(child) || !localSeen.Add(child))
            return;
        direct.Add(child);
    }

    private static bool MatchesSearchFilter(
        MacElement element,
        string typeName,
        string accessibilityName,
        string filter)
    {
        return ContainsIgnoreCase(typeName, filter) ||
            ContainsIgnoreCase(element.Name, filter) ||
            ContainsIgnoreCase(element.AutomationId, filter) ||
            ContainsIgnoreCase(accessibilityName, filter);
    }

    private static string ResolveDisplayName(MacElement element, string accessibilityName)
    {
        if (!string.IsNullOrWhiteSpace(element.Name))
            return SanitizeSingleLine(element.Name!.Trim(), 64);

        if (!string.IsNullOrWhiteSpace(element.AutomationId))
            return SanitizeSingleLine(element.AutomationId!.Trim(), 64);

        if (!string.IsNullOrWhiteSpace(accessibilityName))
            return SanitizeSingleLine(accessibilityName.Trim(), 64);

        return string.Empty;
    }

    private static MacRect ComputeSafeWindowBounds(MacElement element)
    {
        MacRect localBounds = element.Bounds;
        if (localBounds.IsEmpty || !IsFiniteRect(localBounds))
            return MacRect.Empty;

        try
        {
            MacRect transformed = element.TransformRectToWindow(localBounds);
            return IsFiniteRect(transformed) ? transformed : localBounds;
        }
        catch
        {
            return localBounds;
        }
    }

    private static void ExtractIdentityProperties(MacElement element, List<MacDevToolsPropertyRow> rows)
    {
        rows.Add(new MacDevToolsPropertyRow(CategoryIdentity, "Type", FormatTypeName(element)));
        rows.Add(new MacDevToolsPropertyRow(CategoryIdentity, "Name", FormatOptionalString(element.Name)));
        rows.Add(new MacDevToolsPropertyRow(CategoryIdentity, "AutomationId", FormatOptionalString(element.AutomationId)));

        string classesText = element.Classes.Count > 0
            ? string.Join(", ", element.Classes)
            : "(none)";
        rows.Add(new MacDevToolsPropertyRow(CategoryIdentity, "Classes", classesText));

        string tagText = SafeFormatTag(element.Tag);
        rows.Add(new MacDevToolsPropertyRow(CategoryIdentity, "Tag", tagText));
    }

    private static void ExtractLayoutProperties(MacElement element, List<MacDevToolsPropertyRow> rows)
    {
        MacRect bounds = element.Bounds;
        rows.Add(new MacDevToolsPropertyRow(CategoryLayout, "Bounds", FormatRect(bounds)));

        MacRect windowBounds = ComputeSafeWindowBounds(element);
        if (!windowBounds.IsEmpty && windowBounds != bounds)
        {
            rows.Add(new MacDevToolsPropertyRow(CategoryLayout, "WindowBounds", FormatRect(windowBounds)));
        }

        MacSize desired = element.DesiredSize;
        rows.Add(new MacDevToolsPropertyRow(
            CategoryLayout,
            "DesiredSize",
            $"{FormatFloat(desired.Width)}\u00D7{FormatFloat(desired.Height)}"));

        rows.Add(new MacDevToolsPropertyRow(CategoryLayout, "Width", FormatNullableFloat(element.Width)));
        rows.Add(new MacDevToolsPropertyRow(CategoryLayout, "Height", FormatNullableFloat(element.Height)));
        rows.Add(new MacDevToolsPropertyRow(CategoryLayout, "Margin", FormatThickness(element.Margin)));
        rows.Add(new MacDevToolsPropertyRow(CategoryLayout, "Padding", FormatThickness(element.Padding)));
        rows.Add(new MacDevToolsPropertyRow(CategoryLayout, "HorizontalAlignment", element.HorizontalAlignment.ToString()));
        rows.Add(new MacDevToolsPropertyRow(CategoryLayout, "VerticalAlignment", element.VerticalAlignment.ToString()));

        if (element.ZIndex != 0)
        {
            rows.Add(new MacDevToolsPropertyRow(CategoryLayout, "ZIndex", FormatInt(element.ZIndex)));
        }
    }

    private static void ExtractStateProperties(MacElement element, List<MacDevToolsPropertyRow> rows)
    {
        rows.Add(new MacDevToolsPropertyRow(CategoryState, "IsVisible", FormatBool(element.IsVisible)));
        rows.Add(new MacDevToolsPropertyRow(CategoryState, "IsEnabled", FormatBool(element.IsEnabled)));
        rows.Add(new MacDevToolsPropertyRow(CategoryState, "IsFocused", FormatBool(element.IsFocused)));
        rows.Add(new MacDevToolsPropertyRow(CategoryState, "IsFocusable", FormatBool(element.IsFocusable)));
        rows.Add(new MacDevToolsPropertyRow(CategoryState, "IsHitTestVisible", FormatBool(element.IsHitTestVisible)));
        rows.Add(new MacDevToolsPropertyRow(CategoryState, "Opacity", FormatFloat(element.Opacity)));
        rows.Add(new MacDevToolsPropertyRow(CategoryState, "Tooltip", FormatOptionalString(element.Tooltip)));
    }

    private static void ExtractAccessibilityProperties(MacElement element, List<MacDevToolsPropertyRow> rows)
    {
        rows.Add(new MacDevToolsPropertyRow(CategoryAccessibility, "Role", SafeGetAccessibilityRole(element).ToString()));
        rows.Add(new MacDevToolsPropertyRow(CategoryAccessibility, "Name", FormatOptionalString(SafeGetAccessibilityName(element))));
        rows.Add(new MacDevToolsPropertyRow(CategoryAccessibility, "Value", FormatOptionalString(SafeGetAccessibilityValue(element))));
        rows.Add(new MacDevToolsPropertyRow(CategoryAccessibility, "Checked", FormatNullableBool(SafeGetAccessibilityCheckedState(element))));
        rows.Add(new MacDevToolsPropertyRow(CategoryAccessibility, "Expanded", FormatNullableBool(SafeGetAccessibilityExpandedState(element))));
        rows.Add(new MacDevToolsPropertyRow(CategoryAccessibility, "LiveRegion", FormatOptionalString(element.AccessibilityLiveRegion)));
    }

    private static void ExtractControlProperties(MacElement element, List<MacDevToolsPropertyRow> rows)
    {
        switch (element)
        {
            case MacLabel label:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Text", SanitizeSingleLine(label.Text, 120)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Role", label.Role.ToString()));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "FontSize", label.FontSize.HasValue ? FormatFloat(label.FontSize.Value) : "Theme"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "FontWeight", label.FontWeight.HasValue ? label.FontWeight.Value.ToString() : "Theme"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "TextAlignment", label.TextAlignment.ToString()));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "WordWrap", FormatBool(label.WordWrap)));
                break;

            case MacPushButton button:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Text", SanitizeSingleLine(button.Text, 120)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Variant", button.Variant.ToString()));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Size", button.Size.ToString()));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Icon", button.Icon.ToString()));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "HasCommand", FormatBool(button.Command != null)));
                break;

            case MacToggleButton toggleButton:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Text", SanitizeSingleLine(toggleButton.Text, 120)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsChecked", FormatBool(toggleButton.IsChecked)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ControlSize", toggleButton.ControlSize.ToString()));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Icon", toggleButton.Icon.ToString()));
                break;

            case MacCheckBox checkBox:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Label", SanitizeSingleLine(checkBox.Label, 120)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsChecked", FormatBool(checkBox.IsChecked)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsIndeterminate", FormatBool(checkBox.IsIndeterminate)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Size", checkBox.Size.ToString()));
                break;

            case MacSwitch macSwitch:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Label", SanitizeSingleLine(macSwitch.Label, 120)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsOn", FormatBool(macSwitch.IsOn)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Size", macSwitch.Size.ToString()));
                break;

            case MacRadioButton radioButton:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Label", SanitizeSingleLine(radioButton.Label, 120)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsSelected", FormatBool(radioButton.IsSelected)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "GroupName", FormatOptionalString(radioButton.GroupName)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Size", radioButton.Size.ToString()));
                break;

            case MacTextField textField:
            {
                string text = textField.Text ?? string.Empty;
                string displayText = textField.IsPassword && !textField.IsPasswordRevealed
                    ? new string('\u2022', Math.Min(text.Length, 32))
                    : SanitizeSingleLine(text, 120);
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Text", displayText));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "TextLength", FormatInt(text.Length)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Placeholder", FormatOptionalString(textField.Placeholder)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsReadOnly", FormatBool(textField.IsReadOnly)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsPassword", FormatBool(textField.IsPassword)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "CaretIndex", FormatInt(textField.CaretIndex)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "MaxLength", textField.MaxLength > 0 ? FormatInt(textField.MaxLength) : "Unlimited"));
                break;
            }

            case MacTextArea textArea:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "LineCount", FormatInt(textArea.LineCount)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "TextLength", FormatInt((textArea.Text ?? string.Empty).Length)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "CaretIndex", FormatInt(textArea.CaretIndex)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsReadOnly", FormatBool(textArea.IsReadOnly)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "WordWrap", FormatBool(textArea.WordWrap)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ShowLineNumbers", FormatBool(textArea.ShowLineNumbers)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ScrollOffset", $"{FormatFloat(textArea.ScrollOffsetX)}, {FormatFloat(textArea.ScrollOffsetY)}"));
                break;

            case MacCodeEditor codeEditor:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Language", codeEditor.Language.ToString()));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "LineCount", FormatInt(codeEditor.LineCount)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "CaretPosition", $"Ln {FormatInt(codeEditor.CaretLine)}, Col {FormatInt(codeEditor.CaretColumn)}"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "TextLength", FormatInt((codeEditor.Text ?? string.Empty).Length)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsReadOnly", FormatBool(codeEditor.IsReadOnly)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "WordWrap", FormatBool(codeEditor.WordWrap)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ShowLineNumbers", FormatBool(codeEditor.ShowLineNumbers)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "FontSize", FormatFloat(codeEditor.FontSize)));
                break;

            case MacSlider slider:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Value", FormatDouble(slider.Value)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Range", $"{FormatDouble(slider.Minimum)} .. {FormatDouble(slider.Maximum)}"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "NormalizedValue", FormatFloat(slider.NormalizedValue)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ShowTicks", FormatBool(slider.ShowTicks)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Size", slider.Size.ToString()));
                break;

            case MacProgressBar progressBar:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Value", FormatDouble(progressBar.Value)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Range", $"{FormatDouble(progressBar.Minimum)} .. {FormatDouble(progressBar.Maximum)}"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Progress", FormatPercent(progressBar.Progress)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsIndeterminate", FormatBool(progressBar.IsIndeterminate)));
                break;

            case MacDataGrid dataGrid:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "RowCount", $"{FormatInt(dataGrid.ViewItems.Count)} / {FormatInt(dataGrid.Items.Count)}"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ColumnCount", $"{FormatInt(dataGrid.VisibleColumns.Count)} / {FormatInt(dataGrid.Columns.Count)}"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedCount", FormatInt(dataGrid.Selection.SelectedCount)));
                rows.Add(new MacDevToolsPropertyRow(
                    CategoryControl,
                    "Sort",
                    !string.IsNullOrEmpty(dataGrid.SortColumnKey)
                        ? $"{dataGrid.SortColumnKey} ({dataGrid.SortDirection})"
                        : "(none)"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "FilterText", FormatOptionalString(dataGrid.FilterText)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ScrollOffset", $"{FormatFloat(dataGrid.ScrollOffsetX)}, {FormatFloat(dataGrid.ScrollOffsetY)}"));
                break;

            case MacTreeView treeView:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "RootCount", FormatInt(treeView.Roots.Count)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "VisibleRowCount", FormatInt(treeView.VisibleRows.Count)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedNode", treeView.SelectedNode != null ? SanitizeSingleLine(treeView.SelectedNode.Label, 80) : "(none)"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedCount", FormatInt(treeView.SelectedNodes.Count)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectionMode", treeView.SelectionMode.ToString()));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "FilterText", FormatOptionalString(treeView.FilterText)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ShowCheckBoxes", FormatBool(treeView.ShowCheckBoxes)));
                break;

            case MacListView listView:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ItemCount", FormatInt(listView.Items.Count)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedIndex", FormatInt(listView.SelectedIndex)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedItem", listView.SelectedItem != null ? SanitizeSingleLine(listView.SelectedItem.Title, 80) : "(none)"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "RowHeight", FormatFloat(listView.RowHeight)));
                break;

            case MacVirtualListView virtualListView:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ItemCount", FormatInt(virtualListView.ItemCount)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedCount", FormatInt(virtualListView.Selection.SelectedCount)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "PrimaryIndex", FormatInt(virtualListView.Selection.PrimaryIndex)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ItemHeight", virtualListView.ItemHeightProvider != null ? "Variable" : FormatFloat(virtualListView.ItemHeight)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "LastRenderedRows", FormatInt(virtualListView.LastRenderedRowCount)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ScrollOffsetY", $"{FormatFloat(virtualListView.ScrollOffsetY)} / {FormatFloat(virtualListView.MaxScrollOffsetY)}"));
                break;

            case MacCollectionView collectionView:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ItemCount", FormatInt(collectionView.ItemCount)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ColumnsCount", FormatInt(collectionView.ColumnsCount)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "RowCount", FormatInt(collectionView.RowCount)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedIndex", FormatInt(collectionView.SelectedIndex)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectionMode", collectionView.SelectionMode.ToString()));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "LastRenderedItems", FormatInt(collectionView.LastRenderedItemCount)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ScrollOffsetY", $"{FormatFloat(collectionView.ScrollOffsetY)} / {FormatFloat(collectionView.MaxScrollOffsetY)}"));
                break;

            case MacTabView tabView:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "TabCount", FormatInt(tabView.Tabs.Count)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedIndex", FormatInt(tabView.SelectedIndex)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedTab", tabView.SelectedTab != null ? SanitizeSingleLine(tabView.SelectedTab.Title, 80) : "(none)"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ContentTransition", tabView.ContentTransition.ToString()));
                break;

            case MacTabStrip tabStrip:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "TabCount", FormatInt(tabStrip.Items.Count)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedIndex", FormatInt(tabStrip.SelectedIndex)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedItem", tabStrip.SelectedItem != null ? SanitizeSingleLine(tabStrip.SelectedItem.Title, 80) : "(none)"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "AllowTabReorder", FormatBool(tabStrip.AllowTabReorder)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "AllowTearOff", FormatBool(tabStrip.AllowTearOff)));
                break;

            case MacChart chart:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ChartType", chart.ChartType.ToString()));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Title", FormatOptionalString(chart.Title)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SeriesCount", FormatInt(chart.Series.Count)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ShowLegend", FormatBool(chart.ShowLegend)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "AllowZoomAndPan", FormatBool(chart.AllowZoomAndPan)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ZoomX", FormatFloat(chart.ZoomX)));
                if (chart.ChartType == MacChartType.Gauge && chart.GaugeValue.HasValue)
                {
                    rows.Add(new MacDevToolsPropertyRow(CategoryControl, "GaugeValue", FormatDouble(chart.GaugeValue.Value)));
                }
                break;

            case MacDateTimePicker dateTimePicker:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SelectedDateTime", FormatDateTimeValue(dateTimePicker)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Format", dateTimePicker.Format));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Use24HourFormat", FormatBool(dateTimePicker.Use24HourFormat)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ShowSeconds", FormatBool(dateTimePicker.ShowSeconds)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsOpen", FormatBool(dateTimePicker.IsOpen)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsReadOnly", FormatBool(dateTimePicker.IsReadOnly)));
                break;

            case MacWebView webView:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Source", webView.Source != null ? SanitizeSingleLine(webView.Source.ToString(), 120) : "(none)"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "DocumentTitle", FormatOptionalString(webView.DocumentTitle)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "NavigationState", webView.NavigationState.ToString()));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "CanGoBack", FormatBool(webView.CanGoBack)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "CanGoForward", FormatBool(webView.CanGoForward)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ZoomFactor", FormatPercent(webView.ZoomFactor)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "HasNativeAdapter", FormatBool(webView.Adapter != null)));
                break;

            case MacMarkdownView markdownView:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "BlockCount", FormatInt(markdownView.Blocks.Count)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "CodeBlockCount", FormatInt(markdownView.CodeBlockCount)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "MarkdownLength", FormatInt((markdownView.Markdown ?? string.Empty).Length)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "AllowSelection", FormatBool(markdownView.AllowSelection)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "HasSelection", FormatBool(markdownView.HasSelection)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ScrollOffsetY", $"{FormatFloat(markdownView.ScrollOffsetY)} / {FormatFloat(markdownView.MaxScrollOffsetY)}"));
                break;

            case MacScrollViewer scrollViewer:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ScrollOffset", $"{FormatFloat(scrollViewer.ScrollOffsetX)}, {FormatFloat(scrollViewer.ScrollOffsetY)}"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "MaxScrollOffset", $"{FormatFloat(scrollViewer.MaxScrollOffsetX)}, {FormatFloat(scrollViewer.MaxScrollOffsetY)}"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "VerticalScrollEnabled", FormatBool(scrollViewer.VerticalScrollEnabled)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "HorizontalScrollEnabled", FormatBool(scrollViewer.HorizontalScrollEnabled)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SmoothScrolling", FormatBool(scrollViewer.SmoothScrolling)));
                break;

            case MacDockWorkspace dockWorkspace:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "PaneCount", FormatInt(dockWorkspace.Panes.Count)));
                rows.Add(new MacDevToolsPropertyRow(
                    CategoryControl,
                    "ZonePanes",
                    $"L:{FormatInt(dockWorkspace.LeftPanes.Count)} C:{FormatInt(dockWorkspace.CenterPanes.Count)} R:{FormatInt(dockWorkspace.RightPanes.Count)} B:{FormatInt(dockWorkspace.BottomPanes.Count)}"));
                rows.Add(new MacDevToolsPropertyRow(
                    CategoryControl,
                    "ActiveCenterPane",
                    dockWorkspace.ActiveCenterPane != null
                        ? SanitizeSingleLine(dockWorkspace.ActiveCenterPane.Title, 80)
                        : "(none)"));
                rows.Add(new MacDevToolsPropertyRow(
                    CategoryControl,
                    "ZoneSizes",
                    $"L:{FormatFloat(dockWorkspace.LeftWidth)} R:{FormatFloat(dockWorkspace.RightWidth)} B:{FormatFloat(dockWorkspace.BottomHeight)}"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "AllowDragDocking", FormatBool(dockWorkspace.AllowDragDocking)));
                break;

            case MacPropertyGrid propertyGrid:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ItemCount", FormatInt(propertyGrid.Items.Count)));
                rows.Add(new MacDevToolsPropertyRow(
                    CategoryControl,
                    "SelectedProperty",
                    propertyGrid.SelectedProperty != null
                        ? SanitizeSingleLine(propertyGrid.SelectedProperty.DisplayName, 80)
                        : "(none)"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "SearchQuery", FormatOptionalString(propertyGrid.SearchQuery)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ShowSearchBox", FormatBool(propertyGrid.ShowSearchBox)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ShowDescriptionFooter", FormatBool(propertyGrid.ShowDescriptionFooter)));
                break;

            case MacWindowRoot windowRoot:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "Theme", $"{windowRoot.Theme.Mode} / {windowRoot.Theme.Style} / {windowRoot.Theme.Accent}"));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "ActiveBackend", FormatOptionalString(windowRoot.ActiveBackendLabel)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "IsWindowActive", FormatBool(windowRoot.IsWindowActive)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "HasActiveOverlay", FormatBool(windowRoot.ActiveOverlay != null)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "OpenPopups", FormatInt(windowRoot.PopupLayer.Entries.Count)));
                break;

            case MacPopupLayer popupLayer:
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "HasOpenPopups", FormatBool(popupLayer.HasOpenPopups)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "OpenPopupCount", FormatInt(popupLayer.Entries.Count)));
                rows.Add(new MacDevToolsPropertyRow(CategoryControl, "HasModalPopup", FormatBool(popupLayer.ActiveModalPopupContent != null)));
                break;
        }
    }

    private static string SafeFormatTag(object? tag)
    {
        if (tag == null)
            return "(null)";

        try
        {
            return SanitizeSingleLine(tag.ToString(), 120);
        }
        catch
        {
            return "(error)";
        }
    }

    private static MacAccessibilityRole SafeGetAccessibilityRole(MacElement element)
    {
        try
        {
            return element.GetAccessibilityRole();
        }
        catch
        {
            return MacAccessibilityRole.Custom;
        }
    }

    private static string SafeGetAccessibilityName(MacElement element)
    {
        try
        {
            return element.GetAccessibilityName() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string? SafeGetAccessibilityValue(MacElement element)
    {
        try
        {
            return element.GetAccessibilityValue();
        }
        catch
        {
            return null;
        }
    }

    private static bool? SafeGetAccessibilityCheckedState(MacElement element)
    {
        try
        {
            return element.GetAccessibilityCheckedState();
        }
        catch
        {
            return null;
        }
    }

    private static bool? SafeGetAccessibilityExpandedState(MacElement element)
    {
        try
        {
            return element.GetAccessibilityExpandedState();
        }
        catch
        {
            return null;
        }
    }

    private static string FormatDateTimeValue(MacDateTimePicker picker)
    {
        if (!picker.SelectedDateTime.HasValue)
            return "(none)";

        DateTime value = picker.SelectedDateTime.Value;
        string? format = picker.Format;
        if (string.IsNullOrWhiteSpace(format))
            return value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        try
        {
            return value.ToString(format!, CultureInfo.InvariantCulture);
        }
        catch
        {
            return value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }
    }

    private static string FormatPercent(double ratio)
    {
        if (double.IsNaN(ratio))
            return "NaN";
        if (double.IsPositiveInfinity(ratio))
            return "\u221E%";
        if (double.IsNegativeInfinity(ratio))
            return "-\u221E%";

        return (ratio * 100.0).ToString("0.#", CultureInfo.InvariantCulture) + "%";
    }

    private static string FormatRect(MacRect rect) =>
        $"{FormatFloat(rect.X)}, {FormatFloat(rect.Y)}, {FormatFloat(rect.Width)}\u00D7{FormatFloat(rect.Height)}";

    private static string FormatThickness(MacThickness thickness)
    {
        if (Math.Abs(thickness.Left - thickness.Top) < 0.001f &&
            Math.Abs(thickness.Left - thickness.Right) < 0.001f &&
            Math.Abs(thickness.Left - thickness.Bottom) < 0.001f)
        {
            return FormatFloat(thickness.Left);
        }

        return $"{FormatFloat(thickness.Left)}, {FormatFloat(thickness.Top)}, {FormatFloat(thickness.Right)}, {FormatFloat(thickness.Bottom)}";
    }

    private static string FormatNullableFloat(float? value) =>
        value.HasValue ? FormatFloat(value.Value) : "Auto";

    private static string FormatFloat(float value)
    {
        if (float.IsNaN(value))
            return "NaN";
        if (float.IsPositiveInfinity(value))
            return "\u221E";
        if (float.IsNegativeInfinity(value))
            return "-\u221E";

        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static string FormatDouble(double value)
    {
        if (double.IsNaN(value))
            return "NaN";
        if (double.IsPositiveInfinity(value))
            return "\u221E";
        if (double.IsNegativeInfinity(value))
            return "-\u221E";

        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static string FormatInt(int value) =>
        value.ToString(CultureInfo.InvariantCulture);

    private static string FormatBool(bool value) =>
        value ? "True" : "False";

    private static string FormatNullableBool(bool? value) =>
        value.HasValue ? FormatBool(value.Value) : "(none)";

    private static string FormatOptionalString(string? value, int maxLength = 120)
    {
        if (string.IsNullOrEmpty(value))
            return "(none)";

        return SanitizeSingleLine(value, maxLength);
    }

    private static string SanitizeSingleLine(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        string text = value!;
        bool needsReplace = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r' || c == '\n' || c == '\t')
            {
                needsReplace = true;
                break;
            }
        }

        if (needsReplace)
        {
            text = text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        }

        if (text.Length > maxLength && maxLength > 3)
            return text.Substring(0, maxLength - 1) + "\u2026";

        return text;
    }

    private static bool ContainsIgnoreCase(string? source, string filter) =>
        !string.IsNullOrEmpty(source) &&
        source!.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

    private static bool IsFiniteRect(MacRect rect) =>
        IsFinite(rect.X) && IsFinite(rect.Y) && IsFinite(rect.Width) && IsFinite(rect.Height);

    private static bool IsFinite(float value) =>
        !float.IsNaN(value) && !float.IsInfinity(value);

    private readonly struct VisualTraversalFrame
    {
        public VisualTraversalFrame(MacElement element, int depth)
        {
            Element = element;
            Depth = depth;
        }

        public MacElement Element { get; }
        public int Depth { get; }
    }

    private readonly struct A11yTraversalFrame
    {
        public A11yTraversalFrame(MacAccessibilityNode node, int depth)
        {
            Node = node;
            Depth = depth;
        }

        public MacAccessibilityNode Node { get; }
        public int Depth { get; }
    }

    private sealed class ReferenceComparer<T> : IEqualityComparer<T>
        where T : class
    {
        public static readonly ReferenceComparer<T> Instance = new();

        public bool Equals(T? x, T? y) => ReferenceEquals(x, y);

        public int GetHashCode(T obj) => RuntimeHelpers.GetHashCode(obj);
    }
}
