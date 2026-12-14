using System.Diagnostics;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Thread-safe, bounded LRU cache that decodes and retains <see cref="SKImage"/> instances
/// from <see cref="MacImageSource"/> payloads (encoded PNG/JPEG/WebP bytes or raw premultiplied BGRA pixels).
/// </summary>
public sealed class SkiaImageCache : IDisposable
{
    /// <summary>
    /// Default maximum number of decoded images kept in memory before least-recently-used entries are evicted.
    /// </summary>
    public const int DefaultMaxEntries = 128;

    /// <summary>
    /// Maximum number of unleased evicted images held in the deferred-retirement grace queue
    /// before oldest retired entries are deterministically disposed.
    /// </summary>
    public const int DefaultMaxDeferredRetirements = 16;

    private const long DeferredRetirementGraceMs = 2000;
    private static readonly long DeferredRetirementGraceTicks =
        Math.Max(1L, (Stopwatch.Frequency * DeferredRetirementGraceMs) / 1000L);

    private readonly object _sync = new();
    private readonly Dictionary<Guid, LinkedListNode<CacheEntry>> _entries = new();
    private readonly LinkedList<CacheEntry> _lruList = new();
    private readonly Queue<RetiredImage> _retiredImages = new();
    private readonly int _maxEntries;
    private readonly bool _isSharedInstance;
    private bool _disposed;

    /// <summary>
    /// Gets the process-wide shared <see cref="SkiaImageCache"/> instance.
    /// </summary>
    public static SkiaImageCache Shared { get; } = new(DefaultMaxEntries, isSharedInstance: true);

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaImageCache"/> with the specified capacity bound.
    /// </summary>
    public SkiaImageCache(int maxEntries = DefaultMaxEntries)
        : this(maxEntries, isSharedInstance: false)
    {
    }

