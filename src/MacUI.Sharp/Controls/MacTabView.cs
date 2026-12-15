using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Tab page definition hosted inside a <see cref="MacTabView"/>.
/// </summary>
public sealed record MacTabItem(string Id, string Title, MacElement Content);

/// <summary>
/// Authentic Apple macOS segmented tab view pairing an embedded <see cref="MacSegmentedControl"/>
/// header with an active content presenter.
/// </summary>
public class MacTabView : MacElement
{
    private const double DefaultTransitionDurationSeconds = 0.24;
    private const double MinTransitionDurationSeconds = 0.06;
    private const double MaxTransitionDurationSeconds = 1.5;

    private readonly List<MacTabItem> _tabs = new();
    private readonly MacSegmentedControl _segmentedHeader;
    private int _selectedIndex = -1;
    private float _headerSpacing = 14f;
    private bool _centerHeader = true;

    private MacPageTransitionKind _contentTransition = MacPageTransitionKind.SlideHorizontal;
    private double _transitionDurationSeconds = DefaultTransitionDurationSeconds;
    private bool _hasRenderedOnce;
    private bool _isContentTransitioning;
    private bool _cacheTransitionSnapshots = true;
    private int _outgoingTabIndex = -1;
    private double _transitionElapsed;
    private double _activeTransitionDuration = DefaultTransitionDurationSeconds;
    private MacPageTransitionKind _activeTransitionKind = MacPageTransitionKind.SlideHorizontal;
    private MacTransitionDirection _activeTransitionDirection = MacTransitionDirection.Forward;
    private bool _renderingOutgoingTab;
    private IMacCanvasSnapshot? _outgoingTabSnapshot;
    private IMacCanvasSnapshot? _incomingTabSnapshot;
    private MacRect _cachedTabSnapshotBounds = MacRect.Empty;

    public event Action<MacTabItem>? SelectedTabChanged;

    public MacTabView()
    {
        IsFocusable = true;
        _segmentedHeader = new MacSegmentedControl();
        _segmentedHeader.SelectedIndexChanged += OnHeaderSelectionChanged;
        AddChild(_segmentedHeader);
    }

    public IReadOnlyList<MacTabItem> Tabs => _tabs;

