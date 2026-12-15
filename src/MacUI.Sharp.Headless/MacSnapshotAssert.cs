using System.Globalization;
using System.Runtime.InteropServices;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Headless;

/// <summary>
/// Immutable pixel-level comparison report produced by <see cref="MacSnapshotAssert.ComparePngBytes"/>
/// and <see cref="MacSnapshotAssert.CompareGoldenFile"/> for headless visual regression testing.
/// </summary>
public sealed class MacImageDiffResult
{
    /// <summary>
    /// Initializes a new <see cref="MacImageDiffResult"/> describing pixel differences between an expected
    /// baseline image and an actual rendered image.
    /// </summary>
    /// <param name="width">Width of the actual image in pixels.</param>
    /// <param name="height">Height of the actual image in pixels.</param>
    /// <param name="expectedWidth">Width of the expected (golden) image in pixels.</param>
    /// <param name="expectedHeight">Height of the expected (golden) image in pixels.</param>
    /// <param name="totalPixels">Total number of compared pixels.</param>
    /// <param name="differentPixels">Number of pixels whose maximum per-channel delta exceeded the configured tolerance.</param>
    /// <param name="differentPixelRatio">Fraction of differing pixels in the range <c>0.0..1.0</c>.</param>
    /// <param name="maxChannelDelta">Maximum absolute channel difference (<c>0..255</c>) observed across R, G, B, and A.</param>
    /// <param name="meanAbsoluteError">Mean absolute per-channel error (<c>0.0..255.0</c>) across all pixels and all four channels.</param>
    /// <param name="diffPngBytes">Optional PNG-encoded visual diff overlay highlighting differing pixels in vivid magenta (<c>#FF00FF</c>).</param>
    public MacImageDiffResult(
        int width,
        int height,
        int expectedWidth,
        int expectedHeight,
        long totalPixels,
        long differentPixels,
        double differentPixelRatio,
        byte maxChannelDelta,
        double meanAbsoluteError,
        byte[]? diffPngBytes = null)
    {
        Width = width;
        Height = height;
        ExpectedWidth = expectedWidth;
        ExpectedHeight = expectedHeight;
        DimensionsMatch = width == expectedWidth && height == expectedHeight;
        TotalPixels = totalPixels;
        DifferentPixels = differentPixels;
        DifferentPixelRatio = differentPixelRatio;
        MaxChannelDelta = maxChannelDelta;
        MeanAbsoluteError = meanAbsoluteError;
        DiffPngBytes = diffPngBytes;
    }

    /// <summary>
    /// Gets the actual image width in physical pixels.
    /// </summary>
    public int Width { get; }

    /// <summary>
    /// Gets the actual image height in physical pixels.
    /// </summary>
    public int Height { get; }

    /// <summary>
    /// Gets the expected (golden baseline) image width in physical pixels.
    /// </summary>
    public int ExpectedWidth { get; }

    /// <summary>
    /// Gets the expected (golden baseline) image height in physical pixels.
    /// </summary>
    public int ExpectedHeight { get; }

    /// <summary>
    /// Gets a value indicating whether the actual image dimensions exactly match the expected image dimensions.
    /// </summary>
    public bool DimensionsMatch { get; }

    /// <summary>
    /// Gets the total number of pixels covered by the comparison.
    /// </summary>
    public long TotalPixels { get; }

    /// <summary>
    /// Gets the number of pixels whose maximum per-channel difference exceeded the configured tolerance.
    /// </summary>
    public long DifferentPixels { get; }

    /// <summary>
    /// Gets the ratio of differing pixels to <see cref="TotalPixels"/> in the range <c>0.0..1.0</c>.
    /// Equals <c>1.0</c> when <see cref="DimensionsMatch"/> is <see langword="false"/>.
    /// </summary>
    public double DifferentPixelRatio { get; }

    /// <summary>
    /// Gets the largest absolute single-channel delta (<c>0..255</c>) observed across B, G, R, and A channels.
    /// </summary>
    public byte MaxChannelDelta { get; }

    /// <summary>
    /// Gets the mean absolute per-channel error across all pixels and all four channels (<c>0.0..255.0</c>).
    /// </summary>
    public double MeanAbsoluteError { get; }

    /// <summary>
    /// Gets the optional PNG-encoded visual diff overlay highlighting differing pixels in vivid magenta
    /// (<c>#FF00FF</c>) when diff generation was requested; otherwise <see langword="null"/>.
    /// </summary>
    public byte[]? DiffPngBytes { get; }

    /// <summary>
    /// Determines whether this comparison result satisfies the specified pixel-ratio and per-channel tolerances.
    /// </summary>
    /// <param name="maxDifferentPixelRatio">Maximum permitted fraction of differing pixels (default <c>0.002</c>, i.e. 0.2%).</param>
    /// <param name="maxChannelDelta">Maximum permitted single-channel absolute delta (default <c>255</c>).</param>
    /// <returns>
    /// <see langword="true"/> when <see cref="DimensionsMatch"/> is <see langword="true"/>,
    /// <see cref="DifferentPixelRatio"/> &lt;= <paramref name="maxDifferentPixelRatio"/>, and
    /// <see cref="MaxChannelDelta"/> &lt;= <paramref name="maxChannelDelta"/>; otherwise <see langword="false"/>.
    /// </returns>
    public bool IsMatch(double maxDifferentPixelRatio = 0.002, byte maxChannelDelta = 255) =>
        DimensionsMatch &&
        DifferentPixelRatio <= maxDifferentPixelRatio &&
        MaxChannelDelta <= maxChannelDelta;

