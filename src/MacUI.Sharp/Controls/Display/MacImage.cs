using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Displays a <see cref="MacImageSource"/> with Apple Squircle or circular corner clipping,
/// aspect-ratio stretch modes, asynchronous loading with cancellation and fade-in transitions,
/// O(1)-buffer streaming animated playback (GIF / APNG / animated WebP), and a refined macOS
/// placeholder well when no source is assigned.
/// </summary>
public class MacImage : MacElement
{
    private const float FallbackWidth = 120f;
    private const float FallbackHeight = 90f;
    private const double FadeInDurationSeconds = 0.18;

    private MacImageSource? _source;
    private MacImageStretch _stretch = MacImageStretch.Uniform;
    private MacCornerRadius _cornerRadius = MacCornerRadius.Zero;
    private bool _useSquircle = true;
    private MacColor? _placeholderColor;

    // Async loading & stale-load cancellation guard
    private readonly object _loadLock = new();
    private long _loadVersion;
    private CancellationTokenSource? _activeLoadCts;
    private volatile bool _isLoading;
    private Exception? _loadError;

    // Smooth fade-in state for asynchronously loaded images (~180 ms)
    private bool _fadeInOnLoad = true;
    private float _fadeOpacity = 1f;
    private double _fadeElapsedSeconds = FadeInDurationSeconds;
    private bool _isFadingIn;

    // Animated image playback state (GIF / APNG / animated WebP)
    private bool _playAnimation = true;
    private bool _ignoreReduceMotion;
    private bool _triedAnimatedDecode;
    private IMacAnimatedImageDecoder? _lastTriedDecoder;
    private IMacStreamingAnimatedImageDecoder? _lastTriedStreamingDecoder;
    private IMacStreamingAnimatedImage? _streamingAnimation;
    private byte[]? _streamingBuffer;
    private MacImageSource? _streamingFrameSource;
    private int _streamingDecodedFrameIndex = -1;
    private bool _streamingSessionSuspended;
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

    /// <summary>
    /// Raised on the UI thread (or inline when headless) after an asynchronous load via
    /// <see cref="LoadFromFileAsync"/> or <see cref="LoadFromStreamAsync"/> succeeds and updates <see cref="Source"/>.
    /// </summary>
    public event Action<MacImageSource?>? ImageLoaded;

    /// <summary>
    /// Raised on the UI thread (or inline when headless) when an asynchronous load via
    /// <see cref="LoadFromFileAsync"/> or <see cref="LoadFromStreamAsync"/> fails with a non-cancellation error.
    /// </summary>
    public event Action<Exception>? ImageLoadFailed;

