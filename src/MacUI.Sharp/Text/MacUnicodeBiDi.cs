using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Text;

/// <summary>
/// Represents a contiguous visual text run resolved by the Unicode Bidirectional Algorithm (UAX #9).
/// </summary>
/// <param name="StartIndex">Start UTF-16 code unit index in the source string.</param>
/// <param name="Length">Length of the run in UTF-16 code units (never splits UTF-16 surrogate pairs).</param>
/// <param name="Level">Resolved UAX #9 embedding level (even values are left-to-right; odd values are right-to-left).</param>
/// <param name="IsRightToLeft"><see langword="true"/> when <paramref name="Level"/> is odd (right-to-left); otherwise <see langword="false"/>.</param>
/// <param name="VisualOrderIndex">Zero-based index of this run in visual left-to-right display order.</param>
public readonly record struct MacBiDiRun(
    int StartIndex,
    int Length,
    int Level,
    bool IsRightToLeft,
    int VisualOrderIndex);

/// <summary>
/// Zero-dependency, NativeAOT-compatible Unicode Bidirectional Algorithm (UAX #9) engine
/// supporting paragraph direction detection, explicit directional embeddings/overrides/isolates,
/// weak/neutral/paired-bracket resolution, implicit levels, L1 whitespace reset, and L2 visual reordering.
/// </summary>
public static class MacUnicodeBiDi
{
    private const int MaxDepth = 125;
    private const int MaxBracketStackDepth = 63;

    private enum BiDiClass : byte
    {
        // Strong types
        L = 0,
        R = 1,
        AL = 2,

        // Weak types
        EN = 3,
        ES = 4,
        ET = 5,
        AN = 6,
        CS = 7,
        NSM = 8,
        BN = 9,

        // Neutral types
        B = 10,
        S = 11,
        WS = 12,
        ON = 13,

        // Explicit formatting controls
        LRE = 14,
        RLE = 15,
        PDF = 16,
        LRO = 17,
        RLO = 18,
        LRI = 19,
        RLI = 20,
        FSI = 21,
        PDI = 22
    }

    private enum OverrideStatus : byte
    {
        Neutral = 0,
        LeftToRight = 1,
        RightToLeft = 2
    }

    private readonly struct DirectionalStatus
    {
        public readonly byte Level;
        public readonly OverrideStatus Override;
        public readonly bool IsIsolate;

        public DirectionalStatus(byte level, OverrideStatus overrideStatus, bool isIsolate)
        {
            Level = level;
            Override = overrideStatus;
            IsIsolate = isIsolate;
        }
    }

    private readonly struct LevelRun
    {
        public readonly List<int> Indices;
        public readonly byte Level;

        public LevelRun(List<int> indices, byte level)
        {
            Indices = indices;
            Level = level;
        }
    }

    private readonly struct BracketStackEntry
    {
        public readonly int SeqIndex;
        public readonly int ExpectedClose;

        public BracketStackEntry(int seqIndex, int expectedClose)
        {
            SeqIndex = seqIndex;
            ExpectedClose = expectedClose;
        }
    }

    private readonly struct BracketPair : IComparable<BracketPair>
    {
        public readonly int OpenSeqIndex;
        public readonly int CloseSeqIndex;

        public BracketPair(int openSeqIndex, int closeSeqIndex)
        {
            OpenSeqIndex = openSeqIndex;
            CloseSeqIndex = closeSeqIndex;
        }

        public int CompareTo(BracketPair other) => OpenSeqIndex.CompareTo(other.OpenSeqIndex);
    }

    private struct RawRun
    {
        public int StartIndex;
        public int Length;
        public int Level;

        public RawRun(int startIndex, int length, int level)
        {
            StartIndex = startIndex;
            Length = length;
            Level = level;
        }
    }

    private static readonly BiDiClass[] AsciiClasses = CreateAsciiTable();

    private static BiDiClass[] CreateAsciiTable()
    {
        var table = new BiDiClass[128];
        for (int i = 0; i < 128; i++)
            table[i] = BiDiClass.ON;

        // C0 controls & Boundary Neutrals
        for (int i = 0x00; i <= 0x08; i++) table[i] = BiDiClass.BN;
        table[0x09] = BiDiClass.S;  // TAB
        table[0x0A] = BiDiClass.B;  // LF
        table[0x0B] = BiDiClass.S;  // VT
        table[0x0C] = BiDiClass.WS; // FF
        table[0x0D] = BiDiClass.B;  // CR
        for (int i = 0x0E; i <= 0x1B; i++) table[i] = BiDiClass.BN;
        table[0x1C] = BiDiClass.B;  // FS
        table[0x1D] = BiDiClass.B;  // GS
        table[0x1E] = BiDiClass.B;  // RS
        table[0x1F] = BiDiClass.S;  // US
        table[0x20] = BiDiClass.WS; // Space
        table[0x7F] = BiDiClass.BN; // DEL

        // Terminators & Separators
        table['#'] = BiDiClass.ET;
        table['$'] = BiDiClass.ET;
        table['%'] = BiDiClass.ET;
        table['+'] = BiDiClass.ES;
        table['-'] = BiDiClass.ES;
        table[','] = BiDiClass.CS;
        table['.'] = BiDiClass.CS;
        table['/'] = BiDiClass.CS;
        table[':'] = BiDiClass.CS;

        // European Digits
        for (int i = '0'; i <= '9'; i++) table[i] = BiDiClass.EN;

        // Latin Letters
        for (int i = 'A'; i <= 'Z'; i++) table[i] = BiDiClass.L;
        for (int i = 'a'; i <= 'z'; i++) table[i] = BiDiClass.L;

        return table;
    }

