using System.Diagnostics;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Process-wide facade exposing thread-safe Skia resource caches shared across
/// <see cref="SkiaMacCanvas"/> instances to eliminate redundant per-frame native allocations.
/// </summary>
public static class SkiaResourceCaches
{
    private const float MinDpiInvalidationDelta = 0.05f - 1e-6f;

    private static int _dpiListenerRegistered;
    private static long _dpiInvalidationCount;

    static SkiaResourceCaches()
    {
        EnsureDpiListenerRegistered();
    }

    /// <summary>
    /// Gets the process-wide bounded LRU cache of origin-normalized Apple continuous-curvature
    /// (Squircle) <see cref="SKPath"/> geometries.
    /// </summary>
    public static SquirclePathCache SharedSquircleCache => SquirclePathCache.Shared;

    /// <summary>
    /// Gets the process-wide bounded LRU cache of quantized Gaussian <see cref="SKImageFilter"/>
    /// (full-resolution and half-resolution downsampled) and <see cref="SKMaskFilter"/> instances.
    /// </summary>
    public static SkiaBlurFilterCache SharedBlurFilterCache => SkiaBlurFilterCache.Shared;

    /// <summary>
    /// Gets the process-wide bounded LRU cache of pre-rendered AntdUI-style outer drop shadow
    /// <see cref="SKImage"/> bitmaps (both exact-size and 9-slice) for single-quad shadow rendering.
    /// </summary>
    public static SkiaShadowBitmapCache SharedShadowBitmapCache => SkiaShadowBitmapCache.Shared;

    /// <summary>
    /// Gets the process-wide bounded LRU cache of configured <see cref="SKFont"/> instances and
    /// their precomputed <see cref="SKFontMetrics"/>.
    /// </summary>
    public static SkiaFontCache SharedFontCache => SkiaFontCache.Shared;

    /// <summary>
    /// Gets the process-wide bounded LRU cache of linear and radial gradient <see cref="SKShader"/>
    /// instances keyed by quantized bounds, geometry, and gradient stops.
    /// </summary>
    public static SkiaGradientShaderCache SharedGradientShaderCache => SkiaGradientShaderCache.Shared;

    /// <summary>
    /// Gets the cumulative number of dynamic DPI cache invalidations executed by <see cref="OnDpiScaleChanged"/>.
    /// </summary>
    public static long DpiInvalidationCount => Interlocked.Read(ref _dpiInvalidationCount);

    /// <summary>
    /// Idempotently subscribes <see cref="OnDpiScaleChanged"/> to <see cref="MacConfig.DpiScaleChanged"/>
    /// so DPI-sensitive Skia caches automatically invalidate when a window changes display scaling.
    /// </summary>
    public static void EnsureDpiListenerRegistered()
    {
        if (Interlocked.Exchange(ref _dpiListenerRegistered, 1) == 0)
        {
            MacConfig.DpiScaleChanged += OnDpiScaleChanged;
        }
    }

    /// <summary>
    /// Invalidates DPI-sensitive shared Skia caches in response to a display DPI scale change without
    /// disturbing actively leased native resources.
    /// </summary>
    /// <param name="oldDpiScale">Previous display DPI scale factor (must be finite and positive).</param>
    /// <param name="newDpiScale">New display DPI scale factor (must be finite and positive).</param>
    public static void OnDpiScaleChanged(float oldDpiScale, float newDpiScale)
    {
        if (float.IsNaN(oldDpiScale) || float.IsInfinity(oldDpiScale) || oldDpiScale <= 0f ||
            float.IsNaN(newDpiScale) || float.IsInfinity(newDpiScale) || newDpiScale <= 0f ||
            Math.Abs(oldDpiScale - newDpiScale) < MinDpiInvalidationDelta)
        {
            return;
        }

        Interlocked.Increment(ref _dpiInvalidationCount);

        SkiaShadowBitmapCache.Shared.Clear();
        SkiaFontCache.Shared.Clear();
        SkiaBlurFilterCache.Shared.TrimRetired();
        SkiaGradientShaderCache.Shared.Clear();
        SkiaTextMeasurer.Shared.ClearCaches();
    }

    /// <summary>
    /// Gets the process-wide cached Perlin fractal noise <see cref="SKShader"/> used for
    /// macOS frosted-glass micro-grain overlays, inversely scaled to <paramref name="dpiScale"/>
    /// (bucketed to 0.25x quarter-steps with a 1.0x minimum) so HiDPI displays render crisp
    /// 1-physical-pixel micro-grain. Callers MUST NOT dispose the returned shader.
    /// </summary>
    /// <param name="dpiScale">Target display DPI scale factor (clamped and quantized in 0.25x steps within <c>[1.0, 4.0]</c>; non-finite or values &lt;= <c>1.0</c> use <c>1.0</c>).</param>
    /// <returns>The cached Perlin micro-grain <see cref="SKShader"/>, or <see langword="null"/> if Skia shader creation fails.</returns>
    public static SKShader? GetFrostedGrainShader(float dpiScale = 1f) =>
        FrostedGrainShaderCache.GetOrCreate(dpiScale);

    /// <summary>
    /// Drains and disposes deferred-retirement native resources whose unleased grace period has elapsed
    /// across process-wide caches (<see cref="SkiaBlurFilterCache.Shared"/>, <see cref="SkiaImageCache.Shared"/>,
    /// and <see cref="SkiaGradientShaderCache.Shared"/>).
    /// Safe to invoke periodically at frame boundaries (for example from <see cref="SkiaSurfaceHost.Flush"/>):
    /// uses a lock-free fast path when queues are empty and never disturbs active leases or unexpired burst retirements.
    /// </summary>
    public static void TrimExpiredRetirements()
    {
        SkiaBlurFilterCache.TrimExpiredRetirements();
        SkiaImageCache.TrimExpiredRetirements();
        SkiaGradientShaderCache.TrimExpiredRetirements();
    }

    /// <summary>
    /// Immediately drains all pending deferred-retirement queues across process-wide caches
    /// (<see cref="SkiaBlurFilterCache.Shared"/>, <see cref="SkiaImageCache.Shared"/>, and
    /// <see cref="SkiaGradientShaderCache.Shared"/>) without evicting active cached entries or disturbing
    /// active leases. Safe to call when idle or under memory pressure.
    /// </summary>
    public static void TrimAll()
    {
        SkiaBlurFilterCache.Shared.TrimRetired();
        SkiaImageCache.Shared.TrimRetired();
        SkiaGradientShaderCache.Shared.TrimRetired();
    }

    /// <summary>
    /// Evicts cached entries and pending deferred retirements across all evictable process-wide Skia resource caches
    /// (<see cref="SharedSquircleCache"/>, <see cref="SharedBlurFilterCache"/>, <see cref="SharedShadowBitmapCache"/>,
    /// <see cref="SharedFontCache"/>, <see cref="SharedGradientShaderCache"/>, and <see cref="SkiaImageCache.Shared"/>).
    /// Actively leased native resources remain valid and undisposed until their leases are returned.
    /// </summary>
    public static void ClearAll()
    {
        SquirclePathCache.Shared.Clear();
        SkiaBlurFilterCache.Shared.Clear();
        SkiaShadowBitmapCache.Shared.Clear();
        SkiaFontCache.Shared.Clear();
        SkiaImageCache.Shared.Clear();
        SkiaGradientShaderCache.Shared.Clear();
    }
}

/// <summary>
/// Thread-safe cache for the Perlin fractal noise <see cref="SKShader"/> used by
/// frosted vibrancy and Liquid Glass backdrop blur surfaces, supporting HiDPI quarter-step
/// inverse scaling so micro-grain stays crisp at 1 physical pixel across 1x-4x displays.
/// </summary>
public static class FrostedGrainShaderCache
{
    /// <summary>Horizontal Perlin base frequency matching macOS optical etched-glass grain.</summary>
    public const float BaseFrequencyX = 0.65f;

    /// <summary>Vertical Perlin base frequency matching macOS optical etched-glass grain.</summary>
    public const float BaseFrequencyY = 0.65f;

    /// <summary>Octave count for subtle single-octave micro-grain without visual muddiness.</summary>
    public const int NumOctaves = 1;

    /// <summary>Deterministic noise seed so frames do not flicker.</summary>
    public const float Seed = 0f;

    /// <summary>Seamless tile dimension in pixels for the pre-baked frosted micro-grain texture.</summary>
    public const int TileSize = 128;

    private const int MinScaleQuarter = 4;   // 1.00x
    private const int MaxScaleQuarter = 16;  // 4.00x
    private const float ScaleQuantizationStep = 0.25f;

    private static readonly Lazy<SKImage?> SharedGrainTileImage = new(
        CreatePrebakedGrainTileImage,
        LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<SKShader?>[] ScaleBucketShaders = CreateScaleBucketLazies();

    private static Lazy<SKShader?>[] CreateScaleBucketLazies()
    {
        int count = MaxScaleQuarter - MinScaleQuarter + 1;
        var buckets = new Lazy<SKShader?>[count];
        for (int i = 0; i < count; i++)
        {
            float bucketScale = (MinScaleQuarter + i) * ScaleQuantizationStep;
            buckets[i] = new Lazy<SKShader?>(
                () => CreatePrebakedGrainShader(bucketScale),
                LazyThreadSafetyMode.ExecutionAndPublication);
        }

        return buckets;
    }

    private static SKImage? CreatePrebakedGrainTileImage()
    {
        var tileSpec = new SKPointI(TileSize, TileSize);
        using SKShader? procedural = SKShader.CreatePerlinNoiseFractalNoise(
            BaseFrequencyX,
            BaseFrequencyY,
            NumOctaves,
            Seed,
            tileSpec);

        if (procedural is null)
            return null;

        try
        {
            var info = new SKImageInfo(TileSize, TileSize, SKColorType.Bgra8888, SKAlphaType.Premul);
            using SKSurface? surface = SKSurface.Create(info);
            if (surface is not null)
            {
                surface.Canvas.Clear(SKColors.Transparent);
                using var paint = new SKPaint
                {
                    Shader = procedural,
                    IsAntialias = false
                };
                surface.Canvas.DrawRect(SKRect.Create(0f, 0f, TileSize, TileSize), paint);
                return surface.Snapshot();
            }
        }
        catch
        {
            // Fall through and let shader creation use procedural Perlin noise fallback.
        }

        return null;
    }

    private static SKShader? CreatePrebakedGrainShader(float bucketScale)
    {
        float safeScale = Math.Max(1f, bucketScale);
        SKImage? tileImage = SharedGrainTileImage.Value;
        if (tileImage is not null)
        {
            try
            {
                SKShader? tiledShader = safeScale > 1.001f
                    ? SKShader.CreateImage(
                        tileImage,
                        SKShaderTileMode.Repeat,
                        SKShaderTileMode.Repeat,
                        SKMatrix.CreateScale(1f / safeScale, 1f / safeScale))
                    : SKShader.CreateImage(
                        tileImage,
                        SKShaderTileMode.Repeat,
                        SKShaderTileMode.Repeat);
                if (tiledShader is not null)
                    return tiledShader;
            }
            catch
            {
                // Fall through to procedural Perlin noise shader if tiled shader creation fails.
            }
        }

        SKShader? fallback = SKShader.CreatePerlinNoiseFractalNoise(BaseFrequencyX, BaseFrequencyY, NumOctaves, Seed);
        if (fallback is null || safeScale <= 1.001f)
            return fallback;

        SKShader? scaledFallback = fallback.WithLocalMatrix(SKMatrix.CreateScale(1f / safeScale, 1f / safeScale));
        if (scaledFallback is not null)
        {
            fallback.Dispose();
            return scaledFallback;
        }

        return fallback;
    }

    internal static float QuantizeDpiScale(float dpiScale, out int scaleQuarter)
    {
        if (float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 1f)
        {
            scaleQuarter = MinScaleQuarter;
            return 1f;
        }

        float maxScale = MaxScaleQuarter * ScaleQuantizationStep;
        float clamped = MathHelper.Clamp(dpiScale, 1f, maxScale);
        scaleQuarter = MathHelper.Clamp(
            (int)Math.Round(clamped * 4.0, MidpointRounding.AwayFromZero),
            MinScaleQuarter,
            MaxScaleQuarter);
        return scaleQuarter * ScaleQuantizationStep;
    }

    /// <summary>
    /// Gets the cached 1.0x Perlin noise <see cref="SKShader"/> instance.
    /// Callers MUST NOT dispose the returned shader.
    /// </summary>
    public static SKShader? Shared => ScaleBucketShaders[0].Value;

    /// <summary>
    /// Lazily creates and returns the cached Perlin noise <see cref="SKShader"/> instance
    /// inversely scaled for <paramref name="dpiScale"/> (bucketed to 0.25x quarter-steps,
    /// minimum 1.0x). Callers MUST NOT dispose the returned shader.
    /// </summary>
    /// <param name="dpiScale">Target display DPI scale factor (clamped and quantized in 0.25x steps within <c>[1.0, 4.0]</c>; non-finite or values &lt;= <c>1.0</c> use <c>1.0</c>).</param>
    /// <returns>The cached micro-grain <see cref="SKShader"/>, or <see langword="null"/> if Skia shader creation fails.</returns>
    public static SKShader? GetOrCreate(float dpiScale = 1f)
    {
        QuantizeDpiScale(dpiScale, out int scaleQuarter);
        return ScaleBucketShaders[scaleQuarter - MinScaleQuarter].Value;
    }
}

/// <summary>
/// Thread-safe, bounded LRU cache of origin-normalized Apple continuous-curvature (Squircle)
/// <see cref="SKPath"/> instances keyed by quantized geometry buckets (0.25 DIP for dimensions
/// and corner radii, 0.01 for smoothing).
/// </summary>
public sealed class SquirclePathCache : IDisposable
{
    /// <summary>
    /// Default maximum number of cached squircle geometries retained before LRU eviction occurs.
    /// </summary>
    public const int DefaultMaxEntries = 256;

    /// <summary>
    /// Quantization bucket size in DIPs for width, height, and corner radii.
    /// </summary>
    public const float DipQuantizationStep = 0.25f;

    private const float DipQuantizationScale = 4f;
    private const float SmoothingQuantizationScale = 100f;
    private const float SmoothingQuantizationStep = 0.01f;
    private const float GeometryEpsilon = 0.0005f;
    private const float MaxCacheableDip = 16384f;

    private readonly object _sync = new();
    private readonly Dictionary<SquircleCacheKey, LinkedListNode<CacheEntry>> _entries = new();
    private readonly LinkedList<CacheEntry> _lruList = new();
    private readonly int _maxEntries;
    private readonly bool _isSharedInstance;
    private long _cacheHits;
    private long _cacheMisses;
    private bool _disposed;

    /// <summary>
    /// Gets the process-wide shared <see cref="SquirclePathCache"/> instance.
    /// </summary>
    public static SquirclePathCache Shared { get; } = new(DefaultMaxEntries, isSharedInstance: true);

    /// <summary>
    /// Initializes a new isolated <see cref="SquirclePathCache"/> with the specified capacity bound.
    /// </summary>
    /// <param name="maxEntries">Maximum number of squircle geometries retained before LRU eviction occurs (must be at least 1).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxEntries"/> is less than 1.</exception>
    public SquirclePathCache(int maxEntries = DefaultMaxEntries)
        : this(maxEntries, isSharedInstance: false)
    {
    }

