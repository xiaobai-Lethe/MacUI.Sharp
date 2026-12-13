using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Built-in SF Symbols-inspired geometric vector icon identifiers for MacUI.Sharp controls.
/// </summary>
public enum MacIconGlyph
{
    None = 0,
    Overview,
    Sparkles,
    Sliders,
    Layers,
    Bell,
    Search,
    Sun,
    Moon,
    Settings,
    Folder,
    Check,
    Close,
    Plus,
    Minus,
    ChevronRight,
    Info,
    Warning,
    Shield,
    Palette
}

/// <summary>
/// Builds crisp, resolution-independent <see cref="MacVectorPath"/> geometries for <see cref="MacIconGlyph"/>
/// scaled cleanly to fit any target <see cref="MacRect"/>.
/// </summary>
public static class MacGlyphPaths
{
    private const float ViewBox = 24f;
    private const float Kappa = 0.55228475f;

    /// <summary>
    /// Creates a vector path for <paramref name="glyph"/> centered and scaled proportionally into <paramref name="bounds"/>.
    /// </summary>
    public static MacVectorPath CreatePath(MacIconGlyph glyph, MacRect bounds)
    {
        var path = new MacVectorPath();
        if (glyph == MacIconGlyph.None || bounds.IsEmpty)
            return path;

        float size = Math.Min(bounds.Width, bounds.Height);
        float scale = size / ViewBox;
        float ox = bounds.X + (bounds.Width - size) * 0.5f;
        float oy = bounds.Y + (bounds.Height - size) * 0.5f;

        float X(float v) => ox + v * scale;
        float Y(float v) => oy + v * scale;

        void AddCircle(float cx, float cy, float r)
        {
            float k = r * Kappa;
            path.MoveTo(X(cx + r), Y(cy));
            path.CubicTo(X(cx + r), Y(cy + k), X(cx + k), Y(cy + r), X(cx), Y(cy + r));
            path.CubicTo(X(cx - k), Y(cy + r), X(cx - r), Y(cy + k), X(cx - r), Y(cy));
            path.CubicTo(X(cx - r), Y(cy - k), X(cx - k), Y(cy - r), X(cx), Y(cy - r));
            path.CubicTo(X(cx + k), Y(cy - r), X(cx + r), Y(cy - k), X(cx + r), Y(cy));
            path.Close();
        }

        void AddRoundedRect(float x, float y, float w, float h, float r)
        {
            float cr = Math.Min(r, Math.Min(w, h) * 0.5f);
            float k = cr * Kappa;
            path.MoveTo(X(x + cr), Y(y));
            path.LineTo(X(x + w - cr), Y(y));
            path.CubicTo(X(x + w - cr + k), Y(y), X(x + w), Y(y + cr - k), X(x + w), Y(y + cr));
            path.LineTo(X(x + w), Y(y + h - cr));
            path.CubicTo(X(x + w), Y(y + h - cr + k), X(x + w - cr + k), Y(y + h), X(x + w - cr), Y(y + h));
            path.LineTo(X(x + cr), Y(y + h));
            path.CubicTo(X(x + cr - k), Y(y + h), X(x), Y(y + h - cr + k), X(x), Y(y + h - cr));
            path.LineTo(X(x), Y(y + cr));
            path.CubicTo(X(x), Y(y + cr - k), X(x + cr - k), Y(y), X(x + cr), Y(y));
            path.Close();
        }

        switch (glyph)
        {
            case MacIconGlyph.Overview:
                AddRoundedRect(3.2f, 3.2f, 7.6f, 7.6f, 2f);
                AddRoundedRect(13.2f, 3.2f, 7.6f, 7.6f, 2f);
                AddRoundedRect(3.2f, 13.2f, 7.6f, 7.6f, 2f);
                AddRoundedRect(13.2f, 13.2f, 7.6f, 7.6f, 2f);
                break;

            case MacIconGlyph.Sparkles:
                // Primary 4-point Apple star
                path.MoveTo(X(10.5f), Y(2.5f));
                path.QuadTo(X(11.3f), Y(9.7f), X(18.5f), Y(10.5f));
                path.QuadTo(X(11.3f), Y(11.3f), X(10.5f), Y(18.5f));
                path.QuadTo(X(9.7f), Y(11.3f), X(2.5f), Y(10.5f));
                path.QuadTo(X(9.7f), Y(9.7f), X(10.5f), Y(2.5f));
                path.Close();
                // Secondary small sparkle
                path.MoveTo(X(18.5f), Y(14.5f));
                path.QuadTo(X(18.9f), Y(17.6f), X(21.8f), Y(18f));
                path.QuadTo(X(18.9f), Y(18.4f), X(18.5f), Y(21.5f));
                path.QuadTo(X(18.1f), Y(18.4f), X(15.2f), Y(18f));
                path.QuadTo(X(18.1f), Y(17.6f), X(18.5f), Y(14.5f));
                path.Close();
                break;

            case MacIconGlyph.Sliders:
                // Top slider
                path.MoveTo(X(3f), Y(6f));
                path.LineTo(X(7f), Y(6f));
                path.MoveTo(X(11f), Y(6f));
                path.LineTo(X(21f), Y(6f));
                AddCircle(9f, 6f, 2f);
                // Middle slider
                path.MoveTo(X(3f), Y(12f));
                path.LineTo(X(13.5f), Y(12f));
                path.MoveTo(X(17.5f), Y(12f));
                path.LineTo(X(21f), Y(12f));
                AddCircle(15.5f, 12f, 2f);
                // Bottom slider
                path.MoveTo(X(3f), Y(18f));
                path.LineTo(X(8.5f), Y(18f));
                path.MoveTo(X(12.5f), Y(18f));
                path.LineTo(X(21f), Y(18f));
                AddCircle(10.5f, 18f, 2f);
                break;

            case MacIconGlyph.Layers:
                // Top diamond
                path.MoveTo(X(12f), Y(3.2f));
                path.LineTo(X(21f), Y(8.2f));
                path.LineTo(X(12f), Y(13.2f));
                path.LineTo(X(3f), Y(8.2f));
                path.Close();
                // Middle layer
                path.MoveTo(X(3f), Y(12.2f));
                path.LineTo(X(12f), Y(17.2f));
                path.LineTo(X(21f), Y(12.2f));
                // Bottom layer
                path.MoveTo(X(3f), Y(16.2f));
                path.LineTo(X(12f), Y(21.2f));
                path.LineTo(X(21f), Y(16.2f));
                break;

            case MacIconGlyph.Bell:
                path.MoveTo(X(18f), Y(9.5f));
                path.CubicTo(X(18f), Y(6f), X(15.3f), Y(3.5f), X(12f), Y(3.5f));
                path.CubicTo(X(8.7f), Y(3.5f), X(6f), Y(6f), X(6f), Y(9.5f));
                path.CubicTo(X(6f), Y(14.5f), X(4f), Y(16.5f), X(3.5f), Y(17.5f));
                path.LineTo(X(20.5f), Y(17.5f));
                path.CubicTo(X(20f), Y(16.5f), X(18f), Y(14.5f), X(18f), Y(9.5f));
                path.Close();
                // Clapper
                path.MoveTo(X(9.8f), Y(19.6f));
                path.QuadTo(X(12f), Y(21.8f), X(14.2f), Y(19.6f));
                break;

            case MacIconGlyph.Search:
                AddCircle(10.5f, 10.5f, 6.5f);
                path.MoveTo(X(15.3f), Y(15.3f));
                path.LineTo(X(20.5f), Y(20.5f));
                break;

            case MacIconGlyph.Sun:
                AddCircle(12f, 12f, 4.2f);
                for (int i = 0; i < 8; i++)
                {
                    double angle = i * (Math.PI / 4.0);
                    float cos = (float)Math.Cos(angle);
                    float sin = (float)Math.Sin(angle);
                    path.MoveTo(X(12f + cos * 6.8f), Y(12f + sin * 6.8f));
                    path.LineTo(X(12f + cos * 9.6f), Y(12f + sin * 9.6f));
                }
                break;

            case MacIconGlyph.Moon:
                path.MoveTo(X(19.8f), Y(14.8f));
                path.CubicTo(X(18.6f), Y(18.2f), X(15.4f), Y(20.5f), X(11.7f), Y(20.5f));
                path.CubicTo(X(7f), Y(20.5f), X(3.3f), Y(16.8f), X(3.3f), Y(12.1f));
                path.CubicTo(X(3.3f), Y(8.2f), X(5.9f), Y(4.9f), X(9.5f), Y(3.9f));
                path.CubicTo(X(8.6f), Y(7.8f), X(10.8f), Y(12.1f), X(14.7f), Y(13.8f));
                path.CubicTo(X(16.4f), Y(14.6f), X(18.2f), Y(14.9f), X(19.8f), Y(14.8f));
                path.Close();
                break;

            case MacIconGlyph.Settings:
                AddCircle(12f, 12f, 3.2f);
                // 8-tooth gear perimeter
                const int teeth = 8;
                for (int i = 0; i < teeth; i++)
                {
                    double a0 = (i * 2.0 * Math.PI / teeth) - 0.22;
                    double a1 = (i * 2.0 * Math.PI / teeth) + 0.22;
                    double a2 = ((i + 0.5) * 2.0 * Math.PI / teeth) - 0.16;
                    double a3 = ((i + 0.5) * 2.0 * Math.PI / teeth) + 0.16;

                    float p0x = 12f + (float)Math.Cos(a0) * 9.2f;
                    float p0y = 12f + (float)Math.Sin(a0) * 9.2f;
                    float p1x = 12f + (float)Math.Cos(a1) * 9.2f;
                    float p1y = 12f + (float)Math.Sin(a1) * 9.2f;
                    float p2x = 12f + (float)Math.Cos(a2) * 6.8f;
                    float p2y = 12f + (float)Math.Sin(a2) * 6.8f;
                    float p3x = 12f + (float)Math.Cos(a3) * 6.8f;
                    float p3y = 12f + (float)Math.Sin(a3) * 6.8f;

                    if (i == 0) path.MoveTo(X(p0x), Y(p0y));
                    else path.LineTo(X(p0x), Y(p0y));
                    path.LineTo(X(p1x), Y(p1y));
                    path.LineTo(X(p2x), Y(p2y));
                    path.LineTo(X(p3x), Y(p3y));
                }
                path.Close();
                break;

            case MacIconGlyph.Folder:
                path.MoveTo(X(3f), Y(7.2f));
                path.CubicTo(X(3f), Y(5.8f), X(4.1f), Y(4.8f), X(5.5f), Y(4.8f));
                path.LineTo(X(9.2f), Y(4.8f));
                path.LineTo(X(11.3f), Y(7.2f));
                path.LineTo(X(18.5f), Y(7.2f));
                path.CubicTo(X(19.9f), Y(7.2f), X(21f), Y(8.3f), X(21f), Y(9.7f));
                path.LineTo(X(21f), Y(17.5f));
                path.CubicTo(X(21f), Y(18.9f), X(19.9f), Y(20f), X(18.5f), Y(20f));
                path.LineTo(X(5.5f), Y(20f));
                path.CubicTo(X(4.1f), Y(20f), X(3f), Y(18.9f), X(3f), Y(17.5f));
                path.Close();
                break;

            case MacIconGlyph.Check:
                path.MoveTo(X(4.8f), Y(12.6f));
                path.LineTo(X(9.6f), Y(17.4f));
                path.LineTo(X(19.4f), Y(6.8f));
                break;

            case MacIconGlyph.Close:
                path.MoveTo(X(6f), Y(6f));
                path.LineTo(X(18f), Y(18f));
                path.MoveTo(X(18f), Y(6f));
                path.LineTo(X(6f), Y(18f));
                break;

            case MacIconGlyph.Plus:
                path.MoveTo(X(12f), Y(5f));
                path.LineTo(X(12f), Y(19f));
                path.MoveTo(X(5f), Y(12f));
                path.LineTo(X(19f), Y(12f));
                break;

            case MacIconGlyph.Minus:
                path.MoveTo(X(5f), Y(12f));
                path.LineTo(X(19f), Y(12f));
                break;

            case MacIconGlyph.ChevronRight:
                path.MoveTo(X(9f), Y(5.5f));
                path.LineTo(X(15.5f), Y(12f));
                path.LineTo(X(9f), Y(18.5f));
                break;

            case MacIconGlyph.Info:
                AddCircle(12f, 12f, 9f);
                path.MoveTo(X(12f), Y(10.8f));
                path.LineTo(X(12f), Y(16.6f));
                AddCircle(12f, 7.6f, 0.7f);
                break;

            case MacIconGlyph.Warning:
                path.MoveTo(X(10.6f), Y(4.4f));
                path.CubicTo(X(11.3f), Y(3.2f), X(12.7f), Y(3.2f), X(13.4f), Y(4.4f));
                path.LineTo(X(20.8f), Y(17.6f));
                path.CubicTo(X(21.4f), Y(18.8f), X(20.6f), Y(20.2f), X(19.3f), Y(20.2f));
                path.LineTo(X(4.7f), Y(20.2f));
                path.CubicTo(X(3.4f), Y(20.2f), X(2.6f), Y(18.8f), X(3.2f), Y(17.6f));
                path.Close();
                path.MoveTo(X(12f), Y(9.2f));
                path.LineTo(X(12f), Y(14.2f));
                AddCircle(12f, 17f, 0.7f);
                break;

            case MacIconGlyph.Shield:
                path.MoveTo(X(12f), Y(2.8f));
                path.LineTo(X(19.5f), Y(5.8f));
                path.LineTo(X(19.5f), Y(11.8f));
                path.CubicTo(X(19.5f), Y(16.6f), X(16.2f), Y(19.8f), X(12f), Y(21.4f));
                path.CubicTo(X(7.8f), Y(19.8f), X(4.5f), Y(16.6f), X(4.5f), Y(11.8f));
                path.LineTo(X(4.5f), Y(5.8f));
                path.Close();
                break;

            case MacIconGlyph.Palette:
                // Artist palette contour with thumb notch
                path.MoveTo(X(12f), Y(3f));
                path.CubicTo(X(6.9f), Y(3f), X(3f), Y(6.9f), X(3f), Y(12f));
                path.CubicTo(X(3f), Y(17.1f), X(6.9f), Y(21f), X(12f), Y(21f));
                path.CubicTo(X(13.8f), Y(21f), X(14.8f), Y(19.7f), X(14.4f), Y(18.2f));
                path.CubicTo(X(14.1f), Y(17.1f), X(14.9f), Y(16f), X(16.1f), Y(16f));
                path.LineTo(X(18.1f), Y(16f));
                path.CubicTo(X(19.9f), Y(16f), X(21f), Y(14.4f), X(21f), Y(12.2f));
                path.CubicTo(X(21f), Y(6.8f), X(17.1f), Y(3f), X(12f), Y(3f));
                path.Close();
                AddCircle(7.8f, 10.2f, 1.1f);
                AddCircle(10.8f, 7.2f, 1.1f);
                AddCircle(15.2f, 7.8f, 1.1f);
                AddCircle(17.2f, 11.4f, 1.1f);
                break;
        }

        return path;
    }

    /// <summary>
    /// Draws a crisp stroked SF-style glyph directly onto <paramref name="canvas"/>.
    /// </summary>
    public static void DrawGlyph(
        IMacCanvas canvas,
        MacIconGlyph glyph,
        MacRect bounds,
        MacColor color,
        float strokeWidth = 1.65f)
    {
        if (glyph == MacIconGlyph.None || bounds.IsEmpty)
            return;

        MacVectorPath path = CreatePath(glyph, bounds);
        canvas.DrawPath(path, fill: null, stroke: color, strokeWidth: strokeWidth, roundCap: true);
    }
}