    /// <summary>
    /// Throws an <see cref="InvalidOperationException"/> containing detailed pixel statistics when
    /// <see cref="IsMatch"/> returns <see langword="false"/> for <paramref name="maxDifferentPixelRatio"/>.
    /// </summary>
    /// <param name="maxDifferentPixelRatio">Maximum permitted fraction of differing pixels (default <c>0.002</c>).</param>
    /// <param name="context">Optional test name or diagnostic label included in the exception message.</param>
    /// <exception cref="InvalidOperationException">Thrown when the snapshot comparison does not match within tolerance.</exception>
    public void ThrowIfMismatch(double maxDifferentPixelRatio = 0.002, string? context = null)
    {
        if (IsMatch(maxDifferentPixelRatio))
        {
            return;
        }

        string? trimmedContext = context?.Trim();
        string prefix = string.IsNullOrEmpty(trimmedContext)
            ? "Snapshot mismatch"
            : string.Format(CultureInfo.InvariantCulture, "Snapshot mismatch ({0})", trimmedContext);

        if (!DimensionsMatch)
        {
            throw new InvalidOperationException(string.Format(
                CultureInfo.InvariantCulture,
                "{0}: dimensions differ — expected {1}x{2}, actual {3}x{4} (DifferentPixelRatio={5:P3}, MaxChannelDelta={6}, MAE={7:F3}).",
                prefix,
                ExpectedWidth,
                ExpectedHeight,
                Width,
                Height,
                DifferentPixelRatio,
                MaxChannelDelta,
                MeanAbsoluteError));
        }

        throw new InvalidOperationException(string.Format(
            CultureInfo.InvariantCulture,
            "{0}: {1}/{2} pixels differed ({3:P3} > allowed {4:P3}), MaxChannelDelta={5}, MAE={6:F3}, Size={7}x{8}.",
            prefix,
            DifferentPixels,
            TotalPixels,
            DifferentPixelRatio,
            maxDifferentPixelRatio,
            MaxChannelDelta,
            MeanAbsoluteError,
            Width,
            Height));
    }

    /// <inheritdoc />
    public override string ToString()
    {
        if (!DimensionsMatch)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "MacImageDiffResult(DimensionsMismatch: Expected={0}x{1}, Actual={2}x{3}, Ratio={4:P3})",
                ExpectedWidth,
                ExpectedHeight,
                Width,
                Height,
                DifferentPixelRatio);
        }

        return string.Format(
            CultureInfo.InvariantCulture,
            "MacImageDiffResult({0}x{1}, Diff={2}/{3} [{4:P3}], MaxDelta={5}, MAE={6:F3})",
            Width,
            Height,
            DifferentPixels,
            TotalPixels,
            DifferentPixelRatio,
            MaxChannelDelta,
            MeanAbsoluteError);
    }
}

/// <summary>
/// Headless offscreen snapshot rendering, pixel-level golden PNG comparison, visual diff overlay generation,
/// and 64-bit perceptual difference-hash (dHash) assertion helpers backed by the Skia rendering API.
/// </summary>
public static class MacSnapshotAssert
{
    private const int DHashGridWidth = 9;
    private const int DHashGridHeight = 8;

    private static readonly SKSamplingOptions PerceptualHashSampling =
        new(SKFilterMode.Linear, SKMipmapMode.Linear);

    /// <summary>
    /// Lays out <paramref name="root"/> for <paramref name="logicalSize"/> and renders the complete window shell
    /// onto an offscreen software Skia surface scaled by <paramref name="dpiScale"/>, returning lossless PNG bytes.
    /// </summary>
    /// <param name="root">Window root to measure, arrange, and render.</param>
    /// <param name="logicalSize">Logical viewport size in DIPs.</param>
    /// <param name="dpiScale">Display scale factor (default <c>1.0</c>; for example <c>2.0</c> for Retina snapshots).</param>
    /// <returns>Encoded lossless PNG image bytes.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static byte[] RenderToPngBytes(MacWindowRoot root, MacSize logicalSize, float dpiScale = 1f)
    {
        if (root is null)
        {
            throw new ArgumentNullException(nameof(root));
        }

        MacHeadlessExtensions.EnsureSkiaRegistered();

        bool previousPartialRepaint = root.EnablePartialRepaint;
        root.EnablePartialRepaint = false;
        try
        {
            return SkiaSnapshotExporter.RenderToPngBytes(
                logicalSize,
                dpiScale,
                (canvas, size) =>
                {
                    // Force a full-frame repaint so repeated offscreen captures on fresh surfaces
                    // are never clipped to a prior partial dirty rectangle.
                    root.InvalidateVisual(null);
                    root.Measure(size);
                    root.Arrange(new MacRect(0f, 0f, size.Width, size.Height));
                    root.RenderToCanvas(canvas, size);
                });
        }
        finally
        {
            root.EnablePartialRepaint = previousPartialRepaint;
        }
    }