    private SquirclePathCache(int maxEntries, bool isSharedInstance)
    {
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), "Maximum cache entries must be at least 1.");
        }

        _maxEntries = maxEntries;
        _isSharedInstance = isSharedInstance;
    }

    /// <summary>
    /// Gets the maximum number of squircle entries retained before LRU eviction occurs.
    /// </summary>
    public int MaxEntries => _maxEntries;

    /// <summary>
    /// Gets the number of squircle geometries currently stored in the cache.
    /// </summary>
    public int EntryCount
    {
        get
        {
            lock (_sync)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the cumulative number of cache hits since creation or the last statistics reset.
    /// </summary>
    public long CacheHits => Interlocked.Read(ref _cacheHits);

    /// <summary>
    /// Gets the cumulative number of cache misses since creation or the last statistics reset.
    /// </summary>
    public long CacheMisses => Interlocked.Read(ref _cacheMisses);

    /// <summary>
    /// Executes <paramref name="action"/> with a borrowed, read-only origin-normalized
    /// (<c>0, 0, rect.Width, rect.Height</c>) squircle <see cref="SKPath"/>.
    /// Callers MUST NOT mutate or dispose the supplied path.
    /// </summary>
    /// <param name="rect">Target rectangle whose width and height define the squircle geometry.</param>
    /// <param name="radius">Per-corner radii in DIPs.</param>
    /// <param name="action">Callback invoked with the read-only origin-normalized <see cref="SKPath"/>.</param>
    /// <param name="smoothing">Apple continuous corner smoothing factor in <c>[0, 1]</c>; defaults to <see cref="SquirclePathBuilder.DefaultSmoothing"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="action"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public void WithOriginPath(
        SKRect rect,
        MacCornerRadius radius,
        Action<SKPath> action,
        float smoothing = SquirclePathBuilder.DefaultSmoothing)
    {
        WithOriginPath(rect.Width, rect.Height, radius, smoothing, action);
    }

    /// <summary>
    /// Executes <paramref name="action"/> with a borrowed, read-only origin-normalized
    /// (<c>0, 0, width, height</c>) squircle <see cref="SKPath"/>.
    /// Callers MUST NOT mutate or dispose the supplied path.
    /// </summary>
    /// <param name="width">Target width in DIPs.</param>
    /// <param name="height">Target height in DIPs.</param>
    /// <param name="radius">Per-corner radii in DIPs.</param>
    /// <param name="smoothing">Apple continuous corner smoothing factor in <c>[0, 1]</c> (<see cref="float.NaN"/> falls back to <see cref="SquirclePathBuilder.DefaultSmoothing"/>).</param>
    /// <param name="action">Callback invoked with the read-only origin-normalized <see cref="SKPath"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="action"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public void WithOriginPath(
        float width,
        float height,
        MacCornerRadius radius,
        float smoothing,
        Action<SKPath> action)
    {
        if (action is null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        if (!IsValidDimensions(width, height))
        {
            using var empty = new SKPath();
            action(empty);
            return;
        }

        if (width > MaxCacheableDip || height > MaxCacheableDip)
        {
            Interlocked.Increment(ref _cacheMisses);
            using SKPath uncached = SquirclePathBuilder.CreateSquircle(SKRect.Create(0f, 0f, width, height), radius, smoothing);
            action(uncached);
            return;
        }

        QuantizeKey(width, height, radius, smoothing, out SquircleCacheKey key, out QuantizedGeometry geom);

        // Clone the cached path under _sync (O(1) copy-on-write SkPathRef share in Skia) and invoke
        // the caller delegate outside _sync so callbacks can never deadlock the cache lock or race
        // on Skia's internal per-SKPath lazy state.
        SKPath? snapshot = null;
        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_entries.TryGetValue(key, out LinkedListNode<CacheEntry>? existingNode))
            {
                PromoteToMostRecentLocked(existingNode);
                Interlocked.Increment(ref _cacheHits);
                snapshot = new SKPath(existingNode.Value.Path);
            }
        }

        if (snapshot is null)
        {
            CacheEntry entry = BuildAndInsertEntry(key, geom, acquireLease: true);
            try
            {
                lock (_sync)
                {
                    snapshot = new SKPath(entry.Path);
                }
            }
            finally
            {
                ReleaseLease(entry);
            }
        }

        using (snapshot)
        {
            action(snapshot);
        }
    }

    /// <summary>
    /// Copies the cached origin-normalized squircle path into <paramref name="destination"/>,
    /// translated to (<c>rect.Left</c>, <c>rect.Top</c>), replacing any prior contents of
    /// <paramref name="destination"/> without allocating a new native <see cref="SKPath"/>.
    /// </summary>
    /// <param name="rect">Target bounding rectangle in canvas coordinates.</param>
    /// <param name="radius">Per-corner radii in DIPs.</param>
    /// <param name="destination">Existing <see cref="SKPath"/> that is rewound and populated with the translated squircle.</param>
    /// <param name="smoothing">Apple continuous corner smoothing factor in <c>[0, 1]</c>; defaults to <see cref="SquirclePathBuilder.DefaultSmoothing"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public void CopyTranslatedTo(
        SKRect rect,
        MacCornerRadius radius,
        SKPath destination,
        float smoothing = SquirclePathBuilder.DefaultSmoothing)
    {
        if (destination is null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        destination.Rewind();

        float width = rect.Width;
        float height = rect.Height;
        if (!IsValidDimensions(width, height))
        {
            return;
        }

        if (width > MaxCacheableDip || height > MaxCacheableDip)
        {
            Interlocked.Increment(ref _cacheMisses);
            using SKPath uncached = SquirclePathBuilder.CreateSquircle(rect, radius, smoothing);
            if (!uncached.IsEmpty)
            {
                destination.AddPath(uncached);
            }

            return;
        }

        QuantizeKey(width, height, radius, smoothing, out SquircleCacheKey key, out QuantizedGeometry geom);

        // Fast hot path: single uncontended lock lookup + transform with zero native allocations.
        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_entries.TryGetValue(key, out LinkedListNode<CacheEntry>? existingNode))
            {
                PromoteToMostRecentLocked(existingNode);
                Interlocked.Increment(ref _cacheHits);
                TransformPathToDestination(existingNode.Value.Path, rect.Left, rect.Top, destination);
                return;
            }
        }

        // Slow path: cache miss — build origin path outside lock, then insert & transform.
        CacheEntry entry = BuildAndInsertEntry(key, geom, acquireLease: true);
        try
        {
            lock (_sync)
            {
                TransformPathToDestination(entry.Path, rect.Left, rect.Top, destination);
            }
        }
        finally
        {
            ReleaseLease(entry);
        }
    }

    /// <summary>
    /// Appends the cached origin-normalized squircle path translated to
    /// (<c>rect.Left</c>, <c>rect.Top</c>) onto <paramref name="destination"/> without
    /// allocating an intermediate <see cref="SKPath"/>.
    /// </summary>
    /// <param name="rect">Target bounding rectangle in canvas coordinates.</param>
    /// <param name="radius">Per-corner radii in DIPs.</param>
    /// <param name="destination">Existing <see cref="SKPath"/> onto which the translated squircle contour is appended.</param>
    /// <param name="smoothing">Apple continuous corner smoothing factor in <c>[0, 1]</c>; defaults to <see cref="SquirclePathBuilder.DefaultSmoothing"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public void AddTranslatedTo(
        SKRect rect,
        MacCornerRadius radius,
        SKPath destination,
        float smoothing = SquirclePathBuilder.DefaultSmoothing)
    {
        if (destination is null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        float width = rect.Width;
        float height = rect.Height;
        if (!IsValidDimensions(width, height))
        {
            return;
        }

        if (width > MaxCacheableDip || height > MaxCacheableDip)
        {
            Interlocked.Increment(ref _cacheMisses);
            using SKPath uncached = SquirclePathBuilder.CreateSquircle(rect, radius, smoothing);
            if (!uncached.IsEmpty)
            {
                destination.AddPath(uncached);
            }

            return;
        }

        QuantizeKey(width, height, radius, smoothing, out SquircleCacheKey key, out QuantizedGeometry geom);

        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_entries.TryGetValue(key, out LinkedListNode<CacheEntry>? existingNode))
            {
                PromoteToMostRecentLocked(existingNode);
                Interlocked.Increment(ref _cacheHits);
                if (!existingNode.Value.Path.IsEmpty)
                {
                    destination.AddPath(existingNode.Value.Path, rect.Left, rect.Top);
                }

                return;
            }
        }

        CacheEntry entry = BuildAndInsertEntry(key, geom, acquireLease: true);
        try
        {
            lock (_sync)
            {
                if (!entry.Path.IsEmpty)
                {
                    destination.AddPath(entry.Path, rect.Left, rect.Top);
                }
            }
        }
        finally
        {
            ReleaseLease(entry);
        }
    }

    /// <summary>
    /// Creates an owned <see cref="SKPath"/> copy of the cached squircle translated to <paramref name="rect"/>.
    /// The caller is responsible for disposing the returned <see cref="SKPath"/>.
    /// </summary>
    /// <param name="rect">Target bounding rectangle in canvas coordinates.</param>
    /// <param name="radius">Per-corner radii in DIPs.</param>
    /// <param name="smoothing">Apple continuous corner smoothing factor in <c>[0, 1]</c>; defaults to <see cref="SquirclePathBuilder.DefaultSmoothing"/>.</param>
    /// <returns>A newly allocated caller-owned <see cref="SKPath"/> containing the translated squircle geometry.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public SKPath CreateTranslatedCopy(
        SKRect rect,
        MacCornerRadius radius,
        float smoothing = SquirclePathBuilder.DefaultSmoothing)
    {
        var copy = new SKPath();
        try
        {
            CopyTranslatedTo(rect, radius, copy, smoothing);
            return copy;
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Evicts and releases all cached squircle paths currently stored in the cache.
    /// </summary>
    public void Clear()
    {
        List<SKPath>? toDispose = null;

        lock (_sync)
        {
            if (_disposed || _entries.Count == 0)
            {
                return;
            }

            toDispose = new List<SKPath>(_entries.Count);
            foreach (CacheEntry entry in _lruList)
            {
                SKPath? path = MarkEntryEvictedLocked(entry);
                if (path is not null)
                {
                    toDispose.Add(path);
                }
            }

            _entries.Clear();
            _lruList.Clear();
        }

        DisposePaths(toDispose);
    }

    /// <summary>
    /// Resets <see cref="CacheHits"/> and <see cref="CacheMisses"/> counters to zero.
    /// </summary>
    public void ResetStatistics()
    {
        Interlocked.Exchange(ref _cacheHits, 0);
        Interlocked.Exchange(ref _cacheMisses, 0);
    }

    /// <summary>
    /// Releases all cached <see cref="SKPath"/> instances owned by this cache.
    /// Calling <see cref="Dispose"/> on <see cref="Shared"/> is a safe no-op.
    /// </summary>
    public void Dispose()
    {
        if (_isSharedInstance)
        {
            return;
        }

        List<SKPath>? toDispose = null;

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_lruList.Count > 0)
            {
                toDispose = new List<SKPath>(_lruList.Count);
                foreach (CacheEntry entry in _lruList)
                {
                    SKPath? path = MarkEntryEvictedLocked(entry);
                    if (path is not null)
                    {
                        toDispose.Add(path);
                    }
                }
            }

            _entries.Clear();
            _lruList.Clear();
        }

        DisposePaths(toDispose);
    }

    private CacheEntry BuildAndInsertEntry(SquircleCacheKey key, QuantizedGeometry geom, bool acquireLease)
    {
        Interlocked.Increment(ref _cacheMisses);

        // Build origin-normalized path outside the lock so CPU path generation never blocks concurrent readers.
        SKPath builtPath = SquirclePathBuilder.CreateSquircle(
            SKRect.Create(0f, 0f, geom.Width, geom.Height),
            new MacCornerRadius(geom.TopLeft, geom.TopRight, geom.BottomRight, geom.BottomLeft),
            geom.Smoothing);
        _ = builtPath.Bounds;

        List<SKPath>? evictedPaths = null;
        SKPath? duplicateToDispose = null;
        CacheEntry? resultEntry = null;

        lock (_sync)
        {
            if (_disposed)
            {
                duplicateToDispose = builtPath;
            }
            else if (_entries.TryGetValue(key, out LinkedListNode<CacheEntry>? racedNode))
            {
                // Another thread built and inserted this exact key first.
                duplicateToDispose = builtPath;
                PromoteToMostRecentLocked(racedNode);
                if (acquireLease)
                {
                    racedNode.Value.ActiveLeases++;
                }

                resultEntry = racedNode.Value;
            }
            else
            {
                var entry = new CacheEntry(key, builtPath)
                {
                    ActiveLeases = acquireLease ? 1 : 0
                };
                var node = new LinkedListNode<CacheEntry>(entry);
                _lruList.AddFirst(node);
                _entries[key] = node;
                resultEntry = entry;

                while (_entries.Count > _maxEntries && _lruList.Last is not null)
                {
                    LinkedListNode<CacheEntry> oldest = _lruList.Last;
                    _lruList.RemoveLast();
                    _entries.Remove(oldest.Value.Key);

                    SKPath? toDispose = MarkEntryEvictedLocked(oldest.Value);
                    if (toDispose is not null)
                    {
                        evictedPaths ??= new List<SKPath>();
                        evictedPaths.Add(toDispose);
                    }
                }
            }
        }

        duplicateToDispose?.Dispose();
        DisposePaths(evictedPaths);

        if (resultEntry is null)
        {
            throw new ObjectDisposedException(nameof(SquirclePathCache));
        }

        return resultEntry;
    }

    private void ReleaseLease(CacheEntry entry)
    {
        SKPath? toDispose = null;

        lock (_sync)
        {
            if (entry.ActiveLeases > 0)
            {
                entry.ActiveLeases--;
            }

            if (entry.Evicted && entry.ActiveLeases == 0 && !entry.Disposed)
            {
                entry.Disposed = true;
                toDispose = entry.Path;
            }
        }

        toDispose?.Dispose();
    }

    private void PromoteToMostRecentLocked(LinkedListNode<CacheEntry> node)
    {
        if (!ReferenceEquals(_lruList.First, node))
        {
            _lruList.Remove(node);
            _lruList.AddFirst(node);
        }
    }

    private static SKPath? MarkEntryEvictedLocked(CacheEntry entry)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            return entry.Path;
        }

        return null;
    }

    private static void DisposePaths(List<SKPath>? paths)
    {
        if (paths is null)
        {
            return;
        }

        for (int i = 0; i < paths.Count; i++)
        {
            paths[i].Dispose();
        }
    }

    private static void TransformPathToDestination(SKPath originPath, float dx, float dy, SKPath destination)
    {
        destination.Rewind();
        if (originPath.IsEmpty)
        {
            return;
        }

        SKMatrix translation = SKMatrix.CreateTranslation(dx, dy);
        originPath.Transform(in translation, destination);
    }

    private static bool IsValidDimensions(float width, float height) =>
        width > GeometryEpsilon &&
        height > GeometryEpsilon &&
        !float.IsNaN(width) &&
        !float.IsNaN(height) &&
        !float.IsInfinity(width) &&
        !float.IsInfinity(height);

    private static void QuantizeKey(
        float width,
        float height,
        MacCornerRadius radius,
        float smoothing,
        out SquircleCacheKey key,
        out QuantizedGeometry geom)
    {
        int widthQ = Math.Max(1, (int)Math.Round(width * DipQuantizationScale, MidpointRounding.AwayFromZero));
        int heightQ = Math.Max(1, (int)Math.Round(height * DipQuantizationScale, MidpointRounding.AwayFromZero));
        float qWidth = widthQ * DipQuantizationStep;
        float qHeight = heightQ * DipQuantizationStep;

        SquirclePathBuilder.NormalizeRadii(qWidth, qHeight, radius, out float tl, out float tr, out float br, out float bl);

        int tlQ = QuantizeRadius(tl);
        int trQ = QuantizeRadius(tr);
        int brQ = QuantizeRadius(br);
        int blQ = QuantizeRadius(bl);

        float clampedSmoothing = float.IsNaN(smoothing)
            ? SquirclePathBuilder.DefaultSmoothing
            : MathHelper.Clamp(smoothing, 0f, 1f);
        int smoothingQ = (int)Math.Round(clampedSmoothing * SmoothingQuantizationScale, MidpointRounding.AwayFromZero);

        key = new SquircleCacheKey(widthQ, heightQ, tlQ, trQ, brQ, blQ, smoothingQ);
        geom = new QuantizedGeometry(
            qWidth,
            qHeight,
            tlQ * DipQuantizationStep,
            trQ * DipQuantizationStep,
            brQ * DipQuantizationStep,
            blQ * DipQuantizationStep,
            smoothingQ * SmoothingQuantizationStep);
    }

    private static int QuantizeRadius(float radius) =>
        radius <= GeometryEpsilon
            ? 0
            : Math.Max(0, (int)Math.Round(radius * DipQuantizationScale, MidpointRounding.AwayFromZero));

    private void ThrowIfDisposedLocked()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(SquirclePathCache));
        }
    }

    private readonly struct QuantizedGeometry
    {
        public QuantizedGeometry(
            float width,
            float height,
            float topLeft,
            float topRight,
            float bottomRight,
            float bottomLeft,
            float smoothing)
        {
            Width = width;
            Height = height;
            TopLeft = topLeft;
            TopRight = topRight;
            BottomRight = bottomRight;
            BottomLeft = bottomLeft;
            Smoothing = smoothing;
        }

        public float Width { get; }
        public float Height { get; }
        public float TopLeft { get; }
        public float TopRight { get; }
        public float BottomRight { get; }
        public float BottomLeft { get; }
        public float Smoothing { get; }
    }

    private readonly struct SquircleCacheKey : IEquatable<SquircleCacheKey>
    {
        public SquircleCacheKey(int widthQ, int heightQ, int tlQ, int trQ, int brQ, int blQ, int smoothingQ)
        {
            WidthQ = widthQ;
            HeightQ = heightQ;
            TlQ = tlQ;
            TrQ = trQ;
            BrQ = brQ;
            BlQ = blQ;
            SmoothingQ = smoothingQ;
        }

        public int WidthQ { get; }
        public int HeightQ { get; }
        public int TlQ { get; }
        public int TrQ { get; }
        public int BrQ { get; }
        public int BlQ { get; }
        public int SmoothingQ { get; }

        public bool Equals(SquircleCacheKey other) =>
            WidthQ == other.WidthQ &&
            HeightQ == other.HeightQ &&
            TlQ == other.TlQ &&
            TrQ == other.TrQ &&
            BrQ == other.BrQ &&
            BlQ == other.BlQ &&
            SmoothingQ == other.SmoothingQ;

        public override bool Equals(object? obj) => obj is SquircleCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + WidthQ;
                hash = (hash * 31) + HeightQ;
                hash = (hash * 31) + TlQ;
                hash = (hash * 31) + TrQ;
                hash = (hash * 31) + BrQ;
                hash = (hash * 31) + BlQ;
                hash = (hash * 31) + SmoothingQ;
                return hash;
            }
        }
    }

    private sealed class CacheEntry
    {
        public CacheEntry(SquircleCacheKey key, SKPath path)
        {
            Key = key;
            Path = path;
        }

        public SquircleCacheKey Key { get; }
        public SKPath Path { get; }
        public int ActiveLeases { get; set; }
        public bool Evicted { get; set; }
        public bool Disposed { get; set; }
    }
}

/// <summary>
/// Thread-safe, bounded LRU cache of quantized Gaussian blur <see cref="SKImageFilter"/> instances
/// (supporting both full-resolution and half-resolution downsampled Liquid Glass backdrop blur)
/// and Gaussian <see cref="SKMaskFilter"/> instances for drop/inset shadows.
/// </summary>
public sealed class SkiaBlurFilterCache : IDisposable
{
    /// <summary>
    /// Default maximum number of cached filter entries per filter kind before LRU eviction occurs.
    /// </summary>
    public const int DefaultMaxEntries = 64;

    /// <summary>
    /// Soft target count of evicted unleased filters retained per filter category in the
    /// deferred-retirement grace queue. Unexpired filters are never prematurely disposed during
    /// short eviction bursts; expired entries beyond the grace period are reclaimed deterministically
    /// on cache activity and via <see cref="TrimExpired"/> / <see cref="TrimExpiredRetirements"/>.
    /// </summary>
    public const int DefaultMaxDeferredRetirements = 64;

    private const long DeferredRetirementGraceMs = 2000;
    private const int HitDrainCheckInterval = 64;
    private static readonly long DeferredRetirementGraceTicks =
        Math.Max(1L, (Stopwatch.Frequency * DeferredRetirementGraceMs) / 1000L);

    private const float MinBlurImageSigma = 0.5f;
    private const float MaxBlurImageSigma = 80f;
    private const float BlurImageQuantizationScale = 2f;
    private const float BlurImageQuantizationStep = 0.5f;

    private const float MinMaskBlurSigma = 0.25f;
    private const float MaxMaskBlurSigma = 80f;
    private const float MaskBlurQuantizationScale = 4f;
    private const float MaskBlurQuantizationStep = 0.25f;

    private const float SigmaEpsilon = 0.01f;

    private static readonly SKSamplingOptions DownsampleLinearSampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    private readonly object _sync = new();
    private readonly Dictionary<BlurImageFilterKey, LinkedListNode<ImageFilterEntry>> _imageFilterEntries = new();
    private readonly LinkedList<ImageFilterEntry> _imageFilterLru = new();
    private readonly Queue<RetiredImageFilter> _retiredImageFilters = new();
    private readonly Dictionary<int, LinkedListNode<MaskFilterEntry>> _maskFilterEntries = new();
    private readonly LinkedList<MaskFilterEntry> _maskFilterLru = new();
    private readonly Queue<RetiredMaskFilter> _retiredMaskFilters = new();
    private readonly int _maxEntries;
    private readonly bool _isSharedInstance;
    private int _retiredCount;
    private int _imageHitsSinceLastDrain;
    private int _maskHitsSinceLastDrain;
    private long _cacheHits;
    private long _cacheMisses;
    private bool _disposed;

    /// <summary>
    /// Gets the process-wide shared <see cref="SkiaBlurFilterCache"/> instance.
    /// </summary>
    public static SkiaBlurFilterCache Shared { get; } = new(DefaultMaxEntries, isSharedInstance: true);

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaBlurFilterCache"/> with the specified per-table capacity bound.
    /// </summary>
    /// <param name="maxEntries">Maximum number of cached entries retained per filter category before LRU eviction occurs (must be at least 1).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxEntries"/> is less than 1.</exception>
    public SkiaBlurFilterCache(int maxEntries = DefaultMaxEntries)
        : this(maxEntries, isSharedInstance: false)
    {
    }

