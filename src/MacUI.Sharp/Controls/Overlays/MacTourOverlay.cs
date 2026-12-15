using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Immutable descriptor for a single step in a guided <see cref="MacTourOverlay"/> spotlight walkthrough.
/// </summary>
public sealed record MacTourStep(
    string Title,
    string Description,
    MacRect TargetBounds,
    MacPopupPlacement Placement = MacPopupPlacement.BottomCenter);

/// <summary>
/// Authentic Apple macOS spotlight guided tour overlay.
/// Renders a 4-rectangle dimmed scrim framing the highlighted <see cref="MacTourStep.TargetBounds"/> cutout,
/// a softly pulsing luminous accent Squircle ring around the spotlight target, and a frosted vibrancy popover
/// card (<see cref="MacTheme.PopupShadow"/> + <see cref="MacTheme.OverlayGlass"/>) with step indicator,
/// title, description, and Skip / Back / Next (Done) controls.
/// </summary>
public class MacTourOverlay : MacElement
{
    private const float CardPaddingH = 18f;
    private const float CardPaddingTop = 16f;
    private const float CardPaddingBottom = 14f;
    private const float StepBadgeHeight = 20f;
    private const float FooterButtonHeight = 26f;
    private const float FooterTopGap = 12f;

    private readonly List<MacTourStep> _steps = new();
    private readonly MacPushButton _skipButton;
    private readonly MacPushButton _backButton;
    private readonly MacPushButton _nextButton;

    private readonly SpringAnimation _spotX = new(MacSprings.Smooth, 0.0);
    private readonly SpringAnimation _spotY = new(MacSprings.Smooth, 0.0);
    private readonly SpringAnimation _spotW = new(MacSprings.Smooth, 0.0);
    private readonly SpringAnimation _spotH = new(MacSprings.Smooth, 0.0);

    private int _currentStepIndex = -1;
    private bool _isActive;
    private double _pulsePhase;
    private double _pulseFrameAccumulator;

    private float _spotlightPadding = 6f;
    private float _spotlightCornerRadius = 10f;
    private float _popoverWidth = 310f;

    private MacRect _popoverRect = MacRect.Empty;
    private float _footerDividerY;

    private bool _useLocalizedSkip = true;
    private bool _useLocalizedBack = true;
    private bool _useLocalizedNext = true;
    private string _lastSyncedSkipText = string.Empty;
    private string _lastSyncedBackText = string.Empty;
    private string _lastSyncedNextText = string.Empty;

    public event Action<int>? StepChanged;
    public event Action? Completed;
    public event Action? Skipped;

    public MacTourOverlay()
    {
        IsFocusable = true;

        string skipLabel = MacLocalization.Current.Get("common.skip", "Skip");
        _skipButton = new MacPushButton(skipLabel, MacButtonVariant.Borderless, ControlSize.Small)
        {
            Height = FooterButtonHeight
        };
        _lastSyncedSkipText = skipLabel;
        _skipButton.Clicked += Skip;

        string backLabel = MacLocalization.Current.Get("common.previous", "Previous");
        _backButton = new MacPushButton(backLabel, MacButtonVariant.Secondary, ControlSize.Small)
        {
            Height = FooterButtonHeight
        };
        _lastSyncedBackText = backLabel;
        _backButton.Clicked += Previous;

        string nextLabel = MacLocalization.Current.Get("common.next", "Next");
        _nextButton = new MacPushButton(nextLabel, MacButtonVariant.Primary, ControlSize.Small)
        {
            Height = FooterButtonHeight
        };
        _lastSyncedNextText = nextLabel;
        _nextButton.Clicked += Next;

        AddChild(_skipButton);
        AddChild(_backButton);
        AddChild(_nextButton);

        SyncButtonStates();
    }

    public IReadOnlyList<MacTourStep> Steps => _steps;

    public int CurrentStepIndex => _currentStepIndex;

    public bool IsActive => _isActive;

    public MacTourStep? CurrentStep =>
        _isActive && _currentStepIndex >= 0 && _currentStepIndex < _steps.Count
            ? _steps[_currentStepIndex]
            : null;

