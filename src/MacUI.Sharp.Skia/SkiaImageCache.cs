using System.Diagnostics;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Thread-safe, entry- and byte-budgeted LRU cache that decodes and retains <see cref="SKImage"/> instances
/// from <see cref="MacImageSource"/> payloads (encoded PNG/JPEG/WebP bytes with EXIF auto-orientation and
/// downsampled decoding, or immutable/mutable premultiplied BGRA pixel buffers).
/// </summary>
public sealed class SkiaImageCache : IDisposable
{
    /// <summary>
    /// Default maximum number of decoded images kept in memory before least-recently-used entries are evicted.
    /// </summary>
    public const int DefaultMaxEntries = 128;

    /// <summary>
    /// Default maximum decoded pixel byte budget (192 MiB) across live cached images before
    /// least-recently-used entries are evicted.
    /// </summary>
    public const long DefaultMaxCacheBytes = 192L * 1024L * 1024L;

    /// <summary>
    /// Minimum configurable byte budget (64 KiB) enforced by <see cref="MaxCacheBytes"/>.
    /// </summary>
    public const long MinMaxCacheBytes = 64L * 1024L;

    /// <summary>
    /// Maximum number of unleased evicted images held in the deferred-retirement grace queue
    /// before oldest retired entries are deterministically disposed.
    /// </summary>
    public const int DefaultMaxDeferredRetirements = 16;

    private const long DeferredRetirementGraceMs = 2000;
    private static readonly long DeferredRetirementGraceTicks =
        (long)Math.Max(1.0, (double)Stopwatch.Frequency * DeferredRetirementGraceMs / 1000.0);

    private const int HitDrainInterval = 32;
    private const long PeriodicDrainCheckMs = 1000;
    private static readonly long PeriodicDrainCheckTicks =
        (long)Math.Max(1.0, (double)Stopwatch.Frequency * PeriodicDrainCheckMs / 1000.0);