    private SkiaBlurFilterCache(int maxEntries, bool isSharedInstance)
    {
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), "Maximum cache entries must be at least 1.");
        }

        _maxEntries = maxEntries;
        _isSharedInstance = isSharedInstance;
    }

    /// <summary>
    /// Gets the maximum number of entries retained per filter category before LRU eviction occurs.
    /// </summary>
    public int MaxEntries => _maxEntries;

    /// <summary>
    /// Gets the number of cached <see cref="SKImageFilter"/> entries currently stored.
    /// </summary>
    public int BlurFilterCount
    {
        get
        {
            lock (_sync)
            {
                return _imageFilterEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the number of cached <see cref="SKMaskFilter"/> entries currently stored.
    /// </summary>
    public int MaskFilterCount
    {
        get
        {
            lock (_sync)
            {
                return _maskFilterEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the cumulative number of cache hits across image and mask blur filters.
    /// </summary>
    public long CacheHits => Interlocked.Read(ref _cacheHits);

    /// <summary>
    /// Gets the cumulative number of cache misses across image and mask blur filters.
    /// </summary>
    public long CacheMisses => Interlocked.Read(ref _cacheMisses);

    /// <summary>
    /// Gets the total number of evicted unleased filters currently awaiting deferred disposal.
    /// </summary>
    public int DeferredRetirementCount
    {
        get
        {
            lock (_sync)
            {
                return _retiredImageFilters.Count + _retiredMaskFilters.Count;
            }
        }
    }

    /// <summary>
    /// Retrieves or builds a cached Gaussian blur <see cref="SKImageFilter"/> quantized to 0.5px sigma steps
    /// (clamped to <c>0.5..80</c>). When <paramref name="downsampled"/> is <see langword="true"/>, builds a
    /// half-resolution downsampled blur chain (<c>Scale(0.5) -&gt; Blur(sigma * 0.5) -&gt; Scale(2.0)</c>)
    /// for ~4x fewer fragment samples with translation-invariant backdrop alignment.
    /// Prefer <see cref="WithBlurImageFilter"/> to hold a deterministic cache lease across concurrent LRU
    /// evictions; filters returned here are safeguarded by a bounded deferred-retirement grace queue to avoid
    /// immediate use-after-dispose during active draws.
    /// Callers MUST NOT dispose the returned filter.
    /// </summary>
    /// <param name="sigma">Gaussian blur standard deviation in pixels; non-finite values or values &lt;= <c>0.01</c> return <see langword="null"/>.</param>
    /// <param name="downsampled"><see langword="true"/> to build a half-resolution downsampled backdrop blur chain; <see langword="false"/> for full resolution.</param>
    /// <returns>The cached <see cref="SKImageFilter"/>, or <see langword="null"/> if <paramref name="sigma"/> is invalid or filter creation fails.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public SKImageFilter? GetOrCreateBlurImageFilter(float sigma, bool downsampled)
    {
        if (!TryQuantizeBlurImageSigma(sigma, out int sigmaHalfPx, out float qSigma))
        {
            return null;
        }

        ImageFilterEntry? entry = AcquireOrCreateImageFilterEntry(
            new BlurImageFilterKey(sigmaHalfPx, downsampled),
            qSigma,
            downsampled,
            acquireLease: false);
        return entry?.Filter;
    }

    /// <summary>
    /// Executes <paramref name="action"/> with a lease-protected cached Gaussian blur <see cref="SKImageFilter"/>
    /// so concurrent LRU evictions never dispose the filter while it is actively bound to a canvas layer.
    /// Callers MUST NOT dispose the supplied filter.
    /// </summary>
    /// <param name="sigma">Gaussian blur standard deviation in pixels; non-finite values or values &lt;= <c>0.01</c> supply <see langword="null"/> to <paramref name="action"/>.</param>
    /// <param name="downsampled"><see langword="true"/> to acquire a half-resolution downsampled backdrop blur chain; <see langword="false"/> for full resolution.</param>
    /// <param name="action">Callback invoked with the lease-protected <see cref="SKImageFilter"/> (or <see langword="null"/>).</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="action"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public void WithBlurImageFilter(float sigma, bool downsampled, Action<SKImageFilter?> action)
    {
        if (action is null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        using ImageFilterLease lease = AcquireBlurImageFilter(sigma, downsampled);
        action(lease.Filter);
    }

    /// <summary>
    /// Retrieves or builds a cached Gaussian <see cref="SKMaskFilter"/> quantized to 0.25px sigma steps
    /// (clamped to <c>0.25..80</c>).
    /// Prefer <see cref="WithMaskBlurFilter"/> to hold a deterministic cache lease across concurrent LRU
    /// evictions; filters returned here are safeguarded by a bounded deferred-retirement grace queue to avoid
    /// immediate use-after-dispose during active draws.
    /// Callers MUST NOT dispose the returned filter.
    /// </summary>
    /// <param name="sigma">Gaussian mask blur standard deviation in pixels; non-finite values or values &lt;= <c>0.01</c> return <see langword="null"/>.</param>
    /// <returns>The cached <see cref="SKMaskFilter"/>, or <see langword="null"/> if <paramref name="sigma"/> is invalid or filter creation fails.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public SKMaskFilter? GetOrCreateMaskBlurFilter(float sigma)
    {
        if (!TryQuantizeMaskBlurSigma(sigma, out int sigmaQuarterPx, out float qSigma))
        {
            return null;
        }

        MaskFilterEntry? entry = AcquireOrCreateMaskFilterEntry(
            sigmaQuarterPx,
            qSigma,
            acquireLease: false);
        return entry?.Filter;
    }

    /// <summary>
    /// Drains and disposes expired deferred-retirement blur filters from <see cref="Shared"/>.
    /// Safe to invoke periodically at frame boundaries (for example from <see cref="SkiaSurfaceHost.Flush"/>);
    /// filters still within their unleased grace period or actively leased remain protected.
    /// </summary>
    public static void TrimExpiredRetirements()
    {
        Shared.TrimExpired();
    }

    /// <summary>
    /// Disposes all evicted unleased blur filters in the deferred-retirement grace queues whose
    /// grace period has elapsed, without disturbing unexpired burst-evicted filters or active leases.
    /// Uses a lock-free fast path when no retired filters are queued.
    /// </summary>
    /// <returns>The total number of expired image and mask blur filters disposed.</returns>
    public int TrimExpired()
    {
        if (Volatile.Read(ref _retiredCount) == 0)
        {
            return 0;
        }

        List<SKImageFilter>? imageFiltersToDispose = null;
        List<SKMaskFilter>? maskFiltersToDispose = null;

        lock (_sync)
        {
            if (_disposed || (_retiredImageFilters.Count == 0 && _retiredMaskFilters.Count == 0))
            {
                return 0;
            }

            long nowTicks = Stopwatch.GetTimestamp();
            _imageHitsSinceLastDrain = 0;
            _maskHitsSinceLastDrain = 0;
            DrainExpiredImageFiltersLocked(nowTicks, ref imageFiltersToDispose);
            DrainExpiredMaskFiltersLocked(nowTicks, ref maskFiltersToDispose);
        }

        DisposeImageFilters(imageFiltersToDispose);
        DisposeMaskFilters(maskFiltersToDispose);
        return (imageFiltersToDispose?.Count ?? 0) + (maskFiltersToDispose?.Count ?? 0);
    }

    /// <summary>
    /// Disposes all evicted unleased blur filters currently held in the deferred-retirement grace queues.
    /// Safe to invoke when idle between frames to promptly reclaim native handles without disturbing active leases.
    /// </summary>
    /// <returns>The total number of retired image and mask blur filters disposed.</returns>
    public int TrimRetired()
    {
        if (Volatile.Read(ref _retiredCount) == 0)
        {
            return 0;
        }

        List<SKImageFilter>? imageFiltersToDispose = null;
        List<SKMaskFilter>? maskFiltersToDispose = null;

        lock (_sync)
        {
            if (_disposed || (_retiredImageFilters.Count == 0 && _retiredMaskFilters.Count == 0))
            {
                return 0;
            }

            DrainAllRetiredLocked(ref imageFiltersToDispose, ref maskFiltersToDispose);
        }

        DisposeImageFilters(imageFiltersToDispose);
        DisposeMaskFilters(maskFiltersToDispose);
        return (imageFiltersToDispose?.Count ?? 0) + (maskFiltersToDispose?.Count ?? 0);
    }

    /// <summary>
    /// Executes <paramref name="action"/> with a lease-protected cached Gaussian <see cref="SKMaskFilter"/>
    /// so concurrent LRU evictions never dispose the filter while it is actively bound to a paint.
    /// Callers MUST NOT dispose the supplied filter.
    /// </summary>
    /// <param name="sigma">Gaussian mask blur standard deviation in pixels; non-finite values or values &lt;= <c>0.01</c> supply <see langword="null"/> to <paramref name="action"/>.</param>
    /// <param name="action">Callback invoked with the lease-protected <see cref="SKMaskFilter"/> (or <see langword="null"/>).</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="action"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public void WithMaskBlurFilter(float sigma, Action<SKMaskFilter?> action)
    {
        if (action is null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        using MaskFilterLease lease = AcquireMaskBlurFilter(sigma);
        action(lease.Filter);
    }

    internal ImageFilterLease AcquireBlurImageFilter(float sigma, bool downsampled)
    {
        if (!TryQuantizeBlurImageSigma(sigma, out int sigmaHalfPx, out float qSigma))
        {
            return default;
        }

        ImageFilterEntry? entry = AcquireOrCreateImageFilterEntry(
            new BlurImageFilterKey(sigmaHalfPx, downsampled),
            qSigma,
            downsampled,
            acquireLease: true);
        return entry is not null ? new ImageFilterLease(this, entry) : default;
    }

    internal MaskFilterLease AcquireMaskBlurFilter(float sigma)
    {
        if (!TryQuantizeMaskBlurSigma(sigma, out int sigmaQuarterPx, out float qSigma))
        {
            return default;
        }

        MaskFilterEntry? entry = AcquireOrCreateMaskFilterEntry(
            sigmaQuarterPx,
            qSigma,
            acquireLease: true);
        return entry is not null ? new MaskFilterLease(this, entry) : default;
    }

    /// <summary>
    /// Evicts and releases all cached blur image filters and mask filters.
    /// </summary>
    public void Clear()
    {
        List<SKImageFilter>? imageFiltersToDispose = null;
        List<SKMaskFilter>? maskFiltersToDispose = null;

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            CollectAllForDisposalLocked(ref imageFiltersToDispose, ref maskFiltersToDispose);
        }

        DisposeImageFilters(imageFiltersToDispose);
        DisposeMaskFilters(maskFiltersToDispose);
    }

    /// <summary>
    /// Resets <see cref="CacheHits"/> and <see cref="CacheMisses"/> counters to zero.
    /// </summary>
    public void ResetStatistics()
    {
        Interlocked.Exchange(ref _cacheHits, 0);
        Interlocked.Exchange(ref _cacheMisses, 0);
    }

    /// <summary>
    /// Releases all cached filters owned by this cache.
    /// Calling <see cref="Dispose"/> on <see cref="Shared"/> is a safe no-op.
    /// </summary>
    public void Dispose()
    {
        if (_isSharedInstance)
        {
            return;
        }

        List<SKImageFilter>? imageFiltersToDispose = null;
        List<SKMaskFilter>? maskFiltersToDispose = null;

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CollectAllForDisposalLocked(ref imageFiltersToDispose, ref maskFiltersToDispose);
        }

        DisposeImageFilters(imageFiltersToDispose);
        DisposeMaskFilters(maskFiltersToDispose);
    }

    private ImageFilterEntry? AcquireOrCreateImageFilterEntry(
        BlurImageFilterKey key,
        float qSigma,
        bool downsampled,
        bool acquireLease)
    {
        List<SKImageFilter>? expiredOnHit = null;
        ImageFilterEntry? hitEntry = null;

        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_imageFilterEntries.TryGetValue(key, out LinkedListNode<ImageFilterEntry>? existingNode))
            {
                PromoteToMostRecentLocked(_imageFilterLru, existingNode);
                if (acquireLease)
                {
                    existingNode.Value.ActiveLeases++;
                }
                else
                {
                    existingNode.Value.AccessedWithoutLease = true;
                }

                if (_retiredImageFilters.Count > 0 && ++_imageHitsSinceLastDrain >= HitDrainCheckInterval)
                {
                    _imageHitsSinceLastDrain = 0;
                    DrainExpiredImageFiltersLocked(Stopwatch.GetTimestamp(), ref expiredOnHit);
                }

                Interlocked.Increment(ref _cacheHits);
                hitEntry = existingNode.Value;
            }
        }

        if (hitEntry is not null)
        {
            DisposeImageFilters(expiredOnHit);
            return hitEntry;
        }

        Interlocked.Increment(ref _cacheMisses);
        SKImageFilter? built = CreateBlurImageFilter(qSigma, downsampled);
        if (built is null)
        {
            return null;
        }

        List<SKImageFilter>? evicted = null;
        SKImageFilter? duplicateToDispose = null;
        ImageFilterEntry? resultEntry = null;

        lock (_sync)
        {
            if (_disposed)
            {
                duplicateToDispose = built;
            }
            else if (_imageFilterEntries.TryGetValue(key, out LinkedListNode<ImageFilterEntry>? racedNode))
            {
                duplicateToDispose = built;
                PromoteToMostRecentLocked(_imageFilterLru, racedNode);
                if (acquireLease)
                {
                    racedNode.Value.ActiveLeases++;
                }
                else
                {
                    racedNode.Value.AccessedWithoutLease = true;
                }

                resultEntry = racedNode.Value;
            }
            else
            {
                var entry = new ImageFilterEntry(key, built)
                {
                    ActiveLeases = acquireLease ? 1 : 0,
                    AccessedWithoutLease = !acquireLease
                };
                var node = new LinkedListNode<ImageFilterEntry>(entry);
                _imageFilterLru.AddFirst(node);
                _imageFilterEntries[key] = node;
                resultEntry = entry;

                long nowTicks = Stopwatch.GetTimestamp();
                while (_imageFilterEntries.Count > _maxEntries && _imageFilterLru.Last is not null)
                {
                    LinkedListNode<ImageFilterEntry> victim = SelectImageEvictionVictimLocked(node);
                    _imageFilterLru.Remove(victim);
                    _imageFilterEntries.Remove(victim.Value.Key);
                    RetireImageEntryLocked(victim.Value, nowTicks, allowDefer: true, ref evicted);
                }

                DrainExpiredImageFiltersLocked(nowTicks, ref evicted);
            }
        }

        duplicateToDispose?.Dispose();
        DisposeImageFilters(evicted);

        if (resultEntry is null)
        {
            throw new ObjectDisposedException(nameof(SkiaBlurFilterCache));
        }

        return resultEntry;
    }

    private MaskFilterEntry? AcquireOrCreateMaskFilterEntry(
        int sigmaQuarterPx,
        float qSigma,
        bool acquireLease)
    {
        List<SKMaskFilter>? expiredOnHit = null;
        MaskFilterEntry? hitEntry = null;

        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_maskFilterEntries.TryGetValue(sigmaQuarterPx, out LinkedListNode<MaskFilterEntry>? existingNode))
            {
                PromoteToMostRecentLocked(_maskFilterLru, existingNode);
                if (acquireLease)
                {
                    existingNode.Value.ActiveLeases++;
                }
                else
                {
                    existingNode.Value.AccessedWithoutLease = true;
                }

                if (_retiredMaskFilters.Count > 0 && ++_maskHitsSinceLastDrain >= HitDrainCheckInterval)
                {
                    _maskHitsSinceLastDrain = 0;
                    DrainExpiredMaskFiltersLocked(Stopwatch.GetTimestamp(), ref expiredOnHit);
                }

                Interlocked.Increment(ref _cacheHits);
                hitEntry = existingNode.Value;
            }
        }

        if (hitEntry is not null)
        {
            DisposeMaskFilters(expiredOnHit);
            return hitEntry;
        }

        Interlocked.Increment(ref _cacheMisses);
        SKMaskFilter? built = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, qSigma);
        if (built is null)
        {
            return null;
        }

        List<SKMaskFilter>? evicted = null;
        SKMaskFilter? duplicateToDispose = null;
        MaskFilterEntry? resultEntry = null;

        lock (_sync)
        {
            if (_disposed)
            {
                duplicateToDispose = built;
            }
            else if (_maskFilterEntries.TryGetValue(sigmaQuarterPx, out LinkedListNode<MaskFilterEntry>? racedNode))
            {
                duplicateToDispose = built;
                PromoteToMostRecentLocked(_maskFilterLru, racedNode);
                if (acquireLease)
                {
                    racedNode.Value.ActiveLeases++;
                }
                else
                {
                    racedNode.Value.AccessedWithoutLease = true;
                }

                resultEntry = racedNode.Value;
            }
            else
            {
                var entry = new MaskFilterEntry(sigmaQuarterPx, built)
                {
                    ActiveLeases = acquireLease ? 1 : 0,
                    AccessedWithoutLease = !acquireLease
                };
                var node = new LinkedListNode<MaskFilterEntry>(entry);
                _maskFilterLru.AddFirst(node);
                _maskFilterEntries[sigmaQuarterPx] = node;
                resultEntry = entry;

                long nowTicks = Stopwatch.GetTimestamp();
                while (_maskFilterEntries.Count > _maxEntries && _maskFilterLru.Last is not null)
                {
                    LinkedListNode<MaskFilterEntry> victim = SelectMaskEvictionVictimLocked(node);
                    _maskFilterLru.Remove(victim);
                    _maskFilterEntries.Remove(victim.Value.Key);
                    RetireMaskEntryLocked(victim.Value, nowTicks, allowDefer: true, ref evicted);
                }

                DrainExpiredMaskFiltersLocked(nowTicks, ref evicted);
            }
        }

        duplicateToDispose?.Dispose();
        DisposeMaskFilters(evicted);

        if (resultEntry is null)
        {
            throw new ObjectDisposedException(nameof(SkiaBlurFilterCache));
        }

        return resultEntry;
    }

    private void ReleaseImageFilterLease(ImageFilterEntry entry)
    {
        List<SKImageFilter>? toDispose = null;

        lock (_sync)
        {
            if (entry.ActiveLeases > 0)
            {
                entry.ActiveLeases--;
            }

            if (entry.Evicted && entry.ActiveLeases == 0 && !entry.Disposed)
            {
                entry.Disposed = true;
                if (!_disposed && entry.AccessedWithoutLease)
                {
                    EnqueueRetiredImageFilterLocked(entry.Filter, Stopwatch.GetTimestamp(), ref toDispose);
                }
                else
                {
                    toDispose ??= new List<SKImageFilter>(1);
                    toDispose.Add(entry.Filter);
                }
            }
        }

        DisposeImageFilters(toDispose);
    }

    private void ReleaseMaskFilterLease(MaskFilterEntry entry)
    {
        List<SKMaskFilter>? toDispose = null;

        lock (_sync)
        {
            if (entry.ActiveLeases > 0)
            {
                entry.ActiveLeases--;
            }

            if (entry.Evicted && entry.ActiveLeases == 0 && !entry.Disposed)
            {
                entry.Disposed = true;
                if (!_disposed && entry.AccessedWithoutLease)
                {
                    EnqueueRetiredMaskFilterLocked(entry.Filter, Stopwatch.GetTimestamp(), ref toDispose);
                }
                else
                {
                    toDispose ??= new List<SKMaskFilter>(1);
                    toDispose.Add(entry.Filter);
                }
            }
        }

        DisposeMaskFilters(toDispose);
    }

    private void CollectAllForDisposalLocked(
        ref List<SKImageFilter>? imageFilters,
        ref List<SKMaskFilter>? maskFilters)
    {
        long nowTicks = Stopwatch.GetTimestamp();

        if (_imageFilterLru.Count > 0)
        {
            foreach (ImageFilterEntry entry in _imageFilterLru)
            {
                RetireImageEntryLocked(entry, nowTicks, allowDefer: false, ref imageFilters);
            }

            _imageFilterEntries.Clear();
            _imageFilterLru.Clear();
        }

        if (_maskFilterLru.Count > 0)
        {
            foreach (MaskFilterEntry entry in _maskFilterLru)
            {
                RetireMaskEntryLocked(entry, nowTicks, allowDefer: false, ref maskFilters);
            }

            _maskFilterEntries.Clear();
            _maskFilterLru.Clear();
        }

        DrainAllRetiredLocked(ref imageFilters, ref maskFilters);
    }

    private static SKImageFilter? CreateBlurImageFilter(float qSigma, bool downsampled)
    {
        if (!downsampled)
        {
            return SKImageFilter.CreateBlur(qSigma, qSigma, SKShaderTileMode.Clamp);
        }

        // Scale(0.5) -> Blur(sigma * 0.5) -> Scale(2.0) is translation-invariant in device space
        // so SaveLayer(Backdrop) aligns cleanly at any screen offset or HiDPI scale while reducing
        // Gaussian blur fragment throughput by ~4x.
        SKMatrix downMatrix = SKMatrix.CreateScale(0.5f, 0.5f);
        SKMatrix upMatrix = SKMatrix.CreateScale(2f, 2f);
        float halfSigma = Math.Max(0.25f, qSigma * 0.5f);

        using SKImageFilter? downFilter = SKImageFilter.CreateMatrix(in downMatrix, DownsampleLinearSampling);
        if (downFilter is null)
        {
            return SKImageFilter.CreateBlur(qSigma, qSigma, SKShaderTileMode.Clamp);
        }

        using SKImageFilter? blurFilter = SKImageFilter.CreateBlur(halfSigma, halfSigma, SKShaderTileMode.Clamp, downFilter);
        if (blurFilter is null)
        {
            return SKImageFilter.CreateBlur(qSigma, qSigma, SKShaderTileMode.Clamp);
        }

        return SKImageFilter.CreateMatrix(in upMatrix, DownsampleLinearSampling, blurFilter)
            ?? SKImageFilter.CreateBlur(qSigma, qSigma, SKShaderTileMode.Clamp);
    }

    private static bool TryQuantizeBlurImageSigma(float sigma, out int sigmaHalfPx, out float qSigma)
    {
        if (float.IsNaN(sigma) || float.IsInfinity(sigma) || sigma <= SigmaEpsilon)
        {
            sigmaHalfPx = 0;
            qSigma = 0f;
            return false;
        }

        float clamped = MathHelper.Clamp(sigma, MinBlurImageSigma, MaxBlurImageSigma);
        sigmaHalfPx = Math.Max(1, (int)Math.Round(clamped * BlurImageQuantizationScale, MidpointRounding.AwayFromZero));
        qSigma = sigmaHalfPx * BlurImageQuantizationStep;
        return true;
    }

    private static bool TryQuantizeMaskBlurSigma(float sigma, out int sigmaQuarterPx, out float qSigma)
    {
        if (float.IsNaN(sigma) || float.IsInfinity(sigma) || sigma <= SigmaEpsilon)
        {
            sigmaQuarterPx = 0;
            qSigma = 0f;
            return false;
        }

        float clamped = MathHelper.Clamp(sigma, MinMaskBlurSigma, MaxMaskBlurSigma);
        sigmaQuarterPx = Math.Max(1, (int)Math.Round(clamped * MaskBlurQuantizationScale, MidpointRounding.AwayFromZero));
        qSigma = sigmaQuarterPx * MaskBlurQuantizationStep;
        return true;
    }

    private static void PromoteToMostRecentLocked<T>(LinkedList<T> list, LinkedListNode<T> node)
    {
        if (!ReferenceEquals(list.First, node))
        {
            list.Remove(node);
            list.AddFirst(node);
        }
    }

    private void RetireImageEntryLocked(
        ImageFilterEntry entry,
        long nowTicks,
        bool allowDefer,
        ref List<SKImageFilter>? toDispose)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            if (allowDefer && !_disposed && entry.AccessedWithoutLease)
            {
                EnqueueRetiredImageFilterLocked(entry.Filter, nowTicks, ref toDispose);
            }
            else
            {
                toDispose ??= new List<SKImageFilter>();
                toDispose.Add(entry.Filter);
            }
        }
    }

    private void RetireMaskEntryLocked(
        MaskFilterEntry entry,
        long nowTicks,
        bool allowDefer,
        ref List<SKMaskFilter>? toDispose)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            if (allowDefer && !_disposed && entry.AccessedWithoutLease)
            {
                EnqueueRetiredMaskFilterLocked(entry.Filter, nowTicks, ref toDispose);
            }
            else
            {
                toDispose ??= new List<SKMaskFilter>();
                toDispose.Add(entry.Filter);
            }
        }
    }

    private LinkedListNode<ImageFilterEntry> SelectImageEvictionVictimLocked(LinkedListNode<ImageFilterEntry> pinnedNode)
    {
        LinkedListNode<ImageFilterEntry>? candidate = _imageFilterLru.Last;
        while (candidate is not null && !ReferenceEquals(candidate, pinnedNode))
        {
            if (candidate.Value.ActiveLeases == 0)
            {
                return candidate;
            }

            candidate = candidate.Previous;
        }

        return _imageFilterLru.Last!;
    }

    private LinkedListNode<MaskFilterEntry> SelectMaskEvictionVictimLocked(LinkedListNode<MaskFilterEntry> pinnedNode)
    {
        LinkedListNode<MaskFilterEntry>? candidate = _maskFilterLru.Last;
        while (candidate is not null && !ReferenceEquals(candidate, pinnedNode))
        {
            if (candidate.Value.ActiveLeases == 0)
            {
                return candidate;
            }

            candidate = candidate.Previous;
        }

        return _maskFilterLru.Last!;
    }

    private void EnqueueRetiredImageFilterLocked(SKImageFilter filter, long nowTicks, ref List<SKImageFilter>? toDispose)
    {
        _retiredImageFilters.Enqueue(new RetiredImageFilter(filter, nowTicks));
        DrainExpiredImageFiltersLocked(nowTicks, ref toDispose);
    }

    private void EnqueueRetiredMaskFilterLocked(SKMaskFilter filter, long nowTicks, ref List<SKMaskFilter>? toDispose)
    {
        _retiredMaskFilters.Enqueue(new RetiredMaskFilter(filter, nowTicks));
        DrainExpiredMaskFiltersLocked(nowTicks, ref toDispose);
    }

    private void DrainExpiredImageFiltersLocked(long nowTicks, ref List<SKImageFilter>? toDispose)
    {
        while (_retiredImageFilters.Count > 0 &&
               (nowTicks - _retiredImageFilters.Peek().RetiredAtTicks) >= DeferredRetirementGraceTicks)
        {
            RetiredImageFilter retired = _retiredImageFilters.Dequeue();
            toDispose ??= new List<SKImageFilter>();
            toDispose.Add(retired.Filter);
        }

        UpdateRetiredCountLocked();
    }

    private void DrainExpiredMaskFiltersLocked(long nowTicks, ref List<SKMaskFilter>? toDispose)
    {
        while (_retiredMaskFilters.Count > 0 &&
               (nowTicks - _retiredMaskFilters.Peek().RetiredAtTicks) >= DeferredRetirementGraceTicks)
        {
            RetiredMaskFilter retired = _retiredMaskFilters.Dequeue();
            toDispose ??= new List<SKMaskFilter>();
            toDispose.Add(retired.Filter);
        }

        UpdateRetiredCountLocked();
    }

    private void DrainAllRetiredLocked(
        ref List<SKImageFilter>? imageFilters,
        ref List<SKMaskFilter>? maskFilters)
    {
        while (_retiredImageFilters.Count > 0)
        {
            RetiredImageFilter retired = _retiredImageFilters.Dequeue();
            imageFilters ??= new List<SKImageFilter>();
            imageFilters.Add(retired.Filter);
        }

        while (_retiredMaskFilters.Count > 0)
        {
            RetiredMaskFilter retired = _retiredMaskFilters.Dequeue();
            maskFilters ??= new List<SKMaskFilter>();
            maskFilters.Add(retired.Filter);
        }

        _imageHitsSinceLastDrain = 0;
        _maskHitsSinceLastDrain = 0;
        UpdateRetiredCountLocked();
    }

    private void UpdateRetiredCountLocked()
    {
        Volatile.Write(ref _retiredCount, _retiredImageFilters.Count + _retiredMaskFilters.Count);
    }

    private static void DisposeImageFilters(List<SKImageFilter>? filters)
    {
        if (filters is null)
        {
            return;
        }

        for (int i = 0; i < filters.Count; i++)
        {
            filters[i].Dispose();
        }
    }

    private static void DisposeMaskFilters(List<SKMaskFilter>? filters)
    {
        if (filters is null)
        {
            return;
        }

        for (int i = 0; i < filters.Count; i++)
        {
            filters[i].Dispose();
        }
    }

    private void ThrowIfDisposedLocked()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(SkiaBlurFilterCache));
        }
    }

    internal readonly struct ImageFilterLease : IDisposable
    {
        private readonly SkiaBlurFilterCache? _owner;
        private readonly ImageFilterEntry? _entry;

        public ImageFilterLease(SkiaBlurFilterCache owner, ImageFilterEntry entry)
        {
            _owner = owner;
            _entry = entry;
        }

        public SKImageFilter? Filter => _entry?.Filter;

        public void Dispose()
        {
            if (_owner is not null && _entry is not null)
            {
                _owner.ReleaseImageFilterLease(_entry);
            }
        }
    }

    internal readonly struct MaskFilterLease : IDisposable
    {
        private readonly SkiaBlurFilterCache? _owner;
        private readonly MaskFilterEntry? _entry;

        public MaskFilterLease(SkiaBlurFilterCache owner, MaskFilterEntry entry)
        {
            _owner = owner;
            _entry = entry;
        }

        public SKMaskFilter? Filter => _entry?.Filter;

        public void Dispose()
        {
            if (_owner is not null && _entry is not null)
            {
                _owner.ReleaseMaskFilterLease(_entry);
            }
        }
    }

    internal readonly struct BlurImageFilterKey : IEquatable<BlurImageFilterKey>
    {
        public BlurImageFilterKey(int sigmaHalfPx, bool downsampled)
        {
            SigmaHalfPx = sigmaHalfPx;
            Downsampled = downsampled;
        }

        public int SigmaHalfPx { get; }
        public bool Downsampled { get; }

        public bool Equals(BlurImageFilterKey other) =>
            SigmaHalfPx == other.SigmaHalfPx && Downsampled == other.Downsampled;

        public override bool Equals(object? obj) => obj is BlurImageFilterKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (SigmaHalfPx * 397) ^ (Downsampled ? 1 : 0);
            }
        }
    }

    private readonly struct RetiredImageFilter
    {
        public RetiredImageFilter(SKImageFilter filter, long retiredAtTicks)
        {
            Filter = filter;
            RetiredAtTicks = retiredAtTicks;
        }

        public SKImageFilter Filter { get; }
        public long RetiredAtTicks { get; }
    }

    private readonly struct RetiredMaskFilter
    {
        public RetiredMaskFilter(SKMaskFilter filter, long retiredAtTicks)
        {
            Filter = filter;
            RetiredAtTicks = retiredAtTicks;
        }

        public SKMaskFilter Filter { get; }
        public long RetiredAtTicks { get; }
    }

    internal sealed class ImageFilterEntry
    {
        public ImageFilterEntry(BlurImageFilterKey key, SKImageFilter filter)
        {
            Key = key;
            Filter = filter;
        }

        public BlurImageFilterKey Key { get; }
        public SKImageFilter Filter { get; }
        public int ActiveLeases { get; set; }
        public bool AccessedWithoutLease { get; set; }
        public bool Evicted { get; set; }
        public bool Disposed { get; set; }
    }

    internal sealed class MaskFilterEntry
    {
        public MaskFilterEntry(int key, SKMaskFilter filter)
        {
            Key = key;
            Filter = filter;
        }

        public int Key { get; }
        public SKMaskFilter Filter { get; }
        public int ActiveLeases { get; set; }
        public bool AccessedWithoutLease { get; set; }
        public bool Evicted { get; set; }
        public bool Disposed { get; set; }
    }
}

