using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Controls;

/// <summary>
/// General-purpose custom vector drawing surface exposing direct <see cref="IMacCanvas"/>
/// (and optional <see cref="IMacVectorCanvas"/>) rendering callbacks, optional squircle/rounded clipping,
/// background brush fill, and frame-synchronized animation ticks driven by <see cref="MacWindowRoot.AnimationClock"/>.
/// Ideal for procedural graphics, audio waveforms, telemetry scopes, CAD previews, custom charts, and 2D game loops.
/// </summary>
public class MacDrawingSurface : MacElement
{
    private const float DefaultFallbackWidth = 240f;
    private const float DefaultFallbackHeight = 160f;

    private Action<IMacCanvas, MacRect>? _onDraw;
    private Action<IMacCanvas, MacRect, double>? _onAnimatedDraw;
    private MacCornerRadius _cornerRadius = MacCornerRadius.Zero;
    private bool _useSquircle = true;
    private MacBrush? _background;
    private bool _isAnimating;
    private IDisposable? _clockRegistration;
    private AnimationClock? _registeredClock;

    /// <summary>
    /// Initializes a new <see cref="MacDrawingSurface"/> with <see cref="MacElement.ClipToBounds"/> enabled by default.
    /// </summary>
    public MacDrawingSurface()
    {
        ClipToBounds = true;
    }

    /// <summary>
    /// Initializes a new <see cref="MacDrawingSurface"/> with an initial custom drawing callback.
    /// </summary>
    public MacDrawingSurface(Action<IMacCanvas, MacRect>? onDraw)
        : this()
    {
        _onDraw = onDraw;
    }

    /// <summary>
    /// Initializes a new <see cref="MacDrawingSurface"/> with an animated custom drawing callback
    /// and initial animation playback state.
    /// </summary>
    public MacDrawingSurface(Action<IMacCanvas, MacRect, double>? onAnimatedDraw, bool isAnimating)
        : this()
    {
        _onAnimatedDraw = onAnimatedDraw;
        _isAnimating = isAnimating;
    }

    /// <summary>
    /// Event raised during rendering with the active <see cref="IMacCanvas"/> and arranged <see cref="MacElement.Bounds"/>
    /// (after clipping when <see cref="MacElement.ClipToBounds"/> is enabled).
    /// </summary>
    public event Action<IMacCanvas, MacRect>? Drawing;

