using MacUI.Sharp.Design;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Theme;

public sealed class MacColorAndOklchTests
{
    [Fact]
    public void MacColor_FromHex_ParsesRgbAndArgbFormats()
    {
        MacColor rgb = MacColor.FromHex("#007AFF");
        Assert.Equal(255, rgb.A);
        Assert.Equal(0, rgb.R);
        Assert.Equal(122, rgb.G);
        Assert.Equal(255, rgb.B);
        Assert.Equal("#007AFF", rgb.ToHex(includeAlpha: false));
        Assert.Equal("#FF007AFF", rgb.ToHex(includeAlpha: true));

        MacColor argb = MacColor.FromHex("80FF3B30");
        Assert.Equal(0x80, argb.A);
        Assert.Equal(0xFF, argb.R);
        Assert.Equal(0x3B, argb.G);
        Assert.Equal(0x30, argb.B);
        Assert.Equal(0x80FF3B30u, argb.ToUInt32());
        Assert.Equal(argb, MacColor.FromUInt32(argb.ToUInt32()));
    }

    [Fact]
    public void MacColor_FromHex_InvalidFormat_Throws()
    {
        Assert.Throws<ArgumentException>(() => MacColor.FromHex(""));
        Assert.Throws<FormatException>(() => MacColor.FromHex("#1234"));
    }

    [Fact]
    public void MacColor_Lerp_InterpolatesAndClampsBounds()
    {
        MacColor start = MacColor.FromArgb(0, 0, 100, 200);
        MacColor end = MacColor.FromArgb(200, 100, 200, 0);

        Assert.Equal(start, MacColor.Lerp(start, end, -0.5));
        Assert.Equal(end, MacColor.Lerp(start, end, 1.5));

        MacColor mid = MacColor.Lerp(start, end, 0.5);
        Assert.Equal(100, mid.A);
        Assert.Equal(50, mid.R);
        Assert.Equal(150, mid.G);
        Assert.Equal(100, mid.B);
    }

    [Fact]
    public void MacColor_AlphaBlend_CompositesForegroundOverBackground()
    {
        MacColor halfRed = MacColor.FromRgba(255, 0, 0, 0.5);
        MacColor solidWhite = MacColor.White;

        MacColor blended = MacColor.AlphaBlend(halfRed, solidWhite);
        Assert.Equal(255, blended.A);
        Assert.Equal(255, blended.R);
        Assert.InRange(blended.G, 126, 129);
        Assert.InRange(blended.B, 126, 129);

        Assert.Equal(MacColor.Transparent, MacColor.AlphaBlend(MacColor.Transparent, MacColor.Transparent));
    }

    [Fact]
    public void MacColor_DarkenAndLighten_PreserveAlphaAndAdjustChannels()
    {
        MacColor baseColor = MacColor.FromArgb(200, 100, 150, 200);

        MacColor darker = baseColor.Darken(20);
        Assert.Equal(200, darker.A);
        Assert.Equal(80, darker.R);
        Assert.Equal(120, darker.G);
        Assert.Equal(160, darker.B);

        MacColor lighter = baseColor.Lighten(50);
        Assert.Equal(200, lighter.A);
        Assert.True(lighter.R > baseColor.R);
        Assert.True(lighter.G > baseColor.G);
        Assert.True(lighter.B > baseColor.B);
        Assert.Equal(MacColor.White.WithAlpha(200), baseColor.Lighten(100));
        Assert.Equal(MacColor.Black.WithAlpha(200), baseColor.Darken(100));
    }

    [Fact]
    public void MacDynamicColor_ResolvesLightAndDarkAppearances()
    {
        var dynamicColor = MacDynamicColor.FromHex("#FFFFFF", "#1E1E1E");

        Assert.Equal(MacColor.FromHex("#FFFFFF"), dynamicColor.Resolve(false));
        Assert.Equal(MacColor.FromHex("#1E1E1E"), dynamicColor.Resolve(true));
        Assert.Equal(MacColor.FromHex("#FFFFFF"), dynamicColor.Resolve(MacThemeMode.Light));
        Assert.Equal(MacColor.FromHex("#1E1E1E"), dynamicColor.Resolve(MacThemeMode.Dark));

        MacDynamicColor dimmed = dynamicColor.WithOpacity(0.5);
        Assert.InRange(dimmed.Light.Opacity, 0.49f, 0.51f);
        Assert.InRange(dimmed.Dark.Opacity, 0.49f, 0.51f);
    }

