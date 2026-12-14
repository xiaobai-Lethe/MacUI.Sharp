using System.Collections.Concurrent;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Thread-safe cache and cross-platform resolver for <see cref="SKTypeface"/> instances,
/// prioritizing Apple San Francisco typography with polished Windows and Linux fallback chains
/// including CJK and Unicode symbol coverage.
/// </summary>
public sealed class SkiaTypefaceCache : IDisposable
{
    /// <summary>
    /// Default maximum number of per-codepoint character-fallback mappings retained in the LRU cache.
    /// Underlying native <see cref="SKTypeface"/> instances are deduplicated by family and style in a
    /// shared pool so evicting a codepoint mapping never disposes a typeface still held by callers.
    /// </summary>
    public const int DefaultMaxCharFallbackEntries = 512;

    // Canonical CJK probe glyph ('中', U+4E2D) used exclusively to resolve _primaryCache CJK entries
    // so rare ideographs, symbols, or Emoji can never poison the primary CJK UI typeface slot.
    private const int CanonicalCjkProbeCodePoint = 0x4E2D;

    private static readonly string[] WindowsLatinChain =
    {
        "SF Pro Text",
        "SF Pro Display",
        "Segoe UI Variable Text",
        "Segoe UI Variable Display",
        "Segoe UI Variable",
        "Segoe UI",
        "Microsoft YaHei UI"
    };

    private static readonly string[] WindowsDisplayChain =
    {
        "SF Pro Display",
        "SF Pro Text",
        "Segoe UI Variable Display",
        "Segoe UI Variable Text",
        "Segoe UI Variable",
        "Segoe UI",
        "Microsoft YaHei UI"
    };

    private static readonly string[] WindowsCjkChain =
    {
        "SF Pro Text",
        "SF Pro Display",
        "Microsoft YaHei UI",
        "Microsoft YaHei",
        "Noto Sans SC",
        "PingFang SC",
        "Segoe UI Variable Text",
        "Segoe UI Variable",
        "Segoe UI"
    };

    private static readonly string[] WindowsMonoChain =
    {
        "SF Mono",
        "Cascadia Mono",
        "Consolas",
        "Segoe UI Variable Text",
        "Segoe UI Variable",
        "Segoe UI",
        "Microsoft YaHei UI"
    };

    private static readonly string[] LinuxLatinChain =
    {
        "SF Pro Text",
        "SF Pro Display",
        "Inter",
        "Noto Sans",
        "Noto Sans CJK SC",
        "Noto Sans SC",
        "DejaVu Sans",
        "Liberation Sans"
    };

    private static readonly string[] LinuxCjkChain =
    {
        "SF Pro Text",
        "Noto Sans CJK SC",
        "Noto Sans SC",
        "Noto Sans CJK TC",
        "Noto Sans CJK JP",
        "WenQuanYi Micro Hei",
        "Inter",
        "Noto Sans",
        "DejaVu Sans"
    };

    private static readonly string[] LinuxMonoChain =
    {
        "SF Mono",
        "JetBrains Mono",
        "Noto Sans Mono",
        "DejaVu Sans Mono",
        "Inter",
        "Noto Sans"
    };

    private readonly object _sync = new();
    private readonly ConcurrentDictionary<PrimaryCacheKey, SKTypeface> _primaryCache = new();
    private readonly Dictionary<FallbackCharKey, LinkedListNode<FallbackCharEntry>> _charFallbackEntries = new();
    private readonly LinkedList<FallbackCharEntry> _charFallbackLru = new();
    private readonly Dictionary<TypefacePoolKey, SKTypeface> _typefacePool = new();
    private readonly Dictionary<IntPtr, SKTypeface> _typefaceByHandle = new();
    private readonly int _maxCharFallbackEntries;
    private readonly bool _isSharedInstance;
    private int _disposed;

    /// <summary>
    /// Gets the process-wide shared typeface cache.
    /// </summary>
    public static SkiaTypefaceCache Shared { get; } = new(DefaultMaxCharFallbackEntries, isSharedInstance: true);

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaTypefaceCache"/> instance.
    /// </summary>
    public SkiaTypefaceCache()
        : this(DefaultMaxCharFallbackEntries, isSharedInstance: false)
    {
    }

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaTypefaceCache"/> instance with a custom
    /// per-codepoint character-fallback LRU capacity bound.
    /// </summary>
    public SkiaTypefaceCache(int maxCharFallbackEntries)
        : this(maxCharFallbackEntries, isSharedInstance: false)
    {
    }

