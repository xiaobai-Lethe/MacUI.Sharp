using System.Diagnostics;
#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Hardware-accelerated X11 surface presenter supporting both EGL (<c>libEGL.so.1</c>) and
/// modern GLX 1.3+ (<c>libGL.so.1</c>, preferring <c>glXChooseFBConfig</c> and
/// <c>glXCreateContextAttribsARB</c> with OpenGL 3.3 robustness and automatic legacy fallback)
/// with an Avalonia-style persistent GPU offscreen backing layer, ref-counted shared
/// <c>EGLDisplay</c>, native X11 visual-ID matching, thread-affinity guards, dynamic VSync
/// switching, pooled canvas reuse, GPU driver blacklist enforcement, and bounded self-healing
/// context-loss recovery with transparent fallback signaling to <see cref="X11SoftwarePresenter"/>.
/// </summary>
public sealed class X11GlxEglPresenter : ISurfacePresenter, IRetainedSurfaceCapability
{
    // GLX attribute boolean/terminator helpers & supplementary EGL error codes
    private const int GLX_TRUE = 1;
    private const int GLX_NONE_ATTR = 0;
    private const int EGL_NOT_INITIALIZED = 0x3001;
    private const int EGL_BAD_DISPLAY = 0x3008;

    // Bounded self-healing recovery budget: up to 3 rebuilds per 10-second monotonic window.
    private const int MaxRecoveryAttemptsPerWindow = 3;
    private const double RecoveryWindowSeconds = 10.0;
    private static readonly long RecoveryWindowTicks =
        Stopwatch.Frequency > 0
            ? (long)(Stopwatch.Frequency * RecoveryWindowSeconds)
            : TimeSpan.TicksPerSecond * 10L;

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr GlGetStringDelegate(uint name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void GlXSwapIntervalExtDelegate(IntPtr display, IntPtr drawable, int interval);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GlXSwapIntervalMesaDelegate(uint interval);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GlXSwapIntervalSgiDelegate(int interval);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr GlXCreateContextAttribsArbDelegate(
        IntPtr display,
        IntPtr fbConfig,
        IntPtr shareContext,
        int direct,
        int[] attribList);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate uint GlGetGraphicsResetStatusDelegate();

    // Static GC-pinned delegate for scoped Xlib XSetErrorHandler calls on net48.
    private static readonly X11Native.XErrorHandlerDelegate s_scopedX11ErrorHandler = OnScopedX11Error;
#endif

    private sealed class EglDisplayRef
    {
        public IntPtr EglDisplay;
        public int Major;
        public int Minor;
        public int RefCount;
    }

    private readonly struct EglContextResources
    {
        public readonly IntPtr EglDisplay;
        public readonly bool AcquiredNewDisplayRef;
        public readonly int EglMajor;
        public readonly int EglMinor;
        public readonly IntPtr EglSurface;
        public readonly IntPtr EglContext;
#if NET8_0_OR_GREATER
        public readonly IntPtr GlGetGraphicsResetStatusProc;
#else
        public readonly GlGetGraphicsResetStatusDelegate? GlGetGraphicsResetStatus;
#endif
        public readonly GRGlInterface GlInterface;
        public readonly SkiaSurfaceHost SurfaceHost;
        public readonly string Description;

        public EglContextResources(
            IntPtr eglDisplay,
            bool acquiredNewDisplayRef,
            int eglMajor,
            int eglMinor,
            IntPtr eglSurface,
            IntPtr eglContext,
#if NET8_0_OR_GREATER
            IntPtr glGetGraphicsResetStatusProc,
#else
            GlGetGraphicsResetStatusDelegate? glGetGraphicsResetStatus,
#endif
            GRGlInterface glInterface,
            SkiaSurfaceHost surfaceHost,
            string description)
        {
            EglDisplay = eglDisplay;
            AcquiredNewDisplayRef = acquiredNewDisplayRef;
            EglMajor = eglMajor;
            EglMinor = eglMinor;
            EglSurface = eglSurface;
            EglContext = eglContext;
#if NET8_0_OR_GREATER
            GlGetGraphicsResetStatusProc = glGetGraphicsResetStatusProc;
#else
            GlGetGraphicsResetStatus = glGetGraphicsResetStatus;
#endif
            GlInterface = glInterface;
            SurfaceHost = surfaceHost;
            Description = description;
        }
    }

    private readonly struct GlxContextResources
    {
        public readonly IntPtr GlxContext;
#if NET8_0_OR_GREATER
        public readonly IntPtr GlxSwapIntervalExtProc;
        public readonly IntPtr GlxSwapIntervalMesaProc;
        public readonly IntPtr GlxSwapIntervalSgiProc;
        public readonly IntPtr GlGetGraphicsResetStatusProc;
#else
        public readonly GlXSwapIntervalExtDelegate? GlxSwapIntervalExt;
        public readonly GlXSwapIntervalMesaDelegate? GlxSwapIntervalMesa;
        public readonly GlXSwapIntervalSgiDelegate? GlxSwapIntervalSgi;
        public readonly GlGetGraphicsResetStatusDelegate? GlGetGraphicsResetStatus;
#endif
        public readonly GRGlInterface GlInterface;
        public readonly SkiaSurfaceHost SurfaceHost;
        public readonly string Description;

        public GlxContextResources(
            IntPtr glxContext,
#if NET8_0_OR_GREATER
            IntPtr glxSwapIntervalExtProc,
            IntPtr glxSwapIntervalMesaProc,
            IntPtr glxSwapIntervalSgiProc,
            IntPtr glGetGraphicsResetStatusProc,
#else
            GlXSwapIntervalExtDelegate? glxSwapIntervalExt,
            GlXSwapIntervalMesaDelegate? glxSwapIntervalMesa,
            GlXSwapIntervalSgiDelegate? glxSwapIntervalSgi,
            GlGetGraphicsResetStatusDelegate? glGetGraphicsResetStatus,
#endif
            GRGlInterface glInterface,
            SkiaSurfaceHost surfaceHost,
            string description)
        {
            GlxContext = glxContext;
#if NET8_0_OR_GREATER
            GlxSwapIntervalExtProc = glxSwapIntervalExtProc;
            GlxSwapIntervalMesaProc = glxSwapIntervalMesaProc;
            GlxSwapIntervalSgiProc = glxSwapIntervalSgiProc;
            GlGetGraphicsResetStatusProc = glGetGraphicsResetStatusProc;
#else
            GlxSwapIntervalExt = glxSwapIntervalExt;
            GlxSwapIntervalMesa = glxSwapIntervalMesa;
            GlxSwapIntervalSgi = glxSwapIntervalSgi;
            GlGetGraphicsResetStatus = glGetGraphicsResetStatus;
#endif
            GlInterface = glInterface;
            SurfaceHost = surfaceHost;
            Description = description;
        }
    }

    private static readonly object s_eglDisplayLock = new();
    private static readonly Dictionary<IntPtr, EglDisplayRef> s_eglDisplays = new();
    private static readonly object s_scopedX11ErrorLock = new();
    private static volatile bool s_scopedX11ErrorOccurred;

    private readonly int _ownerThreadId;
    private readonly RenderBackendType _backendType;
    private readonly IntPtr _x11Display;
    private readonly int _x11Screen;
    private readonly IntPtr _x11Window;
    private readonly IntPtr _targetVisualId;
    private readonly bool _hasVisualInfoSnapshot;
    private readonly X11Native.XVisualInfo _visualInfoSnapshot;
    private readonly bool _requiresPerPixelAlpha;
    private readonly bool _enableDriverBlacklist;
    private readonly string[] _additionalBlacklistedRenderers;
    private readonly long[] _recoveryAttemptTimestamps = new long[MaxRecoveryAttemptsPerWindow];

    private IntPtr _eglDisplay;
    private bool _eglDisplayRefAcquired;
    private int _eglMajor;
    private int _eglMinor;
    private IntPtr _eglSurface;
    private IntPtr _eglContext;
    private IntPtr _glxContext;
#if NET8_0_OR_GREATER
    private IntPtr _glxSwapIntervalExtProc;
    private IntPtr _glxSwapIntervalMesaProc;
    private IntPtr _glxSwapIntervalSgiProc;
    private IntPtr _glGetGraphicsResetStatusProc;
#else
    private GlXSwapIntervalExtDelegate? _glxSwapIntervalExt;
    private GlXSwapIntervalMesaDelegate? _glxSwapIntervalMesa;
    private GlXSwapIntervalSgiDelegate? _glxSwapIntervalSgi;
    private GlGetGraphicsResetStatusDelegate? _glGetGraphicsResetStatus;
#endif
    private GRGlInterface? _glInterface;
    private SkiaSurfaceHost? _surfaceHost;

    private int _recoveryAttemptCount;
    private int _width;
    private int _height;
    private volatile int _desiredPerformanceMode;
    private MacPerformanceMode _appliedPerformanceMode;
    private volatile bool _hasDesiredVsync;
    private volatile bool _desiredVsyncEnabled;
    private bool? _appliedVsyncEnabled;
    private int _pendingIdlePurge;
    private SkiaMacCanvas? _activeCanvas;
    private volatile bool _needsSurfaceReset;
    private bool _isRecovering;
    private bool _unrecoverableEventRaised;
    private int _disposeRequested;
    private int _teardownCompleted;
    private volatile bool _disposed;

    private X11GlxEglPresenter(
        IntPtr x11Display,
        int x11Screen,
        IntPtr x11Window,
        IntPtr targetVisualId,
        EglContextResources resources,
        bool requiresPerPixelAlpha,
        bool enableDriverBlacklist,
        string[] additionalBlacklistedRenderers,
        MacPerformanceMode performanceMode,
        int width,
        int height)
    {
        _ownerThreadId = Environment.CurrentManagedThreadId;
        _backendType = RenderBackendType.Egl;
        _x11Display = x11Display;
        _x11Screen = x11Screen;
        _x11Window = x11Window;
        _targetVisualId = targetVisualId;
        _requiresPerPixelAlpha = requiresPerPixelAlpha;
        _enableDriverBlacklist = enableDriverBlacklist;
        _additionalBlacklistedRenderers = additionalBlacklistedRenderers;
        _desiredPerformanceMode = (int)performanceMode;
        RendererDescription = resources.Description;
        ApplyEglResources(resources, width, height, performanceMode);
    }

    private X11GlxEglPresenter(
        IntPtr x11Display,
        int x11Screen,
        IntPtr x11Window,
        IntPtr targetVisualId,
        bool hasVisualInfoSnapshot,
        X11Native.XVisualInfo visualInfoSnapshot,
        GlxContextResources resources,
        bool requiresPerPixelAlpha,
        bool enableDriverBlacklist,
        string[] additionalBlacklistedRenderers,
        MacPerformanceMode performanceMode,
        int width,
        int height)
    {
        _ownerThreadId = Environment.CurrentManagedThreadId;
        _backendType = RenderBackendType.Glx;
        _x11Display = x11Display;
        _x11Screen = x11Screen;
        _x11Window = x11Window;
        _targetVisualId = targetVisualId;
        _hasVisualInfoSnapshot = hasVisualInfoSnapshot;
        _visualInfoSnapshot = visualInfoSnapshot;
        _requiresPerPixelAlpha = requiresPerPixelAlpha;
        _enableDriverBlacklist = enableDriverBlacklist;
        _additionalBlacklistedRenderers = additionalBlacklistedRenderers;
        _desiredPerformanceMode = (int)performanceMode;
        RendererDescription = resources.Description;
        ApplyGlxResources(resources, width, height, performanceMode);
    }

    public RenderBackendType BackendType => _backendType;
    public string RendererDescription { get; private set; }

    /// <summary>
    /// Gets the total number of successful in-place self-healing EGL/GLX GPU context recoveries
    /// performed by this presenter instance.
    /// </summary>
    public int DeviceResetCount { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the EGL/GLX graphics context is currently lost.
    /// Cleared automatically when bounded self-healing recovery succeeds; remains <see langword="true"/>
    /// after an unrecoverable failure so the host can switch cleanly to <see cref="X11SoftwarePresenter"/>.
    /// </summary>
    public bool IsContextLost { get; private set; }

    /// <summary>
    /// Gets the diagnostic message for the most recent EGL/GLX graphics error or context recovery observed, if any.
    /// </summary>
    public string? LastGraphicsError { get; private set; }

    /// <summary>
    /// Raised after a lost EGL/GLX GPU context and its <see cref="SkiaSurfaceHost"/> are rebuilt in place.
    /// </summary>
    public event Action<string>? DeviceLossRecovered;

    /// <summary>
    /// Raised when EGL/GLX context or surface loss cannot be recovered (or exceeds the bounded
    /// recovery budget), allowing the host window to transition cleanly to <see cref="X11SoftwarePresenter"/>.
    /// </summary>
    public event Action<string>? UnrecoverableDeviceLoss;

    /// <summary>
    /// Gets a value indicating whether the underlying EGL/GLX surface or context entered an unrecoverable
    /// lost state requiring presenter recreation or CPU fallback to <see cref="X11SoftwarePresenter"/>.
    /// </summary>
    public bool NeedsSurfaceReset =>
        _needsSurfaceReset ||
        IsContextLost ||
        (!_disposed && (_surfaceHost == null || _surfaceHost.IsGpuContextLost));

    /// <inheritdoc />
    public bool SupportsPreservedBackBuffer =>
        !_disposed && !NeedsSurfaceReset && _surfaceHost != null && _surfaceHost.SupportsPreservedBackBuffer;

    /// <inheritdoc />
    public bool IsRetainedGpuLayerActive =>
        !_disposed && !NeedsSurfaceReset && _surfaceHost != null && _surfaceHost.IsRetainedGpuLayerActive;

    /// <inheritdoc />
    public long GpuResourceCacheBytes =>
        _disposed || NeedsSurfaceReset || _surfaceHost == null ? 0L : _surfaceHost.GpuResourceCacheBytes;

    /// <summary>
    /// Evaluates whether an EGL error code (from <c>eglGetError</c>) or an OpenGL robustness reset status
    /// (from <c>glGetGraphicsResetStatusARB</c> / <c>glGetGraphicsResetStatus</c>) indicates a recoverable
    /// GPU context or surface loss (<see cref="X11Native.EGL_CONTEXT_LOST"/>, <see cref="X11Native.EGL_BAD_SURFACE"/>,
    /// <see cref="X11Native.EGL_BAD_CONTEXT"/>, <see cref="X11Native.GL_GUILTY_CONTEXT_RESET_ARB"/>,
    /// <see cref="X11Native.GL_INNOCENT_CONTEXT_RESET_ARB"/>, or <see cref="X11Native.GL_UNKNOWN_CONTEXT_RESET_ARB"/>)
    /// that warrants bounded self-healing reconstruction.
    /// </summary>
    public static bool IsRecoverableContextError(int eglError, uint glResetStatus) =>
        IsRecoverableEglError(eglError) || IsGraphicsResetStatus(glResetStatus);

    public static (X11GlxEglPresenter? Presenter, string Description, string? FailureReason) TryCreateEgl(
        IntPtr display,
        IntPtr window,
        int width,
        int height,
        MacPlatformOptions options,
        IntPtr visualId = default,
        int detectedDisplayHz = 60,
        bool requiresPerPixelAlpha = false)
    {
        if (!PlatformInfo.IsLinux)
            return (null, string.Empty, "X11 EGL is only supported on Linux.");

        if (display == IntPtr.Zero || window == IntPtr.Zero)
            return (null, string.Empty, "X11 display or window handle is null.");

        options ??= new MacPlatformOptions();

        int safeW = Math.Max(1, width);
        int safeH = Math.Max(1, height);
        int safeDisplayHz = detectedDisplayHz >= 24 && detectedDisplayHz <= 1000 ? detectedDisplayHz : 60;
        int screen = X11Native.XDefaultScreen(display);
        IntPtr resolvedVisualId = ResolveWindowVisualId(display, window, visualId);
        string[] additionalBlacklisted = SnapshotAdditionalBlacklistedRenderers(options.AdditionalBlacklistedRenderers);

        var (resources, failureReason, _) = TryInitializeEglResources(
            display,
            window,
            resolvedVisualId,
            safeW,
            safeH,
            requiresPerPixelAlpha,
            options.EnableDriverBlacklist,
            additionalBlacklisted,
            options.PerformanceMode,
            existingEglDisplay: IntPtr.Zero,
            existingEglMajor: 0,
            existingEglMinor: 0);

        if (!resources.HasValue)
            return (null, string.Empty, failureReason);

        EglContextResources initialized = resources.Value;
        var presenter = new X11GlxEglPresenter(
            display,
            screen,
            window,
            resolvedVisualId,
            initialized,
            requiresPerPixelAlpha,
            options.EnableDriverBlacklist,
            additionalBlacklisted,
            options.PerformanceMode,
            safeW,
            safeH);

        int normalizedFps = MacPerformancePolicy.NormalizeTargetFps(options.TargetFps);
        MacFrameRateLimitMode initialFpsMode =
            options.FrameRateMode == MacFrameRateLimitMode.AutoVSync && normalizedFps > 0
                ? MacFrameRateLimitMode.FixedCap
                : options.FrameRateMode;
        bool initialVSync = MacPerformancePolicy.ShouldEnableVSync(
            options.PerformanceMode,
            initialFpsMode,
            normalizedFps,
            detectedDisplayHz: safeDisplayHz);
        presenter.SetVSyncEnabled(initialVSync);

        return (presenter, initialized.Description, null);
    }

    public static (X11GlxEglPresenter? Presenter, string Description, string? FailureReason) TryCreateGlx(
        IntPtr display,
        IntPtr window,
        IntPtr visualInfo,
        int width,
        int height,
        MacPlatformOptions options,
        int detectedDisplayHz = 60,
        bool requiresPerPixelAlpha = false)
    {
        if (!PlatformInfo.IsLinux)
            return (null, string.Empty, "X11 GLX is only supported on Linux.");

        if (display == IntPtr.Zero || window == IntPtr.Zero)
            return (null, string.Empty, "X11 display or window handle is null.");

        options ??= new MacPlatformOptions();

        int safeW = Math.Max(1, width);
        int safeH = Math.Max(1, height);
        int safeDisplayHz = detectedDisplayHz >= 24 && detectedDisplayHz <= 1000 ? detectedDisplayHz : 60;
        int screen = X11Native.XDefaultScreen(display);
        string[] additionalBlacklisted = SnapshotAdditionalBlacklistedRenderers(options.AdditionalBlacklistedRenderers);

        bool hasVisualInfoSnapshot = false;
        X11Native.XVisualInfo visualInfoSnapshot = default;
        IntPtr explicitVisualId = IntPtr.Zero;
        if (visualInfo != IntPtr.Zero)
        {
            visualInfoSnapshot = ReadVisualInfo(visualInfo);
            hasVisualInfoSnapshot = true;
            explicitVisualId = visualInfoSnapshot.visualid;
            if (explicitVisualId == IntPtr.Zero && visualInfoSnapshot.visual != IntPtr.Zero)
            {
                try { explicitVisualId = X11Native.XVisualIDFromVisual(visualInfoSnapshot.visual); } catch { }
            }
        }

        IntPtr resolvedVisualId = ResolveWindowVisualId(display, window, explicitVisualId);

        var (resources, failureReason) = TryInitializeGlxResources(
            display,
            screen,
            window,
            visualInfo,
            hasVisualInfoSnapshot,
            visualInfoSnapshot,
            resolvedVisualId,
            safeW,
            safeH,
            requiresPerPixelAlpha,
            options.EnableDriverBlacklist,
            additionalBlacklisted,
            options.PerformanceMode);

        if (!resources.HasValue)
            return (null, string.Empty, failureReason);

        GlxContextResources initialized = resources.Value;
        var presenter = new X11GlxEglPresenter(
            display,
            screen,
            window,
            resolvedVisualId,
            hasVisualInfoSnapshot,
            visualInfoSnapshot,
            initialized,
            requiresPerPixelAlpha,
            options.EnableDriverBlacklist,
            additionalBlacklisted,
            options.PerformanceMode,
            safeW,
            safeH);

        int normalizedFps = MacPerformancePolicy.NormalizeTargetFps(options.TargetFps);
        MacFrameRateLimitMode initialFpsMode =
            options.FrameRateMode == MacFrameRateLimitMode.AutoVSync && normalizedFps > 0
                ? MacFrameRateLimitMode.FixedCap
                : options.FrameRateMode;
        bool initialVSync = MacPerformancePolicy.ShouldEnableVSync(
            options.PerformanceMode,
            initialFpsMode,
            normalizedFps,
            detectedDisplayHz: safeDisplayHz);
        presenter.SetVSyncEnabled(initialVSync);

        return (presenter, initialized.Description, null);
    }

    public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
    {
        if (_disposed || IsContextLost || _needsSurfaceReset || Environment.CurrentManagedThreadId != _ownerThreadId)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        bool recoveredThisFrame = false;

        if (_surfaceHost == null || _surfaceHost.IsGpuContextLost)
        {
            int triggerEglError = _backendType == RenderBackendType.Egl ? X11Native.EGL_CONTEXT_LOST : 0;
            if (!TryRecoverFromContextLoss(
                    "Skia GPU context was abandoned before BeginFrame.",
                    triggerEglError,
                    X11Native.GL_NO_ERROR,
                    safeW,
                    safeH))
            {
                return null;
            }

            recoveredThisFrame = true;
        }
        else if (!MakeCurrent())
        {
            if (!HandleMakeCurrentFailure("BeginFrame", safeW, safeH, treatUnknownEglErrorAsLost: true))
                return null;

            recoveredThisFrame = true;
        }
        else
        {
            uint resetStatus = QueryGraphicsResetStatus();
            if (IsGraphicsResetStatus(resetStatus))
            {
                if (!TryRecoverFromContextLoss(
                        $"Graphics reset detected during BeginFrame: {FormatGraphicsResetStatus(resetStatus)}.",
                        0,
                        resetStatus,
                        safeW,
                        safeH))
                {
                    return null;
                }

                recoveredThisFrame = true;
            }
        }

        if (_disposed || IsContextLost || _needsSurfaceReset || _surfaceHost == null)
            return null;

        if (recoveredThisFrame && !MakeCurrent())
            return null;

        ApplyPendingContextStateOnCurrentThread();
        if (_disposed || IsContextLost || _needsSurfaceReset || _surfaceHost == null)
            return null;

        if (safeW != _width || safeH != _height)
        {
            _width = safeW;
            _height = safeH;
            try
            {
                _surfaceHost.Resize(safeW, safeH, 0);
            }
            catch (Exception ex)
            {
                int triggerEglError = _backendType == RenderBackendType.Egl ? X11Native.EGL_CONTEXT_LOST : 0;
                if (!TryRecoverFromContextLoss(
                        $"Skia surface resize failed during BeginFrame: {ex.Message}",
                        triggerEglError,
                        X11Native.GL_NO_ERROR,
                        safeW,
                        safeH))
                {
                    return null;
                }

                if (_disposed || IsContextLost || _needsSurfaceReset || _surfaceHost == null || !MakeCurrent())
                    return null;
            }
        }

        if (_surfaceHost.IsGpuContextLost)
        {
            int triggerEglError = _backendType == RenderBackendType.Egl ? X11Native.EGL_CONTEXT_LOST : 0;
            if (!TryRecoverFromContextLoss(
                    "Skia reported GPU context loss during BeginFrame.",
                    triggerEglError,
                    X11Native.GL_NO_ERROR,
                    safeW,
                    safeH))
            {
                return null;
            }

            if (_disposed || IsContextLost || _needsSurfaceReset || _surfaceHost == null || !MakeCurrent())
                return null;
        }

        SkiaMacCanvas canvas;
        try
        {
            canvas = _surfaceHost.BorrowCanvas();
        }
        catch (Exception ex)
        {
            int triggerEglError = _backendType == RenderBackendType.Egl ? X11Native.EGL_CONTEXT_LOST : 0;
            if (!TryRecoverFromContextLoss(
                    $"Skia BorrowCanvas failed during BeginFrame: {ex.Message}",
                    triggerEglError,
                    X11Native.GL_NO_ERROR,
                    safeW,
                    safeH))
            {
                return null;
            }

            if (_disposed || IsContextLost || _needsSurfaceReset || _surfaceHost == null || !MakeCurrent())
                return null;

            try
            {
                canvas = _surfaceHost.BorrowCanvas();
            }
            catch (Exception retryEx)
            {
                string retryFailure = $"Skia BorrowCanvas failed immediately after {BackendLabel} recovery: {retryEx.Message}";
                DestroyActiveResources(abandonSkiaContext: true, releaseEglDisplay: true);
                MarkUnrecoverableState(retryFailure);
                RaiseUnrecoverableDeviceLoss(retryFailure);
                return null;
            }
        }

        _activeCanvas = canvas;
        SKCanvas nativeCanvas = canvas.NativeCanvas;
        if (nativeCanvas.SaveCount > 1)
            nativeCanvas.RestoreToCount(1);
        nativeCanvas.ResetMatrix();
        canvas.Save();
        if (dpiScale > 0f && Math.Abs(dpiScale - 1f) > 0.001f)
            canvas.Scale(dpiScale, dpiScale);

        return canvas;
    }

    public void EndFrame()
    {
        if (_disposed || Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        SkiaMacCanvas? activeCanvas = _activeCanvas;
        _activeCanvas = null;
        if (activeCanvas != null)
        {
            try
            {
                activeCanvas.Restore();
            }
            catch
            {
                // Ignore canvas restore errors if the GPU surface was lost mid-frame.
            }
        }

        if (IsContextLost || _needsSurfaceReset)
            return;

        if (_surfaceHost == null || _surfaceHost.IsGpuContextLost)
        {
            int triggerEglError = _backendType == RenderBackendType.Egl ? X11Native.EGL_CONTEXT_LOST : 0;
            TryRecoverFromContextLoss(
                "Skia GPU context lost before EndFrame flush.",
                triggerEglError,
                X11Native.GL_NO_ERROR,
                _width,
                _height);
            return;
        }

        if (!MakeCurrent())
        {
            HandleMakeCurrentFailure("EndFrame", _width, _height, treatUnknownEglErrorAsLost: true);
            return;
        }

        uint preFlushResetStatus = QueryGraphicsResetStatus();
        if (IsGraphicsResetStatus(preFlushResetStatus))
        {
            TryRecoverFromContextLoss(
                $"Graphics reset detected before EndFrame flush: {FormatGraphicsResetStatus(preFlushResetStatus)}.",
                0,
                preFlushResetStatus,
                _width,
                _height);
            return;
        }

        SkiaSurfaceHost? host = _surfaceHost;
        if (host == null)
        {
            int triggerEglError = _backendType == RenderBackendType.Egl ? X11Native.EGL_CONTEXT_LOST : 0;
            TryRecoverFromContextLoss(
                "Skia surface host was null during EndFrame.",
                triggerEglError,
                X11Native.GL_NO_ERROR,
                _width,
                _height);
            return;
        }

        try
        {
            host.Flush();
        }
        catch (Exception ex)
        {
            int triggerEglError = _backendType == RenderBackendType.Egl ? X11Native.EGL_CONTEXT_LOST : 0;
            TryRecoverFromContextLoss(
                $"Skia Flush failed during EndFrame: {ex.Message}",
                triggerEglError,
                X11Native.GL_NO_ERROR,
                _width,
                _height);
            return;
        }

        if (host.IsGpuContextLost)
        {
            int triggerEglError = _backendType == RenderBackendType.Egl ? X11Native.EGL_CONTEXT_LOST : 0;
            TryRecoverFromContextLoss(
                "Skia reported GPU context loss after Flush.",
                triggerEglError,
                X11Native.GL_NO_ERROR,
                _width,
                _height);
            return;
        }

        if (_backendType == RenderBackendType.Egl)
        {
            int swapResult;
            try
            {
                swapResult = X11Native.eglSwapBuffers(_eglDisplay, _eglSurface);
            }
            catch (Exception ex)
            {
                TryRecoverFromContextLoss(
                    $"eglSwapBuffers threw during EndFrame: {ex.Message}",
                    X11Native.EGL_CONTEXT_LOST,
                    X11Native.GL_NO_ERROR,
                    _width,
                    _height);
                return;
            }

            if (swapResult == 0)
            {
                int eglError = GetEglErrorSafe();
                uint resetAfterFail = QueryGraphicsResetStatus();
                HandleEglFailure(
                    "eglSwapBuffers",
                    eglError,
                    resetAfterFail,
                    _width,
                    _height,
                    treatUnknownErrorAsLost: true);
                return;
            }

            uint postSwapResetStatus = QueryGraphicsResetStatus();
            if (IsGraphicsResetStatus(postSwapResetStatus))
            {
                TryRecoverFromContextLoss(
                    $"Graphics reset detected after eglSwapBuffers: {FormatGraphicsResetStatus(postSwapResetStatus)}.",
                    0,
                    postSwapResetStatus,
                    _width,
                    _height);
            }
        }
        else
        {
            try
            {
                X11Native.glFlush();
                X11Native.glXSwapBuffers(_x11Display, _x11Window);
            }
            catch (Exception ex)
            {
                TryRecoverFromContextLoss(
                    $"glXSwapBuffers failed during EndFrame: {ex.Message}",
                    0,
                    X11Native.GL_NO_ERROR,
                    _width,
                    _height);
                return;
            }

            uint postSwapResetStatus = QueryGraphicsResetStatus();
            if (IsGraphicsResetStatus(postSwapResetStatus))
            {
                TryRecoverFromContextLoss(
                    $"Graphics reset detected after glXSwapBuffers: {FormatGraphicsResetStatus(postSwapResetStatus)}.",
                    0,
                    postSwapResetStatus,
                    _width,
                    _height);
            }
        }
    }

    public void Resize(int pixelWidth, int pixelHeight)
    {
        if (_disposed || IsContextLost || _needsSurfaceReset || Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        if (safeW == _width && safeH == _height)
            return;

        SkiaSurfaceHost? host = _surfaceHost;
        if (host == null || host.IsGpuContextLost)
        {
            _width = safeW;
            _height = safeH;
            int triggerEglError = _backendType == RenderBackendType.Egl ? X11Native.EGL_CONTEXT_LOST : 0;
            TryRecoverFromContextLoss(
                "Skia GPU context lost during Resize.",
                triggerEglError,
                X11Native.GL_NO_ERROR,
                safeW,
                safeH);
            return;
        }

        if (!MakeCurrent())
        {
            _width = safeW;
            _height = safeH;
            HandleMakeCurrentFailure("Resize", safeW, safeH, treatUnknownEglErrorAsLost: true);
            return;
        }

        uint resetStatus = QueryGraphicsResetStatus();
        if (IsGraphicsResetStatus(resetStatus))
        {
            _width = safeW;
            _height = safeH;
            TryRecoverFromContextLoss(
                $"Graphics reset detected during Resize: {FormatGraphicsResetStatus(resetStatus)}.",
                0,
                resetStatus,
                safeW,
                safeH);
            return;
        }

        try
        {
            host.Resize(safeW, safeH, 0);
            _width = safeW;
            _height = safeH;
            if (host.IsGpuContextLost)
            {
                int triggerEglError = _backendType == RenderBackendType.Egl ? X11Native.EGL_CONTEXT_LOST : 0;
                TryRecoverFromContextLoss(
                    "Skia GPU context lost during Resize.",
                    triggerEglError,
                    X11Native.GL_NO_ERROR,
                    safeW,
                    safeH);
            }
        }
        catch (Exception ex)
        {
            _width = safeW;
            _height = safeH;
            int triggerEglError = _backendType == RenderBackendType.Egl ? X11Native.EGL_CONTEXT_LOST : 0;
            TryRecoverFromContextLoss(
                $"Skia Resize failed: {ex.Message}",
                triggerEglError,
                X11Native.GL_NO_ERROR,
                safeW,
                safeH);
        }
    }

    /// <inheritdoc />
    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        if (_disposed)
            return;

        _desiredPerformanceMode = (int)mode;
        if (Environment.CurrentManagedThreadId != _ownerThreadId ||
            IsContextLost ||
            _needsSurfaceReset ||
            _surfaceHost == null)
        {
            return;
        }

        if (_appliedPerformanceMode == mode)
            return;

        if (!MakeCurrent())
        {
            HandleMakeCurrentFailure("ApplyPerformanceMode", _width, _height, treatUnknownEglErrorAsLost: false);
            return;
        }

        _surfaceHost?.ApplyPerformanceMode(mode);
        _appliedPerformanceMode = mode;
    }

    /// <inheritdoc />
    public void SetVSyncEnabled(bool enabled)
    {
        if (_disposed)
            return;

        _desiredVsyncEnabled = enabled;
        _hasDesiredVsync = true;

        if (Environment.CurrentManagedThreadId != _ownerThreadId ||
            IsContextLost ||
            _needsSurfaceReset ||
            _surfaceHost == null)
        {
            return;
        }

        if (_appliedVsyncEnabled.HasValue && _appliedVsyncEnabled.Value == enabled)
            return;

        if (!MakeCurrent())
        {
            HandleMakeCurrentFailure("SetVSyncEnabled", _width, _height, treatUnknownEglErrorAsLost: false);
            return;
        }

        ApplySwapIntervalOnCurrentContext(enabled, allowRecovery: true);
    }

    /// <inheritdoc />
    public void PurgeIdleResources()
    {
        if (_disposed || IsContextLost || _needsSurfaceReset)
            return;

        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            Interlocked.Exchange(ref _pendingIdlePurge, 1);
            return;
        }

        if (_surfaceHost == null)
            return;

        Interlocked.Exchange(ref _pendingIdlePurge, 0);
        if (MakeCurrent())
            _surfaceHost?.PurgeIdleResources();
        else
            HandleMakeCurrentFailure("PurgeIdleResources", _width, _height, treatUnknownEglErrorAsLost: false);
    }

    public void Dispose()
    {
        bool firstDispose = Interlocked.Exchange(ref _disposeRequested, 1) == 0;
        if (firstDispose)
            _disposed = true;

        if (Environment.CurrentManagedThreadId == _ownerThreadId)
        {
            FinalizeDisposeOnOwnerThread();
            return;
        }

        if (!firstDispose)
            return;

        // Never call MakeCurrent / DestroyContext / DestroySurface from off _ownerThreadId.
        if (TryPostToUiThread(FinalizeDisposeOnOwnerThread))
            return;

        _needsSurfaceReset = true;
        IsContextLost = true;
        if (Interlocked.Exchange(ref _teardownCompleted, 1) == 0)
        {
            _activeCanvas = null;
            ClearProbedFunctions();
            SkiaSurfaceHost? host = _surfaceHost;
            GRGlInterface? glInterface = _glInterface;
            _surfaceHost = null;
            _glInterface = null;

            if (host != null)
            {
                try { host.AbandonGpuContext(); } catch { }
                try { host.Dispose(); } catch { }
            }

            if (glInterface != null)
            {
                try { glInterface.Dispose(); } catch { }
            }
        }
    }

    private string BackendLabel => _backendType == RenderBackendType.Egl ? "X11 EGL" : "X11 GLX";

    private void FinalizeDisposeOnOwnerThread()
    {
        if (Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        if (Interlocked.Exchange(ref _teardownCompleted, 1) != 0)
            return;

        DestroyActiveResources(abandonSkiaContext: _needsSurfaceReset || IsContextLost, releaseEglDisplay: true);
    }

    private void ApplyEglResources(
        EglContextResources resources,
        int width,
        int height,
        MacPerformanceMode performanceMode)
    {
        _eglDisplay = resources.EglDisplay;
        if (resources.AcquiredNewDisplayRef)
            _eglDisplayRefAcquired = resources.EglDisplay != IntPtr.Zero;
        _eglMajor = resources.EglMajor;
        _eglMinor = resources.EglMinor;
        _eglSurface = resources.EglSurface;
        _eglContext = resources.EglContext;
        _glxContext = IntPtr.Zero;
#if NET8_0_OR_GREATER
        _glxSwapIntervalExtProc = IntPtr.Zero;
        _glxSwapIntervalMesaProc = IntPtr.Zero;
        _glxSwapIntervalSgiProc = IntPtr.Zero;
        _glGetGraphicsResetStatusProc = resources.GlGetGraphicsResetStatusProc;
#else
        _glxSwapIntervalExt = null;
        _glxSwapIntervalMesa = null;
        _glxSwapIntervalSgi = null;
        _glGetGraphicsResetStatus = resources.GlGetGraphicsResetStatus;
#endif
        _glInterface = resources.GlInterface;
        _surfaceHost = resources.SurfaceHost;
        _width = width;
        _height = height;
        _appliedPerformanceMode = performanceMode;
        _appliedVsyncEnabled = null;
        RendererDescription = resources.Description;
    }

    private void ApplyGlxResources(
        GlxContextResources resources,
        int width,
        int height,
        MacPerformanceMode performanceMode)
    {
        _eglDisplay = IntPtr.Zero;
        _eglDisplayRefAcquired = false;
        _eglMajor = 0;
        _eglMinor = 0;
        _eglSurface = IntPtr.Zero;
        _eglContext = IntPtr.Zero;
        _glxContext = resources.GlxContext;
#if NET8_0_OR_GREATER
        _glxSwapIntervalExtProc = resources.GlxSwapIntervalExtProc;
        _glxSwapIntervalMesaProc = resources.GlxSwapIntervalMesaProc;
        _glxSwapIntervalSgiProc = resources.GlxSwapIntervalSgiProc;
        _glGetGraphicsResetStatusProc = resources.GlGetGraphicsResetStatusProc;
#else
        _glxSwapIntervalExt = resources.GlxSwapIntervalExt;
        _glxSwapIntervalMesa = resources.GlxSwapIntervalMesa;
        _glxSwapIntervalSgi = resources.GlxSwapIntervalSgi;
        _glGetGraphicsResetStatus = resources.GlGetGraphicsResetStatus;
#endif
        _glInterface = resources.GlInterface;
        _surfaceHost = resources.SurfaceHost;
        _width = width;
        _height = height;
        _appliedPerformanceMode = performanceMode;
        _appliedVsyncEnabled = null;
        RendererDescription = resources.Description;
    }

    private void ClearProbedFunctions()
    {
#if NET8_0_OR_GREATER
        _glxSwapIntervalExtProc = IntPtr.Zero;
        _glxSwapIntervalMesaProc = IntPtr.Zero;
        _glxSwapIntervalSgiProc = IntPtr.Zero;
        _glGetGraphicsResetStatusProc = IntPtr.Zero;
#else
        _glxSwapIntervalExt = null;
        _glxSwapIntervalMesa = null;
        _glxSwapIntervalSgi = null;
        _glGetGraphicsResetStatus = null;
#endif
    }

    private void DestroyActiveResources(bool abandonSkiaContext, bool releaseEglDisplay)
    {
        _activeCanvas = null;

        SkiaSurfaceHost? surfaceHost = _surfaceHost;
        GRGlInterface? glInterface = _glInterface;
        IntPtr eglDisplay = _eglDisplay;
        IntPtr eglSurface = _eglSurface;
        IntPtr eglContext = _eglContext;
        IntPtr glxContext = _glxContext;

        _surfaceHost = null;
        _glInterface = null;
        _eglSurface = IntPtr.Zero;
        _eglContext = IntPtr.Zero;
        _glxContext = IntPtr.Zero;
        _appliedVsyncEnabled = null;
        ClearProbedFunctions();

        bool madeCurrent = false;
        if (surfaceHost != null)
        {
            if (abandonSkiaContext)
            {
                // Always abandon Skia's GPU context before disposing so Skia never issues GL delete
                // commands against a dead/reset context or another open window's active context.
                try { surfaceHost.AbandonGpuContext(); } catch { }
            }
            else
            {
                madeCurrent = TryMakeCurrentHandle(eglDisplay, eglSurface, eglContext, glxContext);
                if (!madeCurrent)
                {
                    try { surfaceHost.AbandonGpuContext(); } catch { }
                }
            }

            try { surfaceHost.Dispose(); } catch { }
        }

        if (glInterface != null)
        {
            try { glInterface.Dispose(); } catch { }
        }

        if (_backendType == RenderBackendType.Egl)
        {
            if (eglDisplay != IntPtr.Zero)
            {
                if (madeCurrent || abandonSkiaContext)
                {
                    try { X11Native.eglMakeCurrent(eglDisplay, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); } catch { }
                }
                if (eglContext != IntPtr.Zero)
                {
                    try { X11Native.eglDestroyContext(eglDisplay, eglContext); } catch { }
                }
                if (eglSurface != IntPtr.Zero)
                {
                    try { X11Native.eglDestroySurface(eglDisplay, eglSurface); } catch { }
                }
            }

            if (releaseEglDisplay && _eglDisplayRefAcquired)
            {
                _eglDisplayRefAcquired = false;
                _eglDisplay = IntPtr.Zero;
                _eglMajor = 0;
                _eglMinor = 0;
                ReleaseEglDisplay(_x11Display);
            }
        }
        else if (glxContext != IntPtr.Zero)
        {
            if (madeCurrent || abandonSkiaContext)
            {
                try { X11Native.glXMakeCurrent(_x11Display, IntPtr.Zero, IntPtr.Zero); } catch { }
            }
            try { X11Native.glXDestroyContext(_x11Display, glxContext); } catch { }
        }
    }

    private bool HandleMakeCurrentFailure(
        string operation,
        int targetWidth,
        int targetHeight,
        bool treatUnknownEglErrorAsLost)
    {
        if (_backendType == RenderBackendType.Egl)
        {
            int eglError = GetEglErrorSafe();
            return HandleEglFailure(
                $"eglMakeCurrent ({operation})",
                eglError,
                X11Native.GL_NO_ERROR,
                targetWidth,
                targetHeight,
                treatUnknownEglErrorAsLost);
        }

        return TryRecoverFromContextLoss(
            $"glXMakeCurrent failed during {operation}.",
            0,
            X11Native.GL_NO_ERROR,
            targetWidth,
            targetHeight);
    }

    private bool HandleEglFailure(
        string operation,
        int eglError,
        uint glResetStatus,
        int targetWidth,
        int targetHeight,
        bool treatUnknownErrorAsLost)
    {
        if (_disposed)
            return false;

        if (IsRecoverableContextError(eglError, glResetStatus))
        {
            string detail = IsGraphicsResetStatus(glResetStatus)
                ? $"{FormatEglError(eglError)}, {FormatGraphicsResetStatus(glResetStatus)}"
                : FormatEglError(eglError);
            return TryRecoverFromContextLoss(
                $"{operation} failed ({detail}).",
                eglError,
                glResetStatus,
                targetWidth,
                targetHeight);
        }

        if (eglError == X11Native.EGL_BAD_NATIVE_WINDOW ||
            eglError == EGL_NOT_INITIALIZED ||
            eglError == EGL_BAD_DISPLAY ||
            (treatUnknownErrorAsLost && (eglError == 0 || eglError != X11Native.EGL_SUCCESS)))
        {
            string reason = $"Unrecoverable X11 EGL failure during {operation}: {FormatEglError(eglError)}.";
            DestroyActiveResources(abandonSkiaContext: true, releaseEglDisplay: true);
            MarkUnrecoverableState(reason);
            RaiseUnrecoverableDeviceLoss(reason);
            return false;
        }

        LastGraphicsError = $"X11 EGL call {operation} failed: {FormatEglError(eglError)}.";
        return false;
    }

    private bool TryRecoverFromContextLoss(
        string triggerReason,
        int triggerEglError,
        uint triggerGlResetStatus,
        int targetWidth,
        int targetHeight)
    {
        if (_disposed || _isRecovering || IsContextLost || _needsSurfaceReset)
            return false;

        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            string offThreadReason =
                $"{BackendLabel} context loss ({triggerReason}) detected off owner thread; cannot rebuild context cross-thread.";
            MarkUnrecoverableState(offThreadReason);
            RaiseUnrecoverableDeviceLoss(offThreadReason);
            return false;
        }

        _isRecovering = true;
        string? recoveredMessage = null;
        string? unrecoverableMessage = null;

        try
        {
            IsContextLost = true;
            LastGraphicsError = triggerReason;

            // On EGL_CONTEXT_LOST or GL graphics reset, release our shared EGLDisplay ref immediately
            // so the driver can re-initialize the display cleanly when this presenter holds the last ref.
            bool forceEglDisplayReinit = _backendType == RenderBackendType.Egl &&
                                         (triggerEglError == X11Native.EGL_CONTEXT_LOST ||
                                          IsGraphicsResetStatus(triggerGlResetStatus) ||
                                          _eglDisplay == IntPtr.Zero ||
                                          !_eglDisplayRefAcquired);

            // Abandon Skia GPU state and tear down the dead EGL/GLX context + surface before rebuilding.
            DestroyActiveResources(abandonSkiaContext: true, releaseEglDisplay: forceEglDisplayReinit);

            if (!IsWindowAlive())
            {
                DestroyActiveResources(abandonSkiaContext: true, releaseEglDisplay: true);
                unrecoverableMessage = $"{BackendLabel} context lost ({triggerReason}); target X11 window is no longer valid.";
                MarkUnrecoverableState(unrecoverableMessage);
                return false;
            }

            int safeW = Math.Max(1, targetWidth > 0 ? targetWidth : _width);
            int safeH = Math.Max(1, targetHeight > 0 ? targetHeight : _height);
            var desiredMode = (MacPerformanceMode)_desiredPerformanceMode;

            int attemptsThisCycle = 0;
            string? lastRebuildFailure = null;

            while (!_disposed && TryRecordRecoveryAttempt(Stopwatch.GetTimestamp()))
            {
                if (attemptsThisCycle > 0)
                {
                    Thread.Yield();
                    if (!IsWindowAlive())
                    {
                        lastRebuildFailure = "Target X11 window was destroyed during recovery.";
                        break;
                    }
                }

                attemptsThisCycle++;

                if (_backendType == RenderBackendType.Egl)
                {
                    bool reinitDisplayThisAttempt = forceEglDisplayReinit ||
                                                    attemptsThisCycle > 1 ||
                                                    _eglDisplay == IntPtr.Zero ||
                                                    !_eglDisplayRefAcquired;
                    if (reinitDisplayThisAttempt && _eglDisplayRefAcquired)
                    {
                        DestroyActiveResources(abandonSkiaContext: true, releaseEglDisplay: true);
                    }

                    IntPtr reusableDisplay = reinitDisplayThisAttempt ? IntPtr.Zero : _eglDisplay;
                    var (rebuiltEgl, failureReason, attemptEglError) = TryInitializeEglResources(
                        _x11Display,
                        _x11Window,
                        _targetVisualId,
                        safeW,
                        safeH,
                        _requiresPerPixelAlpha,
                        _enableDriverBlacklist,
                        _additionalBlacklistedRenderers,
                        desiredMode,
                        reusableDisplay,
                        _eglMajor,
                        _eglMinor);

                    if (rebuiltEgl.HasValue)
                    {
                        EglContextResources rebuilt = rebuiltEgl.Value;
                        ApplyEglResources(rebuilt, safeW, safeH, desiredMode);
                        Interlocked.Exchange(ref _pendingIdlePurge, 0);
                        if (_hasDesiredVsync)
                            ApplySwapIntervalOnCurrentContext(_desiredVsyncEnabled, allowRecovery: false);

                        DeviceResetCount++;
                        _needsSurfaceReset = false;
                        IsContextLost = false;
                        recoveredMessage =
                            $"X11 EGL context recovered (reset #{DeviceResetCount}, attempt {attemptsThisCycle}/{MaxRecoveryAttemptsPerWindow} in {RecoveryWindowSeconds:0}s window; trigger: {triggerReason}; renderer: {rebuilt.Description}).";
                        LastGraphicsError = recoveredMessage;
                        return true;
                    }

                    lastRebuildFailure = failureReason;
                    if (attemptEglError == X11Native.EGL_BAD_NATIVE_WINDOW)
                        break;

                    forceEglDisplayReinit = true;
                }
                else
                {
                    var (rebuiltGlx, failureReason) = TryInitializeGlxResources(
                        _x11Display,
                        _x11Screen,
                        _x11Window,
                        callerVisualInfo: IntPtr.Zero,
                        _hasVisualInfoSnapshot,
                        _visualInfoSnapshot,
                        _targetVisualId,
                        safeW,
                        safeH,
                        _requiresPerPixelAlpha,
                        _enableDriverBlacklist,
                        _additionalBlacklistedRenderers,
                        desiredMode);

                    if (rebuiltGlx.HasValue)
                    {
                        GlxContextResources rebuilt = rebuiltGlx.Value;
                        ApplyGlxResources(rebuilt, safeW, safeH, desiredMode);
                        Interlocked.Exchange(ref _pendingIdlePurge, 0);
                        if (_hasDesiredVsync)
                            ApplySwapIntervalOnCurrentContext(_desiredVsyncEnabled, allowRecovery: false);

                        DeviceResetCount++;
                        _needsSurfaceReset = false;
                        IsContextLost = false;
                        recoveredMessage =
                            $"X11 GLX context recovered (reset #{DeviceResetCount}, attempt {attemptsThisCycle}/{MaxRecoveryAttemptsPerWindow} in {RecoveryWindowSeconds:0}s window; trigger: {triggerReason}; renderer: {rebuilt.Description}).";
                        LastGraphicsError = recoveredMessage;
                        return true;
                    }

                    lastRebuildFailure = failureReason;
                }
            }

            DestroyActiveResources(abandonSkiaContext: true, releaseEglDisplay: true);

            if (attemptsThisCycle == 0)
            {
                unrecoverableMessage =
                    $"{BackendLabel} context lost ({triggerReason}); recovery budget exhausted ({MaxRecoveryAttemptsPerWindow} attempts within {RecoveryWindowSeconds:0}s window).";
            }
            else
            {
                string detail = string.IsNullOrEmpty(lastRebuildFailure) ? "unknown error" : lastRebuildFailure!;
                unrecoverableMessage =
                    $"{BackendLabel} context lost ({triggerReason}); self-healing rebuild failed after {attemptsThisCycle} attempt(s) ({_recoveryAttemptCount}/{MaxRecoveryAttemptsPerWindow} in {RecoveryWindowSeconds:0}s window): {detail}";
            }

            MarkUnrecoverableState(unrecoverableMessage);
            return false;
        }
        catch (Exception ex)
        {
            DestroyActiveResources(abandonSkiaContext: true, releaseEglDisplay: true);
            unrecoverableMessage = $"{BackendLabel} context lost ({triggerReason}); unexpected recovery exception: {ex.Message}";
            MarkUnrecoverableState(unrecoverableMessage);
            return false;
        }
        finally
        {
            _isRecovering = false;

            if (recoveredMessage != null)
                RaiseDeviceLossRecovered(recoveredMessage);
            else if (unrecoverableMessage != null)
                RaiseUnrecoverableDeviceLoss(unrecoverableMessage);
        }
    }

    private void PruneExpiredRecoveryAttempts(long nowTicks)
    {
        int kept = 0;
        for (int i = 0; i < _recoveryAttemptCount; i++)
        {
            long recordedTicks = _recoveryAttemptTimestamps[i];
            long elapsedTicks = nowTicks - recordedTicks;
            if (elapsedTicks >= 0L && elapsedTicks < RecoveryWindowTicks)
                _recoveryAttemptTimestamps[kept++] = recordedTicks;
        }

        for (int i = kept; i < _recoveryAttemptCount; i++)
            _recoveryAttemptTimestamps[i] = 0L;

        _recoveryAttemptCount = kept;
    }

    private bool TryRecordRecoveryAttempt(long nowTicks)
    {
        PruneExpiredRecoveryAttempts(nowTicks);
        if (_recoveryAttemptCount >= MaxRecoveryAttemptsPerWindow)
            return false;

        _recoveryAttemptTimestamps[_recoveryAttemptCount++] = nowTicks;
        return true;
    }

    private void MarkUnrecoverableState(string reason)
    {
        LastGraphicsError = reason;
        _needsSurfaceReset = true;
        IsContextLost = true;
        if (!_disposed)
        {
            try { _surfaceHost?.AbandonGpuContext(); } catch { }
        }
    }

    private void RaiseDeviceLossRecovered(string message)
    {
        if (_disposed)
            return;

        Action<string>? handler = DeviceLossRecovered;
        if (handler == null)
            return;

        try
        {
            handler(message);
        }
        catch
        {
            // Isolate listener errors from the GPU recovery path.
        }
    }

    private void RaiseUnrecoverableDeviceLoss(string reason)
    {
        if (_unrecoverableEventRaised || _disposed)
            return;

        _unrecoverableEventRaised = true;
        Action<string>? handler = UnrecoverableDeviceLoss;
        if (handler == null)
            return;

        try
        {
            handler(reason);
        }
        catch
        {
            // Isolate listener errors from the GPU fallback path.
        }
    }

    private bool IsWindowAlive()
    {
        if (_x11Display == IntPtr.Zero || _x11Window == IntPtr.Zero)
            return false;

        lock (s_scopedX11ErrorLock)
        {
            s_scopedX11ErrorOccurred = false;
            IntPtr prevHandler = InstallScopedX11ErrorHandler();
            try
            {
                int ok = X11Native.XGetWindowAttributes(_x11Display, _x11Window, out _);
                return ok != 0 && !s_scopedX11ErrorOccurred;
            }
            catch
            {
                return false;
            }
            finally
            {
                RestoreScopedX11ErrorHandler(prevHandler);
            }
        }
    }

    private static bool TryPostToUiThread(Action action)
    {
        if (MacDispatcher.IsBound)
        {
            try
            {
                MacDispatcher.Post(action);
                return true;
            }
            catch
            {
                // Fall through to active Linux host.
            }
        }

        LinuxPlatformHost? activeHost = LinuxPlatformHost.ActiveHost;
        if (activeHost != null)
        {
            try
            {
                activeHost.PostToUiThread(action);
                return true;
            }
            catch
            {
                // No active host queue available.
            }
        }

        return false;
    }

    private void ApplyPendingContextStateOnCurrentThread()
    {
        SkiaSurfaceHost? host = _surfaceHost;
        if (host == null)
            return;

        var desiredMode = (MacPerformanceMode)_desiredPerformanceMode;
        if (_appliedPerformanceMode != desiredMode)
        {
            host.ApplyPerformanceMode(desiredMode);
            _appliedPerformanceMode = desiredMode;
        }

        if (_hasDesiredVsync)
        {
            bool desiredVsync = _desiredVsyncEnabled;
            if (!_appliedVsyncEnabled.HasValue || _appliedVsyncEnabled.Value != desiredVsync)
            {
                ApplySwapIntervalOnCurrentContext(desiredVsync, allowRecovery: true);
                if (_disposed || IsContextLost || _needsSurfaceReset || _surfaceHost == null)
                    return;
            }
        }

        if (Interlocked.Exchange(ref _pendingIdlePurge, 0) != 0)
            _surfaceHost?.PurgeIdleResources();
    }

    private void ApplySwapIntervalOnCurrentContext(bool enabled, bool allowRecovery)
    {
        int interval = enabled ? 1 : 0;
        try
        {
            if (_backendType == RenderBackendType.Egl)
            {
                if (X11Native.eglSwapInterval(_eglDisplay, interval) == 0 && allowRecovery)
                {
                    int err = GetEglErrorSafe();
                    if (IsRecoverableEglError(err))
                    {
                        TryRecoverFromContextLoss(
                            $"eglSwapInterval failed ({FormatEglError(err)}).",
                            err,
                            X11Native.GL_NO_ERROR,
                            _width,
                            _height);
                        return;
                    }
                }
            }
#if NET8_0_OR_GREATER
            else if (_glxSwapIntervalExtProc != IntPtr.Zero)
            {
                unsafe
                {
                    ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, void>)_glxSwapIntervalExtProc)(_x11Display, _x11Window, interval);
                }
            }
            else if (_glxSwapIntervalMesaProc != IntPtr.Zero)
            {
                unsafe
                {
                    ((delegate* unmanaged[Cdecl]<uint, int>)_glxSwapIntervalMesaProc)((uint)interval);
                }
            }
            else if (_glxSwapIntervalSgiProc != IntPtr.Zero)
            {
                unsafe
                {
                    ((delegate* unmanaged[Cdecl]<int, int>)_glxSwapIntervalSgiProc)(interval);
                }
            }
#else
            else if (_glxSwapIntervalExt != null)
            {
                _glxSwapIntervalExt(_x11Display, _x11Window, interval);
            }
            else if (_glxSwapIntervalMesa != null)
            {
                _glxSwapIntervalMesa((uint)interval);
            }
            else if (_glxSwapIntervalSgi != null)
            {
                _glxSwapIntervalSgi(interval);
            }
#endif

            _appliedVsyncEnabled = enabled;
        }
        catch
        {
            // Safely ignore missing or unsupported swap-interval extensions on host GPU drivers.
        }
    }

