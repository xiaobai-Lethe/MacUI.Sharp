using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Offscreen high-DPI multi-format raster (PNG, WebP, JPEG), vector SVG, and multi-page vector PDF
/// exporter for visual regression testing, headless preview generation, document output, and automated
/// UI gallery rendering.
/// </summary>
public static class SkiaSnapshotExporter
{
    /// <summary>
    /// Maximum rendered snapshot dimension (in physical pixels) permitted along either axis
    /// to prevent integer overflow or runaway offscreen surface allocation.
    /// </summary>
    public const int MaxSnapshotDimensionPx = 16384;

    /// <summary>
    /// Renders the drawing callback onto an offscreen software surface scaled by <paramref name="dpiScale"/>
    /// and encodes the result as lossless PNG bytes.
    /// </summary>
    public static byte[] RenderToPngBytes(MacSize logicalSize, float dpiScale, Action<IMacCanvas, MacSize> draw) =>
        RenderToEncodedBytes(logicalSize, dpiScale, MacImageExportFormat.Png, 100, draw);

    /// <summary>
    /// Renders the drawing callback onto an offscreen high-DPI surface and saves the PNG image to
    /// <paramref name="outputPath"/>, automatically creating any missing parent directories.
    /// </summary>
    public static void RenderToPngFile(
        string outputPath,
        MacSize logicalSize,
        float dpiScale,
        Action<IMacCanvas, MacSize> draw) =>
        RenderToFile(outputPath, logicalSize, dpiScale, MacImageExportFormat.Png, 100, draw);

    /// <summary>
    /// Renders the drawing callback onto an offscreen software surface scaled by <paramref name="dpiScale"/>
    /// and encodes the result in the requested <paramref name="format"/> using <paramref name="quality"/>
    /// (clamped to the inclusive range <c>1..100</c>).
    /// </summary>
    public static byte[] RenderToEncodedBytes(
        MacSize logicalSize,
        float dpiScale,
        MacImageExportFormat format,
        int quality,
        Action<IMacCanvas, MacSize> draw)
    {
        using SKData encoded = RenderToEncodedData(logicalSize, dpiScale, format, quality, draw);
        return encoded.ToArray();
    }

    /// <summary>
    /// Renders the drawing callback onto an offscreen software surface scaled by <paramref name="dpiScale"/>
    /// and writes the encoded <paramref name="format"/> image data directly to <paramref name="destination"/>
    /// without closing the stream.
    /// </summary>
    public static void RenderToStream(
        Stream destination,
        MacSize logicalSize,
        float dpiScale,
        MacImageExportFormat format,
        int quality,
        Action<IMacCanvas, MacSize> draw)
    {
        ValidateDestinationStream(destination);

        using SKData encoded = RenderToEncodedData(logicalSize, dpiScale, format, quality, draw);
        encoded.SaveTo(destination);
    }

    /// <summary>
    /// Renders the drawing callback onto an offscreen high-DPI surface and saves the encoded
    /// <paramref name="format"/> image to <paramref name="outputPath"/>, automatically creating any
    /// missing parent directories.
    /// </summary>
    public static void RenderToFile(
        string outputPath,
        MacSize logicalSize,
        float dpiScale,
        MacImageExportFormat format,
        int quality,
        Action<IMacCanvas, MacSize> draw)
    {
        string fullPath = ResolveOutputPath(outputPath);
        byte[] encodedBytes = RenderToEncodedBytes(logicalSize, dpiScale, format, quality, draw);
        EnsureParentDirectory(fullPath);
        File.WriteAllBytes(fullPath, encodedBytes);
    }

