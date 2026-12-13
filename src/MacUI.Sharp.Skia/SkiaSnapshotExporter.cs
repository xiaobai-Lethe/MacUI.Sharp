using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Offscreen high-DPI PNG snapshot exporter for visual regression testing, headless preview generation,
/// and automated UI gallery rendering.
/// </summary>
public static class SkiaSnapshotExporter
{
    /// <summary>
    /// Renders the drawing callback onto an offscreen software surface scaled by <paramref name="dpiScale"/>
    /// and encodes the result as lossless PNG bytes.
    /// </summary>
    public static byte[] RenderToPngBytes(MacSize logicalSize, float dpiScale, Action<IMacCanvas, MacSize> draw)
    {
        if (draw is null)
        {
            throw new ArgumentNullException(nameof(draw));
        }

        if (logicalSize.Width <= 0f ||
            logicalSize.Height <= 0f ||
            float.IsNaN(logicalSize.Width) ||
            float.IsNaN(logicalSize.Height) ||
            float.IsInfinity(logicalSize.Width) ||
            float.IsInfinity(logicalSize.Height))
        {
            throw new ArgumentOutOfRangeException(
                nameof(logicalSize),
                "Logical size must have finite positive width and height.");
        }

        float effectiveScale = dpiScale > 0f && !float.IsNaN(dpiScale) && !float.IsInfinity(dpiScale)
            ? dpiScale
            : 1f;

        int pixelWidth = Math.Max(1, (int)Math.Ceiling(logicalSize.Width * effectiveScale));
        int pixelHeight = Math.Max(1, (int)Math.Ceiling(logicalSize.Height * effectiveScale));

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
        using SKData? encoded = snapshot.Encode(SKEncodedImageFormat.Png, 100);
        if (encoded is null)
        {
            throw new InvalidOperationException("Failed to encode rendered Skia snapshot to PNG.");
        }

        return encoded.ToArray();
    }

    /// <summary>
    /// Renders the drawing callback onto an offscreen high-DPI surface and saves the PNG image to
    /// <paramref name="outputPath"/>, automatically creating any missing parent directories.
    /// </summary>
    public static void RenderToPngFile(
        string outputPath,
        MacSize logicalSize,
        float dpiScale,
        Action<IMacCanvas, MacSize> draw)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Output path cannot be null or empty.", nameof(outputPath));
        }

        string fullPath = Path.GetFullPath(outputPath);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        byte[] pngBytes = RenderToPngBytes(logicalSize, dpiScale, draw);
        File.WriteAllBytes(fullPath, pngBytes);
    }
}