    private bool MakeCurrent()
    {
        if (Environment.CurrentManagedThreadId != _ownerThreadId)
            return false;

        return TryMakeCurrentHandle(_eglDisplay, _eglSurface, _eglContext, _glxContext);
    }

    private bool TryMakeCurrentHandle(IntPtr eglDisplay, IntPtr eglSurface, IntPtr eglContext, IntPtr glxContext)
    {
        try
        {
            if (_backendType == RenderBackendType.Egl)
            {
                return eglDisplay != IntPtr.Zero &&
                       eglSurface != IntPtr.Zero &&
                       eglContext != IntPtr.Zero &&
                       X11Native.eglMakeCurrent(eglDisplay, eglSurface, eglSurface, eglContext) != 0;
            }

            return _x11Display != IntPtr.Zero &&
                   _x11Window != IntPtr.Zero &&
                   glxContext != IntPtr.Zero &&
                   X11Native.glXMakeCurrent(_x11Display, _x11Window, glxContext);
        }
        catch
        {
            return false;
        }
    }

    private uint QueryGraphicsResetStatus()
    {
#if NET8_0_OR_GREATER
        return TryInvokeGraphicsResetStatus(_glGetGraphicsResetStatusProc);
#else
        return TryInvokeGraphicsResetStatus(_glGetGraphicsResetStatus);
#endif
    }

