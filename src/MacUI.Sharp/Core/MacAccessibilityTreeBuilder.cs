using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;

namespace MacUI.Sharp.Core;

/// <summary>
/// Builds a live immutable <see cref="MacAccessibilityNode"/> tree snapshot from a <see cref="MacWindowRoot"/>
/// and implements <see cref="IMacAccessibilityProvider"/>, <see cref="IMacAccessibilityActionProvider"/>,
/// and <see cref="IMacAccessibilityPatternProvider"/> for Windows UI Automation and Linux AT-SPI2 bridges.
/// </summary>
public sealed class MacAccessibilityTreeBuilder :
    IMacAccessibilityProvider,
    IMacAccessibilityActionProvider,
    IMacAccessibilityPatternProvider
{
    /// <summary>
    /// Maximum number of virtual child item nodes emitted per composite or virtualized control snapshot
    /// so accessibility tree generation stays bounded at O(visible) even for 100,000+ item datasets.
    /// </summary>
    public const int MaxVirtualItemsPerControl = 64;

    private const int VirtualRuntimeIdBase = 0x4000_0000;

    private static readonly ConditionalWeakTable<MacElement, RuntimeIdBox> RuntimeIds = new();
    private static readonly ConditionalWeakTable<MacElement, VirtualIdTable> VirtualIdTables = new();
    private static int _nextRuntimeId;
    private static int _nextVirtualRuntimeId = VirtualRuntimeIdBase;

    private readonly MacWindowRoot _root;
    private readonly object _lookupSync = new();
    private readonly object _eventSync = new();
    private Dictionary<int, WeakReference<MacElement>> _elementLookup = new();
    private Dictionary<int, VirtualTarget> _virtualLookup = new();
    private Action<MacAccessibilityEventArgs>? _accessibilityEventRaised;
    private WeakFocusBridge? _focusBridge;

    public MacAccessibilityTreeBuilder(MacWindowRoot root)
    {
        _root = root ?? throw new ArgumentNullException(nameof(root));
    }

    /// <inheritdoc />
    public event Action<MacAccessibilityEventArgs>? AccessibilityEventRaised
    {
        add
        {
            if (value == null)
                return;

            lock (_eventSync)
            {
                bool wasEmpty = _accessibilityEventRaised == null;
                _accessibilityEventRaised += value;
                if (wasEmpty && _focusBridge == null)
                    _focusBridge = new WeakFocusBridge(this, _root.FocusManager);
            }
        }
        remove
        {
            if (value == null)
                return;

            lock (_eventSync)
            {
                _accessibilityEventRaised -= value;
                if (_accessibilityEventRaised == null && _focusBridge != null)
                {
                    _focusBridge.Detach();
                    _focusBridge = null;
                }
            }
        }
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

    /// <summary>
    /// Raises a live accessibility event notification to any subscribed platform bridges or listeners.
    /// </summary>
    public void RaiseAccessibilityEvent(MacAccessibilityEventArgs args)
    {
        if (args == null)
            throw new ArgumentNullException(nameof(args));

        Action<MacAccessibilityEventArgs>? handlers;
        lock (_eventSync)
        {
            handlers = _accessibilityEventRaised;
        }

        handlers?.Invoke(args);
    }

    /// <summary>
    /// Builds an event payload from <paramref name="element"/> and raises <see cref="AccessibilityEventRaised"/>.
    /// </summary>
    public void RaiseAccessibilityEvent(
        MacAccessibilityEventKind kind,
        MacElement element,
        string? oldValue = null,
        string? newValue = null)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        if (!HasEventSubscribers)
            return;

        MacAccessibilityNode node = BuildSingleElementNode(element, element.IsEffectivelyEnabled);
        RaiseAccessibilityEvent(new MacAccessibilityEventArgs(
            kind: kind,
            runtimeId: node.RuntimeId,
            role: node.Role,
            name: node.Name,
            oldValue: oldValue,
            newValue: newValue ?? node.Value,
            node: node));
    }

    /// <summary>
    /// Broadcasts a <see cref="MacAccessibilityEventKind.FocusChanged"/> notification for <paramref name="focusedElement"/>.
    /// </summary>
    public void NotifyFocusChanged(MacElement? focusedElement)
    {
        if (!HasEventSubscribers)
            return;

        if (focusedElement == null)
        {
            RaiseAccessibilityEvent(new MacAccessibilityEventArgs(
                kind: MacAccessibilityEventKind.FocusChanged,
                runtimeId: 0,
                role: MacAccessibilityRole.Window,
                name: null,
                oldValue: null,
                newValue: null,
                node: null));
            return;
        }

        MacAccessibilityNode node = BuildSingleElementNode(focusedElement, focusedElement.IsEffectivelyEnabled);
        RaiseAccessibilityEvent(new MacAccessibilityEventArgs(
            kind: MacAccessibilityEventKind.FocusChanged,
            runtimeId: node.RuntimeId,
            role: node.Role,
            name: node.Name,
            oldValue: null,
            newValue: node.Value,
            node: node));
    }

    /// <summary>
    /// Broadcasts a <see cref="MacAccessibilityEventKind.NameChanged"/> notification for <paramref name="element"/>.
    /// </summary>
    public void NotifyNameChanged(MacElement element, string? oldName = null, string? newName = null)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        if (!HasEventSubscribers)
            return;

        MacAccessibilityNode node = BuildSingleElementNode(element, element.IsEffectivelyEnabled);
        RaiseAccessibilityEvent(new MacAccessibilityEventArgs(
            kind: MacAccessibilityEventKind.NameChanged,
            runtimeId: node.RuntimeId,
            role: node.Role,
            name: newName ?? node.Name,
            oldValue: oldName,
            newValue: newName ?? node.Name,
            node: node));
    }

    /// <summary>
    /// Broadcasts a <see cref="MacAccessibilityEventKind.ValueChanged"/> notification for <paramref name="element"/>.
    /// </summary>
    public void NotifyValueChanged(MacElement element, string? oldValue = null, string? newValue = null)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        RaiseAccessibilityEvent(MacAccessibilityEventKind.ValueChanged, element, oldValue, newValue);
    }

    /// <summary>
    /// Broadcasts a <see cref="MacAccessibilityEventKind.SelectionChanged"/> notification for <paramref name="element"/>.
    /// </summary>
    public void NotifySelectionChanged(MacElement element, string? newSelectionName = null)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        RaiseAccessibilityEvent(MacAccessibilityEventKind.SelectionChanged, element, oldValue: null, newValue: newSelectionName);
    }

    /// <summary>
    /// Broadcasts a <see cref="MacAccessibilityEventKind.ExpandCollapseChanged"/> notification for <paramref name="element"/>.
    /// </summary>
    public void NotifyExpandCollapseChanged(MacElement element, bool isExpanded)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        RaiseAccessibilityEvent(
            MacAccessibilityEventKind.ExpandCollapseChanged,
            element,
            oldValue: isExpanded ? "Collapsed" : "Expanded",
            newValue: isExpanded ? "Expanded" : "Collapsed");
    }

    /// <summary>
    /// Broadcasts a <see cref="MacAccessibilityEventKind.ToggleStateChanged"/> notification for <paramref name="element"/>.
    /// </summary>
    public void NotifyToggleStateChanged(MacElement element, bool? isChecked)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        string stateText = !isChecked.HasValue ? "Indeterminate" : (isChecked.Value ? "On" : "Off");
        RaiseAccessibilityEvent(MacAccessibilityEventKind.ToggleStateChanged, element, oldValue: null, newValue: stateText);
    }

    /// <summary>
    /// Broadcasts a <see cref="MacAccessibilityEventKind.StructureChanged"/> notification for <paramref name="container"/>
    /// (defaulting to the window root).
    /// </summary>
    public void NotifyStructureChanged(MacElement? container = null)
    {
        RaiseAccessibilityEvent(MacAccessibilityEventKind.StructureChanged, container ?? _root);
    }

    /// <summary>
    /// Broadcasts a <see cref="MacAccessibilityEventKind.LiveRegionChanged"/> notification for <paramref name="element"/>.
    /// </summary>
    public void NotifyLiveRegionChanged(MacElement element, string? announcementText = null)
    {
        if (element == null)
            throw new ArgumentNullException(nameof(element));

        if (!HasEventSubscribers)
            return;

        MacAccessibilityNode node = BuildSingleElementNode(element, element.IsEffectivelyEnabled);
        string text = !string.IsNullOrEmpty(announcementText)
            ? announcementText!
            : (!string.IsNullOrEmpty(node.Value) ? node.Value! : node.Name);

        RaiseAccessibilityEvent(new MacAccessibilityEventArgs(
            kind: MacAccessibilityEventKind.LiveRegionChanged,
            runtimeId: node.RuntimeId,
            role: node.Role,
            name: node.Name,
            oldValue: null,
            newValue: text,
            node: node));
    }

    private bool HasEventSubscribers
    {
        get
        {
            lock (_eventSync)
            {
                return _accessibilityEventRaised != null;
            }
        }
    }

    /// <inheritdoc />
    public MacAccessibilityNode BuildAccessibilityTree()
    {
        return BuildAccessibilityTreeCore(out _);
    }

    private MacAccessibilityNode BuildAccessibilityTreeCore(
        out Dictionary<int, WeakReference<MacElement>> lookup)
    {
        var nextLookup = new Dictionary<int, WeakReference<MacElement>>();
        var nextVirtualLookup = new Dictionary<int, VirtualTarget>();
        MacAccessibilityNode rootNode = BuildNode(_root, parentEnabled: true, nextLookup, nextVirtualLookup);
        lock (_lookupSync)
        {
            _elementLookup = nextLookup;
            _virtualLookup = nextVirtualLookup;
        }

        lookup = nextLookup;
        return rootNode;
    }

    /// <inheritdoc />
    public MacAccessibilityNode? HitTestAccessibilityNode(MacPoint dipPoint)
    {
        if (!_root.IsVisible)
            return null;

        if (!TryMapPointToLocal(_root, dipPoint, out MacPoint rootPoint))
            return null;

        if (!_root.Bounds.IsEmpty && !_root.Bounds.Contains(rootPoint))
            return null;

        // Build the accessibility snapshot ONCE per call and reuse its direct child subtrees
        MacAccessibilityNode rootNode = BuildAccessibilityTreeCore(
            out Dictionary<int, WeakReference<MacElement>> lookup);

        bool rootTransformsChildren = _root.HasChildCoordinateTransform;

        // 1. Floating popup layer sits topmost (menus, popovers, dropdowns, tooltips)
        int popupRuntimeId = 0;
        if (_root.PopupLayer.HasOpenPopups && _root.PopupLayer.IsVisible)
        {
            popupRuntimeId = GetRuntimeId(_root.PopupLayer);
            MacAccessibilityNode? popupNode = FindChildNodeByRuntimeId(rootNode.Children, popupRuntimeId);
            if (popupNode != null)
            {
                MacPoint popupPoint = rootTransformsChildren
                    ? _root.TransformPointToChild(_root.PopupLayer, rootPoint)
                    : rootPoint;
                MacAccessibilityNode? popupHit = FindDeepestNodeAt(popupNode, popupPoint, dipPoint, lookup);
                if (popupHit != null && popupHit.RuntimeId != popupNode.RuntimeId)
                    return popupHit;
            }

            if (_root.PopupLayer.ActiveModalPopupContent != null)
                return rootNode;
        }

        // 2. Top-level FeedbackOverlay renders and hit-tests above modal overlays and below PopupLayer
        int feedbackRuntimeId = 0;
        MacElement? feedbackOverlay = _root.FeedbackOverlay;
        if (feedbackOverlay != null && feedbackOverlay.IsVisible)
        {
            feedbackRuntimeId = GetRuntimeId(feedbackOverlay);
            MacAccessibilityNode? feedbackNode = FindChildNodeByRuntimeId(rootNode.Children, feedbackRuntimeId);
            if (feedbackNode != null)
            {
                MacPoint feedbackPoint = rootTransformsChildren
                    ? _root.TransformPointToChild(feedbackOverlay, rootPoint)
                    : rootPoint;
                MacAccessibilityNode? feedbackHit = FindDeepestNodeAt(feedbackNode, feedbackPoint, dipPoint, lookup);
                if (feedbackHit != null)
                    return feedbackHit;
            }
        }

        // 3. Honor modal isolation when an active overlay is open (unless a popup or feedback item was hit first)
        MacElement? activeOverlay = _root.ActiveOverlay;
        if (activeOverlay != null && activeOverlay.IsVisible)
        {
            int overlayRuntimeId = GetRuntimeId(activeOverlay);
            MacAccessibilityNode? overlayNode = FindChildNodeByRuntimeId(rootNode.Children, overlayRuntimeId);
            if (overlayNode != null)
            {
                MacPoint overlayPoint = rootTransformsChildren
                    ? _root.TransformPointToChild(activeOverlay, rootPoint)
                    : rootPoint;
                MacAccessibilityNode? overlayHit = FindDeepestNodeAt(overlayNode, overlayPoint, dipPoint, lookup);
                return overlayHit ?? rootNode;
            }

            return rootNode;
        }

        // 4. Search remaining root children front-to-back using the transformed root-local point
        for (int i = rootNode.Children.Count - 1; i >= 0; i--)
        {
            MacAccessibilityNode childNode = rootNode.Children[i];
            if ((popupRuntimeId != 0 && childNode.RuntimeId == popupRuntimeId) ||
                (feedbackRuntimeId != 0 && childNode.RuntimeId == feedbackRuntimeId))
            {
                continue;
            }

            MacPoint childPoint = rootPoint;
            if (rootTransformsChildren)
            {
                MacElement? childElement = TryGetElement(lookup, childNode.RuntimeId);
                if (childElement != null)
                    childPoint = _root.TransformPointToChild(childElement, rootPoint);
            }

            MacAccessibilityNode? hit = FindDeepestNodeAt(childNode, childPoint, dipPoint, lookup);
            if (hit != null)
                return hit;
        }

        return rootNode;
    }

    /// <inheritdoc />
    public MacAccessibilityNode? GetFocusedAccessibilityNode()
    {
        if (!_root.FocusManager.ValidateFocus(_root))
            return null;

        MacElement? focused = _root.FocusManager.FocusedElement;
        if (focused == null || !IsEffectivelyVisible(focused))
            return null;

        var tempVirtualLookup = new Dictionary<int, VirtualTarget>();
        MacAccessibilityNode node = BuildNode(focused, focused.IsEffectivelyEnabled, lookup: null, tempVirtualLookup);
        if (tempVirtualLookup.Count > 0)
        {
            lock (_lookupSync)
            {
                foreach (KeyValuePair<int, VirtualTarget> pair in tempVirtualLookup)
                    _virtualLookup[pair.Key] = pair.Value;
            }
        }

        return node;
    }

    /// <inheritdoc />
    public bool FocusAccessibilityNode(int runtimeId)
    {
        if (TryResolveVirtualTarget(runtimeId, out VirtualTarget? virtualTarget, out MacElement? virtualOwner) &&
            virtualTarget != null &&
            virtualOwner != null)
        {
            if (!virtualOwner.IsEffectivelyEnabled)
                return false;

            bool ownerFocused = virtualOwner.IsFocusable && _root.FocusManager.SetFocus(virtualOwner);
            bool selected = TrySelectVirtualTarget(runtimeId, virtualTarget, virtualOwner);
            if (ownerFocused || selected)
                _root.InvalidateVisual();
            return ownerFocused || selected;
        }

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
        if (TryResolveVirtualTarget(runtimeId, out VirtualTarget? virtualTarget, out MacElement? virtualOwner) &&
            virtualTarget != null &&
            virtualOwner != null)
        {
            return TryInvokeVirtualTarget(runtimeId, virtualTarget, virtualOwner);
        }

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
                NotifyToggleStateChanged(toggleBtn, toggleBtn.IsChecked);
                return true;
            case MacDisclosureButton disclosureBtn:
                disclosureBtn.Toggle();
                NotifyExpandCollapseChanged(disclosureBtn, disclosureBtn.IsExpanded);
                return true;
            case MacExpander expander:
                expander.Toggle();
                NotifyExpandCollapseChanged(expander, expander.IsExpanded);
                return true;
            case MacCheckBox cb:
                cb.Toggle();
                NotifyToggleStateChanged(cb, cb.IsIndeterminate ? (bool?)null : cb.IsChecked);
                return true;
            case MacSwitch sw:
                sw.Toggle();
                NotifyToggleStateChanged(sw, sw.IsOn);
                return true;
            case MacRadioButton rb:
                rb.Select();
                NotifySelectionChanged(rb, rb.Label);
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
        if (TryResolveVirtualTarget(runtimeId, out VirtualTarget? virtualTarget, out MacElement? virtualOwner) &&
            virtualTarget != null &&
            virtualOwner != null)
        {
            return TryToggleVirtualTarget(runtimeId, virtualTarget, virtualOwner);
        }

        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element == null || !element.IsEffectivelyEnabled)
            return false;

        switch (element)
        {
            case MacCheckBox cb:
                cb.Toggle();
                NotifyToggleStateChanged(cb, cb.IsIndeterminate ? (bool?)null : cb.IsChecked);
                return true;
            case MacSwitch sw:
                sw.Toggle();
                NotifyToggleStateChanged(sw, sw.IsOn);
                return true;
            case MacRadioButton rb:
                rb.Select();
                NotifySelectionChanged(rb, rb.Label);
                return true;
            case MacToggleButton toggleBtn:
                toggleBtn.Toggle();
                NotifyToggleStateChanged(toggleBtn, toggleBtn.IsChecked);
                return true;
            case MacDisclosureButton disclosureBtn:
                disclosureBtn.Toggle();
                NotifyExpandCollapseChanged(disclosureBtn, disclosureBtn.IsExpanded);
                return true;
            case MacExpander expander:
                expander.Toggle();
                NotifyExpandCollapseChanged(expander, expander.IsExpanded);
                return true;
            default:
                return false;
        }
    }

    /// <inheritdoc />
    public bool SetAccessibilityNodeValue(int runtimeId, string value)
    {
        string next = value ?? string.Empty;

        if (TryResolveVirtualTarget(runtimeId, out VirtualTarget? virtualTarget, out MacElement? virtualOwner) &&
            virtualTarget != null &&
            virtualOwner != null)
        {
            return TrySetVirtualTargetValue(runtimeId, virtualTarget, virtualOwner, next);
        }

        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element == null || !element.IsEffectivelyEnabled)
            return false;

        switch (element)
        {
            case MacTextField tf:
            {
                if (tf.IsReadOnly)
                    return false;
                string oldVal = tf.IsPassword ? new string('\u2022', tf.Text.Length) : tf.Text;
                tf.Text = next;
                NotifyValueChanged(tf, oldVal, tf.IsPassword ? new string('\u2022', tf.Text.Length) : tf.Text);
                return true;
            }
            case MacTextArea ta:
            {
                if (ta.IsReadOnly)
                    return false;
                string oldVal = ta.Text;
                ta.Text = next;
                NotifyValueChanged(ta, oldVal, ta.Text);
                return true;
            }
            case MacCodeEditor ce:
            {
                if (ce.IsReadOnly)
                    return false;
                string oldVal = ce.Text;
                ce.Text = next;
                NotifyValueChanged(ce, oldVal, ce.Text);
                return true;
            }
            case MacEditableComboBox ecb:
            {
                if (ecb.IsReadOnly)
                    return false;
                string oldVal = ecb.Text;
                ecb.Text = next;
                NotifyValueChanged(ecb, oldVal, ecb.Text);
                return true;
            }
            case MacAutoCompleteBox acb:
            {
                if (acb.IsReadOnly)
                    return false;
                string oldVal = acb.Text;
                acb.Text = next;
                NotifyValueChanged(acb, oldVal, acb.Text);
                return true;
            }
            case MacNumericUpDown nud:
                if (double.TryParse(next, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double nudVal) ||
                    double.TryParse(next, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out nudVal))
                {
                    string oldVal = nud.Value.ToString("0.##", CultureInfo.InvariantCulture);
                    nud.Value = nudVal;
                    NotifyValueChanged(nud, oldVal, nud.Value.ToString("0.##", CultureInfo.InvariantCulture));
                    return true;
                }
                return false;
            case MacStepper stepper:
                if (double.TryParse(next, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double stepVal) ||
                    double.TryParse(next, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out stepVal))
                {
                    string oldVal = stepper.Value.ToString("0.##", CultureInfo.InvariantCulture);
                    stepper.Value = stepVal;
                    NotifyValueChanged(stepper, oldVal, stepper.Value.ToString("0.##", CultureInfo.InvariantCulture));
                    return true;
                }
                return false;
            case MacSlider slider:
                if (double.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out double sliderVal) ||
                    double.TryParse(next, NumberStyles.Float, CultureInfo.CurrentCulture, out sliderVal))
                {
                    string oldVal = slider.Value.ToString("0.##", CultureInfo.InvariantCulture);
                    slider.Value = sliderVal;
                    NotifyValueChanged(slider, oldVal, slider.Value.ToString("0.##", CultureInfo.InvariantCulture));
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
                case MacStepper stepper:
                    value = stepper.Value;
                    min = stepper.Minimum;
                    max = stepper.Maximum;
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
            {
                string oldVal = slider.Value.ToString("0.##", CultureInfo.InvariantCulture);
                slider.Value = value;
                NotifyValueChanged(slider, oldVal, slider.Value.ToString("0.##", CultureInfo.InvariantCulture));
                return true;
            }
            case MacNumericUpDown nud:
            {
                string oldVal = nud.Value.ToString("0.##", CultureInfo.InvariantCulture);
                nud.Value = value;
                NotifyValueChanged(nud, oldVal, nud.Value.ToString("0.##", CultureInfo.InvariantCulture));
                return true;
            }
            case MacStepper stepper:
            {
                string oldVal = stepper.Value.ToString("0.##", CultureInfo.InvariantCulture);
                stepper.Value = value;
                NotifyValueChanged(stepper, oldVal, stepper.Value.ToString("0.##", CultureInfo.InvariantCulture));
                return true;
            }
            case MacProgressBar:
                // Progress indicators are read-only for assistive technologies (UIA RangeValue.IsReadOnly = true).
                return false;
            default:
                return false;
        }
    }

    /// <inheritdoc />
    public bool TrySelectItem(int runtimeId)
    {
        if (TryResolveVirtualTarget(runtimeId, out VirtualTarget? virtualTarget, out MacElement? virtualOwner) &&
            virtualTarget != null &&
            virtualOwner != null)
        {
            return TrySelectVirtualTarget(runtimeId, virtualTarget, virtualOwner);
        }

        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element == null || !element.IsEffectivelyEnabled)
            return false;

        switch (element)
        {
            case MacRadioButton rb:
                rb.Select();
                NotifySelectionChanged(rb, rb.Label);
                return true;
            case MacToggleButton tb:
                tb.IsChecked = true;
                NotifySelectionChanged(tb, tb.Text);
                return true;
            default:
                return false;
        }
    }

    /// <inheritdoc />
    public bool TryExpandCollapse(int runtimeId, bool expand)
    {
        if (TryResolveVirtualTarget(runtimeId, out VirtualTarget? virtualTarget, out MacElement? virtualOwner) &&
            virtualTarget != null &&
            virtualOwner != null)
        {
            return TryExpandCollapseVirtualTarget(runtimeId, virtualTarget, virtualOwner, expand);
        }

        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element == null || !element.IsEffectivelyEnabled)
            return false;

        switch (element)
        {
            case MacExpander expander:
                expander.IsExpanded = expand;
                NotifyExpandCollapseChanged(expander, expander.IsExpanded);
                return true;
            case MacDisclosureButton disclosureBtn:
                disclosureBtn.IsExpanded = expand;
                NotifyExpandCollapseChanged(disclosureBtn, disclosureBtn.IsExpanded);
                return true;
            case MacPopUpButton pop:
                pop.IsOpen = expand;
                NotifyExpandCollapseChanged(pop, pop.IsOpen);
                return true;
            case MacEditableComboBox ecb:
                if (expand)
                    ecb.OpenDropDown();
                else
                    ecb.CloseDropDown();
                NotifyExpandCollapseChanged(ecb, ecb.IsOpen);
                return true;
            case MacAutoCompleteBox acb:
                if (expand)
                    acb.OpenDropDown();
                else
                    acb.CloseDropDown();
                NotifyExpandCollapseChanged(acb, acb.IsDropDownOpen);
                return true;
            case MacMultiSelect multi:
                if (expand)
                    multi.OpenDropDown();
                else
                    multi.CloseDropDown();
                NotifyExpandCollapseChanged(multi, multi.IsOpen);
                return true;
            case MacTreeSelect treeSelect:
                if (expand)
                    treeSelect.OpenDropDown();
                else
                    treeSelect.CloseDropDown();
                NotifyExpandCollapseChanged(treeSelect, treeSelect.IsOpen);
                return true;
            case MacCascader cascader:
                if (expand)
                    cascader.OpenPopup();
                else
                    cascader.ClosePopup();
                NotifyExpandCollapseChanged(cascader, cascader.IsOpen);
                return true;
            case MacDatePicker datePicker:
                if (expand)
                    datePicker.OpenCalendar();
                else
                    datePicker.CloseCalendar();
                NotifyExpandCollapseChanged(datePicker, datePicker.IsCalendarOpen);
                return true;
            case MacDateRangePicker dateRangePicker:
                dateRangePicker.IsOpen = expand;
                NotifyExpandCollapseChanged(dateRangePicker, dateRangePicker.IsOpen);
                return true;
            case MacDateTimePicker dateTimePicker:
                if (expand)
                    dateTimePicker.Open();
                else
                    dateTimePicker.Close();
                NotifyExpandCollapseChanged(dateTimePicker, dateTimePicker.IsOpen);
                return true;
            case MacDropDownButton dropDownBtn:
                dropDownBtn.IsOpen = expand;
                NotifyExpandCollapseChanged(dropDownBtn, dropDownBtn.IsOpen);
                return true;
            case MacSplitButton splitBtn:
                splitBtn.IsDropDownOpen = expand;
                NotifyExpandCollapseChanged(splitBtn, splitBtn.IsDropDownOpen);
                return true;
            case MacCollapse collapse:
                if (expand)
                    collapse.ExpandAll();
                else
                    collapse.CollapseAll();
                NotifyExpandCollapseChanged(collapse, expand);
                return true;
            case MacMenuBar menuBar:
                if (expand)
                {
                    if (menuBar.Menus.Count == 0)
                        return false;
                    menuBar.OpenMenu(0);
                }
                else
                {
                    menuBar.CloseActiveMenu();
                }
                NotifyExpandCollapseChanged(menuBar, menuBar.ActiveMenuIndex >= 0);
                return true;
            case MacContextMenu contextMenu:
                if (!expand)
                {
                    contextMenu.Close();
                    NotifyExpandCollapseChanged(contextMenu, false);
                    return true;
                }
                return contextMenu.IsOpen;
            default:
                return false;
        }
    }

    /// <inheritdoc />
    public bool TryScroll(int runtimeId, double? horizontalPercent, double? verticalPercent)
    {
        bool hasH = TryNormalizeScrollPercent(horizontalPercent, out double hFraction);
        bool hasV = TryNormalizeScrollPercent(verticalPercent, out double vFraction);
        if (!hasH && !hasV)
            return false;

        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element == null || !element.IsEffectivelyEnabled)
            return false;

        switch (element)
        {
            case MacScrollViewer sv:
            {
                bool scrolled = false;
                float nextX = sv.ScrollOffsetX;
                float nextY = sv.ScrollOffsetY;
                if (hasH && sv.HorizontalScrollEnabled && sv.MaxScrollOffsetX > 0.5f)
                {
                    nextX = (float)(hFraction * sv.MaxScrollOffsetX);
                    scrolled = true;
                }

                if (hasV && sv.VerticalScrollEnabled && sv.MaxScrollOffsetY > 0.5f)
                {
                    nextY = (float)(vFraction * sv.MaxScrollOffsetY);
                    scrolled = true;
                }

                if (scrolled)
                    sv.ScrollTo(nextX, nextY);
                return scrolled;
            }
            case MacDataGrid dg:
            {
                bool scrolled = false;
                if (hasH && dg.MaxScrollOffsetX > 0.5f)
                {
                    dg.ScrollOffsetX = (float)(hFraction * dg.MaxScrollOffsetX);
                    scrolled = true;
                }

                if (hasV && dg.MaxScrollOffsetY > 0.5f)
                {
                    dg.ScrollOffsetY = (float)(vFraction * dg.MaxScrollOffsetY);
                    scrolled = true;
                }

                return scrolled;
            }
            case MacTreeView tv:
            {
                bool scrolled = false;
                if (hasH && tv.MaxScrollOffsetX > 0.5f)
                {
                    tv.ScrollOffsetX = (float)(hFraction * tv.MaxScrollOffsetX);
                    scrolled = true;
                }

                if (hasV && tv.MaxScrollOffsetY > 0.5f)
                {
                    tv.ScrollOffsetY = (float)(vFraction * tv.MaxScrollOffsetY);
                    scrolled = true;
                }

                return scrolled;
            }
            case MacTreeDataGrid tdg:
            {
                bool scrolled = false;
                if (hasH && tdg.MaxScrollOffsetX > 0.5f)
                {
                    tdg.ScrollOffsetX = (float)(hFraction * tdg.MaxScrollOffsetX);
                    scrolled = true;
                }

                if (hasV && tdg.MaxScrollOffsetY > 0.5f)
                {
                    tdg.ScrollOffsetY = (float)(vFraction * tdg.MaxScrollOffsetY);
                    scrolled = true;
                }

                return scrolled;
            }
            case MacVirtualListView vlv:
            {
                if (hasV && vlv.MaxScrollOffsetY > 0.5f)
                {
                    vlv.ScrollOffsetY = (float)(vFraction * vlv.MaxScrollOffsetY);
                    return true;
                }
                return false;
            }
            case MacCollectionView cv:
            {
                if (hasV && cv.MaxScrollOffsetY > 0.5f)
                {
                    cv.ScrollOffsetY = (float)(vFraction * cv.MaxScrollOffsetY);
                    return true;
                }
                return false;
            }
            case MacSidebar sb:
            {
                if (hasV && sb.MaxScrollOffsetY > 0.5f)
                {
                    sb.ScrollOffsetY = (float)(vFraction * sb.MaxScrollOffsetY);
                    return true;
                }
                return false;
            }
            case MacTextArea ta:
            {
                bool scrolled = false;
                if (hasH && ta.HorizontalScrollBar.MaxOffset > 0.5f)
                {
                    ta.ScrollOffsetX = (float)(hFraction * ta.HorizontalScrollBar.MaxOffset);
                    scrolled = true;
                }

                if (hasV && ta.ScrollBar.MaxOffset > 0.5f)
                {
                    ta.ScrollOffsetY = (float)(vFraction * ta.ScrollBar.MaxOffset);
                    scrolled = true;
                }

                return scrolled;
            }
            case MacCodeEditor ce:
            {
                bool scrolled = false;
                if (hasH && ce.HorizontalScrollBar.MaxOffset > 0.5f)
                {
                    ce.ScrollOffsetX = (float)(hFraction * ce.HorizontalScrollBar.MaxOffset);
                    scrolled = true;
                }

                if (hasV && ce.ScrollBar.MaxOffset > 0.5f)
                {
                    ce.ScrollOffsetY = (float)(vFraction * ce.ScrollBar.MaxOffset);
                    scrolled = true;
                }

                return scrolled;
            }
            default:
                return false;
        }
    }

    /// <inheritdoc />
    public MacAccessibilityNode? TryGetGridCell(int gridRuntimeId, int row, int column)
    {
        if (row < 0 || column < 0)
            return null;

        MacElement? element = ResolveElementByRuntimeId(gridRuntimeId);
        if (element == null)
            return null;

        bool effectiveEnabled = element.IsEffectivelyEnabled;

        if (element is MacDataGrid dg)
        {
            IReadOnlyList<MacDataGridColumn> cols = dg.VisibleColumns;
            if (row >= dg.ViewItems.Count || column >= cols.Count)
                return null;

            MacDataGridColumn col = cols[column];
            object item = dg.ViewItems[row];
            string cellText = GetDataGridCellText(item, col);
            int cellId = GetVirtualRuntimeId(dg, VirtualItemKind.DataGridCell, row, column);
            MacRect bounds = ComputeDataGridCellBounds(dg, cols, row, column);
            bool? checkState = col.IsCheckBoxColumn && col.CheckStateSelector != null
                ? col.CheckStateSelector(item)
                : (bool?)null;

            RegisterVirtualTarget(cellId, new VirtualTarget(new WeakReference<MacElement>(dg), VirtualItemKind.DataGridCell, row, column));

            return new MacAccessibilityNode(
                runtimeId: cellId,
                name: !string.IsNullOrEmpty(cellText) ? cellText : col.Header,
                role: MacAccessibilityRole.DataItem,
                bounds: bounds,
                value: cellText,
                helpText: col.Header,
                isEnabled: effectiveEnabled,
                isFocused: false,
                isFocusable: effectiveEnabled,
                isChecked: checkState)
            {
                IsSelected = dg.Selection.IsSelected(row),
                RowIndex = row,
                ColumnIndex = column,
                IsReadOnly = !col.IsEditable
            };
        }

        if (element is MacTreeDataGrid tdg)
        {
            IReadOnlyList<MacFlattenedTreeRow> rows = tdg.VisibleRows;
            IReadOnlyList<MacTreeColumn> cols = tdg.Columns;
            if (row >= rows.Count || column >= cols.Count)
                return null;

            MacTreeNode treeNode = rows[row].Node;
            MacTreeColumn col = cols[column];
            string cellText = column == 0
                ? (!string.IsNullOrEmpty(treeNode.Label) ? treeNode.Label : treeNode.GetColumnValue(col.Key))
                : treeNode.GetColumnValue(col.Key);
            int cellId = GetVirtualRuntimeId(tdg, VirtualItemKind.TreeDataGridCell, row, column);
            MacRect bounds = ComputeTreeDataGridCellBounds(tdg, cols, row, column);
            bool expandable = column == 0 && (treeNode.HasChildren || treeNode.HasUnrealizedChildren);

            RegisterVirtualTarget(
                cellId,
                new VirtualTarget(
                    new WeakReference<MacElement>(tdg),
                    VirtualItemKind.TreeDataGridCell,
                    row,
                    column,
                    new WeakReference<MacTreeNode>(treeNode)));

            return new MacAccessibilityNode(
                runtimeId: cellId,
                name: !string.IsNullOrEmpty(cellText) ? cellText : col.Header,
                role: MacAccessibilityRole.DataItem,
                bounds: bounds,
                value: cellText,
                helpText: col.Header,
                isEnabled: effectiveEnabled && treeNode.IsEnabled,
                isFocused: false,
                isFocusable: effectiveEnabled && treeNode.IsEnabled)
            {
                IsSelected = tdg.IsNodeSelected(treeNode),
                IsExpanded = expandable ? treeNode.IsExpanded : (bool?)null,
                RowIndex = row,
                ColumnIndex = column,
                IsReadOnly = true
            };
        }

        if (element is MacCollectionView cv)
        {
            int cols = Math.Max(1, cv.ColumnsCount);
            if (column >= cols)
                return null;

            int index = row * cols + column;
            if (index < 0 || index >= cv.ItemCount)
                return null;

            object? dataItem = cv.ItemsSource != null && index < cv.ItemsSource.Count ? cv.ItemsSource[index] : null;
            string label = ResolveCollectionViewItemLabel(cv, index, dataItem);
            string? subtitle = cv.ItemSubtitleSelector?.Invoke(dataItem);
            int itemId = GetVirtualRuntimeId(cv, VirtualItemKind.CollectionViewItem, index);
            MacRect bounds = !cv.Bounds.IsEmpty ? cv.TransformRectToWindow(cv.GetItemBounds(index)) : MacRect.Empty;

            RegisterVirtualTarget(itemId, new VirtualTarget(new WeakReference<MacElement>(cv), VirtualItemKind.CollectionViewItem, index));

            return new MacAccessibilityNode(
                runtimeId: itemId,
                name: label,
                role: MacAccessibilityRole.ListItem,
                bounds: bounds,
                value: subtitle,
                isEnabled: effectiveEnabled,
                isFocused: false,
                isFocusable: effectiveEnabled)
            {
                IsSelected = cv.IsIndexSelected(index),
                RowIndex = row,
                ColumnIndex = column,
                IsReadOnly = true
            };
        }

        return null;
    }

    /// <inheritdoc />
    public bool TryGetTextRange(int runtimeId, out string text, out int selectionStart, out int selectionLength)
    {
        MacElement? element = ResolveElementByRuntimeId(runtimeId);
        if (element != null)
        {
            switch (element)
            {
                case MacTextField tf:
                {
                    text = tf.IsPassword && !tf.IsPasswordRevealed
                        ? new string('\u2022', tf.Text.Length)
                        : tf.Text;
                    MacTextSelection sel = tf.Selection.Clamp(text.Length);
                    selectionStart = sel.Start;
                    selectionLength = sel.Length;
                    return true;
                }
                case MacTextArea ta:
                {
                    text = ta.Text;
                    MacTextSelection sel = ta.Selection.Clamp(text.Length);
                    selectionStart = sel.Start;
                    selectionLength = sel.Length;
                    return true;
                }
                case MacCodeEditor ce:
                {
                    text = ce.Text;
                    MacTextSelection sel = ce.Selection.Clamp(text.Length);
                    selectionStart = sel.Start;
                    selectionLength = sel.Length;
                    return true;
                }
                case MacEditableComboBox ecb:
                {
                    text = ecb.Text;
                    selectionStart = MathHelper.Clamp(ecb.SelectionStart, 0, text.Length);
                    selectionLength = MathHelper.Clamp(ecb.SelectionLength, 0, text.Length - selectionStart);
                    return true;
                }
                case MacAutoCompleteBox acb:
                {
                    text = acb.Text;
                    selectionStart = MathHelper.Clamp(acb.SelectionStart, 0, text.Length);
                    selectionLength = MathHelper.Clamp(acb.SelectionLength, 0, text.Length - selectionStart);
                    return true;
                }
                case MacSelectableText st:
                {
                    text = st.Text;
                    MacTextSelection sel = st.Selection.Clamp(text.Length);
                    selectionStart = sel.Start;
                    selectionLength = sel.Length;
                    return true;
                }
                case MacRichTextBlock rtb:
                {
                    text = rtb.FormattedText.PlainText;
                    MacTextSelection sel = rtb.Selection.Clamp(text.Length);
                    selectionStart = sel.Start;
                    selectionLength = sel.Length;
                    return true;
                }
                case MacMarkdownView md:
                {
                    text = md.PlainText;
                    selectionStart = MathHelper.Clamp(md.SelectionStart, 0, text.Length);
                    selectionLength = MathHelper.Clamp(md.SelectionLength, 0, text.Length - selectionStart);
                    return true;
                }
                case MacNumericUpDown nud:
                {
                    text = nud.DisplayText;
                    selectionStart = 0;
                    selectionLength = 0;
                    return true;
                }
                case MacLabel lbl:
                {
                    text = lbl.Text;
                    selectionStart = 0;
                    selectionLength = 0;
                    return true;
                }
            }
        }

        text = string.Empty;
        selectionStart = 0;
        selectionLength = 0;
        return false;
    }

    private static bool IsVirtualRuntimeId(int runtimeId) => runtimeId > VirtualRuntimeIdBase;

    private static int GetVirtualRuntimeId(MacElement owner, VirtualItemKind kind, int index, int subIndex = -1)
    {
        VirtualIdTable table = VirtualIdTables.GetValue(owner, static _ => new VirtualIdTable());
        return table.GetOrCreateIndexedId(new VirtualIdKey((byte)kind, index, subIndex));
    }

    private static int GetVirtualRuntimeIdByKey(MacElement owner, VirtualItemKind kind, string key)
    {
        VirtualIdTable table = VirtualIdTables.GetValue(owner, static _ => new VirtualIdTable());
        return table.GetOrCreateKeyedId(((byte)kind).ToString(CultureInfo.InvariantCulture) + ":" + key);
    }

    private static int GetVirtualTreeNodeRuntimeId(MacElement owner, MacTreeNode node)
    {
        VirtualIdTable table = VirtualIdTables.GetValue(owner, static _ => new VirtualIdTable());
        return table.GetOrCreateTreeNodeId(node);
    }

    private void RegisterVirtualTarget(int virtualRuntimeId, VirtualTarget target)
    {
        lock (_lookupSync)
        {
            _virtualLookup[virtualRuntimeId] = target;
        }
    }

    private bool TryResolveVirtualTarget(int runtimeId, out VirtualTarget? target, out MacElement? owner)
    {
        target = null;
        owner = null;

        if (!IsVirtualRuntimeId(runtimeId))
            return false;

        VirtualTarget? cached;
        lock (_lookupSync)
        {
            _virtualLookup.TryGetValue(runtimeId, out cached);
        }

        if (cached != null &&
            cached.Owner.TryGetTarget(out MacElement? resolvedOwner) &&
            resolvedOwner != null &&
            IsAttachedToRoot(resolvedOwner, _root) &&
            IsEffectivelyVisible(resolvedOwner))
        {
            target = cached;
            owner = resolvedOwner;
            return true;
        }

        return false;
    }

    private bool TrySelectVirtualTarget(int virtualRuntimeId, VirtualTarget target, MacElement owner)
    {
        if (!owner.IsEffectivelyEnabled)
            return false;

        switch (target.Kind)
        {
            case VirtualItemKind.DataGridRow:
            case VirtualItemKind.DataGridCell:
                if (owner is MacDataGrid dg &&
                    target.Index >= 0 &&
                    target.Index < dg.ViewItems.Count &&
                    dg.Selection.SelectionMode != MacSelectionMode.None)
                {
                    dg.Selection.Select(target.Index);
                    dg.InvalidateVisual();
                    RaiseVirtualSelectionEvent(virtualRuntimeId, MacAccessibilityRole.DataItem, dg, GetDataGridRowSummaryName(dg, target.Index));
                    return true;
                }
                return false;

            case VirtualItemKind.TreeViewItem:
                if (owner is MacTreeView tv &&
                    tv.SelectionMode != MacSelectionMode.None &&
                    TryGetTreeNode(target, out MacTreeNode? tvNode) &&
                    tvNode != null &&
                    tvNode.IsEnabled)
                {
                    tv.SelectNode(tvNode);
                    tv.EnsureNodeVisible(tvNode);
                    RaiseVirtualSelectionEvent(virtualRuntimeId, MacAccessibilityRole.TreeItem, tv, tvNode.Label);
                    return true;
                }
                return false;

            case VirtualItemKind.TreeDataGridItem:
            case VirtualItemKind.TreeDataGridCell:
                if (owner is MacTreeDataGrid tdg &&
                    tdg.SelectionMode != MacSelectionMode.None &&
                    TryGetTreeNode(target, out MacTreeNode? tdgNode) &&
                    tdgNode != null &&
                    tdgNode.IsEnabled)
                {
                    tdg.SelectNode(tdgNode);
                    tdg.EnsureNodeVisible(tdgNode);
                    RaiseVirtualSelectionEvent(
                        virtualRuntimeId,
                        target.Kind == VirtualItemKind.TreeDataGridCell ? MacAccessibilityRole.DataItem : MacAccessibilityRole.TreeItem,
                        tdg,
                        tdgNode.Label);
                    return true;
                }
                return false;

            case VirtualItemKind.ListViewItem:
                if (owner is MacListView lv && target.Index >= 0 && target.Index < lv.Items.Count)
                {
                    lv.SelectedIndex = target.Index;
                    RaiseVirtualSelectionEvent(virtualRuntimeId, MacAccessibilityRole.ListItem, lv, lv.Items[target.Index].Title);
                    return true;
                }
                return false;

            case VirtualItemKind.VirtualListItem:
                if (owner is MacVirtualListView vlv &&
                    target.Index >= 0 &&
                    target.Index < vlv.ItemCount &&
                    vlv.Selection.SelectionMode != MacSelectionMode.None)
                {
                    vlv.Selection.Select(target.Index);
                    vlv.InvalidateVisual();
                    string label = vlv.TextProvider?.Invoke(target.Index)
                        ?? ("Item " + (target.Index + 1).ToString(CultureInfo.InvariantCulture));
                    RaiseVirtualSelectionEvent(virtualRuntimeId, MacAccessibilityRole.ListItem, vlv, label);
                    return true;
                }
                return false;

            case VirtualItemKind.CollectionViewItem:
                if (owner is MacCollectionView cv &&
                    target.Index >= 0 &&
                    target.Index < cv.ItemCount &&
                    cv.SelectionMode != MacSelectionMode.None)
                {
                    cv.SelectedIndex = target.Index;
                    object? dataItem = cv.ItemsSource != null && target.Index < cv.ItemsSource.Count ? cv.ItemsSource[target.Index] : null;
                    RaiseVirtualSelectionEvent(virtualRuntimeId, MacAccessibilityRole.ListItem, cv, ResolveCollectionViewItemLabel(cv, target.Index, dataItem));
                    return true;
                }
                return false;

            case VirtualItemKind.TabViewItem:
                if (owner is MacTabView tabView && target.Index >= 0 && target.Index < tabView.Tabs.Count)
                {
                    tabView.SelectTab(target.Index);
                    RaiseVirtualSelectionEvent(virtualRuntimeId, MacAccessibilityRole.TabItem, tabView, tabView.Tabs[target.Index].Title);
                    return true;
                }
                return false;

            case VirtualItemKind.TabStripItem:
                if (owner is MacTabStrip tabStrip &&
                    target.Index >= 0 &&
                    target.Index < tabStrip.Items.Count &&
                    tabStrip.Items[target.Index].IsEnabled)
                {
                    tabStrip.SelectedIndex = target.Index;
                    RaiseVirtualSelectionEvent(virtualRuntimeId, MacAccessibilityRole.TabItem, tabStrip, tabStrip.Items[target.Index].Title);
                    return true;
                }
                return false;

            case VirtualItemKind.SegmentedControlItem:
                if (owner is MacSegmentedControl seg && target.Index >= 0 && target.Index < seg.Segments.Count)
                {
                    seg.Select(target.Index);
                    RaiseVirtualSelectionEvent(virtualRuntimeId, MacAccessibilityRole.Button, seg, seg.Segments[target.Index]);
                    return true;
                }
                return false;

            case VirtualItemKind.SidebarItem:
                if (owner is MacSidebar sidebar && TryResolveSidebarItem(sidebar, target, out MacSidebarItem? sidebarItem) && sidebarItem != null)
                {
                    sidebar.Select(sidebarItem.Id);
                    sidebar.EnsureSelectedItemVisible();
                    RaiseVirtualSelectionEvent(virtualRuntimeId, MacAccessibilityRole.ListItem, sidebar, sidebarItem.Title);
                    return true;
                }
                return false;

            case VirtualItemKind.MenuBarItem:
                if (owner is MacMenuBar menuBar &&
                    target.Index >= 0 &&
                    target.Index < menuBar.Menus.Count &&
                    menuBar.Menus[target.Index].IsEnabled)
                {
                    menuBar.OpenMenu(target.Index);
                    RaiseVirtualEvent(
                        MacAccessibilityEventKind.ExpandCollapseChanged,
                        virtualRuntimeId,
                        MacAccessibilityRole.MenuItem,
                        menuBar.Menus[target.Index].Title,
                        oldValue: "Collapsed",
                        newValue: "Expanded");
                    return true;
                }
                return false;

            case VirtualItemKind.ContextMenuItem:
                if (owner is MacContextMenu contextMenu &&
                    target.Index >= 0 &&
                    target.Index < contextMenu.Items.Count &&
                    !contextMenu.Items[target.Index].IsSeparator &&
                    contextMenu.Items[target.Index].IsEnabled)
                {
                    contextMenu.HoveredIndex = target.Index;
                    RaiseVirtualSelectionEvent(virtualRuntimeId, MacAccessibilityRole.MenuItem, contextMenu, contextMenu.Items[target.Index].Title);
                    return true;
                }
                return false;

            default:
                return false;
        }
    }

    private bool TryInvokeVirtualTarget(int virtualRuntimeId, VirtualTarget target, MacElement owner)
    {
        if (!owner.IsEffectivelyEnabled)
            return false;

        switch (target.Kind)
        {
            case VirtualItemKind.DataGridHeaderItem:
                if (owner is MacDataGrid dg && target.Index >= 0 && target.Index < dg.VisibleColumns.Count)
                {
                    MacDataGridColumn col = dg.VisibleColumns[target.Index];
                    if (!col.IsSortable)
                        return false;
                    dg.ApplyColumnSort(col);
                    NotifyStructureChanged(dg);
                    return true;
                }
                return false;

            case VirtualItemKind.TreeDataGridHeaderItem:
                if (owner is MacTreeDataGrid tdg && target.Index >= 0 && target.Index < tdg.Columns.Count)
                {
                    MacTreeColumn col = tdg.Columns[target.Index];
                    if (!col.IsSortable)
                        return false;
                    tdg.SortByColumn(target.Index);
                    NotifyStructureChanged(tdg);
                    return true;
                }
                return false;

            case VirtualItemKind.DataGridCell:
                if (owner is MacDataGrid dgCell &&
                    target.Index >= 0 &&
                    target.Index < dgCell.ViewItems.Count &&
                    target.SubIndex >= 0 &&
                    target.SubIndex < dgCell.VisibleColumns.Count)
                {
                    MacDataGridColumn col = dgCell.VisibleColumns[target.SubIndex];
                    if (col.IsCheckBoxColumn && col.CheckStateSelector != null && col.CheckStateSetter != null)
                        return TryToggleVirtualTarget(virtualRuntimeId, target, owner);

                    return TrySelectVirtualTarget(virtualRuntimeId, target, owner);
                }
                return false;

            case VirtualItemKind.MenuBarItem:
                if (owner is MacMenuBar menuBar &&
                    target.Index >= 0 &&
                    target.Index < menuBar.Menus.Count &&
                    menuBar.Menus[target.Index].IsEnabled)
                {
                    bool willOpen = menuBar.ActiveMenuIndex != target.Index;
                    if (willOpen)
                        menuBar.OpenMenu(target.Index);
                    else
                        menuBar.CloseActiveMenu();

                    RaiseVirtualEvent(
                        MacAccessibilityEventKind.ExpandCollapseChanged,
                        virtualRuntimeId,
                        MacAccessibilityRole.MenuItem,
                        menuBar.Menus[target.Index].Title,
                        oldValue: willOpen ? "Collapsed" : "Expanded",
                        newValue: willOpen ? "Expanded" : "Collapsed");
                    return true;
                }
                return false;

            case VirtualItemKind.ContextMenuItem:
                if (owner is MacContextMenu contextMenu && target.Index >= 0 && target.Index < contextMenu.Items.Count)
                {
                    return contextMenu.InvokeItem(target.Index);
                }
                return false;

            default:
                return TrySelectVirtualTarget(virtualRuntimeId, target, owner);
        }
    }

    private bool TryToggleVirtualTarget(int virtualRuntimeId, VirtualTarget target, MacElement owner)
    {
        if (!owner.IsEffectivelyEnabled)
            return false;

        switch (target.Kind)
        {
            case VirtualItemKind.DataGridCell:
                if (owner is MacDataGrid dg &&
                    target.Index >= 0 &&
                    target.Index < dg.ViewItems.Count &&
                    target.SubIndex >= 0 &&
                    target.SubIndex < dg.VisibleColumns.Count)
                {
                    MacDataGridColumn col = dg.VisibleColumns[target.SubIndex];
                    if (!col.IsCheckBoxColumn || col.CheckStateSelector == null || col.CheckStateSetter == null)
                        return false;

                    object item = dg.ViewItems[target.Index];
                    bool nextState = !col.CheckStateSelector(item);
                    col.CheckStateSetter(item, nextState);
                    dg.InvalidateVisual();
                    RaiseVirtualEvent(
                        MacAccessibilityEventKind.ToggleStateChanged,
                        virtualRuntimeId,
                        MacAccessibilityRole.DataItem,
                        col.Header,
                        oldValue: nextState ? "Off" : "On",
                        newValue: nextState ? "On" : "Off");
                    return true;
                }
                return false;

            case VirtualItemKind.TreeViewItem:
                if (owner is MacTreeView tv && TryGetTreeNode(target, out MacTreeNode? tvNode) && tvNode != null && tvNode.IsEnabled)
                {
                    if (tv.ShowCheckBoxes)
                    {
                        bool nextChecked = tvNode.CheckState != MacCheckState.Checked;
                        tv.SetChecked(tvNode, nextChecked);
                        RaiseVirtualEvent(
                            MacAccessibilityEventKind.ToggleStateChanged,
                            virtualRuntimeId,
                            MacAccessibilityRole.TreeItem,
                            tvNode.Label,
                            oldValue: nextChecked ? "Off" : "On",
                            newValue: nextChecked ? "On" : "Off");
                        return true;
                    }

                    if (tvNode.HasChildren || tvNode.HasUnrealizedChildren)
                        return TryExpandCollapseVirtualTarget(virtualRuntimeId, target, owner, !tvNode.IsExpanded);
                }
                return false;

            case VirtualItemKind.TreeDataGridItem:
                if (owner is MacTreeDataGrid tdg && TryGetTreeNode(target, out MacTreeNode? tdgNode) && tdgNode != null && tdgNode.IsEnabled)
                {
                    if (tdgNode.HasChildren || tdgNode.HasUnrealizedChildren)
                        return TryExpandCollapseVirtualTarget(virtualRuntimeId, target, owner, !tdgNode.IsExpanded);
                }
                return false;

            case VirtualItemKind.ContextMenuItem:
                if (owner is MacContextMenu cm &&
                    target.Index >= 0 &&
                    target.Index < cm.Items.Count &&
                    !cm.Items[target.Index].IsSeparator &&
                    cm.Items[target.Index].IsEnabled)
                {
                    MacMenuItem item = cm.Items[target.Index];
                    bool nextChecked = !item.IsChecked;
                    item.IsChecked = nextChecked;
                    cm.InvalidateVisual();
                    RaiseVirtualEvent(
                        MacAccessibilityEventKind.ToggleStateChanged,
                        virtualRuntimeId,
                        MacAccessibilityRole.MenuItem,
                        item.Title,
                        oldValue: nextChecked ? "Off" : "On",
                        newValue: nextChecked ? "On" : "Off");
                    return true;
                }
                return false;

            default:
                return false;
        }
    }

    private bool TrySetVirtualTargetValue(int virtualRuntimeId, VirtualTarget target, MacElement owner, string value)
    {
        if (!owner.IsEffectivelyEnabled)
            return false;

        if (target.Kind == VirtualItemKind.DataGridCell &&
            owner is MacDataGrid dg &&
            target.Index >= 0 &&
            target.Index < dg.ViewItems.Count &&
            target.SubIndex >= 0 &&
            target.SubIndex < dg.VisibleColumns.Count)
        {
            MacDataGridColumn col = dg.VisibleColumns[target.SubIndex];
            if (!col.IsEditable)
                return false;

            object item = dg.ViewItems[target.Index];
            string oldVal = GetDataGridCellText(item, col);

            if (col.ValueSetter != null)
            {
                col.ValueSetter(item, value);
            }
            else if (item is MacDataGridRow row && !string.IsNullOrEmpty(col.Key))
            {
                row[col.Key] = value;
            }
            else if (item is IDictionary<string, object?> dict && !string.IsNullOrEmpty(col.Key))
            {
                dict[col.Key] = value;
            }
            else if (item is IDictionary<string, string> strDict && !string.IsNullOrEmpty(col.Key))
            {
                strDict[col.Key] = value;
            }
            else
            {
                return false;
            }

            dg.InvalidateSummaries();
            dg.InvalidateVisual();
            RaiseVirtualEvent(
                MacAccessibilityEventKind.ValueChanged,
                virtualRuntimeId,
                MacAccessibilityRole.DataItem,
                col.Header,
                oldValue: oldVal,
                newValue: value);
            return true;
        }

        return false;
    }

    private bool TryExpandCollapseVirtualTarget(int virtualRuntimeId, VirtualTarget target, MacElement owner, bool expand)
    {
        if (!owner.IsEffectivelyEnabled)
            return false;

        switch (target.Kind)
        {
            case VirtualItemKind.TreeViewItem:
                if (owner is MacTreeView tv &&
                    TryGetTreeNode(target, out MacTreeNode? tvNode) &&
                    tvNode != null &&
                    tvNode.IsEnabled &&
                    (tvNode.HasChildren || tvNode.HasUnrealizedChildren))
                {
                    if (expand)
                        tv.Expand(tvNode);
                    else
                        tv.Collapse(tvNode);

                    RaiseVirtualEvent(
                        MacAccessibilityEventKind.ExpandCollapseChanged,
                        virtualRuntimeId,
                        MacAccessibilityRole.TreeItem,
                        tvNode.Label,
                        oldValue: expand ? "Collapsed" : "Expanded",
                        newValue: expand ? "Expanded" : "Collapsed");
                    NotifyStructureChanged(tv);
                    return true;
                }
                return false;

            case VirtualItemKind.TreeDataGridItem:
            case VirtualItemKind.TreeDataGridCell:
                if (owner is MacTreeDataGrid tdg &&
                    TryGetTreeNode(target, out MacTreeNode? tdgNode) &&
                    tdgNode != null &&
                    tdgNode.IsEnabled &&
                    (tdgNode.HasChildren || tdgNode.HasUnrealizedChildren))
                {
                    if (expand)
                        tdg.Expand(tdgNode);
                    else
                        tdg.Collapse(tdgNode);

                    RaiseVirtualEvent(
                        MacAccessibilityEventKind.ExpandCollapseChanged,
                        virtualRuntimeId,
                        MacAccessibilityRole.TreeItem,
                        tdgNode.Label,
                        oldValue: expand ? "Collapsed" : "Expanded",
                        newValue: expand ? "Expanded" : "Collapsed");
                    NotifyStructureChanged(tdg);
                    return true;
                }
                return false;

            case VirtualItemKind.MenuBarItem:
                if (owner is MacMenuBar menuBar &&
                    target.Index >= 0 &&
                    target.Index < menuBar.Menus.Count &&
                    menuBar.Menus[target.Index].IsEnabled)
                {
                    if (expand)
                        menuBar.OpenMenu(target.Index);
                    else if (menuBar.ActiveMenuIndex == target.Index)
                        menuBar.CloseActiveMenu();

                    RaiseVirtualEvent(
                        MacAccessibilityEventKind.ExpandCollapseChanged,
                        virtualRuntimeId,
                        MacAccessibilityRole.MenuItem,
                        menuBar.Menus[target.Index].Title,
                        oldValue: expand ? "Collapsed" : "Expanded",
                        newValue: expand ? "Expanded" : "Collapsed");
                    return true;
                }
                return false;

            case VirtualItemKind.ContextMenuItem:
                if (owner is MacContextMenu cm &&
                    target.Index >= 0 &&
                    target.Index < cm.Items.Count &&
                    cm.Items[target.Index].HasSubItems &&
                    cm.Items[target.Index].IsEnabled)
                {
                    if (expand)
                        cm.InvokeItem(target.Index);
                    else if (cm.OpenSubmenuIndex == target.Index)
                        cm.CloseSubmenu();

                    RaiseVirtualEvent(
                        MacAccessibilityEventKind.ExpandCollapseChanged,
                        virtualRuntimeId,
                        MacAccessibilityRole.MenuItem,
                        cm.Items[target.Index].Title,
                        oldValue: expand ? "Collapsed" : "Expanded",
                        newValue: expand ? "Expanded" : "Collapsed");
                    return true;
                }
                return false;

            default:
                return false;
        }
    }

    private void RaiseVirtualSelectionEvent(int virtualRuntimeId, MacAccessibilityRole role, MacElement owner, string? itemName)
    {
        if (!HasEventSubscribers)
            return;

        RaiseAccessibilityEvent(new MacAccessibilityEventArgs(
            kind: MacAccessibilityEventKind.SelectionChanged,
            runtimeId: virtualRuntimeId,
            role: role,
            name: itemName,
            oldValue: null,
            newValue: itemName,
            node: null));
        NotifySelectionChanged(owner, itemName);
    }

    private void RaiseVirtualEvent(
        MacAccessibilityEventKind kind,
        int virtualRuntimeId,
        MacAccessibilityRole role,
        string? name,
        string? oldValue,
        string? newValue)
    {
        if (!HasEventSubscribers)
            return;

        RaiseAccessibilityEvent(new MacAccessibilityEventArgs(
            kind: kind,
            runtimeId: virtualRuntimeId,
            role: role,
            name: name,
            oldValue: oldValue,
            newValue: newValue,
            node: null));
    }

    private static bool TryGetTreeNode(VirtualTarget target, out MacTreeNode? node)
    {
        node = null;
        return target.TreeNode != null && target.TreeNode.TryGetTarget(out node) && node != null;
    }

    private static bool TryResolveSidebarItem(MacSidebar sidebar, VirtualTarget target, out MacSidebarItem? item)
    {
        IReadOnlyList<MacSidebarItem> items = sidebar.Items;
        if (!string.IsNullOrEmpty(target.ItemKey))
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].Id, target.ItemKey, StringComparison.Ordinal))
                {
                    item = items[i];
                    return true;
                }
            }
        }

        if (target.Index >= 0 && target.Index < items.Count)
        {
            item = items[target.Index];
            return true;
        }

        item = null;
        return false;
    }

    private static bool TryNormalizeScrollPercent(double? percent, out double fraction)
    {
        if (!percent.HasValue || double.IsNaN(percent.Value) || double.IsInfinity(percent.Value) || percent.Value < 0.0)
        {
            fraction = 0.0;
            return false;
        }

        fraction = MathHelper.Clamp(percent.Value, 0.0, 100.0) / 100.0;
        return true;
    }

    private MacElement? ResolveElementByRuntimeId(int runtimeId)
    {
        if (runtimeId <= 0 || IsVirtualRuntimeId(runtimeId))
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

    private MacAccessibilityNode BuildSingleElementNode(MacElement element, bool effectiveEnabled)
    {
        int runtimeId = GetRuntimeId(element);
        return CreateElementNode(element, runtimeId, effectiveEnabled, Array.Empty<MacAccessibilityNode>());
    }

    private MacAccessibilityNode BuildNode(
        MacElement element,
        bool parentEnabled,
        Dictionary<int, WeakReference<MacElement>>? lookup,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        bool effectiveEnabled = parentEnabled && element.IsEnabled;
        int runtimeId = GetRuntimeId(element);
        if (lookup != null)
            lookup[runtimeId] = new WeakReference<MacElement>(element);

        IReadOnlyList<MacElement> orderedChildren = GetOrderedChildren(element);
        List<MacAccessibilityNode>? childNodes = null;
        List<MacAccessibilityNode>? deferredOverlayChildren = null;

        MacTabView? owningTabView = element as MacTabView;
        bool hasVirtualChildren = HasCompositeVirtualChildren(element);

        if (hasVirtualChildren)
        {
            // Place non-scrollbar real children (e.g. Sidebar Header/Footer) before virtual content items,
            // and place overlay scrollbars after virtual items so reading order and front-to-back hit-testing align.
            for (int i = 0; i < orderedChildren.Count; i++)
            {
                MacElement child = orderedChildren[i];
                if (!child.IsVisible)
                    continue;

                if (owningTabView != null && ReferenceEquals(child, owningTabView.Header))
                    continue;

                if (child is MacScrollBar)
                {
                    deferredOverlayChildren ??= new List<MacAccessibilityNode>(2);
                    deferredOverlayChildren.Add(BuildNode(child, effectiveEnabled, lookup, virtualLookup));
                    continue;
                }

                // For MacTabView, emit virtual TabItem headers before the active tab content element.
                if (owningTabView != null)
                {
                    deferredOverlayChildren ??= new List<MacAccessibilityNode>(2);
                    deferredOverlayChildren.Add(BuildNode(child, effectiveEnabled, lookup, virtualLookup));
                    continue;
                }

                childNodes ??= new List<MacAccessibilityNode>(orderedChildren.Count + 8);
                childNodes.Add(BuildNode(child, effectiveEnabled, lookup, virtualLookup));
            }

            AppendVirtualChildren(element, effectiveEnabled, ref childNodes, virtualLookup);

            if (deferredOverlayChildren != null)
            {
                childNodes ??= new List<MacAccessibilityNode>(deferredOverlayChildren.Count);
                for (int i = 0; i < deferredOverlayChildren.Count; i++)
                    childNodes.Add(deferredOverlayChildren[i]);
            }
        }
        else
        {
            for (int i = 0; i < orderedChildren.Count; i++)
            {
                MacElement child = orderedChildren[i];
                if (!child.IsVisible)
                    continue;

                childNodes ??= new List<MacAccessibilityNode>(orderedChildren.Count);
                childNodes.Add(BuildNode(child, effectiveEnabled, lookup, virtualLookup));
            }
        }

        return CreateElementNode(
            element,
            runtimeId,
            effectiveEnabled,
            childNodes != null ? childNodes.ToArray() : Array.Empty<MacAccessibilityNode>());
    }

    private MacAccessibilityNode CreateElementNode(
        MacElement element,
        int runtimeId,
        bool effectiveEnabled,
        IReadOnlyList<MacAccessibilityNode> children)
    {
        MacAccessibilityRole role = ResolveRole(element);
        string name = ResolveName(element);
        string? value = ResolveValue(element);
        bool? isChecked = ResolveCheckedState(element);
        string? helpText = element.AccessibilityHelpText;
        bool isSelected = ResolveSelectedState(element);
        bool canSelectMultiple = ResolveCanSelectMultiple(element);
        bool? isExpanded = ResolveExpandedState(element);
        ResolveGridDimensions(element, out int rowCount, out int columnCount);
        ResolveScrollInfo(
            element,
            out bool isHorizontallyScrollable,
            out bool isVerticallyScrollable,
            out double? scrollPercentX,
            out double? scrollPercentY);
        bool isReadOnly = ResolveReadOnlyState(element);
        string? automationId = ResolveAutomationId(element);
        string? liveRegionPoliteness = ResolveLiveRegionPoliteness(element);

        return new MacAccessibilityNode(
            runtimeId: runtimeId,
            name: name,
            role: role,
            bounds: element.GetTransformedBounds(),
            value: value,
            helpText: helpText,
            isEnabled: effectiveEnabled,
            isFocused: element.IsFocused && ReferenceEquals(_root.FocusManager.FocusedElement, element),
            isFocusable: element.IsFocusable && effectiveEnabled,
            isChecked: isChecked,
            children: children)
        {
            IsSelected = isSelected,
            CanSelectMultiple = canSelectMultiple,
            IsExpanded = isExpanded,
            RowCount = rowCount,
            ColumnCount = columnCount,
            RowIndex = -1,
            ColumnIndex = -1,
            ScrollPercentX = scrollPercentX,
            ScrollPercentY = scrollPercentY,
            IsHorizontallyScrollable = isHorizontallyScrollable,
            IsVerticallyScrollable = isVerticallyScrollable,
            IsReadOnly = isReadOnly,
            AutomationId = automationId,
            LiveRegionPoliteness = liveRegionPoliteness
        };
    }

    private static bool HasCompositeVirtualChildren(MacElement element) => element switch
    {
        MacDataGrid => true,
        MacTreeView => true,
        MacTreeDataGrid => true,
        MacListView => true,
        MacVirtualListView => true,
        MacCollectionView => true,
        MacTabView => true,
        MacTabStrip => true,
        MacMenuBar => true,
        MacContextMenu => true,
        MacSegmentedControl sc => sc.Parent is not MacTabView,
        MacSidebar => true,
        _ => false
    };

    private static void AppendVirtualChildren(
        MacElement element,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        switch (element)
        {
            case MacDataGrid dg:
                BuildDataGridVirtualChildren(dg, effectiveEnabled, ref childNodes, virtualLookup);
                break;
            case MacTreeView tv:
                BuildTreeViewVirtualChildren(tv, effectiveEnabled, ref childNodes, virtualLookup);
                break;
            case MacTreeDataGrid tdg:
                BuildTreeDataGridVirtualChildren(tdg, effectiveEnabled, ref childNodes, virtualLookup);
                break;
            case MacListView lv:
                BuildListViewVirtualChildren(lv, effectiveEnabled, ref childNodes, virtualLookup);
                break;
            case MacVirtualListView vlv:
                BuildVirtualListViewVirtualChildren(vlv, effectiveEnabled, ref childNodes, virtualLookup);
                break;
            case MacCollectionView cv:
                BuildCollectionViewVirtualChildren(cv, effectiveEnabled, ref childNodes, virtualLookup);
                break;
            case MacTabView tabView:
                BuildTabViewVirtualChildren(tabView, effectiveEnabled, ref childNodes, virtualLookup);
                break;
            case MacTabStrip tabStrip:
                BuildTabStripVirtualChildren(tabStrip, effectiveEnabled, ref childNodes, virtualLookup);
                break;
            case MacMenuBar menuBar:
                BuildMenuBarVirtualChildren(menuBar, effectiveEnabled, ref childNodes, virtualLookup);
                break;
            case MacContextMenu contextMenu:
                BuildContextMenuVirtualChildren(contextMenu, effectiveEnabled, ref childNodes, virtualLookup);
                break;
            case MacSegmentedControl seg when seg.Parent is not MacTabView:
                BuildSegmentedControlVirtualChildren(seg, effectiveEnabled, ref childNodes, virtualLookup);
                break;
            case MacSidebar sidebar:
                BuildSidebarVirtualChildren(sidebar, effectiveEnabled, ref childNodes, virtualLookup);
                break;
        }
    }

    private static void BuildDataGridVirtualChildren(
        MacDataGrid dg,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        IReadOnlyList<MacDataGridColumn> cols = dg.VisibleColumns;
        IReadOnlyList<object> viewItems = dg.ViewItems;
        if (cols.Count == 0 && viewItems.Count == 0)
            return;

        childNodes ??= new List<MacAccessibilityNode>(Math.Min(viewItems.Count, MaxVirtualItemsPerControl) + 1);
        var ownerWeak = new WeakReference<MacElement>(dg);

        bool anyEditable = false;
        if (cols.Count > 0)
        {
            int headerCount = Math.Min(cols.Count, MaxVirtualItemsPerControl);
            var headerItems = new MacAccessibilityNode[headerCount];
            for (int c = 0; c < headerCount; c++)
            {
                MacDataGridColumn col = cols[c];
                if (col.IsEditable)
                    anyEditable = true;

                int headerItemId = GetVirtualRuntimeId(dg, VirtualItemKind.DataGridHeaderItem, c);
                if (virtualLookup != null)
                    virtualLookup[headerItemId] = new VirtualTarget(ownerWeak, VirtualItemKind.DataGridHeaderItem, c);

                string? sortText = ResolveDataGridColumnSortText(dg, col);
                MacRect headerItemBounds = ComputeDataGridHeaderItemBounds(dg, cols, c);
                headerItems[c] = new MacAccessibilityNode(
                    runtimeId: headerItemId,
                    name: !string.IsNullOrEmpty(col.Header) ? col.Header : col.Key,
                    role: MacAccessibilityRole.HeaderItem,
                    bounds: headerItemBounds,
                    value: sortText,
                    isEnabled: effectiveEnabled,
                    isFocused: false,
                    isFocusable: effectiveEnabled && col.IsSortable)
                {
                    ColumnIndex = c,
                    AutomationId = !string.IsNullOrEmpty(col.Key) ? col.Key : null,
                    IsReadOnly = true
                };
            }

            MacRect headerBarBounds = !dg.Bounds.IsEmpty
                ? dg.TransformRectToWindow(SafeRect(dg.Bounds.X, dg.Bounds.Y, dg.Bounds.Width, Math.Min(dg.Bounds.Height, dg.HeaderHeight)))
                : MacRect.Empty;

            int headerContainerId = GetVirtualRuntimeId(dg, VirtualItemKind.DataGridHeader, 0);
            childNodes.Add(new MacAccessibilityNode(
                runtimeId: headerContainerId,
                name: "Header",
                role: MacAccessibilityRole.Header,
                bounds: headerBarBounds,
                isEnabled: effectiveEnabled,
                isFocused: false,
                isFocusable: false,
                children: headerItems)
            {
                ColumnCount = cols.Count,
                IsReadOnly = true
            });
        }

        if (viewItems.Count == 0)
            return;

        float rowH = Math.Max(1f, dg.RowHeight);
        int firstRow = dg.ScrollOffsetY > 0f
            ? MathHelper.Clamp((int)Math.Floor(dg.ScrollOffsetY / rowH), 0, viewItems.Count - 1)
            : 0;
        int emitCount = Math.Min(viewItems.Count - firstRow, MaxVirtualItemsPerControl);

        for (int offset = 0; offset < emitCount; offset++)
        {
            int rowIndex = firstRow + offset;
            object item = viewItems[rowIndex];
            string rowName = ResolveDataGridRowNameAndValue(item, cols, rowIndex, out string rowValue);
            int rowId = GetVirtualRuntimeId(dg, VirtualItemKind.DataGridRow, rowIndex);
            if (virtualLookup != null)
                virtualLookup[rowId] = new VirtualTarget(ownerWeak, VirtualItemKind.DataGridRow, rowIndex);

            MacRect rowBounds = ComputeDataGridRowBounds(dg, rowIndex);
            childNodes.Add(new MacAccessibilityNode(
                runtimeId: rowId,
                name: rowName,
                role: MacAccessibilityRole.DataItem,
                bounds: rowBounds,
                value: rowValue,
                isEnabled: effectiveEnabled,
                isFocused: false,
                isFocusable: effectiveEnabled)
            {
                IsSelected = dg.Selection.IsSelected(rowIndex),
                RowIndex = rowIndex,
                ColumnIndex = -1,
                ColumnCount = cols.Count,
                IsReadOnly = !anyEditable
            });
        }
    }

    private static void BuildTreeViewVirtualChildren(
        MacTreeView tv,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        IReadOnlyList<MacFlattenedTreeRow> rows = tv.VisibleRows;
        if (rows.Count == 0)
            return;

        float rowH = Math.Max(1f, tv.RowHeight);
        int firstRow = tv.ScrollOffsetY > 0f
            ? MathHelper.Clamp((int)Math.Floor(tv.ScrollOffsetY / rowH), 0, rows.Count - 1)
            : 0;
        int emitCount = Math.Min(rows.Count - firstRow, MaxVirtualItemsPerControl);
        childNodes ??= new List<MacAccessibilityNode>(emitCount);

        var ownerWeak = new WeakReference<MacElement>(tv);
        MacRect inner = !tv.Bounds.IsEmpty ? tv.Bounds.Deflate(tv.Padding) : MacRect.Empty;

        for (int offset = 0; offset < emitCount; offset++)
        {
            int rowIndex = firstRow + offset;
            MacTreeNode node = rows[rowIndex].Node;
            bool itemEnabled = effectiveEnabled && node.IsEnabled;
            bool expandable = node.HasChildren || node.HasUnrealizedChildren;
            bool? checkedState = tv.ShowCheckBoxes
                ? (node.CheckState == MacCheckState.Indeterminate ? (bool?)null : node.CheckState == MacCheckState.Checked)
                : null;

            int itemId = GetVirtualTreeNodeRuntimeId(tv, node);
            if (virtualLookup != null)
            {
                virtualLookup[itemId] = new VirtualTarget(
                    ownerWeak,
                    VirtualItemKind.TreeViewItem,
                    rowIndex,
                    subIndex: -1,
                    treeNode: new WeakReference<MacTreeNode>(node));
            }

            MacRect bounds = !inner.IsEmpty
                ? tv.TransformRectToWindow(SafeRect(inner.X, inner.Y + rowIndex * rowH - tv.ScrollOffsetY, inner.Width, rowH))
                : MacRect.Empty;

            childNodes.Add(new MacAccessibilityNode(
                runtimeId: itemId,
                name: node.Label,
                role: MacAccessibilityRole.TreeItem,
                bounds: bounds,
                value: node.Subtitle,
                isEnabled: itemEnabled,
                isFocused: false,
                isFocusable: itemEnabled,
                isChecked: checkedState)
            {
                IsSelected = tv.IsNodeSelected(node),
                IsExpanded = expandable ? node.IsExpanded : (bool?)null,
                RowIndex = rowIndex,
                AutomationId = !string.IsNullOrEmpty(node.Id) ? node.Id : null,
                IsReadOnly = !tv.AllowInlineRename || !node.CanRename
            });
        }
    }

    private static void BuildTreeDataGridVirtualChildren(
        MacTreeDataGrid tdg,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        IReadOnlyList<MacTreeColumn> cols = tdg.Columns;
        IReadOnlyList<MacFlattenedTreeRow> rows = tdg.VisibleRows;
        if (cols.Count == 0 && rows.Count == 0)
            return;

        childNodes ??= new List<MacAccessibilityNode>(Math.Min(rows.Count, MaxVirtualItemsPerControl) + 1);
        var ownerWeak = new WeakReference<MacElement>(tdg);

        if (cols.Count > 0)
        {
            int headerCount = Math.Min(cols.Count, MaxVirtualItemsPerControl);
            var headerItems = new MacAccessibilityNode[headerCount];
            for (int c = 0; c < headerCount; c++)
            {
                MacTreeColumn col = cols[c];
                int headerItemId = GetVirtualRuntimeId(tdg, VirtualItemKind.TreeDataGridHeaderItem, c);
                if (virtualLookup != null)
                    virtualLookup[headerItemId] = new VirtualTarget(ownerWeak, VirtualItemKind.TreeDataGridHeaderItem, c);

                string? sortText = tdg.SortColumnIndex == c
                    ? (tdg.SortAscending ? "Ascending" : "Descending")
                    : null;

                headerItems[c] = new MacAccessibilityNode(
                    runtimeId: headerItemId,
                    name: !string.IsNullOrEmpty(col.Header) ? col.Header : col.Key,
                    role: MacAccessibilityRole.HeaderItem,
                    bounds: ComputeTreeDataGridHeaderItemBounds(tdg, cols, c),
                    value: sortText,
                    isEnabled: effectiveEnabled,
                    isFocused: false,
                    isFocusable: effectiveEnabled && col.IsSortable)
                {
                    ColumnIndex = c,
                    AutomationId = !string.IsNullOrEmpty(col.Key) ? col.Key : null,
                    IsReadOnly = true
                };
            }

            MacRect headerBounds = !tdg.Bounds.IsEmpty
                ? tdg.TransformRectToWindow(SafeRect(tdg.Bounds.X, tdg.Bounds.Y, tdg.Bounds.Width, Math.Min(tdg.Bounds.Height, tdg.HeaderHeight)))
                : MacRect.Empty;

            int headerContainerId = GetVirtualRuntimeId(tdg, VirtualItemKind.TreeDataGridHeader, 0);
            childNodes.Add(new MacAccessibilityNode(
                runtimeId: headerContainerId,
                name: "Header",
                role: MacAccessibilityRole.Header,
                bounds: headerBounds,
                isEnabled: effectiveEnabled,
                isFocused: false,
                isFocusable: false,
                children: headerItems)
            {
                ColumnCount = cols.Count,
                IsReadOnly = true
            });
        }

        if (rows.Count == 0)
            return;

        float rowH = Math.Max(1f, tdg.RowHeight);
        int firstRow = tdg.ScrollOffsetY > 0f
            ? MathHelper.Clamp((int)Math.Floor(tdg.ScrollOffsetY / rowH), 0, rows.Count - 1)
            : 0;
        int emitCount = Math.Min(rows.Count - firstRow, MaxVirtualItemsPerControl);

        for (int offset = 0; offset < emitCount; offset++)
        {
            int rowIndex = firstRow + offset;
            MacTreeNode node = rows[rowIndex].Node;
            bool itemEnabled = effectiveEnabled && node.IsEnabled;
            bool expandable = node.HasChildren || node.HasUnrealizedChildren;

            int itemId = GetVirtualTreeNodeRuntimeId(tdg, node);
            if (virtualLookup != null)
            {
                virtualLookup[itemId] = new VirtualTarget(
                    ownerWeak,
                    VirtualItemKind.TreeDataGridItem,
                    rowIndex,
                    subIndex: -1,
                    treeNode: new WeakReference<MacTreeNode>(node));
            }

            string? rowValue = FormatTreeDataGridRowValue(node, cols);
            MacRect bounds = !tdg.Bounds.IsEmpty
                ? tdg.TransformRectToWindow(SafeRect(tdg.Bounds.X, tdg.Bounds.Y + tdg.HeaderHeight + rowIndex * rowH - tdg.ScrollOffsetY, tdg.Bounds.Width, rowH))
                : MacRect.Empty;

            childNodes.Add(new MacAccessibilityNode(
                runtimeId: itemId,
                name: node.Label,
                role: MacAccessibilityRole.TreeItem,
                bounds: bounds,
                value: rowValue,
                isEnabled: itemEnabled,
                isFocused: false,
                isFocusable: itemEnabled)
            {
                IsSelected = tdg.IsNodeSelected(node),
                IsExpanded = expandable ? node.IsExpanded : (bool?)null,
                RowIndex = rowIndex,
                ColumnIndex = -1,
                ColumnCount = cols.Count,
                AutomationId = !string.IsNullOrEmpty(node.Id) ? node.Id : null,
                IsReadOnly = !node.CanRename
            });
        }
    }

    private static void BuildListViewVirtualChildren(
        MacListView lv,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        IReadOnlyList<MacListItem> items = lv.Items;
        if (items.Count == 0)
            return;

        int emitCount = Math.Min(items.Count, MaxVirtualItemsPerControl);
        childNodes ??= new List<MacAccessibilityNode>(emitCount);
        var ownerWeak = new WeakReference<MacElement>(lv);

        float rh = lv.RowHeight;
        for (int i = 0; i < items.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(items[i].Subtitle))
            {
                rh = Math.Max(rh, 46f);
                break;
            }
        }

        MacRect inner = !lv.Bounds.IsEmpty ? lv.Bounds.Deflate(lv.Padding) : MacRect.Empty;

        for (int i = 0; i < emitCount; i++)
        {
            MacListItem item = items[i];
            int itemId = GetVirtualRuntimeId(lv, VirtualItemKind.ListViewItem, i);
            if (virtualLookup != null)
                virtualLookup[itemId] = new VirtualTarget(ownerWeak, VirtualItemKind.ListViewItem, i);

            MacRect bounds = !inner.IsEmpty
                ? lv.TransformRectToWindow(SafeRect(inner.X, inner.Y + i * rh, inner.Width, rh))
                : MacRect.Empty;

            childNodes.Add(new MacAccessibilityNode(
                runtimeId: itemId,
                name: item.Title,
                role: MacAccessibilityRole.ListItem,
                bounds: bounds,
                value: item.Subtitle ?? item.TrailingText,
                isEnabled: effectiveEnabled,
                isFocused: false,
                isFocusable: effectiveEnabled)
            {
                IsSelected = i == lv.SelectedIndex,
                RowIndex = i,
                AutomationId = !string.IsNullOrEmpty(item.Id) ? item.Id : null,
                IsReadOnly = true
            });
        }
    }

    private static void BuildVirtualListViewVirtualChildren(
        MacVirtualListView vlv,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        int totalCount = vlv.ItemCount;
        if (totalCount <= 0)
            return;

        int firstIndex = 0;
        if (vlv.ScrollOffsetY > 0f)
        {
            int found = vlv.FindIndexAtOffset(vlv.ScrollOffsetY);
            firstIndex = found >= 0 ? MathHelper.Clamp(found, 0, totalCount - 1) : 0;
        }

        int emitCount = Math.Min(totalCount - firstIndex, MaxVirtualItemsPerControl);
        childNodes ??= new List<MacAccessibilityNode>(emitCount);
        var ownerWeak = new WeakReference<MacElement>(vlv);
        MacRect inner = !vlv.Bounds.IsEmpty ? vlv.Bounds.Deflate(vlv.Padding) : MacRect.Empty;

        for (int offset = 0; offset < emitCount; offset++)
        {
            int index = firstIndex + offset;
            string label = vlv.TextProvider?.Invoke(index)
                ?? ("Item " + (index + 1).ToString(CultureInfo.InvariantCulture));
            string? subtitle = vlv.SubtitleProvider?.Invoke(index);

            int itemId = GetVirtualRuntimeId(vlv, VirtualItemKind.VirtualListItem, index);
            if (virtualLookup != null)
                virtualLookup[itemId] = new VirtualTarget(ownerWeak, VirtualItemKind.VirtualListItem, index);

            MacRect bounds = !inner.IsEmpty
                ? vlv.TransformRectToWindow(SafeRect(inner.X, inner.Y + vlv.GetItemOffset(index) - vlv.ScrollOffsetY, inner.Width, vlv.GetItemHeight(index)))
                : MacRect.Empty;

            childNodes.Add(new MacAccessibilityNode(
                runtimeId: itemId,
                name: label,
                role: MacAccessibilityRole.ListItem,
                bounds: bounds,
                value: subtitle,
                isEnabled: effectiveEnabled,
                isFocused: false,
                isFocusable: effectiveEnabled)
            {
                IsSelected = vlv.Selection.IsSelected(index),
                RowIndex = index,
                IsReadOnly = true
            });
        }
    }

    private static void BuildCollectionViewVirtualChildren(
        MacCollectionView cv,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        int totalCount = cv.ItemCount;
        if (totalCount <= 0)
            return;

        int cols = Math.Max(1, cv.ColumnsCount);
        float rowStride = Math.Max(1f, cv.ItemHeight + cv.RowSpacing);
        int firstRow = cv.ScrollOffsetY > 0f ? Math.Max(0, (int)Math.Floor(cv.ScrollOffsetY / rowStride)) : 0;
        int firstIndex = MathHelper.Clamp(firstRow * cols, 0, totalCount - 1);
        int emitCount = Math.Min(totalCount - firstIndex, MaxVirtualItemsPerControl);

        childNodes ??= new List<MacAccessibilityNode>(emitCount);
        var ownerWeak = new WeakReference<MacElement>(cv);
        IReadOnlyList<object>? source = cv.ItemsSource;

        for (int offset = 0; offset < emitCount; offset++)
        {
            int index = firstIndex + offset;
            object? dataItem = source != null && index < source.Count ? source[index] : null;
            string label = ResolveCollectionViewItemLabel(cv, index, dataItem);
            string? subtitle = cv.ItemSubtitleSelector?.Invoke(dataItem);

            int itemId = GetVirtualRuntimeId(cv, VirtualItemKind.CollectionViewItem, index);
            if (virtualLookup != null)
                virtualLookup[itemId] = new VirtualTarget(ownerWeak, VirtualItemKind.CollectionViewItem, index);

            MacRect bounds = !cv.Bounds.IsEmpty ? cv.TransformRectToWindow(cv.GetItemBounds(index)) : MacRect.Empty;

            childNodes.Add(new MacAccessibilityNode(
                runtimeId: itemId,
                name: label,
                role: MacAccessibilityRole.ListItem,
                bounds: bounds,
                value: subtitle,
                isEnabled: effectiveEnabled,
                isFocused: false,
                isFocusable: effectiveEnabled)
            {
                IsSelected = cv.IsIndexSelected(index),
                RowIndex = index / cols,
                ColumnIndex = index % cols,
                IsReadOnly = true
            });
        }
    }

    private static void BuildTabViewVirtualChildren(
        MacTabView tabView,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        IReadOnlyList<MacTabItem> tabs = tabView.Tabs;
        if (tabs.Count == 0)
            return;

        int emitCount = Math.Min(tabs.Count, MaxVirtualItemsPerControl);
        childNodes ??= new List<MacAccessibilityNode>(emitCount + 1);
        var ownerWeak = new WeakReference<MacElement>(tabView);

        MacElement boundsOwner = !tabView.Header.Bounds.IsEmpty ? (MacElement)tabView.Header : tabView;
        MacRect headerRect = !tabView.Header.Bounds.IsEmpty
            ? tabView.Header.Bounds
            : (!tabView.Bounds.IsEmpty
                ? SafeRect(tabView.Bounds.X, tabView.Bounds.Y, tabView.Bounds.Width, Math.Min(tabView.Bounds.Height, 28f))
                : MacRect.Empty);

        float tabWidth = !headerRect.IsEmpty ? headerRect.Width / tabs.Count : 0f;

        for (int i = 0; i < emitCount; i++)
        {
            MacTabItem tab = tabs[i];
            int itemId = GetVirtualRuntimeId(tabView, VirtualItemKind.TabViewItem, i);
            if (virtualLookup != null)
                virtualLookup[itemId] = new VirtualTarget(ownerWeak, VirtualItemKind.TabViewItem, i);

            MacRect bounds = !headerRect.IsEmpty
                ? boundsOwner.TransformRectToWindow(SafeRect(headerRect.X + i * tabWidth, headerRect.Y, tabWidth, headerRect.Height))
                : MacRect.Empty;

            childNodes.Add(new MacAccessibilityNode(
                runtimeId: itemId,
                name: tab.Title,
                role: MacAccessibilityRole.TabItem,
                bounds: bounds,
                isEnabled: effectiveEnabled,
                isFocused: false,
                isFocusable: effectiveEnabled)
            {
                IsSelected = i == tabView.SelectedIndex,
                RowIndex = i,
                AutomationId = !string.IsNullOrEmpty(tab.Id) ? tab.Id : null,
                IsReadOnly = true
            });
        }
    }

    private static void BuildTabStripVirtualChildren(
        MacTabStrip tabStrip,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        IReadOnlyList<MacTabStripItem> items = tabStrip.Items;
        if (items.Count == 0)
            return;

        int emitCount = Math.Min(items.Count, MaxVirtualItemsPerControl);
        childNodes ??= new List<MacAccessibilityNode>(emitCount);
        var ownerWeak = new WeakReference<MacElement>(tabStrip);

        for (int i = 0; i < emitCount; i++)
        {
            MacTabStripItem item = items[i];
            bool itemEnabled = effectiveEnabled && item.IsEnabled;
            int itemId = GetVirtualRuntimeId(tabStrip, VirtualItemKind.TabStripItem, i);
            if (virtualLookup != null)
                virtualLookup[itemId] = new VirtualTarget(ownerWeak, VirtualItemKind.TabStripItem, i);

            MacRect tabRect = !tabStrip.Bounds.IsEmpty ? tabStrip.GetTabBounds(i) : MacRect.Empty;
            MacRect bounds = !tabRect.IsEmpty ? tabStrip.TransformRectToWindow(tabRect) : MacRect.Empty;

            childNodes.Add(new MacAccessibilityNode(
                runtimeId: itemId,
                name: item.Title,
                role: MacAccessibilityRole.TabItem,
                bounds: bounds,
                value: item.BadgeText,
                helpText: item.Tooltip,
                isEnabled: itemEnabled,
                isFocused: false,
                isFocusable: itemEnabled)
            {
                IsSelected = i == tabStrip.SelectedIndex,
                RowIndex = i,
                AutomationId = !string.IsNullOrEmpty(item.Id) ? item.Id : null,
                IsReadOnly = true
            });
        }
    }

    private static void BuildMenuBarVirtualChildren(
        MacMenuBar menuBar,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        IReadOnlyList<MacMenuBarItem> menus = menuBar.Menus;
        if (menus.Count == 0)
            return;

        int emitCount = Math.Min(menus.Count, MaxVirtualItemsPerControl);
        childNodes ??= new List<MacAccessibilityNode>(emitCount);
        var ownerWeak = new WeakReference<MacElement>(menuBar);

        MacRect inner = !menuBar.Bounds.IsEmpty ? menuBar.Bounds.Deflate(menuBar.Padding) : MacRect.Empty;
        int slotCount = Math.Max(1, menuBar.VisibleMenuCount > 0 ? menuBar.VisibleMenuCount : menus.Count);
        float slotWidth = !inner.IsEmpty ? inner.Width / slotCount : 0f;

        for (int i = 0; i < emitCount; i++)
        {
            MacMenuBarItem menu = menus[i];
            bool itemEnabled = effectiveEnabled && menu.IsEnabled;
            bool isExpanded = menuBar.ActiveMenuIndex == i;
            bool isSelected = isExpanded || (menuBar.IsMenuAccessActive && menuBar.FocusedMenuIndex == i);

            int itemId = GetVirtualRuntimeId(menuBar, VirtualItemKind.MenuBarItem, i);
            if (virtualLookup != null)
                virtualLookup[itemId] = new VirtualTarget(ownerWeak, VirtualItemKind.MenuBarItem, i);

            MacRect bounds = !inner.IsEmpty && i < slotCount
                ? menuBar.TransformRectToWindow(SafeRect(inner.X + i * slotWidth, inner.Y, slotWidth, inner.Height))
                : MacRect.Empty;

            childNodes.Add(new MacAccessibilityNode(
                runtimeId: itemId,
                name: menu.Title,
                role: MacAccessibilityRole.MenuItem,
                bounds: bounds,
                isEnabled: itemEnabled,
                isFocused: false,
                isFocusable: itemEnabled)
            {
                IsSelected = isSelected,
                IsExpanded = isExpanded,
                RowIndex = i,
                IsReadOnly = true
            });
        }
    }

    private static void BuildContextMenuVirtualChildren(
        MacContextMenu contextMenu,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        List<MacMenuItem> items = contextMenu.Items;
        if (items.Count == 0)
            return;

        int emitCount = Math.Min(items.Count, MaxVirtualItemsPerControl);
        childNodes ??= new List<MacAccessibilityNode>(emitCount);
        var ownerWeak = new WeakReference<MacElement>(contextMenu);

        MacRect inner = !contextMenu.Bounds.IsEmpty ? contextMenu.Bounds.Deflate(contextMenu.Padding) : MacRect.Empty;
        float rowHeight = contextMenu.EffectiveTheme.IsLiquidGlass ? 26f : 24f;
        const float separatorHeight = 9f;
        float currentY = !inner.IsEmpty ? inner.Y - contextMenu.ScrollOffsetY : 0f;

        for (int i = 0; i < emitCount; i++)
        {
            MacMenuItem item = items[i];
            float itemH = item.IsSeparator ? separatorHeight : rowHeight;
            MacRect bounds = !inner.IsEmpty
                ? contextMenu.TransformRectToWindow(SafeRect(inner.X, currentY, inner.Width, itemH))
                : MacRect.Empty;
            currentY += itemH;

            int itemId = GetVirtualRuntimeId(contextMenu, VirtualItemKind.ContextMenuItem, i);
            if (item.IsSeparator)
            {
                childNodes.Add(new MacAccessibilityNode(
                    runtimeId: itemId,
                    name: string.Empty,
                    role: MacAccessibilityRole.Separator,
                    bounds: bounds,
                    isEnabled: false,
                    isFocused: false,
                    isFocusable: false)
                {
                    RowIndex = i,
                    IsReadOnly = true
                });
                continue;
            }

            bool itemEnabled = effectiveEnabled && item.IsEnabled;
            if (virtualLookup != null)
                virtualLookup[itemId] = new VirtualTarget(ownerWeak, VirtualItemKind.ContextMenuItem, i);

            childNodes.Add(new MacAccessibilityNode(
                runtimeId: itemId,
                name: item.Title,
                role: MacAccessibilityRole.MenuItem,
                bounds: bounds,
                value: item.ShortcutText,
                isEnabled: itemEnabled,
                isFocused: false,
                isFocusable: itemEnabled,
                isChecked: item.IsChecked)
            {
                IsSelected = contextMenu.HoveredIndex == i,
                IsExpanded = item.HasSubItems ? (contextMenu.OpenSubmenuIndex == i) : (bool?)null,
                RowIndex = i,
                AutomationId = !string.IsNullOrEmpty(item.Id) ? item.Id : null,
                IsReadOnly = true
            });
        }
    }

    private static void BuildSegmentedControlVirtualChildren(
        MacSegmentedControl seg,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        IReadOnlyList<string> segments = seg.Segments;
        if (segments.Count == 0)
            return;

        int emitCount = Math.Min(segments.Count, MaxVirtualItemsPerControl);
        childNodes ??= new List<MacAccessibilityNode>(emitCount);
        var ownerWeak = new WeakReference<MacElement>(seg);
        float segW = !seg.Bounds.IsEmpty ? seg.Bounds.Width / segments.Count : 0f;

        for (int i = 0; i < emitCount; i++)
        {
            int itemId = GetVirtualRuntimeId(seg, VirtualItemKind.SegmentedControlItem, i);
            if (virtualLookup != null)
                virtualLookup[itemId] = new VirtualTarget(ownerWeak, VirtualItemKind.SegmentedControlItem, i);

            MacRect bounds = !seg.Bounds.IsEmpty
                ? seg.TransformRectToWindow(SafeRect(seg.Bounds.X + i * segW, seg.Bounds.Y, segW, seg.Bounds.Height))
                : MacRect.Empty;

            childNodes.Add(new MacAccessibilityNode(
                runtimeId: itemId,
                name: segments[i],
                role: MacAccessibilityRole.Button,
                bounds: bounds,
                isEnabled: effectiveEnabled,
                isFocused: false,
                isFocusable: effectiveEnabled)
            {
                IsSelected = i == seg.SelectedIndex,
                RowIndex = i,
                IsReadOnly = true
            });
        }
    }

    private static void BuildSidebarVirtualChildren(
        MacSidebar sidebar,
        bool effectiveEnabled,
        ref List<MacAccessibilityNode>? childNodes,
        Dictionary<int, VirtualTarget>? virtualLookup)
    {
        IReadOnlyList<MacSidebarItem> items = sidebar.Items;
        if (items.Count == 0)
            return;

        int emitCount = Math.Min(items.Count, MaxVirtualItemsPerControl);
        childNodes ??= new List<MacAccessibilityNode>(emitCount);
        var ownerWeak = new WeakReference<MacElement>(sidebar);

        MacRect inner = !sidebar.Bounds.IsEmpty ? sidebar.Bounds.Deflate(sidebar.Padding) : MacRect.Empty;
        float topOffset = 0f;
        if (sidebar.Header != null && sidebar.Header.IsVisible && !sidebar.Header.Bounds.IsEmpty)
            topOffset = sidebar.Header.Bounds.Height + 8f;

        const float rowHeight = 32f;
        const float rowSpacing = 2f;
        const float sectionHeaderHeight = 26f;

        float contentY = 0f;
        string? lastSection = null;

        for (int i = 0; i < emitCount; i++)
        {
            MacSidebarItem item = items[i];
            if (!string.IsNullOrWhiteSpace(item.Section) &&
                !string.Equals(item.Section, lastSection, StringComparison.Ordinal))
            {
                if (i > 0)
                    contentY += 6f;
                contentY += sectionHeaderHeight;
                lastSection = item.Section;
            }

            int itemId = !string.IsNullOrEmpty(item.Id)
                ? GetVirtualRuntimeIdByKey(sidebar, VirtualItemKind.SidebarItem, item.Id)
                : GetVirtualRuntimeId(sidebar, VirtualItemKind.SidebarItem, i);

            if (virtualLookup != null)
            {
                virtualLookup[itemId] = new VirtualTarget(
                    ownerWeak,
                    VirtualItemKind.SidebarItem,
                    i,
                    subIndex: -1,
                    treeNode: null,
                    itemKey: item.Id);
            }

            MacRect bounds = !inner.IsEmpty
                ? sidebar.TransformRectToWindow(SafeRect(inner.X, inner.Y + topOffset + contentY - sidebar.ScrollOffsetY, inner.Width, rowHeight))
                : MacRect.Empty;

            contentY += rowHeight + rowSpacing;

            childNodes.Add(new MacAccessibilityNode(
                runtimeId: itemId,
                name: item.Title,
                role: MacAccessibilityRole.ListItem,
                bounds: bounds,
                value: item.Badge,
                helpText: item.Section,
                isEnabled: effectiveEnabled,
                isFocused: false,
                isFocusable: effectiveEnabled)
            {
                IsSelected = string.Equals(sidebar.SelectedId, item.Id, StringComparison.Ordinal),
                RowIndex = i,
                AutomationId = !string.IsNullOrEmpty(item.Id) ? item.Id : null,
                IsReadOnly = true
            });
        }
    }

    private static string GetDataGridCellText(object? item, MacDataGridColumn column)
    {
        if (item == null)
            return string.Empty;

        if (column.ValueSelector != null)
            return column.ValueSelector(item) ?? string.Empty;

        if (column.IsCheckBoxColumn && column.CheckStateSelector != null)
            return column.CheckStateSelector(item) ? "Checked" : "Unchecked";

        if (item is MacDataGridRow row)
            return row.GetText(column.Key);

        string key = column.Key;
        if (!string.IsNullOrEmpty(key))
        {
            if (item is IReadOnlyDictionary<string, object?> roObjDict &&
                roObjDict.TryGetValue(key, out object? roVal))
            {
                return FormatCellValue(roVal);
            }

            if (item is IDictionary<string, object?> objDict &&
                objDict.TryGetValue(key, out object? objVal))
            {
                return FormatCellValue(objVal);
            }

            if (item is IReadOnlyDictionary<string, string> roStrDict &&
                roStrDict.TryGetValue(key, out string? roStr))
            {
                return roStr ?? string.Empty;
            }

            if (item is IDictionary<string, string> strDict &&
                strDict.TryGetValue(key, out string? strVal))
            {
                return strVal ?? string.Empty;
            }
        }

        return item is string directText ? directText : (item.ToString() ?? string.Empty);
    }

    private static string FormatCellValue(object? value)
    {
        if (value == null)
            return string.Empty;
        return value is string str ? str : (value.ToString() ?? string.Empty);
    }

    private static string ResolveDataGridRowNameAndValue(
        object item,
        IReadOnlyList<MacDataGridColumn> cols,
        int rowIndex,
        out string rowValue)
    {
        if (cols.Count == 0)
        {
            string fallback = FormatCellValue(item);
            rowValue = fallback;
            return !string.IsNullOrEmpty(fallback)
                ? fallback
                : "Row " + (rowIndex + 1).ToString(CultureInfo.InvariantCulture);
        }

        if (cols.Count == 1)
        {
            string single = GetDataGridCellText(item, cols[0]);
            rowValue = single;
            return !string.IsNullOrEmpty(single)
                ? single
                : "Row " + (rowIndex + 1).ToString(CultureInfo.InvariantCulture);
        }

        var sb = new StringBuilder(64);
        string? primary = null;
        int colCap = Math.Min(cols.Count, 16);
        for (int c = 0; c < colCap; c++)
        {
            string cell = GetDataGridCellText(item, cols[c]);
            if (primary == null && !string.IsNullOrEmpty(cell))
                primary = cell;

            if (c > 0)
                sb.Append(" | ");
            sb.Append(cell);
        }

        rowValue = sb.ToString();
        return !string.IsNullOrEmpty(primary)
            ? primary!
            : "Row " + (rowIndex + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static string GetDataGridRowSummaryName(MacDataGrid dg, int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= dg.ViewItems.Count)
            return string.Empty;
        return ResolveDataGridRowNameAndValue(dg.ViewItems[rowIndex], dg.VisibleColumns, rowIndex, out _);
    }

    private static string? ResolveDataGridColumnSortText(MacDataGrid dg, MacDataGridColumn col)
    {
        IReadOnlyList<MacDataGridSortDescriptor> descriptors = dg.SortDescriptors;
        for (int i = 0; i < descriptors.Count; i++)
        {
            if (ReferenceEquals(descriptors[i].Column, col))
                return descriptors[i].Ascending ? "Ascending" : "Descending";
        }

        if (!string.IsNullOrEmpty(dg.SortColumnKey) &&
            string.Equals(dg.SortColumnKey, col.Key, StringComparison.Ordinal) &&
            dg.SortDirection != MacSortDirection.None)
        {
            return dg.SortDirection == MacSortDirection.Ascending ? "Ascending" : "Descending";
        }

        return null;
    }

    private static string? FormatTreeDataGridRowValue(MacTreeNode node, IReadOnlyList<MacTreeColumn> cols)
    {
        if (cols.Count <= 1)
            return node.Subtitle;

        var sb = new StringBuilder(64);
        int colCap = Math.Min(cols.Count, 16);
        for (int c = 0; c < colCap; c++)
        {
            string cell = c == 0
                ? (!string.IsNullOrEmpty(node.Label) ? node.Label : node.GetColumnValue(cols[c].Key))
                : node.GetColumnValue(cols[c].Key);
            if (c > 0)
                sb.Append(" | ");
            sb.Append(cell);
        }

        return sb.ToString();
    }

    private static string ResolveCollectionViewItemLabel(MacCollectionView cv, int index, object? dataItem)
    {
        if (cv.ItemLabelSelector != null)
            return cv.ItemLabelSelector(dataItem) ?? string.Empty;

        if (dataItem != null)
            return dataItem.ToString() ?? string.Empty;

        return "Item " + (index + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static MacRect ComputeDataGridHeaderItemBounds(
        MacDataGrid dg,
        IReadOnlyList<MacDataGridColumn> cols,
        int columnIndex)
    {
        MacRect b = dg.Bounds;
        if (b.IsEmpty || columnIndex < 0 || columnIndex >= cols.Count)
            return MacRect.Empty;

        ComputeDataGridColumnSpan(dg, cols, columnIndex, out float x, out float w);
        return dg.TransformRectToWindow(SafeRect(x, b.Y, w, Math.Min(b.Height, dg.HeaderHeight)));
    }

    private static MacRect ComputeDataGridRowBounds(MacDataGrid dg, int rowIndex)
    {
        MacRect b = dg.Bounds;
        if (b.IsEmpty || rowIndex < 0)
            return MacRect.Empty;

        float rowY = b.Y + dg.HeaderHeight + rowIndex * dg.RowHeight - dg.ScrollOffsetY;
        return dg.TransformRectToWindow(SafeRect(b.X, rowY, b.Width, dg.RowHeight));
    }

    private static MacRect ComputeDataGridCellBounds(
        MacDataGrid dg,
        IReadOnlyList<MacDataGridColumn> cols,
        int rowIndex,
        int columnIndex)
    {
        MacRect b = dg.Bounds;
        if (b.IsEmpty || rowIndex < 0 || columnIndex < 0 || columnIndex >= cols.Count)
            return MacRect.Empty;

        ComputeDataGridColumnSpan(dg, cols, columnIndex, out float x, out float w);
        float rowY = b.Y + dg.HeaderHeight + rowIndex * dg.RowHeight - dg.ScrollOffsetY;
        return dg.TransformRectToWindow(SafeRect(x, rowY, w, dg.RowHeight));
    }

    private static void ComputeDataGridColumnSpan(
        MacDataGrid dg,
        IReadOnlyList<MacDataGridColumn> cols,
        int columnIndex,
        out float x,
        out float width)
    {
        MacDataGridColumn target = cols[columnIndex];
        width = target.ActualWidth > 0.5f ? target.ActualWidth : Math.Max(1f, target.Width);

        float leftFrozenTotal = 0f;
        float rightFrozenTotal = 0f;
        for (int i = 0; i < cols.Count; i++)
        {
            float colW = cols[i].ActualWidth > 0.5f ? cols[i].ActualWidth : Math.Max(1f, cols[i].Width);
            if (cols[i].FreezePosition == MacDataGridFreezePosition.Left)
                leftFrozenTotal += colW;
            else if (cols[i].FreezePosition == MacDataGridFreezePosition.Right)
                rightFrozenTotal += colW;
        }

        if (target.FreezePosition == MacDataGridFreezePosition.Left)
        {
            float offset = 0f;
            for (int i = 0; i < columnIndex; i++)
            {
                if (cols[i].FreezePosition == MacDataGridFreezePosition.Left)
                    offset += cols[i].ActualWidth > 0.5f ? cols[i].ActualWidth : Math.Max(1f, cols[i].Width);
            }
            x = dg.Bounds.X + offset;
            return;
        }

        if (target.FreezePosition == MacDataGridFreezePosition.Right)
        {
            float offset = 0f;
            for (int i = 0; i < columnIndex; i++)
            {
                if (cols[i].FreezePosition == MacDataGridFreezePosition.Right)
                    offset += cols[i].ActualWidth > 0.5f ? cols[i].ActualWidth : Math.Max(1f, cols[i].Width);
            }
            x = dg.Bounds.Right - rightFrozenTotal + offset;
            return;
        }

        float scrollOffset = 0f;
        for (int i = 0; i < columnIndex; i++)
        {
            if (cols[i].FreezePosition == MacDataGridFreezePosition.None)
                scrollOffset += cols[i].ActualWidth > 0.5f ? cols[i].ActualWidth : Math.Max(1f, cols[i].Width);
        }

        x = dg.Bounds.X + leftFrozenTotal + scrollOffset - dg.ScrollOffsetX;
    }

    private static MacRect ComputeTreeDataGridHeaderItemBounds(
        MacTreeDataGrid tdg,
        IReadOnlyList<MacTreeColumn> cols,
        int columnIndex)
    {
        MacRect b = tdg.Bounds;
        if (b.IsEmpty || columnIndex < 0 || columnIndex >= cols.Count)
            return MacRect.Empty;

        float x = b.X - tdg.ScrollOffsetX;
        for (int i = 0; i < columnIndex; i++)
            x += Math.Max(1f, cols[i].Width);

        float w = Math.Max(1f, cols[columnIndex].Width);
        return tdg.TransformRectToWindow(SafeRect(x, b.Y, w, Math.Min(b.Height, tdg.HeaderHeight)));
    }

    private static MacRect ComputeTreeDataGridCellBounds(
        MacTreeDataGrid tdg,
        IReadOnlyList<MacTreeColumn> cols,
        int rowIndex,
        int columnIndex)
    {
        MacRect b = tdg.Bounds;
        if (b.IsEmpty || rowIndex < 0 || columnIndex < 0 || columnIndex >= cols.Count)
            return MacRect.Empty;

        float x = b.X - tdg.ScrollOffsetX;
        for (int i = 0; i < columnIndex; i++)
            x += Math.Max(1f, cols[i].Width);

        float w = Math.Max(1f, cols[columnIndex].Width);
        float rowY = b.Y + tdg.HeaderHeight + rowIndex * tdg.RowHeight - tdg.ScrollOffsetY;
        return tdg.TransformRectToWindow(SafeRect(x, rowY, w, tdg.RowHeight));
    }

    private static MacRect SafeRect(float x, float y, float width, float height)
    {
        if (width <= 0f || height <= 0f ||
            float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(width) || float.IsNaN(height) ||
            float.IsInfinity(x) || float.IsInfinity(y) || float.IsInfinity(width) || float.IsInfinity(height))
        {
            return MacRect.Empty;
        }

        return new MacRect(x, y, width, height);
    }

    private static IReadOnlyList<MacElement> GetOrderedChildren(MacElement element)
    {
        if (element is MacWindowRoot root)
        {
            // Match visual z-order (back-to-front) so hit-testing and screen-reader order match painting
            var list = new List<MacElement>(6);
            MacSidebar? sidebar = root.Sidebar;
            MacElement? content = root.Content;
            MacElement? activeOverlay = root.ActiveOverlay;
            MacElement? feedbackOverlay = root.FeedbackOverlay;

            if (sidebar != null && sidebar.IsVisible)
                list.Add(sidebar);
            if (content != null && content.IsVisible)
                list.Add(content);
            if (root.TitleBar.IsVisible)
                list.Add(root.TitleBar);

            // Include any extra custom root.Children not assigned to the named window slots
            IReadOnlyList<MacElement> allRootChildren = root.Children;
            for (int i = 0; i < allRootChildren.Count; i++)
            {
                MacElement child = allRootChildren[i];
                if (!child.IsVisible ||
                    ReferenceEquals(child, sidebar) ||
                    ReferenceEquals(child, content) ||
                    ReferenceEquals(child, root.TitleBar) ||
                    ReferenceEquals(child, activeOverlay) ||
                    ReferenceEquals(child, feedbackOverlay) ||
                    ReferenceEquals(child, root.PopupLayer))
                {
                    continue;
                }

                list.Add(child);
            }

            if (activeOverlay != null && activeOverlay.IsVisible)
                list.Add(activeOverlay);
            if (feedbackOverlay != null && feedbackOverlay.IsVisible)
                list.Add(feedbackOverlay);
            if (root.PopupLayer.HasOpenPopups && root.PopupLayer.IsVisible)
                list.Add(root.PopupLayer);
            return list;
        }

        IReadOnlyList<MacElement> children = element.Children;
        if (children.Count <= 1 || !HasNonZeroZIndex(children))
            return children;

        return GetZOrderedChildren(children);
    }

    private static bool HasNonZeroZIndex(IReadOnlyList<MacElement> children)
    {
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i].ZIndex != 0)
                return true;
        }

        return false;
    }

    private static MacElement[] GetZOrderedChildren(IReadOnlyList<MacElement> children)
    {
        int count = children.Count;
        var ordered = new MacElement[count];
        for (int i = 0; i < count; i++)
            ordered[i] = children[i];

        // Stable insertion sort ascending by ZIndex (ties preserve visual-tree insertion order)
        for (int i = 1; i < count; i++)
        {
            MacElement key = ordered[i];
            int keyZ = key.ZIndex;
            int j = i - 1;
            while (j >= 0 && ordered[j].ZIndex > keyZ)
            {
                ordered[j + 1] = ordered[j];
                j--;
            }
            ordered[j + 1] = key;
        }

        return ordered;
    }

    private static MacAccessibilityNode? FindChildNodeByRuntimeId(
        IReadOnlyList<MacAccessibilityNode> children,
        int runtimeId)
    {
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i].RuntimeId == runtimeId)
                return children[i];
        }

        return null;
    }

    private static MacElement? TryGetElement(
        Dictionary<int, WeakReference<MacElement>> lookup,
        int runtimeId)
    {
        if (lookup.TryGetValue(runtimeId, out WeakReference<MacElement>? weakRef) &&
            weakRef != null &&
            weakRef.TryGetTarget(out MacElement? element))
        {
            return element;
        }

        return null;
    }

    private static bool TryMapPointToLocal(MacElement element, MacPoint point, out MacPoint localPoint)
    {
        MacTransform2D transform = element.RenderTransform;
        if (transform.IsIdentity)
        {
            localPoint = point;
            return true;
        }

        MacRect bounds = element.Bounds;
        MacPoint origin = new(
            bounds.X + bounds.Width * element.RenderTransformOrigin.X,
            bounds.Y + bounds.Height * element.RenderTransformOrigin.Y);
        return transform.TryInverseTransformPoint(point, origin, out localPoint);
    }

    private static MacAccessibilityNode? FindDeepestNodeAt(
        MacAccessibilityNode node,
        MacPoint point,
        MacPoint windowPoint,
        Dictionary<int, WeakReference<MacElement>> lookup)
    {
        MacElement? element = TryGetElement(lookup, node.RuntimeId);
        if (element == null)
        {
            // Virtual child accessibility node: bounds are already in window DIP coordinates.
            for (int i = node.Children.Count - 1; i >= 0; i--)
            {
                MacAccessibilityNode? virtualHit = FindDeepestNodeAt(node.Children[i], point, windowPoint, lookup);
                if (virtualHit != null)
                    return virtualHit;
            }

            return !node.Bounds.IsEmpty && node.Bounds.Contains(windowPoint) ? node : null;
        }

        MacRect localBounds = element.Bounds;
        if (!TryMapPointToLocal(element, point, out MacPoint localPoint))
            return null;

        // Skip full-viewport feedback layers when nothing interactive occupies the point
        if (element is MacDrawer drawer && !drawer.IsOpen && drawer.SlideProgress.Value <= 0.005)
            return null;

        if (element is MacToastManager toastManager && toastManager.HitTest(point) == null)
            return null;

        if (element is MacNotificationCenter notificationCenter && notificationCenter.HitTest(point) == null)
            return null;

        if ((element.ClipToBounds || element is MacScrollViewer) &&
            !localBounds.IsEmpty &&
            !localBounds.Contains(localPoint))
        {
            return null;
        }

        bool hasChildTransform = element.HasChildCoordinateTransform;

        // Search front-to-back (last child rendered on top)
        for (int i = node.Children.Count - 1; i >= 0; i--)
        {
            MacAccessibilityNode childNode = node.Children[i];
            MacPoint childPoint = localPoint;
            if (hasChildTransform)
            {
                MacElement? childElement = TryGetElement(lookup, childNode.RuntimeId);
                if (childElement != null)
                    childPoint = element.TransformPointToChild(childElement, localPoint);
            }

            MacAccessibilityNode? hit = FindDeepestNodeAt(childNode, childPoint, windowPoint, lookup);
            if (hit != null)
                return hit;
        }

        // Transparent full-viewport overlay containers should never swallow hits over underlying controls
        if (element is MacFeedbackHost)
            return null;

        if (element is MacDrawer openDrawer && openDrawer.HitTest(point) == null)
            return null;

        if (!localBounds.IsEmpty && localBounds.Contains(localPoint))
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
            MacTitleBar => MacAccessibilityRole.TitleBar,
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
            MacNumericUpDown => MacAccessibilityRole.Spinner,
            MacStepper => MacAccessibilityRole.Spinner,
            MacSlider => MacAccessibilityRole.Slider,
            MacRangeSlider => MacAccessibilityRole.Slider,
            MacProgressBar => MacAccessibilityRole.ProgressBar,
            MacProgressRing => MacAccessibilityRole.ProgressBar,
            MacLabel => MacAccessibilityRole.Text,
            MacSelectableText => MacAccessibilityRole.Text,
            MacMarkdownView => MacAccessibilityRole.Document,
            MacTabView => MacAccessibilityRole.Tab,
            MacTabStrip => MacAccessibilityRole.Tab,
            MacSegmentedControl => MacAccessibilityRole.Group,
            MacListView => MacAccessibilityRole.List,
            MacVirtualListView => MacAccessibilityRole.List,
            MacCollectionView => MacAccessibilityRole.List,
            MacDataGrid => MacAccessibilityRole.DataGrid,
            MacTreeView => MacAccessibilityRole.Tree,
            MacTreeDataGrid => MacAccessibilityRole.Tree,
            MacSidebar => MacAccessibilityRole.List,
            MacPopUpButton => MacAccessibilityRole.ComboBox,
            MacEditableComboBox => MacAccessibilityRole.ComboBox,
            MacAutoCompleteBox => MacAccessibilityRole.ComboBox,
            MacMultiSelect => MacAccessibilityRole.ComboBox,
            MacTreeSelect => MacAccessibilityRole.ComboBox,
            MacCascader => MacAccessibilityRole.ComboBox,
            MacDatePicker => MacAccessibilityRole.ComboBox,
            MacDateRangePicker => MacAccessibilityRole.ComboBox,
            MacDateTimePicker => MacAccessibilityRole.ComboBox,
            MacCalendar => MacAccessibilityRole.Calendar,
            MacChart => MacAccessibilityRole.Chart,
            MacAlertDialog => MacAccessibilityRole.Dialog,
            MacSheet => MacAccessibilityRole.Dialog,
            MacImage => MacAccessibilityRole.Image,
            MacSvgIcon => MacAccessibilityRole.Image,
            MacScrollBar => MacAccessibilityRole.ScrollBar,
            MacToolbar => MacAccessibilityRole.Toolbar,
            MacMenuBar => MacAccessibilityRole.MenuBar,
            MacContextMenu => MacAccessibilityRole.Menu,
            MacStatusBar => MacAccessibilityRole.StatusBar,
            MacTooltip => MacAccessibilityRole.Tooltip,
            MacDivider => MacAccessibilityRole.Separator,
            MacExpander => MacAccessibilityRole.Group,
            MacCollapse => MacAccessibilityRole.Group,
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
            MacTitleBar tb => !string.IsNullOrEmpty(tb.Title) ? tb.Title : "Title Bar",
            MacPushButton btn => btn.Text,
            MacToggleButton toggleBtn => !string.IsNullOrEmpty(toggleBtn.Text) ? toggleBtn.Text : (toggleBtn.Name ?? string.Empty),
            MacDropDownButton dropBtn => !string.IsNullOrEmpty(dropBtn.Text) ? dropBtn.Text : (dropBtn.Name ?? string.Empty),
            MacSplitButton splitBtn => !string.IsNullOrEmpty(splitBtn.Text) ? splitBtn.Text : (splitBtn.Name ?? string.Empty),
            MacHyperlinkButton link => !string.IsNullOrEmpty(link.Text) ? link.Text : (link.Uri ?? string.Empty),
            MacCheckBox cb => cb.Label,
            MacSwitch sw => sw.Label,
            MacRadioButton rb => rb.Label,
            MacTextField tf => !string.IsNullOrEmpty(tf.Placeholder) ? tf.Placeholder : (tf.Name ?? string.Empty),
            MacTextArea ta => !string.IsNullOrEmpty(ta.Placeholder) ? ta.Placeholder : (ta.Name ?? string.Empty),
            MacLabel lbl => lbl.Text,
            MacSelectableText st => st.Text,
            MacTabView tv => tv.SelectedTab?.Title ?? (tv.Name ?? string.Empty),
            MacTabStrip ts => ts.SelectedItem?.Title ?? (ts.Name ?? string.Empty),
            MacPopUpButton pop => pop.SelectedOption?.Label ?? pop.Placeholder,
            MacEditableComboBox ecb => !string.IsNullOrEmpty(ecb.Placeholder) ? ecb.Placeholder : ecb.Text,
            MacAutoCompleteBox acb => !string.IsNullOrEmpty(acb.Placeholder) ? acb.Placeholder : acb.Text,
            MacDatePicker dp => dp.FormattedDate,
            MacCalendar cal => cal.DisplayMonth.ToString("Y", CultureInfo.CurrentCulture),
            MacChart chart => !string.IsNullOrEmpty(chart.Title) ? chart.Title! : "Chart",
            MacStatusBar sb => !string.IsNullOrEmpty(sb.ActivityText) ? sb.ActivityText! : "Status Bar",
            MacTooltip tip => tip.Text,
            MacExpander exp => exp.Header,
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
            MacTextField tf => tf.IsPassword && !tf.IsPasswordRevealed ? new string('\u2022', tf.Text.Length) : tf.Text,
            MacTextArea ta => ta.Text,
            MacCodeEditor ce => ce.Text,
            MacNumericUpDown nud => nud.Value.ToString("0.##", CultureInfo.InvariantCulture),
            MacStepper stepper => stepper.Value.ToString("0.##", CultureInfo.InvariantCulture),
            MacSlider slider => slider.Value.ToString("0.##", CultureInfo.InvariantCulture),
            MacProgressBar pb => pb.IsIndeterminate
                ? "Indeterminate"
                : ((int)Math.Round(pb.Progress * 100f)).ToString(CultureInfo.InvariantCulture) + "%",
            MacLabel lbl => lbl.Text,
            MacSelectableText st => st.Text,
            MacMarkdownView md => md.PlainText,
            MacTabView tv => tv.SelectedTab?.Title,
            MacTabStrip ts => ts.SelectedItem?.Title,
            MacSegmentedControl sc => sc.SelectedIndex >= 0 && sc.SelectedIndex < sc.Segments.Count
                ? sc.Segments[sc.SelectedIndex]
                : null,
            MacSidebar sb => sb.SelectedItem?.Title,
            MacListView lv => lv.SelectedItem?.Title,
            MacVirtualListView vlv => vlv.ItemCount.ToString(CultureInfo.InvariantCulture) + " items",
            MacCollectionView cv => cv.ItemCount.ToString(CultureInfo.InvariantCulture) + " items",
            MacTreeView tree => tree.SelectedNode?.Label,
            MacTreeDataGrid tdg => tdg.SelectedNode?.Label ?? (tdg.VisibleRows.Count.ToString(CultureInfo.InvariantCulture) + " rows"),
            MacDataGrid dg => dg.ViewItems.Count.ToString(CultureInfo.InvariantCulture) + " rows",
            MacPopUpButton pop => pop.SelectedOption?.Label,
            MacEditableComboBox ecb => ecb.Text,
            MacAutoCompleteBox acb => acb.Text,
            MacDatePicker dp => dp.FormattedDate,
            MacCalendar cal => cal.SelectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            MacTooltip tip => tip.Text,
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
            MacToggleButton toggleBtn => toggleBtn.IsChecked,
            MacDisclosureButton disclosureBtn => disclosureBtn.IsExpanded,
            _ => null
        };
    }

    private static bool ResolveSelectedState(MacElement element)
    {
        if (element.GetAccessibilitySelectedState())
            return true;

        return element switch
        {
            MacRadioButton rb => rb.IsSelected,
            MacToggleButton tb => tb.IsChecked,
            _ => false
        };
    }

    private static bool ResolveCanSelectMultiple(MacElement element) => element switch
    {
        MacDataGrid dg => dg.Selection.SelectionMode == MacSelectionMode.Multiple,
        MacTreeView tv => tv.SelectionMode == MacSelectionMode.Multiple,
        MacTreeDataGrid tdg => tdg.SelectionMode == MacSelectionMode.Multiple,
        MacVirtualListView vlv => vlv.Selection.SelectionMode == MacSelectionMode.Multiple,
        MacCollectionView cv => cv.SelectionMode == MacSelectionMode.Multiple,
        MacMultiSelect => true,
        _ => false
    };

    private static bool? ResolveExpandedState(MacElement element)
    {
        bool? direct = element.GetAccessibilityExpandedState();
        if (direct.HasValue)
            return direct;

        return element switch
        {
            MacExpander exp => exp.IsExpanded,
            MacDisclosureButton db => db.IsExpanded,
            MacPopUpButton pop => pop.IsOpen,
            MacEditableComboBox ecb => ecb.IsOpen,
            MacAutoCompleteBox acb => acb.IsDropDownOpen,
            MacMultiSelect ms => ms.IsOpen,
            MacTreeSelect ts => ts.IsOpen,
            MacCascader cas => cas.IsOpen,
            MacDatePicker dp => dp.IsCalendarOpen,
            MacDateRangePicker drp => drp.IsOpen,
            MacDateTimePicker dtp => dtp.IsOpen,
            MacDropDownButton ddb => ddb.IsOpen,
            MacSplitButton sb => sb.IsDropDownOpen,
            MacMenuBar mb => mb.ActiveMenuIndex >= 0 || mb.IsOverflowMenuOpen,
            MacContextMenu cm => cm.IsOpen,
            _ => null
        };
    }

    private static void ResolveGridDimensions(MacElement element, out int rowCount, out int columnCount)
    {
        switch (element)
        {
            case MacDataGrid dg:
                rowCount = dg.ViewItems.Count;
                columnCount = dg.VisibleColumns.Count;
                return;
            case MacTreeDataGrid tdg:
                rowCount = tdg.VisibleRows.Count;
                columnCount = tdg.Columns.Count;
                return;
            case MacCollectionView cv:
                rowCount = cv.RowCount;
                columnCount = cv.ColumnsCount;
                return;
            default:
                rowCount = 0;
                columnCount = 0;
                return;
        }
    }

    private static void ResolveScrollInfo(
        MacElement element,
        out bool isHorizontallyScrollable,
        out bool isVerticallyScrollable,
        out double? scrollPercentX,
        out double? scrollPercentY)
    {
        isHorizontallyScrollable = false;
        isVerticallyScrollable = false;
        scrollPercentX = null;
        scrollPercentY = null;

        switch (element)
        {
            case MacScrollViewer sv:
                ComputeAxisScrollInfo(sv.HorizontalScrollEnabled, sv.ScrollOffsetX, sv.MaxScrollOffsetX, out isHorizontallyScrollable, out scrollPercentX);
                ComputeAxisScrollInfo(sv.VerticalScrollEnabled, sv.ScrollOffsetY, sv.MaxScrollOffsetY, out isVerticallyScrollable, out scrollPercentY);
                return;
            case MacDataGrid dg:
                ComputeAxisScrollInfo(true, dg.ScrollOffsetX, dg.MaxScrollOffsetX, out isHorizontallyScrollable, out scrollPercentX);
                ComputeAxisScrollInfo(true, dg.ScrollOffsetY, dg.MaxScrollOffsetY, out isVerticallyScrollable, out scrollPercentY);
                return;
            case MacTreeView tv:
                ComputeAxisScrollInfo(true, tv.ScrollOffsetX, tv.MaxScrollOffsetX, out isHorizontallyScrollable, out scrollPercentX);
                ComputeAxisScrollInfo(true, tv.ScrollOffsetY, tv.MaxScrollOffsetY, out isVerticallyScrollable, out scrollPercentY);
                return;
            case MacTreeDataGrid tdg:
                ComputeAxisScrollInfo(true, tdg.ScrollOffsetX, tdg.MaxScrollOffsetX, out isHorizontallyScrollable, out scrollPercentX);
                ComputeAxisScrollInfo(true, tdg.ScrollOffsetY, tdg.MaxScrollOffsetY, out isVerticallyScrollable, out scrollPercentY);
                return;
            case MacVirtualListView vlv:
                ComputeAxisScrollInfo(true, vlv.ScrollOffsetY, vlv.MaxScrollOffsetY, out isVerticallyScrollable, out scrollPercentY);
                return;
            case MacCollectionView cv:
                ComputeAxisScrollInfo(true, cv.ScrollOffsetY, cv.MaxScrollOffsetY, out isVerticallyScrollable, out scrollPercentY);
                return;
            case MacSidebar sb:
                ComputeAxisScrollInfo(true, sb.ScrollOffsetY, sb.MaxScrollOffsetY, out isVerticallyScrollable, out scrollPercentY);
                return;
            case MacTextArea ta:
                ComputeAxisScrollInfo(true, ta.ScrollOffsetX, ta.HorizontalScrollBar.MaxOffset, out isHorizontallyScrollable, out scrollPercentX);
                ComputeAxisScrollInfo(true, ta.ScrollOffsetY, ta.ScrollBar.MaxOffset, out isVerticallyScrollable, out scrollPercentY);
                return;
            case MacCodeEditor ce:
                ComputeAxisScrollInfo(true, ce.ScrollOffsetX, ce.HorizontalScrollBar.MaxOffset, out isHorizontallyScrollable, out scrollPercentX);
                ComputeAxisScrollInfo(true, ce.ScrollOffsetY, ce.ScrollBar.MaxOffset, out isVerticallyScrollable, out scrollPercentY);
                return;
        }
    }

    private static void ComputeAxisScrollInfo(
        bool axisEnabled,
        float offset,
        float maxOffset,
        out bool isScrollable,
        out double? scrollPercent)
    {
        if (!axisEnabled || maxOffset <= 0.5f || float.IsNaN(maxOffset) || float.IsInfinity(maxOffset))
        {
            isScrollable = false;
            scrollPercent = null;
            return;
        }

        isScrollable = true;
        double safeOffset = float.IsNaN(offset) || float.IsInfinity(offset) ? 0.0 : offset;
        scrollPercent = MathHelper.Clamp(safeOffset / maxOffset * 100.0, 0.0, 100.0);
    }

    private static bool ResolveReadOnlyState(MacElement element)
    {
        if (element.GetAccessibilityReadOnlyState())
            return true;

        return element switch
        {
            MacTextField tf => tf.IsReadOnly,
            MacTextArea ta => ta.IsReadOnly,
            MacCodeEditor ce => ce.IsReadOnly,
            MacEditableComboBox ecb => ecb.IsReadOnly,
            MacAutoCompleteBox acb => acb.IsReadOnly,
            MacProgressBar => true,
            MacProgressRing => true,
            MacLabel => true,
            MacSelectableText => true,
            MacRichTextBlock => true,
            MacMarkdownView => true,
            _ => false
        };
    }

    private static string? ResolveAutomationId(MacElement element)
    {
        if (!string.IsNullOrEmpty(element.AutomationId))
            return element.AutomationId;

        return !string.IsNullOrEmpty(element.Name) ? element.Name : null;
    }

    private static string? ResolveLiveRegionPoliteness(MacElement element)
    {
        if (!string.IsNullOrWhiteSpace(element.AccessibilityLiveRegion))
            return element.AccessibilityLiveRegion;

        return element is MacToastManager or MacStatusBar ? "polite" : null;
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

    private enum VirtualItemKind : byte
    {
        DataGridHeader = 1,
        DataGridHeaderItem = 2,
        DataGridRow = 3,
        DataGridCell = 4,
        TreeViewItem = 5,
        TreeDataGridHeader = 6,
        TreeDataGridHeaderItem = 7,
        TreeDataGridItem = 8,
        TreeDataGridCell = 9,
        ListViewItem = 10,
        VirtualListItem = 11,
        CollectionViewItem = 12,
        TabViewItem = 13,
        TabStripItem = 14,
        MenuBarItem = 15,
        ContextMenuItem = 16,
        SegmentedControlItem = 17,
        SidebarItem = 18
    }

    private readonly struct VirtualIdKey : IEquatable<VirtualIdKey>
    {
        public VirtualIdKey(byte kind, int index, int subIndex)
        {
            Kind = kind;
            Index = index;
            SubIndex = subIndex;
        }

        public byte Kind { get; }
        public int Index { get; }
        public int SubIndex { get; }

        public bool Equals(VirtualIdKey other) =>
            Kind == other.Kind && Index == other.Index && SubIndex == other.SubIndex;

        public override bool Equals(object? obj) => obj is VirtualIdKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + Kind;
                hash = hash * 31 + Index;
                hash = hash * 31 + SubIndex;
                return hash;
            }
        }
    }

    private sealed class VirtualIdTable
    {
        private readonly object _sync = new();
        private readonly Dictionary<VirtualIdKey, int> _indexedIds = new();
        private readonly Dictionary<string, int> _keyedIds = new(StringComparer.Ordinal);
        private readonly ConditionalWeakTable<MacTreeNode, RuntimeIdBox> _treeNodeIds = new();

        public int GetOrCreateIndexedId(VirtualIdKey key)
        {
            lock (_sync)
            {
                if (_indexedIds.TryGetValue(key, out int existing))
                    return existing;

                int allocated = Interlocked.Increment(ref _nextVirtualRuntimeId);
                _indexedIds[key] = allocated;
                return allocated;
            }
        }

        public int GetOrCreateKeyedId(string key)
        {
            lock (_sync)
            {
                if (_keyedIds.TryGetValue(key, out int existing))
                    return existing;

                int allocated = Interlocked.Increment(ref _nextVirtualRuntimeId);
                _keyedIds[key] = allocated;
                return allocated;
            }
        }

        public int GetOrCreateTreeNodeId(MacTreeNode node)
        {
            return _treeNodeIds.GetValue(
                node,
                static _ => new RuntimeIdBox(Interlocked.Increment(ref _nextVirtualRuntimeId))).Id;
        }
    }

    private sealed class VirtualTarget
    {
        public VirtualTarget(
            WeakReference<MacElement> owner,
            VirtualItemKind kind,
            int index,
            int subIndex = -1,
            WeakReference<MacTreeNode>? treeNode = null,
            string? itemKey = null)
        {
            Owner = owner;
            Kind = kind;
            Index = index;
            SubIndex = subIndex;
            TreeNode = treeNode;
            ItemKey = itemKey;
        }

        public WeakReference<MacElement> Owner { get; }
        public VirtualItemKind Kind { get; }
        public int Index { get; }
        public int SubIndex { get; }
        public WeakReference<MacTreeNode>? TreeNode { get; }
        public string? ItemKey { get; }
    }

    private sealed class WeakFocusBridge
    {
        private readonly WeakReference<MacAccessibilityTreeBuilder> _builderRef;
        private FocusManager? _focusManager;

        public WeakFocusBridge(MacAccessibilityTreeBuilder builder, FocusManager focusManager)
        {
            _builderRef = new WeakReference<MacAccessibilityTreeBuilder>(builder);
            _focusManager = focusManager;
            focusManager.FocusChanged += OnFocusChanged;
        }

        public void Detach()
        {
            FocusManager? fm = _focusManager;
            _focusManager = null;
            if (fm != null)
                fm.FocusChanged -= OnFocusChanged;
        }

        private void OnFocusChanged(MacElement? previous, MacElement? next)
        {
            if (_builderRef.TryGetTarget(out MacAccessibilityTreeBuilder? builder) && builder != null)
            {
                builder.NotifyFocusChanged(next);
            }
            else
            {
                Detach();
            }
        }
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
