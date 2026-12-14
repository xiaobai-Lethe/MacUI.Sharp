using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace MacUI.Sharp.Skia;

/// <summary>
/// HarfBuzz complex-script text shaper powered by <see cref="SKShaper"/>, providing OpenType
/// shaping for RTL scripts (Arabic/Hebrew), Devanagari/Indic/Thai/Myanmar scripts, Emoji ZWJ
/// and skin-tone clusters, and programming/typographic ligatures with thread-safe per-typeface
/// shaper caching and graceful fallback when native HarfBuzz assets are unavailable.
/// </summary>
public sealed class SkiaHarfBuzzTextShaper : IMacTextShaper, IDisposable
{
    /// <summary>
    /// Default maximum number of cached <see cref="SKShaper"/> instances kept in memory before LRU eviction.
    /// </summary>
    public const int DefaultMaxCachedShapers = 64;

    /// <summary>
    /// Default maximum number of cached shaped/positioned <see cref="SKTextBlob"/> instances kept before LRU eviction.
    /// </summary>
    public const int DefaultMaxCachedTextBlobs = 512;

    /// <summary>
    /// Maximum text run length eligible for <see cref="SKTextBlob"/> caching (longer editor runs bypass caching).
    /// </summary>
    public const int MaxCachedBlobTextLength = 256;

    private const float GeometryEpsilon = 0.001f;
    private const float HundredthsScale = 100f;

    private readonly object _cacheSync = new();
    private readonly Dictionary<IntPtr, LinkedListNode<ShaperEntry>> _entries = new();
    private readonly LinkedList<ShaperEntry> _lruList = new();
    private readonly object _blobCacheSync = new();
    private readonly Dictionary<TextBlobCacheKey, LinkedListNode<TextBlobEntry>> _blobEntries = new();
    private readonly LinkedList<TextBlobEntry> _blobLruList = new();
    private readonly SkiaTypefaceCache _typefaceCache;
    private readonly SkiaTextMeasurer _textMeasurer;
    private readonly int _maxCachedShapers;
    private readonly int _maxCachedTextBlobs;
    private readonly bool _isSharedInstance;
    private int _nativeUnavailable;
    private bool _disposed;
    private bool _blobsDisposed;

    /// <summary>
    /// Gets the process-wide shared <see cref="SkiaHarfBuzzTextShaper"/> backed by
    /// <see cref="SkiaTypefaceCache.Shared"/>.
    /// </summary>
    public static SkiaHarfBuzzTextShaper Shared { get; } = new(
        SkiaTypefaceCache.Shared,
        DefaultMaxCachedShapers,
        isSharedInstance: true);

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaHarfBuzzTextShaper"/> instance.
    /// </summary>
    public SkiaHarfBuzzTextShaper(
        SkiaTypefaceCache? typefaceCache = null,
        int maxCachedShapers = DefaultMaxCachedShapers)
        : this(typefaceCache, maxCachedShapers, isSharedInstance: false)
    {
    }

