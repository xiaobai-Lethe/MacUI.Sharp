using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Core;

/// <summary>
/// Builds a live immutable <see cref="MacAccessibilityNode"/> tree snapshot from a <see cref="MacWindowRoot"/>
/// and implements <see cref="IMacAccessibilityProvider"/> and <see cref="IMacAccessibilityActionProvider"/>
/// for Windows UI Automation and Linux AT-SPI2 bridges.
/// </summary>
public sealed class MacAccessibilityTreeBuilder : IMacAccessibilityProvider, IMacAccessibilityActionProvider
{
    private static readonly ConditionalWeakTable<MacElement, RuntimeIdBox> RuntimeIds = new();
    private static int _nextRuntimeId;

    private readonly MacWindowRoot _root;
    private readonly object _lookupSync = new();
    private Dictionary<int, WeakReference<MacElement>> _elementLookup = new();

    public MacAccessibilityTreeBuilder(MacWindowRoot root)
    {
        _root = root ?? throw new ArgumentNullException(nameof(root));
    }

    /// <summary>
    /// Returns a stable unique positive runtime identifier for <paramref name="element"/>.
    /// </summary>
    public static int GetRuntimeId(MacElement element)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        return RuntimeIds.GetValue(element, static _ => new RuntimeIdBox(Interlocked.Increment(ref _nextRuntimeId))).Id;
    }

    /// <inheritdoc />
    public MacAccessibilityNode BuildAccessibilityTree()
    {
        var lookup = new Dictionary<int, WeakReference<MacElement>>();
        MacAccessibilityNode rootNode = BuildNode(_root, parentEnabled: true, lookup);
        lock (_lookupSync)
        {
            _elementLookup = lookup;
        }

        return rootNode;
    }

    /// <inheritdoc />
    public MacAccessibilityNode? HitTestAccessibilityNode(MacPoint dipPoint)
    {
        MacAccessibilityNode rootNode = BuildAccessibilityTree();
        if (!rootNode.Bounds.IsEmpty && !rootNode.Bounds.Contains(dipPoint))
            return null;

        // Honor modal isolation when an active overlay is open (unless a floating popup is hit first)
        if (_root.PopupLayer.HasOpenPopups && _root.PopupLayer.IsVisible)
        {
            MacAccessibilityNode popupNode = BuildNode(_root.PopupLayer, _root.IsEnabled, lookup: null);
            MacAccessibilityNode? popupHit = FindDeepestNodeAt(popupNode, dipPoint);
            if (popupHit != null && popupHit.RuntimeId != popupNode.RuntimeId)
                return popupHit;
        }

        if (_root.ActiveOverlay != null && _root.ActiveOverlay.IsVisible)
        {
            MacAccessibilityNode overlayNode = BuildNode(_root.ActiveOverlay, _root.IsEnabled, lookup: null);
            MacAccessibilityNode? overlayHit = FindDeepestNodeAt(overlayNode, dipPoint);
            return overlayHit ?? rootNode;
        }

        return FindDeepestNodeAt(rootNode, dipPoint) ?? rootNode;
    }

    /// <inheritdoc />
    public MacAccessibilityNode? GetFocusedAccessibilityNode()
    {
        if (!_root.FocusManager.ValidateFocus(_root))
            return null;

        MacElement? focused = _root.FocusManager.FocusedElement;
        if (focused == null || !IsEffectivelyVisible(focused))
            return null;

        return BuildNode(focused, focused.IsEffectivelyEnabled, lookup: null);
    }

    /// <inheritdoc />
    public bool FocusAccessibilityNode(int runtimeId)
    {
        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element == null || !element.IsFocusable || !element.IsEffectivelyEnabled)
            return false;

        bool focused = _root.FocusManager.SetFocus(element);
        if (focused)
            _root.InvalidateVisual();
        return focused;
    }

    /// <inheritdoc />
    public bool InvokeAccessibilityNode(int runtimeId)
    {
        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element == null || !element.IsEffectivelyEnabled)
            return false;

        switch (element)
        {
            case MacPushButton btn:
                btn.Click();
                return true;
            case MacHyperlinkButton link:
                link.Click();
                return true;
            case MacIconButton iconBtn:
                iconBtn.Click();
                return true;
            case MacBackButton backBtn:
                backBtn.Click();
                return true;
            case MacHelpButton helpBtn:
                helpBtn.Click();
                return true;
            case MacFloatButton floatBtn:
                floatBtn.Click();
                return true;
            case MacDropDownButton dropBtn:
                dropBtn.Click();
                return true;
            case MacSplitButton splitBtn:
                splitBtn.ClickPrimary();
                return true;
            case MacRepeatButton repeatBtn:
                repeatBtn.Click();
                return true;
            case MacToggleButton toggleBtn:
                toggleBtn.Toggle();
                return true;
            case MacDisclosureButton disclosureBtn:
                disclosureBtn.Toggle();
                return true;
            case MacCheckBox cb:
                cb.Toggle();
                return true;
            case MacSwitch sw:
                sw.Toggle();
                return true;
            case MacRadioButton rb:
                rb.Select();
                return true;
        }

        MacAccessibilityRole role = ResolveRole(element);
        if (role == MacAccessibilityRole.Button ||
            role == MacAccessibilityRole.Link ||
            role == MacAccessibilityRole.MenuItem)
        {
            var keyArgs = new MacKeyEventArgs(MacKey.Enter);
            element.OnKeyDown(keyArgs);
            if (keyArgs.Handled)
                return true;

            if (!element.Bounds.IsEmpty)
            {
                MacPoint center = element.Bounds.Center;
                var pressArgs = new MacPointerEventArgs(center, MacPointerButton.Left);
                element.OnPointerPressed(pressArgs);
                var releaseArgs = new MacPointerEventArgs(center, MacPointerButton.Left);
                element.OnPointerReleased(releaseArgs);
                return pressArgs.Handled || releaseArgs.Handled;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public bool ToggleAccessibilityNode(int runtimeId)
    {
        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element == null || !element.IsEffectivelyEnabled)
            return false;

        switch (element)
        {
            case MacCheckBox cb:
                cb.Toggle();
                return true;
            case MacSwitch sw:
                sw.Toggle();
                return true;
            case MacRadioButton rb:
                rb.Select();
                return true;
            case MacToggleButton toggleBtn:
                toggleBtn.Toggle();
                return true;
            case MacDisclosureButton disclosureBtn:
                disclosureBtn.Toggle();
                return true;
            default:
                return false;
        }
    }

    /// <inheritdoc />
    public bool SetAccessibilityNodeValue(int runtimeId, string value)
    {
        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element == null || !element.IsEffectivelyEnabled)
            return false;

        string next = value ?? string.Empty;
        switch (element)
        {
            case MacTextField tf:
                tf.Text = next;
                return true;
            case MacTextArea ta:
                if (ta.IsReadOnly)
                    return false;
                ta.Text = next;
                return true;
            case MacCodeEditor ce:
                if (ce.IsReadOnly)
                    return false;
                ce.Text = next;
                return true;
            case MacEditableComboBox ecb:
                ecb.Text = next;
                return true;
            case MacNumericUpDown nud:
                if (double.TryParse(next, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double nudVal) ||
                    double.TryParse(next, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out nudVal))
                {
                    nud.Value = nudVal;
                    return true;
                }
                return false;
            case MacSlider slider:
                if (double.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out double sliderVal) ||
                    double.TryParse(next, NumberStyles.Float, CultureInfo.CurrentCulture, out sliderVal))
                {
                    slider.Value = sliderVal;
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    /// <inheritdoc />
    public bool TryGetAccessibilityNodeRange(int runtimeId, out double value, out double min, out double max)
    {
        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element != null)
        {
            switch (element)
            {
                case MacSlider slider:
                    value = slider.Value;
                    min = slider.Minimum;
                    max = slider.Maximum;
                    return true;
                case MacNumericUpDown nud:
                    value = nud.Value;
                    min = nud.Minimum;
                    max = nud.Maximum;
                    return true;
                case MacProgressBar pb:
                    value = pb.Value;
                    min = pb.Minimum;
                    max = pb.Maximum;
                    return true;
            }
        }

        value = 0.0;
        min = 0.0;
        max = 0.0;
        return false;
    }

    /// <inheritdoc />
    public bool SetAccessibilityNodeRangeValue(int runtimeId, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return false;

        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element == null || !element.IsEffectivelyEnabled)
            return false;

        switch (element)
        {
            case MacSlider slider:
                slider.Value = value;
                return true;
            case MacNumericUpDown nud:
                nud.Value = value;
                return true;
            case MacProgressBar pb:
                pb.Value = value;
                return true;
            default:
                return false;
        }
    }

    private MacElement? ResolveElementByRuntimeId(int runtimeId)
    {
        if (runtimeId <= 0)
            return null;

        lock (_lookupSync)
        {
            if (_elementLookup.TryGetValue(runtimeId, out WeakReference<MacElement>? weakRef) &&
                weakRef != null &&
                weakRef.TryGetTarget(out MacElement? cached) &&
                cached != null &&
                IsAttachedToRoot(cached, _root) &&
                IsEffectivelyVisible(cached))
            {
                return cached;
            }
        }

        MacElement? found = FindElementByRuntimeId(_root, runtimeId);
        if (found != null)
        {
            lock (_lookupSync)
            {
                _elementLookup[runtimeId] = new WeakReference<MacElement>(found);
            }
        }

        return found;
    }

    private static MacElement? FindElementByRuntimeId(MacElement current, int runtimeId)
    {
        if (!current.IsVisible)
            return null;

        if (RuntimeIds.TryGetValue(current, out RuntimeIdBox? box) && box != null && box.Id == runtimeId)
            return current;

        IReadOnlyList<MacElement> children = GetOrderedChildren(current);
        for (int i = 0; i < children.Count; i++)
        {
            MacElement? match = FindElementByRuntimeId(children[i], runtimeId);
            if (match != null)
                return match;
        }

        return null;
    }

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

    private MacAccessibilityNode BuildNode(
        MacElement element,
        bool parentEnabled,
        Dictionary<int, WeakReference<MacElement>>? lookup)
    {
        bool effectiveEnabled = parentEnabled && element.IsEnabled;
        int runtimeId = GetRuntimeId(element);
        if (lookup != null)
            lookup[runtimeId] = new WeakReference<MacElement>(element);

        MacAccessibilityRole role = ResolveRole(element);
        string name = ResolveName(element);
        string? value = ResolveValue(element);
        bool? isChecked = ResolveCheckedState(element);
        string? helpText = element.AccessibilityHelpText;

        IReadOnlyList<MacElement> orderedChildren = GetOrderedChildren(element);
        List<MacAccessibilityNode>? childNodes = null;

        for (int i = 0; i < orderedChildren.Count; i++)
        {
            MacElement child = orderedChildren[i];
            if (!child.IsVisible)
                continue;

            childNodes ??= new List<MacAccessibilityNode>(orderedChildren.Count);
            childNodes.Add(BuildNode(child, effectiveEnabled, lookup));
        }

        return new MacAccessibilityNode(
            runtimeId: runtimeId,
            name: name,
            role: role,
            bounds: element.Bounds,
            value: value,
            helpText: helpText,
            isEnabled: effectiveEnabled,
            isFocused: element.IsFocused && ReferenceEquals(_root.FocusManager.FocusedElement, element),
            isFocusable: element.IsFocusable && effectiveEnabled,
            isChecked: isChecked,
            children: childNodes != null ? childNodes.ToArray() : Array.Empty<MacAccessibilityNode>());
    }

    private static IReadOnlyList<MacElement> GetOrderedChildren(MacElement element)
    {
        if (element is MacWindowRoot root)
        {
            // Match visual z-order (back-to-front) so hit-testing and screen-reader order match painting
            var list = new List<MacElement>(5);
            if (root.Sidebar != null && root.Sidebar.IsVisible)
                list.Add(root.Sidebar);
            if (root.Content != null && root.Content.IsVisible)
                list.Add(root.Content);
            if (root.TitleBar.IsVisible)
                list.Add(root.TitleBar);
            if (root.ActiveOverlay != null && root.ActiveOverlay.IsVisible)
                list.Add(root.ActiveOverlay);
            if (root.PopupLayer.HasOpenPopups && root.PopupLayer.IsVisible)
                list.Add(root.PopupLayer);
            return list;
        }

        return element.Children;
    }

    private static MacAccessibilityNode? FindDeepestNodeAt(MacAccessibilityNode node, MacPoint point)
    {
        // Search front-to-back (last child rendered on top)
        for (int i = node.Children.Count - 1; i >= 0; i--)
        {
            MacAccessibilityNode? hit = FindDeepestNodeAt(node.Children[i], point);
            if (hit != null)
                return hit;
        }

        if (!node.Bounds.IsEmpty && node.Bounds.Contains(point))
            return node;

        return null;
    }

    private static MacAccessibilityRole ResolveRole(MacElement element)
    {
        MacAccessibilityRole explicitRole = element.GetAccessibilityRole();
        if (explicitRole != MacAccessibilityRole.Custom)
            return explicitRole;

        return element switch
        {
            MacWindowRoot => MacAccessibilityRole.Window,
            MacHyperlinkButton => MacAccessibilityRole.Link,
            MacPushButton => MacAccessibilityRole.Button,
            MacToggleButton => MacAccessibilityRole.Button,
            MacIconButton => MacAccessibilityRole.Button,
            MacBackButton => MacAccessibilityRole.Button,
            MacHelpButton => MacAccessibilityRole.Button,
            MacFloatButton => MacAccessibilityRole.Button,
            MacDropDownButton => MacAccessibilityRole.Button,
            MacSplitButton => MacAccessibilityRole.Button,
            MacRepeatButton => MacAccessibilityRole.Button,
            MacDisclosureButton => MacAccessibilityRole.Button,
            MacCheckBox => MacAccessibilityRole.CheckBox,
            MacSwitch => MacAccessibilityRole.ToggleSwitch,
            MacRadioButton => MacAccessibilityRole.RadioButton,
            MacTextField => MacAccessibilityRole.TextBox,
            MacTextArea => MacAccessibilityRole.TextBox,
            MacCodeEditor => MacAccessibilityRole.TextBox,
            MacNumericUpDown => MacAccessibilityRole.TextBox,
            MacSlider => MacAccessibilityRole.Slider,
            MacProgressBar => MacAccessibilityRole.ProgressBar,
            MacLabel => MacAccessibilityRole.Text,
            MacTabView => MacAccessibilityRole.Tab,
            MacListView => MacAccessibilityRole.List,
            MacVirtualListView => MacAccessibilityRole.List,
            MacDataGrid => MacAccessibilityRole.List,
            MacTreeView => MacAccessibilityRole.Tree,
            MacTreeDataGrid => MacAccessibilityRole.Tree,
            MacSidebar => MacAccessibilityRole.List,
            MacPopUpButton => MacAccessibilityRole.ComboBox,
            MacEditableComboBox => MacAccessibilityRole.ComboBox,
            MacAlertDialog => MacAccessibilityRole.Dialog,
            MacSheet => MacAccessibilityRole.Dialog,
            MacImage => MacAccessibilityRole.Image,
            MacSvgIcon => MacAccessibilityRole.Image,
            MacScrollBar => MacAccessibilityRole.ScrollBar,
            MacToolbar => MacAccessibilityRole.Toolbar,
            MacMenuBar => MacAccessibilityRole.Menu,
            MacContextMenu => MacAccessibilityRole.Menu,
            MacGroupBox => MacAccessibilityRole.Group,
            MacCard => MacAccessibilityRole.Group,
            MacNativeControlHost => MacAccessibilityRole.Pane,
            _ => MacAccessibilityRole.Pane
        };
    }

    private static string ResolveName(MacElement element)
    {
        if (!string.IsNullOrEmpty(element.AccessibilityName))
            return element.AccessibilityName!;

        string direct = element.GetAccessibilityName();
        if (!string.IsNullOrEmpty(direct))
            return direct;

        return element switch
        {
            MacWindowRoot root => !string.IsNullOrEmpty(root.TitleBar.Title) ? root.TitleBar.Title : "Window",
            MacPushButton btn => btn.Text,
            MacHyperlinkButton link => !string.IsNullOrEmpty(link.Text) ? link.Text : (link.Uri ?? string.Empty),
            MacCheckBox cb => cb.Label,
            MacSwitch sw => sw.Label,
            MacRadioButton rb => rb.Label,
            MacTextField tf => !string.IsNullOrEmpty(tf.Placeholder) ? tf.Placeholder : (tf.Name ?? string.Empty),
            MacTextArea ta => !string.IsNullOrEmpty(ta.Placeholder) ? ta.Placeholder : (ta.Name ?? string.Empty),
            MacLabel lbl => lbl.Text,
            MacTabView tv => tv.SelectedTab?.Title ?? (tv.Name ?? string.Empty),
            MacPopUpButton pop => pop.SelectedOption?.Label ?? pop.Placeholder,
            MacEditableComboBox ecb => !string.IsNullOrEmpty(ecb.Placeholder) ? ecb.Placeholder : ecb.Text,
            MacAlertDialog dlg => dlg.Title,
            MacSheet sheet => sheet.Title ?? string.Empty,
            MacImage img => img.Source?.SourceName ?? (img.Name ?? string.Empty),
            MacSvgIcon svg => svg.PresetName ?? (svg.Name ?? string.Empty),
            MacGroupBox gb => gb.Header,
            MacCard card => card.Title ?? string.Empty,
            MacNativeControlHost host => host.PlaceholderText,
            _ => element.Name ?? string.Empty
        };
    }

    private static string? ResolveValue(MacElement element)
    {
        string? direct = element.GetAccessibilityValue();
        if (direct != null)
            return direct;

        return element switch
        {
            MacTextField tf => tf.IsPassword ? new string('\u2022', tf.Text.Length) : tf.Text,
            MacTextArea ta => ta.Text,
            MacCodeEditor ce => ce.Text,
            MacNumericUpDown nud => nud.Value.ToString("0.##", CultureInfo.InvariantCulture),
            MacSlider slider => slider.Value.ToString("0.##", CultureInfo.InvariantCulture),
            MacProgressBar pb => pb.IsIndeterminate
                ? "Indeterminate"
                : ((int)Math.Round(pb.Progress * 100f)).ToString(CultureInfo.InvariantCulture) + "%",
            MacLabel lbl => lbl.Text,
            MacTabView tv => tv.SelectedTab?.Title,
            MacListView lv => lv.SelectedItem?.Title,
            MacTreeView tree => tree.SelectedNode?.Label,
            MacDataGrid dg => dg.Items.Count.ToString(CultureInfo.InvariantCulture) + " rows",
            MacPopUpButton pop => pop.SelectedOption?.Label,
            MacEditableComboBox ecb => ecb.Text,
            MacAlertDialog dlg => dlg.Message,
            MacSheet sheet => sheet.Subtitle,
            MacHyperlinkButton link => link.Uri,
            MacCheckBox cb => cb.IsIndeterminate ? "Indeterminate" : (cb.IsChecked ? "Checked" : "Unchecked"),
            MacSwitch sw => sw.IsOn ? "On" : "Off",
            MacRadioButton rb => rb.IsSelected ? "Selected" : "Unselected",
            _ => null
        };
    }

    private static bool? ResolveCheckedState(MacElement element)
    {
        bool? direct = element.GetAccessibilityCheckedState();
        if (direct.HasValue)
            return direct;

        return element switch
        {
            MacCheckBox cb => cb.IsIndeterminate ? (bool?)null : cb.IsChecked,
            MacSwitch sw => sw.IsOn,
            MacRadioButton rb => rb.IsSelected,
            _ => null
        };
    }

    private static bool IsEffectivelyVisible(MacElement element)
    {
        MacElement? cursor = element;
        while (cursor != null)
        {
            if (!cursor.IsVisible)
                return false;
            cursor = cursor.Parent;
        }
        return true;
    }

    private sealed class RuntimeIdBox
    {
        public RuntimeIdBox(int id)
        {
            Id = id;
        }

        public int Id { get; }
    }
}
