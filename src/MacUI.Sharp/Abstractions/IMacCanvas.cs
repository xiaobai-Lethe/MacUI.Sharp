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
