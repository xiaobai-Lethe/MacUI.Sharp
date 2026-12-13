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
    private const int CjkThreshold = 0x2E80;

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

    private readonly ConcurrentDictionary<PrimaryCacheKey, SKTypeface> _primaryCache = new();
    private readonly ConcurrentDictionary<FallbackCharKey, SKTypeface> _charFallbackCache = new();
    private readonly bool _isSharedInstance;
    private int _disposed;

    /// <summary>
    /// Gets the process-wide shared typeface cache.
    /// </summary>
    public static SkiaTypefaceCache Shared { get; } = new(isSharedInstance: true);

    /// <summary>
    /// Initializes a new isolated <see cref="SkiaTypefaceCache"/> instance.
    /// </summary>
    public SkiaTypefaceCache()
        : this(isSharedInstance: false)
    {
    }

    private SkiaTypefaceCache(bool isSharedInstance)
    {
        _isSharedInstance = isSharedInstance;
    }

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
        SKTypeface resolved = _primaryCache.GetOrAdd(
            primaryKey,
            key => ResolveUncached(key.Family, key.Weight, key.RequiresCjk, sampleCjkCodePoint));

        // Verify glyph coverage for CJK or special symbols (e.g., macOS shortcut glyphs ⌘ ⌥ ⇧)
        // so missing glyphs cleanly fall back via SKFontManager.Default.MatchCharacter.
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

        var disposedHandles = new HashSet<IntPtr>();
        IntPtr defaultHandle = SKTypeface.Default?.Handle ?? IntPtr.Zero;

        foreach (SKTypeface typeface in _primaryCache.Values)
        {
            DisposeIfOwned(typeface, defaultHandle, disposedHandles);
        }

        foreach (SKTypeface typeface in _charFallbackCache.Values)
        {
            DisposeIfOwned(typeface, defaultHandle, disposedHandles);
        }

        _primaryCache.Clear();
        _charFallbackCache.Clear();
    }

    private static void DisposeIfOwned(SKTypeface? typeface, IntPtr defaultHandle, HashSet<IntPtr> disposedHandles)
    {
        if (typeface is null || typeface.Handle == IntPtr.Zero || typeface.Handle == defaultHandle)
        {
            return;
        }

        if (disposedHandles.Add(typeface.Handle))
        {
            typeface.Dispose();
        }
    }

    private static SKTypeface ResolveUncached(
        string normalizedFamily,
        MacFontWeight weight,
        bool requiresCjk,
        int sampleCjkCodePoint)
    {
        SKFontManager fontManager = SKFontManager.Default;
        SKFontStyle fontStyle = CreateFontStyle(weight);
        int probeCodePoint = sampleCjkCodePoint != 0 ? sampleCjkCodePoint : (requiresCjk ? 0x4E2D : 0); // '中'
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

        // 3. Character-based fallback via system font manager.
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
        return _charFallbackCache.GetOrAdd(
            key,
            k =>
            {
                SKFontStyle style = CreateFontStyle(k.Weight);
                SKTypeface? matched = SKFontManager.Default.MatchCharacter(null, style, null, k.CodePoint);
                return matched ?? fallback;
            });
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

            if (codePoint >= CjkThreshold)
            {
                requiresCjk = true;
                sampleCjkCodePoint = codePoint;
                return;
            }

            if (firstNonAsciiCodePoint == 0 && codePoint > 0x7F && !char.IsWhiteSpace(ch))
            {
                firstNonAsciiCodePoint = codePoint;
            }
        }
    }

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
}
