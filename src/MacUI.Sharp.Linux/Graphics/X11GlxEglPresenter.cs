using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Hardware-accelerated X11 surface presenter supporting both EGL (<c>libEGL.so.1</c>) and
/// GLX (<c>libGL.so.1</c>) with automatic GPU driver blacklist enforcement.
/// </summary>
public sealed class X11GlxEglPresenter : ISurfacePresenter
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr GlGetStringDelegate(uint name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void GlViewportDelegate(int x, int y, int width, int height);

    private readonly RenderBackendType _backendType;
    private readonly IntPtr _x11Display;
    private readonly IntPtr _x11Window;
    private readonly IntPtr _eglDisplay;
    private readonly IntPtr _eglSurface;
    private readonly IntPtr _eglContext;
    private readonly IntPtr _glxContext;
    private readonly GlViewportDelegate? _glViewport;
    private readonly GRGlInterface _glInterface;
    private readonly SkiaSurfaceHost _surfaceHost;

    private int _width;
    private int _height;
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
        _glInterface = glInterface;
        _surfaceHost = surfaceHost;
        _width = width;
        _height = height;
        RendererDescription = rendererDescription;
    }

    public RenderBackendType BackendType => _backendType;
    public string RendererDescription { get; }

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

            surfaceHost = SkiaSurfaceHost.TryCreateGl(glInterface, 0, safeW, safeH);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed on X11 EGL context.");

            X11Native.eglSwapInterval(eglDisplay, 1);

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
                glInterface,
                surfaceHost,
                safeW,
                safeH,
                description);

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

        int safeW = Math.Max(1, width);
        int safeH = Math.Max(1, height);

        IntPtr ownedVisualInfo = IntPtr.Zero;
        IntPtr glxContext = IntPtr.Zero;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? surfaceHost = null;

        try
        {
            IntPtr activeVisualInfo = visualInfo;
            if (activeVisualInfo == IntPtr.Zero)
            {
                int screen = X11Native.XDefaultScreen(display);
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

            surfaceHost = SkiaSurfaceHost.TryCreateGl(glInterface, 0, safeW, safeH);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed on X11 GLX context.");

            if (ownedVisualInfo != IntPtr.Zero)
            {
                X11Native.XFree(ownedVisualInfo);
                ownedVisualInfo = IntPtr.Zero;
            }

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
                glInterface,
                surfaceHost,
                safeW,
                safeH,
                description);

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

        _activeCanvas?.Dispose();
        _activeCanvas = _surfaceHost.CreateCanvas();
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
            _activeCanvas.Dispose();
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

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _activeCanvas?.Dispose();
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
}
