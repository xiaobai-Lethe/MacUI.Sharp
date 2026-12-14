using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.V07;

/// <summary>
/// Cross-platform deterministic tests for <c>V0.7-RC3</c> Linux X11 Deep Interaction, D-Bus SNI Tray &amp; Non-Blocking Portal.
/// Runs cleanly across all 5 target frameworks (<c>net48</c> and <c>net8.0</c>–<c>net11.0</c>) on both
/// Windows and headless Linux CI runners without requiring a live X11 display or session D-Bus daemon.
/// </summary>
public sealed class V07RC3LinuxX11DeepInteractionTests
{
    // -------------------------------------------------------------------------
    // 1. XInput2 Smooth Scroll, HiDPI Xcursor & Multi-Layout Shortcuts
    // -------------------------------------------------------------------------

    [Fact]
    public void X11SmoothScrollTracker_BaselineTouchpadDeltasAndReset_PreserveAxesAndSignConventions()
    {
        var tracker = new X11SmoothScrollTracker();
        Assert.False(tracker.HasRegisteredAxes);
        Assert.Equal(0, tracker.RegisteredValuatorCount);

        // Register touchpad vertical (valuator 3) and horizontal (valuator 2) axes plus discrete wheel (device 20)
        tracker.RegisterScrollValuator(deviceId: 10, valuatorNumber: 3, isHorizontal: false, increment: 15.0, isTouchpad: true);
        tracker.RegisterScrollValuator(deviceId: 10, valuatorNumber: 2, isHorizontal: true, increment: 15.0, isTouchpad: true);
        tracker.RegisterScrollValuator(deviceId: 20, valuatorNumber: 3, isHorizontal: false, increment: 15.0, isTouchpad: false);

        Assert.True(tracker.HasRegisteredAxes);
        Assert.Equal(3, tracker.RegisteredValuatorCount);
        Assert.True(tracker.HasRegisteredValuator(10, 3));
        Assert.True(tracker.HasRegisteredValuator(10, 2));
        Assert.False(tracker.HasRegisteredValuator(10, 99));

        // First sample on vertical axis establishes baseline cleanly with zero jump
        var firstV = tracker.ProcessValuatorSample(deviceId: 10, valuatorNumber: 3, rawValue: 100.0);
        Assert.False(firstV.HasDelta);
        Assert.Equal(0f, firstV.DeltaX);
        Assert.Equal(0f, firstV.DeltaY);
        Assert.False(firstV.IsPrecisionTouchpad);

        // Smooth fractional vertical touchpad deltas (positive raw = scroll down => negative DeltaY)
        var downV = tracker.ProcessValuatorSample(deviceId: 10, valuatorNumber: 3, rawValue: 103.75);
        Assert.True(downV.HasDelta);
        Assert.Equal(0f, downV.DeltaX);
        Assert.Equal(-0.25f, downV.DeltaY);
        Assert.True(downV.IsPrecisionTouchpad);

        var upV = tracker.ProcessValuatorSample(deviceId: 10, valuatorNumber: 3, rawValue: 96.25);
        Assert.True(upV.HasDelta);
        Assert.Equal(0f, upV.DeltaX);
        Assert.Equal(0.5f, upV.DeltaY);
        Assert.True(upV.IsPrecisionTouchpad);

        // Horizontal axis baseline and smooth fractional deltas (positive raw = scroll right => negative DeltaX)
        var firstH = tracker.ProcessValuatorSample(deviceId: 10, valuatorNumber: 2, rawValue: 50.0);
        Assert.False(firstH.HasDelta);

        var rightH = tracker.ProcessValuatorSample(deviceId: 10, valuatorNumber: 2, rawValue: 57.5);
        Assert.True(rightH.HasDelta);
        Assert.Equal(-0.5f, rightH.DeltaX);
        Assert.Equal(0f, rightH.DeltaY);
        Assert.True(rightH.IsPrecisionTouchpad);

        var leftH = tracker.ProcessValuatorSample(deviceId: 10, valuatorNumber: 2, rawValue: 42.5);
        Assert.True(leftH.HasDelta);
        Assert.Equal(1.0f, leftH.DeltaX);
        Assert.Equal(0f, leftH.DeltaY);
        Assert.True(leftH.IsPrecisionTouchpad);

        // Discrete mouse wheel: full notch sets IsPrecisionTouchpad=false; fractional step sets IsPrecisionTouchpad=true
        Assert.False(tracker.ProcessValuatorSample(20, 3, 0.0).HasDelta);
        var wheelNotch = tracker.ProcessValuatorSample(20, 3, 15.0);
        Assert.True(wheelNotch.HasDelta);
        Assert.Equal(-1.0f, wheelNotch.DeltaY);
        Assert.False(wheelNotch.IsPrecisionTouchpad);

        var wheelFractional = tracker.ProcessValuatorSample(20, 3, 18.75);
        Assert.True(wheelFractional.HasDelta);
        Assert.Equal(-0.25f, wheelFractional.DeltaY);
        Assert.True(wheelFractional.IsPrecisionTouchpad);

        // ResetValuatorHistory clears all baselines without unregistering axes -> zero jump on huge post-focus sample
        tracker.ResetValuatorHistory();
        Assert.Equal(3, tracker.RegisteredValuatorCount);

        var postResetV = tracker.ProcessValuatorSample(10, 3, 50000.0);
        Assert.False(postResetV.HasDelta);
        Assert.Equal(0f, postResetV.DeltaY);

        var postResetVDelta = tracker.ProcessValuatorSample(10, 3, 50007.5);
        Assert.True(postResetVDelta.HasDelta);
        Assert.Equal(-0.5f, postResetVDelta.DeltaY);
        Assert.True(postResetVDelta.IsPrecisionTouchpad);

        var postResetH = tracker.ProcessValuatorSample(10, 2, -25000.0);
        Assert.False(postResetH.HasDelta);

        var postResetHDelta = tracker.ProcessValuatorSample(10, 2, -25003.75);
        Assert.True(postResetHDelta.HasDelta);
        Assert.Equal(0.25f, postResetHDelta.DeltaX);

        // Device-scoped reset only resets targeted device history
        Assert.False(tracker.ProcessValuatorSample(20, 3, 100.0).HasDelta);
        tracker.ResetValuatorHistory(deviceId: 10);
        Assert.False(tracker.ProcessValuatorSample(10, 3, 60000.0).HasDelta);
        var untouchedWheel = tracker.ProcessValuatorSample(20, 3, 115.0);
        Assert.True(untouchedWheel.HasDelta);
        Assert.Equal(-1.0f, untouchedWheel.DeltaY);
    }

