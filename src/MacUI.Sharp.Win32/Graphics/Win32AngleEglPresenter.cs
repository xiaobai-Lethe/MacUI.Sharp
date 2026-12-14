using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
#if NET8_0_OR_GREATER
using System.Text;
#endif
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Hardware-accelerated Win32 surface presenter using ANGLE (Direct3D 11 via <c>av_libGLESv2.dll</c>) and Skia GPU.
/// Supports bounded self-healing GPU context/surface recovery after driver resets (TDR), RDP reconnects,
/// sleep/resume transitions, or display updates, and signals unrecoverable device loss for transparent fallback
/// to <see cref="Win32SoftwarePresenter"/>.
/// </summary>
public sealed class Win32AngleEglPresenter : ISurfacePresenter, IRetainedSurfaceCapability
{
    private const int EGL_TRUE = 1;
    private const int EGL_SUCCESS = 0x3000;
    private const int EGL_NOT_INITIALIZED = 0x3001;
    private const int EGL_BAD_ACCESS = 0x3002;
    private const int EGL_BAD_ALLOC = 0x3003;
    private const int EGL_BAD_CONTEXT = 0x3006;
    private const int EGL_BAD_DISPLAY = 0x3008;
    private const int EGL_BAD_NATIVE_WINDOW = 0x300B;
    private const int EGL_BAD_SURFACE = 0x300D;
    private const int EGL_CONTEXT_LOST = 0x300E;
    private const int EGL_NONE = 0x3038;
    private const int EGL_RED_SIZE = 0x3024;
    private const int EGL_GREEN_SIZE = 0x3023;
    private const int EGL_BLUE_SIZE = 0x3022;
    private const int EGL_ALPHA_SIZE = 0x3021;
    private const int EGL_DEPTH_SIZE = 0x3025;
    private const int EGL_STENCIL_SIZE = 0x3026;
    private const int EGL_SURFACE_TYPE = 0x3033;
    private const int EGL_WINDOW_BIT = 0x0004;
    private const int EGL_RENDERABLE_TYPE = 0x3040;
    private const int EGL_OPENGL_ES2_BIT = 0x0004;
    private const int EGL_OPENGL_ES3_BIT = 0x0040;
    private const int EGL_OPENGL_ES_API = 0x30A0;
    private const int EGL_CONTEXT_CLIENT_VERSION = 0x3098;
    private const int EGL_PLATFORM_ANGLE_ANGLE = 0x3202;
    private const int EGL_PLATFORM_ANGLE_TYPE_ANGLE = 0x3203;
    private const int EGL_PLATFORM_ANGLE_TYPE_D3D11_ANGLE = 0x3208;
    private const int EGL_PLATFORM_ANGLE_TYPE_D3D9_ANGLE = 0x3207;
    private const int EGL_DIRECT_COMPOSITION_ANGLE = 0x33A5;

    private const int MaxRecoveryAttemptsPerWindow = 3;
    private static readonly long RecoveryWindowTicks = Stopwatch.Frequency * 10L;

    private static readonly int[] s_d3d11DisplayAttribs =
    {
        EGL_PLATFORM_ANGLE_TYPE_ANGLE, EGL_PLATFORM_ANGLE_TYPE_D3D11_ANGLE,
        EGL_NONE
    };

    private static readonly int[] s_d3d9DisplayAttribs =
    {
        EGL_PLATFORM_ANGLE_TYPE_ANGLE, EGL_PLATFORM_ANGLE_TYPE_D3D9_ANGLE,
        EGL_NONE
    };

    private static readonly int[] s_es3ConfigAttribs =
    {
        EGL_SURFACE_TYPE, EGL_WINDOW_BIT,
        EGL_RENDERABLE_TYPE, EGL_OPENGL_ES3_BIT,
        EGL_RED_SIZE, 8,
        EGL_GREEN_SIZE, 8,
        EGL_BLUE_SIZE, 8,
        EGL_ALPHA_SIZE, 8,
        EGL_DEPTH_SIZE, 0,
        EGL_STENCIL_SIZE, 8,
        EGL_NONE
    };

    private static readonly int[] s_es2ConfigAttribs =
    {
        EGL_SURFACE_TYPE, EGL_WINDOW_BIT,
        EGL_RENDERABLE_TYPE, EGL_OPENGL_ES2_BIT,
        EGL_RED_SIZE, 8,
        EGL_GREEN_SIZE, 8,
        EGL_BLUE_SIZE, 8,
        EGL_ALPHA_SIZE, 8,
        EGL_DEPTH_SIZE, 0,
        EGL_STENCIL_SIZE, 8,
        EGL_NONE
    };

    private static readonly int[] s_directCompositionSurfaceAttribs =
    {
        EGL_DIRECT_COMPOSITION_ANGLE, EGL_TRUE,
        EGL_NONE
    };

    private static readonly int[] s_es3ContextAttribs = { EGL_CONTEXT_CLIENT_VERSION, 3, EGL_NONE };
    private static readonly int[] s_es2ContextAttribs = { EGL_CONTEXT_CLIENT_VERSION, 2, EGL_NONE };

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet = CharSet.Ansi)]
    private delegate IntPtr EglGetProcAddressDelegate(string procName);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr EglGetPlatformDisplayExtDelegate(int platform, IntPtr nativeDisplay, int[]? attribList);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr EglGetDisplayDelegate(IntPtr nativeDisplay);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglInitializeDelegate(IntPtr display, out int major, out int minor);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglTerminateDelegate(IntPtr display);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglBindApiDelegate(int api);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglChooseConfigDelegate(IntPtr display, int[] attribList, [Out] IntPtr[] configs, int configSize, out int numConfig);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr EglCreateWindowSurfaceDelegate(IntPtr display, IntPtr config, IntPtr nativeWindow, int[]? attribList);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr EglCreateContextDelegate(IntPtr display, IntPtr config, IntPtr shareContext, int[] attribList);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglMakeCurrentDelegate(IntPtr display, IntPtr draw, IntPtr read, IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglSwapBuffersDelegate(IntPtr display, IntPtr surface);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglSwapIntervalDelegate(IntPtr display, int interval);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglDestroySurfaceDelegate(IntPtr display, IntPtr surface);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglDestroyContextDelegate(IntPtr display, IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EglGetErrorDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr GlGetStringDelegate(uint name);
#endif

#if NET8_0_OR_GREATER
    private readonly struct EglRecoveryEntryPoints
    {
        public readonly IntPtr GetProcAddress;
        public readonly IntPtr GetPlatformDisplayExt;
        public readonly IntPtr GetDisplay;
        public readonly IntPtr Initialize;
        public readonly IntPtr BindApi;
        public readonly IntPtr ChooseConfig;
        public readonly IntPtr CreateWindowSurface;
        public readonly IntPtr CreateContext;
        public readonly IntPtr GlGetString;

        public EglRecoveryEntryPoints(
            IntPtr getProcAddress,
            IntPtr getPlatformDisplayExt,
            IntPtr getDisplay,
            IntPtr initialize,
            IntPtr bindApi,
            IntPtr chooseConfig,
            IntPtr createWindowSurface,
            IntPtr createContext,
            IntPtr glGetString)
        {
            GetProcAddress = getProcAddress;
            GetPlatformDisplayExt = getPlatformDisplayExt;
            GetDisplay = getDisplay;
            Initialize = initialize;
            BindApi = bindApi;
            ChooseConfig = chooseConfig;
            CreateWindowSurface = createWindowSurface;
            CreateContext = createContext;
            GlGetString = glGetString;
        }
    }
#else
    private readonly struct EglRecoveryEntryPoints
    {
        public readonly EglGetProcAddressDelegate GetProcAddress;
        public readonly EglGetPlatformDisplayExtDelegate? GetPlatformDisplayExt;
        public readonly EglGetDisplayDelegate? GetDisplay;
        public readonly EglInitializeDelegate Initialize;
        public readonly EglBindApiDelegate BindApi;
        public readonly EglChooseConfigDelegate ChooseConfig;
        public readonly EglCreateWindowSurfaceDelegate CreateWindowSurface;
        public readonly EglCreateContextDelegate CreateContext;
        public readonly GlGetStringDelegate? GlGetString;

        public EglRecoveryEntryPoints(
            EglGetProcAddressDelegate getProcAddress,
            EglGetPlatformDisplayExtDelegate? getPlatformDisplayExt,
            EglGetDisplayDelegate? getDisplay,
            EglInitializeDelegate initialize,
            EglBindApiDelegate bindApi,
            EglChooseConfigDelegate chooseConfig,
            EglCreateWindowSurfaceDelegate createWindowSurface,
            EglCreateContextDelegate createContext,
            GlGetStringDelegate? glGetString)
        {
            GetProcAddress = getProcAddress;
            GetPlatformDisplayExt = getPlatformDisplayExt;
            GetDisplay = getDisplay;
            Initialize = initialize;
            BindApi = bindApi;
            ChooseConfig = chooseConfig;
            CreateWindowSurface = createWindowSurface;
            CreateContext = createContext;
            GlGetString = glGetString;
        }
    }
#endif

    private static readonly object s_displayRefLock = new();
    private static readonly Dictionary<IntPtr, int> s_displayRefCounts = new();

    private readonly int _ownerThreadId;
    private readonly IntPtr _hwnd;
    private IntPtr _hdc;
    private readonly IntPtr _angleModule;
    private readonly bool _preferDirectComposition;
    private readonly bool _enableDriverBlacklist;
    private readonly string[] _additionalBlacklistedRenderers;
    private readonly EglRecoveryEntryPoints _recoveryApi;

    private IntPtr _display;
    private bool _displayRefAcquired;
    private IntPtr _config;
    private bool _es3Supported;
    private string _angleBackendName;
    private int _eglMajor;
    private int _eglMinor;
    private IntPtr _surface;
    private IntPtr _context;
#if NET8_0_OR_GREATER
    private readonly unsafe delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, int> _eglMakeCurrent;
    private readonly unsafe delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int> _eglSwapBuffers;
    private readonly unsafe delegate* unmanaged[Stdcall]<IntPtr, int, int> _eglSwapInterval;
    private readonly unsafe delegate* unmanaged[Stdcall]<int> _eglGetError;
    private readonly unsafe delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int> _eglDestroySurface;
    private readonly unsafe delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int> _eglDestroyContext;
    private readonly unsafe delegate* unmanaged[Stdcall]<IntPtr, int> _eglTerminate;
#else
    private readonly EglMakeCurrentDelegate _eglMakeCurrent;
    private readonly EglSwapBuffersDelegate _eglSwapBuffers;
    private readonly EglSwapIntervalDelegate? _eglSwapInterval;
    private readonly EglGetErrorDelegate? _eglGetError;
    private readonly EglDestroySurfaceDelegate _eglDestroySurface;
    private readonly EglDestroyContextDelegate _eglDestroyContext;
    private readonly EglTerminateDelegate _eglTerminate;
#endif
    private GRGlInterface? _glInterface;
    private SkiaSurfaceHost? _surfaceHost;

    private readonly Queue<long> _recoveryAttemptTimestamps = new(MaxRecoveryAttemptsPerWindow);
    private int _width;
    private int _height;
    private bool _requiresPerPixelAlpha;
    private volatile bool _desiredVsyncEnabled;
    private bool _appliedVsyncEnabled;
    private volatile int _desiredPerformanceMode;
    private MacPerformanceMode _appliedPerformanceMode;
    private SkiaMacCanvas? _activeCanvas;
    private volatile bool _needsSurfaceReset;
    private bool _isRecovering;
    private bool _unrecoverableLossNotified;
    private int _disposedFlag;
    private volatile bool _disposed;

#if NET8_0_OR_GREATER
    private Win32AngleEglPresenter(
        IntPtr hwnd,
        IntPtr hdc,
        IntPtr angleModule,
        IntPtr display,
        IntPtr config,
        bool es3Supported,
        string angleBackendName,
        int eglMajor,
        int eglMinor,
        IntPtr surface,
        IntPtr context,
        EglRecoveryEntryPoints recoveryApi,
        IntPtr eglMakeCurrentPtr,
        IntPtr eglSwapBuffersPtr,
        IntPtr eglSwapIntervalPtr,
        IntPtr eglGetErrorPtr,
        bool preferDirectComposition,
        bool isDirectCompositionActive,
        bool enableDriverBlacklist,
        string[] additionalBlacklistedRenderers,
        bool vsyncEnabled,
        MacPerformanceMode performanceMode,
        IntPtr eglDestroySurfacePtr,
        IntPtr eglDestroyContextPtr,
        IntPtr eglTerminatePtr,
        GRGlInterface glInterface,
        SkiaSurfaceHost surfaceHost,
        int width,
        int height,
        string rendererDescription)
    {
        _ownerThreadId = Environment.CurrentManagedThreadId;
        _hwnd = hwnd;
        _hdc = hdc;
        _angleModule = angleModule;
        _preferDirectComposition = preferDirectComposition;
        _enableDriverBlacklist = enableDriverBlacklist;
        _additionalBlacklistedRenderers = additionalBlacklistedRenderers;
        _recoveryApi = recoveryApi;
        _display = display;
        _displayRefAcquired = display != IntPtr.Zero;
        _config = config;
        _es3Supported = es3Supported;
        _angleBackendName = angleBackendName;
        _eglMajor = eglMajor;
        _eglMinor = eglMinor;
        _surface = surface;
        _context = context;
        unsafe
        {
            _eglMakeCurrent = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, int>)eglMakeCurrentPtr;
            _eglSwapBuffers = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)eglSwapBuffersPtr;
            _eglSwapInterval = (delegate* unmanaged[Stdcall]<IntPtr, int, int>)eglSwapIntervalPtr;
            _eglGetError = (delegate* unmanaged[Stdcall]<int>)eglGetErrorPtr;
            _eglDestroySurface = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)eglDestroySurfacePtr;
            _eglDestroyContext = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)eglDestroyContextPtr;
            _eglTerminate = (delegate* unmanaged[Stdcall]<IntPtr, int>)eglTerminatePtr;
        }
        IsDirectCompositionActive = isDirectCompositionActive;
        _requiresPerPixelAlpha = preferDirectComposition;
        _desiredVsyncEnabled = vsyncEnabled;
        _appliedVsyncEnabled = vsyncEnabled;
        _desiredPerformanceMode = (int)performanceMode;
        _appliedPerformanceMode = performanceMode;
        _glInterface = glInterface;
        _surfaceHost = surfaceHost;
        _width = width;
        _height = height;
        RendererDescription = rendererDescription;
    }