/// <summary>
/// Thread-safe, bounded LRU cache of pre-rendered outer drop shadow <see cref="SKImage"/> bitmaps
/// (AntdUI <c>AsyncShadow</c> pattern). Shadows are rasterized once to a context-independent CPU
/// raster <see cref="SKImage"/> so both GPU and Software canvases can draw repeated card/button/popup
/// shadows as a single textured quad without per-frame Gaussian blur passes.
/// </summary>
public sealed class SkiaShadowBitmapCache : IDisposable
{
    /// <summary>
    /// Default maximum number of cached shadow textures retained before LRU eviction occurs.
    /// </summary>
    public const int DefaultMaxEntries = 64;

    /// <summary>
    /// Default total decoded RGBA byte budget across cached shadow bitmaps (32 MB) so HiDPI/4K
    /// shadow bitmaps stay sharp without unbounded RAM growth.
    /// </summary>
    public const long DefaultMaxCacheBytes = 32L * 1024L * 1024L;

    /// <summary>
    /// Maximum HiDPI rasterization scale factor supported by cached shadow bitmaps (quantized in 0.25x steps).
    /// </summary>
    public const float MaxRasterScale = 3f;

    /// <summary>
    /// Maximum element width (in DIPs) eligible for shadow bitmap caching.
    /// </summary>
    public const float MaxCacheableWidthDip = 1024f;

    /// <summary>
    /// Maximum element height (in DIPs) eligible for shadow bitmap caching.
    /// </summary>
    public const float MaxCacheableHeightDip = 768f;

    /// <summary>
    /// Maximum shadow blur radius (in DIPs) eligible for shadow bitmap caching.
    /// </summary>
    public const float MaxCacheableBlurRadius = 64f;

    private const float MaxCacheableSpreadDip = 128f;
    private const float MaxNineSliceCornerDip = 512f;
    private const int NineSliceCenterSliceDip = 4;
    private const int MaxTextureDimensionPx = 2048;
    private const long MaxSingleTexturePixels = 2048L * 1024L;
    private const int MinRasterScaleQuarter = 4;
    private const int MaxRasterScaleQuarter = 12;
    private const float RasterScaleQuantizationStep = 0.25f;
    private const float HalfPxScale = 2f;
    private const float HalfPxStep = 0.5f;
    private const float GeometryEpsilon = 0.001f;

    private readonly object _sync = new();
    private readonly Dictionary<ShadowCacheKey, LinkedListNode<ShadowEntry>> _entries = new();
    private readonly LinkedList<ShadowEntry> _lruList = new();
    private readonly Dictionary<NineSliceShadowKey, LinkedListNode<ShadowEntry>> _nineSliceEntries = new();
    private readonly LinkedList<ShadowEntry> _nineSliceLru = new();
    private readonly int _maxEntries;
    private readonly long _maxCacheBytes;
    private readonly bool _isSharedInstance;
    private long _totalBytes;
    private long _nineSliceBytes;
    private long _cacheHits;
    private long _cacheMisses;
    private long _nineSliceHits;
    private long _nineSliceMisses;
    private bool _disposed;

    /// <summary>
    /// Gets the process-wide shared <see cref="SkiaShadowBitmapCache"/> instance.
    /// </summary>
    public static SkiaShadowBitmapCache Shared { get; } = new(DefaultMaxEntries, DefaultMaxCacheBytes, isSharedInstance: true);

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaShadowBitmapCache"/> with the specified capacity bound.
    /// </summary>
    /// <param name="maxEntries">Maximum number of cached shadow bitmaps retained per table before LRU eviction occurs (must be at least 1).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxEntries"/> is less than 1.</exception>
    public SkiaShadowBitmapCache(int maxEntries = DefaultMaxEntries)
        : this(maxEntries, DefaultMaxCacheBytes, isSharedInstance: false)
    {
    }

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaShadowBitmapCache"/> with custom entry-count and byte-budget bounds.
    /// </summary>
    /// <param name="maxEntries">Maximum number of cached shadow bitmaps retained per table before LRU eviction occurs (must be at least 1).</param>
    /// <param name="maxCacheBytes">Maximum decoded pixel byte budget retained per shadow table (must be at least 1).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="maxEntries"/> or <paramref name="maxCacheBytes"/> is less than 1.
    /// </exception>
    public SkiaShadowBitmapCache(int maxEntries, long maxCacheBytes)
        : this(maxEntries, maxCacheBytes, isSharedInstance: false)
    {
    }

