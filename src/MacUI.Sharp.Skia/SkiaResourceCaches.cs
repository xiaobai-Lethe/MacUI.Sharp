using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Process-wide facade exposing thread-safe Skia resource caches shared across
/// <see cref="SkiaMacCanvas"/> instances to eliminate redundant per-frame native allocations.
/// </summary>
public static class SkiaResourceCaches
{
    /// <summary>
    /// Gets the process-wide bounded LRU cache of origin-normalized Apple continuous-curvature
    /// (Squircle) <see cref="SKPath"/> geometries.
    /// </summary>
    public static SquirclePathCache SharedSquircleCache => SquirclePathCache.Shared;

    /// <summary>
    /// Gets the process-wide cached Perlin fractal noise <see cref="SKShader"/> used for
    /// macOS frosted-glass micro-grain overlays. Callers MUST NOT dispose the returned shader.
    /// </summary>
    public static SKShader? GetFrostedGrainShader() => FrostedGrainShaderCache.GetOrCreate();
}

/// <summary>
/// Thread-safe singleton cache for the Perlin fractal noise <see cref="SKShader"/> used by
/// frosted vibrancy and Liquid Glass backdrop blur surfaces.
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

    private static readonly Lazy<SKShader?> SharedShader = new(
        () => SKShader.CreatePerlinNoiseFractalNoise(BaseFrequencyX, BaseFrequencyY, NumOctaves, Seed),
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Gets the cached Perlin noise <see cref="SKShader"/> instance.
    /// Callers MUST NOT dispose the returned shader.
    /// </summary>
    public static SKShader? Shared => SharedShader.Value;

    /// <summary>
    /// Lazily creates and returns the cached Perlin noise <see cref="SKShader"/> instance.
    /// Callers MUST NOT dispose the returned shader.
    /// </summary>
    public static SKShader? GetOrCreate() => SharedShader.Value;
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
        CacheEntry entry = AcquireOrCreateEntry(key, geom);

        try
        {
            // Monitor lock is re-entrant on the same thread and protects Skia's internal
            // lazy path metadata against concurrent reads from multiple threads.
            lock (_sync)
            {
                action(entry.Path);
            }
        }
        finally
        {
            ReleaseLease(entry);
        }
    }

    /// <summary>
    /// Copies the cached origin-normalized squircle path into <paramref name="destination"/>,
    /// translated to (<c>rect.Left</c>, <c>rect.Top</c>), replacing any prior contents of
    /// <paramref name="destination"/> without allocating a new native <see cref="SKPath"/>.
    /// </summary>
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
    public SKPath CreateTranslatedCopy(
        SKRect rect,
        MacCornerRadius radius,
        float smoothing = SquirclePathBuilder.DefaultSmoothing)
    {
        var copy = new SKPath();
        CopyTranslatedTo(rect, radius, copy, smoothing);
        return copy;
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

    private CacheEntry AcquireOrCreateEntry(SquircleCacheKey key, QuantizedGeometry geom)
    {
        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_entries.TryGetValue(key, out LinkedListNode<CacheEntry>? existingNode))
            {
                PromoteToMostRecentLocked(existingNode);
                existingNode.Value.ActiveLeases++;
                Interlocked.Increment(ref _cacheHits);
                return existingNode.Value;
            }
        }

        return BuildAndInsertEntry(key, geom, acquireLease: true);
    }

    private CacheEntry BuildAndInsertEntry(SquircleCacheKey key, QuantizedGeometry geom, bool acquireLease)
    {
        Interlocked.Increment(ref _cacheMisses);

        // Build origin-normalized path outside the lock so CPU path generation never blocks concurrent readers.
        SKPath builtPath = SquirclePathBuilder.CreateSquircle(
            SKRect.Create(0f, 0f, geom.Width, geom.Height),
            new MacCornerRadius(geom.TopLeft, geom.TopRight, geom.BottomRight, geom.BottomLeft),
            geom.Smoothing);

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
