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

    private readonly object _sync = new();
    private readonly Dictionary<Guid, LinkedListNode<CacheEntry>> _entries = new();
    private readonly LinkedList<CacheEntry> _lruList = new();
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
    /// Retrieves a cached <see cref="SKImage"/> for <paramref name="source"/> or decodes and caches it on demand.
    /// Returns <see langword="null"/> if the source cannot be decoded.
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
    /// Removes and releases the cached image associated with <paramref name="cacheId"/>, if present.
    /// </summary>
    public bool Remove(Guid cacheId)
    {
        SKImage? toDispose = null;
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
                toDispose = MarkEntryEvictedLocked(node.Value);
                removed = true;
            }
        }

        toDispose?.Dispose();
        return removed;
    }

    /// <summary>
    /// Evicts and releases all images currently held in the cache.
    /// </summary>
    public void Clear()
    {
        List<SKImage>? toDispose = null;

        lock (_sync)
        {
            if (_disposed || _entries.Count == 0)
            {
                return;
            }

            toDispose = new List<SKImage>(_entries.Count);
            foreach (CacheEntry entry in _lruList)
            {
                SKImage? img = MarkEntryEvictedLocked(entry);
                if (img is not null)
                {
                    toDispose.Add(img);
                }
            }

            _entries.Clear();
            _lruList.Clear();
        }

        if (toDispose is not null)
        {
            for (int i = 0; i < toDispose.Count; i++)
            {
                toDispose[i].Dispose();
            }
        }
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
            if (_lruList.Count > 0)
            {
                toDispose = new List<SKImage>(_lruList.Count);
                foreach (CacheEntry entry in _lruList)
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
        }

        if (toDispose is not null)
        {
            for (int i = 0; i < toDispose.Count; i++)
            {
                toDispose[i].Dispose();
            }
        }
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

                resultEntry = racedNode.Value;
            }
            else
            {
                var entry = new CacheEntry(key, decoded)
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

                    SKImage? disposer = MarkEntryEvictedLocked(oldest.Value);
                    if (disposer is not null)
                    {
                        evictedImages ??= new List<SKImage>();
                        evictedImages.Add(disposer);
                    }
                }
            }
        }

        duplicateToDispose?.Dispose();

        if (evictedImages is not null)
        {
            for (int i = 0; i < evictedImages.Count; i++)
            {
                evictedImages[i].Dispose();
            }
        }

        if (resultEntry is null)
        {
            throw new ObjectDisposedException(nameof(SkiaImageCache));
        }

        return resultEntry;
    }

    private void ReleaseLease(CacheEntry entry)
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

    private void PromoteToMostRecentLocked(LinkedListNode<CacheEntry> node)
    {
        if (!ReferenceEquals(_lruList.First, node))
        {
            _lruList.Remove(node);
            _lruList.AddFirst(node);
        }
    }

    private static SKImage? MarkEntryEvictedLocked(CacheEntry entry)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            return entry.Image;
        }

        return null;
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