    private SkiaShadowBitmapCache(int maxEntries, long maxCacheBytes, bool isSharedInstance)
    {
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), "Maximum cache entries must be at least 1.");
        }

        if (maxCacheBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCacheBytes), "Maximum cache byte budget must be at least 1.");
        }

        _maxEntries = maxEntries;
        _maxCacheBytes = maxCacheBytes;
        _isSharedInstance = isSharedInstance;
    }

    /// <summary>
    /// Gets the maximum number of shadow bitmaps retained per cache table before LRU eviction occurs.
    /// </summary>
    public int MaxEntries => _maxEntries;

    /// <summary>
    /// Gets the maximum total pixel byte budget retained per shadow bitmap table.
    /// </summary>
    public long MaxCacheBytes => _maxCacheBytes;

    /// <summary>
    /// Gets the total number of shadow bitmaps (exact-size and 9-slice) currently stored in the cache.
    /// </summary>
    public int EntryCount
    {
        get
        {
            lock (_sync)
            {
                return _entries.Count + _nineSliceEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the number of 9-slice shadow bitmaps currently stored in the cache.
    /// </summary>
    public int NineSliceEntryCount
    {
        get
        {
            lock (_sync)
            {
                return _nineSliceEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the total estimated pixel memory (in bytes) currently retained by cached shadow bitmaps.
    /// </summary>
    public long CachedBytes
    {
        get
        {
            lock (_sync)
            {
                return _totalBytes + _nineSliceBytes;
            }
        }
    }

    /// <summary>
    /// Gets the cumulative number of shadow bitmap cache hits (including 9-slice hits).
    /// </summary>
    public long CacheHits => Interlocked.Read(ref _cacheHits);

    /// <summary>
    /// Gets the cumulative number of shadow bitmap cache misses (including 9-slice misses).
    /// </summary>
    public long CacheMisses => Interlocked.Read(ref _cacheMisses);

    /// <summary>
    /// Gets the cumulative number of 9-slice shadow bitmap cache hits.
    /// </summary>
    public long NineSliceHitCount => Interlocked.Read(ref _nineSliceHits);

    /// <summary>
    /// Gets the cumulative number of 9-slice shadow bitmap cache misses.
    /// </summary>
    public long NineSliceMissCount => Interlocked.Read(ref _nineSliceMisses);

    /// <summary>
    /// Retrieves or renders a cached outer shadow <see cref="SKImage"/> at 1.0x scale for the given geometry and
    /// shadow style, invoking <paramref name="drawAction"/> with the borrowed image and its uniform DIP padding
    /// while protected by a reference-counted lease (so concurrent LRU eviction never disposes the image mid-draw).
    /// Callers MUST NOT dispose the supplied <see cref="SKImage"/>.
    /// </summary>
    /// <param name="rect">Target shape bounding rectangle in DIPs (width and height are bucketed to whole DIPs).</param>
    /// <param name="radius">Per-corner radii in DIPs.</param>
    /// <param name="shadow">Outer box-shadow style (inset, zero-blur, transparent, or oversized shadows are skipped).</param>
    /// <param name="squircle"><see langword="true"/> to rasterize Apple continuous-curvature squircle corners; <see langword="false"/> for standard rounded corners.</param>
    /// <param name="drawAction">Callback invoked with the borrowed <see cref="SKImage"/> and its uniform outer blur padding in DIPs.</param>
    /// <returns>
    /// <see langword="true"/> if a cached shadow bitmap was acquired and <paramref name="drawAction"/> was invoked;
    /// <see langword="false"/> if the shadow is ineligible for bitmap caching (for example inset shadows, zero blur,
    /// or dimensions exceeding <see cref="MaxCacheableWidthDip"/> x <see cref="MaxCacheableHeightDip"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="drawAction"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public bool WithShadowBitmap(
        SKRect rect,
        MacCornerRadius radius,
        MacBoxShadow shadow,
        bool squircle,
        Action<SKImage, float> drawAction) =>
        WithShadowBitmap(rect, radius, shadow, squircle, rasterScale: 1f, drawAction);

    /// <summary>
    /// Retrieves or renders a HiDPI-aware cached outer shadow <see cref="SKImage"/> rasterized at
    /// <paramref name="rasterScale"/> (quantized to 0.25x increments within <c>[1.0, 3.0]</c>),
    /// invoking <paramref name="drawAction"/> with the borrowed image and its uniform DIP padding
    /// while protected by a reference-counted lease.
    /// Callers MUST NOT dispose the supplied <see cref="SKImage"/>.
    /// </summary>
    /// <param name="rect">Target shape bounding rectangle in DIPs (width and height are bucketed to whole DIPs).</param>
    /// <param name="radius">Per-corner radii in DIPs.</param>
    /// <param name="shadow">Outer box-shadow style (inset, zero-blur, transparent, or oversized shadows are skipped).</param>
    /// <param name="squircle"><see langword="true"/> to rasterize Apple continuous-curvature squircle corners; <see langword="false"/> for standard rounded corners.</param>
    /// <param name="rasterScale">Target HiDPI rasterization scale factor (quantized to 0.25x steps within <c>[1.0, 3.0]</c>).</param>
    /// <param name="drawAction">Callback invoked with the borrowed <see cref="SKImage"/> and its uniform outer blur padding in DIPs.</param>
    /// <returns>
    /// <see langword="true"/> if a cached shadow bitmap was acquired and <paramref name="drawAction"/> was invoked;
    /// otherwise <see langword="false"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="drawAction"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public bool WithShadowBitmap(
        SKRect rect,
        MacCornerRadius radius,
        MacBoxShadow shadow,
        bool squircle,
        float rasterScale,
        Action<SKImage, float> drawAction)
    {
        if (drawAction is null)
        {
            throw new ArgumentNullException(nameof(drawAction));
        }

        using ShadowBitmapLease lease = TryAcquireShadowBitmap(rect, radius, shadow, squircle, rasterScale);
        if (!lease.IsValid)
        {
            return false;
        }

        drawAction(lease.Image!, lease.PaddingDip);
        return true;
    }

    internal static float QuantizeRasterScale(float rasterScale, out int scaleQuarter)
    {
        if (float.IsNaN(rasterScale) || float.IsInfinity(rasterScale) || rasterScale <= 1f)
        {
            scaleQuarter = MinRasterScaleQuarter;
            return 1f;
        }

        float clamped = MathHelper.Clamp(rasterScale, 1f, MaxRasterScale);
        scaleQuarter = MathHelper.Clamp(
            (int)Math.Round(clamped * 4.0, MidpointRounding.AwayFromZero),
            MinRasterScaleQuarter,
            MaxRasterScaleQuarter);
        return scaleQuarter * RasterScaleQuantizationStep;
    }

    /// <summary>
    /// Acquires a reference-counted lease for a size-independent 9-slice outer drop shadow <see cref="SKImage"/>
    /// quantized by corner radii (0.5 DIP), blur/spread (0.5 DIP), HiDPI scale (0.25x), squircle flag, and color
    /// (ignoring target card width and height so arbitrary cards sharing a style reuse one compact patch).
    /// Callers MUST dispose <paramref name="lease"/> when finished drawing and MUST NOT dispose
    /// <see cref="ShadowBitmapLease.Image"/> directly.
    /// </summary>
    /// <param name="radius">Per-corner radii in DIPs.</param>
    /// <param name="shadow">Outer box-shadow style (inset, zero-blur, transparent, or oversized shadows return <see langword="false"/>).</param>
    /// <param name="squircle">Whether corners use Apple continuous-curvature squircle geometry.</param>
    /// <param name="dpiScale">Target HiDPI rasterization scale factor (quantized to 0.25x steps within <c>[1.0, 3.0]</c>).</param>
    /// <param name="lease">When this method returns <see langword="true"/>, receives the active <see cref="ShadowBitmapLease"/>.</param>
    /// <param name="centerSlice">When this method returns <see langword="true"/>, receives the pixel-space stretchable center slice for <see cref="SKCanvas"/> 9-patch drawing.</param>
    /// <param name="ninePatchInset">When this method returns <see langword="true"/>, receives the symmetric logical outer blur inset (in DIPs) by which to inflate the destination rectangle before shifting by <c>(shadow.OffsetX, shadow.OffsetY)</c>.</param>
    /// <returns><see langword="true"/> if a 9-slice shadow patch was acquired; otherwise <see langword="false"/>.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public bool TryAcquireNineSliceShadow(
        MacCornerRadius radius,
        MacBoxShadow shadow,
        bool squircle,
        float dpiScale,
        out ShadowBitmapLease lease,
        out SKRectI centerSlice,
        out SKRect ninePatchInset)
    {
        if (!TryBuildNineSliceKey(
                radius,
                shadow,
                squircle,
                dpiScale,
                out NineSliceShadowKey key,
                out ShadowRenderSpec spec,
                out SKRectI computedCenterSlice,
                out SKRect computedInset))
        {
            lease = default;
            centerSlice = default;
            ninePatchInset = default;
            return false;
        }

        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_nineSliceEntries.TryGetValue(key, out LinkedListNode<ShadowEntry>? existingNode))
            {
                PromoteToMostRecentLocked(_nineSliceLru, existingNode);
                existingNode.Value.ActiveLeases++;
                Interlocked.Increment(ref _nineSliceHits);
                Interlocked.Increment(ref _cacheHits);
                lease = new ShadowBitmapLease(this, existingNode.Value);
                centerSlice = existingNode.Value.CenterSlice;
                ninePatchInset = existingNode.Value.NinePatchInset;
                return true;
            }
        }

        Interlocked.Increment(ref _nineSliceMisses);
        Interlocked.Increment(ref _cacheMisses);

        // Render compact 9-slice shadow patch on a CPU raster surface outside the cache lock.
        SKImage? rendered = RenderShadowBitmap(spec);
        if (rendered is null)
        {
            lease = default;
            centerSlice = default;
            ninePatchInset = default;
            return false;
        }

        long byteSize = (long)rendered.Width * rendered.Height * 4L;
        SKRect sourceRect = SKRect.Create(0f, 0f, rendered.Width, rendered.Height);

        List<SKImage>? evictedImages = null;
        SKImage? duplicateToDispose = null;
        ShadowEntry? resultEntry = null;

        lock (_sync)
        {
            if (_disposed)
            {
                duplicateToDispose = rendered;
            }
            else if (_nineSliceEntries.TryGetValue(key, out LinkedListNode<ShadowEntry>? racedNode))
            {
                duplicateToDispose = rendered;
                PromoteToMostRecentLocked(_nineSliceLru, racedNode);
                racedNode.Value.ActiveLeases++;
                resultEntry = racedNode.Value;
            }
            else
            {
                var entry = new ShadowEntry(
                    key,
                    rendered,
                    spec.PaddingDip,
                    spec.RasterScale,
                    sourceRect,
                    byteSize,
                    computedCenterSlice,
                    computedInset)
                {
                    ActiveLeases = 1
                };
                var node = new LinkedListNode<ShadowEntry>(entry);
                _nineSliceLru.AddFirst(node);
                _nineSliceEntries[key] = node;
                _nineSliceBytes += byteSize;
                resultEntry = entry;

                while ((_nineSliceEntries.Count > _maxEntries || (_nineSliceBytes > _maxCacheBytes && _nineSliceEntries.Count > 1)) &&
                       _nineSliceLru.Last is not null)
                {
                    LinkedListNode<ShadowEntry> victim = SelectEvictionVictimLocked(_nineSliceLru, node);
                    _nineSliceLru.Remove(victim);
                    _nineSliceEntries.Remove(victim.Value.NineSliceKey);
                    _nineSliceBytes = Math.Max(0L, _nineSliceBytes - victim.Value.ByteSize);

                    SKImage? toDispose = MarkEntryEvictedLocked(victim.Value);
                    if (toDispose is not null)
                    {
                        evictedImages ??= new List<SKImage>();
                        evictedImages.Add(toDispose);
                    }
                }
            }
        }

        duplicateToDispose?.Dispose();
        DisposeImages(evictedImages);

        if (resultEntry is null)
        {
            throw new ObjectDisposedException(nameof(SkiaShadowBitmapCache));
        }

        lease = new ShadowBitmapLease(this, resultEntry);
        centerSlice = resultEntry.CenterSlice;
        ninePatchInset = resultEntry.NinePatchInset;
        return true;
    }

    internal ShadowBitmapLease TryAcquireShadowBitmap(
        SKRect rect,
        MacCornerRadius radius,
        MacBoxShadow shadow,
        bool squircle,
        float rasterScale = 1f)
    {
        if (!TryBuildKey(rect, radius, shadow, squircle, rasterScale, out ShadowCacheKey key, out ShadowRenderSpec spec))
        {
            return default;
        }

        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_entries.TryGetValue(key, out LinkedListNode<ShadowEntry>? existingNode))
            {
                PromoteToMostRecentLocked(_lruList, existingNode);
                existingNode.Value.ActiveLeases++;
                Interlocked.Increment(ref _cacheHits);
                return new ShadowBitmapLease(this, existingNode.Value);
            }
        }

        Interlocked.Increment(ref _cacheMisses);

        // Render shadow bitmap on a CPU raster surface outside the cache lock so concurrent readers never stall.
        SKImage? rendered = RenderShadowBitmap(spec);
        if (rendered is null)
        {
            return default;
        }

        long byteSize = (long)rendered.Width * rendered.Height * 4L;
        SKRect sourceRect = SKRect.Create(
            0f,
            0f,
            Math.Min(rendered.Width, spec.LogicalWidthDip * spec.RasterScale),
            Math.Min(rendered.Height, spec.LogicalHeightDip * spec.RasterScale));

        List<SKImage>? evictedImages = null;
        SKImage? duplicateToDispose = null;
        ShadowEntry? resultEntry = null;

        lock (_sync)
        {
            if (_disposed)
            {
                duplicateToDispose = rendered;
            }
            else if (_entries.TryGetValue(key, out LinkedListNode<ShadowEntry>? racedNode))
            {
                duplicateToDispose = rendered;
                PromoteToMostRecentLocked(_lruList, racedNode);
                racedNode.Value.ActiveLeases++;
                resultEntry = racedNode.Value;
            }
            else
            {
                var entry = new ShadowEntry(key, rendered, spec.PaddingDip, spec.RasterScale, sourceRect, byteSize)
                {
                    ActiveLeases = 1
                };
                var node = new LinkedListNode<ShadowEntry>(entry);
                _lruList.AddFirst(node);
                _entries[key] = node;
                _totalBytes += byteSize;
                resultEntry = entry;

                while ((_entries.Count > _maxEntries || (_totalBytes > _maxCacheBytes && _entries.Count > 1)) &&
                       _lruList.Last is not null)
                {
                    LinkedListNode<ShadowEntry> victim = SelectEvictionVictimLocked(_lruList, node);
                    _lruList.Remove(victim);
                    _entries.Remove(victim.Value.Key);
                    _totalBytes = Math.Max(0L, _totalBytes - victim.Value.ByteSize);

                    SKImage? toDispose = MarkEntryEvictedLocked(victim.Value);
                    if (toDispose is not null)
                    {
                        evictedImages ??= new List<SKImage>();
                        evictedImages.Add(toDispose);
                    }
                }
            }
        }

        duplicateToDispose?.Dispose();
        DisposeImages(evictedImages);

        if (resultEntry is null)
        {
            throw new ObjectDisposedException(nameof(SkiaShadowBitmapCache));
        }

        return new ShadowBitmapLease(this, resultEntry);
    }

    /// <summary>
    /// Evicts and releases all cached shadow bitmaps (both exact-size and 9-slice) currently stored in the cache.
    /// Actively leased bitmaps remain valid until their leases are disposed.
    /// </summary>
    public void Clear()
    {
        List<SKImage>? toDispose = null;

        lock (_sync)
        {
            if (_disposed || (_entries.Count == 0 && _nineSliceEntries.Count == 0))
            {
                return;
            }

            toDispose = new List<SKImage>(_entries.Count + _nineSliceEntries.Count);
            foreach (ShadowEntry entry in _lruList)
            {
                SKImage? img = MarkEntryEvictedLocked(entry);
                if (img is not null)
                {
                    toDispose.Add(img);
                }
            }

            foreach (ShadowEntry entry in _nineSliceLru)
            {
                SKImage? img = MarkEntryEvictedLocked(entry);
                if (img is not null)
                {
                    toDispose.Add(img);
                }
            }

            _entries.Clear();
            _lruList.Clear();
            _nineSliceEntries.Clear();
            _nineSliceLru.Clear();
            _totalBytes = 0L;
            _nineSliceBytes = 0L;
        }

        DisposeImages(toDispose);
    }

    /// <summary>
    /// Resets <see cref="CacheHits"/>, <see cref="CacheMisses"/>, <see cref="NineSliceHitCount"/>,
    /// and <see cref="NineSliceMissCount"/> counters to zero.
    /// </summary>
    public void ResetStatistics()
    {
        Interlocked.Exchange(ref _cacheHits, 0);
        Interlocked.Exchange(ref _cacheMisses, 0);
        Interlocked.Exchange(ref _nineSliceHits, 0);
        Interlocked.Exchange(ref _nineSliceMisses, 0);
    }

    /// <summary>
    /// Releases all cached shadow bitmaps owned by this cache.
    /// Calling <see cref="Dispose"/> on <see cref="Shared"/> is a safe no-op.
    /// </summary>
    public void Dispose()
    {
        if (_isSharedInstance)
        {
            return;
        }

        List<SKImage>? toDispose = null;

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            int totalEntries = _lruList.Count + _nineSliceLru.Count;
            if (totalEntries > 0)
            {
                toDispose = new List<SKImage>(totalEntries);
                foreach (ShadowEntry entry in _lruList)
                {
                    SKImage? img = MarkEntryEvictedLocked(entry);
                    if (img is not null)
                    {
                        toDispose.Add(img);
                    }
                }

                foreach (ShadowEntry entry in _nineSliceLru)
                {
                    SKImage? img = MarkEntryEvictedLocked(entry);
                    if (img is not null)
                    {
                        toDispose.Add(img);
                    }
                }
            }

            _entries.Clear();
            _lruList.Clear();
            _nineSliceEntries.Clear();
            _nineSliceLru.Clear();
            _totalBytes = 0L;
            _nineSliceBytes = 0L;
        }

        DisposeImages(toDispose);
    }

    private void ReleaseLease(ShadowEntry entry)
    {
        SKImage? toDispose = null;

        lock (_sync)
        {
            if (entry.ActiveLeases > 0)
            {
                entry.ActiveLeases--;
            }

            if (entry.Evicted && entry.ActiveLeases == 0 && !entry.Disposed)
            {
                entry.Disposed = true;
                toDispose = entry.Image;
            }
        }

        toDispose?.Dispose();
    }

    private static bool TryBuildKey(
        SKRect rect,
        MacCornerRadius radius,
        MacBoxShadow shadow,
        bool squircle,
        float rasterScale,
        out ShadowCacheKey key,
        out ShadowRenderSpec spec)
    {
        key = default;
        spec = default;

        if (shadow.IsInset || shadow.Color.A == 0)
        {
            return false;
        }

        float w = rect.Width;
        float h = rect.Height;
        if (w <= GeometryEpsilon ||
            h <= GeometryEpsilon ||
            float.IsNaN(w) ||
            float.IsNaN(h) ||
            float.IsInfinity(w) ||
            float.IsInfinity(h) ||
            w > MaxCacheableWidthDip ||
            h > MaxCacheableHeightDip)
        {
            return false;
        }

        float blurRadius = shadow.BlurRadius;
        if (blurRadius <= 0.01f ||
            float.IsNaN(blurRadius) ||
            float.IsInfinity(blurRadius) ||
            blurRadius > MaxCacheableBlurRadius)
        {
            return false;
        }

        float spread = shadow.Spread;
        if (float.IsNaN(spread) || float.IsInfinity(spread) || Math.Abs(spread) > MaxCacheableSpreadDip)
        {
            return false;
        }

        int widthBucket = Math.Max(1, (int)Math.Round(w, MidpointRounding.AwayFromZero));
        int heightBucket = Math.Max(1, (int)Math.Round(h, MidpointRounding.AwayFromZero));

        float sigma = MathHelper.Clamp(blurRadius * 0.5f, 0.5f, MaxCacheableBlurRadius * 0.5f);
        int sigmaHalfPx = Math.Max(1, (int)Math.Round(sigma * HalfPxScale, MidpointRounding.AwayFromZero));
        float qSigma = sigmaHalfPx * HalfPxStep;

        int spreadHalfPx = (int)Math.Round(spread * HalfPxScale, MidpointRounding.AwayFromZero);
        float qSpread = spreadHalfPx * HalfPxStep;

        float shapeWidth = widthBucket + (qSpread * 2f);
        float shapeHeight = heightBucket + (qSpread * 2f);
        if (shapeWidth <= GeometryEpsilon || shapeHeight <= GeometryEpsilon)
        {
            return false;
        }

        int padDip = (int)Math.Ceiling((qSigma * 3f) + Math.Max(0f, qSpread) + 2f);
        int logicalWidthDip = widthBucket + (padDip * 2);
        int logicalHeightDip = heightBucket + (padDip * 2);
        if (logicalWidthDip <= 0 || logicalHeightDip <= 0 ||
            logicalWidthDip > MaxTextureDimensionPx || logicalHeightDip > MaxTextureDimensionPx)
        {
            return false;
        }

        float qRasterScale = QuantizeRasterScale(rasterScale, out int scaleQuarter);
        int texWidthPx = Math.Max(1, (int)Math.Ceiling(logicalWidthDip * qRasterScale));
        int texHeightPx = Math.Max(1, (int)Math.Ceiling(logicalHeightDip * qRasterScale));

        // Keep 4K/HiDPI shadow textures crisp while gracefully stepping down scale on oversized panels
        // so single textures never exceed pixel/memory caps.
        while (scaleQuarter > MinRasterScaleQuarter &&
               (texWidthPx > MaxTextureDimensionPx ||
                texHeightPx > MaxTextureDimensionPx ||
                ((long)texWidthPx * texHeightPx) > MaxSingleTexturePixels))
        {
            scaleQuarter--;
            qRasterScale = scaleQuarter * RasterScaleQuantizationStep;
            texWidthPx = Math.Max(1, (int)Math.Ceiling(logicalWidthDip * qRasterScale));
            texHeightPx = Math.Max(1, (int)Math.Ceiling(logicalHeightDip * qRasterScale));
        }

        if (texWidthPx <= 0 || texHeightPx <= 0 ||
            texWidthPx > MaxTextureDimensionPx || texHeightPx > MaxTextureDimensionPx)
        {
            return false;
        }

        SquirclePathBuilder.NormalizeRadii(widthBucket, heightBucket, radius, out float tl, out float tr, out float br, out float bl);
        int tlQ = QuantizeHalfPx(tl);
        int trQ = QuantizeHalfPx(tr);
        int brQ = QuantizeHalfPx(br);
        int blQ = QuantizeHalfPx(bl);

        uint argb = ((uint)shadow.Color.A << 24) |
                    ((uint)shadow.Color.R << 16) |
                    ((uint)shadow.Color.G << 8) |
                    shadow.Color.B;

        key = new ShadowCacheKey(
            widthBucket,
            heightBucket,
            tlQ,
            trQ,
            brQ,
            blQ,
            sigmaHalfPx,
            spreadHalfPx,
            argb,
            squircle,
            scaleQuarter);

        spec = new ShadowRenderSpec(
            texWidthPx,
            texHeightPx,
            padDip,
            logicalWidthDip,
            logicalHeightDip,
            qRasterScale,
            shapeWidth,
            shapeHeight,
            new MacCornerRadius(
                tlQ * HalfPxStep,
                trQ * HalfPxStep,
                brQ * HalfPxStep,
                blQ * HalfPxStep),
            qSigma,
            qSpread,
            new SKColor(shadow.Color.R, shadow.Color.G, shadow.Color.B, shadow.Color.A),
            squircle);

        return true;
    }

    private static SKImage? RenderShadowBitmap(ShadowRenderSpec spec)
    {
        var imageInfo = new SKImageInfo(spec.TextureWidthPx, spec.TextureHeightPx, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(imageInfo);
        if (surface is null)
        {
            return null;
        }

        SKCanvas canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        if (spec.RasterScale > 1.001f)
        {
            canvas.Scale(spec.RasterScale, spec.RasterScale);
        }

        using SkiaBlurFilterCache.MaskFilterLease maskLease = SkiaBlurFilterCache.Shared.AcquireMaskBlurFilter(spec.Sigma);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = spec.Color,
            MaskFilter = maskLease.Filter
        };

        SKRect shapeRect = SKRect.Create(
            spec.PaddingDip - spec.Spread,
            spec.PaddingDip - spec.Spread,
            spec.ShapeWidth,
            spec.ShapeHeight);

        MacCornerRadius shapeRadius = new(
            spec.Radius.TopLeft > GeometryEpsilon ? Math.Max(0f, spec.Radius.TopLeft + spec.Spread) : 0f,
            spec.Radius.TopRight > GeometryEpsilon ? Math.Max(0f, spec.Radius.TopRight + spec.Spread) : 0f,
            spec.Radius.BottomRight > GeometryEpsilon ? Math.Max(0f, spec.Radius.BottomRight + spec.Spread) : 0f,
            spec.Radius.BottomLeft > GeometryEpsilon ? Math.Max(0f, spec.Radius.BottomLeft + spec.Spread) : 0f);

        if (shapeRadius.MaxRadius <= GeometryEpsilon)
        {
            canvas.DrawRect(shapeRect, paint);
        }
        else if (spec.Squircle)
        {
            using var path = new SKPath();
            SquirclePathCache.Shared.CopyTranslatedTo(shapeRect, shapeRadius, path);
            canvas.DrawPath(path, paint);
        }
        else
        {
            using var rrect = new SKRoundRect();
            if (shapeRadius.IsUniform)
            {
                float r = Math.Max(0f, shapeRadius.TopLeft);
                rrect.SetRect(shapeRect, r, r);
            }
            else
            {
                rrect.SetRectRadii(
                    shapeRect,
                    new[]
                    {
                        new SKPoint(Math.Max(0f, shapeRadius.TopLeft), Math.Max(0f, shapeRadius.TopLeft)),
                        new SKPoint(Math.Max(0f, shapeRadius.TopRight), Math.Max(0f, shapeRadius.TopRight)),
                        new SKPoint(Math.Max(0f, shapeRadius.BottomRight), Math.Max(0f, shapeRadius.BottomRight)),
                        new SKPoint(Math.Max(0f, shapeRadius.BottomLeft), Math.Max(0f, shapeRadius.BottomLeft))
                    });
            }

            canvas.DrawRoundRect(rrect, paint);
        }

        paint.MaskFilter = null;
        surface.Flush();
        return surface.Snapshot();
    }

    private static bool TryBuildNineSliceKey(
        MacCornerRadius radius,
        MacBoxShadow shadow,
        bool squircle,
        float dpiScale,
        out NineSliceShadowKey key,
        out ShadowRenderSpec spec,
        out SKRectI centerSlice,
        out SKRect ninePatchInset)
    {
        key = default;
        spec = default;
        centerSlice = default;
        ninePatchInset = default;

        if (shadow.IsInset || shadow.Color.A == 0)
        {
            return false;
        }

        float blurRadius = shadow.BlurRadius;
        if (blurRadius <= 0.01f ||
            float.IsNaN(blurRadius) ||
            float.IsInfinity(blurRadius) ||
            blurRadius > MaxCacheableBlurRadius)
        {
            return false;
        }

        float spread = shadow.Spread;
        if (float.IsNaN(spread) || float.IsInfinity(spread) || Math.Abs(spread) > MaxCacheableSpreadDip)
        {
            return false;
        }

        if (!TrySanitizeNineSliceCorner(radius.TopLeft, out float tl) ||
            !TrySanitizeNineSliceCorner(radius.TopRight, out float tr) ||
            !TrySanitizeNineSliceCorner(radius.BottomRight, out float br) ||
            !TrySanitizeNineSliceCorner(radius.BottomLeft, out float bl))
        {
            return false;
        }

        int tlQ = QuantizeHalfPx(tl);
        int trQ = QuantizeHalfPx(tr);
        int brQ = QuantizeHalfPx(br);
        int blQ = QuantizeHalfPx(bl);
        float qTl = tlQ * HalfPxStep;
        float qTr = trQ * HalfPxStep;
        float qBr = brQ * HalfPxStep;
        float qBl = blQ * HalfPxStep;
        float maxCorner = Math.Max(Math.Max(qTl, qTr), Math.Max(qBr, qBl));

        int blurHalfPx = Math.Max(1, (int)Math.Round(blurRadius * HalfPxScale, MidpointRounding.AwayFromZero));
        float qBlur = blurHalfPx * HalfPxStep;
        float qSigma = MathHelper.Clamp(qBlur * 0.5f, 0.25f, MaxCacheableBlurRadius * 0.5f);

        int spreadHalfPx = (int)Math.Round(spread * HalfPxScale, MidpointRounding.AwayFromZero);
        float qSpread = spreadHalfPx * HalfPxStep;

        int padDip = (int)Math.Ceiling((qSigma * 3f) + Math.Max(0f, qSpread) + 2f);
        int minTileLogical = (int)Math.Ceiling((maxCorner * 2f) + (Math.Abs(qSpread) * 2f) + 8f);
        int minHalfWithoutCenter = Math.Max(2, (int)Math.Ceiling((minTileLogical - NineSliceCenterSliceDip) * 0.5f));

        // Round centerLeftDip up to a multiple of 4 DIP so multiplying by any 0.25x DPI scale
        // produces exact integer pixel coordinates for both the center slice and total texture side.
        int centerLeftDip = (padDip + minHalfWithoutCenter + 3) & ~3;
        int tileLogical = ((centerLeftDip - padDip) * 2) + NineSliceCenterSliceDip;
        int logicalSideDip = (centerLeftDip * 2) + NineSliceCenterSliceDip;
        float shapeSide = tileLogical + (qSpread * 2f);
        if (shapeSide <= GeometryEpsilon || logicalSideDip <= 0 || logicalSideDip > MaxTextureDimensionPx)
        {
            return false;
        }

        float qRasterScale = QuantizeRasterScale(dpiScale, out int scaleQuarter);
        int texSidePx = (logicalSideDip * scaleQuarter) / 4;

        while (scaleQuarter > MinRasterScaleQuarter &&
               (texSidePx > MaxTextureDimensionPx ||
                ((long)texSidePx * texSidePx) > MaxSingleTexturePixels))
        {
            scaleQuarter--;
            qRasterScale = scaleQuarter * RasterScaleQuantizationStep;
            texSidePx = (logicalSideDip * scaleQuarter) / 4;
        }

        if (texSidePx <= 0 ||
            texSidePx > MaxTextureDimensionPx ||
            ((long)texSidePx * texSidePx) > MaxSingleTexturePixels)
        {
            return false;
        }

        int centerLeftPx = (centerLeftDip * scaleQuarter) / 4;
        int centerWidthPx = scaleQuarter; // 4 DIP * (scaleQuarter / 4) pixels
        int centerRightPx = centerLeftPx + centerWidthPx;
        if (centerLeftPx <= 0 || centerRightPx >= texSidePx || centerWidthPx <= 0)
        {
            return false;
        }

        uint argb = ((uint)shadow.Color.A << 24) |
                    ((uint)shadow.Color.R << 16) |
                    ((uint)shadow.Color.G << 8) |
                    shadow.Color.B;

        key = new NineSliceShadowKey(
            tlQ,
            trQ,
            brQ,
            blQ,
            blurHalfPx,
            spreadHalfPx,
            argb,
            squircle,
            scaleQuarter);

        spec = new ShadowRenderSpec(
            texSidePx,
            texSidePx,
            padDip,
            logicalSideDip,
            logicalSideDip,
            qRasterScale,
            shapeSide,
            shapeSide,
            new MacCornerRadius(qTl, qTr, qBr, qBl),
            qSigma,
            qSpread,
            new SKColor(shadow.Color.R, shadow.Color.G, shadow.Color.B, shadow.Color.A),
            squircle);

        centerSlice = new SKRectI(centerLeftPx, centerLeftPx, centerRightPx, centerRightPx);
        ninePatchInset = new SKRect(padDip, padDip, padDip, padDip);
        return true;
    }

    private static bool TrySanitizeNineSliceCorner(float value, out float sanitized)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value > MaxNineSliceCornerDip)
        {
            sanitized = 0f;
            return false;
        }

        sanitized = value <= 0f ? 0f : value;
        return true;
    }

    private static int QuantizeHalfPx(float value) =>
        value <= GeometryEpsilon
            ? 0
            : Math.Max(0, (int)Math.Round(value * HalfPxScale, MidpointRounding.AwayFromZero));

    private static void PromoteToMostRecentLocked(LinkedList<ShadowEntry> lruList, LinkedListNode<ShadowEntry> node)
    {
        if (!ReferenceEquals(lruList.First, node))
        {
            lruList.Remove(node);
            lruList.AddFirst(node);
        }
    }

    private static LinkedListNode<ShadowEntry> SelectEvictionVictimLocked(
        LinkedList<ShadowEntry> lruList,
        LinkedListNode<ShadowEntry> pinnedNode)
    {
        LinkedListNode<ShadowEntry>? candidate = lruList.Last;
        while (candidate is not null && !ReferenceEquals(candidate, pinnedNode))
        {
            if (candidate.Value.ActiveLeases == 0)
            {
                return candidate;
            }

            candidate = candidate.Previous;
        }

        return lruList.Last!;
    }

    private static SKImage? MarkEntryEvictedLocked(ShadowEntry entry)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            return entry.Image;
        }

        return null;
    }

    private static void DisposeImages(List<SKImage>? images)
    {
        if (images is null)
        {
            return;
        }

        for (int i = 0; i < images.Count; i++)
        {
            images[i].Dispose();
        }
    }

    private void ThrowIfDisposedLocked()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(SkiaShadowBitmapCache));
        }
    }

    /// <summary>
    /// Zero-allocation reference-counted lease guarding a cached shadow <see cref="SKImage"/>
    /// against concurrent LRU eviction or dynamic DPI cache invalidation.
    /// </summary>
    public readonly struct ShadowBitmapLease : IDisposable
    {
        private readonly SkiaShadowBitmapCache? _owner;
        private readonly ShadowEntry? _entry;

        internal ShadowBitmapLease(SkiaShadowBitmapCache owner, ShadowEntry entry)
        {
            _owner = owner;
            _entry = entry;
        }

        /// <summary>Gets a value indicating whether this lease holds a valid cached shadow bitmap.</summary>
        public bool IsValid => _entry is not null;

        /// <summary>Gets the borrowed read-only shadow <see cref="SKImage"/>. Callers MUST NOT dispose it.</summary>
        public SKImage? Image => _entry?.Image;

        /// <summary>Gets the uniform logical outer blur padding (in DIPs) baked around the shadow shape.</summary>
        public float PaddingDip => _entry?.PaddingDip ?? 0f;

        /// <summary>Gets the quantized HiDPI rasterization scale factor used to render <see cref="Image"/>.</summary>
        public float RasterScale => _entry?.RasterScale ?? 1f;

        /// <summary>Gets the pixel-space source rectangle within <see cref="Image"/>.</summary>
        public SKRect SourceRect => _entry is not null ? _entry.SourceRect : SKRect.Empty;

        /// <summary>Releases the active lease back to the owning <see cref="SkiaShadowBitmapCache"/>.</summary>
        public void Dispose()
        {
            if (_owner is not null && _entry is not null)
            {
                _owner.ReleaseLease(_entry);
            }
        }
    }

    private readonly struct ShadowRenderSpec
    {
        public ShadowRenderSpec(
            int textureWidthPx,
            int textureHeightPx,
            int paddingDip,
            int logicalWidthDip,
            int logicalHeightDip,
            float rasterScale,
            float shapeWidth,
            float shapeHeight,
            MacCornerRadius radius,
            float sigma,
            float spread,
            SKColor color,
            bool squircle)
        {
            TextureWidthPx = textureWidthPx;
            TextureHeightPx = textureHeightPx;
            PaddingDip = paddingDip;
            LogicalWidthDip = logicalWidthDip;
            LogicalHeightDip = logicalHeightDip;
            RasterScale = rasterScale;
            ShapeWidth = shapeWidth;
            ShapeHeight = shapeHeight;
            Radius = radius;
            Sigma = sigma;
            Spread = spread;
            Color = color;
            Squircle = squircle;
        }

        public int TextureWidthPx { get; }
        public int TextureHeightPx { get; }
        public int PaddingDip { get; }
        public int LogicalWidthDip { get; }
        public int LogicalHeightDip { get; }
        public float RasterScale { get; }
        public float ShapeWidth { get; }
        public float ShapeHeight { get; }
        public MacCornerRadius Radius { get; }
        public float Sigma { get; }
        public float Spread { get; }
        public SKColor Color { get; }
        public bool Squircle { get; }
    }

    internal readonly struct ShadowCacheKey : IEquatable<ShadowCacheKey>
    {
        public ShadowCacheKey(
            int widthBucket,
            int heightBucket,
            int tlQ,
            int trQ,
            int brQ,
            int blQ,
            int sigmaHalfPx,
            int spreadHalfPx,
            uint argbColor,
            bool squircle,
            int rasterScaleQuarter)
        {
            WidthBucket = widthBucket;
            HeightBucket = heightBucket;
            TlQ = tlQ;
            TrQ = trQ;
            BrQ = brQ;
            BlQ = blQ;
            SigmaHalfPx = sigmaHalfPx;
            SpreadHalfPx = spreadHalfPx;
            ArgbColor = argbColor;
            Squircle = squircle;
            RasterScaleQuarter = rasterScaleQuarter;
        }

        public int WidthBucket { get; }
        public int HeightBucket { get; }
        public int TlQ { get; }
        public int TrQ { get; }
        public int BrQ { get; }
        public int BlQ { get; }
        public int SigmaHalfPx { get; }
        public int SpreadHalfPx { get; }
        public uint ArgbColor { get; }
        public bool Squircle { get; }
        public int RasterScaleQuarter { get; }

        public bool Equals(ShadowCacheKey other) =>
            WidthBucket == other.WidthBucket &&
            HeightBucket == other.HeightBucket &&
            TlQ == other.TlQ &&
            TrQ == other.TrQ &&
            BrQ == other.BrQ &&
            BlQ == other.BlQ &&
            SigmaHalfPx == other.SigmaHalfPx &&
            SpreadHalfPx == other.SpreadHalfPx &&
            ArgbColor == other.ArgbColor &&
            Squircle == other.Squircle &&
            RasterScaleQuarter == other.RasterScaleQuarter;

        public override bool Equals(object? obj) => obj is ShadowCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + WidthBucket;
                hash = (hash * 31) + HeightBucket;
                hash = (hash * 31) + TlQ;
                hash = (hash * 31) + TrQ;
                hash = (hash * 31) + BrQ;
                hash = (hash * 31) + BlQ;
                hash = (hash * 31) + SigmaHalfPx;
                hash = (hash * 31) + SpreadHalfPx;
                hash = (hash * 31) + (int)ArgbColor;
                hash = (hash * 31) + (Squircle ? 1 : 0);
                hash = (hash * 31) + RasterScaleQuarter;
                return hash;
            }
        }
    }

    internal readonly struct NineSliceShadowKey : IEquatable<NineSliceShadowKey>
    {
        public NineSliceShadowKey(
            int tlQ,
            int trQ,
            int brQ,
            int blQ,
            int blurHalfPx,
            int spreadHalfPx,
            uint argbColor,
            bool squircle,
            int rasterScaleQuarter)
        {
            TlQ = tlQ;
            TrQ = trQ;
            BrQ = brQ;
            BlQ = blQ;
            BlurHalfPx = blurHalfPx;
            SpreadHalfPx = spreadHalfPx;
            ArgbColor = argbColor;
            Squircle = squircle;
            RasterScaleQuarter = rasterScaleQuarter;
        }

        public int TlQ { get; }
        public int TrQ { get; }
        public int BrQ { get; }
        public int BlQ { get; }
        public int BlurHalfPx { get; }
        public int SpreadHalfPx { get; }
        public uint ArgbColor { get; }
        public bool Squircle { get; }
        public int RasterScaleQuarter { get; }

        public bool Equals(NineSliceShadowKey other) =>
            TlQ == other.TlQ &&
            TrQ == other.TrQ &&
            BrQ == other.BrQ &&
            BlQ == other.BlQ &&
            BlurHalfPx == other.BlurHalfPx &&
            SpreadHalfPx == other.SpreadHalfPx &&
            ArgbColor == other.ArgbColor &&
            Squircle == other.Squircle &&
            RasterScaleQuarter == other.RasterScaleQuarter;

        public override bool Equals(object? obj) => obj is NineSliceShadowKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + TlQ;
                hash = (hash * 31) + TrQ;
                hash = (hash * 31) + BrQ;
                hash = (hash * 31) + BlQ;
                hash = (hash * 31) + BlurHalfPx;
                hash = (hash * 31) + SpreadHalfPx;
                hash = (hash * 31) + (int)ArgbColor;
                hash = (hash * 31) + (Squircle ? 1 : 0);
                hash = (hash * 31) + RasterScaleQuarter;
                return hash;
            }
        }
    }

    internal sealed class ShadowEntry
    {
        public ShadowEntry(
            ShadowCacheKey key,
            SKImage image,
            float paddingDip,
            float rasterScale,
            SKRect sourceRect,
            long byteSize)
        {
            Key = key;
            Image = image;
            PaddingDip = paddingDip;
            RasterScale = rasterScale;
            SourceRect = sourceRect;
            ByteSize = byteSize;
        }

        public ShadowEntry(
            NineSliceShadowKey nineSliceKey,
            SKImage image,
            float paddingDip,
            float rasterScale,
            SKRect sourceRect,
            long byteSize,
            SKRectI centerSlice,
            SKRect ninePatchInset)
        {
            NineSliceKey = nineSliceKey;
            Image = image;
            PaddingDip = paddingDip;
            RasterScale = rasterScale;
            SourceRect = sourceRect;
            ByteSize = byteSize;
            CenterSlice = centerSlice;
            NinePatchInset = ninePatchInset;
        }

        public ShadowCacheKey Key { get; }
        public NineSliceShadowKey NineSliceKey { get; }
        public SKImage Image { get; }
        public float PaddingDip { get; }
        public float RasterScale { get; }
        public SKRect SourceRect { get; }
        public long ByteSize { get; }
        public SKRectI CenterSlice { get; }
        public SKRect NinePatchInset { get; }
        public int ActiveLeases { get; set; }
        public bool Evicted { get; set; }
        public bool Disposed { get; set; }
    }
}

