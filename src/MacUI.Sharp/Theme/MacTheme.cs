using System.Collections.Concurrent;
using MacUI.Sharp.Design;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Theme;

/// <summary>
/// Immutable macOS design token container supporting both Classic (macOS Sequoia)
/// and LiquidGlass (macOS 26 Tahoe) visual styles across Light and Dark appearances
/// and all 8 Apple accent colors.
/// </summary>
public sealed class MacTheme
{
    private static readonly ConcurrentDictionary<(MacThemeMode Mode, MacVisualStyle Style, MacAccentColor Accent), MacTheme> s_cache = new();

    private static readonly Func<(MacThemeMode Mode, MacVisualStyle Style, MacAccentColor Accent), MacTheme> s_factory =
        static key => new MacTheme(key.Mode, key.Style, key.Accent);

    public MacThemeMode Mode { get; }
    public MacVisualStyle Style { get; }
    public MacAccentColor Accent { get; }

    public bool IsDark => Mode == MacThemeMode.Dark;
    public bool IsLiquidGlass => Style == MacVisualStyle.LiquidGlass;

    // --- Accent & OKLCH-Derived Tokens ---

    public MacColor AccentColor { get; }
    public MacColor AccentLight { get; }
    public MacColor AccentDark { get; }
    public MacColor AccentDark2 { get; }
    public MacColor AccentSelection { get; }
    public MacColor FocusRingColor { get; }
    public MacColor AccentForegroundColor { get; }

    // --- Surfaces ---

    public MacColor WindowBackground { get; }
    public MacColor UnderPageBackground { get; }
    public MacColor SidebarBackground { get; }
    public MacColor TitleBarBackground { get; }
    public MacColor CardBackground { get; }
    public MacColor InputBackground { get; }
    public MacColor ControlBackground { get; }
    public MacColor ControlHoverBackground { get; }
    public MacColor ControlPressedBackground { get; }

    // --- Foreground, Borders & Semantics ---

    public MacColor LabelColor { get; }
    public MacColor SecondaryLabelColor { get; }
    public MacColor TertiaryLabelColor { get; }
    public MacColor QuaternaryLabelColor { get; }
    public MacColor SeparatorColor { get; }
    public MacColor BorderHigh { get; }
    public MacColor BorderMid { get; }
    public MacColor BorderLow { get; }
    public MacColor DestructiveColor { get; }
    public MacColor LinkColor { get; }

    // --- Typography ---

    public MacTypography Typography { get; }

    // --- Backdrop Vibrancy / Liquid Glass Materials ---

    public MacBackdropBlurStyle SidebarGlass { get; }
    public MacBackdropBlurStyle CardGlass { get; }
    public MacBackdropBlurStyle OverlayGlass { get; }

    // --- Elevation Shadows ---

    public MacBoxShadow WindowShadow { get; }
    public MacBoxShadow CardShadow { get; }
    public MacBoxShadow ButtonShadow { get; }
    public MacBoxShadow PopupShadow { get; }
    public MacBoxShadow ControlRecessedShadow { get; }

    // --- Corner Radii ---

    public float WindowCornerRadius { get; }
    public float CardCornerRadius { get; }
    public float ControlCornerRadius { get; }

