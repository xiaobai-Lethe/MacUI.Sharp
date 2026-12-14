using System.Collections.Concurrent;
using System.Collections.ObjectModel;
#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#else
using System.Reflection;
#endif
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Design;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Theme;

/// <summary>
/// Optional scoped design-token overrides applied on top of a base <see cref="MacTheme"/>
/// to customize brand accent colors, typography, surfaces, borders, corner radius scale,
/// and application-defined custom color tokens.
/// </summary>
public sealed class MacThemeOverrides
{
    /// <summary>
    /// Optional custom brand accent seed color used to perceptually derive hover, pressed,
    /// selection, focus ring, and WCAG-AA contrasting foreground colors in OKLCH space.
    /// </summary>
    public MacColor? CustomAccentColor { get; set; }

    /// <summary>
    /// Optional custom UI font family name (for example <c>"Inter"</c> or <c>"Segoe UI"</c>).
    /// </summary>
    public string? FontFamily { get; set; }

    /// <summary>
    /// Optional custom monospace font family name (for example <c>"JetBrains Mono"</c> or <c>"Cascadia Mono"</c>).
    /// </summary>
    public string? MonospaceFontFamily { get; set; }

    /// <summary>
    /// Optional global typography scale multiplier clamped to <c>[0.5, 3.0]</c>.
    /// </summary>
    public float? FontScale { get; set; }

    /// <summary>
    /// Optional override for the primary window background color.
    /// </summary>
    public MacColor? WindowBackground { get; set; }

    /// <summary>
    /// Optional override for secondary chrome surfaces (under-page, sidebar, title bar, and surface background).
    /// </summary>
    public MacColor? SurfaceBackground { get; set; }

    /// <summary>
    /// Optional override for elevated card surface backgrounds.
    /// </summary>
    public MacColor? CardBackground { get; set; }

    /// <summary>
    /// Optional override for primary label and typography foreground color.
    /// </summary>
    public MacColor? PrimaryText { get; set; }

    /// <summary>
    /// Optional override for secondary label foreground color.
    /// </summary>
    public MacColor? SecondaryText { get; set; }

    /// <summary>
    /// Optional override for hairline borders and separators.
    /// </summary>
    public MacColor? BorderColor { get; set; }

    /// <summary>
    /// Optional multiplier applied to window, card, and control corner radii (clamped to <c>[0.0, 3.0]</c>).
    /// </summary>
    public float? CornerRadiusScale { get; set; }

    /// <summary>
    /// Optional application-defined named design tokens resolvable via <see cref="MacTheme.TryGetToken"/>
    /// and <see cref="MacTheme.TryGetCustomToken"/>.
    /// </summary>
    public Dictionary<string, MacColor>? CustomTokens { get; set; }
}

/// <summary>
/// Immutable macOS design token container supporting both Classic (macOS Sequoia)
/// and LiquidGlass (macOS 26 Tahoe) visual styles across Light and Dark appearances,
/// all 8 Apple accent colors, arbitrary OKLCH brand accents, custom typography scaling,
/// and scoped design-token overrides.
/// </summary>
public sealed class MacTheme
{
    public const float MinFontScale = 0.5f;
    public const float MaxFontScale = 3.0f;
    public const float MinCornerRadiusScale = 0f;
    public const float MaxCornerRadiusScale = 3.0f;
    public const string DefaultMonospaceFontFamily = "SF Mono";

    private const double WcagAaContrastThreshold = 4.5;
    private static readonly MacColor s_nearBlackForeground = MacColor.FromRgb(28, 28, 30);
    private static readonly MacColor s_deepNearBlackForeground = MacColor.FromRgb(5, 5, 7);

    private static readonly IReadOnlyDictionary<string, MacColor> s_emptyCustomTokens =
        new ReadOnlyDictionary<string, MacColor>(new Dictionary<string, MacColor>(0, StringComparer.OrdinalIgnoreCase));

    private static readonly ConcurrentDictionary<(MacThemeMode Mode, MacVisualStyle Style, MacAccentColor Accent), MacTheme> s_cache = new();

