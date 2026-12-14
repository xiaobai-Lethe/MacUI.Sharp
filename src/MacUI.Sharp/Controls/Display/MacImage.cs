using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Displays a <see cref="MacImageSource"/> with Apple Squircle or circular corner clipping,
/// aspect-ratio stretch modes, and a refined macOS placeholder well when no source is assigned.
/// </summary>
public class MacImage : MacElement
{
    private const float FallbackWidth = 120f;
    private const float FallbackHeight = 90f;

    private MacImageSource? _source;
    private MacImageStretch _stretch = MacImageStretch.Uniform;
    private MacCornerRadius _cornerRadius = MacCornerRadius.Zero;
    private bool _useSquircle = true;
    private MacColor? _placeholderColor;

    // Animated image playback state (GIF / APNG / animated WebP)
    private bool _playAnimation = true;
    private bool _ignoreReduceMotion;
    private bool _triedAnimatedDecode;
    private IMacAnimatedImageDecoder? _lastTriedDecoder;
    private MacAnimatedImageData? _animatedData;
    private MacImageSource?[]? _frameSources;
    private int _currentFrameIndex;
    private double _frameElapsedMs;
    private int _completedLoops;

    public MacImage(MacImageSource? source = null, MacImageStretch stretch = MacImageStretch.Uniform)
    {
        _source = source;
        _stretch = stretch;
        InitializeAnimationState();
    }