    public MacSegmentedControl Header => _segmentedHeader;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set => SelectTab(value);
    }

    public MacTabItem? SelectedTab =>
        _selectedIndex >= 0 && _selectedIndex < _tabs.Count ? _tabs[_selectedIndex] : null;

    public float HeaderSpacing
    {
        get => _headerSpacing;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_headerSpacing, clamped)) return;
            _headerSpacing = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool CenterHeader
    {
        get => _centerHeader;
        set
        {
            if (_centerHeader == value) return;
            _centerHeader = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets the animated transition played when switching between tab pages
    /// (default <see cref="MacPageTransitionKind.SlideHorizontal"/>).
    /// </summary>
    public MacPageTransitionKind ContentTransition
    {
        get => _contentTransition;
        set => _contentTransition = value;
    }

    /// <summary>
    /// Gets or sets the tab content transition duration in seconds (clamped to <c>[0.06 .. 1.5]</c>, default <c>0.24</c>).
    /// </summary>
    public double TransitionDurationSeconds
    {
        get => _transitionDurationSeconds;
        set => _transitionDurationSeconds = ClampDuration(value);
    }

    /// <summary>
    /// Gets or sets whether tab contents are captured once into HiDPI offscreen GPU/raster textures
    /// during animated tab switches for smooth 60-240 fps compositing (default <see langword="true"/>).
    /// </summary>
    public bool CacheTransitionSnapshots
    {
        get => _cacheTransitionSnapshots;
        set
        {
            if (_cacheTransitionSnapshots == value)
                return;

            _cacheTransitionSnapshots = value;
            if (!value)
                DisposeTransitionSnapshots();
        }
    }

    /// <summary>
    /// Gets a value indicating whether a tab page content transition is currently animating.
    /// </summary>
    public bool IsContentTransitioning => _isContentTransitioning;

    /// <inheritdoc />
    public override bool HasActiveAnimation => _isContentTransitioning || base.HasActiveAnimation;

    public MacTabView AddTab(MacTabItem tab)
    {
        if (tab == null) throw new ArgumentNullException(nameof(tab));
        _tabs.Add(tab);

        bool isFirst = _tabs.Count == 1;
        tab.Content.IsVisible = isFirst;
        AddChild(tab.Content);

        SyncHeaderSegments();
        if (isFirst)
        {
            _selectedIndex = 0;
            _segmentedHeader.Select(0);
            _segmentedHeader.SnapAnimation();
        }

        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    public MacTabView AddTab(string id, string title, MacElement content) =>
        AddTab(new MacTabItem(id, title, content));

    public void ClearTabs()
    {
        for (int i = 0; i < _tabs.Count; i++)
            RemoveChild(_tabs[i].Content);

        _tabs.Clear();
        _selectedIndex = -1;
        _outgoingTabIndex = -1;
        _isContentTransitioning = false;
        _transitionElapsed = 0.0;
        DisposeTransitionSnapshots();
        _segmentedHeader.SetSegments(Array.Empty<string>());
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Immediately snaps both the segmented header thumb spring and any active tab content transition.
    /// </summary>
    public void SnapAnimation()
    {
        _segmentedHeader.SnapAnimation();
        CompleteContentTransition();
    }

    public void SelectTab(int index)
    {
        if (_tabs.Count == 0)
            return;

        int clamped = MathHelper.Clamp(index, 0, _tabs.Count - 1);
        ApplyTabSelection(clamped, syncHeader: true);
    }

    public bool SelectTab(string id)
    {
        for (int i = 0; i < _tabs.Count; i++)
        {
            if (string.Equals(_tabs[i].Id, id, StringComparison.Ordinal))
            {
                SelectTab(i);
                return true;
            }
        }
        return false;
    }

    private void OnHeaderSelectionChanged(int index)
    {
        if (index < 0 || index >= _tabs.Count)
            return;

        ApplyTabSelection(index, syncHeader: false);
    }

    private void ApplyTabSelection(int newIndex, bool syncHeader)
    {
        if (_selectedIndex == newIndex || newIndex < 0 || newIndex >= _tabs.Count)
            return;

        int oldIndex = _selectedIndex;
        _selectedIndex = newIndex;
        DisposeTransitionSnapshots();

        bool canAnimate =
            oldIndex >= 0 &&
            oldIndex < _tabs.Count &&
            _hasRenderedOnce &&
            !MacConfig.ReduceMotion &&
            MacConfig.AnimationEnabled &&
            _contentTransition != MacPageTransitionKind.None;

        if (canAnimate)
        {
            _outgoingTabIndex = oldIndex;
            _isContentTransitioning = true;
            _transitionElapsed = 0.0;
            _activeTransitionKind = _contentTransition;
            _activeTransitionDuration = _transitionDurationSeconds;
            _activeTransitionDirection = newIndex > oldIndex
                ? MacTransitionDirection.Forward
                : MacTransitionDirection.Backward;
        }
        else
        {
            _outgoingTabIndex = -1;
            _isContentTransitioning = false;
            _transitionElapsed = 0.0;
        }

        UpdateTabVisibility();

        if (canAnimate && !Bounds.IsEmpty)
            ArrangeOutgoingTab(ComputeContentRect(Bounds));

        if (syncHeader)
            _segmentedHeader.Select(newIndex);

        InvalidateMeasure();
        InvalidateVisual();
        SelectedTabChanged?.Invoke(_tabs[_selectedIndex]);
    }

    private void CompleteContentTransition()
    {
        if (!_isContentTransitioning && _outgoingTabIndex < 0)
            return;

        _isContentTransitioning = false;
        _outgoingTabIndex = -1;
        _transitionElapsed = _activeTransitionDuration;
        DisposeTransitionSnapshots();
        UpdateTabVisibility();
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        DisposeTransitionSnapshots();
        base.OnDetachedFromVisualTree();
    }

    private void DisposeTransitionSnapshots()
    {
        _outgoingTabSnapshot?.Dispose();
        _outgoingTabSnapshot = null;
        _incomingTabSnapshot?.Dispose();
        _incomingTabSnapshot = null;
        _cachedTabSnapshotBounds = MacRect.Empty;
    }

    private static bool ContainsNativeHost(MacElement element)
    {
        if (element is MacNativeControlHost)
            return true;

        IReadOnlyList<MacElement> children = element.Children;
        for (int i = 0; i < children.Count; i++)
        {
            if (ContainsNativeHost(children[i]))
                return true;
        }

        return false;
    }

    public override void OnAnimationTick(double deltaTime)
    {
        base.OnAnimationTick(deltaTime);

        if (!_isContentTransitioning)
            return;

        if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        _transitionElapsed += deltaTime;
        if (_transitionElapsed >= _activeTransitionDuration)
        {
            CompleteContentTransition();
        }
        else
        {
            InvalidateVisual();
        }
    }

    public override void InvalidateMeasure()
    {
        if (_renderingOutgoingTab)
            return;
        base.InvalidateMeasure();
    }

    public override void InvalidateArrange()
    {
        if (_renderingOutgoingTab)
            return;
        base.InvalidateArrange();
    }

    public override void InvalidateVisual(MacRect? dirtyBounds)
    {
        if (_renderingOutgoingTab)
            return;
        base.InvalidateVisual(dirtyBounds);
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (e == null || e.Handled || !IsEnabled || _tabs.Count == 0)
            return;

        MacElement? focused = MacWindowRoot.FindFor(this)?.FocusManager.FocusedElement;
        if (focused != null && !ReferenceEquals(focused, this) && !ReferenceEquals(focused, _segmentedHeader))
            return;

        switch (e.Key)
        {
            case MacKey.Left:
                SelectTab(_selectedIndex <= 0 ? 0 : _selectedIndex - 1);
                e.Handled = true;
                break;

            case MacKey.Right:
                SelectTab(_selectedIndex < 0 ? 0 : Math.Min(_tabs.Count - 1, _selectedIndex + 1));
                e.Handled = true;
                break;

            case MacKey.Home:
                SelectTab(0);
                e.Handled = true;
                break;

            case MacKey.End:
                SelectTab(_tabs.Count - 1);
                e.Handled = true;
                break;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (IsFocused && IsEnabled && _segmentedHeader.IsVisible && !_segmentedHeader.Bounds.IsEmpty)
        {
            float focusRadius = EffectiveTheme.IsLiquidGlass
                ? _segmentedHeader.Bounds.Height * 0.5f
                : 7.5f;
            DrawFocusRing(canvas, _segmentedHeader.Bounds, focusRadius);
        }
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        if (_segmentedHeader.IsVisible)
        {
            MacElement? headerHit = _segmentedHeader.HitTest(localPoint);
            if (headerHit != null)
                return headerHit;
        }

        MacTabItem? active = SelectedTab;
        if (active != null && active.Content.IsVisible)
        {
            MacElement? contentHit = active.Content.HitTest(localPoint);
            if (contentHit != null)
                return contentHit;
        }

        return HitTestSelf(localPoint) ? this : null;
    }

    private void UpdateTabVisibility()
    {
        for (int i = 0; i < _tabs.Count; i++)
            _tabs[i].Content.IsVisible = i == _selectedIndex;
    }

    private void SyncHeaderSegments()
    {
        var labels = new string[_tabs.Count];
        for (int i = 0; i < _tabs.Count; i++)
            labels[i] = _tabs[i].Title;

        _segmentedHeader.SetSegments(labels);
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        MacSize headerSize = _segmentedHeader.Measure(new MacSize(inner.Width, float.PositiveInfinity));

        float contentW = 0f;
        float contentH = 0f;
        MacTabItem? active = SelectedTab;
        if (active != null && active.Content.IsVisible)
        {
            float remH = float.IsInfinity(inner.Height)
                ? float.PositiveInfinity
                : Math.Max(0f, inner.Height - headerSize.Height - _headerSpacing);
            MacSize measured = active.Content.Measure(new MacSize(inner.Width, remH));
            contentW = measured.Width;
            contentH = measured.Height;
        }

        float w = float.IsInfinity(inner.Width)
            ? Math.Max(headerSize.Width, contentW)
            : inner.Width;
        float h = headerSize.Height + (active != null ? _headerSpacing + contentH : 0f);
        return new MacSize(w + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float headerH = _segmentedHeader.IsVisible ? _segmentedHeader.DesiredSize.Height : 0f;
        float headerW = _centerHeader
            ? Math.Min(inner.Width, _segmentedHeader.DesiredSize.Width)
            : inner.Width;
        float headerX = _centerHeader
            ? inner.X + (inner.Width - headerW) * 0.5f
            : inner.X;

        _segmentedHeader.Arrange(new MacRect(headerX, inner.Y, headerW, headerH));

        MacRect contentRect = ComputeContentRect(bounds);
        MacTabItem? active = SelectedTab;
        if (active != null && active.Content.IsVisible)
        {
            active.Content.Arrange(contentRect);
        }

        ArrangeOutgoingTab(contentRect);
    }

    private MacRect ComputeContentRect(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        float headerH = _segmentedHeader.IsVisible
            ? (!_segmentedHeader.Bounds.IsEmpty ? _segmentedHeader.Bounds.Height : _segmentedHeader.DesiredSize.Height)
            : 0f;
        float contentY = inner.Y + headerH + (headerH > 0f ? _headerSpacing : 0f);
        float contentH = Math.Max(0f, inner.Bottom - contentY);
        return new MacRect(inner.X, contentY, inner.Width, contentH);
    }

    private void ArrangeOutgoingTab(MacRect contentRect)
    {
        if (!_isContentTransitioning ||
            _outgoingTabIndex < 0 ||
            _outgoingTabIndex >= _tabs.Count ||
            _outgoingTabIndex == _selectedIndex ||
            contentRect.IsEmpty)
        {
            return;
        }

        MacElement outgoing = _tabs[_outgoingTabIndex].Content;
        if (ContainsNativeHost(outgoing))
            return;

        if (!outgoing.Bounds.IsEmpty && ApproximatelyRect(outgoing.Bounds, contentRect))
            return;

        bool wasVisible = outgoing.IsVisible;
        _renderingOutgoingTab = true;
        try
        {
            if (!wasVisible)
                outgoing.IsVisible = true;

            outgoing.Measure(contentRect.Size);
            outgoing.Arrange(contentRect);
        }
        finally
        {
            if (!wasVisible)
                outgoing.IsVisible = false;
            _renderingOutgoingTab = false;
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        _hasRenderedOnce = true;

        if (_segmentedHeader.IsVisible)
        {
            _segmentedHeader.Render(canvas);
        }

        MacRect contentRect = ComputeContentRect(Bounds);

        if (contentRect.IsEmpty)
            return;

        MacTabItem? active = SelectedTab;

        canvas.Save();
        try
        {
            canvas.ClipRect(contentRect);
            using MacRenderCullScope clipScope = MacRenderCullContext.PushClipRect(contentRect);

            if (!_isContentTransitioning)
            {
                if (active != null && active.Content.IsVisible)
                {
                    active.Content.Render(canvas);
                }
                return;
            }

            using MacRenderCullScope cullSuspend = MacRenderCullContext.SuspendCulling();

            float progress = MathHelper.Clamp(
                (float)(_transitionElapsed / Math.Max(0.001, _activeTransitionDuration)),
                0f,
                1f);

            MacTransitionFrameTransform transform = MacPageTransitionEvaluator.Evaluate(
                _activeTransitionKind,
                progress,
                contentRect.Size,
                _activeTransitionDirection);

            IMacCanvasSnapshotProvider? snapshotProvider = _cacheTransitionSnapshots
                ? canvas as IMacCanvasSnapshotProvider
                : null;

            if (snapshotProvider != null &&
                !_cachedTabSnapshotBounds.IsEmpty &&
                !ApproximatelyRect(_cachedTabSnapshotBounds, contentRect))
            {
                DisposeTransitionSnapshots();
            }

            if (_outgoingTabIndex >= 0 &&
                _outgoingTabIndex < _tabs.Count &&
                _outgoingTabIndex != _selectedIndex &&
                transform.OutgoingOpacity > 0.001f)
            {
                MacElement outgoing = _tabs[_outgoingTabIndex].Content;
                if (!ContainsNativeHost(outgoing) && !outgoing.Bounds.IsEmpty)
                {
                    bool renderedFromSnapshot = false;
                    if (snapshotProvider != null)
                    {
                        if (_outgoingTabSnapshot == null)
                        {
                            bool wasVisible = outgoing.IsVisible;
                            _renderingOutgoingTab = true;
                            try
                            {
                                if (!wasVisible)
                                    outgoing.IsVisible = true;

                                _outgoingTabSnapshot = snapshotProvider.CaptureSnapshot(contentRect, c => outgoing.Render(c));
                                if (_outgoingTabSnapshot != null)
                                    _cachedTabSnapshotBounds = contentRect;
                            }
                            finally
                            {
                                if (!wasVisible)
                                    outgoing.IsVisible = false;
                                _renderingOutgoingTab = false;
                            }
                        }

                        if (_outgoingTabSnapshot != null)
                        {
                            renderedFromSnapshot = MacPageTransitionEvaluator.TryApplySnapshotTransform(
                                canvas,
                                snapshotProvider,
                                _outgoingTabSnapshot,
                                contentRect,
                                transform.OutgoingOpacity,
                                transform.OutgoingOffsetX,
                                transform.OutgoingOffsetY,
                                transform.OutgoingScaleX,
                                transform.OutgoingScaleY);

                            if (!renderedFromSnapshot)
                            {
                                _outgoingTabSnapshot.Dispose();
                                _outgoingTabSnapshot = null;
                            }
                        }
                    }

                    if (!renderedFromSnapshot)
                    {
                        bool wasVisible = outgoing.IsVisible;
                        _renderingOutgoingTab = true;
                        try
                        {
                            if (!wasVisible)
                                outgoing.IsVisible = true;

                            MacPageTransitionEvaluator.ApplyLayerTransform(
                                canvas,
                                contentRect,
                                transform.OutgoingOpacity,
                                transform.OutgoingOffsetX,
                                transform.OutgoingOffsetY,
                                transform.OutgoingScaleX,
                                transform.OutgoingScaleY,
                                () => outgoing.Render(canvas));
                        }
                        finally
                        {
                            if (!wasVisible)
                                outgoing.IsVisible = false;
                            _renderingOutgoingTab = false;
                        }
                    }
                }
            }

            if (active != null && active.Content.IsVisible)
            {
                MacElement incoming = active.Content;
                float incomingOpacity = Math.Max(0.01f, transform.IncomingOpacity);
                bool renderedFromSnapshot = false;

                if (snapshotProvider != null && !ContainsNativeHost(incoming))
                {
                    if (_incomingTabSnapshot == null)
                    {
                        _incomingTabSnapshot = snapshotProvider.CaptureSnapshot(contentRect, c => incoming.Render(c));
                        if (_incomingTabSnapshot != null)
                            _cachedTabSnapshotBounds = contentRect;
                    }

                    if (_incomingTabSnapshot != null)
                    {
                        renderedFromSnapshot = MacPageTransitionEvaluator.TryApplySnapshotTransform(
                            canvas,
                            snapshotProvider,
                            _incomingTabSnapshot,
                            contentRect,
                            incomingOpacity,
                            transform.IncomingOffsetX,
                            transform.IncomingOffsetY,
                            transform.IncomingScaleX,
                            transform.IncomingScaleY);

                        if (!renderedFromSnapshot)
                        {
                            _incomingTabSnapshot.Dispose();
                            _incomingTabSnapshot = null;
                        }
                    }
                }

                if (!renderedFromSnapshot)
                {
                    MacPageTransitionEvaluator.ApplyLayerTransform(
                        canvas,
                        contentRect,
                        incomingOpacity,
                        transform.IncomingOffsetX,
                        transform.IncomingOffsetY,
                        transform.IncomingScaleX,
                        transform.IncomingScaleY,
                        () => incoming.Render(canvas));
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private static double ClampDuration(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return DefaultTransitionDurationSeconds;

        return MathHelper.Clamp(value, MinTransitionDurationSeconds, MaxTransitionDurationSeconds);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Tab;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(Name))
            return Name!;
        return "Tab View";
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        MacTabItem? selected = SelectedTab;
        return selected != null && !string.IsNullOrEmpty(selected.Title) ? selected.Title : null;
    }
}
