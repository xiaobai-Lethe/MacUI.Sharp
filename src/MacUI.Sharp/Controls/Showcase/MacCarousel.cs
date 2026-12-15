using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Apple App Store / Photos inspired interactive slide carousel featuring an RK4 spring-driven
/// horizontally sliding clipped Squircle viewport, frosted circular previous/next navigation arrows,
/// optional hover-pausing autoplay, and an embedded bottom <see cref="MacPipsPager"/>.
/// </summary>
public sealed class MacCarousel : MacElement
{
    private const float ArrowDiameter = 32f;
    private const float ArrowEdgeInset = 12f;
    private const float PipsBottomInset = 12f;

    private readonly List<MacElement> _slides = new();
    private readonly MacPipsPager _pipsPager;
    private readonly SpringAnimation _slideProgress;

    private int _selectedIndex;
    private bool _showPips = true;
    private bool _showArrows = true;
    private bool _autoPlay;
    private double _autoPlayIntervalSeconds = 4.0;
    private double _autoPlayElapsed;
    private bool _syncingPager;

    private bool _leftArrowHovered;
    private bool _rightArrowHovered;
    private bool _leftArrowPressed;
    private bool _rightArrowPressed;

    public event Action<int>? SelectedIndexChanged;

    public MacCarousel()
    {
        _slideProgress = new SpringAnimation(MacSprings.Smooth, 0.0);
        _pipsPager = new MacPipsPager(0, 0, MacOrientation.Horizontal)
        {
            ShowPillBackdrop = true
        };
        _pipsPager.SelectedIndexChanged += OnPipsSelectedIndexChanged;
        AddChild(_pipsPager);

        IsFocusable = true;
        ClipToBounds = false;
    }

    /// <summary>
    /// Ordered slide elements currently hosted in the carousel.
    /// </summary>
    public IReadOnlyList<MacElement> Slides => _slides;

    /// <summary>
    /// Embedded bottom page indicator pager synchronized with <see cref="SelectedIndex"/>.
    /// </summary>
    public MacPipsPager PipsPager => _pipsPager;

    /// <summary>
    /// RK4 spring animation driving continuous horizontal slide translation across indices.
    /// </summary>
    public SpringAnimation SlideProgress => _slideProgress;

    /// <summary>
    /// Zero-based index of the currently active slide.
    /// </summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int clamped = _slides.Count > 0 ? MathHelper.Clamp(value, 0, _slides.Count - 1) : 0;
            if (_selectedIndex == clamped)
                return;

            _selectedIndex = clamped;
            _autoPlayElapsed = 0.0;
            _slideProgress.SetTarget(_selectedIndex);
            SyncPipsPager();

            if (!Bounds.IsEmpty)
            {
                ArrangeSlides(GetViewportRect());
            }