    private SkiaTypefaceCache(int maxCharFallbackEntries, bool isSharedInstance)
    {
        if (maxCharFallbackEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxCharFallbackEntries),
                "Maximum character fallback entries must be at least 1.");
        }

        _maxCharFallbackEntries = maxCharFallbackEntries;
        _isSharedInstance = isSharedInstance;
    }

    /// <summary>
    /// Gets the maximum number of codepoint-to-typeface fallback mappings retained in the LRU cache.
    /// </summary>
    public int MaxCharFallbackEntries => _maxCharFallbackEntries;

    /// <summary>
    /// Gets the current number of codepoint mappings stored in the bounded character-fallback LRU cache.
    /// </summary>
    public int CharFallbackCacheCount
    {
        get
        {
            lock (_sync)
            {
                return _charFallbackEntries.Count;
            }
        }
    }

    /// <summary>
    /// Gets the current number of deduplicated native <see cref="SKTypeface"/> instances retained in the pool.
    /// </summary>
    public int PooledTypefaceCount
    {
        get
        {
            lock (_sync)
            {
                return _typefacePool.Count;
            }
        }
    }

    /// <summary>
    /// Determines whether <paramref name="codePoint"/> belongs to a CJK, Kana, Hangul, Bopomofo,
    /// or CJK/Fullwidth punctuation Unicode block (explicitly excluding Emoji, Symbols, Private Use Areas,
    /// and Mathematical Alphanumeric Symbols).
    /// </summary>
    public static bool IsCjkCodePoint(int codePoint) =>
        // CJK Radicals / Kangxi / Symbols & Punctuation / Hiragana / Katakana / Bopomofo /
        // Hangul Compat / Kanbun / Enclosed CJK / CJK Unified Ideographs Ext A & Main
        (codePoint >= 0x2E80 && codePoint <= 0x9FFF) ||
        // Hangul Syllables
        (codePoint >= 0xAC00 && codePoint <= 0xD7AF) ||
        // CJK Compatibility Ideographs
        (codePoint >= 0xF900 && codePoint <= 0xFAFF) ||
        // CJK Compatibility Forms
        (codePoint >= 0xFE30 && codePoint <= 0xFE4F) ||
        // Halfwidth & Fullwidth Forms
        (codePoint >= 0xFF00 && codePoint <= 0xFFEF) ||
        // CJK Unified Ideographs Extensions B–I (includes CJK Compatibility Ideographs Supplement)
        (codePoint >= 0x20000 && codePoint <= 0x323AF);

    /// <summary>
    /// Resolves the best available <see cref="SKTypeface"/> for the requested font family, weight,
    /// and optional sample text (used to detect CJK scripts or missing Unicode glyphs).
    /// </summary>
    public SKTypeface Resolve(string? fontFamily, MacFontWeight weight, string? sampleText = null)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(SkiaTypefaceCache));
        }

        string normalizedFamily = NormalizeFamilyKey(fontFamily);
        AnalyzeSampleText(sampleText, out bool requiresCjk, out int sampleCjkCodePoint, out int firstNonAsciiCodePoint);

        var primaryKey = new PrimaryCacheKey(normalizedFamily, weight, requiresCjk);
        SKTypeface resolved = GetOrAddPrimaryTypeface(primaryKey);

        // Verify glyph coverage for CJK or special symbols (e.g., macOS shortcut glyphs ⌘ ⌥ ⇧,
        // Emoji, or rare CJK Ext B–I ideographs) so missing glyphs cleanly fall back via
        // SKFontManager.Default.MatchCharacter without ever poisoning _primaryCache.
        int checkCodePoint = sampleCjkCodePoint != 0 ? sampleCjkCodePoint : firstNonAsciiCodePoint;
        if (checkCodePoint != 0 && !resolved.ContainsGlyph(checkCodePoint))
        {
            return ResolveCharacterFallback(weight, checkCodePoint, resolved);
        }

        return resolved;
    }

    /// <summary>
    /// Releases cached <see cref="SKTypeface"/> instances owned by this cache.
    /// Calling <see cref="Dispose"/> on <see cref="Shared"/> is a safe no-op.
    /// </summary>
    public void Dispose()
    {
        if (_isSharedInstance)
        {
            return;
        }

        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        List<SKTypeface> toDispose;
        lock (_sync)
        {
            var seenHandles = new HashSet<IntPtr>();
            IntPtr defaultHandle = SKTypeface.Default?.Handle ?? IntPtr.Zero;
            toDispose = new List<SKTypeface>(_typefaceByHandle.Count + _primaryCache.Count);

            foreach (SKTypeface typeface in _typefaceByHandle.Values)
            {
                CollectOwnedForDispose(typeface, defaultHandle, seenHandles, toDispose);
            }

            foreach (SKTypeface typeface in _primaryCache.Values)
            {
                CollectOwnedForDispose(typeface, defaultHandle, seenHandles, toDispose);
            }

            foreach (FallbackCharEntry entry in _charFallbackLru)
            {
                CollectOwnedForDispose(entry.Typeface, defaultHandle, seenHandles, toDispose);
            }

            _primaryCache.Clear();
            _charFallbackEntries.Clear();
            _charFallbackLru.Clear();
            _typefacePool.Clear();
            _typefaceByHandle.Clear();
        }

        for (int i = 0; i < toDispose.Count; i++)
        {
            toDispose[i].Dispose();
        }
    }

    private SKTypeface GetOrAddPrimaryTypeface(PrimaryCacheKey primaryKey)
    {
        if (_primaryCache.TryGetValue(primaryKey, out SKTypeface? cached))
        {
            return cached;
        }

        // Resolve outside the lock using only canonical CJK probing (U+4E2D '中') when RequiresCjk is true.
        SKTypeface candidate = ResolveUncached(primaryKey.Family, primaryKey.Weight, primaryKey.RequiresCjk);
        IntPtr defaultHandle = SKTypeface.Default?.Handle ?? IntPtr.Zero;
        SKTypeface? redundantToDispose = null;
        SKTypeface result;

        lock (_sync)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                redundantToDispose = candidate;
                result = candidate;
            }
            else if (_primaryCache.TryGetValue(primaryKey, out SKTypeface? raced))
            {
                result = raced;
                if (!ReferenceEquals(candidate, raced) &&
                    candidate.Handle != raced.Handle &&
                    candidate.Handle != defaultHandle &&
                    !_typefaceByHandle.ContainsKey(candidate.Handle))
                {
                    redundantToDispose = candidate;
                }
            }
            else
            {
                result = InternTypefaceLocked(candidate, verifyCodePoint: 0, defaultHandle, out redundantToDispose);
                _primaryCache[primaryKey] = result;
            }
        }

        DisposeIfNotDefault(redundantToDispose, defaultHandle);

        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(SkiaTypefaceCache));
        }

        return result;
    }

    private static void CollectOwnedForDispose(
        SKTypeface? typeface,
        IntPtr defaultHandle,
        HashSet<IntPtr> seenHandles,
        List<SKTypeface> toDispose)
    {
        if (typeface is null || typeface.Handle == IntPtr.Zero || typeface.Handle == defaultHandle)
        {
            return;
        }

        if (seenHandles.Add(typeface.Handle))
        {
            toDispose.Add(typeface);
        }
    }

    private static void DisposeIfNotDefault(SKTypeface? typeface, IntPtr defaultHandle)
    {
        if (typeface is not null && typeface.Handle != IntPtr.Zero && typeface.Handle != defaultHandle)
        {
            typeface.Dispose();
        }
    }

    private static SKTypeface ResolveUncached(
        string normalizedFamily,
        MacFontWeight weight,
        bool requiresCjk)
    {
        SKFontManager fontManager = SKFontManager.Default;
        using SKFontStyle fontStyle = CreateFontStyle(weight);
        // Always probe curated CJK chains with canonical '中' (U+4E2D) rather than an arbitrary caller glyph.
        int probeCodePoint = requiresCjk ? CanonicalCjkProbeCodePoint : 0;
        bool isMonospaceRequest = IsMonospaceFamily(normalizedFamily);
        bool isDisplayRequest = IsDisplayFamily(normalizedFamily);

        // 1. Try explicit requested family name(s) first (supports comma-separated font stacks).
        if (!string.IsNullOrEmpty(normalizedFamily))
        {
            string[] requestedFamilies = normalizedFamily.Split(',');
            for (int i = 0; i < requestedFamilies.Length; i++)
            {
                string candidate = requestedFamilies[i].Trim().Trim('\'', '"');
                if (string.IsNullOrEmpty(candidate))
                {
                    continue;
                }

                SKTypeface? matched = TryMatchExactFamily(fontManager, candidate, fontStyle, probeCodePoint);
                if (matched is not null)
                {
                    return matched;
                }
            }
        }

        // 2. Walk curated platform fallback chain.
        string[] fallbackChain = GetFallbackChain(isMonospaceRequest, isDisplayRequest, requiresCjk);
        for (int i = 0; i < fallbackChain.Length; i++)
        {
            SKTypeface? matched = TryMatchExactFamily(fontManager, fallbackChain[i], fontStyle, probeCodePoint);
            if (matched is not null)
            {
                return matched;
            }
        }

        // 3. Character-based fallback via system font manager (probing canonical '中' when CJK is required).
        if (probeCodePoint != 0)
        {
            SKTypeface? charMatch = fontManager.MatchCharacter(null, fontStyle, null, probeCodePoint);
            if (charMatch is not null)
            {
                return charMatch;
            }
        }

        // 4. Platform default family with requested weight.
        SKTypeface? weightedDefault = fontManager.MatchFamily(null, fontStyle);
        if (weightedDefault is not null)
        {
            return weightedDefault;
        }

        return SKTypeface.Default;
    }

    private SKTypeface ResolveCharacterFallback(MacFontWeight weight, int codePoint, SKTypeface fallback)
    {
        var key = new FallbackCharKey(weight, codePoint);

        lock (_sync)
        {
            ThrowIfDisposedLocked();
            if (_charFallbackEntries.TryGetValue(key, out LinkedListNode<FallbackCharEntry>? existingNode))
            {
                PromoteToMostRecentLocked(_charFallbackLru, existingNode);
                return existingNode.Value.Typeface;
            }
        }

        // Query system font manager outside the lock so DirectWrite/FontConfig matching never blocks readers.
        SKTypeface? matched;
        using (SKFontStyle style = CreateFontStyle(weight))
        {
            matched = SKFontManager.Default.MatchCharacter(null, style, null, codePoint);
        }

        IntPtr defaultHandle = SKTypeface.Default?.Handle ?? IntPtr.Zero;
        SKTypeface? redundantToDispose = null;
        SKTypeface result;

        lock (_sync)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                redundantToDispose = matched;
                result = fallback;
            }
            else if (_charFallbackEntries.TryGetValue(key, out LinkedListNode<FallbackCharEntry>? racedNode))
            {
                PromoteToMostRecentLocked(_charFallbackLru, racedNode);
                result = racedNode.Value.Typeface;
                if (matched is not null &&
                    !ReferenceEquals(matched, result) &&
                    matched.Handle != result.Handle &&
                    matched.Handle != defaultHandle &&
                    !_typefaceByHandle.ContainsKey(matched.Handle))
                {
                    redundantToDispose = matched;
                }
            }
            else
            {
                result = matched is not null
                    ? InternTypefaceLocked(matched, verifyCodePoint: codePoint, defaultHandle, out redundantToDispose)
                    : fallback;

                var node = new LinkedListNode<FallbackCharEntry>(new FallbackCharEntry(key, result));
                _charFallbackLru.AddFirst(node);
                _charFallbackEntries[key] = node;

                while (_charFallbackEntries.Count > _maxCharFallbackEntries && _charFallbackLru.Last is not null)
                {
                    LinkedListNode<FallbackCharEntry> oldest = _charFallbackLru.Last;
                    _charFallbackLru.RemoveLast();
                    _charFallbackEntries.Remove(oldest.Value.Key);
                    // Do NOT dispose oldest.Value.Typeface here: shared deduplicated typefaces remain
                    // retained in _typefacePool for the lifetime of this cache so callers never hit UAF.
                }
            }
        }

        DisposeIfNotDefault(redundantToDispose, defaultHandle);

        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(SkiaTypefaceCache));
        }

        return result;
    }

    private SKTypeface InternTypefaceLocked(
        SKTypeface candidate,
        int verifyCodePoint,
        IntPtr defaultHandle,
        out SKTypeface? redundantToDispose)
    {
        redundantToDispose = null;

        if (candidate.Handle == IntPtr.Zero || candidate.Handle == defaultHandle)
        {
            return SKTypeface.Default ?? candidate;
        }

        if (_typefaceByHandle.TryGetValue(candidate.Handle, out SKTypeface? existingByHandle))
        {
            // Same underlying native SkTypeface* handle is already pooled (do NOT dispose).
            return existingByHandle;
        }

        string familyName = candidate.FamilyName ?? string.Empty;
        if (!string.IsNullOrEmpty(familyName))
        {
            var poolKey = new TypefacePoolKey(
                familyName,
                candidate.FontWeight,
                candidate.FontWidth,
                candidate.FontSlant);

            if (_typefacePool.TryGetValue(poolKey, out SKTypeface? pooled) &&
                pooled.Handle != IntPtr.Zero &&
                (verifyCodePoint == 0 || pooled.ContainsGlyph(verifyCodePoint)))
            {
                if (!ReferenceEquals(candidate, pooled) && candidate.Handle != pooled.Handle)
                {
                    redundantToDispose = candidate;
                }

                return pooled;
            }

            if (!_typefacePool.ContainsKey(poolKey))
            {
                _typefacePool[poolKey] = candidate;
            }
        }

        _typefaceByHandle[candidate.Handle] = candidate;
        return candidate;
    }

    private static void PromoteToMostRecentLocked<T>(LinkedList<T> list, LinkedListNode<T> node)
    {
        if (!ReferenceEquals(list.First, node))
        {
            list.Remove(node);
            list.AddFirst(node);
        }
    }

    private void ThrowIfDisposedLocked()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(SkiaTypefaceCache));
        }
    }

    private static SKTypeface? TryMatchExactFamily(
        SKFontManager fontManager,
        string candidate,
        SKFontStyle style,
        int requiredCodePoint)
    {
        SKTypeface? match = fontManager.MatchFamily(candidate, style);
        if (match is null)
        {
            return null;
        }

        bool nameMatches = IsFamilyMatch(match.FamilyName, candidate);
        bool glyphMatches = requiredCodePoint == 0 || match.ContainsGlyph(requiredCodePoint);

        if (nameMatches && glyphMatches)
        {
            return match;
        }

        if (match.Handle != SKTypeface.Default.Handle)
        {
            match.Dispose();
        }

        return null;
    }

    private static bool IsFamilyMatch(string? resolvedName, string requestedName)
    {
        if (string.IsNullOrEmpty(resolvedName) || string.IsNullOrEmpty(requestedName))
        {
            return false;
        }

        if (string.Equals(resolvedName, requestedName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Handle variable font sub-families (e.g. "Segoe UI Variable" -> "Segoe UI Variable Text")
        if (resolvedName!.StartsWith(requestedName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static string[] GetFallbackChain(bool isMonospace, bool isDisplay, bool requiresCjk)
    {
        if (PlatformInfo.IsLinux)
        {
            if (requiresCjk)
            {
                return LinuxCjkChain;
            }

            return isMonospace ? LinuxMonoChain : LinuxLatinChain;
        }

        // Default to Windows chain on Windows (and unknown platforms).
        if (requiresCjk)
        {
            return WindowsCjkChain;
        }

        if (isMonospace)
        {
            return WindowsMonoChain;
        }

        return isDisplay ? WindowsDisplayChain : WindowsLatinChain;
    }

    private static bool IsDisplayFamily(string family)
    {
        if (string.IsNullOrEmpty(family))
        {
            return false;
        }

        return family.IndexOf("Display", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static SKFontStyle CreateFontStyle(MacFontWeight weight)
    {
        int numericWeight = (int)weight;
        if (numericWeight < 100)
        {
            numericWeight = 400;
        }
        else if (numericWeight > 900)
        {
            numericWeight = 900;
        }

        return new SKFontStyle(numericWeight, (int)SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);
    }

    private static string NormalizeFamilyKey(string? fontFamily)
    {
        if (string.IsNullOrWhiteSpace(fontFamily))
        {
            return string.Empty;
        }

        return fontFamily!.Trim();
    }

    private static bool IsMonospaceFamily(string family)
    {
        if (string.IsNullOrEmpty(family))
        {
            return false;
        }

        return family.IndexOf("Mono", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Consolas", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Menlo", StringComparison.OrdinalIgnoreCase) >= 0 ||
               family.IndexOf("Courier", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static void AnalyzeSampleText(
        string? sampleText,
        out bool requiresCjk,
        out int sampleCjkCodePoint,
        out int firstNonAsciiCodePoint)
    {
        requiresCjk = false;
        sampleCjkCodePoint = 0;
        firstNonAsciiCodePoint = 0;

        if (string.IsNullOrEmpty(sampleText))
        {
            return;
        }

        string text = sampleText!;
        for (int i = 0; i < text.Length; i++)
        {
            int codePoint;
            char ch = text[i];
            if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                codePoint = char.ConvertToUtf32(ch, text[i + 1]);
                i++;
            }
            else
            {
                codePoint = ch;
            }

            if (IsCjkCodePoint(codePoint))
            {
                requiresCjk = true;
                sampleCjkCodePoint = codePoint;
                return;
            }

            if (firstNonAsciiCodePoint == 0 &&
                codePoint > 0x7F &&
                !IsIgnorableSampleCodePoint(codePoint) &&
                (codePoint > 0xFFFF || !char.IsWhiteSpace(ch)))
            {
                firstNonAsciiCodePoint = codePoint;
            }
        }
    }

    private static bool IsIgnorableSampleCodePoint(int codePoint) =>
        codePoint == 0x00AD ||
        (codePoint >= 0x200B && codePoint <= 0x200F) ||
        codePoint == 0xFE0E ||
        codePoint == 0xFE0F ||
        codePoint == 0xFEFF;

    private readonly struct PrimaryCacheKey : IEquatable<PrimaryCacheKey>
    {
        public PrimaryCacheKey(string family, MacFontWeight weight, bool requiresCjk)
        {
            Family = family;
            Weight = weight;
            RequiresCjk = requiresCjk;
        }

        public string Family { get; }
        public MacFontWeight Weight { get; }
        public bool RequiresCjk { get; }

        public bool Equals(PrimaryCacheKey other) =>
            Weight == other.Weight &&
            RequiresCjk == other.RequiresCjk &&
            string.Equals(Family, other.Family, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object? obj) => obj is PrimaryCacheKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = StringComparer.OrdinalIgnoreCase.GetHashCode(Family);
                hash = (hash * 397) ^ (int)Weight;
                hash = (hash * 397) ^ (RequiresCjk ? 1 : 0);
                return hash;
            }
        }
    }

    private readonly struct FallbackCharKey : IEquatable<FallbackCharKey>
    {
        public FallbackCharKey(MacFontWeight weight, int codePoint)
        {
            Weight = weight;
            CodePoint = codePoint;
        }

        public MacFontWeight Weight { get; }
        public int CodePoint { get; }

        public bool Equals(FallbackCharKey other) =>
            Weight == other.Weight && CodePoint == other.CodePoint;

        public override bool Equals(object? obj) => obj is FallbackCharKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((int)Weight * 397) ^ CodePoint;
            }
        }
    }

    private readonly struct FallbackCharEntry
    {
        public FallbackCharEntry(FallbackCharKey key, SKTypeface typeface)
        {
            Key = key;
            Typeface = typeface;
        }

        public FallbackCharKey Key { get; }
        public SKTypeface Typeface { get; }
    }

    private readonly struct TypefacePoolKey : IEquatable<TypefacePoolKey>
    {
        public TypefacePoolKey(string familyName, int weight, int width, SKFontStyleSlant slant)
        {
            FamilyName = familyName;
            Weight = weight;
            Width = width;
            Slant = slant;
        }

        public string FamilyName { get; }
        public int Weight { get; }
        public int Width { get; }
        public SKFontStyleSlant Slant { get; }

        public bool Equals(TypefacePoolKey other) =>
            Weight == other.Weight &&
            Width == other.Width &&
            Slant == other.Slant &&
            string.Equals(FamilyName, other.FamilyName, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object? obj) => obj is TypefacePoolKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = StringComparer.OrdinalIgnoreCase.GetHashCode(FamilyName);
                hash = (hash * 397) ^ Weight;
                hash = (hash * 397) ^ Width;
                hash = (hash * 397) ^ (int)Slant;
                return hash;
            }
        }
    }
}