    private static readonly Func<(MacThemeMode Mode, MacVisualStyle Style, MacAccentColor Accent), MacTheme> s_factory =
        static key => new MacTheme(key.Mode, key.Style, key.Accent, overrides: null);

#if NET8_0_OR_GREATER
    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    private static extern MacTypography ConstructScaledTypography(
        MacTextStyle largeTitle,
        MacTextStyle title1,
        MacTextStyle title2,
        MacTextStyle title3,
        MacTextStyle headline,
        MacTextStyle body,
        MacTextStyle callout,
        MacTextStyle subheadline,
        MacTextStyle footnote,
        MacTextStyle caption1,
        MacTextStyle caption2);
#else
    private static readonly ConstructorInfo? s_typographyCtor = typeof(MacTypography).GetConstructor(
        BindingFlags.Instance | BindingFlags.NonPublic,
        binder: null,
        types: new[]
        {
            typeof(MacTextStyle),
            typeof(MacTextStyle),
            typeof(MacTextStyle),
            typeof(MacTextStyle),
            typeof(MacTextStyle),
            typeof(MacTextStyle),
            typeof(MacTextStyle),
            typeof(MacTextStyle),
            typeof(MacTextStyle),
            typeof(MacTextStyle),
            typeof(MacTextStyle)
        },
        modifiers: null);
#endif

    private readonly NormalizedOverrides? _overrides;
    private readonly Dictionary<string, MacColor>? _customTokens;

    public MacThemeMode Mode { get; }
    public MacVisualStyle Style { get; }
    public MacAccentColor Accent { get; }

    public bool IsDark => Mode == MacThemeMode.Dark;
    public bool IsLiquidGlass => Style == MacVisualStyle.LiquidGlass;
    public bool HasCustomAccent { get; }
    public bool HasOverrides => _overrides is not null && _overrides.HasAnyOverride;

    // --- Accent & OKLCH-Derived Tokens ---

    public MacColor CustomAccentSeed { get; }
    public MacColor AccentColor { get; }
    public MacColor AccentLight { get; }
    public MacColor AccentDark { get; }
    public MacColor AccentDark2 { get; }
    public MacColor AccentHover { get; }
    public MacColor AccentPressed { get; }
    public MacColor AccentTint { get; }
    public MacColor AccentSelection { get; }
    public MacColor FocusRingColor { get; }
    public MacColor AccentForegroundColor { get; }
    public MacColor AccentForeground => AccentForegroundColor;

    // --- Surfaces ---

    public MacColor WindowBackground { get; }
    public MacColor SurfaceBackground { get; }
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
    public MacColor PrimaryText => LabelColor;
    public MacColor SecondaryLabelColor { get; }
    public MacColor SecondaryText => SecondaryLabelColor;
    public MacColor TertiaryLabelColor { get; }
    public MacColor QuaternaryLabelColor { get; }
    public MacColor SeparatorColor { get; }
    public MacColor BorderColor { get; }
    public MacColor BorderHigh { get; }
    public MacColor BorderMid { get; }
    public MacColor BorderLow { get; }
    public MacColor DestructiveColor { get; }
    public MacColor LinkColor { get; }

    // --- Typography ---

    public MacTypography Typography { get; }
    public string? CustomFontFamily { get; }
    public string FontFamily => CustomFontFamily ?? MacTypography.DefaultFontFamily;
    public string? CustomMonospaceFontFamily { get; }
    public string MonospaceFontFamily => CustomMonospaceFontFamily ?? DefaultMonospaceFontFamily;
    public float FontScale { get; }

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

    // --- Corner Radii & Custom Tokens ---

    public float CornerRadiusScale { get; }
    public float WindowCornerRadius { get; }
    public float CardCornerRadius { get; }
    public float ControlCornerRadius { get; }
    public IReadOnlyDictionary<string, MacColor> CustomTokens { get; }