    /// <summary>
    /// Measures, arranges, and renders a standalone <paramref name="element"/> onto an offscreen software
    /// Skia surface sized to <paramref name="logicalSize"/> and scaled by <paramref name="dpiScale"/>,
    /// returning lossless PNG bytes.
    /// </summary>
    /// <param name="element">Visual element or control subtree to render.</param>
    /// <param name="logicalSize">Logical layout and snapshot surface size in DIPs.</param>
    /// <param name="dpiScale">Display scale factor (default <c>1.0</c>).</param>
    /// <param name="clearColor">Optional background clear color; defaults to <see cref="MacColor.Transparent"/> when <see langword="null"/>.</param>
    /// <returns>Encoded lossless PNG image bytes.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="element"/> is <see langword="null"/>.</exception>
    public static byte[] RenderToPngBytes(
        MacElement element,
        MacSize logicalSize,
        float dpiScale = 1f,
        MacColor? clearColor = null)
    {
        if (element is null)
        {
            throw new ArgumentNullException(nameof(element));
        }

        if (element is MacWindowRoot windowRoot && !clearColor.HasValue)
        {
            return RenderToPngBytes(windowRoot, logicalSize, dpiScale);
        }

        MacHeadlessExtensions.EnsureSkiaRegistered();

        return SkiaSnapshotExporter.RenderToPngBytes(
            logicalSize,
            dpiScale,
            (canvas, size) =>
            {
                canvas.Clear(clearColor ?? MacColor.Transparent);
                element.Measure(size);
                element.Arrange(new MacRect(0f, 0f, size.Width, size.Height));
                element.Render(canvas);
            });
    }