    private static (EglContextResources? Resources, string? FailureReason, int FailureEglError) TryInitializeEglResources(
        IntPtr display,
        IntPtr window,
        IntPtr targetVisualId,
        int width,
        int height,
        bool requiresPerPixelAlpha,
        bool enableDriverBlacklist,
        IReadOnlyList<string> additionalBlacklistedRenderers,
        MacPerformanceMode performanceMode,
        IntPtr existingEglDisplay,
        int existingEglMajor,
        int existingEglMinor)
    {
        IntPtr eglDisplay = existingEglDisplay;
        int major = existingEglMajor;
        int minor = existingEglMinor;
        bool acquiredNewEglDisplay = false;
        IntPtr eglSurface = IntPtr.Zero;
        IntPtr eglContext = IntPtr.Zero;
        bool madeCurrent = false;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? surfaceHost = null;

        try
        {
            if (eglDisplay == IntPtr.Zero)
            {
                if (!TryAcquireEglDisplay(display, out eglDisplay, out major, out minor, out string? initFailure))
                    return Cleanup(initFailure ?? "eglInitialize failed.", GetEglErrorSafe());
                acquiredNewEglDisplay = true;
            }

            X11Native.eglBindAPI(X11Native.EGL_OPENGL_ES_API);

            IntPtr resolvedVisualId = ResolveWindowVisualId(display, window, targetVisualId);
            int minAlphaBits = requiresPerPixelAlpha ? 8 : 0;

            int[] es3Attribs =
            {
                X11Native.EGL_SURFACE_TYPE, X11Native.EGL_WINDOW_BIT,
                X11Native.EGL_RENDERABLE_TYPE, X11Native.EGL_OPENGL_ES3_BIT,
                X11Native.EGL_RED_SIZE, 8,
                X11Native.EGL_GREEN_SIZE, 8,
                X11Native.EGL_BLUE_SIZE, 8,
                X11Native.EGL_ALPHA_SIZE, minAlphaBits,
                X11Native.EGL_STENCIL_SIZE, 8,
                X11Native.EGL_NONE
            };

            bool es3 = TryChooseMatchingEglConfig(eglDisplay, es3Attribs, resolvedVisualId, out IntPtr config);
            if (!es3)
            {
                int[] es2Attribs =
                {
                    X11Native.EGL_SURFACE_TYPE, X11Native.EGL_WINDOW_BIT,
                    X11Native.EGL_RENDERABLE_TYPE, X11Native.EGL_OPENGL_ES2_BIT,
                    X11Native.EGL_RED_SIZE, 8,
                    X11Native.EGL_GREEN_SIZE, 8,
                    X11Native.EGL_BLUE_SIZE, 8,
                    X11Native.EGL_ALPHA_SIZE, minAlphaBits,
                    X11Native.EGL_STENCIL_SIZE, 8,
                    X11Native.EGL_NONE
                };
                if (!TryChooseMatchingEglConfig(eglDisplay, es2Attribs, resolvedVisualId, out config))
                    return Cleanup("eglChooseConfig failed to locate a matching EGL config.", GetEglErrorSafe());
            }

            eglSurface = X11Native.eglCreateWindowSurface(eglDisplay, config, window, null);
            if (eglSurface == IntPtr.Zero)
            {
                int err = GetEglErrorSafe();
                return Cleanup($"eglCreateWindowSurface failed ({FormatEglError(err)}).", err);
            }

            if (es3)
            {
                eglContext = X11Native.eglCreateContext(
                    eglDisplay,
                    config,
                    IntPtr.Zero,
                    new[] { X11Native.EGL_CONTEXT_CLIENT_VERSION, 3, X11Native.EGL_NONE });
            }

            if (eglContext == IntPtr.Zero)
            {
                eglContext = X11Native.eglCreateContext(
                    eglDisplay,
                    config,
                    IntPtr.Zero,
                    new[] { X11Native.EGL_CONTEXT_CLIENT_VERSION, 2, X11Native.EGL_NONE });
            }

            if (eglContext == IntPtr.Zero)
            {
                int err = GetEglErrorSafe();
                return Cleanup($"eglCreateContext failed ({FormatEglError(err)}).", err);
            }

            if (X11Native.eglMakeCurrent(eglDisplay, eglSurface, eglSurface, eglContext) == 0)
            {
                int err = GetEglErrorSafe();
                return Cleanup($"eglMakeCurrent failed ({FormatEglError(err)}).", err);
            }
            madeCurrent = true;

#if NET8_0_OR_GREATER
            IntPtr resetStatusProc = TryResolveEglGraphicsResetStatusProc();
            uint initialResetStatus = TryInvokeGraphicsResetStatus(resetStatusProc);
            if (IsGraphicsResetStatus(initialResetStatus))
                return Cleanup($"X11 EGL context reported immediate graphics reset ({FormatGraphicsResetStatus(initialResetStatus)}).", X11Native.EGL_CONTEXT_LOST);
            if (initialResetStatus != X11Native.GL_NO_ERROR)
                resetStatusProc = IntPtr.Zero;
#else
            GlGetGraphicsResetStatusDelegate? resetStatusDelegate = TryResolveEglGraphicsResetStatusDelegate();
            uint initialResetStatus = TryInvokeGraphicsResetStatus(resetStatusDelegate);
            if (IsGraphicsResetStatus(initialResetStatus))
                return Cleanup($"X11 EGL context reported immediate graphics reset ({FormatGraphicsResetStatus(initialResetStatus)}).", X11Native.EGL_CONTEXT_LOST);
            if (initialResetStatus != X11Native.GL_NO_ERROR)
                resetStatusDelegate = null;
#endif

            string renderer = QueryRendererViaProc(X11Native.eglGetProcAddress) ?? "X11 EGL OpenGL ES";
            if (enableDriverBlacklist &&
                GpuDriverBlacklist.IsBlacklisted(renderer, additionalBlacklistedRenderers))
            {
                return Cleanup($"X11 EGL renderer '{renderer}' is blacklisted.", 0);
            }

            glInterface = GRGlInterface.CreateGles(X11Native.eglGetProcAddress)
                ?? GRGlInterface.Create(X11Native.eglGetProcAddress);
            if (glInterface == null || !glInterface.Validate())
                return Cleanup("Skia GRGlInterface could not be validated for X11 EGL.", 0);

            surfaceHost = SkiaSurfaceHost.TryCreateGl(
                glInterface,
                0,
                width,
                height,
                samples: 0,
                stencilBits: 8,
                enableRetainedLayer: true,
                requiresPerPixelAlpha: requiresPerPixelAlpha);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed on X11 EGL context.", 0);

            surfaceHost.ApplyPerformanceMode(performanceMode);

            string description = $"X11 EGL {major}.{minor} ({renderer})";
            var resources = new EglContextResources(
                eglDisplay,
                acquiredNewEglDisplay,
                major,
                minor,
                eglSurface,
                eglContext,
#if NET8_0_OR_GREATER
                resetStatusProc,
#else
                resetStatusDelegate,
#endif
                glInterface,
                surfaceHost,
                description);

            return (resources, null, X11Native.EGL_SUCCESS);
        }
        catch (Exception ex)
        {
            return Cleanup($"X11 EGL initialization exception: {ex.Message}", GetEglErrorSafe());
        }

        (EglContextResources?, string?, int) Cleanup(string reason, int failureEglError)
        {
            if (surfaceHost != null)
            {
                if (!madeCurrent)
                {
                    try { surfaceHost.AbandonGpuContext(); } catch { }
                }
                try { surfaceHost.Dispose(); } catch { }
            }

            if (glInterface != null)
            {
                try { glInterface.Dispose(); } catch { }
            }

            if (eglDisplay != IntPtr.Zero)
            {
                if (madeCurrent)
                {
                    try { X11Native.eglMakeCurrent(eglDisplay, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); } catch { }
                }
                if (eglContext != IntPtr.Zero)
                {
                    try { X11Native.eglDestroyContext(eglDisplay, eglContext); } catch { }
                }
                if (eglSurface != IntPtr.Zero)
                {
                    try { X11Native.eglDestroySurface(eglDisplay, eglSurface); } catch { }
                }
            }

            if (acquiredNewEglDisplay)
                ReleaseEglDisplay(display);

            return (null, reason, failureEglError);
        }
    }

