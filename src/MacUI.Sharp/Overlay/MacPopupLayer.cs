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
    public MacPopupPlacement Placement { get; set; } = MacPopupPlacement.BottomStart;
    public float Offset { get; set; } = 6f;
    public float? ViewportMargin { get; set; }
    public bool LightDismiss { get; set; } = true;
    public bool CloseOnEscape { get; set; } = true;
    public bool IsModal { get; set; }
    public bool UseNativeTopLevelWindow { get; set; }
    public Action? OnClosed { get; set; }
}

/// <summary>
/// Represents an active floating popup hosted within a <see cref="MacPopupLayer"/>.
/// </summary>
public sealed class MacPopupEntry
{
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

    internal bool IsEntering { get; set; }
    internal double EnterElapsed { get; set; }
    internal IOsPopupWindow? OsPopupWindow { get; set; }
    internal Action? DetachOsPopup { get; set; }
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
    /// Default viewport edge margin in DIP applied to newly opened popups.
    /// </summary>
    public float ViewportMargin { get; set; } = 8f;

    /// <summary>
    /// Attaches or detaches an optional <see cref="IOsPopupHostCapability"/> used to host popups
    /// in borderless OS top-level floating windows when requested or overflowing the owner window.
    /// </summary>
    public void AttachOsPopupHost(IOsPopupHostCapability? host)
    {
        if (ReferenceEquals(_osPopupHost, host))
            return;

        for (int i = 0; i < _entries.Count; i++)
        {
            DetachOsPopupWindow(_entries[i]);
        }

        _osPopupHost = host;

        if (_entries.Count > 0 && !Bounds.IsEmpty)
        {
            RepositionAll();
        }
    }

    /// <inheritdoc />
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

    /// <inheritdoc />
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
    public MacPopupEntry Open(MacElement content, MacRect anchor, MacPopupOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        float effectiveViewportMargin = options.ViewportMargin.HasValue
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
        bool useNativeTopLevelWindow)
    {
        if (content == null)
            throw new ArgumentNullException(nameof(content));

        // Avoid duplicate hosting of the same element.
        Close(content);

        bool shouldAnimate = !MacConfig.ReduceMotion && MacConfig.AnimationEnabled;
        var entry = new MacPopupEntry(
            content,
            anchor,
            placement,
            offset,
            lightDismiss,
            closeOnEscape,
            onClosed,
            isModal,
            useNativeTopLevelWindow)
        {
            ViewportMargin = viewportMargin,
            IsOpen = true,
            IsEntering = shouldAnimate,
            EnterElapsed = shouldAnimate ? 0.0 : PopupEnterDurationSeconds
        };

        _entries.Add(entry);
        AddChild(content);

        if (!Bounds.IsEmpty)
        {
            LayoutEntry(entry, Bounds);
        }

        InvalidateMeasure();
        InvalidateVisual();
        PopupOpened?.Invoke(entry);
        return entry;
    }

    /// <summary>
    /// Alias for <see cref="Open(MacElement, MacRect, MacPopupOptions)"/> with optional <paramref name="options"/>.
    /// </summary>
    public MacPopupEntry ShowPopup(MacElement content, MacRect anchor, MacPopupOptions? options = null) =>
        options != null ? Open(content, anchor, options) : Open(content, anchor);

    /// <summary>
    /// Closes the specified <paramref name="entry"/> and invokes its <see cref="MacPopupEntry.OnClosed"/> callback.
    /// </summary>
    public bool Close(MacPopupEntry entry)
    {
        if (entry == null)
            return false;

        int index = _entries.IndexOf(entry);
        if (index < 0)
            return false;

        _entries.RemoveAt(index);
        DetachOsPopupWindow(entry);
        entry.IsOpen = false;
        entry.IsEntering = false;
        RemoveChild(entry.Content);

        InvalidateMeasure();
        InvalidateVisual();

        entry.OnClosed?.Invoke();
        PopupClosed?.Invoke(entry);
        return true;
    }

    /// <summary>
    /// Closes the popup hosting <paramref name="content"/>, if open.
    /// </summary>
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
    /// Closes all open popups that have <see cref="MacPopupEntry.LightDismiss"/> enabled,
    /// in top-to-bottom (LIFO) order. Returns <see langword="true"/> if at least one popup was closed.
    /// </summary>
    public bool DismissAllLightDismiss()
    {
        if (_entries.Count == 0)
            return false;

        var toClose = new List<MacPopupEntry>(_entries.Count);
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (_entries[i].LightDismiss)
                toClose.Add(_entries[i]);
        }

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
    /// Returns <see langword="true"/> if one or more higher popups were closed.
    /// </summary>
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

