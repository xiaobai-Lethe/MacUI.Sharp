using System.IO;
using System.Threading;
using System.Threading.Tasks;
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
/// Renderer-agnostic image source supporting encoded image bytes (PNG/JPEG/WebP/GIF),
/// immutable or mutable raw 32-bit premultiplied BGRA pixel buffers, optional decode-size hints,
/// and streaming multi-frame animations.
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

    private sealed class StreamingProbeCache
    {
        public StreamingProbeCache(IMacStreamingAnimatedImageDecoder decoder, bool isAnimated)
        {
            Decoder = decoder;
            IsAnimated = isAnimated;
        }

        public IMacStreamingAnimatedImageDecoder Decoder { get; }
        public bool IsAnimated { get; }
    }

    private readonly object _animatedProbeLock = new();
    private AnimatedProbeCache? _animatedProbeCache;
    private readonly object _streamingProbeLock = new();
    private StreamingProbeCache? _streamingProbeCache;
    private long _pixelVersion;

    private MacImageSource(
        byte[]? encodedBytes,
        byte[]? bgraPixels,
        int pixelWidth,
        int pixelHeight,
        string? sourceName,
        MacAnimatedImageData? animatedData = null,
        int maxDecodeWidth = 0,
        int maxDecodeHeight = 0)
    {
        CacheId = Guid.NewGuid();
        EncodedBytes = encodedBytes;
        BgraPixels = bgraPixels;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        SourceName = sourceName;
        AnimatedData = animatedData;
        MaxDecodeWidth = Math.Max(0, maxDecodeWidth);
        MaxDecodeHeight = Math.Max(0, maxDecodeHeight);
    }

    /// <summary>
    /// Optional pluggable multi-frame image decoder (auto-registered by <c>MacUI.Sharp.Skia</c> via <c>SKCodec</c>).
    /// </summary>
    public static IMacAnimatedImageDecoder? AnimatedDecoder { get; set; }

    /// <summary>
    /// Optional pluggable streaming multi-frame image decoder (auto-registered by <c>MacUI.Sharp.Skia</c> via <c>SKCodec</c>)
    /// that decodes animation frames on demand into a single reusable BGRA buffer.
    /// </summary>
    public static IMacStreamingAnimatedImageDecoder? StreamingAnimatedDecoder { get; set; }

    public Guid CacheId { get; }
    public byte[]? EncodedBytes { get; }
    public byte[]? BgraPixels { get; }
    public int PixelWidth { get; }
    public int PixelHeight { get; }
    public int MaxDecodeWidth { get; }
    public int MaxDecodeHeight { get; }
    public string? SourceName { get; }
    public MacAnimatedImageData? AnimatedData { get; }

    /// <summary>
    /// Monotonically increasing revision counter incremented via <see cref="NotifyPixelsChanged"/>
    /// whenever an in-place mutable BGRA buffer is updated.
    /// </summary>
    public long PixelVersion => Interlocked.Read(ref _pixelVersion);

    public bool IsRawBgra => BgraPixels != null && PixelWidth > 0 && PixelHeight > 0;
    public bool IsEncoded => EncodedBytes != null && EncodedBytes.Length > 0;
    public bool IsAnimated => AnimatedData != null && AnimatedData.FrameCount > 1;

    /// <summary>
    /// Marks the underlying mutable BGRA pixel buffer as modified so renderers re-upload the updated frame.
    /// </summary>
    public void NotifyPixelsChanged() => Interlocked.Increment(ref _pixelVersion);

    /// <summary>
    /// Returns a new <see cref="MacImageSource"/> sharing the same encoded bytes (or pixel buffer)
    /// configured with clamped <see cref="MaxDecodeWidth"/> and <see cref="MaxDecodeHeight"/> hints.
    /// Pass <c>0</c> to leave an axis unconstrained at full native resolution.
    /// </summary>
    public MacImageSource WithMaxDecodeSize(int maxWidth, int maxHeight)
    {
        return new MacImageSource(
            EncodedBytes,
            BgraPixels,
            PixelWidth,
            PixelHeight,
            SourceName,
            AnimatedData,
            Math.Max(0, maxWidth),
            Math.Max(0, maxHeight));
    }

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

    /// <summary>
    /// Attempts to open a fresh frame-on-demand <see cref="IMacStreamingAnimatedImage"/> session
    /// for multi-frame animated images (GIF / APNG / animated WebP) via <see cref="StreamingAnimatedDecoder"/>.
    /// Negative static-image probe results are cached per decoder instance so static images are probed at most once,
    /// while animated images always return a newly opened caller-owned session.
    /// </summary>
    public bool TryOpenStreamingAnimation(out IMacStreamingAnimatedImage? streamingImage)
    {
        IMacStreamingAnimatedImageDecoder? decoder = StreamingAnimatedDecoder;
        if (decoder == null || EncodedBytes == null || EncodedBytes.Length == 0)
        {
            streamingImage = null;
            return false;
        }

        StreamingProbeCache? cached = Volatile.Read(ref _streamingProbeCache);
        if (cached != null && ReferenceEquals(cached.Decoder, decoder))
        {
            if (!cached.IsAnimated)
            {
                streamingImage = null;
                return false;
            }

            return TryOpenValidatedStreamingSession(decoder, EncodedBytes, out streamingImage);
        }

        lock (_streamingProbeLock)
        {
            cached = _streamingProbeCache;
            if (cached != null && ReferenceEquals(cached.Decoder, decoder))
            {
                if (!cached.IsAnimated)
                {
                    streamingImage = null;
                    return false;
                }
            }
            else
            {
                bool isAnimated = TryOpenValidatedStreamingSession(decoder, EncodedBytes, out streamingImage);
                Volatile.Write(ref _streamingProbeCache, new StreamingProbeCache(decoder, isAnimated));
                return isAnimated;
            }
        }

        return TryOpenValidatedStreamingSession(decoder, EncodedBytes, out streamingImage);
    }

    private static bool TryOpenValidatedStreamingSession(
        IMacStreamingAnimatedImageDecoder decoder,
        byte[] encodedBytes,
        out IMacStreamingAnimatedImage? streamingImage)
    {
        if (decoder.TryOpen(encodedBytes, out IMacStreamingAnimatedImage? opened) && opened != null)
        {
            if (opened.FrameCount > 1)
            {
                streamingImage = opened;
                return true;
            }

            opened.Dispose();
        }

        streamingImage = null;
        return false;
    }

    public static MacImageSource FromBytes(byte[] encodedBytes, string? sourceName = null)
        => FromBytes(encodedBytes, sourceName, 0, 0);

    public static MacImageSource FromBytes(byte[] encodedBytes, string? sourceName, int maxDecodeWidth, int maxDecodeHeight)
    {
        if (encodedBytes == null || encodedBytes.Length == 0)
            throw new ArgumentException("Encoded image bytes cannot be null or empty.", nameof(encodedBytes));

        byte[] copy = new byte[encodedBytes.Length];
        Buffer.BlockCopy(encodedBytes, 0, copy, 0, encodedBytes.Length);
        return new MacImageSource(copy, null, 0, 0, sourceName, null, maxDecodeWidth, maxDecodeHeight);
    }

    public static MacImageSource FromFile(string path)
        => FromFile(path, 0, 0);

    public static MacImageSource FromFile(string path, int maxDecodeWidth, int maxDecodeHeight)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Image path cannot be null or empty.", nameof(path));

        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length == 0)
            throw new ArgumentException("Image file cannot be empty.", nameof(path));

        return new MacImageSource(bytes, null, 0, 0, Path.GetFileName(path), null, maxDecodeWidth, maxDecodeHeight);
    }

    public static async Task<MacImageSource> FromFileAsync(
        string path,
        int maxDecodeWidth = 0,
        int maxDecodeHeight = 0,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Image path cannot be null or empty.", nameof(path));

        cancellationToken.ThrowIfCancellationRequested();

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);

        byte[] bytes = await ReadAllBytesAsync(stream, cancellationToken).ConfigureAwait(false);
        if (bytes.Length == 0)
            throw new ArgumentException("Image file cannot be empty.", nameof(path));

        return new MacImageSource(bytes, null, 0, 0, Path.GetFileName(path), null, maxDecodeWidth, maxDecodeHeight);
    }

    public static async Task<MacImageSource> FromStreamAsync(
        Stream stream,
        string? sourceName = null,
        int maxDecodeWidth = 0,
        int maxDecodeHeight = 0,
        CancellationToken cancellationToken = default)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));

        cancellationToken.ThrowIfCancellationRequested();

        byte[] bytes = await ReadAllBytesAsync(stream, cancellationToken).ConfigureAwait(false);
        if (bytes.Length == 0)
            throw new ArgumentException("Image stream cannot be empty.", nameof(stream));

        return new MacImageSource(bytes, null, 0, 0, sourceName, null, maxDecodeWidth, maxDecodeHeight);
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        int initialCapacity = 0;
        if (stream.CanSeek)
        {
            long remaining = stream.Length - stream.Position;
            if (remaining > int.MaxValue)
                throw new IOException("Image stream exceeds maximum supported size.");
            if (remaining > 0)
                initialCapacity = (int)remaining;
        }

        using var memory = initialCapacity > 0 ? new MemoryStream(initialCapacity) : new MemoryStream();
        byte[] chunk = new byte[81920];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