    /// <summary>
    /// Renders the drawing callback onto a vector <see cref="SKSvgCanvas"/> sized to
    /// <paramref name="logicalSize"/> and returns the UTF-8 encoded SVG document bytes.
    /// </summary>
    public static byte[] RenderToSvgBytes(MacSize logicalSize, Action<IMacCanvas, MacSize> draw)
    {
        if (draw is null)
        {
            throw new ArgumentNullException(nameof(draw));
        }

        ValidateLogicalSize(logicalSize, nameof(logicalSize));

        using var _ = SkiaFontCache.SuppressLcdSubpixel();
        using var memoryStream = new MemoryStream();
        using (var wstream = new SKManagedWStream(memoryStream, disposeManagedStream: false))
        {
            var bounds = new SKRect(0f, 0f, logicalSize.Width, logicalSize.Height);
            using (SKCanvas? svgCanvas = SKSvgCanvas.Create(bounds, wstream))
            {
                if (svgCanvas is null)
                {
                    throw new InvalidOperationException("Failed to create Skia SVG canvas.");
                }

                using var macCanvas = new SkiaMacCanvas(svgCanvas);
                macCanvas.Save();
                draw(macCanvas, logicalSize);
                macCanvas.Restore();
            }

            wstream.Flush();
        }

        return memoryStream.ToArray();
    }

    /// <summary>
    /// Renders the drawing callback onto a vector <see cref="SKSvgCanvas"/> sized to
    /// <paramref name="logicalSize"/> and returns the UTF-8 decoded SVG markup string.
    /// </summary>
    public static string RenderToSvgString(MacSize logicalSize, Action<IMacCanvas, MacSize> draw)
    {
        byte[] svgBytes = RenderToSvgBytes(logicalSize, draw);
        return Encoding.UTF8.GetString(svgBytes);
    }

    /// <summary>
    /// Renders the drawing callback onto a vector <see cref="SKSvgCanvas"/> sized to
    /// <paramref name="logicalSize"/> and writes the UTF-8 SVG document to <paramref name="outputPath"/>,
    /// automatically creating any missing parent directories.
    /// </summary>
    public static void RenderToSvgFile(string outputPath, MacSize logicalSize, Action<IMacCanvas, MacSize> draw)
    {
        string fullPath = ResolveOutputPath(outputPath);
        byte[] svgBytes = RenderToSvgBytes(logicalSize, draw);
        EnsureParentDirectory(fullPath);
        File.WriteAllBytes(fullPath, svgBytes);
    }

    /// <summary>
    /// Renders one or more vector <paramref name="pages"/> into a multi-page PDF document using
    /// <see cref="SKDocument"/> and returns the encoded PDF bytes.
    /// </summary>
    public static byte[] RenderToPdfBytes(IReadOnlyList<MacPdfPage> pages, MacPdfMetadata? metadata = null)
    {
        ValidatePdfPages(pages);

        using var memoryStream = new MemoryStream();
        RenderToPdfStream(memoryStream, pages, metadata);
        return memoryStream.ToArray();
    }

    /// <summary>
    /// Convenience overload that renders a single vector PDF page of size <paramref name="pageSize"/>
    /// using <paramref name="draw"/> and returns the encoded PDF bytes.
    /// </summary>
    public static byte[] RenderToPdfBytes(
        MacSize pageSize,
        Action<IMacCanvas, MacSize> draw,
        MacPdfMetadata? metadata = null)
    {
        var page = new MacPdfPage(pageSize, draw);
        return RenderToPdfBytes(new[] { page }, metadata);
    }