    private static (GlxContextResources? Resources, string? FailureReason) TryInitializeGlxResources(
        IntPtr display,
        int screen,
        IntPtr window,
        IntPtr callerVisualInfo,
        bool hasVisualInfoSnapshot,
        X11Native.XVisualInfo visualInfoSnapshot,
        IntPtr targetVisualId,
        int width,
        int height,
        bool requiresPerPixelAlpha,
        bool enableDriverBlacklist,
        IReadOnlyList<string> additionalBlacklistedRenderers,
        MacPerformanceMode performanceMode)
    {
        IntPtr fbVisualInfo = IntPtr.Zero;
        IntPtr ownedChooseVisualInfo = IntPtr.Zero;
        IntPtr glxContext = IntPtr.Zero;
        bool madeCurrent = false;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? surfaceHost = null;

        try
        {
            string? glxExtensions = QueryGlxExtensionsString(display, screen);
            bool hasExtensionsString = !string.IsNullOrWhiteSpace(glxExtensions);
            bool hasCreateContextArb = !hasExtensionsString || HasExtensionToken(glxExtensions, "GLX_ARB_create_context");
            bool hasCreateContextProfile = HasExtensionToken(glxExtensions, "GLX_ARB_create_context_profile");
            bool hasCreateContextRobustness = HasExtensionToken(glxExtensions, "GLX_ARB_create_context_robustness");

            string? modernProfileTag = null;

            // Step 1: Prefer modern GLX 1.3+ glXChooseFBConfig -> glXGetVisualFromFBConfig + glXCreateContextAttribsARB.
            bool foundFbConfig = TryChooseMatchingGlxFbConfig(
                display,
                screen,
                targetVisualId,
                requiresPerPixelAlpha,
                out IntPtr fbConfig,
                out fbVisualInfo);

            if (foundFbConfig && fbConfig != IntPtr.Zero && hasCreateContextArb)
            {
                IntPtr createContextAttribsProc = TryLoadGlxProcAddress("glXCreateContextAttribsARB");
                if (IsValidProcAddress(createContextAttribsProc))
                {
                    glxContext = TryCreateModernGlxContext(
                        display,
                        fbConfig,
                        createContextAttribsProc,
                        hasCreateContextProfile,
                        hasCreateContextRobustness,
                        out modernProfileTag);
                }
            }

            // Step 2: Legacy fallback via glXCreateContext when FBConfig / glXCreateContextAttribsARB is unavailable.
            if (glxContext == IntPtr.Zero)
            {
                IntPtr activeVisualInfo = fbVisualInfo != IntPtr.Zero ? fbVisualInfo : callerVisualInfo;
                if (activeVisualInfo != IntPtr.Zero)
                {
                    glxContext = X11Native.glXCreateContext(display, activeVisualInfo, IntPtr.Zero, true);
                }
                else if (hasVisualInfoSnapshot)
                {
                    unsafe
                    {
                        X11Native.XVisualInfo localVisualInfo = visualInfoSnapshot;
                        glxContext = X11Native.glXCreateContext(display, (IntPtr)(&localVisualInfo), IntPtr.Zero, true);
                    }
                }
                else
                {
                    int[] legacyAttribs =
                    {
                        X11Native.GLX_RGBA,
                        X11Native.GLX_DOUBLEBUFFER,
                        X11Native.GLX_RED_SIZE, 8,
                        X11Native.GLX_GREEN_SIZE, 8,
                        X11Native.GLX_BLUE_SIZE, 8,
                        X11Native.GLX_ALPHA_SIZE, requiresPerPixelAlpha ? 8 : 0,
                        X11Native.GLX_STENCIL_SIZE, 8,
                        GLX_NONE_ATTR
                    };
                    ownedChooseVisualInfo = X11Native.glXChooseVisual(display, screen, legacyAttribs);
                    if (ownedChooseVisualInfo == IntPtr.Zero)
                        return Cleanup("glXChooseFBConfig and glXChooseVisual returned null.");

                    glxContext = X11Native.glXCreateContext(display, ownedChooseVisualInfo, IntPtr.Zero, true);
                }
            }

            if (glxContext == IntPtr.Zero)
                return Cleanup("glXCreateContextAttribsARB and legacy glXCreateContext both failed.");

            if (!X11Native.glXMakeCurrent(display, window, glxContext))
                return Cleanup("glXMakeCurrent failed.");
            madeCurrent = true;

#if NET8_0_OR_GREATER
            IntPtr resetStatusProc = TryResolveGlxGraphicsResetStatusProc();
            uint initialResetStatus = TryInvokeGraphicsResetStatus(resetStatusProc);
            if (IsGraphicsResetStatus(initialResetStatus))
                return Cleanup($"X11 GLX context reported immediate graphics reset ({FormatGraphicsResetStatus(initialResetStatus)}).");
            if (initialResetStatus != X11Native.GL_NO_ERROR)
                resetStatusProc = IntPtr.Zero;
#else
            GlGetGraphicsResetStatusDelegate? resetStatusDelegate = TryResolveGlxGraphicsResetStatusDelegate();
            uint initialResetStatus = TryInvokeGraphicsResetStatus(resetStatusDelegate);
            if (IsGraphicsResetStatus(initialResetStatus))
                return Cleanup($"X11 GLX context reported immediate graphics reset ({FormatGraphicsResetStatus(initialResetStatus)}).");
            if (initialResetStatus != X11Native.GL_NO_ERROR)
                resetStatusDelegate = null;
#endif

            IntPtr rendererPtr = X11Native.glGetString(X11Native.GL_RENDERER);
            string renderer = PtrToStringNative(rendererPtr) ?? "GLX OpenGL";

            if (enableDriverBlacklist &&
                GpuDriverBlacklist.IsBlacklisted(renderer, additionalBlacklistedRenderers))
            {
                return Cleanup($"X11 GLX renderer '{renderer}' is blacklisted.");
            }

            glInterface = GRGlInterface.CreateOpenGl(X11Native.glXGetProcAddressARB) ?? GRGlInterface.Create();
            if (glInterface == null || !glInterface.Validate())
                return Cleanup("Skia GRGlInterface could not be validated for X11 GLX.");

            surfaceHost = SkiaSurfaceHost.TryCreateGl(
                glInterface,
                0,
                width,
                height,
                samples: 0,
                stencilBits: 8,
                enableRetainedLayer: true,
                requiresPerPixelAlpha: requiresPerPixelAlpha);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed on X11 GLX context.");

            surfaceHost.ApplyPerformanceMode(performanceMode);

            if (fbVisualInfo != IntPtr.Zero)
            {
                try { X11Native.XFree(fbVisualInfo); } catch { }
                fbVisualInfo = IntPtr.Zero;
            }

            if (ownedChooseVisualInfo != IntPtr.Zero)
            {
                try { X11Native.XFree(ownedChooseVisualInfo); } catch { }
                ownedChooseVisualInfo = IntPtr.Zero;
            }

#if NET8_0_OR_GREATER
            ResolveGlxSwapIntervalProcs(
                display,
                screen,
                glxExtensions,
                out IntPtr swapIntervalExt,
                out IntPtr swapIntervalMesa,
                out IntPtr swapIntervalSgi);
#else
            ResolveGlxSwapIntervalProcs(
                display,
                screen,
                glxExtensions,
                out GlXSwapIntervalExtDelegate? swapIntervalExt,
                out GlXSwapIntervalMesaDelegate? swapIntervalMesa,
                out GlXSwapIntervalSgiDelegate? swapIntervalSgi);
#endif

            string description = string.IsNullOrEmpty(modernProfileTag)
                ? $"X11 GLX ({renderer})"
                : $"X11 GLX {modernProfileTag} ({renderer})";

            var resources = new GlxContextResources(
                glxContext,
                swapIntervalExt,
                swapIntervalMesa,
                swapIntervalSgi,
#if NET8_0_OR_GREATER
                resetStatusProc,
#else
                resetStatusDelegate,
#endif
                glInterface,
                surfaceHost,
                description);

            return (resources, null);
        }
        catch (Exception ex)
        {
            return Cleanup($"X11 GLX initialization exception: {ex.Message}");
        }

        (GlxContextResources?, string?) Cleanup(string reason)
        {
            if (surfaceHost != null)
            {
                if (!madeCurrent)
                {
                    try { surfaceHost.AbandonGpuContext(); } catch { }
                }
                try { surfaceHost.Dispose(); } catch { }
            }

            if (glInterface != null)
            {
                try { glInterface.Dispose(); } catch { }
            }

            if (glxContext != IntPtr.Zero)
            {
                if (madeCurrent)
                {
                    try { X11Native.glXMakeCurrent(display, IntPtr.Zero, IntPtr.Zero); } catch { }
                }
                try { X11Native.glXDestroyContext(display, glxContext); } catch { }
            }

            if (fbVisualInfo != IntPtr.Zero)
            {
                try { X11Native.XFree(fbVisualInfo); } catch { }
            }

            if (ownedChooseVisualInfo != IntPtr.Zero)
            {
                try { X11Native.XFree(ownedChooseVisualInfo); } catch { }
            }

            return (null, reason);
        }
    }

