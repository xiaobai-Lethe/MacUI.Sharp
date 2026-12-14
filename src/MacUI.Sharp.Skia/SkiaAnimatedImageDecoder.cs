using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// SkiaSharp <see cref="SKCodec"/> implementation of <see cref="IMacAnimatedImageDecoder"/>
/// supporting multi-frame animated GIF and animated WebP images with proper per-frame timing,
/// <see cref="SKCodecFrameInfo.RequiredFrame"/> / <see cref="SKCodecAnimationDisposalMethod"/>
/// composition onto a persistent premultiplied BGRA canvas, and bounded frame/memory limits.
/// </summary>
public sealed class SkiaAnimatedImageDecoder : IMacAnimatedImageDecoder
{
    /// <summary>
    /// Default maximum number of frames decoded per animated image.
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
    /// Normalized frame duration (in milliseconds) substituted when encoded delay is below <see cref="MinFrameDurationMs"/>.
    /// </summary>
    public const int DefaultNormalizedDurationMs = 100;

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
    /// Gets the maximum number of animation frames decoded for a single image.
    /// </summary>
    public int MaxFrames => _maxFrames;

    /// <summary>
    /// Gets the maximum total decoded pixel byte ceiling for a single animated image.
    /// </summary>
    public long MaxDecodedBytes => _maxDecodedBytes;

    /// <summary>
    /// Registers <see cref="Shared"/> as <see cref="MacImageSource.AnimatedDecoder"/> when no
    /// decoder has been configured yet.
    /// </summary>
    public static void EnsureRegistered()
    {
        MacImageSource.AnimatedDecoder ??= Shared;
    }

    /// <inheritdoc />
    public bool TryDecode(byte[] encodedBytes, out MacAnimatedImageData? animatedData)
    {
        animatedData = null;
        if (encodedBytes is null || encodedBytes.Length == 0)
        {
            return false;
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

            // SkiaSharp SKCodec.RepetitionCount uses: -1 = infinite, 0 = play once (0 repeats),
            // N > 0 = repeat N times (N + 1 total plays). MacAnimatedImageData / MacImage uses:
            // 0 = infinite, N > 0 = total play count (_completedLoops >= RepetitionCount).
            int codecRepetitions = codec.RepetitionCount;
            int normalizedLoops = codecRepetitions < 0
                ? 0
                : (codecRepetitions == int.MaxValue ? int.MaxValue : codecRepetitions + 1);

            animatedData = new MacAnimatedImageData(decodedFrames, normalizedLoops);
            return true;
        }
        catch
        {
            animatedData = null;
            return false;
        }
    }

    private static bool TryGetFrameInfo(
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

    private static bool IsAcceptableDecodeResult(SKCodecResult result) =>
        result == SKCodecResult.Success || result == SKCodecResult.IncompleteInput;

    private static int NormalizeFrameDuration(int rawDurationMs) =>
        rawDurationMs < MinFrameDurationMs ? DefaultNormalizedDurationMs : rawDurationMs;

    private static void ClearFrameRect(SKBitmap bitmap, SKRectI frameRect)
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

    private static void CopyBgraToBitmap(byte[] sourcePixels, SKBitmap target, int tightRowBytes, int height)
    {
        IntPtr destPtr = target.GetPixels();
        int bitmapRowBytes = target.RowBytes;
        if (bitmapRowBytes == tightRowBytes)
        {
            Marshal.Copy(sourcePixels, 0, destPtr, sourcePixels.Length);
            return;
        }

        for (int y = 0; y < height; y++)
        {
            IntPtr rowPtr = IntPtr.Add(destPtr, y * bitmapRowBytes);
            Marshal.Copy(sourcePixels, y * tightRowBytes, rowPtr, tightRowBytes);
        }
    }

    private static byte[] ExtractTightBgraPixels(SKBitmap source, int tightRowBytes, int height, int totalBytes)
    {
        var buffer = new byte[totalBytes];
        IntPtr srcPtr = source.GetPixels();
        int bitmapRowBytes = source.RowBytes;
        if (bitmapRowBytes == tightRowBytes)
        {
            Marshal.Copy(srcPtr, buffer, 0, totalBytes);
            return buffer;
        }

        for (int y = 0; y < height; y++)
        {
            IntPtr rowPtr = IntPtr.Add(srcPtr, y * bitmapRowBytes);
            Marshal.Copy(rowPtr, buffer, y * tightRowBytes, tightRowBytes);
        }

        return buffer;
    }
}