    /// <summary>
    /// Renders one or more vector <paramref name="pages"/> into a multi-page PDF document and writes
    /// the finalized PDF directly to <paramref name="destination"/> without closing the stream.
    /// </summary>
    public static void RenderToPdfStream(
        Stream destination,
        IReadOnlyList<MacPdfPage> pages,
        MacPdfMetadata? metadata = null)
    {
        ValidateDestinationStream(destination);
        ValidatePdfPages(pages);

        using var _ = SkiaFontCache.SuppressLcdSubpixel();
        using var wstream = new SKManagedWStream(destination, disposeManagedStream: false);
        using (SKDocument? document = metadata is not null
            ? SKDocument.CreatePdf(wstream, CreateSkiaPdfMetadata(metadata))
            : SKDocument.CreatePdf(wstream))
        {
            if (document is null)
            {
                throw new InvalidOperationException("Failed to create Skia PDF document.");
            }

            bool completed = false;
            try
            {
                for (int i = 0; i < pages.Count; i++)
                {
                    MacPdfPage page = pages[i];
                    SKCanvas? pageCanvas = document.BeginPage(page.PageSize.Width, page.PageSize.Height);
                    if (pageCanvas is null)
                    {
                        throw new InvalidOperationException($"Failed to begin PDF page {i + 1}.");
                    }

                    using (var macCanvas = new SkiaMacCanvas(pageCanvas))
                    {
                        macCanvas.Save();
                        page.Draw(macCanvas, page.PageSize);
                        macCanvas.Restore();
                    }

                    document.EndPage();
                }

                document.Close();
                completed = true;
            }
            finally
            {
                if (!completed)
                {
                    document.Abort();
                }
            }
        }

        wstream.Flush();
    }

    /// <summary>
    /// Renders one or more vector <paramref name="pages"/> into a multi-page PDF document and writes
    /// the finalized PDF to <paramref name="outputPath"/>, automatically creating any missing parent
    /// directories.
    /// </summary>
    public static void RenderToPdfFile(
        string outputPath,
        IReadOnlyList<MacPdfPage> pages,
        MacPdfMetadata? metadata = null)
    {
        string fullPath = ResolveOutputPath(outputPath);
        byte[] pdfBytes = RenderToPdfBytes(pages, metadata);
        EnsureParentDirectory(fullPath);
        File.WriteAllBytes(fullPath, pdfBytes);
    }

    private static SKData RenderToEncodedData(
        MacSize logicalSize,
        float dpiScale,
        MacImageExportFormat format,
        int quality,
        Action<IMacCanvas, MacSize> draw)
    {
        if (draw is null)
        {
            throw new ArgumentNullException(nameof(draw));
        }

        ValidateLogicalSize(logicalSize, nameof(logicalSize));
        SKEncodedImageFormat skFormat = MapImageFormat(format);
        int clampedQuality = quality < 1 ? 1 : (quality > 100 ? 100 : quality);

        float effectiveScale = dpiScale > 0f && !float.IsNaN(dpiScale) && !float.IsInfinity(dpiScale)
            ? dpiScale
            : 1f;

        double scaledWidth = Math.Ceiling((double)logicalSize.Width * effectiveScale);
        double scaledHeight = Math.Ceiling((double)logicalSize.Height * effectiveScale);
        if (double.IsNaN(scaledWidth) ||
            double.IsInfinity(scaledWidth) ||
            double.IsNaN(scaledHeight) ||
            double.IsInfinity(scaledHeight) ||
            scaledWidth <= 0d ||
            scaledHeight <= 0d ||
            scaledWidth > MaxSnapshotDimensionPx ||
            scaledHeight > MaxSnapshotDimensionPx)
        {
            throw new ArgumentOutOfRangeException(
                nameof(logicalSize),
                $"Scaled snapshot pixel dimensions ({scaledWidth}x{scaledHeight}) must be between 1 and {MaxSnapshotDimensionPx} pixels on each axis.");
        }

        int pixelWidth = (int)scaledWidth;
        int pixelHeight = (int)scaledHeight;

        using var _ = SkiaFontCache.SuppressLcdSubpixel();
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(pixelWidth, pixelHeight);
        using SkiaMacCanvas canvas = host.CreateCanvas();

        canvas.Save();
        if (Math.Abs(effectiveScale - 1f) > 0.0001f)
        {
            canvas.Scale(effectiveScale, effectiveScale);
        }

        draw(canvas, logicalSize);
        canvas.Restore();
        host.Flush();

        using SKImage snapshot = host.Surface.Snapshot();
        SKData? encoded = snapshot.Encode(skFormat, clampedQuality);
        if (encoded is null)
        {
            throw new InvalidOperationException(
                $"Failed to encode rendered Skia snapshot to {GetFormatDisplayName(format)}.");
        }

        return encoded;
    }

