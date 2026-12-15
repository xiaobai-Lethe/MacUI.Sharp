using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Animated content presenter that transitions smoothly between outgoing and incoming child pages
/// using Apple-grade <see cref="MacPageTransitionKind"/> choreography (cross-fade, directional slides,
/// zoom-fade, spring reveal, navigation scale push, and card flip).
/// </summary>
public class MacTransitionContentControl : MacElement
{
    private const double DefaultDurationSeconds = 0.28;
    private const double MinDurationSeconds = 0.06;
    private const double MaxDurationSeconds = 1.5;
    private const float DefaultDistanceDip = 42f;
    private const float MinDistanceDip = 4f;
    private const float MaxDistanceDip = 240f;

    private MacElement? _current;
    private MacElement? _outgoing;
    private MacPageTransitionKind _transition = MacPageTransitionKind.SlideVertical;
    private double _durationSeconds = DefaultDurationSeconds;
    private float _transitionDistance = DefaultDistanceDip;
    private bool _followGlobalConfig;

    private bool _hasRenderedOnce;
    private bool _isTransitioning;
    private bool _cacheTransitionSnapshots = true;
    private double _elapsed;
    private double _activeDuration = DefaultDurationSeconds;
    private MacPageTransitionKind _activeKind = MacPageTransitionKind.None;
    private MacTransitionDirection _activeDirection = MacTransitionDirection.Forward;
    private IMacCanvasSnapshot? _outgoingSnapshot;
    private IMacCanvasSnapshot? _incomingSnapshot;
    private MacRect _cachedSnapshotBounds = MacRect.Empty;
    private bool _hasSavedOutgoingHitTestVisible;
    private bool _savedOutgoingHitTestVisible;
    private List<SavedFocusState>? _savedOutgoingFocusStates;

    /// <summary>
    /// Raised whenever an animated content transition finishes or is snapped to completion.
    /// </summary>
    public event Action? TransitionCompleted;

    /// <summary>
    /// Initializes a new <see cref="MacTransitionContentControl"/> with optional initial content.
    /// </summary>
    public MacTransitionContentControl(MacElement? initialContent = null)
    {
        if (initialContent != null)
        {
            _current = initialContent;
            AddChild(initialContent);
        }
    }

    /// <summary>
    /// Gets or sets the active content element. Setting a new element triggers <see cref="TransitionTo"/>.
    /// </summary>
    public MacElement? Content
    {
        get => _current;
        set => TransitionTo(value);
    }

    /// <summary>
    /// Gets or sets the transition style used when <see cref="FollowGlobalConfig"/> is <see langword="false"/>
    /// (default <see cref="MacPageTransitionKind.SlideVertical"/>).
    /// </summary>
    public MacPageTransitionKind Transition
    {
        get => _transition;
        set => _transition = value;
    }

    /// <summary>
    /// Gets or sets the transition duration in seconds (clamped to <c>[0.06 .. 1.5]</c>, default <c>0.28</c>).
    /// </summary>
    public double DurationSeconds
    {
        get => _durationSeconds;
        set => _durationSeconds = ClampDuration(value);
    }

    /// <summary>
    /// Gets or sets the directional slide travel distance in DIP (clamped to <c>[4 .. 240]</c>, default <c>42</c>).
    /// </summary>
    public float TransitionDistance
    {
        get => _transitionDistance;
        set
        {
            _transitionDistance = float.IsNaN(value) || float.IsInfinity(value)
                ? DefaultDistanceDip
                : MathHelper.Clamp(value, MinDistanceDip, MaxDistanceDip);
        }
    }

    /// <summary>
    /// When <see langword="true"/>, inherits <see cref="MacConfig.DefaultPageTransition"/> and
    /// <see cref="MacConfig.PageTransitionDurationSeconds"/> for transitions unless explicitly overridden.
    /// </summary>
    public bool FollowGlobalConfig
    {
        get => _followGlobalConfig;
        set => _followGlobalConfig = value;
    }

    /// <summary>
    /// Gets or sets whether outgoing and incoming pages are captured once into HiDPI offscreen GPU/raster
    /// textures for zero-re-render 60-240 fps transition compositing (default <see langword="true"/>).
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
    /// Gets a value indicating whether a content transition animation is currently in progress.
    /// </summary>
    public bool IsTransitioning => _isTransitioning;

    /// <summary>
    /// Gets the normalized transition progress in <c>[0, 1]</c> (<c>1.0</c> when idle).
    /// </summary>
    public float TransitionProgress =>
        _isTransitioning
            ? MathHelper.Clamp((float)(_elapsed / Math.Max(0.001, _activeDuration)), 0f, 1f)
            : 1f;

