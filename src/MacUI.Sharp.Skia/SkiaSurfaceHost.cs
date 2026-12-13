using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Manages a SkiaSharp <see cref="SKSurface"/> backed either by a GPU OpenGL/ANGLE render target
/// or a CPU software raster surface (<see cref="SKColorType.Bgra8888"/>, premultiplied alpha).
/// </summary>
public sealed class SkiaSurfaceHost : IDisposable
{
    private readonly int _samples;
    private readonly int _stencilBits;
    private GRContext? _grContext;
    private GRBackendRenderTarget? _renderTarget;
    private SKSurface _surface;
    private int _framebufferId;
    private bool _disposed;

    private SkiaSurfaceHost(
        SKSurface surface,
        GRContext? grContext,
        GRBackendRenderTarget? renderTarget,
        int pixelWidth,
        int pixelHeight,
        int framebufferId,
        int samples,
        int stencilBits,
        bool isGpuAccelerated)
    {
        _surface = surface;
        _grContext = grContext;
        _renderTarget = renderTarget;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        _framebufferId = framebufferId;
        _samples = samples;
        _stencilBits = stencilBits;
        IsGpuAccelerated = isGpuAccelerated;
    }

    /// <summary>
    /// Gets a value indicating whether this surface host is backed by GPU hardware acceleration.
    /// </summary>
    public bool IsGpuAccelerated { get; }

    /// <summary>
    /// Gets the current surface width in physical pixels.
    /// </summary>
    public int PixelWidth { get; private set; }

    /// <summary>
    /// Gets the current surface height in physical pixels.
    /// </summary>
    public int PixelHeight { get; private set; }

    /// <summary>
    /// Gets the active SkiaSharp drawing surface.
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
    /// Gets the GPU <see cref="GRContext"/> when <see cref="IsGpuAccelerated"/> is <c>true</c>; otherwise <c>null</c>.
    /// </summary>
    public GRContext? GrContext => _disposed ? null : _grContext;

    /// <summary>
    /// Attempts to create a GPU-accelerated <see cref="SkiaSurfaceHost"/> bound to an OpenGL/ANGLE framebuffer.
    /// Returns <c>null</c> if GPU surface initialization fails so the caller can fall back to <see cref="CreateSoftware"/>.
    /// </summary>
    public static SkiaSurfaceHost? TryCreateGl(
        GRGlInterface glInterface,
        int framebufferId,
        int width,
        int height,
        int samples = 0,
        int stencilBits = 8)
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

        try
        {
            grContext = GRContext.CreateGl(glInterface);
            if (grContext is null)
            {
                return null;
            }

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

            return new SkiaSurfaceHost(
                surface!,
                grContext,
                renderTarget,
                safeWidth,
                safeHeight,
                framebufferId,
                safeSamples,
                safeStencil,
                isGpuAccelerated: true);
        }
        catch
        {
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
            grContext: null,
            renderTarget: null,
            safeWidth,
            safeHeight,
            framebufferId: 0,
            samples: 0,
            stencilBits: 0,
            isGpuAccelerated: false);
    }

    /// <summary>
    /// Creates a new <see cref="SkiaMacCanvas"/> targeting this host's current surface.
    /// </summary>
    public SkiaMacCanvas CreateCanvas()
    {
        ThrowIfDisposed();
        return new SkiaMacCanvas(_surface.Canvas, null, null, null, _grContext);
    }

    /// <summary>
    /// Creates a new <see cref="SkiaMacCanvas"/> targeting this host's current surface with a specific typeface cache.
    /// </summary>
    public SkiaMacCanvas CreateCanvas(SkiaTypefaceCache? typefaceCache)
    {
        ThrowIfDisposed();
        return new SkiaMacCanvas(_surface.Canvas, typefaceCache, null, null, _grContext);
    }

    /// <summary>
    /// Resizes the backing surface to the specified physical pixel dimensions (and optional OpenGL framebuffer id).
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
    }

    /// <summary>
    /// Flushes all pending drawing operations to the backing surface and GPU context (if present).
    /// </summary>
    public void Flush()
    {
        ThrowIfDisposed();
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
    /// Reads the rendered surface pixels as premultiplied <see cref="SKColorType.Bgra8888"/> directly into
    /// caller-provided unmanaged memory.
    /// </summary>
    public bool ReadPixelsTo(IntPtr destPtr, int destRowBytes)
    {
        ThrowIfDisposed();

        if (destPtr == IntPtr.Zero || destRowBytes < PixelWidth * 4)
        {
            return false;
        }

        var dstInfo = new SKImageInfo(PixelWidth, PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        return _surface.ReadPixels(dstInfo, destPtr, destRowBytes, 0, 0);
    }

    /// <summary>
    /// Disposes the underlying Skia surface, backend render target, and GPU context in native-safe order.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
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