    private static SKEncodedImageFormat MapImageFormat(MacImageExportFormat format) =>
        format switch
        {
            MacImageExportFormat.Png => SKEncodedImageFormat.Png,
            MacImageExportFormat.Webp => SKEncodedImageFormat.Webp,
            MacImageExportFormat.Jpeg => SKEncodedImageFormat.Jpeg,
            _ => throw new ArgumentOutOfRangeException(
                nameof(format),
                format,
                $"Unsupported image export format '{format}'.")
        };

    private static string GetFormatDisplayName(MacImageExportFormat format) =>
        format switch
        {
            MacImageExportFormat.Png => "PNG",
            MacImageExportFormat.Webp => "WebP",
            MacImageExportFormat.Jpeg => "JPEG",
            _ => format.ToString()
        };

    private static SKDocumentPdfMetadata CreateSkiaPdfMetadata(MacPdfMetadata metadata)
    {
        float rasterDpi = metadata.RasterDpi > 0f &&
                          !float.IsNaN(metadata.RasterDpi) &&
                          !float.IsInfinity(metadata.RasterDpi)
            ? metadata.RasterDpi
            : SKDocumentPdfMetadata.DefaultRasterDpi;

        var skMetadata = new SKDocumentPdfMetadata(rasterDpi);
        if (metadata.Title is not null)
        {
            skMetadata.Title = metadata.Title;
        }

        if (metadata.Author is not null)
        {
            skMetadata.Author = metadata.Author;
        }

        if (metadata.Subject is not null)
        {
            skMetadata.Subject = metadata.Subject;
        }

        if (metadata.Keywords is not null)
        {
            skMetadata.Keywords = metadata.Keywords;
        }

        if (metadata.Creator is not null)
        {
            skMetadata.Creator = metadata.Creator;
        }

        return skMetadata;
    }

    private static void ValidateLogicalSize(MacSize size, string paramName)
    {
        if (!IsValidPositiveFiniteSize(size))
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                "Logical size must have finite positive width and height.");
        }
    }

    private static bool IsValidPositiveFiniteSize(MacSize size) =>
        size.Width > 0f &&
        size.Height > 0f &&
        !float.IsNaN(size.Width) &&
        !float.IsNaN(size.Height) &&
        !float.IsInfinity(size.Width) &&
        !float.IsInfinity(size.Height);

    private static void ValidateDestinationStream(Stream destination)
    {
        if (destination is null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        if (!destination.CanWrite)
        {
            throw new ArgumentException("Destination stream must be writable.", nameof(destination));
        }
    }

    private static void ValidatePdfPages(IReadOnlyList<MacPdfPage> pages)
    {
        if (pages is null)
        {
            throw new ArgumentNullException(nameof(pages));
        }

        if (pages.Count == 0)
        {
            throw new ArgumentException("At least one PDF page is required.", nameof(pages));
        }

        for (int i = 0; i < pages.Count; i++)
        {
            MacPdfPage? page = pages[i];
            if (page is null)
            {
                throw new ArgumentException($"PDF page at index {i} cannot be null.", nameof(pages));
            }

            if (page.Draw is null)
            {
                throw new ArgumentException($"PDF page at index {i} has a null draw callback.", nameof(pages));
            }

            if (!IsValidPositiveFiniteSize(page.PageSize))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(pages),
                    $"PDF page at index {i} must have finite positive width and height.");
            }
        }
    }

    private static string ResolveOutputPath(string outputPath)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Output path cannot be null or empty.", nameof(outputPath));
        }

        return Path.GetFullPath(outputPath);
    }

    private static void EnsureParentDirectory(string fullPath)
    {
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