    /// <summary>
    /// Decodes <paramref name="expectedPng"/> and <paramref name="actualPng"/> into normalized
    /// <see cref="SKColorType.Bgra8888"/> pixel buffers and computes exact per-pixel difference metrics,
    /// optionally encoding a vivid magenta (<c>#FF00FF</c>) visual diff overlay PNG.
    /// </summary>
    /// <param name="expectedPng">Encoded PNG bytes of the expected (golden) baseline image.</param>
    /// <param name="actualPng">Encoded PNG bytes of the actual rendered image.</param>
    /// <param name="channelTolerance">Maximum per-channel absolute difference (<c>0..255</c>) tolerated before a pixel counts as different (default <c>2</c>).</param>
    /// <param name="generateDiffImage">When <see langword="true"/>, encodes a visual diff PNG into <see cref="MacImageDiffResult.DiffPngBytes"/>.</param>
    /// <returns>A <see cref="MacImageDiffResult"/> containing pixel statistics and optional diff image bytes.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="expectedPng"/> or <paramref name="actualPng"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when either payload is empty or cannot be decoded by <see cref="SKBitmap.Decode(byte[])"/>.</exception>
    public static MacImageDiffResult ComparePngBytes(
        byte[] expectedPng,
        byte[] actualPng,
        byte channelTolerance = 2,
        bool generateDiffImage = false)
    {
        if (expectedPng is null)
        {
            throw new ArgumentNullException(nameof(expectedPng));
        }

        if (actualPng is null)
        {
            throw new ArgumentNullException(nameof(actualPng));
        }

        if (expectedPng.Length == 0)
        {
            throw new ArgumentException("Expected PNG byte array cannot be empty.", nameof(expectedPng));
        }

        if (actualPng.Length == 0)
        {
            throw new ArgumentException("Actual PNG byte array cannot be empty.", nameof(actualPng));
        }

        int expectedWidth;
        int expectedHeight;
        int actualWidth;
        int actualHeight;
        bool dimensionsMatch;
        int mismatchDiffWidth = 0;
        int mismatchDiffHeight = 0;
        int mismatchDiffByteLength = 0;
        byte[]? expectedPixels = null;
        byte[]? actualPixels = null;

        // Scope decoded SKBitmap lifetimes tightly so native pixel buffers are released
        // deterministically before pixel comparison and diff PNG encoding begin.
        using (SKBitmap expectedBitmap = DecodePngBitmap(expectedPng, nameof(expectedPng)))
        using (SKBitmap actualBitmap = DecodePngBitmap(actualPng, nameof(actualPng)))
        {
            expectedWidth = expectedBitmap.Width;
            expectedHeight = expectedBitmap.Height;
            actualWidth = actualBitmap.Width;
            actualHeight = actualBitmap.Height;
            dimensionsMatch = actualWidth == expectedWidth && actualHeight == expectedHeight;

            if (dimensionsMatch)
            {
                expectedPixels = ExtractNormalizedBgra8888(expectedBitmap);
                actualPixels = ExtractNormalizedBgra8888(actualBitmap);
            }
            else if (generateDiffImage &&
                     CanAllocateDimensionMismatchDiff(
                         expectedWidth,
                         expectedHeight,
                         actualWidth,
                         actualHeight,
                         out mismatchDiffWidth,
                         out mismatchDiffHeight,
                         out mismatchDiffByteLength))
            {
                expectedPixels = ExtractNormalizedBgra8888(expectedBitmap);
                actualPixels = ExtractNormalizedBgra8888(actualBitmap);
            }
        }

        if (!dimensionsMatch)
        {
            long expectedTotalPixels = (long)expectedWidth * expectedHeight;
            long actualTotalPixels = (long)actualWidth * actualHeight;
            long mismatchedTotalPixels = Math.Max(expectedTotalPixels, actualTotalPixels);

            byte[]? mismatchDiffPng = expectedPixels is not null && actualPixels is not null
                ? BuildDimensionMismatchDiffPng(
                    expectedPixels,
                    expectedWidth,
                    expectedHeight,
                    actualPixels,
                    actualWidth,
                    actualHeight,
                    mismatchDiffWidth,
                    mismatchDiffHeight,
                    mismatchDiffByteLength,
                    channelTolerance)
                : null;

            return new MacImageDiffResult(
                width: actualWidth,
                height: actualHeight,
                expectedWidth: expectedWidth,
                expectedHeight: expectedHeight,
                totalPixels: mismatchedTotalPixels,
                differentPixels: mismatchedTotalPixels,
                differentPixelRatio: 1.0,
                maxChannelDelta: byte.MaxValue,
                meanAbsoluteError: 255.0,
                diffPngBytes: mismatchDiffPng);
        }

        byte[] expectedBuffer = expectedPixels!;
        byte[] actualBuffer = actualPixels!;

        int totalBytes = expectedBuffer.Length;
        long totalPixels = (long)actualWidth * actualHeight;
        byte[]? diffPixels = generateDiffImage ? new byte[totalBytes] : null;

        long differentPixels = 0;
        long totalAbsChannelDiff = 0;
        int maxChannelDelta = 0;
        int tolerance = channelTolerance;

        for (int i = 0; i < totalBytes; i += 4)
        {
            int expB = expectedBuffer[i];
            int expG = expectedBuffer[i + 1];
            int expR = expectedBuffer[i + 2];
            int expA = expectedBuffer[i + 3];

            int actB = actualBuffer[i];
            int actG = actualBuffer[i + 1];
            int actR = actualBuffer[i + 2];
            int actA = actualBuffer[i + 3];

            int dB = expB >= actB ? expB - actB : actB - expB;
            int dG = expG >= actG ? expG - actG : actG - expG;
            int dR = expR >= actR ? expR - actR : actR - expR;
            int dA = expA >= actA ? expA - actA : actA - expA;

            totalAbsChannelDiff += dB + dG + dR + dA;

            int pixelMaxDelta = dB;
            if (dG > pixelMaxDelta) pixelMaxDelta = dG;
            if (dR > pixelMaxDelta) pixelMaxDelta = dR;
            if (dA > pixelMaxDelta) pixelMaxDelta = dA;

            if (pixelMaxDelta > maxChannelDelta)
            {
                maxChannelDelta = pixelMaxDelta;
            }

            bool isDifferent = pixelMaxDelta > tolerance;
            if (isDifferent)
            {
                differentPixels++;
            }

            if (diffPixels is not null)
            {
                if (isDifferent)
                {
                    // Vivid magenta (#FF00FF) highlight in BGRA8888 byte order.
                    diffPixels[i] = 255;
                    diffPixels[i + 1] = 0;
                    diffPixels[i + 2] = 255;
                    diffPixels[i + 3] = 255;
                }
                else
                {
                    // Dimmed grayscale context from the actual frame to keep layout recognizable.
                    byte luma = (byte)(((actR * 77) + (actG * 150) + (actB * 29)) >> 8);
                    byte dimmed = (byte)(luma >> 1);
                    diffPixels[i] = dimmed;
                    diffPixels[i + 1] = dimmed;
                    diffPixels[i + 2] = dimmed;
                    diffPixels[i + 3] = 255;
                }
            }
        }

        double differentPixelRatio = totalPixels > 0 ? (double)differentPixels / totalPixels : 0.0;
        double meanAbsoluteError = totalPixels > 0 ? totalAbsChannelDiff / (totalPixels * 4.0) : 0.0;
        byte[]? diffPngBytes = diffPixels is not null
            ? EncodeBgraToPngBytes(diffPixels, actualWidth, actualHeight)
            : null;

        return new MacImageDiffResult(
            width: actualWidth,
            height: actualHeight,
            expectedWidth: expectedWidth,
            expectedHeight: expectedHeight,
            totalPixels: totalPixels,
            differentPixels: differentPixels,
            differentPixelRatio: differentPixelRatio,
            maxChannelDelta: (byte)maxChannelDelta,
            meanAbsoluteError: meanAbsoluteError,
            diffPngBytes: diffPngBytes);
    }