/// <summary>
/// Thread-safe, bounded LRU cache of configured <see cref="SKFont"/> instances paired with
/// precomputed <see cref="SKFontMetrics"/> structs to eliminate repeated native font creation
/// and <see cref="SKFont.Metrics"/> P/Invoke overhead across text layout and rendering.
/// </summary>
public sealed class SkiaFontCache : IDisposable
{
    /// <summary>
    /// Default maximum number of cached <see cref="SKFont"/> entries retained before LRU eviction occurs.
    /// </summary>
    public const int DefaultMaxEntries = 256;

    private const float SizeQuantizationScale = 100f;
    private const float SizeQuantizationStep = 0.01f;
    private const float MaxQuantizableFontSize = 16384f;

    private readonly object _sync = new();
    private readonly Dictionary<FontCacheKey, LinkedListNode<FontEntry>> _entries = new();
    private readonly LinkedList<FontEntry> _lruList = new();
    private readonly int _maxEntries;
    private readonly bool _isSharedInstance;
    private long _cacheHits;
    private long _cacheMisses;
    private bool _disposed;

    /// <summary>
    /// Gets the process-wide shared <see cref="SkiaFontCache"/> instance.
    /// </summary>
    public static SkiaFontCache Shared { get; } = new(DefaultMaxEntries, isSharedInstance: true);

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaFontCache"/> with the specified capacity bound.
    /// </summary>
    /// <param name="maxEntries">Maximum number of cached <see cref="SKFont"/> instances retained before LRU eviction occurs (must be at least 1).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxEntries"/> is less than 1.</exception>
    public SkiaFontCache(int maxEntries = DefaultMaxEntries)
        : this(maxEntries, isSharedInstance: false)
    {
    }