    /// <summary>
    /// Performs a zero-allocation O(N) check indicating whether <paramref name="text"/> contains
    /// any right-to-left strong characters (Hebrew, Arabic, Syriac, Thaana, NKo, Samaritan, Mandaic,
    /// RTL marks, or RTL presentation forms) or explicit RTL directional controls.
    /// </summary>
    /// <param name="text">Input text to inspect.</param>
    /// <returns><see langword="true"/> if right-to-left characters or controls are present; otherwise <see langword="false"/>.</returns>
    public static bool ContainsRtlCharacters(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return false;

        string source = text!;
        int length = source.Length;

        for (int i = 0; i < length; i++)
        {
            char c = source[i];

            // Fast-skip ASCII, Latin, Greek, Cyrillic, Armenian, CJK Unified Ideographs, and Hangul.
            if (c < 0x0590 || (c >= 0x3400 && c <= 0xD7FF))
                continue;

            int charIndex = i;
            int cp;
            if (char.IsHighSurrogate(c) && i + 1 < length && char.IsLowSurrogate(source[i + 1]))
            {
                cp = char.ConvertToUtf32(c, source[i + 1]);
                i++;
            }
            else
            {
                cp = c;
            }

            BiDiClass cls = ClassifyCodePoint(cp, source, charIndex);
            if (cls == BiDiClass.R ||
                cls == BiDiClass.AL ||
                cls == BiDiClass.RLE ||
                cls == BiDiClass.RLO ||
                cls == BiDiClass.RLI)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Detects the paragraph base flow direction per UAX #9 rules P2–P3.
    /// </summary>
    /// <param name="text">Input text whose first strong character determines direction when <paramref name="preferred"/> is <see cref="MacFlowDirection.Auto"/>.</param>
    /// <param name="preferred">Explicit flow direction override, or <see cref="MacFlowDirection.Auto"/> to auto-detect.</param>
    /// <returns>Either <see cref="MacFlowDirection.LeftToRight"/> or <see cref="MacFlowDirection.RightToLeft"/>.</returns>
    public static MacFlowDirection DetectParagraphDirection(
        string? text,
        MacFlowDirection preferred = MacFlowDirection.Auto)
    {
        if (preferred == MacFlowDirection.LeftToRight)
            return MacFlowDirection.LeftToRight;
        if (preferred == MacFlowDirection.RightToLeft)
            return MacFlowDirection.RightToLeft;

        if (string.IsNullOrEmpty(text))
            return MacFlowDirection.LeftToRight;

        string source = text!;
        return DetectRangeDirection(source, 0, source.Length);
    }

    /// <summary>
    /// Resolves <paramref name="text"/> into ordered visual left-to-right bidirectional runs
    /// according to the Unicode Bidirectional Algorithm (UAX #9).
    /// </summary>
    /// <param name="text">Logical-order input text.</param>
    /// <param name="baseDirection">Paragraph base direction, or <see cref="MacFlowDirection.Auto"/> to detect per paragraph.</param>
    /// <returns>
    /// A read-only list of <see cref="MacBiDiRun"/> values ordered in visual left-to-right order
    /// with <see cref="MacBiDiRun.VisualOrderIndex"/> assigned sequentially from <c>0</c> to <c>Count - 1</c>.
    /// </returns>
    public static IReadOnlyList<MacBiDiRun> ResolveVisualRuns(
        string? text,
        MacFlowDirection baseDirection = MacFlowDirection.Auto)
    {
        if (string.IsNullOrEmpty(text))
            return Array.Empty<MacBiDiRun>();

        string source = text!;

        // O(N) zero-allocation fast path for pure LTR text.
        if (baseDirection != MacFlowDirection.RightToLeft && !ContainsRtlCharacters(source))
            return new[] { new MacBiDiRun(0, source.Length, 0, false, 0) };

        var allRawRuns = new List<RawRun>();
        int length = source.Length;
        int pos = 0;

        // UAX #9 P1: Split text into paragraphs at paragraph separators (B).
        while (pos < length)
        {
            int paraStart = pos;
            int contentEnd = pos;
            int sepEnd = pos;

            while (pos < length)
            {
                char c = source[pos];
                if (c == '\r')
                {
                    contentEnd = pos;
                    if (pos + 1 < length && source[pos + 1] == '\n')
                        pos += 2;
                    else
                        pos += 1;
                    sepEnd = pos;
                    break;
                }

                if (c == '\n' || c == '\u0085' || c == '\u2029' || c == '\u001C' || c == '\u001D' || c == '\u001E')
                {
                    contentEnd = pos;
                    pos += 1;
                    sepEnd = pos;
                    break;
                }

                if (char.IsHighSurrogate(c) && pos + 1 < length && char.IsLowSurrogate(source[pos + 1]))
                    pos += 2;
                else
                    pos += 1;

                contentEnd = pos;
                sepEnd = pos;
            }

            ResolveParagraph(source, paraStart, contentEnd, sepEnd, baseDirection, allRawRuns);
        }

        if (allRawRuns.Count == 0)
            return Array.Empty<MacBiDiRun>();

        var result = new MacBiDiRun[allRawRuns.Count];
        for (int i = 0; i < allRawRuns.Count; i++)
        {
            RawRun raw = allRawRuns[i];
            result[i] = new MacBiDiRun(
                raw.StartIndex,
                raw.Length,
                raw.Level,
                (raw.Level & 1) != 0,
                i);
        }

        return result;
    }

    /// <summary>
    /// Produces a visual left-to-right preview string by applying UAX #9 run reordering,
    /// grapheme/surrogate-safe RTL run reversal, and L4 mirrored bracket substitution.
    /// </summary>
    /// <param name="text">Logical-order input text.</param>
    /// <param name="baseDirection">Paragraph base direction, or <see cref="MacFlowDirection.Auto"/> to detect per paragraph.</param>
    /// <returns>The visually reordered preview string.</returns>
    public static string ApplyVisualReorderingPreview(
        string text,
        MacFlowDirection baseDirection = MacFlowDirection.Auto)
    {
        if (string.IsNullOrEmpty(text))
            return text ?? string.Empty;

        if (baseDirection != MacFlowDirection.RightToLeft && !ContainsRtlCharacters(text))
            return text;

        IReadOnlyList<MacBiDiRun> runs = ResolveVisualRuns(text, baseDirection);
        if (runs.Count == 0)
            return string.Empty;

        if (runs.Count == 1 && !runs[0].IsRightToLeft)
            return text;

        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < runs.Count; i++)
        {
            MacBiDiRun run = runs[i];
            if (run.Length <= 0)
                continue;

            if (!run.IsRightToLeft || IsParagraphOrLineSeparatorRun(text, run.StartIndex, run.Length))
            {
                sb.Append(text, run.StartIndex, run.Length);
            }
            else
            {
                AppendReversedRtlRun(sb, text, run.StartIndex, run.Length);
            }
        }

        return sb.ToString();
    }

    private static MacFlowDirection DetectRangeDirection(string source, int start, int end)
    {
        int isolateDepth = 0;

        for (int i = start; i < end; i++)
        {
            int charIndex = i;
            char c = source[i];
            int cp;

            if (char.IsHighSurrogate(c) && i + 1 < end && char.IsLowSurrogate(source[i + 1]))
            {
                cp = char.ConvertToUtf32(c, source[i + 1]);
                i++;
            }
            else
            {
                cp = c;
            }

            BiDiClass cls = ClassifyCodePoint(cp, source, charIndex);

            if (cls == BiDiClass.LRI || cls == BiDiClass.RLI || cls == BiDiClass.FSI)
            {
                isolateDepth++;
                continue;
            }

            if (cls == BiDiClass.PDI)
            {
                if (isolateDepth > 0)
                    isolateDepth--;
                continue;
            }

            if (isolateDepth > 0)
                continue;

            if (cls == BiDiClass.L)
                return MacFlowDirection.LeftToRight;

            if (cls == BiDiClass.R || cls == BiDiClass.AL)
                return MacFlowDirection.RightToLeft;
        }

        return MacFlowDirection.LeftToRight;
    }

    private static void ResolveParagraph(
        string source,
        int paraStart,
        int contentEnd,
        int sepEnd,
        MacFlowDirection baseDirection,
        List<RawRun> output)
    {
        MacFlowDirection paraDir = baseDirection == MacFlowDirection.Auto
            ? DetectRangeDirection(source, paraStart, contentEnd)
            : baseDirection;

        byte paragraphLevel = paraDir == MacFlowDirection.RightToLeft ? (byte)1 : (byte)0;
        int sepLength = sepEnd - contentEnd;

        if (contentEnd <= paraStart)
        {
            if (sepLength > 0)
                output.Add(new RawRun(contentEnd, sepLength, paragraphLevel));
            return;
        }

        // Decode paragraph content into code-point elements so surrogate pairs are never split.
        int maxCount = contentEnd - paraStart;
        var charOffsets = new int[maxCount + 1];
        var codePoints = new int[maxCount];
        var origTypes = new BiDiClass[maxCount];
        var types = new BiDiClass[maxCount];
        var explicitLevels = new byte[maxCount];
        var levels = new byte[maxCount];

        int count = 0;
        for (int i = paraStart; i < contentEnd;)
        {
            charOffsets[count] = i;
            char c = source[i];
            int cp;
            int step;

            if (char.IsHighSurrogate(c) && i + 1 < contentEnd && char.IsLowSurrogate(source[i + 1]))
            {
                cp = char.ConvertToUtf32(c, source[i + 1]);
                step = 2;
            }
            else
            {
                cp = c;
                step = 1;
            }

            BiDiClass cls = ClassifyCodePoint(cp, source, i);
            codePoints[count] = cp;
            origTypes[count] = cls;
            types[count] = cls;
            count++;
            i += step;
        }

        charOffsets[count] = contentEnd;

        // Precompute isolate matching pairs (LRI/RLI/FSI <-> PDI) for X5c and BD13.
        var matchingPdi = new int[count];
        var matchingInitiator = new int[count];
        for (int i = 0; i < count; i++)
        {
            matchingPdi[i] = -1;
            matchingInitiator[i] = -1;
        }

        ComputeIsolatePairs(origTypes, count, matchingPdi, matchingInitiator);

        // X1–X8: Resolve explicit embedding levels, overrides, and isolates.
        ResolveExplicitLevels(origTypes, types, explicitLevels, count, paragraphLevel, matchingPdi);
        Array.Copy(explicitLevels, levels, count);

        // X10 (BD7 + BD13): Partition into isolating run sequences and run W1–W7, N0–N2, I1–I2.
        List<LevelRun> levelRuns = BuildLevelRuns(types, explicitLevels, count);
        var runByFirstElement = new Dictionary<int, int>(levelRuns.Count);
        for (int r = 0; r < levelRuns.Count; r++)
            runByFirstElement[levelRuns[r].Indices[0]] = r;

        var runConsumed = new bool[levelRuns.Count];
        for (int r = 0; r < levelRuns.Count; r++)
        {
            if (runConsumed[r])
                continue;

            int firstElem = levelRuns[r].Indices[0];
            if (origTypes[firstElem] == BiDiClass.PDI && matchingInitiator[firstElem] >= 0)
            {
                // This run starts with a matched PDI and will be linked by its initiator's run.
                // However, if the initiator was in the same run or overflowed, check if unconsumed later.
                int initIdx = matchingInitiator[firstElem];
                if (CanLinkInitiatorRun(levelRuns, r, initIdx))
                    continue;
            }

            var seq = new List<int>(levelRuns[r].Indices.Count);
            int curRun = r;
            byte seqLevel = levelRuns[r].Level;

            while (curRun >= 0 && !runConsumed[curRun])
            {
                runConsumed[curRun] = true;
                List<int> runIndices = levelRuns[curRun].Indices;
                for (int k = 0; k < runIndices.Count; k++)
                    seq.Add(runIndices[k]);

                int lastElem = runIndices[runIndices.Count - 1];
                if (IsIsolateInitiator(origTypes[lastElem]))
                {
                    int pdiIdx = matchingPdi[lastElem];
                    if (pdiIdx >= 0 && runByFirstElement.TryGetValue(pdiIdx, out int nextRun) &&
                        !runConsumed[nextRun] && levelRuns[nextRun].Level == seqLevel)
                    {
                        curRun = nextRun;
                        continue;
                    }
                }

                curRun = -1;
            }

            ResolveIsolatingRunSequence(
                seq,
                seqLevel,
                paragraphLevel,
                codePoints,
                origTypes,
                types,
                explicitLevels,
                levels,
                count,
                matchingPdi);
        }

        // Resolve any remaining runs that were skipped due to non-standard isolate overlap.
        for (int r = 0; r < levelRuns.Count; r++)
        {
            if (runConsumed[r])
                continue;
            runConsumed[r] = true;
            ResolveIsolatingRunSequence(
                levelRuns[r].Indices,
                levelRuns[r].Level,
                paragraphLevel,
                codePoints,
                origTypes,
                types,
                explicitLevels,
                levels,
                count,
                matchingPdi);
        }

        // Propagate resolved levels to boundary neutrals (e.g., ZWNJ/ZWJ) so they do not fragment runs.
        byte lastResolvedLevel = paragraphLevel;
        for (int i = 0; i < count; i++)
        {
            if (types[i] == BiDiClass.BN)
            {
                if (origTypes[i] == BiDiClass.BN)
                    levels[i] = lastResolvedLevel;
            }
            else
            {
                lastResolvedLevel = levels[i];
            }
        }

        // Split by U+2028 (Line Separator) for L1 and L2 so lines never reorder across line breaks.
        int lineStart = 0;
        for (int i = 0; i < count; i++)
        {
            if (codePoints[i] == 0x2028)
            {
                ApplyL1AndL2ForLine(charOffsets, origTypes, levels, lineStart, i, paragraphLevel, output);
                levels[i] = paragraphLevel;
                AppendSeparatorRun(output, charOffsets[i], charOffsets[i + 1] - charOffsets[i], paragraphLevel);
                lineStart = i + 1;
            }
        }

        if (lineStart < count)
            ApplyL1AndL2ForLine(charOffsets, origTypes, levels, lineStart, count, paragraphLevel, output);

        if (sepLength > 0)
            AppendSeparatorRun(output, contentEnd, sepLength, paragraphLevel);
    }

    private static void AppendSeparatorRun(List<RawRun> output, int startIndex, int length, byte paragraphLevel)
    {
        // In LTR paragraphs, merge the line/paragraph separator into the preceding level-0 run to minimize run count.
        if (paragraphLevel == 0 && output.Count > 0)
        {
            RawRun last = output[output.Count - 1];
            if (last.Level == 0 && last.StartIndex + last.Length == startIndex)
            {
                output[output.Count - 1] = new RawRun(last.StartIndex, last.Length + length, 0);
                return;
            }
        }

        output.Add(new RawRun(startIndex, length, paragraphLevel));
    }

    private static bool CanLinkInitiatorRun(List<LevelRun> levelRuns, int targetRunIndex, int initiatorElementIndex)
    {
        byte targetLevel = levelRuns[targetRunIndex].Level;
        for (int r = 0; r < targetRunIndex; r++)
        {
            if (levelRuns[r].Level != targetLevel)
                continue;
            List<int> indices = levelRuns[r].Indices;
            if (indices[indices.Count - 1] == initiatorElementIndex)
                return true;
        }

        return false;
    }

    private static void ComputeIsolatePairs(
        BiDiClass[] origTypes,
        int count,
        int[] matchingPdi,
        int[] matchingInitiator)
    {
        var stack = new int[count];
        int sp = 0;

        for (int i = 0; i < count; i++)
        {
            BiDiClass cls = origTypes[i];
            if (IsIsolateInitiator(cls))
            {
                stack[sp++] = i;
            }
            else if (cls == BiDiClass.PDI && sp > 0)
            {
                int initIdx = stack[--sp];
                matchingPdi[initIdx] = i;
                matchingInitiator[i] = initIdx;
            }
        }
    }

    private static void ResolveExplicitLevels(
        BiDiClass[] origTypes,
        BiDiClass[] types,
        byte[] levels,
        int count,
        byte paragraphLevel,
        int[] matchingPdi)
    {
        var stack = new DirectionalStatus[MaxDepth + 2];
        int sp = 0;
        stack[0] = new DirectionalStatus(paragraphLevel, OverrideStatus.Neutral, false);

        int overflowIsolateCount = 0;
        int overflowEmbeddingCount = 0;
        int validIsolateCount = 0;

        for (int i = 0; i < count; i++)
        {
            BiDiClass cls = origTypes[i];
            DirectionalStatus top = stack[sp];

            switch (cls)
            {
                case BiDiClass.RLE:
                case BiDiClass.LRE:
                case BiDiClass.RLO:
                case BiDiClass.LRO:
                {
                    bool isRtl = cls == BiDiClass.RLE || cls == BiDiClass.RLO;
                    int nextLevel = isRtl
                        ? (top.Level + 1) | 1
                        : (top.Level + 2) & ~1;

                    levels[i] = top.Level;
                    types[i] = BiDiClass.BN;

                    if (nextLevel <= MaxDepth && overflowIsolateCount == 0 && overflowEmbeddingCount == 0)
                    {
                        OverrideStatus ovr = cls == BiDiClass.LRO
                            ? OverrideStatus.LeftToRight
                            : cls == BiDiClass.RLO
                                ? OverrideStatus.RightToLeft
                                : OverrideStatus.Neutral;

                        stack[++sp] = new DirectionalStatus((byte)nextLevel, ovr, false);
                    }
                    else if (overflowIsolateCount == 0)
                    {
                        overflowEmbeddingCount++;
                    }
                    break;
                }

                case BiDiClass.RLI:
                case BiDiClass.LRI:
                case BiDiClass.FSI:
                {
                    levels[i] = top.Level;
                    if (top.Override == OverrideStatus.LeftToRight)
                        types[i] = BiDiClass.L;
                    else if (top.Override == OverrideStatus.RightToLeft)
                        types[i] = BiDiClass.R;

                    bool isRtl;
                    if (cls == BiDiClass.RLI)
                    {
                        isRtl = true;
                    }
                    else if (cls == BiDiClass.LRI)
                    {
                        isRtl = false;
                    }
                    else
                    {
                        int isolateEnd = matchingPdi[i] >= 0 ? matchingPdi[i] : count;
                        isRtl = DetectIsolateStrongRtl(origTypes, i + 1, isolateEnd);
                    }

                    int nextLevel = isRtl
                        ? (top.Level + 1) | 1
                        : (top.Level + 2) & ~1;

                    if (nextLevel <= MaxDepth && overflowIsolateCount == 0 && overflowEmbeddingCount == 0)
                    {
                        validIsolateCount++;
                        stack[++sp] = new DirectionalStatus((byte)nextLevel, OverrideStatus.Neutral, true);
                    }
                    else
                    {
                        overflowIsolateCount++;
                    }
                    break;
                }

                case BiDiClass.PDI:
                {
                    if (overflowIsolateCount > 0)
                    {
                        overflowIsolateCount--;
                    }
                    else if (validIsolateCount > 0)
                    {
                        overflowEmbeddingCount = 0;
                        while (sp > 0 && !stack[sp].IsIsolate)
                            sp--;
                        if (sp > 0)
                            sp--;
                        validIsolateCount--;
                    }

                    DirectionalStatus afterPop = stack[sp];
                    levels[i] = afterPop.Level;
                    if (afterPop.Override == OverrideStatus.LeftToRight)
                        types[i] = BiDiClass.L;
                    else if (afterPop.Override == OverrideStatus.RightToLeft)
                        types[i] = BiDiClass.R;
                    break;
                }

                case BiDiClass.PDF:
                {
                    if (overflowIsolateCount > 0)
                    {
                        // Do nothing per X7.
                    }
                    else if (overflowEmbeddingCount > 0)
                    {
                        overflowEmbeddingCount--;
                    }
                    else if (!top.IsIsolate && sp > 0)
                    {
                        sp--;
                    }

                    levels[i] = stack[sp].Level;
                    types[i] = BiDiClass.BN;
                    break;
                }

                case BiDiClass.BN:
                {
                    levels[i] = top.Level;
                    break;
                }

                default:
                {
                    levels[i] = top.Level;
                    if (top.Override == OverrideStatus.LeftToRight)
                        types[i] = BiDiClass.L;
                    else if (top.Override == OverrideStatus.RightToLeft)
                        types[i] = BiDiClass.R;
                    break;
                }
            }
        }
    }

    private static bool DetectIsolateStrongRtl(BiDiClass[] origTypes, int start, int end)
    {
        int nestedDepth = 0;
        for (int i = start; i < end; i++)
        {
            BiDiClass cls = origTypes[i];
            if (IsIsolateInitiator(cls))
            {
                nestedDepth++;
                continue;
            }

            if (cls == BiDiClass.PDI)
            {
                if (nestedDepth > 0)
                    nestedDepth--;
                continue;
            }

            if (nestedDepth > 0)
                continue;

            if (cls == BiDiClass.L)
                return false;
            if (cls == BiDiClass.R || cls == BiDiClass.AL)
                return true;
        }

        return false;
    }

    private static List<LevelRun> BuildLevelRuns(BiDiClass[] types, byte[] levels, int count)
    {
        var runs = new List<LevelRun>();
        List<int>? current = null;
        byte currentLevel = 0;

        for (int i = 0; i < count; i++)
        {
            if (types[i] == BiDiClass.BN)
                continue;

            byte level = levels[i];
            if (current == null || level != currentLevel)
            {
                current = new List<int>();
                currentLevel = level;
                runs.Add(new LevelRun(current, currentLevel));
            }

            current.Add(i);
        }

        return runs;
    }

    private static void ResolveIsolatingRunSequence(
        List<int> seq,
        byte seqLevel,
        byte paragraphLevel,
        int[] codePoints,
        BiDiClass[] origTypes,
        BiDiClass[] types,
        byte[] explicitLevels,
        byte[] levels,
        int totalCount,
        int[] matchingPdi)
    {
        int len = seq.Count;
        if (len == 0)
            return;

        // Compute sos (start-of-sequence) and eos (end-of-sequence) per X10 using explicit X1–X8 levels.
        int firstIdx = seq[0];
        byte prevLevel = paragraphLevel;
        for (int p = firstIdx - 1; p >= 0; p--)
        {
            if (types[p] != BiDiClass.BN)
            {
                prevLevel = explicitLevels[p];
                break;
            }
        }

        int lastIdx = seq[len - 1];
        byte nextLevel = paragraphLevel;
        if (!(IsIsolateInitiator(origTypes[lastIdx]) && matchingPdi[lastIdx] < 0))
        {
            for (int n = lastIdx + 1; n < totalCount; n++)
            {
                if (types[n] != BiDiClass.BN)
                {
                    nextLevel = explicitLevels[n];
                    break;
                }
            }
        }

        BiDiClass sos = (Math.Max(prevLevel, seqLevel) & 1) != 0 ? BiDiClass.R : BiDiClass.L;
        BiDiClass eos = (Math.Max(nextLevel, seqLevel) & 1) != 0 ? BiDiClass.R : BiDiClass.L;
        BiDiClass embeddingDir = (seqLevel & 1) != 0 ? BiDiClass.R : BiDiClass.L;

        // W1: Examine each nonspacing mark (NSM) and change its type to the type of the previous character.
        for (int k = 0; k < len; k++)
        {
            int idx = seq[k];
            if (types[idx] == BiDiClass.NSM)
            {
                if (k == 0)
                {
                    types[idx] = sos;
                }
                else
                {
                    BiDiClass prev = types[seq[k - 1]];
                    types[idx] = IsIsolateControl(prev) ? BiDiClass.ON : prev;
                }
            }
        }

        // W2: Search backward from each EN to the first strong type; if AL, change EN to AN.
        BiDiClass lastStrongW2 = sos;
        for (int k = 0; k < len; k++)
        {
            int idx = seq[k];
            BiDiClass t = types[idx];
            if (t == BiDiClass.L || t == BiDiClass.R || t == BiDiClass.AL)
                lastStrongW2 = t;
            else if (t == BiDiClass.EN && lastStrongW2 == BiDiClass.AL)
                types[idx] = BiDiClass.AN;
        }

        // W3: Change all ALs to R.
        for (int k = 0; k < len; k++)
        {
            int idx = seq[k];
            if (types[idx] == BiDiClass.AL)
                types[idx] = BiDiClass.R;
        }

        // W4: Single ES between two ENs becomes EN; single CS between two numbers of same type becomes that type.
        for (int k = 1; k < len - 1; k++)
        {
            int idx = seq[k];
            BiDiClass t = types[idx];
            if (t == BiDiClass.ES)
            {
                if (types[seq[k - 1]] == BiDiClass.EN && types[seq[k + 1]] == BiDiClass.EN)
                    types[idx] = BiDiClass.EN;
            }
            else if (t == BiDiClass.CS)
            {
                BiDiClass prev = types[seq[k - 1]];
                BiDiClass next = types[seq[k + 1]];
                if (prev == BiDiClass.EN && next == BiDiClass.EN)
                    types[idx] = BiDiClass.EN;
                else if (prev == BiDiClass.AN && next == BiDiClass.AN)
                    types[idx] = BiDiClass.AN;
            }
        }

        // W5: Sequence of ETs adjacent to EN changes to EN.
        for (int k = 1; k < len; k++)
        {
            int idx = seq[k];
            if (types[idx] == BiDiClass.ET && types[seq[k - 1]] == BiDiClass.EN)
                types[idx] = BiDiClass.EN;
        }

        for (int k = len - 2; k >= 0; k--)
        {
            int idx = seq[k];
            if (types[idx] == BiDiClass.ET && types[seq[k + 1]] == BiDiClass.EN)
                types[idx] = BiDiClass.EN;
        }

        // W6: Remaining separators and terminators (ES, ET, CS) become ON.
        for (int k = 0; k < len; k++)
        {
            int idx = seq[k];
            BiDiClass t = types[idx];
            if (t == BiDiClass.ES || t == BiDiClass.ET || t == BiDiClass.CS)
                types[idx] = BiDiClass.ON;
        }

        // W7: Search backward from each EN to first strong type (L, R, or sos); if L, change EN to L.
        BiDiClass lastStrongW7 = sos;
        for (int k = 0; k < len; k++)
        {
            int idx = seq[k];
            BiDiClass t = types[idx];
            if (t == BiDiClass.L || t == BiDiClass.R)
                lastStrongW7 = t;
            else if (t == BiDiClass.EN && lastStrongW7 == BiDiClass.L)
                types[idx] = BiDiClass.L;
        }

        // N0: Paired bracket resolution (BD16 + N0).
        ResolvePairedBracketsN0(seq, codePoints, origTypes, types, sos, embeddingDir);

        // N1 & N2: Resolve neutral and isolate formatting characters.
        for (int k = 0; k < len; k++)
        {
            if (!IsNeutralOrIsolate(types[seq[k]]))
                continue;

            int runStart = k;
            while (k + 1 < len && IsNeutralOrIsolate(types[seq[k + 1]]))
                k++;

            BiDiClass leftStrong = runStart == 0
                ? sos
                : ToStrongForNeutral(types[seq[runStart - 1]]);
            BiDiClass rightStrong = k == len - 1
                ? eos
                : ToStrongForNeutral(types[seq[k + 1]]);

            // N1: Matching strong types on both sides; N2: otherwise embedding direction.
            BiDiClass resolved = (leftStrong == rightStrong && (leftStrong == BiDiClass.L || leftStrong == BiDiClass.R))
                ? leftStrong
                : embeddingDir;

            for (int j = runStart; j <= k; j++)
                types[seq[j]] = resolved;
        }

        // I1 & I2: Resolve implicit embedding levels.
        bool isOdd = (seqLevel & 1) != 0;
        for (int k = 0; k < len; k++)
        {
            int idx = seq[k];
            BiDiClass t = types[idx];
            if (!isOdd)
            {
                // I1 (even level)
                if (t == BiDiClass.R)
                    levels[idx] = (byte)(seqLevel + 1);
                else if (t == BiDiClass.AN || t == BiDiClass.EN)
                    levels[idx] = (byte)(seqLevel + 2);
            }
            else
            {
                // I2 (odd level)
                if (t == BiDiClass.L || t == BiDiClass.EN || t == BiDiClass.AN)
                    levels[idx] = (byte)(seqLevel + 1);
            }
        }
    }

    private static void ResolvePairedBracketsN0(
        List<int> seq,
        int[] codePoints,
        BiDiClass[] origTypes,
        BiDiClass[] types,
        BiDiClass sos,
        BiDiClass embeddingDir)
    {
        int len = seq.Count;
        BracketStackEntry[]? stack = null;
        List<BracketPair>? pairs = null;
        int sp = 0;

        for (int k = 0; k < len; k++)
        {
            int idx = seq[k];
            if (types[idx] != BiDiClass.ON)
                continue;

            int cp = codePoints[idx];
            if (TryGetClosingBracket(cp, out int expectedClose))
            {
                if (sp >= MaxBracketStackDepth)
                    break;

                stack ??= new BracketStackEntry[MaxBracketStackDepth];
                stack[sp++] = new BracketStackEntry(k, expectedClose);
            }
            else if (sp > 0 && IsClosingBracket(cp))
            {
                for (int s = sp - 1; s >= 0; s--)
                {
                    if (BracketsMatch(stack![s].ExpectedClose, cp))
                    {
                        pairs ??= new List<BracketPair>();
                        pairs.Add(new BracketPair(stack[s].SeqIndex, k));
                        sp = s;
                        break;
                    }
                }
            }
        }

        if (pairs == null || pairs.Count == 0)
            return;

        pairs.Sort();

        BiDiClass oppositeDir = embeddingDir == BiDiClass.L ? BiDiClass.R : BiDiClass.L;

        for (int p = 0; p < pairs.Count; p++)
        {
            BracketPair pair = pairs[p];
            bool foundEmbedding = false;
            bool foundOpposite = false;

            for (int k = pair.OpenSeqIndex + 1; k < pair.CloseSeqIndex; k++)
            {
                BiDiClass strong = ToStrongForNeutral(types[seq[k]]);
                if (strong == embeddingDir)
                {
                    foundEmbedding = true;
                    break;
                }

                if (strong == oppositeDir)
                    foundOpposite = true;
            }

            BiDiClass resolved;
            if (foundEmbedding)
            {
                // N0.b: Strong type inside matches embedding direction.
                resolved = embeddingDir;
            }
            else if (foundOpposite)
            {
                // N0.c: Only opposite strong type inside; check preceding context strong type.
                BiDiClass contextStrong = sos;
                for (int k = pair.OpenSeqIndex - 1; k >= 0; k--)
                {
                    BiDiClass strong = ToStrongForNeutral(types[seq[k]]);
                    if (strong == BiDiClass.L || strong == BiDiClass.R)
                    {
                        contextStrong = strong;
                        break;
                    }
                }

                resolved = contextStrong == oppositeDir ? oppositeDir : embeddingDir;
            }
            else
            {
                // N0.d: No strong type inside; defer to N1/N2.
                continue;
            }

            types[seq[pair.OpenSeqIndex]] = resolved;
            types[seq[pair.CloseSeqIndex]] = resolved;

            // Update any NSMs originally following the opening or closing bracket.
            PropagateBracketTypeToFollowingNsm(seq, origTypes, types, pair.OpenSeqIndex, resolved);
            PropagateBracketTypeToFollowingNsm(seq, origTypes, types, pair.CloseSeqIndex, resolved);
        }
    }

    private static void PropagateBracketTypeToFollowingNsm(
        List<int> seq,
        BiDiClass[] origTypes,
        BiDiClass[] types,
        int bracketSeqIndex,
        BiDiClass resolved)
    {
        for (int k = bracketSeqIndex + 1; k < seq.Count; k++)
        {
            int idx = seq[k];
            if (origTypes[idx] == BiDiClass.NSM)
                types[idx] = resolved;
            else
                break;
        }
    }

    private static void ApplyL1AndL2ForLine(
        int[] charOffsets,
        BiDiClass[] origTypes,
        byte[] levels,
        int lineStart,
        int lineEnd,
        byte paragraphLevel,
        List<RawRun> output)
    {
        if (lineEnd <= lineStart)
            return;

        // L1: Reset segment separators (S), whitespace/isolates preceding S, and trailing whitespace/isolates.
        for (int i = lineStart; i < lineEnd; i++)
        {
            BiDiClass orig = origTypes[i];
            if (orig == BiDiClass.S || orig == BiDiClass.B)
            {
                levels[i] = paragraphLevel;
                for (int j = i - 1; j >= lineStart && IsL1Resettable(origTypes[j]); j--)
                    levels[j] = paragraphLevel;
            }
        }

        for (int j = lineEnd - 1; j >= lineStart && IsL1Resettable(origTypes[j]); j--)
            levels[j] = paragraphLevel;

        // Coalesce contiguous elements with identical resolved levels into logical runs.
        int startOutIndex = output.Count;
        int runStartElem = lineStart;
        byte runLevel = levels[lineStart];
        int maxLevel = runLevel;
        int minOddLevel = (runLevel & 1) != 0 ? runLevel : int.MaxValue;

        for (int i = lineStart + 1; i < lineEnd; i++)
        {
            byte level = levels[i];
            if (level != runLevel)
            {
                int startChar = charOffsets[runStartElem];
                int endChar = charOffsets[i];
                output.Add(new RawRun(startChar, endChar - startChar, runLevel));

                runStartElem = i;
                runLevel = level;
                if (level > maxLevel) maxLevel = level;
                if ((level & 1) != 0 && level < minOddLevel) minOddLevel = level;
            }
        }

        int lastStartChar = charOffsets[runStartElem];
        int lastEndChar = charOffsets[lineEnd];
        output.Add(new RawRun(lastStartChar, lastEndChar - lastStartChar, runLevel));

        int runCount = output.Count - startOutIndex;
        if (runCount <= 1 || minOddLevel > maxLevel)
            return;

        // L2: Reverse contiguous run ranges from maxLevel down to minOddLevel.
        for (int level = maxLevel; level >= minOddLevel; level--)
        {
            int i = startOutIndex;
            int endOutIndex = output.Count;

            while (i < endOutIndex)
            {
                if (output[i].Level >= level)
                {
                    int rangeStart = i;
                    while (i < endOutIndex && output[i].Level >= level)
                        i++;

                    int left = rangeStart;
                    int right = i - 1;
                    while (left < right)
                    {
                        RawRun tmp = output[left];
                        output[left] = output[right];
                        output[right] = tmp;
                        left++;
                        right--;
                    }
                }
                else
                {
                    i++;
                }
            }
        }
    }

    private static bool IsParagraphOrLineSeparatorRun(string text, int start, int length)
    {
        if (length == 1)
        {
            char c = text[start];
            return c == '\n' || c == '\r' || c == '\u0085' || c == '\u2028' || c == '\u2029' ||
                   c == '\u001C' || c == '\u001D' || c == '\u001E';
        }

        return length == 2 && text[start] == '\r' && text[start + 1] == '\n';
    }

    private static void AppendReversedRtlRun(StringBuilder sb, string text, int start, int length)
    {
        int end = start + length;

        // Partition the RTL run into base + trailing combining-mark (NSM) clusters so
        // surrogate pairs and diacritics (e.g., Arabic tashkeel / Hebrew nikud) stay intact.
        var clusterStarts = new int[length];
        var clusterLengths = new int[length];
        int clusterCount = 0;

        int i = start;
        while (i < end)
        {
            int cStart = i;
            char c = text[i];

            if (char.IsHighSurrogate(c) && i + 1 < end && char.IsLowSurrogate(text[i + 1]))
                i += 2;
            else
                i += 1;

            // Attach trailing nonspacing marks to their preceding base character.
            while (i < end)
            {
                char nextChar = text[i];
                int nextStep;
                int nextCp;

                if (char.IsHighSurrogate(nextChar) && i + 1 < end && char.IsLowSurrogate(text[i + 1]))
                {
                    nextCp = char.ConvertToUtf32(nextChar, text[i + 1]);
                    nextStep = 2;
                }
                else
                {
                    nextCp = nextChar;
                    nextStep = 1;
                }

                if (ClassifyCodePoint(nextCp, text, i) == BiDiClass.NSM)
                    i += nextStep;
                else
                    break;
            }

            clusterStarts[clusterCount] = cStart;
            clusterLengths[clusterCount] = i - cStart;
            clusterCount++;
        }

        for (int c = clusterCount - 1; c >= 0; c--)
        {
            int cStart = clusterStarts[c];
            int cLen = clusterLengths[c];
            if (cLen == 1)
            {
                sb.Append(GetMirroredChar(text[cStart]));
            }
            else
            {
                char first = text[cStart];
                char mirrored = GetMirroredChar(first);
                if (mirrored != first)
                {
                    sb.Append(mirrored);
                    sb.Append(text, cStart + 1, cLen - 1);
                }
                else
                {
                    sb.Append(text, cStart, cLen);
                }
            }
        }
    }

    private static char GetMirroredChar(char ch) => ch switch
    {
        '(' => ')',
        ')' => '(',
        '[' => ']',
        ']' => '[',
        '{' => '}',
        '}' => '{',
        '<' => '>',
        '>' => '<',
        '\u00AB' => '\u00BB',
        '\u00BB' => '\u00AB',
        '\u2039' => '\u203A',
        '\u203A' => '\u2039',
        '\u27E8' => '\u27E9',
        '\u27E9' => '\u27E8',
        '\u27EA' => '\u27EB',
        '\u27EB' => '\u27EA',
        '\u3008' => '\u3009',
        '\u3009' => '\u3008',
        '\u300A' => '\u300B',
        '\u300B' => '\u300A',
        '\u300C' => '\u300D',
        '\u300D' => '\u300C',
        '\u300E' => '\u300F',
        '\u300F' => '\u300E',
        '\u3010' => '\u3011',
        '\u3011' => '\u3010',
        '\u3014' => '\u3015',
        '\u3015' => '\u3014',
        '\uFF08' => '\uFF09',
        '\uFF09' => '\uFF08',
        '\uFF1C' => '\uFF1E',
        '\uFF1E' => '\uFF1C',
        '\uFF3B' => '\uFF3D',
        '\uFF3D' => '\uFF3B',
        '\uFF5B' => '\uFF5D',
        '\uFF5D' => '\uFF5B',
        _ => ch
    };

    private static bool TryGetClosingBracket(int cp, out int closing)
    {
        switch (cp)
        {
            case '(': closing = ')'; return true;
            case '[': closing = ']'; return true;
            case '{': closing = '}'; return true;
            case 0x2329: closing = 0x232A; return true;
            case 0x27E8: closing = 0x27E9; return true;
            case 0x27EA: closing = 0x27EB; return true;
            case 0x3008: closing = 0x3009; return true;
            case 0x300A: closing = 0x300B; return true;
            case 0x300C: closing = 0x300D; return true;
            case 0x300E: closing = 0x300F; return true;
            case 0x3010: closing = 0x3011; return true;
            case 0x3014: closing = 0x3015; return true;
            case 0xFD3F: closing = 0xFD3E; return true;
            case 0xFF08: closing = 0xFF09; return true;
            case 0xFF3B: closing = 0xFF3D; return true;
            case 0xFF5B: closing = 0xFF5D; return true;
            default: closing = 0; return false;
        }
    }

    private static bool IsClosingBracket(int cp) => cp switch
    {
        ')' or ']' or '}' or 0x232A or 0x27E9 or 0x27EB or
        0x3009 or 0x300B or 0x300D or 0x300F or 0x3011 or 0x3015 or
        0xFD3E or 0xFF09 or 0xFF3D or 0xFF5D => true,
        _ => false
    };

    private static bool BracketsMatch(int expectedClose, int actualClose)
    {
        if (expectedClose == actualClose)
            return true;

        // Canonical equivalents per UAX #9 BD16: U+232A <-> U+3009.
        return (expectedClose == 0x232A && actualClose == 0x3009) ||
               (expectedClose == 0x3009 && actualClose == 0x232A);
    }

    private static bool IsIsolateInitiator(BiDiClass cls) =>
        cls == BiDiClass.LRI || cls == BiDiClass.RLI || cls == BiDiClass.FSI;

    private static bool IsIsolateControl(BiDiClass cls) =>
        cls == BiDiClass.LRI || cls == BiDiClass.RLI || cls == BiDiClass.FSI || cls == BiDiClass.PDI;

    private static bool IsNeutralOrIsolate(BiDiClass cls) =>
        cls == BiDiClass.B ||
        cls == BiDiClass.S ||
        cls == BiDiClass.WS ||
        cls == BiDiClass.ON ||
        cls == BiDiClass.LRI ||
        cls == BiDiClass.RLI ||
        cls == BiDiClass.FSI ||
        cls == BiDiClass.PDI;

    private static BiDiClass ToStrongForNeutral(BiDiClass cls)
    {
        if (cls == BiDiClass.L)
            return BiDiClass.L;
        if (cls == BiDiClass.R || cls == BiDiClass.EN || cls == BiDiClass.AN)
            return BiDiClass.R;
        return BiDiClass.ON;
    }

    private static bool IsL1Resettable(BiDiClass orig) =>
        orig == BiDiClass.WS ||
        orig == BiDiClass.FSI ||
        orig == BiDiClass.LRI ||
        orig == BiDiClass.RLI ||
        orig == BiDiClass.PDI ||
        orig == BiDiClass.BN ||
        orig == BiDiClass.LRE ||
        orig == BiDiClass.RLE ||
        orig == BiDiClass.LRO ||
        orig == BiDiClass.RLO ||
        orig == BiDiClass.PDF;

    private static BiDiClass ClassifyCodePoint(int cp, string source, int charIndex)
    {
        if ((uint)cp < 128u)
            return AsciiClasses[cp];

        // Latin-1 Controls, Separators, Currency & Punctuation
        if (cp <= 0x00FF)
        {
            if (cp == 0x0085) return BiDiClass.B;
            if (cp <= 0x009F || cp == 0x00AD) return BiDiClass.BN;
            if (cp == 0x00A0) return BiDiClass.CS;
            if ((cp >= 0x00A2 && cp <= 0x00A5) || cp == 0x00B0 || cp == 0x00B1) return BiDiClass.ET;
            if (cp == 0x00B2 || cp == 0x00B3 || cp == 0x00B9) return BiDiClass.EN;
            if (cp == 0x00AA || cp == 0x00B5 || cp == 0x00BA ||
                (cp >= 0x00C0 && cp != 0x00D7 && cp != 0x00F7))
                return BiDiClass.L;
            return BiDiClass.ON;
        }

        // Combining Diacritical Marks
        if (cp >= 0x0300 && cp <= 0x036F)
            return BiDiClass.NSM;

        // Hebrew (0590–05FF): Strong R + NSM vowel/cantillation marks
        if (cp >= 0x0590 && cp <= 0x05FF)
        {
            if ((cp >= 0x0591 && cp <= 0x05BD) ||
                cp == 0x05BF ||
                cp == 0x05C1 || cp == 0x05C2 ||
                cp == 0x05C4 || cp == 0x05C5 ||
                cp == 0x05C7)
            {
                return BiDiClass.NSM;
            }

            return BiDiClass.R;
        }

        // Arabic (0600–06FF): Strong AL + AN + EN + NSM + weak punctuation
        if (cp >= 0x0600 && cp <= 0x06FF)
        {
            if (cp == 0x061C) return BiDiClass.AL; // Arabic Letter Mark (ALM)
            if ((cp >= 0x0600 && cp <= 0x0605) ||
                (cp >= 0x0660 && cp <= 0x0669) ||
                cp == 0x066B || cp == 0x066C || cp == 0x06DD)
                return BiDiClass.AN;
            if (cp >= 0x06F0 && cp <= 0x06F9) return BiDiClass.EN; // Eastern Arabic-Indic digits
            if (cp == 0x0609 || cp == 0x060A || cp == 0x066A) return BiDiClass.ET;
            if (cp == 0x060C) return BiDiClass.CS;
            if (cp == 0x0606 || cp == 0x0607 || cp == 0x060E || cp == 0x060F || cp == 0x06DE || cp == 0x06E9)
                return BiDiClass.ON;
            if ((cp >= 0x0610 && cp <= 0x061A) ||
                (cp >= 0x064B && cp <= 0x065F) ||
                cp == 0x0670 ||
                (cp >= 0x06D6 && cp <= 0x06DC) ||
                (cp >= 0x06DF && cp <= 0x06E4) ||
                cp == 0x06E7 || cp == 0x06E8 ||
                (cp >= 0x06EA && cp <= 0x06ED))
                return BiDiClass.NSM;

            return BiDiClass.AL;
        }

        // Syriac (0700–074F): Strong AL
        if (cp >= 0x0700 && cp <= 0x074F)
        {
            if (cp == 0x0711 || (cp >= 0x0730 && cp <= 0x074A))
                return BiDiClass.NSM;
            return BiDiClass.AL;
        }

        // Arabic Supplement (0750–077F): Strong AL
        if (cp >= 0x0750 && cp <= 0x077F)
            return BiDiClass.AL;

        // Thaana (0780–07BF): Strong AL
        if (cp >= 0x0780 && cp <= 0x07BF)
        {
            if (cp >= 0x07A6 && cp <= 0x07B0)
                return BiDiClass.NSM;
            return BiDiClass.AL;
        }

        // NKo (07C0–07FF): Strong R
        if (cp >= 0x07C0 && cp <= 0x07FF)
        {
            if ((cp >= 0x07EB && cp <= 0x07F3) || cp == 0x07FD)
                return BiDiClass.NSM;
            if (cp == 0x07F6)
                return BiDiClass.ON;
            return BiDiClass.R;
        }

        // Samaritan (0800–083F): Strong R
        if (cp >= 0x0800 && cp <= 0x083F)
        {
            if ((cp >= 0x0816 && cp <= 0x0819) ||
                (cp >= 0x081B && cp <= 0x0823) ||
                (cp >= 0x0825 && cp <= 0x0827) ||
                (cp >= 0x0829 && cp <= 0x082D))
                return BiDiClass.NSM;
            return BiDiClass.R;
        }

        // Mandaic (0840–085F) & Syriac Supplement (0860–086F): Strong AL
        if (cp >= 0x0840 && cp <= 0x086F)
        {
            if (cp >= 0x0859 && cp <= 0x085B)
                return BiDiClass.NSM;
            return BiDiClass.AL;
        }

        // Arabic Extended-B (0870–089F) & Arabic Extended-A (08A0–08FF): Strong AL
        if (cp >= 0x0870 && cp <= 0x08FF)
        {
            if (cp == 0x0890 || cp == 0x0891 || cp == 0x08E2)
                return BiDiClass.AN;
            if ((cp >= 0x0898 && cp <= 0x089F) ||
                (cp >= 0x08CA && cp <= 0x08E1) ||
                (cp >= 0x08E3 && cp <= 0x08FF))
                return BiDiClass.NSM;
            return BiDiClass.AL;
        }

        // General Punctuation, Spaces, Directional Marks & Explicit Controls (2000–20FF)
        if (cp >= 0x2000 && cp <= 0x20FF)
        {
            if (cp <= 0x200A) return BiDiClass.WS;
            if (cp <= 0x200D) return BiDiClass.BN;
            if (cp == 0x200E) return BiDiClass.L;   // LRM
            if (cp == 0x200F) return BiDiClass.R;   // RLM
            if (cp == 0x2028) return BiDiClass.WS;  // Line Separator
            if (cp == 0x2029) return BiDiClass.B;   // Paragraph Separator
            if (cp == 0x202A) return BiDiClass.LRE;
            if (cp == 0x202B) return BiDiClass.RLE;
            if (cp == 0x202C) return BiDiClass.PDF;
            if (cp == 0x202D) return BiDiClass.LRO;
            if (cp == 0x202E) return BiDiClass.RLO;
            if (cp == 0x202F) return BiDiClass.CS;
            if (cp >= 0x2030 && cp <= 0x2034) return BiDiClass.ET;
            if (cp == 0x2044) return BiDiClass.CS;
            if (cp == 0x205F) return BiDiClass.WS;
            if (cp >= 0x2060 && cp <= 0x2064) return BiDiClass.BN;
            if (cp == 0x2066) return BiDiClass.LRI;
            if (cp == 0x2067) return BiDiClass.RLI;
            if (cp == 0x2068) return BiDiClass.FSI;
            if (cp == 0x2069) return BiDiClass.PDI;
            if (cp >= 0x20A0 && cp <= 0x20CF) return BiDiClass.ET; // Currency symbols
            if (cp >= 0x20D0 && cp <= 0x20FF) return BiDiClass.NSM;
            return BiDiClass.ON;
        }

        // Common math/space symbols
        if (cp == 0x1680 || cp == 0x3000) return BiDiClass.WS;
        if (cp == 0x2212) return BiDiClass.ES;
        if (cp == 0x2213) return BiDiClass.ET;

        // Hebrew Presentation Forms (FB1D–FB4F): Strong R
        if (cp >= 0xFB1D && cp <= 0xFB4F)
            return cp == 0xFB1E ? BiDiClass.NSM : BiDiClass.R;

        // Arabic Presentation Forms-A (FB50–FDFF): Strong AL
        if (cp >= 0xFB50 && cp <= 0xFDFF)
            return (cp == 0xFD3E || cp == 0xFD3F) ? BiDiClass.ON : BiDiClass.AL;

        // Variation Selectors & Combining Half Marks
        if ((cp >= 0xFE00 && cp <= 0xFE0F) || (cp >= 0xFE20 && cp <= 0xFE2F))
            return BiDiClass.NSM;

        // Small Form Variants
        if (cp == 0xFE50 || cp == 0xFE52 || cp == 0xFE55) return BiDiClass.CS;
        if (cp == 0xFE5F || cp == 0xFE69 || cp == 0xFE6A) return BiDiClass.ET;
        if (cp == 0xFE62 || cp == 0xFE63) return BiDiClass.ES;

        // Arabic Presentation Forms-B (FE70–FEFF): Strong AL (except FEFF BOM -> BN)
        if (cp >= 0xFE70 && cp <= 0xFEFF)
            return cp == 0xFEFF ? BiDiClass.BN : BiDiClass.AL;

        // Fullwidth Forms (FF00–FFEF)
        if (cp >= 0xFF00 && cp <= 0xFFEF)
        {
            if (cp >= 0xFF10 && cp <= 0xFF19) return BiDiClass.EN;
            if (cp == 0xFF0B || cp == 0xFF0D) return BiDiClass.ES;
            if (cp == 0xFF03 || cp == 0xFF04 || cp == 0xFF05 ||
                cp == 0xFFE0 || cp == 0xFFE1 || cp == 0xFFE5 || cp == 0xFFE6)
                return BiDiClass.ET;
            if (cp == 0xFF0C || cp == 0xFF0E || cp == 0xFF0F || cp == 0xFF1A) return BiDiClass.CS;
        }

        // Supplementary Plane RTL Scripts & Variation Selectors
        if (cp > 0xFFFF)
        {
            if (cp >= 0xE0100 && cp <= 0xE01EF)
                return BiDiClass.NSM;

            if ((cp >= 0x10800 && cp <= 0x10FFF) || (cp >= 0x1E800 && cp <= 0x1EFFF))
            {
                UnicodeCategory suppCat = CharUnicodeInfo.GetUnicodeCategory(source, charIndex);
                if (suppCat == UnicodeCategory.NonSpacingMark || suppCat == UnicodeCategory.EnclosingMark)
                    return BiDiClass.NSM;

                if ((cp >= 0x10D00 && cp <= 0x10D3F) ||
                    (cp >= 0x10EC0 && cp <= 0x10EFF) ||
                    (cp >= 0x10F30 && cp <= 0x10F6F) ||
                    (cp >= 0x10FB0 && cp <= 0x10FDF) ||
                    (cp >= 0x1EC70 && cp <= 0x1ED4F) ||
                    (cp >= 0x1EE00 && cp <= 0x1EEFF))
                    return BiDiClass.AL;

                if (cp >= 0x10E60 && cp <= 0x10E7E)
                    return BiDiClass.AN;

                return BiDiClass.R;
            }
        }

        // General Unicode category fallback (BMP & supplementary planes).
        UnicodeCategory category = cp <= 0xFFFF
            ? CharUnicodeInfo.GetUnicodeCategory((char)cp)
            : CharUnicodeInfo.GetUnicodeCategory(source, charIndex);

        return category switch
        {
            UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark => BiDiClass.NSM,
            UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator => BiDiClass.WS,
            UnicodeCategory.ParagraphSeparator => BiDiClass.B,
            UnicodeCategory.Format => BiDiClass.BN,
            UnicodeCategory.CurrencySymbol => BiDiClass.ET,
            UnicodeCategory.OpenPunctuation or
            UnicodeCategory.ClosePunctuation or
            UnicodeCategory.InitialQuotePunctuation or
            UnicodeCategory.FinalQuotePunctuation or
            UnicodeCategory.DashPunctuation or
            UnicodeCategory.ConnectorPunctuation or
            UnicodeCategory.OtherPunctuation or
            UnicodeCategory.MathSymbol or
            UnicodeCategory.ModifierSymbol or
            UnicodeCategory.OtherSymbol or
            UnicodeCategory.Surrogate => BiDiClass.ON,
            _ => BiDiClass.L
        };
    }
}