        for (int i = 0; i < _entries.Count; i++)
        {
            LayoutEntry(_entries[i], Bounds);
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Handles a pointer press at <paramref name="position"/> for click-outside light-dismiss.
    /// Returns <see langword="true"/> if one or more light-dismiss popups were closed.
    /// </summary>
    public bool HandlePointerPressed(MacPoint position)
    {
        if (_entries.Count == 0)
            return false;

        int hitIndex = FindTopmostContainingEntryIndex(position);
        return DismissLightDismissEntriesAbove(hitIndex);
    }

    /// <inheritdoc />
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

    /// <inheritdoc />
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
    public override MacElement? HitTest(MacPoint point)
    {
        if (!IsVisible || !IsHitTestVisible || _entries.Count == 0 || Bounds.IsEmpty || !Bounds.Contains(point))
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
                MacElement? hit = content.HitTest(point);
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
        float availW = float.IsInfinity(availableSize.Width)
            ? float.PositiveInfinity
            : Math.Max(0f, availableSize.Width - ViewportMargin * 2f);
        float availH = float.IsInfinity(availableSize.Height)
            ? float.PositiveInfinity
            : Math.Max(0f, availableSize.Height - ViewportMargin * 2f);

        var popupAvailable = new MacSize(availW, availH);
        for (int i = 0; i < _entries.Count; i++)
        {
            MacElement content = _entries[i].Content;
            if (content.IsVisible)
            {
                content.Measure(popupAvailable);
            }
        }

        return new MacSize(
            float.IsInfinity(availableSize.Width) ? 0f : availableSize.Width,
            float.IsInfinity(availableSize.Height) ? 0f : availableSize.Height);
    }

    /// <inheritdoc />
    protected override void ArrangeOverride(MacRect bounds)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            LayoutEntry(_entries[i], bounds);
        }
    }

    /// <inheritdoc />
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
    protected override void OnChildRemoved(MacElement child)
    {
        List<MacPopupEntry>? removed = null;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_entries[i].Content, child))
            {
                MacPopupEntry entry = _entries[i];
                _entries.RemoveAt(i);
                DetachOsPopupWindow(entry);
                entry.IsOpen = false;
                entry.IsEntering = false;
                removed ??= new List<MacPopupEntry>(1);
                removed.Add(entry);
            }
        }

        if (removed != null)
        {
            for (int i = 0; i < removed.Count; i++)
            {
                removed[i].OnClosed?.Invoke();
                PopupClosed?.Invoke(removed[i]);
            }
        }
    }

    /// <inheritdoc />
    protected override void OnChildrenCleared()
    {
        if (_entries.Count == 0)
            return;

        MacPopupEntry[] snapshot = _entries.ToArray();
        _entries.Clear();

        for (int i = snapshot.Length - 1; i >= 0; i--)
        {
            DetachOsPopupWindow(snapshot[i]);
            snapshot[i].IsOpen = false;
            snapshot[i].IsEntering = false;
            snapshot[i].OnClosed?.Invoke();
            PopupClosed?.Invoke(snapshot[i]);
        }
    }

    private void LayoutEntry(MacPopupEntry entry, MacRect viewport)
    {
        MacElement content = entry.Content;
        if (!content.IsVisible)
        {
            DetachOsPopupWindow(entry);
            entry.ComputedBounds = MacRect.Empty;
            return;
        }

        float margin = Math.Max(0f, entry.ViewportMargin);
        bool canUseOsHost = _osPopupHost != null && _osPopupHost.SupportsOsTopLevelPopups;

        if (canUseOsHost)
        {
            MacSize naturalDesired = content.Measure(new MacSize(float.PositiveInfinity, float.PositiveInfinity));
            MacRect unclamped = PopupPositioner.CalculateBounds(
                entry.Anchor,
                naturalDesired,
                MacRect.Empty,
                entry.Placement,
                entry.Offset,
                margin,
                out MacPopupPlacement naturalResolved);

            bool overflowsOwner =
                !viewport.IsEmpty &&
                (unclamped.Left < viewport.Left ||
                 unclamped.Top < viewport.Top ||
                 unclamped.Right > viewport.Right ||
                 unclamped.Bottom > viewport.Bottom);

            if (entry.UseNativeTopLevelWindow || (!entry.IsModal && overflowsOwner))
            {
                if (TryHostInOsPopup(entry, unclamped, naturalResolved))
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
            entry.Offset,
            margin,
            out MacPopupPlacement resolved);

        entry.ComputedBounds = computed;
        entry.ResolvedPlacement = resolved;
        content.Arrange(computed);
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
                if (!entry.IsOpen || !entry.Content.IsVisible || size.IsEmpty)
                    return;

                entry.Content.Measure(size);
                entry.Content.Arrange(new MacRect(0f, 0f, size.Width, size.Height));
                canvas.Clear(MacColor.Transparent);
                entry.Content.Render(canvas);
            };

            Action<MacPointerEventArgs> onMove = e =>
            {
                if (!entry.IsOpen) return;
                popupPointerRouter.RouteMove(entry.Content, e);
                osPopup.Invalidate();
            };

            Action<MacPointerEventArgs> onPress = e =>
            {
                if (!entry.IsOpen) return;
                FocusManager? ownerFocus = MacWindowRoot.FindFor(this)?.FocusManager;
                popupPointerRouter.RoutePress(entry.Content, e, ownerFocus);
                osPopup.Invalidate();
            };

            Action<MacPointerEventArgs> onRelease = e =>
            {
                if (!entry.IsOpen) return;
                popupPointerRouter.RouteRelease(entry.Content, e);
                osPopup.Invalidate();
            };

            Action<MacScrollEventArgs> onScroll = e =>
            {
                if (!entry.IsOpen) return;
                popupPointerRouter.RouteScroll(entry.Content, e);
                osPopup.Invalidate();
            };

            Action onExit = () =>
            {
                if (!entry.IsOpen) return;
                popupPointerRouter.RouteExit(entry.Content);
                osPopup.Invalidate();
            };

            Action onDismiss = () =>
            {
                if (entry.IsOpen && entry.LightDismiss)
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

        entry.ComputedBounds = ownerRelativeBounds;
        entry.ResolvedPlacement = resolvedPlacement;
        entry.Content.Arrange(new MacRect(0f, 0f, ownerRelativeBounds.Width, ownerRelativeBounds.Height));

        osPopup.UpdateBounds(ownerRelativeBounds);
        if (!osPopup.IsVisible)
            osPopup.Show();
        osPopup.Invalidate();
        return true;
    }

    private static void DetachOsPopupWindow(MacPopupEntry entry)
    {
        Action? detach = entry.DetachOsPopup;
        IOsPopupWindow? osPopup = entry.OsPopupWindow;
        entry.DetachOsPopup = null;
        entry.OsPopupWindow = null;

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
