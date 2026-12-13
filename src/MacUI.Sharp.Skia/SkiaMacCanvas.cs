using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// SkiaSharp 3.x implementation of <see cref="IMacCanvas"/> engineered for photorealistic Apple macOS
/// rendering across GPU (OpenGL/ANGLE) and CPU Software surfaces on .NET Framework 4.8 through .NET 11.
/// </summary>
public sealed class SkiaMacCanvas : IMacCanvas, IMacCanvasSnapshotProvider, IDisposable
{
    private const float GeometryEpsilon = 0.001f;
    private const float DrawFitTolerance = 0.02f;
    private const int MaxSnapshotDimension = 4096;
    private static readonly SKSamplingOptions HighQualityImageSampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);
    private static readonly SKSamplingOptions FastAnimationSampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    private readonly SKCanvas _canvas;
    private readonly GRContext? _grContext;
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
    private readonly SKPath _scratchPath;
    private readonly SKPath _clipScratchPath;
    private bool _disposed;

    static SkiaMacCanvas()
    {
        SkiaTextMeasurer.EnsureRegistered();
        SkiaHarfBuzzTextShaper.EnsureRegistered();
        SkiaAnimatedImageDecoder.EnsureRegistered();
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

        _scratchPath = new SKPath();
        _clipScratchPath = new SKPath();
    }

    /// <summary>
    /// Gets the underlying <see cref="SKCanvas"/>.
    /// </summary>
    public SKCanvas NativeCanvas => _canvas;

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
        scaleX = MathHelper.Clamp(scaleX, 0.5f, 4f);
        scaleY = MathHelper.Clamp(scaleY, 0.5f, 4f);

        int pixelW = MathHelper.Clamp((int)Math.Ceiling(logicalBounds.Width * scaleX), 1, MaxSnapshotDimension);
        int pixelH = MathHelper.Clamp((int)Math.Ceiling(logicalBounds.Height * scaleY), 1, MaxSnapshotDimension);

        float effectiveScaleX = pixelW / logicalBounds.Width;
        float effectiveScaleY = pixelH / logicalBounds.Height;

        var colorType = _grContext is not null ? SKColorType.Rgba8888 : SKColorType.Bgra8888;
        var info = new SKImageInfo(pixelW, pixelH, colorType, SKAlphaType.Premul);
        using var surfaceProps = new SKSurfaceProperties(SKPixelGeometry.RgbHorizontal);

        SKSurface? offscreen = null;
        GRContext? snapshotGrContext = null;

        try
        {
            if (_grContext is not null)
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

            using (var subMacCanvas = new SkiaMacCanvas(subSkCanvas, _typefaceCache, _imageCache, _squircleCache, snapshotGrContext))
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

        // Protect against drawing a GPU texture belonging to a different GRContext (e.g. after device reset).
        if (skSnap.GrContext is not null && !ReferenceEquals(skSnap.GrContext, _grContext))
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

        public SkiaCanvasSnapshot(SKImage image, MacSize logicalSize, GRContext? grContext)
        {
            _image = image;
            LogicalSize = logicalSize;
            GrContext = grContext;
            PixelWidth = image.Width;
            PixelHeight = image.Height;
        }

        public SKImage Image => _image ?? throw new ObjectDisposedException(nameof(SkiaCanvasSnapshot));
        public GRContext? GrContext { get; }
        public int PixelWidth { get; }
        public int PixelHeight { get; }
        public MacSize LogicalSize { get; }
        public bool IsDisposed => _image is null;

        public void Dispose()
        {
            SKImage? img = System.Threading.Interlocked.Exchange(ref _image, null);
            img?.Dispose();
        }
    }

    public void Save()
    {
        ThrowIfDisposed();
        _canvas.Save();
    }

    public void SaveLayer(float opacity, MacRect? bounds = null)
    {
        ThrowIfDisposed();
        float clamped = float.IsNaN(opacity) || float.IsInfinity(opacity)
            ? 1f
            : MathHelper.Clamp(opacity, 0f, 1f);

        if (clamped >= 0.999f)
        {
            _canvas.Save();
            return;
        }

        byte alpha = (byte)MathHelper.Clamp((int)Math.Round(clamped * 255f), 0, 255);
        _layerPaint.Color = new SKColor(255, 255, 255, alpha);
        if (bounds.HasValue && !bounds.Value.IsEmpty)
            _canvas.SaveLayer(ToSKRect(bounds.Value), _layerPaint);
        else
            _canvas.SaveLayer(_layerPaint);
    }

    public void Restore()
    {
        ThrowIfDisposed();
        _canvas.Restore();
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
            using SKRoundRect rrect = CreateSKRoundRect(skRect, radius);
            _canvas.ClipRoundRect(rrect, SKClipOperation.Intersect, antialias: true);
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

        if (fill is not null && TryConfigureFillPaint(fill, skRect, out SKShader? shader))
        {
            try
            {
                _canvas.DrawRect(skRect, _fillPaint);
            }
            finally
            {
                _fillPaint.Shader = null;
                shader?.Dispose();
            }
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

        if (fill is not null && TryConfigureFillPaint(fill, skRect, out SKShader? shader))
        {
            try
            {
                if (squircle)
                {
                    _squircleCache.CopyTranslatedTo(skRect, radius, _scratchPath);
                    _canvas.DrawPath(_scratchPath, _fillPaint);
                }
                else
                {
                    using SKRoundRect fillRRect = CreateSKRoundRect(skRect, radius);
                    _canvas.DrawRoundRect(fillRRect, _fillPaint);
                }
            }
            finally
            {
                _fillPaint.Shader = null;
                shader?.Dispose();
            }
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
                    using SKRoundRect strokeRRect = CreateSKRoundRect(strokeRect, insetRadius);
                    _canvas.DrawRoundRect(strokeRRect, _strokePaint);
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

        if (fill is not null && TryConfigureFillPaint(fill, skRect, out SKShader? shader))
        {
            try
            {
                _canvas.DrawOval(skRect, _fillPaint);
            }
            finally
            {
                _fillPaint.Shader = null;
                shader?.Dispose();
            }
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

        using SKPath skPath = BuildSKPath(path);
        SKRect bounds = skPath.TightBounds;
        if (bounds.IsEmpty)
        {
            bounds = skPath.Bounds;
        }

        if (fill is not null && TryConfigureFillPaint(fill, bounds, out SKShader? shader))
        {
            try
            {
                _canvas.DrawPath(skPath, _fillPaint);
            }
            finally
            {
                _fillPaint.Shader = null;
                shader?.Dispose();
            }
        }

        if (stroke.HasValue && stroke.Value.A > 0 && strokeWidth > 0f)
        {
            ConfigureStrokePaint(stroke.Value, strokeWidth, roundCap);
            _canvas.DrawPath(skPath, _strokePaint);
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
        float sigma = MathHelper.Clamp(BlurRadiusToSigma(blurStyle.BlurRadius), 0f, 80f);
        bool hasRoundedCorners = radius.MaxRadius > GeometryEpsilon;

        SKRoundRect? clipRoundRect = null;

        try
        {
            if (hasRoundedCorners && !squircle)
            {
                clipRoundRect = CreateSKRoundRect(skRect, radius);
            }

            _canvas.Save();
            try
            {
                if (hasRoundedCorners && squircle)
                {
                    _squircleCache.CopyTranslatedTo(skRect, radius, _clipScratchPath);
                    _canvas.ClipPath(_clipScratchPath, SKClipOperation.Intersect, antialias: true);
                }
                else if (clipRoundRect is not null)
                {
                    _canvas.ClipRoundRect(clipRoundRect, SKClipOperation.Intersect, antialias: true);
                }
                else
                {
                    _canvas.ClipRect(skRect, SKClipOperation.Intersect, antialias: true);
                }

                // 1. Backdrop Gaussian blur layer capturing pixels behind the frosted glass surface.
                bool openedBackdropLayer = false;
                SKImageFilter? backdropFilter = null;
                try
                {
                    if (sigma > 0.01f && skRect.Width >= 1f && skRect.Height >= 1f)
                    {
                        backdropFilter = SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp);
                        if (backdropFilter is not null)
                        {
                            var saveLayerRec = new SKCanvasSaveLayerRec
                            {
                                Bounds = skRect,
                                Backdrop = backdropFilter
                            };
                            _canvas.SaveLayer(in saveLayerRec);
                            openedBackdropLayer = true;
                        }
                    }

                    // 2. Translucent vibrancy tint fill.
                    if (blurStyle.TintColor.A > 0)
                    {
                        _fillPaint.Shader = null;
                        _fillPaint.ImageFilter = null;
                        _fillPaint.Color = ToSKColor(blurStyle.TintColor);
                        _canvas.DrawRect(skRect, _fillPaint);
                    }

                    // 3. Subtle optical etched-glass micro-grain to eliminate flat banding.
                    if (blurStyle.NoiseOpacity > 0.001f && skRect.Width >= 2f && skRect.Height >= 2f)
                    {
                        DrawFrostedGrain(skRect, blurStyle.NoiseOpacity);
                    }

                    // 4. Overhead specular rim reflection curving across the top edge & squircle shoulders.
                    if (blurStyle.TopSpecularHighlight.HasValue && blurStyle.TopSpecularHighlight.Value.A > 0)
                    {
                        DrawTopSpecularRim(skRect, radius, blurStyle, squircle);
                    }
                }
                finally
                {
                    if (openedBackdropLayer)
                    {
                        _canvas.Restore();
                    }

                    backdropFilter?.Dispose();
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
        finally
        {
            clipRoundRect?.Dispose();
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

        using SKFont font = _textMeasurer.CreatePrimaryFont(style, text);
        SKFontMetrics metrics = font.Metrics;
        float lineHeight = SkiaTextMeasurer.ResolveLineHeight(font, style);
        float availableWidth = bounds.Width > 0f ? bounds.Width : float.PositiveInfinity;
        float layoutWidth = !float.IsPositiveInfinity(availableWidth) ? availableWidth + DrawFitTolerance : availableWidth;

        List<string> lines = _textMeasurer.LayoutTextLines(text, font, style, layoutWidth);
        if (lines.Count == 0)
        {
            return;
        }

        // Enforce vertical line budget with ellipsis when wrapping inside a bounded box.
        if (style.WordWrap && bounds.Height > 0f)
        {
            int maxLines = Math.Max(1, (int)Math.Floor((bounds.Height + 0.5f) / lineHeight));
            if (lines.Count > maxLines)
            {
                string lastVisible = lines[maxLines - 1];
                string nextLine = lines[maxLines];
                bool joinWithoutSpace =
                    lastVisible.Length > 0 &&
                    nextLine.Length > 0 &&
                    (SkiaTextMeasurer.IsCjkChar(lastVisible[lastVisible.Length - 1]) ||
                     SkiaTextMeasurer.IsCjkChar(nextLine[0]));
                string overflowTail = joinWithoutSpace ? lastVisible + nextLine : lastVisible + " " + nextLine;
                lines.RemoveRange(maxLines, lines.Count - maxLines);
                if (style.Trimming != MacTextTrimming.None && !float.IsPositiveInfinity(availableWidth))
                {
                    lines[maxLines - 1] = _textMeasurer.TruncateLine(
                        overflowTail,
                        font,
                        style,
                        layoutWidth,
                        style.Trimming);
                }
            }
        }
        else if (!style.WordWrap &&
                 style.Trimming != MacTextTrimming.None &&
                 !float.IsPositiveInfinity(availableWidth))
        {
            for (int i = 0; i < lines.Count; i++)
            {
                lines[i] = _textMeasurer.TruncateLine(lines[i], font, style, layoutWidth, style.Trimming);
            }
        }

        float totalHeight = lines.Count * lineHeight;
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

        bool hasLetterSpacing = Math.Abs(style.LetterSpacing) >= GeometryEpsilon;
        SKTextAlign skAlign = style.Alignment switch
        {
            MacTextAlignment.Center => SKTextAlign.Center,
            MacTextAlignment.End => SKTextAlign.Right,
            _ => SKTextAlign.Left
        };

        bool snapPixels = Core.MacTextMetrics.TextRenderingMode != MacTextRenderingMode.SmoothAntiAlias;
        SKMatrix currentMatrix = _canvas.TotalMatrix;
        bool canSnapGrid = snapPixels &&
                           Math.Abs(currentMatrix.SkewX) < 0.001f &&
                           Math.Abs(currentMatrix.SkewY) < 0.001f &&
                           currentMatrix.ScaleX > 0.5f &&
                           currentMatrix.ScaleY > 0.5f;

        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            if (line.Length == 0)
            {
                continue;
            }

            float rawBaselineY = blockTop + (i * lineHeight) + baselineOffset;
            float baselineY = canSnapGrid ? SnapToPhysicalPixel(rawBaselineY, currentMatrix.ScaleY, currentMatrix.TransY) : rawBaselineY;

            if (_textMeasurer.TryGetFallbackRuns(line, font, style, out List<SkiaTextMeasurer.TextRun>? runs) &&
                runs is not null)
            {
                DrawMultiRunLine(line, runs, bounds, baselineY, style, font, hasLetterSpacing, canSnapGrid, currentMatrix.ScaleX, currentMatrix.TransX);
                continue;
            }

            if (!hasLetterSpacing)
            {
                if (_textShaper.RequiresComplexShaping(line, style))
                {
                    using SKTextBlob? shapedBlob = _textShaper.TryShapeToTextBlob(line, font, out float shapedWidth);
                    if (shapedBlob is not null)
                    {
                        float rawDrawX = style.Alignment switch
                        {
                            MacTextAlignment.Center => bounds.CenterX - (shapedWidth * 0.5f),
                            MacTextAlignment.End => bounds.Right - shapedWidth,
                            _ => bounds.Left
                        };
                        float drawX = canSnapGrid ? SnapToPhysicalPixel(rawDrawX, currentMatrix.ScaleX, currentMatrix.TransX) : rawDrawX;
                        _canvas.DrawText(shapedBlob, drawX, baselineY, _textPaint);
                        continue;
                    }
                }

                float rawAnchorX = style.Alignment switch
                {
                    MacTextAlignment.Center => bounds.CenterX,
                    MacTextAlignment.End => bounds.Right,
                    _ => bounds.Left
                };
                float anchorX = canSnapGrid ? SnapToPhysicalPixel(rawAnchorX, currentMatrix.ScaleX, currentMatrix.TransX) : rawAnchorX;

                _canvas.DrawText(line, anchorX, baselineY, skAlign, font, _textPaint);
            }
            else
            {
                DrawLetterSpacedLine(line, bounds, baselineY, style.Alignment, style.LetterSpacing, font, canSnapGrid, currentMatrix.ScaleX, currentMatrix.TransX);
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

        SKRoundRect? clipRoundRect = null;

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
                        clipRoundRect = CreateSKRoundRect(clipRect, radius);
                        _canvas.ClipRoundRect(clipRoundRect, SKClipOperation.Intersect, antialias: true);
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
            _canvas.DrawImage(skImage, srcRect, targetRect, HighQualityImageSampling, _imagePaint);
        }
        finally
        {
            if (pushedSave)
            {
                _canvas.Restore();
            }

            clipRoundRect?.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _grainPaint.Shader = null;
        _fillPaint.Dispose();
        _strokePaint.Dispose();
        _textPaint.Dispose();
        _imagePaint.Dispose();
        _grainPaint.Dispose();
        _layerPaint.Dispose();
        _scratchPath.Dispose();
        _clipScratchPath.Dispose();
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

        using var shadowPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        if (sigma > 0.001f)
        {
            using SKImageFilter dropShadow = SKImageFilter.CreateDropShadowOnly(
                shadow.OffsetX,
                shadow.OffsetY,
                sigma,
                sigma,
                ToSKColor(shadow.Color));

            shadowPaint.Color = SKColors.Black;
            shadowPaint.ImageFilter = dropShadow;
            DrawShapeWithPaint(shadowRect, shadowRadius, squircle, shadowPaint);
        }
        else
        {
            shadowRect.Offset(shadow.OffsetX, shadow.OffsetY);
            shadowPaint.Color = ToSKColor(shadow.Color);
            DrawShapeWithPaint(shadowRect, shadowRadius, squircle, shadowPaint);
        }
    }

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

        using var invertedPath = new SKPath { FillType = SKPathFillType.EvenOdd };
        invertedPath.AddRect(frameRect);

        if (cutoutRect.Width > GeometryEpsilon && cutoutRect.Height > GeometryEpsilon)
        {
            MacCornerRadius cutoutRadius = DeflateCornerRadius(radius, shadow.Spread);
            AddShapeToPath(cutoutRect, cutoutRadius, squircle, invertedPath);
        }

        using var shadowPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = ToSKColor(shadow.Color)
        };

        SKImageFilter? blurFilter = sigma > 0.001f
            ? SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp)
            : null;

        try
        {
            shadowPaint.ImageFilter = blurFilter;

            _canvas.Save();
            try
            {
                _canvas.ClipPath(_clipScratchPath, SKClipOperation.Intersect, antialias: true);
                _canvas.DrawPath(invertedPath, shadowPaint);
            }
            finally
            {
                _canvas.Restore();
            }
        }
        finally
        {
            blurFilter?.Dispose();
        }
    }

    private void DrawFrostedGrain(SKRect skRect, float noiseOpacity)
    {
        byte alpha = (byte)Math.Round(MathHelper.Clamp(noiseOpacity, 0f, 0.25f) * 255f);
        if (alpha == 0)
        {
            return;
        }

        // Borrow the process-wide cached Perlin noise shader; NEVER dispose it here.
        SKShader? noiseShader = SkiaResourceCaches.GetFrostedGrainShader();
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

            using var washPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
                Shader = washShader
            };

            _canvas.DrawRect(washRect, washPaint);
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

        using var rimPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1f, blurStyle.BorderThickness),
            Shader = rimShader
        };

        MacCornerRadius rimRadius = DeflateCornerRadius(radius, rimInset);
        DrawShapeWithPaint(rimRect, rimRadius, squircle, rimPaint);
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
            using SKRoundRect rrect = CreateSKRoundRect(skRect, radius);
            _canvas.DrawRoundRect(rrect, paint);
        }
    }

    private bool TryConfigureFillPaint(MacBrush brush, SKRect targetBounds, out SKShader? createdShader)
    {
        createdShader = null;
        _fillPaint.ImageFilter = null;
        _fillPaint.Shader = null;

        if (brush is MacSolidBrush solid)
        {
            if (solid.Color.A == 0)
            {
                return false;
            }

            _fillPaint.Color = ToSKColor(solid.Color);
            return true;
        }

        if (brush is MacLinearGradientBrush gradient)
        {
            if (!TryPrepareGradientStops(gradient.Stops, out SKColor[]? colors, out float[]? positions, out MacColor? solidFallback))
            {
                return false;
            }

            if (solidFallback.HasValue)
            {
                if (solidFallback.Value.A == 0)
                {
                    return false;
                }

                _fillPaint.Color = ToSKColor(solidFallback.Value);
                return true;
            }

            SKPoint start = new(
                targetBounds.Left + (gradient.StartPoint.X * targetBounds.Width),
                targetBounds.Top + (gradient.StartPoint.Y * targetBounds.Height));
            SKPoint end = new(
                targetBounds.Left + (gradient.EndPoint.X * targetBounds.Width),
                targetBounds.Top + (gradient.EndPoint.Y * targetBounds.Height));

            if (Math.Abs(end.X - start.X) < GeometryEpsilon && Math.Abs(end.Y - start.Y) < GeometryEpsilon)
            {
                SKColor fallback = colors![colors.Length - 1];
                if (fallback.Alpha == 0)
                {
                    return false;
                }

                _fillPaint.Color = fallback;
                return true;
            }

            createdShader = SKShader.CreateLinearGradient(start, end, colors!, positions!, SKShaderTileMode.Clamp);
            _fillPaint.Color = SKColors.White;
            _fillPaint.Shader = createdShader;
            return createdShader is not null;
        }

        if (brush is MacRadialGradientBrush radial)
        {
            if (!TryPrepareGradientStops(radial.Stops, out SKColor[]? colors, out float[]? positions, out MacColor? solidFallback))
            {
                return false;
            }

            if (solidFallback.HasValue)
            {
                if (solidFallback.Value.A == 0)
                {
                    return false;
                }

                _fillPaint.Color = ToSKColor(solidFallback.Value);
                return true;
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
                SKColor outerFallback = colors![colors.Length - 1];
                if (outerFallback.Alpha == 0)
                {
                    return false;
                }

                _fillPaint.Color = outerFallback;
                return true;
            }

            if (Math.Abs(width - height) <= GeometryEpsilon)
            {
                var center = new SKPoint(
                    targetBounds.Left + (radial.Center.X * width),
                    targetBounds.Top + (radial.Center.Y * height));
                float pixelRadius = normalizedRadius * width;
                createdShader = SKShader.CreateRadialGradient(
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
                createdShader = SKShader.CreateRadialGradient(
                    new SKPoint(radial.Center.X, radial.Center.Y),
                    normalizedRadius,
                    colors!,
                    positions!,
                    SKShaderTileMode.Clamp,
                    localMatrix);
            }

            _fillPaint.Color = SKColors.White;
            _fillPaint.Shader = createdShader;
            return createdShader is not null;
        }

        return false;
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
        _strokePaint.Color = ToSKColor(color);
        _strokePaint.StrokeWidth = strokeWidth;
        _strokePaint.StrokeCap = roundCap ? SKStrokeCap.Round : SKStrokeCap.Butt;
        _strokePaint.StrokeJoin = roundCap ? SKStrokeJoin.Round : SKStrokeJoin.Miter;
    }

    private static float SnapToPhysicalPixel(float dipValue, float dpiScale, float translationPx)
    {
        if (dpiScale <= 0f || float.IsNaN(dpiScale) || float.IsInfinity(dpiScale))
        {
            return dipValue;
        }

        double physical = (dipValue * (double)dpiScale) + translationPx;
        return (float)((Math.Round(physical) - translationPx) / dpiScale);
    }

    private void DrawMultiRunLine(
        string line,
        List<SkiaTextMeasurer.TextRun> runs,
        MacRect bounds,
        float baselineY,
        MacTextStyle style,
        SKFont primaryFont,
        bool hasLetterSpacing,
        bool canSnapGrid,
        float scaleX,
        float transX)
    {
        float totalWidth = _textMeasurer.MeasureLineWidth(line, primaryFont, style);
        float rawCursorX = style.Alignment switch
        {
            MacTextAlignment.Center => bounds.CenterX - (totalWidth * 0.5f),
            MacTextAlignment.End => bounds.Right - totalWidth,
            _ => bounds.Left
        };
        float cursorX = canSnapGrid ? SnapToPhysicalPixel(rawCursorX, scaleX, transX) : rawCursorX;

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        for (int r = 0; r < runs.Count; r++)
        {
            SkiaTextMeasurer.TextRun run = runs[r];
            string segment = line.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            SKFont? ownedRunFont = usePrimary ? null : SkiaTextMeasurer.CreateFont(run.Typeface, primaryFont.Size);
            try
            {
                SKFont activeFont = ownedRunFont ?? primaryFont;
                if (!hasLetterSpacing)
                {
                    if (_textShaper.RequiresComplexShaping(segment, style))
                    {
                        using SKTextBlob? shapedBlob = _textShaper.TryShapeToTextBlob(segment, activeFont, out float shapedWidth);
                        if (shapedBlob is not null)
                        {
                            _canvas.DrawText(shapedBlob, cursorX, baselineY, _textPaint);
                            cursorX += shapedWidth;
                            continue;
                        }
                    }

                    _canvas.DrawText(segment, cursorX, baselineY, SKTextAlign.Left, activeFont, _textPaint);
                    cursorX += activeFont.MeasureText(segment);
                }
                else
                {
                    DrawLetterSpacedSegment(segment, cursorX, baselineY, style.LetterSpacing, activeFont, out float advanceWidth);
                    cursorX += advanceWidth;
                    if (r + 1 < runs.Count)
                    {
                        cursorX += style.LetterSpacing;
                    }
                }
            }
            finally
            {
                ownedRunFont?.Dispose();
            }
        }
    }

    private void DrawLetterSpacedLine(
        string line,
        MacRect bounds,
        float baselineY,
        MacTextAlignment alignment,
        float letterSpacing,
        SKFont font,
        bool canSnapGrid,
        float scaleX,
        float transX)
    {
        float[] widths = font.GetGlyphWidths(line);
        if (widths.Length == 0)
        {
            return;
        }

        float totalWidth = SkiaTextMeasurer.ComputeGlyphTotalWidth(widths, letterSpacing);
        float rawStartX = alignment switch
        {
            MacTextAlignment.Center => bounds.CenterX - (totalWidth * 0.5f),
            MacTextAlignment.End => bounds.Right - totalWidth,
            _ => bounds.Left
        };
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

        using SKRoundRect rrect = CreateSKRoundRect(skRect, radius);
        target.AddRoundRect(rrect);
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

        using SKRoundRect rrect = CreateSKRoundRect(skRect, radius);
        target.AddRoundRect(rrect);
    }

    private static SKPath BuildSKPath(MacVectorPath vectorPath)
    {
        var path = new SKPath();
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

    private static SKRoundRect CreateSKRoundRect(SKRect rect, MacCornerRadius radius)
    {
        var rrect = new SKRoundRect();
        if (radius.IsUniform)
        {
            float r = Math.Max(0f, radius.TopLeft);
            rrect.SetRect(rect, r, r);
        }
        else
        {
            rrect.SetRectRadii(
                rect,
                new[]
                {
                    new SKPoint(Math.Max(0f, radius.TopLeft), Math.Max(0f, radius.TopLeft)),
                    new SKPoint(Math.Max(0f, radius.TopRight), Math.Max(0f, radius.TopRight)),
                    new SKPoint(Math.Max(0f, radius.BottomRight), Math.Max(0f, radius.BottomRight)),
                    new SKPoint(Math.Max(0f, radius.BottomLeft), Math.Max(0f, radius.BottomLeft))
                });
        }

        return rrect;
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