    [Theory]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    [InlineData("#007AFF")]
    [InlineData("#FF3B30")]
    [InlineData("#34C759")]
    [InlineData("#AF52DE")]
    [InlineData("#FF2D55")]
    [InlineData("#FF9500")]
    [InlineData("#FFCC00")]
    [InlineData("#8E8E93")]
    [InlineData("#5856D6")]
    public void OklchColorMath_RoundTrip_AccuracyWithinTolerance(string hex)
    {
        MacColor original = MacColor.FromHex(hex);
        OklchColor oklch = OklchColorMath.RgbToOklch(original);
        MacColor roundTripped = OklchColorMath.OklchToRgb(oklch.L, oklch.C, oklch.H, original.A);

        double errR = Math.Abs(original.R - roundTripped.R) / 255.0;
        double errG = Math.Abs(original.G - roundTripped.G) / 255.0;
        double errB = Math.Abs(original.B - roundTripped.B) / 255.0;

        Assert.True(errR < 0.02, $"Red channel roundtrip error {errR} exceeded 0.02 for {hex}");
        Assert.True(errG < 0.02, $"Green channel roundtrip error {errG} exceeded 0.02 for {hex}");
        Assert.True(errB < 0.02, $"Blue channel roundtrip error {errB} exceeded 0.02 for {hex}");
        Assert.Equal(original.A, roundTripped.A);
        Assert.Equal(roundTripped, oklch.ToMacColor(original.A));
    }

    [Fact]
    public void OklchColorMath_DeriveSelectionHighlight_ClampsVividChromaWhilePreservingGraphite()
    {
        MacColor vividRed = MacSystemColors.SystemRed.Resolve(false);
        MacColor vividPink = MacSystemColors.SystemPink.Resolve(false);
        MacColor graphite = MacSystemColors.SystemGray.Resolve(false);

        OklchColor redOrig = OklchColorMath.RgbToOklch(vividRed);
        OklchColor pinkOrig = OklchColorMath.RgbToOklch(vividPink);
        OklchColor graphiteOrig = OklchColorMath.RgbToOklch(graphite);

        Assert.True(redOrig.C > 0.175, "SystemRed should start with vivid chroma > 0.175.");
        Assert.True(pinkOrig.C > 0.175, "SystemPink should start with vivid chroma > 0.175.");
        Assert.True(graphiteOrig.C < 0.02, "Graphite gray should be nearly achromatic.");

        MacColor redHighlightLight = OklchColorMath.DeriveSelectionHighlight(vividRed, isDark: false);
        MacColor pinkHighlightLight = OklchColorMath.DeriveSelectionHighlight(vividPink, isDark: false);
        MacColor redHighlightDark = OklchColorMath.DeriveSelectionHighlight(vividRed, isDark: true);
        MacColor graphiteHighlightLight = OklchColorMath.DeriveSelectionHighlight(graphite, isDark: false);

        OklchColor redHlOklch = OklchColorMath.RgbToOklch(redHighlightLight);
        OklchColor pinkHlOklch = OklchColorMath.RgbToOklch(pinkHighlightLight);
        OklchColor redDarkOklch = OklchColorMath.RgbToOklch(redHighlightDark);
        OklchColor graphiteHlOklch = OklchColorMath.RgbToOklch(graphiteHighlightLight);

        Assert.True(redHlOklch.C <= 0.185, $"Expected clamped red chroma, got {redHlOklch.C}");
        Assert.True(redHlOklch.C < redOrig.C, "Vivid red selection highlight must reduce chroma.");
        Assert.True(pinkHlOklch.C <= 0.185, $"Expected clamped pink chroma, got {pinkHlOklch.C}");
        Assert.True(pinkHlOklch.C < pinkOrig.C, "Vivid pink selection highlight must reduce chroma.");
        Assert.True(redDarkOklch.L < redOrig.L, "Dark selection highlight should reduce perceptual lightness.");
        Assert.True(graphiteHlOklch.C < 0.02, "Graphite highlight must preserve neutral gray chroma.");
    }