    private SkiaFontCache(int maxEntries, bool isSharedInstance)
    {
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), "Maximum cache entries must be at least 1.");
        }

        _maxEntries = maxEntries;
        _isSharedInstance = isSharedInstance;
    }

    /// <summary>
    /// Gets the maximum number of <see cref="SKFont"/> instances retained before LRU eviction occurs.
    /// </summary>
    public int MaxEntries => _maxEntries;

    /// <summary>
    /// Gets the number of <see cref="SKFont"/> instances currently stored in the cache.
    /// </summary>
    public int EntryCount
    {
        get
        {
            lock (_sync)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the cumulative number of font cache hits.
    /// </summary>
    public long CacheHits => Interlocked.Read(ref _cacheHits);

    /// <summary>
    /// Gets the cumulative number of font cache misses.
    /// </summary>
    public long CacheMisses => Interlocked.Read(ref _cacheMisses);

    /// <summary>
    /// Returns the precomputed <see cref="SKFontMetrics"/> value struct for the requested font configuration
    /// with zero managed heap allocation on cache hit.
    /// </summary>
    /// <param name="typeface">Target typeface (falls back to <see cref="SKTypeface.Default"/> if <see langword="null"/> or disposed).</param>
    /// <param name="fontSize">Logical font size in DIPs; non-positive or non-finite values fall back to <c>13</c> DIPs, and very large values are clamped to <c>16384</c> DIPs.</param>
    /// <param name="subpixel">Whether subpixel glyph positioning is enabled.</param>
    /// <param name="edging">Skia glyph edging mode.</param>
    /// <param name="hinting">Skia glyph hinting level.</param>
    /// <param name="baselineSnap">Whether baselines snap to integer pixel boundaries.</param>
    /// <returns>The precomputed <see cref="SKFontMetrics"/> for the resolved font configuration.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public SKFontMetrics GetMetrics(
        SKTypeface typeface,
        float fontSize,
        bool subpixel = true,
        SKFontEdging edging = SKFontEdging.SubpixelAntialias,
        SKFontHinting hinting = SKFontHinting.Normal,
        bool baselineSnap = true)
    {
        using FontLease lease = Acquire(typeface, fontSize, subpixel, edging, hinting, baselineSnap);
        return lease.Metrics;
    }

    /// <summary>
    /// Executes <paramref name="action"/> with a lease-protected cached <see cref="SKFont"/> and its
    /// precomputed <see cref="SKFontMetrics"/>. Callers MUST NOT mutate or dispose the supplied font.
    /// </summary>
    /// <param name="typeface">Target typeface (falls back to <see cref="SKTypeface.Default"/> if <see langword="null"/> or disposed).</param>
    /// <param name="fontSize">Logical font size in DIPs; non-positive or non-finite values fall back to <c>13</c> DIPs, and very large values are clamped to <c>16384</c> DIPs.</param>
    /// <param name="action">Callback invoked with the borrowed <see cref="SKFont"/> and its precomputed <see cref="SKFontMetrics"/>.</param>
    /// <param name="subpixel">Whether subpixel glyph positioning is enabled.</param>
    /// <param name="edging">Skia glyph edging mode.</param>
    /// <param name="hinting">Skia glyph hinting level.</param>
    /// <param name="baselineSnap">Whether baselines snap to integer pixel boundaries.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="action"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public void WithFont(
        SKTypeface typeface,
        float fontSize,
        Action<SKFont, SKFontMetrics> action,
        bool subpixel = true,
        SKFontEdging edging = SKFontEdging.SubpixelAntialias,
        SKFontHinting hinting = SKFontHinting.Normal,
        bool baselineSnap = true)
    {
        if (action is null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        using FontLease lease = Acquire(typeface, fontSize, subpixel, edging, hinting, baselineSnap);
        action(lease.Font, lease.Metrics);
    }

    /// <summary>
    /// Executes <paramref name="func"/> with a lease-protected cached <see cref="SKFont"/> and its
    /// precomputed <see cref="SKFontMetrics"/>, returning the computed value.
    /// Callers MUST NOT mutate or dispose the supplied font.
    /// </summary>
    /// <typeparam name="TResult">Return type computed by <paramref name="func"/>.</typeparam>
    /// <param name="typeface">Target typeface (falls back to <see cref="SKTypeface.Default"/> if <see langword="null"/> or disposed).</param>
    /// <param name="fontSize">Logical font size in DIPs; non-positive or non-finite values fall back to <c>13</c> DIPs, and very large values are clamped to <c>16384</c> DIPs.</param>
    /// <param name="func">Callback invoked with the borrowed <see cref="SKFont"/> and its precomputed <see cref="SKFontMetrics"/>.</param>
    /// <param name="subpixel">Whether subpixel glyph positioning is enabled.</param>
    /// <param name="edging">Skia glyph edging mode.</param>
    /// <param name="hinting">Skia glyph hinting level.</param>
    /// <param name="baselineSnap">Whether baselines snap to integer pixel boundaries.</param>
    /// <returns>The value returned by <paramref name="func"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public TResult WithFont<TResult>(
        SKTypeface typeface,
        float fontSize,
        Func<SKFont, SKFontMetrics, TResult> func,
        bool subpixel = true,
        SKFontEdging edging = SKFontEdging.SubpixelAntialias,
        SKFontHinting hinting = SKFontHinting.Normal,
        bool baselineSnap = true)
    {
        if (func is null)
        {
            throw new ArgumentNullException(nameof(func));
        }

        using FontLease lease = Acquire(typeface, fontSize, subpixel, edging, hinting, baselineSnap);
        return func(lease.Font, lease.Metrics);
    }

    /// <summary>
    /// Acquires a zero-allocation reference-counted <see cref="FontLease"/> for a cached <see cref="SKFont"/>
    /// and its precomputed <see cref="SKFontMetrics"/>. Dispose the returned lease when finished drawing or measuring.
    /// </summary>
    /// <param name="typeface">Target typeface (falls back to <see cref="SKTypeface.Default"/> if <see langword="null"/> or disposed).</param>
    /// <param name="fontSize">Logical font size in DIPs; non-positive or non-finite values fall back to <c>13</c> DIPs, and very large values are clamped to <c>16384</c> DIPs.</param>
    /// <param name="subpixel">Whether subpixel glyph positioning is enabled.</param>
    /// <param name="edging">Skia glyph edging mode.</param>
    /// <param name="hinting">Skia glyph hinting level.</param>
    /// <param name="baselineSnap">Whether baselines snap to integer pixel boundaries.</param>
    /// <returns>An active <see cref="FontLease"/> guarding the cached <see cref="SKFont"/> until disposed.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public FontLease Acquire(
        SKTypeface typeface,
        float fontSize,
        bool subpixel = true,
        SKFontEdging edging = SKFontEdging.SubpixelAntialias,
        SKFontHinting hinting = SKFontHinting.Normal,
        bool baselineSnap = true)
    {
        SKTypeface resolvedTypeface = typeface is not null && typeface.Handle != IntPtr.Zero
            ? typeface
            : SKTypeface.Default;

        float safeSize = fontSize > 0f && !float.IsNaN(fontSize) && !float.IsInfinity(fontSize)
            ? Math.Min(fontSize, MaxQuantizableFontSize)
            : 13f;
        int sizeHundredths = Math.Max(1, (int)Math.Round(safeSize * SizeQuantizationScale, MidpointRounding.AwayFromZero));
        float qSize = sizeHundredths * SizeQuantizationStep;

        IntPtr handle = resolvedTypeface.Handle;
        var key = new FontCacheKey(handle, sizeHundredths, subpixel, edging, hinting, baselineSnap);

        SKFont? staleToDispose = null;

        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_entries.TryGetValue(key, out LinkedListNode<FontEntry>? existingNode))
            {
                if (ReferenceEquals(existingNode.Value.Typeface, resolvedTypeface) &&
                    existingNode.Value.Typeface.Handle == handle)
                {
                    PromoteToMostRecentLocked(existingNode);
                    existingNode.Value.ActiveLeases++;
                    Interlocked.Increment(ref _cacheHits);
                    return new FontLease(this, existingNode.Value);
                }

                // Stale native typeface pointer reused after an ephemeral typeface was disposed.
                _entries.Remove(key);
                _lruList.Remove(existingNode);
                staleToDispose = MarkEntryEvictedLocked(existingNode.Value);
            }
        }

        staleToDispose?.Dispose();
        Interlocked.Increment(ref _cacheMisses);

        // Construct SKFont and snapshot its native SKFontMetrics outside the lock.
        var builtFont = new SKFont(resolvedTypeface, qSize);
        SKFontMetrics metrics;
        try
        {
            builtFont.Edging = edging;
            builtFont.Subpixel = subpixel;
            builtFont.Hinting = hinting;
            builtFont.BaselineSnap = baselineSnap;
            metrics = builtFont.Metrics;
        }
        catch
        {
            builtFont.Dispose();
            throw;
        }

        List<SKFont>? evictedFonts = null;
        SKFont? duplicateToDispose = null;
        FontEntry? resultEntry = null;

        lock (_sync)
        {
            if (_disposed)
            {
                duplicateToDispose = builtFont;
            }
            else if (_entries.TryGetValue(key, out LinkedListNode<FontEntry>? racedNode) &&
                     ReferenceEquals(racedNode.Value.Typeface, resolvedTypeface) &&
                     racedNode.Value.Typeface.Handle == handle)
            {
                duplicateToDispose = builtFont;
                PromoteToMostRecentLocked(racedNode);
                racedNode.Value.ActiveLeases++;
                resultEntry = racedNode.Value;
            }
            else
            {
                if (_entries.TryGetValue(key, out LinkedListNode<FontEntry>? oldNode))
                {
                    _entries.Remove(key);
                    _lruList.Remove(oldNode);
                    SKFont? oldFont = MarkEntryEvictedLocked(oldNode.Value);
                    if (oldFont is not null)
                    {
                        evictedFonts ??= new List<SKFont>();
                        evictedFonts.Add(oldFont);
                    }
                }

                var entry = new FontEntry(key, resolvedTypeface, builtFont, metrics)
                {
                    ActiveLeases = 1
                };
                var node = new LinkedListNode<FontEntry>(entry);
                _lruList.AddFirst(node);
                _entries[key] = node;
                resultEntry = entry;

                while (_entries.Count > _maxEntries && _lruList.Last is not null)
                {
                    LinkedListNode<FontEntry> oldest = _lruList.Last;
                    _lruList.RemoveLast();
                    _entries.Remove(oldest.Value.Key);

                    SKFont? toDispose = MarkEntryEvictedLocked(oldest.Value);
                    if (toDispose is not null)
                    {
                        evictedFonts ??= new List<SKFont>();
                        evictedFonts.Add(toDispose);
                    }
                }
            }
        }

        duplicateToDispose?.Dispose();
        DisposeFonts(evictedFonts);

        if (resultEntry is null)
        {
            throw new ObjectDisposedException(nameof(SkiaFontCache));
        }

        return new FontLease(this, resultEntry);
    }

    [ThreadStatic]
    private static int _suppressLcdDepth;

    internal static bool IsLcdSubpixelSuppressed => _suppressLcdDepth > 0;

    /// <summary>
    /// Temporarily suppresses LCD RGB subpixel text edging on the current thread so transparent
    /// offscreen snapshots render crisp grayscale glyphs with zero ClearType rainbow fringing.
    /// </summary>
    /// <returns>An <see cref="LcdSuppressionScope"/> that restores the prior thread-local suppression state when disposed.</returns>
    public static LcdSuppressionScope SuppressLcdSubpixel() => new LcdSuppressionScope();

    /// <summary>
    /// Scoped guard that restores the previous thread-local LCD subpixel suppression state when disposed.
    /// </summary>
    public struct LcdSuppressionScope : IDisposable
    {
        private bool _active;

        /// <summary>
        /// Enters a new LCD subpixel suppression scope on the current thread.
        /// </summary>
        public LcdSuppressionScope()
        {
            _active = true;
            _suppressLcdDepth++;
        }

        /// <summary>
        /// Exits this LCD subpixel suppression scope once; subsequent calls or disposal of a
        /// default-initialized instance are safe no-ops.
        /// </summary>
        public void Dispose()
        {
            if (!_active)
            {
                return;
            }

            _active = false;
            if (_suppressLcdDepth > 0)
            {
                _suppressLcdDepth--;
            }
        }
    }

    /// <summary>
    /// Acquires a <see cref="FontLease"/> configured according to the current <see cref="MacTextMetrics.TextRenderingMode"/>.
    /// </summary>
    internal FontLease AcquireForCurrentRenderingMode(SKTypeface typeface, float fontSize)
    {
        ResolveFontSettings(MacTextMetrics.TextRenderingMode, out SKFontEdging edging, out SKFontHinting hinting, out bool baselineSnap);
        return Acquire(typeface, fontSize, subpixel: true, edging: edging, hinting: hinting, baselineSnap: baselineSnap);
    }

    internal static void ResolveFontSettings(
        MacTextRenderingMode mode,
        out SKFontEdging edging,
        out SKFontHinting hinting,
        out bool baselineSnap)
    {
        switch (mode)
        {
            case MacTextRenderingMode.ClearTypeGridFit:
                edging = IsLcdSubpixelSuppressed ? SKFontEdging.Antialias : SKFontEdging.SubpixelAntialias;
                hinting = SKFontHinting.Normal;
                baselineSnap = true;
                break;
            case MacTextRenderingMode.SmoothAntiAlias:
                edging = SKFontEdging.Antialias;
                hinting = SKFontHinting.Slight;
                baselineSnap = false;
                break;
            case MacTextRenderingMode.AntiAliasGridFit:
            case MacTextRenderingMode.Auto:
            default:
                // Authentic macOS-style neutral grayscale grid-fit antialiasing: crisp strokes with zero
                // RGB rainbow color fringing across HiDPI, OLED, Liquid Glass, and transparent offscreen surfaces.
                edging = SKFontEdging.Antialias;
                hinting = SKFontHinting.Normal;
                baselineSnap = true;
                break;
        }
    }

    /// <summary>
    /// Evicts and releases all cached <see cref="SKFont"/> instances currently stored in the cache.
    /// </summary>
    public void Clear()
    {
        List<SKFont>? toDispose = null;

        lock (_sync)
        {
            if (_disposed || _entries.Count == 0)
            {
                return;
            }

            toDispose = new List<SKFont>(_entries.Count);
            foreach (FontEntry entry in _lruList)
            {
                SKFont? font = MarkEntryEvictedLocked(entry);
                if (font is not null)
                {
                    toDispose.Add(font);
                }
            }

            _entries.Clear();
            _lruList.Clear();
        }

        DisposeFonts(toDispose);
    }

    /// <summary>
    /// Resets <see cref="CacheHits"/> and <see cref="CacheMisses"/> counters to zero.
    /// </summary>
    public void ResetStatistics()
    {
        Interlocked.Exchange(ref _cacheHits, 0);
        Interlocked.Exchange(ref _cacheMisses, 0);
    }

    /// <summary>
    /// Releases all cached <see cref="SKFont"/> instances owned by this cache.
    /// Calling <see cref="Dispose"/> on <see cref="Shared"/> is a safe no-op.
    /// </summary>
    public void Dispose()
    {
        if (_isSharedInstance)
        {
            return;
        }

        List<SKFont>? toDispose = null;

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_lruList.Count > 0)
            {
                toDispose = new List<SKFont>(_lruList.Count);
                foreach (FontEntry entry in _lruList)
                {
                    SKFont? font = MarkEntryEvictedLocked(entry);
                    if (font is not null)
                    {
                        toDispose.Add(font);
                    }
                }
            }

            _entries.Clear();
            _lruList.Clear();
        }

        DisposeFonts(toDispose);
    }

    private void ReleaseLease(FontEntry entry)
    {
        SKFont? toDispose = null;

        lock (_sync)
        {
            if (entry.ActiveLeases > 0)
            {
                entry.ActiveLeases--;
            }

            if (entry.Evicted && entry.ActiveLeases == 0 && !entry.Disposed)
            {
                entry.Disposed = true;
                toDispose = entry.Font;
            }
        }

        toDispose?.Dispose();
    }

    private void PromoteToMostRecentLocked(LinkedListNode<FontEntry> node)
    {
        if (!ReferenceEquals(_lruList.First, node))
        {
            _lruList.Remove(node);
            _lruList.AddFirst(node);
        }
    }

    private static SKFont? MarkEntryEvictedLocked(FontEntry entry)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            return entry.Font;
        }

        return null;
    }

    private static void DisposeFonts(List<SKFont>? fonts)
    {
        if (fonts is null)
        {
            return;
        }

        for (int i = 0; i < fonts.Count; i++)
        {
            fonts[i].Dispose();
        }
    }

    private void ThrowIfDisposedLocked()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(SkiaFontCache));
        }
    }

    /// <summary>
    /// Zero-allocation reference-counted lease guarding a cached <see cref="SKFont"/> and its
    /// precomputed <see cref="SKFontMetrics"/> against concurrent LRU eviction.
    /// </summary>
    public readonly struct FontLease : IDisposable
    {
        private readonly SkiaFontCache? _owner;
        private readonly FontEntry? _entry;

        internal FontLease(SkiaFontCache owner, FontEntry entry)
        {
            _owner = owner;
            _entry = entry;
        }

        /// <summary>Gets the borrowed read-only <see cref="SKFont"/>. Callers MUST NOT mutate or dispose it.</summary>
        public SKFont Font => _entry?.Font ?? throw new InvalidOperationException("FontLease is empty.");

        /// <summary>Gets the precomputed <see cref="SKFontMetrics"/> for <see cref="Font"/>.</summary>
        public SKFontMetrics Metrics => _entry is not null ? _entry.Metrics : default;

        /// <summary>Releases the active lease back to the owning <see cref="SkiaFontCache"/>.</summary>
        public void Dispose()
        {
            if (_owner is not null && _entry is not null)
            {
                _owner.ReleaseLease(_entry);
            }
        }
    }

    internal readonly struct FontCacheKey : IEquatable<FontCacheKey>
    {
        public FontCacheKey(
            IntPtr typefaceHandle,
            int sizeHundredths,
            bool subpixel,
            SKFontEdging edging,
            SKFontHinting hinting,
            bool baselineSnap)
        {
            TypefaceHandle = typefaceHandle;
            SizeHundredths = sizeHundredths;
            Flags = (byte)((subpixel ? 1 : 0) |
                           (baselineSnap ? 2 : 0) |
                           (((int)edging & 0x3) << 2) |
                           (((int)hinting & 0x3) << 4));
        }

        public IntPtr TypefaceHandle { get; }
        public int SizeHundredths { get; }
        public byte Flags { get; }

        public bool Equals(FontCacheKey other) =>
            TypefaceHandle == other.TypefaceHandle &&
            SizeHundredths == other.SizeHundredths &&
            Flags == other.Flags;

        public override bool Equals(object? obj) => obj is FontCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + TypefaceHandle.GetHashCode();
                hash = (hash * 31) + SizeHundredths;
                hash = (hash * 31) + Flags;
                return hash;
            }
        }
    }

    internal sealed class FontEntry
    {
        public FontEntry(FontCacheKey key, SKTypeface typeface, SKFont font, SKFontMetrics metrics)
        {
            Key = key;
            Typeface = typeface;
            Font = font;
            Metrics = metrics;
        }

        public FontCacheKey Key { get; }
        public SKTypeface Typeface { get; }
        public SKFont Font { get; }
        public SKFontMetrics Metrics { get; }
        public int ActiveLeases { get; set; }
        public bool Evicted { get; set; }
        public bool Disposed { get; set; }
    }
}

/// <summary>
/// Zero-allocation reference-counted lease guarding a cached linear or radial gradient <see cref="SKShader"/>
/// against concurrent LRU eviction or dynamic DPI cache invalidation.
/// </summary>
public readonly struct GradientShaderLease : IDisposable
{
    private readonly SkiaGradientShaderCache? _owner;
    private readonly SkiaGradientShaderCache.ShaderEntry? _entry;

    internal GradientShaderLease(SkiaGradientShaderCache owner, SkiaGradientShaderCache.ShaderEntry entry)
    {
        _owner = owner;
        _entry = entry;
    }

    /// <summary>Gets a value indicating whether this lease holds a valid cached <see cref="SKShader"/>.</summary>
    public bool IsValid => _entry is not null;

    /// <summary>Gets the borrowed read-only gradient <see cref="SKShader"/>. Callers MUST NOT dispose it.</summary>
    public SKShader? Shader => _entry?.Shader;

    /// <summary>Releases the active lease back to the owning <see cref="SkiaGradientShaderCache"/>.</summary>
    public void Dispose()
    {
        if (_owner is not null && _entry is not null)
        {
            _owner.ReleaseLease(_entry);
        }
    }
}

/// <summary>
/// Thread-safe, bounded LRU cache of linear and radial gradient <see cref="SKShader"/> instances
/// keyed by quantized bounds (0.5 DIP), normalized gradient geometry (0.001 step), and value-equatable
/// canonical gradient stops. Active leases are reference-counted and unleased LRU evictions use a
/// deferred-retirement grace queue matching <see cref="SkiaBlurFilterCache"/>.
/// </summary>
public sealed class SkiaGradientShaderCache : IDisposable
{
    /// <summary>
    /// Default maximum number of cached gradient <see cref="SKShader"/> instances retained before LRU eviction.
    /// </summary>
    public const int DefaultMaxEntries = 256;

    private const long DeferredRetirementGraceMs = 2000;
    private const int HitDrainCheckInterval = 64;
    private static readonly long DeferredRetirementGraceTicks =
        Math.Max(1L, (Stopwatch.Frequency * DeferredRetirementGraceMs) / 1000L);

    private const byte GradientKindLinear = 0;
    private const byte GradientKindRadial = 1;

    private const float BoundsQuantizationScale = 2f;
    private const float BoundsQuantizationStep = 0.5f;
    private const float MaxQuantizableBoundCoord = 500_000_000f;

    private const float PointQuantizationScale = 1000f;
    private const float PointQuantizationStep = 0.001f;
    private const float MaxQuantizablePointCoord = 1_000_000f;

    private const float StopOffsetQuantizationScale = 10000f;
    private const int StopOffsetQuantizationScaleInt = 10000;
    private const float StopOffsetQuantizationStep = 0.0001f;
    private const float GeometryEpsilon = 0.001f;

    private readonly object _sync = new();
    private readonly Dictionary<GradientCacheKey, LinkedListNode<ShaderEntry>> _entries = new();
    private readonly LinkedList<ShaderEntry> _lruList = new();
    private readonly Queue<RetiredShader> _retiredShaders = new();
    private readonly int _maxEntries;
    private readonly bool _isSharedInstance;
    private int _retiredCount;
    private int _hitsSinceLastDrain;
    private long _hitCount;
    private long _missCount;
    private bool _disposed;

    /// <summary>
    /// Gets the process-wide shared <see cref="SkiaGradientShaderCache"/> instance.
    /// </summary>
    public static SkiaGradientShaderCache Shared { get; } = new(DefaultMaxEntries, isSharedInstance: true);

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaGradientShaderCache"/> with the specified capacity bound.
    /// </summary>
    /// <param name="maxEntries">Maximum number of cached gradient shaders retained before LRU eviction occurs (must be at least 1).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxEntries"/> is less than 1.</exception>
    public SkiaGradientShaderCache(int maxEntries = DefaultMaxEntries)
        : this(maxEntries, isSharedInstance: false)
    {
    }