#else
    private Win32AngleEglPresenter(
        IntPtr hwnd,
        IntPtr hdc,
        IntPtr angleModule,
        IntPtr display,
        IntPtr config,
        bool es3Supported,
        string angleBackendName,
        int eglMajor,
        int eglMinor,
        IntPtr surface,
        IntPtr context,
        EglRecoveryEntryPoints recoveryApi,
        EglMakeCurrentDelegate eglMakeCurrent,
        EglSwapBuffersDelegate eglSwapBuffers,
        EglSwapIntervalDelegate? eglSwapInterval,
        EglGetErrorDelegate? eglGetError,
        bool preferDirectComposition,
        bool isDirectCompositionActive,
        bool enableDriverBlacklist,
        string[] additionalBlacklistedRenderers,
        bool vsyncEnabled,
        MacPerformanceMode performanceMode,
        EglDestroySurfaceDelegate eglDestroySurface,
        EglDestroyContextDelegate eglDestroyContext,
        EglTerminateDelegate eglTerminate,
        GRGlInterface glInterface,
        SkiaSurfaceHost surfaceHost,
        int width,
        int height,
        string rendererDescription)
    {
        _ownerThreadId = Environment.CurrentManagedThreadId;
        _hwnd = hwnd;
        _hdc = hdc;
        _angleModule = angleModule;
        _preferDirectComposition = preferDirectComposition;
        _enableDriverBlacklist = enableDriverBlacklist;
        _additionalBlacklistedRenderers = additionalBlacklistedRenderers;
        _recoveryApi = recoveryApi;
        _display = display;
        _displayRefAcquired = display != IntPtr.Zero;
        _config = config;
        _es3Supported = es3Supported;
        _angleBackendName = angleBackendName;
        _eglMajor = eglMajor;
        _eglMinor = eglMinor;
        _surface = surface;
        _context = context;
        _eglMakeCurrent = eglMakeCurrent;
        _eglSwapBuffers = eglSwapBuffers;
        _eglSwapInterval = eglSwapInterval;
        _eglGetError = eglGetError;
        IsDirectCompositionActive = isDirectCompositionActive;
        _requiresPerPixelAlpha = preferDirectComposition;
        _desiredVsyncEnabled = vsyncEnabled;
        _appliedVsyncEnabled = vsyncEnabled;
        _desiredPerformanceMode = (int)performanceMode;
        _appliedPerformanceMode = performanceMode;
        _eglDestroySurface = eglDestroySurface;
        _eglDestroyContext = eglDestroyContext;
        _eglTerminate = eglTerminate;
        _glInterface = glInterface;
        _surfaceHost = surfaceHost;
        _width = width;
        _height = height;
        RendererDescription = rendererDescription;
    }
