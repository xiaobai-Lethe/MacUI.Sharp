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
/// GLX (<c>libGL.so.1</c>) with Avalonia-style persistent GPU offscreen backing layer,
/// ref-counted shared <c>EGLDisplay</c>, native X11 visual-ID matching, thread-affinity guards,
/// dynamic VSync switching, pooled canvas reuse, and automatic GPU driver blacklist enforcement.
/// </summary>
public sealed class X11GlxEglPresenter : ISurfacePresenter, IRetainedSurfaceCapability
{
#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr GlGetStringDelegate(uint name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void GlXSwapIntervalExtDelegate(IntPtr display, IntPtr drawable, int interval);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GlXSwapIntervalMesaDelegate(uint interval);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GlXSwapIntervalSgiDelegate(int interval);
#endif

    private sealed class EglDisplayRef
    {
        public IntPtr EglDisplay;
        public int Major;
        public int Minor;
        public int RefCount;
    }

    private static readonly object s_eglDisplayLock = new();
    private static readonly Dictionary<IntPtr, EglDisplayRef> s_eglDisplays = new();

    private readonly int _ownerThreadId;
    private readonly RenderBackendType _backendType;
    private readonly IntPtr _x11Display;
    private readonly IntPtr _x11Window;
    private readonly IntPtr _eglDisplay;
    private readonly IntPtr _eglSurface;
    private readonly IntPtr _eglContext;
    private readonly IntPtr _glxContext;
#if NET8_0_OR_GREATER
    private readonly IntPtr _glxSwapIntervalExtProc;
    private readonly IntPtr _glxSwapIntervalMesaProc;
    private readonly IntPtr _glxSwapIntervalSgiProc;
#else
    private readonly GlXSwapIntervalExtDelegate? _glxSwapIntervalExt;
    private readonly GlXSwapIntervalMesaDelegate? _glxSwapIntervalMesa;
    private readonly GlXSwapIntervalSgiDelegate? _glxSwapIntervalSgi;
#endif
    private readonly GRGlInterface _glInterface;
    private readonly SkiaSurfaceHost _surfaceHost;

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
    private int _disposeRequested;
    private int _teardownCompleted;
    private volatile bool _disposed;

    private X11GlxEglPresenter(
        RenderBackendType backendType,
        IntPtr x11Display,
        IntPtr x11Window,
        IntPtr eglDisplay,
        IntPtr eglSurface,
        IntPtr eglContext,
        IntPtr glxContext,
#if NET8_0_OR_GREATER
        IntPtr glxSwapIntervalExtProc,
        IntPtr glxSwapIntervalMesaProc,
        IntPtr glxSwapIntervalSgiProc,
#else
        GlXSwapIntervalExtDelegate? glxSwapIntervalExt,
        GlXSwapIntervalMesaDelegate? glxSwapIntervalMesa,
        GlXSwapIntervalSgiDelegate? glxSwapIntervalSgi,
#endif
        MacPerformanceMode performanceMode,
        GRGlInterface glInterface,
        SkiaSurfaceHost surfaceHost,
        int width,
        int height,
        string rendererDescription)
    {
        _ownerThreadId = Environment.CurrentManagedThreadId;
        _backendType = backendType;
        _x11Display = x11Display;
        _x11Window = x11Window;
        _eglDisplay = eglDisplay;
        _eglSurface = eglSurface;
        _eglContext = eglContext;
        _glxContext = glxContext;
#if NET8_0_OR_GREATER
        _glxSwapIntervalExtProc = glxSwapIntervalExtProc;
        _glxSwapIntervalMesaProc = glxSwapIntervalMesaProc;
        _glxSwapIntervalSgiProc = glxSwapIntervalSgiProc;
#else
        _glxSwapIntervalExt = glxSwapIntervalExt;
        _glxSwapIntervalMesa = glxSwapIntervalMesa;
        _glxSwapIntervalSgi = glxSwapIntervalSgi;
#endif
        _desiredPerformanceMode = (int)performanceMode;
        _appliedPerformanceMode = performanceMode;
        _glInterface = glInterface;
        _surfaceHost = surfaceHost;
        _width = width;
        _height = height;
        RendererDescription = rendererDescription;
    }

