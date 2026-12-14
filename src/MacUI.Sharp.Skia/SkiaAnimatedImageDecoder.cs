using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// SkiaSharp implementation of <see cref="IMacAnimatedImageDecoder"/> and
/// <see cref="IMacStreamingAnimatedImageDecoder"/> supporting multi-frame animated GIF,
/// animated WebP (via <see cref="SKCodec"/>), and APNG (via pure-C# chunk parsing and
/// <see cref="SKBitmap.Decode(byte[])"/>) with full per-frame timing, disposal/blend
/// composition onto a premultiplied BGRA canvas, and bounded memory usage.
/// </summary>
public sealed class SkiaAnimatedImageDecoder : IMacAnimatedImageDecoder, IMacStreamingAnimatedImageDecoder
{
    /// <summary>
    /// Default maximum number of frames decoded per animated image in batch <see cref="TryDecode"/> mode.
    /// </summary>
    public const int DefaultMaxFrames = 240;

    /// <summary>
    /// Default maximum aggregate decoded RGBA/BGRA memory budget per animated image (128 MiB).
    /// </summary>
    public const long DefaultMaxDecodedBytes = 128L * 1024L * 1024L;

    /// <summary>
    /// Minimum frame duration (in milliseconds) before browser-standard GIF normalization applies.
    /// </summary>
    public const int MinFrameDurationMs = 16;

    /// <summary>
    /// Normalized frame duration (in milliseconds) substituted when encoded GIF/WebP delay is below
    /// <see cref="MinFrameDurationMs"/>.
    /// </summary>
    public const int DefaultNormalizedDurationMs = 100;

    internal const byte ApngDisposeOpNone = 0;
    internal const byte ApngDisposeOpBackground = 1;
    internal const byte ApngDisposeOpPrevious = 2;

    internal const byte ApngBlendOpSource = 0;
    internal const byte ApngBlendOpOver = 1;

    private const uint ChunkIhdr = ((uint)'I' << 24) | ((uint)'H' << 16) | ((uint)'D' << 8) | 'R';
    private const uint ChunkActl = ((uint)'a' << 24) | ((uint)'c' << 16) | ((uint)'T' << 8) | 'L';
    private const uint ChunkFctl = ((uint)'f' << 24) | ((uint)'c' << 16) | ((uint)'T' << 8) | 'L';
    private const uint ChunkIdat = ((uint)'I' << 24) | ((uint)'D' << 16) | ((uint)'A' << 8) | 'T';
    private const uint ChunkFdat = ((uint)'f' << 24) | ((uint)'d' << 16) | ((uint)'A' << 8) | 'T';
    private const uint ChunkPlte = ((uint)'P' << 24) | ((uint)'L' << 16) | ((uint)'T' << 8) | 'E';
    private const uint ChunkTrns = ((uint)'t' << 24) | ((uint)'R' << 16) | ((uint)'N' << 8) | 'S';
    private const uint ChunkIend = ((uint)'I' << 24) | ((uint)'E' << 16) | ((uint)'N' << 8) | 'D';

    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly byte[] PngIendChunk =
    {
        0x00, 0x00, 0x00, 0x00,
        0x49, 0x45, 0x4E, 0x44,
        0xAE, 0x42, 0x60, 0x82
    };
    private static readonly uint[] Crc32Table = BuildCrc32Table();

    private readonly int _maxFrames;
    private readonly long _maxDecodedBytes;

    /// <summary>
    /// Gets the process-wide shared <see cref="SkiaAnimatedImageDecoder"/> instance.
    /// </summary>
    public static SkiaAnimatedImageDecoder Shared { get; } = new(DefaultMaxFrames, DefaultMaxDecodedBytes);

    /// <summary>
    /// Initializes a new <see cref="SkiaAnimatedImageDecoder"/> with optional frame and memory ceilings.
    /// </summary>
    public SkiaAnimatedImageDecoder(
        int maxFrames = DefaultMaxFrames,
        long maxDecodedBytes = DefaultMaxDecodedBytes)
    {
        if (maxFrames < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(maxFrames), "Maximum decoded frames must be at least 2.");
        }

