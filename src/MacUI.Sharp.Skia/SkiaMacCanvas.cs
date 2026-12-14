using System.Runtime.CompilerServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// SkiaSharp 3.x implementation of <see cref="IMacCanvas"/> and <see cref="IMacVectorCanvas"/> engineered for
/// photorealistic Apple macOS rendering across GPU (OpenGL/ANGLE) and CPU Software surfaces on .NET Framework 4.8 through .NET 11.
/// </summary>
public sealed class SkiaMacCanvas : IMacCanvas, IMacCanvasSnapshotProvider, IMacVectorCanvas, IDisposable
{
    private const float GeometryEpsilon = 0.001f;
    private const float DrawFitTolerance = 0.02f;
    private const float SyntheticObliqueSkewX = -0.22f;
    private const string Ellipsis = "\u2026";
    private const int MaxSnapshotDimension = 4096;
    private const int RunSliceCacheSize = 128;
    private const int MaxCachedSliceSourceLength = 256;
    private static readonly SKSamplingOptions HighQualityImageSampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);
    private static readonly SKSamplingOptions FastAnimationSampling = new(SKFilterMode.Linear, SKMipmapMode.None);
    private static readonly ConditionalWeakTable<MacVectorPath, CachedSkPath> VectorPathCache = new();
    private static readonly ConditionalWeakTable<MacVectorPath, CachedSkPath>.CreateValueCallback CreateCachedSkPathCallback =
        static _ => new CachedSkPath();

    private SKCanvas _canvas;
    private GRContext? _grContext;
    private readonly SkiaTypefaceCache _typefaceCache;
    private readonly SkiaImageCache _imageCache;
    private readonly SquirclePathCache _squircleCache;
    private readonly SkiaTextMeasurer _textMeasurer;
    private readonly SkiaHarfBuzzTextShaper _textShaper;
    private readonly bool _ownsTextShaper;
    private readonly SKPaint _fillPaint;
    private readonly SKPaint _strokePaint;
    private readonly SKPaint _textPaint;
    private readonly SKPaint _imagePaint;
    private readonly SKPaint _grainPaint;
    private readonly SKPaint _layerPaint;
    private readonly SKPaint _shadowPaint;
    private readonly SKPath _scratchPath;
    private readonly SKPath _clipScratchPath;
    private readonly SKRoundRect _scratchRoundRect;
    private readonly SKRoundRect _clipScratchRoundRect;
    private readonly SKPoint[] _scratchRadii = new SKPoint[4];
    private RunSliceCacheEntry[]? _runSliceCache;
    private Stack<TransparentLayerLcdEntry>? _transparentLayerLcdScopes;
    private MacPerformanceMode _performanceMode = MacPerformanceMode.Balanced;
    private bool _disposed;

    static SkiaMacCanvas()
    {
        SkiaTextMeasurer.EnsureRegistered();
        SkiaHarfBuzzTextShaper.EnsureRegistered();
        SkiaAnimatedImageDecoder.EnsureRegistered();
        SkiaResourceCaches.EnsureDpiListenerRegistered();
    }

    /// <summary>
    /// Initializes a new <see cref="SkiaMacCanvas"/> wrapping an existing <see cref="SKCanvas"/>.
    /// The caller retains ownership of both <paramref name="canvas"/> and <paramref name="typefaceCache"/>.
    /// </summary>
    public SkiaMacCanvas(SKCanvas canvas, SkiaTypefaceCache? typefaceCache = null)
        : this(canvas, typefaceCache, null, null)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="SkiaMacCanvas"/> wrapping an existing <see cref="SKCanvas"/>
    /// with optional custom typeface and decoded image caches.
    /// </summary>
    public SkiaMacCanvas(SKCanvas canvas, SkiaTypefaceCache? typefaceCache, SkiaImageCache? imageCache)
        : this(canvas, typefaceCache, imageCache, null)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="SkiaMacCanvas"/> wrapping an existing <see cref="SKCanvas"/>
    /// with optional custom typeface, decoded image, and squircle path caches.
    /// </summary>
    public SkiaMacCanvas(
        SKCanvas canvas,
        SkiaTypefaceCache? typefaceCache,
        SkiaImageCache? imageCache,
        SquirclePathCache? squircleCache)
        : this(canvas, typefaceCache, imageCache, squircleCache, null)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="SkiaMacCanvas"/> wrapping an existing <see cref="SKCanvas"/>
    /// with optional custom caches and GPU <see cref="GRContext"/> for zero-readback transition snapshots.
    /// </summary>
    public SkiaMacCanvas(
        SKCanvas canvas,
        SkiaTypefaceCache? typefaceCache,
        SkiaImageCache? imageCache,
        SquirclePathCache? squircleCache,
        GRContext? grContext)
    {
        if (canvas is null)
        {
            throw new ArgumentNullException(nameof(canvas));
        }

        _canvas = canvas;
        _grContext = grContext;
        SkiaTypefaceCache resolvedTypefaceCache = typefaceCache ?? SkiaTypefaceCache.Shared;
        _typefaceCache = resolvedTypefaceCache;
        _imageCache = imageCache ?? SkiaImageCache.Shared;
        _squircleCache = squircleCache ?? SkiaResourceCaches.SharedSquircleCache;
        bool isSharedTypefaceCache = ReferenceEquals(resolvedTypefaceCache, SkiaTypefaceCache.Shared);
        _textMeasurer = isSharedTypefaceCache
            ? SkiaTextMeasurer.Shared
            : new SkiaTextMeasurer(resolvedTypefaceCache);
        _textShaper = isSharedTypefaceCache
            ? SkiaHarfBuzzTextShaper.Shared
            : new SkiaHarfBuzzTextShaper(resolvedTypefaceCache);
        _ownsTextShaper = !isSharedTypefaceCache;

        _fillPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        _strokePaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke
        };

        _textPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        _imagePaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        _grainPaint = new SKPaint
        {
            IsAntialias = false,
            Style = SKPaintStyle.Fill,
            BlendMode = SKBlendMode.SoftLight
        };

        _layerPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        _shadowPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        _scratchPath = new SKPath();
        _clipScratchPath = new SKPath();
        _scratchRoundRect = new SKRoundRect();
        _clipScratchRoundRect = new SKRoundRect();
    }

    /// <summary>
    /// Gets the underlying <see cref="SKCanvas"/>.
    /// </summary>
    public SKCanvas NativeCanvas => _canvas;

    /// <summary>
    /// Gets or sets the active <see cref="MacPerformanceMode"/> controlling Liquid Glass backdrop blur
    /// resolution, shadow rendering strategy, and optical frosted grain overhead.
    /// </summary>
    public MacPerformanceMode PerformanceMode
    {
        get => _performanceMode;
        set => _performanceMode = value;
    }

    /// <summary>
    /// When <see langword="true"/>, forces real CPU Gaussian <c>SaveLayer(Backdrop)</c> blur even in
    /// <see cref="MacPerformanceMode.Balanced"/> mode on CPU software surfaces (<c>GRContext == null</c>).
    /// Defaults to <see langword="false"/> so CPU software Balanced mode uses ultra-fast optical frosted
    /// vibrancy (15-25x faster on CPU while preserving GPU hardware Liquid Glass blur unchanged).
    /// </summary>
    public bool ForceSoftwareBackdropBlur { get; set; }

    internal bool IsDisposed => _disposed;

    /// <summary>
    /// Rebinds this pooled canvas instance to a resized or recreated <see cref="SKCanvas"/> and optional
    /// GPU <see cref="GRContext"/> without reallocating persistent paints or scratch geometry buffers.
    /// </summary>
    internal void RebindSurface(SKCanvas canvas, GRContext? grContext)
    {
        ThrowIfDisposed();
        if (canvas is null)
        {
            throw new ArgumentNullException(nameof(canvas));
        }

        ReleaseAllTransparentLayerScopes();
        _canvas = canvas;
        _grContext = grContext;
    }

    /// <summary>
    /// Resets transient paint shaders, filters, blend modes, and scratch geometry buffers so a pooled
    /// <see cref="SkiaMacCanvas"/> starts each frame in a clean deterministic state with zero native allocations.
    /// </summary>
    public void ResetFrameState(MacPerformanceMode? performanceMode = null)
    {
        ThrowIfDisposed();
        ReleaseAllTransparentLayerScopes();
        if (performanceMode.HasValue)
        {
            _performanceMode = performanceMode.Value;
        }

        ResetPaint(_fillPaint, SKPaintStyle.Fill, isAntialias: true, SKBlendMode.SrcOver);
        ResetPaint(_strokePaint, SKPaintStyle.Stroke, isAntialias: true, SKBlendMode.SrcOver);
        ResetPaint(_textPaint, SKPaintStyle.Fill, isAntialias: true, SKBlendMode.SrcOver);
        ResetPaint(_imagePaint, SKPaintStyle.Fill, isAntialias: true, SKBlendMode.SrcOver);
        ResetPaint(_grainPaint, SKPaintStyle.Fill, isAntialias: false, SKBlendMode.SoftLight);
        ResetPaint(_layerPaint, SKPaintStyle.Fill, isAntialias: true, SKBlendMode.SrcOver);
        ResetPaint(_shadowPaint, SKPaintStyle.Fill, isAntialias: true, SKBlendMode.SrcOver);

        _scratchPath.Rewind();
        _scratchPath.FillType = SKPathFillType.Winding;
        _clipScratchPath.Rewind();
        _clipScratchPath.FillType = SKPathFillType.Winding;
        _scratchRoundRect.SetEmpty();
        _clipScratchRoundRect.SetEmpty();
    }

    /// <inheritdoc />
    public IMacCanvasSnapshot? CaptureSnapshot(MacRect logicalBounds, Action<IMacCanvas> renderAction)
    {
        ThrowIfDisposed();
        if (renderAction is null || logicalBounds.IsEmpty || logicalBounds.Width < 1f || logicalBounds.Height < 1f)
            return null;

        SKMatrix m = _canvas.TotalMatrix;
        float scaleX = (float)Math.Sqrt(m.ScaleX * m.ScaleX + m.SkewY * m.SkewY);
        float scaleY = (float)Math.Sqrt(m.ScaleY * m.ScaleY + m.SkewX * m.SkewX);
        if (float.IsNaN(scaleX) || float.IsInfinity(scaleX) || scaleX < 0.25f) scaleX = 1f;
        if (float.IsNaN(scaleY) || float.IsInfinity(scaleY) || scaleY < 0.25f) scaleY = 1f;
        // Keep full crisp HiDPI resolution up to 3.0x on CPU software (for 250-300% Windows HiDPI
        // displays) and 4.0x on GPU while strictly guarding max pixel dimensions (<= 4096px) so small
        // CJK text never downscales or breaks strokes during page transitions.
        bool hasLiveGpuContext = _grContext is not null && !IsGrContextAbandonedOrDisposed(_grContext);
        float maxSnapshotScale = hasLiveGpuContext ? 4f : 3f;
        scaleX = MathHelper.Clamp(scaleX, 0.5f, maxSnapshotScale);
        scaleY = MathHelper.Clamp(scaleY, 0.5f, maxSnapshotScale);

        int pixelW = MathHelper.Clamp(
            (int)Math.Min(Math.Ceiling((double)logicalBounds.Width * scaleX), MaxSnapshotDimension),
            1,
            MaxSnapshotDimension);
        int pixelH = MathHelper.Clamp(
            (int)Math.Min(Math.Ceiling((double)logicalBounds.Height * scaleY), MaxSnapshotDimension),
            1,
            MaxSnapshotDimension);

        float effectiveScaleX = pixelW / logicalBounds.Width;
        float effectiveScaleY = pixelH / logicalBounds.Height;

        var colorType = hasLiveGpuContext ? SKColorType.Rgba8888 : SKColorType.Bgra8888;
        var info = new SKImageInfo(pixelW, pixelH, colorType, SKAlphaType.Premul);
        // Transparent offscreen snapshots MUST use SKPixelGeometry.Unknown (matching Avalonia's
        // DisableTextLcdRendering = true) so LCD ClearType never corrupts alpha=0 premultiplied RGB pixels.
        using var surfaceProps = new SKSurfaceProperties(SKPixelGeometry.Unknown);

        SKSurface? offscreen = null;
        GRContext? snapshotGrContext = null;

        try
        {
            if (hasLiveGpuContext && _grContext is not null)
            {
                offscreen = SKSurface.Create(
                    (GRRecordingContext)_grContext,
                    budgeted: true,
                    info,
                    sampleCount: 0,
                    origin: GRSurfaceOrigin.TopLeft,
                    props: surfaceProps,
                    shouldCreateWithMips: false);
                if (offscreen is not null)
                    snapshotGrContext = _grContext;
            }

            if (offscreen is null)
            {
                var cpuInfo = new SKImageInfo(pixelW, pixelH, SKColorType.Bgra8888, SKAlphaType.Premul);
                offscreen = SKSurface.Create(cpuInfo, surfaceProps) ?? SKSurface.Create(cpuInfo);
            }

            if (offscreen is null)
                return null;

            SKCanvas subSkCanvas = offscreen.Canvas;
            subSkCanvas.Clear(SKColors.Transparent);
            subSkCanvas.Save();
            subSkCanvas.Scale(effectiveScaleX, effectiveScaleY);
            subSkCanvas.Translate(-logicalBounds.X, -logicalBounds.Y);

            using (SkiaFontCache.SuppressLcdSubpixel())
            using (var subMacCanvas = new SkiaMacCanvas(subSkCanvas, _typefaceCache, _imageCache, _squircleCache, snapshotGrContext)
            {
                PerformanceMode = _performanceMode,
                ForceSoftwareBackdropBlur = ForceSoftwareBackdropBlur
            })
            {
                renderAction(subMacCanvas);
            }

            subSkCanvas.Restore();
            offscreen.Flush();

            SKImage? image = offscreen.Snapshot();
            if (image is null)
                return null;

            return new SkiaCanvasSnapshot(image, logicalBounds.Size, snapshotGrContext);
        }
        catch
        {
            return null;
        }
        finally
        {
            offscreen?.Dispose();
        }
    }

    /// <inheritdoc />
    public bool TryDrawSnapshot(IMacCanvasSnapshot snapshot, MacRect destinationRect, float opacity = 1f)
    {
        ThrowIfDisposed();
        if (snapshot is not SkiaCanvasSnapshot skSnap || skSnap.IsDisposed || destinationRect.IsEmpty)
            return false;

        // Protect against drawing a GPU texture belonging to a different or abandoned/disposed
        // GRContext (e.g. after device reset or display driver recovery).
        GRContext? snapGrContext = skSnap.GrContext;
        if (snapGrContext is not null &&
            (!ReferenceEquals(snapGrContext, _grContext) || IsGrContextAbandonedOrDisposed(snapGrContext)))
        {
            return false;
        }

        if (IsGrContextAbandonedOrDisposed(_grContext))
            return false;

        float clampedOpacity = float.IsNaN(opacity) || float.IsInfinity(opacity)
            ? 1f
            : MathHelper.Clamp(opacity, 0f, 1f);
        if (clampedOpacity <= 0.001f)
            return true;

        byte alpha = (byte)MathHelper.Clamp((int)Math.Round(clampedOpacity * 255f), 0, 255);
        if (alpha == 0)
            return true;

        _imagePaint.Color = new SKColor(255, 255, 255, alpha);
        _imagePaint.Shader = null;
        _imagePaint.ImageFilter = null;
        _canvas.DrawImage(skSnap.Image, ToSKRect(destinationRect), FastAnimationSampling, _imagePaint);
        return true;
    }

    private sealed class SkiaCanvasSnapshot : IMacCanvasSnapshot
    {
        private SKImage? _image;
        private GRContext? _grContext;

        public SkiaCanvasSnapshot(SKImage image, MacSize logicalSize, GRContext? grContext)
        {
            _image = image;
            _grContext = grContext;
            LogicalSize = logicalSize;
            PixelWidth = image.Width;
            PixelHeight = image.Height;
        }

        public SKImage Image => _image ?? throw new ObjectDisposedException(nameof(SkiaCanvasSnapshot));
        public GRContext? GrContext => Volatile.Read(ref _grContext);
        public int PixelWidth { get; }
        public int PixelHeight { get; }
        public MacSize LogicalSize { get; }
        public bool IsDisposed => _image is null;

        public void Dispose()
        {
            SKImage? img = Interlocked.Exchange(ref _image, null);
            GRContext? grContext = Interlocked.Exchange(ref _grContext, null);
            if (img is null)
                return;

            // Safely guard GPU texture teardown when the owning GRContext was abandoned or already disposed.
            if (grContext is not null)
            {
                bool contextDisposed = grContext.Handle == IntPtr.Zero;
                bool contextAbandoned = contextDisposed;
                if (!contextDisposed)
                {
                    try
                    {
                        contextAbandoned = grContext.IsAbandoned;
                    }
                    catch
                    {
                        contextAbandoned = true;
                    }
                }

                if (contextDisposed)
                {
                    GC.SuppressFinalize(img);
                    return;
                }

                if (contextAbandoned)
                {
                    try
                    {
                        img.Dispose();
                    }
                    catch
                    {
                        GC.SuppressFinalize(img);
                    }

                    return;
                }
            }

            try
            {
                img.Dispose();
            }
            catch
            {
                // Best-effort cleanup; never throw during native image teardown.
            }
        }
    }

    public void Save()
    {
        ThrowIfDisposed();
        _canvas.Save();
    }

    public void SaveLayer(float opacity, MacRect? bounds = null) =>
        SaveLayer(opacity, MacBlendMode.SrcOver, bounds);

    /// <inheritdoc />
    public void SaveLayer(float opacity, MacBlendMode blendMode, MacRect? bounds = null)
    {
        ThrowIfDisposed();
        float clamped = float.IsNaN(opacity) || float.IsInfinity(opacity)
            ? 1f
            : MathHelper.Clamp(opacity, 0f, 1f);
        SKBlendMode skBlend = ToSKBlendMode(blendMode);
        byte alpha = (byte)MathHelper.Clamp((int)Math.Round(clamped * 255f), 0, 255);

        if (alpha == 255 && skBlend == SKBlendMode.SrcOver)
        {
            _canvas.Save();
            return;
        }

        _layerPaint.Color = new SKColor(255, 255, 255, alpha);
        _layerPaint.BlendMode = skBlend;
        _layerPaint.Shader = null;
        _layerPaint.ImageFilter = null;
        _layerPaint.MaskFilter = null;
        try
        {
            if (bounds.HasValue && !bounds.Value.IsEmpty)
            {
                _canvas.SaveLayer(ToSKRect(bounds.Value), _layerPaint);
            }
            else
            {
                _canvas.SaveLayer(_layerPaint);
            }
        }
        finally
        {
            _layerPaint.BlendMode = SKBlendMode.SrcOver;
        }

        // Transparent/blended offscreen layers initialize with alpha=0 pixels; automatically suppress LCD
        // ClearType subpixel rendering while this SaveLayer is active to prevent RGB rainbow fringing.
        int saveCountAfterLayer = _canvas.SaveCount;
        _transparentLayerLcdScopes ??= new Stack<TransparentLayerLcdEntry>(4);
        _transparentLayerLcdScopes.Push(new TransparentLayerLcdEntry(
            saveCountAfterLayer,
            SkiaFontCache.SuppressLcdSubpixel()));
    }

    public void Restore()
    {
        ThrowIfDisposed();
        _canvas.Restore();
        PopExitedTransparentLayerScopes();
    }

    public void Translate(float dx, float dy)
    {
        ThrowIfDisposed();
        _canvas.Translate(dx, dy);
    }

    public void Scale(float sx, float sy)
    {
        ThrowIfDisposed();
        _canvas.Scale(sx, sy);
    }

    public void Rotate(float degrees, float cx = 0f, float cy = 0f)
    {
        ThrowIfDisposed();
        _canvas.RotateDegrees(degrees, cx, cy);
    }

    /// <inheritdoc />
    public void ConcatMatrix(MacMatrix2D matrix)
    {
        ThrowIfDisposed();
        if (matrix.IsIdentity)
        {
            return;
        }

        if (float.IsNaN(matrix.M11) || float.IsInfinity(matrix.M11) ||
            float.IsNaN(matrix.M12) || float.IsInfinity(matrix.M12) ||
            float.IsNaN(matrix.M21) || float.IsInfinity(matrix.M21) ||
            float.IsNaN(matrix.M22) || float.IsInfinity(matrix.M22) ||
            float.IsNaN(matrix.OffsetX) || float.IsInfinity(matrix.OffsetX) ||
            float.IsNaN(matrix.OffsetY) || float.IsInfinity(matrix.OffsetY))
        {
            return;
        }

        var skMatrix = new SKMatrix(
            matrix.M11,
            matrix.M21,
            matrix.OffsetX,
            matrix.M12,
            matrix.M22,
            matrix.OffsetY,
            0f,
            0f,
            1f);
        _canvas.Concat(in skMatrix);
    }

    public void ClipRect(MacRect rect)
    {
        ThrowIfDisposed();
        _canvas.ClipRect(ToSKRect(rect), SKClipOperation.Intersect, antialias: true);
    }

    public void ClipRoundRect(MacRect rect, MacCornerRadius radius, bool squircle = true)
    {
        ThrowIfDisposed();
        SKRect skRect = ToSKRect(rect);

        if (radius.MaxRadius <= GeometryEpsilon)
        {
            _canvas.ClipRect(skRect, SKClipOperation.Intersect, antialias: true);
            return;
        }

        if (squircle)
        {
            _squircleCache.CopyTranslatedTo(skRect, radius, _clipScratchPath);
            _canvas.ClipPath(_clipScratchPath, SKClipOperation.Intersect, antialias: true);
        }
        else
        {
            PopulateRoundRect(skRect, radius, _clipScratchRoundRect);
            _canvas.ClipRoundRect(_clipScratchRoundRect, SKClipOperation.Intersect, antialias: true);
        }
    }

    /// <inheritdoc />
    public void ClipPath(MacVectorPath path)
    {
        ThrowIfDisposed();
        if (path is null || path.Commands.Count == 0)
        {
            return;
        }

        CompiledPathSnapshot snapshot = GetCompiledPathSnapshot(path);
        try
        {
            _canvas.ClipPath(snapshot.Path, SKClipOperation.Intersect, antialias: true);
        }
        finally
        {
            GC.KeepAlive(snapshot);
        }
    }

    public void Clear(MacColor color)
    {
        ThrowIfDisposed();
        _canvas.Clear(ToSKColor(color));
    }

    public void DrawRect(MacRect rect, MacBrush? fill, MacColor? stroke = null, float strokeWidth = 1f)
    {
        ThrowIfDisposed();
        if (rect.IsEmpty)
        {
            return;
        }

        SKRect skRect = ToSKRect(rect);

        if (fill is not null)
        {
            WithConfiguredFillPaint(
                fill,
                skRect,
                new CanvasRectState(_canvas, skRect),
                static (paint, state) => state.Canvas.DrawRect(state.Rect, paint));
        }

        if (stroke.HasValue && stroke.Value.A > 0 && strokeWidth > 0f)
        {
            SKRect strokeRect = InsetForStroke(skRect, strokeWidth);
            if (strokeRect.Width > 0f && strokeRect.Height > 0f)
            {
                ConfigureStrokePaint(stroke.Value, strokeWidth, roundCap: false);
                _canvas.DrawRect(strokeRect, _strokePaint);
            }
        }
    }

    public void DrawRoundRect(
        MacRect rect,
        MacCornerRadius radius,
        MacBrush? fill,
        MacColor? stroke = null,
        float strokeWidth = 1f,
        bool squircle = true)
    {
        ThrowIfDisposed();
        if (rect.IsEmpty)
        {
            return;
        }

        if (radius.MaxRadius <= GeometryEpsilon)
        {
            DrawRect(rect, fill, stroke, strokeWidth);
            return;
        }

        SKRect skRect = ToSKRect(rect);

        if (fill is not null)
        {
            WithConfiguredFillPaint(
                fill,
                skRect,
                new RoundRectFillState(this, skRect, radius, squircle),
                static (paint, state) => state.Owner.DrawShapeWithPaint(state.Rect, state.Radius, state.Squircle, paint));
        }

        if (stroke.HasValue && stroke.Value.A > 0 && strokeWidth > 0f)
        {
            float half = strokeWidth * 0.5f;
            SKRect strokeRect = InsetForStroke(skRect, strokeWidth);
            if (strokeRect.Width > 0f && strokeRect.Height > 0f)
            {
                MacCornerRadius insetRadius = DeflateCornerRadius(radius, half);
                ConfigureStrokePaint(stroke.Value, strokeWidth, roundCap: false);

                if (insetRadius.MaxRadius <= GeometryEpsilon)
                {
                    _canvas.DrawRect(strokeRect, _strokePaint);
                }
                else if (squircle)
                {
                    _squircleCache.CopyTranslatedTo(strokeRect, insetRadius, _scratchPath);
                    _canvas.DrawPath(_scratchPath, _strokePaint);
                }
                else
                {
                    PopulateRoundRect(strokeRect, insetRadius, _scratchRoundRect);
                    _canvas.DrawRoundRect(_scratchRoundRect, _strokePaint);
                }
            }
        }
    }

    public void DrawEllipse(MacRect bounds, MacBrush? fill, MacColor? stroke = null, float strokeWidth = 1f)
    {
        ThrowIfDisposed();
        if (bounds.IsEmpty)
        {
            return;
        }

        SKRect skRect = ToSKRect(bounds);

        if (fill is not null)
        {
            WithConfiguredFillPaint(
                fill,
                skRect,
                new CanvasRectState(_canvas, skRect),
                static (paint, state) => state.Canvas.DrawOval(state.Rect, paint));
        }

        if (stroke.HasValue && stroke.Value.A > 0 && strokeWidth > 0f)
        {
            SKRect strokeRect = InsetForStroke(skRect, strokeWidth);
            if (strokeRect.Width > 0f && strokeRect.Height > 0f)
            {
                ConfigureStrokePaint(stroke.Value, strokeWidth, roundCap: false);
                _canvas.DrawOval(strokeRect, _strokePaint);
            }
        }
    }

    public void DrawLine(MacPoint start, MacPoint end, MacColor color, float strokeWidth = 1f, bool roundCap = true)
    {
        ThrowIfDisposed();
        if (color.A == 0 || strokeWidth <= 0f)
        {
            return;
        }

        ConfigureStrokePaint(color, strokeWidth, roundCap);
        _canvas.DrawLine(start.X, start.Y, end.X, end.Y, _strokePaint);
    }

    public void DrawPath(
        MacVectorPath path,
        MacBrush? fill,
        MacColor? stroke = null,
        float strokeWidth = 1f,
        bool roundCap = true)
    {
        ThrowIfDisposed();
        if (path is null || path.Commands.Count == 0)
        {
            return;
        }

        CompiledPathSnapshot snapshot = GetCompiledPathSnapshot(path);
        try
        {
            SKPath skPath = snapshot.Path;
            if (fill is not null)
            {
                SKRect bounds = fill is MacSolidBrush ? SKRect.Empty : snapshot.GetOrComputeBounds();
                WithConfiguredFillPaint(
                    fill,
                    bounds,
                    new CanvasPathState(_canvas, skPath),
                    static (paint, state) => state.Canvas.DrawPath(state.Path, paint));
            }

            if (stroke.HasValue &&
                stroke.Value.A > 0 &&
                strokeWidth > 0f &&
                !float.IsNaN(strokeWidth) &&
                !float.IsInfinity(strokeWidth))
            {
                ConfigureStrokePaint(stroke.Value, strokeWidth, roundCap);
                _canvas.DrawPath(skPath, _strokePaint);
            }
        }
        finally
        {
            GC.KeepAlive(snapshot);
        }
    }

    /// <inheritdoc />
    public void DrawPath(MacVectorPath path, MacBrush? fill, MacStrokeStyle? strokeStyle)
    {
        ThrowIfDisposed();
        if (path is null || path.Commands.Count == 0)
        {
            return;
        }

        CompiledPathSnapshot snapshot = GetCompiledPathSnapshot(path);
        try
        {
            SKPath skPath = snapshot.Path;
            bool hasBounds = false;
            SKRect pathBounds = SKRect.Empty;

            if (fill is not null)
            {
                if (fill is not MacSolidBrush)
                {
                    pathBounds = snapshot.GetOrComputeBounds();
                    hasBounds = true;
                }

                WithConfiguredPaintBrush(
                    _fillPaint,
                    fill,
                    pathBounds,
                    new CanvasPathState(_canvas, skPath),
                    static (paint, state) => state.Canvas.DrawPath(state.Path, paint));
            }

            if (strokeStyle is not null &&
                strokeStyle.Brush is not null &&
                strokeStyle.Width > 0f &&
                !float.IsNaN(strokeStyle.Width) &&
                !float.IsInfinity(strokeStyle.Width))
            {
                SKRect strokeBounds = strokeStyle.Brush is MacSolidBrush
                    ? SKRect.Empty
                    : (hasBounds ? pathBounds : snapshot.GetOrComputeBounds());

                WithConfiguredPaintBrush(
                    _strokePaint,
                    strokeStyle.Brush,
                    strokeBounds,
                    new CanvasStyledPathStrokeState(_canvas, skPath, strokeStyle),
                    static (paint, state) =>
                    {
                        SKPathEffect? dashEffect = null;
                        try
                        {
                            paint.Style = SKPaintStyle.Stroke;
                            paint.StrokeWidth = state.StrokeStyle.Width;
                            paint.StrokeCap = ToSKStrokeCap(state.StrokeStyle.Cap);
                            paint.StrokeJoin = ToSKStrokeJoin(state.StrokeStyle.Join);
                            paint.StrokeMiter =
                                state.StrokeStyle.MiterLimit > 0f &&
                                !float.IsNaN(state.StrokeStyle.MiterLimit) &&
                                !float.IsInfinity(state.StrokeStyle.MiterLimit)
                                    ? state.StrokeStyle.MiterLimit
                                    : 4f;
                            dashEffect = TryCreateDashPathEffect(state.StrokeStyle.DashPattern, state.StrokeStyle.DashPhase);
                            paint.PathEffect = dashEffect;
                            state.Canvas.DrawPath(state.Path, paint);
                        }
                        finally
                        {
                            paint.PathEffect = null;
                            paint.StrokeMiter = 4f;
                            dashEffect?.Dispose();
                        }
                    });
            }
        }
        finally
        {
            GC.KeepAlive(snapshot);
        }
    }

    public void DrawShadow(MacRect rect, MacCornerRadius radius, MacBoxShadow shadow, bool squircle = true)
    {
        ThrowIfDisposed();
        if (rect.IsEmpty || shadow.Color.A == 0)
        {
            return;
        }

        SKRect skRect = ToSKRect(rect);
        float sigma = BlurRadiusToSigma(shadow.BlurRadius);

        if (shadow.IsInset)
        {
            DrawInsetShadow(skRect, radius, shadow, sigma, squircle);
        }
        else
        {
            DrawOuterShadow(skRect, radius, shadow, sigma, squircle);
        }
    }

    public void DrawBackdropBlur(
        MacRect rect,
        MacCornerRadius radius,
        MacBackdropBlurStyle blurStyle,
        bool squircle = true)
    {
        ThrowIfDisposed();
        if (blurStyle is null || rect.IsEmpty || rect.Width < 0.5f || rect.Height < 0.5f)
        {
            return;
        }

        SKRect skRect = ToSKRect(rect);
        if (!_canvas.GetDeviceClipBounds(out SKRectI devClip) || devClip.IsEmpty)
        {
            return;
        }

        bool hasExactClip = TryMapDeviceRectToLocal(devClip, out SKRect exactLocalClip);
        if (hasExactClip)
        {
            SKRect paddedLocalClip = exactLocalClip;
            paddedLocalClip.Inflate(1f, 1f);
            if (!paddedLocalClip.IntersectsWith(skRect))
            {
                return;
            }
        }

        float sigma = MathHelper.Clamp(BlurRadiusToSigma(blurStyle.BlurRadius), 0f, 80f);
        bool hasRoundedCorners = radius.MaxRadius > GeometryEpsilon;
        float blurScale = MacPerformancePolicy.GetBackdropBlurScale(_performanceMode);
        bool isPowerSaver = blurScale <= 0f;
        bool isSoftwareBalancedFastGlass =
            !isPowerSaver &&
            _grContext is null &&
            !ForceSoftwareBackdropBlur &&
            _performanceMode == MacPerformanceMode.Balanced;
        bool skipGaussianBackdropLayer = isPowerSaver || isSoftwareBalancedFastGlass;
        bool useDownsampledBlur = !skipGaussianBackdropLayer && blurScale < 0.99f;

        // Detect partial dirty-region repaints whose clip does not cover the full glass blur halo
        // and cuts strictly inside the glass rect. Clamp the Gaussian blur crop rect with
        // SKShaderTileMode.Clamp along every interior clipped edge and clamp SaveLayer.Bounds so
        // Skia never reads stale already-blurred/already-tinted glass pixels from outside the
        // partial clip (preventing double-blur rectangular halo seams).
        bool isPartialClipInsideGlass = false;
        SKRect partialSafeCrop = SKRect.Empty;
        SKRect layerBounds = skRect;
        if (!skipGaussianBackdropLayer && sigma > 0.01f && hasExactClip)
        {
            float blurHalo = Math.Min(sigma * 2.5f, 48f);
            SKRect requiredBackdrop = skRect;
            requiredBackdrop.Inflate(blurHalo, blurHalo);
            bool clipCoversRequiredBackdrop =
                exactLocalClip.Left <= requiredBackdrop.Left &&
                exactLocalClip.Top <= requiredBackdrop.Top &&
                exactLocalClip.Right >= requiredBackdrop.Right &&
                exactLocalClip.Bottom >= requiredBackdrop.Bottom;

            if (!clipCoversRequiredBackdrop)
            {
                bool clipsInsideLeft = exactLocalClip.Left > skRect.Left + 0.5f;
                bool clipsInsideTop = exactLocalClip.Top > skRect.Top + 0.5f;
                bool clipsInsideRight = exactLocalClip.Right < skRect.Right - 0.5f;
                bool clipsInsideBottom = exactLocalClip.Bottom < skRect.Bottom - 0.5f;

                if (clipsInsideLeft || clipsInsideTop || clipsInsideRight || clipsInsideBottom)
                {
                    float cropLeft = clipsInsideLeft ? exactLocalClip.Left : requiredBackdrop.Left;
                    float cropTop = clipsInsideTop ? exactLocalClip.Top : requiredBackdrop.Top;
                    float cropRight = clipsInsideRight ? exactLocalClip.Right : requiredBackdrop.Right;
                    float cropBottom = clipsInsideBottom ? exactLocalClip.Bottom : requiredBackdrop.Bottom;

                    if (cropRight > cropLeft && cropBottom > cropTop)
                    {
                        isPartialClipInsideGlass = true;
                        partialSafeCrop = new SKRect(cropLeft, cropTop, cropRight, cropBottom);
                        SKRect intersected = SKRect.Intersect(skRect, exactLocalClip);
                        if (!intersected.IsEmpty && intersected.Width > 0f && intersected.Height > 0f)
                        {
                            layerBounds = intersected;
                        }
                    }
                }
            }
        }

        _canvas.Save();
        try
        {
            if (hasRoundedCorners && squircle)
            {
                _squircleCache.CopyTranslatedTo(skRect, radius, _clipScratchPath);
                _canvas.ClipPath(_clipScratchPath, SKClipOperation.Intersect, antialias: true);
            }
            else if (hasRoundedCorners)
            {
                PopulateRoundRect(skRect, radius, _clipScratchRoundRect);
                _canvas.ClipRoundRect(_clipScratchRoundRect, SKClipOperation.Intersect, antialias: true);
            }
            else
            {
                _canvas.ClipRect(skRect, SKClipOperation.Intersect, antialias: true);
            }

            // 1. Backdrop Gaussian blur layer capturing pixels behind the frosted glass surface.
            //    - GPU HighQuality: cached full-resolution Gaussian SKImageFilter.
            //    - GPU Balanced: cached 0.5x downsampled Gaussian SKImageFilter (~4x fewer fragment samples).
            //    - Partial dirty-rect inside glass: clamped-crop Gaussian SKImageFilter bounded to the
            //      freshly repainted clip edges so no already-blurred pixels leak across the seam.
            //    - CPU Software HighQuality: real CPU Gaussian blur (when explicitly requested).
            //    - CPU Software Balanced: fast optical frosted vibrancy (avoids 20x per-frame single-threaded
            //      CPU SaveLayer(Backdrop) convolutions, boosting software FPS from ~30 FPS to 120+ FPS while
            //      retaining smooth gradient glass sheen, HiDPI micro-grain, specular rim, and hairline border).
            //    - PowerSaver: lightweight frosted vibrancy tint without blur or grain.
            bool openedBackdropLayer = false;
            SkiaBlurFilterCache.ImageFilterLease blurLease = default;
            SKImageFilter? transientPartialBlurFilter = null;
            try
            {
                if (!skipGaussianBackdropLayer &&
                    sigma > 0.01f &&
                    skRect.Width >= 1f &&
                    skRect.Height >= 1f &&
                    layerBounds.Width > 0f &&
                    layerBounds.Height > 0f)
                {
                    SKImageFilter? backdropFilter;
                    if (isPartialClipInsideGlass)
                    {
                        if (useDownsampledBlur)
                        {
                            float halfSigma = Math.Max(0.5f, sigma * 0.5f);
                            var halfCrop = new SKRect(
                                partialSafeCrop.Left * 0.5f,
                                partialSafeCrop.Top * 0.5f,
                                partialSafeCrop.Right * 0.5f,
                                partialSafeCrop.Bottom * 0.5f);
                            using SKImageFilter? down = SKImageFilter.CreateMatrix(
                                SKMatrix.CreateScale(0.5f, 0.5f),
                                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
                            using SKImageFilter? halfBlur = SKImageFilter.CreateBlur(
                                halfSigma,
                                halfSigma,
                                SKShaderTileMode.Clamp,
                                down,
                                halfCrop);
                            transientPartialBlurFilter = SKImageFilter.CreateMatrix(
                                SKMatrix.CreateScale(2f, 2f),
                                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None),
                                halfBlur);
                        }
                        else
                        {
                            transientPartialBlurFilter = SKImageFilter.CreateBlur(
                                sigma,
                                sigma,
                                SKShaderTileMode.Clamp,
                                input: null,
                                cropRect: partialSafeCrop);
                        }

                        backdropFilter = transientPartialBlurFilter;
                    }
                    else
                    {
                        blurLease = SkiaBlurFilterCache.Shared.AcquireBlurImageFilter(sigma, useDownsampledBlur);
                        backdropFilter = blurLease.Filter;
                    }

                    if (backdropFilter is not null)
                    {
                        var saveLayerRec = new SKCanvasSaveLayerRec
                        {
                            Bounds = layerBounds,
                            Backdrop = backdropFilter
                        };
                        _canvas.SaveLayer(in saveLayerRec);
                        openedBackdropLayer = true;
                    }
                }

                // 2. Translucent vibrancy tint fill (slightly boosted when Gaussian backdrop blur is skipped).
                if (blurStyle.TintColor.A > 0)
                {
                    MacColor effectiveTint = isPowerSaver
                        ? BoostPowerSaverTint(blurStyle.TintColor)
                        : (isSoftwareBalancedFastGlass
                            ? BoostSoftwareBalancedTint(blurStyle.TintColor)
                            : blurStyle.TintColor);
                    _fillPaint.Shader = null;
                    _fillPaint.ImageFilter = null;
                    _fillPaint.MaskFilter = null;
                    _fillPaint.Color = ToSKColor(effectiveTint);
                    _canvas.DrawRect(skRect, _fillPaint);
                }

                // 2b. Subtle optical glass top-down sheen on CPU Software Balanced to preserve Liquid Glass depth.
                if (isSoftwareBalancedFastGlass && skRect.Height >= 8f)
                {
                    DrawSoftwareGlassSheen(skRect, blurStyle.TintColor);
                }

                // 3. Subtle optical etched-glass micro-grain (pre-baked 128x128 tiled texture; skipped in PowerSaver).
                if (!isPowerSaver && blurStyle.NoiseOpacity > 0.001f && skRect.Width >= 2f && skRect.Height >= 2f)
                {
                    DrawFrostedGrain(skRect, blurStyle.NoiseOpacity);
                }

                // 4. Overhead specular rim reflection curving across the top edge & squircle shoulders.
                if (blurStyle.TopSpecularHighlight.HasValue && blurStyle.TopSpecularHighlight.Value.A > 0)
                {
                    DrawTopSpecularRim(skRect, radius, blurStyle, squircle);
                }

                // 4b. Optional SkSL Liquid Glass optical refraction rim along the clipped squircle boundary.
                DrawLiquidGlassRefractionRim(skRect, radius, blurStyle, squircle);
            }
            finally
            {
                if (openedBackdropLayer)
                {
                    _canvas.Restore();
                }

                transientPartialBlurFilter?.Dispose();
                blurLease.Dispose();
            }
        }
        finally
        {
            _canvas.Restore();
        }

        // 5. Crisp concentric specular hairline border outside the clip so anti-aliasing is unclipped.
        if (blurStyle.SpecularBorderColor.A > 0 && blurStyle.BorderThickness > 0f)
        {
            DrawRoundRect(
                rect,
                radius,
                fill: null,
                stroke: blurStyle.SpecularBorderColor,
                strokeWidth: blurStyle.BorderThickness,
                squircle: squircle);
        }
    }

    public MacSize MeasureText(string text, MacTextStyle style, float maxWidth = float.PositiveInfinity)
    {
        ThrowIfDisposed();
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        return _textMeasurer.Measure(text, style, maxWidth);
    }

    public void DrawText(string text, MacRect bounds, MacTextStyle style)
    {
        ThrowIfDisposed();
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        MacColor textColor = style.Color ?? MacColor.Black;
        if (textColor.A == 0)
        {
            return;
        }

        SKTypeface primaryTypeface = _typefaceCache.Resolve(style.FontFamily, style.Weight, text, style.Slant);
        using StyledFontHandle primaryFontHandle = AcquireStyledFont(primaryTypeface, style.FontSize, style.Slant);
        SKFont font = primaryFontHandle.Font;
        SKFont baseFont = primaryFontHandle.BaseFont;
        SKFontMetrics metrics = primaryFontHandle.Metrics;
        float lineHeight = SkiaTextMeasurer.ResolveLineHeight(metrics, font.Size, style);
        float availableWidth = bounds.Width > 0f ? bounds.Width : float.PositiveInfinity;
        float layoutWidth = !float.IsPositiveInfinity(availableWidth) ? availableWidth + DrawFitTolerance : availableWidth;

        IReadOnlyList<string> cachedLines = _textMeasurer.LayoutTextLinesCached(text, baseFont, style, layoutWidth);
        int visibleLineCount = cachedLines.Count;
        if (visibleLineCount == 0)
        {
            return;
        }

        // Enforce vertical line budget with ellipsis when wrapping inside a bounded box without mutating the cached array.
        string? overriddenLastLine = null;
        bool trimUnwrappedLines = false;

        if (style.WordWrap && bounds.Height > 0f)
        {
            int maxLines = Math.Max(1, (int)Math.Floor((bounds.Height + 0.5f) / lineHeight));
            if (visibleLineCount > maxLines)
            {
                string lastVisible = cachedLines[maxLines - 1];
                string nextLine = cachedLines[maxLines];
                visibleLineCount = maxLines;
                if (style.Trimming != MacTextTrimming.None)
                {
                    overriddenLastLine = ResolveOverflowEllipsisLine(
                        lastVisible,
                        nextLine,
                        baseFont,
                        style,
                        layoutWidth,
                        !float.IsPositiveInfinity(availableWidth));
                }
            }
        }
        else if (!style.WordWrap &&
                 style.Trimming != MacTextTrimming.None &&
                 !float.IsPositiveInfinity(availableWidth))
        {
            trimUnwrappedLines = true;
        }

        float totalHeight = visibleLineCount * lineHeight;
        float blockTop = style.VerticalAlignment switch
        {
            MacVerticalAlignment.Top => bounds.Top,
            MacVerticalAlignment.Bottom => bounds.Bottom - totalHeight,
            _ => bounds.Top + ((bounds.Height - totalHeight) * 0.5f)
        };

        // Optically center glyphs within the line box using true font ascent & descent metrics.
        float glyphSpan = (-metrics.Ascent) + metrics.Descent;
        float baselineOffset = ((lineHeight - glyphSpan) * 0.5f) - metrics.Ascent;

        _textPaint.Color = ToSKColor(textColor);
        _textPaint.Shader = null;
        _textPaint.ImageFilter = null;
        _textPaint.MaskFilter = null;

        bool hasLetterSpacing = !float.IsNaN(style.LetterSpacing) &&
                                !float.IsInfinity(style.LetterSpacing) &&
                                Math.Abs(style.LetterSpacing) >= GeometryEpsilon;
        float effectiveSpacing = hasLetterSpacing ? style.LetterSpacing : 0f;

        MacFlowDirection paragraphDirection = MacUnicodeBiDi.DetectParagraphDirection(text, style.FlowDirection);
        bool isRtlParagraph = paragraphDirection == MacFlowDirection.RightToLeft;
        SKTextAlign skAlign = ResolveVisualTextAlign(style.Alignment, isRtlParagraph);
        bool hasDecorations = style.Decorations != MacTextDecorations.None;

        bool snapPixels = MacTextMetrics.TextRenderingMode != MacTextRenderingMode.SmoothAntiAlias;
        SKMatrix currentMatrix = _canvas.TotalMatrix;
        bool canSnapGrid = snapPixels &&
                           Math.Abs(currentMatrix.SkewX) < 0.001f &&
                           Math.Abs(currentMatrix.SkewY) < 0.001f &&
                           currentMatrix.ScaleX > 0.5f &&
                           currentMatrix.ScaleY > 0.5f;

        for (int i = 0; i < visibleLineCount; i++)
        {
            string line = (overriddenLastLine is not null && i == visibleLineCount - 1)
                ? overriddenLastLine
                : cachedLines[i];
            if (trimUnwrappedLines)
            {
                line = _textMeasurer.TruncateLine(line, baseFont, style, layoutWidth, style.Trimming);
            }

            if (line.Length == 0)
            {
                continue;
            }

            float rawBaselineY = blockTop + (i * lineHeight) + baselineOffset;
            float baselineY = canSnapGrid ? SnapToPhysicalPixel(rawBaselineY, currentMatrix.ScaleY, currentMatrix.TransY) : rawBaselineY;

            float drawnLineStartX;
            float drawnLineWidth;

            bool needsBiDiLayout = isRtlParagraph ||
                                   style.FlowDirection == MacFlowDirection.RightToLeft ||
                                   MacUnicodeBiDi.ContainsRtlCharacters(line);

            if (needsBiDiLayout)
            {
                DrawBiDiLine(
                    line,
                    paragraphDirection,
                    isRtlParagraph,
                    bounds,
                    baselineY,
                    style,
                    primaryFontHandle,
                    hasLetterSpacing,
                    effectiveSpacing,
                    canSnapGrid,
                    currentMatrix.ScaleX,
                    currentMatrix.TransX,
                    out drawnLineStartX,
                    out drawnLineWidth);
            }
            else if (_textMeasurer.TryGetFallbackRuns(line, baseFont, style, out List<SkiaTextMeasurer.TextRun>? runs) &&
                     runs is not null)
            {
                DrawMultiRunLine(
                    line,
                    runs,
                    bounds,
                    baselineY,
                    style,
                    primaryFontHandle,
                    isRtlParagraph,
                    hasLetterSpacing,
                    hasDecorations,
                    canSnapGrid,
                    currentMatrix.ScaleX,
                    currentMatrix.TransX,
                    out drawnLineStartX,
                    out drawnLineWidth);
            }
            else
            {
                bool useHarfBuzz = SkiaTextMeasurer.RequiresComplexShapingOrMarks(line, style, _textShaper);
                bool drewLine = false;
                drawnLineStartX = bounds.Left;
                drawnLineWidth = 0f;

                if (useHarfBuzz)
                {
                    using SkiaHarfBuzzTextShaper.TextBlobLease shapedLease = _textShaper.TryAcquireTextBlob(
                        line,
                        font,
                        useHarfBuzz: true,
                        letterSpacing: effectiveSpacing,
                        openTypeFeatures: style.OpenTypeFeatures,
                        slant: style.Slant);
                    if (shapedLease.IsValid)
                    {
                        float shapedWidth = SanitizeAdvance(shapedLease.AdvanceWidth);
                        float rawDrawX = ResolveVisualLineStartX(bounds, shapedWidth, style.Alignment, isRtlParagraph);
                        float drawX = canSnapGrid ? SnapToPhysicalPixel(rawDrawX, currentMatrix.ScaleX, currentMatrix.TransX) : rawDrawX;
                        _canvas.DrawText(shapedLease.Blob!, drawX, baselineY, _textPaint);
                        drawnLineStartX = drawX;
                        drawnLineWidth = shapedWidth;
                        drewLine = true;
                    }
                }

                if (!drewLine)
                {
                    using SkiaHarfBuzzTextShaper.TextBlobLease simpleLease = _textShaper.TryAcquireTextBlob(
                        line,
                        font,
                        useHarfBuzz: false,
                        letterSpacing: effectiveSpacing,
                        openTypeFeatures: useHarfBuzz ? null : style.OpenTypeFeatures,
                        slant: style.Slant);
                    if (simpleLease.IsValid)
                    {
                        float advanceWidth = SanitizeAdvance(simpleLease.AdvanceWidth);
                        float rawDrawX = ResolveVisualLineStartX(bounds, advanceWidth, style.Alignment, isRtlParagraph);
                        float drawX = canSnapGrid ? SnapToPhysicalPixel(rawDrawX, currentMatrix.ScaleX, currentMatrix.TransX) : rawDrawX;
                        _canvas.DrawText(simpleLease.Blob!, drawX, baselineY, _textPaint);
                        drawnLineStartX = drawX;
                        drawnLineWidth = advanceWidth;
                        drewLine = true;
                    }
                }

                if (!drewLine)
                {
                    if (!hasLetterSpacing)
                    {
                        float rawAnchorX = skAlign switch
                        {
                            SKTextAlign.Center => bounds.CenterX,
                            SKTextAlign.Right => bounds.Right,
                            _ => bounds.Left
                        };
                        float anchorX = canSnapGrid ? SnapToPhysicalPixel(rawAnchorX, currentMatrix.ScaleX, currentMatrix.TransX) : rawAnchorX;
                        _canvas.DrawText(line, anchorX, baselineY, skAlign, font, _textPaint);

                        if (hasDecorations)
                        {
                            drawnLineWidth = SanitizeAdvance(font.MeasureText(line));
                            float rawStartX = ResolveVisualLineStartX(bounds, drawnLineWidth, style.Alignment, isRtlParagraph);
                            drawnLineStartX = canSnapGrid ? SnapToPhysicalPixel(rawStartX, currentMatrix.ScaleX, currentMatrix.TransX) : rawStartX;
                        }
                    }
                    else
                    {
                        DrawLetterSpacedLine(
                            line,
                            bounds,
                            baselineY,
                            style.Alignment,
                            isRtlParagraph,
                            style.LetterSpacing,
                            font,
                            canSnapGrid,
                            currentMatrix.ScaleX,
                            currentMatrix.TransX,
                            out drawnLineStartX,
                            out drawnLineWidth);
                    }
                }
            }

            if (hasDecorations && drawnLineWidth > 0.5f)
            {
                DrawTextDecorations(
                    style,
                    textColor,
                    metrics,
                    font.Size,
                    drawnLineStartX,
                    drawnLineWidth,
                    baselineY,
                    canSnapGrid,
                    currentMatrix.ScaleY,
                    currentMatrix.TransY);
            }
        }
    }

    public void DrawImage(
        MacImageSource image,
        MacRect destRect,
        MacImageStretch stretch = MacImageStretch.Uniform,
        float opacity = 1f,
        MacCornerRadius? clipRadius = null,
        bool squircle = true)
    {
        ThrowIfDisposed();
        if (image is null || destRect.IsEmpty || opacity <= 0.001f)
        {
            return;
        }

        float clampedOpacity = MathHelper.Clamp(opacity, 0f, 1f);
        byte alpha = (byte)Math.Round(clampedOpacity * 255f);
        if (alpha == 0)
        {
            return;
        }

        using SkiaImageCache.CacheLease lease = _imageCache.Acquire(image);
        SKImage? skImage = lease.Image;
        if (skImage is null || skImage.Width <= 0 || skImage.Height <= 0)
        {
            return;
        }

        SKRect skDest = ToSKRect(destRect);
        ComputeImageRects(skImage.Width, skImage.Height, skDest, stretch, out SKRect srcRect, out SKRect targetRect);
        if (srcRect.IsEmpty || targetRect.IsEmpty)
        {
            return;
        }

        SKRect clipRect = stretch switch
        {
            MacImageStretch.Uniform => targetRect,
            MacImageStretch.None => SKRect.Intersect(skDest, targetRect),
            _ => skDest
        };

        if (clipRect.IsEmpty)
        {
            return;
        }

        bool hasRoundedClip = clipRadius.HasValue && clipRadius.Value.MaxRadius > GeometryEpsilon;
        bool needsRectClip = !hasRoundedClip && (stretch == MacImageStretch.None || stretch == MacImageStretch.UniformToFill);
        bool pushedSave = hasRoundedClip || needsRectClip;

        try
        {
            if (pushedSave)
            {
                _canvas.Save();
                if (hasRoundedClip)
                {
                    MacCornerRadius radius = clipRadius!.Value;
                    if (squircle)
                    {
                        _squircleCache.CopyTranslatedTo(clipRect, radius, _clipScratchPath);
                        _canvas.ClipPath(_clipScratchPath, SKClipOperation.Intersect, antialias: true);
                    }
                    else
                    {
                        PopulateRoundRect(clipRect, radius, _clipScratchRoundRect);
                        _canvas.ClipRoundRect(_clipScratchRoundRect, SKClipOperation.Intersect, antialias: true);
                    }
                }
                else
                {
                    _canvas.ClipRect(skDest, SKClipOperation.Intersect, antialias: true);
                }
            }

            _imagePaint.Color = new SKColor(255, 255, 255, alpha);
            _imagePaint.Shader = null;
            _imagePaint.ImageFilter = null;
            _imagePaint.MaskFilter = null;
            _canvas.DrawImage(skImage, srcRect, targetRect, HighQualityImageSampling, _imagePaint);
        }
        finally
        {
            if (pushedSave)
            {
                _canvas.Restore();
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ReleaseAllTransparentLayerScopes();
        if (_runSliceCache is not null)
        {
            Array.Clear(_runSliceCache, 0, _runSliceCache.Length);
            _runSliceCache = null;
        }
        _strokePaint.PathEffect = null;
        _grainPaint.Shader = null;
        _shadowPaint.Shader = null;
        _shadowPaint.ImageFilter = null;
        _shadowPaint.MaskFilter = null;
        _fillPaint.Dispose();
        _strokePaint.Dispose();
        _textPaint.Dispose();
        _imagePaint.Dispose();
        _grainPaint.Dispose();
        _layerPaint.Dispose();
        _shadowPaint.Dispose();
        _scratchPath.Dispose();
        _clipScratchPath.Dispose();
        _scratchRoundRect.Dispose();
        _clipScratchRoundRect.Dispose();
        if (_ownsTextShaper)
        {
            _textShaper.Dispose();
        }
    }

    private static void ComputeImageRects(
        int imageWidth,
        int imageHeight,
        SKRect destRect,
        MacImageStretch stretch,
        out SKRect srcRect,
        out SKRect targetRect)
    {
        float imgW = imageWidth;
        float imgH = imageHeight;
        var fullSrc = new SKRect(0f, 0f, imgW, imgH);

        switch (stretch)
        {
            case MacImageStretch.None:
                srcRect = fullSrc;
                targetRect = SKRect.Create(
                    destRect.Left + (destRect.Width - imgW) * 0.5f,
                    destRect.Top + (destRect.Height - imgH) * 0.5f,
                    imgW,
                    imgH);
                break;

            case MacImageStretch.Fill:
                srcRect = fullSrc;
                targetRect = destRect;
                break;

            case MacImageStretch.UniformToFill:
            {
                float scale = Math.Max(destRect.Width / imgW, destRect.Height / imgH);
                if (scale <= 0f || float.IsNaN(scale) || float.IsInfinity(scale))
                {
                    srcRect = SKRect.Empty;
                    targetRect = SKRect.Empty;
                    return;
                }

                float cropW = Math.Min(imgW, destRect.Width / scale);
                float cropH = Math.Min(imgH, destRect.Height / scale);
                float srcX = (imgW - cropW) * 0.5f;
                float srcY = (imgH - cropH) * 0.5f;
                srcRect = SKRect.Create(srcX, srcY, cropW, cropH);
                targetRect = destRect;
                break;
            }

            case MacImageStretch.Uniform:
            default:
            {
                float scale = Math.Min(destRect.Width / imgW, destRect.Height / imgH);
                if (scale <= 0f || float.IsNaN(scale) || float.IsInfinity(scale))
                {
                    srcRect = SKRect.Empty;
                    targetRect = SKRect.Empty;
                    return;
                }

                float drawW = imgW * scale;
                float drawH = imgH * scale;
                srcRect = fullSrc;
                targetRect = SKRect.Create(
                    destRect.Left + (destRect.Width - drawW) * 0.5f,
                    destRect.Top + (destRect.Height - drawH) * 0.5f,
                    drawW,
                    drawH);
                break;
            }
        }
    }

    private void DrawOuterShadow(
        SKRect skRect,
        MacCornerRadius radius,
        MacBoxShadow shadow,
        float sigma,
        bool squircle)
    {
        SKRect shadowRect = skRect;
        if (Math.Abs(shadow.Spread) > GeometryEpsilon)
        {
            shadowRect.Inflate(shadow.Spread, shadow.Spread);
        }

        if (shadowRect.Width <= 0f || shadowRect.Height <= 0f)
        {
            return;
        }

        MacCornerRadius shadowRadius = AdjustCornerRadius(radius, shadow.Spread);

        // 1. PowerSaver: ultra-fast 2-layer soft no-blur rounded/squircle shadow (zero Gaussian mask/shader).
        if (MacPerformancePolicy.UseFastNoBlurShadow(_performanceMode))
        {
            shadowRect.Offset(shadow.OffsetX, shadow.OffsetY);
            _shadowPaint.Shader = null;
            _shadowPaint.ImageFilter = null;
            _shadowPaint.MaskFilter = null;

            if (sigma <= 0.001f)
            {
                _shadowPaint.Color = ToSKColor(shadow.Color);
                DrawShapeWithPaint(shadowRect, shadowRadius, squircle, _shadowPaint);
                return;
            }

            float haloExpand = MathHelper.Clamp(sigma * 0.75f, 1.5f, 8f);
            SKRect haloRect = shadowRect;
            haloRect.Inflate(haloExpand, haloExpand);
            byte haloAlpha = (byte)Math.Max(1, Math.Round(shadow.Color.A * 0.28f));
            _shadowPaint.Color = new SKColor(shadow.Color.R, shadow.Color.G, shadow.Color.B, haloAlpha);
            DrawShapeWithPaint(haloRect, AdjustCornerRadius(shadowRadius, haloExpand), squircle, _shadowPaint);

            float coreExpand = MathHelper.Clamp(sigma * 0.25f, 0.5f, 3f);
            SKRect coreRect = shadowRect;
            coreRect.Inflate(coreExpand, coreExpand);
            byte coreAlpha = (byte)Math.Max(1, Math.Round(shadow.Color.A * 0.45f));
            _shadowPaint.Color = new SKColor(shadow.Color.R, shadow.Color.G, shadow.Color.B, coreAlpha);
            DrawShapeWithPaint(coreRect, AdjustCornerRadius(shadowRadius, coreExpand), squircle, _shadowPaint);
            return;
        }

        // 2. Balanced: HiDPI-aware cached shadow bitmap (9-slice tile first for cards/panels to avoid
        //    per-size bitmap bloat, then full-size shadow cache fallback for compact/tiny shapes).
        if (sigma > 0.001f && MacPerformancePolicy.UseShadowBitmapCache(_performanceMode))
        {
            float rasterScale = ExtractCanvasRasterScale();
            float minHorizontalCornerSpan =
                Math.Max(shadowRadius.TopLeft, shadowRadius.BottomLeft) +
                Math.Max(shadowRadius.TopRight, shadowRadius.BottomRight);
            float minVerticalCornerSpan =
                Math.Max(shadowRadius.TopLeft, shadowRadius.TopRight) +
                Math.Max(shadowRadius.BottomLeft, shadowRadius.BottomRight);

            if (shadowRect.Width >= minHorizontalCornerSpan + 2f &&
                shadowRect.Height >= minVerticalCornerSpan + 2f &&
                (skRect.Width >= 24f || skRect.Height >= 24f) &&
                SkiaShadowBitmapCache.Shared.TryAcquireNineSliceShadow(
                    radius,
                    shadow,
                    squircle,
                    rasterScale,
                    out var nineLease,
                    out SKRectI centerSlice,
                    out SKRect ninePatchInset))
            {
                try
                {
                    SKImage? nineImage = nineLease.Image;
                    if (nineLease.IsValid &&
                        nineImage is not null &&
                        nineImage.Width > 0 &&
                        nineImage.Height > 0 &&
                        centerSlice.Left >= 0 &&
                        centerSlice.Top >= 0 &&
                        centerSlice.Right <= nineImage.Width &&
                        centerSlice.Bottom <= nineImage.Height &&
                        centerSlice.Width > 0 &&
                        centerSlice.Height > 0)
                    {
                        float tileScale = nineLease.RasterScale;
                        if (float.IsNaN(tileScale) || float.IsInfinity(tileScale) || tileScale <= GeometryEpsilon)
                        {
                            tileScale = 1f;
                        }

                        float insetLeft = Math.Max(0f, ninePatchInset.Left);
                        float insetTop = Math.Max(0f, ninePatchInset.Top);
                        float insetRight = Math.Max(0f, ninePatchInset.Right);
                        float insetBottom = Math.Max(0f, ninePatchInset.Bottom);
                        var destRect = new SKRect(
                            skRect.Left + shadow.OffsetX - insetLeft,
                            skRect.Top + shadow.OffsetY - insetTop,
                            skRect.Right + shadow.OffsetX + insetRight,
                            skRect.Bottom + shadow.OffsetY + insetBottom);

                        float minCornerWidthDip = (centerSlice.Left + (nineImage.Width - centerSlice.Right)) / tileScale;
                        float minCornerHeightDip = (centerSlice.Top + (nineImage.Height - centerSlice.Bottom)) / tileScale;
                        float minTileWidthDip = nineImage.Width / tileScale;
                        float minTileHeightDip = nineImage.Height / tileScale;

                        if (destRect.Width >= minCornerWidthDip - GeometryEpsilon &&
                            destRect.Height >= minCornerHeightDip - GeometryEpsilon &&
                            (destRect.Width >= minTileWidthDip - GeometryEpsilon ||
                             destRect.Height >= minTileHeightDip - GeometryEpsilon))
                        {
                            _imagePaint.Color = SKColors.White;
                            _imagePaint.Shader = null;
                            _imagePaint.ImageFilter = null;
                            _imagePaint.MaskFilter = null;

                            if (Math.Abs(tileScale - 1f) > GeometryEpsilon)
                            {
                                _canvas.Save();
                                try
                                {
                                    float invScale = 1f / tileScale;
                                    _canvas.Scale(invScale, invScale);
                                    var scaledDest = new SKRect(
                                        destRect.Left * tileScale,
                                        destRect.Top * tileScale,
                                        destRect.Right * tileScale,
                                        destRect.Bottom * tileScale);
                                    _canvas.DrawImageNinePatch(nineImage, centerSlice, scaledDest, SKFilterMode.Linear, _imagePaint);
                                }
                                finally
                                {
                                    _canvas.Restore();
                                }
                            }
                            else
                            {
                                _canvas.DrawImageNinePatch(nineImage, centerSlice, destRect, SKFilterMode.Linear, _imagePaint);
                            }

                            return;
                        }
                    }
                }
                finally
                {
                    nineLease.Dispose();
                }
            }

            using SkiaShadowBitmapCache.ShadowBitmapLease shadowLease =
                SkiaShadowBitmapCache.Shared.TryAcquireShadowBitmap(skRect, radius, shadow, squircle, rasterScale);
            if (shadowLease.IsValid)
            {
                float pad = shadowLease.PaddingDip;
                SKRect destRect = SKRect.Create(
                    skRect.Left + shadow.OffsetX - pad,
                    skRect.Top + shadow.OffsetY - pad,
                    skRect.Width + (pad * 2f),
                    skRect.Height + (pad * 2f));
                _imagePaint.Color = SKColors.White;
                _imagePaint.Shader = null;
                _imagePaint.ImageFilter = null;
                _imagePaint.MaskFilter = null;
                _canvas.DrawImage(shadowLease.Image!, shadowLease.SourceRect, destRect, FastAnimationSampling, _imagePaint);
                return;
            }
        }

        // 3. HighQuality (or oversized/zero-blur fallback): cached Gaussian SKMaskFilter on reusable _shadowPaint.
        shadowRect.Offset(shadow.OffsetX, shadow.OffsetY);
        _shadowPaint.Shader = null;
        _shadowPaint.ImageFilter = null;
        _shadowPaint.MaskFilter = null;
        _shadowPaint.Color = ToSKColor(shadow.Color);

        if (sigma > 0.001f)
        {
            using SkiaBlurFilterCache.MaskFilterLease maskLease = SkiaBlurFilterCache.Shared.AcquireMaskBlurFilter(sigma);
            _shadowPaint.MaskFilter = maskLease.Filter;
            try
            {
                DrawShapeWithPaint(shadowRect, shadowRadius, squircle, _shadowPaint);
            }
            finally
            {
                _shadowPaint.MaskFilter = null;
            }
        }
        else
        {
            DrawShapeWithPaint(shadowRect, shadowRadius, squircle, _shadowPaint);
        }
    }

    private float ExtractRawCanvasScale()
    {
        SKMatrix m = _canvas.TotalMatrix;
        float scaleX = (float)Math.Sqrt((m.ScaleX * m.ScaleX) + (m.SkewY * m.SkewY));
        float scaleY = (float)Math.Sqrt((m.ScaleY * m.ScaleY) + (m.SkewX * m.SkewX));
        return Math.Max(scaleX, scaleY);
    }

    private float ExtractCanvasRasterScale() =>
        SkiaShadowBitmapCache.QuantizeRasterScale(ExtractRawCanvasScale(), out _);

    private void DrawInsetShadow(
        SKRect skRect,
        MacCornerRadius radius,
        MacBoxShadow shadow,
        float sigma,
        bool squircle)
    {
        PopulateShapePath(skRect, radius, squircle, _clipScratchPath);

        float pad = Math.Max(shadow.BlurRadius * 3f, 24f) +
                    Math.Abs(shadow.OffsetX) +
                    Math.Abs(shadow.OffsetY) +
                    Math.Abs(shadow.Spread) +
                    16f;

        SKRect frameRect = SKRect.Create(
            skRect.Left - pad,
            skRect.Top - pad,
            skRect.Width + (pad * 2f),
            skRect.Height + (pad * 2f));

        // Positive inset spread contracts the inner opening, deepening the recessed rim.
        SKRect cutoutRect = SKRect.Create(
            skRect.Left + shadow.Spread + shadow.OffsetX,
            skRect.Top + shadow.Spread + shadow.OffsetY,
            skRect.Width - (shadow.Spread * 2f),
            skRect.Height - (shadow.Spread * 2f));

        _scratchPath.Rewind();
        _scratchPath.FillType = SKPathFillType.EvenOdd;
        _scratchPath.AddRect(frameRect);

        if (cutoutRect.Width > GeometryEpsilon && cutoutRect.Height > GeometryEpsilon)
        {
            MacCornerRadius cutoutRadius = DeflateCornerRadius(radius, shadow.Spread);
            AddShapeToPath(cutoutRect, cutoutRadius, squircle, _scratchPath);
        }

        bool useNoBlurFast = MacPerformancePolicy.UseFastNoBlurShadow(_performanceMode);
        SkiaBlurFilterCache.MaskFilterLease maskLease = !useNoBlurFast && sigma > 0.001f
            ? SkiaBlurFilterCache.Shared.AcquireMaskBlurFilter(sigma)
            : default;

        _shadowPaint.Shader = null;
        _shadowPaint.ImageFilter = null;
        _shadowPaint.MaskFilter = maskLease.Filter;
        _shadowPaint.Color = useNoBlurFast && sigma > 0.001f
            ? new SKColor(shadow.Color.R, shadow.Color.G, shadow.Color.B, (byte)Math.Max(1, Math.Round(shadow.Color.A * 0.45f)))
            : ToSKColor(shadow.Color);

        try
        {
            _canvas.Save();
            try
            {
                _canvas.ClipPath(_clipScratchPath, SKClipOperation.Intersect, antialias: true);
                _canvas.DrawPath(_scratchPath, _shadowPaint);
            }
            finally
            {
                _canvas.Restore();
            }
        }
        finally
        {
            _shadowPaint.MaskFilter = null;
            _scratchPath.FillType = SKPathFillType.Winding;
            _scratchPath.Rewind();
            maskLease.Dispose();
        }
    }

    private void DrawFrostedGrain(SKRect skRect, float noiseOpacity)
    {
        byte alpha = (byte)Math.Round(MathHelper.Clamp(noiseOpacity, 0f, 0.25f) * 255f);
        if (alpha == 0)
        {
            return;
        }

        // Borrow the process-wide cached Perlin noise shader inversely scaled for the active HiDPI
        // display scale so micro-grain renders at 1 physical pixel; NEVER dispose it here.
        float dpiScale = ExtractRawCanvasScale();
        SKShader? noiseShader = SkiaResourceCaches.GetFrostedGrainShader(dpiScale);
        if (noiseShader is null)
        {
            return;
        }

        _grainPaint.Color = new SKColor(255, 255, 255, alpha);
        _grainPaint.Shader = noiseShader;
        try
        {
            _canvas.DrawRect(skRect, _grainPaint);
        }
        finally
        {
            _grainPaint.Shader = null;
        }
    }

    private void DrawTopSpecularRim(
        SKRect skRect,
        MacCornerRadius radius,
        MacBackdropBlurStyle blurStyle,
        bool squircle)
    {
        MacColor highlight = blurStyle.TopSpecularHighlight!.Value;

        // Soft overhead bounce wash across the upper glass bevel.
        float washHeight = Math.Min(skRect.Height * 0.28f, Math.Max(4f, blurStyle.BorderThickness * 4f));
        if (washHeight >= 1f)
        {
            SKRect washRect = SKRect.Create(skRect.Left, skRect.Top, skRect.Width, washHeight);
            var washStartColor = ToSKColor(highlight.MultiplyOpacity(0.32));
            var washEndColor = new SKColor(highlight.R, highlight.G, highlight.B, 0);

            using SKShader washShader = SKShader.CreateLinearGradient(
                new SKPoint(skRect.Left, skRect.Top),
                new SKPoint(skRect.Left, skRect.Top + washHeight),
                new[] { washStartColor, washEndColor },
                new[] { 0f, 1f },
                SKShaderTileMode.Clamp);

            _fillPaint.Color = SKColors.White;
            _fillPaint.ImageFilter = null;
            _fillPaint.MaskFilter = null;
            _fillPaint.Shader = washShader;
            try
            {
                _canvas.DrawRect(washRect, _fillPaint);
            }
            finally
            {
                _fillPaint.Shader = null;
            }
        }

        // Luminous inner top hairline contour that follows the Squircle's top corners.
        float rimInset = Math.Max(0.5f, blurStyle.BorderThickness);
        SKRect rimRect = InsetForStroke(skRect, rimInset * 2f);
        if (rimRect.Width <= 1f || rimRect.Height <= 1f)
        {
            return;
        }

        float fadeDepth = Math.Min(
            rimRect.Height * 0.45f,
            Math.Max(6f, radius.MaxRadius + 4f));

        using SKShader rimShader = SKShader.CreateLinearGradient(
            new SKPoint(rimRect.Left, rimRect.Top),
            new SKPoint(rimRect.Left, rimRect.Top + fadeDepth),
            new[]
            {
                ToSKColor(highlight),
                new SKColor(highlight.R, highlight.G, highlight.B, 0)
            },
            new[] { 0f, 1f },
            SKShaderTileMode.Clamp);

        _strokePaint.Color = SKColors.White;
        _strokePaint.ImageFilter = null;
        _strokePaint.MaskFilter = null;
        _strokePaint.StrokeWidth = Math.Max(1f, blurStyle.BorderThickness);
        _strokePaint.StrokeCap = SKStrokeCap.Butt;
        _strokePaint.StrokeJoin = SKStrokeJoin.Miter;
        _strokePaint.Shader = rimShader;
        try
        {
            MacCornerRadius rimRadius = DeflateCornerRadius(radius, rimInset);
            DrawShapeWithPaint(rimRect, rimRadius, squircle, _strokePaint);
        }
        finally
        {
            _strokePaint.Shader = null;
        }
    }

    private void DrawLiquidGlassRefractionRim(
        SKRect skRect,
        MacCornerRadius radius,
        MacBackdropBlurStyle blurStyle,
        bool squircle)
    {
        float strength = MacConfig.LiquidGlassRefractionStrength;
        if (!MacConfig.LiquidGlassRefractionEnabled ||
            strength <= GeometryEpsilon ||
            _performanceMode == MacPerformanceMode.PowerSaver ||
            skRect.Width <= 4f ||
            skRect.Height <= 4f ||
            !SkiaLiquidGlassShader.IsAvailable)
        {
            return;
        }

        float tintLuminance = (0.2126f * blurStyle.TintColor.R) +
                              (0.7152f * blurStyle.TintColor.G) +
                              (0.0722f * blurStyle.TintColor.B);
        bool isDark = blurStyle.TintColor.A > 0
            ? tintLuminance < 128f
            : MacConfig.IsDark;

        using SKShader? rimShader = SkiaLiquidGlassShader.TryCreateRefractionRimShader(
            skRect,
            radius.MaxRadius,
            strength,
            isDark,
            blurStyle.SpecularBorderColor);
        if (rimShader is null)
        {
            return;
        }

        // The SkSL optical refraction rim occupies a thin inner bevel band (~2.5-5.8 DIPs).
        // Compact pills draw a clipped rect directly; larger glass surfaces stroke the already-clipped
        // squircle boundary with an 8 DIP inward band so interior pixels skip SkSL evaluation.
        if (skRect.Width <= 24f || skRect.Height <= 24f)
        {
            _fillPaint.Color = SKColors.White;
            _fillPaint.ImageFilter = null;
            _fillPaint.MaskFilter = null;
            _fillPaint.Shader = rimShader;
            try
            {
                _canvas.DrawRect(skRect, _fillPaint);
            }
            finally
            {
                _fillPaint.Shader = null;
            }

            return;
        }

        _strokePaint.Color = SKColors.White;
        _strokePaint.ImageFilter = null;
        _strokePaint.MaskFilter = null;
        _strokePaint.PathEffect = null;
        _strokePaint.StrokeWidth = 16f;
        _strokePaint.StrokeCap = SKStrokeCap.Butt;
        _strokePaint.StrokeJoin = SKStrokeJoin.Miter;
        _strokePaint.StrokeMiter = 4f;
        _strokePaint.Shader = rimShader;
        try
        {
            DrawShapeWithPaint(skRect, radius, squircle, _strokePaint);
        }
        finally
        {
            _strokePaint.Shader = null;
        }
    }

    private void DrawShapeWithPaint(SKRect skRect, MacCornerRadius radius, bool squircle, SKPaint paint)
    {
        if (radius.MaxRadius <= GeometryEpsilon)
        {
            _canvas.DrawRect(skRect, paint);
            return;
        }

        if (squircle)
        {
            _squircleCache.CopyTranslatedTo(skRect, radius, _scratchPath);
            _canvas.DrawPath(_scratchPath, paint);
        }
        else
        {
            PopulateRoundRect(skRect, radius, _scratchRoundRect);
            _canvas.DrawRoundRect(_scratchRoundRect, paint);
        }
    }

    private void WithConfiguredFillPaint<TState>(
        MacBrush brush,
        SKRect targetBounds,
        TState state,
        Action<SKPaint, TState> drawAction) =>
        WithConfiguredPaintBrush(_fillPaint, brush, targetBounds, state, drawAction);

    private static void WithConfiguredPaintBrush<TState>(
        SKPaint paint,
        MacBrush brush,
        SKRect targetBounds,
        TState state,
        Action<SKPaint, TState> drawAction)
    {
        paint.ImageFilter = null;
        paint.MaskFilter = null;
        paint.Shader = null;

        if (brush is MacSolidBrush solid)
        {
            if (solid.Color.A == 0)
            {
                return;
            }

            paint.Color = ToSKColor(solid.Color);
            drawAction(paint, state);
            return;
        }

        if (brush is MacLinearGradientBrush gradient)
        {
            IReadOnlyList<MacGradientStop>? stops = gradient.Stops;
            if (stops is null || stops.Count == 0)
            {
                return;
            }

            if (stops.Count == 1)
            {
                MacColor singleColor = stops[0].Color;
                if (singleColor.A == 0)
                {
                    return;
                }

                paint.Color = ToSKColor(singleColor);
                drawAction(paint, state);
                return;
            }

            SKPoint start = new(
                targetBounds.Left + (gradient.StartPoint.X * targetBounds.Width),
                targetBounds.Top + (gradient.StartPoint.Y * targetBounds.Height));
            SKPoint end = new(
                targetBounds.Left + (gradient.EndPoint.X * targetBounds.Width),
                targetBounds.Top + (gradient.EndPoint.Y * targetBounds.Height));

            if (Math.Abs(end.X - start.X) < GeometryEpsilon && Math.Abs(end.Y - start.Y) < GeometryEpsilon)
            {
                MacColor fallback = ResolveLastGradientStopColor(stops);
                if (fallback.A == 0)
                {
                    return;
                }

                paint.Color = ToSKColor(fallback);
                drawAction(paint, state);
                return;
            }

            if (SkiaResourceCaches.SharedGradientShaderCache.TryAcquireLinear(
                    ToMacRect(targetBounds),
                    gradient,
                    out var cachedLease))
            {
                try
                {
                    SKShader? cachedShader = cachedLease.Shader;
                    if (cachedShader is not null)
                    {
                        paint.Color = SKColors.White;
                        paint.Shader = cachedShader;
                        try
                        {
                            drawAction(paint, state);
                        }
                        finally
                        {
                            paint.Shader = null;
                        }

                        return;
                    }
                }
                finally
                {
                    cachedLease.Dispose();
                }
            }

            if (!TryPrepareGradientStops(stops, out SKColor[]? colors, out float[]? positions, out MacColor? solidFallback))
            {
                return;
            }

            if (solidFallback.HasValue)
            {
                if (solidFallback.Value.A == 0)
                {
                    return;
                }

                paint.Color = ToSKColor(solidFallback.Value);
                drawAction(paint, state);
                return;
            }

            SKShader? transientShader = SKShader.CreateLinearGradient(start, end, colors!, positions!, SKShaderTileMode.Clamp);
            if (transientShader is null)
            {
                return;
            }

            paint.Color = SKColors.White;
            paint.Shader = transientShader;
            try
            {
                drawAction(paint, state);
            }
            finally
            {
                paint.Shader = null;
                transientShader.Dispose();
            }

            return;
        }

        if (brush is MacRadialGradientBrush radial)
        {
            IReadOnlyList<MacGradientStop>? stops = radial.Stops;
            if (stops is null || stops.Count == 0)
            {
                return;
            }

            if (stops.Count == 1)
            {
                MacColor singleColor = stops[0].Color;
                if (singleColor.A == 0)
                {
                    return;
                }

                paint.Color = ToSKColor(singleColor);
                drawAction(paint, state);
                return;
            }

            float normalizedRadius = radial.Radius;
            float width = targetBounds.Width;
            float height = targetBounds.Height;
            bool invalidGeometry =
                float.IsNaN(normalizedRadius) ||
                float.IsInfinity(normalizedRadius) ||
                normalizedRadius <= GeometryEpsilon ||
                float.IsNaN(radial.Center.X) ||
                float.IsNaN(radial.Center.Y) ||
                float.IsInfinity(radial.Center.X) ||
                float.IsInfinity(radial.Center.Y) ||
                width <= GeometryEpsilon ||
                height <= GeometryEpsilon;

            if (invalidGeometry)
            {
                MacColor outerFallback = ResolveLastGradientStopColor(stops);
                if (outerFallback.A == 0)
                {
                    return;
                }

                paint.Color = ToSKColor(outerFallback);
                drawAction(paint, state);
                return;
            }

            if (SkiaResourceCaches.SharedGradientShaderCache.TryAcquireRadial(
                    ToMacRect(targetBounds),
                    radial,
                    out var cachedLease))
            {
                try
                {
                    SKShader? cachedShader = cachedLease.Shader;
                    if (cachedShader is not null)
                    {
                        paint.Color = SKColors.White;
                        paint.Shader = cachedShader;
                        try
                        {
                            drawAction(paint, state);
                        }
                        finally
                        {
                            paint.Shader = null;
                        }

                        return;
                    }
                }
                finally
                {
                    cachedLease.Dispose();
                }
            }

            if (!TryPrepareGradientStops(stops, out SKColor[]? colors, out float[]? positions, out MacColor? solidFallback))
            {
                return;
            }

            if (solidFallback.HasValue)
            {
                if (solidFallback.Value.A == 0)
                {
                    return;
                }

                paint.Color = ToSKColor(solidFallback.Value);
                drawAction(paint, state);
                return;
            }

            SKShader? transientShader;
            if (Math.Abs(width - height) <= GeometryEpsilon)
            {
                var center = new SKPoint(
                    targetBounds.Left + (radial.Center.X * width),
                    targetBounds.Top + (radial.Center.Y * height));
                float pixelRadius = normalizedRadius * width;
                transientShader = SKShader.CreateRadialGradient(
                    center,
                    pixelRadius,
                    colors!,
                    positions!,
                    SKShaderTileMode.Clamp);
            }
            else
            {
                // Map normalized [0..1]x[0..1] radial gradient space onto targetBounds so elliptical
                // SVG objectBoundingBox radial gradients scale accurately along both axes.
                SKMatrix localMatrix = SKMatrix.CreateScaleTranslation(
                    width,
                    height,
                    targetBounds.Left,
                    targetBounds.Top);
                transientShader = SKShader.CreateRadialGradient(
                    new SKPoint(radial.Center.X, radial.Center.Y),
                    normalizedRadius,
                    colors!,
                    positions!,
                    SKShaderTileMode.Clamp,
                    localMatrix);
            }

            if (transientShader is null)
            {
                return;
            }

            paint.Color = SKColors.White;
            paint.Shader = transientShader;
            try
            {
                drawAction(paint, state);
            }
            finally
            {
                paint.Shader = null;
                transientShader.Dispose();
            }
        }
    }

    private static MacColor ResolveLastGradientStopColor(IReadOnlyList<MacGradientStop> stops)
    {
        int bestIndex = 0;
        float bestOffset = float.IsNaN(stops[0].Offset)
            ? 0f
            : MathHelper.Clamp(stops[0].Offset, 0f, 1f);

        for (int i = 1; i < stops.Count; i++)
        {
            float rawOffset = stops[i].Offset;
            float offset = float.IsNaN(rawOffset)
                ? 0f
                : MathHelper.Clamp(rawOffset, 0f, 1f);
            if (offset >= bestOffset)
            {
                bestOffset = offset;
                bestIndex = i;
            }
        }

        return stops[bestIndex].Color;
    }

    private static bool TryPrepareGradientStops(
        IReadOnlyList<MacGradientStop>? stops,
        out SKColor[]? colors,
        out float[]? positions,
        out MacColor? solidFallback)
    {
        colors = null;
        positions = null;
        solidFallback = null;

        if (stops is null || stops.Count == 0)
        {
            return false;
        }

        if (stops.Count == 1)
        {
            solidFallback = stops[0].Color;
            return true;
        }

        int count = stops.Count;
        var resolvedColors = new SKColor[count];
        var resolvedPositions = new float[count];
        bool sorted = true;

        for (int i = 0; i < count; i++)
        {
            float rawOffset = stops[i].Offset;
            resolvedPositions[i] = float.IsNaN(rawOffset)
                ? 0f
                : MathHelper.Clamp(rawOffset, 0f, 1f);
            resolvedColors[i] = ToSKColor(stops[i].Color);
            if (i > 0 && resolvedPositions[i] < resolvedPositions[i - 1])
            {
                sorted = false;
            }
        }

        if (!sorted)
        {
            Array.Sort(resolvedPositions, resolvedColors);
        }

        colors = resolvedColors;
        positions = resolvedPositions;
        return true;
    }

    private void ConfigureStrokePaint(MacColor color, float strokeWidth, bool roundCap)
    {
        _strokePaint.Shader = null;
        _strokePaint.ImageFilter = null;
        _strokePaint.MaskFilter = null;
        _strokePaint.PathEffect = null;
        _strokePaint.Color = ToSKColor(color);
        _strokePaint.StrokeWidth = strokeWidth;
        _strokePaint.StrokeCap = roundCap ? SKStrokeCap.Round : SKStrokeCap.Butt;
        _strokePaint.StrokeJoin = roundCap ? SKStrokeJoin.Round : SKStrokeJoin.Miter;
        _strokePaint.StrokeMiter = 4f;
    }

    private static SKPathEffect? TryCreateDashPathEffect(float[]? dashPattern, float dashPhase)
    {
        if (dashPattern is null || dashPattern.Length == 0)
        {
            return null;
        }

        int sourceLen = dashPattern.Length;
        int targetLen = (sourceLen & 1) == 0 ? sourceLen : sourceLen * 2;
        var sanitized = new float[targetLen];
        float sum = 0f;

        for (int i = 0; i < sourceLen; i++)
        {
            float value = dashPattern[i];
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
            {
                value = 0f;
            }

            sanitized[i] = value;
            sum += value;
        }

        if (sum <= 0f || float.IsNaN(sum) || float.IsInfinity(sum))
        {
            return null;
        }

        if (targetLen != sourceLen)
        {
            Array.Copy(sanitized, 0, sanitized, sourceLen, sourceLen);
        }

        float safePhase = float.IsNaN(dashPhase) || float.IsInfinity(dashPhase) ? 0f : dashPhase;
        return SKPathEffect.CreateDash(sanitized, safePhase);
    }

    private static SKStrokeCap ToSKStrokeCap(MacStrokeCap cap) =>
        cap switch
        {
            MacStrokeCap.Round => SKStrokeCap.Round,
            MacStrokeCap.Square => SKStrokeCap.Square,
            _ => SKStrokeCap.Butt
        };

    private static SKStrokeJoin ToSKStrokeJoin(MacStrokeJoin join) =>
        join switch
        {
            MacStrokeJoin.Round => SKStrokeJoin.Round,
            MacStrokeJoin.Bevel => SKStrokeJoin.Bevel,
            _ => SKStrokeJoin.Miter
        };

    private static SKBlendMode ToSKBlendMode(MacBlendMode blendMode) =>
        blendMode switch
        {
            MacBlendMode.Multiply => SKBlendMode.Multiply,
            MacBlendMode.Screen => SKBlendMode.Screen,
            MacBlendMode.Overlay => SKBlendMode.Overlay,
            MacBlendMode.Darken => SKBlendMode.Darken,
            MacBlendMode.Lighten => SKBlendMode.Lighten,
            MacBlendMode.Plus => SKBlendMode.Plus,
            MacBlendMode.SrcIn => SKBlendMode.SrcIn,
            MacBlendMode.DstIn => SKBlendMode.DstIn,
            MacBlendMode.SrcOut => SKBlendMode.SrcOut,
            MacBlendMode.DstOut => SKBlendMode.DstOut,
            MacBlendMode.Clear => SKBlendMode.Clear,
            _ => SKBlendMode.SrcOver
        };

    private static float SnapToPhysicalPixel(float dipValue, float dpiScale, float translationPx)
    {
        if (dpiScale <= 0f || float.IsNaN(dpiScale) || float.IsInfinity(dpiScale))
        {
            return dipValue;
        }

        double physical = (dipValue * (double)dpiScale) + translationPx;
        return (float)((Math.Round(physical) - translationPx) / dpiScale);
    }

    private static SKTextAlign ResolveVisualTextAlign(MacTextAlignment alignment, bool isRtlParagraph) =>
        alignment switch
        {
            MacTextAlignment.Center => SKTextAlign.Center,
            MacTextAlignment.End => isRtlParagraph ? SKTextAlign.Left : SKTextAlign.Right,
            _ => isRtlParagraph ? SKTextAlign.Right : SKTextAlign.Left
        };

    private static float ResolveVisualLineStartX(
        MacRect bounds,
        float lineWidth,
        MacTextAlignment alignment,
        bool isRtlParagraph) =>
        alignment switch
        {
            MacTextAlignment.Center => bounds.CenterX - (lineWidth * 0.5f),
            MacTextAlignment.End => isRtlParagraph ? bounds.Left : bounds.Right - lineWidth,
            _ => isRtlParagraph ? bounds.Right - lineWidth : bounds.Left
        };

    private static StyledFontHandle AcquireStyledFont(SKTypeface typeface, float fontSize, MacFontSlant slant)
    {
        SKTypeface resolvedTypeface = typeface is not null && typeface.Handle != IntPtr.Zero
            ? typeface
            : SKTypeface.Default;
        SkiaFontCache.FontLease baseLease = SkiaFontCache.Shared.AcquireForCurrentRenderingMode(resolvedTypeface, fontSize);
        bool needsSyntheticOblique = slant != MacFontSlant.Upright &&
                                     resolvedTypeface.FontSlant == SKFontStyleSlant.Upright &&
                                     Math.Abs(baseLease.Font.SkewX) < GeometryEpsilon;
        if (!needsSyntheticOblique)
        {
            return new StyledFontHandle(baseLease, ownedSkewFont: null);
        }

        try
        {
            SKFont syntheticFont = SkiaTextMeasurer.CreateFont(resolvedTypeface, baseLease.Font.Size);
            syntheticFont.SkewX = SyntheticObliqueSkewX;
            return new StyledFontHandle(baseLease, syntheticFont);
        }
        catch
        {
            baseLease.Dispose();
            throw;
        }
    }

    private SKTypeface ResolveSlantedFallbackTypeface(SKTypeface fallbackTypeface, string segment, MacTextStyle style)
    {
        if (style.Slant == MacFontSlant.Upright ||
            fallbackTypeface.FontSlant != SKFontStyleSlant.Upright ||
            string.IsNullOrEmpty(fallbackTypeface.FamilyName))
        {
            return fallbackTypeface;
        }

        SKTypeface candidate = _typefaceCache.Resolve(fallbackTypeface.FamilyName, style.Weight, segment, style.Slant);
        if (candidate.Handle != IntPtr.Zero &&
            candidate.FontSlant != SKFontStyleSlant.Upright &&
            AllVisibleCodePointsSupported(candidate, segment))
        {
            return candidate;
        }

        return fallbackTypeface;
    }

    private static bool AllVisibleCodePointsSupported(SKTypeface typeface, string text)
    {
        int i = 0;
        while (i < text.Length)
        {
            int next = AdvanceOneCodePoint(text, i);
            int codePoint = DecodeCodePoint(text, i, next);
            if (codePoint >= 0x20 &&
                codePoint != 0x00AD &&
                codePoint != 0x200B &&
                codePoint != 0x200C &&
                codePoint != 0x200D &&
                codePoint != 0x20E3 &&
                codePoint != 0xFE0E &&
                codePoint != 0xFE0F &&
                codePoint != 0xFEFF &&
                !typeface.ContainsGlyph(codePoint))
            {
                return false;
            }

            i = next;
        }

        return true;
    }

    private string ResolveOverflowEllipsisLine(
        string lastVisible,
        string nextLine,
        SKFont primaryFont,
        MacTextStyle style,
        float layoutWidth,
        bool hasBoundedWidth)
    {
        if (!hasBoundedWidth)
        {
            return AppendEllipsisToFit(lastVisible, primaryFont, style, float.PositiveInfinity);
        }

        bool joinWithoutSpace =
            lastVisible.Length > 0 &&
            nextLine.Length > 0 &&
            (SkiaTextMeasurer.IsCjkChar(lastVisible[lastVisible.Length - 1]) ||
             SkiaTextMeasurer.IsCjkChar(nextLine[0]));

        string overflowTail;
        if (lastVisible.Length == 0)
        {
            overflowTail = nextLine;
        }
        else if (nextLine.Length == 0)
        {
            overflowTail = lastVisible;
        }
        else
        {
            overflowTail = joinWithoutSpace ? lastVisible + nextLine : lastVisible + " " + nextLine;
        }

        if (overflowTail.Length > 0)
        {
            string truncated = _textMeasurer.TruncateLine(
                overflowTail,
                primaryFont,
                style,
                layoutWidth,
                style.Trimming);

            if (!ReferenceEquals(truncated, overflowTail) &&
                truncated.EndsWith(Ellipsis, StringComparison.Ordinal))
            {
                return truncated;
            }
        }

        return AppendEllipsisToFit(lastVisible, primaryFont, style, layoutWidth);
    }

    private string AppendEllipsisToFit(
        string line,
        SKFont primaryFont,
        MacTextStyle style,
        float maxWidth)
    {
        string trimmed = line.TrimEnd();
        if (trimmed.EndsWith(Ellipsis, StringComparison.Ordinal))
        {
            if (float.IsPositiveInfinity(maxWidth) ||
                _textMeasurer.MeasureLineWidth(trimmed, primaryFont, style) <= maxWidth)
            {
                return trimmed;
            }

            trimmed = trimmed.Substring(0, trimmed.Length - Ellipsis.Length).TrimEnd();
        }

        string withEllipsis = trimmed.Length == 0 ? Ellipsis : trimmed + Ellipsis;
        if (float.IsPositiveInfinity(maxWidth) ||
            _textMeasurer.MeasureLineWidth(withEllipsis, primaryFont, style) <= maxWidth)
        {
            return withEllipsis;
        }

        float ellipsisWidth = _textMeasurer.MeasureLineWidth(Ellipsis, primaryFont, style);
        if (ellipsisWidth >= maxWidth)
        {
            return maxWidth > 0f ? Ellipsis : string.Empty;
        }

        int low = 0;
        int high = trimmed.Length;
        int bestLength = 0;

        while (low <= high)
        {
            int mid = low + ((high - low) >> 1);
            int adjustedMid = AlignToCodePointBoundary(trimmed, mid);
            string candidate = trimmed.Substring(0, adjustedMid).TrimEnd() + Ellipsis;

            if (_textMeasurer.MeasureLineWidth(candidate, primaryFont, style) <= maxWidth)
            {
                bestLength = adjustedMid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        if (bestLength <= 0)
        {
            return Ellipsis;
        }

        if (style.Trimming == MacTextTrimming.WordEllipsis)
        {
            int wordBreak = FindPreviousWordBoundary(trimmed, bestLength);
            if (wordBreak > 0)
            {
                bestLength = wordBreak;
            }
        }

        string prefix = trimmed.Substring(0, bestLength).TrimEnd();
        return prefix.Length == 0 ? Ellipsis : prefix + Ellipsis;
    }

    private void DrawTextDecorations(
        MacTextStyle style,
        MacColor effectiveTextColor,
        SKFontMetrics metrics,
        float fontSize,
        float lineStartX,
        float lineWidth,
        float baselineY,
        bool canSnapGrid,
        float scaleY,
        float transY)
    {
        MacTextDecorations decorations = style.Decorations;
        if (decorations == MacTextDecorations.None || lineWidth <= 0.5f)
        {
            return;
        }

        MacColor decorationColor = style.DecorationColor ?? effectiveTextColor;
        if (decorationColor.A == 0)
        {
            return;
        }

        float safeFontSize = fontSize > 0f && !float.IsNaN(fontSize) && !float.IsInfinity(fontSize)
            ? fontSize
            : 13f;
        float fallbackThickness = Math.Max(1f, safeFontSize / 14f);
        float underlineThickness = metrics.UnderlineThickness.HasValue &&
                                   !float.IsNaN(metrics.UnderlineThickness.Value) &&
                                   !float.IsInfinity(metrics.UnderlineThickness.Value) &&
                                   metrics.UnderlineThickness.Value > 0.25f
            ? Math.Max(1f, metrics.UnderlineThickness.Value)
            : fallbackThickness;
        float strikeoutThickness = metrics.StrikeoutThickness.HasValue &&
                                   !float.IsNaN(metrics.StrikeoutThickness.Value) &&
                                   !float.IsInfinity(metrics.StrikeoutThickness.Value) &&
                                   metrics.StrikeoutThickness.Value > 0.25f
            ? Math.Max(1f, metrics.StrikeoutThickness.Value)
            : underlineThickness;

        float x1 = lineStartX;
        float x2 = lineStartX + lineWidth;

        if ((decorations & MacTextDecorations.Underline) != 0)
        {
            float underlineOffset = metrics.UnderlinePosition.HasValue &&
                                    !float.IsNaN(metrics.UnderlinePosition.Value) &&
                                    !float.IsInfinity(metrics.UnderlinePosition.Value)
                ? metrics.UnderlinePosition.Value
                : safeFontSize * 0.14f;
            float rawY = baselineY + underlineOffset;
            float y = canSnapGrid ? SnapToPhysicalPixel(rawY, scaleY, transY) : rawY;
            ConfigureStrokePaint(decorationColor, underlineThickness, roundCap: false);
            _canvas.DrawLine(x1, y, x2, y, _strokePaint);
        }

        if ((decorations & MacTextDecorations.Strikethrough) != 0)
        {
            float strikeOffset = metrics.StrikeoutPosition.HasValue &&
                                 !float.IsNaN(metrics.StrikeoutPosition.Value) &&
                                 !float.IsInfinity(metrics.StrikeoutPosition.Value)
                ? metrics.StrikeoutPosition.Value
                : -(safeFontSize * 0.28f);
            float rawY = baselineY + strikeOffset;
            float y = canSnapGrid ? SnapToPhysicalPixel(rawY, scaleY, transY) : rawY;
            ConfigureStrokePaint(decorationColor, strikeoutThickness, roundCap: false);
            _canvas.DrawLine(x1, y, x2, y, _strokePaint);
        }

        if ((decorations & MacTextDecorations.Overline) != 0)
        {
            float rawY = baselineY + metrics.Ascent + (underlineThickness * 0.5f);
            float y = canSnapGrid ? SnapToPhysicalPixel(rawY, scaleY, transY) : rawY;
            ConfigureStrokePaint(decorationColor, underlineThickness, roundCap: false);
            _canvas.DrawLine(x1, y, x2, y, _strokePaint);
        }
    }

    private void DrawBiDiLine(
        string line,
        MacFlowDirection paragraphDirection,
        bool isRtlParagraph,
        MacRect bounds,
        float baselineY,
        MacTextStyle style,
        StyledFontHandle primaryFontHandle,
        bool hasLetterSpacing,
        float effectiveSpacing,
        bool canSnapGrid,
        float scaleX,
        float transX,
        out float lineStartX,
        out float lineWidth)
    {
        lineStartX = bounds.Left;
        lineWidth = 0f;

        IReadOnlyList<MacBiDiRun> visualRuns = MacUnicodeBiDi.ResolveVisualRuns(line, paragraphDirection);
        if (visualRuns.Count == 0)
        {
            return;
        }

        SKFont primaryBaseFont = primaryFontHandle.BaseFont;
        SKTypeface primaryTypeface = primaryBaseFont.Typeface ?? SKTypeface.Default;
        var preparedRuns = new List<PreparedBiDiSubRun>(visualRuns.Count);

        try
        {
            for (int v = 0; v < visualRuns.Count; v++)
            {
                MacBiDiRun bidiRun = visualRuns[v];
                int start = MathHelper.Clamp(bidiRun.StartIndex, 0, line.Length);
                int length = Math.Min(bidiRun.Length, line.Length - start);
                if (length <= 0)
                {
                    continue;
                }

                string bidiSegment = GetRunSlice(line, start, length);
                if (_textMeasurer.TryGetFallbackRuns(bidiSegment, primaryBaseFont, style, out List<SkiaTextMeasurer.TextRun>? fallbackRuns) &&
                    fallbackRuns is not null &&
                    fallbackRuns.Count > 0)
                {
                    if (bidiRun.IsRightToLeft)
                    {
                        for (int r = fallbackRuns.Count - 1; r >= 0; r--)
                        {
                            SkiaTextMeasurer.TextRun fontRun = fallbackRuns[r];
                            string subSegment = GetRunSlice(bidiSegment, fontRun.Start, fontRun.Length);
                            bool isPrimary = fontRun.Typeface.Handle == primaryTypeface.Handle;
                            AddPreparedBiDiSubRun(
                                preparedRuns,
                                subSegment,
                                fontRun.Typeface,
                                isPrimary,
                                primaryFontHandle,
                                style,
                                hasLetterSpacing,
                                effectiveSpacing,
                                forceRightToLeft: true);
                        }
                    }
                    else
                    {
                        for (int r = 0; r < fallbackRuns.Count; r++)
                        {
                            SkiaTextMeasurer.TextRun fontRun = fallbackRuns[r];
                            string subSegment = GetRunSlice(bidiSegment, fontRun.Start, fontRun.Length);
                            bool isPrimary = fontRun.Typeface.Handle == primaryTypeface.Handle;
                            AddPreparedBiDiSubRun(
                                preparedRuns,
                                subSegment,
                                fontRun.Typeface,
                                isPrimary,
                                primaryFontHandle,
                                style,
                                hasLetterSpacing,
                                effectiveSpacing,
                                forceRightToLeft: false);
                        }
                    }
                }
                else
                {
                    AddPreparedBiDiSubRun(
                        preparedRuns,
                        bidiSegment,
                        primaryTypeface,
                        isPrimaryTypeface: true,
                        primaryFontHandle,
                        style,
                        hasLetterSpacing,
                        effectiveSpacing,
                        forceRightToLeft: bidiRun.IsRightToLeft);
                }
            }

            if (preparedRuns.Count == 0)
            {
                return;
            }

            float totalWidth = 0f;
            for (int i = 0; i < preparedRuns.Count; i++)
            {
                totalWidth += preparedRuns[i].AdvanceWidth;
            }

            if (hasLetterSpacing && preparedRuns.Count > 1)
            {
                totalWidth += (preparedRuns.Count - 1) * effectiveSpacing;
            }

            totalWidth = Math.Max(0f, totalWidth);
            float rawStartX = ResolveVisualLineStartX(bounds, totalWidth, style.Alignment, isRtlParagraph);
            float startX = canSnapGrid ? SnapToPhysicalPixel(rawStartX, scaleX, transX) : rawStartX;
            float cursorX = startX;

            for (int i = 0; i < preparedRuns.Count; i++)
            {
                PreparedBiDiSubRun subRun = preparedRuns[i];
                if (subRun.BlobLease.IsValid)
                {
                    _canvas.DrawText(subRun.BlobLease.Blob!, cursorX, baselineY, _textPaint);
                }
                else if (hasLetterSpacing)
                {
                    DrawLetterSpacedSegment(subRun.Segment, cursorX, baselineY, effectiveSpacing, subRun.DrawFont, out _);
                }
                else
                {
                    _canvas.DrawText(subRun.Segment, cursorX, baselineY, SKTextAlign.Left, subRun.DrawFont, _textPaint);
                }

                cursorX += subRun.AdvanceWidth;
                if (hasLetterSpacing && i + 1 < preparedRuns.Count)
                {
                    cursorX += effectiveSpacing;
                }
            }

            lineStartX = startX;
            lineWidth = totalWidth;
        }
        finally
        {
            DisposePreparedRuns(preparedRuns);
        }
    }

    private void AddPreparedBiDiSubRun(
        List<PreparedBiDiSubRun> preparedRuns,
        string segment,
        SKTypeface runTypeface,
        bool isPrimaryTypeface,
        StyledFontHandle primaryFontHandle,
        MacTextStyle style,
        bool hasLetterSpacing,
        float effectiveSpacing,
        bool forceRightToLeft)
    {
        if (string.IsNullOrEmpty(segment))
        {
            return;
        }

        StyledFontHandle ownedFontHandle = default;
        bool ownsFontHandle = false;
        SkiaHarfBuzzTextShaper.TextBlobLease blobLease = default;
        bool ownershipTransferred = false;

        try
        {
            SKFont activeFont;

            if (isPrimaryTypeface)
            {
                activeFont = primaryFontHandle.Font;
            }
            else
            {
                SKTypeface resolvedRunTypeface = ResolveSlantedFallbackTypeface(runTypeface, segment, style);
                ownedFontHandle = AcquireStyledFont(resolvedRunTypeface, primaryFontHandle.Font.Size, style.Slant);
                ownsFontHandle = true;
                activeFont = ownedFontHandle.Font;
            }

            bool useHarfBuzz = forceRightToLeft || SkiaTextMeasurer.RequiresComplexShapingOrMarks(segment, style, _textShaper);
            if (useHarfBuzz)
            {
                blobLease = _textShaper.TryAcquireTextBlob(
                    segment,
                    activeFont,
                    useHarfBuzz: true,
                    letterSpacing: effectiveSpacing,
                    forceRightToLeft: forceRightToLeft,
                    openTypeFeatures: style.OpenTypeFeatures,
                    slant: style.Slant);
            }

            if (!blobLease.IsValid)
            {
                blobLease = _textShaper.TryAcquireTextBlob(
                    segment,
                    activeFont,
                    useHarfBuzz: false,
                    letterSpacing: effectiveSpacing,
                    forceRightToLeft: useHarfBuzz ? null : (bool?)forceRightToLeft,
                    openTypeFeatures: useHarfBuzz ? null : style.OpenTypeFeatures,
                    slant: style.Slant);
            }

            float advanceWidth = blobLease.IsValid
                ? SanitizeAdvance(blobLease.AdvanceWidth)
                : MeasureDirectSegmentWidth(segment, activeFont, hasLetterSpacing, effectiveSpacing);

            preparedRuns.Add(new PreparedBiDiSubRun(
                segment,
                activeFont,
                ownedFontHandle,
                ownsFontHandle,
                blobLease,
                advanceWidth));
            ownershipTransferred = true;
        }
        finally
        {
            if (!ownershipTransferred)
            {
                blobLease.Dispose();
                if (ownsFontHandle)
                {
                    ownedFontHandle.Dispose();
                }
            }
        }
    }

    private static void DisposePreparedRuns(List<PreparedBiDiSubRun> preparedRuns)
    {
        for (int i = 0; i < preparedRuns.Count; i++)
        {
            preparedRuns[i].Dispose();
        }
    }

    private static float MeasureDirectSegmentWidth(string segment, SKFont font, bool hasLetterSpacing, float letterSpacing)
    {
        if (hasLetterSpacing)
        {
            float[] widths = font.GetGlyphWidths(segment);
            return SkiaTextMeasurer.ComputeGlyphTotalWidth(widths, letterSpacing);
        }

        return SanitizeAdvance(font.MeasureText(segment));
    }

    private static float SanitizeAdvance(float width) =>
        float.IsNaN(width) || float.IsInfinity(width) || width < 0f ? 0f : width;

    private static int AlignToCodePointBoundary(string text, int index)
    {
        if (index <= 0)
        {
            return 0;
        }

        if (index >= text.Length)
        {
            return text.Length;
        }

        if (char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]))
        {
            return index - 1;
        }

        return index;
    }

    private static int AdvanceOneCodePoint(string text, int index)
    {
        if (index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1]))
        {
            return index + 2;
        }

        return index + 1;
    }

    private static int DecodeCodePoint(string text, int startIndex, int endIndex)
    {
        if (endIndex - startIndex == 2 &&
            char.IsHighSurrogate(text[startIndex]) &&
            char.IsLowSurrogate(text[startIndex + 1]))
        {
            return char.ConvertToUtf32(text[startIndex], text[startIndex + 1]);
        }

        return text[startIndex];
    }

    private static int FindPreviousWordBoundary(string text, int maxLength)
    {
        if (maxLength < text.Length && char.IsWhiteSpace(text[maxLength]))
        {
            return maxLength;
        }

        for (int i = maxLength - 1; i > 0; i--)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                return i;
            }
        }

        return 0;
    }

    private string GetRunSlice(string source, int start, int length)
    {
        if (length <= 0)
        {
            return string.Empty;
        }

        if (start == 0 && length == source.Length)
        {
            return source;
        }

        if (source.Length <= MaxCachedSliceSourceLength)
        {
            RunSliceCacheEntry[] cache = _runSliceCache ??= new RunSliceCacheEntry[RunSliceCacheSize];
            int slot = (RuntimeHelpers.GetHashCode(source) ^ (start * 397) ^ (length * 17)) & (RunSliceCacheSize - 1);
            ref RunSliceCacheEntry entry = ref cache[slot];
            if (ReferenceEquals(entry.Source, source) &&
                entry.Start == start &&
                entry.Length == length &&
                entry.Slice is not null)
            {
                return entry.Slice;
            }

            string created = source.Substring(start, length);
            entry.Source = source;
            entry.Start = start;
            entry.Length = length;
            entry.Slice = created;
            return created;
        }

        return source.Substring(start, length);
    }

    private void DrawMultiRunLine(
        string line,
        List<SkiaTextMeasurer.TextRun> runs,
        MacRect bounds,
        float baselineY,
        MacTextStyle style,
        StyledFontHandle primaryFontHandle,
        bool isRtlParagraph,
        bool hasLetterSpacing,
        bool needLineMetrics,
        bool canSnapGrid,
        float scaleX,
        float transX,
        out float lineStartX,
        out float lineWidth)
    {
        SKFont primaryFont = primaryFontHandle.Font;
        SKFont primaryBaseFont = primaryFontHandle.BaseFont;
        float effectiveSpacing = hasLetterSpacing ? style.LetterSpacing : 0f;
        SKTypeface primaryTypeface = primaryBaseFont.Typeface ?? SKTypeface.Default;

        // Visual left-aligned lines (LTR + MacTextAlignment.Start, or RTL + MacTextAlignment.End)
        // start at bounds.Left regardless of total line width: skip the redundant full-line
        // MeasureLineWidth pre-pass and accumulate cursorX inline as runs are drawn.
        bool isVisualLeftAligned = isRtlParagraph
            ? style.Alignment == MacTextAlignment.End
            : style.Alignment == MacTextAlignment.Start;

        // Fast path for non-left-aligned single-run fallback lines (e.g., pure CJK or pure Emoji):
        // acquire the cached text blob once and derive alignment directly from AdvanceWidth without
        // a redundant MeasureLineWidth pre-pass or Substring allocation.
        if (!isVisualLeftAligned && runs.Count == 1)
        {
            SkiaTextMeasurer.TextRun singleRun = runs[0];
            string singleSegment = GetRunSlice(line, singleRun.Start, singleRun.Length);
            bool usePrimary = singleRun.Typeface.Handle == primaryTypeface.Handle;
            StyledFontHandle singleFontHandle = default;
            if (!usePrimary)
            {
                SKTypeface resolvedRunTypeface = ResolveSlantedFallbackTypeface(singleRun.Typeface, singleSegment, style);
                singleFontHandle = AcquireStyledFont(resolvedRunTypeface, primaryFont.Size, style.Slant);
            }

            try
            {
                SKFont activeFont = usePrimary ? primaryFont : singleFontHandle.Font;
                bool useHarfBuzz = SkiaTextMeasurer.RequiresComplexShapingOrMarks(singleSegment, style, _textShaper);
                bool drewSingle = false;
                lineStartX = bounds.Left;
                lineWidth = 0f;

                if (useHarfBuzz)
                {
                    using SkiaHarfBuzzTextShaper.TextBlobLease shapedLease = _textShaper.TryAcquireTextBlob(
                        singleSegment,
                        activeFont,
                        useHarfBuzz: true,
                        letterSpacing: effectiveSpacing,
                        openTypeFeatures: style.OpenTypeFeatures,
                        slant: style.Slant);
                    if (shapedLease.IsValid)
                    {
                        float shapedWidth = SanitizeAdvance(shapedLease.AdvanceWidth);
                        float rawDrawX = ResolveVisualLineStartX(bounds, shapedWidth, style.Alignment, isRtlParagraph);
                        float drawX = canSnapGrid ? SnapToPhysicalPixel(rawDrawX, scaleX, transX) : rawDrawX;
                        _canvas.DrawText(shapedLease.Blob!, drawX, baselineY, _textPaint);
                        lineStartX = drawX;
                        lineWidth = shapedWidth;
                        drewSingle = true;
                    }
                }

                if (!drewSingle)
                {
                    using SkiaHarfBuzzTextShaper.TextBlobLease simpleLease = _textShaper.TryAcquireTextBlob(
                        singleSegment,
                        activeFont,
                        useHarfBuzz: false,
                        letterSpacing: effectiveSpacing,
                        openTypeFeatures: useHarfBuzz ? null : style.OpenTypeFeatures,
                        slant: style.Slant);
                    if (simpleLease.IsValid)
                    {
                        float advanceWidth = SanitizeAdvance(simpleLease.AdvanceWidth);
                        float rawDrawX = ResolveVisualLineStartX(bounds, advanceWidth, style.Alignment, isRtlParagraph);
                        float drawX = canSnapGrid ? SnapToPhysicalPixel(rawDrawX, scaleX, transX) : rawDrawX;
                        _canvas.DrawText(simpleLease.Blob!, drawX, baselineY, _textPaint);
                        lineStartX = drawX;
                        lineWidth = advanceWidth;
                        drewSingle = true;
                    }
                }

                if (!drewSingle)
                {
                    if (!hasLetterSpacing)
                    {
                        SKTextAlign singleAlign = ResolveVisualTextAlign(style.Alignment, isRtlParagraph);
                        float rawAnchorX = singleAlign switch
                        {
                            SKTextAlign.Center => bounds.CenterX,
                            SKTextAlign.Right => bounds.Right,
                            _ => bounds.Left
                        };
                        float anchorX = canSnapGrid ? SnapToPhysicalPixel(rawAnchorX, scaleX, transX) : rawAnchorX;
                        _canvas.DrawText(singleSegment, anchorX, baselineY, singleAlign, activeFont, _textPaint);

                        if (needLineMetrics)
                        {
                            lineWidth = SanitizeAdvance(activeFont.MeasureText(singleSegment));
                            float rawStartX = ResolveVisualLineStartX(bounds, lineWidth, style.Alignment, isRtlParagraph);
                            lineStartX = canSnapGrid ? SnapToPhysicalPixel(rawStartX, scaleX, transX) : rawStartX;
                        }
                    }
                    else
                    {
                        DrawLetterSpacedLine(
                            singleSegment,
                            bounds,
                            baselineY,
                            style.Alignment,
                            isRtlParagraph,
                            style.LetterSpacing,
                            activeFont,
                            canSnapGrid,
                            scaleX,
                            transX,
                            out lineStartX,
                            out lineWidth);
                    }
                }

                return;
            }
            finally
            {
                if (!usePrimary)
                {
                    singleFontHandle.Dispose();
                }
            }
        }

        float rawCursorX = isVisualLeftAligned
            ? bounds.Left
            : ResolveVisualLineStartX(
                bounds,
                _textMeasurer.MeasureLineWidth(line, primaryBaseFont, style),
                style.Alignment,
                isRtlParagraph);
        float startX = canSnapGrid ? SnapToPhysicalPixel(rawCursorX, scaleX, transX) : rawCursorX;
        float cursorX = startX;

        for (int r = 0; r < runs.Count; r++)
        {
            SkiaTextMeasurer.TextRun run = runs[r];
            string segment = GetRunSlice(line, run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            StyledFontHandle runFontHandle = default;
            if (!usePrimary)
            {
                SKTypeface resolvedRunTypeface = ResolveSlantedFallbackTypeface(run.Typeface, segment, style);
                runFontHandle = AcquireStyledFont(resolvedRunTypeface, primaryFont.Size, style.Slant);
            }

            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runFontHandle.Font;
                bool useHarfBuzz = SkiaTextMeasurer.RequiresComplexShapingOrMarks(segment, style, _textShaper);
                bool drewSegment = false;
                bool hasMoreRuns = r + 1 < runs.Count;

                if (useHarfBuzz)
                {
                    using SkiaHarfBuzzTextShaper.TextBlobLease shapedLease = _textShaper.TryAcquireTextBlob(
                        segment,
                        activeFont,
                        useHarfBuzz: true,
                        letterSpacing: effectiveSpacing,
                        openTypeFeatures: style.OpenTypeFeatures,
                        slant: style.Slant);
                    if (shapedLease.IsValid)
                    {
                        _canvas.DrawText(shapedLease.Blob!, cursorX, baselineY, _textPaint);
                        cursorX += SanitizeAdvance(shapedLease.AdvanceWidth);
                        drewSegment = true;
                    }
                }

                if (!drewSegment)
                {
                    using SkiaHarfBuzzTextShaper.TextBlobLease simpleLease = _textShaper.TryAcquireTextBlob(
                        segment,
                        activeFont,
                        useHarfBuzz: false,
                        letterSpacing: effectiveSpacing,
                        openTypeFeatures: useHarfBuzz ? null : style.OpenTypeFeatures,
                        slant: style.Slant);
                    if (simpleLease.IsValid)
                    {
                        _canvas.DrawText(simpleLease.Blob!, cursorX, baselineY, _textPaint);
                        cursorX += SanitizeAdvance(simpleLease.AdvanceWidth);
                        drewSegment = true;
                    }
                }

                if (!drewSegment)
                {
                    if (!hasLetterSpacing)
                    {
                        _canvas.DrawText(segment, cursorX, baselineY, SKTextAlign.Left, activeFont, _textPaint);
                        if (hasMoreRuns || needLineMetrics)
                        {
                            cursorX += SanitizeAdvance(activeFont.MeasureText(segment));
                        }
                    }
                    else
                    {
                        DrawLetterSpacedSegment(segment, cursorX, baselineY, style.LetterSpacing, activeFont, out float advanceWidth);
                        cursorX += advanceWidth;
                    }
                }

                if (hasLetterSpacing && hasMoreRuns)
                {
                    cursorX += style.LetterSpacing;
                }
            }
            finally
            {
                if (!usePrimary)
                {
                    runFontHandle.Dispose();
                }
            }
        }

        lineStartX = startX;
        lineWidth = Math.Max(0f, cursorX - startX);
    }

    private void DrawLetterSpacedLine(
        string line,
        MacRect bounds,
        float baselineY,
        MacTextAlignment alignment,
        bool isRtlParagraph,
        float letterSpacing,
        SKFont font,
        bool canSnapGrid,
        float scaleX,
        float transX,
        out float lineStartX,
        out float lineWidth)
    {
        lineStartX = bounds.Left;
        lineWidth = 0f;

        float[] widths = font.GetGlyphWidths(line);
        if (widths.Length == 0)
        {
            return;
        }

        float totalWidth = SkiaTextMeasurer.ComputeGlyphTotalWidth(widths, letterSpacing);
        float rawStartX = ResolveVisualLineStartX(bounds, totalWidth, alignment, isRtlParagraph);
        float startX = canSnapGrid ? SnapToPhysicalPixel(rawStartX, scaleX, transX) : rawStartX;

        var xPositions = new float[widths.Length];
        float cursor = startX;
        for (int i = 0; i < widths.Length; i++)
        {
            xPositions[i] = cursor;
            cursor += widths[i] + letterSpacing;
        }

        using SKTextBlob? blob = SKTextBlob.CreateHorizontal(line, font, xPositions, baselineY);
        if (blob is not null)
        {
            _canvas.DrawText(blob, 0f, 0f, _textPaint);
        }

        lineStartX = startX;
        lineWidth = totalWidth;
    }

    private readonly struct StyledFontHandle : IDisposable
    {
        private readonly SkiaFontCache.FontLease _baseLease;
        private readonly SKFont? _ownedSkewFont;

        public StyledFontHandle(SkiaFontCache.FontLease baseLease, SKFont? ownedSkewFont)
        {
            _baseLease = baseLease;
            _ownedSkewFont = ownedSkewFont;
        }

        public SKFont Font => _ownedSkewFont ?? _baseLease.Font;
        public SKFont BaseFont => _baseLease.Font;
        public SKFontMetrics Metrics => _baseLease.Metrics;

        public void Dispose()
        {
            _ownedSkewFont?.Dispose();
            _baseLease.Dispose();
        }
    }

    private readonly struct PreparedBiDiSubRun : IDisposable
    {
        public PreparedBiDiSubRun(
            string segment,
            SKFont drawFont,
            StyledFontHandle ownedFontHandle,
            bool ownsFontHandle,
            SkiaHarfBuzzTextShaper.TextBlobLease blobLease,
            float advanceWidth)
        {
            Segment = segment;
            DrawFont = drawFont;
            OwnedFontHandle = ownedFontHandle;
            OwnsFontHandle = ownsFontHandle;
            BlobLease = blobLease;
            AdvanceWidth = advanceWidth;
        }

        public string Segment { get; }
        public SKFont DrawFont { get; }
        public StyledFontHandle OwnedFontHandle { get; }
        public bool OwnsFontHandle { get; }
        public SkiaHarfBuzzTextShaper.TextBlobLease BlobLease { get; }
        public float AdvanceWidth { get; }

        public void Dispose()
        {
            BlobLease.Dispose();
            if (OwnsFontHandle)
            {
                OwnedFontHandle.Dispose();
            }
        }
    }

    private void DrawLetterSpacedSegment(
        string segment,
        float startX,
        float baselineY,
        float letterSpacing,
        SKFont font,
        out float advanceWidth)
    {
        float[] widths = font.GetGlyphWidths(segment);
        if (widths.Length == 0)
        {
            advanceWidth = 0f;
            return;
        }

        var xPositions = new float[widths.Length];
        float cursor = startX;
        for (int i = 0; i < widths.Length; i++)
        {
            xPositions[i] = cursor;
            cursor += widths[i] + letterSpacing;
        }

        advanceWidth = Math.Max(0f, cursor - startX - letterSpacing);

        using SKTextBlob? blob = SKTextBlob.CreateHorizontal(segment, font, xPositions, baselineY);
        if (blob is not null)
        {
            _canvas.DrawText(blob, 0f, 0f, _textPaint);
        }
    }

    private void PopulateShapePath(SKRect skRect, MacCornerRadius radius, bool squircle, SKPath target)
    {
        target.Rewind();
        if (radius.MaxRadius <= GeometryEpsilon)
        {
            target.AddRect(skRect);
            return;
        }

        if (squircle)
        {
            _squircleCache.CopyTranslatedTo(skRect, radius, target);
            return;
        }

        PopulateRoundRect(skRect, radius, _scratchRoundRect);
        target.AddRoundRect(_scratchRoundRect);
    }

    private void AddShapeToPath(SKRect skRect, MacCornerRadius radius, bool squircle, SKPath target)
    {
        if (radius.MaxRadius <= GeometryEpsilon)
        {
            target.AddRect(skRect);
            return;
        }

        if (squircle)
        {
            _squircleCache.AddTranslatedTo(skRect, radius, target);
            return;
        }

        PopulateRoundRect(skRect, radius, _scratchRoundRect);
        target.AddRoundRect(_scratchRoundRect);
    }

    private static CompiledPathSnapshot GetCompiledPathSnapshot(MacVectorPath vectorPath)
    {
        CachedSkPath cached = VectorPathCache.GetValue(vectorPath, CreateCachedSkPathCallback);
        return cached.GetOrCompile(vectorPath);
    }

    private static SKPath BuildSKPath(MacVectorPath vectorPath)
    {
        var path = new SKPath
        {
            FillType = vectorPath.FillRule == MacPathFillRule.EvenOdd
                ? SKPathFillType.EvenOdd
                : SKPathFillType.Winding
        };

        try
        {
            IReadOnlyList<MacPathCommand> commands = vectorPath.Commands;
            for (int i = 0; i < commands.Count; i++)
            {
                MacPathCommand cmd = commands[i];
                switch (cmd.Verb)
                {
                    case MacPathVerb.MoveTo:
                        path.MoveTo(cmd.X1, cmd.Y1);
                        break;
                    case MacPathVerb.LineTo:
                        path.LineTo(cmd.X1, cmd.Y1);
                        break;
                    case MacPathVerb.QuadTo:
                        path.QuadTo(cmd.X1, cmd.Y1, cmd.X2, cmd.Y2);
                        break;
                    case MacPathVerb.CubicTo:
                        path.CubicTo(cmd.X1, cmd.Y1, cmd.X2, cmd.Y2, cmd.X3, cmd.Y3);
                        break;
                    case MacPathVerb.Close:
                        path.Close();
                        break;
                }
            }

            return path;
        }
        catch
        {
            path.Dispose();
            throw;
        }
    }

    private sealed class CompiledPathSnapshot
    {
        private readonly object _boundsLock = new();
        private bool _boundsComputed;
        private SKRect _bounds;

        public CompiledPathSnapshot(int version, SKPath path)
        {
            Version = version;
            Path = path;
        }

        public int Version { get; }
        public SKPath Path { get; }

        public SKRect GetOrComputeBounds()
        {
            if (Volatile.Read(ref _boundsComputed))
            {
                return _bounds;
            }

            lock (_boundsLock)
            {
                if (_boundsComputed)
                {
                    return _bounds;
                }

                SKRect bounds = Path.TightBounds;
                if (bounds.IsEmpty)
                {
                    bounds = Path.Bounds;
                }

                _bounds = bounds;
                Volatile.Write(ref _boundsComputed, true);
                return bounds;
            }
        }

        ~CompiledPathSnapshot()
        {
            try
            {
                Path?.Dispose();
            }
            catch
            {
                // Never throw on the GC finalizer thread during native teardown.
            }
        }
    }

    private sealed class CachedSkPath
    {
        private readonly object _sync = new();
        private CompiledPathSnapshot? _snapshot;

        public CompiledPathSnapshot GetOrCompile(MacVectorPath vectorPath)
        {
            int currentVersion = vectorPath.Version;
            CompiledPathSnapshot? existing = Volatile.Read(ref _snapshot);
            if (existing is not null && existing.Version == currentVersion)
            {
                return existing;
            }

            lock (_sync)
            {
                currentVersion = vectorPath.Version;
                existing = _snapshot;
                if (existing is not null && existing.Version == currentVersion)
                {
                    return existing;
                }

                SKPath compiled = BuildSKPath(vectorPath);
                var updated = new CompiledPathSnapshot(currentVersion, compiled);
                Volatile.Write(ref _snapshot, updated);
                return updated;
            }
        }
    }

    private void PopulateRoundRect(SKRect rect, MacCornerRadius radius, SKRoundRect target)
    {
        if (radius.IsUniform)
        {
            float r = Math.Max(0f, radius.TopLeft);
            target.SetRect(rect, r, r);
        }
        else
        {
            float tl = Math.Max(0f, radius.TopLeft);
            float tr = Math.Max(0f, radius.TopRight);
            float br = Math.Max(0f, radius.BottomRight);
            float bl = Math.Max(0f, radius.BottomLeft);
            _scratchRadii[0] = new SKPoint(tl, tl);
            _scratchRadii[1] = new SKPoint(tr, tr);
            _scratchRadii[2] = new SKPoint(br, br);
            _scratchRadii[3] = new SKPoint(bl, bl);
            target.SetRectRadii(rect, _scratchRadii);
        }
    }

    private static void ResetPaint(SKPaint paint, SKPaintStyle style, bool isAntialias, SKBlendMode blendMode)
    {
        paint.Shader = null;
        paint.ImageFilter = null;
        paint.MaskFilter = null;
        paint.PathEffect = null;
        paint.Style = style;
        paint.IsAntialias = isAntialias;
        paint.BlendMode = blendMode;
    }

    private static MacColor BoostPowerSaverTint(MacColor tint)
    {
        int boosted = (int)Math.Round((tint.A * 1.45f) + 36f);
        int maxAlpha = Math.Max((int)tint.A, 232);
        byte alpha = (byte)MathHelper.Clamp(Math.Max((int)tint.A, boosted), tint.A, maxAlpha);
        return new MacColor(alpha, tint.R, tint.G, tint.B);
    }

    private static MacColor BoostSoftwareBalancedTint(MacColor tint)
    {
        int boosted = (int)Math.Round((tint.A * 1.22f) + 18f);
        int maxAlpha = Math.Max((int)tint.A, 224);
        byte alpha = (byte)MathHelper.Clamp(Math.Max((int)tint.A, boosted), tint.A, maxAlpha);
        return new MacColor(alpha, tint.R, tint.G, tint.B);
    }

    private void DrawSoftwareGlassSheen(SKRect skRect, MacColor tintColor)
    {
        bool isLight = (tintColor.R + tintColor.G + tintColor.B) > 384;
        float sheenHeight = Math.Min(skRect.Height * 0.42f, 44f);
        if (sheenHeight < 2f)
            return;

        // Smooth vertical luminance sheen fading to zero at sheenHeight so software Balanced glass
        // panels preserve top-bevel depth without a visible hard horizontal step line.
        byte topAlpha = isLight ? (byte)34 : (byte)22;
        using SKShader? sheenShader = SKShader.CreateLinearGradient(
            new SKPoint(skRect.Left, skRect.Top),
            new SKPoint(skRect.Left, skRect.Top + sheenHeight),
            new[]
            {
                new SKColor(255, 255, 255, topAlpha),
                new SKColor(255, 255, 255, 0)
            },
            SKShaderTileMode.Clamp);
        if (sheenShader is null)
            return;

        _fillPaint.Color = SKColors.White;
        _fillPaint.ImageFilter = null;
        _fillPaint.MaskFilter = null;
        _fillPaint.Shader = sheenShader;
        try
        {
            _canvas.DrawRect(SKRect.Create(skRect.Left, skRect.Top, skRect.Width, sheenHeight), _fillPaint);
        }
        finally
        {
            _fillPaint.Shader = null;
        }
    }

    private bool TryMapDeviceRectToLocal(SKRectI devClip, out SKRect localClip)
    {
        SKMatrix matrix = _canvas.TotalMatrix;
        if (matrix.TryInvert(out SKMatrix inverse))
        {
            localClip = inverse.MapRect(new SKRect(devClip.Left, devClip.Top, devClip.Right, devClip.Bottom));
            return !localClip.IsEmpty;
        }

        if (_canvas.GetLocalClipBounds(out localClip) && !localClip.IsEmpty)
        {
            return true;
        }

        localClip = SKRect.Empty;
        return false;
    }

    private void PopExitedTransparentLayerScopes()
    {
        if (_transparentLayerLcdScopes is null || _transparentLayerLcdScopes.Count == 0)
        {
            return;
        }

        int currentSaveCount = _canvas.SaveCount;
        while (_transparentLayerLcdScopes.Count > 0 &&
               _transparentLayerLcdScopes.Peek().SaveCountAfterLayer > currentSaveCount)
        {
            TransparentLayerLcdEntry entry = _transparentLayerLcdScopes.Pop();
            entry.Dispose();
        }
    }

    private void ReleaseAllTransparentLayerScopes()
    {
        if (_transparentLayerLcdScopes is null || _transparentLayerLcdScopes.Count == 0)
        {
            return;
        }

        while (_transparentLayerLcdScopes.Count > 0)
        {
            TransparentLayerLcdEntry entry = _transparentLayerLcdScopes.Pop();
            entry.Dispose();
        }
    }

    private static bool IsGrContextAbandonedOrDisposed(GRContext? grContext)
    {
        if (grContext is null)
        {
            return false;
        }

        if (grContext.Handle == IntPtr.Zero)
        {
            return true;
        }

        try
        {
            return grContext.IsAbandoned;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    private struct RunSliceCacheEntry
    {
        public string? Source;
        public int Start;
        public int Length;
        public string? Slice;
    }

    private readonly struct CanvasRectState
    {
        public CanvasRectState(SKCanvas canvas, SKRect rect)
        {
            Canvas = canvas;
            Rect = rect;
        }

        public SKCanvas Canvas { get; }
        public SKRect Rect { get; }
    }

    private readonly struct RoundRectFillState
    {
        public RoundRectFillState(SkiaMacCanvas owner, SKRect rect, MacCornerRadius radius, bool squircle)
        {
            Owner = owner;
            Rect = rect;
            Radius = radius;
            Squircle = squircle;
        }

        public SkiaMacCanvas Owner { get; }
        public SKRect Rect { get; }
        public MacCornerRadius Radius { get; }
        public bool Squircle { get; }
    }

    private readonly struct CanvasPathState
    {
        public CanvasPathState(SKCanvas canvas, SKPath path)
        {
            Canvas = canvas;
            Path = path;
        }

        public SKCanvas Canvas { get; }
        public SKPath Path { get; }
    }

    private readonly struct CanvasStyledPathStrokeState
    {
        public CanvasStyledPathStrokeState(SKCanvas canvas, SKPath path, MacStrokeStyle strokeStyle)
        {
            Canvas = canvas;
            Path = path;
            StrokeStyle = strokeStyle;
        }

        public SKCanvas Canvas { get; }
        public SKPath Path { get; }
        public MacStrokeStyle StrokeStyle { get; }
    }

    private struct TransparentLayerLcdEntry
    {
        private SkiaFontCache.LcdSuppressionScope _scope;

        public TransparentLayerLcdEntry(int saveCountAfterLayer, SkiaFontCache.LcdSuppressionScope scope)
        {
            SaveCountAfterLayer = saveCountAfterLayer;
            _scope = scope;
        }

        public int SaveCountAfterLayer { get; }

        public void Dispose() => _scope.Dispose();
    }

    private static SKRect InsetForStroke(SKRect rect, float strokeWidth)
    {
        float half = strokeWidth * 0.5f;
        float left = rect.Left + half;
        float top = rect.Top + half;
        float right = rect.Right - half;
        float bottom = rect.Bottom - half;
        return right > left && bottom > top
            ? new SKRect(left, top, right, bottom)
            : SKRect.Empty;
    }

    private static MacCornerRadius DeflateCornerRadius(MacCornerRadius radius, float inset) =>
        new(
            Math.Max(0f, radius.TopLeft - inset),
            Math.Max(0f, radius.TopRight - inset),
            Math.Max(0f, radius.BottomRight - inset),
            Math.Max(0f, radius.BottomLeft - inset));

    private static MacCornerRadius AdjustCornerRadius(MacCornerRadius radius, float delta) =>
        new(
            radius.TopLeft > GeometryEpsilon ? Math.Max(0f, radius.TopLeft + delta) : 0f,
            radius.TopRight > GeometryEpsilon ? Math.Max(0f, radius.TopRight + delta) : 0f,
            radius.BottomRight > GeometryEpsilon ? Math.Max(0f, radius.BottomRight + delta) : 0f,
            radius.BottomLeft > GeometryEpsilon ? Math.Max(0f, radius.BottomLeft + delta) : 0f);

    private static float BlurRadiusToSigma(float blurRadius) =>
        blurRadius > 0f && !float.IsNaN(blurRadius) && !float.IsInfinity(blurRadius)
            ? blurRadius * 0.5f
            : 0f;

    private static SKRect ToSKRect(MacRect rect) =>
        SKRect.Create(rect.X, rect.Y, rect.Width, rect.Height);

    private static MacRect ToMacRect(SKRect rect) =>
        new(rect.Left, rect.Top, rect.Width, rect.Height);

    private static SKColor ToSKColor(MacColor color) =>
        new(color.R, color.G, color.B, color.A);

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(SkiaMacCanvas));
        }
    }
}