    public MacPushButton SkipButton
    {
        get
        {
            SyncLocalizedButtonTexts();
            return _skipButton;
        }
    }

    public MacPushButton BackButton
    {
        get
        {
            SyncLocalizedButtonTexts();
            return _backButton;
        }
    }

    public MacPushButton NextButton
    {
        get
        {
            SyncLocalizedButtonTexts();
            return _nextButton;
        }
    }

    public float SpotlightPadding
    {
        get => _spotlightPadding;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_spotlightPadding, clamped))
                return;

            _spotlightPadding = clamped;
            InvalidateVisual();
        }
    }

    public float SpotlightCornerRadius
    {
        get => _spotlightCornerRadius;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_spotlightCornerRadius, clamped))
                return;

            _spotlightCornerRadius = clamped;
            InvalidateVisual();
        }
    }

    public float PopoverWidth
    {
        get => _popoverWidth;
        set
        {
            float clamped = Math.Max(220f, value);
            if (MathHelper.Approximately(_popoverWidth, clamped))
                return;

            _popoverWidth = clamped;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Starts the guided tour from step 0 with the provided sequence of <paramref name="steps"/>.
    /// </summary>
    public void Start(IReadOnlyList<MacTourStep> steps)
    {
        if (steps == null)
            throw new ArgumentNullException(nameof(steps));

        _steps.Clear();
        for (int i = 0; i < steps.Count; i++)
        {
            if (steps[i] != null)
                _steps.Add(steps[i]);
        }

        if (_steps.Count == 0)
        {
            _isActive = false;
            _currentStepIndex = -1;
            SyncButtonStates();
            InvalidateMeasure();
            InvalidateVisual();
            return;
        }

        _isActive = true;
        _currentStepIndex = 0;
        _pulsePhase = 0.0;

        MacRect firstTarget = _steps[0].TargetBounds;
        _spotX.SnapTo(firstTarget.X);
        _spotY.SnapTo(firstTarget.Y);
        _spotW.SnapTo(firstTarget.Width);
        _spotH.SnapTo(firstTarget.Height);

        SyncButtonStates();
        if (!Bounds.IsEmpty)
            LayoutPopover(Bounds, EffectiveTheme);

        InvalidateMeasure();
        InvalidateVisual();
        StepChanged?.Invoke(_currentStepIndex);
    }

    /// <summary>
    /// Advances to the next tour step, or completes the tour if currently on the final step.
    /// </summary>
    public void Next()
    {
        if (!_isActive || _steps.Count == 0)
            return;

        if (_currentStepIndex < _steps.Count - 1)
        {
            _currentStepIndex++;
            SetSpotlightTarget(_steps[_currentStepIndex].TargetBounds);
            SyncButtonStates();

            if (!Bounds.IsEmpty)
                LayoutPopover(Bounds, EffectiveTheme);

            InvalidateMeasure();
            InvalidateVisual();
            StepChanged?.Invoke(_currentStepIndex);
        }
        else
        {
            Finish();
        }
    }

    /// <summary>
    /// Returns to the previous tour step if not already on step 0.
    /// </summary>
    public void Previous()
    {
        if (!_isActive || _currentStepIndex <= 0)
            return;

        _currentStepIndex--;
        SetSpotlightTarget(_steps[_currentStepIndex].TargetBounds);
        SyncButtonStates();

        if (!Bounds.IsEmpty)
            LayoutPopover(Bounds, EffectiveTheme);

        InvalidateMeasure();
        InvalidateVisual();
        StepChanged?.Invoke(_currentStepIndex);
    }

    /// <summary>
    /// Completes and dismisses the guided tour, raising <see cref="Completed"/>.
    /// </summary>
    public void Finish()
    {
        if (!_isActive)
            return;

        _isActive = false;
        _currentStepIndex = -1;
        _popoverRect = MacRect.Empty;
        SyncButtonStates();
        InvalidateMeasure();
        InvalidateVisual();
        Completed?.Invoke();
    }

    /// <summary>
    /// Cancels and dismisses the guided tour early, raising <see cref="Skipped"/>.
    /// </summary>
    public void Skip()
    {
        if (!_isActive)
            return;

        _isActive = false;
        _currentStepIndex = -1;
        _popoverRect = MacRect.Empty;
        SyncButtonStates();
        InvalidateMeasure();
        InvalidateVisual();
        Skipped?.Invoke();
    }

    protected override bool CanCullSubtreeByBounds => false;

    public override bool HasActiveAnimation => (_isActive && IsVisible) || base.HasActiveAnimation;

    public override double? GetNextAnimationWakeDelaySeconds()
    {
        if (!_isActive || !IsVisible)
            return null;

        if (!_spotX.IsSettled || !_spotY.IsSettled || !_spotW.IsSettled || !_spotH.IsSettled)
            return 0.0;

        double interval = MacPerformancePolicy.GetLowFrequencyAnimationIntervalSeconds(MacConfig.PerformanceMode);
        return ComputePeriodicWakeDelay(_pulseFrameAccumulator, interval, minDelaySeconds: 0.008);
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_isActive || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0.0)
            return;

        _pulsePhase = (_pulsePhase + deltaTime * 2.5) % (Math.PI * 2.0);

        bool moved = false;
        moved |= _spotX.Step(deltaTime);
        moved |= _spotY.Step(deltaTime);
        moved |= _spotW.Step(deltaTime);
        moved |= _spotH.Step(deltaTime);

        if (moved && !Bounds.IsEmpty)
            LayoutPopover(Bounds, EffectiveTheme);

        double interval = MacPerformancePolicy.GetLowFrequencyAnimationIntervalSeconds(MacConfig.PerformanceMode);
        _pulseFrameAccumulator += deltaTime;
        bool pulseTick = _pulseFrameAccumulator >= interval;
        if (pulseTick)
            _pulseFrameAccumulator %= interval;

        if (moved || pulseTick)
            InvalidateVisual();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled || !_isActive)
            return;

        switch (e.Key)
        {
            case MacKey.Escape:
                e.Handled = true;
                Skip();
                break;

            case MacKey.Right:
            case MacKey.Enter:
                e.Handled = true;
                Next();
                break;

            case MacKey.Left:
                e.Handled = true;
                Previous();
                break;
        }
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || !_isActive || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        if (_popoverRect.IsEmpty)
            LayoutPopover(Bounds, EffectiveTheme);

        if (_nextButton.IsVisible)
        {
            MacElement? hit = _nextButton.HitTest(localPoint);
            if (hit != null) return hit;
        }

        if (_backButton.IsVisible)
        {
            MacElement? hit = _backButton.HitTest(localPoint);
            if (hit != null) return hit;
        }

        if (_skipButton.IsVisible)
        {
            MacElement? hit = _skipButton.HitTest(localPoint);
            if (hit != null) return hit;
        }

        return this;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (_isActive)
        {
            // Shield underlying UI during active walkthrough
            e.Handled = true;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        if (_isActive)
        {
            SyncLocalizedButtonTexts();
            _skipButton.Measure(new MacSize(120f, FooterButtonHeight));
            _backButton.Measure(new MacSize(120f, FooterButtonHeight));
            _nextButton.Measure(new MacSize(120f, FooterButtonHeight));
        }

        float w = float.IsInfinity(availableSize.Width) ? 0f : availableSize.Width;
        float h = float.IsInfinity(availableSize.Height) ? 0f : availableSize.Height;
        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        if (!_isActive || bounds.IsEmpty)
        {
            _popoverRect = MacRect.Empty;
            return;
        }

        LayoutPopover(bounds, EffectiveTheme);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (!_isActive || Bounds.IsEmpty || CurrentStep == null)
            return;

        MacTheme theme = EffectiveTheme;
        LayoutPopover(Bounds, theme);

        // 1. Dimmed spotlight scrim (4 surrounding rectangles leaving the TargetBounds cutout crystal-clear)
        MacRect target = GetAnimatedTargetBounds();
        MacColor scrimColor = MacColor.FromRgba(0, 0, 0, (theme.IsDark ? 0.62 : 0.45) * EffectiveOpacity);

        if (target.IsEmpty)
        {
            canvas.DrawRect(Bounds, new MacSolidBrush(scrimColor));
        }
        else
        {
            MacRect rawCutout = target.Inflate(_spotlightPadding, _spotlightPadding);
            MacRect cutout = rawCutout.Intersect(Bounds);

            if (cutout.IsEmpty)
            {
                canvas.DrawRect(Bounds, new MacSolidBrush(scrimColor));
            }
            else
            {
                DrawFourRectScrim(canvas, Bounds, cutout, scrimColor);
                DrawSpotlightRing(canvas, theme, cutout);
            }
        }

        // 2. Frosted PopupShadow popover card with step indicator, title, description, and divider
        if (!_popoverRect.IsEmpty)
        {
            DrawPopoverCard(canvas, theme, CurrentStep, _popoverRect);
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (!_isActive || _popoverRect.IsEmpty)
            return;

        base.RenderChildren(canvas);
    }

    private void SetSpotlightTarget(MacRect target)
    {
        if (target.IsEmpty)
        {
            _spotX.SnapTo(0.0);
            _spotY.SnapTo(0.0);
            _spotW.SnapTo(0.0);
            _spotH.SnapTo(0.0);
            return;
        }

        bool wasEmpty = _spotW.Value <= 0.5 || _spotH.Value <= 0.5;
        if (wasEmpty)
        {
            _spotX.SnapTo(target.X);
            _spotY.SnapTo(target.Y);
            _spotW.SnapTo(target.Width);
            _spotH.SnapTo(target.Height);
        }
        else
        {
            _spotX.SetTarget(target.X);
            _spotY.SetTarget(target.Y);
            _spotW.SetTarget(target.Width);
            _spotH.SetTarget(target.Height);
        }
    }

    private MacRect GetAnimatedTargetBounds()
    {
        float w = Math.Max(0f, (float)_spotW.Value);
        float h = Math.Max(0f, (float)_spotH.Value);
        if (w <= 0.5f || h <= 0.5f)
            return MacRect.Empty;

        return new MacRect((float)_spotX.Value, (float)_spotY.Value, w, h);
    }

    private void SyncButtonStates()
    {
        bool active = _isActive && _steps.Count > 0 && _currentStepIndex >= 0;
        _skipButton.IsVisible = active;
        _backButton.IsVisible = active && _currentStepIndex > 0;
        _nextButton.IsVisible = active;

        SyncLocalizedButtonTexts();
    }

    private void SyncLocalizedButtonTexts()
    {
        if (_useLocalizedSkip)
        {
            if (!string.Equals(_skipButton.Text, _lastSyncedSkipText, StringComparison.Ordinal))
            {
                _useLocalizedSkip = false;
            }
            else
            {
                string skipLabel = MacLocalization.Current.Get("common.skip", "Skip");
                if (!string.Equals(_skipButton.Text, skipLabel, StringComparison.Ordinal))
                {
                    _lastSyncedSkipText = skipLabel;
                    _skipButton.Text = skipLabel;
                }
            }
        }

        if (_useLocalizedBack)
        {
            if (!string.Equals(_backButton.Text, _lastSyncedBackText, StringComparison.Ordinal))
            {
                _useLocalizedBack = false;
            }
            else
            {
                string backLabel = MacLocalization.Current.Get("common.previous", "Previous");
                if (!string.Equals(_backButton.Text, backLabel, StringComparison.Ordinal))
                {
                    _lastSyncedBackText = backLabel;
                    _backButton.Text = backLabel;
                }
            }
        }

        if (_useLocalizedNext)
        {
            if (!string.Equals(_nextButton.Text, _lastSyncedNextText, StringComparison.Ordinal))
            {
                _useLocalizedNext = false;
            }
            else
            {
                bool active = _isActive && _steps.Count > 0 && _currentStepIndex >= 0;
                bool isLast = active && _currentStepIndex >= _steps.Count - 1;
                string nextLabel = isLast
                    ? MacLocalization.Current.Get("common.done", "Done")
                    : MacLocalization.Current.Get("common.next", "Next");
                if (!string.Equals(_nextButton.Text, nextLabel, StringComparison.Ordinal))
                {
                    _lastSyncedNextText = nextLabel;
                    _nextButton.Text = nextLabel;
                }
            }
        }
    }

    private void LayoutPopover(MacRect viewport, MacTheme theme)
    {
        MacTourStep? step = CurrentStep;
        if (step == null || viewport.IsEmpty)
        {
            _popoverRect = MacRect.Empty;
            return;
        }

        float cardW = Math.Max(220f, Math.Min(_popoverWidth, viewport.Width - 28f));
        float innerW = Math.Max(140f, cardW - CardPaddingH * 2f);

        MacTextStyle titleStyle = CreateTitleStyle(theme, theme.LabelColor);
        MacTextStyle descStyle = CreateDescriptionStyle(theme, theme.SecondaryLabelColor);

        float titleH = string.IsNullOrWhiteSpace(step.Title)
            ? 0f
            : MacTextMetrics.Measure(step.Title, titleStyle, innerW).Height;
        float descH = string.IsNullOrWhiteSpace(step.Description)
            ? 0f
            : MacTextMetrics.Measure(step.Description, descStyle, innerW).Height;

        float contentH = StepBadgeHeight + 10f;
        if (titleH > 0f) contentH += titleH + 6f;
        if (descH > 0f) contentH += descH + 14f;
        else contentH += 8f;

        float cardH = CardPaddingTop + contentH + 1f + FooterTopGap + FooterButtonHeight + CardPaddingBottom;
        MacSize cardSize = new(cardW, cardH);

        MacRect target = GetAnimatedTargetBounds();
        MacRect anchor = target.IsEmpty ? viewport : target.Inflate(_spotlightPadding, _spotlightPadding);
        MacPopupPlacement placement = target.IsEmpty ? MacPopupPlacement.Center : step.Placement;

        _popoverRect = PopupPositioner.CalculateBounds(
            anchor,
            cardSize,
            viewport,
            placement,
            offset: 14f,
            margin: 14f);

        SyncLocalizedButtonTexts();

        float footerY = _popoverRect.Bottom - CardPaddingBottom - FooterButtonHeight;
        _footerDividerY = footerY - FooterTopGap;

        float skipW = _skipButton.Measure(new MacSize(110f, FooterButtonHeight)).Width;
        float nextW = _nextButton.Measure(new MacSize(110f, FooterButtonHeight)).Width;
        float backW = _backButton.IsVisible ? _backButton.Measure(new MacSize(110f, FooterButtonHeight)).Width : 0f;

        _skipButton.Arrange(new MacRect(
            _popoverRect.Left + CardPaddingH - 4f,
            footerY,
            skipW,
            FooterButtonHeight));

        float rightEdge = _popoverRect.Right - CardPaddingH;
        _nextButton.Arrange(new MacRect(
            rightEdge - nextW,
            footerY,
            nextW,
            FooterButtonHeight));

        if (_backButton.IsVisible)
        {
            _backButton.Arrange(new MacRect(
                rightEdge - nextW - 8f - backW,
                footerY,
                backW,
                FooterButtonHeight));
        }
    }

    private static void DrawFourRectScrim(IMacCanvas canvas, MacRect viewport, MacRect cutout, MacColor scrimColor)
    {
        var brush = new MacSolidBrush(scrimColor);

        // Top band
        float topH = Math.Max(0f, cutout.Top - viewport.Top);
        if (topH > 0.01f)
            canvas.DrawRect(new MacRect(viewport.Left, viewport.Top, viewport.Width, topH), brush);

        // Bottom band
        float bottomH = Math.Max(0f, viewport.Bottom - cutout.Bottom);
        if (bottomH > 0.01f)
            canvas.DrawRect(new MacRect(viewport.Left, cutout.Bottom, viewport.Width, bottomH), brush);

        // Left band
        float leftW = Math.Max(0f, cutout.Left - viewport.Left);
        if (leftW > 0.01f && cutout.Height > 0.01f)
            canvas.DrawRect(new MacRect(viewport.Left, cutout.Top, leftW, cutout.Height), brush);

        // Right band
        float rightW = Math.Max(0f, viewport.Right - cutout.Right);
        if (rightW > 0.01f && cutout.Height > 0.01f)
            canvas.DrawRect(new MacRect(cutout.Right, cutout.Top, rightW, cutout.Height), brush);
    }

    private void DrawSpotlightRing(IMacCanvas canvas, MacTheme theme, MacRect cutout)
    {
        float pulse = (float)(0.5 + 0.5 * Math.Sin(_pulsePhase));
        float r = _spotlightCornerRadius;

        // Layer 1: Soft outer luminous accent halo
        canvas.DrawRoundRect(
            cutout.Inflate(4.5f, 4.5f),
            new MacCornerRadius(r + 4.5f),
            fill: null,
            stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(0.18 + 0.14 * pulse)),
            strokeWidth: 5.5f,
            squircle: true);

        // Layer 2: Mid accent glow ring
        canvas.DrawRoundRect(
            cutout.Inflate(2f, 2f),
            new MacCornerRadius(r + 2f),
            fill: null,
            stroke: ApplyElementOpacity(theme.AccentLight.WithOpacity(0.42 + 0.22 * pulse)),
            strokeWidth: 2.5f,
            squircle: true);

        // Layer 3: Crisp Apple accent Squircle focus rim
        canvas.DrawRoundRect(
            cutout,
            new MacCornerRadius(r),
            fill: null,
            stroke: ApplyElementOpacity(theme.AccentColor),
            strokeWidth: 2f,
            squircle: true);

        // Layer 4: Subtle inner white specular rim
        MacRect inner = cutout.Deflate(1.25f);
        if (!inner.IsEmpty)
        {
            canvas.DrawRoundRect(
                inner,
                new MacCornerRadius(Math.Max(1f, r - 1.25f)),
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.38)),
                strokeWidth: 0.85f,
                squircle: true);
        }
    }

    private void DrawPopoverCard(IMacCanvas canvas, MacTheme theme, MacTourStep step, MacRect rect)
    {
        float radius = theme.IsLiquidGlass ? 18f : 12f;
        MacCornerRadius corner = new(radius);

        // Floating macOS popover shadow + frosted OverlayGlass surface
        canvas.DrawShadow(rect, corner, theme.PopupShadow, squircle: true);
        canvas.DrawBackdropBlur(rect, corner, theme.OverlayGlass, squircle: true);
        canvas.DrawRoundRect(
            rect,
            corner,
            fill: null,
            stroke: ApplyElementOpacity(theme.OverlayGlass.SpecularBorderColor),
            strokeWidth: theme.OverlayGlass.BorderThickness,
            squircle: true);

        // Specular top glass glint
        if (theme.OverlayGlass.TopSpecularHighlight.HasValue)
        {
            float inset = Math.Min(radius, rect.Width * 0.24f);
            canvas.DrawLine(
                new MacPoint(rect.Left + inset, rect.Top + 0.85f),
                new MacPoint(rect.Right - inset, rect.Top + 0.85f),
                ApplyElementOpacity(theme.OverlayGlass.TopSpecularHighlight.Value),
                1.05f,
                roundCap: true);
        }

        float innerX = rect.Left + CardPaddingH;
        float innerW = Math.Max(60f, rect.Width - CardPaddingH * 2f);
        float y = rect.Top + CardPaddingTop;

        // Step indicator badge ("1 / 3" in en-US, "第 1 / 3 步" in zh-CN) + compact progress dots
        string stepText = MacLocalization.Current.Format(
            "tour.stepCounter",
            _currentStepIndex + 1,
            _steps.Count);

        MacTextStyle badgeStyle = theme.Typography.Caption2 with
        {
            FontSize = 11f,
            Weight = MacFontWeight.SemiBold,
            Color = ApplyElementOpacity(theme.IsDark ? theme.AccentLight : theme.AccentDark),
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        float badgeTextW = (float)Math.Ceiling(MacTextMetrics.MeasureSingleLineWidth(stepText, badgeStyle));
        float badgeW = Math.Max(42f, badgeTextW + 16f);
        MacRect badgeRect = new(innerX, y, badgeW, StepBadgeHeight);

        canvas.DrawRoundRect(
            badgeRect,
            new MacCornerRadius(StepBadgeHeight * 0.5f),
            new MacSolidBrush(ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.13))),
            stroke: ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.38 : 0.24)),
            strokeWidth: 0.75f,
            squircle: false);

        canvas.DrawText(stepText, badgeRect, badgeStyle);

        // Subtle step progress indicator dots aligned on the right of the header row
        if (_steps.Count > 1 && _steps.Count <= 8)
        {
            float dotSize = 5.5f;
            float dotGap = 5f;
            float dotsW = _steps.Count * dotSize + (_steps.Count - 1) * dotGap;
            float dotStartX = innerX + innerW - dotsW;
            float dotY = y + (StepBadgeHeight - dotSize) * 0.5f;

            for (int i = 0; i < _steps.Count; i++)
            {
                bool activeDot = i == _currentStepIndex;
                MacColor dotColor = activeDot
                    ? theme.AccentColor
                    : theme.QuaternaryLabelColor.WithOpacity(theme.IsDark ? 0.30 : 0.22);

                canvas.DrawEllipse(
                    new MacRect(dotStartX + i * (dotSize + dotGap), dotY, dotSize, dotSize),
                    new MacSolidBrush(ApplyElementOpacity(dotColor)));
            }
        }

        y += StepBadgeHeight + 10f;

        // Title
        if (!string.IsNullOrWhiteSpace(step.Title))
        {
            MacTextStyle titleStyle = CreateTitleStyle(theme, ApplyElementOpacity(theme.LabelColor));
            float titleH = MacTextMetrics.Measure(step.Title, titleStyle, innerW).Height;
            canvas.DrawText(step.Title, new MacRect(innerX, y, innerW, titleH + 2f), titleStyle);
            y += titleH + 6f;
        }

        // Description
        if (!string.IsNullOrWhiteSpace(step.Description))
        {
            MacTextStyle descStyle = CreateDescriptionStyle(theme, ApplyElementOpacity(theme.SecondaryLabelColor));
            float maxDescH = Math.Max(16f, _footerDividerY - y - 8f);
            canvas.DrawText(step.Description, new MacRect(innerX, y, innerW, maxDescH), descStyle);
        }

        // Crisp hairline divider above Skip / Back / Next buttons
        canvas.DrawLine(
            new MacPoint(rect.Left + 1f, _footerDividerY),
            new MacPoint(rect.Right - 1f, _footerDividerY),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);
    }

    private static MacTextStyle CreateTitleStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Headline with
        {
            FontSize = 14.5f,
            Weight = MacFontWeight.SemiBold,
            LineHeight = 19f,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    private static MacTextStyle CreateDescriptionStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Subheadline with
        {
            FontSize = 12.5f,
            Weight = MacFontWeight.Regular,
            LineHeight = 17.5f,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Top,
            WordWrap = true,
            Trimming = MacTextTrimming.None
        };

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Dialog;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        MacTourStep? step = CurrentStep;
        if (step != null && !string.IsNullOrWhiteSpace(step.Title))
            return step.Title;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Guided Tour";
    }

    public override string? GetAccessibilityValue()
    {
        MacTourStep? step = CurrentStep;
        if (step == null)
            return null;

        string progress = string.Format(
            CultureInfo.InvariantCulture,
            "Step {0} of {1}",
            _currentStepIndex + 1,
            _steps.Count);

        return !string.IsNullOrWhiteSpace(step.Description)
            ? progress + ": " + step.Description
            : progress;
    }
}
