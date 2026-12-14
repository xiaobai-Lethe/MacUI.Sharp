using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace MacUI.Sharp.Text;

/// <summary>
/// Represents a single Unicode extended grapheme cluster slice inside a UTF-16 <see cref="string"/>,
/// enabling zero-allocation cluster iteration and Emoji presentation routing.
/// </summary>
/// <param name="StartIndex">Zero-based UTF-16 start index of the cluster.</param>
/// <param name="Length">Length of the cluster in UTF-16 code units.</param>
/// <param name="ContainsEmojiPresentation">
/// <see langword="true"/> when the cluster prefers Emoji presentation (for example via <c>U+FE0F</c>,
/// <c>U+20E3</c>, Emoji ZWJ chain, regional-indicator flag pair, Fitzpatrick skin-tone modifier,
/// or default-emoji Unicode blocks without explicit <c>U+FE0E</c> text override).
/// </param>
/// <param name="ContainsZwj">
/// <see langword="true"/> when the cluster contains a Zero-Width Joiner (<c>U+200D</c>).
/// </param>
public readonly record struct MacGraphemeSlice(
    int StartIndex,
    int Length,
    bool ContainsEmojiPresentation,
    bool ContainsZwj)
{
    /// <summary>
    /// Exclusive UTF-16 end index of the cluster (<c>StartIndex + Length</c>).
    /// </summary>
    public int EndIndex => StartIndex + Length;

    /// <summary>
    /// <see langword="true"/> when the slice covers zero UTF-16 code units.
    /// </summary>
    public bool IsEmpty => Length <= 0;
}

/// <summary>
/// Zero-allocation Unicode Extended Grapheme Cluster (UAX #29) boundary engine and Emoji presentation
/// classifier compatible across .NET Framework 4.8 and .NET 8–11 (including NativeAOT and trimming).
/// </summary>
public static class MacGraphemeCluster
{
    private const int ZeroWidthNonJoiner = 0x200C;
    private const int ZeroWidthJoiner = 0x200D;
    private const int CombiningEnclosingKeycap = 0x20E3;
    private const int TextPresentationSelector = 0xFE0E;
    private const int EmojiPresentationSelector = 0xFE0F;

    /// <summary>
    /// Advances from <paramref name="index"/> to the exclusive UTF-16 end index of the extended grapheme
    /// cluster beginning at <paramref name="index"/>.
    /// </summary>
    /// <param name="text">Source UTF-16 string.</param>
    /// <param name="index">Starting UTF-16 code-unit index.</param>
    /// <returns>
    /// Exclusive UTF-16 end index of the cluster, clamped to <c>[0, text.Length]</c>.
    /// Guaranteed to advance past <paramref name="index"/> whenever <c>0 &lt;= index &lt; text.Length</c>.
    /// </returns>
    public static int GetNextClusterEnd(string text, int index)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        if (index < 0)
        {
            index = 0;
        }
        else if (index >= text.Length)
        {
            return text.Length;
        }

