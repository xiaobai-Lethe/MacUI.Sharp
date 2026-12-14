using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Input;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.V06;

/// <summary>
/// Series 0.6 V0.6-RC1 internationalization typography, Unicode BiDi (UAX #9), atomic ZWJ Emoji
/// grapheme clusters, script-aware CJK fallbacks, slant/decorations rendering, custom font registry,
/// <see cref="MacRichTextBlock"/>, grapheme/word editor navigation, and GFM Markdown tests
/// across all 5 target frameworks (<c>net48</c> and <c>net8.0</c>–<c>net11.0</c>).
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V06RC1TextBiDiEmojiAndRichTextTests : IDisposable
{
    public V06RC1TextBiDiEmojiAndRichTextTests()
    {
        ResetGlobals();
    }

    public void Dispose()
    {
        ResetGlobals();
    }

    private static void ResetGlobals()
    {
        MacFontRegistry.UnregisterAll();
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        SkiaTextMeasurer.Shared.ClearCaches();
        SkiaTextMeasurer.EnsureRegistered();
        SkiaHarfBuzzTextShaper.EnsureRegistered();
    }

    // -------------------------------------------------------------------------
    // 1. MacUnicodeBiDi: Mixed Arabic & Digits (RTL + LTR Paragraph Direction)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacUnicodeBiDi_MixedArabicAndDigits_KeepsDigitsLtrAndOrdersRunsVisually()
    {
        // Case A: RTL paragraph starting with Arabic followed by Western digits ("مرحبا 123").
        const string rtlWithDigits = "مرحبا 123";
        Assert.True(MacUnicodeBiDi.ContainsRtlCharacters(rtlWithDigits));
        Assert.Equal(MacFlowDirection.RightToLeft, MacUnicodeBiDi.DetectParagraphDirection(rtlWithDigits));
        Assert.Equal(
            MacFlowDirection.LeftToRight,
            MacUnicodeBiDi.DetectParagraphDirection(rtlWithDigits, MacFlowDirection.LeftToRight));

        IReadOnlyList<MacBiDiRun> rtlRuns = MacUnicodeBiDi.ResolveVisualRuns(rtlWithDigits);
        Assert.Equal(2, rtlRuns.Count);

        // Visual left-to-right order in an RTL paragraph: "123" (LTR level 2) appears on the LEFT,
        // while "مرحبا " (RTL level 1) appears on the RIGHT.
        MacBiDiRun leftDigitsRun = rtlRuns[0];
        MacBiDiRun rightArabicRun = rtlRuns[1];

        Assert.Equal(0, leftDigitsRun.VisualOrderIndex);
        Assert.Equal("123", rtlWithDigits.Substring(leftDigitsRun.StartIndex, leftDigitsRun.Length));
        Assert.Equal(2, leftDigitsRun.Level);
        Assert.False(leftDigitsRun.IsRightToLeft);

        Assert.Equal(1, rightArabicRun.VisualOrderIndex);
        Assert.Equal("مرحبا ", rtlWithDigits.Substring(rightArabicRun.StartIndex, rightArabicRun.Length));
        Assert.Equal(1, rightArabicRun.Level);
        Assert.True(rightArabicRun.IsRightToLeft);

        // Visual preview preserves LTR digit order ("123", never reversed to "321").
        string rtlPreview = MacUnicodeBiDi.ApplyVisualReorderingPreview(rtlWithDigits);
        Assert.Equal(rtlWithDigits.Length, rtlPreview.Length);
        Assert.StartsWith("123", rtlPreview, StringComparison.Ordinal);

        // Case B: LTR paragraph with embedded Arabic RTL run and trailing digits ("Hello مرحبا 123").
        const string ltrWithEmbeddedRtl = "Hello مرحبا 123";
        Assert.True(MacUnicodeBiDi.ContainsRtlCharacters(ltrWithEmbeddedRtl));
        Assert.Equal(MacFlowDirection.LeftToRight, MacUnicodeBiDi.DetectParagraphDirection(ltrWithEmbeddedRtl));

        IReadOnlyList<MacBiDiRun> mixedRuns = MacUnicodeBiDi.ResolveVisualRuns(ltrWithEmbeddedRtl);
        Assert.Equal(3, mixedRuns.Count);

        // Visual left-to-right order per UAX #9 (W2 + N1 + I1 + L2):
        // [0] "Hello " (level 0, LTR), [1] "123" (level 2, LTR), [2] "مرحبا " (level 1, RTL).
        Assert.Equal(0, mixedRuns[0].VisualOrderIndex);
        Assert.Equal("Hello ", ltrWithEmbeddedRtl.Substring(mixedRuns[0].StartIndex, mixedRuns[0].Length));
        Assert.Equal(0, mixedRuns[0].Level);
        Assert.False(mixedRuns[0].IsRightToLeft);

        Assert.Equal(1, mixedRuns[1].VisualOrderIndex);
        Assert.Equal("123", ltrWithEmbeddedRtl.Substring(mixedRuns[1].StartIndex, mixedRuns[1].Length));
        Assert.Equal(2, mixedRuns[1].Level);
        Assert.False(mixedRuns[1].IsRightToLeft);

        Assert.Equal(2, mixedRuns[2].VisualOrderIndex);
        Assert.Equal("مرحبا ", ltrWithEmbeddedRtl.Substring(mixedRuns[2].StartIndex, mixedRuns[2].Length));
        Assert.Equal(1, mixedRuns[2].Level);
        Assert.True(mixedRuns[2].IsRightToLeft);

        int totalCovered = mixedRuns[0].Length + mixedRuns[1].Length + mixedRuns[2].Length;
        Assert.Equal(ltrWithEmbeddedRtl.Length, totalCovered);

        // Pure LTR fast path remains single-run level 0.
        const string pureLtr = "Hello 123";
        Assert.False(MacUnicodeBiDi.ContainsRtlCharacters(pureLtr));
        Assert.Equal(MacFlowDirection.LeftToRight, MacUnicodeBiDi.DetectParagraphDirection(pureLtr));
        IReadOnlyList<MacBiDiRun> ltrRuns = MacUnicodeBiDi.ResolveVisualRuns(pureLtr);
        Assert.Single(ltrRuns);
        Assert.Equal(new MacBiDiRun(0, pureLtr.Length, 0, false, 0), ltrRuns[0]);
    }

    // -------------------------------------------------------------------------
    // 2. MacGraphemeCluster: Atomic ZWJ Emoji, Flags, Skin Tones, Marks & CRLF
    // -------------------------------------------------------------------------

    [Fact]
    public void MacGraphemeCluster_StepsAtomicallyAcrossZwjEmojiFlagsAndCombiningMarks()
    {
        const string facepalmZwj = "\U0001F926\u200D\u2640\uFE0F"; // 🤦‍♀️ (5 UTF-16 code units)
        const string familyZwj = "\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466"; // 👨‍👩‍👧‍👦 (11 UTF-16 code units)
        const string flagCn = "\U0001F1E8\U0001F1F3"; // 🇨🇳 (4 UTF-16 code units)
        const string thumbsUpMedium = "\U0001F44D\U0001F3FD"; // 👍🏽 (4 UTF-16 code units)
        const string combiningAccent = "e\u0301"; // e + combining acute accent (2 UTF-16 code units)
        const string crlf = "\r\n"; // CR+LF (2 UTF-16 code units)

        (string Cluster, bool ExpectEmoji, bool ExpectZwj)[] cases =
        {
            (facepalmZwj, true, true),
            (familyZwj, true, true),
            (flagCn, true, false),
            (thumbsUpMedium, true, false),
            (combiningAccent, false, false),
            (crlf, false, false)
        };

        for (int i = 0; i < cases.Length; i++)
        {
            string cluster = cases[i].Cluster;
            bool expectEmoji = cases[i].ExpectEmoji;
            bool expectZwj = cases[i].ExpectZwj;

            // Standalone cluster must step end-to-end in a single atomic hop both forward and backward.
            Assert.Equal(cluster.Length, MacGraphemeCluster.GetNextClusterEnd(cluster, 0));
            Assert.Equal(0, MacGraphemeCluster.GetPreviousClusterStart(cluster, cluster.Length));

            MacGraphemeSlice slice = MacGraphemeCluster.NextSlice(cluster, 0);
            Assert.Equal(0, slice.StartIndex);
            Assert.Equal(cluster.Length, slice.Length);
            Assert.Equal(cluster.Length, slice.EndIndex);
            Assert.Equal(expectEmoji, slice.ContainsEmojiPresentation);
            Assert.Equal(expectZwj, slice.ContainsZwj);

            // Embedded between ASCII sentinels "A" + cluster + "B": forward and backward traversal
            // must visit exactly 3 clusters ([0..1), [1..1+len), [1+len..2+len)).
            string embedded = "A" + cluster + "B";
            int clusterStart = 1;
            int clusterEnd = 1 + cluster.Length;

            Assert.Equal(clusterStart, MacGraphemeCluster.GetNextClusterEnd(embedded, 0));
            Assert.Equal(clusterEnd, MacGraphemeCluster.GetNextClusterEnd(embedded, clusterStart));
            Assert.Equal(embedded.Length, MacGraphemeCluster.GetNextClusterEnd(embedded, clusterEnd));

            Assert.Equal(clusterEnd, MacGraphemeCluster.GetPreviousClusterStart(embedded, embedded.Length));
            Assert.Equal(clusterStart, MacGraphemeCluster.GetPreviousClusterStart(embedded, clusterEnd));
            Assert.Equal(0, MacGraphemeCluster.GetPreviousClusterStart(embedded, clusterStart));
        }

        // Consecutive Regional Indicator pairs ("🇨🇳🇺🇸") group strictly 2-by-2 without merging into 4.
        const string twoFlags = "\U0001F1E8\U0001F1F3\U0001F1FA\U0001F1F8";
        Assert.Equal(4, MacGraphemeCluster.GetNextClusterEnd(twoFlags, 0));
        Assert.Equal(8, MacGraphemeCluster.GetNextClusterEnd(twoFlags, 4));
        Assert.Equal(4, MacGraphemeCluster.GetPreviousClusterStart(twoFlags, 8));
        Assert.Equal(0, MacGraphemeCluster.GetPreviousClusterStart(twoFlags, 4));
    }

    // -------------------------------------------------------------------------
    // 3. SkiaTextMeasurer: RTL Arabic & Mixed BiDi PrefixWidth + HitTest
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaTextMeasurer_RtlArabicAndMixedBiDi_PrefixWidthAndHitTestAreConsistent()
    {
        IMacTextMeasurer measurer = SkiaTextMeasurer.Shared;
        var style = new MacTextStyle("SF Pro Text", 16f, MacFontWeight.Regular, LineHeight: 22f);

        // Pure RTL Arabic: caret index 0 sits at the RIGHT edge (> 0), index Length sits at the LEFT edge (~0).
        const string arabic = "مرحبا بالعالم";
        float fullArabicWidth = measurer.MeasureSingleLineWidth(arabic, style);
        Assert.True(
            fullArabicWidth > 20f,
            string.Format(CultureInfo.InvariantCulture, "Expected Arabic width > 20 DIP, got {0}.", fullArabicWidth));

        float xLogicalStart = measurer.MeasurePrefixWidth(arabic, 0, style);
        float xLogicalMid = measurer.MeasurePrefixWidth(arabic, 5, style);
        float xLogicalEnd = measurer.MeasurePrefixWidth(arabic, arabic.Length, style);

        Assert.True(
            xLogicalStart > 20f,
            string.Format(CultureInfo.InvariantCulture, "Expected RTL index 0 on the right (> 20 DIP), got {0}.", xLogicalStart));
        Assert.InRange(Math.Abs(xLogicalStart - fullArabicWidth), 0f, 0.25f);
        Assert.InRange(xLogicalEnd, 0f, 0.25f);
        Assert.True(
            xLogicalStart > xLogicalMid && xLogicalMid > xLogicalEnd,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected monotonic RTL caret X decrease: x0={0}, x5={1}, xEnd={2}.",
                xLogicalStart,
                xLogicalMid,
                xLogicalEnd));

        // HitTestCaretIndex round-trips start, middle, end, and clamped edges cleanly.
        Assert.Equal(0, measurer.HitTestCaretIndex(arabic, xLogicalStart, style));
        Assert.Equal(0, measurer.HitTestCaretIndex(arabic, fullArabicWidth + 20f, style));
        Assert.Equal(5, measurer.HitTestCaretIndex(arabic, xLogicalMid, style));
        Assert.Equal(arabic.Length, measurer.HitTestCaretIndex(arabic, xLogicalEnd, style));
        Assert.Equal(arabic.Length, measurer.HitTestCaretIndex(arabic, -10f, style));

        // Mixed LTR + Arabic RTL + Digits ("Hello مرحبا 123").
        const string mixed = "Hello مرحبا 123";
        float fullMixedWidth = measurer.MeasureSingleLineWidth(mixed, style);
        Assert.True(fullMixedWidth > 30f);

        float xMixedStart = measurer.MeasurePrefixWidth(mixed, 0, style);
        float xAfterHello = measurer.MeasurePrefixWidth(mixed, 5, style);
        float xInsideDigits = measurer.MeasurePrefixWidth(mixed, 13, style);
        float xInsideArabic = measurer.MeasurePrefixWidth(mixed, 8, style);

        Assert.InRange(xMixedStart, 0f, 0.1f);
        Assert.True(xAfterHello > 0f && xAfterHello < fullMixedWidth);
        Assert.True(xInsideDigits > xAfterHello && xInsideDigits < fullMixedWidth);
        Assert.True(
            xInsideArabic > xInsideDigits && xInsideArabic < fullMixedWidth,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected visual BiDi ordering Hello < 123 < Arabic: x5={0}, x13={1}, x8={2}, full={3}.",
                xAfterHello,
                xInsideDigits,
                xInsideArabic,
                fullMixedWidth));

        Assert.Equal(0, measurer.HitTestCaretIndex(mixed, xMixedStart, style));
        Assert.Equal(5, measurer.HitTestCaretIndex(mixed, xAfterHello, style));
        Assert.Equal(13, measurer.HitTestCaretIndex(mixed, xInsideDigits, style));
        Assert.Equal(8, measurer.HitTestCaretIndex(mixed, xInsideArabic, style));
    }

    // -------------------------------------------------------------------------
    // 4. SkiaTextMeasurer: ZWJ Emoji Atomicity & Latin Primary Anti-Promotion
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaTextMeasurer_ZwjEmojiAndLatinEmoji_KeepClusterAtomicAndPreserveLatinPrimary()
    {
        IMacTextMeasurer measurer = SkiaTextMeasurer.Shared;
        var style = new MacTextStyle("SF Pro Text", 15f, MacFontWeight.Regular, LineHeight: 22f);

        // 1. "Hello 🚀" MUST NOT promote an Emoji typeface to the primary typeface used for "Hello ".
        const string latinOnly = "Hello ";
        const string latinWithRocket = "Hello \U0001F680";

        SKTypeface latinPrimary = SkiaTypefaceCache.Shared.Resolve(style.FontFamily, style.Weight, latinOnly);
        SKTypeface mixedPrimary = SkiaTypefaceCache.Shared.Resolve(style.FontFamily, style.Weight, latinWithRocket);

        Assert.NotNull(latinPrimary);
        Assert.NotNull(mixedPrimary);
        Assert.Equal(latinPrimary.Handle, mixedPrimary.Handle);
        Assert.Equal(latinPrimary.FamilyName, mixedPrimary.FamilyName);
        Assert.DoesNotContain("Emoji", mixedPrimary.FamilyName ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        float latinWidth = measurer.MeasureSingleLineWidth(latinOnly, style);
        float mixedPrefixWidth = measurer.MeasurePrefixWidth(latinWithRocket, latinOnly.Length, style);
        float fullMixedWidth = measurer.MeasureSingleLineWidth(latinWithRocket, style);

        Assert.InRange(Math.Abs(mixedPrefixWidth - latinWidth), 0f, 0.25f);
        Assert.True(
            fullMixedWidth > latinWidth + 4f,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected 'Hello 🚀' ({0}) to exceed 'Hello ' ({1}) by emoji advance.",
                fullMixedWidth,
                latinWidth));

        // 2. "🤦‍♀️" (U+1F926 U+200D U+2640 U+FE0F) stays atomic without splitting at U+2640 (index 3).
        const string facepalmZwj = "\U0001F926\u200D\u2640\uFE0F";
        Assert.Equal(facepalmZwj.Length, MacGraphemeCluster.GetNextClusterEnd(facepalmZwj, 0));
        Assert.True(MacGraphemeCluster.IsClusterEmojiPreferred(facepalmZwj, 0, facepalmZwj.Length));

        float facepalmWidth = measurer.MeasureSingleLineWidth(facepalmZwj, style);
        Assert.True(facepalmWidth > 0f);

        MacTextShapingResult shaped = SkiaHarfBuzzTextShaper.Shared.Shape(facepalmZwj, style);
        Assert.True(shaped.HasComplexEmoji);
        Assert.True(shaped.AdvanceWidth > 0f);

        // When the host provides a color emoji typeface covering U+1F926 (e.g., Segoe UI Emoji on Windows,
        // Noto Color Emoji on Linux), verify full ZWJ ligation and atomic hit-testing/prefix metrics
        // with zero splitting at U+2640 (index 3).
        SKTypeface colorEmojiFace = SkiaTypefaceCache.Shared.ResolveColorEmoji(style.Weight);
        if (shaped.UsedHarfBuzz &&
            colorEmojiFace.ContainsGlyph(0x1F926) &&
            (PlatformInfo.IsWindows || shaped.GlyphCount == 1))
        {
            float baseFacepalmWidth = measurer.MeasureSingleLineWidth("\U0001F926", style);
            float femaleSignWidth = measurer.MeasureSingleLineWidth("\u2640", style);
            Assert.True(
                facepalmWidth < baseFacepalmWidth + femaleSignWidth - 1f,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Expected ZWJ '🤦‍♀️' width ({0}) to stay ligated (< separate 🤦 {1} + ♀ {2}).",
                    facepalmWidth,
                    baseFacepalmWidth,
                    femaleSignWidth));

            float prefixAtFemaleSign = measurer.MeasurePrefixWidth(facepalmZwj, 3, style);
            Assert.InRange(Math.Abs(prefixAtFemaleSign - facepalmWidth), 0f, 0.25f);

            int hitLeft = measurer.HitTestCaretIndex(facepalmZwj, facepalmWidth * 0.25f, style);
            int hitRight = measurer.HitTestCaretIndex(facepalmZwj, facepalmWidth * 0.75f, style);
            Assert.Equal(0, hitLeft);
            Assert.Equal(facepalmZwj.Length, hitRight);
        }
    }

    // -------------------------------------------------------------------------
    // 5. SkiaTextMeasurer: Korean Hangul & Japanese Kana Script Fallbacks
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaTextMeasurer_KoreanHangulAndJapaneseKana_ResolveDistinctScriptFallbacks()
    {
        const string korean = "안녕하세요";
        const string japanese = "こんにちは";

        Assert.True(SkiaTypefaceCache.IsKoreanHangulCodePoint('안'));
        Assert.False(SkiaTypefaceCache.IsKoreanHangulCodePoint('こ'));
        Assert.True(SkiaTypefaceCache.IsJapaneseKanaCodePoint('こ'));
        Assert.False(SkiaTypefaceCache.IsJapaneseKanaCodePoint('안'));

        SKTypeface latinFace = SkiaTypefaceCache.Shared.Resolve("SF Pro Text", MacFontWeight.Regular, "Hello");
        SKTypeface koreanFace = SkiaTypefaceCache.Shared.Resolve("SF Pro Text", MacFontWeight.Regular, korean);
        SKTypeface japaneseFace = SkiaTypefaceCache.Shared.Resolve("SF Pro Text", MacFontWeight.Regular, japanese);

        Assert.NotNull(koreanFace);
        Assert.NotEqual(IntPtr.Zero, koreanFace.Handle);
        Assert.NotNull(japaneseFace);
        Assert.NotEqual(IntPtr.Zero, japaneseFace.Handle);

        // Only assert distinct fallback typefaces when the host OS actually has a glyph-capable
        // Hangul / Kana font installed (headless Linux runners may lack CJK font packages).
        if (!latinFace.ContainsGlyph('안') && koreanFace.ContainsGlyph('안'))
            Assert.NotEqual(latinFace.Handle, koreanFace.Handle);
        if (!latinFace.ContainsGlyph('こ') && japaneseFace.ContainsGlyph('こ'))
            Assert.NotEqual(latinFace.Handle, japaneseFace.Handle);

        // On Windows inbox fonts, Malgun Gothic (Korean) is distinct from the Japanese/Chinese fallback chain.
        if (PlatformInfo.IsWindows && koreanFace.ContainsGlyph('안') && japaneseFace.ContainsGlyph('こ'))
            Assert.NotEqual(koreanFace.Handle, japaneseFace.Handle);

        IMacTextMeasurer measurer = SkiaTextMeasurer.Shared;
        var style = new MacTextStyle("SF Pro Text", 15f, MacFontWeight.Regular, LineHeight: 22f);

        float koWidth = measurer.MeasureSingleLineWidth(korean, style);
        float jaWidth = measurer.MeasureSingleLineWidth(japanese, style);
        float singleKo = measurer.MeasureSingleLineWidth("안", style);
        float singleJa = measurer.MeasureSingleLineWidth("こ", style);

        Assert.True(koWidth > 20f && koWidth > singleKo * 3f);
        Assert.True(jaWidth > 20f && jaWidth > singleJa * 3f);

        MacSize koSize = measurer.Measure(korean, style);
        MacSize jaSize = measurer.Measure(japanese, style);
        Assert.True(koSize.Width > 20f && koSize.Height >= 22f);
        Assert.True(jaSize.Width > 20f && jaSize.Height >= 22f);

        // Prefix width and caret hit-testing round-trip cleanly across Hangul and Kana characters.
        float koPrefix2 = measurer.MeasurePrefixWidth(korean, 2, style);
        float jaPrefix3 = measurer.MeasurePrefixWidth(japanese, 3, style);
        Assert.Equal(2, measurer.HitTestCaretIndex(korean, koPrefix2, style));
        Assert.Equal(3, measurer.HitTestCaretIndex(japanese, jaPrefix3, style));
    }

    // -------------------------------------------------------------------------
    // 6. SkiaMacCanvas: Italic & Text Decorations Render Distinct Pixels
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaMacCanvas_ItalicAndTextDecorations_RenderDistinctPixels()
    {
        const int surfaceW = 280;
        const int surfaceH = 64;
        const string sample = "Sample 样式";
        var drawRect = new MacRect(12f, 10f, 256f, 44f);

        var plainStyle = new MacTextStyle(
            "SF Pro Text",
            20f,
            MacFontWeight.Regular,
            LineHeight: 28f,
            Color: MacColor.Black,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center,
            Trimming: MacTextTrimming.None);

        MacTextStyle italicStyle = plainStyle with { Slant = MacFontSlant.Italic };
        MacTextStyle decoratedStyle = plainStyle with
        {
            Decorations = MacTextDecorations.Underline | MacTextDecorations.Strikethrough
        };

        byte[] plainPixels = RenderTextToPixels(sample, plainStyle, drawRect, surfaceW, surfaceH);
        byte[] italicPixels = RenderTextToPixels(sample, italicStyle, drawRect, surfaceW, surfaceH);
        byte[] decoratedPixels = RenderTextToPixels(sample, decoratedStyle, drawRect, surfaceW, surfaceH);

        Assert.True(CountNonWhitePixels(plainPixels) > 40, "Expected plain text render to draw visible glyph pixels.");

        int plainVsItalicDiff = CountDifferingPixels(plainPixels, italicPixels);
        int plainVsDecoratedDiff = CountDifferingPixels(plainPixels, decoratedPixels);
        int italicVsDecoratedDiff = CountDifferingPixels(italicPixels, decoratedPixels);

        Assert.True(
            plainVsItalicDiff > 20,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected Italic (including synthetic CJK oblique) to differ meaningfully from Plain, got {0} differing pixels.",
                plainVsItalicDiff));
        Assert.True(
            plainVsDecoratedDiff > 20,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected Underline|Strikethrough to differ meaningfully from Plain, got {0} differing pixels.",
                plainVsDecoratedDiff));
        Assert.True(
            italicVsDecoratedDiff > 20,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected Italic and Underline|Strikethrough renders to differ meaningfully, got {0} differing pixels.",
                italicVsDecoratedDiff));

        // Verify MacLabel forwards V0.6-RC1 typography properties into ResolveTextStyle() and RecordingCanvas.
        var label = new MacLabel(sample)
        {
            FontSlant = MacFontSlant.Italic,
            TextDecorations = MacTextDecorations.Underline | MacTextDecorations.Strikethrough,
            DecorationColor = MacColor.FromHex("#FF3B30"),
            FlowDirection = MacFlowDirection.LeftToRight,
            OpenTypeFeatures = "tnum,liga"
        };
        MacTextStyle resolved = label.ResolveTextStyle();
        Assert.Equal(MacFontSlant.Italic, resolved.Slant);
        Assert.Equal(MacTextDecorations.Underline | MacTextDecorations.Strikethrough, resolved.Decorations);
        Assert.Equal(MacColor.FromHex("#FF3B30"), resolved.DecorationColor);
        Assert.Equal(MacFlowDirection.LeftToRight, resolved.FlowDirection);
        Assert.Equal("tnum,liga", resolved.OpenTypeFeatures);

        label.Measure(new MacSize(240f, 40f));
        label.Arrange(new MacRect(0f, 0f, 240f, 40f));
        var recording = new RecordingCanvas();
        label.Render(recording);
        Assert.Equal(0, recording.SaveDepth);
        Assert.Contains(
            recording.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("slant=Italic", StringComparison.Ordinal) >= 0 &&
                 r.Detail.IndexOf("Underline", StringComparison.Ordinal) >= 0 &&
                 r.Detail.IndexOf("Strikethrough", StringComparison.Ordinal) >= 0);
    }

    // -------------------------------------------------------------------------
    // 7. SkiaMacCanvas: Multi-Line Newline Truncation Appends Ellipsis
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaMacCanvas_MultiLineNewlineTruncation_StillAppendsEllipsis()
    {
        const int surfaceW = 260;
        const int surfaceH = 44;
        const float lineHeight = 20f;
        var singleLineBox = new MacRect(10f, 12f, 240f, lineHeight);

        var wrapEllipsisStyle = new MacTextStyle(
            "SF Pro Text",
            15f,
            MacFontWeight.Regular,
            LineHeight: lineHeight,
            Color: MacColor.Black,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Top,
            Trimming: MacTextTrimming.CharacterEllipsis,
            WordWrap: true);

        byte[] truncatedMultiLine = RenderTextToPixels("Line1\nLine2\nLine3", wrapEllipsisStyle, singleLineBox, surfaceW, surfaceH);
        byte[] plainLine1Only = RenderTextToPixels("Line1", wrapEllipsisStyle, singleLineBox, surfaceW, surfaceH);
        byte[] noTrimMultiLine = RenderTextToPixels(
            "Line1\nLine2\nLine3",
            wrapEllipsisStyle with { Trimming = MacTextTrimming.None },
            singleLineBox,
            surfaceW,
            surfaceH);
        byte[] explicitLine1Ellipsis = RenderTextToPixels("Line1\u2026", wrapEllipsisStyle, singleLineBox, surfaceW, surfaceH);

        Assert.True(CountNonWhitePixels(truncatedMultiLine) > 20, "Expected truncated multi-line text to render cleanly.");

        // Confirm the ellipsis was actually appended even though "Line1 Line2" is narrower than the box width.
        Assert.True(
            CountDifferingPixels(truncatedMultiLine, plainLine1Only) > 0,
            "Expected 1-line truncated 'Line1\\nLine2\\nLine3' to differ from bare 'Line1' by rendering trailing ellipsis.");
        Assert.True(
            CountDifferingPixels(truncatedMultiLine, noTrimMultiLine) > 0,
            "Expected CharacterEllipsis render to differ from Trimming.None.");
        Assert.Equal(explicitLine1Ellipsis, truncatedMultiLine);
    }

    // -------------------------------------------------------------------------
    // 8. MacFontRegistry: Register, Revision, Snapshot & Unregister Lifecycle
    // -------------------------------------------------------------------------

    [Fact]
    public void MacFontRegistry_RegisterAndUnregister_UpdatesRevisionCleanly()
    {
        MacFontRegistry.UnregisterAll();
        Assert.Empty(MacFontRegistry.GetRegisteredFonts());

        int rev0 = MacFontRegistry.Revision;
        var changedEvents = new List<MacRegisteredFont?>();
        void OnFontsChanged(MacRegisteredFont? font) => changedEvents.Add(font);
        MacFontRegistry.FontsChanged += OnFontsChanged;

        try
        {
            Assert.Throws<ArgumentException>(() => MacFontRegistry.RegisterFont(Array.Empty<byte>(), "Empty"));

            byte[] rawBytes = { 0x00, 0x01, 0x00, 0x00, 0x4D, 0x41, 0x43, 0x55 };
            MacRegisteredFont registered = MacFontRegistry.RegisterFont(
                rawBytes,
                "CustomBrand",
                MacFontWeight.SemiBold,
                MacFontSlant.Italic);

            // Defensive copy check: mutating caller buffer must not affect registered payload.
            rawBytes[0] = 0xFF;
            Assert.Equal((byte)0x00, registered.Data[0]);

            Assert.False(string.IsNullOrWhiteSpace(registered.Id));
            Assert.Equal("CustomBrand", registered.AliasFamily);
            Assert.Equal(MacFontWeight.SemiBold, registered.WeightOverride);
            Assert.Equal(MacFontSlant.Italic, registered.SlantOverride);

            int rev1 = MacFontRegistry.Revision;
            Assert.True(rev1 > rev0);

            IReadOnlyList<MacRegisteredFont> snapshot1 = MacFontRegistry.GetRegisteredFonts();
            Assert.Single(snapshot1);
            Assert.Equal(registered.Id, snapshot1[0].Id);
            Assert.Equal("CustomBrand", snapshot1[0].AliasFamily);

            // Registering via Stream increments revision again and appends to snapshot.
            using var stream = new MemoryStream(new byte[] { 0x4F, 0x54, 0x54, 0x4F, 0x00, 0x02 });
            MacRegisteredFont streamFont = MacFontRegistry.RegisterFont(stream, "CustomStream");
            int rev2 = MacFontRegistry.Revision;
            Assert.True(rev2 > rev1);
            Assert.Equal(2, MacFontRegistry.GetRegisteredFonts().Count);

            // Isolated SkiaTypefaceCache syncs registry revision safely without crashing on non-TTF test bytes.
            using (var isolatedCache = new SkiaTypefaceCache())
            {
                Assert.Equal(0, isolatedCache.CustomFontCount);
                SKTypeface fallback = isolatedCache.Resolve("CustomBrand", MacFontWeight.Regular, "Hello");
                Assert.NotNull(fallback);
                Assert.NotEqual(IntPtr.Zero, fallback.Handle);
            }

            // Unregistering by ID removes only that entry and bumps Revision.
            Assert.True(MacFontRegistry.UnregisterFont(registered.Id));
            int rev3 = MacFontRegistry.Revision;
            Assert.True(rev3 > rev2);

            IReadOnlyList<MacRegisteredFont> snapshot2 = MacFontRegistry.GetRegisteredFonts();
            Assert.Single(snapshot2);
            Assert.Equal(streamFont.Id, snapshot2[0].Id);

            // Unregistering an already-removed ID is a safe no-op and does not increment Revision.
            Assert.False(MacFontRegistry.UnregisterFont(registered.Id));
            Assert.Equal(rev3, MacFontRegistry.Revision);

            // UnregisterAll clears remaining entries and increments Revision once.
            MacFontRegistry.UnregisterAll();
            int rev4 = MacFontRegistry.Revision;
            Assert.True(rev4 > rev3);
            Assert.Empty(MacFontRegistry.GetRegisteredFonts());

            // Calling UnregisterAll when already empty does not bump Revision.
            MacFontRegistry.UnregisterAll();
            Assert.Equal(rev4, MacFontRegistry.Revision);

            Assert.Equal(4, changedEvents.Count);
            Assert.Same(registered, changedEvents[0]);
            Assert.Same(streamFont, changedEvents[1]);
            Assert.Null(changedEvents[2]);
            Assert.Null(changedEvents[3]);
        }
        finally
        {
            MacFontRegistry.FontsChanged -= OnFontsChanged;
        }
    }

    // -------------------------------------------------------------------------
    // 9. MacRichTextBlock: Multi-Span Layout, Selection, Copy & Link Click
    // -------------------------------------------------------------------------

    [Fact]
    public void MacRichTextBlock_MultiSpanLayoutSelectionCopyAndLinkClick()
    {
        var formatted = new MacFormattedText()
            .Append("Read ")
            .AppendBold("BoldText")
            .Append(" and ")
            .AppendItalic("ItalicText")
            .Append(" with ")
            .AppendCode("inlineCode", background: MacColor.FromRgba(120, 120, 128, 0.16))
            .Append(" or visit ")
            .AppendLink("Example Docs", "https://example.com", MacColor.FromHex("#0A84FF"));

        Assert.False(formatted.IsEmpty);
        Assert.Equal(
            "Read BoldText and ItalicText with inlineCode or visit Example Docs",
            formatted.PlainText);

        var clipboard = new InMemoryClipboard();
        var richText = new MacRichTextBlock(formatted)
        {
            Width = 520f,
            Padding = new MacThickness(8f),
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left,
            VerticalAlignment = MacLayoutVerticalAlignment.Top
        };

        var clickedLinks = new List<object>();
        var selectionEvents = new List<string>();
        richText.LinkClicked += tag => clickedLinks.Add(tag);
        richText.SelectionChanged += selected => selectionEvents.Add(selected);

        var root = new MacWindowRoot(MacTheme.Light())
        {
            Clipboard = clipboard,
            Content = richText
        };
        root.TitleBar.IsVisible = false;

        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, new MacSize(560f, 160f));
        Assert.Equal(0, canvas.SaveDepth);

        // Verify all inline styles (bold, italic, inline-code background pill, underlined link) rendered cleanly.
        Assert.Contains(
            canvas.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("BoldText", StringComparison.Ordinal) >= 0);
        Assert.Contains(
            canvas.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("ItalicText", StringComparison.Ordinal) >= 0 &&
                 r.Detail.IndexOf("slant=Italic", StringComparison.Ordinal) >= 0);
        Assert.Contains(
            canvas.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("inlineCode", StringComparison.Ordinal) >= 0);
        Assert.True(canvas.HasCommand(nameof(IMacCanvas.DrawRoundRect)));

        DrawRecord linkRecord = canvas.Records.First(
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("Example Docs", StringComparison.Ordinal) >= 0 &&
                 r.Detail.IndexOf("Underline", StringComparison.Ordinal) >= 0);

        MacPoint linkCenter = linkRecord.Bounds.Center;
        Assert.True(richText.Bounds.Contains(linkCenter));

        // Hover over link switches cursor to Hand; click fires LinkClicked with exact URL tag.
        richText.OnPointerMoved(new MacPointerEventArgs(linkCenter));
        Assert.Equal(MacCursorType.Hand, richText.Cursor);

        richText.OnPointerPressed(new MacPointerEventArgs(linkCenter, MacPointerButton.Left));
        richText.OnPointerReleased(new MacPointerEventArgs(linkCenter, MacPointerButton.Left));

        Assert.Single(clickedLinks);
        Assert.Equal("https://example.com", clickedLinks[0]);

        // Ctrl+A selects the entire concatenated PlainText; Ctrl+C copies it to the window clipboard.
        var selectAllKey = new MacKeyEventArgs(MacKey.A, MacKeyModifiers.Control);
        richText.OnKeyDown(selectAllKey);
        Assert.True(selectAllKey.Handled);
        Assert.True(richText.HasSelection);
        Assert.Equal(formatted.PlainText, richText.SelectedText);
        Assert.Contains(formatted.PlainText, selectionEvents);

        var copyKey = new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control);
        richText.OnKeyDown(copyKey);
        Assert.True(copyKey.Handled);
        Assert.Equal(formatted.PlainText, clipboard.GetText());

        // Rendering with active selection paints selection highlight rectangles and keeps SaveDepth balanced.
        canvas.Reset();
        root.RenderToCanvas(canvas, new MacSize(560f, 160f));
        Assert.Equal(0, canvas.SaveDepth);
        Assert.True(canvas.CountCommands(nameof(IMacCanvas.DrawRoundRect)) >= 2);
    }

    // -------------------------------------------------------------------------
    // 10. MacTextField: Grapheme-Atomic Backspace & Ctrl Word Navigation
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTextField_GraphemeAtomicBackspace_DeletesWholeZwjEmojiInOneKeyPress()
    {
        const string facepalmZwj = "\U0001F926\u200D\u2640\uFE0F"; // 🤦‍♀️ (5 UTF-16 code units)
        const string familyZwj = "\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466"; // 👨‍👩‍👧‍👦 (11 UTF-16 code units)

        var field = new MacTextField("Emoji input")
        {
            Width = 320f,
            Height = 30f
        };
        field.Measure(new MacSize(320f, 30f));
        field.Arrange(new MacRect(0f, 0f, 320f, 30f));

        var focus = new FocusManager();
        Assert.True(focus.SetFocus(field));

        // Type "A🤦‍♀️B" into the focused text field.
        field.OnTextInput(new MacTextInputEventArgs("A" + facepalmZwj + "B"));
        Assert.Equal("A" + facepalmZwj + "B", field.Text);
        Assert.Equal(1 + facepalmZwj.Length + 1, field.CaretIndex);

        // Move caret left once (before 'B', immediately after "🤦‍♀️"), then send a single Backspace.
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(1 + facepalmZwj.Length, field.CaretIndex);

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
        Assert.Equal("AB", field.Text);
        Assert.Equal(1, field.CaretIndex);

        // Verify atomic Left/Right caret hopping and forward Delete across a 4-person ZWJ family emoji.
        field.OnTextInput(new MacTextInputEventArgs(familyZwj));
        Assert.Equal("A" + familyZwj + "B", field.Text);
        Assert.Equal(1 + familyZwj.Length, field.CaretIndex);

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(1, field.CaretIndex);

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(1 + familyZwj.Length, field.CaretIndex);

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(1, field.CaretIndex);

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Delete));
        Assert.Equal("AB", field.Text);
        Assert.Equal(1, field.CaretIndex);

        // Verify Ctrl+Left, Ctrl+Right, Ctrl+Shift+Left, and Ctrl+Backspace word navigation & deletion.
        field.Text = "hello world macui";
        field.CaretIndex = field.Text.Length;

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Left, MacKeyModifiers.Control));
        Assert.Equal(12, field.CaretIndex); // start of "macui"

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Left, MacKeyModifiers.Control));
        Assert.Equal(6, field.CaretIndex); // start of "world"

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Right, MacKeyModifiers.Control));
        Assert.Equal(11, field.CaretIndex); // end of "world"

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Left, MacKeyModifiers.Control | MacKeyModifiers.Shift));
        Assert.Equal("world", field.SelectedText);

        field.OnKeyDown(new MacKeyEventArgs(MacKey.End));
        Assert.Equal(field.Text.Length, field.CaretIndex);

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace, MacKeyModifiers.Control));
        Assert.Equal("hello world ", field.Text);
        Assert.Equal(12, field.CaretIndex);

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace, MacKeyModifiers.Control));
        Assert.Equal("hello ", field.Text);
        Assert.Equal(6, field.CaretIndex);
    }

    // -------------------------------------------------------------------------
    // 11. MacMarkdownView: Italic, Strikethrough, Links, GFM Task Lists & H4
    // -------------------------------------------------------------------------

    [Fact]
    public void MacMarkdownView_ParsesItalicStrikethroughAndGfmTaskLists()
    {
        const string markdown = "*italic* ~~done~~ [link](https://x.test)\n- [x] Shipped\n- [ ] Next\n#### Heading 4";

        // 1. Structural block parsing assertions.
        IReadOnlyList<MacMarkdownBlock> blocks = MacMarkdownParser.Parse(markdown);
        Assert.Equal(3, blocks.Count);

        Assert.Equal(MacMarkdownBlockKind.Paragraph, blocks[0].Kind);
        Assert.Equal(MacMarkdownBlockKind.TaskList, blocks[1].Kind);
        Assert.NotNull(blocks[1].TaskItems);
        Assert.Equal(2, blocks[1].TaskItems!.Count);
        Assert.Equal("Shipped", blocks[1].TaskItems![0].Text);
        Assert.True(blocks[1].TaskItems![0].IsChecked);
        Assert.Equal("Next", blocks[1].TaskItems![1].Text);
        Assert.False(blocks[1].TaskItems![1].IsChecked);

        Assert.Equal(MacMarkdownBlockKind.Heading4, blocks[2].Kind);
        Assert.Equal("Heading 4", blocks[2].Text);

        // 2. Inline span parsing assertions.
        IReadOnlyList<MacMarkdownInlineSpan> inlines = MacMarkdownParser.ParseInlines(blocks[0].Text);
        Assert.Contains(inlines, s => s.Kind == MacMarkdownInlineKind.Italic && s.Text == "italic");
        Assert.Contains(inlines, s => s.Kind == MacMarkdownInlineKind.Strikethrough && s.Text == "done");
        Assert.Contains(inlines, s => s.Kind == MacMarkdownInlineKind.Link && s.Text == "link" && s.Url == "https://x.test");

        // 3. Rendering onto RecordingCanvas verifies italic, strikethrough, underline, task checkboxes & H4.
        var view = new MacMarkdownView(markdown)
        {
            LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass)
        };
        view.Measure(new MacSize(520f, 360f));
        view.Arrange(new MacRect(0f, 0f, 520f, 360f));

        var canvas = new RecordingCanvas();
        view.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);

        Assert.Contains(
            canvas.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("italic", StringComparison.Ordinal) >= 0 &&
                 r.Detail.IndexOf("slant=Italic", StringComparison.Ordinal) >= 0);

        Assert.Contains(
            canvas.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("done", StringComparison.Ordinal) >= 0 &&
                 r.Detail.IndexOf("decorations=Strikethrough", StringComparison.Ordinal) >= 0);

        Assert.Contains(
            canvas.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("link", StringComparison.Ordinal) >= 0 &&
                 r.Detail.IndexOf("decorations=Underline", StringComparison.Ordinal) >= 0);

        Assert.Contains(
            canvas.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("Shipped", StringComparison.Ordinal) >= 0);

        Assert.Contains(
            canvas.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("Next", StringComparison.Ordinal) >= 0 &&
                 r.Detail.IndexOf("Strikethrough", StringComparison.Ordinal) < 0);

        Assert.Contains(
            canvas.Records,
            r => r.Command == nameof(IMacCanvas.DrawText) &&
                 r.Detail != null &&
                 r.Detail.IndexOf("Heading 4", StringComparison.Ordinal) >= 0);

        // Task list checkboxes draw rounded boxes and a vector checkmark path for the checked item.
        Assert.True(canvas.CountCommands(nameof(IMacCanvas.DrawRoundRect)) >= 2);
        Assert.True(canvas.HasCommand(nameof(IMacCanvas.DrawPath)));
    }

    // -------------------------------------------------------------------------
    // Software Surface Pixel Rendering Helpers
    // -------------------------------------------------------------------------

    private static byte[] RenderTextToPixels(
        string text,
        MacTextStyle style,
        MacRect rect,
        int width,
        int height)
    {
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(width, height);
        using SkiaMacCanvas canvas = host.CreateCanvas();
        canvas.Clear(MacColor.White);
        canvas.DrawText(text, rect, style);
        host.Flush();
        return host.CopyPixelsBgra();
    }

    private static int CountNonWhitePixels(byte[] bgraPixels)
    {
        int count = 0;
        for (int i = 0; i + 3 < bgraPixels.Length; i += 4)
        {
            if (bgraPixels[i] < 250 || bgraPixels[i + 1] < 250 || bgraPixels[i + 2] < 250)
                count++;
        }

        return count;
    }

    private static int CountDifferingPixels(byte[] a, byte[] b)
    {
        Assert.Equal(a.Length, b.Length);
        int differing = 0;
        for (int i = 0; i + 3 < a.Length; i += 4)
        {
            if (Math.Abs(a[i] - b[i]) > 2 ||
                Math.Abs(a[i + 1] - b[i + 1]) > 2 ||
                Math.Abs(a[i + 2] - b[i + 2]) > 2 ||
                Math.Abs(a[i + 3] - b[i + 3]) > 2)
            {
                differing++;
            }
        }

        return differing;
    }
}
