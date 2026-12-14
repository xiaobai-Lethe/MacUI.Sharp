using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Manages a SkiaSharp <see cref="SKSurface"/> backed either by a GPU OpenGL/ANGLE render target
/// (with an optional Avalonia-style persistent GPU offscreen backing layer for flicker-free partial repaints)
/// or a CPU software raster surface (<see cref="SKColorType.Bgra8888"/>, premultiplied alpha).
/// </summary>
public sealed class SkiaSurfaceHost : IDisposable
{
    private const int RetirementTrimFrameInterval = 60;
    private static int _globalFlushCount;

    private readonly int _samples;
    private readonly int _stencilBits;
    private readonly bool _enableRetainedLayer;
    private bool _requiresPerPixelAlpha;
    private bool _retainedLayerNeedsFullFrame;
    private GRContext? _grContext;
    private GRBackendRenderTarget? _renderTarget;
    private SKSurface? _surface;
    private SKSurface? _retainedLayer;
    private SKPaint? _blitPaint;
    private SkiaMacCanvas? _borrowedCanvas;
    private SkiaTypefaceCache? _borrowedTypefaceCache;
    private MacPerformanceMode _performanceMode = MacPerformanceMode.Balanced;
    private int _framebufferId;
    private bool _disposed;

    private SkiaSurfaceHost(
        SKSurface surface,
        SKSurface? retainedLayer,
        GRContext? grContext,
        GRBackendRenderTarget? renderTarget,
        int pixelWidth,
        int pixelHeight,
        int framebufferId,
        int samples,
        int stencilBits,
        bool isGpuAccelerated,
        bool enableRetainedLayer,
        bool requiresPerPixelAlpha)
    {
        _surface = surface;
        _retainedLayer = retainedLayer;
        _grContext = grContext;
        _renderTarget = renderTarget;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        _framebufferId = framebufferId;
        _samples = samples;
        _stencilBits = stencilBits;
        IsGpuAccelerated = isGpuAccelerated;
        _enableRetainedLayer = enableRetainedLayer;
        _requiresPerPixelAlpha = requiresPerPixelAlpha;
        _retainedLayerNeedsFullFrame = retainedLayer is not null;
    }

    /// <summary>
    /// Gets a value indicating whether this surface host is backed by GPU hardware acceleration.
    /// </summary>
    public bool IsGpuAccelerated { get; }

    /// <summary>
    /// Gets a value indicating whether the underlying GPU context has been lost or explicitly
    /// abandoned via <see cref="AbandonGpuContext"/>. When <see langword="true"/>, GL flush, present,
    /// resize, and dispose operations skip native GPU calls to prevent driver crashes or cross-window corruption.
    /// </summary>
    public bool IsGpuContextLost { get; private set; }

    /// <summary>
    /// Gets a value indicating whether this surface host is configured for per-pixel alpha transparency
    /// (such as Mica/Acrylic/Tabbed backdrops or transparent ARGB windows). When <see langword="false"/>,
    /// GPU surfaces use <see cref="SKPixelGeometry.RgbHorizontal"/> for crisp ClearType LCD text; when
    /// <see langword="true"/>, GPU surfaces use <see cref="SKPixelGeometry.Unknown"/> to prevent subpixel
    /// color fringing on transparent pixels.
    /// </summary>
    public bool RequiresPerPixelAlpha => _requiresPerPixelAlpha;

    /// <summary>
    /// Gets a value indicating whether an Avalonia-style persistent GPU offscreen backing layer
    /// is actively allocated for flicker-free dirty-rect partial repainting.
    /// </summary>
    public bool IsRetainedGpuLayerActive =>
        !_disposed && !IsGpuContextLost && IsGpuAccelerated && _retainedLayer is not null && _surface is not null;

    /// <summary>
    /// Gets a value indicating whether this host preserves back-buffer pixels across frames
    /// (always <see langword="true"/> for CPU software surfaces, and <see langword="true"/> on GPU
    /// whenever the persistent GPU offscreen backing layer is active and has valid contents).
    /// </summary>
    public bool SupportsPreservedBackBuffer =>
        !_disposed &&
        !IsGpuContextLost &&
        _surface is not null &&
        (!IsGpuAccelerated || (_retainedLayer is not null && !_retainedLayerNeedsFullFrame));

    /// <summary>
    /// Gets the current surface width in physical pixels.
    /// </summary>
    public int PixelWidth { get; private set; }

    /// <summary>
    /// Gets the current surface height in physical pixels.
    /// </summary>
    public int PixelHeight { get; private set; }