    public RenderBackendType BackendType => _backendType;
    public string RendererDescription { get; }

    /// <summary>
    /// Gets a value indicating whether the underlying EGL/GLX surface or context was lost or failed to resize
    /// and requires presenter recreation or CPU fallback.
    /// </summary>
    public bool NeedsSurfaceReset => _needsSurfaceReset || (!_disposed && _surfaceHost.IsGpuContextLost);

    /// <summary>
    /// Gets a value indicating whether the EGL/GLX graphics context has been lost.
    /// </summary>
    public bool IsContextLost => NeedsSurfaceReset;

    /// <inheritdoc />
    public bool SupportsPreservedBackBuffer => !_disposed && !NeedsSurfaceReset && _surfaceHost.SupportsPreservedBackBuffer;

    /// <inheritdoc />
    public bool IsRetainedGpuLayerActive => !_disposed && !NeedsSurfaceReset && _surfaceHost.IsRetainedGpuLayerActive;

    /// <inheritdoc />
    public long GpuResourceCacheBytes => _disposed || NeedsSurfaceReset ? 0L : _surfaceHost.GpuResourceCacheBytes;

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

        IntPtr eglDisplay = IntPtr.Zero;
        bool acquiredEglDisplay = false;
        IntPtr eglSurface = IntPtr.Zero;
        IntPtr eglContext = IntPtr.Zero;
        bool madeCurrent = false;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? surfaceHost = null;

        try
        {
            if (!TryAcquireEglDisplay(display, out eglDisplay, out int major, out int minor, out string? initFailure))
                return Cleanup(initFailure ?? "eglInitialize failed.");
            acquiredEglDisplay = true;

            X11Native.eglBindAPI(X11Native.EGL_OPENGL_ES_API);

            IntPtr targetVisualId = ResolveWindowVisualId(display, window, visualId);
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

            bool es3 = TryChooseMatchingEglConfig(eglDisplay, es3Attribs, targetVisualId, out IntPtr config);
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
                if (!TryChooseMatchingEglConfig(eglDisplay, es2Attribs, targetVisualId, out config))
                    return Cleanup("eglChooseConfig failed to locate a matching EGL config.");
            }

            eglSurface = X11Native.eglCreateWindowSurface(eglDisplay, config, window, null);
            if (eglSurface == IntPtr.Zero)
                return Cleanup("eglCreateWindowSurface failed.");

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
                return Cleanup("eglCreateContext failed.");

            if (X11Native.eglMakeCurrent(eglDisplay, eglSurface, eglSurface, eglContext) == 0)
                return Cleanup("eglMakeCurrent failed.");
            madeCurrent = true;

            string renderer = QueryRendererViaProc(X11Native.eglGetProcAddress) ?? "X11 EGL OpenGL ES";
            if (options.EnableDriverBlacklist &&
                GpuDriverBlacklist.IsBlacklisted(renderer, options.AdditionalBlacklistedRenderers))
            {
                return Cleanup($"X11 EGL renderer '{renderer}' is blacklisted.");
            }

            glInterface = GRGlInterface.CreateGles(X11Native.eglGetProcAddress)
                ?? GRGlInterface.Create(X11Native.eglGetProcAddress);
            if (glInterface == null || !glInterface.Validate())
                return Cleanup("Skia GRGlInterface could not be validated for X11 EGL.");

            surfaceHost = SkiaSurfaceHost.TryCreateGl(
                glInterface,
                0,
                safeW,
                safeH,
                samples: 0,
                stencilBits: 8,
                enableRetainedLayer: true,
                requiresPerPixelAlpha: requiresPerPixelAlpha);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed on X11 EGL context.");

