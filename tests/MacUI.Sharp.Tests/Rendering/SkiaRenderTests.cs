using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.Rendering;

public sealed class SkiaRenderTests
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    [Fact]
    public void SquirclePathBuilder_UniformAndPerCornerRadii_ProduceValidClosedPaths()
    {
        var rect = SKRect.Create(10f, 20f, 200f, 120f);

        using SKPath uniform = SquirclePathBuilder.CreateSquircle(rect, radius: 18f);
        Assert.False(uniform.IsEmpty);
        Assert.True(uniform.PointCount >= 8);
        Assert.InRange(uniform.Bounds.Left, 9.5f, 10.5f);
        Assert.InRange(uniform.Bounds.Top, 19.5f, 20.5f);
        Assert.InRange(uniform.Bounds.Right, 209.5f, 210.5f);
        Assert.InRange(uniform.Bounds.Bottom, 139.5f, 140.5f);
        Assert.True(uniform.Contains(110f, 80f));   // center inside
        Assert.False(uniform.Contains(10.5f, 20.5f)); // cut corner outside

        var perCorner = new MacCornerRadius(TopLeft: 24f, TopRight: 8f, BottomRight: 16f, BottomLeft: 0f);
        using SKPath mixed = SquirclePathBuilder.CreateSquircle(rect, perCorner);
        Assert.False(mixed.IsEmpty);
        Assert.True(mixed.Contains(110f, 80f));
        Assert.False(mixed.Contains(10.5f, 20.5f)); // rounded TL
        Assert.True(mixed.Contains(11f, 139f));     // sharp BL (radius 0)

        // Zero-radius falls back cleanly to exact rectangle
        using SKPath sharp = SquirclePathBuilder.CreateSquircle(rect, 0f);
        Assert.False(sharp.IsEmpty);
        Assert.True(sharp.Contains(10.5f, 20.5f));

        // Oversized pill radius normalizes safely without NaN or self-intersection
        using SKPath pill = SquirclePathBuilder.CreateSquircle(SKRect.Create(0f, 0f, 80f, 24f), 999f);
        Assert.False(pill.IsEmpty);
        Assert.True(pill.Contains(40f, 12f));

        // Empty rect produces empty path without throwing
        using SKPath empty = SquirclePathBuilder.CreateSquircle(SKRect.Create(0f, 0f, 0f, 10f), 8f);
        Assert.True(empty.IsEmpty);
    }

    [Fact]
    public void SkiaTypefaceCache_ResolvesLatinMonospaceAndCjkTypefaces()
    {
        SKTypeface latin = SkiaTypefaceCache.Shared.Resolve("SF Pro Text", MacFontWeight.SemiBold, "Hello macOS");
        SKTypeface mono = SkiaTypefaceCache.Shared.Resolve("SF Mono", MacFontWeight.Regular, "0xFF007AFF");
        SKTypeface cjk = SkiaTypefaceCache.Shared.Resolve("SF Pro Text", MacFontWeight.Regular, "苹果液态玻璃风格");

        Assert.NotNull(latin);
        Assert.NotNull(mono);
        Assert.NotNull(cjk);
        Assert.NotEqual(IntPtr.Zero, latin.Handle);
        Assert.NotEqual(IntPtr.Zero, mono.Handle);
        Assert.NotEqual(IntPtr.Zero, cjk.Handle);
    }

    [Theory]
    [InlineData(MacThemeMode.Light, MacVisualStyle.Classic)]
    [InlineData(MacThemeMode.Dark, MacVisualStyle.LiquidGlass)]
    public void SkiaSurfaceHost_SoftwareSurface_RendersFullMacWindowRootToNonEmptyBgraPixels(
        MacThemeMode mode,
        MacVisualStyle style)
    {
        MacWindowRoot root = BuildSampleWindowRoot(MacTheme.Create(mode, style, MacAccentColor.Blue));
        const int width = 640;
        const int height = 420;

        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(width, height);
        Assert.False(host.IsGpuAccelerated);
        Assert.Equal(width, host.PixelWidth);
        Assert.Equal(height, host.PixelHeight);

        using (SkiaMacCanvas canvas = host.CreateCanvas())
        {
            root.RenderToCanvas(canvas, new MacSize(width, height));
        }

        host.Flush();
        byte[] pixels = host.CopyPixelsBgra();
        Assert.Equal(width * height * 4, pixels.Length);

        int nonZeroAlphaPixels = 0;
        var distinctColors = new HashSet<uint>();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            byte b = pixels[i];
            byte g = pixels[i + 1];
            byte r = pixels[i + 2];
            byte a = pixels[i + 3];
            if (a > 0)
            {
                nonZeroAlphaPixels++;
                if (distinctColors.Count < 128)
                    distinctColors.Add(((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | b);
            }
        }

        Assert.True(nonZeroAlphaPixels > (width * height) / 2, $"Expected populated rendered window pixels, got {nonZeroAlphaPixels}.");
        Assert.True(distinctColors.Count >= 16, $"Expected rich multi-shaded macOS rendering, got only {distinctColors.Count} distinct colors.");

        // Verify software host Resize works cleanly
        host.Resize(320, 200);
        Assert.Equal(320, host.PixelWidth);
        Assert.Equal(200, host.PixelHeight);
        Assert.Equal(320 * 200 * 4, host.CopyPixelsBgra().Length);
    }

    [Fact]
    public void SkiaSnapshotExporter_RenderToPngBytes_OutputsValidPngHeaderAndExpectedDimensions()
    {
        MacWindowRoot root = BuildSampleWindowRoot(MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Purple));
        var logicalSize = new MacSize(480f, 320f);
        const float dpiScale = 2.0f;

        byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
            logicalSize,
            dpiScale,
            (canvas, size) => root.RenderToCanvas(canvas, size));

        Assert.NotNull(pngBytes);
        Assert.True(pngBytes.Length > 256, $"PNG output unexpectedly small: {pngBytes.Length} bytes.");

        for (int i = 0; i < PngSignature.Length; i++)
        {
            Assert.Equal(PngSignature[i], pngBytes[i]);
        }

        using SKBitmap decoded = SKBitmap.Decode(pngBytes);
        Assert.NotNull(decoded);
        Assert.Equal(960, decoded.Width);
        Assert.Equal(640, decoded.Height);

        // Sample interior pixel to ensure non-transparent content was rasterized
        SKColor centerPixel = decoded.GetPixel(decoded.Width / 2, decoded.Height / 2);
        Assert.True(centerPixel.Alpha > 0);
    }

    private static MacWindowRoot BuildSampleWindowRoot(MacTheme theme)
    {
        var root = new MacWindowRoot(theme);
        root.TitleBar.Title = "MacUI.Sharp Showcase";
        root.TitleBar.Subtitle = theme.IsLiquidGlass ? "Liquid Glass" : "Classic Sequoia";

        root.Sidebar = new MacSidebar()
            .AddItem(new MacSidebarItem("overview", "Overview", MacIconGlyph.Overview, Section: "Demo"))
            .AddItem(new MacSidebarItem("controls", "Controls", MacIconGlyph.Sliders, Badge: "18", Section: "Demo"));

        var controlsStack = new MacStackPanel(MacOrientation.Vertical, spacing: 10f)
            .AddRange(
                new MacLabel("macOS Photorealistic UI", MacTypographyRole.Title2),
                new MacStackPanel(MacOrientation.Horizontal, spacing: 10f)
                    .AddRange(
                        new MacPushButton("Primary", MacButtonVariant.Primary) { Icon = MacIconGlyph.Sparkles },
                        new MacPushButton("Glass", MacButtonVariant.Glass),
                        new MacSwitch(isOn: true, label: "Enabled"),
                        new MacCheckBox("Checked", isChecked: true)),
                new MacSlider(0, 100, 70),
                new MacProgressBar(65, 100),
                new MacCapacityIndicator(78, 100, isSegmented: true));

        var card = new MacCard("Interactive Gallery", "Rendered headlessly via SkiaSharp")
        {
            Content = controlsStack
        };

        var glass = new MacGlassPanel("Liquid Glass Card", "Backdrop blur + specular highlight")
        {
            Content = new MacLabel("Crisp typography and continuous squircle corners.")
        };

        root.Content = new MacStackPanel(MacOrientation.Vertical, spacing: 12f)
            .WithPadding(16f)
            .AddRange(card, glass);

        return root;
    }
}
