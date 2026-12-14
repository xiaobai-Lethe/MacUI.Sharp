using MacUI.Sharp.Abstractions;

namespace MacUI.Sharp.Primitives;

/// <summary>
/// Specifies the encoded output image format for offscreen snapshot and bitmap export.
/// </summary>
public enum MacImageExportFormat
{
    /// <summary>
    /// Lossless Portable Network Graphics (PNG) format with full alpha channel support.
    /// </summary>
    Png = 0,

    /// <summary>
    /// WebP image format supporting lossy or lossless compression with alpha transparency.
    /// </summary>
    Webp = 1,

    /// <summary>
    /// Lossy Joint Photographic Experts Group (JPEG) format without an alpha channel.
    /// </summary>
    Jpeg = 2
}

/// <summary>
/// Document-level metadata and rasterization settings applied when exporting vector PDF documents.
/// </summary>
public sealed class MacPdfMetadata
{
    /// <summary>
    /// Gets or sets the optional document title embedded in the PDF info dictionary.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets the optional document author embedded in the PDF info dictionary.
    /// </summary>
    public string? Author { get; set; }

    /// <summary>
    /// Gets or sets the optional document subject embedded in the PDF info dictionary.
    /// </summary>
    public string? Subject { get; set; }

    /// <summary>
    /// Gets or sets optional comma- or space-separated keywords embedded in the PDF info dictionary.
    /// </summary>
    public string? Keywords { get; set; }

    /// <summary>
    /// Gets or sets the creator application identifier recorded in the PDF metadata.
    /// Defaults to <c>"MacUI.Sharp"</c>.
    /// </summary>
    public string? Creator { get; set; } = "MacUI.Sharp";

    /// <summary>
    /// Gets or sets the resolution in dots per inch (DPI) used when rasterizing effects
    /// that cannot be represented directly as PDF vector primitives. Defaults to <c>144</c> DPI.
    /// </summary>
    public float RasterDpi { get; set; } = 144f;
}

/// <summary>
/// Describes a single page within a multi-page vector PDF export, pairing logical page dimensions
/// (in PDF points, 1 pt = 1/72 in) with a drawing callback executed against an <see cref="IMacCanvas"/>.
/// </summary>
public sealed class MacPdfPage
{
    /// <summary>
    /// Initializes a new <see cref="MacPdfPage"/> with the specified <paramref name="pageSize"/>
    /// and page rendering callback <paramref name="draw"/>.
    /// </summary>
    /// <param name="pageSize">The logical page dimensions in points; both width and height must be finite and greater than zero.</param>
    /// <param name="draw">The callback invoked to draw page content onto the target <see cref="IMacCanvas"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="draw"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <see cref="MacSize.Width"/> or <see cref="MacSize.Height"/> of <paramref name="pageSize"/>
    /// is not finite or is less than or equal to zero.
    /// </exception>
    public MacPdfPage(MacSize pageSize, Action<IMacCanvas, MacSize> draw)
    {
        if (draw is null)
        {
            throw new ArgumentNullException(nameof(draw));
        }

        if (pageSize.Width <= 0f ||
            pageSize.Height <= 0f ||
            float.IsNaN(pageSize.Width) ||
            float.IsNaN(pageSize.Height) ||
            float.IsInfinity(pageSize.Width) ||
            float.IsInfinity(pageSize.Height))
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize),
                "PDF page size must have finite positive width and height.");
        }

        PageSize = pageSize;
        Draw = draw;
    }

    /// <summary>
    /// Gets the logical dimensions of this PDF page in points.
    /// </summary>
    public MacSize PageSize { get; }

    /// <summary>
    /// Gets the drawing callback invoked to render this page onto an <see cref="IMacCanvas"/>.
    /// </summary>
    public Action<IMacCanvas, MacSize> Draw { get; }
}