    /// <summary>
    /// Compares <paramref name="actualPng"/> against the golden baseline PNG stored at <paramref name="goldenPngPath"/>.
    /// When the golden file does not exist and <paramref name="updateGoldenIfMissing"/> is <see langword="true"/>,
    /// creates any missing parent directories, writes <paramref name="actualPng"/> as the new baseline, and returns
    /// an exact-match <see cref="MacImageDiffResult"/>.
    /// </summary>
    /// <param name="goldenPngPath">File system path to the golden PNG baseline.</param>
    /// <param name="actualPng">Encoded PNG bytes of the actual rendered image.</param>
    /// <param name="maxDifferentPixelRatio">Validated maximum different pixel ratio in <c>[0.0, 1.0]</c> (default <c>0.002</c>).</param>
    /// <param name="channelTolerance">Maximum per-channel absolute difference tolerated before a pixel counts as different (default <c>2</c>).</param>
    /// <param name="updateGoldenIfMissing">When <see langword="true"/> and <paramref name="goldenPngPath"/> does not exist, records <paramref name="actualPng"/> on disk and returns an exact match.</param>
    /// <param name="generateDiffImage">When <see langword="true"/>, encodes a visual diff PNG into <see cref="MacImageDiffResult.DiffPngBytes"/>.</param>
    /// <returns>A <see cref="MacImageDiffResult"/> describing the comparison against the golden baseline.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="goldenPngPath"/> is null/empty or <paramref name="actualPng"/> is empty or invalid PNG data.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="actualPng"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxDifferentPixelRatio"/> is outside <c>[0.0, 1.0]</c>.</exception>
    /// <exception cref="FileNotFoundException">Thrown when <paramref name="goldenPngPath"/> does not exist and <paramref name="updateGoldenIfMissing"/> is <see langword="false"/>.</exception>
    public static MacImageDiffResult CompareGoldenFile(
        string goldenPngPath,
        byte[] actualPng,
        double maxDifferentPixelRatio = 0.002,
        byte channelTolerance = 2,
        bool updateGoldenIfMissing = false,
        bool generateDiffImage = false)
    {
        if (string.IsNullOrWhiteSpace(goldenPngPath))
        {
            throw new ArgumentException("Golden PNG path cannot be null or empty.", nameof(goldenPngPath));
        }

        if (actualPng is null)
        {
            throw new ArgumentNullException(nameof(actualPng));
        }

        if (actualPng.Length == 0)
        {
            throw new ArgumentException("Actual PNG byte array cannot be empty.", nameof(actualPng));
        }

        if (double.IsNaN(maxDifferentPixelRatio) || maxDifferentPixelRatio < 0.0 || maxDifferentPixelRatio > 1.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxDifferentPixelRatio),
                maxDifferentPixelRatio,
                "Maximum different pixel ratio must be within [0.0, 1.0].");
        }

        string fullPath = Path.GetFullPath(goldenPngPath);
        if (!File.Exists(fullPath))
        {
            if (!updateGoldenIfMissing)
            {
                throw new FileNotFoundException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Golden snapshot file not found: '{0}'. Pass updateGoldenIfMissing: true to record a new baseline.",
                        fullPath),
                    fullPath);
            }

            int width;
            int height;
            byte[]? actualPixels = null;

            using (SKBitmap actualBitmap = DecodePngBitmap(actualPng, nameof(actualPng)))
            {
                width = actualBitmap.Width;
                height = actualBitmap.Height;
                if (generateDiffImage)
                {
                    actualPixels = ExtractNormalizedBgra8888(actualBitmap);
                }
            }

            string? directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllBytes(fullPath, actualPng);

            long totalPixels = (long)width * height;
            byte[]? diffPngBytes = actualPixels is not null
                ? BuildExactMatchDiffPng(actualPixels, width, height)
                : null;

            return new MacImageDiffResult(
                width: width,
                height: height,
                expectedWidth: width,
                expectedHeight: height,
                totalPixels: totalPixels,
                differentPixels: 0,
                differentPixelRatio: 0.0,
                maxChannelDelta: 0,
                meanAbsoluteError: 0.0,
                diffPngBytes: diffPngBytes);
        }

        byte[] expectedPng = File.ReadAllBytes(fullPath);
        return ComparePngBytes(expectedPng, actualPng, channelTolerance, generateDiffImage);
    }

    /// <summary>
    /// Computes a 64-bit horizontal gradient perceptual difference hash (dHash) from <paramref name="pngBytes"/>
    /// by resampling the decoded image to a 9x8 grayscale grid and comparing adjacent horizontal luminance pairs.
    /// Useful for resilient cross-DPI and cross-platform font-hinting similarity checks.
    /// </summary>
    /// <param name="pngBytes">Encoded PNG image bytes.</param>
    /// <returns>A 64-bit perceptual difference hash where each bit records whether pixel <c>(x + 1, y)</c> is brighter than <c>(x, y)</c>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="pngBytes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="pngBytes"/> is empty or cannot be decoded.</exception>
    public static ulong ComputePerceptualHash64(byte[] pngBytes)
    {
        if (pngBytes is null)
        {
            throw new ArgumentNullException(nameof(pngBytes));
        }

        if (pngBytes.Length == 0)
        {
            throw new ArgumentException("PNG byte array cannot be empty.", nameof(pngBytes));
        }

        byte[] sampleBgra;
        using (SKBitmap decoded = DecodePngBitmap(pngBytes, nameof(pngBytes)))
        {
            var sampleInfo = new SKImageInfo(DHashGridWidth, DHashGridHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            using (SKBitmap? resized = decoded.Resize(sampleInfo, PerceptualHashSampling))
            {
                if (resized is not null &&
                    resized.Width == DHashGridWidth &&
                    resized.Height == DHashGridHeight &&
                    resized.GetPixels() != IntPtr.Zero)
                {
                    sampleBgra = ExtractNormalizedBgra8888(resized);
                }
                else
                {
                    byte[] sourceBgra = ExtractNormalizedBgra8888(decoded);
                    sampleBgra = BoxResampleBgra8888(
                        sourceBgra,
                        decoded.Width,
                        decoded.Height,
                        DHashGridWidth,
                        DHashGridHeight);
                }
            }
        }

        var luminance = new int[DHashGridWidth * DHashGridHeight];
        for (int p = 0; p < luminance.Length; p++)
        {
            int offset = p * 4;
            int b = sampleBgra[offset];
            int g = sampleBgra[offset + 1];
            int r = sampleBgra[offset + 2];
            // Rec. 601 fixed-point perceptual luminance (299*R + 587*G + 114*B).
            luminance[p] = (299 * r) + (587 * g) + (114 * b);
        }

        ulong hash = 0UL;
        int bitIndex = 0;
        for (int y = 0; y < DHashGridHeight; y++)
        {
            int rowOffset = y * DHashGridWidth;
            for (int x = 0; x < DHashGridWidth - 1; x++)
            {
                if (luminance[rowOffset + x + 1] > luminance[rowOffset + x])
                {
                    hash |= 1UL << bitIndex;
                }

                bitIndex++;
            }
        }

        return hash;
    }

    /// <summary>
    /// Computes the bitwise Hamming distance (<c>0..64</c>) between two 64-bit perceptual hashes.
    /// </summary>
    /// <param name="hashA">First 64-bit perceptual hash.</param>
    /// <param name="hashB">Second 64-bit perceptual hash.</param>
    /// <returns>The number of differing bit positions in the inclusive range <c>0..64</c>.</returns>
    public static int HammingDistance(ulong hashA, ulong hashB)
    {
        ulong diff = hashA ^ hashB;
        int distance = 0;
        while (diff != 0UL)
        {
            diff &= diff - 1UL;
            distance++;
        }

        return distance;
    }

    private static SKBitmap DecodePngBitmap(byte[] pngBytes, string paramName)
    {
        SKBitmap? decoded = null;
        try
        {
            decoded = SKBitmap.Decode(pngBytes);
            if (decoded is null ||
                decoded.Width <= 0 ||
                decoded.Height <= 0 ||
                decoded.GetPixels() == IntPtr.Zero)
            {
                decoded?.Dispose();
                decoded = null;
                throw new ArgumentException("Failed to decode PNG image bytes.", paramName);
            }

            SKBitmap result = decoded;
            decoded = null;
            return result;
        }
        catch (ArgumentException)
        {
            decoded?.Dispose();
            throw;
        }
        catch (Exception ex)
        {
            decoded?.Dispose();
            throw new ArgumentException("Failed to decode PNG image bytes.", paramName, ex);
        }
    }

    private static byte[] ExtractNormalizedBgra8888(SKBitmap bitmap)
    {
        int width = bitmap.Width;
        int height = bitmap.Height;
        long tightRowBytesLong = (long)width * 4L;
        long totalBytesLong = tightRowBytesLong * height;
        if (totalBytesLong <= 0L || totalBytesLong > int.MaxValue)
        {
            throw new InvalidOperationException(string.Format(
                CultureInfo.InvariantCulture,
                "Decoded bitmap dimensions ({0}x{1}) exceed supported pixel buffer limits.",
                width,
                height));
        }

        int tightRowBytes = (int)tightRowBytesLong;
        int totalBytes = (int)totalBytesLong;

        if (bitmap.ColorType == SKColorType.Bgra8888 &&
            (bitmap.AlphaType == SKAlphaType.Premul || bitmap.AlphaType == SKAlphaType.Opaque) &&
            bitmap.RowBytes >= tightRowBytes)
        {
            IntPtr srcPtr = bitmap.GetPixels();
            if (srcPtr != IntPtr.Zero)
            {
                return CopyTightBgraPixels(srcPtr, bitmap.RowBytes, tightRowBytes, height, totalBytes);
            }
        }

        var targetInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var converted = new SKBitmap(targetInfo);
        IntPtr convertedPtr = converted.GetPixels();
        if (convertedPtr == IntPtr.Zero)
        {
            throw new InvalidOperationException("Failed to allocate normalized BGRA8888 Skia pixel buffer.");
        }

        bool copied = false;
        using (SKPixmap? sourcePixmap = bitmap.PeekPixels())
        {
            if (sourcePixmap is not null)
            {
                copied = sourcePixmap.ReadPixels(targetInfo, convertedPtr, converted.RowBytes);
            }
        }

        if (!copied)
        {
            using var canvas = new SKCanvas(converted);
            using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(bitmap, 0f, 0f, paint);
            canvas.Flush();
        }

        return CopyTightBgraPixels(convertedPtr, converted.RowBytes, tightRowBytes, height, totalBytes);
    }

    private static byte[] CopyTightBgraPixels(
        IntPtr sourcePtr,
        int sourceRowBytes,
        int tightRowBytes,
        int height,
        int totalBytes)
    {
        if (sourceRowBytes < tightRowBytes)
        {
            throw new InvalidOperationException(string.Format(
                CultureInfo.InvariantCulture,
                "Source Skia bitmap row stride ({0} bytes) is smaller than required row size ({1} bytes).",
                sourceRowBytes,
                tightRowBytes));
        }

        var buffer = new byte[totalBytes];
        if (sourceRowBytes == tightRowBytes)
        {
            Marshal.Copy(sourcePtr, buffer, 0, totalBytes);
            return buffer;
        }

        IntPtr rowPtr = sourcePtr;
        int dstOffset = 0;
        for (int y = 0; y < height; y++)
        {
            Marshal.Copy(rowPtr, buffer, dstOffset, tightRowBytes);
            rowPtr = IntPtr.Add(rowPtr, sourceRowBytes);
            dstOffset += tightRowBytes;
        }

        return buffer;
    }

    private static byte[] EncodeBgraToPngBytes(byte[] bgraPixels, int width, int height)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        IntPtr destPtr = bitmap.GetPixels();
        if (destPtr == IntPtr.Zero)
        {
            throw new InvalidOperationException("Failed to allocate Skia bitmap for diff PNG encoding.");
        }

        int tightRowBytes = width * 4;
        int bitmapRowBytes = bitmap.RowBytes;
        if (bitmapRowBytes < tightRowBytes)
        {
            throw new InvalidOperationException(string.Format(
                CultureInfo.InvariantCulture,
                "Destination Skia bitmap row stride ({0} bytes) is smaller than required row size ({1} bytes).",
                bitmapRowBytes,
                tightRowBytes));
        }

        if (bitmapRowBytes == tightRowBytes)
        {
            Marshal.Copy(bgraPixels, 0, destPtr, bgraPixels.Length);
        }
        else
        {
            IntPtr rowPtr = destPtr;
            int srcOffset = 0;
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(bgraPixels, srcOffset, rowPtr, tightRowBytes);
                rowPtr = IntPtr.Add(rowPtr, bitmapRowBytes);
                srcOffset += tightRowBytes;
            }
        }

        bitmap.SetImmutable();
        using SKImage? image = SKImage.FromBitmap(bitmap);
        if (image is null)
        {
            throw new InvalidOperationException("Failed to create Skia image for diff PNG encoding.");
        }

        using SKData? encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        if (encoded is null)
        {
            throw new InvalidOperationException("Failed to encode visual diff overlay as PNG.");
        }

        return encoded.ToArray();
    }

    private static byte[] BuildExactMatchDiffPng(byte[] actualPixels, int width, int height)
    {
        var diffPixels = new byte[actualPixels.Length];
        for (int i = 0; i < actualPixels.Length; i += 4)
        {
            int b = actualPixels[i];
            int g = actualPixels[i + 1];
            int r = actualPixels[i + 2];
            byte luma = (byte)(((r * 77) + (g * 150) + (b * 29)) >> 8);
            byte dimmed = (byte)(luma >> 1);
            diffPixels[i] = dimmed;
            diffPixels[i + 1] = dimmed;
            diffPixels[i + 2] = dimmed;
            diffPixels[i + 3] = 255;
        }

        return EncodeBgraToPngBytes(diffPixels, width, height);
    }

    private static bool CanAllocateDimensionMismatchDiff(
        int expectedWidth,
        int expectedHeight,
        int actualWidth,
        int actualHeight,
        out int diffWidth,
        out int diffHeight,
        out int diffByteLength)
    {
        diffWidth = Math.Max(expectedWidth, actualWidth);
        diffHeight = Math.Max(expectedHeight, actualHeight);
        long diffBytesLong = (long)diffWidth * diffHeight * 4L;
        if (diffBytesLong <= 0L ||
            diffBytesLong > int.MaxValue ||
            diffWidth > SkiaSnapshotExporter.MaxSnapshotDimensionPx ||
            diffHeight > SkiaSnapshotExporter.MaxSnapshotDimensionPx)
        {
            diffByteLength = 0;
            return false;
        }

        diffByteLength = (int)diffBytesLong;
        return true;
    }

    private static byte[] BuildDimensionMismatchDiffPng(
        byte[] expectedPixels,
        int expectedWidth,
        int expectedHeight,
        byte[] actualPixels,
        int actualWidth,
        int actualHeight,
        int diffWidth,
        int diffHeight,
        int diffByteLength,
        byte channelTolerance)
    {
        var diffPixels = new byte[diffByteLength];

        int minWidth = Math.Min(expectedWidth, actualWidth);
        int minHeight = Math.Min(expectedHeight, actualHeight);
        int tolerance = channelTolerance;

        for (int y = 0; y < diffHeight; y++)
        {
            int diffRowOffset = y * diffWidth * 4;
            bool inOverlapY = y < minHeight;
            int expRowOffset = inOverlapY ? y * expectedWidth * 4 : 0;
            int actRowOffset = inOverlapY ? y * actualWidth * 4 : 0;

            for (int x = 0; x < diffWidth; x++)
            {
                int dst = diffRowOffset + (x * 4);
                if (inOverlapY && x < minWidth)
                {
                    int expIdx = expRowOffset + (x * 4);
                    int actIdx = actRowOffset + (x * 4);

                    int expB = expectedPixels[expIdx];
                    int expG = expectedPixels[expIdx + 1];
                    int expR = expectedPixels[expIdx + 2];
                    int expA = expectedPixels[expIdx + 3];

                    int actB = actualPixels[actIdx];
                    int actG = actualPixels[actIdx + 1];
                    int actR = actualPixels[actIdx + 2];
                    int actA = actualPixels[actIdx + 3];

                    int dB = expB >= actB ? expB - actB : actB - expB;
                    int dG = expG >= actG ? expG - actG : actG - expG;
                    int dR = expR >= actR ? expR - actR : actR - expR;
                    int dA = expA >= actA ? expA - actA : actA - expA;

                    int pixelMaxDelta = dB;
                    if (dG > pixelMaxDelta) pixelMaxDelta = dG;
                    if (dR > pixelMaxDelta) pixelMaxDelta = dR;
                    if (dA > pixelMaxDelta) pixelMaxDelta = dA;

                    if (pixelMaxDelta > tolerance)
                    {
                        diffPixels[dst] = 255;
                        diffPixels[dst + 1] = 0;
                        diffPixels[dst + 2] = 255;
                        diffPixels[dst + 3] = 255;
                    }
                    else
                    {
                        byte luma = (byte)(((actR * 77) + (actG * 150) + (actB * 29)) >> 8);
                        byte dimmed = (byte)(luma >> 1);
                        diffPixels[dst] = dimmed;
                        diffPixels[dst + 1] = dimmed;
                        diffPixels[dst + 2] = dimmed;
                        diffPixels[dst + 3] = 255;
                    }
                }
                else
                {
                    // Region outside the shared intersection is highlighted in vivid magenta (#FF00FF).
                    diffPixels[dst] = 255;
                    diffPixels[dst + 1] = 0;
                    diffPixels[dst + 2] = 255;
                    diffPixels[dst + 3] = 255;
                }
            }
        }

        return EncodeBgraToPngBytes(diffPixels, diffWidth, diffHeight);
    }

    private static byte[] BoxResampleBgra8888(
        byte[] sourceBgra,
        int sourceWidth,
        int sourceHeight,
        int targetWidth,
        int targetHeight)
    {
        var result = new byte[targetWidth * targetHeight * 4];
        int sourceRowBytes = sourceWidth * 4;

        for (int dy = 0; dy < targetHeight; dy++)
        {
            double y0 = (double)dy * sourceHeight / targetHeight;
            double y1 = (double)(dy + 1) * sourceHeight / targetHeight;
            int syStart = Math.Max(0, Math.Min(sourceHeight - 1, (int)Math.Floor(y0)));
            int syEnd = Math.Max(syStart + 1, Math.Min(sourceHeight, (int)Math.Ceiling(y1)));

            for (int dx = 0; dx < targetWidth; dx++)
            {
                double x0 = (double)dx * sourceWidth / targetWidth;
                double x1 = (double)(dx + 1) * sourceWidth / targetWidth;
                int sxStart = Math.Max(0, Math.Min(sourceWidth - 1, (int)Math.Floor(x0)));
                int sxEnd = Math.Max(sxStart + 1, Math.Min(sourceWidth, (int)Math.Ceiling(x1)));

                long sumB = 0;
                long sumG = 0;
                long sumR = 0;
                long sumA = 0;
                long count = 0;

                for (int sy = syStart; sy < syEnd; sy++)
                {
                    int rowOffset = sy * sourceRowBytes;
                    for (int sx = sxStart; sx < sxEnd; sx++)
                    {
                        int srcIdx = rowOffset + (sx * 4);
                        sumB += sourceBgra[srcIdx];
                        sumG += sourceBgra[srcIdx + 1];
                        sumR += sourceBgra[srcIdx + 2];
                        sumA += sourceBgra[srcIdx + 3];
                        count++;
                    }
                }

                int dstIdx = ((dy * targetWidth) + dx) * 4;
                if (count > 0)
                {
                    long half = count >> 1;
                    result[dstIdx] = (byte)((sumB + half) / count);
                    result[dstIdx + 1] = (byte)((sumG + half) / count);
                    result[dstIdx + 2] = (byte)((sumR + half) / count);
                    result[dstIdx + 3] = (byte)((sumA + half) / count);
                }
            }
        }

        return result;
    }
}
