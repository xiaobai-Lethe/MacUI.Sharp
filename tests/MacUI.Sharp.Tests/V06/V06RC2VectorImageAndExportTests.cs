using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.V06;

/// <summary>
/// Series 0.6 V0.6-RC2 vector graphics (<see cref="IMacVectorCanvas"/>, <see cref="MacVectorPath"/>,
/// <see cref="MacStrokeStyle"/>, <see cref="MacMatrix2D"/>, <see cref="MacBlendMode"/>, <see cref="RecordingCanvas"/>),
/// upgraded <see cref="MacSvgDocument"/>, <see cref="MacDrawingSurface"/>, <see cref="MacIconButton"/>,
/// <see cref="MacSvgIcon"/>, cached <see cref="MacIconGlyph"/> geometries, byte-budgeted/EXIF/downsampled
/// <see cref="SkiaImageCache"/>, async <see cref="MacImageSource"/> &amp; <see cref="MacImage"/> loading,
/// streaming APNG decoding (<see cref="SkiaAnimatedImageDecoder"/> / <see cref="IMacStreamingAnimatedImage"/>),
/// and multi-format <see cref="SkiaSnapshotExporter"/> (PNG/WebP/JPEG/SVG/PDF) tests across all 5 TFMs
/// (<c>net48</c> and <c>net8.0</c>–<c>net11.0</c>).
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V06RC2VectorImageAndExportTests : IDisposable
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly uint[] Crc32Table = BuildCrc32Table();

    public V06RC2VectorImageAndExportTests()
    {
        ResetGlobals();
    }

    public void Dispose()
    {
        ResetGlobals();
    }

    private static void ResetGlobals()
    {
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        SkiaImageCache.MaxCacheBytes = SkiaImageCache.DefaultMaxCacheBytes;
        SkiaImageCache.Shared.Clear();
        MacImageSource.AnimatedDecoder = SkiaAnimatedImageDecoder.Shared;
        MacImageSource.StreamingAnimatedDecoder = SkiaAnimatedImageDecoder.Shared;
        SkiaTextMeasurer.EnsureRegistered();
        SkiaHarfBuzzTextShaper.EnsureRegistered();
        SkiaAnimatedImageDecoder.EnsureRegistered();
    }

    // -------------------------------------------------------------------------
    // 1. MacVectorPath: Version Tracking & EvenOdd vs NonZero Donut Pixel Check
    // -------------------------------------------------------------------------

    [Fact]
    public void MacVectorPath_VersionIncrementsOnMutations_AndEvenOddDonutRendersTransparentCenter()
    {
        var path = new MacVectorPath();
        Assert.Equal(0, path.Version);
        Assert.Equal(MacPathFillRule.NonZero, path.FillRule);

        // Outer square (10..90, clockwise).
        path.MoveTo(10f, 10f);
        int vAfterMove = path.Version;
        Assert.True(vAfterMove > 0);

        path.LineTo(90f, 10f);
        Assert.True(path.Version > vAfterMove);
        path.LineTo(90f, 90f).LineTo(10f, 90f).Close();
        int vAfterOuter = path.Version;

        // Inner square (30..70, same clockwise winding so NonZero fills center while EvenOdd punches a hole).
        path.MoveTo(30f, 30f).LineTo(70f, 30f).LineTo(70f, 70f).LineTo(30f, 70f).Close();
        int vAfterInner = path.Version;
        Assert.True(vAfterInner > vAfterOuter);

        // Setting the same FillRule does not bump Version.
        path.FillRule = MacPathFillRule.NonZero;
        Assert.Equal(vAfterInner, path.Version);

        // Render NonZero donut: both ring and center must be filled opaque red.
        byte[] nonZeroPng = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(100f, 100f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.Transparent);
                canvas.DrawPath(path, new MacSolidBrush(MacColor.FromRgb(235, 30, 30)));
            });

        using (SKBitmap? nonZeroBitmap = SKBitmap.Decode(nonZeroPng))
        {
            Assert.NotNull(nonZeroBitmap);
            SKColor ringPx = nonZeroBitmap!.GetPixel(20, 50);
            SKColor centerPx = nonZeroBitmap.GetPixel(50, 50);
            Assert.Equal(255, ringPx.Alpha);
            Assert.True(ringPx.Red > 200);
            Assert.Equal(255, centerPx.Alpha);
            Assert.True(centerPx.Red > 200);
        }

        // Switch to EvenOdd: Version increments and center hole becomes completely transparent.
        path.FillRule = MacPathFillRule.EvenOdd;
        int vAfterFillRule = path.Version;
        Assert.Equal(vAfterInner + 1, vAfterFillRule);

        byte[] evenOddPng = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(100f, 100f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.Transparent);
                canvas.DrawPath(path, new MacSolidBrush(MacColor.FromRgb(235, 30, 30)));
            });

        using (SKBitmap? evenOddBitmap = SKBitmap.Decode(evenOddPng))
        {
            Assert.NotNull(evenOddBitmap);
            SKColor ringPx = evenOddBitmap!.GetPixel(20, 50);
            SKColor centerPx = evenOddBitmap.GetPixel(50, 50);
            SKColor outsidePx = evenOddBitmap.GetPixel(4, 4);

            Assert.Equal(255, ringPx.Alpha);
            Assert.True(ringPx.Red > 200);
            Assert.Equal(0, centerPx.Alpha);
            Assert.Equal(0, outsidePx.Alpha);
        }

        // Clear increments Version once when non-empty and is a no-op when already empty.
        path.Clear();
        int vAfterClear = path.Version;
        Assert.Equal(vAfterFillRule + 1, vAfterClear);
        Assert.Empty(path.Commands);

        path.Clear();
        Assert.Equal(vAfterClear, path.Version);
    }

    // -------------------------------------------------------------------------
    // 2. IMacVectorCanvas.ClipPath: Triangular & Circular Clipping Pixel Check
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaMacCanvas_ClipPath_ClipsDrawingStrictlyToTriangleAndCircle()
    {
        // Case A: Triangle clip path.
        var triangle = new MacVectorPath()
            .MoveTo(50f, 10f)
            .LineTo(90f, 90f)
            .LineTo(10f, 90f)
            .Close();

        byte[] trianglePng = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(100f, 100f),
            1f,
            (canvas, size) =>
            {
                canvas.Clear(MacColor.Transparent);
                var vectorCanvas = Assert.IsAssignableFrom<IMacVectorCanvas>(canvas);
                canvas.Save();
                vectorCanvas.ClipPath(triangle);
                canvas.DrawRect(new MacRect(0f, 0f, size.Width, size.Height), new MacSolidBrush(MacColor.FromRgb(10, 120, 255)));
                canvas.Restore();
            });

        using (SKBitmap? triBitmap = SKBitmap.Decode(trianglePng))
        {
            Assert.NotNull(triBitmap);
            SKColor inside = triBitmap!.GetPixel(50, 65);
            SKColor topLeftOutside = triBitmap.GetPixel(12, 12);
            SKColor topRightOutside = triBitmap.GetPixel(88, 12);

            Assert.Equal(255, inside.Alpha);
            Assert.True(inside.Blue > 200);
            Assert.Equal(0, topLeftOutside.Alpha);
            Assert.Equal(0, topRightOutside.Alpha);
        }

        // Case B: Circular clip path using cubic Beziers centered at (50, 50), radius 30.
        MacVectorPath circle = CreateCirclePath(50f, 50f, 30f);

        byte[] circlePng = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(100f, 100f),
            1f,
            (canvas, size) =>
            {
                canvas.Clear(MacColor.Transparent);
                var vectorCanvas = Assert.IsAssignableFrom<IMacVectorCanvas>(canvas);
                canvas.Save();
                vectorCanvas.ClipPath(circle);
                canvas.DrawRect(new MacRect(0f, 0f, size.Width, size.Height), new MacSolidBrush(MacColor.FromRgb(20, 200, 90)));
                canvas.Restore();
            });

        using (SKBitmap? circleBitmap = SKBitmap.Decode(circlePng))
        {
            Assert.NotNull(circleBitmap);
            SKColor center = circleBitmap!.GetPixel(50, 50);
            SKColor cornerOutside = circleBitmap.GetPixel(10, 10);
            SKColor bottomCornerOutside = circleBitmap.GetPixel(90, 90);

            Assert.Equal(255, center.Alpha);
            Assert.True(center.Green > 180);
            Assert.Equal(0, cornerOutside.Alpha);
            Assert.Equal(0, bottomCornerOutside.Alpha);
        }
    }

    // -------------------------------------------------------------------------
    // 3. IMacVectorCanvas.DrawPath: Dashed Pattern, Linear Gradient Stroke, Caps & Joins
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaMacCanvas_DrawPath_WithDashedGradientStrokeCapAndJoin_RendersExpectedPixels()
    {
        var polyline = new MacVectorPath()
            .MoveTo(10f, 24f)
            .LineTo(150f, 24f)
            .LineTo(150f, 64f);

        var squareCapLine = new MacVectorPath()
            .MoveTo(20f, 62f)
            .LineTo(110f, 62f);

        var gradientStrokeBrush = MacLinearGradientBrush.Horizontal(
            MacColor.FromRgb(255, 20, 20),
            MacColor.FromRgb(20, 40, 255));

        var dashedStyle = new MacStrokeStyle(
            Width: 8f,
            Cap: MacStrokeCap.Butt,
            Join: MacStrokeJoin.Bevel,
            MiterLimit: 4f,
            DashPattern: new[] { 12f, 8f },
            DashPhase: 0f,
            Brush: gradientStrokeBrush);

        var squareCapStyle = new MacStrokeStyle(
            Width: 6f,
            Cap: MacStrokeCap.Square,
            Join: MacStrokeJoin.Bevel,
            MiterLimit: 4f,
            DashPattern: new[] { 10f, 6f },
            DashPhase: 2f,
            Brush: new MacSolidBrush(MacColor.FromRgb(30, 160, 70)));

        byte[] png = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(170f, 80f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.White);
                var vectorCanvas = Assert.IsAssignableFrom<IMacVectorCanvas>(canvas);
                vectorCanvas.DrawPath(polyline, fill: null, strokeStyle: dashedStyle);
                vectorCanvas.DrawPath(squareCapLine, fill: null, strokeStyle: squareCapStyle);
            });

        using SKBitmap? bitmap = SKBitmap.Decode(png);
        Assert.NotNull(bitmap);

        // Along y=24 from x=12..146, dashes (12 on, 8 off) must produce both painted and white gap pixels.
        int coloredOnTopLine = 0;
        int whiteGapsOnTopLine = 0;
        for (int x = 12; x <= 146; x++)
        {
            SKColor px = bitmap!.GetPixel(x, 24);
            if (px.Red < 245 || px.Green < 245 || px.Blue < 245)
                coloredOnTopLine++;
            else
                whiteGapsOnTopLine++;
        }

        Assert.True(coloredOnTopLine > 40, $"Expected dashed stroke pixels on top line, got {coloredOnTopLine}.");
        Assert.True(whiteGapsOnTopLine > 25, $"Expected unstroked dash gaps on top line, got {whiteGapsOnTopLine}.");

        // Linear gradient stroke: first dash near left (x=15, y=24) is reddish; rightmost dash near x=135 is bluish.
        SKColor leftDash = bitmap!.GetPixel(15, 24);
        SKColor rightDash = bitmap.GetPixel(135, 24);
        Assert.True(leftDash.Red > leftDash.Blue + 80, $"Expected red-dominant left dash, got {leftDash}.");
        Assert.True(rightDash.Blue > rightDash.Red + 80, $"Expected blue-dominant right dash, got {rightDash}.");

        // Second dashed green stroke with Square cap also rendered cleanly.
        int greenPixels = 0;
        for (int x = 20; x <= 110; x++)
        {
            SKColor px = bitmap.GetPixel(x, 62);
            if (px.Green > px.Red + 40)
                greenPixels++;
        }

        Assert.True(greenPixels > 20, $"Expected green dashed square-cap pixels, got {greenPixels}.");
    }

    // -------------------------------------------------------------------------
    // 4. IMacVectorCanvas.ConcatMatrix & SaveLayer(opacity, MacBlendMode)
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaMacCanvas_ConcatMatrixAndSaveLayerMultiply_RendersTransformedAndBlendedPixels()
    {
        // Verify MacMatrix2D math helpers first.
        Assert.True(MacMatrix2D.Identity.IsIdentity);
        MacMatrix2D skewX = MacMatrix2D.CreateSkewX(45f);
        MacPoint skewedPt = skewX.TransformPoint(new MacPoint(10f, 20f));
        Assert.InRange(skewedPt.X, 29.9f, 30.1f);
        Assert.InRange(skewedPt.Y, 19.9f, 20.1f);

        MacMatrix2D combined = MacMatrix2D.Multiply(
            MacMatrix2D.CreateTranslation(5f, 3f),
            MacMatrix2D.CreateScale(2f, 3f));
        MacPoint transformed = combined.TransformPoint(new MacPoint(4f, 5f));
        Assert.InRange(transformed.X, 12.9f, 13.1f);
        Assert.InRange(transformed.Y, 17.9f, 18.1f);

        // Render Multiply blend: Cyan (0,255,255) * Yellow (255,255,0) = Green (0,255,0).
        byte[] blendPng = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(100f, 100f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.White);
                var vectorCanvas = Assert.IsAssignableFrom<IMacVectorCanvas>(canvas);

                canvas.DrawRect(new MacRect(10f, 10f, 80f, 80f), new MacSolidBrush(MacColor.FromRgb(0, 255, 255)));

                vectorCanvas.SaveLayer(1f, MacBlendMode.Multiply, new MacRect(0f, 0f, 100f, 100f));
                canvas.DrawRect(new MacRect(30f, 30f, 40f, 40f), new MacSolidBrush(MacColor.FromRgb(255, 255, 0)));
                canvas.Restore();
            });

        using (SKBitmap? blendBitmap = SKBitmap.Decode(blendPng))
        {
            Assert.NotNull(blendBitmap);
            SKColor overlap = blendBitmap!.GetPixel(50, 50);
            SKColor cyanOnly = blendBitmap.GetPixel(18, 18);

            Assert.True(overlap.Green > 220 && overlap.Red < 25 && overlap.Blue < 25,
                $"Expected Multiply(Cyan, Yellow) -> Green, got {overlap}.");
            Assert.True(cyanOnly.Green > 220 && cyanOnly.Blue > 220 && cyanOnly.Red < 25,
                $"Expected unblended Cyan outside overlap, got {cyanOnly}.");
        }

        // Render ConcatMatrix(CreateSkewX(45)): rect (10, 10, 20, 40) shifts right by +y as y increases.
        byte[] skewPng = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(120f, 80f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.Transparent);
                var vectorCanvas = Assert.IsAssignableFrom<IMacVectorCanvas>(canvas);
                canvas.Save();
                vectorCanvas.ConcatMatrix(MacMatrix2D.CreateSkewX(45f));
                canvas.DrawRect(new MacRect(10f, 10f, 20f, 40f), new MacSolidBrush(MacColor.FromRgb(255, 80, 0)));
                canvas.Restore();
            });

        using (SKBitmap? skewBitmap = SKBitmap.Decode(skewPng))
        {
            Assert.NotNull(skewBitmap);
            // At y=40, x in [10..30] maps to x' in [50..70]; original x=15 is now transparent while x'=60 is opaque!
            Assert.Equal(0, skewBitmap!.GetPixel(15, 40).Alpha);
            Assert.Equal(255, skewBitmap.GetPixel(60, 40).Alpha);
        }
    }

    // -------------------------------------------------------------------------
    // 5. RecordingCanvas: Records ClipPath, Styled DrawPath, ConcatMatrix & Blend SaveLayer
    // -------------------------------------------------------------------------

    [Fact]
    public void RecordingCanvas_RecordsClipPathStyledDrawPathConcatMatrixAndBlendSaveLayer()
    {
        var canvas = new RecordingCanvas();
        var vectorCanvas = Assert.IsAssignableFrom<IMacVectorCanvas>(canvas);

        var clipPath = new MacVectorPath { FillRule = MacPathFillRule.EvenOdd }
            .MoveTo(0f, 0f).LineTo(40f, 0f).LineTo(40f, 40f).LineTo(0f, 40f).Close();
        var drawPath = new MacVectorPath()
            .MoveTo(4f, 4f).LineTo(36f, 20f).LineTo(4f, 36f).Close();
        var strokeStyle = new MacStrokeStyle(
            Width: 3f,
            Cap: MacStrokeCap.Square,
            Join: MacStrokeJoin.Bevel,
            MiterLimit: 6f,
            DashPattern: new[] { 4f, 2f },
            DashPhase: 1f,
            Brush: MacLinearGradientBrush.Horizontal(MacColor.FromHex("#FF3B30"), MacColor.FromHex("#007AFF")));
        MacMatrix2D matrix = new(1f, 0f, 0.25f, 1f, 12f, 8f);
        var layerBounds = new MacRect(0f, 0f, 50f, 50f);

        canvas.Save();
        vectorCanvas.ConcatMatrix(matrix);
        vectorCanvas.ClipPath(clipPath);
        vectorCanvas.SaveLayer(0.65f, MacBlendMode.Multiply, layerBounds);
        vectorCanvas.DrawPath(drawPath, new MacSolidBrush(MacColor.FromHex("#34C759")), strokeStyle);
        canvas.Restore();
        canvas.Restore();

        Assert.Equal(0, canvas.SaveDepth);
        Assert.Equal(1, canvas.ClipPathCount);
        Assert.Equal(1, canvas.StyledPathDrawCount);
        Assert.Equal(1, canvas.ConcatMatrixCount);
        Assert.Equal(1, canvas.BlendLayerCount);
        Assert.Equal(1, canvas.PathDrawCount);

        RecordedClipPath recordedClip = Assert.Single(canvas.ClippedPaths);
        Assert.Equal(MacPathFillRule.EvenOdd, recordedClip.FillRule);
        Assert.Equal(5, recordedClip.CommandCount);

        RecordedStyledPath recordedDraw = Assert.Single(canvas.StyledPathDraws);
        Assert.NotNull(recordedDraw.StrokeStyle);
        Assert.Equal(MacStrokeCap.Square, recordedDraw.StrokeStyle!.Cap);
        Assert.Equal(MacStrokeJoin.Bevel, recordedDraw.StrokeStyle.Join);
        Assert.Equal(new[] { 4f, 2f }, recordedDraw.StrokeStyle.DashPattern);
        Assert.IsType<MacLinearGradientBrush>(recordedDraw.StrokeStyle.Brush);

        MacMatrix2D recordedMatrix = Assert.Single(canvas.ConcatenatedMatrices);
        Assert.Equal(matrix, recordedMatrix);

        RecordedBlendLayer recordedLayer = Assert.Single(canvas.BlendLayers);
        Assert.Equal(MacBlendMode.Multiply, recordedLayer.BlendMode);
        Assert.InRange(recordedLayer.Opacity, 0.649f, 0.651f);
        Assert.Equal(layerBounds, recordedLayer.Bounds);

        Assert.True(canvas.HasCommand(nameof(IMacVectorCanvas.ClipPath)));
        Assert.True(canvas.HasCommand(nameof(IMacVectorCanvas.ConcatMatrix)));
        Assert.Single(canvas.GetRecords(nameof(IMacVectorCanvas.ClipPath)));

        canvas.Reset();
        Assert.Empty(canvas.Records);
        Assert.Empty(canvas.ClippedPaths);
        Assert.Empty(canvas.StyledPathDraws);
        Assert.Empty(canvas.ConcatenatedMatrices);
        Assert.Empty(canvas.BlendLayers);
        Assert.Equal(0, canvas.PathDrawCount);
    }

    // -------------------------------------------------------------------------
    // 6. MacSvgDocument: EvenOdd, <clipPath>, Dash, Gradient Stroke, matrix()/skewX()/skewY()
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSvgDocument_ParsesAndRendersEvenOddClipPathDashGradientStrokeAndMatrixTransforms()
    {
        const string svgXml = """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="100" height="100">
              <defs>
                <linearGradient id="g" x1="0%" y1="0%" x2="100%" y2="0%">
                  <stop offset="0%" stop-color="#FF3B30" />
                  <stop offset="100%" stop-color="#007AFF" />
                </linearGradient>
                <clipPath id="c">
                  <circle cx="50" cy="50" r="42" />
                </clipPath>
              </defs>
              <path fill-rule="evenodd" fill="#FF3B30" d="M 10 10 H 90 V 90 H 10 Z M 35 35 H 65 V 65 H 35 Z" />
              <path clip-path="url(#c)" fill="none" stroke="url(#g)" stroke-width="5" stroke-dasharray="4 2" stroke-linecap="butt" stroke-linejoin="bevel" d="M 5 50 L 95 50" />
              <rect x="20" y="72" width="30" height="12" fill="#34C759" transform="matrix(1,0,0.2,1,5,0)" />
              <g transform="skewX(10) skewY(-5)" style="mix-blend-mode: multiply">
                <rect x="15" y="15" width="20" height="20" fill="#FFCC00" />
              </g>
            </svg>
            """;

        MacSvgDocument doc = MacSvgDocument.Parse(svgXml);
        Assert.Equal(1, doc.GradientCount);
        Assert.True(doc.ElementCount >= 4);

        // 1. Render onto RecordingCanvas and verify full IMacVectorCanvas command emission.
        var recording = new RecordingCanvas();
        doc.Render(recording, new MacRect(0f, 0f, 100f, 100f));
        Assert.Equal(0, recording.SaveDepth);
        Assert.True(recording.ClipPathCount >= 1, "Expected <clipPath id='c'> to invoke IMacVectorCanvas.ClipPath.");
        Assert.True(recording.StyledPathDrawCount >= 1, "Expected dashed gradient stroke to invoke styled IMacVectorCanvas.DrawPath.");
        Assert.True(recording.ConcatMatrixCount >= 3, $"Expected matrix + skewX + skewY ConcatMatrix calls, got {recording.ConcatMatrixCount}.");
        Assert.True(recording.BlendLayerCount >= 1, "Expected mix-blend-mode: multiply to invoke blend SaveLayer.");

        RecordedStyledPath styledStroke = Assert.Single(recording.StyledPathDraws);
        Assert.NotNull(styledStroke.StrokeStyle);
        Assert.Equal(new[] { 4f, 2f }, styledStroke.StrokeStyle!.DashPattern);
        Assert.Equal(MacStrokeCap.Butt, styledStroke.StrokeStyle.Cap);
        Assert.Equal(MacStrokeJoin.Bevel, styledStroke.StrokeStyle.Join);
        Assert.IsType<MacLinearGradientBrush>(styledStroke.StrokeStyle.Brush);

        Assert.Contains(
            recording.ConcatenatedMatrices,
            m => Math.Abs(m.M11 - 1f) < 0.01f && Math.Abs(m.M21 - 0.2f) < 0.01f && Math.Abs(m.OffsetX - 5f) < 0.01f);
        Assert.Contains(recording.BlendLayers, l => l.BlendMode == MacBlendMode.Multiply);

        // 2. Render onto SkiaMacCanvas via SkiaSnapshotExporter and verify pixel output.
        byte[] png = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(100f, 100f),
            1f,
            (canvas, size) =>
            {
                canvas.Clear(MacColor.Transparent);
                doc.Render(canvas, new MacRect(0f, 0f, size.Width, size.Height));
            });

        using SKBitmap? bitmap = SKBitmap.Decode(png);
        Assert.NotNull(bitmap);

        // Corner (2, 2) is outside both donut and circle clipPath -> transparent.
        Assert.Equal(0, bitmap!.GetPixel(2, 2).Alpha);
        // Inside even-odd donut ring at (20, 50) -> opaque painted.
        Assert.Equal(255, bitmap.GetPixel(20, 50).Alpha);
        // Inside even-odd donut hole at (55, 42) (above y=50 stroke, right of yellow rect) -> punched transparent!
        Assert.Equal(0, bitmap.GetPixel(55, 42).Alpha);
        // Stroke starts at x=5, y=50, but circle clipPath (cx=50, r=42 -> x in [8..92]) clips out (6, 50)!
        Assert.Equal(0, bitmap.GetPixel(6, 50).Alpha);
        // Verify overall non-empty content.
        Assert.True(CountOpaquePixels(bitmap) > 2000);
    }

    // -------------------------------------------------------------------------
    // 7. SkiaImageCache: Byte Budget Eviction & TrimExpiredRetirements
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaImageCache_ByteBudgetEviction_EnforcesMaxCacheBytesAndRestoresDefault()
    {
        long originalMaxBytes = SkiaImageCache.MaxCacheBytes;
        try
        {
            SkiaImageCache.Shared.Clear();
            // 128 KiB budget (>= MinMaxCacheBytes = 64 KiB). Each 128x128 BGRA bitmap uses exactly 64 KiB.
            const long testBudgetBytes = 128L * 1024L;
            SkiaImageCache.MaxCacheBytes = testBudgetBytes;
            Assert.Equal(testBudgetBytes, SkiaImageCache.MaxCacheBytes);

            for (int i = 0; i < 6; i++)
            {
                MacImageSource src = MacImageSource.CreateGradientBitmap(
                    128,
                    128,
                    MacColor.FromRgb((byte)(40 * i), 90, 200),
                    MacColor.FromRgb(20, (byte)(35 * i), 120),
                    $"budget-{i}");

                bool decoded = SkiaImageCache.Shared.WithDecodedImage(src, image =>
                {
                    Assert.Equal(128, image.Width);
                    Assert.Equal(128, image.Height);
                });
                Assert.True(decoded);

                Assert.True(
                    SkiaImageCache.CurrentCacheBytes <= SkiaImageCache.MaxCacheBytes,
                    $"CurrentCacheBytes ({SkiaImageCache.CurrentCacheBytes}) exceeded MaxCacheBytes ({SkiaImageCache.MaxCacheBytes}).");
            }

            Assert.True(SkiaImageCache.CurrentCacheBytes > 0L);
            Assert.True(SkiaImageCache.CurrentCacheBytes <= testBudgetBytes);
            Assert.True(SkiaImageCache.CachedEntryCount <= 2);

            // Lowering budget further to MinMaxCacheBytes immediately trims Shared cache.
            SkiaImageCache.MaxCacheBytes = SkiaImageCache.MinMaxCacheBytes;
            Assert.True(SkiaImageCache.CurrentCacheBytes <= SkiaImageCache.MinMaxCacheBytes);
            Assert.True(SkiaImageCache.CachedEntryCount <= 1);

            // Calling TrimExpiredRetirements must run cleanly without throwing.
            SkiaImageCache.TrimExpiredRetirements();
            SkiaImageCache.Shared.TrimRetired();
            Assert.Equal(0, SkiaImageCache.Shared.DeferredRetirementCount);
        }
        finally
        {
            SkiaImageCache.Shared.Clear();
            SkiaImageCache.MaxCacheBytes = originalMaxBytes;
        }
    }

    // -------------------------------------------------------------------------
    // 8. SkiaImageCache: Downsampled Decode & EXIF Auto-Orientation
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaImageCache_DownsampledDecodeAndExifOrientation_ProducesScaledAndOrientedImages()
    {
        using var cache = new SkiaImageCache(maxEntries: 16);

        // Part A: Downsampled PNG decode via FromBytes(..., maxW, maxH) and WithMaxDecodeSize.
        byte[] largePng = CreateSolidPngBytes(200, 100, new SKColor(20, 140, 240, 255));

        MacImageSource downsampledA = MacImageSource.FromBytes(largePng, "large.png", maxDecodeWidth: 64, maxDecodeHeight: 64);
        Assert.Equal(64, downsampledA.MaxDecodeWidth);
        Assert.Equal(64, downsampledA.MaxDecodeHeight);

        (int wA, int hA) = cache.WithDecodedImage(downsampledA, img =>
        {
            Assert.NotNull(img);
            return (img!.Width, img.Height);
        });
        Assert.True(wA <= 64 && hA <= 64, $"Expected decoded size <= 64x64, got {wA}x{hA}.");
        Assert.Equal(64, wA);
        Assert.Equal(32, hA);

        MacImageSource downsampledB = MacImageSource.FromBytes(largePng, "large-b.png").WithMaxDecodeSize(50, 50);
        (int wB, int hB) = cache.WithDecodedImage(downsampledB, img =>
        {
            Assert.NotNull(img);
            return (img!.Width, img.Height);
        });
        Assert.Equal(50, wB);
        Assert.Equal(25, hB);

        // Part B: EXIF Orientation=6 (RightTop, 90 deg CW) transforms a 24x12 (left=Red, right=Blue) JPEG into 12x24 (top=Red, bottom=Blue).
        byte[] exifRotatedJpeg = CreateExifRotatedJpegBytes(width: 24, height: 12);
        MacImageSource exifSource = MacImageSource.FromBytes(exifRotatedJpeg, "exif-rot90.jpg");

        bool decodedExif = cache.WithDecodedImage(exifSource, image =>
        {
            Assert.Equal(12, image.Width);
            Assert.Equal(24, image.Height);

            using SKBitmap? bmp = SKBitmap.FromImage(image);
            Assert.NotNull(bmp);
            SKColor topPixel = bmp!.GetPixel(6, 4);
            SKColor bottomPixel = bmp.GetPixel(6, 20);

            Assert.True(topPixel.Red > 180 && topPixel.Blue < 80, $"Expected red top half after EXIF 90 CW rotation, got {topPixel}.");
            Assert.True(bottomPixel.Blue > 180 && bottomPixel.Red < 80, $"Expected blue bottom half after EXIF 90 CW rotation, got {bottomPixel}.");
        });
        Assert.True(decodedExif);
    }

    // -------------------------------------------------------------------------
    // 9. SkiaImageCache: Mutable BGRA Buffer + NotifyPixelsChanged In-Place Refresh
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaImageCache_MutableBgraBuffer_NotifyPixelsChangedUpdatesInPlaceWithoutGrowingEntryCount()
    {
        using var cache = new SkiaImageCache(maxEntries: 8);
        const int width = 8;
        const int height = 8;
        byte[] buffer = new byte[width * height * 4];
        FillBgraBuffer(buffer, b: 0, g: 0, r: 255, a: 255); // Frame 0: solid Red

        MacImageSource mutableSource = MacImageSource.FromMutableBgraBuffer(width, height, buffer, "live-buffer");
        Assert.Equal(0L, mutableSource.PixelVersion);

        bool firstOk = cache.WithDecodedImage(mutableSource, image =>
        {
            using SKBitmap? bmp = SKBitmap.FromImage(image);
            Assert.NotNull(bmp);
            SKColor px = bmp!.GetPixel(4, 4);
            Assert.Equal(255, px.Red);
            Assert.Equal(0, px.Green);
            Assert.Equal(0, px.Blue);
        });
        Assert.True(firstOk);
        Assert.Equal(1, cache.Count);
        Assert.Equal(width * height * 4L, cache.CurrentBytes);

        // Mutate the exact same buffer in-place to solid Green and notify version change.
        FillBgraBuffer(buffer, b: 0, g: 255, r: 0, a: 255);
        mutableSource.NotifyPixelsChanged();
        Assert.Equal(1L, mutableSource.PixelVersion);

        bool secondOk = cache.WithDecodedImage(mutableSource, image =>
        {
            using SKBitmap? bmp = SKBitmap.FromImage(image);
            Assert.NotNull(bmp);
            SKColor px = bmp!.GetPixel(4, 4);
            Assert.Equal(0, px.Red);
            Assert.Equal(255, px.Green);
            Assert.Equal(0, px.Blue);
        });
        Assert.True(secondOk);

        // Entry was refreshed in-place under the same CacheId without growing Count or CurrentBytes.
        Assert.Equal(1, cache.Count);
        Assert.Equal(width * height * 4L, cache.CurrentBytes);
    }

    // -------------------------------------------------------------------------
    // 10. MacImageSource: FromStreamAsync, FromFileAsync & CancellationToken
    // -------------------------------------------------------------------------

    [Fact]
    public async Task MacImageSource_FromStreamAsyncAndFromFileAsync_LoadsImagesAndHonorsCancellation()
    {
        byte[] pngBytes = CreateSolidPngBytes(16, 12, new SKColor(255, 149, 0, 255));
        CancellationToken ct = TestContext.Current.CancellationToken;

        // 1. FromStreamAsync
        using (var ms = new MemoryStream(pngBytes))
        {
            MacImageSource fromStream = await MacImageSource.FromStreamAsync(
                ms,
                sourceName: "orange-stream.png",
                maxDecodeWidth: 12,
                maxDecodeHeight: 12,
                cancellationToken: ct);

            Assert.True(fromStream.IsEncoded);
            Assert.Equal("orange-stream.png", fromStream.SourceName);
            Assert.Equal(12, fromStream.MaxDecodeWidth);
            Assert.Equal(12, fromStream.MaxDecodeHeight);
            Assert.NotNull(fromStream.EncodedBytes);
            Assert.Equal(pngBytes.Length, fromStream.EncodedBytes!.Length);
        }

        // 2. FromFileAsync with guaranteed temp-file cleanup
        string tempPath = Path.Combine(Path.GetTempPath(), $"macui-v06rc2-{Guid.NewGuid():N}.png");
        try
        {
            File.WriteAllBytes(tempPath, pngBytes);
            MacImageSource fromFile = await MacImageSource.FromFileAsync(
                tempPath,
                maxDecodeWidth: 10,
                maxDecodeHeight: 10,
                cancellationToken: ct);

            Assert.True(fromFile.IsEncoded);
            Assert.Equal(Path.GetFileName(tempPath), fromFile.SourceName);
            Assert.Equal(10, fromFile.MaxDecodeWidth);
            Assert.Equal(10, fromFile.MaxDecodeHeight);
            Assert.Equal(pngBytes, fromFile.EncodedBytes);

            // 3. Pre-cancelled CancellationToken throws OperationCanceledException for both methods
            using var cancelledCts = new CancellationTokenSource();
            cancelledCts.Cancel();

            using var cancelledStream = new MemoryStream(pngBytes);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => MacImageSource.FromStreamAsync(cancelledStream, "cancelled.png", cancellationToken: cancelledCts.Token));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => MacImageSource.FromFileAsync(tempPath, cancellationToken: cancelledCts.Token));
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    // -------------------------------------------------------------------------
    // 11. SkiaAnimatedImageDecoder: Synthetic 2-Frame APNG (Batch TryDecode + Streaming TryOpen)
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaAnimatedImageDecoder_SyntheticTwoFrameApng_DecodesViaBothTryDecodeAndStreamingTryOpen()
    {
        byte[] apngBytes = CreateSyntheticTwoFrameApngBytes(
            width: 4,
            height: 4,
            frame0Color: new SKColor(255, 0, 0, 255),
            frame1Color: new SKColor(0, 0, 255, 255),
            frame0DelayMs: 60,
            frame1DelayMs: 90);

        // 1. Batch TryDecode
        bool batchOk = SkiaAnimatedImageDecoder.Shared.TryDecode(apngBytes, out MacAnimatedImageData? data);
        Assert.True(batchOk);
        Assert.NotNull(data);
        Assert.Equal(2, data!.FrameCount);
        Assert.Equal(0, data.RepetitionCount);
        Assert.Equal(60, data.Frames[0].DurationMs);
        Assert.Equal(90, data.Frames[1].DurationMs);

        // Premultiplied BGRA pixel (0, 0): Frame 0 = Red (B=0, G=0, R=255, A=255), Frame 1 = Blue (B=255, G=0, R=0, A=255).
        byte[] f0 = data.Frames[0].BgraPixels;
        byte[] f1 = data.Frames[1].BgraPixels;
        Assert.Equal((byte)0, f0[0]);
        Assert.Equal((byte)0, f0[1]);
        Assert.Equal((byte)255, f0[2]);
        Assert.Equal((byte)255, f0[3]);

        Assert.Equal((byte)255, f1[0]);
        Assert.Equal((byte)0, f1[1]);
        Assert.Equal((byte)0, f1[2]);
        Assert.Equal((byte)255, f1[3]);

        // 2. Streaming TryOpen into a single reusable BGRA buffer
        bool streamOk = SkiaAnimatedImageDecoder.Shared.TryOpen(apngBytes, out IMacStreamingAnimatedImage? streamImage);
        Assert.True(streamOk);
        Assert.NotNull(streamImage);

        using (streamImage!)
        {
            Assert.Equal(2, streamImage.FrameCount);
            Assert.Equal(4, streamImage.Width);
            Assert.Equal(4, streamImage.Height);
            Assert.Equal(0, streamImage.RepetitionCount);
            Assert.Equal(60, streamImage.GetFrameDurationMs(0));
            Assert.Equal(90, streamImage.GetFrameDurationMs(1));

            byte[] reusableBuffer = new byte[4 * 4 * 4];

            Assert.True(streamImage.TryCopyFrameBgra(0, reusableBuffer));
            Assert.Equal((byte)0, reusableBuffer[0]);   // B
            Assert.Equal((byte)255, reusableBuffer[2]); // R
            Assert.Equal((byte)255, reusableBuffer[3]); // A

            Assert.True(streamImage.TryCopyFrameBgra(1, reusableBuffer));
            Assert.Equal((byte)255, reusableBuffer[0]); // B
            Assert.Equal((byte)0, reusableBuffer[2]);   // R
            Assert.Equal((byte)255, reusableBuffer[3]); // A

            // Rewinding back to frame 0 overwrites the same buffer cleanly.
            Assert.True(streamImage.TryCopyFrameBgra(0, reusableBuffer));
            Assert.Equal((byte)0, reusableBuffer[0]);
            Assert.Equal((byte)255, reusableBuffer[2]);
        }

        // 3. MacImageSource.TryOpenStreamingAnimation integrates with StreamingAnimatedDecoder
        MacImageSource source = MacImageSource.FromBytes(apngBytes, "anim.apng");
        Assert.True(source.TryOpenStreamingAnimation(out IMacStreamingAnimatedImage? fromSource));
        Assert.NotNull(fromSource);
        using (fromSource!)
        {
            Assert.Equal(2, fromSource.FrameCount);
        }
    }

    // -------------------------------------------------------------------------
    // 12. MacImage: LoadFromStreamAsync, LoadFromFileAsync, ImageLoaded & FadeInOnLoad
    // -------------------------------------------------------------------------

    [Fact]
    public async Task MacImage_LoadFromStreamAsyncAndLoadFromFileAsync_PopulatesSourceFiresImageLoadedAndFadesIn()
    {
        byte[] pngBytes = CreateSolidPngBytes(20, 16, new SKColor(52, 199, 89, 255));
        CancellationToken ct = TestContext.Current.CancellationToken;

        var image = new MacImage { FadeInOnLoad = true };
        var loadedSources = new List<MacImageSource?>();
        image.ImageLoaded += src => loadedSources.Add(src);

        using (var ms = new MemoryStream(pngBytes))
        {
            await image.LoadFromStreamAsync(ms, "loaded-stream.png", maxDecodeWidth: 16, maxDecodeHeight: 16, cancellationToken: ct);
        }

        Assert.False(image.IsLoading);
        Assert.Null(image.LoadError);
        Assert.NotNull(image.Source);
        Assert.Equal("loaded-stream.png", image.Source!.SourceName);
        Assert.Same(image.Source, Assert.Single(loadedSources));
        Assert.True(image.HasActiveAnimation, "Expected fade-in animation to be active right after async load.");

        // Advance animation past the ~180ms fade-in duration.
        image.OnAnimationTick(0.25);
        Assert.False(image.HasActiveAnimation);

        // Also test LoadFromFileAsync with a temporary file cleaned up in finally.
        string tempPath = Path.Combine(Path.GetTempPath(), $"macui-image-{Guid.NewGuid():N}.png");
        try
        {
            File.WriteAllBytes(tempPath, pngBytes);
            await image.LoadFromFileAsync(tempPath, cancellationToken: ct);

            Assert.False(image.IsLoading);
            Assert.Null(image.LoadError);
            Assert.NotNull(image.Source);
            Assert.Equal(Path.GetFileName(tempPath), image.Source!.SourceName);
            Assert.Equal(2, loadedSources.Count);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    // -------------------------------------------------------------------------
    // 13. MacImage: Stale Async Load Cancellation & Cooperative Cancellation
    // -------------------------------------------------------------------------

    [Fact]
    public async Task MacImage_StaleAsyncLoadCancellation_DiscardsSupersededLoadAndHonorsLatest()
    {
        byte[] staleBytes = CreateSolidPngBytes(8, 8, new SKColor(255, 0, 0, 255));
        byte[] freshBytes = CreateSolidPngBytes(8, 8, new SKColor(0, 122, 255, 255));
        CancellationToken ct = TestContext.Current.CancellationToken;

        var image = new MacImage { FadeInOnLoad = false };
        var loadedNames = new List<string?>();
        image.ImageLoaded += src => loadedNames.Add(src?.SourceName);

        using var gatedStream = new GatedAsyncReadStream(staleBytes);
        Task staleTask = image.LoadFromStreamAsync(gatedStream, "stale.png", cancellationToken: ct);

        // Wait deterministically until the first load enters ReadAsync (IsLoading is already true).
        await gatedStream.ReadStartedTask;
        Assert.True(image.IsLoading);

        // Supersede the in-flight load with a newer fast load.
        using (var freshStream = new MemoryStream(freshBytes))
        {
            await image.LoadFromStreamAsync(freshStream, "fresh.png", cancellationToken: ct);
        }

        // First load was cooperatively cancelled and must complete cleanly without overwriting Source.
        await staleTask;
        Assert.True(gatedStream.WasCancelled);
        Assert.False(image.IsLoading);
        Assert.Null(image.LoadError);
        Assert.NotNull(image.Source);
        Assert.Equal("fresh.png", image.Source!.SourceName);
        Assert.Equal("fresh.png", Assert.Single(loadedNames));

        // Caller-initiated cancellation throws OperationCanceledException and resets IsLoading.
        using var cancelledCts = new CancellationTokenSource();
        cancelledCts.Cancel();
        using var ignoredStream = new MemoryStream(freshBytes);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => image.LoadFromStreamAsync(ignoredStream, "aborted.png", cancellationToken: cancelledCts.Token));
        Assert.False(image.IsLoading);
    }

    // -------------------------------------------------------------------------
    // 14. MacImage: Streaming Animated Playback & Detach Disposal
    // -------------------------------------------------------------------------

    [Fact]
    public void MacImage_StreamingAnimationPlayback_AdvancesFramesAndDisposesOnVisualTreeDetach()
    {
        byte[] apngBytes = CreateSyntheticTwoFrameApngBytes(
            width: 4,
            height: 4,
            frame0Color: new SKColor(255, 45, 85, 255),
            frame1Color: new SKColor(88, 86, 214, 255),
            frame0DelayMs: 50,
            frame1DelayMs: 50);

        var tracker = new TrackingStreamingDecoder(SkiaAnimatedImageDecoder.Shared);
        IMacStreamingAnimatedImageDecoder? previousDecoder = MacImageSource.StreamingAnimatedDecoder;
        try
        {
            MacImageSource.StreamingAnimatedDecoder = tracker;

            var image = new MacImage(MacImageSource.FromBytes(apngBytes, "stream.apng"))
            {
                PlayAnimation = true
            };

            Assert.True(image.IsAnimated);
            Assert.Equal(2, image.FrameCount);
            Assert.Equal(0, image.CurrentFrameIndex);
            Assert.Equal(1, tracker.OpenCount);
            Assert.Equal(0, tracker.DisposeCount);

            // Advance 60ms (> 50ms frame 0 duration) -> frame 1 decoded into single reusable buffer.
            image.OnAnimationTick(0.06);
            Assert.Equal(1, image.CurrentFrameIndex);
            Assert.True(tracker.CopyFrameCalls >= 2);

            // Render frame 1 onto Skia surface cleanly.
            var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass))
            {
                Content = image
            };
            byte[] rendered = SkiaSnapshotExporter.RenderToPngBytes(
                new MacSize(80f, 80f),
                1f,
                (canvas, size) => root.RenderToCanvas(canvas, size));
            Assert.True(rendered.Length > 64);

            // Detaching from visual tree MUST deterministically dispose the active streaming session.
            root.Content = null;
            Assert.Equal(1, tracker.DisposeCount);

            // Re-attaching seamlessly re-opens the streaming session.
            root.Content = image;
            Assert.Equal(2, tracker.OpenCount);
            Assert.True(image.IsAnimated);

            root.Content = null;
            Assert.Equal(2, tracker.DisposeCount);
        }
        finally
        {
            MacImageSource.StreamingAnimatedDecoder = previousDecoder;
        }
    }

    // -------------------------------------------------------------------------
    // 15. MacIconButton: SvgIcon & ImageIcon Rendering and Priority
    // -------------------------------------------------------------------------

    [Fact]
    public void MacIconButton_RendersSvgIconAndImageIconWithExpectedPriority()
    {
        MacSvgDocument svgDoc = MacSvgDocument.Parse(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><circle cx=\"12\" cy=\"12\" r=\"9\" fill=\"currentColor\" /></svg>");
        MacImageSource rasterIcon = MacImageSource.CreateGradientBitmap(
            16,
            16,
            MacColor.FromHex("#FF2D55"),
            MacColor.FromHex("#5856D6"),
            "btn-icon");

        var button = new MacIconButton(MacIconGlyph.Settings, MacUI.Sharp.Theme.ControlSize.Large, showBackground: true)
        {
            LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass),
            SvgIcon = svgDoc,
            ImageIcon = rasterIcon
        };
        button.Measure(new MacSize(64f, 64f));
        button.Arrange(new MacRect(0f, 0f, 36f, 36f));

        // Priority 1: SvgIcon takes precedence over ImageIcon and Icon.
        var svgCanvas = new RecordingCanvas();
        button.Render(svgCanvas);
        Assert.Equal(0, svgCanvas.SaveDepth);
        Assert.True(svgCanvas.HasCommand(nameof(IMacCanvas.DrawEllipse)));
        Assert.False(svgCanvas.HasCommand(nameof(IMacCanvas.DrawImage)));

        // Priority 2: Clearing SvgIcon renders ImageIcon via DrawImage.
        button.SvgIcon = null;
        var imgCanvas = new RecordingCanvas();
        button.Render(imgCanvas);
        Assert.Equal(0, imgCanvas.SaveDepth);
        Assert.True(imgCanvas.HasCommand(nameof(IMacCanvas.DrawImage)));

        // Priority 3: Clearing ImageIcon falls back to built-in MacIconGlyph vector path.
        button.ImageIcon = null;
        var glyphCanvas = new RecordingCanvas();
        button.Render(glyphCanvas);
        Assert.Equal(0, glyphCanvas.SaveDepth);
        Assert.True(glyphCanvas.HasCommand(nameof(IMacCanvas.DrawPath)));
        Assert.False(glyphCanvas.HasCommand(nameof(IMacCanvas.DrawImage)));

        // Verify Skia pixel rendering succeeds cleanly with SvgIcon and ImageIcon.
        button.SvgIcon = svgDoc;
        byte[] svgPng = RenderElementToPng(button, 40, 40);
        using (SKBitmap? bmp = SKBitmap.Decode(svgPng))
        {
            Assert.NotNull(bmp);
            Assert.True(CountOpaquePixels(bmp!) > 100);
        }

        button.SvgIcon = null;
        button.ImageIcon = rasterIcon;
        byte[] imgPng = RenderElementToPng(button, 40, 40);
        using (SKBitmap? bmp = SKBitmap.Decode(imgPng))
        {
            Assert.NotNull(bmp);
            Assert.True(CountOpaquePixels(bmp!) > 100);
        }
    }

    // -------------------------------------------------------------------------
    // 16. MacSvgIcon: SvgMarkup & All MacImageStretch Modes
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSvgIcon_SvgMarkupAndStretchModes_ParsesAndRendersAcrossAllStretchValues()
    {
        const string markup =
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 40 20\"><rect x=\"0\" y=\"0\" width=\"40\" height=\"20\" fill=\"#FF3B30\" /></svg>";

        var icon = new MacSvgIcon
        {
            LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass),
            SvgMarkup = markup,
            IconSize = 40f
        };

        Assert.Equal(markup, icon.SvgMarkup);
        Assert.NotNull(icon.SvgDocument);
        Assert.Equal(new MacSize(40f, 20f), icon.ViewBoxSize);

        MacImageStretch[] modes =
        {
            MacImageStretch.Uniform,
            MacImageStretch.Fill,
            MacImageStretch.None,
            MacImageStretch.UniformToFill
        };

        for (int i = 0; i < modes.Length; i++)
        {
            icon.Stretch = modes[i];
            icon.Measure(new MacSize(60f, 60f));
            icon.Arrange(new MacRect(0f, 0f, 60f, 60f));

            var canvas = new RecordingCanvas();
            icon.Render(canvas);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.True(canvas.HasCommand(nameof(IMacCanvas.DrawRect)));

            if (modes[i] == MacImageStretch.UniformToFill)
            {
                Assert.True(canvas.HasCommand(nameof(IMacCanvas.ClipRect)));
            }
            else if (modes[i] == MacImageStretch.Fill)
            {
                // Non-uniform Fill on 40x20 inside 60x60 applies non-equal Scale(1.5, 3.0).
                Assert.Contains(
                    canvas.Records,
                    r => r.Command == nameof(IMacCanvas.Scale) &&
                         Math.Abs(r.Bounds.X - 1.5f) < 0.01f &&
                         Math.Abs(r.Bounds.Y - 3.0f) < 0.01f);
            }
        }

        // Clearing SvgMarkup resets SvgDocument to null.
        icon.SvgMarkup = null;
        Assert.Null(icon.SvgDocument);
    }

    // -------------------------------------------------------------------------
    // 17. MacDrawingSurface: OnDraw, OnAnimatedDraw, IsAnimating, StepAnimation & CornerRadius Clip
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDrawingSurface_InvokesOnDrawOnAnimatedDrawAndClipsToCornerRadius()
    {
        int onDrawCalls = 0;
        int drawingEventCalls = 0;
        double observedElapsed = -1.0;
        MacRect observedBounds = MacRect.Empty;

        var surface = new MacDrawingSurface
        {
            Width = 120f,
            Height = 80f,
            ClipToBounds = true,
            CornerRadius = new MacCornerRadius(20f),
            Background = new MacSolidBrush(MacColor.FromRgb(28, 28, 30)),
            OnDraw = (canvas, bounds) =>
            {
                onDrawCalls++;
                observedBounds = bounds;
                canvas.DrawEllipse(bounds.Deflate(10f), new MacSolidBrush(MacColor.FromRgb(10, 132, 255)));
            },
            OnAnimatedDraw = (_, _, elapsed) => observedElapsed = elapsed
        };
        surface.Drawing += (_, _) => drawingEventCalls++;

        // StepAnimation advances deterministically and ignores invalid deltas.
        surface.StepAnimation(0.5);
        surface.StepAnimation(0.0);
        surface.StepAnimation(-1.0);
        surface.StepAnimation(double.NaN);
        surface.StepAnimation(double.PositiveInfinity);
        Assert.Equal(0.5, surface.ElapsedSeconds, precision: 6);

        surface.Measure(new MacSize(200f, 200f));
        surface.Arrange(new MacRect(0f, 0f, 120f, 80f));

        var rec = new RecordingCanvas();
        surface.Render(rec);
        Assert.Equal(0, rec.SaveDepth);
        Assert.Equal(1, onDrawCalls);
        Assert.Equal(1, drawingEventCalls);
        Assert.Equal(new MacRect(0f, 0f, 120f, 80f), observedBounds);
        Assert.Equal(0.5, observedElapsed, precision: 6);
        Assert.True(rec.HasCommand(nameof(IMacCanvas.ClipRoundRect)));

        // Verify CornerRadius clipping in real Skia pixels: outer corner (0, 0) stays transparent while center is opaque.
        byte[] surfacePng = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(120f, 80f),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.Transparent);
                surface.Render(canvas);
            });

        using (SKBitmap? bmp = SKBitmap.Decode(surfacePng))
        {
            Assert.NotNull(bmp);
            Assert.Equal(0, bmp!.GetPixel(0, 0).Alpha);
            Assert.Equal(255, bmp.GetPixel(60, 40).Alpha);
        }

        // Verify IsAnimating registers with MacWindowRoot.AnimationClock and advances via StepAnimations.
        var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Content = surface
        };
        surface.IsAnimating = true;
        Assert.True(surface.HasActiveAnimation);
        Assert.True(root.AnimationClock.HasActiveAnimations);

        root.StepAnimations(0.125);
        Assert.Equal(0.625, surface.ElapsedSeconds, precision: 6);

        // Detaching unregisters cleanly from AnimationClock.
        root.Content = null;
        Assert.False(root.AnimationClock.HasActiveAnimations);
    }

    // -------------------------------------------------------------------------
    // 18. SkiaSnapshotExporter: PNG, JPEG & WebP Headers + RenderToStream
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaSnapshotExporter_RenderToEncodedBytesAndStream_ProducesValidPngJpegAndWebpHeaders()
    {
        var logicalSize = new MacSize(120f, 80f);
        static void DrawSample(IMacCanvas canvas, MacSize size)
        {
            canvas.Clear(MacColor.FromRgb(245, 247, 250));
            canvas.DrawRoundRect(
                new MacRect(10f, 10f, size.Width - 20f, size.Height - 20f),
                new MacCornerRadius(12f),
                MacLinearGradientBrush.Horizontal(MacColor.FromHex("#0A84FF"), MacColor.FromHex("#BF5AF2")));
        }

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        byte[] pngBytes = SkiaSnapshotExporter.RenderToEncodedBytes(logicalSize, 1f, MacImageExportFormat.Png, 100, DrawSample);
        Assert.True(pngBytes.Length > 64);
        for (int i = 0; i < PngSignature.Length; i++)
        {
            Assert.Equal(PngSignature[i], pngBytes[i]);
        }

        using (SKBitmap? decodedPng = SKBitmap.Decode(pngBytes))
        {
            Assert.NotNull(decodedPng);
            Assert.Equal(120, decodedPng!.Width);
            Assert.Equal(80, decodedPng.Height);
        }

        // JPEG: FF D8 FF
        byte[] jpegBytes = SkiaSnapshotExporter.RenderToEncodedBytes(logicalSize, 1f, MacImageExportFormat.Jpeg, 85, DrawSample);
        Assert.True(jpegBytes.Length > 64);
        Assert.Equal((byte)0xFF, jpegBytes[0]);
        Assert.Equal((byte)0xD8, jpegBytes[1]);
        Assert.Equal((byte)0xFF, jpegBytes[2]);

        using (SKBitmap? decodedJpeg = SKBitmap.Decode(jpegBytes))
        {
            Assert.NotNull(decodedJpeg);
            Assert.Equal(120, decodedJpeg!.Width);
            Assert.Equal(80, decodedJpeg.Height);
        }

        // WebP: RIFF....WEBP
        byte[] webpBytes = SkiaSnapshotExporter.RenderToEncodedBytes(logicalSize, 1f, MacImageExportFormat.Webp, 80, DrawSample);
        Assert.True(webpBytes.Length > 32);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(webpBytes, 0, 4));
        Assert.Equal("WEBP", Encoding.ASCII.GetString(webpBytes, 8, 4));

        using (SKBitmap? decodedWebp = SKBitmap.Decode(webpBytes))
        {
            Assert.NotNull(decodedWebp);
            Assert.Equal(120, decodedWebp!.Width);
            Assert.Equal(80, decodedWebp.Height);
        }

        // RenderToStream writes directly without closing the destination stream.
        using var stream = new MemoryStream();
        SkiaSnapshotExporter.RenderToStream(stream, logicalSize, 1f, MacImageExportFormat.Png, 100, DrawSample);
        Assert.True(stream.CanWrite);
        byte[] streamedBytes = stream.ToArray();
        Assert.Equal(pngBytes, streamedBytes);
    }

    // -------------------------------------------------------------------------
    // 19. SkiaSnapshotExporter: Vector SVG & Single/Multi-Page Vector PDF
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaSnapshotExporter_RenderToSvgAndMultiPagePdf_ProducesValidVectorDocuments()
    {
        var size = new MacSize(200f, 120f);
        static void DrawVectorCard(IMacCanvas canvas, MacSize s)
        {
            canvas.DrawRoundRect(
                new MacRect(8f, 8f, s.Width - 16f, s.Height - 16f),
                new MacCornerRadius(10f),
                new MacSolidBrush(MacColor.FromHex("#007AFF")));
            canvas.DrawEllipse(
                new MacRect(24f, 24f, 40f, 40f),
                new MacSolidBrush(MacColor.White));
        }

        // 1. Vector SVG string & UTF-8 bytes
        string svg = SkiaSnapshotExporter.RenderToSvgString(size, DrawVectorCard);
        byte[] svgBytes = SkiaSnapshotExporter.RenderToSvgBytes(size, DrawVectorCard);
        Assert.Contains("<svg", svg, StringComparison.Ordinal);
        Assert.Contains("</svg>", svg, StringComparison.Ordinal);
        Assert.Equal(svg, Encoding.UTF8.GetString(svgBytes));

        // 2. Multi-page PDF with MacPdfMetadata & 2 MacPdfPages
        var metadata = new MacPdfMetadata
        {
            Title = "V0.6-RC2 Export",
            Author = "MacUI.Sharp",
            Subject = "Vector PDF Verification",
            Keywords = "macui,vector,pdf",
            Creator = "MacUI.Sharp",
            RasterDpi = 144f
        };

        var pages = new[]
        {
            new MacPdfPage(new MacSize(300f, 200f), DrawVectorCard),
            new MacPdfPage(new MacSize(400f, 260f), (canvas, s) =>
            {
                canvas.DrawRect(new MacRect(12f, 12f, s.Width - 24f, s.Height - 24f), new MacSolidBrush(MacColor.FromHex("#34C759")));
            })
        };

        byte[] multiPagePdf = SkiaSnapshotExporter.RenderToPdfBytes(pages, metadata);
        Assert.True(multiPagePdf.Length > 256);

        string pdfAscii = Encoding.ASCII.GetString(multiPagePdf);
        Assert.StartsWith("%PDF-", pdfAscii, StringComparison.Ordinal);
        Assert.Contains("%%EOF", pdfAscii, StringComparison.Ordinal);
        Assert.Equal(2, CountPdfPageDictionaries(pdfAscii));

        // 3. Single-page PDF overload
        byte[] singlePagePdf = SkiaSnapshotExporter.RenderToPdfBytes(size, DrawVectorCard, metadata);
        string singleAscii = Encoding.ASCII.GetString(singlePagePdf);
        Assert.StartsWith("%PDF-", singleAscii, StringComparison.Ordinal);
        Assert.Equal(1, CountPdfPageDictionaries(singleAscii));
    }

    // -------------------------------------------------------------------------
    // 20. MacIconGlyph: Cached Canonical Vector Paths Across Outlined & Filled Icons
    // -------------------------------------------------------------------------

    [Fact]
    public void MacIconGlyph_CachedVectorPaths_RendersMultipleOutlinedAndFilledIconsCleanly()
    {
        MacIconGlyph[] glyphs =
        {
            MacIconGlyph.Sun,
            MacIconGlyph.Settings,
            MacIconGlyph.Search,
            MacIconGlyph.Sparkles,
            MacIconGlyph.Folder,
            MacIconGlyph.ShieldCheck,
            MacIconGlyph.Rocket,
            MacIconGlyph.Terminal,
            MacIconGlyph.HeartFilled,
            MacIconGlyph.StarFilled,
            MacIconGlyph.BookmarkFilled
        };

        // Verify RecordingCanvas receives non-empty vector paths with balanced Save/Restore.
        var recording = new RecordingCanvas();
        for (int i = 0; i < glyphs.Length; i++)
        {
            MacVectorPath scaled = MacGlyphPaths.CreatePath(glyphs[i], new MacRect(0f, 0f, 24f, 24f));
            Assert.NotEmpty(scaled.Commands);

            MacGlyphPaths.DrawGlyph(
                recording,
                glyphs[i],
                new MacRect(i * 32f, 0f, 24f, 24f),
                MacColor.FromRgb(20, 20, 24),
                strokeWidth: 1.65f);
        }

        Assert.Equal(0, recording.SaveDepth);
        Assert.Equal(glyphs.Length, recording.PathDrawCount);

        // Render all icons onto a single Skia grid and confirm every icon cell draws visible pixels.
        const int cellSize = 32;
        byte[] png = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(glyphs.Length * cellSize, cellSize),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.White);
                for (int i = 0; i < glyphs.Length; i++)
                {
                    MacGlyphPaths.DrawGlyph(
                        canvas,
                        glyphs[i],
                        new MacRect(i * cellSize + 4f, 4f, 24f, 24f),
                        MacColor.FromRgb(16, 16, 20),
                        strokeWidth: 1.75f);
                }
            });

        using SKBitmap? sheet = SKBitmap.Decode(png);
        Assert.NotNull(sheet);

        for (int i = 0; i < glyphs.Length; i++)
        {
            int nonWhite = 0;
            int xStart = i * cellSize;
            for (int y = 0; y < cellSize; y++)
            {
                for (int x = xStart; x < xStart + cellSize; x++)
                {
                    SKColor px = sheet!.GetPixel(x, y);
                    if (px.Red < 240 || px.Green < 240 || px.Blue < 240)
                        nonWhite++;
                }
            }

            Assert.True(nonWhite >= 12, $"Expected icon '{glyphs[i]}' to render visible pixels, got only {nonWhite}.");
        }
    }

    // -------------------------------------------------------------------------
    // Test Helpers (5-TFM Safe: net48 through net11.0)
    // -------------------------------------------------------------------------

    private static MacVectorPath CreateCirclePath(float cx, float cy, float r)
    {
        float k = r * 0.5522847498f;
        return new MacVectorPath()
            .MoveTo(cx + r, cy)
            .CubicTo(cx + r, cy + k, cx + k, cy + r, cx, cy + r)
            .CubicTo(cx - k, cy + r, cx - r, cy + k, cx - r, cy)
            .CubicTo(cx - r, cy - k, cx - k, cy - r, cx, cy - r)
            .CubicTo(cx + k, cy - r, cx + r, cy - k, cx + r, cy)
            .Close();
    }

    private static int CountOpaquePixels(SKBitmap bitmap)
    {
        int count = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).Alpha > 0)
                    count++;
            }
        }

        return count;
    }

    private static byte[] RenderElementToPng(MacElement element, int width, int height)
    {
        return SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(width, height),
            1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.Transparent);
                element.Render(canvas);
            });
    }

    private static void FillBgraBuffer(byte[] buffer, byte b, byte g, byte r, byte a)
    {
        for (int i = 0; i + 3 < buffer.Length; i += 4)
        {
            buffer[i + 0] = b;
            buffer[i + 1] = g;
            buffer[i + 2] = r;
            buffer[i + 3] = a;
        }
    }

    private static byte[] CreateSolidPngBytes(int width, int height, SKColor color)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        bitmap.Erase(color);
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    /// <summary>
    /// Encodes a landscape JPEG (left half Red, right half Blue) and splices a standard big-endian
    /// EXIF APP1 segment with Orientation = 6 (RightTop / 90 deg clockwise) right after SOI (<c>FF D8</c>).
    /// </summary>
    private static byte[] CreateExifRotatedJpegBytes(int width, int height)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var bitmap = new SKBitmap(info);
        using (var canvas = new SKCanvas(bitmap))
        using (var redPaint = new SKPaint { Color = new SKColor(245, 20, 20, 255) })
        using (var bluePaint = new SKPaint { Color = new SKColor(20, 30, 245, 255) })
        {
            canvas.DrawRect(0f, 0f, width / 2f, height, redPaint);
            canvas.DrawRect(width / 2f, 0f, width - (width / 2f), height, bluePaint);
        }

        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData encoded = image.Encode(SKEncodedImageFormat.Jpeg, 100);
        byte[] rawJpeg = encoded.ToArray();

        // Standard big-endian TIFF EXIF APP1 segment setting tag 0x0112 (Orientation) = 6 (RightTop).
        byte[] exifApp1 =
        {
            0xFF, 0xE1, // APP1 marker
            0x00, 0x22, // Length = 34 bytes (includes these 2 length bytes)
            0x45, 0x78, 0x69, 0x66, 0x00, 0x00, // "Exif\0\0"
            0x4D, 0x4D, // "MM" (Motorola big-endian TIFF)
            0x00, 0x2A, // TIFF magic 42
            0x00, 0x00, 0x00, 0x08, // IFD0 offset = 8
            0x00, 0x01, // 1 IFD entry
            0x01, 0x12, // Tag 0x0112 = Orientation
            0x00, 0x03, // Type 3 = SHORT (2 bytes)
            0x00, 0x00, 0x00, 0x01, // Count = 1
            0x00, 0x06, 0x00, 0x00, // Value = 6 (RightTop, 90 deg CW), left-justified in 4 bytes
            0x00, 0x00, 0x00, 0x00  // Next IFD offset = 0
        };

        var result = new byte[rawJpeg.Length + exifApp1.Length];
        result[0] = rawJpeg[0]; // 0xFF
        result[1] = rawJpeg[1]; // 0xD8
        Buffer.BlockCopy(exifApp1, 0, result, 2, exifApp1.Length);
        Buffer.BlockCopy(rawJpeg, 2, result, 2 + exifApp1.Length, rawJpeg.Length - 2);
        return result;
    }

    /// <summary>
    /// Builds a valid minimal 2-frame APNG byte stream by encoding two Skia PNG frames with identical
    /// RGBA <c>IHDR</c> geometry and combining their compressed <c>IDAT</c> payloads with spec-compliant
    /// <c>acTL</c>, <c>fcTL</c>, <c>IDAT</c>, <c>fdAT</c>, and <c>IEND</c> chunks.
    /// </summary>
    private static byte[] CreateSyntheticTwoFrameApngBytes(
        int width,
        int height,
        SKColor frame0Color,
        SKColor frame1Color,
        ushort frame0DelayMs,
        ushort frame1DelayMs)
    {
        byte[] png0 = EncodeRgbaFramePng(width, height, frame0Color);
        byte[] png1 = EncodeRgbaFramePng(width, height, frame1Color);

        ExtractPngIhdrAndIdat(png0, out byte[] ihdr0, out byte[] idat0);
        ExtractPngIhdrAndIdat(png1, out byte[] ihdr1, out byte[] idat1);
        Assert.Equal(ihdr0, ihdr1);

        using var ms = new MemoryStream();
        ms.Write(PngSignature, 0, PngSignature.Length);

        // IHDR
        WritePngChunk(ms, "IHDR", ihdr0);

        // acTL: num_frames = 2, num_plays = 0 (infinite)
        var actl = new byte[8];
        WriteUInt32BE(actl, 0, 2u);
        WriteUInt32BE(actl, 4, 0u);
        WritePngChunk(ms, "acTL", actl);

        // fcTL #0 (seq = 0, precedes IDAT)
        WritePngChunk(ms, "fcTL", BuildFctlData(seq: 0u, width, height, frame0DelayMs, delayDen: 1000, disposeOp: 0, blendOp: 0));
        WritePngChunk(ms, "IDAT", idat0);

        // fcTL #1 (seq = 1) + fdAT (seq = 2 + idat1)
        WritePngChunk(ms, "fcTL", BuildFctlData(seq: 1u, width, height, frame1DelayMs, delayDen: 1000, disposeOp: 0, blendOp: 0));
        var fdat = new byte[4 + idat1.Length];
        WriteUInt32BE(fdat, 0, 2u);
        Buffer.BlockCopy(idat1, 0, fdat, 4, idat1.Length);
        WritePngChunk(ms, "fdAT", fdat);

        // IEND
        WritePngChunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    private static byte[] EncodeRgbaFramePng(int width, int height, SKColor primaryColor)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        bitmap.Erase(primaryColor);
        // Set bottom-right pixel semi-transparent so Skia consistently encodes 8-bit RGBA (colorType = 6).
        bitmap.SetPixel(width - 1, height - 1, new SKColor(primaryColor.Red, primaryColor.Green, primaryColor.Blue, 128));
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    private static void ExtractPngIhdrAndIdat(byte[] png, out byte[] ihdr, out byte[] idat)
    {
        ihdr = Array.Empty<byte>();
        using var idatStream = new MemoryStream();

        int pos = 8;
        while (pos <= png.Length - 12)
        {
            uint len = ReadUInt32BE(png, pos);
            string type = Encoding.ASCII.GetString(png, pos + 4, 4);
            int dataOffset = pos + 8;
            int dataLength = (int)len;

            if (string.Equals(type, "IHDR", StringComparison.Ordinal))
            {
                ihdr = new byte[dataLength];
                Buffer.BlockCopy(png, dataOffset, ihdr, 0, dataLength);
            }
            else if (string.Equals(type, "IDAT", StringComparison.Ordinal))
            {
                idatStream.Write(png, dataOffset, dataLength);
            }

            pos += 12 + dataLength;
        }

        idat = idatStream.ToArray();
        Assert.Equal(13, ihdr.Length);
        Assert.NotEmpty(idat);
    }

    private static byte[] BuildFctlData(
        uint seq,
        int width,
        int height,
        ushort delayNum,
        ushort delayDen,
        byte disposeOp,
        byte blendOp)
    {
        var data = new byte[26];
        WriteUInt32BE(data, 0, seq);
        WriteUInt32BE(data, 4, (uint)width);
        WriteUInt32BE(data, 8, (uint)height);
        WriteUInt32BE(data, 12, 0u);
        WriteUInt32BE(data, 16, 0u);
        data[20] = (byte)(delayNum >> 8);
        data[21] = (byte)(delayNum & 0xFF);
        data[22] = (byte)(delayDen >> 8);
        data[23] = (byte)(delayDen & 0xFF);
        data[24] = disposeOp;
        data[25] = blendOp;
        return data;
    }

    private static void WritePngChunk(Stream output, string chunkType, byte[] payload)
    {
        var header = new byte[8];
        WriteUInt32BE(header, 0, (uint)payload.Length);
        header[4] = (byte)chunkType[0];
        header[5] = (byte)chunkType[1];
        header[6] = (byte)chunkType[2];
        header[7] = (byte)chunkType[3];

        var crcInput = new byte[4 + payload.Length];
        Buffer.BlockCopy(header, 4, crcInput, 0, 4);
        if (payload.Length > 0)
            Buffer.BlockCopy(payload, 0, crcInput, 4, payload.Length);

        var crcBytes = new byte[4];
        WriteUInt32BE(crcBytes, 0, ComputeCrc32(crcInput));

        output.Write(header, 0, header.Length);
        if (payload.Length > 0)
            output.Write(payload, 0, payload.Length);
        output.Write(crcBytes, 0, crcBytes.Length);
    }

    private static uint ReadUInt32BE(byte[] buffer, int offset) =>
        ((uint)buffer[offset] << 24) |
        ((uint)buffer[offset + 1] << 16) |
        ((uint)buffer[offset + 2] << 8) |
        buffer[offset + 3];

    private static void WriteUInt32BE(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)((value >> 16) & 0xFF);
        buffer[offset + 2] = (byte)((value >> 8) & 0xFF);
        buffer[offset + 3] = (byte)(value & 0xFF);
    }

    private static uint[] BuildCrc32Table()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1u) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            }

            table[n] = c;
        }

        return table;
    }

    private static uint ComputeCrc32(byte[] data)
    {
        uint crc = 0xFFFFFFFFu;
        for (int i = 0; i < data.Length; i++)
        {
            crc = Crc32Table[(crc ^ data[i]) & 0xFFu] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static int CountPdfPageDictionaries(string pdfAscii)
    {
        const string marker = "/Type /Page";
        int count = 0;
        int searchIndex = 0;

        while (true)
        {
            int found = pdfAscii.IndexOf(marker, searchIndex, StringComparison.Ordinal);
            if (found < 0)
                break;

            int after = found + marker.Length;
            // Distinguish "/Type /Page" from "/Type /Pages"
            if (after >= pdfAscii.Length || !char.IsLetter(pdfAscii[after]))
            {
                count++;
            }

            searchIndex = after;
        }

        return count;
    }

    private sealed class GatedAsyncReadStream : Stream
    {
        private readonly byte[] _data;
        private readonly TaskCompletionSource<bool> _readStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> _releaseGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _position;
        private volatile bool _wasCancelled;

        public GatedAsyncReadStream(byte[] data)
        {
            _data = data;
        }

        public Task ReadStartedTask => _readStarted.Task;
        public bool WasCancelled => _wasCancelled;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _data.Length;
        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int remaining = _data.Length - _position;
            if (remaining <= 0)
                return 0;

            int toCopy = Math.Min(count, remaining);
            Buffer.BlockCopy(_data, _position, buffer, offset, toCopy);
            _position += toCopy;
            return toCopy;
        }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            _readStarted.TrySetResult(true);
            using (cancellationToken.Register(() =>
            {
                _wasCancelled = true;
                _releaseGate.TrySetCanceled(cancellationToken);
            }))
            {
                await _releaseGate.Task.ConfigureAwait(false);
            }

            return Read(buffer, offset, count);
        }

#if NET8_0_OR_GREATER
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            _readStarted.TrySetResult(true);
            using (cancellationToken.Register(() =>
            {
                _wasCancelled = true;
                _releaseGate.TrySetCanceled(cancellationToken);
            }))
            {
                await _releaseGate.Task.ConfigureAwait(false);
            }

            int remaining = _data.Length - _position;
            if (remaining <= 0)
                return 0;

            int toCopy = Math.Min(buffer.Length, remaining);
            _data.AsSpan(_position, toCopy).CopyTo(buffer.Span);
            _position += toCopy;
            return toCopy;
        }