        if (maxDecodedBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDecodedBytes), "Maximum decoded bytes must be positive.");
        }

        _maxFrames = maxFrames;
        _maxDecodedBytes = maxDecodedBytes;
    }

    /// <summary>
    /// Gets the maximum number of animation frames decoded for a single image in <see cref="TryDecode"/> mode.
    /// </summary>
    public int MaxFrames => _maxFrames;

    /// <summary>
    /// Gets the maximum total decoded pixel byte ceiling for a single animated image.
    /// </summary>
    public long MaxDecodedBytes => _maxDecodedBytes;

    /// <summary>
    /// Registers <see cref="Shared"/> as both <see cref="MacImageSource.AnimatedDecoder"/> and
    /// <see cref="MacImageSource.StreamingAnimatedDecoder"/> when no decoder has been configured yet.
    /// </summary>
    public static void EnsureRegistered()
    {
        MacImageSource.AnimatedDecoder ??= Shared;
        MacImageSource.StreamingAnimatedDecoder ??= Shared;
    }

    /// <inheritdoc />
    public bool TryDecode(byte[] encodedBytes, out MacAnimatedImageData? animatedData)
    {
        animatedData = null;
        if (encodedBytes is null || encodedBytes.Length == 0)
        {
            return false;
        }

        if (IsPngSignature(encodedBytes))
        {
            return TryDecodeApng(encodedBytes, out animatedData);
        }

        try
        {
            using SKData? data = SKData.CreateCopy(encodedBytes);
            if (data is null)
            {
                return false;
            }

            using SKCodec? codec = SKCodec.Create(data);
            if (codec is null)
            {
                return false;
            }

            int codecFrameCount = codec.FrameCount;
            if (codecFrameCount <= 1)
            {
                return false;
            }

            SKImageInfo baseInfo = codec.Info;
            int width = baseInfo.Width;
            int height = baseInfo.Height;
            if (width <= 0 || height <= 0)
            {
                return false;
            }

            long rowBytesLong = (long)width * 4L;
            long frameByteCountLong = rowBytesLong * height;
            if (frameByteCountLong <= 0 ||
                frameByteCountLong > int.MaxValue ||
                frameByteCountLong > _maxDecodedBytes)
            {
                return false;
            }

            int maxFramesByMemory = (int)Math.Min(_maxFrames, _maxDecodedBytes / frameByteCountLong);
            if (maxFramesByMemory < 2)
            {
                return false;
            }

            int framesToDecode = Math.Min(codecFrameCount, maxFramesByMemory);
            int frameByteCount = (int)frameByteCountLong;
            int tightRowBytes = (int)rowBytesLong;

            var targetInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvasBitmap = new SKBitmap(targetInfo);
            IntPtr canvasPixelsPtr = canvasBitmap.GetPixels();
            if (canvasPixelsPtr == IntPtr.Zero)
            {
                return false;
            }

            SKCodecFrameInfo[]? fallbackInfos = codec.FrameInfo;
            var decodedFrames = new List<MacAnimatedImageFrame>(framesToDecode);
            var decodedFrameInfos = new List<SKCodecFrameInfo>(framesToDecode);
            int currentCanvasFrame = -1;

            for (int frameIndex = 0; frameIndex < framesToDecode; frameIndex++)
            {
                if (!TryGetFrameInfo(codec, fallbackInfos, frameIndex, out SKCodecFrameInfo frameInfo))
                {
                    frameInfo = default;
                }

                int requiredFrame = frameInfo.RequiredFrame;
                if (requiredFrame < 0 || requiredFrame >= decodedFrames.Count)
                {
                    requiredFrame = -1;
                }

                // Prepare the persistent premultiplied canvas to match the frame's required base state.
                if (requiredFrame < 0)
                {
                    canvasBitmap.Erase(SKColors.Transparent);
                    currentCanvasFrame = -1;
                }
                else
                {
                    if (currentCanvasFrame != requiredFrame)
                    {
                        CopyBgraToBitmap(
                            decodedFrames[requiredFrame].BgraPixels,
                            canvasBitmap,
                            tightRowBytes,
                            height);
                        currentCanvasFrame = requiredFrame;
                    }

                    // Apply RestoreBackgroundColor disposal on the required frame's sub-rect if needed.
                    // Note: clearing an already-cleared rect is idempotent and prevents ghost artifacts
                    // across both GIF and animated WebP encoders.
                    SKCodecFrameInfo priorInfo = decodedFrameInfos[requiredFrame];
                    if (priorInfo.DisposalMethod == SKCodecAnimationDisposalMethod.RestoreBackgroundColor)
                    {
                        ClearFrameRect(canvasBitmap, priorInfo.FrameRect);
                    }
                }

                var options = new SKCodecOptions(frameIndex, currentCanvasFrame);
                SKCodecResult result = codec.GetPixels(targetInfo, canvasPixelsPtr, options);

                // Defensive retry from scratch if the codec rejects incremental PriorFrame composition.
                if (!IsAcceptableDecodeResult(result) && currentCanvasFrame >= 0)
                {
                    canvasBitmap.Erase(SKColors.Transparent);
                    currentCanvasFrame = -1;
                    result = codec.GetPixels(targetInfo, canvasPixelsPtr, new SKCodecOptions(frameIndex));
                }

                if (!IsAcceptableDecodeResult(result))
                {
                    break;
                }

                byte[] framePixels = ExtractTightBgraPixels(canvasBitmap, tightRowBytes, height, frameByteCount);
                int durationMs = NormalizeFrameDuration(frameInfo.Duration);

                decodedFrames.Add(new MacAnimatedImageFrame(framePixels, width, height, durationMs));
                decodedFrameInfos.Add(frameInfo);

                // Update persistent canvas state tracking according to the decoded frame's disposal method.
                switch (frameInfo.DisposalMethod)
                {
                    case SKCodecAnimationDisposalMethod.RestorePrevious:
                        // Next frame will either reference a prior kept frame via RequiredFrame or -1;
                        // mark canvas dirty so the next iteration restores the exact required base pixels.
                        currentCanvasFrame = -1;
                        break;

                    case SKCodecAnimationDisposalMethod.RestoreBackgroundColor:
                    case SKCodecAnimationDisposalMethod.Keep:
                    default:
                        currentCanvasFrame = frameIndex;
                        break;
                }
            }

            if (decodedFrames.Count <= 1)
            {
                return false;
            }

            int normalizedLoops = NormalizeCodecRepetitionCount(codec.RepetitionCount);
            animatedData = new MacAnimatedImageData(decodedFrames, normalizedLoops);
            return true;
        }
        catch
        {
            animatedData = null;
            return false;
        }
    }

    /// <inheritdoc />
    public bool TryOpen(byte[] encodedBytes, out IMacStreamingAnimatedImage? streamingImage)
    {
        streamingImage = null;
        if (encodedBytes is null || encodedBytes.Length == 0)
        {
            return false;
        }

        if (IsPngSignature(encodedBytes))
        {
            return TryOpenApng(encodedBytes, out streamingImage);
        }

        return TryOpenCodec(encodedBytes, out streamingImage);
    }

    private bool TryDecodeApng(byte[] encodedBytes, out MacAnimatedImageData? animatedData)
    {
        animatedData = null;
        if (!TryParseApng(encodedBytes, copyEncodedBytes: false, out ApngDocument? apngDoc) || apngDoc is null)
        {
            return false;
        }

        try
        {
            int width = apngDoc.Width;
            int height = apngDoc.Height;
            long rowBytesLong = (long)width * 4L;
            long frameByteCountLong = rowBytesLong * height;
            if (frameByteCountLong <= 0 ||
                frameByteCountLong > int.MaxValue ||
                frameByteCountLong > _maxDecodedBytes)
            {
                return false;
            }

            int maxFramesByMemory = (int)Math.Min(_maxFrames, _maxDecodedBytes / frameByteCountLong);
            if (maxFramesByMemory < 2)
            {
                return false;
            }

            int framesToDecode = Math.Min(apngDoc.Frames.Length, maxFramesByMemory);
            int frameByteCount = (int)frameByteCountLong;
            int tightRowBytes = (int)rowBytesLong;

            var targetInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvasBitmap = new SKBitmap(targetInfo);
            if (canvasBitmap.GetPixels() == IntPtr.Zero)
            {
                return false;
            }

            canvasBitmap.Erase(SKColors.Transparent);

            var decodedFrames = new List<MacAnimatedImageFrame>(framesToDecode);
            byte[]? previousBackup = null;
            bool hasPreviousBackup = false;

            for (int frameIndex = 0; frameIndex < framesToDecode; frameIndex++)
            {
                ApngFrameDescriptor frame = apngDoc.Frames[frameIndex];

                if (frameIndex > 0)
                {
                    ApplyApngDisposal(
                        canvasBitmap,
                        apngDoc.Frames[frameIndex - 1],
                        frameIndex - 1,
                        previousBackup,
                        hasPreviousBackup,
                        tightRowBytes,
                        height);
                }

                if (frame.DisposeOp == ApngDisposeOpPrevious && frameIndex > 0)
                {
                    previousBackup ??= new byte[frameByteCount];
                    CopyBitmapToTightBgra(canvasBitmap, previousBackup, tightRowBytes, height);
                    hasPreviousBackup = true;
                }
                else
                {
                    hasPreviousBackup = false;
                }

                if (!CompositeApngFrame(canvasBitmap, apngDoc, frame))
                {
                    break;
                }

                byte[] framePixels = ExtractTightBgraPixels(canvasBitmap, tightRowBytes, height, frameByteCount);
                decodedFrames.Add(new MacAnimatedImageFrame(framePixels, width, height, frame.DurationMs));
            }

            if (decodedFrames.Count <= 1)
            {
                return false;
            }

            animatedData = new MacAnimatedImageData(decodedFrames, apngDoc.RepetitionCount);
            return true;
        }
        catch
        {
            animatedData = null;
            return false;
        }
    }

    private bool TryOpenApng(byte[] encodedBytes, out IMacStreamingAnimatedImage? streamingImage)
    {
        streamingImage = null;
        if (!TryParseApng(encodedBytes, copyEncodedBytes: true, out ApngDocument? apngDoc) || apngDoc is null)
        {
            return false;
        }

        SKBitmap? canvasBitmap = null;
        try
        {
            int width = apngDoc.Width;
            int height = apngDoc.Height;
            long rowBytesLong = (long)width * 4L;
            long frameByteCountLong = rowBytesLong * height;
            if (frameByteCountLong <= 0 ||
                frameByteCountLong > int.MaxValue ||
                frameByteCountLong > _maxDecodedBytes)
            {
                return false;
            }

            var targetInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            canvasBitmap = new SKBitmap(targetInfo);
            if (canvasBitmap.GetPixels() == IntPtr.Zero)
            {
                return false;
            }

            canvasBitmap.Erase(SKColors.Transparent);

            // Validate and prime frame 0 onto the reusable canvas so corrupted APNG streams fail
            // cleanly during TryOpen and the initial TryCopyFrameBgra(0, ...) is a fast copy.
            if (!CompositeApngFrame(canvasBitmap, apngDoc, apngDoc.Frames[0]))
            {
                return false;
            }

            int frameCount = apngDoc.Frames.Length;
            var frameDurationsMs = new int[frameCount];
            for (int i = 0; i < frameCount; i++)
            {
                frameDurationsMs[i] = apngDoc.Frames[i].DurationMs;
            }

            streamingImage = SkiaStreamingAnimatedImage.CreateFromApng(
                apngDoc,
                frameDurationsMs,
                canvasBitmap,
                targetInfo,
                width,
                height,
                apngDoc.RepetitionCount,
                initialCanvasFrame: 0);
            canvasBitmap = null;
            return true;
        }
        catch
        {
            streamingImage = null;
            return false;
        }
        finally
        {
            canvasBitmap?.Dispose();
        }
    }

    private bool TryOpenCodec(byte[] encodedBytes, out IMacStreamingAnimatedImage? streamingImage)
    {
        streamingImage = null;
        SKData? data = null;
        SKCodec? codec = null;
        SKBitmap? canvasBitmap = null;

        try
        {
            data = SKData.CreateCopy(encodedBytes);
            if (data is null)
            {
                return false;
            }

            codec = SKCodec.Create(data);
            if (codec is null)
            {
                return false;
            }

            int codecFrameCount = codec.FrameCount;
            if (codecFrameCount <= 1)
            {
                return false;
            }

            SKImageInfo baseInfo = codec.Info;
            int width = baseInfo.Width;
            int height = baseInfo.Height;
            if (width <= 0 || height <= 0)
            {
                return false;
            }

            long rowBytesLong = (long)width * 4L;
            long frameByteCountLong = rowBytesLong * height;
            if (frameByteCountLong <= 0 ||
                frameByteCountLong > int.MaxValue ||
                frameByteCountLong > _maxDecodedBytes)
            {
                return false;
            }

            var targetInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            canvasBitmap = new SKBitmap(targetInfo);
            if (canvasBitmap.GetPixels() == IntPtr.Zero)
            {
                return false;
            }

            canvasBitmap.Erase(SKColors.Transparent);

            SKCodecFrameInfo[]? fallbackInfos = codec.FrameInfo;
            var frameInfos = new SKCodecFrameInfo[codecFrameCount];
            var frameDurationsMs = new int[codecFrameCount];
            for (int i = 0; i < codecFrameCount; i++)
            {
                if (!TryGetFrameInfo(codec, fallbackInfos, i, out SKCodecFrameInfo info))
                {
                    info = default;
                }

                frameInfos[i] = info;
                frameDurationsMs[i] = NormalizeFrameDuration(info.Duration);
            }

            int normalizedLoops = NormalizeCodecRepetitionCount(codec.RepetitionCount);
            streamingImage = SkiaStreamingAnimatedImage.CreateFromCodec(
                data,
                codec,
                frameInfos,
                frameDurationsMs,
                canvasBitmap,
                targetInfo,
                width,
                height,
                normalizedLoops);

            data = null;
            codec = null;
            canvasBitmap = null;
            return true;
        }
        catch
        {
            streamingImage = null;
            return false;
        }
        finally
        {
            canvasBitmap?.Dispose();
            codec?.Dispose();
            data?.Dispose();
        }
    }

    internal static bool TryParseApng(byte[] encodedBytes, bool copyEncodedBytes, out ApngDocument? document)
    {
        document = null;
        if (encodedBytes.Length < 45 || !IsPngSignature(encodedBytes))
        {
            return false;
        }

        bool isFirstChunk = true;
        bool seenIhdr = false;
        int canvasWidth = 0;
        int canvasHeight = 0;
        byte bitDepth = 0;
        byte colorType = 0;
        byte compressionMethod = 0;
        byte filterMethod = 0;
        byte interlaceMethod = 0;

        bool seenActl = false;
        uint actlNumFrames = 0;
        uint actlNumPlays = 0;
        bool seenIdat = false;
        bool currentFrameUsesIdat = false;

        int plteOffset = -1;
        int plteLength = 0;
        int trnsOffset = -1;
        int trnsLength = 0;

        List<ApngFrameDescriptor>? frames = null;
        ApngFrameBuilder? currentFrame = null;

        int offset = 8;
        while (offset <= encodedBytes.Length - 12)
        {
            uint chunkLength = ReadUInt32BigEndian(encodedBytes, offset);
            uint chunkType = ReadUInt32BigEndian(encodedBytes, offset + 4);
            if (chunkLength > 0x7FFFFFFFu || (long)offset + 12L + chunkLength > encodedBytes.Length)
            {
                return false;
            }

            int dataOffset = offset + 8;
            int dataLength = (int)chunkLength;
            offset += 12 + dataLength;

            if (isFirstChunk)
            {
                isFirstChunk = false;
                if (chunkType != ChunkIhdr || dataLength != 13)
                {
                    return false;
                }

                uint w = ReadUInt32BigEndian(encodedBytes, dataOffset);
                uint h = ReadUInt32BigEndian(encodedBytes, dataOffset + 4);
                if (w == 0 || h == 0 || w > int.MaxValue || h > int.MaxValue)
                {
                    return false;
                }

                canvasWidth = (int)w;
                canvasHeight = (int)h;
                bitDepth = encodedBytes[dataOffset + 8];
                colorType = encodedBytes[dataOffset + 9];
                compressionMethod = encodedBytes[dataOffset + 10];
                filterMethod = encodedBytes[dataOffset + 11];
                interlaceMethod = encodedBytes[dataOffset + 12];
                seenIhdr = true;
                continue;
            }

            switch (chunkType)
            {
                case ChunkIhdr:
                    // Duplicate IHDR is invalid in PNG/APNG.
                    return false;

                case ChunkActl:
                    if (!seenIhdr || seenIdat || seenActl || dataLength != 8)
                    {
                        return false;
                    }

                    actlNumFrames = ReadUInt32BigEndian(encodedBytes, dataOffset);
                    actlNumPlays = ReadUInt32BigEndian(encodedBytes, dataOffset + 4);
                    if (actlNumFrames <= 1)
                    {
                        return false;
                    }

                    seenActl = true;
                    frames ??= new List<ApngFrameDescriptor>((int)Math.Min(actlNumFrames, 1024u));
                    break;

                case ChunkPlte:
                    if (!seenIdat && plteOffset < 0 && dataLength > 0)
                    {
                        plteOffset = dataOffset;
                        plteLength = dataLength;
                    }
                    break;

                case ChunkTrns:
                    if (!seenIdat && trnsOffset < 0 && dataLength > 0)
                    {
                        trnsOffset = dataOffset;
                        trnsLength = dataLength;
                    }
                    break;

                case ChunkFctl:
                    if (!seenIhdr || dataLength != 26)
                    {
                        return false;
                    }

                    uint seqNum = ReadUInt32BigEndian(encodedBytes, dataOffset);
                    uint fw = ReadUInt32BigEndian(encodedBytes, dataOffset + 4);
                    uint fh = ReadUInt32BigEndian(encodedBytes, dataOffset + 8);
                    uint fx = ReadUInt32BigEndian(encodedBytes, dataOffset + 12);
                    uint fy = ReadUInt32BigEndian(encodedBytes, dataOffset + 16);
                    ushort rawDelayNum = ReadUInt16BigEndian(encodedBytes, dataOffset + 20);
                    ushort rawDelayDen = ReadUInt16BigEndian(encodedBytes, dataOffset + 22);
                    byte disposeOp = encodedBytes[dataOffset + 24];
                    byte blendOp = encodedBytes[dataOffset + 25];

                    if (fw == 0 || fh == 0 ||
                        (ulong)fx + fw > (ulong)canvasWidth ||
                        (ulong)fy + fh > (ulong)canvasHeight ||
                        disposeOp > ApngDisposeOpPrevious ||
                        blendOp > ApngBlendOpOver)
                    {
                        return false;
                    }

                    if (!seenIdat)
                    {
                        // At most one fcTL may precede IDAT (describing the default image as frame 0),
                        // and its dimensions must match IHDR because IDAT scanlines use IHDR geometry.
                        if (currentFrame is not null ||
                            fx != 0 || fy != 0 ||
                            fw != (uint)canvasWidth || fh != (uint)canvasHeight)
                        {
                            return false;
                        }

                        currentFrameUsesIdat = true;
                    }
                    else
                    {
                        if (!seenActl)
                        {
                            return false;
                        }

                        if (currentFrame is not null)
                        {
                            if (!TryFinalizeApngFrame(currentFrame, frames ??= new List<ApngFrameDescriptor>()))
                            {
                                return false;
                            }
                        }

                        currentFrameUsesIdat = false;
                    }

                    int delayDen = rawDelayDen == 0 ? 100 : rawDelayDen;
                    int durationMs = Math.Max(MinFrameDurationMs, (int)Math.Round(rawDelayNum * 1000.0 / delayDen));

                    currentFrame = new ApngFrameBuilder(
                        seqNum,
                        (int)fw,
                        (int)fh,
                        (int)fx,
                        (int)fy,
                        durationMs,
                        disposeOp,
                        blendOp);
                    break;

                case ChunkIdat:
                    if (!seenIhdr || !seenActl)
                    {
                        // Regular static PNG (acTL must appear before IDAT).
                        return false;
                    }

                    seenIdat = true;
                    if (currentFrame is not null && currentFrameUsesIdat && dataLength > 0)
                    {
                        if (!currentFrame.TryAddSlice(dataOffset, dataLength))
                        {
                            return false;
                        }
                    }
                    break;

                case ChunkFdat:
                    if (!seenActl || !seenIdat || currentFrame is null || currentFrameUsesIdat || dataLength < 4)
                    {
                        return false;
                    }

                    int payloadLength = dataLength - 4;
                    if (payloadLength > 0 && !currentFrame.TryAddSlice(dataOffset + 4, payloadLength))
                    {
                        return false;
                    }
                    break;

                case ChunkIend:
                    offset = encodedBytes.Length;
                    break;
            }
        }

        if (!seenIhdr || !seenActl || !seenIdat)
        {
            return false;
        }

        if (currentFrame is not null)
        {
            if (!TryFinalizeApngFrame(currentFrame, frames ??= new List<ApngFrameDescriptor>()))
            {
                return false;
            }
        }

        if (frames is null || frames.Count <= 1)
        {
            return false;
        }

        if (actlNumFrames <= (uint)int.MaxValue && frames.Count > (int)actlNumFrames)
        {
            frames.RemoveRange((int)actlNumFrames, frames.Count - (int)actlNumFrames);
        }

        if (frames.Count <= 1)
        {
            return false;
        }

        byte[] sourceBytes = encodedBytes;
        if (copyEncodedBytes)
        {
            sourceBytes = new byte[encodedBytes.Length];
            Buffer.BlockCopy(encodedBytes, 0, sourceBytes, 0, encodedBytes.Length);
        }

        int repetitionCount = actlNumPlays > int.MaxValue ? int.MaxValue : (int)actlNumPlays;
        document = new ApngDocument(
            sourceBytes,
            canvasWidth,
            canvasHeight,
            bitDepth,
            colorType,
            compressionMethod,
            filterMethod,
            interlaceMethod,
            plteOffset,
            plteLength,
            trnsOffset,
            trnsLength,
            repetitionCount,
            frames.ToArray());
        return true;
    }

    private static bool TryFinalizeApngFrame(ApngFrameBuilder builder, List<ApngFrameDescriptor> frames)
    {
        if (builder.TotalPayloadBytes <= 0 || builder.TotalPayloadBytes > int.MaxValue || builder.DataSlices.Count == 0)
        {
            return false;
        }

        frames.Add(new ApngFrameDescriptor(
            builder.SequenceNumber,
            builder.Width,
            builder.Height,
            builder.XOffset,
            builder.YOffset,
            builder.DurationMs,
            builder.DisposeOp,
            builder.BlendOp,
            builder.DataSlices.ToArray(),
            (int)builder.TotalPayloadBytes));
        return true;
    }

    internal static byte[]? BuildStandaloneApngFramePng(ApngDocument document, ApngFrameDescriptor frame)
    {
        long totalLengthLong =
            8L +
            (12L + 13L) +
            (document.PlteLength > 0 ? 12L + document.PlteLength : 0L) +
            (document.TrnsLength > 0 ? 12L + document.TrnsLength : 0L) +
            (12L + frame.TotalPayloadBytes) +
            12L;

        if (totalLengthLong <= 0 || totalLengthLong > int.MaxValue)
        {
            return null;
        }

        var png = new byte[(int)totalLengthLong];
        int pos = 0;

        // 1. PNG signature
        Buffer.BlockCopy(PngSignature, 0, png, pos, PngSignature.Length);
        pos += PngSignature.Length;

        // 2. Synthesized IHDR chunk with frame dimensions and shared bit depth / color metadata
        WriteUInt32BigEndian(png, pos, 13u);
        pos += 4;
        int ihdrTypeOffset = pos;
        WriteUInt32BigEndian(png, pos, ChunkIhdr);
        pos += 4;
        WriteUInt32BigEndian(png, pos, (uint)frame.Width);
        pos += 4;
        WriteUInt32BigEndian(png, pos, (uint)frame.Height);
        pos += 4;
        png[pos++] = document.BitDepth;
        png[pos++] = document.ColorType;
        png[pos++] = document.CompressionMethod;
        png[pos++] = document.FilterMethod;
        png[pos++] = document.InterlaceMethod;
        WriteUInt32BigEndian(png, pos, ComputeCrc32(png, ihdrTypeOffset, 4 + 13));
        pos += 4;

        // 3. Shared PLTE chunk (indexed color palettes)
        if (document.PlteLength > 0)
        {
            WriteChunk(png, ref pos, ChunkPlte, document.EncodedBytes, document.PlteOffset, document.PlteLength);
        }

        // 4. Shared tRNS chunk (palette / colorkey transparency)
        if (document.TrnsLength > 0)
        {
            WriteChunk(png, ref pos, ChunkTrns, document.EncodedBytes, document.TrnsOffset, document.TrnsLength);
        }

        // 5. Reconstructed IDAT chunk from frame IDAT or sequence-stripped fdAT payloads
        WriteUInt32BigEndian(png, pos, (uint)frame.TotalPayloadBytes);
        pos += 4;
        int idatTypeOffset = pos;
        WriteUInt32BigEndian(png, pos, ChunkIdat);
        pos += 4;
        ApngDataSlice[] slices = frame.DataSlices;
        for (int i = 0; i < slices.Length; i++)
        {
            ApngDataSlice slice = slices[i];
            Buffer.BlockCopy(document.EncodedBytes, slice.Offset, png, pos, slice.Length);
            pos += slice.Length;
        }

        WriteUInt32BigEndian(png, pos, ComputeCrc32(png, idatTypeOffset, 4 + frame.TotalPayloadBytes));
        pos += 4;

        // 6. IEND chunk
        Buffer.BlockCopy(PngIendChunk, 0, png, pos, PngIendChunk.Length);
        return png;
    }

    internal static bool CompositeApngFrame(SKBitmap canvasBitmap, ApngDocument document, ApngFrameDescriptor frame)
    {
        byte[]? framePngBytes = BuildStandaloneApngFramePng(document, frame);
        if (framePngBytes is null)
        {
            return false;
        }

        using SKBitmap? frameBitmap = SKBitmap.Decode(framePngBytes);
        if (frameBitmap is null ||
            frameBitmap.Width != frame.Width ||
            frameBitmap.Height != frame.Height)
        {
            return false;
        }

        using var canvas = new SKCanvas(canvasBitmap);
        using var paint = new SKPaint
        {
            BlendMode = frame.BlendOp == ApngBlendOpSource ? SKBlendMode.Src : SKBlendMode.SrcOver,
            IsAntialias = false
        };

        var clipRect = new SKRect(
            frame.XOffset,
            frame.YOffset,
            frame.XOffset + frame.Width,
            frame.YOffset + frame.Height);

        canvas.Save();
        canvas.ClipRect(clipRect);
        canvas.DrawBitmap(frameBitmap, frame.XOffset, frame.YOffset, paint);
        canvas.Restore();
        return true;
    }

    internal static void ApplyApngDisposal(
        SKBitmap canvasBitmap,
        ApngFrameDescriptor previousFrame,
        int previousFrameIndex,
        byte[]? previousBackup,
        bool hasPreviousBackup,
        int tightRowBytes,
        int height)
    {
        switch (previousFrame.DisposeOp)
        {
            case ApngDisposeOpNone:
                break;

            case ApngDisposeOpBackground:
                ClearFrameRect(
                    canvasBitmap,
                    new SKRectI(
                        previousFrame.XOffset,
                        previousFrame.YOffset,
                        previousFrame.XOffset + previousFrame.Width,
                        previousFrame.YOffset + previousFrame.Height));
                break;

            case ApngDisposeOpPrevious:
                if (previousFrameIndex == 0 || !hasPreviousBackup || previousBackup is null)
                {
                    ClearFrameRect(
                        canvasBitmap,
                        new SKRectI(
                            previousFrame.XOffset,
                            previousFrame.YOffset,
                            previousFrame.XOffset + previousFrame.Width,
                            previousFrame.YOffset + previousFrame.Height));
                }
                else
                {
                    CopyBgraToBitmap(previousBackup, canvasBitmap, tightRowBytes, height);
                }
                break;
        }
    }

    internal static bool TryGetFrameInfo(
        SKCodec codec,
        SKCodecFrameInfo[]? fallbackInfos,
        int index,
        out SKCodecFrameInfo info)
    {
        if (codec.GetFrameInfo(index, out info))
        {
            return true;
        }

        if (fallbackInfos is not null && index >= 0 && index < fallbackInfos.Length)
        {
            info = fallbackInfos[index];
            return true;
        }

        info = default;
        return false;
    }

    internal static bool IsAcceptableDecodeResult(SKCodecResult result) =>
        result == SKCodecResult.Success || result == SKCodecResult.IncompleteInput;

    internal static int NormalizeFrameDuration(int rawDurationMs) =>
        rawDurationMs < MinFrameDurationMs ? DefaultNormalizedDurationMs : rawDurationMs;

    internal static int NormalizeCodecRepetitionCount(int codecRepetitions)
    {
        // SkiaSharp SKCodec.RepetitionCount uses: -1 = infinite, 0 = play once (0 repeats),
        // N > 0 = repeat N times (N + 1 total plays). MacAnimatedImageData / MacImage uses:
        // 0 = infinite, N > 0 = total play count (_completedLoops >= RepetitionCount).
        return codecRepetitions < 0
            ? 0
            : (codecRepetitions == int.MaxValue ? int.MaxValue : codecRepetitions + 1);
    }

    internal static void ClearFrameRect(SKBitmap bitmap, SKRectI frameRect)
    {
        SKRectI clamped = SKRectI.Intersect(frameRect, new SKRectI(0, 0, bitmap.Width, bitmap.Height));
        if (clamped.IsEmpty)
        {
            return;
        }

        if (clamped.Left == 0 && clamped.Top == 0 && clamped.Width == bitmap.Width && clamped.Height == bitmap.Height)
        {
            bitmap.Erase(SKColors.Transparent);
            return;
        }

        using var canvas = new SKCanvas(bitmap);
        using var clearPaint = new SKPaint
        {
            BlendMode = SKBlendMode.Clear,
            Color = SKColors.Transparent
        };
        canvas.DrawRect(clamped, clearPaint);
    }

    internal static void CopyBgraToBitmap(byte[] sourcePixels, SKBitmap target, int tightRowBytes, int height)
    {
        IntPtr destPtr = target.GetPixels();
        int bitmapRowBytes = target.RowBytes;
        int totalBytes = tightRowBytes * height;
        if (bitmapRowBytes == tightRowBytes)
        {
            Marshal.Copy(sourcePixels, 0, destPtr, totalBytes);
            return;
        }

        for (int y = 0; y < height; y++)
        {
            IntPtr rowPtr = IntPtr.Add(destPtr, y * bitmapRowBytes);
            Marshal.Copy(sourcePixels, y * tightRowBytes, rowPtr, tightRowBytes);
        }
    }

    internal static void CopyBitmapToTightBgra(SKBitmap source, byte[] destination, int tightRowBytes, int height)
    {
        IntPtr srcPtr = source.GetPixels();
        int bitmapRowBytes = source.RowBytes;
        int totalBytes = tightRowBytes * height;
        if (bitmapRowBytes == tightRowBytes)
        {
            Marshal.Copy(srcPtr, destination, 0, totalBytes);
            return;
        }

        for (int y = 0; y < height; y++)
        {
            IntPtr rowPtr = IntPtr.Add(srcPtr, y * bitmapRowBytes);
            Marshal.Copy(rowPtr, destination, y * tightRowBytes, tightRowBytes);
        }
    }

    internal static byte[] ExtractTightBgraPixels(SKBitmap source, int tightRowBytes, int height, int totalBytes)
    {
        var buffer = new byte[totalBytes];
        CopyBitmapToTightBgra(source, buffer, tightRowBytes, height);
        return buffer;
    }

    private static bool IsPngSignature(byte[] bytes)
    {
        if (bytes.Length < PngSignature.Length)
        {
            return false;
        }

        for (int i = 0; i < PngSignature.Length; i++)
        {
            if (bytes[i] != PngSignature[i])
            {
                return false;
            }
        }

        return true;
    }

    private static ushort ReadUInt16BigEndian(byte[] buffer, int offset) =>
        (ushort)((buffer[offset] << 8) | buffer[offset + 1]);

    private static uint ReadUInt32BigEndian(byte[] buffer, int offset) =>
        ((uint)buffer[offset] << 24) |
        ((uint)buffer[offset + 1] << 16) |
        ((uint)buffer[offset + 2] << 8) |
        buffer[offset + 3];

    private static void WriteUInt32BigEndian(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static void WriteChunk(
        byte[] destination,
        ref int pos,
        uint chunkType,
        byte[] source,
        int sourceOffset,
        int length)
    {
        WriteUInt32BigEndian(destination, pos, (uint)length);
        pos += 4;
        int typeOffset = pos;
        WriteUInt32BigEndian(destination, pos, chunkType);
        pos += 4;
        if (length > 0)
        {
            Buffer.BlockCopy(source, sourceOffset, destination, pos, length);
            pos += length;
        }

        WriteUInt32BigEndian(destination, pos, ComputeCrc32(destination, typeOffset, 4 + length));
        pos += 4;
    }

    private static uint[] BuildCrc32Table()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1u) != 0u ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            }

            table[n] = c;
        }

        return table;
    }

    private static uint ComputeCrc32(byte[] buffer, int offset, int length)
    {
        uint crc = 0xFFFFFFFFu;
        int end = offset + length;
        for (int i = offset; i < end; i++)
        {
            crc = Crc32Table[(crc ^ buffer[i]) & 0xFFu] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    internal readonly struct ApngDataSlice
    {
        public ApngDataSlice(int offset, int length)
        {
            Offset = offset;
            Length = length;
        }

        public int Offset { get; }
        public int Length { get; }
    }

    private sealed class ApngFrameBuilder
    {
        public ApngFrameBuilder(
            uint sequenceNumber,
            int width,
            int height,
            int xOffset,
            int yOffset,
            int durationMs,
            byte disposeOp,
            byte blendOp)
        {
            SequenceNumber = sequenceNumber;
            Width = width;
            Height = height;
            XOffset = xOffset;
            YOffset = yOffset;
            DurationMs = durationMs;
            DisposeOp = disposeOp;
            BlendOp = blendOp;
            DataSlices = new List<ApngDataSlice>(2);
        }

        public uint SequenceNumber { get; }
        public int Width { get; }
        public int Height { get; }
        public int XOffset { get; }
        public int YOffset { get; }
        public int DurationMs { get; }
        public byte DisposeOp { get; }
        public byte BlendOp { get; }
        public List<ApngDataSlice> DataSlices { get; }
        public long TotalPayloadBytes { get; private set; }

        public bool TryAddSlice(int offset, int length)
        {
            if (length <= 0)
            {
                return true;
            }

            if (TotalPayloadBytes + length > int.MaxValue)
            {
                return false;
            }

            DataSlices.Add(new ApngDataSlice(offset, length));
            TotalPayloadBytes += length;
            return true;
        }
    }

    internal sealed class ApngFrameDescriptor
    {
        public ApngFrameDescriptor(
            uint sequenceNumber,
            int width,
            int height,
            int xOffset,
            int yOffset,
            int durationMs,
            byte disposeOp,
            byte blendOp,
            ApngDataSlice[] dataSlices,
            int totalPayloadBytes)
        {
            SequenceNumber = sequenceNumber;
            Width = width;
            Height = height;
            XOffset = xOffset;
            YOffset = yOffset;
            DurationMs = durationMs;
            DisposeOp = disposeOp;
            BlendOp = blendOp;
            DataSlices = dataSlices;
            TotalPayloadBytes = totalPayloadBytes;
        }

        public uint SequenceNumber { get; }
        public int Width { get; }
        public int Height { get; }
        public int XOffset { get; }
        public int YOffset { get; }
        public int DurationMs { get; }
        public byte DisposeOp { get; }
        public byte BlendOp { get; }
        public ApngDataSlice[] DataSlices { get; }
        public int TotalPayloadBytes { get; }
    }

    internal sealed class ApngDocument
    {
        public ApngDocument(
            byte[] encodedBytes,
            int width,
            int height,
            byte bitDepth,
            byte colorType,
            byte compressionMethod,
            byte filterMethod,
            byte interlaceMethod,
            int plteOffset,
            int plteLength,
            int trnsOffset,
            int trnsLength,
            int repetitionCount,
            ApngFrameDescriptor[] frames)
        {
            EncodedBytes = encodedBytes;
            Width = width;
            Height = height;
            BitDepth = bitDepth;
            ColorType = colorType;
            CompressionMethod = compressionMethod;
            FilterMethod = filterMethod;
            InterlaceMethod = interlaceMethod;
            PlteOffset = plteOffset;
            PlteLength = plteLength;
            TrnsOffset = trnsOffset;
            TrnsLength = trnsLength;
            RepetitionCount = repetitionCount;
            Frames = frames;
        }

        public byte[] EncodedBytes { get; }
        public int Width { get; }
        public int Height { get; }
        public byte BitDepth { get; }
        public byte ColorType { get; }
        public byte CompressionMethod { get; }
        public byte FilterMethod { get; }
        public byte InterlaceMethod { get; }
        public int PlteOffset { get; }
        public int PlteLength { get; }
        public int TrnsOffset { get; }
        public int TrnsLength { get; }
        public int RepetitionCount { get; }
        public ApngFrameDescriptor[] Frames { get; }
    }
}

/// <summary>
/// Frame-on-demand streaming animated image session backed by either SkiaSharp's <see cref="SKCodec"/>
/// (GIF / animated WebP) or pure-C# APNG chunk decoding, maintaining a single reusable premultiplied
/// BGRA canvas (<c>O(width * height * 4)</c>) plus an optional lazy restore-previous backup buffer.
/// </summary>
public sealed class SkiaStreamingAnimatedImage : IMacStreamingAnimatedImage
{
    private readonly object _sync = new();
    private readonly int _frameCount;
    private readonly int _width;
    private readonly int _height;
    private readonly int _repetitionCount;
    private readonly int _tightRowBytes;
    private readonly int _frameByteCount;
    private readonly SKImageInfo _targetInfo;
    private readonly int[] _frameDurationsMs;
    private readonly SKCodecFrameInfo[]? _codecFrameInfos;

    private SKData? _data;
    private SKCodec? _codec;
    private SkiaAnimatedImageDecoder.ApngDocument? _apngDocument;
    private SKBitmap? _canvasBitmap;
    private byte[]? _previousBackup;
    private int _currentCanvasFrame;
    private int _savedFrameIndex;
    private bool _hasApngPreviousBackup;
    private List<int>? _chainScratch;
    private bool _disposed;

    private SkiaStreamingAnimatedImage(
        SKData? data,
        SKCodec? codec,
        SKCodecFrameInfo[]? codecFrameInfos,
        SkiaAnimatedImageDecoder.ApngDocument? apngDocument,
        int[] frameDurationsMs,
        SKBitmap canvasBitmap,
        SKImageInfo targetInfo,
        int width,
        int height,
        int repetitionCount,
        int initialCanvasFrame)
    {
        _data = data;
        _codec = codec;
        _codecFrameInfos = codecFrameInfos;
        _apngDocument = apngDocument;
        _frameDurationsMs = frameDurationsMs;
        _frameCount = frameDurationsMs.Length;
        _canvasBitmap = canvasBitmap;
        _targetInfo = targetInfo;
        _width = width;
        _height = height;
        _repetitionCount = repetitionCount;
        _tightRowBytes = width * 4;
        _frameByteCount = _tightRowBytes * height;
        _currentCanvasFrame = initialCanvasFrame;
        _savedFrameIndex = -1;
    }

    internal static SkiaStreamingAnimatedImage CreateFromCodec(
        SKData data,
        SKCodec codec,
        SKCodecFrameInfo[] frameInfos,
        int[] frameDurationsMs,
        SKBitmap canvasBitmap,
        SKImageInfo targetInfo,
        int width,
        int height,
        int repetitionCount)
    {
        return new SkiaStreamingAnimatedImage(
            data,
            codec,
            frameInfos,
            apngDocument: null,
            frameDurationsMs,
            canvasBitmap,
            targetInfo,
            width,
            height,
            repetitionCount,
            initialCanvasFrame: -1);
    }

    internal static SkiaStreamingAnimatedImage CreateFromApng(
        SkiaAnimatedImageDecoder.ApngDocument apngDocument,
        int[] frameDurationsMs,
        SKBitmap canvasBitmap,
        SKImageInfo targetInfo,
        int width,
        int height,
        int repetitionCount,
        int initialCanvasFrame)
    {
        return new SkiaStreamingAnimatedImage(
            data: null,
            codec: null,
            codecFrameInfos: null,
            apngDocument,
            frameDurationsMs,
            canvasBitmap,
            targetInfo,
            width,
            height,
            repetitionCount,
            initialCanvasFrame);
    }

    /// <inheritdoc />
    public int FrameCount => _frameCount;

    /// <inheritdoc />
    public int Width => _width;

    /// <inheritdoc />
    public int Height => _height;

    /// <inheritdoc />
    public int RepetitionCount => _repetitionCount;

    /// <inheritdoc />
    public int GetFrameDurationMs(int frameIndex)
    {
        if (frameIndex < 0 || frameIndex >= _frameDurationsMs.Length)
        {
            return SkiaAnimatedImageDecoder.DefaultNormalizedDurationMs;
        }

        return _frameDurationsMs[frameIndex];
    }

    /// <inheritdoc />
    public bool TryCopyFrameBgra(int frameIndex, byte[] destinationBgraBuffer)
    {
        if (destinationBgraBuffer is null ||
            frameIndex < 0 ||
            frameIndex >= _frameCount ||
            destinationBgraBuffer.Length < _frameByteCount)
        {
            return false;
        }

        lock (_sync)
        {
            if (_disposed || _canvasBitmap is null)
            {
                return false;
            }

            try
            {
                bool ready = _apngDocument is not null
                    ? EnsureApngFrameLocked(frameIndex)
                    : EnsureCodecFrameLocked(frameIndex);

                if (!ready)
                {
                    return false;
                }

                SkiaAnimatedImageDecoder.CopyBitmapToTightBgra(
                    _canvasBitmap,
                    destinationBgraBuffer,
                    _tightRowBytes,
                    _height);
                return true;
            }
            catch
            {
                _currentCanvasFrame = -1;
                _hasApngPreviousBackup = false;
                return false;
            }
        }
    }

    /// <summary>
    /// Thread-safely releases all underlying native <see cref="SKCodec"/>, <see cref="SKData"/>,
    /// and <see cref="SKBitmap"/> resources.
    /// </summary>
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _codec?.Dispose();
            _codec = null;
            _data?.Dispose();
            _data = null;
            _canvasBitmap?.Dispose();
            _canvasBitmap = null;
            _previousBackup = null;
            _apngDocument = null;
            _chainScratch = null;
            _currentCanvasFrame = -1;
            _savedFrameIndex = -1;
            _hasApngPreviousBackup = false;
        }
    }

    private bool EnsureApngFrameLocked(int targetFrame)
    {
        SkiaAnimatedImageDecoder.ApngDocument? document = _apngDocument;
        SKBitmap? canvasBitmap = _canvasBitmap;
        if (document is null || canvasBitmap is null)
        {
            return false;
        }

        if (_currentCanvasFrame == targetFrame)
        {
            return true;
        }

        int startFrame;
        if (_currentCanvasFrame < 0 || targetFrame < _currentCanvasFrame)
        {
            startFrame = 0;
            _currentCanvasFrame = -1;
            _hasApngPreviousBackup = false;
        }
        else
        {
            startFrame = _currentCanvasFrame + 1;
        }

        for (int step = startFrame; step <= targetFrame; step++)
        {
            if (step == 0)
            {
                canvasBitmap.Erase(SKColors.Transparent);
                _hasApngPreviousBackup = false;
            }
            else
            {
                SkiaAnimatedImageDecoder.ApplyApngDisposal(
                    canvasBitmap,
                    document.Frames[step - 1],
                    step - 1,
                    _previousBackup,
                    _hasApngPreviousBackup,
                    _tightRowBytes,
                    _height);
            }

            SkiaAnimatedImageDecoder.ApngFrameDescriptor frame = document.Frames[step];
            if (frame.DisposeOp == SkiaAnimatedImageDecoder.ApngDisposeOpPrevious && step > 0)
            {
                _previousBackup ??= new byte[_frameByteCount];
                SkiaAnimatedImageDecoder.CopyBitmapToTightBgra(canvasBitmap, _previousBackup, _tightRowBytes, _height);
                _hasApngPreviousBackup = true;
            }
            else
            {
                _hasApngPreviousBackup = false;
            }

            if (!SkiaAnimatedImageDecoder.CompositeApngFrame(canvasBitmap, document, frame))
            {
                _currentCanvasFrame = -1;
                _hasApngPreviousBackup = false;
                return false;
            }

            _currentCanvasFrame = step;
        }

        return true;
    }

    private bool EnsureCodecFrameLocked(int targetFrame)
    {
        SKCodec? codec = _codec;
        SKBitmap? canvasBitmap = _canvasBitmap;
        SKCodecFrameInfo[]? frameInfos = _codecFrameInfos;
        if (codec is null || canvasBitmap is null || frameInfos is null)
        {
            return false;
        }

        if (_currentCanvasFrame == targetFrame)
        {
            return true;
        }

        IntPtr canvasPixelsPtr = canvasBitmap.GetPixels();
        if (canvasPixelsPtr == IntPtr.Zero)
        {
            return false;
        }

        int directRequired = GetSanitizedRequiredFrame(targetFrame);

        // Fast path 1: target frame is an independent keyframe (e.g., frame 0 on startup or loop wrap).
        if (directRequired < 0)
        {
            return DecodeSingleCodecStepLocked(codec, canvasBitmap, canvasPixelsPtr, targetFrame, requiredFrame: -1);
        }

        // Fast path 2: sequential playback where the canvas already holds targetFrame's required base.
        if (_currentCanvasFrame == directRequired)
        {
            return DecodeSingleCodecStepLocked(codec, canvasBitmap, canvasPixelsPtr, targetFrame, requiredFrame: directRequired);
        }

        // Fast path 3: prior frame used RestorePrevious and our single backup holds the required base.
        if (_savedFrameIndex == directRequired && _previousBackup is not null)
        {
            SkiaAnimatedImageDecoder.CopyBgraToBitmap(_previousBackup, canvasBitmap, _tightRowBytes, _height);
            _currentCanvasFrame = directRequired;
            return DecodeSingleCodecStepLocked(codec, canvasBitmap, canvasPixelsPtr, targetFrame, requiredFrame: directRequired);
        }

        // General path (frame skip or backward seek): trace minimal RequiredFrame chain back to a
        // keyframe (-1), the current canvas frame, or the single RestorePrevious backup, then replay forward.
        List<int> chain = _chainScratch ??= new List<int>(16);
        chain.Clear();

        int cursor = targetFrame;
        int baseFrame = -1;
        bool restoreFromSaved = false;

        while (cursor >= 0)
        {
            chain.Add(cursor);
            int req = GetSanitizedRequiredFrame(cursor);
            if (req < 0)
            {
                baseFrame = -1;
                break;
            }

            if (req == _currentCanvasFrame)
            {
                baseFrame = _currentCanvasFrame;
                break;
            }

            if (req == _savedFrameIndex && _previousBackup is not null)
            {
                baseFrame = _savedFrameIndex;
                restoreFromSaved = true;
                break;
            }

            cursor = req;
        }

        if (restoreFromSaved && _previousBackup is not null)
        {
            SkiaAnimatedImageDecoder.CopyBgraToBitmap(_previousBackup, canvasBitmap, _tightRowBytes, _height);
            _currentCanvasFrame = baseFrame;
        }

        for (int i = chain.Count - 1; i >= 0; i--)
        {
            int step = chain[i];
            int stepRequired = i == chain.Count - 1 ? baseFrame : chain[i + 1];
            if (!DecodeSingleCodecStepLocked(codec, canvasBitmap, canvasPixelsPtr, step, stepRequired))
            {
                return false;
            }
        }

        return true;
    }

    private bool DecodeSingleCodecStepLocked(
        SKCodec codec,
        SKBitmap canvasBitmap,
        IntPtr canvasPixelsPtr,
        int stepIndex,
        int requiredFrame)
    {
        SKCodecFrameInfo[] frameInfos = _codecFrameInfos!;
        SKCodecFrameInfo stepInfo = frameInfos[stepIndex];

        int priorFrame;
        if (requiredFrame < 0)
        {
            canvasBitmap.Erase(SKColors.Transparent);
            priorFrame = -1;
        }
        else
        {
            // Snapshot the required base frame before applying background clear or overwriting it
            // whenever the incoming frame specifies RestorePrevious disposal.
            if (stepInfo.DisposalMethod == SKCodecAnimationDisposalMethod.RestorePrevious &&
                _savedFrameIndex != requiredFrame)
            {
                _previousBackup ??= new byte[_frameByteCount];
                SkiaAnimatedImageDecoder.CopyBitmapToTightBgra(canvasBitmap, _previousBackup, _tightRowBytes, _height);
                _savedFrameIndex = requiredFrame;
            }

            SKCodecFrameInfo priorInfo = frameInfos[requiredFrame];
            if (priorInfo.DisposalMethod == SKCodecAnimationDisposalMethod.RestoreBackgroundColor)
            {
                SkiaAnimatedImageDecoder.ClearFrameRect(canvasBitmap, priorInfo.FrameRect);
            }

            priorFrame = requiredFrame;
        }

        var options = new SKCodecOptions(stepIndex, priorFrame);
        SKCodecResult result = codec.GetPixels(_targetInfo, canvasPixelsPtr, options);

        // Defensive retry from scratch if the codec rejects incremental PriorFrame composition.
        if (!SkiaAnimatedImageDecoder.IsAcceptableDecodeResult(result) && priorFrame >= 0)
        {
            canvasBitmap.Erase(SKColors.Transparent);
            result = codec.GetPixels(_targetInfo, canvasPixelsPtr, new SKCodecOptions(stepIndex));
        }

        if (!SkiaAnimatedImageDecoder.IsAcceptableDecodeResult(result))
        {
            _currentCanvasFrame = -1;
            return false;
        }

        _currentCanvasFrame = stepIndex;
        return true;
    }

    private int GetSanitizedRequiredFrame(int frameIndex)
    {
        SKCodecFrameInfo[]? frameInfos = _codecFrameInfos;
        if (frameInfos is null || frameIndex <= 0 || frameIndex >= frameInfos.Length)
        {
            return -1;
        }

        int req = frameInfos[frameIndex].RequiredFrame;
        return req >= 0 && req < frameIndex ? req : -1;
    }
}