    private static readonly SKSamplingOptions DownsampleSampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);
    private static readonly SKSamplingOptions ExactOrientationSampling = new(SKFilterMode.Nearest, SKMipmapMode.None);

    private static long _maxCacheBytes = DefaultMaxCacheBytes;

    private readonly object _sync = new();
    private readonly Dictionary<Guid, LinkedListNode<CacheEntry>> _entries = new();
    private readonly LinkedList<CacheEntry> _lruList = new();
    private readonly Queue<RetiredImage> _retiredImages = new();
    private readonly int _maxEntries;
    private readonly long _explicitMaxBytes;
    private readonly bool _isSharedInstance;
    private long _currentCacheBytes;
    private long _retiredCacheBytes;
    private int _retiredCount;
    private int _hitsSinceLastDrain;
    private long _lastDrainCheckTicks;
    private bool _disposed;

    /// <summary>
    /// Gets the process-wide shared <see cref="SkiaImageCache"/> instance.
    /// </summary>
    public static SkiaImageCache Shared { get; } = new(DefaultMaxEntries, explicitMaxBytes: 0L, isSharedInstance: true);

    /// <summary>
    /// Gets or sets the configurable global decoded pixel byte budget applied to <see cref="Shared"/>
    /// (and to isolated <see cref="SkiaImageCache"/> instances constructed without an explicit byte budget).
    /// Values below <see cref="MinMaxCacheBytes"/> (64 KiB) are clamped up to <see cref="MinMaxCacheBytes"/>.
    /// Lowering the budget immediately trims excess LRU entries from <see cref="Shared"/>.
    /// </summary>
    public static long MaxCacheBytes
    {
        get => Interlocked.Read(ref _maxCacheBytes);
        set
        {
            long clamped = Math.Max(MinMaxCacheBytes, value);
            long previous = Interlocked.Exchange(ref _maxCacheBytes, clamped);
            if (clamped < previous)
            {
                Shared.TrimToBudget();
            }
        }
    }

    /// <summary>
    /// Gets the exact tracked decoded pixel memory (in bytes, <c>Width * Height * 4</c>)
    /// currently retained across live cached entries in <see cref="Shared"/>.
    /// </summary>
    public static long CurrentCacheBytes => Shared.CurrentBytes;

    /// <summary>
    /// Gets the number of live decoded images currently retained in <see cref="Shared"/>.
    /// </summary>
    public static int CachedEntryCount => Shared.Count;

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaImageCache"/> with the specified entry-count bound
    /// and the global <see cref="MaxCacheBytes"/> pixel byte budget.
    /// </summary>
    /// <param name="maxEntries">Maximum number of decoded images retained before LRU eviction occurs (must be at least 1).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxEntries"/> is less than 1.</exception>
    public SkiaImageCache(int maxEntries = DefaultMaxEntries)
        : this(maxEntries, explicitMaxBytes: 0L, isSharedInstance: false)
    {
    }

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaImageCache"/> with explicit entry-count and
    /// decoded pixel byte-budget bounds.
    /// </summary>
    /// <param name="maxEntries">Maximum number of decoded images retained before LRU eviction occurs (must be at least 1).</param>
    /// <param name="maxCacheBytes">Maximum decoded pixel byte budget retained by this cache instance (must be at least 1).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="maxEntries"/> or <paramref name="maxCacheBytes"/> is less than 1.
    /// </exception>
    public SkiaImageCache(int maxEntries, long maxCacheBytes)
        : this(maxEntries, ValidateExplicitMaxBytes(maxCacheBytes), isSharedInstance: false)
    {
    }

    private SkiaImageCache(int maxEntries, long explicitMaxBytes, bool isSharedInstance)
    {
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), "Maximum cache entries must be at least 1.");
        }

        _maxEntries = maxEntries;
        _explicitMaxBytes = explicitMaxBytes;
        _isSharedInstance = isSharedInstance;
        _lastDrainCheckTicks = Stopwatch.GetTimestamp();
    }

    /// <summary>
    /// Gets the maximum number of decoded images retained before LRU eviction occurs.
    /// </summary>
    public int MaxEntries => _maxEntries;

    /// <summary>
    /// Gets the active decoded pixel byte budget (in bytes) enforced by this cache instance.
    /// </summary>
    public long MaxBytes => GetEffectiveMaxBytes();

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
    /// Gets the exact tracked decoded pixel memory (in bytes, <c>Width * Height * 4</c>)
    /// currently retained across live cached entries in this cache instance.
    /// </summary>
    public long CurrentBytes
    {
        get
        {
            lock (_sync)
            {
                return _currentCacheBytes;
            }
        }
    }

    /// <summary>
    /// Gets the number of evicted or replaced images currently awaiting deferred disposal in the unleased grace queue.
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
    /// Gets the tracked decoded pixel memory (in bytes, <c>Width * Height * 4</c>) currently retained
    /// by evicted or replaced images awaiting deferred disposal in the unleased grace queue.
    /// </summary>
    public long DeferredRetirementBytes
    {
        get
        {
            lock (_sync)
            {
                return _retiredCacheBytes;
            }
        }
    }

    /// <summary>
    /// Drains and disposes expired deferred-retirement images from <see cref="Shared"/>.
    /// Safe to call at frame boundaries (for example from <see cref="SkiaSurfaceHost"/>);
    /// images still within their unleased grace period remain protected.
    /// </summary>
    public static void TrimExpiredRetirements()
    {
        Shared.TrimExpired();
    }

    /// <summary>
    /// Retrieves a cached <see cref="SKImage"/> for <paramref name="source"/> or decodes and caches it on demand.
    /// Automatically re-decodes in-place when <see cref="MacImageSource.PixelVersion"/> advances on mutable buffers.
    /// Prefer <see cref="WithDecodedImage(MacImageSource, Action{SKImage})"/> to hold a deterministic cache lease
    /// across concurrent LRU evictions; images retrieved via <see cref="GetOrDecode"/> are protected by a bounded
    /// deferred-retirement grace queue so active draws never suffer immediate use-after-dispose.
    /// Callers MUST NOT dispose the returned image.
    /// </summary>
    /// <param name="source">Image source to look up or decode.</param>
    /// <returns>The cached or freshly decoded <see cref="SKImage"/>, or <see langword="null"/> if <paramref name="source"/> cannot be decoded.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
    public SKImage? GetOrDecode(MacImageSource source)
    {
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        ImageHolder? holder = GetOrCreateHolder(source, acquireLease: false);
        return holder?.Image;
    }

    /// <summary>
    /// Executes <paramref name="action"/> with a lease-protected decoded <see cref="SKImage"/>
    /// so concurrent LRU evictions or mutable buffer refreshes never dispose the image while it is actively being used.
    /// Callers MUST NOT dispose the supplied image.
    /// </summary>
    /// <param name="source">Image source to look up or decode.</param>
    /// <param name="action">Callback invoked with the lease-protected decoded <see cref="SKImage"/>.</param>
    /// <returns><see langword="true"/> if <paramref name="source"/> was decoded and <paramref name="action"/> was invoked; otherwise <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> or <paramref name="action"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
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
    /// <typeparam name="TResult">Return type computed by <paramref name="func"/>.</typeparam>
    /// <param name="source">Image source to look up or decode.</param>
    /// <param name="func">Callback invoked with the lease-protected decoded <see cref="SKImage"/>, or <see langword="null"/> if decoding fails.</param>
    /// <returns>The result returned by <paramref name="func"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> or <paramref name="func"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when this isolated cache instance has been disposed.</exception>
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
    /// LRU evictions or mutable buffer refreshes never dispose the image while it is actively being drawn.
    /// </summary>
    internal CacheLease Acquire(MacImageSource source)
    {
        if (source is null)
        {
            return default;
        }

        ImageHolder? holder = GetOrCreateHolder(source, acquireLease: true);
        return holder is not null ? new CacheLease(this, holder) : default;
    }

    /// <summary>
    /// Disposes any retired images in the deferred-retirement grace queue whose grace period
    /// has elapsed or that exceed <see cref="DefaultMaxDeferredRetirements"/>.
    /// Safe to invoke at frame boundaries without disturbing recently retired unleased images.
    /// </summary>
    /// <returns>The number of expired retired <see cref="SKImage"/> instances disposed.</returns>
    public int TrimExpired()
    {
        if (Volatile.Read(ref _retiredCount) == 0)
        {
            return 0;
        }

        List<SKImage>? toDispose = null;

        lock (_sync)
        {
            if (_disposed || _retiredImages.Count == 0)
            {
                return 0;
            }

            long nowTicks = Stopwatch.GetTimestamp();
            _hitsSinceLastDrain = 0;
            _lastDrainCheckTicks = nowTicks;
            DrainExpiredRetiredLocked(nowTicks, ref toDispose);
        }

        DisposeImages(toDispose);
        return toDispose?.Count ?? 0;
    }

    /// <summary>
    /// Disposes all evicted or replaced images currently held in the deferred-retirement grace queue.
    /// Safe to invoke when idle between frames to promptly reclaim native memory.
    /// </summary>
    /// <returns>The number of retired <see cref="SKImage"/> instances disposed.</returns>
    public int TrimRetired()
    {
        if (Volatile.Read(ref _retiredCount) == 0)
        {
            return 0;
        }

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
    /// <param name="cacheId">Unique <see cref="MacImageSource.CacheId"/> identifying the cached entry to evict.</param>
    /// <returns><see langword="true"/> if an entry matching <paramref name="cacheId"/> was found and removed; otherwise <see langword="false"/>.</returns>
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
                long nowTicks = Stopwatch.GetTimestamp();
                _entries.Remove(cacheId);
                _lruList.Remove(node);
                _currentCacheBytes = Math.Max(0L, _currentCacheBytes - node.Value.ByteSize);
                RetireHolderLocked(node.Value.Holder, nowTicks, allowDefer: true, ref toDispose);
                if (_retiredImages.Count > 0)
                {
                    _hitsSinceLastDrain = 0;
                    _lastDrainCheckTicks = nowTicks;
                    DrainExpiredRetiredLocked(nowTicks, ref toDispose);
                }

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
                RetireHolderLocked(entry.Holder, nowTicks, allowDefer: false, ref toDispose);
            }

            _entries.Clear();
            _lruList.Clear();
            _currentCacheBytes = 0L;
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
                RetireHolderLocked(entry.Holder, nowTicks, allowDefer: false, ref toDispose);
            }

            _entries.Clear();
            _lruList.Clear();
            _currentCacheBytes = 0L;
            DrainAllRetiredLocked(ref toDispose);
        }

        DisposeImages(toDispose);
    }

    private ImageHolder? GetOrCreateHolder(MacImageSource source, bool acquireLease)
    {
        Guid key = source.CacheId;
        // Snapshot PixelVersion BEFORE decoding so any concurrent NotifyPixelsChanged()
        // during decode is observed on the next lookup instead of being silently skipped.
        long requestedVersion = source.PixelVersion;
        ImageHolder? hitHolder = null;
        List<SKImage>? hitExpiredToDispose = null;

        lock (_sync)
        {
            ThrowIfDisposedLocked();

            if (_entries.TryGetValue(key, out LinkedListNode<CacheEntry>? existingNode) &&
                existingNode.Value.PixelVersion >= requestedVersion)
            {
                PromoteToMostRecentLocked(existingNode);
                ImageHolder existingHolder = existingNode.Value.Holder;
                if (acquireLease)
                {
                    existingHolder.ActiveLeases++;
                }
                else
                {
                    existingHolder.AccessedWithoutLease = true;
                }

                bool hasNowTicks = false;
                long nowTicks = 0L;
                if (_currentCacheBytes > GetEffectiveMaxBytes())
                {
                    nowTicks = Stopwatch.GetTimestamp();
                    hasNowTicks = true;
                    EvictToBudgetLocked(nowTicks, pinnedNode: existingNode, ref hitExpiredToDispose);
                }

                if (_retiredImages.Count > 0)
                {
                    _hitsSinceLastDrain++;
                    if (!hasNowTicks)
                    {
                        nowTicks = Stopwatch.GetTimestamp();
                    }

                    if (_hitsSinceLastDrain >= HitDrainInterval ||
                        (nowTicks - _lastDrainCheckTicks) >= PeriodicDrainCheckTicks)
                    {
                        _hitsSinceLastDrain = 0;
                        _lastDrainCheckTicks = nowTicks;
                        DrainExpiredRetiredLocked(nowTicks, ref hitExpiredToDispose);
                    }
                }

                hitHolder = existingHolder;
            }
        }

        if (hitHolder is not null)
        {
            DisposeImages(hitExpiredToDispose);
            return hitHolder;
        }

        // Decode (including EXIF auto-orientation and downsampling) outside the lock so heavy
        // codec work never stalls concurrent cache readers.
        SKImage? decoded = DecodeSource(source);
        if (decoded is null)
        {
            return null;
        }

        if (decoded.Width <= 0 || decoded.Height <= 0)
        {
            SafeDisposeImage(decoded);
            return null;
        }

        long decodedBytes = ComputeImageBytes(decoded);
        List<SKImage>? imagesToDispose = null;
        ImageHolder? resultHolder = null;
        bool decodedOwned = false;

        try
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    resultHolder = null;
                }
                else if (_entries.TryGetValue(key, out LinkedListNode<CacheEntry>? existingNode))
                {
                    CacheEntry existingEntry = existingNode.Value;
                    if (existingEntry.PixelVersion >= requestedVersion)
                    {
                        // Another thread already decoded and installed this version (or a newer one).
                        PromoteToMostRecentLocked(existingNode);
                        ImageHolder existingHolder = existingEntry.Holder;
                        if (acquireLease)
                        {
                            existingHolder.ActiveLeases++;
                        }
                        else
                        {
                            existingHolder.AccessedWithoutLease = true;
                        }

                        if (_retiredImages.Count > 0)
                        {
                            long nowTicks = Stopwatch.GetTimestamp();
                            _hitsSinceLastDrain = 0;
                            _lastDrainCheckTicks = nowTicks;
                            DrainExpiredRetiredLocked(nowTicks, ref imagesToDispose);
                        }

                        resultHolder = existingHolder;
                    }
                    else
                    {
                        // Mutable buffer PixelVersion advanced: swap image and byte accounting in-place
                        // with zero dictionary or linked-list node churn.
                        long nowTicks = Stopwatch.GetTimestamp();
                        ImageHolder previousHolder = existingEntry.Holder;
                        var updatedHolder = new ImageHolder(decoded, decodedBytes)
                        {
                            ActiveLeases = acquireLease ? 1 : 0,
                            AccessedWithoutLease = !acquireLease
                        };

                        _currentCacheBytes = Math.Max(0L, _currentCacheBytes - existingEntry.ByteSize + decodedBytes);
                        existingEntry.Holder = updatedHolder;
                        existingEntry.ByteSize = decodedBytes;
                        existingEntry.PixelVersion = requestedVersion;
                        decodedOwned = true;

                        PromoteToMostRecentLocked(existingNode);
                        RetireHolderLocked(previousHolder, nowTicks, allowDefer: true, ref imagesToDispose);
                        EvictToBudgetLocked(nowTicks, pinnedNode: existingNode, ref imagesToDispose);

                        _hitsSinceLastDrain = 0;
                        _lastDrainCheckTicks = nowTicks;
                        DrainExpiredRetiredLocked(nowTicks, ref imagesToDispose);

                        resultHolder = updatedHolder;
                    }
                }
                else
                {
                    long nowTicks = Stopwatch.GetTimestamp();
                    var newHolder = new ImageHolder(decoded, decodedBytes)
                    {
                        ActiveLeases = acquireLease ? 1 : 0,
                        AccessedWithoutLease = !acquireLease
                    };
                    var entry = new CacheEntry(key, newHolder, decodedBytes, requestedVersion);
                    var node = new LinkedListNode<CacheEntry>(entry);

                    // Insert into Dictionary first (may grow its bucket array) before mutating LinkedList
                    // so _entries and _lruList never diverge if an allocation fails under memory pressure.
                    _entries[key] = node;
                    _lruList.AddFirst(node);
                    _currentCacheBytes += decodedBytes;
                    decodedOwned = true;
                    resultHolder = newHolder;

                    EvictToBudgetLocked(nowTicks, pinnedNode: node, ref imagesToDispose);

                    _hitsSinceLastDrain = 0;
                    _lastDrainCheckTicks = nowTicks;
                    DrainExpiredRetiredLocked(nowTicks, ref imagesToDispose);
                }
            }
        }
        finally
        {
            if (!decodedOwned)
            {
                SafeDisposeImage(decoded);
            }

            DisposeImages(imagesToDispose);
        }

        if (resultHolder is null)
        {
            throw new ObjectDisposedException(nameof(SkiaImageCache));
        }

        return resultHolder;
    }

    private void TrimToBudget()
    {
        List<SKImage>? evictedImages = null;

        lock (_sync)
        {
            if (_disposed || (_entries.Count == 0 && _retiredImages.Count == 0))
            {
                return;
            }

            long nowTicks = Stopwatch.GetTimestamp();
            if (_entries.Count > 0)
            {
                EvictToBudgetLocked(nowTicks, pinnedNode: null, ref evictedImages);
            }

            if (_retiredImages.Count > 0)
            {
                _hitsSinceLastDrain = 0;
                _lastDrainCheckTicks = nowTicks;
                DrainExpiredRetiredLocked(nowTicks, ref evictedImages);
            }
        }

        DisposeImages(evictedImages);
    }

    private void ReleaseLease(ImageHolder holder)
    {
        List<SKImage>? toDispose = null;

        lock (_sync)
        {
            if (holder.ActiveLeases > 0)
            {
                holder.ActiveLeases--;
            }

            if (holder.Retired && holder.ActiveLeases == 0 && !holder.Disposed)
            {
                holder.Disposed = true;
                if (!_disposed && holder.AllowDeferredRetirement && holder.AccessedWithoutLease)
                {
                    EnqueueRetiredLocked(holder.Image, holder.ByteSize, Stopwatch.GetTimestamp(), ref toDispose);
                }
                else
                {
                    toDispose ??= new List<SKImage>(1);
                    toDispose.Add(holder.Image);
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

    private void EvictToBudgetLocked(
        long nowTicks,
        LinkedListNode<CacheEntry>? pinnedNode,
        ref List<SKImage>? toDispose)
    {
        long maxBytes = GetEffectiveMaxBytes();

        // Keep a newly inserted/updated pinned entry even if a single giant image exceeds the
        // configured byte budget; when trimming explicitly (pinnedNode == null), enforce the
        // budget strictly across all entries.
        while ((_entries.Count > _maxEntries ||
                (_currentCacheBytes > maxBytes && (pinnedNode is null || _entries.Count > 1))) &&
               _lruList.Last is not null)
        {
            LinkedListNode<CacheEntry> oldest = _lruList.Last;
            if (ReferenceEquals(oldest, pinnedNode))
            {
                break;
            }

            _lruList.RemoveLast();
            _entries.Remove(oldest.Value.Key);
            _currentCacheBytes = Math.Max(0L, _currentCacheBytes - oldest.Value.ByteSize);
            RetireHolderLocked(oldest.Value.Holder, nowTicks, allowDefer: true, ref toDispose);
        }
    }

    private void RetireHolderLocked(
        ImageHolder holder,
        long nowTicks,
        bool allowDefer,
        ref List<SKImage>? toDispose)
    {
        holder.Retired = true;
        if (!allowDefer)
        {
            holder.AllowDeferredRetirement = false;
        }

        if (holder.ActiveLeases == 0 && !holder.Disposed)
        {
            holder.Disposed = true;
            if (allowDefer && !_disposed && holder.AllowDeferredRetirement && holder.AccessedWithoutLease)
            {
                EnqueueRetiredLocked(holder.Image, holder.ByteSize, nowTicks, ref toDispose);
            }
            else
            {
                toDispose ??= new List<SKImage>();
                toDispose.Add(holder.Image);
            }
        }
    }

    private void EnqueueRetiredLocked(SKImage image, long byteSize, long nowTicks, ref List<SKImage>? toDispose)
    {
        long safeBytes = Math.Max(0L, byteSize);
        _retiredImages.Enqueue(new RetiredImage(image, safeBytes, nowTicks));
        _retiredCacheBytes += safeBytes;
        Volatile.Write(ref _retiredCount, _retiredImages.Count);
        DrainExpiredRetiredLocked(nowTicks, ref toDispose);
    }

    private void DrainExpiredRetiredLocked(long nowTicks, ref List<SKImage>? toDispose)
    {
        long maxRetiredBytes = GetEffectiveMaxBytes();
        while (_retiredImages.Count > 0 &&
               (_retiredImages.Count > DefaultMaxDeferredRetirements ||
                (_retiredCacheBytes > maxRetiredBytes && _retiredImages.Count > 1) ||
                (nowTicks - _retiredImages.Peek().RetiredAtTicks) >= DeferredRetirementGraceTicks))
        {
            RetiredImage retired = _retiredImages.Dequeue();
            _retiredCacheBytes = Math.Max(0L, _retiredCacheBytes - retired.ByteSize);
            toDispose ??= new List<SKImage>();
            toDispose.Add(retired.Image);
        }

        if (_retiredImages.Count == 0)
        {
            _retiredCacheBytes = 0L;
        }

        Volatile.Write(ref _retiredCount, _retiredImages.Count);
    }

    private void DrainAllRetiredLocked(ref List<SKImage>? toDispose)
    {
        while (_retiredImages.Count > 0)
        {
            RetiredImage retired = _retiredImages.Dequeue();
            toDispose ??= new List<SKImage>();
            toDispose.Add(retired.Image);
        }

        _retiredCacheBytes = 0L;
        Volatile.Write(ref _retiredCount, 0);
    }

    private long GetEffectiveMaxBytes() =>
        _explicitMaxBytes > 0L ? _explicitMaxBytes : Interlocked.Read(ref _maxCacheBytes);

    private static long ValidateExplicitMaxBytes(long maxCacheBytes)
    {
        if (maxCacheBytes <= 0L)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxCacheBytes),
                "Maximum cache byte budget must be at least 1.");
        }

        return maxCacheBytes;
    }

    private static long ComputeImageBytes(SKImage image) =>
        Math.Max(0L, (long)image.Width * (long)image.Height * 4L);

    private static void DisposeImages(List<SKImage>? images)
    {
        if (images is null)
        {
            return;
        }

        for (int i = 0; i < images.Count; i++)
        {
            SafeDisposeImage(images[i]);
        }
    }

    private static void SafeDisposeImage(SKImage? image)
    {
        if (image is null)
        {
            return;
        }

        try
        {
            image.Dispose();
        }
        catch
        {
            // Prevent a single native disposal fault from skipping remaining disposals or leaking cache leases.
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
            long rowBytes = (long)width * 4L;
            long requiredBytes = rowBytes * height;
            if (width <= 0 || height <= 0 || rowBytes > int.MaxValue || requiredBytes <= 0L || source.BgraPixels.LongLength < requiredBytes)
            {
                return null;
            }

            var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            if (info.RowBytes <= 0)
            {
                return null;
            }

            using SKData? pixelData = SKData.CreateCopy(source.BgraPixels, (ulong)requiredBytes);
            if (pixelData is null)
            {
                return null;
            }

            SKImage? rawImage = SKImage.FromPixels(info, pixelData, info.RowBytes);
            if (rawImage is null)
            {
                return null;
            }

            int maxW = source.MaxDecodeWidth;
            int maxH = source.MaxDecodeHeight;
            if ((maxW > 0 && width > maxW) || (maxH > 0 && height > maxH))
            {
                using (rawImage)
                {
                    ComputeUniformDownscale(width, height, maxW, maxH, out int targetWidth, out int targetHeight);
                    return TransformAndResizeImage(
                        rawImage,
                        SKEncodedOrigin.TopLeft,
                        targetWidth,
                        targetHeight,
                        isScaled: true);
                }
            }

            return rawImage;
        }

        if (source.IsEncoded && source.EncodedBytes is not null)
        {
            return DecodeEncodedBytes(source.EncodedBytes, source.MaxDecodeWidth, source.MaxDecodeHeight);
        }

        return null;
    }

    private static SKImage? DecodeEncodedBytes(byte[] encodedBytes, int maxDecodeWidth, int maxDecodeHeight)
    {
        using SKData? encodedData = SKData.CreateCopy(encodedBytes);
        if (encodedData is null)
        {
            return null;
        }

        using SKCodec? codec = SKCodec.Create(encodedData);
        if (codec is null)
        {
            return SKImage.FromEncodedData(encodedData);
        }

        SKImageInfo baseInfo = codec.Info;
        if (baseInfo.Width <= 0 || baseInfo.Height <= 0)
        {
            return SKImage.FromEncodedData(encodedData);
        }

        SKEncodedOrigin origin = codec.EncodedOrigin;
        bool swapsDimensions = SwapsWidthAndHeight(origin);
        int naturalWidth = swapsDimensions ? baseInfo.Height : baseInfo.Width;
        int naturalHeight = swapsDimensions ? baseInfo.Width : baseInfo.Height;

        float scale = ComputeUniformDownscale(
            naturalWidth,
            naturalHeight,
            maxDecodeWidth,
            maxDecodeHeight,
            out int targetWidth,
            out int targetHeight);

        int decodeWidth = baseInfo.Width;
        int decodeHeight = baseInfo.Height;
        if (scale < 0.999f)
        {
            SKSizeI scaledDims = codec.GetScaledDimensions(scale);
            if (scaledDims.Width > 0 && scaledDims.Height > 0 &&
                scaledDims.Width <= baseInfo.Width && scaledDims.Height <= baseInfo.Height)
            {
                decodeWidth = scaledDims.Width;
                decodeHeight = scaledDims.Height;
            }
        }

        SKBitmap? decodedBitmap = TryDecodeBitmap(codec, decodeWidth, decodeHeight);
        if (decodedBitmap is null && (decodeWidth != baseInfo.Width || decodeHeight != baseInfo.Height))
        {
            decodedBitmap = TryDecodeBitmap(codec, baseInfo.Width, baseInfo.Height);
        }

        if (decodedBitmap is null)
        {
            return SKImage.FromEncodedData(encodedData);
        }

        using (decodedBitmap)
        {
            int decodedOrientedWidth = swapsDimensions ? decodedBitmap.Height : decodedBitmap.Width;
            int decodedOrientedHeight = swapsDimensions ? decodedBitmap.Width : decodedBitmap.Height;
            bool needsOrientation = origin != SKEncodedOrigin.TopLeft;
            bool needsResize = (maxDecodeWidth > 0 && decodedOrientedWidth > maxDecodeWidth) ||
                               (maxDecodeHeight > 0 && decodedOrientedHeight > maxDecodeHeight);

            decodedBitmap.SetImmutable();
            if (!needsOrientation && !needsResize)
            {
                return SKImage.FromBitmap(decodedBitmap);
            }

            using SKImage? decodedImage = SKImage.FromBitmap(decodedBitmap);
            if (decodedImage is null)
            {
                return SKImage.FromEncodedData(encodedData);
            }

            int finalWidth = needsResize ? targetWidth : decodedOrientedWidth;
            int finalHeight = needsResize ? targetHeight : decodedOrientedHeight;
            return TransformAndResizeImage(decodedImage, origin, finalWidth, finalHeight, isScaled: needsResize);
        }
    }

    private static SKBitmap? TryDecodeBitmap(SKCodec codec, int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * 4L > int.MaxValue)
        {
            return null;
        }

        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bitmap = new SKBitmap(info);
        bool transferred = false;
        try
        {
            IntPtr pixelsPtr = bitmap.GetPixels();
            if (pixelsPtr == IntPtr.Zero || bitmap.RowBytes <= 0)
            {
                return null;
            }

            SKCodecResult result = codec.GetPixels(info, pixelsPtr, bitmap.RowBytes, SKCodecOptions.Default);
            if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput)
            {
                return null;
            }

            transferred = true;
            return bitmap;
        }
        finally
        {
            if (!transferred)
            {
                bitmap.Dispose();
            }
        }
    }

    private static SKImage? TransformAndResizeImage(
        SKImage sourceImage,
        SKEncodedOrigin origin,
        int finalWidth,
        int finalHeight,
        bool isScaled)
    {
        int srcWidth = sourceImage.Width;
        int srcHeight = sourceImage.Height;
        if (srcWidth <= 0 || srcHeight <= 0 || finalWidth <= 0 || finalHeight <= 0 || (long)finalWidth * 4L > int.MaxValue)
        {
            return null;
        }

        var finalInfo = new SKImageInfo(finalWidth, finalHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var finalBitmap = new SKBitmap(finalInfo);
        if (finalBitmap.GetPixels() == IntPtr.Zero)
        {
            return null;
        }

        SKMatrix matrix = BuildOrientationAndScaleMatrix(origin, srcWidth, srcHeight, finalWidth, finalHeight);
        SKSamplingOptions sampling = isScaled ? DownsampleSampling : ExactOrientationSampling;

        using (var canvas = new SKCanvas(finalBitmap))
        using (var paint = new SKPaint { BlendMode = SKBlendMode.Src })
        {
            canvas.Clear(SKColors.Transparent);
            canvas.SetMatrix(in matrix);
            canvas.DrawImage(sourceImage, 0f, 0f, sampling, paint);
        }

        finalBitmap.SetImmutable();
        return SKImage.FromBitmap(finalBitmap);
    }

    private static float ComputeUniformDownscale(
        int naturalWidth,
        int naturalHeight,
        int maxWidth,
        int maxHeight,
        out int targetWidth,
        out int targetHeight)
    {
        bool clampW = maxWidth > 0 && naturalWidth > maxWidth;
        bool clampH = maxHeight > 0 && naturalHeight > maxHeight;
        if (!clampW && !clampH)
        {
            targetWidth = naturalWidth;
            targetHeight = naturalHeight;
            return 1f;
        }

        double scaleX = clampW ? (double)maxWidth / naturalWidth : 1.0;
        double scaleY = clampH ? (double)maxHeight / naturalHeight : 1.0;
        double scale = Math.Min(scaleX, scaleY);

        int w = Math.Max(1, (int)Math.Round(naturalWidth * scale));
        int h = Math.Max(1, (int)Math.Round(naturalHeight * scale));
        if (maxWidth > 0 && w > maxWidth)
        {
            w = maxWidth;
        }

        if (maxHeight > 0 && h > maxHeight)
        {
            h = maxHeight;
        }

        targetWidth = w;
        targetHeight = h;
        return (float)scale;
    }

    private static bool SwapsWidthAndHeight(SKEncodedOrigin origin) =>
        origin == SKEncodedOrigin.LeftTop ||
        origin == SKEncodedOrigin.RightTop ||
        origin == SKEncodedOrigin.RightBottom ||
        origin == SKEncodedOrigin.LeftBottom;

    private static SKMatrix BuildOrientationAndScaleMatrix(
        SKEncodedOrigin origin,
        int srcWidth,
        int srcHeight,
        int dstWidth,
        int dstHeight)
    {
        float w = dstWidth;
        float h = dstHeight;

        return origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(
                -w / srcWidth, 0f, w,
                0f, h / srcHeight, 0f,
                0f, 0f, 1f),

            SKEncodedOrigin.BottomRight => new SKMatrix(
                -w / srcWidth, 0f, w,
                0f, -h / srcHeight, h,
                0f, 0f, 1f),

            SKEncodedOrigin.BottomLeft => new SKMatrix(
                w / srcWidth, 0f, 0f,
                0f, -h / srcHeight, h,
                0f, 0f, 1f),

            SKEncodedOrigin.LeftTop => new SKMatrix(
                0f, w / srcHeight, 0f,
                h / srcWidth, 0f, 0f,
                0f, 0f, 1f),

            SKEncodedOrigin.RightTop => new SKMatrix(
                0f, -w / srcHeight, w,
                h / srcWidth, 0f, 0f,
                0f, 0f, 1f),

            SKEncodedOrigin.RightBottom => new SKMatrix(
                0f, -w / srcHeight, w,
                -h / srcWidth, 0f, h,
                0f, 0f, 1f),

            SKEncodedOrigin.LeftBottom => new SKMatrix(
                0f, w / srcHeight, 0f,
                -h / srcWidth, 0f, h,
                0f, 0f, 1f),

            _ => new SKMatrix(
                w / srcWidth, 0f, 0f,
                0f, h / srcHeight, 0f,
                0f, 0f, 1f)
        };
    }

    private readonly struct RetiredImage
    {
        public RetiredImage(SKImage image, long byteSize, long retiredAtTicks)
        {
            Image = image;
            ByteSize = byteSize;
            RetiredAtTicks = retiredAtTicks;
        }

        public SKImage Image { get; }
        public long ByteSize { get; }
        public long RetiredAtTicks { get; }
    }

    internal sealed class ImageHolder
    {
        public ImageHolder(SKImage image, long byteSize)
        {
            Image = image;
            ByteSize = byteSize;
            AllowDeferredRetirement = true;
        }

        public SKImage Image { get; }
        public long ByteSize { get; }
        public int ActiveLeases { get; set; }
        public bool AccessedWithoutLease { get; set; }
        public bool AllowDeferredRetirement { get; set; }
        public bool Retired { get; set; }
        public bool Disposed { get; set; }
    }

    private sealed class CacheEntry
    {
        public CacheEntry(Guid key, ImageHolder holder, long byteSize, long pixelVersion)
        {
            Key = key;
            Holder = holder;
            ByteSize = byteSize;
            PixelVersion = pixelVersion;
        }

        public Guid Key { get; }
        public ImageHolder Holder { get; set; }
        public long ByteSize { get; set; }
        public long PixelVersion { get; set; }
    }

    internal struct CacheLease : IDisposable
    {
        private SkiaImageCache? _owner;
        private ImageHolder? _holder;

        internal CacheLease(SkiaImageCache owner, ImageHolder holder)
        {
            _owner = owner;
            _holder = holder;
        }

        public readonly SKImage? Image => _holder?.Image;

        public void Dispose()
        {
            SkiaImageCache? owner = _owner;
            ImageHolder? holder = _holder;
            if (owner is null || holder is null)
            {
                return;
            }

            _owner = null;
            _holder = null;
            owner.ReleaseLease(holder);
        }
    }
}