        return ScanClusterForward(text, index).EndIndex;
    }

    /// <summary>
    /// Steps backward from <paramref name="index"/> to the UTF-16 start index of the immediately preceding
    /// (or containing) complete extended grapheme cluster without stopping mid-surrogate, mid-combining-mark,
    /// mid-flag pair, or mid-ZWJ chain.
    /// </summary>
    /// <param name="text">Source UTF-16 string.</param>
    /// <param name="index">Current UTF-16 caret or boundary index.</param>
    /// <returns>
    /// Inclusive UTF-16 start index of the preceding cluster, clamped to <c>[0, text.Length]</c>.
    /// Guaranteed to be strictly less than <paramref name="index"/> whenever <paramref name="index"/> &gt; 0
    /// and <paramref name="text"/> is non-empty.
    /// </returns>
    public static int GetPreviousClusterStart(string text, int index)
    {
        if (string.IsNullOrEmpty(text) || index <= 0)
        {
            return 0;
        }

        if (index > text.Length)
        {
            index = text.Length;
        }

        // O(1) fast path: printable ASCII code units never attach backward to a preceding cluster.
        char precedingChar = text[index - 1];
        if (precedingChar >= 0x20 && precedingChar < 0x7F)
        {
            return index - 1;
        }

        // Decode the code point ending at (or straddling) index without splitting a surrogate pair.
        int pos;
        int currCp;
        if (index < text.Length &&
            char.IsHighSurrogate(precedingChar) &&
            char.IsLowSurrogate(text[index]))
        {
            pos = index - 1;
            currCp = char.ConvertToUtf32(precedingChar, text[index]);
        }
        else
        {
            currCp = ReadCodePointBackward(text, index, out pos);
        }

        // GB3: CR x LF stays atomic; GB4/GB5: CR, LF, and Control never join across other clusters.
        if (currCp == '\n')
        {
            return pos > 0 && text[pos - 1] == '\r' ? pos - 1 : pos;
        }

        if (currCp == '\r' || IsControl(currCp))
        {
            return pos;
        }

        while (pos > 0)
        {
            int prevCp = ReadCodePointBackward(text, pos, out int prevPos);

            // GB4: Never join across CR, LF, or Control.
            if (prevCp == '\r' || prevCp == '\n' || IsControl(prevCp))
            {
                break;
            }

            // GB9: x (Extend | ZWJ) and GB9a: x SpacingMark.
            if (currCp == ZeroWidthJoiner ||
                IsExtend(text, pos, currCp) ||
                IsSpacingCombiningMark(text, pos, currCp))
            {
                pos = prevPos;
                currCp = prevCp;
                continue;
            }

            // GB11: Extended_Pictographic Extend* ZWJ x Extended_Pictographic.
            if (prevCp == ZeroWidthJoiner && IsExtendedPictographic(currCp))
            {
                if (TryFindExtendedPictographicBeforeZwj(text, prevPos, out int anchorPos, out int anchorCp))
                {
                    pos = anchorPos;
                    currCp = anchorCp;
                    continue;
                }

                break;
            }

            // GB12 / GB13: Regional Indicator flag pairs grouped strictly 2-by-2 from start of RI run.
            if (IsRegionalIndicator(currCp) && IsRegionalIndicator(prevCp))
            {
                if ((CountPrecedingRegionalIndicators(text, pos) & 1) == 1)
                {
                    pos = prevPos;
                    currCp = prevCp;
                    continue;
                }

                break;
            }

            // GB6 / GB7 / GB8: Hangul Jamo syllable composition.
            HangulKind currHangul = GetHangulKind(currCp);
            if (currHangul != HangulKind.None &&
                ShouldJoinHangul(GetHangulKind(prevCp), currHangul))
            {
                pos = prevPos;
                currCp = prevCp;
                continue;
            }

            break;
        }

        return pos;
    }

    /// <summary>
    /// Returns the next <see cref="MacGraphemeSlice"/> starting at <paramref name="index"/> in a single
    /// zero-allocation pass, including Emoji presentation and ZWJ metadata for text shaping and font fallback.
    /// </summary>
    /// <param name="text">Source UTF-16 string.</param>
    /// <param name="index">Starting UTF-16 code-unit index.</param>
    /// <returns>
    /// A <see cref="MacGraphemeSlice"/> describing the next cluster, or an empty slice when
    /// <paramref name="text"/> is empty or <paramref name="index"/> is at or past the end of <paramref name="text"/>.
    /// </returns>
    public static MacGraphemeSlice NextSlice(string text, int index)
    {
        if (string.IsNullOrEmpty(text))
        {
            return new MacGraphemeSlice(0, 0, false, false);
        }

        if (index < 0)
        {
            index = 0;
        }
        else if (index >= text.Length)
        {
            return new MacGraphemeSlice(text.Length, 0, false, false);
        }

        return ScanClusterForward(text, index);
    }

    /// <summary>
    /// Determines whether a Unicode scalar value belongs to standard Emoji pictograph blocks,
    /// Regional Indicator symbols, Fitzpatrick skin-tone modifiers, or BMP Misc Symbols &amp; Dingbats.
    /// </summary>
    /// <param name="codePoint">Unicode code point to classify.</param>
    /// <returns><see langword="true"/> if <paramref name="codePoint"/> is an Emoji code point.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsEmojiCodePoint(int codePoint)
    {
        if (codePoint < 0x231A)
        {
            return false;
        }

        // Supplementary Emoji blocks (Misc Symbols & Pictographs, Emoticons, Transport & Map,
        // Geometric Shapes Extended, Supplemental Symbols & Pictographs, Symbols Extended-A,
        // including Fitzpatrick skin-tone modifiers U+1F3FB..U+1F3FF).
        if (codePoint >= 0x1F300 && codePoint <= 0x1FAFF)
        {
            return true;
        }

        // Regional Indicator Symbols (U+1F1E6..U+1F1FF) used for country flag pairs.
        if (codePoint >= 0x1F1E6 && codePoint <= 0x1F1FF)
        {
            return true;
        }

        // BMP Miscellaneous Symbols (U+2600..U+26FF) and Dingbats (U+2700..U+27BF).
        if (codePoint >= 0x2600 && codePoint <= 0x27BF)
        {
            return true;
        }

        // Additional UTS #51 Emoji_Presentation=Yes code points outside the blocks above.
        return codePoint == 0x231A || codePoint == 0x231B ||
               (codePoint >= 0x23E9 && codePoint <= 0x23EC) ||
               codePoint == 0x23F0 || codePoint == 0x23F3 ||
               codePoint == 0x25FD || codePoint == 0x25FE ||
               codePoint == 0x2B1B || codePoint == 0x2B1C ||
               codePoint == 0x2B50 || codePoint == 0x2B55 ||
               codePoint == 0x1F004 || codePoint == 0x1F0CF ||
               codePoint == 0x1F18E ||
               (codePoint >= 0x1F191 && codePoint <= 0x1F19A) ||
               codePoint == 0x1F201 || codePoint == 0x1F21A || codePoint == 0x1F22F ||
               (codePoint >= 0x1F232 && codePoint <= 0x1F236) ||
               (codePoint >= 0x1F238 && codePoint <= 0x1F23A) ||
               codePoint == 0x1F250 || codePoint == 0x1F251;
    }

    /// <summary>
    /// Determines whether the grapheme cluster slice <c>text[startIndex .. startIndex + length]</c>
    /// should prefer an Emoji color typeface over a standard text typeface.
    /// </summary>
    /// <param name="text">Source UTF-16 string.</param>
    /// <param name="startIndex">Zero-based UTF-16 start index of the cluster.</param>
    /// <param name="length">Length of the cluster in UTF-16 code units.</param>
    /// <returns>
    /// <see langword="true"/> when the cluster contains <c>U+FE0F</c>, <c>U+20E3</c>, <c>U+200D</c>
    /// with an Emoji base, a Regional Indicator flag pair, a Fitzpatrick skin-tone modifier,
    /// or a default-emoji code point (including <c>U+1F300..U+1FAFF</c> and <c>U+2600..U+27BF</c>)
    /// and is not explicitly forced to text presentation via <c>U+FE0E</c>.
    /// </returns>
    public static bool IsClusterEmojiPreferred(string text, int startIndex, int length)
    {
        if (string.IsNullOrEmpty(text) || length <= 0 || startIndex < 0 || startIndex >= text.Length)
        {
            return false;
        }

        int end = startIndex + length;
        if (end > text.Length)
        {
            end = text.Length;
        }

        bool forcedText = false;
        bool hasEmojiSelector = false;
        bool hasKeycap = false;
        bool containsZwj = false;
        bool hasSkinTone = false;
        bool hasTag = false;
        bool hasDefaultEmojiCp = false;
        bool hasExtendedPictographic = false;
        int regionalIndicatorCount = 0;

        int pos = startIndex;
        while (pos < end)
        {
            int cp = ReadCodePointForwardBounded(text, pos, end, out pos);

            if (cp == EmojiPresentationSelector)
            {
                hasEmojiSelector = true;
                forcedText = false;
            }
            else if (cp == TextPresentationSelector)
            {
                forcedText = true;
                hasEmojiSelector = false;
            }
            else if (cp == CombiningEnclosingKeycap)
            {
                hasKeycap = true;
            }
            else if (cp == ZeroWidthJoiner)
            {
                containsZwj = true;
            }
            else if (IsSkinToneModifier(cp))
            {
                hasSkinTone = true;
            }
            else if (IsTagCharacter(cp))
            {
                hasTag = true;
            }
            else if (IsRegionalIndicator(cp))
            {
                regionalIndicatorCount++;
            }
            else
            {
                if (IsEmojiCodePoint(cp))
                {
                    hasDefaultEmojiCp = true;
                }

                if (IsExtendedPictographic(cp))
                {
                    hasExtendedPictographic = true;
                }
            }
        }

        return EvaluateEmojiPreference(
            forcedText,
            hasEmojiSelector,
            hasKeycap,
            containsZwj,
            hasSkinTone,
            hasTag,
            hasDefaultEmojiCp,
            hasExtendedPictographic,
            regionalIndicatorCount);
    }

    private static MacGraphemeSlice ScanClusterForward(string text, int startIndex)
    {
        char firstChar = text[startIndex];

        // Ultra-fast ASCII path: handles the vast majority of Latin/code/UI strings with zero table lookups.
        if (firstChar < 0x80)
        {
            if (firstChar == '\r')
            {
                int crlfLen = (startIndex + 1 < text.Length && text[startIndex + 1] == '\n') ? 2 : 1;
                return new MacGraphemeSlice(startIndex, crlfLen, false, false);
            }

            if (firstChar == '\n' || firstChar < 0x20 || firstChar == 0x7F)
            {
                return new MacGraphemeSlice(startIndex, 1, false, false);
            }

            int nextPosAscii = startIndex + 1;
            if (nextPosAscii >= text.Length)
            {
                return new MacGraphemeSlice(startIndex, 1, false, false);
            }

            char peek = text[nextPosAscii];
            if (peek >= 0x20 && peek < 0x7F)
            {
                return new MacGraphemeSlice(startIndex, 1, false, false);
            }
        }
        else if (firstChar >= 0x4E00 && firstChar <= 0x9FFF)
        {
            // Fast path for BMP CJK Unified Ideographs followed by ASCII or CJK.
            int nextPosCjk = startIndex + 1;
            if (nextPosCjk >= text.Length)
            {
                return new MacGraphemeSlice(startIndex, 1, false, false);
            }

            char peek = text[nextPosCjk];
            if ((peek >= 0x20 && peek < 0x7F) || (peek >= 0x4E00 && peek <= 0x9FFF))
            {
                return new MacGraphemeSlice(startIndex, 1, false, false);
            }
        }

        int firstCp = ReadCodePointForward(text, startIndex, out int pos);

        // GB3 / GB4: CR, LF, and Control characters always terminate the cluster immediately.
        if (firstCp == '\r')
        {
            if (pos < text.Length && text[pos] == '\n')
            {
                pos++;
            }

            return new MacGraphemeSlice(startIndex, pos - startIndex, false, false);
        }

        if (firstCp == '\n' || IsControl(firstCp))
        {
            return new MacGraphemeSlice(startIndex, pos - startIndex, false, false);
        }

        bool forcedText = firstCp == TextPresentationSelector;
        bool hasEmojiSelector = firstCp == EmojiPresentationSelector;
        bool hasKeycap = firstCp == CombiningEnclosingKeycap;
        bool containsZwj = firstCp == ZeroWidthJoiner;
        bool hasSkinTone = IsSkinToneModifier(firstCp);
        bool hasTag = IsTagCharacter(firstCp);
        bool firstIsRi = IsRegionalIndicator(firstCp);
        int regionalIndicatorCount = firstIsRi ? 1 : 0;
        bool hasDefaultEmojiCp = !firstIsRi && IsEmojiCodePoint(firstCp);
        bool hasExtendedPictographic = IsExtendedPictographic(firstCp);

        bool extPictChainActive = hasExtendedPictographic;
        bool expectingExtPictAfterZwj = false;
        HangulKind lastHangul = GetHangulKind(firstCp);

        // GB12 / GB13: Pair Regional Indicator symbols strictly 2-by-2 from the start of the RI run.
        if (firstIsRi && pos < text.Length)
        {
            if ((CountPrecedingRegionalIndicators(text, startIndex) & 1) == 0)
            {
                int secondCp = ReadCodePointForward(text, pos, out int secondNextPos);
                if (IsRegionalIndicator(secondCp))
                {
                    pos = secondNextPos;
                    regionalIndicatorCount++;
                }
            }

            lastHangul = HangulKind.None;
        }

        while (pos < text.Length)
        {
            int cp = ReadCodePointForward(text, pos, out int nextPos);

            // GB5: Never join CR, LF, or Control onto the preceding cluster.
            if (cp == '\r' || cp == '\n' || IsControl(cp))
            {
                break;
            }

            // GB11: Extended_Pictographic Extend* ZWJ x Extended_Pictographic.
            if (expectingExtPictAfterZwj && IsExtendedPictographic(cp))
            {
                pos = nextPos;
                expectingExtPictAfterZwj = false;
                extPictChainActive = true;
                hasExtendedPictographic = true;
                if (!IsRegionalIndicator(cp) && IsEmojiCodePoint(cp))
                {
                    hasDefaultEmojiCp = true;
                }

                lastHangul = HangulKind.None;
                continue;
            }

            // GB9: x Extend (combining marks, variation selectors, skin tones, keycap, tags, ZWNJ).
            if (IsExtend(text, pos, cp))
            {
                pos = nextPos;
                expectingExtPictAfterZwj = false;
                lastHangul = HangulKind.None;

                if (cp == EmojiPresentationSelector)
                {
                    hasEmojiSelector = true;
                    forcedText = false;
                }
                else if (cp == TextPresentationSelector)
                {
                    forcedText = true;
                    hasEmojiSelector = false;
                }
                else if (cp == CombiningEnclosingKeycap)
                {
                    hasKeycap = true;
                }
                else if (IsSkinToneModifier(cp))
                {
                    hasSkinTone = true;
                }
                else if (IsTagCharacter(cp))
                {
                    hasTag = true;
                }

                continue;
            }

            // GB9: x ZWJ.
            if (cp == ZeroWidthJoiner)
            {
                pos = nextPos;
                containsZwj = true;
                expectingExtPictAfterZwj = extPictChainActive;
                extPictChainActive = false;
                lastHangul = HangulKind.None;
                continue;
            }

            // GB9a: x SpacingMark (for example Devanagari / Indic spacing vowel signs).
            if (IsSpacingCombiningMark(text, pos, cp))
            {
                pos = nextPos;
                expectingExtPictAfterZwj = false;
                extPictChainActive = false;
                lastHangul = HangulKind.None;
                continue;
            }

            // GB6 / GB7 / GB8: Hangul Jamo syllable composition.
            if (lastHangul != HangulKind.None)
            {
                HangulKind nextHangul = GetHangulKind(cp);
                if (ShouldJoinHangul(lastHangul, nextHangul))
                {
                    pos = nextPos;
                    lastHangul = nextHangul;
                    continue;
                }
            }

            break;
        }

        bool containsEmojiPresentation = EvaluateEmojiPreference(
            forcedText,
            hasEmojiSelector,
            hasKeycap,
            containsZwj,
            hasSkinTone,
            hasTag,
            hasDefaultEmojiCp,
            hasExtendedPictographic,
            regionalIndicatorCount);

        return new MacGraphemeSlice(startIndex, pos - startIndex, containsEmojiPresentation, containsZwj);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool EvaluateEmojiPreference(
        bool forcedText,
        bool hasEmojiSelector,
        bool hasKeycap,
        bool containsZwj,
        bool hasSkinTone,
        bool hasTag,
        bool hasDefaultEmojiCp,
        bool hasExtendedPictographic,
        int regionalIndicatorCount)
    {
        if (forcedText)
        {
            return false;
        }

        return hasEmojiSelector ||
               hasKeycap ||
               (containsZwj && hasExtendedPictographic) ||
               regionalIndicatorCount >= 2 ||
               hasSkinTone ||
               (hasTag && hasExtendedPictographic) ||
               hasDefaultEmojiCp;
    }

    private static bool TryFindExtendedPictographicBeforeZwj(
        string text,
        int zwjPos,
        out int anchorPos,
        out int anchorCp)
    {
        int scanPos = zwjPos;
        while (scanPos > 0)
        {
            int cp = ReadCodePointBackward(text, scanPos, out int prevPos);
            if (IsExtend(text, prevPos, cp))
            {
                scanPos = prevPos;
                continue;
            }

            if (IsExtendedPictographic(cp))
            {
                anchorPos = prevPos;
                anchorCp = cp;
                return true;
            }

            break;
        }

        anchorPos = 0;
        anchorCp = 0;
        return false;
    }

    private static int CountPrecedingRegionalIndicators(string text, int pos)
    {
        int count = 0;
        int cursor = pos;
        while (cursor > 0)
        {
            int cp = ReadCodePointBackward(text, cursor, out int prevPos);
            if (!IsRegionalIndicator(cp))
            {
                break;
            }

            count++;
            cursor = prevPos;
        }

        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadCodePointForward(string text, int pos, out int nextPos)
    {
        char c = text[pos];
        if (char.IsHighSurrogate(c) && pos + 1 < text.Length && char.IsLowSurrogate(text[pos + 1]))
        {
            nextPos = pos + 2;
            return char.ConvertToUtf32(c, text[pos + 1]);
        }

        nextPos = pos + 1;
        return c;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadCodePointForwardBounded(string text, int pos, int end, out int nextPos)
    {
        char c = text[pos];
        if (char.IsHighSurrogate(c) && pos + 1 < end && char.IsLowSurrogate(text[pos + 1]))
        {
            nextPos = pos + 2;
            return char.ConvertToUtf32(c, text[pos + 1]);
        }

        nextPos = pos + 1;
        return c;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadCodePointBackward(string text, int endPos, out int startPos)
    {
        char c = text[endPos - 1];
        if (char.IsLowSurrogate(c) && endPos >= 2 && char.IsHighSurrogate(text[endPos - 2]))
        {
            startPos = endPos - 2;
            return char.ConvertToUtf32(text[endPos - 2], c);
        }

        startPos = endPos - 1;
        return c;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsRegionalIndicator(int cp) => cp >= 0x1F1E6 && cp <= 0x1F1FF;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsSkinToneModifier(int cp) => cp >= 0x1F3FB && cp <= 0x1F3FF;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsTagCharacter(int cp) => cp >= 0xE0020 && cp <= 0xE007F;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsControl(int cp)
    {
        if (cp < 0x20)
        {
            return cp != '\r' && cp != '\n';
        }

        if (cp < 0x7F)
        {
            return false;
        }

        if (cp <= 0x9F || cp == 0x00AD)
        {
            return true;
        }

        if (cp < 0x061C)
        {
            return false;
        }

        return cp == 0x061C ||
               cp == 0x180E ||
               cp == 0x200B ||
               cp == 0x200E || cp == 0x200F ||
               (cp >= 0x2028 && cp <= 0x202E) ||
               (cp >= 0x2060 && cp <= 0x206F) ||
               cp == 0xFEFF ||
               (cp >= 0xFFF9 && cp <= 0xFFFB) ||
               cp == 0xE0001;
    }

    private static bool IsExtend(string text, int pos, int cp)
    {
        if (cp < 0x0300 || cp == ZeroWidthJoiner)
        {
            return false;
        }

        // Combining Diacritical Marks & Symbols (including U+20E3 keycap)
        if ((cp >= 0x0300 && cp <= 0x036F) ||
            (cp >= 0x1AB0 && cp <= 0x1AFF) ||
            (cp >= 0x1DC0 && cp <= 0x1DFF) ||
            (cp >= 0x20D0 && cp <= 0x20FF) ||
            (cp >= 0xFE20 && cp <= 0xFE2F))
        {
            return true;
        }

        // Variation Selectors (U+FE00..U+FE0F, U+E0100..U+E01EF, Mongolian FVS), ZWNJ,
        // Fitzpatrick skin-tone modifiers, Tag sequences, Halfwidth Japanese voiced marks.
        if ((cp >= 0xFE00 && cp <= 0xFE0F) ||
            (cp >= 0xE0100 && cp <= 0xE01EF) ||
            (cp >= 0x1F3FB && cp <= 0x1F3FF) ||
            (cp >= 0xE0020 && cp <= 0xE007F) ||
            cp == ZeroWidthNonJoiner ||
            cp == 0xFF9E || cp == 0xFF9F ||
            (cp >= 0x180B && cp <= 0x180D) || cp == 0x180F)
        {
            return true;
        }

        // Arabic harakat & Hebrew niqqud fast ranges (also covered by CharUnicodeInfo across TFMs).
        if ((cp >= 0x0591 && cp <= 0x05BD) ||
            cp == 0x05BF || cp == 0x05C1 || cp == 0x05C2 || cp == 0x05C4 || cp == 0x05C5 || cp == 0x05C7 ||
            (cp >= 0x0610 && cp <= 0x061A) ||
            (cp >= 0x064B && cp <= 0x065F) ||
            cp == 0x0670 ||
            (cp >= 0x06D6 && cp <= 0x06DC) ||
            (cp >= 0x06DF && cp <= 0x06E4) ||
            cp == 0x06E7 || cp == 0x06E8 ||
            (cp >= 0x06EA && cp <= 0x06ED))
        {
            return true;
        }

        // Devanagari / Indic non-spacing marks, Thai/Lao marks, and all remaining Unicode Mn / Me categories.
        UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(text, pos);
        return category == UnicodeCategory.NonSpacingMark ||
               category == UnicodeCategory.EnclosingMark;
    }

    private static bool IsSpacingCombiningMark(string text, int pos, int cp)
    {
        // All Unicode SpacingCombiningMark characters start at U+0903 (Devanagari Sign Visarga).
        if (cp < 0x0903)
        {
            return false;
        }

        return CharUnicodeInfo.GetUnicodeCategory(text, pos) == UnicodeCategory.SpacingCombiningMark;
    }

    private static bool IsExtendedPictographic(int cp)
    {
        if (cp < 0x00A9)
        {
            return false;
        }

        // Main supplementary pictographic & emoji blocks (excluding Fitzpatrick skin-tone modifiers U+1F3FB..U+1F3FF).
        if ((cp >= 0x1F300 && cp <= 0x1F3FA) ||
            (cp >= 0x1F400 && cp <= 0x1FAFF) ||
            (cp >= 0x1FC00 && cp <= 0x1FFFD))
        {
            return true;
        }

        // BMP Miscellaneous Symbols & Dingbats (U+2600..U+27BF).
        if (cp >= 0x2600 && cp <= 0x27BF)
        {
            return true;
        }

        // Remaining UTS #51 Extended_Pictographic code points (used in Emoji & Emoji ZWJ sequences such as
        // U+2194/U+2195 head-shaking, U+2B1B black bird/cat, U+23E9..U+23FA media controls, U+1F000..U+1F265).
        return cp == 0x00A9 || cp == 0x00AE ||
               cp == 0x203C || cp == 0x2049 ||
               cp == 0x2122 || cp == 0x2139 ||
               (cp >= 0x2194 && cp <= 0x2199) ||
               (cp >= 0x21A9 && cp <= 0x21AA) ||
               (cp >= 0x231A && cp <= 0x231B) ||
               cp == 0x2328 || cp == 0x2388 || cp == 0x23CF ||
               (cp >= 0x23E9 && cp <= 0x23F3) ||
               (cp >= 0x23F8 && cp <= 0x23FA) ||
               cp == 0x24C2 ||
               (cp >= 0x25AA && cp <= 0x25AB) ||
               cp == 0x25B6 || cp == 0x25C0 ||
               (cp >= 0x25FB && cp <= 0x25FE) ||
               (cp >= 0x2934 && cp <= 0x2935) ||
               (cp >= 0x2B05 && cp <= 0x2B07) ||
               (cp >= 0x2B1B && cp <= 0x2B1C) ||
               cp == 0x2B50 || cp == 0x2B55 ||
               cp == 0x3030 || cp == 0x303D ||
               cp == 0x3297 || cp == 0x3299 ||
               (cp >= 0x1F000 && cp <= 0x1F0FF) ||
               (cp >= 0x1F10D && cp <= 0x1F10F) ||
               cp == 0x1F12F ||
               (cp >= 0x1F16C && cp <= 0x1F171) ||
               (cp >= 0x1F17E && cp <= 0x1F17F) ||
               cp == 0x1F18E ||
               (cp >= 0x1F191 && cp <= 0x1F19A) ||
               (cp >= 0x1F1AD && cp <= 0x1F1E5) ||
               (cp >= 0x1F201 && cp <= 0x1F20F) ||
               cp == 0x1F21A || cp == 0x1F22F ||
               (cp >= 0x1F232 && cp <= 0x1F23A) ||
               (cp >= 0x1F250 && cp <= 0x1F251) ||
               (cp >= 0x1F260 && cp <= 0x1F265);
    }

    private enum HangulKind : byte
    {
        None = 0,
        L = 1,
        V = 2,
        T = 3,
        LV = 4,
        LVT = 5
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static HangulKind GetHangulKind(int cp)
    {
        if (cp < 0x1100 || cp > 0xD7FB)
        {
            return HangulKind.None;
        }

        if ((cp >= 0x1100 && cp <= 0x115F) || (cp >= 0xA960 && cp <= 0xA97C))
        {
            return HangulKind.L;
        }

        if ((cp >= 0x1160 && cp <= 0x11A7) || (cp >= 0xD7B0 && cp <= 0xD7C6))
        {
            return HangulKind.V;
        }

        if ((cp >= 0x11A8 && cp <= 0x11FF) || (cp >= 0xD7CB && cp <= 0xD7FB))
        {
            return HangulKind.T;
        }

        if (cp >= 0xAC00 && cp <= 0xD7A3)
        {
            return ((cp - 0xAC00) % 28) == 0 ? HangulKind.LV : HangulKind.LVT;
        }

        return HangulKind.None;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ShouldJoinHangul(HangulKind prev, HangulKind next) =>
        (prev == HangulKind.L && (next == HangulKind.L || next == HangulKind.V || next == HangulKind.LV || next == HangulKind.LVT)) ||
        ((prev == HangulKind.LV || prev == HangulKind.V) && (next == HangulKind.V || next == HangulKind.T)) ||
        ((prev == HangulKind.LVT || prev == HangulKind.T) && next == HangulKind.T);
}