    private SkiaHarfBuzzTextShaper(
        SkiaTypefaceCache? typefaceCache,
        int maxCachedShapers,
        bool isSharedInstance)
    {
        if (maxCachedShapers <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxCachedShapers),
                "Maximum cached shapers must be at least 1.");
        }

        _typefaceCache = typefaceCache ?? SkiaTypefaceCache.Shared;
        _textMeasurer = ReferenceEquals(_typefaceCache, SkiaTypefaceCache.Shared)
            ? SkiaTextMeasurer.Shared
            : new SkiaTextMeasurer(_typefaceCache);
        _maxCachedShapers = maxCachedShapers;
        _maxCachedTextBlobs = DefaultMaxCachedTextBlobs;
        _isSharedInstance = isSharedInstance;
    }

    /// <summary>
    /// Registers <see cref="Shared"/> as <see cref="MacTextMetrics.TextShaper"/> when no shaper
    /// has been configured yet.
    /// </summary>
    public static void EnsureRegistered()
    {
        MacTextMetrics.TextShaper ??= Shared;
    }

    /// <summary>
    /// Gets a value indicating whether native HarfBuzz shaping is currently available on this host.
    /// </summary>
    public bool IsHarfBuzzAvailable => Volatile.Read(ref _nativeUnavailable) == 0;

    /// <summary>
    /// Gets the number of <see cref="SKShaper"/> instances currently cached.
    /// </summary>
    public int CachedShaperCount
    {
        get
        {
            lock (_cacheSync)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the number of <see cref="SKTextBlob"/> instances currently cached.
    /// </summary>
    public int CachedTextBlobCount
    {
        get
        {
            lock (_blobCacheSync)
            {
                return _blobEntries.Count;
            }
        }
    }

    /// <inheritdoc />
    public bool RequiresComplexShaping(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        AnalyzeText(
            text,
            out bool containsRtl,
            out bool containsComplexScript,
            out bool hasComplexEmoji,
            out bool hasProgrammingLigature,
            out bool hasTypographicLigature,
            out _);

        return containsRtl ||
               containsComplexScript ||
               hasComplexEmoji ||
               hasProgrammingLigature ||
               hasTypographicLigature;
    }

    /// <summary>
    /// Determines whether <paramref name="text"/> requires HarfBuzz shaping given an optional
    /// <see cref="MacTextStyle"/> font context.
    /// </summary>
    public bool RequiresComplexShaping(string text, MacTextStyle? style)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        AnalyzeText(
            text,
            out bool containsRtl,
            out bool containsComplexScript,
            out bool hasComplexEmoji,
            out bool hasProgrammingLigature,
            out bool hasTypographicLigature,
            out _);

        if (containsRtl || containsComplexScript || hasComplexEmoji || hasProgrammingLigature)
        {
            return true;
        }

        if (hasTypographicLigature)
        {
            return style is null || !IsMonospaceOrCodeFont(style.FontFamily);
        }

        return false;
    }

    /// <inheritdoc />
    public MacTextShapingResult Shape(string text, MacTextStyle style)
    {
        if (style is null)
        {
            throw new ArgumentNullException(nameof(style));
        }

        if (string.IsNullOrEmpty(text))
        {
            return new MacTextShapingResult(
                advanceWidth: 0f,
                glyphCount: 0,
                containsRtl: false,
                hasComplexEmoji: false,
                hasLigatures: false,
                usedHarfBuzz: false);
        }

        AnalyzeText(
            text,
            out bool containsRtl,
            out bool containsComplexScript,
            out bool hasComplexEmoji,
            out bool hasProgrammingLigature,
            out bool hasTypographicLigature,
            out int codePointCount);

        bool isMonospace = IsMonospaceOrCodeFont(style.FontFamily);
        using SkiaFontCache.FontLease primaryLease = _textMeasurer.AcquirePrimaryFont(style, text);
        SKFont primaryFont = primaryLease.Font;

        bool usedHarfBuzz = false;
        float advanceWidth = 0f;
        int glyphCount = 0;

        if (Volatile.Read(ref _nativeUnavailable) == 0)
        {
            if (_textMeasurer.TryGetFallbackRuns(text, primaryFont, style, out List<SkiaTextMeasurer.TextRun>? runs) &&
                runs is not null)
            {
                if (TryShapeMultiRun(text, runs, primaryFont, out float multiAdvance, out int multiGlyphs))
                {
                    usedHarfBuzz = true;
                    advanceWidth = multiAdvance;
                    glyphCount = multiGlyphs;
                }
            }
            else if (TryShapeSingleRun(text, primaryFont, out SKShaper.Result? singleResult) &&
                     singleResult is not null &&
                     singleResult.Codepoints is not null)
            {
                usedHarfBuzz = true;
                advanceWidth = SanitizeAdvance(singleResult.Width);
                glyphCount = singleResult.Codepoints.Length;
            }
        }

        if (!usedHarfBuzz)
        {
            advanceWidth = MeasureFallback(text, primaryFont, style, out glyphCount);
            if (glyphCount <= 0)
            {
                glyphCount = codePointCount;
            }
        }

        bool observedLigatureReduction =
            usedHarfBuzz &&
            !hasComplexEmoji &&
            !containsComplexScript &&
            !containsRtl &&
            glyphCount > 0 &&
            glyphCount < codePointCount;

        bool hasLigatures =
            hasProgrammingLigature ||
            (!isMonospace && hasTypographicLigature) ||
            observedLigatureReduction;

        return new MacTextShapingResult(
            advanceWidth: Math.Max(0f, advanceWidth),
            glyphCount: Math.Max(0, glyphCount),
            containsRtl: containsRtl,
            hasComplexEmoji: hasComplexEmoji,
            hasLigatures: hasLigatures,
            usedHarfBuzz: usedHarfBuzz);
    }

    /// <summary>
    /// Retrieves or builds a cached HarfBuzz-shaped <see cref="SKTextBlob"/> anchored at origin <c>(0, 0)</c>
    /// and invokes <paramref name="action"/> with the borrowed blob and its horizontal advance width.
    /// The blob's native lifetime is lease-protected so concurrent LRU eviction never disposes it mid-draw.
    /// Callers MUST NOT dispose the supplied <see cref="SKTextBlob"/>.
    /// </summary>
    public bool WithShapedTextBlob(
        string text,
        SKFont font,
        Action<SKTextBlob, float> action,
        float letterSpacing = 0f)
    {
        if (action is null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        using TextBlobLease lease = TryAcquireTextBlob(text, font, useHarfBuzz: true, letterSpacing: letterSpacing);
        if (!lease.IsValid)
        {
            return false;
        }

        action(lease.Blob!, lease.AdvanceWidth);
        return true;
    }

    /// <summary>
    /// Acquires a zero-allocation reference-counted lease for a cached (or uncached when longer than
    /// <see cref="MaxCachedBlobTextLength"/>) <see cref="SKTextBlob"/> anchored at origin <c>(0, 0)</c>.
    /// </summary>
    internal TextBlobLease TryAcquireTextBlob(
        string text,
        SKFont font,
        bool useHarfBuzz,
        float letterSpacing = 0f)
    {
        if (string.IsNullOrEmpty(text) || font is null)
        {
            return default;
        }

        if (useHarfBuzz && Volatile.Read(ref _nativeUnavailable) != 0)
        {
            return default;
        }

        bool hasLetterSpacing = !float.IsNaN(letterSpacing) &&
                                !float.IsInfinity(letterSpacing) &&
                                Math.Abs(letterSpacing) >= GeometryEpsilon;
        float effectiveSpacing = hasLetterSpacing ? letterSpacing : 0f;

        if (text.Length > MaxCachedBlobTextLength)
        {
            SKTextBlob? uncached = BuildTextBlob(text, font, useHarfBuzz, effectiveSpacing, out float uncachedAdvance);
            return uncached is not null
                ? new TextBlobLease(owner: null, entry: null, uncached, uncachedAdvance)
                : default;
        }

        SKTypeface typeface = font.Typeface ?? SKTypeface.Default;
        IntPtr handle = typeface.Handle;
        if (handle == IntPtr.Zero)
        {
            return default;
        }

        TextBlobCacheKey key = BuildTextBlobKey(text, handle, font, useHarfBuzz, effectiveSpacing);
        SKTextBlob? staleToDispose = null;

        lock (_blobCacheSync)
        {
            if (_blobsDisposed)
            {
                return default;
            }

            if (_blobEntries.TryGetValue(key, out LinkedListNode<TextBlobEntry>? existingNode))
            {
                if (ReferenceEquals(existingNode.Value.Typeface, typeface) &&
                    existingNode.Value.Typeface.Handle == handle)
                {
                    PromoteBlobToMostRecentLocked(existingNode);
                    existingNode.Value.ActiveLeases++;
                    return new TextBlobLease(this, existingNode.Value, existingNode.Value.Blob, existingNode.Value.AdvanceWidth);
                }

                // Stale typeface handle reused after an ephemeral typeface was disposed.
                _blobEntries.Remove(key);
                _blobLruList.Remove(existingNode);
                staleToDispose = MarkBlobEntryEvictedLocked(existingNode.Value);
            }
        }

        staleToDispose?.Dispose();

        // Shape and construct SKTextBlob outside the cache lock.
        SKTextBlob? built = BuildTextBlob(text, font, useHarfBuzz, effectiveSpacing, out float builtAdvance);
        if (built is null)
        {
            return default;
        }

        List<SKTextBlob>? evictedBlobs = null;
        SKTextBlob? duplicateToDispose = null;
        TextBlobEntry? resultEntry = null;

        lock (_blobCacheSync)
        {
            if (_blobsDisposed)
            {
                duplicateToDispose = built;
            }
            else if (_blobEntries.TryGetValue(key, out LinkedListNode<TextBlobEntry>? racedNode) &&
                     ReferenceEquals(racedNode.Value.Typeface, typeface) &&
                     racedNode.Value.Typeface.Handle == handle)
            {
                duplicateToDispose = built;
                PromoteBlobToMostRecentLocked(racedNode);
                racedNode.Value.ActiveLeases++;
                resultEntry = racedNode.Value;
            }
            else
            {
                if (_blobEntries.TryGetValue(key, out LinkedListNode<TextBlobEntry>? oldNode))
                {
                    _blobEntries.Remove(key);
                    _blobLruList.Remove(oldNode);
                    SKTextBlob? oldBlob = MarkBlobEntryEvictedLocked(oldNode.Value);
                    if (oldBlob is not null)
                    {
                        evictedBlobs ??= new List<SKTextBlob>();
                        evictedBlobs.Add(oldBlob);
                    }
                }

                var entry = new TextBlobEntry(key, typeface, built, builtAdvance)
                {
                    ActiveLeases = 1
                };
                var node = new LinkedListNode<TextBlobEntry>(entry);
                _blobLruList.AddFirst(node);
                _blobEntries[key] = node;
                resultEntry = entry;

                while (_blobEntries.Count > _maxCachedTextBlobs && _blobLruList.Last is not null)
                {
                    LinkedListNode<TextBlobEntry> oldest = _blobLruList.Last;
                    _blobLruList.RemoveLast();
                    _blobEntries.Remove(oldest.Value.Key);

                    SKTextBlob? evicted = MarkBlobEntryEvictedLocked(oldest.Value);
                    if (evicted is not null)
                    {
                        evictedBlobs ??= new List<SKTextBlob>();
                        evictedBlobs.Add(evicted);
                    }
                }
            }
        }

        duplicateToDispose?.Dispose();
        DisposeTextBlobs(evictedBlobs);

        return resultEntry is not null
            ? new TextBlobLease(this, resultEntry, resultEntry.Blob, resultEntry.AdvanceWidth)
            : default;
    }

    /// <summary>
    /// Shapes <paramref name="text"/> with HarfBuzz using <paramref name="font"/> and builds a
    /// positioned <see cref="SKTextBlob"/> anchored at origin <c>(0, 0)</c> for direct rendering
    /// on <see cref="SKCanvas"/>. Returns <see langword="null"/> if HarfBuzz is unavailable or
    /// shaping cannot produce a valid run.
    /// </summary>
    internal SKTextBlob? TryShapeToTextBlob(string text, SKFont font, out float advanceWidth) =>
        BuildHarfBuzzTextBlob(text, font, letterSpacing: 0f, out advanceWidth);

    /// <summary>
    /// Measures the HarfBuzz-shaped horizontal advance width for a single-typeface run without
    /// allocating an <see cref="SKTextBlob"/>.
    /// </summary>
    internal bool TryMeasureShapedWidth(string text, SKFont font, out float advanceWidth)
    {
        advanceWidth = 0f;
        if (string.IsNullOrEmpty(text) || font is null || Volatile.Read(ref _nativeUnavailable) != 0)
        {
            return false;
        }

        // Fast path: reuse cached shaped advance width if this run is already in the SKTextBlob cache.
        if (text.Length <= MaxCachedBlobTextLength)
        {
            SKTypeface typeface = font.Typeface ?? SKTypeface.Default;
            IntPtr handle = typeface.Handle;
            if (handle != IntPtr.Zero)
            {
                TextBlobCacheKey key = BuildTextBlobKey(text, handle, font, useHarfBuzz: true, letterSpacing: 0f);
                lock (_blobCacheSync)
                {
                    if (!_blobsDisposed &&
                        _blobEntries.TryGetValue(key, out LinkedListNode<TextBlobEntry>? cachedNode) &&
                        ReferenceEquals(cachedNode.Value.Typeface, typeface) &&
                        cachedNode.Value.Typeface.Handle == handle)
                    {
                        PromoteBlobToMostRecentLocked(cachedNode);
                        advanceWidth = cachedNode.Value.AdvanceWidth;
                        return true;
                    }
                }
            }
        }

        if (!TryShapeSingleRun(text, font, out SKShaper.Result? shaped) ||
            shaped is null ||
            shaped.Codepoints is null ||
            shaped.Codepoints.Length == 0)
        {
            return false;
        }

        advanceWidth = SanitizeAdvance(shaped.Width);
        return true;
    }

    /// <summary>
    /// Clears and disposes all cached <see cref="SKShaper"/> and <see cref="SKTextBlob"/> instances
    /// currently held by this shaper.
    /// </summary>
    public void ClearCache()
    {
        List<SKShaper>? shapersToDispose = null;
        List<SKTextBlob>? blobsToDispose = null;

        lock (_cacheSync)
        {
            if (!_disposed && _entries.Count > 0)
            {
                shapersToDispose = new List<SKShaper>(_entries.Count);
                foreach (ShaperEntry entry in _lruList)
                {
                    SKShaper? shaper = MarkEntryEvictedLocked(entry);
                    if (shaper is not null)
                    {
                        shapersToDispose.Add(shaper);
                    }
                }

                _entries.Clear();
                _lruList.Clear();
            }
        }

        lock (_blobCacheSync)
        {
            if (!_blobsDisposed && _blobEntries.Count > 0)
            {
                blobsToDispose = new List<SKTextBlob>(_blobEntries.Count);
                foreach (TextBlobEntry entry in _blobLruList)
                {
                    SKTextBlob? blob = MarkBlobEntryEvictedLocked(entry);
                    if (blob is not null)
                    {
                        blobsToDispose.Add(blob);
                    }
                }

                _blobEntries.Clear();
                _blobLruList.Clear();
            }
        }

        DisposeShapers(shapersToDispose);
        DisposeTextBlobs(blobsToDispose);
    }

    /// <summary>
    /// Releases all cached <see cref="SKShaper"/> and <see cref="SKTextBlob"/> instances owned by this instance.
    /// Calling <see cref="Dispose"/> on <see cref="Shared"/> is a safe no-op.
    /// </summary>
    public void Dispose()
    {
        if (_isSharedInstance)
        {
            return;
        }

        List<SKShaper>? shapersToDispose = null;
        List<SKTextBlob>? blobsToDispose = null;

        lock (_cacheSync)
        {
            if (!_disposed)
            {
                _disposed = true;
                if (_lruList.Count > 0)
                {
                    shapersToDispose = new List<SKShaper>(_lruList.Count);
                    foreach (ShaperEntry entry in _lruList)
                    {
                        SKShaper? shaper = MarkEntryEvictedLocked(entry);
                        if (shaper is not null)
                        {
                            shapersToDispose.Add(shaper);
                        }
                    }
                }

                _entries.Clear();
                _lruList.Clear();
            }
        }

        lock (_blobCacheSync)
        {
            if (!_blobsDisposed)
            {
                _blobsDisposed = true;
                if (_blobLruList.Count > 0)
                {
                    blobsToDispose = new List<SKTextBlob>(_blobLruList.Count);
                    foreach (TextBlobEntry entry in _blobLruList)
                    {
                        SKTextBlob? blob = MarkBlobEntryEvictedLocked(entry);
                        if (blob is not null)
                        {
                            blobsToDispose.Add(blob);
                        }
                    }
                }

                _blobEntries.Clear();
                _blobLruList.Clear();
            }
        }

        DisposeShapers(shapersToDispose);
        DisposeTextBlobs(blobsToDispose);
    }

    private bool TryShapeMultiRun(
        string text,
        List<SkiaTextMeasurer.TextRun> runs,
        SKFont primaryFont,
        out float totalAdvanceWidth,
        out int totalGlyphCount)
    {
        totalAdvanceWidth = 0f;
        totalGlyphCount = 0;

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        for (int r = 0; r < runs.Count; r++)
        {
            SkiaTextMeasurer.TextRun run = runs[r];
            string segment = text.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            SkiaFontCache.FontLease runLease = usePrimary ? default : SkiaTextMeasurer.AcquireFont(run.Typeface, primaryFont.Size);
            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runLease.Font;
                if (!TryShapeSingleRun(segment, activeFont, out SKShaper.Result? runResult) ||
                    runResult is null ||
                    runResult.Codepoints is null)
                {
                    return false;
                }

                totalAdvanceWidth += SanitizeAdvance(runResult.Width);
                totalGlyphCount += runResult.Codepoints.Length;
            }
            finally
            {
                runLease.Dispose();
            }
        }

        return true;
    }

    private bool TryShapeSingleRun(string text, SKFont font, out SKShaper.Result? result)
    {
        result = null;
        if (Volatile.Read(ref _nativeUnavailable) != 0)
        {
            return false;
        }

        SKTypeface typeface = font.Typeface ?? SKTypeface.Default;
        if (typeface is null || typeface.Handle == IntPtr.Zero)
        {
            return false;
        }

        ShaperEntry? entry = AcquireShaperEntry(typeface);
        if (entry is null)
        {
            return false;
        }

        try
        {
            // SKShaper mutates its underlying HarfBuzzSharp.Font scale per font.Size,
            // so serialize shaping calls per cached SKShaper instance.
            lock (entry.ShapeLock)
            {
                result = entry.Shaper.Shape(text, font);
            }

            return result is not null;
        }
        catch (Exception ex) when (IsNativeHarfBuzzLoadFailure(ex))
        {
            Volatile.Write(ref _nativeUnavailable, 1);
            return false;
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleaseShaperLease(entry);
        }
    }

    private ShaperEntry? AcquireShaperEntry(SKTypeface typeface)
    {
        IntPtr handle = typeface.Handle;
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        SKShaper? staleToDispose = null;

        lock (_cacheSync)
        {
            if (_disposed)
            {
                return null;
            }

            if (_entries.TryGetValue(handle, out LinkedListNode<ShaperEntry>? existingNode))
            {
                if (ReferenceEquals(existingNode.Value.Typeface, typeface) &&
                    existingNode.Value.Typeface.Handle == handle)
                {
                    PromoteToMostRecentLocked(existingNode);
                    existingNode.Value.ActiveLeases++;
                    return existingNode.Value;
                }

                // Stale handle reused after an ephemeral typeface was disposed; evict it cleanly.
                _entries.Remove(handle);
                _lruList.Remove(existingNode);
                staleToDispose = MarkEntryEvictedLocked(existingNode.Value);
            }
        }

        staleToDispose?.Dispose();

        // Construct SKShaper outside the cache lock to keep lookups uncontended.
        SKShaper? created;
        try
        {
            created = new SKShaper(typeface);
        }
        catch (Exception ex) when (IsNativeHarfBuzzLoadFailure(ex))
        {
            Volatile.Write(ref _nativeUnavailable, 1);
            return null;
        }
        catch
        {
            return null;
        }

        List<SKShaper>? evictedShapers = null;
        SKShaper? duplicateToDispose = null;
        ShaperEntry? resultEntry = null;

        lock (_cacheSync)
        {
            if (_disposed)
            {
                duplicateToDispose = created;
            }
            else if (_entries.TryGetValue(handle, out LinkedListNode<ShaperEntry>? racedNode) &&
                     ReferenceEquals(racedNode.Value.Typeface, typeface))
            {
                duplicateToDispose = created;
                PromoteToMostRecentLocked(racedNode);
                racedNode.Value.ActiveLeases++;
                resultEntry = racedNode.Value;
            }
            else
            {
                if (_entries.TryGetValue(handle, out LinkedListNode<ShaperEntry>? oldNode))
                {
                    _entries.Remove(handle);
                    _lruList.Remove(oldNode);
                    SKShaper? oldShaper = MarkEntryEvictedLocked(oldNode.Value);
                    if (oldShaper is not null)
                    {
                        evictedShapers ??= new List<SKShaper>();
                        evictedShapers.Add(oldShaper);
                    }
                }

                var entry = new ShaperEntry(handle, typeface, created)
                {
                    ActiveLeases = 1
                };
                var node = new LinkedListNode<ShaperEntry>(entry);
                _lruList.AddFirst(node);
                _entries[handle] = node;
                resultEntry = entry;

                while (_entries.Count > _maxCachedShapers && _lruList.Last is not null)
                {
                    LinkedListNode<ShaperEntry> oldest = _lruList.Last;
                    _lruList.RemoveLast();
                    _entries.Remove(oldest.Value.Handle);

                    SKShaper? evicted = MarkEntryEvictedLocked(oldest.Value);
                    if (evicted is not null)
                    {
                        evictedShapers ??= new List<SKShaper>();
                        evictedShapers.Add(evicted);
                    }
                }
            }
        }

        duplicateToDispose?.Dispose();
        DisposeShapers(evictedShapers);
        return resultEntry;
    }

    private void ReleaseShaperLease(ShaperEntry entry)
    {
        SKShaper? toDispose = null;

        lock (_cacheSync)
        {
            if (entry.ActiveLeases > 0)
            {
                entry.ActiveLeases--;
            }

            if (entry.Evicted && entry.ActiveLeases == 0 && !entry.Disposed)
            {
                entry.Disposed = true;
                toDispose = entry.Shaper;
            }
        }

        toDispose?.Dispose();
    }

    private void PromoteToMostRecentLocked(LinkedListNode<ShaperEntry> node)
    {
        if (!ReferenceEquals(_lruList.First, node))
        {
            _lruList.Remove(node);
            _lruList.AddFirst(node);
        }
    }

    private static SKShaper? MarkEntryEvictedLocked(ShaperEntry entry)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            return entry.Shaper;
        }

        return null;
    }

    private static void DisposeShapers(List<SKShaper>? shapers)
    {
        if (shapers is null)
        {
            return;
        }

        for (int i = 0; i < shapers.Count; i++)
        {
            shapers[i].Dispose();
        }
    }

    private float MeasureFallback(string text, SKFont primaryFont, MacTextStyle style, out int glyphCount)
    {
        if (!_textMeasurer.TryGetFallbackRuns(text, primaryFont, style, out List<SkiaTextMeasurer.TextRun>? runs) ||
            runs is null)
        {
            ushort[] glyphs = primaryFont.GetGlyphs(text);
            glyphCount = glyphs.Length;
            return SanitizeAdvance(primaryFont.MeasureText(text));
        }

        SKTypeface primaryTypeface = primaryFont.Typeface ?? SKTypeface.Default;
        float totalWidth = 0f;
        int totalGlyphs = 0;

        for (int r = 0; r < runs.Count; r++)
        {
            SkiaTextMeasurer.TextRun run = runs[r];
            string segment = text.Substring(run.Start, run.Length);
            bool usePrimary = run.Typeface.Handle == primaryTypeface.Handle;
            SkiaFontCache.FontLease runLease = usePrimary ? default : SkiaTextMeasurer.AcquireFont(run.Typeface, primaryFont.Size);
            try
            {
                SKFont activeFont = usePrimary ? primaryFont : runLease.Font;
                totalWidth += SanitizeAdvance(activeFont.MeasureText(segment));
                totalGlyphs += activeFont.GetGlyphs(segment).Length;
            }
            finally
            {
                runLease.Dispose();
            }
        }

        glyphCount = totalGlyphs;
        return totalWidth;
    }

    private static void AnalyzeText(
        string text,
        out bool containsRtl,
        out bool containsComplexScript,
        out bool hasComplexEmoji,
        out bool hasProgrammingLigature,
        out bool hasTypographicLigature,
        out int codePointCount)
    {
        containsRtl = false;
        containsComplexScript = false;
        hasComplexEmoji = false;
        hasProgrammingLigature = false;
        hasTypographicLigature = false;
        codePointCount = 0;

        int len = text.Length;
        for (int i = 0; i < len; i++)
        {
            char ch = text[i];
            int codePoint;
            if (char.IsHighSurrogate(ch) && i + 1 < len && char.IsLowSurrogate(text[i + 1]))
            {
                codePoint = char.ConvertToUtf32(ch, text[i + 1]);
                i++;
            }
            else
            {
                codePoint = ch;
            }

            codePointCount++;

            if (!containsRtl && IsRtlCodePoint(codePoint))
            {
                containsRtl = true;
            }

            if (!containsComplexScript && IsComplexIndicOrSeaCodePoint(codePoint))
            {
                containsComplexScript = true;
            }

            if (!hasComplexEmoji && IsComplexEmojiCodePoint(codePoint))
            {
                hasComplexEmoji = true;
            }

            if (codePoint < 0x80 && i + 1 < len)
            {
                char next = text[i + 1];

                if (!hasProgrammingLigature)
                {
                    if ((ch == '-' && next == '>') ||
                        (ch == '=' && next == '>') ||
                        (ch == '!' && next == '=') ||
                        (ch == '<' && next == '=') ||
                        (ch == '>' && next == '=') ||
                        (ch == '=' && next == '=' && i + 2 < len && text[i + 2] == '='))
                    {
                        hasProgrammingLigature = true;
                    }
                }

                if (!hasTypographicLigature && ch == 'f' && (next == 'i' || next == 'l'))
                {
                    hasTypographicLigature = true;
                }
            }
        }
    }

    private static bool IsRtlCodePoint(int cp) =>
        // Hebrew (0590–05FF) + Hebrew Presentation Forms (FB1D–FB4F)
        (cp >= 0x0590 && cp <= 0x05FF) ||
        (cp >= 0xFB1D && cp <= 0xFB4F) ||
        // Arabic (0600–06FF) & Arabic Supplement (0750–077F)
        (cp >= 0x0600 && cp <= 0x06FF) ||
        (cp >= 0x0750 && cp <= 0x077F) ||
        // Arabic Extended-B / Extended-A (0870–08FF, includes 08A0–08FF)
        (cp >= 0x0870 && cp <= 0x08FF) ||
        // Arabic Presentation Forms-A (FB50–FDFF) & Forms-B (FE70–FEFE; excludes U+FEFF BOM)
        (cp >= 0xFB50 && cp <= 0xFDFF) ||
        (cp >= 0xFE70 && cp <= 0xFEFE) ||
        // Explicit BiDi RTL control characters (RLM, RLE, RLO, RLI)
        cp == 0x200F ||
        cp == 0x202B ||
        cp == 0x202E ||
        cp == 0x2067;

    private static bool IsComplexIndicOrSeaCodePoint(int cp) =>
        // Devanagari, Bengali, Gurmukhi, Gujarati, Oriya, Tamil, Telugu, Kannada, Malayalam, Sinhala, Thai (0900–0E7F)
        // plus Lao (0E80–0EFF), Tibetan (0F00–0FFF), and Myanmar (1000–109F)
        (cp >= 0x0900 && cp <= 0x109F) ||
        // Khmer (1780–17FF)
        (cp >= 0x1780 && cp <= 0x17FF) ||
        // Vedic Extensions (1CD0–1CFF), Devanagari Extended (A8E0–A8FF), Myanmar Extended-A/B
        (cp >= 0x1CD0 && cp <= 0x1CFF) ||
        (cp >= 0xA8E0 && cp <= 0xA8FF) ||
        (cp >= 0xA9E0 && cp <= 0xA9FF) ||
        (cp >= 0xAA60 && cp <= 0xAA7F);

    private static bool IsComplexEmojiCodePoint(int cp) =>
        // Emoji ZWJ, Emoji Variation Selector-16, Combining Enclosing Keycap
        cp == 0x200D ||
        cp == 0xFE0F ||
        cp == 0x20E3 ||
        // Fitzpatrick skin-tone modifiers (U+1F3FB..U+1F3FF)
        (cp >= 0x1F3FB && cp <= 0x1F3FF) ||
        // Regional indicator symbols for country flags (U+1F1E6..U+1F1FF)
        (cp >= 0x1F1E6 && cp <= 0x1F1FF) ||
        // Unicode tag characters for subdivision flags (U+E0020..U+E007F)
        (cp >= 0xE0020 && cp <= 0xE007F);

    private static bool IsMonospaceOrCodeFont(string? fontFamily)
    {
        if (string.IsNullOrEmpty(fontFamily))
        {
            return false;
        }

        string family = fontFamily!;
        return family.IndexOf("Mono", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Code", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Consolas", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Menlo", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Courier", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Cascadia", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Fira", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Iosevka", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Hack", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static float SanitizeAdvance(float width) =>
        float.IsNaN(width) || float.IsInfinity(width) || width < 0f ? 0f : width;

    private static bool IsNativeHarfBuzzLoadFailure(Exception ex)
    {
        Exception? current = ex;
        while (current is not null)
        {
            if (current is DllNotFoundException ||
                current is EntryPointNotFoundException ||
                current is BadImageFormatException)
            {
                return true;
            }

            current = current.InnerException;
        }

        return false;
    }

    private SKTextBlob? BuildTextBlob(
        string text,
        SKFont font,
        bool useHarfBuzz,
        float letterSpacing,
        out float advanceWidth)
    {
        if (useHarfBuzz)
        {
            return BuildHarfBuzzTextBlob(text, font, letterSpacing, out advanceWidth);
        }

        advanceWidth = 0f;
        if (string.IsNullOrEmpty(text) || font is null)
        {
            return null;
        }

        if (Math.Abs(letterSpacing) < GeometryEpsilon)
        {
            SKTextBlob? simpleBlob = SKTextBlob.Create(text, font, SKPoint.Empty);
            if (simpleBlob is null)
            {
                return null;
            }

            advanceWidth = SanitizeAdvance(font.MeasureText(text));
            return simpleBlob;
        }

        float[] widths = font.GetGlyphWidths(text);
        if (widths.Length == 0)
        {
            return null;
        }

        var xPositions = new float[widths.Length];
        float cursor = 0f;
        for (int i = 0; i < widths.Length; i++)
        {
            xPositions[i] = cursor;
            cursor += widths[i] + letterSpacing;
        }

        SKTextBlob? spacedBlob = SKTextBlob.CreateHorizontal(text, font, xPositions, 0f);
        if (spacedBlob is null)
        {
            return null;
        }

        advanceWidth = SkiaTextMeasurer.ComputeGlyphTotalWidth(widths, letterSpacing);
        return spacedBlob;
    }

    private SKTextBlob? BuildHarfBuzzTextBlob(
        string text,
        SKFont font,
        float letterSpacing,
        out float advanceWidth)
    {
        advanceWidth = 0f;
        if (string.IsNullOrEmpty(text) || font is null || Volatile.Read(ref _nativeUnavailable) != 0)
        {
            return null;
        }

        if (!TryShapeSingleRun(text, font, out SKShaper.Result? shaped) || shaped is null)
        {
            return null;
        }

        uint[]? codepoints = shaped.Codepoints;
        SKPoint[]? points = shaped.Points;
        if (codepoints is null || points is null || codepoints.Length == 0 || codepoints.Length != points.Length)
        {
            return null;
        }

        int count = codepoints.Length;
        var glyphs = new ushort[count];
        for (int i = 0; i < count; i++)
        {
            glyphs[i] = unchecked((ushort)codepoints[i]);
        }

        using var builder = new SKTextBlobBuilder();
        SKPositionedRunBuffer runBuffer = builder.AllocatePositionedRun(font, count);
        runBuffer.SetGlyphs(glyphs);

        bool hasLetterSpacing = Math.Abs(letterSpacing) >= GeometryEpsilon;
        if (hasLetterSpacing && count > 1)
        {
            var adjustedPoints = new SKPoint[count];
            for (int i = 0; i < count; i++)
            {
                adjustedPoints[i] = new SKPoint(points[i].X + (i * letterSpacing), points[i].Y);
            }

            runBuffer.SetPositions(adjustedPoints);
            advanceWidth = Math.Max(0f, SanitizeAdvance(shaped.Width) + ((count - 1) * letterSpacing));
        }
        else
        {
            runBuffer.SetPositions(points);
            advanceWidth = SanitizeAdvance(shaped.Width);
        }

        return builder.Build();
    }

    private static TextBlobCacheKey BuildTextBlobKey(
        string text,
        IntPtr typefaceHandle,
        SKFont font,
        bool useHarfBuzz,
        float letterSpacing)
    {
        int sizeQ = Math.Max(1, (int)Math.Round(font.Size * HundredthsScale, MidpointRounding.AwayFromZero));
        int letterSpacingQ = Math.Abs(letterSpacing) < GeometryEpsilon
            ? 0
            : (int)Math.Round(letterSpacing * HundredthsScale, MidpointRounding.AwayFromZero);

        byte flags = (byte)((font.Subpixel ? 1 : 0) |
                            (font.BaselineSnap ? 2 : 0) |
                            (useHarfBuzz ? 4 : 0) |
                            (((int)font.Edging & 0x3) << 3) |
                            (((int)font.Hinting & 0x3) << 5));

        return new TextBlobCacheKey(text, typefaceHandle, sizeQ, letterSpacingQ, flags);
    }

    private void ReleaseBlobLease(TextBlobEntry entry)
    {
        SKTextBlob? toDispose = null;

        lock (_blobCacheSync)
        {
            if (entry.ActiveLeases > 0)
            {
                entry.ActiveLeases--;
            }

            if (entry.Evicted && entry.ActiveLeases == 0 && !entry.Disposed)
            {
                entry.Disposed = true;
                toDispose = entry.Blob;
            }
        }

        toDispose?.Dispose();
    }

    private void PromoteBlobToMostRecentLocked(LinkedListNode<TextBlobEntry> node)
    {
        if (!ReferenceEquals(_blobLruList.First, node))
        {
            _blobLruList.Remove(node);
            _blobLruList.AddFirst(node);
        }
    }

    private static SKTextBlob? MarkBlobEntryEvictedLocked(TextBlobEntry entry)
    {
        entry.Evicted = true;
        if (entry.ActiveLeases == 0 && !entry.Disposed)
        {
            entry.Disposed = true;
            return entry.Blob;
        }

        return null;
    }

    private static void DisposeTextBlobs(List<SKTextBlob>? blobs)
    {
        if (blobs is null)
        {
            return;
        }

        for (int i = 0; i < blobs.Count; i++)
        {
            blobs[i].Dispose();
        }
    }

    internal readonly struct TextBlobLease : IDisposable
    {
        private readonly SkiaHarfBuzzTextShaper? _owner;
        private readonly TextBlobEntry? _entry;
        private readonly SKTextBlob? _blob;

        public TextBlobLease(SkiaHarfBuzzTextShaper? owner, TextBlobEntry? entry, SKTextBlob? blob, float advanceWidth)
        {
            _owner = owner;
            _entry = entry;
            _blob = blob;
            AdvanceWidth = advanceWidth;
        }

        public bool IsValid => _blob is not null;
        public SKTextBlob? Blob => _blob;
        public float AdvanceWidth { get; }

        public void Dispose()
        {
            if (_owner is not null && _entry is not null)
            {
                _owner.ReleaseBlobLease(_entry);
            }
            else if (_owner is null && _blob is not null)
            {
                _blob.Dispose();
            }
        }
    }

    internal readonly struct TextBlobCacheKey : IEquatable<TextBlobCacheKey>
    {
        public TextBlobCacheKey(
            string text,
            IntPtr typefaceHandle,
            int fontSizeHundredths,
            int letterSpacingHundredths,
            byte fontFlags)
        {
            Text = text;
            TypefaceHandle = typefaceHandle;
            FontSizeHundredths = fontSizeHundredths;
            LetterSpacingHundredths = letterSpacingHundredths;
            FontFlags = fontFlags;
        }

        public string Text { get; }
        public IntPtr TypefaceHandle { get; }
        public int FontSizeHundredths { get; }
        public int LetterSpacingHundredths { get; }
        public byte FontFlags { get; }

        public bool Equals(TextBlobCacheKey other) =>
            TypefaceHandle == other.TypefaceHandle &&
            FontSizeHundredths == other.FontSizeHundredths &&
            LetterSpacingHundredths == other.LetterSpacingHundredths &&
            FontFlags == other.FontFlags &&
            string.Equals(Text, other.Text, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is TextBlobCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(Text);
                hash = (hash * 31) + TypefaceHandle.GetHashCode();
                hash = (hash * 31) + FontSizeHundredths;
                hash = (hash * 31) + LetterSpacingHundredths;
                hash = (hash * 31) + FontFlags;
                return hash;
            }
        }
    }

    internal sealed class TextBlobEntry
    {
        public TextBlobEntry(TextBlobCacheKey key, SKTypeface typeface, SKTextBlob blob, float advanceWidth)
        {
            Key = key;
            Typeface = typeface;
            Blob = blob;
            AdvanceWidth = advanceWidth;
        }

        public TextBlobCacheKey Key { get; }
        public SKTypeface Typeface { get; }
        public SKTextBlob Blob { get; }
        public float AdvanceWidth { get; }
        public int ActiveLeases { get; set; }
        public bool Evicted { get; set; }
        public bool Disposed { get; set; }
    }

    private sealed class ShaperEntry
    {
        public ShaperEntry(IntPtr handle, SKTypeface typeface, SKShaper shaper)
        {
            Handle = handle;
            Typeface = typeface;
            Shaper = shaper;
            ShapeLock = new object();
        }

        public IntPtr Handle { get; }
        public SKTypeface Typeface { get; }
        public SKShaper Shaper { get; }
        public object ShapeLock { get; }
        public int ActiveLeases { get; set; }
        public bool Evicted { get; set; }
        public bool Disposed { get; set; }
    }
}
