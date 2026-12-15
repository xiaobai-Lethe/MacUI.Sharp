using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Input;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Overlay;

/// <summary>
/// Configuration options for opening a floating or modal popup in <see cref="MacPopupLayer"/>.
/// </summary>
public sealed class MacPopupOptions
{
    /// <summary>
    /// Initializes a new <see cref="MacPopupOptions"/> instance with default popup behavior.
    /// </summary>
    public MacPopupOptions()
    {
    }

    /// <summary>
    /// Gets or sets the preferred popup placement relative to the anchor rectangle (default <see cref="MacPopupPlacement.BottomStart"/>).
    /// </summary>
    public MacPopupPlacement Placement { get; set; } = MacPopupPlacement.BottomStart;

    /// <summary>
    /// Gets or sets the gap in DIPs between the anchor rectangle and the popup along the placement axis (default <c>6</c>).
    /// </summary>
    public float Offset { get; set; } = 6f;

    /// <summary>
    /// Gets or sets an optional viewport edge margin in DIPs overriding <see cref="MacPopupLayer.ViewportMargin"/>.
    /// </summary>
    public float? ViewportMargin { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether clicking outside the popup automatically closes it (default <see langword="true"/>).
    /// </summary>
    public bool LightDismiss { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether pressing Escape closes the popup when topmost (default <see langword="true"/>).
    /// </summary>
    public bool CloseOnEscape { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the popup is modal, trapping Tab focus and blocking outside clicks from passing through.
    /// </summary>
    public bool IsModal { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to host the popup in a borderless OS top-level floating window when supported by the attached host.
    /// </summary>
    public bool UseNativeTopLevelWindow { get; set; }

    /// <summary>
    /// Gets or sets an optional callback invoked immediately after the popup closes.
    /// </summary>
    public Action? OnClosed { get; set; }
}

/// <summary>
/// Represents an active floating popup hosted within a <see cref="MacPopupLayer"/>.
/// </summary>
public sealed class MacPopupEntry
{
    /// <summary>
    /// Initializes a new <see cref="MacPopupEntry"/> with the specified content, anchor, placement, and dismissal behavior.
    /// </summary>
    /// <param name="content">The visual element displayed inside the popup.</param>
    /// <param name="anchor">The anchor rectangle in window DIP coordinates.</param>
    /// <param name="placement">Preferred placement relative to <paramref name="anchor"/> (default <see cref="MacPopupPlacement.BottomStart"/>).</param>
    /// <param name="offset">Gap in DIPs between <paramref name="anchor"/> and the popup along the placement axis (default <c>6</c>).</param>
    /// <param name="lightDismiss">Whether clicking outside the popup automatically closes it (default <see langword="true"/>).</param>
    /// <param name="closeOnEscape">Whether pressing Escape closes the popup when topmost (default <see langword="true"/>).</param>
    /// <param name="onClosed">Optional callback invoked after the popup closes.</param>
    /// <param name="isModal">Whether this popup traps Tab focus and blocks outside clicks from passing through.</param>
    /// <param name="useNativeTopLevelWindow">Whether to host this popup in an OS top-level floating window when supported.</param>
    public MacPopupEntry(
        MacElement content,
        MacRect anchor,
        MacPopupPlacement placement = MacPopupPlacement.BottomStart,
        float offset = 6f,
        bool lightDismiss = true,
        bool closeOnEscape = true,
        Action? onClosed = null,
        bool isModal = false,
        bool useNativeTopLevelWindow = false)
    {
        Content = content ?? throw new ArgumentNullException(nameof(content));
        Anchor = anchor;
        Placement = placement;
        ResolvedPlacement = placement;
        Offset = offset;
        LightDismiss = lightDismiss;
        CloseOnEscape = closeOnEscape;
        OnClosed = onClosed;
        IsModal = isModal;
        UseNativeTopLevelWindow = useNativeTopLevelWindow;
    }

    /// <summary>
    /// Visual element displayed inside the popup.
    /// </summary>
    public MacElement Content { get; }

    /// <summary>
    /// Anchor rectangle in window DIP coordinates used to position this popup.
    /// </summary>
    public MacRect Anchor { get; set; }

    /// <summary>
    /// Preferred popup placement relative to <see cref="Anchor"/>.
    /// </summary>
    public MacPopupPlacement Placement { get; set; }

    /// <summary>
    /// Actual placement selected after automatic viewport flipping.
    /// </summary>
    public MacPopupPlacement ResolvedPlacement { get; internal set; }

    /// <summary>
    /// Gap in DIP between <see cref="Anchor"/> and the popup along the placement axis.
    /// </summary>
    public float Offset { get; set; }

    /// <summary>
    /// Minimum inset in DIP from the host viewport edges when clamping.
    /// </summary>
    public float ViewportMargin { get; set; } = 8f;

    /// <summary>
    /// When <see langword="true"/>, clicking outside this popup automatically closes it.
    /// </summary>
    public bool LightDismiss { get; set; }

    /// <summary>
    /// When <see langword="true"/>, pressing the Escape key closes this popup when it is topmost.
    /// </summary>
    public bool CloseOnEscape { get; set; }

    /// <summary>
    /// When <see langword="true"/>, this popup traps Tab keyboard focus and prevents outside clicks
    /// from passing through to underlying controls.
    /// </summary>
    public bool IsModal { get; set; }

    /// <summary>
    /// When <see langword="true"/> and the attached platform window implements <see cref="IOsPopupHostCapability"/>,
    /// hosts this popup in a borderless OS top-level floating window so it can extend outside the owner window.
    /// </summary>
    public bool UseNativeTopLevelWindow { get; set; }

    /// <summary>
    /// Optional callback invoked after this popup closes.
    /// </summary>
    public Action? OnClosed { get; set; }

    /// <summary>
    /// Most recently computed popup rectangle in window DIP coordinates.
    /// </summary>
    public MacRect ComputedBounds { get; internal set; } = MacRect.Empty;

    /// <summary>
    /// Indicates whether this popup entry is currently open in a <see cref="MacPopupLayer"/>.
    /// </summary>
    public bool IsOpen { get; internal set; }

    /// <summary>
    /// Indicates whether this popup is currently presented in an OS-level top-level popup window.
    /// </summary>
    public bool IsHostedInOsPopup => OsPopupWindow != null && OsPopupWindow.IsVisible;

    /// <summary>
    /// Origin (<c>(X, Y)</c>) of this popup's surface in owner-window logical DIP coordinates.
    /// For OS top-level popups whose content is arranged at <c>(0, 0)</c> on a separate surface,
    /// this equals <c>(ComputedBounds.X, ComputedBounds.Y)</c>; for in-window popups it is <see cref="MacPoint.Zero"/>.
    /// </summary>
    public MacPoint PopupOriginInOwner { get; internal set; } = MacPoint.Zero;

    internal bool IsEntering { get; set; }
    internal double EnterElapsed { get; set; }
    internal IOsPopupWindow? OsPopupWindow { get; set; }
    internal Action? DetachOsPopup { get; set; }
    internal MacSize LastOsRenderSize { get; set; } = MacSize.Zero;
    internal MacPopupEntry? ParentOsEntry { get; set; }
    internal MacPoint AppliedParentOrigin { get; set; } = MacPoint.Zero;
}

/// <summary>
/// Full-viewport overlay container managing z-ordered floating popups (menus, dropdowns, popovers, tooltips)
/// with automatic positioning, light-dismiss on outside clicks, Escape dismissal, and front-to-back hit testing.
/// </summary>
public sealed class MacPopupLayer : MacElement
{
    private const double PopupEnterDurationSeconds = 0.16;

    private readonly List<MacPopupEntry> _entries = new();
    private IOsPopupHostCapability? _osPopupHost;
    private MacPopupEntry? _activeOsPopupDispatchEntry;
    private float _viewportMargin = 8f;

    /// <summary>
    /// Initializes a new empty <see cref="MacPopupLayer"/> overlay container.
    /// </summary>
    public MacPopupLayer()
    {
    }

    /// <summary>
    /// Raised immediately after a popup entry is opened.
    /// </summary>
    public event Action<MacPopupEntry>? PopupOpened;

    /// <summary>
    /// Raised immediately after a popup entry is closed.
    /// </summary>
    public event Action<MacPopupEntry>? PopupClosed;

    /// <summary>
    /// Ordered open popups from bottom-most (index 0) to top-most (last index).
    /// </summary>
    public IReadOnlyList<MacPopupEntry> Entries => _entries;

    /// <summary>
    /// Returns <see langword="true"/> when at least one popup is currently open.
    /// </summary>
    public bool HasOpenPopups => _entries.Count > 0;

    /// <summary>
    /// Topmost active popup entry, or <see langword="null"/> if no popups are open.
    /// </summary>
    public MacPopupEntry? TopEntry => _entries.Count > 0 ? _entries[_entries.Count - 1] : null;

    /// <summary>
    /// Returns the topmost open visible modal popup content (for example a modal popover,
    /// command palette, or drawer hosted in this layer), or <see langword="null"/> when none is open.
    /// Used by <see cref="MacWindowRoot"/> to trap Tab keyboard focus within the active modal popup.
    /// </summary>
    public MacElement? ActiveModalPopupContent
    {
        get
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                MacPopupEntry entry = _entries[i];
                if (entry.IsModal && entry.Content.IsVisible)
                    return entry.Content;
            }

            return null;
        }
    }

    /// <summary>
    /// Default viewport edge margin in DIPs applied to newly opened popups (default <c>8</c>; negative values clamp to <c>0</c>, non-finite values reset to <c>8</c>).
    /// </summary>
    public float ViewportMargin
    {
        get => _viewportMargin;
        set => _viewportMargin = (float.IsNaN(value) || float.IsInfinity(value)) ? 8f : Math.Max(0f, value);
    }

    /// <summary>
    /// Attaches or detaches an optional <see cref="IOsPopupHostCapability"/> used to host popups
    /// in borderless OS top-level floating windows when requested or overflowing the owner window.
    /// </summary>
    /// <param name="host">The platform OS popup host capability, or <see langword="null"/> to detach any existing host.</param>
    public void AttachOsPopupHost(IOsPopupHostCapability? host)
    {
        if (ReferenceEquals(_osPopupHost, host))
            return;

        DetachAllOsPopupWindows();

        _osPopupHost = host;

        if (_entries.Count > 0 && !Bounds.IsEmpty)
        {
            RepositionAll();
        }
    }

    /// <summary>
    /// Marks this popup layer and any visible OS top-level floating popup surfaces as needing repaint.
    /// </summary>
    /// <param name="dirtyBounds">Optional dirty sub-rectangle in window DIP coordinates, or <see langword="null"/> to invalidate the full layer.</param>
    public override void InvalidateVisual(MacRect? dirtyBounds)
    {
        base.InvalidateVisual(dirtyBounds);

        for (int i = 0; i < _entries.Count; i++)
        {
            IOsPopupWindow? osPopup = _entries[i].OsPopupWindow;
            if (osPopup != null && osPopup.IsVisible)
            {
                osPopup.Invalidate();
            }
        }
    }

    /// <inheritdoc />
    protected override bool CanCullSubtreeByBounds => false;

    /// <summary>
    /// Gets a value indicating whether any open popup is running its entrance transition or any child element has an active animation.
    /// </summary>
    public override bool HasActiveAnimation
    {
        get
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].IsEntering)
                    return true;
            }
            return base.HasActiveAnimation;
        }
    }

    /// <summary>
    /// Immediately snaps all active popup entrance animations to their final settled state.
    /// </summary>
    public void SnapAnimations()
    {
        bool changed = false;
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].IsEntering)
            {
                _entries[i].IsEntering = false;
                _entries[i].EnterElapsed = PopupEnterDurationSeconds;
                changed = true;
            }
        }

        if (changed)
            InvalidateVisual();
    }

    /// <summary>
    /// Opens a popup displaying <paramref name="content"/> anchored to <paramref name="anchor"/>.
    /// If <paramref name="content"/> is already open in this layer, its previous entry is closed first.
    /// </summary>
    /// <param name="content">The visual element to display inside the popup.</param>
    /// <param name="anchor">The anchor rectangle in window DIP coordinates.</param>
    /// <param name="placement">Preferred placement relative to <paramref name="anchor"/> (default <see cref="MacPopupPlacement.BottomStart"/>).</param>
    /// <param name="offset">Gap in DIPs between <paramref name="anchor"/> and the popup along the placement axis (default <c>6</c>).</param>
    /// <param name="lightDismiss">Whether clicking outside the popup automatically closes it (default <see langword="true"/>).</param>
    /// <param name="closeOnEscape">Whether pressing Escape closes the popup when topmost (default <see langword="true"/>).</param>
    /// <param name="onClosed">Optional callback invoked after the popup closes.</param>
    /// <param name="isModal">Whether this popup traps Tab focus and blocks outside clicks from passing through.</param>
    /// <param name="useNativeTopLevelWindow">Whether to host this popup in an OS top-level floating window when supported.</param>
    /// <returns>The created <see cref="MacPopupEntry"/> representing the opened popup.</returns>
    public MacPopupEntry Open(
        MacElement content,
        MacRect anchor,
        MacPopupPlacement placement = MacPopupPlacement.BottomStart,
        float offset = 6f,
        bool lightDismiss = true,
        bool closeOnEscape = true,
        Action? onClosed = null,
        bool isModal = false,
        bool useNativeTopLevelWindow = false)
    {
        return OpenCore(
            content,
            anchor,
            placement,
            offset,
            ViewportMargin,
            lightDismiss,
            closeOnEscape,
            onClosed,
            isModal,
            useNativeTopLevelWindow);
    }

    /// <summary>
    /// Opens a popup displaying <paramref name="content"/> configured via <paramref name="options"/>.
    /// </summary>
    /// <param name="content">The visual element to display inside the popup.</param>
    /// <param name="anchor">The anchor rectangle in window DIP coordinates.</param>
    /// <param name="options">Configuration options controlling placement, margins, dismissal, and native window hosting.</param>
    /// <returns>The created <see cref="MacPopupEntry"/> representing the opened popup.</returns>
    public MacPopupEntry Open(MacElement content, MacRect anchor, MacPopupOptions options)
    {
        if (content == null)
            throw new ArgumentNullException(nameof(content));
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        float effectiveViewportMargin = options.ViewportMargin.HasValue &&
                                        !float.IsNaN(options.ViewportMargin.Value) &&
                                        !float.IsInfinity(options.ViewportMargin.Value)
            ? Math.Max(0f, options.ViewportMargin.Value)
            : ViewportMargin;

        return OpenCore(
            content,
            anchor,
            options.Placement,
            options.Offset,
            effectiveViewportMargin,
            options.LightDismiss,
            options.CloseOnEscape,
            options.OnClosed,
            options.IsModal,
            options.UseNativeTopLevelWindow);
    }

    /// <summary>
    /// Opens a popup displaying <paramref name="content"/> anchored to <paramref name="anchorElement"/>,
    /// translating <paramref name="anchorElement"/>'s bounds through ancestor transforms
    /// (<see cref="MacElement.PointToWindow(MacPoint)"/>) and any hosting OS popup offset
    /// (<see cref="MacPopupEntry.PopupOriginInOwner"/>).
    /// </summary>
    /// <param name="content">The visual element to display inside the popup.</param>
    /// <param name="anchorElement">The element whose transformed bounds provide the popup anchor rectangle.</param>
    /// <param name="placement">Preferred placement relative to <paramref name="anchorElement"/> (default <see cref="MacPopupPlacement.BottomStart"/>).</param>
    /// <param name="offset">Gap in DIPs between the anchor and the popup along the placement axis (default <c>6</c>).</param>
    /// <param name="lightDismiss">Whether clicking outside the popup automatically closes it (default <see langword="true"/>).</param>
    /// <param name="closeOnEscape">Whether pressing Escape closes the popup when topmost (default <see langword="true"/>).</param>
    /// <param name="onClosed">Optional callback invoked after the popup closes.</param>
    /// <param name="isModal">Whether this popup traps Tab focus and blocks outside clicks from passing through.</param>
    /// <param name="useNativeTopLevelWindow">Whether to host this popup in an OS top-level floating window when supported.</param>
    /// <returns>The created <see cref="MacPopupEntry"/> representing the opened popup.</returns>
    public MacPopupEntry Open(
        MacElement content,
        MacElement anchorElement,
        MacPopupPlacement placement = MacPopupPlacement.BottomStart,
        float offset = 6f,
        bool lightDismiss = true,
        bool closeOnEscape = true,
        Action? onClosed = null,
        bool isModal = false,
        bool useNativeTopLevelWindow = false)
    {
        if (content == null)
            throw new ArgumentNullException(nameof(content));
        if (anchorElement == null)
            throw new ArgumentNullException(nameof(anchorElement));

        MacPopupEntry? parentOsEntry = FindHostingOsPopupEntry(anchorElement);
        MacRect resolvedAnchor = ResolveAnchorBounds(anchorElement);
        bool effectiveUseOs = useNativeTopLevelWindow || (!isModal && parentOsEntry != null);

        return OpenCore(
            content,
            resolvedAnchor,
            placement,
            offset,
            ViewportMargin,
            lightDismiss,
            closeOnEscape,
            onClosed,
            isModal,
            effectiveUseOs,
            anchorAlreadyInOwnerCoords: true,
            explicitParentOsEntry: parentOsEntry);
    }

    /// <summary>
    /// Opens a popup displaying <paramref name="content"/> anchored to <paramref name="anchorElement"/>
    /// and configured via <paramref name="options"/>.
    /// </summary>
    /// <param name="content">The visual element to display inside the popup.</param>
    /// <param name="anchorElement">The element whose transformed bounds provide the popup anchor rectangle.</param>
    /// <param name="options">Configuration options controlling placement, margins, dismissal, and native window hosting.</param>
    /// <returns>The created <see cref="MacPopupEntry"/> representing the opened popup.</returns>
    public MacPopupEntry Open(MacElement content, MacElement anchorElement, MacPopupOptions options)
    {
        if (content == null)
            throw new ArgumentNullException(nameof(content));
        if (anchorElement == null)
            throw new ArgumentNullException(nameof(anchorElement));
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        float effectiveViewportMargin = options.ViewportMargin.HasValue &&
                                        !float.IsNaN(options.ViewportMargin.Value) &&
                                        !float.IsInfinity(options.ViewportMargin.Value)
            ? Math.Max(0f, options.ViewportMargin.Value)
            : ViewportMargin;

        MacPopupEntry? parentOsEntry = FindHostingOsPopupEntry(anchorElement);
        MacRect resolvedAnchor = ResolveAnchorBounds(anchorElement);
        bool effectiveUseOs = options.UseNativeTopLevelWindow || (!options.IsModal && parentOsEntry != null);

        return OpenCore(
            content,
            resolvedAnchor,
            options.Placement,
            options.Offset,
            effectiveViewportMargin,
            options.LightDismiss,
            options.CloseOnEscape,
            options.OnClosed,
            options.IsModal,
            effectiveUseOs,
            anchorAlreadyInOwnerCoords: true,
            explicitParentOsEntry: parentOsEntry);
    }

    /// <summary>
    /// Computes <paramref name="anchorElement"/>'s bounding rectangle in owner-window logical DIP coordinates,
    /// applying any ancestor transforms (<see cref="MacElement.PointToWindow(MacPoint)"/>) and offsetting by
    /// <see cref="MacPopupEntry.PopupOriginInOwner"/> when <paramref name="anchorElement"/> resides inside an
    /// OS top-level popup window.
    /// </summary>
    /// <param name="anchorElement">The element whose owner-window bounding rectangle to resolve.</param>
    /// <returns>The resolved anchor bounds in owner-window DIP coordinates, or <see cref="MacRect.Empty"/> if unarranged.</returns>
    public MacRect ResolveAnchorBounds(MacElement anchorElement)
    {
        if (anchorElement == null)
            throw new ArgumentNullException(nameof(anchorElement));

        MacRect bounds = anchorElement.Bounds;
        if (bounds.IsEmpty)
            return MacRect.Empty;

        MacRect resolved;
        if (!anchorElement.HasTransformInAncestorChain)
        {
            resolved = bounds;
        }
        else
        {
            MacPoint p0 = anchorElement.PointToWindow(new MacPoint(bounds.Left, bounds.Top));
            MacPoint p1 = anchorElement.PointToWindow(new MacPoint(bounds.Right, bounds.Top));
            MacPoint p2 = anchorElement.PointToWindow(new MacPoint(bounds.Right, bounds.Bottom));
            MacPoint p3 = anchorElement.PointToWindow(new MacPoint(bounds.Left, bounds.Bottom));

            float minX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X));
            float minY = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
            float maxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
            float maxY = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));
            resolved = new MacRect(minX, minY, Math.Max(0f, maxX - minX), Math.Max(0f, maxY - minY));
        }

        MacPopupEntry? hostingOsEntry = FindHostingOsPopupEntry(anchorElement);
        if (hostingOsEntry != null && hostingOsEntry.IsHostedInOsPopup)
        {
            MacPoint origin = hostingOsEntry.PopupOriginInOwner;
            resolved = resolved.Offset(origin.X, origin.Y);
        }

        return resolved;
    }

    private MacPopupEntry OpenCore(
        MacElement content,
        MacRect anchor,
        MacPopupPlacement placement,
        float offset,
        float viewportMargin,
        bool lightDismiss,
        bool closeOnEscape,
        Action? onClosed,
        bool isModal,
        bool useNativeTopLevelWindow,
        bool anchorAlreadyInOwnerCoords = false,
        MacPopupEntry? explicitParentOsEntry = null)
    {
        if (content == null)
            throw new ArgumentNullException(nameof(content));

        // Avoid duplicate hosting of the same element, and detach from any existing parent
        // before registering the new entry so AddChild(content) cannot trigger OnChildRemoved
        // against the newly added entry.
        Close(content);
        if (content.Parent != null)
        {
            content.Parent.RemoveChild(content);
        }

        if (HasEntryForContent(content))
        {
            DetachEntriesForContentSilently(content);
            if (ReferenceEquals(content.Parent, this))
                RemoveChild(content);
        }

        MacPopupEntry? parentOsEntry = explicitParentOsEntry;
        if (parentOsEntry != null && !parentOsEntry.IsOpen)
            parentOsEntry = null;

        MacRect resolvedAnchor = anchor;
        MacPoint appliedParentOrigin = MacPoint.Zero;

        if (!anchorAlreadyInOwnerCoords)
        {
            parentOsEntry = ResolveParentOsPopupEntry(content, anchor);
            if (parentOsEntry != null && parentOsEntry.IsHostedInOsPopup)
            {
                appliedParentOrigin = parentOsEntry.PopupOriginInOwner;
                resolvedAnchor = anchor.Offset(appliedParentOrigin.X, appliedParentOrigin.Y);
                if (!isModal)
                    useNativeTopLevelWindow = true;
            }
        }
        else if (parentOsEntry != null && parentOsEntry.IsHostedInOsPopup)
        {
            appliedParentOrigin = parentOsEntry.PopupOriginInOwner;
        }

        float safeOffset = (float.IsNaN(offset) || float.IsInfinity(offset)) ? 0f : offset;
        float safeMargin = (float.IsNaN(viewportMargin) || float.IsInfinity(viewportMargin))
            ? ViewportMargin
            : Math.Max(0f, viewportMargin);

        bool shouldAnimate = !MacConfig.ReduceMotion && MacConfig.AnimationEnabled;
        var entry = new MacPopupEntry(
            content,
            resolvedAnchor,
            placement,
            safeOffset,
            lightDismiss,
            closeOnEscape,
            onClosed,
            isModal,
            useNativeTopLevelWindow)
        {
            ViewportMargin = safeMargin,
            IsOpen = true,
            IsEntering = shouldAnimate,
            EnterElapsed = shouldAnimate ? 0.0 : PopupEnterDurationSeconds,
            ParentOsEntry = parentOsEntry,
            AppliedParentOrigin = appliedParentOrigin
        };

        _entries.Add(entry);
        try
        {
            AddChild(content);
        }
        catch
        {
            int addedIndex = _entries.IndexOf(entry);
            if (addedIndex >= 0)
                _entries.RemoveAt(addedIndex);
            FinalizeClosedEntry(entry, out _);
            TrimEntriesCapacityIfIdle();
            throw;
        }

        // If AttachedToVisualTree re-entrantly closed this entry, abort layout and PopupOpened
        // so closed popups never create orphaned OS windows or fire PopupOpened after PopupClosed.
        if (!entry.IsOpen || _entries.IndexOf(entry) < 0)
        {
            if (ReferenceEquals(content.Parent, this) && !HasEntryForContent(content))
                RemoveChild(content);
            return entry;
        }

        if (!Bounds.IsEmpty)
        {
            LayoutEntry(entry, Bounds);
            if (!entry.IsOpen || _entries.IndexOf(entry) < 0)
                return entry;
        }

        InvalidateMeasure();
        InvalidateVisual();
        PopupOpened?.Invoke(entry);
        return entry;
    }

    /// <summary>
    /// Alias for <see cref="Open(MacElement, MacRect, MacPopupOptions)"/> with optional <paramref name="options"/>.
    /// </summary>
    /// <param name="content">The visual element to display inside the popup.</param>
    /// <param name="anchor">The anchor rectangle in window DIP coordinates.</param>
    /// <param name="options">Optional popup configuration; uses defaults when <see langword="null"/>.</param>
    /// <returns>The created <see cref="MacPopupEntry"/> representing the opened popup.</returns>
    public MacPopupEntry ShowPopup(MacElement content, MacRect anchor, MacPopupOptions? options = null) =>
        options != null ? Open(content, anchor, options) : Open(content, anchor);

    /// <summary>
    /// Closes the specified <paramref name="entry"/> and invokes its <see cref="MacPopupEntry.OnClosed"/> callback.
    /// </summary>
    /// <param name="entry">The popup entry to close.</param>
    /// <returns><see langword="true"/> if <paramref name="entry"/> was open in this layer and closed; otherwise, <see langword="false"/>.</returns>
    public bool Close(MacPopupEntry entry)
    {
        if (entry == null)
            return false;

        int index = _entries.IndexOf(entry);
        if (index < 0)
            return false;

        _entries.RemoveAt(index);
        FinalizeClosedEntry(entry, out Action? onClosed);

        if (ReferenceEquals(entry.Content.Parent, this))
            RemoveChild(entry.Content);

        TrimEntriesCapacityIfIdle();
        InvalidateMeasure();
        InvalidateVisual();

        InvokeClosedCallbacks(entry, onClosed);
        return true;
    }

    /// <summary>
    /// Closes the popup hosting <paramref name="content"/>, if open.
    /// </summary>
    /// <param name="content">The popup content element whose entry should be closed.</param>
    /// <returns><see langword="true"/> if a matching open popup was found and closed; otherwise, <see langword="false"/>.</returns>
    public bool Close(MacElement content)
    {
        if (content == null)
            return false;

        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_entries[i].Content, content))
            {
                return Close(_entries[i]);
            }
        }

        return false;
    }

    /// <summary>
    /// Closes the topmost open popup, if any.
    /// </summary>
    public void CloseTop()
    {
        if (_entries.Count > 0)
        {
            Close(_entries[_entries.Count - 1]);
        }
    }

    /// <summary>
    /// Closes all open popups in top-to-bottom (LIFO) order.
    /// </summary>
    public void CloseAll()
    {
        if (_entries.Count == 0)
            return;

        // Snapshot current entries so re-entrant OnClosed/PopupClosed callbacks opening
        // new popups cannot trigger an infinite close loop.
        MacPopupEntry[] snapshot = _entries.ToArray();
        for (int i = snapshot.Length - 1; i >= 0; i--)
        {
            Close(snapshot[i]);
        }
    }

    /// <summary>
    /// Alias for <see cref="CloseAll"/> that closes all open popups in top-to-bottom (LIFO) order,
    /// detaching hosted popup elements and clearing dismissal callbacks cleanly. Idempotent and safe to call repeatedly.
    /// </summary>
    public void Clear() => CloseAll();

    /// <summary>
    /// Closes all open popups that have <see cref="MacPopupEntry.LightDismiss"/> enabled,
    /// in top-to-bottom (LIFO) order.
    /// </summary>
    /// <returns><see langword="true"/> if at least one popup was closed; otherwise, <see langword="false"/>.</returns>
    public bool DismissAllLightDismiss()
    {
        if (_entries.Count == 0)
            return false;

        List<MacPopupEntry>? toClose = null;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (_entries[i].LightDismiss)
            {
                toClose ??= new List<MacPopupEntry>(_entries.Count);
                toClose.Add(_entries[i]);
            }
        }

        if (toClose == null || toClose.Count == 0)
            return false;

        bool dismissedAny = false;
        for (int i = 0; i < toClose.Count; i++)
        {
            if (Close(toClose[i]))
                dismissedAny = true;
        }

        return dismissedAny;
    }

    /// <summary>
    /// Dismisses any light-dismiss popups stacked strictly above the popup containing <paramref name="position"/>.
    /// </summary>
    /// <param name="position">The pointer position in window DIP coordinates.</param>
    /// <returns><see langword="true"/> if one or more higher popups were closed; otherwise, <see langword="false"/>.</returns>
    public bool TrimLightDismissPopupsAbove(MacPoint position)
    {
        if (_entries.Count == 0)
            return false;

        int hitIndex = FindTopmostContainingEntryIndex(position);
        if (hitIndex < 0)
            return false;

        return DismissLightDismissEntriesAbove(hitIndex);
    }

    /// <summary>
    /// Recomputes and arranges all open popups against the current <see cref="MacElement.Bounds"/>.
    /// </summary>
    public void RepositionAll()
    {
        if (Bounds.IsEmpty || _entries.Count == 0)
            return;

        LayoutAllEntries(Bounds);
        InvalidateVisual();
    }

    /// <summary>
    /// Handles a pointer press at <paramref name="position"/> for click-outside light-dismiss.
    /// </summary>
    /// <param name="position">The pointer press position in window DIP coordinates.</param>
    /// <returns><see langword="true"/> if one or more light-dismiss popups were closed; otherwise, <see langword="false"/>.</returns>
    public bool HandlePointerPressed(MacPoint position)
    {
        if (_entries.Count == 0)
            return false;

        int hitIndex = FindTopmostContainingEntryIndex(position);
        return DismissLightDismissEntriesAbove(hitIndex);
    }

    /// <summary>
    /// Dismisses light-dismiss popups above the clicked popup (or all eligible popups on outside clicks) and absorbs outside clicks for modal popups.
    /// </summary>
    /// <param name="e">The pointer press event arguments.</param>
    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e == null || !IsEffectivelyEnabled || _entries.Count == 0)
            return;

        int hitIndex = FindTopmostContainingEntryIndex(e.Position);
        if (hitIndex < 0)
        {
            if (DismissLightDismissEntriesAbove(-1))
            {
                e.Handled = true;
            }
            else if (HasModalEntryAbove(-1))
            {
                // Non-light-dismiss modal popups absorb clicks outside their bounds without letting them leak through.
                e.Handled = true;
            }
            return;
        }

        DismissLightDismissEntriesAbove(hitIndex);
    }

    /// <summary>
    /// Handles <see cref="MacKey.Escape"/> to dismiss the topmost eligible popup with <see cref="MacPopupEntry.CloseOnEscape"/> enabled.
    /// </summary>
    /// <param name="e">The key down event arguments.</param>
    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEffectivelyEnabled || _entries.Count == 0)
            return;

        if (e.Key == MacKey.Escape)
        {
            // Scan from top to bottom so passive non-Escape overlays (e.g. tooltips)
            // never block Escape dismissal of an open menu/dropdown beneath them,
            // stopping only at a modal barrier.
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                MacPopupEntry entry = _entries[i];
                if (entry.CloseOnEscape)
                {
                    Close(entry);
                    e.Handled = true;
                    return;
                }

                if (entry.IsModal && entry.Content.IsVisible)
                    break;
            }
        }
    }

    /// <inheritdoc />
    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || _entries.Count == 0 || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        // Z-order hit test: topmost popup first.
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            MacPopupEntry entry = _entries[i];
            MacElement content = entry.Content;
            if (!content.IsVisible)
                continue;

            if (!entry.IsHostedInOsPopup)
            {
                MacElement? hit = content.HitTest(localPoint);
                if (hit != null)
                    return hit;
            }

            // A modal popup traps outside clicks so controls behind it cannot be hit.
            if (entry.IsModal)
                return this;
        }

        // Scan from top to bottom to determine outside-click interception.
        // Passive non-hit-testable or hidden overlays (such as MacTooltip) do not block light-dismiss
        // of popups beneath them; interactive pinned popups (visible, hit-test-visible, non-light-dismiss,
        // non-modal) let outside clicks pass through; modal popups trap clicks.
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            MacPopupEntry entry = _entries[i];
            if ((entry.IsModal && entry.Content.IsVisible) || entry.LightDismiss)
                return this;

            if (IsInteractiveNonDismissBarrier(entry))
                return null;
        }

        return null;
    }

    /// <inheritdoc />
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        bool unboundedW = float.IsInfinity(availableSize.Width) || float.IsNaN(availableSize.Width);
        bool unboundedH = float.IsInfinity(availableSize.Height) || float.IsNaN(availableSize.Height);
        float availW = unboundedW
            ? float.PositiveInfinity
            : Math.Max(0f, availableSize.Width - ViewportMargin * 2f);
        float availH = unboundedH
            ? float.PositiveInfinity
            : Math.Max(0f, availableSize.Height - ViewportMargin * 2f);

        var popupAvailable = new MacSize(availW, availH);
        for (int i = 0; i < _entries.Count; i++)
        {
            MacPopupEntry entry = _entries[i];
            if (entry.IsHostedInOsPopup)
                continue;

            MacElement content = entry.Content;
            if (content.IsVisible)
            {
                content.Measure(popupAvailable);
            }
        }

        return new MacSize(
            unboundedW ? 0f : Math.Max(0f, availableSize.Width),
            unboundedH ? 0f : Math.Max(0f, availableSize.Height));
    }

    /// <inheritdoc />
    protected override void ArrangeOverride(MacRect bounds)
    {
        LayoutAllEntries(bounds);
    }

    private void LayoutAllEntries(MacRect bounds)
    {
        int count = _entries.Count;
        if (count == 0)
            return;

        if (count == 1)
        {
            MacPopupEntry single = _entries[0];
            if (single.IsOpen)
                LayoutEntry(single, bounds);
            return;
        }

        MacPopupEntry[] snapshot = _entries.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
        {
            MacPopupEntry entry = snapshot[i];
            if (entry.IsOpen && _entries.IndexOf(entry) >= 0)
            {
                LayoutEntry(entry, bounds);
            }
        }
    }

    /// <summary>
    /// Advances entrance opacity and scale animations for newly opened popups by <paramref name="deltaTime"/> seconds.
    /// </summary>
    /// <param name="deltaTime">Elapsed frame time in seconds; non-positive or non-finite values are ignored.</param>
    public override void OnAnimationTick(double deltaTime)
    {
        base.OnAnimationTick(deltaTime);

        if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0 || _entries.Count == 0)
            return;

        bool anyChanged = false;
        for (int i = 0; i < _entries.Count; i++)
        {
            MacPopupEntry entry = _entries[i];
            if (!entry.IsEntering)
                continue;

            entry.EnterElapsed += deltaTime;
            if (entry.EnterElapsed >= PopupEnterDurationSeconds)
            {
                entry.EnterElapsed = PopupEnterDurationSeconds;
                entry.IsEntering = false;
            }
            anyChanged = true;
        }

        if (anyChanged)
            InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (canvas == null)
            return;

        // Render bottom-to-top so topmost popups paint above older popups.
        for (int i = 0; i < _entries.Count; i++)
        {
            MacPopupEntry entry = _entries[i];
            MacElement content = entry.Content;
            if (!content.IsVisible)
                continue;

            // Entries hosted inside a visible OS top-level floating window render on their own OS surface
            // driven by their own invalidation and UpdateBounds lifecycle — never invalidate from owner render.
            if (entry.IsHostedInOsPopup)
                continue;

            if (!entry.IsEntering || MacConfig.ReduceMotion || !MacConfig.AnimationEnabled)
            {
                content.Render(canvas);
                continue;
            }

            float progress = MathHelper.Clamp(
                (float)(entry.EnterElapsed / PopupEnterDurationSeconds),
                0f,
                1f);
            float easeOut = (float)EasingCurves.Evaluate(progress, MacEasingType.EaseOutCubic);
            float opacity = Math.Max(0.02f, easeOut);
            float scale = 0.96f + 0.04f * easeOut;
            float offsetY = -4f * (1f - easeOut);
            MacRect transformBounds = !content.Bounds.IsEmpty ? content.Bounds : entry.ComputedBounds;

            MacPageTransitionEvaluator.ApplyLayerTransform(
                canvas,
                transformBounds,
                opacity,
                0f,
                offsetY,
                scale,
                scale,
                () => content.Render(canvas));
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        base.OnDetachedFromVisualTree();
        DetachAllOsPopupWindows();
    }

    /// <inheritdoc />
    protected override void OnChildRemoved(MacElement child)
    {
        if (_entries.Count == 0)
            return;

        List<MacPopupEntry>? removed = null;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_entries[i].Content, child))
            {
                MacPopupEntry entry = _entries[i];
                _entries.RemoveAt(i);
                removed ??= new List<MacPopupEntry>(1);
                removed.Add(entry);
            }
        }

        if (removed == null)
            return;

        var callbacks = new Action?[removed.Count];
        for (int i = 0; i < removed.Count; i++)
        {
            FinalizeClosedEntry(removed[i], out callbacks[i]);
        }

        TrimEntriesCapacityIfIdle();

        for (int i = 0; i < removed.Count; i++)
        {
            InvokeClosedCallbacks(removed[i], callbacks[i]);
        }
    }

    /// <inheritdoc />
    protected override void OnChildrenCleared()
    {
        if (_entries.Count == 0)
            return;

        MacPopupEntry[] snapshot = _entries.ToArray();
        _entries.Clear();

        var callbacks = new Action?[snapshot.Length];
        for (int i = snapshot.Length - 1; i >= 0; i--)
        {
            FinalizeClosedEntry(snapshot[i], out callbacks[i]);
        }

        TrimEntriesCapacityIfIdle();

        for (int i = snapshot.Length - 1; i >= 0; i--)
        {
            InvokeClosedCallbacks(snapshot[i], callbacks[i]);
        }
    }

    private void FinalizeClosedEntry(MacPopupEntry entry, out Action? onClosed)
    {
        entry.IsOpen = false;
        entry.IsEntering = false;
        entry.EnterElapsed = 0.0;
        entry.ComputedBounds = MacRect.Empty;
        entry.ParentOsEntry = null;
        entry.AppliedParentOrigin = MacPoint.Zero;

        onClosed = entry.OnClosed;
        entry.OnClosed = null;

        if (ReferenceEquals(_activeOsPopupDispatchEntry, entry))
            _activeOsPopupDispatchEntry = null;

        for (int i = 0; i < _entries.Count; i++)
        {
            if (ReferenceEquals(_entries[i].ParentOsEntry, entry))
            {
                _entries[i].ParentOsEntry = null;
                _entries[i].AppliedParentOrigin = MacPoint.Zero;
            }
        }

        DetachOsPopupWindow(entry);
    }

    private void InvokeClosedCallbacks(MacPopupEntry entry, Action? onClosed)
    {
        try
        {
            onClosed?.Invoke();
        }
        finally
        {
            PopupClosed?.Invoke(entry);
        }
    }

    private void DetachAllOsPopupWindows()
    {
        _activeOsPopupDispatchEntry = null;
        if (_entries.Count == 0)
            return;

        if (_entries.Count == 1)
        {
            DetachOsPopupWindow(_entries[0]);
            return;
        }

        MacPopupEntry[] snapshot = _entries.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
        {
            DetachOsPopupWindow(snapshot[i]);
        }
    }

    private bool HasEntryForContent(MacElement content)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (ReferenceEquals(_entries[i].Content, content))
                return true;
        }

        return false;
    }

    private void DetachEntriesForContentSilently(MacElement content)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_entries[i].Content, content))
            {
                MacPopupEntry stale = _entries[i];
                _entries.RemoveAt(i);
                FinalizeClosedEntry(stale, out _);
            }
        }

        TrimEntriesCapacityIfIdle();
    }

    private void TrimEntriesCapacityIfIdle()
    {
        if (_entries.Count == 0 && _entries.Capacity > 64)
            _entries.TrimExcess();
    }

    private void LayoutEntry(MacPopupEntry entry, MacRect viewport)
    {
        if (!entry.IsOpen)
            return;

        MacElement content = entry.Content;
        if (!content.IsVisible)
        {
            DetachOsPopupWindow(entry);
            entry.ComputedBounds = MacRect.Empty;
            entry.PopupOriginInOwner = MacPoint.Zero;
            return;
        }

        // Drop stale references to closed parent OS popups, and keep nested sub-popups anchored cleanly
        // if their live parent OS popup moved during repositioning.
        if (entry.ParentOsEntry != null)
        {
            if (!entry.ParentOsEntry.IsOpen)
            {
                entry.ParentOsEntry = null;
                entry.AppliedParentOrigin = MacPoint.Zero;
            }
            else if (entry.ParentOsEntry.IsHostedInOsPopup)
            {
                MacPoint currentParentOrigin = entry.ParentOsEntry.PopupOriginInOwner;
                if (currentParentOrigin != entry.AppliedParentOrigin)
                {
                    float dx = currentParentOrigin.X - entry.AppliedParentOrigin.X;
                    float dy = currentParentOrigin.Y - entry.AppliedParentOrigin.Y;
                    entry.Anchor = entry.Anchor.Offset(dx, dy);
                    entry.AppliedParentOrigin = currentParentOrigin;
                }
            }
        }

        float margin = (float.IsNaN(entry.ViewportMargin) || float.IsInfinity(entry.ViewportMargin))
            ? 0f
            : Math.Max(0f, entry.ViewportMargin);
        float safeOffset = (float.IsNaN(entry.Offset) || float.IsInfinity(entry.Offset))
            ? 0f
            : entry.Offset;
        bool canUseOsHost = _osPopupHost != null && _osPopupHost.SupportsOsTopLevelPopups;

        if (canUseOsHost)
        {
            MacRect screenViewport = ComputeOsPopupViewportInOwnerCoords();
            MacSize osMeasureAvailable;
            if (!screenViewport.IsEmpty)
            {
                float availW = screenViewport.Width - margin * 2f;
                float availH = screenViewport.Height - margin * 2f;
                osMeasureAvailable = new MacSize(
                    availW > 0f ? availW : screenViewport.Width,
                    availH > 0f ? availH : screenViewport.Height);
            }
            else
            {
                osMeasureAvailable = new MacSize(float.PositiveInfinity, float.PositiveInfinity);
            }

            MacSize naturalDesired = content.Measure(osMeasureAvailable);
            MacRect osBounds = PopupPositioner.CalculateBounds(
                entry.Anchor,
                naturalDesired,
                screenViewport,
                entry.Placement,
                safeOffset,
                margin,
                out MacPopupPlacement osResolved);

            bool overflowsOwner =
                !viewport.IsEmpty &&
                (osBounds.Left < viewport.Left ||
                 osBounds.Top < viewport.Top ||
                 osBounds.Right > viewport.Right ||
                 osBounds.Bottom > viewport.Bottom);

            if (entry.UseNativeTopLevelWindow || (!entry.IsModal && overflowsOwner))
            {
                if (TryHostInOsPopup(entry, osBounds, osResolved))
                    return;
            }
            else if (entry.OsPopupWindow != null)
            {
                DetachOsPopupWindow(entry);
            }
        }

        float maxW = Math.Max(0f, viewport.Width - margin * 2f);
        float maxH = Math.Max(0f, viewport.Height - margin * 2f);

        MacSize desired = content.Measure(new MacSize(maxW > 0f ? maxW : viewport.Width, maxH > 0f ? maxH : viewport.Height));
        MacRect computed = PopupPositioner.CalculateBounds(
            entry.Anchor,
            desired,
            viewport,
            entry.Placement,
            safeOffset,
            margin,
            out MacPopupPlacement resolved);

        entry.ComputedBounds = computed;
        entry.PopupOriginInOwner = MacPoint.Zero;
        entry.ResolvedPlacement = resolved;
        content.Arrange(computed);
    }

    private IPlatformWindow? ResolveOwnerWindow()
    {
        IPlatformWindow? attached = MacWindowRoot.FindFor(this)?.AttachedWindow;
        if (attached != null)
            return attached;

        return _osPopupHost as IPlatformWindow;
    }

    private MacRect ComputeOsPopupViewportInOwnerCoords()
    {
        IPlatformWindow? ownerWindow = ResolveOwnerWindow();
        if (ownerWindow == null)
            return MacRect.Empty;

        MacScreenInfo screen = MacScreen.FromWindow(ownerWindow);
        MacRect workAreaPx = !screen.WorkingArea.IsEmpty ? screen.WorkingArea : screen.Bounds;
        if (workAreaPx.IsEmpty)
            return MacRect.Empty;

        float scale = ownerWindow.DpiScale;
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f)
            scale = screen.DpiScale;
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f)
            scale = 1f;

        float workLeftDip = workAreaPx.Left / scale;
        float workTopDip = workAreaPx.Top / scale;
        float workWidthDip = workAreaPx.Width / scale;
        float workHeightDip = workAreaPx.Height / scale;

        MacPoint ownerOriginDip = ownerWindow is IAdvancedWindowCapability advWin
            ? advWin.Position
            : MacPoint.Zero;
        if (float.IsNaN(ownerOriginDip.X) || float.IsInfinity(ownerOriginDip.X) ||
            float.IsNaN(ownerOriginDip.Y) || float.IsInfinity(ownerOriginDip.Y))
        {
            ownerOriginDip = MacPoint.Zero;
        }

        return new MacRect(
            workLeftDip - ownerOriginDip.X,
            workTopDip - ownerOriginDip.Y,
            workWidthDip,
            workHeightDip);
    }

    private MacPopupEntry? FindHostingOsPopupEntry(MacElement? element)
    {
        if (element == null || _entries.Count == 0)
            return null;

        MacElement? current = element;
        while (current != null)
        {
            if (ReferenceEquals(current, this))
                return null;

            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                MacPopupEntry entry = _entries[i];
                if (ReferenceEquals(entry.Content, current))
                    return entry.IsHostedInOsPopup ? entry : null;
            }

            current = current.Parent;
        }

        return null;
    }

    private MacPopupEntry? ResolveParentOsPopupEntry(MacElement content, MacRect rawAnchor)
    {
        if (_entries.Count == 0)
            return null;

        // 1. Direct parent submenu match (handles pointer hover, click, keyboard Right Arrow, and programmatic submenus).
        if (content is MacContextMenu)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                MacPopupEntry existing = _entries[i];
                if (existing.IsOpen &&
                    existing.IsHostedInOsPopup &&
                    existing.Content is MacContextMenu parentMenu &&
                    ReferenceEquals(parentMenu.OpenSubmenu, content))
                {
                    return existing;
                }
            }
        }

        // 2. Active pointer/scroll dispatch currently executing inside an OS top-level popup surface.
        if (_activeOsPopupDispatchEntry != null &&
            _activeOsPopupDispatchEntry.IsOpen &&
            _activeOsPopupDispatchEntry.IsHostedInOsPopup)
        {
            return _activeOsPopupDispatchEntry;
        }

        // 3. Keyboard-triggered nested popup opened by a focused element inside an OS top-level popup.
        MacElement? focused = MacWindowRoot.FindFor(this)?.FocusManager.FocusedElement;
        if (focused != null)
        {
            MacPopupEntry? focusedEntry = FindHostingOsPopupEntry(focused);
            if (focusedEntry != null &&
                focusedEntry.IsOpen &&
                focusedEntry.IsHostedInOsPopup &&
                !rawAnchor.IsEmpty &&
                !focusedEntry.Content.Bounds.IsEmpty &&
                focusedEntry.Content.Bounds.Inflate(16f, 16f).IntersectsWith(rawAnchor))
            {
                return focusedEntry;
            }
        }

        return null;
    }

    private bool TryHostInOsPopup(MacPopupEntry entry, MacRect ownerRelativeBounds, MacPopupPlacement resolvedPlacement)
    {
        IOsPopupHostCapability? host = _osPopupHost;
        if (host == null || !host.SupportsOsTopLevelPopups || ownerRelativeBounds.IsEmpty)
            return false;

        IOsPopupWindow? osPopup = entry.OsPopupWindow;
        if (osPopup == null)
        {
            try
            {
                osPopup = host.CreateOsPopup(ownerRelativeBounds);
            }
            catch
            {
                osPopup = null;
            }

            if (osPopup == null)
                return false;

            var popupPointerRouter = new PointerRouter();

            Action<IMacCanvas, MacSize, float> onRender = (canvas, size, _) =>
            {
                if (!entry.IsOpen || !ReferenceEquals(entry.OsPopupWindow, osPopup) || !entry.Content.IsVisible || size.IsEmpty)
                    return;

                MacElement content = entry.Content;
                bool sizeChanged = !ApproximatelySize(entry.LastOsRenderSize, size);
                if (content.IsMeasureDirty || content.IsArrangeDirty || sizeChanged)
                {
                    content.Measure(size);
                    content.Arrange(new MacRect(0f, 0f, size.Width, size.Height));
                    entry.LastOsRenderSize = size;
                }

                canvas.Clear(MacColor.Transparent);
                content.Render(canvas);
            };

            Action<MacPointerEventArgs> onMove = e =>
            {
                if (!entry.IsOpen || !ReferenceEquals(entry.OsPopupWindow, osPopup)) return;
                MacPopupEntry? previousDispatch = _activeOsPopupDispatchEntry;
                _activeOsPopupDispatchEntry = entry;
                try
                {
                    popupPointerRouter.RouteMove(entry.Content, e);
                }
                finally
                {
                    _activeOsPopupDispatchEntry = previousDispatch;
                }

                if (entry.IsOpen && ReferenceEquals(entry.OsPopupWindow, osPopup))
                    osPopup.Invalidate();
            };

            Action<MacPointerEventArgs> onPress = e =>
            {
                if (!entry.IsOpen || !ReferenceEquals(entry.OsPopupWindow, osPopup)) return;
                FocusManager? ownerFocus = MacWindowRoot.FindFor(this)?.FocusManager;
                MacPopupEntry? previousDispatch = _activeOsPopupDispatchEntry;
                _activeOsPopupDispatchEntry = entry;
                try
                {
                    popupPointerRouter.RoutePress(entry.Content, e, ownerFocus);
                }
                finally
                {
                    _activeOsPopupDispatchEntry = previousDispatch;
                }

                if (entry.IsOpen && ReferenceEquals(entry.OsPopupWindow, osPopup))
                    osPopup.Invalidate();
            };

            Action<MacPointerEventArgs> onRelease = e =>
            {
                if (!entry.IsOpen || !ReferenceEquals(entry.OsPopupWindow, osPopup)) return;
                MacPopupEntry? previousDispatch = _activeOsPopupDispatchEntry;
                _activeOsPopupDispatchEntry = entry;
                try
                {
                    popupPointerRouter.RouteRelease(entry.Content, e);
                }
                finally
                {
                    _activeOsPopupDispatchEntry = previousDispatch;
                }

                if (entry.IsOpen && ReferenceEquals(entry.OsPopupWindow, osPopup))
                    osPopup.Invalidate();
            };

            Action<MacScrollEventArgs> onScroll = e =>
            {
                if (!entry.IsOpen || !ReferenceEquals(entry.OsPopupWindow, osPopup)) return;
                MacPopupEntry? previousDispatch = _activeOsPopupDispatchEntry;
                _activeOsPopupDispatchEntry = entry;
                try
                {
                    popupPointerRouter.RouteScroll(entry.Content, e);
                }
                finally
                {
                    _activeOsPopupDispatchEntry = previousDispatch;
                }

                if (entry.IsOpen && ReferenceEquals(entry.OsPopupWindow, osPopup))
                    osPopup.Invalidate();
            };

            Action onExit = () =>
            {
                if (!entry.IsOpen || !ReferenceEquals(entry.OsPopupWindow, osPopup)) return;
                popupPointerRouter.RouteExit(entry.Content);
                if (entry.IsOpen && ReferenceEquals(entry.OsPopupWindow, osPopup))
                    osPopup.Invalidate();
            };

            Action onDismiss = () =>
            {
                if (entry.IsOpen && ReferenceEquals(entry.OsPopupWindow, osPopup) && entry.LightDismiss)
                    Close(entry);
            };

            osPopup.RenderFrame += onRender;
            osPopup.PointerMoved += onMove;
            osPopup.PointerPressed += onPress;
            osPopup.PointerReleased += onRelease;
            osPopup.ScrollWheel += onScroll;
            osPopup.PointerExited += onExit;
            osPopup.DismissRequested += onDismiss;

            entry.OsPopupWindow = osPopup;
            entry.DetachOsPopup = () =>
            {
                osPopup.RenderFrame -= onRender;
                osPopup.PointerMoved -= onMove;
                osPopup.PointerPressed -= onPress;
                osPopup.PointerReleased -= onRelease;
                osPopup.ScrollWheel -= onScroll;
                osPopup.PointerExited -= onExit;
                osPopup.DismissRequested -= onDismiss;
                popupPointerRouter.CancelCapture();
            };
        }

        if (!entry.IsOpen || !ReferenceEquals(entry.OsPopupWindow, osPopup))
            return true;

        entry.ComputedBounds = ownerRelativeBounds;
        entry.PopupOriginInOwner = new MacPoint(ownerRelativeBounds.X, ownerRelativeBounds.Y);
        entry.ResolvedPlacement = resolvedPlacement;

        MacSize targetSize = ownerRelativeBounds.Size;
        bool targetSizeChanged = !ApproximatelySize(entry.LastOsRenderSize, targetSize);
        if (entry.Content.IsMeasureDirty || entry.Content.IsArrangeDirty || targetSizeChanged)
        {
            if (entry.Content.IsMeasureDirty ||
                targetSize.Width < entry.Content.DesiredSize.Width - 0.01f ||
                targetSize.Height < entry.Content.DesiredSize.Height - 0.01f)
            {
                entry.Content.Measure(targetSize);
            }

            if (!entry.IsOpen || !ReferenceEquals(entry.OsPopupWindow, osPopup))
                return true;

            entry.Content.Arrange(new MacRect(0f, 0f, targetSize.Width, targetSize.Height));
            entry.LastOsRenderSize = targetSize;
        }

        if (!entry.IsOpen || !ReferenceEquals(entry.OsPopupWindow, osPopup))
            return true;

        try
        {
            osPopup.UpdateBounds(ownerRelativeBounds);
            if (!entry.IsOpen || !ReferenceEquals(entry.OsPopupWindow, osPopup))
                return true;

            if (!osPopup.IsVisible)
                osPopup.Show();

            if (entry.IsOpen && ReferenceEquals(entry.OsPopupWindow, osPopup))
                osPopup.Invalidate();
        }
        catch
        {
            DetachOsPopupWindow(entry);
            return false;
        }

        return true;
    }

    private static void DetachOsPopupWindow(MacPopupEntry entry)
    {
        Action? detach = entry.DetachOsPopup;
        IOsPopupWindow? osPopup = entry.OsPopupWindow;
        entry.DetachOsPopup = null;
        entry.OsPopupWindow = null;
        entry.PopupOriginInOwner = MacPoint.Zero;
        entry.LastOsRenderSize = MacSize.Zero;

        detach?.Invoke();
        if (osPopup != null)
        {
            try
            {
                osPopup.Hide();
            }
            catch
            {
                // Best-effort hide during teardown
            }

            try
            {
                osPopup.Dispose();
            }
            catch
            {
                // Best-effort dispose during teardown
            }
        }
    }

    private int FindTopmostContainingEntryIndex(MacPoint point)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            MacPopupEntry entry = _entries[i];
            if (!entry.Content.IsVisible || !entry.Content.IsHitTestVisible)
                continue;

            if (entry.IsHostedInOsPopup)
                continue;

            if (entry.Content.HitTest(point) != null ||
                (!entry.Content.Bounds.IsEmpty && entry.Content.Bounds.Contains(point)) ||
                (!entry.ComputedBounds.IsEmpty && entry.ComputedBounds.Contains(point)))
            {
                return i;
            }
        }

        return -1;
    }

    private bool HasModalEntryAbove(int floorIndex)
    {
        for (int i = _entries.Count - 1; i > floorIndex; i--)
        {
            MacPopupEntry entry = _entries[i];
            if (entry.IsModal && entry.Content.IsVisible)
                return true;
        }

        return false;
    }

    private static bool IsInteractiveNonDismissBarrier(MacPopupEntry entry) =>
        entry.Content.IsVisible && entry.Content.IsHitTestVisible;

    private bool DismissLightDismissEntriesAbove(int floorIndex)
    {
        if (_entries.Count - 1 <= floorIndex)
            return false;

        // Snapshot light-dismiss targets from top down before closing so re-entrant
        // OnClosed/PopupClosed callbacks opening new entries cannot loop infinitely,
        // while passive non-hit-testable overlays (e.g. tooltips) do not block dismissal
        // of light-dismiss popups underneath them.
        List<MacPopupEntry>? toClose = null;
        for (int i = _entries.Count - 1; i > floorIndex; i--)
        {
            MacPopupEntry entry = _entries[i];
            if (entry.LightDismiss)
            {
                toClose ??= new List<MacPopupEntry>();
                toClose.Add(entry);
                if (entry.IsModal && entry.Content.IsVisible)
                    break;
                continue;
            }

            if ((entry.IsModal && entry.Content.IsVisible) || IsInteractiveNonDismissBarrier(entry))
                break;
        }

        if (toClose == null || toClose.Count == 0)
            return false;

        bool dismissedAny = false;
        for (int i = 0; i < toClose.Count; i++)
        {
            if (Close(toClose[i]))
                dismissedAny = true;
        }

        return dismissedAny;
    }
}