            surfaceHost.ApplyPerformanceMode(options.PerformanceMode);

            string description = $"X11 EGL {major}.{minor} ({renderer})";
            var presenter = new X11GlxEglPresenter(
                RenderBackendType.Egl,
                display,
                window,
                eglDisplay,
                eglSurface,
                eglContext,
                IntPtr.Zero,
#if NET8_0_OR_GREATER
                glxSwapIntervalExtProc: IntPtr.Zero,
                glxSwapIntervalMesaProc: IntPtr.Zero,
                glxSwapIntervalSgiProc: IntPtr.Zero,
#else
                glxSwapIntervalExt: null,
                glxSwapIntervalMesa: null,
                glxSwapIntervalSgi: null,
#endif
                options.PerformanceMode,
                glInterface,
                surfaceHost,
                safeW,
                safeH,
                description);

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

            return (presenter, description, null);
        }
        catch (Exception ex)
        {
            return Cleanup($"X11 EGL initialization exception: {ex.Message}");
        }

        (X11GlxEglPresenter?, string, string?) Cleanup(string reason)
        {
            if (surfaceHost != null)
            {
                if (!madeCurrent)
                    surfaceHost.AbandonGpuContext();
                surfaceHost.Dispose();
            }

            glInterface?.Dispose();

            if (eglDisplay != IntPtr.Zero)
            {
                if (madeCurrent)
                    X11Native.eglMakeCurrent(eglDisplay, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (eglContext != IntPtr.Zero)
                    X11Native.eglDestroyContext(eglDisplay, eglContext);
                if (eglSurface != IntPtr.Zero)
                    X11Native.eglDestroySurface(eglDisplay, eglSurface);
            }

            if (acquiredEglDisplay)
                ReleaseEglDisplay(display);

            return (null, string.Empty, reason);
        }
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

        IntPtr ownedVisualInfo = IntPtr.Zero;
        IntPtr glxContext = IntPtr.Zero;
        bool madeCurrent = false;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? surfaceHost = null;

        try
        {
            int screen = X11Native.XDefaultScreen(display);
            IntPtr activeVisualInfo = visualInfo;
            if (activeVisualInfo == IntPtr.Zero)
            {
                int[] attribs =
                {
                    X11Native.GLX_RGBA,
                    X11Native.GLX_DOUBLEBUFFER,
                    X11Native.GLX_RED_SIZE, 8,
                    X11Native.GLX_GREEN_SIZE, 8,
                    X11Native.GLX_BLUE_SIZE, 8,
                    X11Native.GLX_ALPHA_SIZE, requiresPerPixelAlpha ? 8 : 0,
                    X11Native.GLX_STENCIL_SIZE, 8,
                    0
                };
                ownedVisualInfo = X11Native.glXChooseVisual(display, screen, attribs);
                activeVisualInfo = ownedVisualInfo;
            }

            if (activeVisualInfo == IntPtr.Zero)
                return Cleanup("glXChooseVisual returned null.");

            glxContext = X11Native.glXCreateContext(display, activeVisualInfo, IntPtr.Zero, true);
            if (glxContext == IntPtr.Zero)
                return Cleanup("glXCreateContext failed.");

            if (!X11Native.glXMakeCurrent(display, window, glxContext))
                return Cleanup("glXMakeCurrent failed.");
            madeCurrent = true;

            IntPtr rendererPtr = X11Native.glGetString(X11Native.GL_RENDERER);
            string renderer = PtrToStringNative(rendererPtr) ?? "GLX OpenGL";

            if (options.EnableDriverBlacklist &&
                GpuDriverBlacklist.IsBlacklisted(renderer, options.AdditionalBlacklistedRenderers))
            {
                return Cleanup($"X11 GLX renderer '{renderer}' is blacklisted.");
            }

            glInterface = GRGlInterface.CreateOpenGl(X11Native.glXGetProcAddressARB) ?? GRGlInterface.Create();
            if (glInterface == null || !glInterface.Validate())
                return Cleanup("Skia GRGlInterface could not be validated for X11 GLX.");

            surfaceHost = SkiaSurfaceHost.TryCreateGl(
                glInterface,
                0,
                safeW,
                safeH,
                samples: 0,
                stencilBits: 8,
                enableRetainedLayer: true,
                requiresPerPixelAlpha: requiresPerPixelAlpha);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed on X11 GLX context.");

            surfaceHost.ApplyPerformanceMode(options.PerformanceMode);

            if (ownedVisualInfo != IntPtr.Zero)
            {
                X11Native.XFree(ownedVisualInfo);
                ownedVisualInfo = IntPtr.Zero;
            }

#if NET8_0_OR_GREATER
            ResolveGlxSwapIntervalProcs(
                display,
                screen,
                out IntPtr swapIntervalExt,
                out IntPtr swapIntervalMesa,
                out IntPtr swapIntervalSgi);
#else
            ResolveGlxSwapIntervalProcs(
                display,
                screen,
                out GlXSwapIntervalExtDelegate? swapIntervalExt,
                out GlXSwapIntervalMesaDelegate? swapIntervalMesa,
                out GlXSwapIntervalSgiDelegate? swapIntervalSgi);
#endif

            string description = $"X11 GLX ({renderer})";
            var presenter = new X11GlxEglPresenter(
                RenderBackendType.Glx,
                display,
                window,
                IntPtr.Zero,
                IntPtr.Zero,
                IntPtr.Zero,
                glxContext,
                swapIntervalExt,
                swapIntervalMesa,
                swapIntervalSgi,
                options.PerformanceMode,
                glInterface,
                surfaceHost,
                safeW,
                safeH,
                description);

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

            return (presenter, description, null);
        }
        catch (Exception ex)
        {
            return Cleanup($"X11 GLX initialization exception: {ex.Message}");
        }

        (X11GlxEglPresenter?, string, string?) Cleanup(string reason)
        {
            if (surfaceHost != null)
            {
                if (!madeCurrent)
                    surfaceHost.AbandonGpuContext();
                surfaceHost.Dispose();
            }

            glInterface?.Dispose();

            if (glxContext != IntPtr.Zero)
            {
                if (madeCurrent)
                    X11Native.glXMakeCurrent(display, IntPtr.Zero, IntPtr.Zero);
                X11Native.glXDestroyContext(display, glxContext);
            }

            if (ownedVisualInfo != IntPtr.Zero)
                X11Native.XFree(ownedVisualInfo);

            return (null, string.Empty, reason);
        }
    }

    public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
    {
        if (_disposed || NeedsSurfaceReset || Environment.CurrentManagedThreadId != _ownerThreadId)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);

        if (!MakeCurrent())
        {
            MarkContextLost();
            return null;
        }

        ApplyPendingContextStateOnCurrentThread();

        if (safeW != _width || safeH != _height)
        {
            try
            {
                _surfaceHost.Resize(safeW, safeH, 0);
                _width = safeW;
                _height = safeH;
            }
            catch
            {
                MarkContextLost();
                return null;
            }
        }

        if (_surfaceHost.IsGpuContextLost)
        {
            MarkContextLost();
            return null;
        }

        _activeCanvas = _surfaceHost.BorrowCanvas();
        SKCanvas nativeCanvas = _activeCanvas.NativeCanvas;
        if (nativeCanvas.SaveCount > 1)
            nativeCanvas.RestoreToCount(1);
        nativeCanvas.ResetMatrix();
        _activeCanvas.Save();
        if (dpiScale > 0f && Math.Abs(dpiScale - 1f) > 0.001f)
            _activeCanvas.Scale(dpiScale, dpiScale);

        return _activeCanvas;
    }

    public void EndFrame()
    {
        if (_disposed || Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        if (_activeCanvas != null)
        {
            _activeCanvas.Restore();
            _activeCanvas = null;
        }

        if (NeedsSurfaceReset)
            return;

        if (!MakeCurrent())
        {
            MarkContextLost();
            return;
        }

        try
        {
            _surfaceHost.Flush();

            if (_backendType == RenderBackendType.Egl)
            {
                if (X11Native.eglSwapBuffers(_eglDisplay, _eglSurface) == 0)
                {
                    CheckEglContextLoss(treatUnknownErrorAsLost: true);
                }
            }
            else
            {
                X11Native.glFlush();
                X11Native.glXSwapBuffers(_x11Display, _x11Window);
            }
        }
        catch
        {
            MarkContextLost();
        }
    }

    public void Resize(int pixelWidth, int pixelHeight)
    {
        if (_disposed || NeedsSurfaceReset || Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        if (safeW == _width && safeH == _height)
            return;

        if (!MakeCurrent())
        {
            MarkContextLost();
            return;
        }

        try
        {
            _surfaceHost.Resize(safeW, safeH, 0);
            _width = safeW;
            _height = safeH;
        }
        catch
        {
            MarkContextLost();
        }
    }

    /// <inheritdoc />
    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        if (_disposed)
            return;

        _desiredPerformanceMode = (int)mode;
        if (Environment.CurrentManagedThreadId != _ownerThreadId || NeedsSurfaceReset)
            return;

        if (_appliedPerformanceMode == mode)
            return;

        if (MakeCurrent())
        {
            _surfaceHost.ApplyPerformanceMode(mode);
            _appliedPerformanceMode = mode;
        }
        else
        {
            MarkContextLost();
        }
    }

    /// <inheritdoc />
    public void SetVSyncEnabled(bool enabled)
    {
        if (_disposed)
            return;

        _desiredVsyncEnabled = enabled;
        _hasDesiredVsync = true;

        if (Environment.CurrentManagedThreadId != _ownerThreadId || NeedsSurfaceReset)
            return;

        if (_appliedVsyncEnabled.HasValue && _appliedVsyncEnabled.Value == enabled)
            return;

        if (!MakeCurrent())
        {
            MarkContextLost();
            return;
        }

        ApplySwapIntervalOnCurrentContext(enabled);
    }

    /// <inheritdoc />
    public void PurgeIdleResources()
    {
        if (_disposed || NeedsSurfaceReset)
            return;

        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            Interlocked.Exchange(ref _pendingIdlePurge, 1);
            return;
        }

        Interlocked.Exchange(ref _pendingIdlePurge, 0);
        if (MakeCurrent())
            _surfaceHost.PurgeIdleResources();
        else
            MarkContextLost();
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
        if (Interlocked.Exchange(ref _teardownCompleted, 1) == 0)
        {
            _activeCanvas = null;
            try { _surfaceHost.AbandonGpuContext(); } catch { }
            try { _surfaceHost.Dispose(); } catch { }
            try { _glInterface.Dispose(); } catch { }
        }
    }

    private void FinalizeDisposeOnOwnerThread()
    {
        if (Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        if (Interlocked.Exchange(ref _teardownCompleted, 1) != 0)
            return;

        _activeCanvas = null;

        bool isCurrent = !_needsSurfaceReset && MakeCurrent();
        if (!isCurrent)
        {
            try { _surfaceHost.AbandonGpuContext(); } catch { }
        }

        try { _surfaceHost.Dispose(); } catch { }
        try { _glInterface.Dispose(); } catch { }

        if (_backendType == RenderBackendType.Egl)
        {
            if (isCurrent)
            {
                try { X11Native.eglMakeCurrent(_eglDisplay, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); } catch { }
            }
            if (_eglContext != IntPtr.Zero)
            {
                try { X11Native.eglDestroyContext(_eglDisplay, _eglContext); } catch { }
            }
            if (_eglSurface != IntPtr.Zero)
            {
                try { X11Native.eglDestroySurface(_eglDisplay, _eglSurface); } catch { }
            }
            ReleaseEglDisplay(_x11Display);
        }
        else if (_glxContext != IntPtr.Zero)
        {
            if (isCurrent)
            {
                try { X11Native.glXMakeCurrent(_x11Display, IntPtr.Zero, IntPtr.Zero); } catch { }
            }
            try { X11Native.glXDestroyContext(_x11Display, _glxContext); } catch { }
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

    private void CheckEglContextLoss(bool treatUnknownErrorAsLost = false)
    {
        int err = 0;
        try
        {
            err = X11Native.eglGetError();
        }
        catch
        {
            err = 0;
        }

        if (err == X11Native.EGL_CONTEXT_LOST ||
            err == X11Native.EGL_BAD_SURFACE ||
            err == X11Native.EGL_BAD_CONTEXT ||
            err == X11Native.EGL_BAD_NATIVE_WINDOW ||
            (treatUnknownErrorAsLost && (err == 0 || err != X11Native.EGL_SUCCESS)))
        {
            MarkContextLost();
        }
    }

    private void MarkContextLost()
    {
        if (_needsSurfaceReset)
            return;

        _needsSurfaceReset = true;
        if (!_disposed)
            _surfaceHost.AbandonGpuContext();
    }

    private void ApplyPendingContextStateOnCurrentThread()
    {
        var desiredMode = (MacPerformanceMode)_desiredPerformanceMode;
        if (_appliedPerformanceMode != desiredMode)
        {
            _surfaceHost.ApplyPerformanceMode(desiredMode);
            _appliedPerformanceMode = desiredMode;
        }

        if (_hasDesiredVsync)
        {
            bool desiredVsync = _desiredVsyncEnabled;
            if (!_appliedVsyncEnabled.HasValue || _appliedVsyncEnabled.Value != desiredVsync)
                ApplySwapIntervalOnCurrentContext(desiredVsync);
        }

        if (Interlocked.Exchange(ref _pendingIdlePurge, 0) != 0)
            _surfaceHost.PurgeIdleResources();
    }

    private void ApplySwapIntervalOnCurrentContext(bool enabled)
    {
        int interval = enabled ? 1 : 0;
        try
        {
            if (_backendType == RenderBackendType.Egl)
            {
                X11Native.eglSwapInterval(_eglDisplay, interval);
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

        return _backendType == RenderBackendType.Egl
            ? X11Native.eglMakeCurrent(_eglDisplay, _eglSurface, _eglSurface, _eglContext) != 0
            : X11Native.glXMakeCurrent(_x11Display, _x11Window, _glxContext);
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
            // Fall back to default EGL config selection when visual ID query fails.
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
        if (fn == IntPtr.Zero)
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

        if (proc == IntPtr.Zero)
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

        return proc;
    }

#if NET8_0_OR_GREATER
    private static void ResolveGlxSwapIntervalProcs(
        IntPtr display,
        int screen,
        out IntPtr swapIntervalExtProc,
        out IntPtr swapIntervalMesaProc,
        out IntPtr swapIntervalSgiProc)
    {
        swapIntervalExtProc = IntPtr.Zero;
        swapIntervalMesaProc = IntPtr.Zero;
        swapIntervalSgiProc = IntPtr.Zero;

        string? extensions = QueryGlxExtensionsString(display, screen);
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
    private static void ResolveGlxSwapIntervalProcs(
        IntPtr display,
        int screen,
        out GlXSwapIntervalExtDelegate? swapIntervalExt,
        out GlXSwapIntervalMesaDelegate? swapIntervalMesa,
        out GlXSwapIntervalSgiDelegate? swapIntervalSgi)
    {
        swapIntervalExt = null;
        swapIntervalMesa = null;
        swapIntervalSgi = null;

        string? extensions = QueryGlxExtensionsString(display, screen);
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
