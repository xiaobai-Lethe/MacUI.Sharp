using System.IO;
using System.Threading;
using MacUI.Sharp.Abstractions;

namespace MacUI.Sharp.Primitives;

/// <summary>
/// Controls how an image fills its destination rectangle.
/// </summary>
public enum MacImageStretch
{
    None = 0,
    Fill = 1,
    Uniform = 2,
    UniformToFill = 3
}

/// <summary>
/// Renderer-agnostic immutable image source supporting encoded image bytes (PNG/JPEG/WebP)
/// or raw 32-bit premultiplied BGRA pixel buffers.
/// </summary>
public sealed class MacImageSource
{
    private sealed class AnimatedProbeCache
    {
        public AnimatedProbeCache(IMacAnimatedImageDecoder decoder, MacAnimatedImageData? data)
        {
            Decoder = decoder;
            Data = data;
        }

        public IMacAnimatedImageDecoder Decoder { get; }
        public MacAnimatedImageData? Data { get; }
    }

    private readonly object _animatedProbeLock = new();
    private AnimatedProbeCache? _animatedProbeCache;

    private MacImageSource(
        byte[]? encodedBytes,
        byte[]? bgraPixels,
        int pixelWidth,
        int pixelHeight,
        string? sourceName,
        MacAnimatedImageData? animatedData = null)
    {
        CacheId = Guid.NewGuid();
        EncodedBytes = encodedBytes;
        BgraPixels = bgraPixels;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        SourceName = sourceName;
        AnimatedData = animatedData;
    }

    /// <summary>
    /// Optional pluggable multi-frame image decoder (auto-registered by <c>MacUI.Sharp.Skia</c> via <c>SKCodec</c>).
    /// </summary>
    public static IMacAnimatedImageDecoder? AnimatedDecoder { get; set; }

    public Guid CacheId { get; }
    public byte[]? EncodedBytes { get; }
    public byte[]? BgraPixels { get; }
    public int PixelWidth { get; }
    public int PixelHeight { get; }
    public string? SourceName { get; }
    public MacAnimatedImageData? AnimatedData { get; }

    public bool IsRawBgra => BgraPixels != null && PixelWidth > 0 && PixelHeight > 0;
    public bool IsEncoded => EncodedBytes != null && EncodedBytes.Length > 0;
    public bool IsAnimated => AnimatedData != null && AnimatedData.FrameCount > 1;

    /// <summary>
    /// Creates an animated <see cref="MacImageSource"/> directly from decoded animation frames.
    /// </summary>
    public static MacImageSource FromAnimatedData(MacAnimatedImageData animatedData, string? sourceName = null)
    {
        if (animatedData == null || animatedData.FrameCount == 0)
            throw new ArgumentException("Animated image data must contain at least one frame.", nameof(animatedData));

        MacAnimatedImageFrame first = animatedData.Frames[0];
        return new MacImageSource(null, first.BgraPixels, first.Width, first.Height, sourceName, animatedData);
    }

    /// <summary>
    /// Attempts to decode multi-frame animation data (GIF / animated WebP) from this source's encoded bytes.
    /// Results (including negative static-image results) are cached per registered <see cref="AnimatedDecoder"/>
    /// instance so static images are probed at most once.
    /// </summary>
    public bool TryGetAnimatedData(out MacAnimatedImageData? animatedData)
    {
        if (AnimatedData != null && AnimatedData.FrameCount > 1)
        {
            animatedData = AnimatedData;
            return true;
        }

        IMacAnimatedImageDecoder? decoder = AnimatedDecoder;
        if (decoder == null || EncodedBytes == null || EncodedBytes.Length == 0)
        {
            animatedData = null;
            return false;
        }

        AnimatedProbeCache? cached = Volatile.Read(ref _animatedProbeCache);
        if (cached != null && ReferenceEquals(cached.Decoder, decoder))
        {
            animatedData = cached.Data;
            return animatedData != null;
        }

        lock (_animatedProbeLock)
        {
            cached = _animatedProbeCache;
            if (cached != null && ReferenceEquals(cached.Decoder, decoder))
            {
                animatedData = cached.Data;
                return animatedData != null;
            }

            MacAnimatedImageData? valid = null;
            if (decoder.TryDecode(EncodedBytes, out MacAnimatedImageData? decoded) &&
                decoded != null &&
                decoded.FrameCount > 1)
            {
                valid = decoded;
            }

            Volatile.Write(ref _animatedProbeCache, new AnimatedProbeCache(decoder, valid));
            animatedData = valid;
            return valid != null;
        }
    }

    public static MacImageSource FromBytes(byte[] encodedBytes, string? sourceName = null)
    {
        if (encodedBytes == null || encodedBytes.Length == 0)
            throw new ArgumentException("Encoded image bytes cannot be null or empty.", nameof(encodedBytes));

        byte[] copy = new byte[encodedBytes.Length];
        Buffer.BlockCopy(encodedBytes, 0, copy, 0, encodedBytes.Length);
        return new MacImageSource(copy, null, 0, 0, sourceName);
    }

    public static MacImageSource FromFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Image path cannot be null or empty.", nameof(path));

        byte[] bytes = File.ReadAllBytes(path);
        return new MacImageSource(bytes, null, 0, 0, Path.GetFileName(path));
    }

    public static MacImageSource FromBgraPixels(int width, int height, byte[] bgraPixels, string? sourceName = null)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        if (bgraPixels == null || bgraPixels.Length < width * height * 4)
            throw new ArgumentException("BGRA buffer must contain at least width * height * 4 bytes.", nameof(bgraPixels));

        byte[] copy = new byte[width * height * 4];
        Buffer.BlockCopy(bgraPixels, 0, copy, 0, copy.Length);
        return new MacImageSource(null, copy, width, height, sourceName);
    }

    /// <summary>
    /// Creates a procedural solid or vertical-gradient BGRA bitmap (handy for previews, avatars, and tests).
    /// </summary>
    public static MacImageSource CreateGradientBitmap(int width, int height, MacColor top, MacColor bottom, string? sourceName = null)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));

        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            double t = height <= 1 ? 0d : (double)y / (height - 1);
            MacColor c = MacColor.Lerp(top, bottom, t);
            byte premulR = (byte)((c.R * c.A) / 255);
            byte premulG = (byte)((c.G * c.A) / 255);
            byte premulB = (byte)((c.B * c.A) / 255);

            int rowOffset = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                int idx = rowOffset + x * 4;
                pixels[idx + 0] = premulB;
                pixels[idx + 1] = premulG;
                pixels[idx + 2] = premulR;
                pixels[idx + 3] = c.A;
            }
        }

        return new MacImageSource(null, pixels, width, height, sourceName ?? "gradient");
    }
}