    private static bool TryChooseMatchingGlxFbConfig(
        IntPtr display,
        int screen,
        IntPtr targetVisualId,
        bool requiresPerPixelAlpha,
        out IntPtr selectedFbConfig,
        out IntPtr selectedVisualInfo)
    {
        selectedFbConfig = IntPtr.Zero;
        selectedVisualInfo = IntPtr.Zero;

        int[] fbAttribs =
        {
            X11Native.GLX_X_RENDERABLE, GLX_TRUE,
            X11Native.GLX_DRAWABLE_TYPE, X11Native.GLX_WINDOW_BIT,
            X11Native.GLX_RENDER_TYPE, X11Native.GLX_RGBA_BIT,
            X11Native.GLX_X_VISUAL_TYPE, X11Native.GLX_TRUE_COLOR,
            X11Native.GLX_RED_SIZE, 8,
            X11Native.GLX_GREEN_SIZE, 8,
            X11Native.GLX_BLUE_SIZE, 8,
            X11Native.GLX_ALPHA_SIZE, requiresPerPixelAlpha ? 8 : 0,
            X11Native.GLX_STENCIL_SIZE, 8,
            X11Native.GLX_DOUBLEBUFFER, GLX_TRUE,
            GLX_NONE_ATTR
        };

        IntPtr fbConfigsPtr = IntPtr.Zero;
        int fbCount;
        try
        {
            fbConfigsPtr = X11Native.glXChooseFBConfig(display, screen, fbAttribs, out fbCount);
        }
        catch
        {
            return false;
        }

        if (fbConfigsPtr == IntPtr.Zero || fbCount <= 0)
        {
            if (fbConfigsPtr != IntPtr.Zero)
            {
                try { X11Native.XFree(fbConfigsPtr); } catch { }
            }
            return false;
        }

        try
        {
            bool hasTargetVisual = targetVisualId != IntPtr.Zero;
            uint wantedVisualId = hasTargetVisual ? unchecked((uint)targetVisualId.ToInt64()) : 0u;

            for (int i = 0; i < fbCount; i++)
            {
                IntPtr candidateConfig = Marshal.ReadIntPtr(fbConfigsPtr, i * IntPtr.Size);
                if (candidateConfig == IntPtr.Zero)
                    continue;

                IntPtr candidateVisualInfo = IntPtr.Zero;
                try
                {
                    candidateVisualInfo = X11Native.glXGetVisualFromFBConfig(display, candidateConfig);
                }
                catch
                {
                    candidateVisualInfo = IntPtr.Zero;
                }

                if (candidateVisualInfo == IntPtr.Zero)
                    continue;

                if (hasTargetVisual)
                {
                    X11Native.XVisualInfo vi = ReadVisualInfo(candidateVisualInfo);
                    if (unchecked((uint)vi.visualid.ToInt64()) == wantedVisualId)
                    {
                        selectedFbConfig = candidateConfig;
                        selectedVisualInfo = candidateVisualInfo;
                        return true;
                    }

                    try { X11Native.XFree(candidateVisualInfo); } catch { }
                }
                else
                {
                    selectedFbConfig = candidateConfig;
                    selectedVisualInfo = candidateVisualInfo;
                    return true;
                }
            }

            return false;
        }
        finally
        {
            try { X11Native.XFree(fbConfigsPtr); } catch { }
        }
    }