    public MacImageSource? Source
    {
        get => _source;
        set
        {
            if (ReferenceEquals(_source, value)) return;
            _source = value;
            InitializeAnimationState();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacImageStretch Stretch
    {
        get => _stretch;
        set
        {
            if (_stretch == value) return;
            _stretch = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacCornerRadius CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (_cornerRadius == value) return;
            _cornerRadius = value;
            InvalidateVisual();
        }
    }

    public bool UseSquircle
    {
        get => _useSquircle;
        set
        {
            if (_useSquircle == value) return;
            _useSquircle = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional fill color rendered when <see cref="Source"/> is <see langword="null"/> or behind
    /// letterboxed/transparent image areas.
    /// </summary>
    public MacColor? PlaceholderColor
    {
        get => _placeholderColor;
        set
        {
            if (_placeholderColor == value) return;
            _placeholderColor = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls whether multi-frame animated images (GIF / APNG / animated WebP) automatically advance frames.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool PlayAnimation
    {
        get => _playAnimation;
        set
        {
            if (_playAnimation == value) return;
            _playAnimation = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/>, allows multi-frame animated image playback to continue even when
    /// <see cref="MacConfig.ReduceMotion"/> is enabled. Defaults to <see langword="false"/> (freezes on frame 0).
    /// </summary>
    public bool IgnoreReduceMotion
    {
        get => _ignoreReduceMotion;
        set
        {
            if (_ignoreReduceMotion == value) return;
            _ignoreReduceMotion = value;
            InvalidateVisual();
        }
    }

    private bool IsMotionReduced => !_ignoreReduceMotion && MacConfig.ReduceMotion;

    /// <summary>
    /// Gets a value indicating whether the current <see cref="Source"/> contains multiple animation frames.
    /// </summary>
    public bool IsAnimated
    {
        get
        {
            EnsureAnimatedDataInitialized();
            return _animatedData != null && _animatedData.FrameCount > 1;
        }
    }

    /// <summary>
    /// Gets the zero-based index of the currently displayed frame (always <c>0</c> for static images or when frozen by reduced motion).
    /// </summary>
    public int CurrentFrameIndex => IsMotionReduced ? 0 : _currentFrameIndex;

    /// <summary>
    /// Gets the total number of frames in the current <see cref="Source"/> (<c>0</c> when no source is assigned).
    /// </summary>
    public int FrameCount
    {
        get
        {
            if (_source == null)
                return 0;

            EnsureAnimatedDataInitialized();
            return _animatedData != null ? _animatedData.FrameCount : 1;
        }
    }

    public override bool HasActiveAnimation =>
        IsVisible && _playAnimation && !IsMotionReduced && IsAnimated && !HasCompletedRepetitions();

    public override double? GetNextAnimationWakeDelaySeconds()
    {
        if (!IsVisible || !_playAnimation || IsMotionReduced || HasCompletedRepetitions())
            return null;

        EnsureAnimatedDataInitialized();
        MacAnimatedImageData? data = _animatedData;
        if (data == null || data.FrameCount <= 1)
            return null;

        int idx = MathHelper.Clamp(_currentFrameIndex, 0, data.FrameCount - 1);
        int durationMs = Math.Max(16, data.Frames[idx].DurationMs);
        double remainingSeconds = (durationMs - _frameElapsedMs) / 1000.0;
        return MathHelper.Clamp(remainingSeconds, 0.01, durationMs / 1000.0);
    }

    /// <summary>
    /// Resets animated image playback back to frame <c>0</c>.
    /// </summary>
    public void ResetAnimation()
    {
        _currentFrameIndex = 0;
        _frameElapsedMs = 0d;
        _completedLoops = 0;
        InvalidateVisual();
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (!IsVisible || !_playAnimation || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0d)
            return;

        if (IsMotionReduced)
        {
            if (_currentFrameIndex != 0 || _frameElapsedMs != 0d)
            {
                _currentFrameIndex = 0;
                _frameElapsedMs = 0d;
                InvalidateVisual();
            }
            return;
        }

        EnsureAnimatedDataInitialized();
        MacAnimatedImageData? data = _animatedData;
        if (data == null || data.FrameCount <= 1 || HasCompletedRepetitions())
            return;

        _frameElapsedMs += deltaTime * 1000.0;
        int frameCount = data.FrameCount;
        bool frameChanged = false;
        int maxSteps = Math.Max(4, frameCount * 2);

        for (int step = 0; step < maxSteps; step++)
        {
            int durationMs = Math.Max(16, data.Frames[_currentFrameIndex].DurationMs);
            if (_frameElapsedMs < durationMs)
                break;

            _frameElapsedMs -= durationMs;
            int nextIndex = _currentFrameIndex + 1;
            if (nextIndex >= frameCount)
            {
                _completedLoops++;
                if (data.RepetitionCount > 0 && _completedLoops >= data.RepetitionCount)
                {
                    _currentFrameIndex = frameCount - 1;
                    _frameElapsedMs = 0d;
                    frameChanged = true;
                    break;
                }

                nextIndex = 0;
            }

            _currentFrameIndex = nextIndex;
            frameChanged = true;
        }

        if (frameChanged)
            InvalidateVisual();
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Image;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_source?.SourceName))
            return _source!.SourceName!;
        return Name ?? string.Empty;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize inner = availableSize.Deflate(Padding);
        bool infW = float.IsInfinity(inner.Width) || float.IsNaN(inner.Width);
        bool infH = float.IsInfinity(inner.Height) || float.IsNaN(inner.Height);

        EnsureAnimatedDataInitialized();
        float natW = 0f;
        float natH = 0f;
        if (_source != null && _source.PixelWidth > 0 && _source.PixelHeight > 0)
        {
            natW = _source.PixelWidth;
            natH = _source.PixelHeight;
        }
        else if (_animatedData != null && _animatedData.FrameCount > 0)
        {
            natW = _animatedData.Frames[0].Width;
            natH = _animatedData.Frames[0].Height;
        }

        if (natW > 0f && natH > 0f)
        {
            MacSize fitted = FitNaturalSize(natW, natH, inner, infW, infH, _stretch);
            return new MacSize(fitted.Width + Padding.Horizontal, fitted.Height + Padding.Vertical);
        }

        float w = infW ? FallbackWidth : inner.Width;
        float h = infH ? FallbackHeight : inner.Height;
        return new MacSize(w + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        bool hasRadius = _cornerRadius.MaxRadius > 0.001f;

        if (_source == null)
        {
            MacColor wellFill = ApplyElementOpacity(
                _placeholderColor ?? (theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.065)
                    : MacColor.FromRgba(0, 0, 0, 0.048)));
            MacColor wellBorder = ApplyElementOpacity(theme.BorderLow);

            if (hasRadius)
            {
                canvas.DrawRoundRect(
                    inner,
                    _cornerRadius,
                    new MacSolidBrush(wellFill),
                    stroke: wellBorder,
                    strokeWidth: 1f,
                    squircle: _useSquircle);
            }
            else
            {
                canvas.DrawRect(inner, new MacSolidBrush(wellFill), stroke: wellBorder, strokeWidth: 1f);
            }

            DrawPlaceholderGlyph(canvas, inner, ApplyElementOpacity(theme.TertiaryLabelColor));
            return;
        }

        if (_placeholderColor.HasValue)
        {
            MacBrush backdrop = new MacSolidBrush(ApplyElementOpacity(_placeholderColor.Value));
            if (hasRadius)
            {
                canvas.DrawRoundRect(inner, _cornerRadius, backdrop, squircle: _useSquircle);
            }
            else
            {
                canvas.DrawRect(inner, backdrop);
            }
        }

        MacImageSource activeSource = ResolveActiveImageSource();
        canvas.DrawImage(
            activeSource,
            inner,
            _stretch,
            EffectiveOpacity,
            hasRadius ? _cornerRadius : (MacCornerRadius?)null,
            _useSquircle);
    }

    private void InitializeAnimationState()
    {
        _animatedData = null;
        _frameSources = null;
        _currentFrameIndex = 0;
        _frameElapsedMs = 0d;
        _completedLoops = 0;
        _triedAnimatedDecode = false;
        _lastTriedDecoder = null;

        EnsureAnimatedDataInitialized();
    }

    private void EnsureAnimatedDataInitialized()
    {
        if (_animatedData != null || _source == null)
            return;

        IMacAnimatedImageDecoder? currentDecoder = MacImageSource.AnimatedDecoder;

        // Negative cache: skip re-probing static sources unless a different AnimatedDecoder was registered later.
        if (_triedAnimatedDecode && ReferenceEquals(_lastTriedDecoder, currentDecoder))
            return;

        _triedAnimatedDecode = true;
        _lastTriedDecoder = currentDecoder;

        if (_source.TryGetAnimatedData(out MacAnimatedImageData? data) && data != null && data.FrameCount > 1)
        {
            _animatedData = data;
            _frameSources = new MacImageSource?[data.FrameCount];
            _currentFrameIndex = MathHelper.Clamp(_currentFrameIndex, 0, data.FrameCount - 1);
        }
    }

    private bool HasCompletedRepetitions()
    {
        MacAnimatedImageData? data = _animatedData;
        return data != null && data.RepetitionCount > 0 && _completedLoops >= data.RepetitionCount;
    }

    private MacImageSource ResolveActiveImageSource()
    {
        EnsureAnimatedDataInitialized();
        MacAnimatedImageData? data = _animatedData;
        if (data == null || data.FrameCount <= 1)
            return _source!;

        int idx = IsMotionReduced ? 0 : MathHelper.Clamp(_currentFrameIndex, 0, data.FrameCount - 1);
        _frameSources ??= new MacImageSource?[data.FrameCount];

        MacImageSource? cached = _frameSources[idx];
        if (cached != null)
            return cached;

        MacAnimatedImageFrame frame = data.Frames[idx];
        string baseName = string.IsNullOrEmpty(_source?.SourceName) ? "animated" : _source!.SourceName!;
        cached = MacImageSource.FromBgraPixels(
            frame.Width,
            frame.Height,
            frame.BgraPixels,
            baseName + "#frame" + idx.ToString(CultureInfo.InvariantCulture));
        _frameSources[idx] = cached;
        return cached;
    }

    private static MacSize FitNaturalSize(
        float natW,
        float natH,
        MacSize available,
        bool infW,
        bool infH,
        MacImageStretch stretch)
    {
        if (infW && infH)
            return new MacSize(natW, natH);

        if (stretch == MacImageStretch.None)
        {
            return new MacSize(
                infW ? natW : Math.Min(natW, available.Width),
                infH ? natH : Math.Min(natH, available.Height));
        }

        if (!infW && !infH)
        {
            if (stretch == MacImageStretch.Fill || stretch == MacImageStretch.UniformToFill)
            {
                return available;
            }

            float scale = Math.Min(available.Width / natW, available.Height / natH);
            return new MacSize(natW * scale, natH * scale);
        }

        if (!infW)
        {
            if (stretch == MacImageStretch.Fill)
                return new MacSize(available.Width, natH);

            float scale = available.Width / natW;
            return new MacSize(available.Width, natH * scale);
        }

        if (stretch == MacImageStretch.Fill)
            return new MacSize(natW, available.Height);

        float scaleH = available.Height / natH;
        return new MacSize(natW * scaleH, available.Height);
    }

    private static void DrawPlaceholderGlyph(IMacCanvas canvas, MacRect rect, MacColor color)
    {
        float glyphSize = Math.Min(30f, Math.Min(rect.Width, rect.Height) * 0.42f);
        if (glyphSize < 10f)
            return;

        float ox = rect.CenterX - (glyphSize * 0.5f);
        float oy = rect.CenterY - (glyphSize * 0.5f);
        float s = glyphSize / 24f;

        float X(float v) => ox + (v * s);
        float Y(float v) => oy + (v * s);

        // Rounded photo frame
        MacRect frame = new(X(3f), Y(4.5f), 18f * s, 15f * s);
        canvas.DrawRoundRect(
            frame,
            new MacCornerRadius(3f * s),
            fill: null,
            stroke: color,
            strokeWidth: Math.Max(1.1f, 1.5f * s),
            squircle: true);

        // Sun circle
        float sunR = 1.6f * s;
        canvas.DrawEllipse(
            new MacRect(X(8.6f) - sunR, Y(9.4f) - sunR, sunR * 2f, sunR * 2f),
            new MacSolidBrush(color));

        // Mountain silhouette ridge
        var ridge = new MacVectorPath();
        ridge.MoveTo(X(5.2f), Y(17.2f));
        ridge.LineTo(X(10.2f), Y(12.2f));
        ridge.LineTo(X(13.4f), Y(15.2f));
        ridge.LineTo(X(16.2f), Y(12.6f));
        ridge.LineTo(X(19.2f), Y(17.2f));
        canvas.DrawPath(ridge, fill: null, stroke: color, strokeWidth: Math.Max(1.1f, 1.5f * s), roundCap: true);
    }
}