    [Fact]
    public void X11SmoothScrollTracker_DisconnectSpikeRejectionAndGuards_RebaselineCleanly()
    {
        var tracker = new X11SmoothScrollTracker();
        tracker.RegisterScrollValuator(deviceId: 5, valuatorNumber: 3, isHorizontal: false, increment: 15.0, isTouchpad: true);
        tracker.RegisterScrollValuator(deviceId: 6, valuatorNumber: 3, isHorizontal: false, increment: -15.0, isTouchpad: true);

        // Establish baseline at 100.0
        Assert.False(tracker.ProcessValuatorSample(5, 3, 100.0).HasDelta);

        // Positive disconnect spike (> 50 * increment = 750.0) is rejected and resets baseline cleanly
        var positiveSpike = tracker.ProcessValuatorSample(5, 3, 900.0);
        Assert.False(positiveSpike.HasDelta);
        Assert.Equal(0f, positiveSpike.DeltaY);

        // Subsequent small delta after spike is computed accurately relative to new baseline 900.0
        var afterPositiveSpike = tracker.ProcessValuatorSample(5, 3, 907.5);
        Assert.True(afterPositiveSpike.HasDelta);
        Assert.Equal(-0.5f, afterPositiveSpike.DeltaY);
        Assert.True(afterPositiveSpike.IsPrecisionTouchpad);

        // Negative disconnect spike is also rejected and updates baseline cleanly
        var negativeSpike = tracker.ProcessValuatorSample(5, 3, -500.0);
        Assert.False(negativeSpike.HasDelta);
        Assert.Equal(0f, negativeSpike.DeltaY);

        var afterNegativeSpike = tracker.ProcessValuatorSample(5, 3, -503.75);
        Assert.True(afterNegativeSpike.HasDelta);
        Assert.Equal(0.25f, afterNegativeSpike.DeltaY);

        // Negative increment (natural/inverted valuator axis) preserves expected sign
        Assert.False(tracker.ProcessValuatorSample(6, 3, 0.0).HasDelta);
        var invertedDelta = tracker.ProcessValuatorSample(6, 3, 7.5);
        Assert.True(invertedDelta.HasDelta);
        Assert.Equal(0.5f, invertedDelta.DeltaY);

        // Non-finite, zero-delta noise, unregistered, and invalid-ID samples produce no delta
        Assert.False(tracker.ProcessValuatorSample(5, 3, double.NaN).HasDelta);
        Assert.False(tracker.ProcessValuatorSample(5, 3, double.PositiveInfinity).HasDelta);
        Assert.False(tracker.ProcessValuatorSample(5, 3, -503.75).HasDelta);
        Assert.False(tracker.ProcessValuatorSample(99, 3, 10.0).HasDelta);
        Assert.False(tracker.ProcessValuatorSample(-1, 3, 10.0).HasDelta);
        Assert.False(tracker.ProcessValuatorSample(5, -1, 10.0).HasDelta);

        // Offline XI2 discovery returns false safely without throwing
        Assert.False(tracker.TryDiscoverXInput2ScrollAxes(IntPtr.Zero));

        // Clear removes all registered axes
        tracker.Clear();
        Assert.False(tracker.HasRegisteredAxes);
        Assert.Equal(0, tracker.RegisteredValuatorCount);
    }

    [Fact]
    public void X11CursorThemeHelper_ComputeCursorPixelSizeAndThemeNames_ClampDpiAndExposeFallbackChains()
    {
        // Standard DPI scale tiers (default baseSize = 24)
        Assert.Equal(24, X11CursorThemeHelper.ComputeCursorPixelSize(1.0f));
        Assert.Equal(30, X11CursorThemeHelper.ComputeCursorPixelSize(1.25f));
        Assert.Equal(36, X11CursorThemeHelper.ComputeCursorPixelSize(1.5f));
        Assert.Equal(48, X11CursorThemeHelper.ComputeCursorPixelSize(2.0f));
        Assert.Equal(72, X11CursorThemeHelper.ComputeCursorPixelSize(3.0f));
        Assert.Equal(96, X11CursorThemeHelper.ComputeCursorPixelSize(4.0f));

        // Clamping at [16..96] pixel bounds and custom base sizes
        Assert.Equal(16, X11CursorThemeHelper.ComputeCursorPixelSize(0.5f));
        Assert.Equal(96, X11CursorThemeHelper.ComputeCursorPixelSize(6.0f));
        Assert.Equal(48, X11CursorThemeHelper.ComputeCursorPixelSize(1.5f, baseSize: 32));
        Assert.Equal(96, X11CursorThemeHelper.ComputeCursorPixelSize(2.0f, baseSize: 64));

        // Non-finite or non-positive DPI scale defaults safely to 1.0x; non-positive baseSize defaults to 24
        Assert.Equal(24, X11CursorThemeHelper.ComputeCursorPixelSize(0f));
        Assert.Equal(24, X11CursorThemeHelper.ComputeCursorPixelSize(-2f));
        Assert.Equal(24, X11CursorThemeHelper.ComputeCursorPixelSize(float.NaN));
        Assert.Equal(24, X11CursorThemeHelper.ComputeCursorPixelSize(float.PositiveInfinity));
        Assert.Equal(36, X11CursorThemeHelper.ComputeCursorPixelSize(1.5f, baseSize: 0));
        Assert.Equal(36, X11CursorThemeHelper.ComputeCursorPixelSize(1.5f, baseSize: -12));

        // Theme name fallback chains cover every MacCursorType with unique primaries and core X11 fallback
        MacCursorType[] allCursors =
        {
            MacCursorType.Arrow,
            MacCursorType.Hand,
            MacCursorType.IBeam,
            MacCursorType.ResizeHorizontal,
            MacCursorType.ResizeVertical,
            MacCursorType.ResizeNwSe,
            MacCursorType.ResizeNeSw
        };

        var primaryNames = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < allCursors.Length; i++)
        {
            IReadOnlyList<string> names = X11CursorThemeHelper.GetCursorThemeNames(allCursors[i]);
            Assert.NotEmpty(names);
            for (int j = 0; j < names.Count; j++)
                Assert.False(string.IsNullOrWhiteSpace(names[j]));

            Assert.True(primaryNames.Add(names[0]));
            string last = names[names.Count - 1];
            Assert.True(
                string.Equals(last, "left_ptr", StringComparison.Ordinal) ||
                string.Equals(last, "arrow", StringComparison.Ordinal));
        }