    /// <summary>
    /// Custom draw callback invoked during rendering with the active <see cref="IMacCanvas"/> and local <see cref="MacElement.Bounds"/>
    /// (after clipping when <see cref="MacElement.ClipToBounds"/> is enabled).
    /// </summary>
    public Action<IMacCanvas, MacRect>? OnDraw
    {
        get => _onDraw;
        set
        {
            if (ReferenceEquals(_onDraw, value))
                return;
            _onDraw = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Time-driven custom draw callback invoked during rendering with the active <see cref="IMacCanvas"/>,
    /// local <see cref="MacElement.Bounds"/>, and cumulative <see cref="ElapsedSeconds"/>.
    /// </summary>
    public Action<IMacCanvas, MacRect, double>? OnAnimatedDraw
    {
        get => _onAnimatedDraw;
        set
        {
            if (ReferenceEquals(_onAnimatedDraw, value))
                return;
            _onAnimatedDraw = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Corner radius applied to the optional <see cref="Background"/> fill and to rounded clipping
    /// when <see cref="MacElement.ClipToBounds"/> is <see langword="true"/> and <see cref="MacCornerRadius.MaxRadius"/> is positive.
    /// </summary>
    public MacCornerRadius CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (_cornerRadius == value)
                return;
            _cornerRadius = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls whether <see cref="CornerRadius"/> uses Apple continuous Squircle curvature
    /// (<see langword="true"/>, default) or circular arcs (<see langword="false"/>).
    /// </summary>
    public bool UseSquircle
    {
        get => _useSquircle;
        set
        {
            if (_useSquircle == value)
                return;
            _useSquircle = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional background brush painted across <see cref="MacElement.Bounds"/> before custom draw callbacks execute.
    /// </summary>
    public MacBrush? Background
    {
        get => _background;
        set
        {
            if (Equals(_background, value))
                return;
            _background = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets whether this drawing surface runs continuous frame-rate animation ticks.
    /// When <see langword="true"/> and attached to a visible visual tree rooted at a <see cref="MacWindowRoot"/>,
    /// the surface registers with <see cref="MacWindowRoot.AnimationClock"/> and invalidates automatically each frame.
    /// </summary>
    public bool IsAnimating
    {
        get => _isAnimating;
        set
        {
            if (_isAnimating == value)
                return;

            _isAnimating = value;
            SyncAnimationClockRegistration();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Cumulative elapsed animation time in seconds passed to <see cref="OnAnimatedDraw"/>.
    /// Advances automatically while <see cref="IsAnimating"/> is <see langword="true"/> or deterministically via <see cref="StepAnimation"/>.
    /// </summary>
    public double ElapsedSeconds { get; private set; }

    /// <inheritdoc />
    public override bool HasActiveAnimation => (_isAnimating && IsVisible) || base.HasActiveAnimation;

    /// <summary>
    /// Requests an immediate visual repaint of this drawing surface via <see cref="MacElement.InvalidateVisual()"/>.
    /// </summary>
    public void RequestRedraw()
    {
        InvalidateVisual();
    }

    /// <summary>
    /// Deterministically advances <see cref="ElapsedSeconds"/> by <paramref name="deltaSeconds"/>
    /// and requests a redraw. Ignores non-positive, <see cref="double.NaN"/>, and infinite deltas.
    /// </summary>
    public void StepAnimation(double deltaSeconds)
    {
        if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            return;

        ElapsedSeconds += deltaSeconds;
        InvalidateVisual();
    }

    /// <summary>
    /// Resets <see cref="ElapsedSeconds"/> back to <c>0</c> and requests a redraw.
    /// </summary>
    public void ResetAnimation()
    {
        ElapsedSeconds = 0.0;
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree()
    {
        base.OnAttachedToVisualTree();
        SyncAnimationClockRegistration();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        UnregisterAnimationClock();
        base.OnDetachedFromVisualTree();
    }

    /// <inheritdoc />
    protected override void OnEffectiveVisibilityChanged(bool isEffectivelyVisible)
    {
        base.OnEffectiveVisibilityChanged(isEffectivelyVisible);
        SyncAnimationClockRegistration();
    }

    /// <inheritdoc />
    public override void OnAnimationTick(double deltaTime)
    {
        base.OnAnimationTick(deltaTime);

        // When attached to a MacWindowRoot, ticks are driven directly via root.AnimationClock
        // so ElapsedSeconds is never double-stepped during MacWindowRoot.StepAnimations.
        if (_clockRegistration != null)
            return;

        if (!_isAnimating || !IsVisible)
            return;

        StepAnimation(deltaTime);
    }

    /// <inheritdoc />
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float width = Width.HasValue && !float.IsNaN(Width.Value) && !float.IsInfinity(Width.Value)
            ? Math.Max(0f, Width.Value)
            : (float.IsInfinity(availableSize.Width) || float.IsNaN(availableSize.Width)
                ? DefaultFallbackWidth
                : Math.Max(0f, availableSize.Width));

        float height = Height.HasValue && !float.IsNaN(Height.Value) && !float.IsInfinity(Height.Value)
            ? Math.Max(0f, Height.Value)
            : (float.IsInfinity(availableSize.Height) || float.IsNaN(availableSize.Height)
                ? DefaultFallbackHeight
                : Math.Max(0f, availableSize.Height));

        if (Children.Count > 0)
        {
            MacSize childAvailable = new MacSize(width, height).Deflate(Padding);
            for (int i = 0; i < Children.Count; i++)
            {
                MacElement child = Children[i];
                if (child.IsVisible)
                    child.Measure(childAvailable);
            }
        }

        return new MacSize(width, height);
    }

    /// <inheritdoc />
    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        float effectiveOpacity = EffectiveOpacity;
        if (effectiveOpacity <= 0.001f)
            return;

        bool hasRadius = !float.IsInfinity(_cornerRadius.MaxRadius) && _cornerRadius.MaxRadius > 0f;
        bool clipRounded = ClipToBounds && hasRadius;
        bool useOpacityLayer = effectiveOpacity < 0.999f;

        int savedStates = 0;
        try
        {
            if (clipRounded)
            {
                canvas.Save();
                savedStates++;
                canvas.ClipRoundRect(Bounds, _cornerRadius, squircle: _useSquircle);
            }

            if (useOpacityLayer)
            {
                canvas.SaveLayer(effectiveOpacity, ClipToBounds ? Bounds : (MacRect?)null);
                savedStates++;
            }

            if (_background != null)
            {
                if (hasRadius)
                {
                    canvas.DrawRoundRect(Bounds, _cornerRadius, _background, squircle: _useSquircle);
                }
                else
                {
                    canvas.DrawRect(Bounds, _background);
                }
            }

            _onDraw?.Invoke(canvas, Bounds);
            _onAnimatedDraw?.Invoke(canvas, Bounds, ElapsedSeconds);
            Drawing?.Invoke(canvas, Bounds);
        }
        finally
        {
            while (savedStates > 0)
            {
                canvas.Restore();
                savedStates--;
            }
        }
    }

    /// <inheritdoc />
    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (Children.Count > 0 &&
            ClipToBounds &&
            !float.IsInfinity(_cornerRadius.MaxRadius) &&
            _cornerRadius.MaxRadius > 0f)
        {
            canvas.Save();
            try
            {
                canvas.ClipRoundRect(Bounds, _cornerRadius, squircle: _useSquircle);
                base.RenderChildren(canvas);
            }
            finally
            {
                canvas.Restore();
            }

            return;
        }

        base.RenderChildren(canvas);
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Image;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(Name))
            return Name!;
        return "Drawing Surface";
    }

    private void SyncAnimationClockRegistration()
    {
        bool shouldRegister = _isAnimating && IsAttachedToVisualTree && IsEffectivelyVisible;
        if (!shouldRegister)
        {
            UnregisterAnimationClock();
            return;
        }

        MacWindowRoot? root = MacWindowRoot.FindFor(this);
        if (root == null)
        {
            UnregisterAnimationClock();
            return;
        }

        AnimationClock clock = root.AnimationClock;
        if (_clockRegistration != null && ReferenceEquals(_registeredClock, clock))
            return;

        UnregisterAnimationClock();
        _registeredClock = clock;
        _clockRegistration = clock.Register(OnClockTick);
    }

    private void UnregisterAnimationClock()
    {
        IDisposable? registration = _clockRegistration;
        _clockRegistration = null;
        _registeredClock = null;
        registration?.Dispose();
    }

    private bool OnClockTick(double deltaTime)
    {
        if (!_isAnimating || !IsAttachedToVisualTree || !IsEffectivelyVisible)
        {
            UnregisterAnimationClock();
            return false;
        }

        StepAnimation(deltaTime);
        return _isAnimating && IsAttachedToVisualTree && IsEffectivelyVisible;
    }
}
