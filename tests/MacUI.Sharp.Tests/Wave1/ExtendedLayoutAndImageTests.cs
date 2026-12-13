using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.Wave1;

public sealed class ExtendedLayoutAndImageTests
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private sealed class SizedElement : MacElement
    {
        public SizedElement(float width, float height)
        {
            Width = width;
            Height = height;
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            canvas.DrawRect(Bounds, new MacSolidBrush(MacColor.FromHex("#007AFF")));
        }
    }

    private static RecordingCanvas LayoutAndRender(MacElement element, float width = 420f, float height = 240f, MacTheme? theme = null)
    {
        if (theme != null)
            element.LocalTheme = theme;

        element.Measure(new MacSize(width, height));
        element.Arrange(new MacRect(0f, 0f, width, height));

        var canvas = new RecordingCanvas();
        element.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    // -------------------------------------------------------------------------
    // 1. MacWrapPanel
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWrapPanel_WrapsChildrenAcrossLinesWithSpacing()
    {
        var wrap = new MacWrapPanel(MacOrientation.Horizontal, itemSpacing: 10f, lineSpacing: 12f)
        {
            Padding = new MacThickness(8f)
        };

        var a = new SizedElement(100f, 30f);
        var b = new SizedElement(100f, 40f);
        var c = new SizedElement(100f, 25f);
        var d = new SizedElement(80f, 20f);
        wrap.AddRange(a, b, c, d);

        // Available width 250 -> inner width = 234
        // Line 1: a (100) + 10 + b (100) = 210 <= 234 (height 40)
        // Line 2: c (100) + 10 + d (80) = 190 <= 234 (height 25)
        // Total height = 8 + 40 + 12 + 25 + 8 = 93
        MacSize desired = wrap.Measure(new MacSize(250f, 400f));
        Assert.Equal(210f + 16f, desired.Width, precision: 2);
        Assert.Equal(93f, desired.Height, precision: 2);

        wrap.Arrange(new MacRect(0f, 0f, 250f, 200f));
        Assert.Equal(8f, a.Bounds.X, precision: 2);
        Assert.Equal(8f, a.Bounds.Y, precision: 2);
        Assert.Equal(118f, b.Bounds.X, precision: 2);
        Assert.Equal(8f, b.Bounds.Y, precision: 2);

        // Wrapped onto line 2 at Y = 8 + 40 + 12 = 60
        Assert.Equal(8f, c.Bounds.X, precision: 2);
        Assert.Equal(60f, c.Bounds.Y, precision: 2);
        Assert.Equal(118f, d.Bounds.X, precision: 2);
        Assert.Equal(60f, d.Bounds.Y, precision: 2);

        // Vertical wrapping wraps into second column
        var verticalWrap = new MacWrapPanel(MacOrientation.Vertical, itemSpacing: 6f, lineSpacing: 10f);
        var v1 = new SizedElement(50f, 60f);
        var v2 = new SizedElement(50f, 60f);
        var v3 = new SizedElement(50f, 60f);
        verticalWrap.AddRange(v1, v2, v3);
        verticalWrap.Measure(new MacSize(300f, 130f));
        verticalWrap.Arrange(new MacRect(0f, 0f, 300f, 130f));

        Assert.Equal(0f, v1.Bounds.X, precision: 2);
        Assert.Equal(66f, v2.Bounds.Y, precision: 2);
        Assert.Equal(60f, v3.Bounds.X, precision: 2); // column 2: 50 + 10
        Assert.Equal(0f, v3.Bounds.Y, precision: 2);
    }

    // -------------------------------------------------------------------------
    // 2. MacUniformGrid
    // -------------------------------------------------------------------------

    [Fact]
    public void MacUniformGrid_DistributesEqualSizedCellsAndAutoInfersDimensions()
    {
        var grid = new MacUniformGrid(columns: 3, rows: 0, spacing: 10f);
        var cells = new MacElement[5];
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i] = new MacLabel("Cell " + i);
            grid.Add(cells[i]);
        }

        // 5 items with 3 columns => 2 rows. Width 320 -> (320 - 20)/3 = 100 per col. Height 110 -> (110 - 10)/2 = 50 per row.
        grid.Measure(new MacSize(320f, 110f));
        grid.Arrange(new MacRect(0f, 0f, 320f, 110f));

        Assert.Equal(new MacRect(0f, 0f, 100f, 50f), cells[0].Bounds);
        Assert.Equal(new MacRect(110f, 0f, 100f, 50f), cells[1].Bounds);
        Assert.Equal(new MacRect(220f, 0f, 100f, 50f), cells[2].Bounds);
        Assert.Equal(new MacRect(0f, 60f, 100f, 50f), cells[3].Bounds);
        Assert.Equal(new MacRect(110f, 60f, 100f, 50f), cells[4].Bounds);

        // Auto-inferred square grid for 4 items => 2x2
        var autoGrid = new MacUniformGrid(columns: 0, rows: 0, spacing: 0f);
        var q1 = new MacLabel("1");
        var q2 = new MacLabel("2");
        var q3 = new MacLabel("3");
        var q4 = new MacLabel("4");
        autoGrid.AddRange(q1, q2, q3, q4);
        autoGrid.Measure(new MacSize(200f, 100f));
        autoGrid.Arrange(new MacRect(0f, 0f, 200f, 100f));

        Assert.Equal(100f, q1.Bounds.Width, precision: 2);
        Assert.Equal(50f, q1.Bounds.Height, precision: 2);
        Assert.Equal(new MacRect(100f, 50f, 100f, 50f), q4.Bounds);
    }

    // -------------------------------------------------------------------------
    // 3. MacViewbox
    // -------------------------------------------------------------------------

    [Fact]
    public void MacViewbox_UniformFillAndUniformToFill_ComputeScalesHitTestAndRender()
    {
        var child = new SizedElement(100f, 50f);
        var viewbox = new MacViewbox(child, MacImageStretch.Uniform);

        // Container 400x100 => sx=4, sy=2 => Uniform picks min(4,2)=2 -> scaled 200x100 centered at X=100
        RecordingCanvas uniformCanvas = LayoutAndRender(viewbox, 400f, 100f);
        Assert.Equal(2f, viewbox.ScaleX, precision: 3);
        Assert.Equal(2f, viewbox.ScaleY, precision: 3);
        Assert.True(uniformCanvas.HasCommand("Scale"));
        Assert.True(uniformCanvas.HasCommand("Translate"));
        Assert.Same(child, viewbox.HitTest(new MacPoint(200f, 50f)));
        Assert.Same(viewbox, viewbox.HitTest(new MacPoint(10f, 50f))); // outside letterboxed child

        // Fill stretches non-uniformly: sx=4, sy=2
        viewbox.Stretch = MacImageStretch.Fill;
        LayoutAndRender(viewbox, 400f, 100f);
        Assert.Equal(4f, viewbox.ScaleX, precision: 3);
        Assert.Equal(2f, viewbox.ScaleY, precision: 3);

        // UniformToFill picks max(4,2)=4 and clips overflow
        viewbox.Stretch = MacImageStretch.UniformToFill;
        RecordingCanvas fillClipCanvas = LayoutAndRender(viewbox, 400f, 100f);
        Assert.Equal(4f, viewbox.ScaleX, precision: 3);
        Assert.Equal(4f, viewbox.ScaleY, precision: 3);
        Assert.True(fillClipCanvas.HasCommand("ClipRect"));
    }

    // -------------------------------------------------------------------------
    // 4. MacBorder, MacDivider, MacGroupBox
    // -------------------------------------------------------------------------

    [Fact]
    public void MacBorder_MacDivider_And_MacGroupBox_RenderCleanlyInClassicAndLiquidGlass()
    {
        // MacBorder
        var innerLabel = new MacLabel("Bordered Content");
        var border = new MacBorder(innerLabel)
        {
            Background = new MacSolidBrush(MacColor.FromHex("#FFFFFF")),
            BorderColor = MacColor.FromHex("#D1D1D6"),
            BorderThickness = 2f,
            CornerRadius = new MacCornerRadius(12f),
            UseSquircle = true,
            Shadow = new MacBoxShadow(0f, 4f, 12f, 0f, MacColor.FromRgba(0, 0, 0, 0.12)),
            Padding = new MacThickness(10f),
            ClipToBounds = true
        };

        RecordingCanvas borderCanvas = LayoutAndRender(border, 240f, 80f, MacTheme.Light());
        Assert.True(borderCanvas.HasCommand("DrawShadow"));
        Assert.True(borderCanvas.HasCommand("DrawRoundRect"));
        Assert.True(borderCanvas.HasCommand("ClipRoundRect"));
        Assert.Contains(borderCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Bordered Content");
        Assert.Equal(12f, innerLabel.Bounds.X, precision: 2); // Padding(10) + BorderThickness(2)

        // MacDivider (horizontal with label + vertical)
        var hDivider = new MacDivider(MacOrientation.Horizontal, label: "OR");
        Assert.False(hDivider.IsHitTestVisible);
        RecordingCanvas hDivCanvas = LayoutAndRender(hDivider, 240f, 20f, MacTheme.Light());
        Assert.Equal(2, hDivCanvas.CountCommands("DrawLine"));
        Assert.Contains(hDivCanvas.Records, r => r.Command == "DrawText" && r.Detail == "OR");

        var vDivider = new MacDivider(MacOrientation.Vertical) { Thickness = 1.5f };
        RecordingCanvas vDivCanvas = LayoutAndRender(vDivider, 10f, 120f, MacTheme.Dark());
        Assert.Equal(1, vDivCanvas.CountCommands("DrawLine"));

        // MacGroupBox (Classic & Liquid Glass)
        var groupBox = new MacGroupBox("Display Preferences", new MacLabel("True Tone Enabled"));
        RecordingCanvas classicGroup = LayoutAndRender(groupBox, 320f, 120f, MacTheme.Light(MacVisualStyle.Classic));
        Assert.Contains(classicGroup.Records, r => r.Command == "DrawText" && r.Detail == "Display Preferences");
        Assert.Contains(classicGroup.Records, r => r.Command == "DrawText" && r.Detail == "True Tone Enabled");
        Assert.True(classicGroup.HasCommand("DrawShadow")); // recessed inner groove

        RecordingCanvas glassGroup = LayoutAndRender(groupBox, 320f, 120f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(glassGroup.HasCommand("DrawBackdropBlur"));
    }

    // -------------------------------------------------------------------------
    // 5. MacExpander
    // -------------------------------------------------------------------------

    [Fact]
    public void MacExpander_TogglesByPointerAndKeyboardWithSpringProgress()
    {
        var body = new MacLabel("Advanced networking options");
        var expander = new MacExpander(
            header: "Advanced",
            content: body,
            isExpanded: false,
            subtitle: "Proxies, DNS, and TLS");

        var events = new List<bool>();
        expander.ExpandedChanged += v => events.Add(v);

        Assert.False(expander.IsExpanded);
        Assert.Equal(0.0, expander.ExpandProgress, precision: 3);

        // Collapsed render shows header & subtitle, hides body
        RecordingCanvas collapsedCanvas = LayoutAndRender(expander, 320f, 200f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(collapsedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Advanced");
        Assert.Contains(collapsedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Proxies, DNS, and TLS");
        Assert.DoesNotContain(collapsedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Advanced networking options");

        // Click header row to expand
        MacPoint headerPt = new(40f, 20f);
        expander.OnPointerPressed(new MacPointerEventArgs(headerPt, MacPointerButton.Left));
        expander.OnPointerReleased(new MacPointerEventArgs(headerPt, MacPointerButton.Left));
        Assert.True(expander.IsExpanded);
        Assert.Equal(new[] { true }, events);

        // Step RK4 spring animation to settled open state
        for (int i = 0; i < 180; i++)
            expander.OnAnimationTick(1.0 / 60.0);

        Assert.InRange(expander.ExpandProgress, 0.99, 1.01);

        RecordingCanvas expandedCanvas = LayoutAndRender(expander, 320f, 200f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(expandedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Advanced networking options");
        Assert.True(expandedCanvas.HasCommand("ClipRect"));

        // Keyboard Left collapses, Right expands, Space toggles, SnapAnimation jumps immediately
        expander.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.False(expander.IsExpanded);
        expander.SnapAnimation();
        Assert.Equal(0.0, expander.ExpandProgress, precision: 4);

        expander.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.True(expander.IsExpanded);
        expander.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
        Assert.False(expander.IsExpanded);
    }

    // -------------------------------------------------------------------------
    // 6. MacWatermark
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWatermark_RendersDiagonalStampsWithoutBlockingChildHitTest()
    {
        var btn = new MacPushButton("Confidential Action", MacButtonVariant.Primary);
        var watermark = new MacWatermark("INTERNAL", btn)
        {
            AngleDegrees = -25f,
            GapX = 90f,
            GapY = 60f
        };

        RecordingCanvas canvas = LayoutAndRender(watermark, 300f, 200f, MacTheme.Light());
        Assert.True(canvas.HasCommand("Rotate"));
        Assert.True(canvas.HasCommand("ClipRect"));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Confidential Action");
        Assert.True(canvas.Records.Count(r => r.Command == "DrawText" && r.Detail == "INTERNAL") >= 2);

        // HitTest reaches child button transparently
        Assert.Same(btn, watermark.HitTest(btn.Bounds.Center));
    }

    // -------------------------------------------------------------------------
    // 7. MacImage & MacImagePreview
    // -------------------------------------------------------------------------

    [Fact]
    public void MacImage_RendersPlaceholderAndImageSourceCleanly()
    {
        var img = new MacImage
        {
            CornerRadius = new MacCornerRadius(10f),
            UseSquircle = true
        };

        // Placeholder well when Source == null
        RecordingCanvas placeholderCanvas = LayoutAndRender(img, 160f, 120f, MacTheme.Light());
        Assert.False(placeholderCanvas.HasCommand("DrawImage"));
        Assert.True(placeholderCanvas.HasCommand("DrawPath")); // mountain silhouette

        // With procedural gradient bitmap
        MacImageSource gradient = MacImageSource.CreateGradientBitmap(
            64, 48,
            MacColor.FromHex("#007AFF"),
            MacColor.FromHex("#AF52DE"),
            "wallpaper");

        img.Source = gradient;
        img.Stretch = MacImageStretch.UniformToFill;

        RecordingCanvas imageCanvas = LayoutAndRender(img, 160f, 120f, MacTheme.Dark());
        Assert.True(imageCanvas.HasCommand("DrawImage"));
        Assert.Contains(imageCanvas.Records, r => r.Command == "DrawImage" && r.Detail != null && r.Detail.IndexOf("wallpaper", StringComparison.Ordinal) >= 0);
    }

    [Fact]
    public void MacImagePreview_ZoomRotateResetKeyboardAndDismiss_WorkEndToEnd()
    {
        MacImageSource source = MacImageSource.CreateGradientBitmap(
            120, 80,
            MacColor.FromHex("#34C759"),
            MacColor.FromHex("#007AFF"),
            "preview.png");

        var preview = new MacImagePreview(source, title: "Sunset Photo");
        int dismissed = 0;
        preview.DismissRequested += () => dismissed++;

        RecordingCanvas initialCanvas = LayoutAndRender(preview, 800f, 600f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(initialCanvas.HasCommand("DrawImage"));
        Assert.True(initialCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(initialCanvas.Records, r => r.Command == "DrawText" && r.Detail == "100%");

        // Zoom in/out & clamping
        preview.ZoomIn();
        Assert.Equal(1.25f, preview.ZoomFactor, precision: 3);
        preview.ZoomOut();
        Assert.Equal(1.0f, preview.ZoomFactor, precision: 3);

        preview.ZoomFactor = 99f;
        Assert.Equal(MacImagePreview.MaxZoom, preview.ZoomFactor, precision: 3);
        preview.ZoomFactor = 0.01f;
        Assert.Equal(MacImagePreview.MinZoom, preview.ZoomFactor, precision: 3);

        // Rotation 90-degree increments wrap cleanly at 360
        preview.RotateRight();
        Assert.Equal(90f, preview.RotationDegrees, precision: 2);
        preview.OnKeyDown(new MacKeyEventArgs(MacKey.R));
        Assert.Equal(180f, preview.RotationDegrees, precision: 2);
        preview.RotateRight();
        preview.RotateRight();
        Assert.Equal(0f, preview.RotationDegrees, precision: 2);

        // Scroll wheel zooms in and D0 resets transform
        preview.ZoomFactor = 1.0f;
        preview.RotateRight();
        preview.OnScrollWheel(new MacScrollEventArgs(preview.Bounds.Center, deltaX: 0f, deltaY: 1f));
        Assert.True(preview.ZoomFactor > 1.0f);

        RecordingCanvas transformedCanvas = LayoutAndRender(preview, 800f, 600f, MacTheme.Dark());
        Assert.True(transformedCanvas.HasCommand("Rotate"));
        Assert.True(transformedCanvas.HasCommand("Scale"));

        preview.OnKeyDown(new MacKeyEventArgs(MacKey.D0));
        Assert.Equal(1.0f, preview.ZoomFactor, precision: 3);
        Assert.Equal(0f, preview.RotationDegrees, precision: 2);

        // Escape triggers DismissRequested
        preview.OnKeyDown(new MacKeyEventArgs(MacKey.Escape));
        Assert.Equal(1, dismissed);

        // Scrim click also triggers DismissRequested
        var scrimPt = new MacPoint(8f, 300f);
        preview.OnPointerPressed(new MacPointerEventArgs(scrimPt, MacPointerButton.Left));
        preview.OnPointerReleased(new MacPointerEventArgs(scrimPt, MacPointerButton.Left));
        Assert.Equal(2, dismissed);
    }

    // -------------------------------------------------------------------------
    // 8. SkiaImageCache & Real Offscreen Skia DrawImage PNG Rendering
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaImageCache_DecodesCachesAndEvictsLruEntries()
    {
        using var cache = new SkiaImageCache(maxEntries: 2);
        MacImageSource img1 = MacImageSource.CreateGradientBitmap(16, 16, MacColor.FromHex("#FF3B30"), MacColor.FromHex("#FF9500"), "img1");
        MacImageSource img2 = MacImageSource.CreateGradientBitmap(16, 16, MacColor.FromHex("#34C759"), MacColor.FromHex("#007AFF"), "img2");
        MacImageSource img3 = MacImageSource.CreateGradientBitmap(16, 16, MacColor.FromHex("#AF52DE"), MacColor.FromHex("#FF2D55"), "img3");

        SKImage? decoded1 = cache.GetOrDecode(img1);
        Assert.NotNull(decoded1);
        Assert.Equal(16, decoded1!.Width);
        Assert.Equal(16, decoded1.Height);
        Assert.Equal(1, cache.Count);

        // Cache hit returns identical SKImage instance
        Assert.Same(decoded1, cache.GetOrDecode(img1));

        SKImage? decoded2 = cache.GetOrDecode(img2);
        Assert.NotNull(decoded2);
        Assert.Equal(2, cache.Count);

        // Touch img1 so img2 becomes LRU, then insert img3 -> img2 evicted, count stays 2
        Assert.Same(decoded1, cache.GetOrDecode(img1));
        SKImage? decoded3 = cache.GetOrDecode(img3);
        Assert.NotNull(decoded3);
        Assert.Equal(2, cache.Count);

        Assert.True(cache.Remove(img3.CacheId));
        Assert.Equal(1, cache.Count);

        cache.Clear();
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void SkiaMacCanvas_DrawImage_RendersRawBgraAndEncodedPngToRealOffscreenPng()
    {
        // Step 1: Render a raw BGRA gradient MacImageSource via MacImage onto a real offscreen Skia PNG
        MacImageSource rawGradient = MacImageSource.CreateGradientBitmap(
            128, 96,
            MacColor.FromHex("#FF3B30"),
            MacColor.FromHex("#007AFF"),
            "raw-gradient");

        var rawImageControl = new MacImage(rawGradient, MacImageStretch.Fill)
        {
            CornerRadius = new MacCornerRadius(16f),
            UseSquircle = true
        };

        byte[] firstPng = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(200f, 150f),
            dpiScale: 1f,
            (canvas, size) =>
            {
                canvas.Clear(MacColor.FromHex("#1C1C1E"));
                rawImageControl.Measure(size);
                rawImageControl.Arrange(new MacRect(20f, 15f, 160f, 120f));
                rawImageControl.Render(canvas);
            });

        Assert.True(firstPng.Length > 128);
        for (int i = 0; i < PngSignature.Length; i++)
            Assert.Equal(PngSignature[i], firstPng[i]);

        using (SKBitmap bmp1 = SKBitmap.Decode(firstPng))
        {
            Assert.NotNull(bmp1);
            Assert.Equal(200, bmp1.Width);
            Assert.Equal(150, bmp1.Height);

            // Top interior of image should be reddish, bottom interior should be bluish
            SKColor topSample = bmp1.GetPixel(100, 30);
            SKColor bottomSample = bmp1.GetPixel(100, 120);
            Assert.True(topSample.Red > topSample.Blue, $"Expected reddish top sample, got {topSample}.");
            Assert.True(bottomSample.Blue > bottomSample.Red, $"Expected bluish bottom sample, got {bottomSample}.");
        }

        // Step 2: Feed those real encoded PNG bytes back into MacImageSource.FromBytes and render via MacImagePreview
        MacImageSource encodedSource = MacImageSource.FromBytes(firstPng, "roundtrip.png");
        Assert.True(encodedSource.IsEncoded);

        var preview = new MacImagePreview(encodedSource, "Encoded PNG Preview");
        byte[] previewPng = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(400f, 300f),
            dpiScale: 1f,
            (canvas, size) =>
            {
                preview.Measure(size);
                preview.Arrange(new MacRect(0f, 0f, size.Width, size.Height));
                preview.Render(canvas);
            });

        Assert.True(previewPng.Length > 256);
        using SKBitmap bmp2 = SKBitmap.Decode(previewPng);
        Assert.NotNull(bmp2);
        Assert.Equal(400, bmp2.Width);
        Assert.Equal(300, bmp2.Height);
        SKColor center = bmp2.GetPixel(200, 150);
        Assert.True(center.Alpha > 200);
    }
}