            InvalidateVisual();
            SelectedIndexChanged?.Invoke(_selectedIndex);
        }
    }

    /// <summary>
    /// Controls visibility of the bottom <see cref="MacPipsPager"/> overlay.
    /// </summary>
    public bool ShowPips
    {
        get => _showPips;
        set
        {
            if (_showPips == value) return;
            _showPips = value;
            _pipsPager.IsVisible = _showPips && _slides.Count > 1;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls visibility of the left/right frosted circular navigation arrows.
    /// </summary>
    public bool ShowArrows
    {
        get => _showArrows;
        set
        {
            if (_showArrows == value) return;
            _showArrows = value;
            if (!_showArrows)
            {
                _leftArrowHovered = false;
                _rightArrowHovered = false;
                _leftArrowPressed = false;
                _rightArrowPressed = false;
            }
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When true, automatically advances to the next slide every <see cref="AutoPlayIntervalSeconds"/>
    /// while visible, enabled, and not hovered by the pointer.
    /// </summary>
    public bool AutoPlay
    {
        get => _autoPlay;
        set
        {
            if (_autoPlay == value) return;
            _autoPlay = value;
            _autoPlayElapsed = 0.0;
        }
    }

    /// <summary>
    /// Delay in seconds between automatic slide advances when <see cref="AutoPlay"/> is enabled (defaults to 4.0).
    /// </summary>
    public double AutoPlayIntervalSeconds
    {
        get => _autoPlayIntervalSeconds;
        set
        {
            double clean = double.IsNaN(value) || double.IsInfinity(value) ? 4.0 : Math.Max(0.25, value);
            _autoPlayIntervalSeconds = clean;
        }
    }

    /// <summary>
    /// Appends a slide element to the carousel.
    /// </summary>
    public MacCarousel AddSlide(MacElement slide)
    {
        if (slide == null)
            throw new ArgumentNullException(nameof(slide));
        if (_slides.Contains(slide))
            return this;

        _slides.Add(slide);
        // Keep _pipsPager as the topmost child in the visual tree
        int insertIndex = Math.Max(0, Children.Count - 1);
        InsertChild(insertIndex, slide);

        if (_slides.Count == 1)
        {
            _selectedIndex = 0;
            _slideProgress.SnapTo(0.0);
        }

        SyncPipsPager();
        if (_slides.Count == 1)
        {
            _pipsPager.SnapAnimation();
        }

        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Removes a previously added slide element from the carousel.
    /// </summary>
    public bool RemoveSlide(MacElement slide)
    {
        if (slide == null)
            return false;

        int index = _slides.IndexOf(slide);
        if (index < 0)
            return false;

        _slides.RemoveAt(index);
        RemoveChild(slide);

        int previousSelected = _selectedIndex;
        if (_slides.Count == 0)
        {
            _selectedIndex = 0;
            _slideProgress.SnapTo(0.0);
        }
        else if (_selectedIndex >= _slides.Count)
        {
            _selectedIndex = _slides.Count - 1;
            _slideProgress.SetTarget(_selectedIndex);
        }

        SyncPipsPager();
        InvalidateMeasure();
        InvalidateVisual();

        if (_slides.Count > 0 && previousSelected != _selectedIndex)
        {
            SelectedIndexChanged?.Invoke(_selectedIndex);
        }

        return true;
    }

    /// <summary>
    /// Removes all slides from the carousel.
    /// </summary>
    public MacCarousel ClearSlides()
    {
        if (_slides.Count == 0)
            return this;

        for (int i = _slides.Count - 1; i >= 0; i--)
        {
            RemoveChild(_slides[i]);
        }

        _slides.Clear();
        _selectedIndex = 0;
        _autoPlayElapsed = 0.0;
        _slideProgress.SnapTo(0.0);
        SyncPipsPager();
        _pipsPager.SnapAnimation();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Advances to the next slide, wrapping around to the first slide after the end.
    /// </summary>
    public void Next()
    {
        if (_slides.Count <= 1)
            return;

        GoTo((_selectedIndex + 1) % _slides.Count);
    }

    /// <summary>
    /// Navigates to the previous slide, wrapping around to the final slide before index 0.
    /// </summary>
    public void Previous()
    {
        if (_slides.Count <= 1)
            return;

        GoTo((_selectedIndex - 1 + _slides.Count) % _slides.Count);
    }

    /// <summary>
    /// Smoothly transitions to the slide at <paramref name="index"/> (clamped to valid bounds).
    /// </summary>
    public void GoTo(int index)
    {
        if (_slides.Count == 0)
            return;

        _autoPlayElapsed = 0.0;
        SelectedIndex = MathHelper.Clamp(index, 0, _slides.Count - 1);
    }

    /// <summary>
    /// Immediately snaps the slide transition spring to <see cref="SelectedIndex"/>.
    /// </summary>
    public void SnapAnimation()
    {
        _slideProgress.SnapTo(_selectedIndex);
        _pipsPager.SnapAnimation();
        if (!Bounds.IsEmpty)
        {
            ArrangeSlides(GetViewportRect());
        }
        InvalidateVisual();
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        // 1. Pips pager overlay gets top priority
        if (_showPips && _pipsPager.IsVisible && _slides.Count > 1)
        {
            MacElement? pipsHit = _pipsPager.HitTest(localPoint);
            if (pipsHit != null)
                return pipsHit;
        }

        // 2. Frosted circular navigation arrows take priority over underlying slide content
        if (ShouldRenderArrows())
        {
            if (IsPointInCircle(localPoint, GetLeftArrowRect()) || IsPointInCircle(localPoint, GetRightArrowRect()))
                return this;
        }

        // 3. Active slide child inside clipped viewport
        MacRect viewport = GetViewportRect();
        if (viewport.Contains(localPoint) && _selectedIndex >= 0 && _selectedIndex < _slides.Count)
        {
            MacElement activeSlide = _slides[_selectedIndex];
            if (activeSlide.IsVisible)
            {
                MacElement? slideHit = activeSlide.HitTest(localPoint);
                if (slideHit != null)
                    return slideHit;
            }
        }

        return this;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        if (!IsEnabled || !ShouldRenderArrows())
            return;

        bool overLeft = IsPointInCircle(e.Position, GetLeftArrowRect());
        bool overRight = IsPointInCircle(e.Position, GetRightArrowRect());
        Cursor = (overLeft || overRight) ? MacCursorType.Hand : MacCursorType.Arrow;

        if (_leftArrowHovered != overLeft || _rightArrowHovered != overRight)
        {
            _leftArrowHovered = overLeft;
            _rightArrowHovered = overRight;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_leftArrowHovered || _rightArrowHovered)
        {
            _leftArrowHovered = false;
            _rightArrowHovered = false;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled || !ShouldRenderArrows())
            return;

        if (IsPointInCircle(e.Position, GetLeftArrowRect()))
        {
            _leftArrowPressed = true;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (IsPointInCircle(e.Position, GetRightArrowRect()))
        {
            _rightArrowPressed = true;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_leftArrowPressed && !_rightArrowPressed)
            return;

        bool wasLeft = _leftArrowPressed;
        bool wasRight = _rightArrowPressed;
        _leftArrowPressed = false;
        _rightArrowPressed = false;
        e.Handled = true;
        InvalidateVisual();

        if (!IsEnabled || !ShouldRenderArrows())
            return;

        if (wasLeft && IsPointInCircle(e.Position, GetLeftArrowRect()))
        {
            Previous();
        }
        else if (wasRight && IsPointInCircle(e.Position, GetRightArrowRect()))
        {
            Next();
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || _slides.Count <= 1)
            return;

        switch (e.Key)
        {
            case MacKey.Left:
                Previous();
                e.Handled = true;
                break;

            case MacKey.Right:
                Next();
                e.Handled = true;
                break;

            case MacKey.Home:
                GoTo(0);
                e.Handled = true;
                break;

            case MacKey.End:
                GoTo(_slides.Count - 1);
                e.Handled = true;
                break;
        }
    }

    public override bool HasActiveAnimation =>
        !_slideProgress.IsSettled ||
        (_autoPlay && IsEnabled && IsVisible && _slides.Count > 1 && !IsHovered) ||
        base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds()
    {
        if (!_slideProgress.IsSettled)
            return 0.0;

        if (_autoPlay && IsEnabled && IsVisible && _slides.Count > 1 && !IsHovered)
            return Math.Max(0.02, _autoPlayIntervalSeconds - _autoPlayElapsed);

        return null;
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (deltaTime <= 0.0 || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime))
            return;

        bool dirty = false;

        if (!_slideProgress.IsSettled)
        {
            _slideProgress.Step(deltaTime);
            if (!Bounds.IsEmpty)
            {
                ArrangeSlides(GetViewportRect());
            }
            dirty = true;
        }

        if (_autoPlay && IsEnabled && IsVisible && _slides.Count > 1 && !IsHovered)
        {
            _autoPlayElapsed += deltaTime;
            if (_autoPlayElapsed >= _autoPlayIntervalSeconds)
            {
                _autoPlayElapsed = 0.0;
                Next();
                dirty = true;
            }
        }

        if (dirty)
        {
            InvalidateVisual();
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        float availW = float.IsInfinity(inner.Width) ? 460f : inner.Width;
        float availH = float.IsInfinity(inner.Height) ? 240f : inner.Height;

        float maxSlideW = 0f;
        float maxSlideH = 0f;

        for (int i = 0; i < _slides.Count; i++)
        {
            if (!_slides[i].IsVisible) continue;
            MacSize measured = _slides[i].Measure(new MacSize(availW, availH));
            if (measured.Width > maxSlideW) maxSlideW = measured.Width;
            if (measured.Height > maxSlideH) maxSlideH = measured.Height;
        }

        _pipsPager.IsVisible = _showPips && _slides.Count > 1;
        if (_pipsPager.IsVisible)
        {
            _pipsPager.Measure(new MacSize(availW, 32f));
        }

        float desiredW = float.IsInfinity(inner.Width)
            ? (maxSlideW > 0f ? maxSlideW : 460f)
            : inner.Width;
        float desiredH = float.IsInfinity(inner.Height)
            ? (maxSlideH > 0f ? maxSlideH : 240f)
            : inner.Height;

        return new MacSize(desiredW + Padding.Horizontal, desiredH + Padding.Vertical);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect viewport = GetViewportRect(bounds);
        ArrangeSlides(viewport);

        _pipsPager.IsVisible = _showPips && _slides.Count > 1;
        if (_pipsPager.IsVisible)
        {
            MacSize pipsSize = _pipsPager.DesiredSize;
            if (pipsSize.IsEmpty)
            {
                pipsSize = _pipsPager.Measure(new MacSize(viewport.Width, 32f));
            }

            float pw = Math.Min(viewport.Width - 16f, pipsSize.Width);
            float ph = pipsSize.Height;
            float px = viewport.CenterX - pw * 0.5f;
            float py = Math.Max(viewport.Top + 4f, viewport.Bottom - ph - PipsBottomInset);
            _pipsPager.Arrange(new MacRect(px, py, Math.Max(0f, pw), ph));
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect viewport = GetViewportRect();
        if (viewport.IsEmpty)
            return;

        float radius = theme.IsLiquidGlass ? 16f : 12f;
        MacCornerRadius corner = new(radius);

        // Focus ring halo
        if (IsFocused && IsEnabled)
        {
            canvas.DrawRoundRect(
                viewport.Inflate(2.5f, 2.5f),
                new MacCornerRadius(radius + 2.5f),
                fill: null,
                stroke: ApplyElementOpacity(theme.FocusRingColor),
                strokeWidth: 2.5f,
                squircle: true);
        }

        // Elevated viewport container shadow & backdrop
        canvas.DrawShadow(viewport, corner, theme.CardShadow, squircle: true);

        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(viewport, corner, theme.CardGlass, squircle: true);
        }
        else
        {
            canvas.DrawRoundRect(
                viewport,
                corner,
                new MacSolidBrush(ApplyElementOpacity(theme.CardBackground)),
                stroke: null,
                strokeWidth: 0f,
                squircle: true);
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacRect viewport = GetViewportRect();
        if (viewport.IsEmpty)
            return;

        float radius = theme.IsLiquidGlass ? 16f : 12f;
        MacCornerRadius corner = new(radius);

        // 1. Clipped horizontally sliding viewport for slides
        canvas.Save();
        try
        {
            canvas.ClipRoundRect(viewport, corner, squircle: true);

            double progress = _slideProgress.Value;
            for (int i = 0; i < _slides.Count; i++)
            {
                MacElement slide = _slides[i];
                if (!slide.IsVisible)
                    continue;

                // Only render slides intersecting or adjacent to the active viewport
                if (Math.Abs(i - progress) <= 1.12)
                {
                    slide.Render(canvas);
                }
            }
        }
        finally
        {
            canvas.Restore();
        }

        // 2. Crisp perimeter rim drawn cleanly over clipped slide media
        MacColor borderStroke = theme.IsLiquidGlass
            ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.18) : theme.BorderLow)
            : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.10) : theme.BorderLow);

        canvas.DrawRoundRect(
            viewport,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(borderStroke),
            strokeWidth: 1f,
            squircle: true);

        if (theme.IsLiquidGlass && theme.CardGlass.TopSpecularHighlight.HasValue)
        {
            float inset = Math.Min(radius, viewport.Width * 0.22f);
            canvas.DrawLine(
                new MacPoint(viewport.Left + inset, viewport.Top + 0.8f),
                new MacPoint(viewport.Right - inset, viewport.Top + 0.8f),
                ApplyElementOpacity(theme.CardGlass.TopSpecularHighlight.Value),
                0.95f,
                roundCap: true);
        }

        // 3. Frosted circular '<' and '>' navigation arrows
        if (ShouldRenderArrows())
        {
            DrawArrowButton(canvas, theme, GetLeftArrowRect(), isNext: false, _leftArrowHovered, _leftArrowPressed);
            DrawArrowButton(canvas, theme, GetRightArrowRect(), isNext: true, _rightArrowHovered, _rightArrowPressed);
        }

        // 4. Embedded bottom MacPipsPager
        if (_showPips && _pipsPager.IsVisible && _slides.Count > 1)
        {
            _pipsPager.Render(canvas);
        }
    }

    private void DrawArrowButton(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect rect,
        bool isNext,
        bool hovered,
        bool pressed)
    {
        if (rect.IsEmpty)
            return;

        MacCornerRadius circleRadius = new(rect.Width * 0.5f);

        canvas.DrawShadow(
            rect,
            circleRadius,
            new MacBoxShadow(0f, 2f, 9f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.42 : 0.18)),
            squircle: false);

        double tintAlpha = pressed
            ? (theme.IsDark ? 0.78 : 0.92)
            : hovered
                ? (theme.IsDark ? 0.68 : 0.86)
                : (theme.IsDark ? 0.54 : 0.74);

        MacColor glassTint = theme.IsDark
            ? MacColor.FromRgba(36, 39, 46, tintAlpha)
            : MacColor.FromRgba(252, 252, 254, tintAlpha);

        MacColor rimStroke = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, hovered ? 0.34 : 0.22)
            : MacColor.FromRgba(0, 0, 0, hovered ? 0.14 : 0.09);

        MacBackdropBlurStyle arrowGlass = new(
            BlurRadius: 20f,
            TintColor: ApplyElementOpacity(glassTint),
            SpecularBorderColor: ApplyElementOpacity(
                theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.24)
                    : MacColor.FromRgba(255, 255, 255, 0.88)),
            BorderThickness: 1f,
            NoiseOpacity: 0.018f,
            TopSpecularHighlight: ApplyElementOpacity(
                MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.25 : 0.90)));

        canvas.DrawBackdropBlur(rect, circleRadius, arrowGlass, squircle: false);
        canvas.DrawEllipse(
            rect,
            fill: null,
            stroke: ApplyElementOpacity(rimStroke),
            strokeWidth: 0.9f);

        // Crisp optically centered '<' or '>' chevron
        MacColor glyphColor = ApplyElementOpacity(
            hovered || pressed ? theme.LabelColor : theme.LabelColor.MultiplyOpacity(0.84));
        float cx = rect.CenterX + (isNext ? 0.8f : -0.8f);
        float cy = rect.CenterY;
        float halfW = 3.2f;
        float halfH = 5.4f;

        var chevron = new MacVectorPath();
        if (isNext)
        {
            chevron.MoveTo(cx - halfW, cy - halfH);
            chevron.LineTo(cx + halfW, cy);
            chevron.LineTo(cx - halfW, cy + halfH);
        }
        else
        {
            chevron.MoveTo(cx + halfW, cy - halfH);
            chevron.LineTo(cx - halfW, cy);
            chevron.LineTo(cx + halfW, cy + halfH);
        }

        canvas.DrawPath(chevron, fill: null, stroke: glyphColor, strokeWidth: 1.9f, roundCap: true);
    }

    private void ArrangeSlides(MacRect viewport)
    {
        if (viewport.IsEmpty || _slides.Count == 0)
            return;

        float progress = (float)_slideProgress.Value;
        for (int i = 0; i < _slides.Count; i++)
        {
            float slideX = viewport.X + (i - progress) * viewport.Width;
            _slides[i].Arrange(new MacRect(slideX, viewport.Y, viewport.Width, viewport.Height));
        }
    }

    private void SyncPipsPager()
    {
        _syncingPager = true;
        try
        {
            _pipsPager.PageCount = _slides.Count;
            _pipsPager.SelectedIndex = _selectedIndex;
            _pipsPager.IsVisible = _showPips && _slides.Count > 1;
        }
        finally
        {
            _syncingPager = false;
        }
    }

    private void OnPipsSelectedIndexChanged(int index)
    {
        if (_syncingPager)
            return;

        GoTo(index);
    }

    private bool ShouldRenderArrows() => _showArrows && _slides.Count > 1;

    private MacRect GetViewportRect() => GetViewportRect(Bounds);

    private MacRect GetViewportRect(MacRect bounds) => bounds.Deflate(Padding);

    private MacRect GetLeftArrowRect()
    {
        MacRect viewport = GetViewportRect();
        if (viewport.Width < ArrowDiameter * 2.5f || viewport.Height < ArrowDiameter + 8f)
            return MacRect.Empty;

        return new MacRect(
            viewport.Left + ArrowEdgeInset,
            viewport.CenterY - ArrowDiameter * 0.5f,
            ArrowDiameter,
            ArrowDiameter);
    }

    private MacRect GetRightArrowRect()
    {
        MacRect viewport = GetViewportRect();
        if (viewport.Width < ArrowDiameter * 2.5f || viewport.Height < ArrowDiameter + 8f)
            return MacRect.Empty;

        return new MacRect(
            viewport.Right - ArrowEdgeInset - ArrowDiameter,
            viewport.CenterY - ArrowDiameter * 0.5f,
            ArrowDiameter,
            ArrowDiameter);
    }

    private static bool IsPointInCircle(MacPoint point, MacRect circleBounds)
    {
        if (circleBounds.IsEmpty)
            return false;

        float r = circleBounds.Width * 0.5f + 2f;
        float dx = point.X - circleBounds.CenterX;
        float dy = point.Y - circleBounds.CenterY;
        return (dx * dx + dy * dy) <= (r * r);
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Carousel";
    }

    public override string? GetAccessibilityValue() =>
        _slides.Count == 0
            ? "0 slides"
            : string.Format(CultureInfo.InvariantCulture, "Slide {0} of {1}", _selectedIndex + 1, _slides.Count);
}