    private MacTheme(MacThemeMode mode, MacVisualStyle style, MacAccentColor accent)
    {
        Mode = mode;
        Style = style;
        Accent = accent;

        bool isDark = mode == MacThemeMode.Dark;
        bool isGlass = style == MacVisualStyle.LiquidGlass;

        // Accent & OKLCH perceptual derivations
        AccentColor = MacSystemColors.GetAccent(accent).Resolve(isDark);
        (MacColor light1, MacColor dark1, MacColor dark2) = OklchColorMath.DeriveAccentShades(AccentColor);
        AccentLight = light1;
        AccentDark = dark1;
        AccentDark2 = dark2;
        AccentSelection = OklchColorMath.DeriveSelectionHighlight(AccentColor, isDark);
        FocusRingColor = OklchColorMath.DeriveFocusRing(AccentColor, isDark);
        AccentForegroundColor = accent == MacAccentColor.Yellow || ComputeRelativeLuminance(AccentColor) > 0.55
            ? MacColor.FromRgb(28, 28, 30)
            : MacColor.White;

        // Labels & Semantic colors
        LabelColor = MacSystemColors.Label.Resolve(isDark);
        SecondaryLabelColor = MacSystemColors.SecondaryLabel.Resolve(isDark);
        TertiaryLabelColor = MacSystemColors.TertiaryLabel.Resolve(isDark);
        QuaternaryLabelColor = MacSystemColors.QuaternaryLabel.Resolve(isDark);
        SeparatorColor = MacSystemColors.Separator.Resolve(isDark);
        BorderHigh = MacSystemColors.ControlBorderHigh.Resolve(isDark);
        BorderMid = MacSystemColors.ControlBorderMid.Resolve(isDark);
        BorderLow = MacSystemColors.ControlBorderLow.Resolve(isDark);
        DestructiveColor = MacSystemColors.SystemRed.Resolve(isDark);
        LinkColor = MacSystemColors.Link.Resolve(isDark);

        Typography = MacTypography.Create(LabelColor);

        if (isGlass)
        {
            // macOS 26 Tahoe Liquid Glass geometry
            WindowCornerRadius = 18f;
            CardCornerRadius = 16f;
            ControlCornerRadius = 10f;

            if (isDark)
            {
                WindowBackground = MacColor.FromHex("#1A1C22");
                UnderPageBackground = MacColor.FromHex("#15171C");
                SidebarBackground = MacColor.FromRgba(30, 33, 40, 0.68);
                TitleBarBackground = MacColor.FromRgba(32, 35, 42, 0.70);
                CardBackground = MacColor.FromRgba(40, 44, 52, 0.66);
                InputBackground = MacColor.FromHex("#20212E");
                ControlBackground = MacColor.FromRgba(255, 255, 255, 0.08);
                ControlHoverBackground = MacColor.FromRgba(255, 255, 255, 0.12);
                ControlPressedBackground = MacColor.FromRgba(255, 255, 255, 0.16);

                SidebarGlass = new MacBackdropBlurStyle(
                    BlurRadius: 36f,
                    TintColor: MacColor.FromRgba(28, 31, 38, 0.64),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.22),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.028f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.32));

                CardGlass = new MacBackdropBlurStyle(
                    BlurRadius: 28f,
                    TintColor: MacColor.FromRgba(38, 42, 50, 0.64),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.20),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.025f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.28));

                OverlayGlass = new MacBackdropBlurStyle(
                    BlurRadius: 42f,
                    TintColor: MacColor.FromRgba(34, 39, 44, 0.76),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.28),
                    BorderThickness: 1.25f,
                    NoiseOpacity: 0.032f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.36));

                WindowShadow = new MacBoxShadow(0f, 24f, 58f, 0f, MacColor.FromRgba(0, 0, 0, 0.60));
                CardShadow = new MacBoxShadow(0f, 6f, 20f, 0f, MacColor.FromRgba(0, 0, 0, 0.34));
                ButtonShadow = new MacBoxShadow(0f, 1f, 3f, 0f, MacColor.FromRgba(0, 0, 0, 0.24));
                PopupShadow = new MacBoxShadow(0f, 14f, 36f, 0f, MacColor.FromRgba(0, 0, 0, 0.54));
                ControlRecessedShadow = new MacBoxShadow(0f, 0.5f, 1.5f, 0f, MacColor.FromRgba(0, 0, 0, 0.36), IsInset: true);
            }
            else
            {
                WindowBackground = MacColor.FromHex("#F4F5F7");
                UnderPageBackground = MacColor.FromHex("#EBEDF0");
                SidebarBackground = MacColor.FromRgba(246, 247, 250, 0.72);
                TitleBarBackground = MacColor.FromRgba(250, 251, 253, 0.74);
                CardBackground = MacColor.FromRgba(255, 255, 255, 0.76);
                InputBackground = MacColor.White;
                ControlBackground = MacColor.FromRgba(0, 0, 0, 0.07);
                ControlHoverBackground = MacColor.FromRgba(0, 0, 0, 0.11);
                ControlPressedBackground = MacColor.FromRgba(0, 0, 0, 0.16);

                SidebarGlass = new MacBackdropBlurStyle(
                    BlurRadius: 36f,
                    TintColor: MacColor.FromRgba(248, 250, 252, 0.66),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.78),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.025f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.92));

                CardGlass = new MacBackdropBlurStyle(
                    BlurRadius: 28f,
                    TintColor: MacColor.FromRgba(255, 255, 255, 0.72),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.85),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.02f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.95));

                OverlayGlass = new MacBackdropBlurStyle(
                    BlurRadius: 42f,
                    TintColor: MacColor.FromRgba(248, 249, 250, 0.78),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.88),
                    BorderThickness: 1.25f,
                    NoiseOpacity: 0.03f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.96));

                WindowShadow = new MacBoxShadow(0f, 22f, 54f, 0f, MacColor.FromRgba(0, 0, 0, 0.24));
                CardShadow = new MacBoxShadow(0f, 4f, 16f, 0f, MacColor.FromRgba(0, 0, 0, 0.07));
                ButtonShadow = new MacBoxShadow(0f, 1f, 3f, 0f, MacColor.FromRgba(0, 0, 0, 0.08));
                PopupShadow = new MacBoxShadow(0f, 12f, 32f, 0f, MacColor.FromRgba(0, 0, 0, 0.22));
                ControlRecessedShadow = new MacBoxShadow(0f, 0.5f, 1.5f, 0f, MacColor.FromRgba(0, 0, 0, 0.08), IsInset: true);
            }
        }
        else
        {
            // Classic macOS Sequoia geometry
            WindowCornerRadius = 12f;
            CardCornerRadius = 10f;
            ControlCornerRadius = 6f;

            WindowBackground = MacSystemColors.WindowBackground.Resolve(isDark);
            UnderPageBackground = MacSystemColors.UnderPageBackground.Resolve(isDark);
            SidebarBackground = MacSystemColors.SidebarBackground.Resolve(isDark);
            TitleBarBackground = MacSystemColors.TitleBarBackground.Resolve(isDark);
            CardBackground = MacSystemColors.CardBackground.Resolve(isDark);
            InputBackground = MacSystemColors.InputBackground.Resolve(isDark);
            ControlBackground = MacSystemColors.ControlBackground.Resolve(isDark);

            if (isDark)
            {
                ControlHoverBackground = MacColor.FromHex("#48484A");
                ControlPressedBackground = MacColor.FromHex("#5A5A5E");

                SidebarGlass = new MacBackdropBlurStyle(
                    BlurRadius: 24f,
                    TintColor: MacColor.FromRgba(36, 36, 38, 0.78),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.10),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.02f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.14));

                CardGlass = new MacBackdropBlurStyle(
                    BlurRadius: 16f,
                    TintColor: MacColor.FromRgba(43, 43, 45, 0.88),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.10),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.015f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.16));

                OverlayGlass = new MacBackdropBlurStyle(
                    BlurRadius: 30f,
                    TintColor: MacColor.FromRgba(38, 38, 40, 0.86),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.16),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.02f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.20));

                WindowShadow = new MacBoxShadow(0f, 20f, 48f, 0f, MacColor.FromRgba(0, 0, 0, 0.56));
                CardShadow = new MacBoxShadow(0f, 2f, 6f, 0f, MacColor.FromRgba(0, 0, 0, 0.28));
                ButtonShadow = new MacBoxShadow(0f, 0.5f, 1.5f, 0f, MacColor.FromRgba(0, 0, 0, 0.30));
                PopupShadow = new MacBoxShadow(0f, 10f, 28f, 0f, MacColor.FromRgba(0, 0, 0, 0.48));
                ControlRecessedShadow = new MacBoxShadow(0f, 1f, 2.5f, 0f, MacColor.FromRgba(0, 0, 0, 0.42), IsInset: true);
            }
            else
            {
                ControlHoverBackground = MacColor.FromHex("#F5F5F7");
                ControlPressedBackground = MacColor.FromHex("#E8E8EC");

                SidebarGlass = new MacBackdropBlurStyle(
                    BlurRadius: 24f,
                    TintColor: MacColor.FromRgba(244, 244, 246, 0.78),
                    SpecularBorderColor: MacColor.FromRgba(0, 0, 0, 0.08),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.015f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.55));

                CardGlass = new MacBackdropBlurStyle(
                    BlurRadius: 16f,
                    TintColor: MacColor.FromRgba(255, 255, 255, 0.88),
                    SpecularBorderColor: MacColor.FromRgba(0, 0, 0, 0.08),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.01f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.70));

                OverlayGlass = new MacBackdropBlurStyle(
                    BlurRadius: 30f,
                    TintColor: MacColor.FromRgba(248, 248, 250, 0.86),
                    SpecularBorderColor: MacColor.FromRgba(0, 0, 0, 0.14),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.02f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.80));

                WindowShadow = new MacBoxShadow(0f, 18f, 44f, 0f, MacColor.FromRgba(0, 0, 0, 0.28));
                CardShadow = new MacBoxShadow(0f, 1f, 3f, 0f, MacColor.FromRgba(0, 0, 0, 0.08));
                ButtonShadow = new MacBoxShadow(0f, 0.5f, 1.5f, 0f, MacColor.FromRgba(0, 0, 0, 0.16));
                PopupShadow = new MacBoxShadow(0f, 7f, 22f, 0f, MacColor.FromRgba(0, 0, 0, 0.24));
                ControlRecessedShadow = new MacBoxShadow(0f, 1f, 2f, 0f, MacColor.FromRgba(0, 0, 0, 0.14), IsInset: true);
            }
        }
    }

    public static MacTheme Light(
        MacVisualStyle style = MacVisualStyle.Classic,
        MacAccentColor accent = MacAccentColor.Blue) =>
        Create(MacThemeMode.Light, style, accent);

    public static MacTheme Dark(
        MacVisualStyle style = MacVisualStyle.Classic,
        MacAccentColor accent = MacAccentColor.Blue) =>
        Create(MacThemeMode.Dark, style, accent);

    public static MacTheme Create(
        MacThemeMode mode,
        MacVisualStyle style = MacVisualStyle.Classic,
        MacAccentColor accent = MacAccentColor.Blue) =>
        s_cache.GetOrAdd((mode, style, accent), s_factory);

    public MacTheme WithMode(MacThemeMode mode) => Create(mode, Style, Accent);

    public MacTheme WithStyle(MacVisualStyle style) => Create(Mode, style, Accent);

    public MacTheme WithAccent(MacAccentColor accent) => Create(Mode, Style, accent);

    private static double ComputeRelativeLuminance(MacColor color)
    {
        static double Linearize(byte channel)
        {
            double srgb = channel / 255.0;
            return srgb <= 0.04045
                ? srgb / 12.92
                : Math.Pow((srgb + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linearize(color.R)
             + 0.7152 * Linearize(color.G)
             + 0.0722 * Linearize(color.B);
    }
}