        // Offline loading with IntPtr.Zero returns IntPtr.Zero safely on Windows and Linux
        Assert.Equal(IntPtr.Zero, X11CursorThemeHelper.TryLoadHiDpiCursor(IntPtr.Zero, MacCursorType.Hand, 2.0f));
    }

    [Fact]
    public void X11KeyboardLayoutHelper_ResolveShortcutKey_MapsCyrillicAndArabicChordsWhilePreservingNonShortcutTyping()
    {
        // Standard X11 keysyms for non-Latin Cyrillic (Russian JCUKEN) and Arabic layouts
        const ulong xkCyrillicEs = 0x06D3UL;     // physical 'c' (X11 keycode 54)
        const ulong xkCyrillicEm = 0x06CDUL;     // physical 'v' (X11 keycode 55)
        const ulong xkCyrillicYa = 0x06D1UL;     // physical 'z' (X11 keycode 52)
        const ulong xkCyrillicHa = 0x06C8UL;     // physical '[' (X11 keycode 34)
        const ulong xkArabicHamzaWaw = 0x05C4UL; // physical 'c' (X11 keycode 54)
        const ulong xkArabicRa = 0x05D1UL;       // physical 'v' (X11 keycode 55)
        const ulong xkArabicHamzaYeh = 0x05C6UL; // physical 'z' (X11 keycode 52)
        const ulong xkArabicSheen = 0x05D4UL;    // physical 'a' (X11 keycode 38)

        // Cyrillic Ctrl+C / Ctrl+V / Ctrl+Z with XKB Group-0 Latin keysym
        Assert.Equal(MacKey.C, X11KeyboardLayoutHelper.ResolveShortcutKey(54u, xkCyrillicEs, 'c', MacKeyModifiers.Control));
        Assert.Equal(MacKey.V, X11KeyboardLayoutHelper.ResolveShortcutKey(55u, xkCyrillicEm, 'v', MacKeyModifiers.Control));
        Assert.Equal(MacKey.Z, X11KeyboardLayoutHelper.ResolveShortcutKey(52u, xkCyrillicYa, 'z', MacKeyModifiers.Control));

        // Single-group Cyrillic (Group 0 itself non-Latin / unavailable -> 0) falls back to hardware keycode
        Assert.Equal(MacKey.C, X11KeyboardLayoutHelper.ResolveShortcutKey(54u, xkCyrillicEs, 0UL, MacKeyModifiers.Control));
        Assert.Equal(MacKey.V, X11KeyboardLayoutHelper.ResolveShortcutKey(55u, xkCyrillicEm, 0UL, MacKeyModifiers.Control));
        Assert.Equal(MacKey.Z, X11KeyboardLayoutHelper.ResolveShortcutKey(52u, xkCyrillicYa, 0UL, MacKeyModifiers.Control));

        // Arabic Ctrl+C / Ctrl+V / Ctrl+Z and Meta+A resolve cleanly to Latin shortcut keys
        Assert.Equal(MacKey.C, X11KeyboardLayoutHelper.ResolveShortcutKey(54u, xkArabicHamzaWaw, 'c', MacKeyModifiers.Control));
        Assert.Equal(MacKey.V, X11KeyboardLayoutHelper.ResolveShortcutKey(55u, xkArabicRa, 0UL, MacKeyModifiers.Control));
        Assert.Equal(MacKey.Z, X11KeyboardLayoutHelper.ResolveShortcutKey(52u, xkArabicHamzaYeh, 0UL, MacKeyModifiers.Control));
        Assert.Equal(MacKey.A, X11KeyboardLayoutHelper.ResolveShortcutKey(38u, xkArabicSheen, 0UL, MacKeyModifiers.Meta));

        // Non-shortcut typing (no Control/Meta) MUST preserve active non-Latin layout (never remapped to Latin)
        Assert.Equal(MacKey.Unknown, X11KeyboardLayoutHelper.ResolveShortcutKey(54u, xkCyrillicEs, 'c', MacKeyModifiers.None));
        Assert.Equal(MacKey.Unknown, X11KeyboardLayoutHelper.ResolveShortcutKey(55u, xkCyrillicEm, 'v', MacKeyModifiers.Shift));
        Assert.Equal(MacKey.Unknown, X11KeyboardLayoutHelper.ResolveShortcutKey(52u, xkArabicHamzaYeh, 'z', MacKeyModifiers.None));
        Assert.Equal(MacKey.Unknown, X11KeyboardLayoutHelper.ResolveShortcutKey(54u, xkArabicHamzaWaw, 'c', MacKeyModifiers.Alt));

        // Active Latin non-QWERTY layouts (e.g. AZERTY where physical US-Q keycode 24 produces 'a') remain respected
        Assert.Equal(MacKey.A, X11KeyboardLayoutHelper.ResolveShortcutKey(24u, 'a', 'q', MacKeyModifiers.Control));
        Assert.Equal(MacKey.C, X11KeyboardLayoutHelper.ResolveShortcutKey(54u, 'c', 'c', MacKeyModifiers.None));

        // Functional/navigation shortcuts and Group-0 punctuation fallbacks work accurately
        Assert.Equal(MacKey.Enter, X11KeyboardLayoutHelper.ResolveShortcutKey(36u, X11Native.XK_Return, X11Native.XK_Return, MacKeyModifiers.Control));
        Assert.Equal(MacKey.Left, X11KeyboardLayoutHelper.ResolveShortcutKey(113u, X11Native.XK_Left, X11Native.XK_Left, MacKeyModifiers.Control));
        Assert.Equal(MacKey.LeftBracket, X11KeyboardLayoutHelper.ResolveShortcutKey(34u, xkCyrillicHa, X11Native.XK_bracketleft, MacKeyModifiers.Control));
    }

    [Fact]
    public void X11KeyboardLayoutHelper_MapHardwareKeycodeToLatinKeysym_CoversFullQwertyAndOfflineQuery()
    {
        // Digit row 1..0 (X11 keycodes 10..19)
        string digits = "1234567890";
        for (int i = 0; i < digits.Length; i++)
            Assert.Equal((ulong)digits[i], X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym((uint)(10 + i)));

        // Top row q..p (24..33), home row a..l (38..46), bottom row z..m (52..58)
        string topRow = "qwertyuiop";
        for (int i = 0; i < topRow.Length; i++)
            Assert.Equal((ulong)topRow[i], X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym((uint)(24 + i)));

        string homeRow = "asdfghjkl";
        for (int i = 0; i < homeRow.Length; i++)
            Assert.Equal((ulong)homeRow[i], X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym((uint)(38 + i)));

        string bottomRow = "zxcvbnm";
        for (int i = 0; i < bottomRow.Length; i++)
            Assert.Equal((ulong)bottomRow[i], X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym((uint)(52 + i)));

        // Punctuation keycodes and unmapped guards
        Assert.Equal(X11Native.XK_minus, X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym(20u));
        Assert.Equal(X11Native.XK_equal, X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym(21u));
        Assert.Equal(X11Native.XK_bracketleft, X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym(34u));
        Assert.Equal(X11Native.XK_bracketright, X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym(35u));
        Assert.Equal(X11Native.XK_comma, X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym(59u));
        Assert.Equal(X11Native.XK_period, X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym(60u));
        Assert.Equal(X11Native.XK_slash, X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym(61u));

        Assert.Equal(0UL, X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym(0u));
        Assert.Equal(0UL, X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym(9u));
        Assert.Equal(0UL, X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym(255u));

        // Offline XKB Group-0 query with null display returns 0 safely
        Assert.Equal(0UL, X11KeyboardLayoutHelper.TryQueryGroup0Keysym(IntPtr.Zero, 54u));
    }

    // -------------------------------------------------------------------------
    // 2. X11 Xdnd v5 Drag-and-Drop Protocol Helpers
    // -------------------------------------------------------------------------

    [Fact]
    public void X11XdndManager_ParseXdndEnterTypes_DistinguishesInlineThreeTypesFromTypeListBit0()
    {
        var atomUri = new IntPtr(101);
        var atomText = new IntPtr(102);
        var atomHtml = new IntPtr(103);
        var atomPng = new IntPtr(104);
        var atomRtf = new IntPtr(105);

        // Xdnd v5 with bit 0 clear: read inline types from data2..data4 without touching XdndTypeList reader
        long inlineFlags = (long)X11XdndManager.XdndProtocolVersion << 24;
        Assert.Equal(5, X11XdndManager.ExtractXdndEnterVersion(inlineFlags));

        bool readerInvoked = false;
        IReadOnlyList<IntPtr> inlineResult = X11XdndManager.ParseXdndEnterTypes(
            inlineFlags,
            atomUri,
            atomText,
            atomUri, // duplicate must be filtered
            typeListPropertyReader: () =>
            {
                readerInvoked = true;
                return new[] { atomPng };
            });

        Assert.False(readerInvoked);
        Assert.Equal(new[] { atomUri, atomText }, inlineResult);

        // Xdnd v5 with bit 0 set: read full atom list via XdndTypeList property reader, deduplicating and dropping zero
        long typeListFlags = inlineFlags | 1L;
        Assert.Equal(5, X11XdndManager.ExtractXdndEnterVersion(typeListFlags));

        IReadOnlyList<IntPtr> propertyResult = X11XdndManager.ParseXdndEnterTypes(
            typeListFlags,
            atomUri,
            IntPtr.Zero,
            IntPtr.Zero,
            typeListPropertyReader: () =>
            {
                readerInvoked = true;
                return new[] { IntPtr.Zero, atomUri, atomPng, atomHtml, atomPng, atomRtf, atomText };
            });

        Assert.True(readerInvoked);
        Assert.Equal(new[] { atomUri, atomPng, atomHtml, atomRtf, atomText }, propertyResult);

        // Bit 0 set with null or empty reader falls back gracefully to inline atoms
        IReadOnlyList<IntPtr> fallbackNullReader = X11XdndManager.ParseXdndEnterTypes(
            typeListFlags,
            atomHtml,
            IntPtr.Zero,
            atomPng,
            typeListPropertyReader: null);
        Assert.Equal(new[] { atomHtml, atomPng }, fallbackNullReader);

        IReadOnlyList<IntPtr> fallbackEmptyReader = X11XdndManager.ParseXdndEnterTypes(
            typeListFlags,
            atomText,
            atomRtf,
            IntPtr.Zero,
            typeListPropertyReader: () => Array.Empty<IntPtr>());
        Assert.Equal(new[] { atomText, atomRtf }, fallbackEmptyReader);

        Assert.Empty(X11XdndManager.ParseXdndEnterTypes(inlineFlags, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
    }

    [Fact]
    public void X11XdndManager_SelectPreferredActionAndPositionXY_RoundTripSignedCoordsAndActionPriority()
    {
        var copyAtom = new IntPtr(301);
        var moveAtom = new IntPtr(302);
        var linkAtom = new IntPtr(303);
        var unknownAtom = new IntPtr(999);

        // Direct action matches when allowed
        Assert.Equal(MacDragDropEffects.Copy, X11XdndManager.SelectPreferredXdndAction(copyAtom, copyAtom, moveAtom, linkAtom, MacDragDropEffects.All));
        Assert.Equal(MacDragDropEffects.Move, X11XdndManager.SelectPreferredXdndAction(moveAtom, copyAtom, moveAtom, linkAtom, MacDragDropEffects.All));
        Assert.Equal(MacDragDropEffects.Link, X11XdndManager.SelectPreferredXdndAction(linkAtom, copyAtom, moveAtom, linkAtom, MacDragDropEffects.All));

        // Disallowed or unknown requested action falls back in Copy > Move > Link priority order
        Assert.Equal(MacDragDropEffects.Copy, X11XdndManager.SelectPreferredXdndAction(moveAtom, copyAtom, moveAtom, linkAtom, MacDragDropEffects.Copy | MacDragDropEffects.Link));
        Assert.Equal(MacDragDropEffects.Move, X11XdndManager.SelectPreferredXdndAction(copyAtom, copyAtom, moveAtom, linkAtom, MacDragDropEffects.Move | MacDragDropEffects.Link));
        Assert.Equal(MacDragDropEffects.Link, X11XdndManager.SelectPreferredXdndAction(unknownAtom, copyAtom, moveAtom, linkAtom, MacDragDropEffects.Link));
        Assert.Equal(MacDragDropEffects.None, X11XdndManager.SelectPreferredXdndAction(copyAtom, copyAtom, moveAtom, linkAtom, MacDragDropEffects.None));

        // XdndPosition XY 16-bit packing round-trips standard, 4K, and negative multi-monitor coordinates
        (int X, int Y)[] coordinates =
        {
            (0, 0),
            (640, 480),
            (3840, 2160),
            (-1920, -1080),
            (-1, 512),
            (1024, -40),
            (short.MaxValue, short.MinValue)
        };

        for (int i = 0; i < coordinates.Length; i++)
        {
            (int expectedX, int expectedY) = coordinates[i];
            long packed = X11XdndManager.PackXdndPositionXY(expectedX, expectedY);
            (int actualX, int actualY) = X11XdndManager.UnpackXdndPositionXY(packed);
            Assert.Equal(expectedX, actualX);
            Assert.Equal(expectedY, actualY);
        }
    }

    [Fact]
    public void X11XdndManager_AssembleIncrChunksAndParseUriList_EnforcesCeilingAndUtf8Paths()
    {
        // Empty/null chunk lists return empty array
        Assert.Empty(X11XdndManager.AssembleIncrChunks(Array.Empty<byte[]>()));

        // Multi-chunk reassembly preserves exact byte order while skipping empty chunks
        byte[] chunk1 = { 0x01, 0x02, 0x03 };
        byte[] chunk2 = Array.Empty<byte>();
        byte[] chunk3 = { 0xAA, 0xBB, 0xCC, 0xDD };
        byte[] chunk4 = { 0xFF };

        byte[] assembled = X11XdndManager.AssembleIncrChunks(new[] { chunk1, chunk2, chunk3, chunk4 }, maxBytes: 8);
        Assert.Equal(new byte[] { 0x01, 0x02, 0x03, 0xAA, 0xBB, 0xCC, 0xDD, 0xFF }, assembled);

        // Exceeding maxBytes throws InvalidOperationException; negative maxBytes throws ArgumentOutOfRangeException
        Assert.Throws<InvalidOperationException>(() =>
            X11XdndManager.AssembleIncrChunks(new[] { chunk1, chunk3, chunk4 }, maxBytes: 7));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            X11XdndManager.AssembleIncrChunks(new[] { chunk1 }, maxBytes: -1));

        // RFC 2483 / 8089 text/uri-list parsing with comments, spaces, UTF-8 CJK, deduplication, and remote filtering
        const string rawUriList =
            "# Xdnd file drop\r\n" +
            "file:///home/user/My%20Project/%E6%96%87%E6%A1%A3%202026.md\r\n" +
            "file://localhost/tmp/photo%201.png\r\n" +
            "file:///home/user/My%20Project/%E6%96%87%E6%A1%A3%202026.md\r\n" +
            "https://example.com/ignored.md\r\n" +
            "file://remote-host.invalid/share/ignored.bin\r\n";

        IReadOnlyList<string> parsed = X11XdndManager.ParseXdndUriList(rawUriList);
        Assert.Equal(2, parsed.Count);
        Assert.Equal("/home/user/My Project/\u6587\u6863 2026.md", parsed[0]);
        Assert.Equal("/tmp/photo 1.png", parsed[1]);
        Assert.Empty(X11XdndManager.ParseXdndUriList(null));
    }

    // -------------------------------------------------------------------------
    // 3. X11 Clipboard: Outbound INCR Chunking, TARGETS, PRIMARY & Rich Formats
    // -------------------------------------------------------------------------

    [Fact]
    public void X11Clipboard_SplitIntoIncrChunks_Splits700KbPayloadIntoThreeExactChunksAndReassemblesExact()
    {
        const int payloadBytes = 700 * 1024; // 716,800 bytes -> 262,144 + 262,144 + 192,512
        byte[] payload = new byte[payloadBytes];
        for (int i = 0; i < payload.Length; i++)
            payload[i] = unchecked((byte)((i * 31 + 17) & 0xFF));

        Assert.Equal(262144, X11Clipboard.IncrThresholdBytes);

        IReadOnlyList<byte[]> chunks = X11Clipboard.SplitIntoIncrChunks(payload);
        Assert.Equal(3, chunks.Count);
        Assert.Equal(262144, chunks[0].Length);
        Assert.Equal(262144, chunks[1].Length);
        Assert.Equal(192512, chunks[2].Length);

        byte[] reassembled = X11XdndManager.AssembleIncrChunks(chunks, payloadBytes);
        Assert.Equal(payload, reassembled);

        // Edge cases: null/empty, exact single-chunk boundary, threshold+1, and chunk-size clamping [1KB..1MB]
        Assert.Empty(X11Clipboard.SplitIntoIncrChunks(null));
        Assert.Empty(X11Clipboard.SplitIntoIncrChunks(Array.Empty<byte>()));

        byte[] exactThreshold = new byte[X11Clipboard.IncrThresholdBytes];
        Assert.Single(X11Clipboard.SplitIntoIncrChunks(exactThreshold));

        byte[] thresholdPlusOne = new byte[X11Clipboard.IncrThresholdBytes + 1];
        IReadOnlyList<byte[]> twoChunks = X11Clipboard.SplitIntoIncrChunks(thresholdPlusOne);
        Assert.Equal(2, twoChunks.Count);
        Assert.Equal(X11Clipboard.IncrThresholdBytes, twoChunks[0].Length);
        Assert.Single(twoChunks[1]);

        // Chunk size below 1024 clamps to 1024
        byte[] smallPayload = new byte[2500];
        IReadOnlyList<byte[]> clampedSmall = X11Clipboard.SplitIntoIncrChunks(smallPayload, chunkSize: 16);
        Assert.Equal(3, clampedSmall.Count);
        Assert.Equal(1024, clampedSmall[0].Length);
        Assert.Equal(1024, clampedSmall[1].Length);
        Assert.Equal(452, clampedSmall[2].Length);
    }

    [Fact]
    public void X11Clipboard_GetDefaultAdvertisedTargets_IncludesMandatoryAndSelectedRichMimeTargets()
    {
        IReadOnlyList<string> emptyTargets = X11Clipboard.GetDefaultAdvertisedTargets(
            hasText: false,
            hasHtml: false,
            hasRtf: false,
            hasPng: false);
        Assert.Equal(new[] { "TARGETS", "TIMESTAMP" }, emptyTargets);

        IReadOnlyList<string> allTargets = X11Clipboard.GetDefaultAdvertisedTargets(
            hasText: true,
            hasHtml: true,
            hasRtf: true,
            hasPng: true);
        Assert.Equal(
            new[]
            {
                "TARGETS",
                "TIMESTAMP",
                "UTF8_STRING",
                "text/plain;charset=utf-8",
                "text/plain",
                "STRING",
                "TEXT",
                "text/html",
                "text/rtf",
                "application/rtf",
                "image/png"
            },
            allTargets);

        IReadOnlyList<string> rtfAndPngOnly = X11Clipboard.GetDefaultAdvertisedTargets(
            hasText: false,
            hasHtml: false,
            hasRtf: true,
            hasPng: true);
        Assert.Equal(new[] { "TARGETS", "TIMESTAMP", "text/rtf", "application/rtf", "image/png" }, rtfAndPngOnly);
    }

    [Fact]
    public void X11Clipboard_OfflinePrimarySelectionHtmlRtfAndPng_RoundTripSafelyWithoutDisplay()
    {
        using var clipboard = new X11Clipboard();
        Assert.False(clipboard.IsConnected);
        Assert.Null(clipboard.GetPrimarySelectionText());
        Assert.Null(clipboard.GetHtml());
        Assert.Null(clipboard.GetRtf());
        Assert.Null(clipboard.GetPngBytes());

        // PRIMARY selection stays independent from CLIPBOARD plain text
        clipboard.SetText("CLIPBOARD \u6587\u672C");
        clipboard.SetPrimarySelectionText("PRIMARY \u4E2D\u952E\u9009\u533A");
        Assert.Equal("CLIPBOARD \u6587\u672C", clipboard.GetText());
        Assert.Equal("PRIMARY \u4E2D\u952E\u9009\u533A", clipboard.GetPrimarySelectionText());

        // Clearing PRIMARY with null does not disturb CLIPBOARD
        clipboard.SetPrimarySelectionText(null);
        Assert.Null(clipboard.GetPrimarySelectionText());
        Assert.Equal("CLIPBOARD \u6587\u672C", clipboard.GetText());

        // HTML with optional plain-text fallback
        const string htmlFragment = "<p><strong>MacUI.Sharp</strong> \u6E32\u67D3API</p>";
        clipboard.SetHtml(htmlFragment, "MacUI.Sharp \u6E32\u67D3API");
        Assert.True(clipboard.ContainsHtml());
        Assert.Equal(htmlFragment, clipboard.GetHtml());
        Assert.Equal("MacUI.Sharp \u6E32\u67D3API", clipboard.GetText());

        // RTF with optional plain-text fallback
        const string rtfPayload = "{\\rtf1\\ansi MacUI.Sharp RTF}";
        clipboard.SetRtf(rtfPayload, "MacUI.Sharp RTF");
        Assert.True(clipboard.ContainsRtf());
        Assert.Equal(rtfPayload, clipboard.GetRtf());
        Assert.Equal("MacUI.Sharp RTF", clipboard.GetText());

        // Raw PNG bytes round-trip with defensive copy isolation
        byte[] sourcePng = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D };
        clipboard.SetPngBytes(sourcePng);
        sourcePng[0] = 0x00; // mutating caller buffer must not affect stored payload

        byte[]? readPng = clipboard.GetPngBytes();
        Assert.NotNull(readPng);
        Assert.Equal((byte)0x89, readPng![0]);
        Assert.Equal(12, readPng.Length);

        readPng[1] = 0x00; // mutating returned copy must not affect subsequent reads
        byte[]? readPngAgain = clipboard.GetPngBytes();
        Assert.NotNull(readPngAgain);
        Assert.Equal((byte)0x50, readPngAgain![1]);

        // Clearing via null/empty clears stored PNG cleanly
        clipboard.SetPngBytes(null);
        Assert.Null(clipboard.GetPngBytes());
    }

    // -------------------------------------------------------------------------
    // 4. Self-Healing X11 GLX/EGL Context Recovery & Software Fallback Factory
    // -------------------------------------------------------------------------

    [Fact]
    public void X11GlxEglPresenter_IsRecoverableContextError_ClassifiesEglAndArbResetStatusCodes()
    {
        // Recoverable EGL errors
        Assert.True(X11GlxEglPresenter.IsRecoverableContextError(X11Native.EGL_CONTEXT_LOST, X11Native.GL_NO_ERROR));
        Assert.True(X11GlxEglPresenter.IsRecoverableContextError(X11Native.EGL_BAD_SURFACE, X11Native.GL_NO_ERROR));
        Assert.True(X11GlxEglPresenter.IsRecoverableContextError(X11Native.EGL_BAD_CONTEXT, X11Native.GL_NO_ERROR));

        // Recoverable GL_ARB_robustness context reset statuses
        Assert.True(X11GlxEglPresenter.IsRecoverableContextError(X11Native.EGL_SUCCESS, X11Native.GL_GUILTY_CONTEXT_RESET_ARB));
        Assert.True(X11GlxEglPresenter.IsRecoverableContextError(X11Native.EGL_SUCCESS, X11Native.GL_INNOCENT_CONTEXT_RESET_ARB));
        Assert.True(X11GlxEglPresenter.IsRecoverableContextError(X11Native.EGL_SUCCESS, X11Native.GL_UNKNOWN_CONTEXT_RESET_ARB));

        // Combined recoverable EGL + GL reset status
        Assert.True(X11GlxEglPresenter.IsRecoverableContextError(X11Native.EGL_CONTEXT_LOST, X11Native.GL_GUILTY_CONTEXT_RESET_ARB));

        // Non-recoverable / benign codes
        Assert.False(X11GlxEglPresenter.IsRecoverableContextError(X11Native.EGL_SUCCESS, X11Native.GL_NO_ERROR));
        Assert.False(X11GlxEglPresenter.IsRecoverableContextError(0, 0u));
        Assert.False(X11GlxEglPresenter.IsRecoverableContextError(0x3001, X11Native.GL_NO_ERROR)); // EGL_NOT_INITIALIZED
        Assert.False(X11GlxEglPresenter.IsRecoverableContextError(0x3002, X11Native.GL_NO_ERROR)); // EGL_BAD_ACCESS
        Assert.False(X11GlxEglPresenter.IsRecoverableContextError(0x3003, X11Native.GL_NO_ERROR)); // EGL_BAD_ALLOC
        Assert.False(X11GlxEglPresenter.IsRecoverableContextError(0x3008, X11Native.GL_NO_ERROR)); // EGL_BAD_DISPLAY
        Assert.False(X11GlxEglPresenter.IsRecoverableContextError(X11Native.EGL_BAD_NATIVE_WINDOW, X11Native.GL_NO_ERROR));
        Assert.False(X11GlxEglPresenter.IsRecoverableContextError(X11Native.EGL_SUCCESS, 0x0500u)); // GL_INVALID_ENUM
        Assert.False(X11GlxEglPresenter.IsRecoverableContextError(X11Native.EGL_SUCCESS, 0x0505u)); // GL_OUT_OF_MEMORY

        // Offline null display creation fails cleanly with diagnostic reason
        var (eglPresenter, _, eglReason) = X11GlxEglPresenter.TryCreateEgl(IntPtr.Zero, IntPtr.Zero, 128, 128, new MacPlatformOptions());
        Assert.Null(eglPresenter);
        Assert.False(string.IsNullOrWhiteSpace(eglReason));

        var (glxPresenter, _, glxReason) = X11GlxEglPresenter.TryCreateGlx(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 128, 128, new MacPlatformOptions());
        Assert.Null(glxPresenter);
        Assert.False(string.IsNullOrWhiteSpace(glxReason));
    }

    [Fact]
    public void X11PresenterFactory_IsGpuBackendAndSoftwareFallbackRecovery_UpdateTelemetryAndRemainRenderable()
    {
        Assert.True(X11PresenterFactory.IsGpuBackend(RenderBackendType.Egl));
        Assert.True(X11PresenterFactory.IsGpuBackend(RenderBackendType.Glx));
        Assert.True(X11PresenterFactory.IsGpuBackend(RenderBackendType.Vulkan));
        Assert.True(X11PresenterFactory.IsGpuBackend(RenderBackendType.WaylandEgl));
        Assert.True(X11PresenterFactory.IsGpuBackend(RenderBackendType.AngleEgl));
        Assert.True(X11PresenterFactory.IsGpuBackend(RenderBackendType.Wgl));
        Assert.False(X11PresenterFactory.IsGpuBackend(RenderBackendType.Software));
        Assert.False(X11PresenterFactory.IsGpuBackend(RenderBackendType.Auto));

        long transitionsBefore = X11PresenterFactory.TotalFallbackTransitions;
        const string lossReason = "EGL_CONTEXT_LOST (Mesa GPU reset)";

        var (presenter, diagnostics) = X11PresenterFactory.RecoverPresenter(
            display: IntPtr.Zero,
            window: IntPtr.Zero,
            visualInfo: IntPtr.Zero,
            pixelWidth: 160,
            pixelHeight: 120,
            options: new MacPlatformOptions(),
            forceSoftwareFallback: true,
            lossReason: lossReason,
            lostBackend: RenderBackendType.Egl);

        using (presenter)
        {
            Assert.Equal(RenderBackendType.Software, presenter.BackendType);
            Assert.Contains(lossReason, presenter.RendererDescription, StringComparison.Ordinal);
            Assert.Equal(RenderBackendType.Software, diagnostics.SelectedBackend);
            Assert.Equal(2, diagnostics.Attempts.Count);
            Assert.Equal(RenderBackendType.Egl, diagnostics.Attempts[0].Backend);
            Assert.False(diagnostics.Attempts[0].Succeeded);
            Assert.Equal(lossReason, diagnostics.Attempts[0].Reason);
            Assert.Equal(RenderBackendType.Software, diagnostics.Attempts[1].Backend);
            Assert.True(diagnostics.Attempts[1].Succeeded);

            Assert.True(X11PresenterFactory.TotalFallbackTransitions > transitionsBefore);
            Assert.False(string.IsNullOrWhiteSpace(X11PresenterFactory.LastFallbackReason));

            // Recovered headless software presenter stays immediately renderable
            IMacCanvas? canvas = presenter.BeginFrame(160, 120, 1f);
            Assert.NotNull(canvas);
            presenter.EndFrame();
        }
    }

    // -------------------------------------------------------------------------
    // 5. Linux D-Bus StatusNotifierItem (SNI) & XEmbed System Tray
    // -------------------------------------------------------------------------

    [Fact]
    public void LinuxTrayIcon_EncodeBgraToSniArgb32NetworkOrder_SwizzlesExactChannelsAndGuardsBounds()
    {
        // 2x2 BGRA8888 image: (B, G, R, A) -> SNI network-order ARGB32 (A, R, G, B)
        byte[] bgra =
        {
            0x11, 0x22, 0x33, 0xFF, // Pixel (0,0)
            0xAA, 0xBB, 0xCC, 0x80, // Pixel (1,0)
            0x00, 0xFF, 0x00, 0x40, // Pixel (0,1)
            0x00, 0x00, 0x00, 0x00  // Pixel (1,1)
        };

        byte[] expectedArgbNetworkOrder =
        {
            0xFF, 0x33, 0x22, 0x11,
            0x80, 0xCC, 0xBB, 0xAA,
            0x40, 0x00, 0xFF, 0x00,
            0x00, 0x00, 0x00, 0x00
        };

        byte[] actual = LinuxTrayIcon.EncodeBgraToSniArgb32NetworkOrder(bgra, width: 2, height: 2);
        Assert.Equal(expectedArgbNetworkOrder, actual);

        // Invalid dimensions, null/undersized buffer, and integer overflow guard return empty byte[]
        Assert.Empty(LinuxTrayIcon.EncodeBgraToSniArgb32NetworkOrder(null!, 2, 2));
        Assert.Empty(LinuxTrayIcon.EncodeBgraToSniArgb32NetworkOrder(bgra, 0, 2));
        Assert.Empty(LinuxTrayIcon.EncodeBgraToSniArgb32NetworkOrder(bgra, 2, -1));
        Assert.Empty(LinuxTrayIcon.EncodeBgraToSniArgb32NetworkOrder(bgra, 3, 2)); // needs 24 bytes, only 16 provided
        Assert.Empty(LinuxTrayIcon.EncodeBgraToSniArgb32NetworkOrder(bgra, int.MaxValue, 4));
    }

    [Fact]
    public void LinuxTrayIcon_ObjectPathsBackendDetectionAndOfflineSupport_AreDeterministic()
    {
        // Primary instance uses canonical /StatusNotifierItem; secondary instances use unique indexed paths
        Assert.Equal("/StatusNotifierItem", LinuxTrayIcon.BuildSniObjectPath(-1));
        Assert.Equal("/StatusNotifierItem", LinuxTrayIcon.BuildSniObjectPath(0));
        Assert.Equal("/StatusNotifierItem", LinuxTrayIcon.BuildSniObjectPath(1));
        Assert.Equal("/org/macuisharp/StatusNotifierItem/2", LinuxTrayIcon.BuildSniObjectPath(2));
        Assert.Equal("/org/macuisharp/StatusNotifierItem/42", LinuxTrayIcon.BuildSniObjectPath(42));

        // Canonical DBusMenu object path
        Assert.Equal("/MenuBar", LinuxTrayIcon.BuildDbusMenuObjectPath(0));
        Assert.Equal("/MenuBar", LinuxTrayIcon.BuildDbusMenuObjectPath(1));
        Assert.Equal("/MenuBar", LinuxTrayIcon.BuildDbusMenuObjectPath(7));

        // Backend priority: D-Bus StatusNotifierItem preferred over legacy XEmbed; None when neither exists
        Assert.Equal(LinuxTrayBackendKind.StatusNotifierItem, LinuxTrayIcon.DetectAvailableTrayBackend(hasDbusWatcher: true, hasXEmbedTrayOwner: true));
        Assert.Equal(LinuxTrayBackendKind.StatusNotifierItem, LinuxTrayIcon.DetectAvailableTrayBackend(hasDbusWatcher: true, hasXEmbedTrayOwner: false));
        Assert.Equal(LinuxTrayBackendKind.XEmbed, LinuxTrayIcon.DetectAvailableTrayBackend(hasDbusWatcher: false, hasXEmbedTrayOwner: true));
        Assert.Equal(LinuxTrayBackendKind.None, LinuxTrayIcon.DetectAvailableTrayBackend(hasDbusWatcher: false, hasXEmbedTrayOwner: false));

        // Offline LinuxTrayIcon behavior on Windows & headless Linux CI
        using var tray = new LinuxTrayIcon();
        Assert.Equal(LinuxTrayBackendKind.None, tray.ActiveBackend);
        Assert.False(tray.IsVisible);
        Assert.False(tray.IsDocked);

        bool isOfflineHeadless =
            !PlatformInfo.IsLinux ||
            (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) &&
             string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")));
        if (isOfflineHeadless)
            Assert.False(tray.IsSupported);

        // Disposed instance always reports IsSupported == false across every platform and disposal is idempotent
        tray.Dispose();
        tray.Dispose();
        Assert.False(tray.IsSupported);
        Assert.False(tray.IsVisible);
    }

    // -------------------------------------------------------------------------
    // 6. Non-Blocking XDG Desktop Portal & Overwrite-Safe File Dialogs
    // -------------------------------------------------------------------------

    [Fact]
    public void LinuxFileDialogProvider_ParsePortalResponseUris_DecodesMultiFileUtf8AndHandlesCancellation()
    {
        // 1. gdbus monitor single-line GVariant tuple with multi-file UTF-8 percent-encoded & Unicode URIs
        const string gdbusOutput =
            "/org/freedesktop/portal/desktop/request/1_42/macui_100_1: " +
            "org.freedesktop.portal.Request.Response " +
            "(uint32 0, {'uris': <['file:///home/user/\u6587\u6863%202026.md', " +
            "'file:///home/user/%E6%96%87%E6%A1%A3%202026.md', " +
            "'file://localhost/tmp/Design%20Spec%20%231.pdf', " +
            "'https://example.com/ignored.md']>})";

        IReadOnlyList<string> gdbusPaths = LinuxFileDialogProvider.ParsePortalResponseUris(gdbusOutput);
        Assert.Equal(3, gdbusPaths.Count);
        Assert.Equal("/home/user/\u6587\u6863 2026.md", gdbusPaths[0]);
        Assert.Equal("/home/user/\u6587\u6863 2026.md", gdbusPaths[1]);
        Assert.Equal("/tmp/Design Spec #1.pdf", gdbusPaths[2]);

        // 2. dbus-monitor multi-line signal output
        const string dbusMonitorOutput =
            "signal time=1700000001.250 sender=:1.18 -> destination=:1.99 serial=42 " +
            "path=/org/freedesktop/portal/desktop/request/1_99/macui_100_2; " +
            "interface=org.freedesktop.portal.Request; member=Response\n" +
            "   uint32 0\n" +
            "   array [\n" +
            "      dict entry(\n" +
            "         string \"uris\"\n" +
            "         variant             array [\n" +
            "               string \"file:///home/user/%E6%96%87%E6%A1%A3%202026.md\"\n" +
            "               string \"file:///var/tmp/Release%20Notes.txt\"\n" +
            "            ]\n" +
            "      )\n" +
            "   ]\n";

        IReadOnlyList<string> dbusPaths = LinuxFileDialogProvider.ParsePortalResponseUris(dbusMonitorOutput);
        Assert.Equal(2, dbusPaths.Count);
        Assert.Equal("/home/user/\u6587\u6863 2026.md", dbusPaths[0]);
        Assert.Equal("/var/tmp/Release Notes.txt", dbusPaths[1]);

        // 3. User cancellation (uint32 1), failure (uint32 2), and null/blank input return empty
        const string cancelledOutput =
            "/org/freedesktop/portal/desktop/request/1_42/macui_100_3: " +
            "org.freedesktop.portal.Request.Response (uint32 1, {'uris': <['file:///home/user/ignored.txt']>})";
        const string failedOutput =
            "/org/freedesktop/portal/desktop/request/1_42/macui_100_4: " +
            "org.freedesktop.portal.Request.Response (uint32 2, @a{sv} {})";

        Assert.Empty(LinuxFileDialogProvider.ParsePortalResponseUris(cancelledOutput));
        Assert.Empty(LinuxFileDialogProvider.ParsePortalResponseUris(failedOutput));
        Assert.Empty(LinuxFileDialogProvider.ParsePortalResponseUris(null));
        Assert.Empty(LinuxFileDialogProvider.ParsePortalResponseUris("   \r\n"));
    }

    [Fact]
    public void LinuxFileDialogProvider_BuildSaveOverwriteSafeArgs_RespectsZenityVersionAndBlocksSilentOverwrite()
    {
        var saveOptions = new MacSaveFileOptions
        {
            Title = "Save Report",
            InitialDirectory = "/home/user/docs",
            SuggestedFileName = "report",
            DefaultExtension = "md",
            Filters = new[] { new MacFileDialogFilter("Markdown", "md") }
        };

        // Zenity 3.x: includes --confirm-overwrite, never emits --overwrite or removed --attach
        IReadOnlyList<string> zenity3Args = LinuxFileDialogProvider.BuildSaveOverwriteSafeArgs(
            "/usr/bin/zenity",
            saveOptions,
            includeZenityConfirmOverwrite: true);
        Assert.Contains("--file-selection", zenity3Args);
        Assert.Contains("--save", zenity3Args);
        Assert.Contains("--confirm-overwrite", zenity3Args);
        Assert.DoesNotContain("--overwrite", zenity3Args);
        Assert.DoesNotContain(zenity3Args, a => a.StartsWith("--attach", StringComparison.Ordinal));

        // Zenity 4.0+: omits --confirm-overwrite (removed in GTK4 Zenity) and never emits --overwrite
        IReadOnlyList<string> zenity4Args = LinuxFileDialogProvider.BuildSaveOverwriteSafeArgs(
            "zenity",
            saveOptions,
            includeZenityConfirmOverwrite: false);
        Assert.Contains("--file-selection", zenity4Args);
        Assert.Contains("--save", zenity4Args);
        Assert.DoesNotContain("--confirm-overwrite", zenity4Args);
        Assert.DoesNotContain("--overwrite", zenity4Args);

        // KDialog: preserves --getsavefilename without silent clobber flags
        IReadOnlyList<string> kdialogArgs = LinuxFileDialogProvider.BuildSaveOverwriteSafeArgs(
            "/usr/bin/kdialog",
            saveOptions,
            includeZenityConfirmOverwrite: true);
        Assert.Contains("--getsavefilename", kdialogArgs);
        Assert.DoesNotContain("--overwrite", kdialogArgs);
        Assert.DoesNotContain("--confirm-overwrite", kdialogArgs);

        // Unknown / blank tools return empty; null options throws ArgumentNullException
        Assert.Empty(LinuxFileDialogProvider.BuildSaveOverwriteSafeArgs(string.Empty, saveOptions, true));
        Assert.Empty(LinuxFileDialogProvider.BuildSaveOverwriteSafeArgs("unknown-dialog-tool", saveOptions, true));
        Assert.Throws<ArgumentNullException>(() => LinuxFileDialogProvider.BuildSaveOverwriteSafeArgs("zenity", null!, true));

        // Zenity version parser distinguishes 3.x vs 4.0+ cleanly
        Assert.True(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite("3.44.0"));
        Assert.True(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite("zenity 3.42.1\n"));
        Assert.False(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite("4.0.1"));
        Assert.False(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite("4.2.0\n"));
        Assert.False(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite(null));
        Assert.False(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite("invalid"));
    }

    // -------------------------------------------------------------------------
    // 7. Linux System Theme Detection (XDG Portal & KDE Plasma kdeglobals)
    // -------------------------------------------------------------------------

    [Fact]
    public void LinuxSystemThemeProvider_InterpretPortalColorSchemeAndParseKdeGlobals_HandlesBreezeFallbackAndMalformed()
    {
        // Freedesktop Portal color-scheme interpretation: 1=Dark, 2=Light, 0/unknown=null
        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.InterpretPortalColorScheme(1u));
        Assert.Equal(MacThemeMode.Light, LinuxSystemThemeProvider.InterpretPortalColorScheme(2u));
        Assert.Null(LinuxSystemThemeProvider.InterpretPortalColorScheme(0u));
        Assert.Null(LinuxSystemThemeProvider.InterpretPortalColorScheme(3u));
        Assert.Null(LinuxSystemThemeProvider.InterpretPortalColorScheme(uint.MaxValue));

        // KDE Plasma Breeze Dark ([Colors:Window] BackgroundNormal=35,38,41 -> luminance ~37.5 < 128 => Dark)
        const string breezeDarkIni =
            "\uFEFF# KDE Plasma Breeze Dark\n" +
            "[General]\n" +
            "ColorScheme=BreezeLight # overridden by [Colors:Window] RGB luminance\n" +
            "[Colors:Window]\n" +
            "BackgroundNormal=35,38,41 ; dark charcoal\n";
        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode(breezeDarkIni));

        // KDE Plasma Breeze Light ([Colors:Window] BackgroundNormal=239,240,241 -> luminance ~239.9 >= 128 => Light)
        const string breezeLightIni =
            "; KDE Plasma Breeze Light\n" +
            "[General]\n" +
            "ColorScheme=BreezeDark\n" +
            "[Colors:Window]\n" +
            "BackgroundNormal=239,240,241\n";
        Assert.Equal(MacThemeMode.Light, LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode(breezeLightIni));

        // ColorScheme fallback when [Colors:Window] BackgroundNormal is absent or malformed
        const string nordDarkFallbackIni =
            "[Colors:Window]\n" +
            "BackgroundNormal=not-an-rgb\n" +
            "[General]\n" +
            "ColorScheme=NordDark\n";
        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode(nordDarkFallbackIni));

        const string breezeLightFallbackIni =
            "[General]\n" +
            "ColorScheme=BreezeLight\n";
        Assert.Equal(MacThemeMode.Light, LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode(breezeLightFallbackIni));

        // Comments, malformed sections/RGBs, neutral ColorScheme, and null/blank input return null cleanly
        const string malformedAndNeutralIni =
            "# comment line\n" +
            "; another comment\n" +
            "[UnclosedSection\n" +
            "=missing-key\n" +
            "NoEqualsSign\n" +
            "[Colors:Window]\n" +
            "BackgroundNormal=999,abc,10\n" +
            "[General]\n" +
            "ColorScheme=SolarizedCustom\n";
        Assert.Null(LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode(malformedAndNeutralIni));
        Assert.Null(LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode(null));
        Assert.Null(LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode("   \r\n"));

        // D-Bus portal SettingChanged signal parsing
        const string dbusSignal =
            "signal time=1.0 sender=:1.5 -> destination=(null) serial=10 path=/org/freedesktop/portal/desktop; " +
            "interface=org.freedesktop.portal.Settings; member=SettingChanged\n" +
            "   string \"org.freedesktop.appearance\"\n" +
            "   string \"color-scheme\"\n" +
            "   variant       uint32 1\n";
        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.ParseDbusMonitorSettingChanged(dbusSignal));
    }

    // -------------------------------------------------------------------------
    // 8. X11 Multi-Monitor XRandR Refresh Rates & Hotplug Notifications
    // -------------------------------------------------------------------------

    [Fact]
    public void X11ScreenProvider_ComputeModeRefreshRateHz_HandlesStandardHighHzInterlaceDoubleScanAndZeroGuards()
    {
        // 60 Hz (1920x1080p60 CEA: 148.5 MHz / (2200 * 1125) = 60.0 Hz)
        Assert.Equal(60, X11ScreenProvider.ComputeModeRefreshRateHz(148_500_000UL, hTotal: 2200, vTotal: 1125, modeFlags: 0u));

        // 144 Hz (1920x1080@144 CVT-RB: 325.08 MHz / (2080 * 1085) = 144.04 Hz -> 144)
        Assert.Equal(144, X11ScreenProvider.ComputeModeRefreshRateHz(325_080_000UL, hTotal: 2080, vTotal: 1085, modeFlags: 0u));

        // 240 Hz (594.0 MHz / (2200 * 1125) = 240.0 Hz)
        Assert.Equal(240, X11ScreenProvider.ComputeModeRefreshRateHz(594_000_000UL, hTotal: 2200, vTotal: 1125, modeFlags: 0u));

        // Interlaced (RR_Interlace halves effective vTotal -> doubles rate from 30 Hz to 60 Hz)
        Assert.Equal(30, X11ScreenProvider.ComputeModeRefreshRateHz(74_250_000UL, hTotal: 2200, vTotal: 1125, modeFlags: 0u));
        Assert.Equal(60, X11ScreenProvider.ComputeModeRefreshRateHz(74_250_000UL, hTotal: 2200, vTotal: 1125, modeFlags: X11Native.RR_Interlace));

        // Double-scan (RR_DoubleScan doubles effective vTotal -> halves rate from 120 Hz to 60 Hz)
        Assert.Equal(120, X11ScreenProvider.ComputeModeRefreshRateHz(148_368_000UL, hTotal: 2200, vTotal: 562, modeFlags: 0u));
        Assert.Equal(60, X11ScreenProvider.ComputeModeRefreshRateHz(148_368_000UL, hTotal: 2200, vTotal: 562, modeFlags: X11Native.RR_DoubleScan));

        // Zero and out-of-range guards fall back cleanly to 60 Hz
        Assert.Equal(60, X11ScreenProvider.ComputeModeRefreshRateHz(0UL, hTotal: 2200, vTotal: 1125, modeFlags: 0u));
        Assert.Equal(60, X11ScreenProvider.ComputeModeRefreshRateHz(148_500_000UL, hTotal: 0, vTotal: 1125, modeFlags: 0u));
        Assert.Equal(60, X11ScreenProvider.ComputeModeRefreshRateHz(148_500_000UL, hTotal: 2200, vTotal: 0, modeFlags: 0u));
        Assert.Equal(60, X11ScreenProvider.ComputeModeRefreshRateHz(1UL, hTotal: 2200, vTotal: 1125, modeFlags: 0u));
        Assert.Equal(60, X11ScreenProvider.ComputeModeRefreshRateHz(ulong.MaxValue, hTotal: 100, vTotal: 100, modeFlags: 0u));

        // Valid computed rates clamp cleanly into [24..1000] Hz
        Assert.Equal(24, X11ScreenProvider.ComputeModeRefreshRateHz(37_125_000UL, hTotal: 2200, vTotal: 1125, modeFlags: 0u)); // 15 Hz -> 24
        Assert.Equal(1000, X11ScreenProvider.ComputeModeRefreshRateHz(3_712_500_000UL, hTotal: 2200, vTotal: 1125, modeFlags: 0u)); // 1500 Hz -> 1000
    }

    [Fact]
    public void X11ScreenProvider_NotifyMonitorsChanged_IsolatesSubscriberExceptionsAndSafeOfflineQueries()
    {
        int goodSubscriberCalls = 0;
        Action throwingSubscriber = () => throw new InvalidOperationException("Simulated listener fault");
        Action goodSubscriber = () => goodSubscriberCalls++;

        X11ScreenProvider.ScreensChanged += throwingSubscriber;
        X11ScreenProvider.ScreensChanged += goodSubscriber;
        try
        {
            X11ScreenProvider.NotifyMonitorsChanged();
            X11ScreenProvider.NotifyMonitorsChanged();
            Assert.Equal(2, goodSubscriberCalls);
        }
        finally
        {
            X11ScreenProvider.ScreensChanged -= throwingSubscriber;
            X11ScreenProvider.ScreensChanged -= goodSubscriber;
        }

        // Unsubscribed listeners receive no further callbacks
        X11ScreenProvider.NotifyMonitorsChanged();
        Assert.Equal(2, goodSubscriberCalls);

        // Offline screen provider queries never throw on Windows or headless Linux
        var provider = new X11ScreenProvider(() => IntPtr.Zero);
        Assert.Null(provider.GetScreenFromWindow(IntPtr.Zero));
        if (!PlatformInfo.IsLinux)
        {
            Assert.Empty(provider.GetAllScreens());
            Assert.Null(provider.GetScreenFromPoint(new MacPoint(100f, 100f)));
        }
    }

    // -------------------------------------------------------------------------
    // 9. X11Window V0.7-RC3 Capabilities & XIM Caret Anchor Helper
    // -------------------------------------------------------------------------

    [Fact]
    public void X11Window_CapabilitiesAndImeSpotHelper_ExposeSizeConstraintsAndAttentionContracts()
    {
        // Verify X11Window statically implements both V0.7-RC3 capabilities without opening an X11 display
        Assert.True(typeof(IWindowSizeConstraintsCapability).IsAssignableFrom(typeof(X11Window)));
        Assert.True(typeof(IWindowAttentionCapability).IsAssignableFrom(typeof(X11Window)));

        // Core X11 windowing & OS integration capabilities remain intact
        Assert.True(typeof(IPlatformWindow).IsAssignableFrom(typeof(X11Window)));
        Assert.True(typeof(IPerformanceWindowCapability).IsAssignableFrom(typeof(X11Window)));
        Assert.True(typeof(IDirtyRectPresentCapability).IsAssignableFrom(typeof(X11Window)));
        Assert.True(typeof(IPointerCaptureLossCapability).IsAssignableFrom(typeof(X11Window)));
        Assert.True(typeof(IAdvancedWindowCapability).IsAssignableFrom(typeof(X11Window)));
        Assert.True(typeof(IWindowTitleBarThemeCapability).IsAssignableFrom(typeof(X11Window)));
        Assert.True(typeof(IOsDragDropCapability).IsAssignableFrom(typeof(X11Window)));
        Assert.True(typeof(IOsPopupHostCapability).IsAssignableFrom(typeof(X11Window)));

        // X11ImeHelper scales DIP caret bottom-left (X, Bottom) into physical XPoint with safe clamping
        X11Native.XPoint spotHiDpi = X11ImeHelper.ComputePhysicalSpotPoint(new MacRect(100f, 50f, 2f, 20f), 1.5f);
        Assert.Equal((short)150, spotHiDpi.x);
        Assert.Equal((short)105, spotHiDpi.y);

        X11Native.XPoint spotInvalid = X11ImeHelper.ComputePhysicalSpotPoint(new MacRect(float.NaN, -10f, 0f, -5f), 0f);
        Assert.Equal((short)0, spotInvalid.x);
        Assert.Equal((short)0, spotInvalid.y);
    }
}
