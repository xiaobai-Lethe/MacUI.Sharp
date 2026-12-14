using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Hardware-accelerated X11 surface presenter supporting both EGL (<c>libEGL.so.1</c>) and
/// GLX (<c>libGL.so.1</c>) with Avalonia-style persistent GPU offscreen backing layer,
/// dynamic VSync switching, pooled canvas reuse, and automatic GPU driver blacklist enforcement.
/// </summary>
public sealed class X11GlxEglPresenter : ISurfacePresenter, IRetainedSurfaceCapability
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr GlGetStringDelegate(uint name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void GlViewportDelegate(int x, int y, int width, int height);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void GlXSwapIntervalExtDelegate(IntPtr display, IntPtr drawable, int interval);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GlXSwapIntervalMesaDelegate(uint interval);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GlXSwapIntervalSgiDelegate(int interval);

    private readonly RenderBackendType _backendType;
    private readonly IntPtr _x11Display;
    private readonly IntPtr _x11Window;
    private readonly IntPtr _eglDisplay;
    private readonly IntPtr _eglSurface;
    private readonly IntPtr _eglContext;
    private readonly IntPtr _glxContext;
    private readonly GlViewportDelegate? _glViewport;
    private readonly GlXSwapIntervalExtDelegate? _glxSwapIntervalExt;
    private readonly GlXSwapIntervalMesaDelegate? _glxSwapIntervalMesa;
    private readonly GlXSwapIntervalSgiDelegate? _glxSwapIntervalSgi;
    private readonly GRGlInterface _glInterface;
    private readonly SkiaSurfaceHost _surfaceHost;

    private int _width;
    private int _height;
    private bool? _vsyncEnabled;
    private SkiaMacCanvas? _activeCanvas;
    private bool _disposed;

    private X11GlxEglPresenter(
        RenderBackendType backendType,
        IntPtr x11Display,
        IntPtr x11Window,
        IntPtr eglDisplay,
        IntPtr eglSurface,
        IntPtr eglContext,
        IntPtr glxContext,
        GlViewportDelegate? glViewport,
        GlXSwapIntervalExtDelegate? glxSwapIntervalExt,
        GlXSwapIntervalMesaDelegate? glxSwapIntervalMesa,
        GlXSwapIntervalSgiDelegate? glxSwapIntervalSgi,
        GRGlInterface glInterface,
        SkiaSurfaceHost surfaceHost,
        int width,
        int height,
        string rendererDescription)
    {
        _backendType = backendType;
        _x11Display = x11Display;
        _x11Window = x11Window;
        _eglDisplay = eglDisplay;
        _eglSurface = eglSurface;
        _eglContext = eglContext;
        _glxContext = glxContext;
        _glViewport = glViewport;
        _glxSwapIntervalExt = glxSwapIntervalExt;
        _glxSwapIntervalMesa = glxSwapIntervalMesa;
        _glxSwapIntervalSgi = glxSwapIntervalSgi;
        _glInterface = glInterface;
        _surfaceHost = surfaceHost;
        _width = width;
        _height = height;
        RendererDescription = rendererDescription;
    }

    public RenderBackendType BackendType => _backendType;
    public string RendererDescription { get; }

    /// <inheritdoc />
    public bool SupportsPreservedBackBuffer => !_disposed && _surfaceHost.SupportsPreservedBackBuffer;

    /// <inheritdoc />
    public bool IsRetainedGpuLayerActive => !_disposed && _surfaceHost.IsRetainedGpuLayerActive;

    /// <inheritdoc />
    public long GpuResourceCacheBytes => _disposed ? 0L : _surfaceHost.GpuResourceCacheBytes;

    public static (X11GlxEglPresenter? Presenter, string Description, string? FailureReason) TryCreateEgl(
        IntPtr display,
        IntPtr window,
        int width,
        int height,
        MacPlatformOptions options)
    {
        if (!PlatformInfo.IsLinux)
            return (null, string.Empty, "X11 EGL is only supported on Linux.");

        if (display == IntPtr.Zero || window == IntPtr.Zero)
            return (null, string.Empty, "X11 display or window handle is null.");

        options ??= new MacPlatformOptions();

        int safeW = Math.Max(1, width);
        int safeH = Math.Max(1, height);

        IntPtr eglDisplay = IntPtr.Zero;
        IntPtr eglSurface = IntPtr.Zero;
        IntPtr eglContext = IntPtr.Zero;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? surfaceHost = null;

        try
        {
            eglDisplay = X11Native.eglGetDisplay(display);
            if (eglDisplay == IntPtr.Zero)
                return Cleanup("eglGetDisplay failed for X11 display.");

            if (X11Native.eglInitialize(eglDisplay, out int major, out int minor) == 0)
                return Cleanup("eglInitialize failed.");

            X11Native.eglBindAPI(X11Native.EGL_OPENGL_ES_API);

            IntPtr[] configs = new IntPtr[1];
            int[] es3Attribs =
            {
                X11Native.EGL_SURFACE_TYPE, X11Native.EGL_WINDOW_BIT,
                X11Native.EGL_RENDERABLE_TYPE, X11Native.EGL_OPENGL_ES3_BIT,
                X11Native.EGL_RED_SIZE, 8,
                X11Native.EGL_GREEN_SIZE, 8,
                X11Native.EGL_BLUE_SIZE, 8,
                X11Native.EGL_ALPHA_SIZE, 8,
                X11Native.EGL_STENCIL_SIZE, 8,
                X11Native.EGL_NONE
            };

            bool es3 = X11Native.eglChooseConfig(eglDisplay, es3Attribs, configs, 1, out int numConfig) != 0 && numConfig > 0;
            if (!es3)
            {
                int[] es2Attribs =
                {
                    X11Native.EGL_SURFACE_TYPE, X11Native.EGL_WINDOW_BIT,
                    X11Native.EGL_RENDERABLE_TYPE, X11Native.EGL_OPENGL_ES2_BIT,
                    X11Native.EGL_RED_SIZE, 8,
                    X11Native.EGL_GREEN_SIZE, 8,
                    X11Native.EGL_BLUE_SIZE, 8,
                    X11Native.EGL_ALPHA_SIZE, 8,
                    X11Native.EGL_STENCIL_SIZE, 8,
                    X11Native.EGL_NONE
                };
                if (X11Native.eglChooseConfig(eglDisplay, es2Attribs, configs, 1, out numConfig) == 0 || numConfig <= 0)
                    return Cleanup("eglChooseConfig failed to locate a matching EGL config.");
            }

            IntPtr config = configs[0];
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
                enableRetainedLayer: true);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed on X11 EGL context.");

            surfaceHost.ApplyPerformanceMode(options.PerformanceMode);

            GlViewportDelegate? viewport = null;
            IntPtr vpPtr = X11Native.eglGetProcAddress("glViewport");
            if (vpPtr != IntPtr.Zero)
                viewport = Marshal.GetDelegateForFunctionPointer<GlViewportDelegate>(vpPtr);

            string description = $"X11 EGL {major}.{minor} ({renderer})";
            var presenter = new X11GlxEglPresenter(
                RenderBackendType.Egl,
                display,
                window,
                eglDisplay,
                eglSurface,
                eglContext,
                IntPtr.Zero,
                viewport,
                glxSwapIntervalExt: null,
                glxSwapIntervalMesa: null,
                glxSwapIntervalSgi: null,
                glInterface,
                surfaceHost,
                safeW,
                safeH,
                description);

            bool initialVSync = MacPerformancePolicy.ShouldEnableVSync(
                options.PerformanceMode,
                options.FrameRateMode,
                options.TargetFps,
                detectedDisplayHz: 60);
            presenter.SetVSyncEnabled(initialVSync);

            return (presenter, description, null);
        }
        catch (Exception ex)
        {
            return Cleanup($"X11 EGL initialization exception: {ex.Message}");
        }

        (X11GlxEglPresenter?, string, string?) Cleanup(string reason)
        {
            surfaceHost?.Dispose();
            glInterface?.Dispose();

            if (eglDisplay != IntPtr.Zero)
            {
                X11Native.eglMakeCurrent(eglDisplay, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (eglContext != IntPtr.Zero)
                    X11Native.eglDestroyContext(eglDisplay, eglContext);
                if (eglSurface != IntPtr.Zero)
                    X11Native.eglDestroySurface(eglDisplay, eglSurface);
                X11Native.eglTerminate(eglDisplay);
            }

            return (null, string.Empty, reason);
        }
    }

    public static (X11GlxEglPresenter? Presenter, string Description, string? FailureReason) TryCreateGlx(
        IntPtr display,
        IntPtr window,
        IntPtr visualInfo,
        int width,
        int height,
        MacPlatformOptions options)
    {
        if (!PlatformInfo.IsLinux)
            return (null, string.Empty, "X11 GLX is only supported on Linux.");

        if (display == IntPtr.Zero || window == IntPtr.Zero)
            return (null, string.Empty, "X11 display or window handle is null.");

        options ??= new MacPlatformOptions();

        int safeW = Math.Max(1, width);
        int safeH = Math.Max(1, height);

        IntPtr ownedVisualInfo = IntPtr.Zero;
        IntPtr glxContext = IntPtr.Zero;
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
                    X11Native.GLX_ALPHA_SIZE, 8,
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

            IntPtr rendererPtr = X11Native.glGetString(X11Native.GL_RENDERER);
            string renderer = rendererPtr != IntPtr.Zero ? (Marshal.PtrToStringAnsi(rendererPtr) ?? "GLX OpenGL") : "GLX OpenGL";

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
                enableRetainedLayer: true);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed on X11 GLX context.");

            surfaceHost.ApplyPerformanceMode(options.PerformanceMode);

            if (ownedVisualInfo != IntPtr.Zero)
            {
                X11Native.XFree(ownedVisualInfo);
                ownedVisualInfo = IntPtr.Zero;
            }

            ResolveGlxSwapIntervalProcs(
                display,
                screen,
                out GlXSwapIntervalExtDelegate? swapIntervalExt,
                out GlXSwapIntervalMesaDelegate? swapIntervalMesa,
                out GlXSwapIntervalSgiDelegate? swapIntervalSgi);

            string description = $"X11 GLX ({renderer})";
            var presenter = new X11GlxEglPresenter(
                RenderBackendType.Glx,
                display,
                window,
                IntPtr.Zero,
                IntPtr.Zero,
                IntPtr.Zero,
                glxContext,
                X11Native.glViewport,
                swapIntervalExt,
                swapIntervalMesa,
                swapIntervalSgi,
                glInterface,
                surfaceHost,
                safeW,
                safeH,
                description);

            bool initialVSync = MacPerformancePolicy.ShouldEnableVSync(
                options.PerformanceMode,
                options.FrameRateMode,
                options.TargetFps,
                detectedDisplayHz: 60);
            presenter.SetVSyncEnabled(initialVSync);

            return (presenter, description, null);
        }
        catch (Exception ex)
        {
            return Cleanup($"X11 GLX initialization exception: {ex.Message}");
        }

        (X11GlxEglPresenter?, string, string?) Cleanup(string reason)
        {
            surfaceHost?.Dispose();
            glInterface?.Dispose();

            if (glxContext != IntPtr.Zero)
            {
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
        if (_disposed)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);

        if (!MakeCurrent())
            return null;

        if (safeW != _width || safeH != _height)
        {
            _width = safeW;
            _height = safeH;
            _surfaceHost.Resize(safeW, safeH, 0);
        }

        _glViewport?.Invoke(0, 0, safeW, safeH);

        if (_activeCanvas != null)
        {
            _activeCanvas.Restore();
            _activeCanvas = null;
        }

        _activeCanvas = _surfaceHost.BorrowCanvas();
        _activeCanvas.Save();
        if (dpiScale > 0f && Math.Abs(dpiScale - 1f) > 0.001f)
            _activeCanvas.Scale(dpiScale, dpiScale);

        return _activeCanvas;
    }

    public void EndFrame()
    {
        if (_disposed)
            return;

        if (_activeCanvas != null)
        {
            _activeCanvas.Restore();
            _activeCanvas = null;
        }

        _surfaceHost.Flush();

        if (_backendType == RenderBackendType.Egl)
        {
            X11Native.eglSwapBuffers(_eglDisplay, _eglSurface);
        }
        else
        {
            X11Native.glFlush();
            X11Native.glXSwapBuffers(_x11Display, _x11Window);
        }
    }

    public void Resize(int pixelWidth, int pixelHeight)
    {
        if (_disposed)
            return;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        if (safeW == _width && safeH == _height)
            return;

        _width = safeW;
        _height = safeH;
        if (MakeCurrent())
            _surfaceHost.Resize(safeW, safeH, 0);
    }

    /// <inheritdoc />
    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        if (_disposed)
            return;

        if (MakeCurrent())
            _surfaceHost.ApplyPerformanceMode(mode);
    }

    /// <inheritdoc />
    public void SetVSyncEnabled(bool enabled)
    {
        if (_disposed)
            return;

        if (_vsyncEnabled.HasValue && _vsyncEnabled.Value == enabled)
            return;

        if (!MakeCurrent())
            return;

        int interval = enabled ? 1 : 0;
        try
        {
            if (_backendType == RenderBackendType.Egl)
            {
                X11Native.eglSwapInterval(_eglDisplay, interval);
            }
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

            _vsyncEnabled = enabled;
        }
        catch
        {
            // Safely ignore missing or unsupported swap-interval extensions on host GPU drivers.
        }
    }

    /// <inheritdoc />
    public void PurgeIdleResources()
    {
        if (_disposed)
            return;

        if (MakeCurrent())
            _surfaceHost.PurgeIdleResources();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _activeCanvas = null;
        MakeCurrent();
        _surfaceHost.Dispose();
        _glInterface.Dispose();

        if (_backendType == RenderBackendType.Egl)
        {
            X11Native.eglMakeCurrent(_eglDisplay, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (_eglContext != IntPtr.Zero)
                X11Native.eglDestroyContext(_eglDisplay, _eglContext);
            if (_eglSurface != IntPtr.Zero)
                X11Native.eglDestroySurface(_eglDisplay, _eglSurface);
            if (_eglDisplay != IntPtr.Zero)
                X11Native.eglTerminate(_eglDisplay);
        }
        else if (_glxContext != IntPtr.Zero)
        {
            X11Native.glXMakeCurrent(_x11Display, IntPtr.Zero, IntPtr.Zero);
            X11Native.glXDestroyContext(_x11Display, _glxContext);
        }
    }

    private bool MakeCurrent()
    {
        return _backendType == RenderBackendType.Egl
            ? X11Native.eglMakeCurrent(_eglDisplay, _eglSurface, _eglSurface, _eglContext) != 0
            : X11Native.glXMakeCurrent(_x11Display, _x11Window, _glxContext);
    }

    private static string? QueryRendererViaProc(Func<string, IntPtr> getProc)
    {
        IntPtr fn = getProc("glGetString");
        if (fn == IntPtr.Zero)
            return null;

        var glGetString = Marshal.GetDelegateForFunctionPointer<GlGetStringDelegate>(fn);
        IntPtr strPtr = glGetString(X11Native.GL_RENDERER);
        return strPtr != IntPtr.Zero ? Marshal.PtrToStringAnsi(strPtr) : null;
    }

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

        string? extensions = null;
        try
        {
            IntPtr extPtr = X11Native.glXQueryExtensionsString(display, screen);
            if (extPtr != IntPtr.Zero)
                extensions = Marshal.PtrToStringAnsi(extPtr);
        }
        catch
        {
            extensions = null;
        }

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
