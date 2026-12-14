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
    private readonly int _samples;
    private readonly int _stencilBits;
    private readonly bool _enableRetainedLayer;
    private GRContext? _grContext;
    private GRBackendRenderTarget? _renderTarget;
    private SKSurface _surface;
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
        bool enableRetainedLayer)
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
    }

    /// <summary>
    /// Gets a value indicating whether this surface host is backed by GPU hardware acceleration.
    /// </summary>
    public bool IsGpuAccelerated { get; }

    /// <summary>
    /// Gets a value indicating whether an Avalonia-style persistent GPU offscreen backing layer
    /// is actively allocated for flicker-free dirty-rect partial repainting.
    /// </summary>
    public bool IsRetainedGpuLayerActive => !_disposed && IsGpuAccelerated && _retainedLayer is not null;

    /// <summary>
    /// Gets a value indicating whether this host preserves back-buffer pixels across frames
    /// (always <see langword="true"/> for CPU software surfaces, and <see langword="true"/> on GPU
    /// whenever the persistent GPU offscreen backing layer is active).
    /// </summary>
    public bool SupportsPreservedBackBuffer => !_disposed && (!IsGpuAccelerated || _retainedLayer is not null);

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
            return _retainedLayer ?? _surface;
        }
    }

    /// <summary>
    /// Gets the active <see cref="MacPerformanceMode"/> applied to this surface host, its GPU cache budget,
    /// and canvases created or borrowed from it.
    /// </summary>
    public MacPerformanceMode PerformanceMode => _performanceMode;

    /// <summary>
    /// Gets the GPU <see cref="GRContext"/> when <see cref="IsGpuAccelerated"/> is <c>true</c>; otherwise <c>null</c>.
    /// </summary>
    public GRContext? GrContext => _disposed ? null : _grContext;

    /// <summary>
    /// Gets the current Skia GPU resource cache occupancy in bytes (<c>0</c> for CPU software or disposed hosts).
    /// </summary>
    public long GpuResourceCacheBytes
    {
        get
        {
            if (_disposed || _grContext is null)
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
    /// Returns <c>null</c> if GPU surface initialization fails so the caller can fall back to <see cref="CreateSoftware"/>.
    /// </summary>
    public static SkiaSurfaceHost? TryCreateGl(
        GRGlInterface glInterface,
        int framebufferId,
        int width,
        int height,
        int samples = 0,
        int stencilBits = 8,
        bool enableRetainedLayer = true)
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
                    out renderTarget,
                    out surface))
            {
                grContext.Dispose();
                return null;
            }

            if (enableRetainedLayer)
            {
                retainedLayer = TryCreateRetainedGpuLayer(grContext, safeWidth, safeHeight);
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
                enableRetainedLayer: enableRetainedLayer);
        }
        catch
        {
            retainedLayer?.Dispose();
            surface?.Dispose();
            renderTarget?.Dispose();
            grContext?.Dispose();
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
            enableRetainedLayer: false);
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
        int minRowBytes = checked(safeWidth * 4);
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
            enableRetainedLayer: false);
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
        int minRowBytes = checked(safeWidth * 4);
        if (rowBytes < minRowBytes)
            return false;

        SKSurface? newSurface = TryCreateDirectSoftwareSurface(pixels, safeWidth, safeHeight, rowBytes);
        if (newSurface is null)
            return false;

        _surface.Dispose();
        _surface = newSurface;
        PixelWidth = safeWidth;
        PixelHeight = safeHeight;

        if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed)
        {
            _borrowedCanvas.RebindSurface(DrawSurface.Canvas, _grContext);
        }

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
        SkiaTypefaceCache resolvedCache = typefaceCache ?? SkiaTypefaceCache.Shared;

        if (_borrowedCanvas is null ||
            _borrowedCanvas.IsDisposed ||
            !ReferenceEquals(_borrowedTypefaceCache, resolvedCache))
        {
            if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed)
            {
                _borrowedCanvas.Dispose();
            }

            _borrowedCanvas = new SkiaMacCanvas(DrawSurface.Canvas, resolvedCache, null, null, _grContext);
            _borrowedTypefaceCache = resolvedCache;
        }
        else
        {
            _borrowedCanvas.RebindSurface(DrawSurface.Canvas, _grContext);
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
        _grContext?.SetResourceCacheLimit(MacPerformancePolicy.GetGpuResourceCacheLimitBytes(mode));
        if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed)
        {
            _borrowedCanvas.PerformanceMode = mode;
        }
    }

    /// <summary>
    /// Releases unlocked GPU scratch and texture cache resources when the window is idle or minimized.
    /// Safe no-op on CPU software or disposed hosts.
    /// </summary>
    public void PurgeIdleResources()
    {
        if (_disposed || _grContext is null)
        {
            return;
        }

        _grContext.PurgeUnlockedResources(scratchResourcesOnly: false);
        _grContext.Flush();
    }

    /// <summary>
    /// Resizes the backing surface (and persistent GPU offscreen layer when enabled) to the specified
    /// physical pixel dimensions and optional OpenGL framebuffer id, automatically rebinding any pooled canvas.
    /// </summary>
    public void Resize(int width, int height, int framebufferId = 0)
    {
        ThrowIfDisposed();

        int safeWidth = Math.Max(1, width);
        int safeHeight = Math.Max(1, height);

        if (safeWidth == PixelWidth &&
            safeHeight == PixelHeight &&
            (!IsGpuAccelerated || framebufferId == _framebufferId))
        {
            return;
        }

        if (IsGpuAccelerated)
        {
            _grContext!.Flush();
            _retainedLayer?.Dispose();
            _retainedLayer = null;
            _surface.Dispose();
            _renderTarget?.Dispose();
            _renderTarget = null;

            if (!TryCreateGlSurface(
                    _grContext,
                    framebufferId,
                    safeWidth,
                    safeHeight,
                    _samples,
                    _stencilBits,
                    out GRBackendRenderTarget? newRenderTarget,
                    out SKSurface? newSurface))
            {
                throw new InvalidOperationException(
                    $"Failed to resize GPU SKSurface to {safeWidth}x{safeHeight} (FBO {framebufferId}).");
            }

            _renderTarget = newRenderTarget;
            _surface = newSurface!;
            if (_enableRetainedLayer)
            {
                _retainedLayer = TryCreateRetainedGpuLayer(_grContext, safeWidth, safeHeight);
            }

            _framebufferId = framebufferId;
            PixelWidth = safeWidth;
            PixelHeight = safeHeight;
        }
        else
        {
            SKSurface newSurface = CreateSoftwareSurface(safeWidth, safeHeight);
            _surface.Dispose();
            _surface = newSurface;
            PixelWidth = safeWidth;
            PixelHeight = safeHeight;
        }

        if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed)
        {
            _borrowedCanvas.RebindSurface(DrawSurface.Canvas, _grContext);
        }
    }

    /// <summary>
    /// Blits the persistent GPU offscreen backing layer onto the swap-chain <see cref="Surface"/> in a
    /// single full-frame <see cref="SKBlendMode.Src"/> quad copy (preserving exact RGBA transparency for
    /// Mica/Acrylic windows). No-op when no retained GPU layer is active.
    /// </summary>
    public void PresentToSwapChain()
    {
        ThrowIfDisposed();
        if (_retainedLayer is null)
        {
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
        swapCanvas.ResetMatrix();
        swapCanvas.DrawSurface(_retainedLayer, 0f, 0f, blitPaint);
        swapCanvas.Restore();
    }

    /// <summary>
    /// Blits the persistent GPU offscreen layer (when active) to the swap-chain surface and flushes all
    /// pending drawing operations to the backing surface and GPU context (if present).
    /// </summary>
    public void Flush()
    {
        ThrowIfDisposed();
        if (_retainedLayer is not null)
        {
            PresentToSwapChain();
        }

        _surface.Flush();
        _grContext?.Flush();
    }

    /// <summary>
    /// Reads the rendered surface pixels into a newly allocated tightly-packed BGRA8888 byte buffer.
    /// </summary>
    public unsafe byte[] CopyPixelsBgra()
    {
        ThrowIfDisposed();

        int rowBytes = checked(PixelWidth * 4);
        var buffer = new byte[checked(rowBytes * PixelHeight)];

        fixed (byte* ptr = buffer)
        {
            ReadPixelsTo((IntPtr)ptr, rowBytes);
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

        if (destPtr == IntPtr.Zero || destRowBytes < PixelWidth * 4)
        {
            return false;
        }

        var dstInfo = new SKImageInfo(PixelWidth, PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        return DrawSurface.ReadPixels(dstInfo, destPtr, destRowBytes, 0, 0);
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

        if (_borrowedCanvas is not null && !_borrowedCanvas.IsDisposed)
        {
            _borrowedCanvas.Dispose();
        }

        _borrowedCanvas = null;
        _borrowedTypefaceCache = null;

        _blitPaint?.Dispose();
        _blitPaint = null;

        _retainedLayer?.Dispose();
        _retainedLayer = null;

        _surface.Dispose();
        _renderTarget?.Dispose();
        _renderTarget = null;
        _grContext?.Dispose();
        _grContext = null;
    }

    private static bool TryCreateGlSurface(
        GRContext grContext,
        int framebufferId,
        int width,
        int height,
        int samples,
        int stencilBits,
        out GRBackendRenderTarget? renderTarget,
        out SKSurface? surface)
    {
        renderTarget = null;
        surface = null;

        var fbInfo = new GRGlFramebufferInfo(
            unchecked((uint)framebufferId),
            SKColorType.Rgba8888.ToGlSizedFormat());

        renderTarget = new GRBackendRenderTarget(width, height, samples, stencilBits, fbInfo);
        using var surfaceProps = new SKSurfaceProperties(SKPixelGeometry.RgbHorizontal);

        surface = SKSurface.Create(
            (GRRecordingContext)grContext,
            renderTarget,
            GRSurfaceOrigin.BottomLeft,
            SKColorType.Rgba8888,
            surfaceProps);

        if (surface is null)
        {
            surface = SKSurface.Create(
                (GRRecordingContext)grContext,
                renderTarget,
                GRSurfaceOrigin.BottomLeft,
                SKColorType.Rgba8888);
        }

        if (surface is null)
        {
            renderTarget.Dispose();
            renderTarget = null;
            return false;
        }

        return true;
    }

    private static SKSurface? TryCreateRetainedGpuLayer(GRContext grContext, int width, int height)
    {
        var layerInfo = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        // Use SKPixelGeometry.Unknown on the RGBA retained layer so Mica/Acrylic transparent windows
        // never trigger LCD subpixel color fringing on premultiplied transparent regions.
        using var surfaceProps = new SKSurfaceProperties(SKPixelGeometry.Unknown);

        SKSurface? layer = SKSurface.Create(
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