    /// <summary>
    /// Gets the primary swap-chain (GPU framebuffer) or software <see cref="SKSurface"/>.
    /// </summary>
    public SKSurface Surface
    {
        get
        {
            ThrowIfDisposed();
            if (IsGpuAccelerated && _grContext is not null && _grContext.IsAbandoned)
            {
                IsGpuContextLost = true;
            }

            if (IsGpuContextLost || _surface is null)
            {
                throw new InvalidOperationException(
                    "The Skia surface is unavailable because the GPU context was lost or failed to resize.");
            }

            return _surface;
        }
    }

    /// <summary>
    /// Gets the active drawing target <see cref="SKSurface"/>: the persistent GPU offscreen backing layer
    /// when <see cref="IsRetainedGpuLayerActive"/> is <see langword="true"/>, or <see cref="Surface"/> otherwise.
    /// </summary>
    public SKSurface DrawSurface
    {
        get
        {
            ThrowIfDisposed();
            if (IsGpuAccelerated && _grContext is not null && _grContext.IsAbandoned)
            {
                IsGpuContextLost = true;
            }

            if (IsGpuContextLost || _surface is null)
            {
                throw new InvalidOperationException(
                    "The Skia drawing surface is unavailable because the GPU context was lost or failed to resize.");
            }

            return _retainedLayer ?? _surface;
        }
    }

    /// <summary>
    /// Gets the active <see cref="MacPerformanceMode"/> applied to this surface host, its GPU cache budget,
    /// and canvases created or borrowed from it.
    /// </summary>
    public MacPerformanceMode PerformanceMode => _performanceMode;

    /// <summary>
    /// Gets the GPU <see cref="GRContext"/> when <see cref="IsGpuAccelerated"/> is <c>true</c> and the context
    /// has not been disposed or abandoned; otherwise <c>null</c>.
    /// </summary>
    public GRContext? GrContext =>
        (_disposed || IsGpuContextLost || (_grContext is not null && _grContext.IsAbandoned))
            ? null
            : _grContext;

    /// <summary>
    /// Gets the current Skia GPU resource cache occupancy in bytes (<c>0</c> for CPU software, lost-context, or disposed hosts).
    /// </summary>
    public long GpuResourceCacheBytes
    {
        get
        {
            if (_disposed || IsGpuContextLost || _grContext is null || _grContext.IsAbandoned)
            {
                return 0L;
            }

            _grContext.GetResourceCacheUsage(out _, out long bytes);
            return bytes;
        }
    }

    /// <summary>
    /// Attempts to create a GPU-accelerated <see cref="SkiaSurfaceHost"/> bound to an OpenGL/ANGLE framebuffer.
    /// When <paramref name="enableRetainedLayer"/> is <see langword="true"/> (default), also allocates an
    /// Avalonia-style persistent GPU offscreen backing surface so partial dirty-rect repaints remain flicker-free
    /// across swap-chain buffer swaps (gracefully falling back to direct rendering if offscreen allocation fails).
    /// When <paramref name="requiresPerPixelAlpha"/> is <see langword="false"/> (default), uses
    /// <see cref="SKPixelGeometry.RgbHorizontal"/> so ClearType LCD subpixel text stays crisp on opaque GPU windows;
    /// when <see langword="true"/> (Mica/Acrylic/Tabbed backdrops or ARGB transparent windows), uses
    /// <see cref="SKPixelGeometry.Unknown"/> to prevent subpixel color fringing on transparent pixels.
    /// Returns <c>null</c> if GPU surface initialization fails so the caller can fall back to <see cref="CreateSoftware"/>.
    /// </summary>
    public static SkiaSurfaceHost? TryCreateGl(
        GRGlInterface glInterface,
        int framebufferId,
        int width,
        int height,
        int samples = 0,
        int stencilBits = 8,
        bool enableRetainedLayer = true,
        bool requiresPerPixelAlpha = false)
    {
        if (glInterface is null)
        {
            return null;
        }

        int safeWidth = Math.Max(1, width);
        int safeHeight = Math.Max(1, height);
        int safeSamples = Math.Max(0, samples);
        int safeStencil = Math.Max(0, stencilBits);

        GRContext? grContext = null;
        GRBackendRenderTarget? renderTarget = null;
        SKSurface? surface = null;
        SKSurface? retainedLayer = null;

        try
        {
            grContext = GRContext.CreateGl(glInterface);
            if (grContext is null)
            {
                return null;
            }

            grContext.SetResourceCacheLimit(
                MacPerformancePolicy.GetGpuResourceCacheLimitBytes(MacPerformanceMode.Balanced));

            if (!TryCreateGlSurface(
                    grContext,
                    framebufferId,
                    safeWidth,
                    safeHeight,
                    safeSamples,
                    safeStencil,
                    requiresPerPixelAlpha,
                    out renderTarget,
                    out surface))
            {
                GRContext failedContext = grContext;
                grContext = null;
                SafeDispose(failedContext);
                return null;
            }

            if (enableRetainedLayer)
            {
                retainedLayer = TryCreateRetainedGpuLayer(grContext, safeWidth, safeHeight, requiresPerPixelAlpha);
            }

            return new SkiaSurfaceHost(
                surface!,
                retainedLayer,
                grContext,
                renderTarget,
                safeWidth,
                safeHeight,
                framebufferId,
                safeSamples,
                safeStencil,
                isGpuAccelerated: true,
                enableRetainedLayer: enableRetainedLayer,
                requiresPerPixelAlpha: requiresPerPixelAlpha);
        }
        catch
        {
            SafeDispose(retainedLayer);
            SafeDispose(surface);
            SafeDispose(renderTarget);
            SafeDispose(grContext);
            return null;
        }
    }