#endif

    public RenderBackendType BackendType => RenderBackendType.AngleEgl;
    public string RendererDescription { get; private set; }
    public bool IsDirectCompositionActive { get; private set; }
    public bool NeedsSurfaceReset => _needsSurfaceReset || IsContextLost || (!_disposed && (_surfaceHost is not { } host || host.IsGpuContextLost));

    /// <summary>
    /// Gets the total number of successful self-healing ANGLE GPU context/surface recoveries
    /// performed by this presenter instance.
    /// </summary>
    public int DeviceResetCount { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the ANGLE EGL GPU context is currently lost.
    /// Cleared automatically if bounded self-healing recovery succeeds; remains <see langword="true"/>
    /// after an unrecoverable failure so callers can switch to <see cref="Win32SoftwarePresenter"/>.
    /// </summary>
    public bool IsContextLost { get; private set; }

    /// <summary>
    /// Gets the most recent ANGLE EGL graphics error or recovery diagnostic message recorded by this presenter.
    /// </summary>
    public string? LastGraphicsError { get; private set; }

    /// <summary>
    /// Raised after an ANGLE EGL context or surface loss (such as a GPU TDR reset, RDP reconnect,
    /// sleep/resume, or driver update) is transparently recovered in-place.
    /// </summary>
    public event Action<string>? DeviceLossRecovered;

    /// <summary>
    /// Raised when ANGLE EGL context or surface loss cannot be recovered (or exceeds the bounded
    /// retry budget), allowing <see cref="Win32Window"/> and <see cref="Win32PresenterFactory"/>
    /// to switch transparently to <see cref="Win32SoftwarePresenter"/> without crashing.
    /// </summary>
    public event Action<string>? UnrecoverableDeviceLoss;

    public bool SupportsPreservedBackBuffer => !_disposed && !NeedsSurfaceReset && _surfaceHost is { } host && host.SupportsPreservedBackBuffer;
    public bool IsRetainedGpuLayerActive => !_disposed && !NeedsSurfaceReset && _surfaceHost is { } host && host.IsRetainedGpuLayerActive;
    public long GpuResourceCacheBytes => !_disposed && !NeedsSurfaceReset && _surfaceHost is { } host ? host.GpuResourceCacheBytes : 0L;

    /// <summary>
    /// Determines whether an EGL error code returned by <c>eglGetError</c> represents a recoverable
    /// GPU context or surface loss (<c>EGL_CONTEXT_LOST = 0x300E</c>, <c>EGL_BAD_SURFACE = 0x300D</c>,
    /// or <c>EGL_BAD_CONTEXT = 0x3006</c>) that warrants bounded self-healing reconstruction.
    /// </summary>
    public static bool IsRecoverableEglError(int eglError) =>
        eglError == EGL_CONTEXT_LOST ||
        eglError == EGL_BAD_SURFACE ||
        eglError == EGL_BAD_CONTEXT;

    public static (Win32AngleEglPresenter? Presenter, string Description, string? FailureReason) TryCreate(
        IntPtr hwnd,
        int width,
        int height,
        MacPlatformOptions options,
        bool preferDirectComposition = false)
    {
        options ??= new MacPlatformOptions();

        if (!PlatformInfo.IsWindows)
            return (null, string.Empty, "ANGLE EGL is only supported on Windows.");

        if (hwnd == IntPtr.Zero)
            return (null, string.Empty, "Window handle is null.");

        int safeW = Math.Max(1, width);
        int safeH = Math.Max(1, height);

        IntPtr module = TryLoadAngleModule();
        if (module == IntPtr.Zero)
            return (null, string.Empty, "av_libGLESv2.dll could not be loaded.");

        IntPtr hdc = IntPtr.Zero;
        IntPtr display = IntPtr.Zero;
        bool displayRefAcquired = false;
        IntPtr surface = IntPtr.Zero;
        IntPtr context = IntPtr.Zero;
        bool contextMadeCurrent = false;
        GRGlInterface? glInterface = null;
        SkiaSurfaceHost? surfaceHost = null;

#if NET8_0_OR_GREATER
        IntPtr eglDestroySurfacePtr = IntPtr.Zero;
        IntPtr eglDestroyContextPtr = IntPtr.Zero;
        IntPtr eglMakeCurrentPtr = IntPtr.Zero;
        IntPtr eglTerminatePtr = IntPtr.Zero;
#else
        EglDestroySurfaceDelegate? eglDestroySurface = null;
        EglDestroyContextDelegate? eglDestroyContext = null;
        EglMakeCurrentDelegate? eglMakeCurrent = null;
        EglTerminateDelegate? eglTerminate = null;
#endif

        try
        {
            IntPtr getProcPtr = Win32Native.GetProcAddress(module, "EGL_GetProcAddress");
            if (getProcPtr == IntPtr.Zero)
                getProcPtr = Win32Native.GetProcAddress(module, "eglGetProcAddress");

            if (getProcPtr == IntPtr.Zero)
                return Cleanup("av_libGLESv2.dll does not export EGL_GetProcAddress.");

#if NET8_0_OR_GREATER
            IntPtr ResolveProc(string name)
            {
                IntPtr ptr = InvokeEglGetProcAddress(getProcPtr, name);
                if (ptr == IntPtr.Zero)
                    ptr = Win32Native.GetProcAddress(module, name);
                return ptr;
            }

            IntPtr eglGetPlatformDisplayExtPtr = ResolveProc("eglGetPlatformDisplayEXT");
            IntPtr eglGetDisplayPtr = ResolveProc("eglGetDisplay");
            IntPtr eglInitializePtr = ResolveProc("eglInitialize");
            eglTerminatePtr = ResolveProc("eglTerminate");
            IntPtr eglBindApiPtr = ResolveProc("eglBindAPI");
            IntPtr eglChooseConfigPtr = ResolveProc("eglChooseConfig");
            IntPtr eglCreateWindowSurfacePtr = ResolveProc("eglCreateWindowSurface");
            IntPtr eglCreateContextPtr = ResolveProc("eglCreateContext");
            eglMakeCurrentPtr = ResolveProc("eglMakeCurrent");
            IntPtr eglSwapBuffersPtr = ResolveProc("eglSwapBuffers");
            IntPtr eglSwapIntervalPtr = ResolveProc("eglSwapInterval");
            eglDestroySurfacePtr = ResolveProc("eglDestroySurface");
            eglDestroyContextPtr = ResolveProc("eglDestroyContext");
            IntPtr eglGetErrorPtr = ResolveProc("eglGetError");
            IntPtr glGetStringPtr = ResolveProc("glGetString");

            if (eglInitializePtr == IntPtr.Zero || eglTerminatePtr == IntPtr.Zero || eglBindApiPtr == IntPtr.Zero ||
                eglChooseConfigPtr == IntPtr.Zero || eglCreateWindowSurfacePtr == IntPtr.Zero || eglCreateContextPtr == IntPtr.Zero ||
                eglMakeCurrentPtr == IntPtr.Zero || eglSwapBuffersPtr == IntPtr.Zero || eglDestroySurfacePtr == IntPtr.Zero ||
                eglDestroyContextPtr == IntPtr.Zero)
            {
                return Cleanup("Required ANGLE EGL entry points were missing.");
            }
#else
            var getProc = Marshal.GetDelegateForFunctionPointer<EglGetProcAddressDelegate>(getProcPtr);

            IntPtr ResolveProc(string name)
            {
                IntPtr ptr = getProc(name);
                if (ptr == IntPtr.Zero)
                    ptr = Win32Native.GetProcAddress(module, name);
                return ptr;
            }

            T? ResolveDelegate<T>(string name) where T : Delegate
            {
                IntPtr ptr = ResolveProc(name);
                return ptr != IntPtr.Zero ? Marshal.GetDelegateForFunctionPointer<T>(ptr) : null;
            }

            var eglGetPlatformDisplayExt = ResolveDelegate<EglGetPlatformDisplayExtDelegate>("eglGetPlatformDisplayEXT");
            var eglGetDisplay = ResolveDelegate<EglGetDisplayDelegate>("eglGetDisplay");
            var eglInitialize = ResolveDelegate<EglInitializeDelegate>("eglInitialize");
            eglTerminate = ResolveDelegate<EglTerminateDelegate>("eglTerminate");
            var eglBindApi = ResolveDelegate<EglBindApiDelegate>("eglBindAPI");
            var eglChooseConfig = ResolveDelegate<EglChooseConfigDelegate>("eglChooseConfig");
            var eglCreateWindowSurface = ResolveDelegate<EglCreateWindowSurfaceDelegate>("eglCreateWindowSurface");
            var eglCreateContext = ResolveDelegate<EglCreateContextDelegate>("eglCreateContext");
            eglMakeCurrent = ResolveDelegate<EglMakeCurrentDelegate>("eglMakeCurrent");
            var eglSwapBuffers = ResolveDelegate<EglSwapBuffersDelegate>("eglSwapBuffers");
            var eglSwapInterval = ResolveDelegate<EglSwapIntervalDelegate>("eglSwapInterval");
            eglDestroySurface = ResolveDelegate<EglDestroySurfaceDelegate>("eglDestroySurface");
            eglDestroyContext = ResolveDelegate<EglDestroyContextDelegate>("eglDestroyContext");
            var eglGetError = ResolveDelegate<EglGetErrorDelegate>("eglGetError");
            var glGetString = ResolveDelegate<GlGetStringDelegate>("glGetString");

            if (eglInitialize == null || eglTerminate == null || eglBindApi == null ||
                eglChooseConfig == null || eglCreateWindowSurface == null || eglCreateContext == null ||
                eglMakeCurrent == null || eglSwapBuffers == null || eglDestroySurface == null ||
                eglDestroyContext == null)
            {
                return Cleanup("Required ANGLE EGL entry points were missing.");
            }
#endif

            hdc = Win32Native.GetDC(hwnd);
            if (hdc == IntPtr.Zero)
                return Cleanup("GetDC failed for target HWND.");

            string angleBackendName = "D3D11";
#if NET8_0_OR_GREATER
            if (eglGetPlatformDisplayExtPtr != IntPtr.Zero)
            {
                display = InvokeEglGetPlatformDisplayExt(eglGetPlatformDisplayExtPtr, EGL_PLATFORM_ANGLE_ANGLE, hdc, s_d3d11DisplayAttribs);
                if (display == IntPtr.Zero)
                {
                    angleBackendName = "D3D9";
                    display = InvokeEglGetPlatformDisplayExt(eglGetPlatformDisplayExtPtr, EGL_PLATFORM_ANGLE_ANGLE, hdc, s_d3d9DisplayAttribs);
                }
            }

            if (display == IntPtr.Zero && eglGetDisplayPtr != IntPtr.Zero)
            {
                angleBackendName = "Default";
                display = InvokeEglGetDisplay(eglGetDisplayPtr, hdc);
            }
#else
            if (eglGetPlatformDisplayExt != null)
            {
                display = eglGetPlatformDisplayExt(EGL_PLATFORM_ANGLE_ANGLE, hdc, s_d3d11DisplayAttribs);
                if (display == IntPtr.Zero)
                {
                    angleBackendName = "D3D9";
                    display = eglGetPlatformDisplayExt(EGL_PLATFORM_ANGLE_ANGLE, hdc, s_d3d9DisplayAttribs);
                }
            }

            if (display == IntPtr.Zero && eglGetDisplay != null)
            {
                angleBackendName = "Default";
                display = eglGetDisplay(hdc);
            }
#endif

            if (display == IntPtr.Zero)
            {
#if NET8_0_OR_GREATER
                int err = InvokeEglGetError(eglGetErrorPtr);
#else
                int err = eglGetError != null ? eglGetError() : 0;
#endif
                return Cleanup($"Failed to acquire ANGLE EGLDisplay ({FormatEglError(err)}).");
            }

            int major;
            int minor;
            bool displayInitialized;
            lock (s_displayRefLock)
            {
#if NET8_0_OR_GREATER
                displayInitialized = InvokeEglInitialize(eglInitializePtr, display, out major, out minor) != 0;
#else
                displayInitialized = eglInitialize(display, out major, out minor) != 0;
#endif
                if (displayInitialized)
                {
                    s_displayRefCounts.TryGetValue(display, out int existingRefs);
                    s_displayRefCounts[display] = existingRefs + 1;
                    displayRefAcquired = true;
                }
            }

            if (!displayInitialized)
            {
#if NET8_0_OR_GREATER
                int err = InvokeEglGetError(eglGetErrorPtr);
#else
                int err = eglGetError != null ? eglGetError() : 0;
#endif
                return Cleanup($"eglInitialize failed ({FormatEglError(err)}).");
            }

#if NET8_0_OR_GREATER
            if (InvokeEglBindApi(eglBindApiPtr, EGL_OPENGL_ES_API) == 0)
            {
                int err = InvokeEglGetError(eglGetErrorPtr);
                return Cleanup($"eglBindAPI failed ({FormatEglError(err)}).");
            }
#else
            if (eglBindApi(EGL_OPENGL_ES_API) == 0)
            {
                int err = eglGetError != null ? eglGetError() : 0;
                return Cleanup($"eglBindAPI failed ({FormatEglError(err)}).");
            }
#endif

            IntPtr[] configs = new IntPtr[1];
#if NET8_0_OR_GREATER
            int es3ConfigResult = InvokeEglChooseConfig(eglChooseConfigPtr, display, s_es3ConfigAttribs, configs, 1, out int numConfigs);
            bool es3Supported = es3ConfigResult != 0 && numConfigs > 0;
            if (es3ConfigResult == 0)
            {
                int es3CfgErr = InvokeEglGetError(eglGetErrorPtr);
                if (IsRecoverableEglError(es3CfgErr))
                    return Cleanup($"eglChooseConfig (ES3) failed ({FormatEglError(es3CfgErr)}).");
            }
#else
            int es3ConfigResult = eglChooseConfig(display, s_es3ConfigAttribs, configs, 1, out int numConfigs);
            bool es3Supported = es3ConfigResult != 0 && numConfigs > 0;
            if (es3ConfigResult == 0)
            {
                int es3CfgErr = eglGetError != null ? eglGetError() : 0;
                if (IsRecoverableEglError(es3CfgErr))
                    return Cleanup($"eglChooseConfig (ES3) failed ({FormatEglError(es3CfgErr)}).");
            }
#endif
            if (!es3Supported)
            {
#if NET8_0_OR_GREATER
                if (InvokeEglChooseConfig(eglChooseConfigPtr, display, s_es2ConfigAttribs, configs, 1, out numConfigs) == 0 || numConfigs <= 0)
                {
                    int err = InvokeEglGetError(eglGetErrorPtr);
                    return Cleanup($"eglChooseConfig failed to locate an RGBA8888 stencil-8 config ({FormatEglError(err)}).");
                }
#else
                if (eglChooseConfig(display, s_es2ConfigAttribs, configs, 1, out numConfigs) == 0 || numConfigs <= 0)
                {
                    int err = eglGetError != null ? eglGetError() : 0;
                    return Cleanup($"eglChooseConfig failed to locate an RGBA8888 stencil-8 config ({FormatEglError(err)}).");
                }
#endif
            }

            IntPtr config = configs[0];
            bool usingDirectComposition = false;
            if (preferDirectComposition)
            {
#if NET8_0_OR_GREATER
                surface = InvokeEglCreateWindowSurface(eglCreateWindowSurfacePtr, display, config, hwnd, s_directCompositionSurfaceAttribs);
                if (surface == IntPtr.Zero)
                {
                    int dcompErr = InvokeEglGetError(eglGetErrorPtr);
                    if (IsRecoverableEglError(dcompErr) || dcompErr == EGL_BAD_NATIVE_WINDOW)
                        return Cleanup($"eglCreateWindowSurface (DirectComposition) failed ({FormatEglError(dcompErr)}).");
                }
#else
                surface = eglCreateWindowSurface(display, config, hwnd, s_directCompositionSurfaceAttribs);
                if (surface == IntPtr.Zero)
                {
                    int dcompErr = eglGetError != null ? eglGetError() : 0;
                    if (IsRecoverableEglError(dcompErr) || dcompErr == EGL_BAD_NATIVE_WINDOW)
                        return Cleanup($"eglCreateWindowSurface (DirectComposition) failed ({FormatEglError(dcompErr)}).");
                }
#endif
                usingDirectComposition = surface != IntPtr.Zero;
            }

            if (surface == IntPtr.Zero)
            {
#if NET8_0_OR_GREATER
                surface = InvokeEglCreateWindowSurface(eglCreateWindowSurfacePtr, display, config, hwnd, null);
#else
                surface = eglCreateWindowSurface(display, config, hwnd, null);
#endif
            }

            if (surface == IntPtr.Zero)
            {
#if NET8_0_OR_GREATER
                int err = InvokeEglGetError(eglGetErrorPtr);
#else
                int err = eglGetError != null ? eglGetError() : 0;
#endif
                return Cleanup($"eglCreateWindowSurface failed ({FormatEglError(err)}).");
            }

            if (es3Supported)
            {
#if NET8_0_OR_GREATER
                context = InvokeEglCreateContext(eglCreateContextPtr, display, config, IntPtr.Zero, s_es3ContextAttribs);
                if (context == IntPtr.Zero)
                {
                    int es3Err = InvokeEglGetError(eglGetErrorPtr);
                    if (IsRecoverableEglError(es3Err))
                        return Cleanup($"eglCreateContext (ES3) failed ({FormatEglError(es3Err)}).");
                }
#else
                context = eglCreateContext(display, config, IntPtr.Zero, s_es3ContextAttribs);
                if (context == IntPtr.Zero)
                {
                    int es3Err = eglGetError != null ? eglGetError() : 0;
                    if (IsRecoverableEglError(es3Err))
                        return Cleanup($"eglCreateContext (ES3) failed ({FormatEglError(es3Err)}).");
                }
#endif
            }

            if (context == IntPtr.Zero)
            {
#if NET8_0_OR_GREATER
                context = InvokeEglCreateContext(eglCreateContextPtr, display, config, IntPtr.Zero, s_es2ContextAttribs);
#else
                context = eglCreateContext(display, config, IntPtr.Zero, s_es2ContextAttribs);
#endif
            }

            if (context == IntPtr.Zero)
            {
#if NET8_0_OR_GREATER
                int err = InvokeEglGetError(eglGetErrorPtr);
#else
                int err = eglGetError != null ? eglGetError() : 0;
#endif
                return Cleanup($"eglCreateContext failed ({FormatEglError(err)}).");
            }

#if NET8_0_OR_GREATER
            if (InvokeEglMakeCurrent(eglMakeCurrentPtr, display, surface, surface, context) == 0)
            {
                int err = InvokeEglGetError(eglGetErrorPtr);
                return Cleanup($"eglMakeCurrent failed ({FormatEglError(err)}).");
            }
#else
            if (eglMakeCurrent(display, surface, surface, context) == 0)
            {
                int err = eglGetError != null ? eglGetError() : 0;
                return Cleanup($"eglMakeCurrent failed ({FormatEglError(err)}).");
            }
#endif
            contextMadeCurrent = true;

#if NET8_0_OR_GREATER
            string renderer = ReadGlString(glGetStringPtr, Win32Native.GL_RENDERER) ?? "ANGLE OpenGL ES";
#else
            string renderer = ReadGlString(glGetString, Win32Native.GL_RENDERER) ?? "ANGLE OpenGL ES";
#endif
            string[] additionalBlacklist = CopyStringList(options.AdditionalBlacklistedRenderers);
            if (options.EnableDriverBlacklist &&
                GpuDriverBlacklist.IsBlacklisted(renderer, additionalBlacklist))
            {
                return Cleanup($"ANGLE GPU renderer '{renderer}' is blacklisted.");
            }

            glInterface = GRGlInterface.CreateAngle(ResolveProc) ?? GRGlInterface.CreateGles(ResolveProc);
            if (glInterface == null || !glInterface.Validate())
                return Cleanup("Skia GRGlInterface could not be created or validated for ANGLE.");

            surfaceHost = SkiaSurfaceHost.TryCreateGl(
                glInterface,
                0,
                safeW,
                safeH,
                samples: 0,
                stencilBits: 8,
                enableRetainedLayer: true,
                requiresPerPixelAlpha: preferDirectComposition);
            if (surfaceHost == null)
                return Cleanup("SkiaSurfaceHost.TryCreateGl failed on ANGLE context.");

            surfaceHost.ApplyPerformanceMode(options.PerformanceMode);

            int normalizedFps = MacPerformancePolicy.NormalizeTargetFps(options.TargetFps);
            MacFrameRateLimitMode initialFpsMode =
                options.FrameRateMode == MacFrameRateLimitMode.AutoVSync && normalizedFps > 0
                    ? MacFrameRateLimitMode.FixedCap
                    : options.FrameRateMode;
            bool initialVsync = MacPerformancePolicy.ShouldEnableVSync(
                options.PerformanceMode,
                initialFpsMode,
                normalizedFps,
                Win32Native.QueryMonitorRefreshRate(hwnd));
#if NET8_0_OR_GREATER
            if (InvokeEglSwapInterval(eglSwapIntervalPtr, display, initialVsync ? 1 : 0) == 0)
            {
                int swapIntErr = InvokeEglGetError(eglGetErrorPtr);
                if (IsRecoverableEglError(swapIntErr))
                    return Cleanup($"eglSwapInterval failed ({FormatEglError(swapIntErr)}).");
            }
#else
            if (eglSwapInterval != null && eglSwapInterval(display, initialVsync ? 1 : 0) == 0)
            {
                int swapIntErr = eglGetError != null ? eglGetError() : 0;
                if (IsRecoverableEglError(swapIntErr))
                    return Cleanup($"eglSwapInterval failed ({FormatEglError(swapIntErr)}).");
            }
#endif

            string dcompTag = usingDirectComposition ? " DirectComposition" : string.Empty;
            string description = $"ANGLE {angleBackendName}{dcompTag} EGL {major}.{minor} ({renderer})";
#if NET8_0_OR_GREATER
            var recoveryApi = new EglRecoveryEntryPoints(
                getProcPtr,
                eglGetPlatformDisplayExtPtr,
                eglGetDisplayPtr,
                eglInitializePtr,
                eglBindApiPtr,
                eglChooseConfigPtr,
                eglCreateWindowSurfacePtr,
                eglCreateContextPtr,
                glGetStringPtr);
#else
            var recoveryApi = new EglRecoveryEntryPoints(
                getProc,
                eglGetPlatformDisplayExt,
                eglGetDisplay,
                eglInitialize,
                eglBindApi,
                eglChooseConfig,
                eglCreateWindowSurface,
                eglCreateContext,
                glGetString);
#endif
            var presenter = new Win32AngleEglPresenter(
                hwnd,
                hdc,
                module,
                display,
                config,
                es3Supported,
                angleBackendName,
                major,
                minor,
                surface,
                context,
                recoveryApi,
#if NET8_0_OR_GREATER
                eglMakeCurrentPtr,
                eglSwapBuffersPtr,
                eglSwapIntervalPtr,
                eglGetErrorPtr,
#else
                eglMakeCurrent,
                eglSwapBuffers,
                eglSwapInterval,
                eglGetError,
#endif
                preferDirectComposition,
                usingDirectComposition,
                options.EnableDriverBlacklist,
                additionalBlacklist,
                initialVsync,
                options.PerformanceMode,
#if NET8_0_OR_GREATER
                eglDestroySurfacePtr,
                eglDestroyContextPtr,
                eglTerminatePtr,
#else
                eglDestroySurface,
                eglDestroyContext,
                eglTerminate,
#endif
                glInterface,
                surfaceHost,
                safeW,
                safeH,
                description);

            return (presenter, description, null);
        }
        catch (Exception ex)
        {
            return Cleanup($"ANGLE initialization exception: {ex.Message}");
        }

        (Win32AngleEglPresenter?, string, string?) Cleanup(string reason)
        {
            bool windowAlive = hwnd != IntPtr.Zero && Win32Native.IsWindow(hwnd);
            bool madeCurrent = false;
            if (surfaceHost != null)
            {
                madeCurrent = windowAlive &&
                              display != IntPtr.Zero &&
                              surface != IntPtr.Zero &&
                              context != IntPtr.Zero &&
#if NET8_0_OR_GREATER
                              eglMakeCurrentPtr != IntPtr.Zero &&
                              InvokeEglMakeCurrent(eglMakeCurrentPtr, display, surface, surface, context) != 0;
#else
                              eglMakeCurrent != null &&
                              eglMakeCurrent(display, surface, surface, context) != 0;
#endif
                if (!madeCurrent)
                    surfaceHost.AbandonGpuContext();
                surfaceHost.Dispose();
            }

            glInterface?.Dispose();

            if (display != IntPtr.Zero)
            {
                if (madeCurrent || (surfaceHost == null && contextMadeCurrent))
                {
#if NET8_0_OR_GREATER
                    if (eglMakeCurrentPtr != IntPtr.Zero)
                        InvokeEglMakeCurrent(eglMakeCurrentPtr, display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
#else
                    eglMakeCurrent?.Invoke(display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
#endif
                }
                if (context != IntPtr.Zero)
                {
#if NET8_0_OR_GREATER
                    InvokeEglDestroyContext(eglDestroyContextPtr, display, context);
#else
                    eglDestroyContext?.Invoke(display, context);
#endif
                }
                if (surface != IntPtr.Zero)
                {
#if NET8_0_OR_GREATER
                    InvokeEglDestroySurface(eglDestroySurfacePtr, display, surface);
#else
                    eglDestroySurface?.Invoke(display, surface);
#endif
                }
                if (displayRefAcquired)
                {
                    displayRefAcquired = false;
#if NET8_0_OR_GREATER
                    ReleaseDisplayAndTerminateIfLast(display, eglTerminatePtr);
#else
                    ReleaseDisplayAndTerminateIfLast(display, eglTerminate);
#endif
                }
            }

            if (hdc != IntPtr.Zero && windowAlive)
                Win32Native.ReleaseDC(hwnd, hdc);

            if (module != IntPtr.Zero)
                Win32Native.FreeLibrary(module);

            return (null, string.Empty, reason);
        }
    }

    public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
    {
        if (_disposed || _needsSurfaceReset || IsContextLost)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);

        if (_surfaceHost == null || _surfaceHost.IsGpuContextLost)
        {
            if (!TryRecoverFromDeviceLoss("Skia GPU context lost (BeginFrame)", EGL_CONTEXT_LOST, safeW, safeH))
                return null;
        }

        if (MakeCurrent(_display, _surface, _surface, _context) == 0)
        {
            int eglError = GetEglError();
            if (!HandleEglFailure("eglMakeCurrent (BeginFrame)", eglError, safeW, safeH, treatUnknownErrorAsLost: false))
                return null;
        }

        if (_disposed || _needsSurfaceReset || IsContextLost || _surfaceHost == null)
            return null;

        ApplyPendingContextStateOnCurrentThread();
        if (_disposed || _needsSurfaceReset || IsContextLost || _surfaceHost == null)
            return null;

        if (safeW != _width || safeH != _height)
        {
            _width = safeW;
            _height = safeH;
            SkiaSurfaceHost? resizeHost = _surfaceHost;
            if (resizeHost != null)
            {
                try
                {
                    resizeHost.Resize(safeW, safeH, 0);
                }
                catch (Exception ex)
                {
                    if (!TryRecoverFromDeviceLoss($"SkiaSurfaceHost.Resize ({ex.Message})", EGL_CONTEXT_LOST, safeW, safeH))
                        return null;
                }
            }
        }

        if (_disposed || _needsSurfaceReset || IsContextLost)
            return null;

        if (_surfaceHost == null || _surfaceHost.IsGpuContextLost)
        {
            if (!TryRecoverFromDeviceLoss("Skia GPU context lost after Resize", EGL_CONTEXT_LOST, safeW, safeH))
                return null;
        }

        SkiaSurfaceHost? host = _surfaceHost;
        if (_disposed || _needsSurfaceReset || IsContextLost || host == null)
            return null;

        SkiaMacCanvas canvas;
        try
        {
            canvas = host.BorrowCanvas();
        }
        catch (Exception ex)
        {
            if (!TryRecoverFromDeviceLoss($"SkiaSurfaceHost.BorrowCanvas ({ex.Message})", EGL_CONTEXT_LOST, safeW, safeH))
                return null;

            SkiaSurfaceHost? recoveredHost = _surfaceHost;
            if (_disposed || _needsSurfaceReset || IsContextLost || recoveredHost == null)
                return null;

            try
            {
                canvas = recoveredHost.BorrowCanvas();
            }
            catch (Exception retryEx)
            {
                MarkUnrecoverableDeviceLoss($"SkiaSurfaceHost.BorrowCanvas failed after recovery: {retryEx.Message}");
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
        if (_disposed)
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
                // Ignore canvas state restore errors if GPU context was lost mid-frame.
            }
        }

        if (_needsSurfaceReset || IsContextLost)
            return;

        if (_surfaceHost == null || _surfaceHost.IsGpuContextLost)
        {
            TryRecoverFromDeviceLoss("Skia GPU context lost (EndFrame)", EGL_CONTEXT_LOST, _width, _height, invalidateOnRecovery: true);
            return;
        }

        if (MakeCurrent(_display, _surface, _surface, _context) == 0)
        {
            int eglError = GetEglError();
            HandleEglFailure("eglMakeCurrent (EndFrame)", eglError, _width, _height, treatUnknownErrorAsLost: true, invalidateOnRecovery: true);
            return;
        }

        SkiaSurfaceHost? host = _surfaceHost;
        if (host == null)
        {
            TryRecoverFromDeviceLoss("Skia surface host missing (EndFrame)", EGL_CONTEXT_LOST, _width, _height, invalidateOnRecovery: true);
            return;
        }

        try
        {
            host.Flush();
        }
        catch (Exception ex)
        {
            TryRecoverFromDeviceLoss($"SkiaSurfaceHost.Flush ({ex.Message})", EGL_CONTEXT_LOST, _width, _height, invalidateOnRecovery: true);
            return;
        }

        if (host.IsGpuContextLost)
        {
            TryRecoverFromDeviceLoss("Skia GPU context lost during Flush", EGL_CONTEXT_LOST, _width, _height, invalidateOnRecovery: true);
            return;
        }

        if (SwapBuffers(_display, _surface) == 0)
        {
            int eglError = GetEglError();
            HandleEglFailure("eglSwapBuffers", eglError, _width, _height, treatUnknownErrorAsLost: true, invalidateOnRecovery: true);
        }
    }

    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        if (_disposed)
            return;

        _desiredPerformanceMode = (int)mode;
        if (Environment.CurrentManagedThreadId != _ownerThreadId || _needsSurfaceReset || IsContextLost || _surfaceHost == null)
            return;

        if (_appliedPerformanceMode == mode)
            return;

        if (MakeCurrent(_display, _surface, _surface, _context) == 0)
        {
            int eglError = GetEglError();
            HandleEglFailure("eglMakeCurrent (ApplyPerformanceMode)", eglError, _width, _height, treatUnknownErrorAsLost: false, invalidateOnRecovery: true);
            return;
        }

        _surfaceHost?.ApplyPerformanceMode(mode);
        _appliedPerformanceMode = mode;
    }

    public void SetVSyncEnabled(bool enabled)
    {
        if (_disposed)
            return;

        _desiredVsyncEnabled = enabled;
        if (Environment.CurrentManagedThreadId != _ownerThreadId || _needsSurfaceReset || IsContextLost || _surfaceHost == null)
            return;

        if (_appliedVsyncEnabled == enabled)
            return;

        if (!HasSwapInterval)
        {
            _appliedVsyncEnabled = enabled;
            return;
        }

        if (MakeCurrent(_display, _surface, _surface, _context) != 0)
        {
            if (SetSwapInterval(_display, enabled ? 1 : 0) == 0)
            {
                int err = GetEglError();
                if (IsRecoverableEglError(err))
                {
                    TryRecoverFromDeviceLoss("eglSwapInterval", err, _width, _height, invalidateOnRecovery: true);
                    return;
                }
            }

            _appliedVsyncEnabled = enabled;
        }
        else
        {
            int eglError = GetEglError();
            HandleEglFailure("eglMakeCurrent (SetVSyncEnabled)", eglError, _width, _height, treatUnknownErrorAsLost: false, invalidateOnRecovery: true);
        }
    }

    public void PurgeIdleResources()
    {
        if (_disposed || _needsSurfaceReset || IsContextLost || _surfaceHost == null || Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        if (MakeCurrent(_display, _surface, _surface, _context) != 0)
        {
            _surfaceHost?.PurgeIdleResources();
        }
        else
        {
            int eglError = GetEglError();
            HandleEglFailure("eglMakeCurrent (PurgeIdleResources)", eglError, _width, _height, treatUnknownErrorAsLost: false, invalidateOnRecovery: true);
        }
    }

    internal void SetRequiresPerPixelAlpha(bool requiresPerPixelAlpha)
    {
        if (_disposed)
            return;

        _requiresPerPixelAlpha = requiresPerPixelAlpha;
        if (_needsSurfaceReset || IsContextLost || _surfaceHost == null || Environment.CurrentManagedThreadId != _ownerThreadId)
            return;

        if (MakeCurrent(_display, _surface, _surface, _context) == 0)
        {
            int eglError = GetEglError();
            HandleEglFailure("eglMakeCurrent (SetRequiresPerPixelAlpha)", eglError, _width, _height, treatUnknownErrorAsLost: false, invalidateOnRecovery: true);
            return;
        }

        _surfaceHost?.SetRequiresPerPixelAlpha(requiresPerPixelAlpha);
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

        bool desiredVsync = _desiredVsyncEnabled;
        if (_appliedVsyncEnabled != desiredVsync)
        {
            if (SetSwapInterval(_display, desiredVsync ? 1 : 0) == 0)
            {
                int err = GetEglError();
                if (IsRecoverableEglError(err))
                {
                    TryRecoverFromDeviceLoss("eglSwapInterval", err, _width, _height);
                    return;
                }
            }

            _appliedVsyncEnabled = desiredVsync;
        }
    }

    public void Resize(int pixelWidth, int pixelHeight)
    {
        if (_disposed || _needsSurfaceReset || IsContextLost)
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
            TryRecoverFromDeviceLoss("Skia GPU context lost (Resize)", EGL_CONTEXT_LOST, safeW, safeH, invalidateOnRecovery: true);
            return;
        }

        if (MakeCurrent(_display, _surface, _surface, _context) != 0)
        {
            try
            {
                host.Resize(safeW, safeH, 0);
                _width = safeW;
                _height = safeH;
                if (host.IsGpuContextLost)
                {
                    TryRecoverFromDeviceLoss("Skia GPU context lost during Resize", EGL_CONTEXT_LOST, safeW, safeH, invalidateOnRecovery: true);
                }
            }
            catch (Exception ex)
            {
                _width = safeW;
                _height = safeH;
                TryRecoverFromDeviceLoss($"SkiaSurfaceHost.Resize ({ex.Message})", EGL_CONTEXT_LOST, safeW, safeH, invalidateOnRecovery: true);
            }
        }
        else
        {
            _width = safeW;
            _height = safeH;
            int eglError = GetEglError();
            HandleEglFailure("eglMakeCurrent (Resize)", eglError, safeW, safeH, treatUnknownErrorAsLost: false, invalidateOnRecovery: true);
        }
    }

    private bool HandleEglFailure(
        string operation,
        int eglError,
        int targetWidth,
        int targetHeight,
        bool treatUnknownErrorAsLost,
        bool invalidateOnRecovery = false)
    {
        if (_disposed)
            return false;

        if (IsRecoverableEglError(eglError))
        {
            return TryRecoverFromDeviceLoss(operation, eglError, targetWidth, targetHeight, invalidateOnRecovery);
        }

        if (eglError == EGL_BAD_NATIVE_WINDOW ||
            eglError == EGL_NOT_INITIALIZED ||
            eglError == EGL_BAD_DISPLAY ||
            (treatUnknownErrorAsLost && (eglError == 0 || eglError != EGL_SUCCESS)))
        {
            MarkUnrecoverableDeviceLoss($"Unrecoverable ANGLE EGL failure during {operation}: {FormatEglError(eglError)}.");
            return false;
        }

        LastGraphicsError = $"ANGLE EGL call {operation} failed: {FormatEglError(eglError)}.";
        return false;
    }

    private bool TryRecoverFromDeviceLoss(
        string triggerOperation,
        int triggerEglError,
        int targetWidth,
        int targetHeight,
        bool invalidateOnRecovery = false)
    {
        if (_disposed || _needsSurfaceReset || _isRecovering)
            return false;

        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            MarkUnrecoverableDeviceLoss(
                $"ANGLE EGL device loss during {triggerOperation} ({FormatEglError(triggerEglError)}) detected off owner thread; cannot rebuild EGL context cross-thread.",
                allowNativeTeardown: false);
            return false;
        }

        bool recovered = false;
        string? recoveryEventMessage = null;
        string? unrecoverableEventMessage = null;

        _isRecovering = true;
        try
        {
            IsContextLost = true;
            _activeCanvas = null;

            bool windowAlive = _hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd);
            if (!windowAlive)
            {
                TeardownDeadGpuResources(releaseDisplay: true, allowNativeTeardown: true);
                unrecoverableEventMessage =
                    $"ANGLE EGL context lost during {triggerOperation} ({FormatEglError(triggerEglError)}) after target HWND was destroyed.";
                FinalizeUnrecoverableState(unrecoverableEventMessage);
            }
            else
            {
                int rebuildW = Math.Max(1, targetWidth > 0 ? targetWidth : _width);
                int rebuildH = Math.Max(1, targetHeight > 0 ? targetHeight : _height);
                if ((targetWidth <= 0 || targetHeight <= 0) &&
                    Win32Native.GetClientRect(_hwnd, out Win32Native.RECT clientRect) &&
                    clientRect.Width > 0 &&
                    clientRect.Height > 0)
                {
                    rebuildW = clientRect.Width;
                    rebuildH = clientRect.Height;
                }

                // On EGL_CONTEXT_LOST (e.g., D3D11 TDR/device removed), release our shared EGLDisplay ref
                // immediately so ANGLE can recreate its underlying D3D11 device when this presenter holds
                // the last ref. For EGL_BAD_SURFACE / EGL_BAD_CONTEXT, try keeping the shared EGLDisplay
                // on the first attempt and only reinitialize the display if that fails.
                bool forceDisplayReinit = triggerEglError == EGL_CONTEXT_LOST ||
                                          _display == IntPtr.Zero ||
                                          _config == IntPtr.Zero;
                TeardownDeadGpuResources(releaseDisplay: forceDisplayReinit, allowNativeTeardown: true);

                long nowTicks = Stopwatch.GetTimestamp();
                PruneExpiredRecoveryTimestamps(nowTicks);

                if (_recoveryAttemptTimestamps.Count >= MaxRecoveryAttemptsPerWindow)
                {
                    TeardownDeadGpuResources(releaseDisplay: true, allowNativeTeardown: true);
                    unrecoverableEventMessage =
                        $"ANGLE EGL recovery budget exhausted ({MaxRecoveryAttemptsPerWindow} attempts within 10s) after {triggerOperation} ({FormatEglError(triggerEglError)}).";
                    FinalizeUnrecoverableState(unrecoverableEventMessage);
                }
                else
                {
                    string? lastAttemptFailure = null;
                    int attemptsUsedThisEvent = 0;

                    while (!_disposed && _recoveryAttemptTimestamps.Count < MaxRecoveryAttemptsPerWindow)
                    {
                        if (attemptsUsedThisEvent > 0)
                        {
                            Thread.Yield();
                            if (!Win32Native.IsWindow(_hwnd))
                            {
                                lastAttemptFailure = "Target HWND was destroyed during recovery.";
                                break;
                            }
                        }

                        attemptsUsedThisEvent++;
                        long attemptTicks = Stopwatch.GetTimestamp();
                        PruneExpiredRecoveryTimestamps(attemptTicks);
                        if (_recoveryAttemptTimestamps.Count >= MaxRecoveryAttemptsPerWindow)
                            break;

                        _recoveryAttemptTimestamps.Enqueue(attemptTicks);

                        bool reinitDisplayThisAttempt = forceDisplayReinit ||
                                                        attemptsUsedThisEvent > 1 ||
                                                        _display == IntPtr.Zero ||
                                                        _config == IntPtr.Zero;
                        if (reinitDisplayThisAttempt && _display != IntPtr.Zero)
                        {
                            TeardownDeadGpuResources(releaseDisplay: true, allowNativeTeardown: true);
                        }

                        var (rebuilt, attemptFailure, attemptEglError) = TryRebuildContextAndSurface(
                            rebuildW,
                            rebuildH,
                            reinitDisplay: reinitDisplayThisAttempt);
                        if (rebuilt)
                        {
                            _width = rebuildW;
                            _height = rebuildH;
                            _needsSurfaceReset = false;
                            IsContextLost = false;
                            DeviceResetCount++;
                            recoveryEventMessage =
                                $"Recovered ANGLE EGL context after {triggerOperation} ({FormatEglError(triggerEglError)}) [reset #{DeviceResetCount}].";
                            LastGraphicsError = recoveryEventMessage;
                            recovered = true;
                            break;
                        }

                        lastAttemptFailure = attemptFailure;
                        if (attemptEglError == EGL_BAD_NATIVE_WINDOW)
                            break;

                        forceDisplayReinit = true;
                    }

                    if (!recovered)
                    {
                        TeardownDeadGpuResources(releaseDisplay: true, allowNativeTeardown: true);
                        string detail = lastAttemptFailure is { Length: > 0 } nonEmptyFailure
                            ? nonEmptyFailure
                            : "retry budget exhausted";
                        unrecoverableEventMessage =
                            $"Unrecoverable ANGLE EGL device loss after {triggerOperation} ({FormatEglError(triggerEglError)}): {detail}";
                        FinalizeUnrecoverableState(unrecoverableEventMessage);
                    }
                    else if (invalidateOnRecovery && !_disposed && Win32Native.IsWindow(_hwnd))
                    {
                        Win32Native.InvalidateRect(_hwnd, IntPtr.Zero, false);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            TeardownDeadGpuResources(releaseDisplay: true, allowNativeTeardown: true);
            unrecoverableEventMessage =
                $"Unrecoverable ANGLE EGL recovery exception after {triggerOperation} ({FormatEglError(triggerEglError)}): {ex.Message}";
            FinalizeUnrecoverableState(unrecoverableEventMessage);
            recovered = false;
            recoveryEventMessage = null;
        }
        finally
        {
            _isRecovering = false;
        }

        if (recovered && recoveryEventMessage != null)
        {
            DeviceLossRecovered?.Invoke(recoveryEventMessage);
        }
        else if (!recovered && unrecoverableEventMessage != null && !_unrecoverableLossNotified)
        {
            _unrecoverableLossNotified = true;
            UnrecoverableDeviceLoss?.Invoke(unrecoverableEventMessage);
        }

        return recovered;
    }

    private (bool Succeeded, string? FailureReason, int FailureEglError) TryRebuildContextAndSurface(
        int width,
        int height,
        bool reinitDisplay)
    {
        IntPtr activeDisplay = _display;
        bool acquiredNewDisplayRef = false;
        IntPtr activeConfig = _config;
        bool es3Supported = _es3Supported;
        string backendName = _angleBackendName;
        int major = _eglMajor;
        int minor = _eglMinor;
        IntPtr newSurface = IntPtr.Zero;
        IntPtr newContext = IntPtr.Zero;
        bool contextMadeCurrent = false;
        GRGlInterface? newGlInterface = null;
        SkiaSurfaceHost? newSurfaceHost = null;

        try
        {
            if (_hdc == IntPtr.Zero)
            {
                _hdc = Win32Native.GetDC(_hwnd);
                if (_hdc == IntPtr.Zero)
                    return CleanupAttempt("GetDC failed for target HWND during recovery.", 0);
            }

            if (reinitDisplay || activeDisplay == IntPtr.Zero)
            {
                activeDisplay = AcquirePlatformDisplay(out backendName);
                if (activeDisplay == IntPtr.Zero)
                {
                    int err = GetEglError();
                    return CleanupAttempt($"Failed to acquire ANGLE EGLDisplay ({FormatEglError(err)}).", err);
                }

                if (!InitializeDisplayWithRef(activeDisplay, out major, out minor))
                {
                    int err = GetEglError();
                    return CleanupAttempt($"eglInitialize failed ({FormatEglError(err)}).", err);
                }
                acquiredNewDisplayRef = true;

                if (BindEglApi(EGL_OPENGL_ES_API) == 0)
                {
                    int err = GetEglError();
                    return CleanupAttempt($"eglBindAPI failed ({FormatEglError(err)}).", err);
                }

                IntPtr[] configs = new IntPtr[1];
                int es3ConfigResult = ChooseEglConfig(activeDisplay, s_es3ConfigAttribs, configs, 1, out int numConfigs);
                es3Supported = es3ConfigResult != 0 && numConfigs > 0;
                if (es3ConfigResult == 0)
                {
                    int es3CfgErr = GetEglError();
                    if (IsRecoverableEglError(es3CfgErr) || es3CfgErr == EGL_NOT_INITIALIZED || es3CfgErr == EGL_BAD_DISPLAY)
                        return CleanupAttempt($"eglChooseConfig (ES3) failed ({FormatEglError(es3CfgErr)}).", es3CfgErr);
                }

                if (!es3Supported)
                {
                    if (ChooseEglConfig(activeDisplay, s_es2ConfigAttribs, configs, 1, out numConfigs) == 0 || numConfigs <= 0)
                    {
                        int err = GetEglError();
                        return CleanupAttempt($"eglChooseConfig failed to locate an RGBA8888 stencil-8 config ({FormatEglError(err)}).", err);
                    }
                }

                activeConfig = configs[0];
            }

            bool usingDirectComposition = false;
            if (_preferDirectComposition)
            {
                newSurface = CreateEglWindowSurface(activeDisplay, activeConfig, _hwnd, s_directCompositionSurfaceAttribs);
                if (newSurface != IntPtr.Zero)
                {
                    usingDirectComposition = true;
                }
                else
                {
                    int dcompErr = GetEglError();
                    if (IsRecoverableEglError(dcompErr) || dcompErr == EGL_BAD_NATIVE_WINDOW)
                        return CleanupAttempt($"eglCreateWindowSurface (DirectComposition) failed ({FormatEglError(dcompErr)}).", dcompErr);
                }
            }

            if (newSurface == IntPtr.Zero)
            {
                newSurface = CreateEglWindowSurface(activeDisplay, activeConfig, _hwnd, null);
                if (newSurface == IntPtr.Zero)
                {
                    int surfErr = GetEglError();
                    return CleanupAttempt($"eglCreateWindowSurface failed ({FormatEglError(surfErr)}).", surfErr);
                }
            }

            if (es3Supported)
            {
                newContext = CreateEglContext(activeDisplay, activeConfig, IntPtr.Zero, s_es3ContextAttribs);
                if (newContext == IntPtr.Zero)
                {
                    int es3Err = GetEglError();
                    if (IsRecoverableEglError(es3Err))
                        return CleanupAttempt($"eglCreateContext (ES3) failed ({FormatEglError(es3Err)}).", es3Err);
                }
            }

            if (newContext == IntPtr.Zero)
            {
                newContext = CreateEglContext(activeDisplay, activeConfig, IntPtr.Zero, s_es2ContextAttribs);
                if (newContext == IntPtr.Zero)
                {
                    int ctxErr = GetEglError();
                    return CleanupAttempt($"eglCreateContext failed ({FormatEglError(ctxErr)}).", ctxErr);
                }
            }

            if (MakeCurrent(activeDisplay, newSurface, newSurface, newContext) == 0)
            {
                int makeCurrentErr = GetEglError();
                return CleanupAttempt($"eglMakeCurrent failed ({FormatEglError(makeCurrentErr)}).", makeCurrentErr);
            }
            contextMadeCurrent = true;

            string renderer = ReadGlRendererString() ?? "ANGLE OpenGL ES";
            if (_enableDriverBlacklist &&
                GpuDriverBlacklist.IsBlacklisted(renderer, _additionalBlacklistedRenderers))
            {
                return CleanupAttempt($"Recovered ANGLE GPU renderer '{renderer}' is blacklisted.", 0);
            }

            newGlInterface = GRGlInterface.CreateAngle(ResolveProc) ?? GRGlInterface.CreateGles(ResolveProc);
            if (newGlInterface == null || !newGlInterface.Validate())
                return CleanupAttempt("Skia GRGlInterface could not be created or validated during recovery.", 0);

            newSurfaceHost = SkiaSurfaceHost.TryCreateGl(
                newGlInterface,
                0,
                width,
                height,
                samples: 0,
                stencilBits: 8,
                enableRetainedLayer: true,
                requiresPerPixelAlpha: _requiresPerPixelAlpha);
            if (newSurfaceHost == null)
                return CleanupAttempt("SkiaSurfaceHost.TryCreateGl failed during recovery.", 0);

            var desiredMode = (MacPerformanceMode)_desiredPerformanceMode;
            newSurfaceHost.ApplyPerformanceMode(desiredMode);

            bool desiredVsync = _desiredVsyncEnabled;
            if (HasSwapInterval && SetSwapInterval(activeDisplay, desiredVsync ? 1 : 0) == 0)
            {
                int swapIntErr = GetEglError();
                if (IsRecoverableEglError(swapIntErr))
                    return CleanupAttempt($"eglSwapInterval failed ({FormatEglError(swapIntErr)}).", swapIntErr);
            }

            // Commit rebuilt GPU resources atomically to this presenter instance.
            _display = activeDisplay;
            if (acquiredNewDisplayRef)
                _displayRefAcquired = true;
            _config = activeConfig;
            _es3Supported = es3Supported;
            _angleBackendName = backendName;
            _eglMajor = major;
            _eglMinor = minor;
            _surface = newSurface;
            _context = newContext;
            _glInterface = newGlInterface;
            _surfaceHost = newSurfaceHost;
            _appliedPerformanceMode = desiredMode;
            _appliedVsyncEnabled = desiredVsync;
            IsDirectCompositionActive = usingDirectComposition;

            string dcompTag = usingDirectComposition ? " DirectComposition" : string.Empty;
            RendererDescription = $"ANGLE {backendName}{dcompTag} EGL {major}.{minor} ({renderer})";
            return (true, null, EGL_SUCCESS);
        }
        catch (Exception ex)
        {
            return CleanupAttempt($"ANGLE recovery exception: {ex.Message}", 0);
        }

        (bool, string?, int) CleanupAttempt(string reason, int eglError)
        {
            if (newSurfaceHost != null)
            {
                newSurfaceHost.AbandonGpuContext();
                try { newSurfaceHost.Dispose(); } catch { }
            }

            if (newGlInterface != null)
            {
                try { newGlInterface.Dispose(); } catch { }
            }

            if (activeDisplay != IntPtr.Zero)
            {
                if (contextMadeCurrent)
                {
                    try { MakeCurrent(activeDisplay, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); } catch { }
                }
                if (newContext != IntPtr.Zero)
                {
                    try { DestroyContext(activeDisplay, newContext); } catch { }
                }
                if (newSurface != IntPtr.Zero)
                {
                    try { DestroySurface(activeDisplay, newSurface); } catch { }
                }
                if (acquiredNewDisplayRef)
                {
                    try { ReleaseDisplayAndTerminateIfLast(activeDisplay); } catch { }
                }
            }

            return (false, reason, eglError);
        }
    }

    private void TeardownDeadGpuResources(bool releaseDisplay, bool allowNativeTeardown)
    {
        _activeCanvas = null;

        SkiaSurfaceHost? host = _surfaceHost;
        _surfaceHost = null;
        if (host != null)
        {
            // Never invoke GL deletion commands on a dead/lost EGL context or off-thread.
            host.AbandonGpuContext();
            try
            {
                host.Dispose();
            }
            catch
            {
                // Ignore teardown errors from an abandoned Skia GPU host.
            }
        }

        GRGlInterface? glInterface = _glInterface;
        _glInterface = null;
        if (glInterface != null)
        {
            try
            {
                glInterface.Dispose();
            }
            catch
            {
                // Ignore native interface disposal errors during recovery/teardown.
            }
        }

        IntPtr display = _display;
        IntPtr context = _context;
        IntPtr surface = _surface;
        _context = IntPtr.Zero;
        _surface = IntPtr.Zero;

        if (allowNativeTeardown && display != IntPtr.Zero)
        {
            try
            {
                MakeCurrent(display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            }
            catch
            {
                // Ignore driver errors when unbinding a lost context.
            }

            if (context != IntPtr.Zero)
            {
                try
                {
                    DestroyContext(display, context);
                }
                catch
                {
                    // Ignore driver errors when destroying a dead EGLContext.
                }
            }

            if (surface != IntPtr.Zero)
            {
                try
                {
                    DestroySurface(display, surface);
                }
                catch
                {
                    // Ignore driver errors when destroying a dead EGLSurface.
                }
            }
        }

        if (releaseDisplay && display != IntPtr.Zero)
        {
            _display = IntPtr.Zero;
            _config = IntPtr.Zero;
            if (_displayRefAcquired)
            {
                _displayRefAcquired = false;
                if (allowNativeTeardown)
                {
                    try
                    {
                        ReleaseDisplayAndTerminateIfLast(display);
                    }
                    catch
                    {
                        // Ignore driver errors during eglTerminate on a dead display.
                    }
                }
                else
                {
                    ReleaseDisplayRef(display);
                }
            }
        }
    }

    private void MarkUnrecoverableDeviceLoss(string reason, bool allowNativeTeardown = true)
    {
        if (_disposed)
            return;

        if (!_needsSurfaceReset || !IsContextLost)
        {
            TeardownDeadGpuResources(releaseDisplay: true, allowNativeTeardown: allowNativeTeardown);
            FinalizeUnrecoverableState(reason);
        }
        else if (LastGraphicsError is not { Length: > 0 })
        {
            LastGraphicsError = reason;
        }

        if (!_unrecoverableLossNotified)
        {
            _unrecoverableLossNotified = true;
            UnrecoverableDeviceLoss?.Invoke(reason);
        }
    }

    private void FinalizeUnrecoverableState(string reason)
    {
        _activeCanvas = null;
        _needsSurfaceReset = true;
        IsContextLost = true;
        LastGraphicsError = reason;
    }

    private void PruneExpiredRecoveryTimestamps(long nowTicks)
    {
        while (_recoveryAttemptTimestamps.Count > 0 &&
               (nowTicks - _recoveryAttemptTimestamps.Peek()) > RecoveryWindowTicks)
        {
            _recoveryAttemptTimestamps.Dequeue();
        }
    }

    private static string FormatEglError(int eglError) => eglError switch
    {
        EGL_SUCCESS => "EGL_SUCCESS (0x3000)",
        EGL_NOT_INITIALIZED => "EGL_NOT_INITIALIZED (0x3001)",
        EGL_BAD_ACCESS => "EGL_BAD_ACCESS (0x3002)",
        EGL_BAD_ALLOC => "EGL_BAD_ALLOC (0x3003)",
        EGL_BAD_CONTEXT => "EGL_BAD_CONTEXT (0x3006)",
        EGL_BAD_DISPLAY => "EGL_BAD_DISPLAY (0x3008)",
        EGL_BAD_NATIVE_WINDOW => "EGL_BAD_NATIVE_WINDOW (0x300B)",
        EGL_BAD_SURFACE => "EGL_BAD_SURFACE (0x300D)",
        EGL_CONTEXT_LOST => "EGL_CONTEXT_LOST (0x300E)",
        _ => $"0x{eglError:X4}"
    };

    private static string[] CopyStringList(IReadOnlyList<string>? source)
    {
        if (source == null || source.Count == 0)
            return Array.Empty<string>();

        var copy = new string[source.Count];
        for (int i = 0; i < source.Count; i++)
            copy[i] = source[i];
        return copy;
    }

    /// <summary>
    /// Renders an offscreen snapshot on the active ANGLE GPU context (running Liquid Glass blurs on GPU
    /// in ~2–4 ms instead of ~200 ms on CPU) and returns a detached CPU raster <see cref="SKImage"/>
    /// suitable for layered-window maximize/minimize animation overlays.
    /// </summary>
    internal SKImage? TryCaptureGpuRasterSnapshot(int pixelWidth, int pixelHeight, Action<IMacCanvas> renderAction)
    {
        if (_disposed || _needsSurfaceReset || IsContextLost || renderAction == null || pixelWidth <= 0 || pixelHeight <= 0)
            return null;

        if (_surfaceHost == null || _surfaceHost.IsGpuContextLost)
        {
            if (!TryRecoverFromDeviceLoss("Skia GPU context lost (Snapshot)", EGL_CONTEXT_LOST, _width, _height))
                return null;
        }

        if (MakeCurrent(_display, _surface, _surface, _context) == 0)
        {
            int eglError = GetEglError();
            if (!HandleEglFailure("eglMakeCurrent (Snapshot)", eglError, _width, _height, treatUnknownErrorAsLost: false))
                return null;
        }

        SkiaSurfaceHost? host = _surfaceHost;
        GRContext? grContext = host?.GrContext;
        if (host == null || grContext == null)
            return null;

        try
        {
            var info = new SKImageInfo(pixelWidth, pixelHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surfaceProps = new SKSurfaceProperties(SKPixelGeometry.Unknown);
            using SKSurface? gpuSurface = SKSurface.Create(
                (GRRecordingContext)grContext,
                budgeted: true,
                info,
                sampleCount: 0,
                origin: GRSurfaceOrigin.TopLeft,
                props: surfaceProps,
                shouldCreateWithMips: false);
            if (gpuSurface == null)
                return null;

            gpuSurface.Canvas.Clear(SKColors.Transparent);
            using (SkiaFontCache.SuppressLcdSubpixel())
            using (var canvas = new SkiaMacCanvas(gpuSurface.Canvas, null, null, null, grContext) { PerformanceMode = host.PerformanceMode })
            {
                renderAction(canvas);
            }

            gpuSurface.Flush();
            grContext.Flush();

            var rasterInfo = new SKImageInfo(pixelWidth, pixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var rasterBitmap = new SKBitmap(rasterInfo);
            if (!gpuSurface.ReadPixels(rasterInfo, rasterBitmap.GetPixels(), rasterBitmap.RowBytes, 0, 0))
                return null;

            return SKImage.FromBitmap(rasterBitmap);
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        _disposed = true;
        _activeCanvas = null;

        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            // Never issue cross-thread EGL/GL driver calls from off the owning thread.
            // Mark abandoned, dispose managed Skia wrappers without GL deletes, and release
            // our shared EGLDisplay reference count without invoking eglTerminate off-thread.
            _needsSurfaceReset = true;
            IsContextLost = true;
            TeardownDeadGpuResources(releaseDisplay: true, allowNativeTeardown: false);
            return;
        }

        bool windowAlive = _hwnd != IntPtr.Zero && Win32Native.IsWindow(_hwnd);
        SkiaSurfaceHost? host = _surfaceHost;
        _surfaceHost = null;
        GRGlInterface? glInterface = _glInterface;
        _glInterface = null;

        bool madeCurrent = windowAlive &&
                           !_needsSurfaceReset &&
                           !IsContextLost &&
                           host != null &&
                           !host.IsGpuContextLost &&
                           _display != IntPtr.Zero &&
                           _surface != IntPtr.Zero &&
                           _context != IntPtr.Zero &&
                           MakeCurrent(_display, _surface, _surface, _context) != 0;

        if (host != null)
        {
            if (!madeCurrent)
            {
                // Abandon Skia's GPU context before disposing so Skia never issues GL delete commands
                // against another open window's active GL context or a dead/lost device.
                host.AbandonGpuContext();
            }

            try { host.Dispose(); } catch { }
        }

        if (glInterface != null)
        {
            try { glInterface.Dispose(); } catch { }
        }

        IntPtr display = _display;
        IntPtr context = _context;
        IntPtr surface = _surface;
        bool hadDisplayRef = _displayRefAcquired;
        _display = IntPtr.Zero;
        _config = IntPtr.Zero;
        _context = IntPtr.Zero;
        _surface = IntPtr.Zero;
        _displayRefAcquired = false;

        if (madeCurrent && display != IntPtr.Zero)
        {
            try { MakeCurrent(display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        if (display != IntPtr.Zero)
        {
            if (context != IntPtr.Zero)
            {
                try { DestroyContext(display, context); } catch { }
            }
            if (surface != IntPtr.Zero)
            {
                try { DestroySurface(display, surface); } catch { }
            }
            if (hadDisplayRef)
            {
                try { ReleaseDisplayAndTerminateIfLast(display); } catch { }
            }
        }

        IntPtr hdc = _hdc;
        _hdc = IntPtr.Zero;
        if (hdc != IntPtr.Zero && windowAlive)
            Win32Native.ReleaseDC(_hwnd, hdc);
        if (_angleModule != IntPtr.Zero)
            Win32Native.FreeLibrary(_angleModule);
    }

    private IntPtr ResolveProc(string name)
    {
#if NET8_0_OR_GREATER
        IntPtr ptr = InvokeEglGetProcAddress(_recoveryApi.GetProcAddress, name);
#else
        IntPtr ptr = _recoveryApi.GetProcAddress(name);
#endif
        if (ptr == IntPtr.Zero)
            ptr = Win32Native.GetProcAddress(_angleModule, name);
        return ptr;
    }

    private IntPtr AcquirePlatformDisplay(out string angleBackendName)
    {
        IntPtr display = IntPtr.Zero;
        angleBackendName = "D3D11";

#if NET8_0_OR_GREATER
        if (_recoveryApi.GetPlatformDisplayExt != IntPtr.Zero)
        {
            display = InvokeEglGetPlatformDisplayExt(_recoveryApi.GetPlatformDisplayExt, EGL_PLATFORM_ANGLE_ANGLE, _hdc, s_d3d11DisplayAttribs);
            if (display == IntPtr.Zero)
            {
                angleBackendName = "D3D9";
                display = InvokeEglGetPlatformDisplayExt(_recoveryApi.GetPlatformDisplayExt, EGL_PLATFORM_ANGLE_ANGLE, _hdc, s_d3d9DisplayAttribs);
            }
        }

        if (display == IntPtr.Zero && _recoveryApi.GetDisplay != IntPtr.Zero)
        {
            angleBackendName = "Default";
            display = InvokeEglGetDisplay(_recoveryApi.GetDisplay, _hdc);
        }
#else
        if (_recoveryApi.GetPlatformDisplayExt != null)
        {
            display = _recoveryApi.GetPlatformDisplayExt(EGL_PLATFORM_ANGLE_ANGLE, _hdc, s_d3d11DisplayAttribs);
            if (display == IntPtr.Zero)
            {
                angleBackendName = "D3D9";
                display = _recoveryApi.GetPlatformDisplayExt(EGL_PLATFORM_ANGLE_ANGLE, _hdc, s_d3d9DisplayAttribs);
            }
        }

        if (display == IntPtr.Zero && _recoveryApi.GetDisplay != null)
        {
            angleBackendName = "Default";
            display = _recoveryApi.GetDisplay(_hdc);
        }
#endif
        return display;
    }

    private bool InitializeDisplayWithRef(IntPtr display, out int major, out int minor)
    {
        lock (s_displayRefLock)
        {
#if NET8_0_OR_GREATER
            bool initialized = InvokeEglInitialize(_recoveryApi.Initialize, display, out major, out minor) != 0;
#else
            bool initialized = _recoveryApi.Initialize(display, out major, out minor) != 0;
#endif
            if (initialized)
            {
                s_displayRefCounts.TryGetValue(display, out int existingRefs);
                s_displayRefCounts[display] = existingRefs + 1;
            }

            return initialized;
        }
    }

    private int BindEglApi(int api)
    {
#if NET8_0_OR_GREATER
        return InvokeEglBindApi(_recoveryApi.BindApi, api);
#else
        return _recoveryApi.BindApi(api);
#endif
    }

    private int ChooseEglConfig(IntPtr display, int[] attribList, IntPtr[] configs, int configSize, out int numConfig)
    {
#if NET8_0_OR_GREATER
        return InvokeEglChooseConfig(_recoveryApi.ChooseConfig, display, attribList, configs, configSize, out numConfig);
#else
        return _recoveryApi.ChooseConfig(display, attribList, configs, configSize, out numConfig);
#endif
    }

    private IntPtr CreateEglWindowSurface(IntPtr display, IntPtr config, IntPtr nativeWindow, int[]? attribList)
    {
#if NET8_0_OR_GREATER
        return InvokeEglCreateWindowSurface(_recoveryApi.CreateWindowSurface, display, config, nativeWindow, attribList);
#else
        return _recoveryApi.CreateWindowSurface(display, config, nativeWindow, attribList);
#endif
    }

    private IntPtr CreateEglContext(IntPtr display, IntPtr config, IntPtr shareContext, int[] attribList)
    {
#if NET8_0_OR_GREATER
        return InvokeEglCreateContext(_recoveryApi.CreateContext, display, config, shareContext, attribList);
#else
        return _recoveryApi.CreateContext(display, config, shareContext, attribList);
#endif
    }

    private string? ReadGlRendererString() =>
        ReadGlString(_recoveryApi.GlGetString, Win32Native.GL_RENDERER);

    private void ReleaseDisplayAndTerminateIfLast(IntPtr display)
    {
#if NET8_0_OR_GREATER
        unsafe { ReleaseDisplayAndTerminateIfLast(display, (IntPtr)_eglTerminate); }
#else
        ReleaseDisplayAndTerminateIfLast(display, _eglTerminate);
#endif
    }

    private int MakeCurrent(IntPtr display, IntPtr draw, IntPtr read, IntPtr context)
    {
#if NET8_0_OR_GREATER
        unsafe { return _eglMakeCurrent(display, draw, read, context); }
#else
        return _eglMakeCurrent(display, draw, read, context);
#endif
    }

    private int SwapBuffers(IntPtr display, IntPtr surface)
    {
#if NET8_0_OR_GREATER
        unsafe { return _eglSwapBuffers(display, surface); }
#else
        return _eglSwapBuffers(display, surface);
#endif
    }

    private bool HasSwapInterval
    {
        get
        {
#if NET8_0_OR_GREATER
            unsafe { return _eglSwapInterval != null; }
#else
            return _eglSwapInterval != null;
#endif
        }
    }

    private int SetSwapInterval(IntPtr display, int interval)
    {
#if NET8_0_OR_GREATER
        unsafe
        {
            return _eglSwapInterval != null ? _eglSwapInterval(display, interval) : EGL_TRUE;
        }
#else
        return _eglSwapInterval != null ? _eglSwapInterval(display, interval) : EGL_TRUE;
#endif
    }

    private int GetEglError()
    {
#if NET8_0_OR_GREATER
        unsafe { return _eglGetError != null ? _eglGetError() : 0; }
#else
        return _eglGetError != null ? _eglGetError() : 0;
#endif
    }

    private void DestroySurface(IntPtr display, IntPtr surface)
    {
#if NET8_0_OR_GREATER
        unsafe { _eglDestroySurface(display, surface); }
#else
        _eglDestroySurface(display, surface);
#endif
    }

    private void DestroyContext(IntPtr display, IntPtr context)
    {
#if NET8_0_OR_GREATER
        unsafe { _eglDestroyContext(display, context); }
#else
        _eglDestroyContext(display, context);
#endif
    }

#if NET8_0_OR_GREATER
    private static void ReleaseDisplayAndTerminateIfLast(IntPtr display, IntPtr eglTerminatePtr)
    {
        if (display == IntPtr.Zero)
            return;

        lock (s_displayRefLock)
        {
            if (!s_displayRefCounts.TryGetValue(display, out int count))
                return;

            if (count > 1)
            {
                s_displayRefCounts[display] = count - 1;
                return;
            }

            s_displayRefCounts.Remove(display);
            if (eglTerminatePtr != IntPtr.Zero)
            {
                unsafe { ((delegate* unmanaged[Stdcall]<IntPtr, int>)eglTerminatePtr)(display); }
            }
        }
    }
#else
    private static void ReleaseDisplayAndTerminateIfLast(IntPtr display, EglTerminateDelegate? eglTerminate)
    {
        if (display == IntPtr.Zero)
            return;

        lock (s_displayRefLock)
        {
            if (!s_displayRefCounts.TryGetValue(display, out int count))
                return;

            if (count > 1)
            {
                s_displayRefCounts[display] = count - 1;
                return;
            }

            s_displayRefCounts.Remove(display);
            eglTerminate?.Invoke(display);
        }
    }
#endif

    private static void ReleaseDisplayRef(IntPtr display)
    {
        if (display == IntPtr.Zero)
            return;

        lock (s_displayRefLock)
        {
            if (!s_displayRefCounts.TryGetValue(display, out int count))
                return;

            if (count > 1)
                s_displayRefCounts[display] = count - 1;
            else
                s_displayRefCounts.Remove(display);
        }
    }

    /// <summary>
    /// Returns ordered architecture-matched candidate paths for <c>av_libglesv2.dll</c> so both
    /// <c>net48</c> and <c>net8+</c> prefer the architecture-specific native binary before falling
    /// back to root output or standard DLL search paths.
    /// </summary>
    public static IReadOnlyList<string> GetCandidateAngleLibraryPaths(string baseDir, Architecture processArch)
    {
        (string ridArch, string shortArch) = processArch switch
        {
            Architecture.Arm64 => ("win-arm64", "arm64"),
            Architecture.X86 => ("win-x86", "x86"),
            _ => ("win-x64", "x64")
        };

        var candidates = new List<string>(4);
        if (!string.IsNullOrWhiteSpace(baseDir))
        {
            candidates.Add(Path.Combine(baseDir, "runtimes", ridArch, "native", "av_libglesv2.dll"));
            candidates.Add(Path.Combine(baseDir, shortArch, "av_libglesv2.dll"));
            candidates.Add(Path.Combine(baseDir, "av_libglesv2.dll"));
        }

        candidates.Add("av_libGLESv2.dll");
        return candidates;
    }

    private static IntPtr TryLoadAngleModule()
    {
        Architecture arch = RuntimeInformation.ProcessArchitecture;
        string baseDir = AppContext.BaseDirectory ?? string.Empty;
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;

        string secondaryDir = string.Empty;
#if NET8_0_OR_GREATER
        try
        {
            string? processPath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(processPath))
                secondaryDir = Path.GetDirectoryName(processPath) ?? string.Empty;
        }
        catch
        {
            // Ignore restricted host environments.
        }
#else
        try
        {
            string location = typeof(Win32AngleEglPresenter).Assembly.Location;
            if (!string.IsNullOrWhiteSpace(location))
                secondaryDir = Path.GetDirectoryName(location) ?? string.Empty;
        }
        catch
        {
            // Ignore dynamic assembly hosts where Location may be empty.
        }
#endif

        // Probe architecture-matched subdirectories across BaseDirectory and secondary directory first,
        // before falling back to root/PATH lookup (prevents a stale root x86 DLL from shadowing x64).
        bool hasDistinctSecondaryDir = !string.IsNullOrEmpty(secondaryDir) &&
            !string.Equals(secondaryDir.TrimEnd('\\', '/'), baseDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

        IntPtr handle = TryLoadFromCandidateList(GetCandidateAngleLibraryPaths(baseDir, arch), skipBareName: hasDistinctSecondaryDir);
        if (handle != IntPtr.Zero)
            return handle;

        if (hasDistinctSecondaryDir)
        {
            handle = TryLoadFromCandidateList(GetCandidateAngleLibraryPaths(secondaryDir, arch), skipBareName: false);
            if (handle != IntPtr.Zero)
                return handle;
        }

        return Win32Native.LoadLibraryW("av_libGLESv2.dll");
    }

    private static IntPtr TryLoadFromCandidateList(IReadOnlyList<string> candidates, bool skipBareName)
    {
        for (int i = 0; i < candidates.Count; i++)
        {
            string candidate = candidates[i];
            if (!Path.IsPathRooted(candidate))
            {
                if (skipBareName)
                    continue;
            }
            else if (!File.Exists(candidate))
            {
                continue;
            }

            IntPtr handle = Win32Native.LoadLibraryW(candidate);
            if (handle != IntPtr.Zero)
                return handle;
        }

        return IntPtr.Zero;
    }

#if NET8_0_OR_GREATER
    private static unsafe IntPtr InvokeEglGetProcAddress(IntPtr getProcPtr, string name)
    {
        if (getProcPtr == IntPtr.Zero || string.IsNullOrEmpty(name))
            return IntPtr.Zero;

        var getProc = (delegate* unmanaged[Stdcall]<byte*, IntPtr>)getProcPtr;
        int maxByteCount = Encoding.UTF8.GetMaxByteCount(name.Length) + 1;
        if (maxByteCount <= 256)
        {
            byte* pName = stackalloc byte[maxByteCount];
            int written = Encoding.UTF8.GetBytes(name.AsSpan(), new Span<byte>(pName, maxByteCount));
            pName[written] = 0;
            return getProc(pName);
        }

        byte[] heapBuffer = new byte[maxByteCount];
        int heapWritten = Encoding.UTF8.GetBytes(name.AsSpan(), heapBuffer.AsSpan());
        heapBuffer[heapWritten] = 0;
        fixed (byte* pName = heapBuffer)
        {
            return getProc(pName);
        }
    }

    private static unsafe IntPtr InvokeEglGetPlatformDisplayExt(IntPtr fnPtr, int platform, IntPtr nativeDisplay, int[]? attribList)
    {
        var fn = (delegate* unmanaged[Stdcall]<int, IntPtr, int*, IntPtr>)fnPtr;
        if (attribList == null)
            return fn(platform, nativeDisplay, null);

        fixed (int* pAttribs = attribList)
        {
            return fn(platform, nativeDisplay, pAttribs);
        }
    }

    private static unsafe IntPtr InvokeEglGetDisplay(IntPtr fnPtr, IntPtr nativeDisplay)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)fnPtr)(nativeDisplay);

    private static unsafe int InvokeEglInitialize(IntPtr fnPtr, IntPtr display, out int major, out int minor)
    {
        int localMajor = 0;
        int localMinor = 0;
        int res = ((delegate* unmanaged[Stdcall]<IntPtr, int*, int*, int>)fnPtr)(display, &localMajor, &localMinor);
        major = localMajor;
        minor = localMinor;
        return res;
    }

    private static unsafe int InvokeEglBindApi(IntPtr fnPtr, int api)
        => ((delegate* unmanaged[Stdcall]<int, int>)fnPtr)(api);

    private static unsafe int InvokeEglChooseConfig(
        IntPtr fnPtr,
        IntPtr display,
        int[] attribList,
        IntPtr[] configs,
        int configSize,
        out int numConfig)
    {
        int localNum = 0;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, int*, IntPtr*, int, int*, int>)fnPtr;
        fixed (int* pAttribs = attribList)
        fixed (IntPtr* pConfigs = configs)
        {
            int res = fn(display, pAttribs, pConfigs, configSize, &localNum);
            numConfig = localNum;
            return res;
        }
    }

    private static unsafe IntPtr InvokeEglCreateWindowSurface(
        IntPtr fnPtr,
        IntPtr display,
        IntPtr config,
        IntPtr nativeWindow,
        int[]? attribList)
    {
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int*, IntPtr>)fnPtr;
        if (attribList == null)
            return fn(display, config, nativeWindow, null);

        fixed (int* pAttribs = attribList)
        {
            return fn(display, config, nativeWindow, pAttribs);
        }
    }

    private static unsafe IntPtr InvokeEglCreateContext(
        IntPtr fnPtr,
        IntPtr display,
        IntPtr config,
        IntPtr shareContext,
        int[] attribList)
    {
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int*, IntPtr>)fnPtr;
        fixed (int* pAttribs = attribList)
        {
            return fn(display, config, shareContext, pAttribs);
        }
    }

    private static unsafe int InvokeEglMakeCurrent(IntPtr fnPtr, IntPtr display, IntPtr draw, IntPtr read, IntPtr context)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, int>)fnPtr)(display, draw, read, context);

    private static unsafe int InvokeEglSwapInterval(IntPtr fnPtr, IntPtr display, int interval)
        => fnPtr != IntPtr.Zero ? ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)fnPtr)(display, interval) : EGL_TRUE;

    private static unsafe void InvokeEglDestroySurface(IntPtr fnPtr, IntPtr display, IntPtr surface)
    {
        if (fnPtr != IntPtr.Zero)
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)fnPtr)(display, surface);
    }

    private static unsafe void InvokeEglDestroyContext(IntPtr fnPtr, IntPtr display, IntPtr context)
    {
        if (fnPtr != IntPtr.Zero)
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)fnPtr)(display, context);
    }

    private static unsafe int InvokeEglGetError(IntPtr fnPtr)
        => fnPtr != IntPtr.Zero ? ((delegate* unmanaged[Stdcall]<int>)fnPtr)() : 0;

    private static unsafe string? ReadGlString(IntPtr glGetStringPtr, uint name)
    {
        if (glGetStringPtr == IntPtr.Zero)
            return null;
        IntPtr ptr = ((delegate* unmanaged[Stdcall]<uint, IntPtr>)glGetStringPtr)(name);
        return ptr != IntPtr.Zero ? Marshal.PtrToStringAnsi(ptr) : null;
    }
#else
    private static string? ReadGlString(GlGetStringDelegate? glGetString, uint name)
    {
        if (glGetString == null)
            return null;
        IntPtr ptr = glGetString(name);
        return ptr != IntPtr.Zero ? Marshal.PtrToStringAnsi(ptr) : null;
    }
#endif
}