    /// <inheritdoc />
    public override bool HasActiveAnimation => _isTransitioning || base.HasActiveAnimation;

    /// <summary>
    /// Transitions from the current content to <paramref name="nextContent"/> with optional directional
    /// and style/duration overrides. Respects <see cref="MacConfig.ReduceMotion"/> and <see cref="MacConfig.AnimationEnabled"/>.
    /// </summary>
    public void TransitionTo(
        MacElement? nextContent,
        MacTransitionDirection direction = MacTransitionDirection.Auto,
        MacPageTransitionKind? overrideTransition = null,
        double? overrideDurationSeconds = null)
    {
        if (ReferenceEquals(_current, nextContent))
            return;

        MacPageTransitionKind effectiveKind = (MacConfig.ReduceMotion || !MacConfig.AnimationEnabled)
            ? MacPageTransitionKind.None
            : (overrideTransition ?? (_followGlobalConfig ? MacConfig.DefaultPageTransition : _transition));

        double rawDuration = overrideDurationSeconds
            ?? (_followGlobalConfig ? MacConfig.PageTransitionDurationSeconds : _durationSeconds);
        double effectiveDuration = ClampDuration(rawDuration);

        if (effectiveKind == MacPageTransitionKind.None ||
            _current == null ||
            nextContent == null ||
            !_hasRenderedOnce)
        {
            DisposeTransitionSnapshots();
            RemoveOutgoingImmediately();

            MacElement? previous = _current;
            _current = null;
            if (previous != null)
            {
                RemoveChild(previous);
            }

            _current = nextContent;
            if (_current != null)
            {
                AddChild(_current);
            }

            _isTransitioning = false;
            _elapsed = 0.0;
            _activeKind = MacPageTransitionKind.None;

            if (previous != null)
            {
                ClearFocusAndCaptureWithin(previous);
            }

            InvalidateMeasure();
            InvalidateVisual();
            return;
        }

        // Rapid re-navigation: immediately dispose any still-exiting view so children never leak.
        DisposeTransitionSnapshots();
        RemoveOutgoingImmediately();

        MacElement outgoing = _current;
        _outgoing = outgoing;
        _current = nextContent;
        AddChild(_current);

        _isTransitioning = true;
        _elapsed = 0.0;
        _activeDuration = effectiveDuration;
        _activeKind = effectiveKind;
        _activeDirection = direction == MacTransitionDirection.Auto
            ? MacTransitionDirection.Forward
            : direction;

        SuppressOutgoingInteraction(outgoing);

        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Immediately completes any active transition, removing the outgoing child and settling on <see cref="Content"/>.
    /// </summary>
    public void SnapTransition()
    {
        if (!_isTransitioning && _outgoing == null)
            return;

        CompleteTransition();
    }

    /// <inheritdoc />
    public override void OnAnimationTick(double deltaTime)
    {
        base.OnAnimationTick(deltaTime);

        if (!_isTransitioning)
            return;

        if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        _elapsed += deltaTime;
        if (_elapsed >= _activeDuration)
        {
            CompleteTransition();
        }
        else
        {
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        // Ignore _outgoing during exit so pointer input only reaches the active page.
        if (_current != null && _current.IsVisible)
        {
            MacElement? hit = _current.HitTest(localPoint);
            if (hit != null)
                return hit;
        }

        return HitTestSelf(localPoint) ? this : null;
    }

    /// <inheritdoc />
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        MacSize currentSize = MacSize.Zero;

        if (_outgoing != null && _outgoing.IsVisible)
        {
            _outgoing.Measure(inner);
        }

        if (_current != null && _current.IsVisible)
        {
            currentSize = _current.Measure(inner);
        }

        float width = float.IsInfinity(inner.Width) ? currentSize.Width : inner.Width;
        float height = float.IsInfinity(inner.Height) ? currentSize.Height : inner.Height;
        return new MacSize(width + Padding.Horizontal, height + Padding.Vertical);
    }

    /// <inheritdoc />
    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);

        if (_outgoing != null && _outgoing.IsVisible)
        {
            _outgoing.Arrange(inner);
        }