    /// <summary>
    /// Creates a CPU software-rasterized <see cref="SkiaSurfaceHost"/> using <see cref="SKColorType.Bgra8888"/>
    /// and premultiplied alpha (directly compatible with Win32 DIB sections and X11/Wayland BGRA buffers).
    /// </summary>
    public static SkiaSurfaceHost CreateSoftware(int width, int height)
    {
        int safeWidth = Math.Max(1, width);
        int safeHeight = Math.Max(1, height);

        SKSurface surface = CreateSoftwareSurface(safeWidth, safeHeight);
        return new SkiaSurfaceHost(
            surface,
            retainedLayer: null,
            grContext: null,
            renderTarget: null,
            safeWidth,
            safeHeight,
            framebufferId: 0,
            samples: 0,
            stencilBits: 0,
            isGpuAccelerated: false,
            enableRetainedLayer: false,
            requiresPerPixelAlpha: false);
    }

    /// <summary>
    /// Creates a zero-copy CPU software <see cref="SkiaSurfaceHost"/> wrapping caller-owned unmanaged
    /// <see cref="SKColorType.Bgra8888"/> premultiplied pixel memory (such as a Win32 <c>CreateDIBSection</c>
    /// buffer or an X11 <c>XImage</c> backing buffer) so Skia rasterizes directly into the presentation
    /// surface without per-frame <see cref="ReadPixelsTo"/> copies.
    /// </summary>
    public static SkiaSurfaceHost? TryCreateSoftwareDirect(IntPtr pixels, int width, int height, int rowBytes)
    {
        if (pixels == IntPtr.Zero)
            return null;

        int safeWidth = Math.Max(1, width);
        int safeHeight = Math.Max(1, height);
        long minRowBytes = (long)safeWidth * 4L;
        if (rowBytes < minRowBytes)
            return null;

        SKSurface? surface = TryCreateDirectSoftwareSurface(pixels, safeWidth, safeHeight, rowBytes);
        if (surface is null)
            return null;

        return new SkiaSurfaceHost(
            surface,
            retainedLayer: null,
            grContext: null,
            renderTarget: null,
            safeWidth,
            safeHeight,
            framebufferId: 0,
            samples: 0,
            stencilBits: 0,
            isGpuAccelerated: false,
            enableRetainedLayer: false,
            requiresPerPixelAlpha: false);
    }

    /// <summary>
    /// Rebinds a software <see cref="SkiaSurfaceHost"/> to a resized caller-owned unmanaged BGRA8888
    /// pixel buffer without recreating the pooled <see cref="SkiaMacCanvas"/>.
    /// </summary>
    public bool RebindSoftwareDirect(IntPtr pixels, int width, int height, int rowBytes)
    {
        ThrowIfDisposed();
        if (IsGpuAccelerated || pixels == IntPtr.Zero)
            return false;

        int safeWidth = Math.Max(1, width);
        int safeHeight = Math.Max(1, height);
        long minRowBytes = (long)safeWidth * 4L;
        if (rowBytes < minRowBytes)
            return false;

        SKSurface? newSurface = TryCreateDirectSoftwareSurface(pixels, safeWidth, safeHeight, rowBytes);
        if (newSurface is null)
            return false;

        SKSurface? oldSurface = _surface;
        _surface = newSurface;
        PixelWidth = safeWidth;
        PixelHeight = safeHeight;

        if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed)
        {
            _borrowedCanvas.RebindSurface(newSurface.Canvas, _grContext);
        }

        oldSurface?.Dispose();