    private MacTheme(
        MacThemeMode mode,
        MacVisualStyle style,
        MacAccentColor accent,
        NormalizedOverrides? overrides)
    {
        Mode = mode;
        Style = style;
        Accent = accent;
        _overrides = overrides is not null && overrides.HasAnyOverride ? overrides : null;

        bool isDark = mode == MacThemeMode.Dark;
        bool isGlass = style == MacVisualStyle.LiquidGlass;

        CustomFontFamily = _overrides?.FontFamily;
        CustomMonospaceFontFamily = _overrides?.MonospaceFontFamily;
        FontScale = _overrides?.FontScale ?? 1f;
        CornerRadiusScale = _overrides?.CornerRadiusScale ?? 1f;

        // Accent & OKLCH perceptual derivations
        if (_overrides?.CustomAccentColor is MacColor customBrandAccent)
        {
            HasCustomAccent = true;
            CustomAccentSeed = customBrandAccent;
            AccentColor = customBrandAccent;
            AccentForegroundColor = ResolveWcagAccentForeground(AccentColor);
            LinkColor = DeriveBrandLinkColor(AccentColor, isDark);
        }
        else
        {
            HasCustomAccent = false;
            AccentColor = MacSystemColors.GetAccent(accent).Resolve(isDark);
            CustomAccentSeed = AccentColor;
            AccentForegroundColor = accent == MacAccentColor.Yellow || ComputeRelativeLuminance(AccentColor) > 0.55
                ? s_nearBlackForeground
                : MacColor.White;
            LinkColor = MacSystemColors.Link.Resolve(isDark);
        }

        (MacColor light1, MacColor dark1, MacColor dark2) = OklchColorMath.DeriveAccentShades(AccentColor);
        AccentLight = light1;
        AccentDark = dark1;
        AccentDark2 = dark2;
        AccentHover = DeriveAccentHover(AccentColor, isDark);
        AccentPressed = DeriveAccentPressed(AccentColor, isDark);
        AccentTint = DeriveAccentTint(AccentColor, isDark);
        AccentSelection = OklchColorMath.DeriveSelectionHighlight(AccentColor, isDark);
        FocusRingColor = OklchColorMath.DeriveFocusRing(AccentColor, isDark);

        // Labels & Semantic colors
        LabelColor = _overrides?.PrimaryText ?? MacSystemColors.Label.Resolve(isDark);
        SecondaryLabelColor = _overrides?.SecondaryText ?? MacSystemColors.SecondaryLabel.Resolve(isDark);
        TertiaryLabelColor = MacSystemColors.TertiaryLabel.Resolve(isDark);
        QuaternaryLabelColor = MacSystemColors.QuaternaryLabel.Resolve(isDark);
        DestructiveColor = MacSystemColors.SystemRed.Resolve(isDark);

        if (_overrides?.BorderColor is MacColor customBorder)
        {
            BorderColor = customBorder;
            BorderMid = customBorder;
            SeparatorColor = customBorder;
            BorderHigh = customBorder.A == 0
                ? customBorder
                : customBorder.A < 255
                    ? customBorder.WithOpacity(Math.Min(1.0, customBorder.Opacity * 1.45))
                    : customBorder;
            BorderLow = customBorder.A == 0
                ? customBorder
                : customBorder.WithOpacity(Math.Max(0.08, customBorder.Opacity * 0.55));
        }
        else
        {
            SeparatorColor = MacSystemColors.Separator.Resolve(isDark);
            BorderHigh = MacSystemColors.ControlBorderHigh.Resolve(isDark);
            BorderMid = MacSystemColors.ControlBorderMid.Resolve(isDark);
            BorderLow = MacSystemColors.ControlBorderLow.Resolve(isDark);
            BorderColor = BorderMid;
        }

        Typography = BuildTypography(LabelColor, CustomFontFamily, FontScale);

        float baseWindowRadius;
        float baseCardRadius;
        float baseControlRadius;
        MacColor windowBg;
        MacColor underPageBg;
        MacColor sidebarBg;
        MacColor titleBarBg;
        MacColor cardBg;
        MacColor inputBg;
        MacColor controlBg;
        MacColor controlHoverBg;
        MacColor controlPressedBg;
        MacBackdropBlurStyle sidebarGlass;
        MacBackdropBlurStyle cardGlass;
        MacBackdropBlurStyle overlayGlass;

        if (isGlass)
        {
            // macOS 26 Tahoe Liquid Glass geometry
            baseWindowRadius = 18f;
            baseCardRadius = 16f;
            baseControlRadius = 10f;

            if (isDark)
            {
                windowBg = MacColor.FromHex("#1A1C22");
                underPageBg = MacColor.FromHex("#15171C");
                sidebarBg = MacColor.FromRgba(30, 33, 40, 0.68);
                titleBarBg = MacColor.FromRgba(32, 35, 42, 0.70);
                cardBg = MacColor.FromRgba(40, 44, 52, 0.66);
                inputBg = MacColor.FromHex("#20212E");
                controlBg = MacColor.FromRgba(255, 255, 255, 0.08);
                controlHoverBg = MacColor.FromRgba(255, 255, 255, 0.12);
                controlPressedBg = MacColor.FromRgba(255, 255, 255, 0.16);

                sidebarGlass = new MacBackdropBlurStyle(
                    BlurRadius: 36f,
                    TintColor: MacColor.FromRgba(28, 31, 38, 0.64),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.22),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.028f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.32));

                cardGlass = new MacBackdropBlurStyle(
                    BlurRadius: 28f,
                    TintColor: MacColor.FromRgba(38, 42, 50, 0.64),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.20),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.025f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.28));

                overlayGlass = new MacBackdropBlurStyle(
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
                windowBg = MacColor.FromHex("#F4F5F7");
                underPageBg = MacColor.FromHex("#EBEDF0");
                sidebarBg = MacColor.FromRgba(246, 247, 250, 0.72);
                titleBarBg = MacColor.FromRgba(250, 251, 253, 0.74);
                cardBg = MacColor.FromRgba(255, 255, 255, 0.76);
                inputBg = MacColor.White;
                controlBg = MacColor.FromRgba(0, 0, 0, 0.07);
                controlHoverBg = MacColor.FromRgba(0, 0, 0, 0.11);
                controlPressedBg = MacColor.FromRgba(0, 0, 0, 0.16);

                sidebarGlass = new MacBackdropBlurStyle(
                    BlurRadius: 36f,
                    TintColor: MacColor.FromRgba(248, 250, 252, 0.66),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.78),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.025f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.92));

                cardGlass = new MacBackdropBlurStyle(
                    BlurRadius: 28f,
                    TintColor: MacColor.FromRgba(255, 255, 255, 0.72),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.85),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.02f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.95));

                overlayGlass = new MacBackdropBlurStyle(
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
            baseWindowRadius = 12f;
            baseCardRadius = 10f;
            baseControlRadius = 6f;

            windowBg = MacSystemColors.WindowBackground.Resolve(isDark);
            underPageBg = MacSystemColors.UnderPageBackground.Resolve(isDark);
            sidebarBg = MacSystemColors.SidebarBackground.Resolve(isDark);
            titleBarBg = MacSystemColors.TitleBarBackground.Resolve(isDark);
            cardBg = MacSystemColors.CardBackground.Resolve(isDark);
            inputBg = MacSystemColors.InputBackground.Resolve(isDark);
            controlBg = MacSystemColors.ControlBackground.Resolve(isDark);

            if (isDark)
            {
                controlHoverBg = MacColor.FromHex("#48484A");
                controlPressedBg = MacColor.FromHex("#5A5A5E");

                sidebarGlass = new MacBackdropBlurStyle(
                    BlurRadius: 24f,
                    TintColor: MacColor.FromRgba(36, 36, 38, 0.78),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.10),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.02f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.14));

                cardGlass = new MacBackdropBlurStyle(
                    BlurRadius: 16f,
                    TintColor: MacColor.FromRgba(43, 43, 45, 0.88),
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, 0.10),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.015f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.16));

                overlayGlass = new MacBackdropBlurStyle(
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
                controlHoverBg = MacColor.FromHex("#F5F5F7");
                controlPressedBg = MacColor.FromHex("#E8E8EC");

                sidebarGlass = new MacBackdropBlurStyle(
                    BlurRadius: 24f,
                    TintColor: MacColor.FromRgba(244, 244, 246, 0.78),
                    SpecularBorderColor: MacColor.FromRgba(0, 0, 0, 0.08),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.015f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.55));

                cardGlass = new MacBackdropBlurStyle(
                    BlurRadius: 16f,
                    TintColor: MacColor.FromRgba(255, 255, 255, 0.88),
                    SpecularBorderColor: MacColor.FromRgba(0, 0, 0, 0.08),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.01f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, 0.70));

                overlayGlass = new MacBackdropBlurStyle(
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

        // Apply optional surface & geometry overrides cleanly
        if (_overrides?.WindowBackground is MacColor customWindowBg)
            windowBg = customWindowBg;

        MacColor surfaceBg = underPageBg;
        if (_overrides?.SurfaceBackground is MacColor customSurfaceBg)
        {
            surfaceBg = customSurfaceBg;
            underPageBg = customSurfaceBg;
            sidebarBg = customSurfaceBg;
            titleBarBg = customSurfaceBg;
            sidebarGlass = sidebarGlass with
            {
                TintColor = customSurfaceBg.A < 255
                    ? customSurfaceBg
                    : customSurfaceBg.WithOpacity(sidebarGlass.TintColor.Opacity)
            };
        }

        if (_overrides?.CardBackground is MacColor customCardBg)
        {
            cardBg = customCardBg;
            cardGlass = cardGlass with
            {
                TintColor = customCardBg.A < 255
                    ? customCardBg
                    : customCardBg.WithOpacity(cardGlass.TintColor.Opacity)
            };
        }

        WindowBackground = windowBg;
        SurfaceBackground = surfaceBg;
        UnderPageBackground = underPageBg;
        SidebarBackground = sidebarBg;
        TitleBarBackground = titleBarBg;
        CardBackground = cardBg;
        InputBackground = inputBg;
        ControlBackground = controlBg;
        ControlHoverBackground = controlHoverBg;
        ControlPressedBackground = controlPressedBg;
        SidebarGlass = sidebarGlass;
        CardGlass = cardGlass;
        OverlayGlass = overlayGlass;

        WindowCornerRadius = baseWindowRadius * CornerRadiusScale;
        CardCornerRadius = baseCardRadius * CornerRadiusScale;
        ControlCornerRadius = baseControlRadius * CornerRadiusScale;

        if (_overrides?.CustomTokens is { Count: > 0 } customTokens)
        {
            _customTokens = customTokens;
            CustomTokens = new ReadOnlyDictionary<string, MacColor>(_customTokens);
        }
        else
        {
            _customTokens = null;
            CustomTokens = s_emptyCustomTokens;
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

    /// <summary>
    /// Creates an immutable theme seeded from an arbitrary custom brand <see cref="MacColor"/>
    /// with OKLCH-derived hover, pressed, selection, tint, focus ring, and WCAG-AA-compliant
    /// foreground contrast tokens, plus optional custom typography and token overrides.
    /// </summary>
    public static MacTheme CreateCustom(
        MacThemeMode mode,
        MacVisualStyle style,
        MacColor customBrandAccent,
        string? fontFamily = null,
        float fontScale = 1f,
        MacThemeOverrides? overrides = null)
    {
        NormalizedOverrides merged = overrides is null
            ? new NormalizedOverrides()
            : MergeOverrides(null, overrides);

        merged.CustomAccentColor ??= customBrandAccent;

        string? normalizedFont = NormalizeFontFamily(fontFamily);
        if (normalizedFont is not null)
            merged.FontFamily = normalizedFont;

        float clampedScale = ClampFontScale(fontScale);
        if (!MathHelper.Approximately(clampedScale, 1f))
            merged.FontScale = clampedScale;

        return new MacTheme(mode, style, MacAccentColor.Blue, merged);
    }

    /// <summary>
    /// Creates an immutable theme seeded from an arbitrary hex brand color
    /// (for example <c>"#00C2A8"</c>, <c>"#FF5A36"</c>, or <c>"#F5B700"</c>)
    /// using OKLCH perceptual accent derivation and WCAG-AA foreground contrast.
    /// </summary>
    public static MacTheme CreateFromHex(
        MacThemeMode mode,
        MacVisualStyle style,
        string accentHex,
        string? fontFamily = null,
        float fontScale = 1f) =>
        CreateCustom(mode, style, MacColor.FromHex(accentHex), fontFamily, fontScale, overrides: null);

    public MacTheme WithMode(MacThemeMode mode)
    {
        if (mode == Mode)
            return this;

        return _overrides is null
            ? Create(mode, Style, Accent)
            : new MacTheme(mode, Style, Accent, _overrides);
    }

    public MacTheme WithStyle(MacVisualStyle style)
    {
        if (style == Style)
            return this;

        return _overrides is null
            ? Create(Mode, style, Accent)
            : new MacTheme(Mode, style, Accent, _overrides);
    }

    public MacTheme WithAccent(MacAccentColor accent)
    {
        if (_overrides is null)
            return Create(Mode, Style, accent);

        NormalizedOverrides next = _overrides.Clone();
        next.CustomAccentColor = null;

        return next.HasAnyOverride
            ? new MacTheme(Mode, Style, accent, next)
            : Create(Mode, Style, accent);
    }

    /// <summary>
    /// Derives a new immutable theme with an arbitrary OKLCH brand accent color while preserving
    /// mode, visual style, typography, and all other overrides.
    /// </summary>
    public MacTheme WithAccentColor(MacColor customAccent)
    {
        NormalizedOverrides next = _overrides?.Clone() ?? new NormalizedOverrides();
        next.CustomAccentColor = customAccent;
        return new MacTheme(Mode, Style, Accent, next);
    }

    /// <summary>
    /// Derives a new immutable theme with a custom UI font family and optional monospace font family.
    /// </summary>
    public MacTheme WithFontFamily(string fontFamily, string? monospaceFontFamily = null)
    {
        NormalizedOverrides next = _overrides?.Clone() ?? new NormalizedOverrides();
        next.FontFamily = NormalizeFontFamily(fontFamily);

        if (monospaceFontFamily is not null)
            next.MonospaceFontFamily = NormalizeFontFamily(monospaceFontFamily);

        return next.HasAnyOverride
            ? new MacTheme(Mode, Style, Accent, next)
            : Create(Mode, Style, Accent);
    }

    /// <summary>
    /// Derives a new immutable theme with a global typography scale multiplier clamped to <c>[0.5, 3.0]</c>.
    /// </summary>
    public MacTheme WithFontScale(float fontScale)
    {
        float clamped = ClampFontScale(fontScale);
        NormalizedOverrides next = _overrides?.Clone() ?? new NormalizedOverrides();
        next.FontScale = MathHelper.Approximately(clamped, 1f) ? null : clamped;

        return next.HasAnyOverride
            ? new MacTheme(Mode, Style, Accent, next)
            : Create(Mode, Style, Accent);
    }

    /// <summary>
    /// Derives a new immutable theme by merging non-null scoped overrides and custom tokens
    /// on top of this theme.
    /// </summary>
    public MacTheme WithOverrides(MacThemeOverrides overrides)
    {
        if (overrides is null)
            return this;

        NormalizedOverrides next = MergeOverrides(_overrides, overrides);
        return next.HasAnyOverride
            ? new MacTheme(Mode, Style, Accent, next)
            : Create(Mode, Style, Accent);
    }

    /// <summary>
    /// Looks up an application-defined custom color token registered through <see cref="MacThemeOverrides.CustomTokens"/>.
    /// </summary>
    public bool TryGetCustomToken(string tokenName, out MacColor color)
    {
        if (_customTokens is not null && !string.IsNullOrWhiteSpace(tokenName))
        {
            if (_customTokens.TryGetValue(tokenName.Trim(), out color))
                return true;
        }

        color = default;
        return false;
    }

    /// <summary>
    /// Looks up an application-defined design token by key (alias for <see cref="TryGetCustomToken"/>).
    /// </summary>
    public bool TryGetToken(string key, out MacColor color) =>
        TryGetCustomToken(key, out color);

    /// <summary>
    /// Computes the WCAG 2.1 relative luminance contrast ratio between two opaque colors (in <c>[1.0, 21.0]</c>).
    /// </summary>
    public static double ComputeContrastRatio(MacColor foreground, MacColor background)
    {
        double l1 = ComputeRelativeLuminance(foreground);
        double l2 = ComputeRelativeLuminance(background);
        double lighter = Math.Max(l1, l2);
        double darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static MacColor ResolveWcagAccentForeground(MacColor accent)
    {
        double whiteContrast = ComputeContrastRatio(MacColor.White, accent);
        if (whiteContrast >= WcagAaContrastThreshold)
            return MacColor.White;

        double nearBlackContrast = ComputeContrastRatio(s_nearBlackForeground, accent);
        if (nearBlackContrast >= WcagAaContrastThreshold)
            return s_nearBlackForeground;

        // Narrow mid-luminance band where neither #FFFFFF nor #1C1C1E alone reaches 4.5:1:
        // deep ink near-black (#050507) guarantees >= 4.52:1 across every remaining sRGB color.
        return s_deepNearBlackForeground;
    }

    private static MacColor DeriveAccentHover(MacColor accent, bool isDark)
    {
        OklchColor oklch = OklchColorMath.RgbToOklch(accent);
        double deltaL = isDark
            ? (oklch.L > 0.88 ? -0.065 : 0.085)
            : (oklch.L > 0.88 ? -0.055 : 0.055);
        double deltaC = oklch.C > 0.01 ? 0.01 : 0.0;
        return OklchColorMath.Adjust(accent, lightnessDelta: deltaL, chromaDelta: deltaC);
    }

    private static MacColor DeriveAccentPressed(MacColor accent, bool isDark)
    {
        OklchColor oklch = OklchColorMath.RgbToOklch(accent);
        double deltaL = isDark
            ? (oklch.L < 0.16 ? 0.085 : -0.105)
            : (oklch.L < 0.16 ? 0.075 : -0.095);
        double deltaC = oklch.C > 0.01 ? 0.005 : 0.0;
        return OklchColorMath.Adjust(accent, lightnessDelta: deltaL, chromaDelta: deltaC);
    }

    private static MacColor DeriveAccentTint(MacColor accent, bool isDark) =>
        isDark
            ? OklchColorMath.Adjust(accent, lightnessDelta: 0.08, chromaCap: 0.18).WithOpacity(0.22)
            : OklchColorMath.Adjust(accent, lightnessDelta: 0.04, chromaCap: 0.16).WithOpacity(0.14);

    private static MacColor DeriveBrandLinkColor(MacColor accent, bool isDark)
    {
        OklchColor oklch = OklchColorMath.RgbToOklch(accent);
        double targetL = isDark
            ? Math.Max(oklch.L, 0.68)
            : Math.Min(oklch.L, 0.56);
        return OklchColorMath.OklchToRgb(targetL, oklch.C, oklch.H, 255);
    }

    private static MacTypography BuildTypography(MacColor labelColor, string? fontFamily, float fontScale)
    {
        MacTypography baseTypography = MacTypography.Create(labelColor, fontFamily);
        if (MathHelper.Approximately(fontScale, 1f))
            return baseTypography;

        MacTextStyle largeTitle = ScaleTextStyle(baseTypography.LargeTitle, fontScale);
        MacTextStyle title1 = ScaleTextStyle(baseTypography.Title1, fontScale);
        MacTextStyle title2 = ScaleTextStyle(baseTypography.Title2, fontScale);
        MacTextStyle title3 = ScaleTextStyle(baseTypography.Title3, fontScale);
        MacTextStyle headline = ScaleTextStyle(baseTypography.Headline, fontScale);
        MacTextStyle body = ScaleTextStyle(baseTypography.Body, fontScale);
        MacTextStyle callout = ScaleTextStyle(baseTypography.Callout, fontScale);
        MacTextStyle subheadline = ScaleTextStyle(baseTypography.Subheadline, fontScale);
        MacTextStyle footnote = ScaleTextStyle(baseTypography.Footnote, fontScale);
        MacTextStyle caption1 = ScaleTextStyle(baseTypography.Caption1, fontScale);
        MacTextStyle caption2 = ScaleTextStyle(baseTypography.Caption2, fontScale);

#if NET8_0_OR_GREATER
        return ConstructScaledTypography(
            largeTitle,
            title1,
            title2,
            title3,
            headline,
            body,
            callout,
            subheadline,
            footnote,
            caption1,
            caption2);
#else
        if (s_typographyCtor is not null)
        {
            object created = s_typographyCtor.Invoke(new object[]
            {
                largeTitle,
                title1,
                title2,
                title3,
                headline,
                body,
                callout,
                subheadline,
                footnote,
                caption1,
                caption2
            });

            if (created is MacTypography scaled)
                return scaled;
        }

        return baseTypography;
#endif
    }

    private static MacTextStyle ScaleTextStyle(MacTextStyle style, float scale) =>
        style with
        {
            FontSize = style.FontSize * scale,
            LineHeight = style.LineHeight > 0f ? style.LineHeight * scale : 0f,
            LetterSpacing = style.LetterSpacing * scale
        };

    private static float ClampFontScale(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return 1f;

        return MathHelper.Clamp(value, MinFontScale, MaxFontScale);
    }

    private static float ClampCornerRadiusScale(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return 1f;

        return MathHelper.Clamp(value, MinCornerRadiusScale, MaxCornerRadiusScale);
    }

    private static string? NormalizeFontFamily(string? family)
    {
        if (string.IsNullOrWhiteSpace(family))
            return null;

        string trimmed = family!.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private static NormalizedOverrides MergeOverrides(NormalizedOverrides? current, MacThemeOverrides overlay)
    {
        NormalizedOverrides result = current?.Clone() ?? new NormalizedOverrides();

        if (overlay.CustomAccentColor.HasValue)
            result.CustomAccentColor = overlay.CustomAccentColor.Value;

        if (overlay.FontFamily is not null)
            result.FontFamily = NormalizeFontFamily(overlay.FontFamily);

        if (overlay.MonospaceFontFamily is not null)
            result.MonospaceFontFamily = NormalizeFontFamily(overlay.MonospaceFontFamily);

        if (overlay.FontScale.HasValue)
        {
            float clampedScale = ClampFontScale(overlay.FontScale.Value);
            result.FontScale = MathHelper.Approximately(clampedScale, 1f) ? null : clampedScale;
        }

        if (overlay.WindowBackground.HasValue)
            result.WindowBackground = overlay.WindowBackground.Value;

        if (overlay.SurfaceBackground.HasValue)
            result.SurfaceBackground = overlay.SurfaceBackground.Value;

        if (overlay.CardBackground.HasValue)
            result.CardBackground = overlay.CardBackground.Value;

        if (overlay.PrimaryText.HasValue)
            result.PrimaryText = overlay.PrimaryText.Value;

        if (overlay.SecondaryText.HasValue)
            result.SecondaryText = overlay.SecondaryText.Value;

        if (overlay.BorderColor.HasValue)
            result.BorderColor = overlay.BorderColor.Value;

        if (overlay.CornerRadiusScale.HasValue)
        {
            float clampedRadius = ClampCornerRadiusScale(overlay.CornerRadiusScale.Value);
            result.CornerRadiusScale = MathHelper.Approximately(clampedRadius, 1f) ? null : clampedRadius;
        }

        if (overlay.CustomTokens is not null && overlay.CustomTokens.Count > 0)
        {
            result.CustomTokens ??= new Dictionary<string, MacColor>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, MacColor> entry in overlay.CustomTokens)
            {
                if (string.IsNullOrWhiteSpace(entry.Key))
                    continue;

                result.CustomTokens[entry.Key.Trim()] = entry.Value;
            }
        }

        return result;
    }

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

    private sealed class NormalizedOverrides
    {
        public MacColor? CustomAccentColor;
        public string? FontFamily;
        public string? MonospaceFontFamily;
        public float? FontScale;
        public MacColor? WindowBackground;
        public MacColor? SurfaceBackground;
        public MacColor? CardBackground;
        public MacColor? PrimaryText;
        public MacColor? SecondaryText;
        public MacColor? BorderColor;
        public float? CornerRadiusScale;
        public Dictionary<string, MacColor>? CustomTokens;

        public bool HasAnyOverride =>
            CustomAccentColor.HasValue ||
            FontFamily is not null ||
            MonospaceFontFamily is not null ||
            (FontScale.HasValue && !MathHelper.Approximately(FontScale.Value, 1f)) ||
            WindowBackground.HasValue ||
            SurfaceBackground.HasValue ||
            CardBackground.HasValue ||
            PrimaryText.HasValue ||
            SecondaryText.HasValue ||
            BorderColor.HasValue ||
            (CornerRadiusScale.HasValue && !MathHelper.Approximately(CornerRadiusScale.Value, 1f)) ||
            (CustomTokens is not null && CustomTokens.Count > 0);

        public NormalizedOverrides Clone() =>
            new()
            {
                CustomAccentColor = CustomAccentColor,
                FontFamily = FontFamily,
                MonospaceFontFamily = MonospaceFontFamily,
                FontScale = FontScale,
                WindowBackground = WindowBackground,
                SurfaceBackground = SurfaceBackground,
                CardBackground = CardBackground,
                PrimaryText = PrimaryText,
                SecondaryText = SecondaryText,
                BorderColor = BorderColor,
                CornerRadiusScale = CornerRadiusScale,
                CustomTokens = CustomTokens is null || CustomTokens.Count == 0
                    ? null
                    : new Dictionary<string, MacColor>(CustomTokens, StringComparer.OrdinalIgnoreCase)
            };
    }
}