        if (_current != null && _current.IsVisible)
        {
            _current.Arrange(inner);
        }
    }

    /// <inheritdoc />
    protected override void RenderChildren(IMacCanvas canvas)
    {
        _hasRenderedOnce = true;

        if (Bounds.IsEmpty)
            return;

        MacRect clipRect = Bounds.Deflate(Padding);
        if (clipRect.IsEmpty)
            clipRect = Bounds;

        canvas.Save();
        try
        {
            canvas.ClipRect(clipRect);
            using MacRenderCullScope clipScope = MacRenderCullContext.PushClipRect(clipRect);

            if (!_isTransitioning)
            {
                if (_current != null && _current.IsVisible)
                {
                    _current.Render(canvas);
                }
                return;
            }

            using MacRenderCullScope cullSuspend = MacRenderCullContext.SuspendCulling();

            MacTransitionFrameTransform transform = MacPageTransitionEvaluator.Evaluate(
                _activeKind,
                TransitionProgress,
                clipRect.Size,
                _activeDirection,
                _transitionDistance);

            IMacCanvasSnapshotProvider? snapshotProvider = _cacheTransitionSnapshots
                ? canvas as IMacCanvasSnapshotProvider
                : null;

            if (snapshotProvider != null &&
                !_cachedSnapshotBounds.IsEmpty &&
                !ApproximatelyRect(_cachedSnapshotBounds, clipRect))
            {
                DisposeTransitionSnapshots();
            }

            if (_outgoing != null && _outgoing.IsVisible)
            {
                MacElement outgoing = _outgoing;
                bool renderedFromSnapshot = false;

                if (snapshotProvider != null && !ContainsNativeHost(outgoing))
                {
                    if (_outgoingSnapshot == null)
                    {
                        _outgoingSnapshot = snapshotProvider.CaptureSnapshot(clipRect, c => outgoing.Render(c));
                        if (_outgoingSnapshot != null)
                            _cachedSnapshotBounds = clipRect;
                    }

                    if (_outgoingSnapshot != null)
                    {
                        renderedFromSnapshot = MacPageTransitionEvaluator.TryApplySnapshotTransform(
                            canvas,
                            snapshotProvider,
                            _outgoingSnapshot,
                            clipRect,
                            transform.OutgoingOpacity,
                            transform.OutgoingOffsetX,
                            transform.OutgoingOffsetY,
                            transform.OutgoingScaleX,
                            transform.OutgoingScaleY);

                        if (!renderedFromSnapshot)
                        {
                            _outgoingSnapshot.Dispose();
                            _outgoingSnapshot = null;
                        }
                    }
                }

                if (!renderedFromSnapshot)
                {
                    MacPageTransitionEvaluator.ApplyLayerTransform(
                        canvas,
                        clipRect,
                        transform.OutgoingOpacity,
                        transform.OutgoingOffsetX,
                        transform.OutgoingOffsetY,
                        transform.OutgoingScaleX,
                        transform.OutgoingScaleY,
                        () => outgoing.Render(canvas));
                }
            }

            if (_current != null && _current.IsVisible)
            {
                MacElement current = _current;
                bool renderedFromSnapshot = false;

                if (snapshotProvider != null && !ContainsNativeHost(current))
                {
                    if (_incomingSnapshot == null)
                    {
                        _incomingSnapshot = snapshotProvider.CaptureSnapshot(clipRect, c => current.Render(c));
                        if (_incomingSnapshot != null)
                            _cachedSnapshotBounds = clipRect;
                    }

                    if (_incomingSnapshot != null)
                    {
                        renderedFromSnapshot = MacPageTransitionEvaluator.TryApplySnapshotTransform(
                            canvas,
                            snapshotProvider,
                            _incomingSnapshot,
                            clipRect,
                            transform.IncomingOpacity,
                            transform.IncomingOffsetX,
                            transform.IncomingOffsetY,
                            transform.IncomingScaleX,
                            transform.IncomingScaleY);

                        if (!renderedFromSnapshot)
                        {
                            _incomingSnapshot.Dispose();
                            _incomingSnapshot = null;
                        }
                    }
                }

                if (!renderedFromSnapshot)
                {
                    MacPageTransitionEvaluator.ApplyLayerTransform(
                        canvas,
                        clipRect,
                        transform.IncomingOpacity,
                        transform.IncomingOffsetX,
                        transform.IncomingOffsetY,
                        transform.IncomingScaleX,
                        transform.IncomingScaleY,
                        () => current.Render(canvas));
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        DisposeTransitionSnapshots();
        base.OnDetachedFromVisualTree();
    }

    /// <inheritdoc />
    protected override void OnChildRemoved(MacElement child)
    {
        if (ReferenceEquals(_outgoing, child))
        {
            RestoreOutgoingInteractionState(child);
            _outgoing = null;
            _isTransitioning = false;
            DisposeTransitionSnapshots();
        }
        else if (ReferenceEquals(_current, child))
        {
            _current = null;
            DisposeTransitionSnapshots();
        }
    }

    /// <inheritdoc />
    protected override void OnChildrenCleared()
    {
        if (_outgoing != null)
        {
            RestoreOutgoingInteractionState(_outgoing);
        }

        _outgoing = null;
        _current = null;
        _isTransitioning = false;
        _elapsed = 0.0;
        DisposeTransitionSnapshots();
    }

    private void RemoveOutgoingImmediately()
    {
        if (_outgoing == null)
            return;

        MacElement oldOutgoing = _outgoing;
        RestoreOutgoingInteractionState(oldOutgoing);
        _outgoing = null;
        RemoveChild(oldOutgoing);
    }

    private void SuppressOutgoingInteraction(MacElement outgoing)
    {
        _savedOutgoingHitTestVisible = outgoing.IsHitTestVisible;
        _hasSavedOutgoingHitTestVisible = true;
        outgoing.IsHitTestVisible = false;

        _savedOutgoingFocusStates?.Clear();
        foreach (MacElement element in outgoing.WalkVisualTree())
        {
            if (element.IsFocusable)
            {
                _savedOutgoingFocusStates ??= new List<SavedFocusState>();
                _savedOutgoingFocusStates.Add(new SavedFocusState(element, element.IsFocusable, element.IsTabStop));
                element.IsFocusable = false;
                element.IsTabStop = false;
            }
        }

        ClearFocusAndCaptureWithin(outgoing);
    }

    private void RestoreOutgoingInteractionState(MacElement outgoing)
    {
        if (_hasSavedOutgoingHitTestVisible)
        {
            outgoing.IsHitTestVisible = _savedOutgoingHitTestVisible;
            _hasSavedOutgoingHitTestVisible = false;
        }

        if (_savedOutgoingFocusStates != null && _savedOutgoingFocusStates.Count > 0)
        {
            for (int i = 0; i < _savedOutgoingFocusStates.Count; i++)
            {
                SavedFocusState saved = _savedOutgoingFocusStates[i];
                saved.Element.IsFocusable = saved.IsFocusable;
                saved.Element.IsTabStop = saved.IsTabStop;
            }
            _savedOutgoingFocusStates.Clear();
        }
    }

    private void ClearFocusAndCaptureWithin(MacElement subtreeRoot)
    {
        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root == null)
            return;

        if (IsDescendantOrSelf(root.FocusManager.FocusedElement, subtreeRoot))
            root.FocusManager.ClearFocus();

        if (IsDescendantOrSelf(root.PointerRouter.CapturedElement, subtreeRoot))
            root.PointerRouter.CancelCapture();
    }

    private static bool IsDescendantOrSelf(MacElement? candidate, MacElement ancestor)
    {
        MacElement? cursor = candidate;
        while (cursor != null)
        {
            if (ReferenceEquals(cursor, ancestor))
                return true;
            cursor = cursor.Parent;
        }

        return false;
    }

    private readonly struct SavedFocusState
    {
        public SavedFocusState(MacElement element, bool isFocusable, bool isTabStop)
        {
            Element = element;
            IsFocusable = isFocusable;
            IsTabStop = isTabStop;
        }

        public MacElement Element { get; }
        public bool IsFocusable { get; }
        public bool IsTabStop { get; }
    }

    private void CompleteTransition()
    {
        DisposeTransitionSnapshots();
        RemoveOutgoingImmediately();

        bool wasTransitioning = _isTransitioning;
        _isTransitioning = false;
        _elapsed = _activeDuration;
        InvalidateMeasure();
        InvalidateVisual();

        if (wasTransitioning)
        {
            TransitionCompleted?.Invoke();
        }
    }

    private void DisposeTransitionSnapshots()
    {
        _outgoingSnapshot?.Dispose();
        _outgoingSnapshot = null;
        _incomingSnapshot?.Dispose();
        _incomingSnapshot = null;
        _cachedSnapshotBounds = MacRect.Empty;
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

    private static double ClampDuration(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return DefaultDurationSeconds;

        return MathHelper.Clamp(value, MinDurationSeconds, MaxDurationSeconds);
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Transition Content";
    }

    public override string? GetAccessibilityValue()
    {
        if (_current != null)
        {
            string contentName = _current.GetAccessibilityName();
            if (!string.IsNullOrWhiteSpace(contentName))
                return contentName;
        }

        return null;
    }
}
