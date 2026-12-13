using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Design;

/// <summary>
/// Represents an adaptive macOS color pair that resolves cleanly for Light and Dark appearances.
/// </summary>
public readonly record struct MacDynamicColor(MacColor Light, MacColor Dark)
{
    /// <summary>
    /// Creates a dynamic color with identical Light and Dark values.
    /// </summary>
    public static MacDynamicColor Uniform(MacColor color) => new(color, color);

    /// <summary>
    /// Creates a dynamic color from #RRGGBB or #AARRGGBB hex strings.
    /// </summary>
    public static MacDynamicColor FromHex(string lightHex, string darkHex) =>
        new(MacColor.FromHex(lightHex), MacColor.FromHex(darkHex));

    /// <summary>
    /// Resolves this dynamic color for the requested darkness flag.
    /// </summary>
    public MacColor Resolve(bool isDark) => isDark ? Dark : Light;

    /// <summary>
    /// Resolves this dynamic color for the specified <see cref="MacThemeMode"/>.
    /// </summary>
    public MacColor Resolve(MacThemeMode mode) => mode == MacThemeMode.Dark ? Dark : Light;

    /// <summary>
    /// Returns a copy of this dynamic color with the specified opacity applied to both appearances.
    /// </summary>
    public MacDynamicColor WithOpacity(double opacity) =>
        new(Light.WithOpacity(opacity), Dark.WithOpacity(opacity));

    /// <summary>
    /// Returns a copy of this dynamic color with distinct Light and Dark opacities.
    /// </summary>
    public MacDynamicColor WithOpacity(double lightOpacity, double darkOpacity) =>
        new(Light.WithOpacity(lightOpacity), Dark.WithOpacity(darkOpacity));
}
