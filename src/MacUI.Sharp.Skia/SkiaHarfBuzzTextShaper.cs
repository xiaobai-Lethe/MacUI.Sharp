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

    private readonly object _cacheSync = new();
    private readonly Dictionary<IntPtr, LinkedListNode<ShaperEntry>> _entries = new();
    private readonly LinkedList<ShaperEntry> _lruList = new();
    private readonly SkiaTypefaceCache _typefaceCache;
    private readonly SkiaTextMeasurer _textMeasurer;
    private readonly int _maxCachedShapers;
    private readonly bool _isSharedInstance;
    private int _nativeUnavailable;
    private bool _disposed;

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
        using SKFont primaryFont = _textMeasurer.CreatePrimaryFont(style, text);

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
    /// Shapes <paramref name="text"/> with HarfBuzz using <paramref name="font"/> and builds a
    /// positioned <see cref="SKTextBlob"/> anchored at origin <c>(0, 0)</c> for direct rendering
    /// on <see cref="SKCanvas"/>. Returns <see langword="null"/> if HarfBuzz is unavailable or
    /// shaping cannot produce a valid run.
    /// </summary>
    internal SKTextBlob? TryShapeToTextBlob(string text, SKFont font, out float advanceWidth)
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
        runBuffer.SetPositions(points);
        SKTextBlob? blob = builder.Build();
        if (blob is null)
        {
            return null;
        }

        advanceWidth = SanitizeAdvance(shaped.Width);
        return blob;
    }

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
    /// Clears and disposes all cached <see cref="SKShaper"/> instances currently held by this shaper.
    /// </summary>
    public void ClearCache()
    {
        List<SKShaper>? toDispose = null;

        lock (_cacheSync)
        {
            if (_disposed || _entries.Count == 0)
            {
                return;
            }

            toDispose = new List<SKShaper>(_entries.Count);
            foreach (ShaperEntry entry in _lruList)
            {
                SKShaper? shaper = MarkEntryEvictedLocked(entry);
                if (shaper is not null)
                {
                    toDispose.Add(shaper);
                }
            }

            _entries.Clear();
            _lruList.Clear();
        }

        DisposeShapers(toDispose);
    }

    /// <summary>
    /// Releases all cached <see cref="SKShaper"/> instances owned by this instance.
    /// Calling <see cref="Dispose"/> on <see cref="Shared"/> is a safe no-op.
    /// </summary>
    public void Dispose()
    {
        if (_isSharedInstance)
        {
            return;
        }

        List<SKShaper>? toDispose = null;

        lock (_cacheSync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_lruList.Count > 0)
            {
                toDispose = new List<SKShaper>(_lruList.Count);
                foreach (ShaperEntry entry in _lruList)
                {
                    SKShaper? shaper = MarkEntryEvictedLocked(entry);
                    if (shaper is not null)
                    {
                        toDispose.Add(shaper);
                    }
                }
            }

            _entries.Clear();
            _lruList.Clear();
        }

        DisposeShapers(toDispose);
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
            SKFont? ownedRunFont = usePrimary ? null : SkiaTextMeasurer.CreateFont(run.Typeface, primaryFont.Size);
            try
            {
                SKFont activeFont = ownedRunFont ?? primaryFont;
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
                ownedRunFont?.Dispose();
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
            SKFont? ownedRunFont = usePrimary ? null : SkiaTextMeasurer.CreateFont(run.Typeface, primaryFont.Size);
            try
            {
                SKFont activeFont = ownedRunFont ?? primaryFont;
                totalWidth += SanitizeAdvance(activeFont.MeasureText(segment));
                totalGlyphs += activeFont.GetGlyphs(segment).Length;
            }
            finally
            {
                ownedRunFont?.Dispose();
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
