using MacUI.Sharp.Design;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Theme;

/// <summary>
/// Authentic Apple macOS Human Interface Guidelines (HIG) semantic and system palette colors
/// for Light and Dark appearances.
/// </summary>
public static class MacSystemColors
{
    // --- Semantic Label Hierarchy (NSColor.*LabelColor) ---

    public static readonly MacDynamicColor Label = new(
        MacColor.FromRgba(0, 0, 0, 0.85),
        MacColor.FromRgba(255, 255, 255, 0.85));

    public static readonly MacDynamicColor SecondaryLabel = new(
        MacColor.FromRgba(0, 0, 0, 0.50),
        MacColor.FromRgba(255, 255, 255, 0.55));

    public static readonly MacDynamicColor TertiaryLabel = new(
        MacColor.FromRgba(0, 0, 0, 0.26),
        MacColor.FromRgba(255, 255, 255, 0.26));

    public static readonly MacDynamicColor QuaternaryLabel = new(
        MacColor.FromRgba(0, 0, 0, 0.10),
        MacColor.FromRgba(255, 255, 255, 0.10));

    // --- Semantic Surfaces & Chrome ---

    public static readonly MacDynamicColor WindowBackground = MacDynamicColor.FromHex("#ECECEC", "#1E1E1E");

    public static readonly MacDynamicColor UnderPageBackground = MacDynamicColor.FromHex("#E6E6E6", "#282828");

    public static readonly MacDynamicColor ControlBackground = MacDynamicColor.FromHex("#FFFFFF", "#3A3A3C");

    public static readonly MacDynamicColor SidebarBackground = MacDynamicColor.FromHex("#F3F3F5", "#242426");

    public static readonly MacDynamicColor TitleBarBackground = MacDynamicColor.FromHex("#F6F6F6", "#28282A");

    public static readonly MacDynamicColor CardBackground = MacDynamicColor.FromHex("#FFFFFF", "#2B2B2D");

    public static readonly MacDynamicColor InputBackground = MacDynamicColor.FromHex("#FFFFFF", "#252527");

    // --- Separators & Hairline Borders ---

    public static readonly MacDynamicColor Separator = new(
        MacColor.FromRgba(0, 0, 0, 0.10),
        MacColor.FromRgba(255, 255, 255, 0.12));

    public static readonly MacDynamicColor ControlBorderHigh = new(
        MacColor.FromArgb(0x4A, 0, 0, 0),
        MacColor.FromArgb(0x4A, 255, 255, 255));

    public static readonly MacDynamicColor ControlBorderMid = new(
        MacColor.FromArgb(0x29, 0, 0, 0),
        MacColor.FromArgb(0x33, 255, 255, 255));

    public static readonly MacDynamicColor ControlBorderLow = new(
        MacColor.FromArgb(0x14, 0, 0, 0),
        MacColor.FromArgb(0x14, 255, 255, 255));

    // --- Links ---

    public static readonly MacDynamicColor Link = MacDynamicColor.FromHex("#0068DA", "#419CFF");

    // --- Apple HIG System Palette ---

    public static readonly MacDynamicColor SystemRed = MacDynamicColor.FromHex("#FF3B30", "#FF453A");

    public static readonly MacDynamicColor SystemOrange = MacDynamicColor.FromHex("#FF9500", "#FF9F0A");

    public static readonly MacDynamicColor SystemYellow = MacDynamicColor.FromHex("#FFCC00", "#FFD60A");

    public static readonly MacDynamicColor SystemGreen = MacDynamicColor.FromHex("#34C759", "#30D158");

    public static readonly MacDynamicColor SystemTeal = MacDynamicColor.FromHex("#55BEF0", "#5AC8F5");

    public static readonly MacDynamicColor SystemBlue = MacDynamicColor.FromHex("#007AFF", "#0A84FF");

    public static readonly MacDynamicColor SystemIndigo = MacDynamicColor.FromHex("#5856D6", "#5E5CE6");

    public static readonly MacDynamicColor SystemPurple = MacDynamicColor.FromHex("#AF52DE", "#BF5AF2");

    public static readonly MacDynamicColor SystemPink = MacDynamicColor.FromHex("#FF2D55", "#FF375F");

    public static readonly MacDynamicColor SystemGray = MacDynamicColor.FromHex("#8E8E93", "#98989D");

    // --- macOS Window Traffic Lights ---

    public static readonly MacDynamicColor TrafficLightClose = MacDynamicColor.Uniform(MacColor.FromHex("#FF5F56"));

    public static readonly MacDynamicColor TrafficLightMinimize = MacDynamicColor.Uniform(MacColor.FromHex("#FFBD2E"));

    public static readonly MacDynamicColor TrafficLightMaximize = MacDynamicColor.Uniform(MacColor.FromHex("#27C93F"));

    public static readonly MacDynamicColor TrafficLightInactive = MacDynamicColor.FromHex("#D4D4D4", "#4D4D4F");

    public static readonly MacDynamicColor TrafficLightCloseBorder = MacDynamicColor.Uniform(MacColor.FromHex("#E0443E"));

    public static readonly MacDynamicColor TrafficLightMinimizeBorder = MacDynamicColor.Uniform(MacColor.FromHex("#DEA123"));

    public static readonly MacDynamicColor TrafficLightMaximizeBorder = MacDynamicColor.Uniform(MacColor.FromHex("#1AAB29"));

    /// <summary>
    /// Returns the dynamic Light/Dark color pair for the requested macOS system accent.
    /// </summary>
    public static MacDynamicColor GetAccent(MacAccentColor accent) =>
        accent switch
        {
            MacAccentColor.Blue => SystemBlue,
            MacAccentColor.Purple => SystemPurple,
            MacAccentColor.Pink => SystemPink,
            MacAccentColor.Red => SystemRed,
            MacAccentColor.Orange => SystemOrange,
            MacAccentColor.Yellow => SystemYellow,
            MacAccentColor.Green => SystemGreen,
            MacAccentColor.Graphite => SystemGray,
            _ => SystemBlue
        };
}