    private static IntPtr TryCreateModernGlxContext(
        IntPtr display,
        IntPtr fbConfig,
        IntPtr createContextAttribsProc,
        bool hasCreateContextProfile,
        bool hasCreateContextRobustness,
        out string? profileTag)
    {
        profileTag = null;
        if (display == IntPtr.Zero || fbConfig == IntPtr.Zero || !IsValidProcAddress(createContextAttribsProc))
            return IntPtr.Zero;

#if !NET8_0_OR_GREATER
        GlXCreateContextAttribsArbDelegate createContextAttribs;
        try
        {
            createContextAttribs = Marshal.GetDelegateForFunctionPointer<GlXCreateContextAttribsArbDelegate>(createContextAttribsProc);
        }
        catch
        {
            return IntPtr.Zero;
        }
#endif

        IntPtr Attempt(int[] attribs, string tag, ref string? matchedTag)
        {
            IntPtr ctx = InvokeGlxCreateContextAttribsWithErrorGuard(
                display,
                fbConfig,
#if NET8_0_OR_GREATER
                createContextAttribsProc,
#else
                createContextAttribs,
#endif
                attribs);
            if (ctx != IntPtr.Zero)
                matchedTag = tag;
            return ctx;
        }

        IntPtr glxContext = IntPtr.Zero;

        // 1. Prefer OpenGL 3.3 Compatibility (then Core fallback) WITH robustness when advertised.
        if (hasCreateContextRobustness)
        {
            if (hasCreateContextProfile)
            {
                glxContext = Attempt(
                    new[]
                    {
                        X11Native.GLX_CONTEXT_MAJOR_VERSION_ARB, 3,
                        X11Native.GLX_CONTEXT_MINOR_VERSION_ARB, 3,
                        X11Native.GLX_CONTEXT_PROFILE_MASK_ARB, X11Native.GLX_CONTEXT_COMPATIBILITY_PROFILE_BIT_ARB,
                        X11Native.GLX_CONTEXT_FLAGS_ARB, X11Native.GLX_CONTEXT_ROBUST_ACCESS_BIT_ARB,
                        X11Native.GLX_CONTEXT_RESET_NOTIFICATION_STRATEGY_ARB, X11Native.GLX_LOSE_CONTEXT_ON_RESET_ARB,
                        GLX_NONE_ATTR
                    },
                    "3.3 Compat Robust",
                    ref profileTag);

                if (glxContext == IntPtr.Zero)
                {
                    glxContext = Attempt(
                        new[]
                        {
                            X11Native.GLX_CONTEXT_MAJOR_VERSION_ARB, 3,
                            X11Native.GLX_CONTEXT_MINOR_VERSION_ARB, 3,
                            X11Native.GLX_CONTEXT_PROFILE_MASK_ARB, X11Native.GLX_CONTEXT_CORE_PROFILE_BIT_ARB,
                            X11Native.GLX_CONTEXT_FLAGS_ARB, X11Native.GLX_CONTEXT_ROBUST_ACCESS_BIT_ARB,
                            X11Native.GLX_CONTEXT_RESET_NOTIFICATION_STRATEGY_ARB, X11Native.GLX_LOSE_CONTEXT_ON_RESET_ARB,
                            GLX_NONE_ATTR
                        },
                        "3.3 Core Robust",
                        ref profileTag);
                }
            }
            else
            {
                glxContext = Attempt(
                    new[]
                    {
                        X11Native.GLX_CONTEXT_MAJOR_VERSION_ARB, 3,
                        X11Native.GLX_CONTEXT_MINOR_VERSION_ARB, 3,
                        X11Native.GLX_CONTEXT_FLAGS_ARB, X11Native.GLX_CONTEXT_ROBUST_ACCESS_BIT_ARB,
                        X11Native.GLX_CONTEXT_RESET_NOTIFICATION_STRATEGY_ARB, X11Native.GLX_LOSE_CONTEXT_ON_RESET_ARB,
                        GLX_NONE_ATTR
                    },
                    "3.3 Robust",
                    ref profileTag);
            }
        }

        // 2. Automatic fallback to glXCreateContextAttribsARB without robustness.
        if (glxContext == IntPtr.Zero)
        {
            if (hasCreateContextProfile)
            {
                glxContext = Attempt(
                    new[]
                    {
                        X11Native.GLX_CONTEXT_MAJOR_VERSION_ARB, 3,
                        X11Native.GLX_CONTEXT_MINOR_VERSION_ARB, 3,
                        X11Native.GLX_CONTEXT_PROFILE_MASK_ARB, X11Native.GLX_CONTEXT_COMPATIBILITY_PROFILE_BIT_ARB,
                        GLX_NONE_ATTR
                    },
                    "3.3 Compat",
                    ref profileTag);

                if (glxContext == IntPtr.Zero)
                {
                    glxContext = Attempt(
                        new[]
                        {
                            X11Native.GLX_CONTEXT_MAJOR_VERSION_ARB, 3,
                            X11Native.GLX_CONTEXT_MINOR_VERSION_ARB, 3,
                            X11Native.GLX_CONTEXT_PROFILE_MASK_ARB, X11Native.GLX_CONTEXT_CORE_PROFILE_BIT_ARB,
                            GLX_NONE_ATTR
                        },
                        "3.3 Core",
                        ref profileTag);
                }
            }
            else
            {
                glxContext = Attempt(
                    new[]
                    {
                        X11Native.GLX_CONTEXT_MAJOR_VERSION_ARB, 3,
                        X11Native.GLX_CONTEXT_MINOR_VERSION_ARB, 3,
                        GLX_NONE_ATTR
                    },
                    "3.3",
                    ref profileTag);
            }
        }

        // 3. Fallback to driver-default attributes on FBConfig before falling back to legacy glXCreateContext.
        if (glxContext == IntPtr.Zero)
        {
            glxContext = Attempt(new[] { GLX_NONE_ATTR }, "FBConfig", ref profileTag);
        }

        return glxContext;
    }