    [Fact]
    public void OklchColorMath_DeriveFocusRingAndAccentShades_ProduceExpectedOrdering()
    {
        MacColor blue = MacSystemColors.SystemBlue.Resolve(false);

        MacColor focusLight = OklchColorMath.DeriveFocusRing(blue, isDark: false);
        MacColor focusDark = OklchColorMath.DeriveFocusRing(blue, isDark: true);
        Assert.InRange(focusLight.Opacity, 0.33f, 0.37f);
        Assert.InRange(focusDark.Opacity, 0.40f, 0.44f);

        (MacColor light1, MacColor dark1, MacColor dark2) = OklchColorMath.DeriveAccentShades(blue);
        double lBase = OklchColorMath.RgbToOklch(blue).L;
        double lLight1 = OklchColorMath.RgbToOklch(light1).L;
        double lDark1 = OklchColorMath.RgbToOklch(dark1).L;
        double lDark2 = OklchColorMath.RgbToOklch(dark2).L;

        Assert.True(lLight1 > lBase);
        Assert.True(lDark1 < lBase);
        Assert.True(lDark2 < lDark1);
    }

    [Fact]
    public void MacTheme_ClassicVsLiquidGlass_DiffersInRadiiAndBackdropStyles()
    {
        MacTheme classicLight = MacTheme.Light(MacVisualStyle.Classic, MacAccentColor.Blue);
        MacTheme glassLight = MacTheme.Light(MacVisualStyle.LiquidGlass, MacAccentColor.Blue);
        MacTheme classicDark = MacTheme.Dark(MacVisualStyle.Classic, MacAccentColor.Purple);
        MacTheme glassDark = classicDark.WithStyle(MacVisualStyle.LiquidGlass);

        Assert.False(classicLight.IsDark);
        Assert.False(classicLight.IsLiquidGlass);
        Assert.True(glassLight.IsLiquidGlass);
        Assert.True(classicDark.IsDark);
        Assert.True(glassDark.IsDark);
        Assert.True(glassDark.IsLiquidGlass);

        Assert.True(glassLight.WindowCornerRadius > classicLight.WindowCornerRadius);
        Assert.True(glassLight.CardCornerRadius > classicLight.CardCornerRadius);
        Assert.True(glassLight.ControlCornerRadius > classicLight.ControlCornerRadius);
        Assert.True(glassLight.SidebarGlass.BlurRadius > classicLight.SidebarGlass.BlurRadius);
        Assert.True(glassDark.CardGlass.BlurRadius > classicDark.CardGlass.BlurRadius);

        Assert.NotEqual(classicLight.WindowBackground, classicDark.WindowBackground);
        Assert.Equal(MacAccentColor.Purple, glassDark.Accent);
    }

    [Theory]
    [InlineData(MacAccentColor.Blue)]
    [InlineData(MacAccentColor.Purple)]
    [InlineData(MacAccentColor.Pink)]
    [InlineData(MacAccentColor.Red)]
    [InlineData(MacAccentColor.Orange)]
    [InlineData(MacAccentColor.Yellow)]
    [InlineData(MacAccentColor.Green)]
    [InlineData(MacAccentColor.Graphite)]
    public void MacTheme_AllEightAppleAccents_SwitchCleanlyAcrossModesAndStyles(MacAccentColor accent)
    {
        MacTheme lightClassic = MacTheme.Create(MacThemeMode.Light, MacVisualStyle.Classic, accent);
        MacTheme darkGlass = lightClassic.WithMode(MacThemeMode.Dark).WithStyle(MacVisualStyle.LiquidGlass);

        Assert.Equal(accent, lightClassic.Accent);
        Assert.Equal(accent, darkGlass.Accent);
        Assert.Equal(MacSystemColors.GetAccent(accent).Resolve(false), lightClassic.AccentColor);
        Assert.Equal(MacSystemColors.GetAccent(accent).Resolve(true), darkGlass.AccentColor);
        Assert.NotEqual(MacColor.Transparent, lightClassic.AccentSelection);
        Assert.NotEqual(MacColor.Transparent, darkGlass.FocusRingColor);
        Assert.True(darkGlass.FocusRingColor.A > 0 && darkGlass.FocusRingColor.A < 255);

        MacTheme switchedBack = darkGlass.WithAccent(MacAccentColor.Blue);
        Assert.Equal(MacAccentColor.Blue, switchedBack.Accent);
        Assert.Equal(MacThemeMode.Dark, switchedBack.Mode);
        Assert.Equal(MacVisualStyle.LiquidGlass, switchedBack.Style);
    }
}