        return true;
    }

    private static SKSurface? TryCreateDirectSoftwareSurface(IntPtr pixels, int width, int height, int rowBytes)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surfaceProps = new SKSurfaceProperties(SKPixelGeometry.RgbHorizontal);
        return SKSurface.Create(info, pixels, rowBytes, surfaceProps) ?? SKSurface.Create(info, pixels, rowBytes);
    }

    /// <summary>
    /// Creates a new <see cref="SkiaMacCanvas"/> targeting <see cref="DrawSurface"/> and configured with
    /// <see cref="PerformanceMode"/>. The caller owns and must dispose the returned canvas.
    /// </summary>
    public SkiaMacCanvas CreateCanvas()
    {
        ThrowIfDisposed();
        return new SkiaMacCanvas(DrawSurface.Canvas, null, null, null, _grContext)
        {
            PerformanceMode = _performanceMode
        };
    }

    /// <summary>
    /// Creates a new <see cref="SkiaMacCanvas"/> targeting <see cref="DrawSurface"/> with a specific typeface cache
    /// and configured with <see cref="PerformanceMode"/>. The caller owns and must dispose the returned canvas.
    /// </summary>
    public SkiaMacCanvas CreateCanvas(SkiaTypefaceCache? typefaceCache)
    {
        ThrowIfDisposed();
        return new SkiaMacCanvas(DrawSurface.Canvas, typefaceCache, null, null, _grContext)
        {
            PerformanceMode = _performanceMode
        };
    }

    /// <summary>
    /// Returns a persistent, pooled <see cref="SkiaMacCanvas"/> bound to <see cref="DrawSurface"/> with
    /// zero per-frame native <see cref="SKPaint"/>, <see cref="SKPath"/>, or <see cref="SKRoundRect"/> allocations,
    /// after resetting its frame state and applying <see cref="PerformanceMode"/>.
    /// Callers MUST NOT dispose the returned canvas; its lifetime is owned by this <see cref="SkiaSurfaceHost"/>.
    /// </summary>
    public SkiaMacCanvas BorrowCanvas(SkiaTypefaceCache? typefaceCache = null)
    {
        ThrowIfDisposed();
        SKSurface drawSurface = DrawSurface;
        SkiaTypefaceCache resolvedCache = typefaceCache ?? SkiaTypefaceCache.Shared;

        if (_borrowedCanvas is null ||
            _borrowedCanvas.IsDisposed ||
            !ReferenceEquals(_borrowedTypefaceCache, resolvedCache))
        {
            if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed)
            {
                _borrowedCanvas.Dispose();
            }

            _borrowedCanvas = null;
            _borrowedTypefaceCache = null;
            _borrowedCanvas = new SkiaMacCanvas(drawSurface.Canvas, resolvedCache, null, null, _grContext);
            _borrowedTypefaceCache = resolvedCache;
        }
        else
        {
            _borrowedCanvas.RebindSurface(drawSurface.Canvas, _grContext);
        }

        _borrowedCanvas.ResetFrameState(_performanceMode);
        return _borrowedCanvas;
    }

    /// <summary>
    /// Updates the active <see cref="MacPerformanceMode"/> for this host, immediately enforcing the
    /// corresponding Skia <see cref="GRContext"/> VRAM cache limit and updating the pooled canvas.
    /// </summary>
    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        ThrowIfDisposed();
        _performanceMode = mode;
        if (!IsGpuContextLost && _grContext is not null && !_grContext.IsAbandoned)
        {
            _grContext.SetResourceCacheLimit(MacPerformancePolicy.GetGpuResourceCacheLimitBytes(mode));
        }

        if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed)
        {
            _borrowedCanvas.PerformanceMode = mode;
        }
    }

    /// <summary>
    /// Updates whether this surface host requires per-pixel alpha transparency (e.g., Mica, Acrylic,
    /// Tabbed backdrops, or transparent ARGB windows). On active GPU hosts, recreates the persistent
    /// retained backing layer (and swap-chain surface wrapper) with the matching <see cref="SKPixelGeometry"/>
    /// and invalidates the retained frame so the next render performs a clean full-frame repaint.
    /// </summary>
    public void SetRequiresPerPixelAlpha(bool requiresPerPixelAlpha)
    {
        ThrowIfDisposed();

        if (_requiresPerPixelAlpha == requiresPerPixelAlpha)
        {
            return;
        }

        _requiresPerPixelAlpha = requiresPerPixelAlpha;

        if (!IsGpuAccelerated || IsGpuContextLost || _grContext is null || _grContext.IsAbandoned)
        {
            return;
        }

        _retainedLayer?.Flush();
        _surface?.Flush();
        _grContext.Flush();
        if (_grContext.IsAbandoned)
        {
            IsGpuContextLost = true;
            return;
        }

        try
        {
            if (TryCreateGlSurface(
                    _grContext,
                    _framebufferId,
                    PixelWidth,
                    PixelHeight,
                    _samples,
                    _stencilBits,
                    _requiresPerPixelAlpha,
                    out GRBackendRenderTarget? newRenderTarget,
                    out SKSurface? newSurface))
            {
                SKSurface? oldSurface = _surface;
                GRBackendRenderTarget? oldRenderTarget = _renderTarget;
                _surface = newSurface;
                _renderTarget = newRenderTarget;
                SafeDispose(oldSurface);
                SafeDispose(oldRenderTarget);
            }

            if (_retainedLayer is not null)
            {
                SKSurface? newRetainedLayer = TryCreateRetainedGpuLayer(
                    _grContext,
                    PixelWidth,
                    PixelHeight,
                    _requiresPerPixelAlpha);

                if (newRetainedLayer is not null)
                {
                    SKSurface oldRetainedLayer = _retainedLayer;
                    _retainedLayer = newRetainedLayer;
                    SafeDispose(oldRetainedLayer);
                }
                else
                {
                    // Retry once after releasing the previous retained texture when VRAM is tight.
                    SKSurface oldRetainedLayer = _retainedLayer;
                    _retainedLayer = null;
                    SafeDispose(oldRetainedLayer);
                    _retainedLayer = TryCreateRetainedGpuLayer(
                        _grContext,
                        PixelWidth,
                        PixelHeight,
                        _requiresPerPixelAlpha);
                }

                _retainedLayerNeedsFullFrame = _retainedLayer is not null;
            }
        }
        finally
        {
            if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed)
            {
                if (_surface is not null && !IsGpuContextLost && !_grContext.IsAbandoned)
                {
                    _borrowedCanvas.RebindSurface((_retainedLayer ?? _surface).Canvas, _grContext);
                }
                else
                {
                    DisposeBorrowedCanvas();
                }
            }
        }
    }

    /// <summary>
    /// Marks the underlying GPU context as lost/abandoned and notifies Skia's <see cref="GRContext"/>
    /// to abandon GPU resources without issuing OpenGL deletion commands during subsequent <see cref="Dispose"/>.
    /// Call this whenever the native EGL/WGL/GLX context can no longer be made current (such as after window
    /// destruction or GPU device loss) to prevent cross-window OpenGL state corruption.
    /// </summary>
    public void AbandonGpuContext()
    {
        IsGpuContextLost = true;

        if (_disposed || _grContext is null)
        {
            return;
        }

        if (!_grContext.IsAbandoned)
        {
            _grContext.AbandonContext(releaseResources: false);
        }
    }

    /// <summary>
    /// Invalidates Skia's cached OpenGL viewport state on the active <see cref="GRContext"/> after external
    /// raw OpenGL calls such as <c>glViewport</c>. Safe no-op on CPU software, disposed, or lost-context hosts.
    /// </summary>
    public void ResetGlState()
    {
        if (_disposed || IsGpuContextLost || _grContext is null || _grContext.IsAbandoned)
        {
            return;
        }

        _grContext.ResetContext(GRGlBackendState.View);
    }

    /// <summary>
    /// Drains expired deferred-retirement Skia cache entries and releases unlocked GPU scratch and
    /// texture cache resources when the window is idle or minimized.
    /// Safe on both CPU software and GPU hosts (no-op on disposed hosts).
    /// </summary>
    public void PurgeIdleResources()
    {
        if (_disposed)
        {
            return;
        }

        SkiaResourceCaches.TrimExpiredRetirements();

        if (IsGpuContextLost || _grContext is null || _grContext.IsAbandoned)
        {
            return;
        }

        _grContext.PurgeUnlockedResources(scratchResourcesOnly: false);
        _grContext.Flush();
    }

    /// <summary>
    /// Resizes the backing surface (and persistent GPU offscreen layer when enabled) to the specified
    /// physical pixel dimensions and optional OpenGL framebuffer id, automatically rebinding any pooled canvas.
    /// Attempts atomic replacement before disposing previous surfaces and guarantees <see cref="Surface"/>
    /// never remains bound to an already-disposed native object if GPU resize fails.
    /// </summary>
    public void Resize(int width, int height, int framebufferId = 0)
    {
        ThrowIfDisposed();

        int safeWidth = Math.Max(1, width);
        int safeHeight = Math.Max(1, height);

        if (IsGpuAccelerated)
        {
            if (IsGpuContextLost || _grContext is null || _grContext.IsAbandoned)
            {
                IsGpuContextLost = true;
                return;
            }

            if (safeWidth == PixelWidth &&
                safeHeight == PixelHeight &&
                framebufferId == _framebufferId &&
                _surface is not null)
            {
                return;
            }

            _retainedLayer?.Flush();
            _surface?.Flush();
            _grContext.Flush();
            if (_grContext.IsAbandoned)
            {
                IsGpuContextLost = true;
                DisposeBorrowedCanvas();
                return;
            }

            // Attempt atomic replacement first so a transient failure leaves the previous surface intact.
            if (TryCreateGlSurface(
                    _grContext,
                    framebufferId,
                    safeWidth,
                    safeHeight,
                    _samples,
                    _stencilBits,
                    _requiresPerPixelAlpha,
                    out GRBackendRenderTarget? newRenderTarget,
                    out SKSurface? newSurface))
            {
                SKSurface? oldRetainedLayer = _retainedLayer;
                SKSurface? oldSurface = _surface;
                GRBackendRenderTarget? oldRenderTarget = _renderTarget;

                _retainedLayer = null;
                _surface = newSurface;
                _renderTarget = newRenderTarget;

                if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed && newSurface is not null)
                {
                    _borrowedCanvas.RebindSurface(newSurface.Canvas, _grContext);
                }

                SafeDispose(oldRetainedLayer);
                SafeDispose(oldSurface);
                SafeDispose(oldRenderTarget);

                if (_enableRetainedLayer && !_grContext.IsAbandoned)
                {
                    _retainedLayer = TryCreateRetainedGpuLayer(
                        _grContext,
                        safeWidth,
                        safeHeight,
                        _requiresPerPixelAlpha);
                }

                _retainedLayerNeedsFullFrame = _retainedLayer is not null;
                _framebufferId = framebufferId;
                PixelWidth = safeWidth;
                PixelHeight = safeHeight;
            }
            else
            {
                // Fallback for drivers requiring old framebuffer wrappers / retained textures to be
                // released before re-wrapping the same FBO: clear every field BEFORE disposal so no
                // dangling disposed SKSurface reference can ever exist if retry fails.
                SKSurface? oldRetainedLayer = _retainedLayer;
                _retainedLayer = null;
                SKSurface? oldSurface = _surface;
                _surface = null;
                GRBackendRenderTarget? oldRenderTarget = _renderTarget;
                _renderTarget = null;

                SafeDispose(oldRetainedLayer);
                SafeDispose(oldSurface);
                SafeDispose(oldRenderTarget);

                if (!TryCreateGlSurface(
                        _grContext,
                        framebufferId,
                        safeWidth,
                        safeHeight,
                        _samples,
                        _stencilBits,
                        _requiresPerPixelAlpha,
                        out newRenderTarget,
                        out newSurface))
                {
                    DisposeBorrowedCanvas();
                    SafeDispose(_blitPaint);
                    _blitPaint = null;
                    IsGpuContextLost = true;
                    if (!_grContext.IsAbandoned)
                    {
                        _grContext.AbandonContext(releaseResources: false);
                    }

                    throw new InvalidOperationException(
                        $"Failed to resize GPU SKSurface to {safeWidth}x{safeHeight} (FBO {framebufferId}).");
                }

                _renderTarget = newRenderTarget;
                _surface = newSurface;
                if (_enableRetainedLayer && !_grContext.IsAbandoned)
                {
                    _retainedLayer = TryCreateRetainedGpuLayer(
                        _grContext,
                        safeWidth,
                        safeHeight,
                        _requiresPerPixelAlpha);
                }

                _retainedLayerNeedsFullFrame = _retainedLayer is not null;
                _framebufferId = framebufferId;
                PixelWidth = safeWidth;
                PixelHeight = safeHeight;
            }
        }
        else
        {
            if (safeWidth == PixelWidth && safeHeight == PixelHeight && _surface is not null)
            {
                return;
            }

            SKSurface newSurface = CreateSoftwareSurface(safeWidth, safeHeight);
            SKSurface? oldSurface = _surface;
            _surface = newSurface;
            PixelWidth = safeWidth;
            PixelHeight = safeHeight;

            if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed)
            {
                _borrowedCanvas.RebindSurface(newSurface.Canvas, _grContext);
            }

            oldSurface?.Dispose();
            return;
        }

        if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed && _surface is not null)
        {
            _borrowedCanvas.RebindSurface((_retainedLayer ?? _surface).Canvas, _grContext);
        }
    }

    /// <summary>
    /// Blits the persistent GPU offscreen backing layer onto the swap-chain <see cref="Surface"/> in a
    /// single full-frame <see cref="SKBlendMode.Src"/> quad copy (preserving exact RGBA transparency for
    /// Mica/Acrylic windows). No-op when no retained GPU layer is active or when disposed/context-lost.
    /// </summary>
    public void PresentToSwapChain()
    {
        if (_disposed || IsGpuContextLost || _surface is null || _retainedLayer is null)
        {
            return;
        }

        if (IsGpuAccelerated && _grContext is not null && _grContext.IsAbandoned)
        {
            IsGpuContextLost = true;
            return;
        }

        _retainedLayer.Flush();

        SKPaint blitPaint = _blitPaint ??= new SKPaint
        {
            BlendMode = SKBlendMode.Src,
            IsAntialias = false
        };

        SKCanvas swapCanvas = _surface.Canvas;
        swapCanvas.Save();
        try
        {
            swapCanvas.ResetMatrix();
            swapCanvas.DrawSurface(_retainedLayer, 0f, 0f, blitPaint);
        }
        finally
        {
            swapCanvas.Restore();
        }

        _retainedLayerNeedsFullFrame = false;
    }

    /// <summary>
    /// Blits the persistent GPU offscreen layer (when active) to the swap-chain surface, flushes all
    /// pending drawing operations to the backing surface and GPU context (if present), and periodically
    /// drains expired deferred-retirement Skia resource cache entries at frame boundaries.
    /// Safe no-op when disposed or when <see cref="IsGpuContextLost"/> is <see langword="true"/>.
    /// </summary>
    public void Flush()
    {
        if (_disposed || IsGpuContextLost || _surface is null)
        {
            return;
        }

        if (IsGpuAccelerated && _grContext is not null && _grContext.IsAbandoned)
        {
            IsGpuContextLost = true;
            return;
        }

        if (_retainedLayer is not null)
        {
            PresentToSwapChain();
        }

        _retainedLayerNeedsFullFrame = false;
        _surface.Flush();
        _grContext?.Flush();

        MaybeTrimExpiredResourceRetirements();
    }

    /// <summary>
    /// Reads the rendered surface pixels into a newly allocated tightly-packed BGRA8888 byte buffer.
    /// </summary>
    public unsafe byte[] CopyPixelsBgra()
    {
        ThrowIfDisposed();

        if (_grContext?.IsAbandoned == true)
        {
            IsGpuContextLost = true;
        }

        if (IsGpuContextLost || _surface is null)
        {
            throw new InvalidOperationException(
                "The Skia surface is unavailable because the GPU context was lost or failed to resize.");
        }

        int rowBytes = checked(PixelWidth * 4);
        var buffer = new byte[checked(rowBytes * PixelHeight)];

        bool readSucceeded;
        fixed (byte* ptr = buffer)
        {
            readSucceeded = ReadPixelsTo((IntPtr)ptr, rowBytes);
        }

        if (!readSucceeded)
        {
            throw new InvalidOperationException(
                "Failed to read BGRA8888 pixels from the Skia surface.");
        }

        return buffer;
    }

    /// <summary>
    /// Reads the rendered surface pixels from <see cref="DrawSurface"/> as premultiplied
    /// <see cref="SKColorType.Bgra8888"/> directly into caller-provided unmanaged memory.
    /// </summary>
    public bool ReadPixelsTo(IntPtr destPtr, int destRowBytes)
    {
        ThrowIfDisposed();

        if (_grContext?.IsAbandoned == true)
        {
            IsGpuContextLost = true;
            return false;
        }

        if (IsGpuContextLost || _surface is null || destPtr == IntPtr.Zero || destRowBytes < (long)PixelWidth * 4L)
        {
            return false;
        }

        var dstInfo = new SKImageInfo(PixelWidth, PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        return (_retainedLayer ?? _surface).ReadPixels(dstInfo, destPtr, destRowBytes, 0, 0);
    }

    /// <summary>
    /// Disposes the pooled canvas, blit paint, persistent GPU layer, underlying Skia surface,
    /// backend render target, and GPU context in native-safe order.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        DisposeBorrowedCanvas();

        SKPaint? blitPaint = _blitPaint;
        _blitPaint = null;
        SafeDispose(blitPaint);

        // If GPU context was lost/abandoned, ensure GRContext is abandoned BEFORE disposing
        // GPU surfaces/render targets so Skia will not emit GL delete commands on a dead context.
        if (IsGpuAccelerated && IsGpuContextLost && _grContext is not null && !_grContext.IsAbandoned)
        {
            try
            {
                _grContext.AbandonContext(releaseResources: false);
            }
            catch
            {
                // Ignore abandonment faults during device-loss or fallback teardown.
            }
        }

        SKSurface? retainedLayer = _retainedLayer;
        _retainedLayer = null;
        SafeDispose(retainedLayer);

        SKSurface? surface = _surface;
        _surface = null;
        SafeDispose(surface);

        GRBackendRenderTarget? renderTarget = _renderTarget;
        _renderTarget = null;
        SafeDispose(renderTarget);

        GRContext? grContext = _grContext;
        _grContext = null;
        SafeDispose(grContext);
    }

    private void DisposeBorrowedCanvas()
    {
        SkiaMacCanvas? canvas = _borrowedCanvas;
        _borrowedCanvas = null;
        _borrowedTypefaceCache = null;

        if (canvas is not null && !canvas.IsDisposed)
        {
            SafeDispose(canvas);
        }
    }

    private static void MaybeTrimExpiredResourceRetirements()
    {
        if ((unchecked((uint)Interlocked.Increment(ref _globalFlushCount)) % RetirementTrimFrameInterval) == 0)
        {
            SkiaResourceCaches.TrimExpiredRetirements();
        }
    }

    private static void SafeDispose(IDisposable? resource)
    {
        if (resource is null)
        {
            return;
        }

        try
        {
            resource.Dispose();
        }
        catch
        {
            // Prevent secondary native disposal faults during GPU context loss or fallback teardown from leaking subsequent handles.
        }
    }

    private static bool TryCreateGlSurface(
        GRContext grContext,
        int framebufferId,
        int width,
        int height,
        int samples,
        int stencilBits,
        bool requiresPerPixelAlpha,
        out GRBackendRenderTarget? renderTarget,
        out SKSurface? surface)
    {
        renderTarget = null;
        surface = null;

        var fbInfo = new GRGlFramebufferInfo(
            unchecked((uint)framebufferId),
            SKColorType.Rgba8888.ToGlSizedFormat());

        GRBackendRenderTarget? createdTarget = null;
        SKSurface? createdSurface = null;
        try
        {
            createdTarget = new GRBackendRenderTarget(width, height, samples, stencilBits, fbInfo);
            SKPixelGeometry pixelGeometry = requiresPerPixelAlpha
                ? SKPixelGeometry.Unknown
                : SKPixelGeometry.RgbHorizontal;
            using var surfaceProps = new SKSurfaceProperties(pixelGeometry);

            createdSurface = SKSurface.Create(
                (GRRecordingContext)grContext,
                createdTarget,
                GRSurfaceOrigin.BottomLeft,
                SKColorType.Rgba8888,
                surfaceProps);

            if (createdSurface is null)
            {
                createdSurface = SKSurface.Create(
                    (GRRecordingContext)grContext,
                    createdTarget,
                    GRSurfaceOrigin.BottomLeft,
                    SKColorType.Rgba8888);
            }

            if (createdSurface is null)
            {
                createdTarget.Dispose();
                return false;
            }

            renderTarget = createdTarget;
            surface = createdSurface;
            return true;
        }
        catch
        {
            SafeDispose(createdSurface);
            SafeDispose(createdTarget);
            renderTarget = null;
            surface = null;
            return false;
        }
    }

    private static SKSurface? TryCreateRetainedGpuLayer(
        GRContext grContext,
        int width,
        int height,
        bool requiresPerPixelAlpha)
    {
        var layerInfo = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        // Use RgbHorizontal on opaque GPU windows so ClearType LCD subpixel antialiasing remains crisp
        // across ANGLE, WGL, EGL, and GLX; use Unknown only when per-pixel alpha transparency
        // (Mica/Acrylic/Tabbed/ARGB) is required so transparent edges never suffer subpixel color fringing.
        SKPixelGeometry pixelGeometry = requiresPerPixelAlpha
            ? SKPixelGeometry.Unknown
            : SKPixelGeometry.RgbHorizontal;

        SKSurface? layer = null;
        try
        {
            using var surfaceProps = new SKSurfaceProperties(pixelGeometry);

            layer = SKSurface.Create(
                (GRRecordingContext)grContext,
                budgeted: true,
                info: layerInfo,
                sampleCount: 0,
                origin: GRSurfaceOrigin.TopLeft,
                props: surfaceProps,
                shouldCreateWithMips: false);

            if (layer is null)
            {
                layer = SKSurface.Create(
                    (GRRecordingContext)grContext,
                    budgeted: true,
                    info: layerInfo,
                    sampleCount: 0,
                    origin: GRSurfaceOrigin.TopLeft);
            }

            if (layer is not null)
            {
                layer.Canvas.Clear(SKColors.Transparent);
            }

            return layer;
        }
        catch
        {
            SafeDispose(layer);
            return null;
        }
    }

    private static SKSurface CreateSoftwareSurface(int width, int height)
    {
        var imageInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surfaceProps = new SKSurfaceProperties(SKPixelGeometry.RgbHorizontal);

        SKSurface? surface = SKSurface.Create(imageInfo, surfaceProps) ?? SKSurface.Create(imageInfo);
        if (surface is null)
        {
            throw new InvalidOperationException($"Failed to allocate software SKSurface ({width}x{height}).");
        }

        return surface;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(SkiaSurfaceHost));
        }
    }
}