    private SkiaGradientShaderCache(int maxEntries, bool isSharedInstance)
    {
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), "Maximum cache entries must be at least 1.");
        }

        _maxEntries = maxEntries;
        _isSharedInstance = isSharedInstance;
    }

    /// <summary>
    /// Gets the maximum number of cached gradient shaders retained before LRU eviction occurs.
    /// </summary>
    public int MaxEntries => _maxEntries;

    /// <summary>
    /// Gets the number of gradient shaders currently stored in the cache.
    /// </summary>
    public int Count
    {
        get
        {
            lock (_sync)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the cumulative number of gradient shader cache hits.
    /// </summary>
    public long HitCount => Interlocked.Read(ref _hitCount);

    /// <summary>
    /// Gets the cumulative number of gradient shader cache misses.
    /// </summary>
    public long MissCount => Interlocked.Read(ref _missCount);

    /// <summary>
    /// Gets the number of evicted unleased gradient shaders currently awaiting deferred disposal.
    /// </summary>
    public int DeferredRetirementCount
    {
        get
        {
            lock (_sync)
            {
                return _retiredShaders.Count;
            }
        }
    }

    /// <summary>
    /// Acquires a lease-protected cached linear gradient <see cref="SKShader"/> for the specified
    /// <paramref name="bounds"/> and <paramref name="brush"/>.
    /// </summary>
    /// <param name="bounds">Target paint bounds in DIPs used to map normalized gradient endpoints.</param>
    /// <param name="brush">Linear gradient brush defining normalized start/end points and color stops.</param>
    /// <param name="lease">When this method returns <see langword="true"/>, receives the active <see cref="GradientShaderLease"/>; otherwise receives <see langword="default"/>.</param>
    /// <returns>
    /// <see langword="true"/> if a cached linear gradient shader was acquired; <see langword="false"/> if
    /// <paramref name="brush"/> is <see langword="null"/>, has fewer than 2 stops, has invalid bounds/coordinates,
    /// or produces a degenerate zero-length gradient.
    /// </returns>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public bool TryAcquireLinear(MacRect bounds, MacLinearGradientBrush brush, out GradientShaderLease lease)
    {
        if (brush is null ||
            !TryBuildLinearKey(bounds, brush, out GradientCacheKey key))
        {
            lease = default;
            return false;
        }

        ShaderEntry? entry = AcquireOrCreateEntry(key);
        if (entry is null)
        {
            lease = default;
            return false;
        }

        lease = new GradientShaderLease(this, entry);
        return true;
    }

    /// <summary>
    /// Acquires a lease-protected cached radial gradient <see cref="SKShader"/> for the specified
    /// <paramref name="bounds"/> and <paramref name="brush"/>.
    /// </summary>
    /// <param name="bounds">Target paint bounds in DIPs used to map the normalized gradient center and radius.</param>
    /// <param name="brush">Radial gradient brush defining normalized center, radius, and color stops.</param>
    /// <param name="lease">When this method returns <see langword="true"/>, receives the active <see cref="GradientShaderLease"/>; otherwise receives <see langword="default"/>.</param>
    /// <returns>
    /// <see langword="true"/> if a cached radial gradient shader was acquired; <see langword="false"/> if
    /// <paramref name="brush"/> is <see langword="null"/>, has fewer than 2 stops, or has non-positive or invalid
    /// radius or bounds.
    /// </returns>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public bool TryAcquireRadial(MacRect bounds, MacRadialGradientBrush brush, out GradientShaderLease lease)
    {
        if (brush is null ||
            !TryBuildRadialKey(bounds, brush, out GradientCacheKey key))
        {
            lease = default;
            return false;
        }

        ShaderEntry? entry = AcquireOrCreateEntry(key);
        if (entry is null)
        {
            lease = default;
            return false;
        }

        lease = new GradientShaderLease(this, entry);
        return true;
    }

    /// <summary>
    /// Drains and disposes expired deferred-retirement gradient shaders from <see cref="Shared"/>.
    /// </summary>
    public static void TrimExpiredRetirements()
    {
        Shared.TrimExpired();
    }

    /// <summary>
    /// Disposes all evicted unleased gradient shaders in the deferred-retirement queue whose grace
    /// period has elapsed, without disturbing unexpired burst-evicted shaders or active leases.
    /// Uses a lock-free fast path when the retirement queue is empty.
    /// </summary>
    /// <returns>The number of expired retired <see cref="SKShader"/> instances disposed.</returns>
    public int TrimExpired()
    {
        if (Volatile.Read(ref _retiredCount) == 0)
        {
            return 0;
        }

        List<SKShader>? toDispose = null;

        lock (_sync)
        {
            if (_disposed || _retiredShaders.Count == 0)
            {
                return 0;
            }

            _hitsSinceLastDrain = 0;
            DrainExpiredShadersLocked(Stopwatch.GetTimestamp(), ref toDispose);
        }

        DisposeShaders(toDispose);
        return toDispose?.Count ?? 0;
    }

    /// <summary>
    /// Immediately disposes all evicted unleased gradient shaders currently held in the deferred-retirement
    /// queue without evicting active cached entries or disturbing active leases.
    /// </summary>
    /// <returns>The number of retired <see cref="SKShader"/> instances disposed.</returns>
    public int TrimRetired()
    {
        if (Volatile.Read(ref _retiredCount) == 0)
        {
            return 0;
        }

        List<SKShader>? toDispose = null;

        lock (_sync)
        {
            if (_disposed || _retiredShaders.Count == 0)
            {
                return 0;
            }

            DrainAllRetiredLocked(ref toDispose);
        }

        DisposeShaders(toDispose);
        return toDispose?.Count ?? 0;
    }

    /// <summary>
    /// Evicts cached gradient shaders and drains deferred retirements.
    /// Actively leased shaders remain valid until their leases are returned.
    /// </summary>
    public void Clear()
    {
        List<SKShader>? toDispose = null;

        lock (_sync)
        {
            if (_disposed || (_entries.Count == 0 && _retiredShaders.Count == 0))
            {
                return;
            }

            CollectAllForDisposalLocked(ref toDispose);
        }

        DisposeShaders(toDispose);
    }

    /// <summary>
    /// Resets <see cref="HitCount"/> and <see cref="MissCount"/> counters to zero.
    /// </summary>
    public void ResetStatistics()
    {
        Interlocked.Exchange(ref _hitCount, 0);
        Interlocked.Exchange(ref _missCount, 0);
    }

    /// <summary>
    /// Releases all cached gradient shaders owned by this cache.
    /// Calling <see cref="Dispose"/> on <see cref="Shared"/> is a safe no-op.
    /// </summary>
    public void Dispose()
    {
        if (_isSharedInstance)
        {
            return;
        }

        List<SKShader>? toDispose = null;

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CollectAllForDisposalLocked(ref toDispose);
        }

        DisposeShaders(toDispose);
    }

    private ShaderEntry? AcquireOrCreateEntry(GradientCacheKey key)
    {
        List<SKShader>? expiredOnHit = null;
        ShaderEntry? hitEntry = null;

        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_entries.TryGetValue(key, out LinkedListNode<ShaderEntry>? existingNode))
            {
                PromoteToMostRecentLocked(existingNode);
                existingNode.Value.ActiveLeases++;

                if (_retiredShaders.Count > 0 && ++_hitsSinceLastDrain >= HitDrainCheckInterval)
                {
                    _hitsSinceLastDrain = 0;
                    DrainExpiredShadersLocked(Stopwatch.GetTimestamp(), ref expiredOnHit);
                }

                Interlocked.Increment(ref _hitCount);
                hitEntry = existingNode.Value;
            }
        }

        if (hitEntry is not null)
        {
            DisposeShaders(expiredOnHit);
            return hitEntry;
        }

        Interlocked.Increment(ref _missCount);
        SKShader? built = CreateShader(key);
        if (built is null)
        {
            return null;
        }

        List<SKShader>? evicted = null;
        SKShader? duplicateToDispose = null;
        ShaderEntry? resultEntry = null;

        lock (_sync)
        {
            if (_disposed)
            {
                duplicateToDispose = built;
            }
            else if (_entries.TryGetValue(key, out LinkedListNode<ShaderEntry>? racedNode))
            {
                duplicateToDispose = built;
                PromoteToMostRecentLocked(racedNode);
                racedNode.Value.ActiveLeases++;
                resultEntry = racedNode.Value;
            }
            else
            {
                var entry = new ShaderEntry(key, built)
                {
                    ActiveLeases = 1
                };
                var node = new LinkedListNode<ShaderEntry>(entry);
                _lruList.AddFirst(node);
                _entries[key] = node;
                resultEntry = entry;

                long nowTicks = Stopwatch.GetTimestamp();
                while (_entries.Count > _maxEntries && _lruList.Last is not null)
                {
                    LinkedListNode<ShaderEntry> victim = SelectEvictionVictimLocked(node);
                    _lruList.Remove(victim);
                    _entries.Remove(victim.Value.Key);
                    RetireEntryLocked(victim.Value, nowTicks, allowDefer: true, ref evicted);
                }

                DrainExpiredShadersLocked(nowTicks, ref evicted);
            }
        }

        duplicateToDispose?.Dispose();
        DisposeShaders(evicted);

        if (resultEntry is null)
        {
            throw new ObjectDisposedException(nameof(SkiaGradientShaderCache));
        }

        return resultEntry;
    }

    internal void ReleaseLease(ShaderEntry entry)
    {
        SKShader? toDispose = null;

        lock (_sync)
        {
            if (entry.ActiveLeases > 0)
            {
                entry.ActiveLeases--;
            }

            if (entry.Evicted && entry.ActiveLeases == 0 && !entry.Disposed)
            {
                entry.Disposed = true;
                toDispose = entry.Shader;
            }
        }

        toDispose?.Dispose();
    }

    private void CollectAllForDisposalLocked(ref List<SKShader>? toDispose)
    {
        long nowTicks = Stopwatch.GetTimestamp();

        if (_lruList.Count > 0)
        {
            foreach (ShaderEntry entry in _lruList)
            {
                RetireEntryLocked(entry, nowTicks, allowDefer: false, ref toDispose);
            }

            _entries.Clear();
            _lruList.Clear();
        }

        DrainAllRetiredLocked(ref toDispose);
    }

    private void RetireEntryLocked(
        ShaderEntry entry,
        long nowTicks,
        bool allowDefer,
        ref List<SKShader>? toDispose)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            if (allowDefer && !_disposed)
            {
                EnqueueRetiredShaderLocked(entry.Shader, nowTicks, ref toDispose);
            }
            else
            {
                toDispose ??= new List<SKShader>();
                toDispose.Add(entry.Shader);
            }
        }
    }

    private LinkedListNode<ShaderEntry> SelectEvictionVictimLocked(LinkedListNode<ShaderEntry> pinnedNode)
    {
        LinkedListNode<ShaderEntry>? candidate = _lruList.Last;
        while (candidate is not null && !ReferenceEquals(candidate, pinnedNode))
        {
            if (candidate.Value.ActiveLeases == 0)
            {
                return candidate;
            }

            candidate = candidate.Previous;
        }

        return _lruList.Last!;
    }

    private void PromoteToMostRecentLocked(LinkedListNode<ShaderEntry> node)
    {
        if (!ReferenceEquals(_lruList.First, node))
        {
            _lruList.Remove(node);
            _lruList.AddFirst(node);
        }
    }

    private void EnqueueRetiredShaderLocked(SKShader shader, long nowTicks, ref List<SKShader>? toDispose)
    {
        _retiredShaders.Enqueue(new RetiredShader(shader, nowTicks));
        DrainExpiredShadersLocked(nowTicks, ref toDispose);
    }

    private void DrainExpiredShadersLocked(long nowTicks, ref List<SKShader>? toDispose)
    {
        while (_retiredShaders.Count > 0 &&
               (nowTicks - _retiredShaders.Peek().RetiredAtTicks) >= DeferredRetirementGraceTicks)
        {
            RetiredShader retired = _retiredShaders.Dequeue();
            toDispose ??= new List<SKShader>();
            toDispose.Add(retired.Shader);
        }

        Volatile.Write(ref _retiredCount, _retiredShaders.Count);
    }

    private void DrainAllRetiredLocked(ref List<SKShader>? toDispose)
    {
        while (_retiredShaders.Count > 0)
        {
            RetiredShader retired = _retiredShaders.Dequeue();
            toDispose ??= new List<SKShader>();
            toDispose.Add(retired.Shader);
        }

        _hitsSinceLastDrain = 0;
        Volatile.Write(ref _retiredCount, 0);
    }

    private static void DisposeShaders(List<SKShader>? shaders)
    {
        if (shaders is null)
        {
            return;
        }

        for (int i = 0; i < shaders.Count; i++)
        {
            shaders[i].Dispose();
        }
    }

    private void ThrowIfDisposedLocked()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(SkiaGradientShaderCache));
        }
    }

    private static bool TryBuildLinearKey(MacRect bounds, MacLinearGradientBrush brush, out GradientCacheKey key)
    {
        key = default;

        IReadOnlyList<MacGradientStop>? stops = brush.Stops;
        if (stops is null || stops.Count < 2)
        {
            return false;
        }

        if (!TryQuantizeBounds(bounds, out int xQ, out int yQ, out int wQ, out int hQ) ||
            !TryQuantizePointCoord(brush.StartPoint.X, out int sxQ) ||
            !TryQuantizePointCoord(brush.StartPoint.Y, out int syQ) ||
            !TryQuantizePointCoord(brush.EndPoint.X, out int exQ) ||
            !TryQuantizePointCoord(brush.EndPoint.Y, out int eyQ))
        {
            return false;
        }

        float qW = wQ * BoundsQuantizationStep;
        float qH = hQ * BoundsQuantizationStep;
        float dx = ((exQ - sxQ) * PointQuantizationStep) * qW;
        float dy = ((eyQ - syQ) * PointQuantizationStep) * qH;
        if (Math.Abs(dx) < GeometryEpsilon && Math.Abs(dy) < GeometryEpsilon)
        {
            return false;
        }

        key = CreateKeyWithStops(
            GradientKindLinear,
            xQ,
            yQ,
            wQ,
            hQ,
            sxQ,
            syQ,
            exQ,
            eyQ,
            stops);
        return true;
    }

    private static bool TryBuildRadialKey(MacRect bounds, MacRadialGradientBrush brush, out GradientCacheKey key)
    {
        key = default;

        IReadOnlyList<MacGradientStop>? stops = brush.Stops;
        if (stops is null || stops.Count < 2)
        {
            return false;
        }

        if (float.IsNaN(brush.Radius) ||
            float.IsInfinity(brush.Radius) ||
            brush.Radius <= GeometryEpsilon)
        {
            return false;
        }

        if (!TryQuantizeBounds(bounds, out int xQ, out int yQ, out int wQ, out int hQ) ||
            !TryQuantizePointCoord(brush.Center.X, out int cxQ) ||
            !TryQuantizePointCoord(brush.Center.Y, out int cyQ) ||
            !TryQuantizePointCoord(brush.Radius, out int radiusQ))
        {
            return false;
        }

        if (radiusQ <= 0)
        {
            radiusQ = 1;
        }

        key = CreateKeyWithStops(
            GradientKindRadial,
            xQ,
            yQ,
            wQ,
            hQ,
            cxQ,
            cyQ,
            radiusQ,
            p2yQ: 0,
            stops);
        return true;
    }

    private static bool TryQuantizeBounds(
        MacRect bounds,
        out int xQ,
        out int yQ,
        out int wQ,
        out int hQ)
    {
        xQ = 0;
        yQ = 0;
        wQ = 0;
        hQ = 0;

        float x = bounds.X;
        float y = bounds.Y;
        float w = bounds.Width;
        float h = bounds.Height;

        if (float.IsNaN(x) || float.IsInfinity(x) || Math.Abs(x) > MaxQuantizableBoundCoord ||
            float.IsNaN(y) || float.IsInfinity(y) || Math.Abs(y) > MaxQuantizableBoundCoord ||
            float.IsNaN(w) || float.IsInfinity(w) || w <= GeometryEpsilon || w > MaxQuantizableBoundCoord ||
            float.IsNaN(h) || float.IsInfinity(h) || h <= GeometryEpsilon || h > MaxQuantizableBoundCoord)
        {
            return false;
        }

        xQ = (int)Math.Round(x * BoundsQuantizationScale, MidpointRounding.AwayFromZero);
        yQ = (int)Math.Round(y * BoundsQuantizationScale, MidpointRounding.AwayFromZero);
        wQ = Math.Max(1, (int)Math.Round(w * BoundsQuantizationScale, MidpointRounding.AwayFromZero));
        hQ = Math.Max(1, (int)Math.Round(h * BoundsQuantizationScale, MidpointRounding.AwayFromZero));
        return true;
    }

    private static bool TryQuantizePointCoord(float value, out int quantized)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || Math.Abs(value) > MaxQuantizablePointCoord)
        {
            quantized = 0;
            return false;
        }

        quantized = (int)Math.Round(value * PointQuantizationScale, MidpointRounding.AwayFromZero);
        return true;
    }

    private static GradientCacheKey CreateKeyWithStops(
        byte kind,
        int xQ,
        int yQ,
        int wQ,
        int hQ,
        int p1xQ,
        int p1yQ,
        int p2xQ,
        int p2yQ,
        IReadOnlyList<MacGradientStop> stops)
    {
        int count = stops.Count;
        QuantizedStop s0;
        QuantizedStop s1;
        QuantizedStop s2 = default;
        QuantizedStop s3 = default;
        QuantizedStop[]? extra = null;

        if (count == 2)
        {
            s0 = CreateQuantizedStop(stops[0]);
            s1 = CreateQuantizedStop(stops[1]);
            if (s1.OffsetQ < s0.OffsetQ)
            {
                (s0, s1) = (s1, s0);
            }
        }
        else if (count == 3)
        {
            s0 = CreateQuantizedStop(stops[0]);
            s1 = CreateQuantizedStop(stops[1]);
            s2 = CreateQuantizedStop(stops[2]);

            if (s1.OffsetQ < s0.OffsetQ)
            {
                (s0, s1) = (s1, s0);
            }

            if (s2.OffsetQ < s1.OffsetQ)
            {
                (s1, s2) = (s2, s1);
                if (s1.OffsetQ < s0.OffsetQ)
                {
                    (s0, s1) = (s1, s0);
                }
            }
        }
        else if (count == 4)
        {
            s0 = CreateQuantizedStop(stops[0]);
            s1 = CreateQuantizedStop(stops[1]);
            s2 = CreateQuantizedStop(stops[2]);
            s3 = CreateQuantizedStop(stops[3]);

            if (s1.OffsetQ < s0.OffsetQ)
            {
                (s0, s1) = (s1, s0);
            }

            if (s2.OffsetQ < s1.OffsetQ)
            {
                (s1, s2) = (s2, s1);
                if (s1.OffsetQ < s0.OffsetQ)
                {
                    (s0, s1) = (s1, s0);
                }
            }

            if (s3.OffsetQ < s2.OffsetQ)
            {
                (s2, s3) = (s3, s2);
                if (s2.OffsetQ < s1.OffsetQ)
                {
                    (s1, s2) = (s2, s1);
                    if (s1.OffsetQ < s0.OffsetQ)
                    {
                        (s0, s1) = (s1, s0);
                    }
                }
            }
        }
        else
        {
            var all = new QuantizedStop[count];
            bool sorted = true;
            for (int i = 0; i < count; i++)
            {
                all[i] = CreateQuantizedStop(stops[i]);
                if (i > 0 && all[i].OffsetQ < all[i - 1].OffsetQ)
                {
                    sorted = false;
                }
            }

            if (!sorted)
            {
                // Stable insertion sort preserves exact order for duplicate hard-edge stop offsets.
                for (int i = 1; i < count; i++)
                {
                    QuantizedStop current = all[i];
                    int j = i - 1;
                    while (j >= 0 && all[j].OffsetQ > current.OffsetQ)
                    {
                        all[j + 1] = all[j];
                        j--;
                    }

                    all[j + 1] = current;
                }
            }

            s0 = all[0];
            s1 = all[1];
            s2 = all[2];
            s3 = all[3];
            int extraCount = count - 4;
            extra = new QuantizedStop[extraCount];
            Array.Copy(all, 4, extra, 0, extraCount);
        }

        return new GradientCacheKey(kind, xQ, yQ, wQ, hQ, p1xQ, p1yQ, p2xQ, p2yQ, count, s0, s1, s2, s3, extra);
    }

    private static QuantizedStop CreateQuantizedStop(MacGradientStop stop)
    {
        float rawOffset = stop.Offset;
        float clamped = float.IsNaN(rawOffset) ? 0f : MathHelper.Clamp(rawOffset, 0f, 1f);
        int offsetQ = MathHelper.Clamp(
            (int)Math.Round(clamped * StopOffsetQuantizationScale, MidpointRounding.AwayFromZero),
            0,
            StopOffsetQuantizationScaleInt);
        return new QuantizedStop(offsetQ, stop.Color.ToUInt32());
    }

    private static SKShader? CreateShader(GradientCacheKey key)
    {
        int count = key.StopCount;
        var colors = new SKColor[count];
        var positions = new float[count];

        colors[0] = ArgbToSKColor(key.Stop0.Argb);
        positions[0] = key.Stop0.OffsetQ * StopOffsetQuantizationStep;
        colors[1] = ArgbToSKColor(key.Stop1.Argb);
        positions[1] = key.Stop1.OffsetQ * StopOffsetQuantizationStep;

        if (count > 2)
        {
            colors[2] = ArgbToSKColor(key.Stop2.Argb);
            positions[2] = key.Stop2.OffsetQ * StopOffsetQuantizationStep;
        }

        if (count > 3)
        {
            colors[3] = ArgbToSKColor(key.Stop3.Argb);
            positions[3] = key.Stop3.OffsetQ * StopOffsetQuantizationStep;
        }

        if (count > 4 && key.ExtraStops is not null)
        {
            QuantizedStop[] extra = key.ExtraStops;
            for (int i = 0; i < extra.Length; i++)
            {
                colors[4 + i] = ArgbToSKColor(extra[i].Argb);
                positions[4 + i] = extra[i].OffsetQ * StopOffsetQuantizationStep;
            }
        }

        float qX = key.XQ * BoundsQuantizationStep;
        float qY = key.YQ * BoundsQuantizationStep;
        float qW = key.WQ * BoundsQuantizationStep;
        float qH = key.HQ * BoundsQuantizationStep;

        if (key.Kind == GradientKindLinear)
        {
            var start = new SKPoint(
                qX + ((key.P1XQ * PointQuantizationStep) * qW),
                qY + ((key.P1YQ * PointQuantizationStep) * qH));
            var end = new SKPoint(
                qX + ((key.P2XQ * PointQuantizationStep) * qW),
                qY + ((key.P2YQ * PointQuantizationStep) * qH));

            return SKShader.CreateLinearGradient(start, end, colors, positions, SKShaderTileMode.Clamp);
        }

        float centerX = key.P1XQ * PointQuantizationStep;
        float centerY = key.P1YQ * PointQuantizationStep;
        float normRadius = key.P2XQ * PointQuantizationStep;

        if (Math.Abs(qW - qH) <= GeometryEpsilon)
        {
            var center = new SKPoint(
                qX + (centerX * qW),
                qY + (centerY * qH));
            float pixelRadius = normRadius * qW;
            return SKShader.CreateRadialGradient(center, pixelRadius, colors, positions, SKShaderTileMode.Clamp);
        }

        SKMatrix localMatrix = SKMatrix.CreateScaleTranslation(qW, qH, qX, qY);
        return SKShader.CreateRadialGradient(
            new SKPoint(centerX, centerY),
            normRadius,
            colors,
            positions,
            SKShaderTileMode.Clamp,
            localMatrix);
    }

    private static SKColor ArgbToSKColor(uint argb) =>
        new(
            (byte)((argb >> 16) & 0xFF),
            (byte)((argb >> 8) & 0xFF),
            (byte)(argb & 0xFF),
            (byte)((argb >> 24) & 0xFF));

    internal readonly struct QuantizedStop : IEquatable<QuantizedStop>
    {
        public QuantizedStop(int offsetQ, uint argb)
        {
            OffsetQ = offsetQ;
            Argb = argb;
        }

        public int OffsetQ { get; }
        public uint Argb { get; }

        public bool Equals(QuantizedStop other) => OffsetQ == other.OffsetQ && Argb == other.Argb;

        public override bool Equals(object? obj) => obj is QuantizedStop other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (OffsetQ * 397) ^ (int)Argb;
            }
        }
    }

    internal readonly struct GradientCacheKey : IEquatable<GradientCacheKey>
    {
        public GradientCacheKey(
            byte kind,
            int xQ,
            int yQ,
            int wQ,
            int hQ,
            int p1xQ,
            int p1yQ,
            int p2xQ,
            int p2yQ,
            int stopCount,
            QuantizedStop stop0,
            QuantizedStop stop1,
            QuantizedStop stop2,
            QuantizedStop stop3,
            QuantizedStop[]? extraStops)
        {
            Kind = kind;
            XQ = xQ;
            YQ = yQ;
            WQ = wQ;
            HQ = hQ;
            P1XQ = p1xQ;
            P1YQ = p1yQ;
            P2XQ = p2xQ;
            P2YQ = p2yQ;
            StopCount = stopCount;
            Stop0 = stop0;
            Stop1 = stop1;
            Stop2 = stop2;
            Stop3 = stop3;
            ExtraStops = extraStops;

            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + kind;
                hash = (hash * 31) + xQ;
                hash = (hash * 31) + yQ;
                hash = (hash * 31) + wQ;
                hash = (hash * 31) + hQ;
                hash = (hash * 31) + p1xQ;
                hash = (hash * 31) + p1yQ;
                hash = (hash * 31) + p2xQ;
                hash = (hash * 31) + p2yQ;
                hash = (hash * 31) + stopCount;
                hash = (hash * 31) + stop0.GetHashCode();
                hash = (hash * 31) + stop1.GetHashCode();
                if (stopCount > 2)
                {
                    hash = (hash * 31) + stop2.GetHashCode();
                }

                if (stopCount > 3)
                {
                    hash = (hash * 31) + stop3.GetHashCode();
                }

                if (extraStops is not null)
                {
                    for (int i = 0; i < extraStops.Length; i++)
                    {
                        hash = (hash * 31) + extraStops[i].GetHashCode();
                    }
                }

                CachedHashCode = hash;
            }
        }

        public byte Kind { get; }
        public int XQ { get; }
        public int YQ { get; }
        public int WQ { get; }
        public int HQ { get; }
        public int P1XQ { get; }
        public int P1YQ { get; }
        public int P2XQ { get; }
        public int P2YQ { get; }
        public int StopCount { get; }
        public QuantizedStop Stop0 { get; }
        public QuantizedStop Stop1 { get; }
        public QuantizedStop Stop2 { get; }
        public QuantizedStop Stop3 { get; }
        public QuantizedStop[]? ExtraStops { get; }
        public int CachedHashCode { get; }

        public bool Equals(GradientCacheKey other)
        {
            if (CachedHashCode != other.CachedHashCode ||
                Kind != other.Kind ||
                XQ != other.XQ ||
                YQ != other.YQ ||
                WQ != other.WQ ||
                HQ != other.HQ ||
                P1XQ != other.P1XQ ||
                P1YQ != other.P1YQ ||
                P2XQ != other.P2XQ ||
                P2YQ != other.P2YQ ||
                StopCount != other.StopCount ||
                !Stop0.Equals(other.Stop0) ||
                !Stop1.Equals(other.Stop1))
            {
                return false;
            }

            if (StopCount > 2 && !Stop2.Equals(other.Stop2))
            {
                return false;
            }

            if (StopCount > 3 && !Stop3.Equals(other.Stop3))
            {
                return false;
            }

            if (StopCount > 4)
            {
                QuantizedStop[]? a = ExtraStops;
                QuantizedStop[]? b = other.ExtraStops;
                if (a is null || b is null || a.Length != b.Length)
                {
                    return false;
                }

                for (int i = 0; i < a.Length; i++)
                {
                    if (!a[i].Equals(b[i]))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public override bool Equals(object? obj) => obj is GradientCacheKey other && Equals(other);

        public override int GetHashCode() => CachedHashCode;
    }

    private readonly struct RetiredShader
    {
        public RetiredShader(SKShader shader, long retiredAtTicks)
        {
            Shader = shader;
            RetiredAtTicks = retiredAtTicks;
        }

        public SKShader Shader { get; }
        public long RetiredAtTicks { get; }
    }

    internal sealed class ShaderEntry
    {
        public ShaderEntry(GradientCacheKey key, SKShader shader)
        {
            Key = key;
            Shader = shader;
        }

        public GradientCacheKey Key { get; }
        public SKShader Shader { get; }
        public int ActiveLeases { get; set; }
        public bool Evicted { get; set; }
        public bool Disposed { get; set; }
    }
}
