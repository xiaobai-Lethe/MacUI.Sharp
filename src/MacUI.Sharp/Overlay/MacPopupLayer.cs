using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Overlay;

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
        Action? onClosed = null)
    {
        Content = content ?? throw new ArgumentNullException(nameof(content));
        Anchor = anchor;
        Placement = placement;
        ResolvedPlacement = placement;
        Offset = offset;
        LightDismiss = lightDismiss;
        CloseOnEscape = closeOnEscape;
        OnClosed = onClosed;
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

    internal bool IsEntering { get; set; }
    internal double EnterElapsed { get; set; }
}

/// <summary>
/// Full-viewport overlay container managing z-ordered floating popups (menus, dropdowns, popovers, tooltips)
/// with automatic positioning, light-dismiss on outside clicks, Escape dismissal, and front-to-back hit testing.
/// </summary>
public sealed class MacPopupLayer : MacElement
{
    private const double PopupEnterDurationSeconds = 0.16;

    private readonly List<MacPopupEntry> _entries = new();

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
    /// Default viewport edge margin in DIP applied to newly opened popups.
    /// </summary>
    public float ViewportMargin { get; set; } = 8f;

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
        Action? onClosed = null)
    {
        if (content == null)
            throw new ArgumentNullException(nameof(content));

        // Avoid duplicate hosting of the same element.
        Close(content);

        bool shouldAnimate = !MacConfig.ReduceMotion && MacConfig.AnimationEnabled;
        var entry = new MacPopupEntry(content, anchor, placement, offset, lightDismiss, closeOnEscape, onClosed)
        {
            ViewportMargin = ViewportMargin,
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
        while (_entries.Count > 0)
        {
            Close(_entries[_entries.Count - 1]);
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
            MacPopupEntry top = _entries[_entries.Count - 1];
            if (top.CloseOnEscape)
            {
                Close(top);
                e.Handled = true;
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
            MacElement content = _entries[i].Content;
            if (!content.IsVisible)
                continue;

            MacElement? hit = content.HitTest(point);
            if (hit != null)
                return hit;
        }

        // If any open popup supports light-dismiss, capture clicks outside popups so OnPointerPressed can dismiss.
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (_entries[i].LightDismiss)
                return this;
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
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_entries[i].Content, child))
            {
                MacPopupEntry removed = _entries[i];
                _entries.RemoveAt(i);
                removed.IsOpen = false;
                removed.IsEntering = false;
                removed.OnClosed?.Invoke();
                PopupClosed?.Invoke(removed);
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
            entry.ComputedBounds = MacRect.Empty;
            return;
        }

        float margin = Math.Max(0f, entry.ViewportMargin);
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

    private int FindTopmostContainingEntryIndex(MacPoint point)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            MacPopupEntry entry = _entries[i];
            if (!entry.Content.IsVisible || !entry.Content.IsHitTestVisible)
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

    private bool DismissLightDismissEntriesAbove(int floorIndex)
    {
        bool dismissedAny = false;
        while (_entries.Count - 1 > floorIndex)
        {
            MacPopupEntry top = _entries[_entries.Count - 1];
            if (!top.LightDismiss)
                break;

            Close(top);
            dismissedAny = true;
        }

        return dismissedAny;
    }
}