    /// <summary>
    /// Gets a value indicating whether an asynchronous image load is currently in progress.
    /// </summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set => _isLoading = value;
    }

    /// <summary>
    /// Gets the error captured by the most recent failed asynchronous load, or <see langword="null"/> if none.
    /// </summary>
    public Exception? LoadError
    {
        get => Volatile.Read(ref _loadError);
        private set => Volatile.Write(ref _loadError, value);
    }

    /// <summary>
    /// Controls whether asynchronously loaded images smoothly fade in from transparent to opaque (~180 ms).
    /// Automatically bypassed when <see cref="MacConfig.ReduceMotion"/> is enabled or <see cref="MacConfig.AnimationEnabled"/> is <see langword="false"/>.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool FadeInOnLoad
    {
        get => _fadeInOnLoad;
        set
        {
            if (_fadeInOnLoad == value)
                return;

            _fadeInOnLoad = value;
            if (!_fadeInOnLoad && _isFadingIn)
            {
                StopFadeInImmediate();
                InvalidateVisual();
            }
        }
    }

    public MacImageSource? Source
    {
        get => _source;
        set
        {
            if (ReferenceEquals(_source, value))
            {
                bool hadPendingLoad = HasActiveLoad || IsLoading;
                if (hadPendingLoad)
                    CancelActiveLoad(clearLoadingState: true);

                if (hadPendingLoad || LoadError != null || _isFadingIn)
                {
                    LoadError = null;
                    StopFadeInImmediate();
                    InvalidateVisual();
                }
                return;
            }

            CancelActiveLoad(clearLoadingState: true);
            LoadError = null;
            ApplySourceCore(value, startFadeIn: false);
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

    private bool HasActiveLoad
    {
        get
        {
            lock (_loadLock)
                return _activeLoadCts != null;
        }
    }

    private bool HasActiveFadeIn =>
        _isFadingIn && _fadeInOnLoad && !IsMotionReduced && MacConfig.AnimationEnabled;

    /// <summary>
    /// Asynchronously loads an image from <paramref name="path"/> with optional downsampling hints and
    /// cooperative cancellation. Starting a new load, assigning <see cref="Source"/> directly, or detaching
    /// from the visual tree automatically cancels any earlier in-flight load and discards stale results.
    /// </summary>
    public Task LoadFromFileAsync(
        string path,
        int maxDecodeWidth = 0,
        int maxDecodeHeight = 0,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Image path cannot be null or empty.", nameof(path));

        return LoadCoreAsync(
            ct => Task.Run(() => MacImageSource.FromFileAsync(path, maxDecodeWidth, maxDecodeHeight, ct), ct),
            cancellationToken);
    }

    /// <summary>
    /// Asynchronously loads an image from <paramref name="stream"/> with optional downsampling hints and
    /// cooperative cancellation. Starting a new load, assigning <see cref="Source"/> directly, or detaching
    /// from the visual tree automatically cancels any earlier in-flight load and discards stale results.
    /// </summary>
    public Task LoadFromStreamAsync(
        Stream stream,
        string? sourceName = null,
        int maxDecodeWidth = 0,
        int maxDecodeHeight = 0,
        CancellationToken cancellationToken = default)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));

        return LoadCoreAsync(
            ct => MacImageSource.FromStreamAsync(stream, sourceName, maxDecodeWidth, maxDecodeHeight, ct),
            cancellationToken);
    }

    /// <summary>
    /// Deterministically disposes any active <see cref="IMacStreamingAnimatedImage"/> session, releases its
    /// single reusable BGRA buffer, and cancels any in-flight asynchronous load.
    /// The streaming session will automatically re-open if this element is re-attached to a visual tree
    /// or assigned a new <see cref="Source"/>.
    /// </summary>
    public void DisposeStreamingSession()
    {
        CancelActiveLoad(clearLoadingState: true);
        ReleaseStreamingResources();
        _streamingSessionSuspended = true;
    }

    /// <summary>
    /// Gets a value indicating whether the current <see cref="Source"/> contains multiple animation frames.
    /// </summary>
    public bool IsAnimated
    {
        get
        {
            EnsureAnimatedDataInitialized();
            return (_streamingAnimation != null && _streamingAnimation.FrameCount > 1) ||
                   (_animatedData != null && _animatedData.FrameCount > 1);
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
            if (_streamingAnimation != null)
                return _streamingAnimation.FrameCount;
            if (_animatedData != null)
                return _animatedData.FrameCount;
            return 1;
        }
    }

    public override bool HasActiveAnimation =>
        IsVisible &&
        (HasActiveFadeIn ||
         (_playAnimation && !IsMotionReduced && IsAnimated && !HasCompletedRepetitions()));

    public override double? GetNextAnimationWakeDelaySeconds()
    {
        if (!IsVisible)
            return null;

        if (HasActiveFadeIn)
            return 0.0;

        if (!_playAnimation || IsMotionReduced || HasCompletedRepetitions())
            return null;

        EnsureAnimatedDataInitialized();
        int frameCount = GetActiveFrameCount();
        if (frameCount <= 1)
            return null;

        int durationMs = GetFrameDurationMs(_currentFrameIndex);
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
        if (_streamingAnimation != null)
            DecodeStreamingFrame(0);
        InvalidateVisual();
    }

    public override void OnAnimationTick(double deltaTime)
    {
        if (!IsVisible || double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime <= 0d)
            return;

        bool needsVisualInvalidation = false;

        // 1. Advance async-load fade-in opacity (0 -> 1 over ~180 ms).
        if (_isFadingIn)
        {
            if (!_fadeInOnLoad || IsMotionReduced || !MacConfig.AnimationEnabled)
            {
                StopFadeInImmediate();
                needsVisualInvalidation = true;
            }
            else
            {
                _fadeElapsedSeconds += deltaTime;
                if (_fadeElapsedSeconds >= FadeInDurationSeconds)
                {
                    StopFadeInImmediate();
                }
                else
                {
                    double progress = _fadeElapsedSeconds / FadeInDurationSeconds;
                    _fadeOpacity = MathHelper.Clamp(
                        (float)EasingCurves.Evaluate(progress, MacEasingType.EaseOutCubic),
                        0f,
                        1f);
                }

                needsVisualInvalidation = true;
            }
        }

        // 2. Advance multi-frame animated image playback (streaming or buffered).
        if (_playAnimation)
        {
            if (IsMotionReduced)
            {
                if (_currentFrameIndex != 0 ||
                    _frameElapsedMs != 0d ||
                    (_streamingAnimation != null && _streamingDecodedFrameIndex != 0))
                {
                    _currentFrameIndex = 0;
                    _frameElapsedMs = 0d;
                    if (_streamingAnimation != null)
                        DecodeStreamingFrame(0);
                    needsVisualInvalidation = true;
                }
            }
            else
            {
                EnsureAnimatedDataInitialized();
                int frameCount = GetActiveFrameCount();
                if (frameCount > 1 && !HasCompletedRepetitions())
                {
                    _frameElapsedMs += deltaTime * 1000.0;
                    bool frameChanged = false;
                    int repetitionCount = GetRepetitionCount();
                    int maxSteps = Math.Max(4, frameCount * 2);

                    for (int step = 0; step < maxSteps; step++)
                    {
                        int durationMs = GetFrameDurationMs(_currentFrameIndex);
                        if (_frameElapsedMs < durationMs)
                            break;

                        _frameElapsedMs -= durationMs;
                        int nextIndex = _currentFrameIndex + 1;
                        if (nextIndex >= frameCount)
                        {
                            _completedLoops++;
                            if (repetitionCount > 0 && _completedLoops >= repetitionCount)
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
                    {
                        if (_streamingAnimation != null)
                            DecodeStreamingFrame(_currentFrameIndex);
                        needsVisualInvalidation = true;
                    }
                }
            }
        }

        if (needsVisualInvalidation)
            InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree()
    {
        base.OnAttachedToVisualTree();

        if (_streamingSessionSuspended)
        {
            _streamingSessionSuspended = false;
            if (_source != null && _streamingAnimation == null && _animatedData == null)
            {
                _triedAnimatedDecode = false;
                _lastTriedDecoder = null;
                _lastTriedStreamingDecoder = null;
                EnsureAnimatedDataInitialized();
                if (_streamingAnimation != null || _animatedData != null)
                    InvalidateVisual();
            }
        }
        else if (_source != null && _streamingAnimation == null && _animatedData == null)
        {
            EnsureAnimatedDataInitialized();
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        DisposeStreamingSession();
        if (_isFadingIn)
            StopFadeInImmediate();
        base.OnDetachedFromVisualTree();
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
        else if (_streamingAnimation != null && _streamingAnimation.Width > 0 && _streamingAnimation.Height > 0)
        {
            natW = _streamingAnimation.Width;
            natH = _streamingAnimation.Height;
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
        float effectiveFade = (_isFadingIn && (!_fadeInOnLoad || IsMotionReduced || !MacConfig.AnimationEnabled))
            ? 1f
            : _fadeOpacity;
        float drawOpacity = MathHelper.Clamp(EffectiveOpacity * effectiveFade, 0f, 1f);

        canvas.DrawImage(
            activeSource,
            inner,
            _stretch,
            drawOpacity,
            hasRadius ? _cornerRadius : (MacCornerRadius?)null,
            _useSquircle);
    }

    private async Task LoadCoreAsync(
        Func<CancellationToken, Task<MacImageSource>> loader,
        CancellationToken cancellationToken)
    {
        BeginLoad(cancellationToken, out long version, out CancellationTokenSource linkedCts);
        CancellationToken linkedToken = linkedCts.Token;

        try
        {
            if (cancellationToken.IsCancellationRequested)
            {
                await TryInvokeOnUiOrDirectAsync(() =>
                {
                    if (IsCurrentLoadVersion(version))
                    {
                        IsLoading = false;
                        InvalidateVisual();
                    }
                }).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }

            await TryInvokeOnUiOrDirectAsync(() =>
            {
                if (IsCurrentLoadVersion(version))
                {
                    IsLoading = true;
                    LoadError = null;
                    InvalidateVisual();
                }
            }).ConfigureAwait(false);

            if (!IsCurrentLoadVersion(version) || linkedToken.IsCancellationRequested)
            {
                if (cancellationToken.IsCancellationRequested)
                    cancellationToken.ThrowIfCancellationRequested();
                return;
            }

            MacImageSource? loaded = null;
            Exception? loadException = null;
            try
            {
                loaded = await loader(linkedToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    await TryInvokeOnUiOrDirectAsync(() =>
                    {
                        if (IsCurrentLoadVersion(version))
                        {
                            IsLoading = false;
                            InvalidateVisual();
                        }
                    }).ConfigureAwait(false);
                    throw;
                }

                // Superseded by a newer load, direct Source assignment, or visual-tree detach.
                return;
            }
            catch (Exception ex)
            {
                if (!IsCurrentLoadVersion(version) || linkedToken.IsCancellationRequested)
                {
                    if (cancellationToken.IsCancellationRequested)
                        throw new OperationCanceledException(cancellationToken);
                    return;
                }

                loadException = ex;
            }

            if (loadException != null)
            {
                await TryInvokeOnUiOrDirectAsync(() =>
                {
                    if (!IsCurrentLoadVersion(version) || linkedToken.IsCancellationRequested)
                        return;

                    IsLoading = false;
                    LoadError = loadException;
                    InvalidateVisual();
                    ImageLoadFailed?.Invoke(loadException);
                }).ConfigureAwait(false);
                return;
            }

            if (!IsCurrentLoadVersion(version) || linkedToken.IsCancellationRequested)
            {
                if (cancellationToken.IsCancellationRequested)
                    cancellationToken.ThrowIfCancellationRequested();
                return;
            }

            bool applied = false;
            await TryInvokeOnUiOrDirectAsync(() =>
            {
                if (!IsCurrentLoadVersion(version) || linkedToken.IsCancellationRequested)
                    return;

                applied = true;
                IsLoading = false;
                LoadError = null;
                ApplySourceCore(loaded, startFadeIn: true);
                ImageLoaded?.Invoke(loaded);
            }).ConfigureAwait(false);

            if (!applied && cancellationToken.IsCancellationRequested)
                cancellationToken.ThrowIfCancellationRequested();
        }
        finally
        {
            lock (_loadLock)
            {
                if (ReferenceEquals(_activeLoadCts, linkedCts))
                    _activeLoadCts = null;
            }

            linkedCts.Dispose();
        }
    }

    private void BeginLoad(
        CancellationToken callerToken,
        out long version,
        out CancellationTokenSource linkedCts)
    {
        CancellationTokenSource? previousCts;
        lock (_loadLock)
        {
            version = ++_loadVersion;
            previousCts = _activeLoadCts;
            linkedCts = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
            _activeLoadCts = linkedCts;
        }

        TryCancelCts(previousCts);
    }

    private void CancelActiveLoad(bool clearLoadingState)
    {
        CancellationTokenSource? ctsToCancel;
        lock (_loadLock)
        {
            _loadVersion++;
            ctsToCancel = _activeLoadCts;
            _activeLoadCts = null;
        }

        TryCancelCts(ctsToCancel);
        if (clearLoadingState)
            IsLoading = false;
    }

    private bool IsCurrentLoadVersion(long version)
    {
        lock (_loadLock)
            return _loadVersion == version;
    }

    private static void TryCancelCts(CancellationTokenSource? cts)
    {
        if (cts == null)
            return;

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed by completing load task.
        }
    }

    private static async Task TryInvokeOnUiOrDirectAsync(Action action)
    {
        if (MacDispatcher.IsBound && !MacDispatcher.CheckAccess())
        {
            try
            {
                await MacDispatcher.InvokeAsync(action).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Bound platform host shut down before the marshaled UI callback could run.
            }

            return;
        }

        action();
    }

    private void ApplySourceCore(MacImageSource? value, bool startFadeIn)
    {
        ReleaseStreamingResources();
        _streamingSessionSuspended = false;
        _source = value;

        if (startFadeIn && _source != null && _fadeInOnLoad && !IsMotionReduced && MacConfig.AnimationEnabled)
        {
            _fadeOpacity = 0f;
            _fadeElapsedSeconds = 0.0;
            _isFadingIn = true;
        }
        else
        {
            StopFadeInImmediate();
        }

        InitializeAnimationState();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void StopFadeInImmediate()
    {
        _fadeOpacity = 1f;
        _fadeElapsedSeconds = FadeInDurationSeconds;
        _isFadingIn = false;
    }

    private void ReleaseStreamingResources()
    {
        IMacStreamingAnimatedImage? anim = _streamingAnimation;
        _streamingAnimation = null;
        _streamingBuffer = null;
        _streamingFrameSource = null;
        _streamingDecodedFrameIndex = -1;

        if (anim != null)
        {
            try
            {
                anim.Dispose();
            }
            catch
            {
                // Ensure teardown remains resilient even if a custom streaming decoder throws during Dispose.
            }
        }
    }

    private void InitializeAnimationState()
    {
        ReleaseStreamingResources();
        _animatedData = null;
        _frameSources = null;
        _currentFrameIndex = 0;
        _frameElapsedMs = 0d;
        _completedLoops = 0;
        _triedAnimatedDecode = false;
        _lastTriedDecoder = null;
        _lastTriedStreamingDecoder = null;

        EnsureAnimatedDataInitialized();
    }

    private void EnsureAnimatedDataInitialized()
    {
        if (_streamingAnimation != null || _animatedData != null || _source == null || _streamingSessionSuspended)
            return;

        // Honor explicitly pre-provided AnimatedData without re-opening a streaming decoder.
        if (_source.AnimatedData != null && _source.AnimatedData.FrameCount > 1)
        {
            _animatedData = _source.AnimatedData;
            _frameSources = new MacImageSource?[_animatedData.FrameCount];
            _currentFrameIndex = MathHelper.Clamp(_currentFrameIndex, 0, _animatedData.FrameCount - 1);
            return;
        }

        IMacAnimatedImageDecoder? currentDecoder = MacImageSource.AnimatedDecoder;
        IMacStreamingAnimatedImageDecoder? currentStreamingDecoder = MacImageSource.StreamingAnimatedDecoder;

        // Negative cache: skip re-probing static sources unless a different decoder was registered later.
        if (_triedAnimatedDecode &&
            ReferenceEquals(_lastTriedDecoder, currentDecoder) &&
            ReferenceEquals(_lastTriedStreamingDecoder, currentStreamingDecoder))
        {
            return;
        }

        _triedAnimatedDecode = true;
        _lastTriedDecoder = currentDecoder;
        _lastTriedStreamingDecoder = currentStreamingDecoder;

        // Prefer O(1)-buffer streaming animated playback when a streaming decoder is available.
        if (TryInitializeStreamingSession(_source))
            return;

        // Fallback cleanly to buffered multi-frame animation data.
        if (_source.TryGetAnimatedData(out MacAnimatedImageData? data) && data != null && data.FrameCount > 1)
        {
            _animatedData = data;
            _frameSources = new MacImageSource?[data.FrameCount];
            _currentFrameIndex = MathHelper.Clamp(_currentFrameIndex, 0, data.FrameCount - 1);
        }
    }

    private bool TryInitializeStreamingSession(MacImageSource source)
    {
        if (!source.TryOpenStreamingAnimation(out IMacStreamingAnimatedImage? streamAnim) || streamAnim == null)
            return false;

        bool ownershipTransferred = false;
        try
        {
            int frameCount = streamAnim.FrameCount;
            int width = streamAnim.Width;
            int height = streamAnim.Height;
            long byteCountLong = (long)width * height * 4L;
            if (frameCount <= 1 || width <= 0 || height <= 0 || byteCountLong <= 0 || byteCountLong > int.MaxValue)
                return false;

            byte[] buffer = new byte[(int)byteCountLong];
            int targetFrameIndex = IsMotionReduced
                ? 0
                : MathHelper.Clamp(_currentFrameIndex, 0, frameCount - 1);

            if (!streamAnim.TryCopyFrameBgra(targetFrameIndex, buffer))
            {
                if (targetFrameIndex == 0 || !streamAnim.TryCopyFrameBgra(0, buffer))
                    return false;
                targetFrameIndex = 0;
            }

            MacImageSource frameSource = MacImageSource.FromMutableBgraBuffer(
                width,
                height,
                buffer,
                source.SourceName);

            _streamingAnimation = streamAnim;
            _streamingBuffer = buffer;
            _streamingFrameSource = frameSource;
            _currentFrameIndex = targetFrameIndex;
            _streamingDecodedFrameIndex = targetFrameIndex;
            ownershipTransferred = true;
            return true;
        }
        finally
        {
            if (!ownershipTransferred)
            {
                try
                {
                    streamAnim.Dispose();
                }
                catch
                {
                    // Guard against failing custom streaming decoder cleanup.
                }
            }
        }
    }

    private void DecodeStreamingFrame(int frameIndex)
    {
        IMacStreamingAnimatedImage? streamAnim = _streamingAnimation;
        byte[]? buffer = _streamingBuffer;
        MacImageSource? frameSource = _streamingFrameSource;
        if (streamAnim == null || buffer == null || frameSource == null || streamAnim.FrameCount <= 0)
            return;

        int idx = MathHelper.Clamp(frameIndex, 0, streamAnim.FrameCount - 1);
        if (_streamingDecodedFrameIndex == idx)
            return;

        if (streamAnim.TryCopyFrameBgra(idx, buffer))
        {
            _streamingDecodedFrameIndex = idx;
            frameSource.NotifyPixelsChanged();
        }
    }

    private int GetActiveFrameCount()
    {
        if (_streamingAnimation != null)
            return _streamingAnimation.FrameCount;
        if (_animatedData != null)
            return _animatedData.FrameCount;
        return 0;
    }

    private int GetRepetitionCount()
    {
        if (_streamingAnimation != null)
            return _streamingAnimation.RepetitionCount;
        if (_animatedData != null)
            return _animatedData.RepetitionCount;
        return 0;
    }

    private int GetFrameDurationMs(int frameIndex)
    {
        if (_streamingAnimation != null && _streamingAnimation.FrameCount > 0)
        {
            int idx = MathHelper.Clamp(frameIndex, 0, _streamingAnimation.FrameCount - 1);
            return Math.Max(16, _streamingAnimation.GetFrameDurationMs(idx));
        }

        if (_animatedData != null && _animatedData.FrameCount > 0)
        {
            int idx = MathHelper.Clamp(frameIndex, 0, _animatedData.FrameCount - 1);
            return Math.Max(16, _animatedData.Frames[idx].DurationMs);
        }

        return 100;
    }

    private bool HasCompletedRepetitions()
    {
        int repetitionCount = GetRepetitionCount();
        return repetitionCount > 0 && _completedLoops >= repetitionCount;
    }

    private MacImageSource ResolveActiveImageSource()
    {
        EnsureAnimatedDataInitialized();

        if (_streamingAnimation != null && _streamingFrameSource != null && _streamingAnimation.FrameCount > 1)
        {
            int idx = IsMotionReduced
                ? 0
                : MathHelper.Clamp(_currentFrameIndex, 0, _streamingAnimation.FrameCount - 1);
            if (_streamingDecodedFrameIndex != idx)
                DecodeStreamingFrame(idx);

            return _streamingFrameSource;
        }

        MacAnimatedImageData? data = _animatedData;
        if (data == null || data.FrameCount <= 1)
            return _source!;

        int frameIdx = IsMotionReduced ? 0 : MathHelper.Clamp(_currentFrameIndex, 0, data.FrameCount - 1);
        _frameSources ??= new MacImageSource?[data.FrameCount];

        MacImageSource? cached = _frameSources[frameIdx];
        if (cached != null)
            return cached;

        MacAnimatedImageFrame frame = data.Frames[frameIdx];
        string baseName = string.IsNullOrEmpty(_source?.SourceName) ? "animated" : _source!.SourceName!;
        cached = MacImageSource.FromBgraPixels(
            frame.Width,
            frame.Height,
            frame.BgraPixels,
            baseName + "#frame" + frameIdx.ToString(CultureInfo.InvariantCulture));
        _frameSources[frameIdx] = cached;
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