    private static IntPtr InvokeGlxCreateContextAttribsWithErrorGuard(
        IntPtr display,
        IntPtr fbConfig,
#if NET8_0_OR_GREATER
        IntPtr createContextAttribsProc,
#else
        GlXCreateContextAttribsArbDelegate createContextAttribs,
#endif
        int[] attribs)
    {
        lock (s_scopedX11ErrorLock)
        {
            s_scopedX11ErrorOccurred = false;
            IntPtr prevHandler = InstallScopedX11ErrorHandler();
            IntPtr ctx = IntPtr.Zero;
            try
            {
#if NET8_0_OR_GREATER
                unsafe
                {
                    fixed (int* pAttribs = attribs)
                    {
                        ctx = ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int, int*, IntPtr>)createContextAttribsProc)(
                            display,
                            fbConfig,
                            IntPtr.Zero,
                            GLX_TRUE,
                            pAttribs);
                    }
                }
#else
                ctx = createContextAttribs(display, fbConfig, IntPtr.Zero, GLX_TRUE, attribs);
#endif
                try { X11Native.XSync(display, false); } catch { }

                if (s_scopedX11ErrorOccurred)
                {
                    if (ctx != IntPtr.Zero)
                    {
                        try { X11Native.glXDestroyContext(display, ctx); } catch { }
                        ctx = IntPtr.Zero;
                    }
                }

                return ctx;
            }
            catch
            {
                if (ctx != IntPtr.Zero)
                {
                    try { X11Native.glXDestroyContext(display, ctx); } catch { }
                }
                return IntPtr.Zero;
            }
            finally
            {
                RestoreScopedX11ErrorHandler(prevHandler);
            }
        }
    }

#if NET8_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static int OnScopedX11Error(IntPtr display, IntPtr errorEventPtr)
    {
        s_scopedX11ErrorOccurred = true;
        return 0;
    }

    private static IntPtr InstallScopedX11ErrorHandler()
    {
        try
        {
            unsafe
            {
                delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int> handlerPtr = &OnScopedX11Error;
                return X11Native.XSetErrorHandler((IntPtr)handlerPtr);
            }
        }
        catch
        {
            return IntPtr.Zero;
        }
    }