#endif

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class TrackingStreamingDecoder : IMacStreamingAnimatedImageDecoder
    {
        private readonly IMacStreamingAnimatedImageDecoder _inner;

        public TrackingStreamingDecoder(IMacStreamingAnimatedImageDecoder inner)
        {
            _inner = inner;
        }

        public int OpenCount { get; private set; }
        public int CopyFrameCalls { get; private set; }
        public int DisposeCount { get; private set; }

        public bool TryOpen(byte[] encodedBytes, out IMacStreamingAnimatedImage? streamingImage)
        {
            if (!_inner.TryOpen(encodedBytes, out IMacStreamingAnimatedImage? raw) || raw is null)
            {
                streamingImage = null;
                return false;
            }

            OpenCount++;
            streamingImage = new TrackingStreamingSession(this, raw);
            return true;
        }

        private sealed class TrackingStreamingSession : IMacStreamingAnimatedImage
        {
            private readonly TrackingStreamingDecoder _owner;
            private readonly IMacStreamingAnimatedImage _inner;
            private bool _disposed;

            public TrackingStreamingSession(TrackingStreamingDecoder owner, IMacStreamingAnimatedImage inner)
            {
                _owner = owner;
                _inner = inner;
            }

            public int FrameCount => _inner.FrameCount;
            public int Width => _inner.Width;
            public int Height => _inner.Height;
            public int RepetitionCount => _inner.RepetitionCount;

            public int GetFrameDurationMs(int frameIndex) => _inner.GetFrameDurationMs(frameIndex);

            public bool TryCopyFrameBgra(int frameIndex, byte[] destinationBgraBuffer)
            {
                _owner.CopyFrameCalls++;
                return _inner.TryCopyFrameBgra(frameIndex, destinationBgraBuffer);
            }

            public void Dispose()
            {
                if (_disposed)
                    return;

                _disposed = true;
                _owner.DisposeCount++;
                _inner.Dispose();
            }
        }
    }
}