    private SkiaImageCache(int maxEntries, bool isSharedInstance)
    {
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), "Maximum cache entries must be at least 1.");
        }

        _maxEntries = maxEntries;
        _isSharedInstance = isSharedInstance;
    }

    /// <summary>
    /// Gets the maximum number of decoded images retained before LRU eviction occurs.
    /// </summary>
    public int MaxEntries => _maxEntries;

    /// <summary>
    /// Gets the number of decoded images currently stored in the cache.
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
    /// Gets the number of evicted images currently awaiting deferred disposal in the unleased grace queue.
    /// </summary>
    public int DeferredRetirementCount
    {
        get
        {
            lock (_sync)
            {
                return _retiredImages.Count;
            }
        }
    }

    /// <summary>
    /// Retrieves a cached <see cref="SKImage"/> for <paramref name="source"/> or decodes and caches it on demand.
    /// Returns <see langword="null"/> if the source cannot be decoded.
    /// Prefer <see cref="WithDecodedImage(MacImageSource, Action{SKImage})"/> to hold a deterministic cache lease
    /// across concurrent LRU evictions; images retrieved via <see cref="GetOrDecode"/> are protected by a bounded
    /// deferred-retirement grace queue so active draws never suffer immediate use-after-dispose.
    /// Callers MUST NOT dispose the returned image.
    /// </summary>
    public SKImage? GetOrDecode(MacImageSource source)
    {
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        CacheEntry? entry = GetOrCreateEntry(source, acquireLease: false);
        return entry?.Image;
    }

    /// <summary>
    /// Executes <paramref name="action"/> with a lease-protected decoded <see cref="SKImage"/>
    /// so concurrent LRU evictions never dispose the image while it is actively being used.
    /// Returns <see langword="false"/> if <paramref name="source"/> cannot be decoded.
    /// Callers MUST NOT dispose the supplied image.
    /// </summary>
    public bool WithDecodedImage(MacImageSource source, Action<SKImage> action)
    {
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        if (action is null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        using CacheLease lease = Acquire(source);
        SKImage? image = lease.Image;
        if (image is null)
        {
            return false;
        }

        action(image);
        return true;
    }

    /// <summary>
    /// Executes <paramref name="func"/> with a lease-protected decoded <see cref="SKImage"/> (or
    /// <see langword="null"/> if decoding fails) and returns the computed result.
    /// Callers MUST NOT dispose the supplied image.
    /// </summary>
    public TResult WithDecodedImage<TResult>(MacImageSource source, Func<SKImage?, TResult> func)
    {
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        if (func is null)
        {
            throw new ArgumentNullException(nameof(func));
        }

        using CacheLease lease = Acquire(source);
        return func(lease.Image);
    }

    /// <summary>
    /// Acquires a reference-counted lease for the decoded <see cref="SKImage"/> so concurrent
    /// LRU evictions never dispose the image while it is actively being drawn.
    /// </summary>
    internal CacheLease Acquire(MacImageSource source)
    {
        if (source is null)
        {
            return default;
        }

        CacheEntry? entry = GetOrCreateEntry(source, acquireLease: true);
        return entry is not null ? new CacheLease(this, entry) : default;
    }

    /// <summary>
    /// Disposes all evicted images currently held in the deferred-retirement grace queue.
    /// Safe to invoke when idle between frames to promptly reclaim native memory.
    /// </summary>
    public int TrimRetired()
    {
        List<SKImage>? toDispose = null;

        lock (_sync)
        {
            if (_disposed || _retiredImages.Count == 0)
            {
                return 0;
            }

            DrainAllRetiredLocked(ref toDispose);
        }

        DisposeImages(toDispose);
        return toDispose?.Count ?? 0;
    }

    /// <summary>
    /// Removes and releases the cached image associated with <paramref name="cacheId"/>, if present.
    /// </summary>
    public bool Remove(Guid cacheId)
    {
        List<SKImage>? toDispose = null;
        bool removed = false;

        lock (_sync)
        {
            if (_disposed)
            {
                return false;
            }

            if (_entries.TryGetValue(cacheId, out LinkedListNode<CacheEntry>? node))
            {
                _entries.Remove(cacheId);
                _lruList.Remove(node);
                RetireEvictedEntryLocked(node.Value, Stopwatch.GetTimestamp(), allowDefer: true, ref toDispose);
                removed = true;
            }
        }

        DisposeImages(toDispose);
        return removed;
    }

    /// <summary>
    /// Evicts and releases all images currently held in the cache, including any deferred retirements.
    /// </summary>
    public void Clear()
    {
        List<SKImage>? toDispose = null;

        lock (_sync)
        {
            if (_disposed || (_entries.Count == 0 && _retiredImages.Count == 0))
            {
                return;
            }

            long nowTicks = Stopwatch.GetTimestamp();
            foreach (CacheEntry entry in _lruList)
            {
                RetireEvictedEntryLocked(entry, nowTicks, allowDefer: false, ref toDispose);
            }

            _entries.Clear();
            _lruList.Clear();
            DrainAllRetiredLocked(ref toDispose);
        }

        DisposeImages(toDispose);
    }

    /// <summary>
    /// Releases all cached <see cref="SKImage"/> instances owned by this cache.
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
            long nowTicks = Stopwatch.GetTimestamp();
            foreach (CacheEntry entry in _lruList)
            {
                RetireEvictedEntryLocked(entry, nowTicks, allowDefer: false, ref toDispose);
            }

            _entries.Clear();
            _lruList.Clear();
            DrainAllRetiredLocked(ref toDispose);
        }

        DisposeImages(toDispose);
    }

    private CacheEntry? GetOrCreateEntry(MacImageSource source, bool acquireLease)
    {
        Guid key = source.CacheId;

        lock (_sync)
        {
            ThrowIfDisposedLocked();

            if (_entries.TryGetValue(key, out LinkedListNode<CacheEntry>? existingNode))
            {
                PromoteToMostRecentLocked(existingNode);
                if (acquireLease)
                {
                    existingNode.Value.ActiveLeases++;
                }
                else
                {
                    existingNode.Value.AccessedWithoutLease = true;
                }

                return existingNode.Value;
            }
        }

        // Decode outside the lock so heavy PNG/JPEG decoding does not block other readers.
        SKImage? decoded = DecodeSource(source);
        if (decoded is null)
        {
            return null;
        }

        List<SKImage>? evictedImages = null;
        SKImage? duplicateToDispose = null;
        CacheEntry? resultEntry = null;

        lock (_sync)
        {
            if (_disposed)
            {
                duplicateToDispose = decoded;
            }
            else if (_entries.TryGetValue(key, out LinkedListNode<CacheEntry>? racedNode))
            {
                // Another thread decoded and inserted this image first.
                duplicateToDispose = decoded;
                PromoteToMostRecentLocked(racedNode);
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
                var entry = new CacheEntry(key, decoded)
                {
                    ActiveLeases = acquireLease ? 1 : 0,
                    AccessedWithoutLease = !acquireLease
                };
                var node = new LinkedListNode<CacheEntry>(entry);
                _lruList.AddFirst(node);
                _entries[key] = node;
                resultEntry = entry;

                long nowTicks = Stopwatch.GetTimestamp();
                while (_entries.Count > _maxEntries && _lruList.Last is not null)
                {
                    LinkedListNode<CacheEntry> oldest = _lruList.Last;
                    _lruList.RemoveLast();
                    _entries.Remove(oldest.Value.Key);
                    RetireEvictedEntryLocked(oldest.Value, nowTicks, allowDefer: true, ref evictedImages);
                }

                DrainExpiredRetiredLocked(nowTicks, ref evictedImages);
            }
        }

        duplicateToDispose?.Dispose();
        DisposeImages(evictedImages);

        if (resultEntry is null)
        {
            throw new ObjectDisposedException(nameof(SkiaImageCache));
        }

        return resultEntry;
    }

    private void ReleaseLease(CacheEntry entry)
    {
        List<SKImage>? toDispose = null;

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
                    EnqueueRetiredLocked(entry.Image, Stopwatch.GetTimestamp(), ref toDispose);
                }
                else
                {
                    toDispose ??= new List<SKImage>(1);
                    toDispose.Add(entry.Image);
                }
            }
        }

        DisposeImages(toDispose);
    }

    private void PromoteToMostRecentLocked(LinkedListNode<CacheEntry> node)
    {
        if (!ReferenceEquals(_lruList.First, node))
        {
            _lruList.Remove(node);
            _lruList.AddFirst(node);
        }
    }

    private void RetireEvictedEntryLocked(
        CacheEntry entry,
        long nowTicks,
        bool allowDefer,
        ref List<SKImage>? toDispose)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            if (allowDefer && !_disposed && entry.AccessedWithoutLease)
            {
                EnqueueRetiredLocked(entry.Image, nowTicks, ref toDispose);
            }
            else
            {
                toDispose ??= new List<SKImage>();
                toDispose.Add(entry.Image);
            }
        }
    }

    private void EnqueueRetiredLocked(SKImage image, long nowTicks, ref List<SKImage>? toDispose)
    {
        _retiredImages.Enqueue(new RetiredImage(image, nowTicks));
        DrainExpiredRetiredLocked(nowTicks, ref toDispose);
    }

    private void DrainExpiredRetiredLocked(long nowTicks, ref List<SKImage>? toDispose)
    {
        while (_retiredImages.Count > DefaultMaxDeferredRetirements ||
               (_retiredImages.Count > 0 && (nowTicks - _retiredImages.Peek().RetiredAtTicks) >= DeferredRetirementGraceTicks))
        {
            RetiredImage retired = _retiredImages.Dequeue();
            toDispose ??= new List<SKImage>();
            toDispose.Add(retired.Image);
        }
    }

    private void DrainAllRetiredLocked(ref List<SKImage>? toDispose)
    {
        while (_retiredImages.Count > 0)
        {
            RetiredImage retired = _retiredImages.Dequeue();
            toDispose ??= new List<SKImage>();
            toDispose.Add(retired.Image);
        }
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
            throw new ObjectDisposedException(nameof(SkiaImageCache));
        }
    }

    private static SKImage? DecodeSource(MacImageSource source)
    {
        if (source.IsRawBgra && source.BgraPixels is not null)
        {
            int width = source.PixelWidth;
            int height = source.PixelHeight;
            long requiredBytes = (long)width * height * 4L;
            if (width <= 0 || height <= 0 || source.BgraPixels.Length < requiredBytes)
            {
                return null;
            }

            var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using SKData pixelData = SKData.CreateCopy(source.BgraPixels);
            if (pixelData is null)
            {
                return null;
            }

            return SKImage.FromPixels(info, pixelData, info.RowBytes);
        }

        if (source.IsEncoded && source.EncodedBytes is not null)
        {
            using SKData encodedData = SKData.CreateCopy(source.EncodedBytes);
            if (encodedData is null)
            {
                return null;
            }

            return SKImage.FromEncodedData(encodedData);
        }

        return null;
    }

    private readonly struct RetiredImage
    {
        public RetiredImage(SKImage image, long retiredAtTicks)
        {
            Image = image;
            RetiredAtTicks = retiredAtTicks;
        }

        public SKImage Image { get; }
        public long RetiredAtTicks { get; }
    }

    internal sealed class CacheEntry
    {
        public CacheEntry(Guid key, SKImage image)
        {
            Key = key;
            Image = image;
        }

        public Guid Key { get; }
        public SKImage Image { get; }
        public int ActiveLeases { get; set; }
        public bool AccessedWithoutLease { get; set; }
        public bool Evicted { get; set; }
        public bool Disposed { get; set; }
    }

    internal readonly struct CacheLease : IDisposable
    {
        private readonly SkiaImageCache? _owner;
        private readonly CacheEntry? _entry;

        internal CacheLease(SkiaImageCache owner, CacheEntry entry)
        {
            _owner = owner;
            _entry = entry;
        }

        public SKImage? Image => _entry?.Image;

        public void Dispose()
        {
            if (_owner is not null && _entry is not null)
            {
                _owner.ReleaseLease(_entry);
            }
        }
    }
}