#else
    private static int OnScopedX11Error(IntPtr display, ref X11Native.XErrorEvent errorEvent)
    {
        s_scopedX11ErrorOccurred = true;
        return 0;
    }

    private static IntPtr InstallScopedX11ErrorHandler()
    {
        try
        {
            return X11Native.XSetErrorHandler(s_scopedX11ErrorHandler);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }
#endif

    private static void RestoreScopedX11ErrorHandler(IntPtr previousHandler)
    {
        try
        {
            X11Native.XSetErrorHandler(previousHandler);
        }
        catch
        {
            // Ignore handler restoration errors if display is tearing down.
        }
    }

    private static bool IsRecoverableEglError(int eglError) =>
        eglError == X11Native.EGL_CONTEXT_LOST ||
        eglError == X11Native.EGL_BAD_SURFACE ||
        eglError == X11Native.EGL_BAD_CONTEXT;

    private static bool IsGraphicsResetStatus(uint glResetStatus) =>
        glResetStatus == X11Native.GL_GUILTY_CONTEXT_RESET_ARB ||
        glResetStatus == X11Native.GL_INNOCENT_CONTEXT_RESET_ARB ||
        glResetStatus == X11Native.GL_UNKNOWN_CONTEXT_RESET_ARB;

    private static int GetEglErrorSafe()
    {
        try
        {
            return X11Native.eglGetError();
        }
        catch
        {
            return 0;
        }
    }

    private static string FormatEglError(int eglError) => eglError switch
    {
        X11Native.EGL_SUCCESS => "EGL_SUCCESS (0x3000)",
        EGL_NOT_INITIALIZED => "EGL_NOT_INITIALIZED (0x3001)",
        X11Native.EGL_BAD_CONTEXT => "EGL_BAD_CONTEXT (0x3006)",
        EGL_BAD_DISPLAY => "EGL_BAD_DISPLAY (0x3008)",
        X11Native.EGL_BAD_NATIVE_WINDOW => "EGL_BAD_NATIVE_WINDOW (0x300B)",
        X11Native.EGL_BAD_SURFACE => "EGL_BAD_SURFACE (0x300D)",
        X11Native.EGL_CONTEXT_LOST => "EGL_CONTEXT_LOST (0x300E)",
        0 => "EGL_UNKNOWN (0x0000)",
        _ => $"EGL error 0x{eglError:X4}"
    };

    private static string FormatGraphicsResetStatus(uint glResetStatus)
    {
        if (glResetStatus == X11Native.GL_NO_ERROR)
            return "GL_NO_ERROR (0x0000)";
        if (glResetStatus == X11Native.GL_GUILTY_CONTEXT_RESET_ARB)
            return "GL_GUILTY_CONTEXT_RESET_ARB (0x8253)";
        if (glResetStatus == X11Native.GL_INNOCENT_CONTEXT_RESET_ARB)
            return "GL_INNOCENT_CONTEXT_RESET_ARB (0x8254)";
        if (glResetStatus == X11Native.GL_UNKNOWN_CONTEXT_RESET_ARB)
            return "GL_UNKNOWN_CONTEXT_RESET_ARB (0x8255)";
        return $"GL reset status 0x{glResetStatus:X4}";
    }

    private static bool IsValidProcAddress(IntPtr procPtr)
    {
        if (procPtr == IntPtr.Zero)
            return false;
        long addr = procPtr.ToInt64();
        return addr != -1L;
    }

    private static X11Native.XVisualInfo ReadVisualInfo(IntPtr visualInfoPtr)
    {
#if NET8_0_OR_GREATER
        unsafe
        {
            return *(X11Native.XVisualInfo*)visualInfoPtr;
        }
#else
        return Marshal.PtrToStructure<X11Native.XVisualInfo>(visualInfoPtr);
#endif
    }

    private static string[] SnapshotAdditionalBlacklistedRenderers(IReadOnlyList<string>? renderers)
    {
        if (renderers == null || renderers.Count == 0)
            return Array.Empty<string>();

        string[] copy = new string[renderers.Count];
        for (int i = 0; i < renderers.Count; i++)
            copy[i] = renderers[i];
        return copy;
    }

    private static bool TryAcquireEglDisplay(
        IntPtr x11Display,
        out IntPtr eglDisplay,
        out int major,
        out int minor,
        out string? failureReason)
    {
        lock (s_eglDisplayLock)
        {
            if (s_eglDisplays.TryGetValue(x11Display, out EglDisplayRef? existing) &&
                existing.EglDisplay != IntPtr.Zero)
            {
                existing.RefCount++;
                eglDisplay = existing.EglDisplay;
                major = existing.Major;
                minor = existing.Minor;
                failureReason = null;
                return true;
            }

            IntPtr displayHandle = X11Native.eglGetDisplay(x11Display);
            if (displayHandle == IntPtr.Zero)
            {
                eglDisplay = IntPtr.Zero;
                major = 0;
                minor = 0;
                failureReason = "eglGetDisplay failed for X11 display.";
                return false;
            }

            if (X11Native.eglInitialize(displayHandle, out int initMajor, out int initMinor) == 0)
            {
                eglDisplay = IntPtr.Zero;
                major = 0;
                minor = 0;
                failureReason = "eglInitialize failed.";
                return false;
            }

            s_eglDisplays[x11Display] = new EglDisplayRef
            {
                EglDisplay = displayHandle,
                Major = initMajor,
                Minor = initMinor,
                RefCount = 1
            };

            eglDisplay = displayHandle;
            major = initMajor;
            minor = initMinor;
            failureReason = null;
            return true;
        }
    }

    private static void ReleaseEglDisplay(IntPtr x11Display)
    {
        IntPtr displayToTerminate = IntPtr.Zero;
        lock (s_eglDisplayLock)
        {
            if (s_eglDisplays.TryGetValue(x11Display, out EglDisplayRef? entry))
            {
                entry.RefCount--;
                if (entry.RefCount <= 0)
                {
                    s_eglDisplays.Remove(x11Display);
                    displayToTerminate = entry.EglDisplay;
                }
            }
        }

        if (displayToTerminate != IntPtr.Zero)
        {
            try
            {
                X11Native.eglTerminate(displayToTerminate);
            }
            catch
            {
                // Ignore EGL teardown errors on closing display connections.
            }
        }
    }

    private static IntPtr ResolveWindowVisualId(IntPtr display, IntPtr window, IntPtr explicitVisualId)
    {
        if (explicitVisualId != IntPtr.Zero)
            return explicitVisualId;

        try
        {
            if (X11Native.XGetWindowAttributes(display, window, out X11Native.XWindowAttributes attrs) != 0 &&
                attrs.visual != IntPtr.Zero)
            {
                return X11Native.XVisualIDFromVisual(attrs.visual);
            }
        }
        catch
        {
            // Fall back to default EGL/GLX config selection when visual ID query fails.
        }

        return IntPtr.Zero;
    }

    private static bool TryChooseMatchingEglConfig(
        IntPtr eglDisplay,
        int[] attribs,
        IntPtr targetVisualId,
        out IntPtr selectedConfig)
    {
        selectedConfig = IntPtr.Zero;
        IntPtr[] configs = new IntPtr[256];
        if (X11Native.eglChooseConfig(eglDisplay, attribs, configs, configs.Length, out int numConfig) == 0 ||
            numConfig <= 0)
        {
            return false;
        }

        int count = Math.Min(numConfig, configs.Length);
        if (targetVisualId != IntPtr.Zero)
        {
            uint wantedVisualId = unchecked((uint)targetVisualId.ToInt64());
            for (int i = 0; i < count; i++)
            {
                IntPtr cfg = configs[i];
                if (cfg != IntPtr.Zero &&
                    X11Native.eglGetConfigAttrib(eglDisplay, cfg, X11Native.EGL_NATIVE_VISUAL_ID, out int nativeVisualId) != 0 &&
                    unchecked((uint)nativeVisualId) == wantedVisualId)
                {
                    selectedConfig = cfg;
                    return true;
                }
            }

            // Do not fall back to a mismatched visual (causes EGL_BAD_MATCH or black alpha on 32-bit ARGB windows).
            return false;
        }

        selectedConfig = configs[0];
        return selectedConfig != IntPtr.Zero;
    }

    private static string? QueryRendererViaProc(Func<string, IntPtr> getProc)
    {
        IntPtr fn = getProc("glGetString");
        if (!IsValidProcAddress(fn))
            return null;

        IntPtr strPtr;
#if NET8_0_OR_GREATER
        unsafe
        {
            strPtr = ((delegate* unmanaged[Cdecl]<uint, IntPtr>)fn)(X11Native.GL_RENDERER);
        }
#else
        var glGetString = Marshal.GetDelegateForFunctionPointer<GlGetStringDelegate>(fn);
        strPtr = glGetString(X11Native.GL_RENDERER);
#endif
        return PtrToStringNative(strPtr);
    }

    private static string? PtrToStringNative(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
            return null;

#if NET8_0_OR_GREATER
        return Marshal.PtrToStringUTF8(ptr);
#else
        return Marshal.PtrToStringAnsi(ptr);
#endif
    }

    private static string? QueryGlxExtensionsString(IntPtr display, int screen)
    {
        try
        {
            return PtrToStringNative(X11Native.glXQueryExtensionsString(display, screen));
        }
        catch
        {
            return null;
        }
    }

    private static IntPtr TryLoadGlxProcAddress(string procName)
    {
        IntPtr proc = IntPtr.Zero;
        try
        {
            proc = X11Native.glXGetProcAddressARB(procName);
        }
        catch
        {
            proc = IntPtr.Zero;
        }

        if (!IsValidProcAddress(proc))
        {
            try
            {
                proc = X11Native.glXGetProcAddress(procName);
            }
            catch
            {
                proc = IntPtr.Zero;
            }
        }

        return IsValidProcAddress(proc) ? proc : IntPtr.Zero;
    }

    private static IntPtr TryLoadEglProcAddress(string procName)
    {
        try
        {
            IntPtr proc = X11Native.eglGetProcAddress(procName);
            return IsValidProcAddress(proc) ? proc : IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private static IntPtr TryResolveGlxGraphicsResetStatusProc()
    {
        IntPtr proc = TryLoadGlxProcAddress("glGetGraphicsResetStatusARB");
        if (IsValidProcAddress(proc))
            return proc;

        proc = TryLoadGlxProcAddress("glGetGraphicsResetStatus");
        if (IsValidProcAddress(proc))
            return proc;

        proc = TryLoadGlxProcAddress("glGetGraphicsResetStatusKHR");
        return IsValidProcAddress(proc) ? proc : IntPtr.Zero;
    }

    private static IntPtr TryResolveEglGraphicsResetStatusProc()
    {
        IntPtr proc = TryLoadEglProcAddress("glGetGraphicsResetStatusARB");
        if (IsValidProcAddress(proc))
            return proc;

        proc = TryLoadEglProcAddress("glGetGraphicsResetStatus");
        if (IsValidProcAddress(proc))
            return proc;

        proc = TryLoadEglProcAddress("glGetGraphicsResetStatusKHR");
        if (IsValidProcAddress(proc))
            return proc;

        proc = TryLoadEglProcAddress("glGetGraphicsResetStatusEXT");
        return IsValidProcAddress(proc) ? proc : IntPtr.Zero;
    }

#if NET8_0_OR_GREATER
    private static unsafe uint TryInvokeGraphicsResetStatus(IntPtr resetStatusProc)
    {
        if (!IsValidProcAddress(resetStatusProc))
            return X11Native.GL_NO_ERROR;

        try
        {
            return ((delegate* unmanaged[Cdecl]<uint>)resetStatusProc)();
        }
        catch
        {
            return X11Native.GL_NO_ERROR;
        }
    }

    private static void ResolveGlxSwapIntervalProcs(
        IntPtr display,
        int screen,
        string? cachedExtensions,
        out IntPtr swapIntervalExtProc,
        out IntPtr swapIntervalMesaProc,
        out IntPtr swapIntervalSgiProc)
    {
        swapIntervalExtProc = IntPtr.Zero;
        swapIntervalMesaProc = IntPtr.Zero;
        swapIntervalSgiProc = IntPtr.Zero;

        string? extensions = cachedExtensions ?? QueryGlxExtensionsString(display, screen);
        bool filterByExtensions = !string.IsNullOrWhiteSpace(extensions);

        if (!filterByExtensions || HasExtensionToken(extensions, "GLX_EXT_swap_control"))
        {
            swapIntervalExtProc = TryLoadGlxProcAddress("glXSwapIntervalEXT");
            if (swapIntervalExtProc != IntPtr.Zero)
                return;
        }

        if (!filterByExtensions || HasExtensionToken(extensions, "GLX_MESA_swap_control"))
        {
            swapIntervalMesaProc = TryLoadGlxProcAddress("glXSwapIntervalMESA");
            if (swapIntervalMesaProc != IntPtr.Zero)
                return;
        }

        if (!filterByExtensions || HasExtensionToken(extensions, "GLX_SGI_swap_control"))
        {
            swapIntervalSgiProc = TryLoadGlxProcAddress("glXSwapIntervalSGI");
        }
    }
#else
    private static GlGetGraphicsResetStatusDelegate? TryResolveGlxGraphicsResetStatusDelegate()
    {
        IntPtr proc = TryResolveGlxGraphicsResetStatusProc();
        if (!IsValidProcAddress(proc))
            return null;

        try
        {
            return Marshal.GetDelegateForFunctionPointer<GlGetGraphicsResetStatusDelegate>(proc);
        }
        catch
        {
            return null;
        }
    }

    private static GlGetGraphicsResetStatusDelegate? TryResolveEglGraphicsResetStatusDelegate()
    {
        IntPtr proc = TryResolveEglGraphicsResetStatusProc();
        if (!IsValidProcAddress(proc))
            return null;

        try
        {
            return Marshal.GetDelegateForFunctionPointer<GlGetGraphicsResetStatusDelegate>(proc);
        }
        catch
        {
            return null;
        }
    }

    private static uint TryInvokeGraphicsResetStatus(GlGetGraphicsResetStatusDelegate? resetStatus)
    {
        if (resetStatus == null)
            return X11Native.GL_NO_ERROR;

        try
        {
            return resetStatus();
        }
        catch
        {
            return X11Native.GL_NO_ERROR;
        }
    }

    private static void ResolveGlxSwapIntervalProcs(
        IntPtr display,
        int screen,
        string? cachedExtensions,
        out GlXSwapIntervalExtDelegate? swapIntervalExt,
        out GlXSwapIntervalMesaDelegate? swapIntervalMesa,
        out GlXSwapIntervalSgiDelegate? swapIntervalSgi)
    {
        swapIntervalExt = null;
        swapIntervalMesa = null;
        swapIntervalSgi = null;

        string? extensions = cachedExtensions ?? QueryGlxExtensionsString(display, screen);
        bool filterByExtensions = !string.IsNullOrWhiteSpace(extensions);

        if (!filterByExtensions || HasExtensionToken(extensions, "GLX_EXT_swap_control"))
        {
            swapIntervalExt = TryLoadGlxDelegate<GlXSwapIntervalExtDelegate>("glXSwapIntervalEXT");
            if (swapIntervalExt != null)
                return;
        }

        if (!filterByExtensions || HasExtensionToken(extensions, "GLX_MESA_swap_control"))
        {
            swapIntervalMesa = TryLoadGlxDelegate<GlXSwapIntervalMesaDelegate>("glXSwapIntervalMESA");
            if (swapIntervalMesa != null)
                return;
        }

        if (!filterByExtensions || HasExtensionToken(extensions, "GLX_SGI_swap_control"))
        {
            swapIntervalSgi = TryLoadGlxDelegate<GlXSwapIntervalSgiDelegate>("glXSwapIntervalSGI");
        }
    }

    private static T? TryLoadGlxDelegate<T>(string procName) where T : Delegate
    {
        IntPtr proc = TryLoadGlxProcAddress(procName);
        if (proc == IntPtr.Zero)
            return null;

        try
        {
            return Marshal.GetDelegateForFunctionPointer<T>(proc);
        }
        catch
        {
            return null;
        }
    }
#endif

    private static bool HasExtensionToken(string? extensions, string token)
    {
        if (string.IsNullOrWhiteSpace(extensions))
            return false;

        int start = 0;
        int length = extensions!.Length;
        while (start < length)
        {
            while (start < length && char.IsWhiteSpace(extensions[start]))
                start++;

            int end = start;
            while (end < length && !char.IsWhiteSpace(extensions[end]))
                end++;

            if (end - start == token.Length &&
                string.Compare(extensions, start, token, 0, token.Length, StringComparison.Ordinal) == 0)
            {
                return true;
            }

            start = end + 1;
        }

        return false;
    }
}