#if NET8_0_OR_GREATER
            int bytesRead = await stream.ReadAsync(new Memory<byte>(chunk), cancellationToken).ConfigureAwait(false);
#else
            int bytesRead = await stream.ReadAsync(chunk, 0, chunk.Length, cancellationToken).ConfigureAwait(false);
#endif
            if (bytesRead <= 0)
                break;

            memory.Write(chunk, 0, bytesRead);
        }

        if (memory.Length == 0)
            return Array.Empty<byte>();

        if (memory.TryGetBuffer(out ArraySegment<byte> segment) &&
            segment.Array != null &&
            segment.Offset == 0 &&
            segment.Count == segment.Array.Length)
        {
            return segment.Array;
        }

        return memory.ToArray();
    }

    public static MacImageSource FromBgraPixels(int width, int height, byte[] bgraPixels, string? sourceName = null)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        long requiredBytes = (long)width * height * 4L;
        if (bgraPixels == null || bgraPixels.LongLength < requiredBytes)
            throw new ArgumentException("BGRA buffer must contain at least width * height * 4 bytes.", nameof(bgraPixels));

        byte[] copy = new byte[(int)requiredBytes];
        Buffer.BlockCopy(bgraPixels, 0, copy, 0, copy.Length);
        return new MacImageSource(null, copy, width, height, sourceName);
    }

    /// <summary>
    /// Wraps a caller-owned premultiplied BGRA pixel buffer directly without copying so streaming
    /// decoders can reuse a single buffer and call <see cref="NotifyPixelsChanged"/> after each frame update.
    /// </summary>
    public static MacImageSource FromMutableBgraBuffer(int width, int height, byte[] bgraBuffer, string? sourceName = null)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        if (bgraBuffer == null)
            throw new ArgumentNullException(nameof(bgraBuffer));
        long requiredBytes = (long)width * height * 4L;
        if (bgraBuffer.LongLength < requiredBytes)
            throw new ArgumentException("BGRA buffer must contain at least width * height * 4 bytes.", nameof(bgraBuffer));

        return new MacImageSource(null, bgraBuffer, width, height, sourceName);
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
