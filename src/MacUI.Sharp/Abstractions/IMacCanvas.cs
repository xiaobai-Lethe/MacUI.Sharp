using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Abstractions;

/// <summary>
/// Renderer-agnostic 2D drawing surface abstraction used by all MacUI.Sharp controls.
/// Implementations include SkiaMacCanvas (GPU &amp; Software) and RecordingCanvas (unit tests).
/// </summary>
public interface IMacCanvas
{
    void Save();
    /// <summary>
    /// Pushes an offscreen compositing layer with the specified group <paramref name="opacity"/> (<c>0..1</c>)
    /// and optional <paramref name="bounds"/> hint, paired with <see cref="Restore"/>.
    /// Used for GPU-accelerated cross-fades, page transitions, and animated overlays.
    /// </summary>
    void SaveLayer(float opacity, MacRect? bounds = null);
    void Restore();

    void Translate(float dx, float dy);
    void Scale(float sx, float sy);
    void Rotate(float degrees, float cx = 0f, float cy = 0f);

    void ClipRect(MacRect rect);
    void ClipRoundRect(MacRect rect, MacCornerRadius radius, bool squircle = true);

    void Clear(MacColor color);

    void DrawRect(MacRect rect, MacBrush? fill, MacColor? stroke = null, float strokeWidth = 1f);

    void DrawRoundRect(
        MacRect rect,
        MacCornerRadius radius,
        MacBrush? fill,
        MacColor? stroke = null,
        float strokeWidth = 1f,
        bool squircle = true);

    void DrawEllipse(MacRect bounds, MacBrush? fill, MacColor? stroke = null, float strokeWidth = 1f);

    void DrawLine(MacPoint start, MacPoint end, MacColor color, float strokeWidth = 1f, bool roundCap = true);

    void DrawPath(
        MacVectorPath path,
        MacBrush? fill,
        MacColor? stroke = null,
        float strokeWidth = 1f,
        bool roundCap = true);

    void DrawShadow(MacRect rect, MacCornerRadius radius, MacBoxShadow shadow, bool squircle = true);

    void DrawBackdropBlur(
        MacRect rect,
        MacCornerRadius radius,
        MacBackdropBlurStyle blurStyle,
        bool squircle = true);

    MacSize MeasureText(string text, MacTextStyle style, float maxWidth = float.PositiveInfinity);

    void DrawText(string text, MacRect bounds, MacTextStyle style);

    void DrawImage(
        MacImageSource image,
        MacRect destRect,
        MacImageStretch stretch = MacImageStretch.Uniform,
        float opacity = 1f,
        MacCornerRadius? clipRadius = null,
        bool squircle = true);
}

/// <summary>
/// Represents a cached offscreen GPU or raster texture snapshot captured from an <see cref="IMacCanvasSnapshotProvider"/>
/// so animated page and tab transitions composite at 60-240 fps without re-rendering full Liquid Glass subtrees.
/// </summary>
public interface IMacCanvasSnapshot : IDisposable
{
    int PixelWidth { get; }
    int PixelHeight { get; }
    MacSize LogicalSize { get; }
}

/// <summary>
/// Optional capability interface implemented by hardware/software <see cref="IMacCanvas"/> implementations
/// (such as <c>SkiaMacCanvas</c>) enabling single-capture, multi-frame GPU-textured transition compositing.
/// </summary>
public interface IMacCanvasSnapshotProvider
{
    /// <summary>
    /// Captures the drawing commands emitted by <paramref name="renderAction"/> within <paramref name="logicalBounds"/>
    /// into a reusable HiDPI-matched offscreen GPU or raster snapshot. Returns <see langword="null"/> if capture is
    /// unavailable for the current surface or bounds.
    /// </summary>
    IMacCanvasSnapshot? CaptureSnapshot(MacRect logicalBounds, Action<IMacCanvas> renderAction);

    /// <summary>
    /// Composites a previously captured <paramref name="snapshot"/> into <paramref name="destinationRect"/>
    /// with the specified <paramref name="opacity"/> (<c>0..1</c>) using fast hardware bilinear filtering.
    /// Returns <see langword="false"/> if the snapshot is no longer compatible with this canvas context.
    /// </summary>
    bool TryDrawSnapshot(IMacCanvasSnapshot snapshot, MacRect destinationRect, float opacity = 1f);
}

/// <summary>
/// Optional capability interface implemented by vector-capable <see cref="IMacCanvas"/> implementations
/// (such as <c>SkiaMacCanvas</c> and <c>RecordingCanvas</c>) for arbitrary path clipping, dashed/gradient
/// strokes, affine matrix concatenation, and blend-mode layer compositing.
/// </summary>
public interface IMacVectorCanvas
{
    /// <summary>
    /// Intersects the active clip region with an arbitrary vector <paramref name="path"/> (honoring <see cref="MacVectorPath.FillRule"/>).
    /// </summary>
    void ClipPath(MacVectorPath path);

    /// <summary>
    /// Renders <paramref name="path"/> with an optional fill brush and full <see cref="MacStrokeStyle"/>
    /// (supporting stroke cap, join, miter limit, dash patterns, and gradient stroke brushes).
    /// </summary>
    void DrawPath(MacVectorPath path, MacBrush? fill, MacStrokeStyle? strokeStyle);

    /// <summary>
    /// Concatenates a full 2D affine matrix onto the active canvas transform stack.
    /// </summary>
    void ConcatMatrix(MacMatrix2D matrix);

    /// <summary>
    /// Pushes an offscreen compositing layer with the specified group <paramref name="opacity"/> and
    /// <paramref name="blendMode"/>, paired with <see cref="IMacCanvas.Restore"/>.
    /// </summary>
    void SaveLayer(float opacity, MacBlendMode blendMode, MacRect? bounds = null);
}
