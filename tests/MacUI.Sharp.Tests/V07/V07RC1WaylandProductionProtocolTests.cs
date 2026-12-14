using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Primitives;
using Xunit;

namespace MacUI.Sharp.Tests.V07;

/// <summary>
/// Cross-platform deterministic tests for the <c>V0.7-RC1</c> Linux Native Wayland Production Protocol Stack.
/// Runs cleanly across all 5 target frameworks (<c>net48</c> and <c>net8.0</c>–<c>net11.0</c>) on both
/// Windows and headless Linux without requiring a live Wayland compositor or <c>libwayland-client.so.0</c>.
/// </summary>
public sealed class V07RC1WaylandProductionProtocolTests
{
    // -------------------------------------------------------------------------
    // 1. WaylandNative Protocol Descriptor Validation
    // -------------------------------------------------------------------------

    [Fact]
    public void WaylandNative_TryValidateAllProtocolInterfaces_ValidatesAllCoreAndExtensionDescriptors()
    {
        Assert.True(WaylandNative.SupportsInteractiveSurfaceProtocol);

        bool firstValid = WaylandNative.TryValidateAllProtocolInterfaces(out int firstCount);
        Assert.True(firstValid);
        Assert.True(firstCount >= 32);

        // Cached descriptor table must remain valid and deterministic across repeated calls.
        bool secondValid = WaylandNative.TryValidateAllProtocolInterfaces(out int secondCount);
        Assert.True(secondValid);
        Assert.Equal(firstCount, secondCount);
    }

    // -------------------------------------------------------------------------
    // 2. WaylandProtocolExtensions: Fractional Scale, Fixed-Point & Scroll
    // -------------------------------------------------------------------------

    [Fact]
    public void WaylandProtocolExtensions_FractionalScaleAndPhysicalDimension_ConvertClampAndRoundAwayFromZero()
    {
        Assert.Equal(1f, WaylandProtocolExtensions.FractionalScaleToFloat(0u));
        Assert.Equal(1f, WaylandProtocolExtensions.FractionalScaleToFloat(120u));
        Assert.Equal(1.25f, WaylandProtocolExtensions.FractionalScaleToFloat(150u));
        Assert.Equal(1.5f, WaylandProtocolExtensions.FractionalScaleToFloat(180u));
        Assert.Equal(1.75f, WaylandProtocolExtensions.FractionalScaleToFloat(210u));
        Assert.Equal(2f, WaylandProtocolExtensions.FractionalScaleToFloat(240u));
        Assert.Equal(0.5f, WaylandProtocolExtensions.FractionalScaleToFloat(30u));
        Assert.Equal(8f, WaylandProtocolExtensions.FractionalScaleToFloat(1200u));

        Assert.Equal(1000, WaylandProtocolExtensions.ComputePhysicalDimension(800, 1.25f));
        Assert.Equal(1202, WaylandProtocolExtensions.ComputePhysicalDimension(801, 1.5f));
        Assert.Equal(2, WaylandProtocolExtensions.ComputePhysicalDimension(0, 1.5f));
        Assert.Equal(1, WaylandProtocolExtensions.ComputePhysicalDimension(-50, 1f));
        Assert.Equal(500, WaylandProtocolExtensions.ComputePhysicalDimension(500, 0f));
        Assert.Equal(500, WaylandProtocolExtensions.ComputePhysicalDimension(500, float.NaN));
        Assert.Equal(500, WaylandProtocolExtensions.ComputePhysicalDimension(500, float.PositiveInfinity));
        Assert.Equal(800, WaylandProtocolExtensions.ComputePhysicalDimension(100, 12f));
    }

    [Fact]
    public void WaylandProtocolExtensions_WlFixedAndAxisScroll_RoundTripAndNormalizeAccurately()
    {
        Assert.Equal(0f, WaylandProtocolExtensions.WlFixedToFloat(0));
        Assert.Equal(1f, WaylandProtocolExtensions.WlFixedToFloat(256));
        Assert.Equal(-1.5f, WaylandProtocolExtensions.WlFixedToFloat(-384));

        int positiveFixed = WaylandProtocolExtensions.FloatToWlFixed(123.75f);
        Assert.Equal(31680, positiveFixed);
        Assert.Equal(123.75f, WaylandProtocolExtensions.WlFixedToFloat(positiveFixed));

        int negativeFixed = WaylandProtocolExtensions.FloatToWlFixed(-42.25f);
        Assert.Equal(-10816, negativeFixed);
        Assert.Equal(-42.25f, WaylandProtocolExtensions.WlFixedToFloat(negativeFixed));

        Assert.Equal(0, WaylandProtocolExtensions.FloatToWlFixed(float.NaN));
        Assert.Equal(int.MaxValue, WaylandProtocolExtensions.FloatToWlFixed(float.PositiveInfinity));
        Assert.Equal(int.MinValue, WaylandProtocolExtensions.FloatToWlFixed(float.NegativeInfinity));

        Assert.Equal(1f, WaylandProtocolExtensions.NormalizeAxisValue120(120));
        Assert.Equal(-1f, WaylandProtocolExtensions.NormalizeAxisValue120(-120));
        Assert.Equal(0.25f, WaylandProtocolExtensions.NormalizeAxisValue120(30));
        Assert.Equal(-0.5f, WaylandProtocolExtensions.NormalizeAxisValue120(-60));
        Assert.Equal(0f, WaylandProtocolExtensions.NormalizeAxisValue120(0));

        Assert.Equal(1f, WaylandProtocolExtensions.NormalizeAxisContinuous(15f));
        Assert.Equal(-2f, WaylandProtocolExtensions.NormalizeAxisContinuous(-30f));
        Assert.Equal(2f, WaylandProtocolExtensions.NormalizeAxisContinuous(20f, 10f));
        Assert.Equal(0f, WaylandProtocolExtensions.NormalizeAxisContinuous(float.NaN));
        Assert.Equal(0f, WaylandProtocolExtensions.NormalizeAxisContinuous(float.PositiveInfinity));
        Assert.Equal(2f, WaylandProtocolExtensions.NormalizeAxisContinuous(30f, 0f));
    }

    // -------------------------------------------------------------------------
    // 3. WaylandProtocolExtensions: Cursors, URI-List, UTF-8/UTF-16, Popups & Portal
    // -------------------------------------------------------------------------

    [Fact]
    public void WaylandProtocolExtensions_CursorMappings_CoverEveryMacCursorTypeWithValidFallbacks()
    {
        Assert.Equal(WaylandProtocolExtensions.WpCursorShapeDefault, WaylandProtocolExtensions.MapCursorToWpCursorShape(MacCursorType.Arrow));
        Assert.Equal(WaylandProtocolExtensions.WpCursorShapePointer, WaylandProtocolExtensions.MapCursorToWpCursorShape(MacCursorType.Hand));
        Assert.Equal(WaylandProtocolExtensions.WpCursorShapeText, WaylandProtocolExtensions.MapCursorToWpCursorShape(MacCursorType.IBeam));
        Assert.Equal(WaylandProtocolExtensions.WpCursorShapeEwResize, WaylandProtocolExtensions.MapCursorToWpCursorShape(MacCursorType.ResizeHorizontal));
        Assert.Equal(WaylandProtocolExtensions.WpCursorShapeNsResize, WaylandProtocolExtensions.MapCursorToWpCursorShape(MacCursorType.ResizeVertical));
        Assert.Equal(WaylandProtocolExtensions.WpCursorShapeNwseResize, WaylandProtocolExtensions.MapCursorToWpCursorShape(MacCursorType.ResizeNwSe));
        Assert.Equal(WaylandProtocolExtensions.WpCursorShapeNeswResize, WaylandProtocolExtensions.MapCursorToWpCursorShape(MacCursorType.ResizeNeSw));
        Assert.Equal(WaylandProtocolExtensions.WpCursorShapeDefault, WaylandProtocolExtensions.MapCursorToWpCursorShape((MacCursorType)999));

        MacCursorType[] allTypes =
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
        for (int i = 0; i < allTypes.Length; i++)
        {
            IReadOnlyList<string> names = WaylandProtocolExtensions.MapCursorToXCursorNames(allTypes[i]);
            Assert.NotEmpty(names);
            for (int j = 0; j < names.Count; j++)
                Assert.False(string.IsNullOrWhiteSpace(names[j]));

            Assert.True(primaryNames.Add(names[0]));
            string last = names[names.Count - 1];
            Assert.True(
                string.Equals(last, "left_ptr", StringComparison.Ordinal) ||
                string.Equals(last, "arrow", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void WaylandProtocolExtensions_UriListCodec_RoundTripsUtf8SpacesCjkAndFiltersInvalidUris()
    {
        Assert.Empty(WaylandProtocolExtensions.ParseUriListToLocalPaths(null));
        Assert.Empty(WaylandProtocolExtensions.ParseUriListToLocalPaths("   \r\n# comment\r\n"));

        const string incomingPayload =
            "# Wayland text/uri-list drop\r\n" +
            "\r\n" +
            "file:///home/user/My%20Document.txt\r\n" +
            "file://localhost/tmp/%E6%96%87%E6%A1%A3/%E6%B5%8B%E8%AF%95.md?v=1#section\r\n" +
            "file:///home/user/My%20Document.txt\r\n" +
            "https://example.com/ignored.txt\r\n" +
            "file://remote-host.invalid/share/ignored.bin\r\n";

        IReadOnlyList<string> parsed = WaylandProtocolExtensions.ParseUriListToLocalPaths(incomingPayload);
        Assert.Equal(2, parsed.Count);
        Assert.Equal("/home/user/My Document.txt", parsed[0]);
        Assert.Equal("/tmp/\u6587\u6863/\u6D4B\u8BD5.md", parsed[1]);

        string formatted = WaylandProtocolExtensions.FormatLocalPathsAsUriList(new[]
        {
            "/home/user/My Document.txt",
            "relative/ignored.txt",
            "   ",
            "/tmp/\u6587\u6863/\u6D4B\u8BD5.md",
            "/home/user/My Document.txt",
            "/bad/control\npath.txt"
        });

        Assert.Contains("file:///home/user/My%20Document.txt\r\n", formatted, StringComparison.Ordinal);
        Assert.Contains("file:///tmp/%E6%96%87%E6%A1%A3/%E6%B5%8B%E8%AF%95.md\r\n", formatted, StringComparison.Ordinal);

        IReadOnlyList<string> roundTripped = WaylandProtocolExtensions.ParseUriListToLocalPaths(formatted);
        Assert.Equal(parsed, roundTripped);
    }

    [Fact]
    public void WaylandProtocolExtensions_Utf16AndUtf8ByteOffset_HandlesAsciiMultiByteCjkAndSurrogates()
    {
        // "A" (1B, idx 0), "é" (2B, idx 1), "中" (3B, idx 2), "🚀" (4B, idx 3..4), "Z" (1B, idx 5) -> total 11 UTF-8 bytes
        const string sample = "A\u00E9\u4E2D\U0001F680Z";
        Assert.Equal(6, sample.Length);

        // Exact scalar boundary forward conversions
        Assert.Equal(0, WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(sample, 0));
        Assert.Equal(1, WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(sample, 1));
        Assert.Equal(3, WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(sample, 2));
        Assert.Equal(6, WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(sample, 3));
        // Mid-surrogate-pair UTF-16 index (4) snaps cleanly to the start of the emoji (byte 6)
        Assert.Equal(6, WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(sample, 4));
        Assert.Equal(10, WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(sample, 5));
        Assert.Equal(11, WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(sample, 6));

        // Exact scalar boundary inverse conversions
        Assert.Equal(0, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 0));
        Assert.Equal(1, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 1));
        Assert.Equal(2, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 3));
        Assert.Equal(3, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 6));
        Assert.Equal(5, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 10));
        Assert.Equal(6, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 11));

        // Mid-UTF-8 multi-byte offsets snap cleanly to the containing scalar's UTF-16 start index
        Assert.Equal(1, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 2));
        Assert.Equal(2, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 4));
        Assert.Equal(2, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 5));
        Assert.Equal(3, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 7));
        Assert.Equal(3, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 8));
        Assert.Equal(3, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 9));

        // Clamping and null/empty safety
        Assert.Equal(0, WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(sample, -5));
        Assert.Equal(11, WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(sample, 999));
        Assert.Equal(0, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, -5));
        Assert.Equal(6, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(sample, 999));
        Assert.Equal(0, WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(null, 3));
        Assert.Equal(0, WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(string.Empty, 3));
    }

    [Fact]
    public void WaylandProtocolExtensions_ClampedPopupRectAndPortalParentWindow_EnforceBoundsAndPrefixes()
    {
        var parent = new MacSize(800f, 600f);

        // Inside parent: unchanged
        MacRect inside = WaylandProtocolExtensions.ComputeClampedPopupRect(new MacRect(100f, 120f, 200f, 150f), parent);
        Assert.Equal(new MacRect(100f, 120f, 200f, 150f), inside);

        // Overflows right & bottom with room to flip
        MacRect flipped = WaylandProtocolExtensions.ComputeClampedPopupRect(new MacRect(650f, 500f, 200f, 150f), parent);
        Assert.Equal(450f, flipped.X);
        Assert.Equal(350f, flipped.Y);
        Assert.Equal(200f, flipped.Width);
        Assert.Equal(150f, flipped.Height);

        // Overflows right without room to flip -> slides flush against right edge
        MacRect slid = WaylandProtocolExtensions.ComputeClampedPopupRect(new MacRect(150f, 20f, 200f, 100f), new MacSize(300f, 300f));
        Assert.Equal(100f, slid.X);
        Assert.Equal(20f, slid.Y);

        // Oversized & negative coordinates -> resized and clamped to origin
        MacRect resized = WaylandProtocolExtensions.ComputeClampedPopupRect(new MacRect(-40f, -20f, 1200f, 900f), parent);
        Assert.Equal(0f, resized.X);
        Assert.Equal(0f, resized.Y);
        Assert.Equal(800f, resized.Width);
        Assert.Equal(600f, resized.Height);

        // Portal parent window formatting
        var owner = new IntPtr(0x004000AB);
        Assert.Equal(string.Empty, WaylandProtocolExtensions.FormatPortalParentWindow(IntPtr.Zero, true, false, _ => "abc"));
        Assert.Equal("wayland:export-123", WaylandProtocolExtensions.FormatPortalParentWindow(owner, true, false, _ => "  export-123  "));
        Assert.Equal("wayland:export-123", WaylandProtocolExtensions.FormatPortalParentWindow(owner, true, false, _ => "wayland:export-123"));
        Assert.Equal(string.Empty, WaylandProtocolExtensions.FormatPortalParentWindow(owner, true, false, _ => "   "));
        Assert.Equal("x11:4000ab", WaylandProtocolExtensions.FormatPortalParentWindow(owner, false, true));
        Assert.Equal(string.Empty, WaylandProtocolExtensions.FormatPortalParentWindow(owner, false, false));
    }

    // -------------------------------------------------------------------------
    // 4. WaylandOutputManager & WaylandScreenProvider
    // -------------------------------------------------------------------------

    [Fact]
    public void WaylandOutputManager_SimulatedOutputs_TracksSnapshotPrimaryRefreshRateScaleAndRemoval()
    {
        Assert.NotNull(WaylandOutputManager.Shared);

        using var manager = new WaylandOutputManager();
        int changedCount = 0;
        manager.OutputsChanged += () => changedCount++;

        // Empty defaults and offline extension guards
        Assert.Empty(manager.GetOutputsSnapshot());
        Assert.Null(manager.GetPrimaryOutput());
        Assert.Equal(60f, manager.GetHighestRefreshRateHz());
        Assert.Equal(1f, manager.GetMaxEffectiveScale());
        Assert.False(manager.HasFractionalScaleManager);
        Assert.False(manager.HasViewporter);
        Assert.Equal(IntPtr.Zero, manager.CreateFractionalScaleForSurface(IntPtr.Zero, _ => { }));
        Assert.Equal(IntPtr.Zero, manager.CreateViewportForSurface(IntPtr.Zero));

        // Register outputs in non-sorted global order
        var secondary = new WaylandOutputInfo(
            globalName: 12u,
            name: "HDMI-A-1",
            description: "Secondary 1080p",
            x: 3840,
            y: 0,
            physicalWidthPx: 1920,
            physicalHeightPx: 1080,
            integerScale: 1,
            fractionalScale: 0f,
            refreshRateHz: 60f,
            isPrimary: false);

        var primary = new WaylandOutputInfo(
            globalName: 5u,
            name: "DP-1",
            description: "Primary 4K HiDPI",
            x: 0,
            y: 0,
            physicalWidthPx: 3840,
            physicalHeightPx: 2160,
            integerScale: 2,
            fractionalScale: 1.5f,
            refreshRateHz: 144f,
            isPrimary: true);

        var fastDisplay = new WaylandOutputInfo(
            globalName: 20u,
            name: "DP-2",
            description: "Gaming 240Hz",
            x: 5760,
            y: 0,
            physicalWidthPx: 2560,
            physicalHeightPx: 1440,
            integerScale: 2,
            fractionalScale: 0f,
            refreshRateHz: 240f,
            isPrimary: false);

        manager.RegisterSimulatedOutput(secondary);
        manager.RegisterSimulatedOutput(primary);
        manager.RegisterSimulatedOutput(fastDisplay);

        Assert.Equal(3, changedCount);

        IReadOnlyList<WaylandOutputInfo> snapshot = manager.GetOutputsSnapshot();
        Assert.Equal(3, snapshot.Count);
        Assert.Equal(5u, snapshot[0].GlobalName);
        Assert.Equal(12u, snapshot[1].GlobalName);
        Assert.Equal(20u, snapshot[2].GlobalName);

        // FractionalScale overrides IntegerScale when > 0.01f
        Assert.Equal(1.5f, primary.EffectiveScale);
        Assert.Equal(2560f, primary.LogicalBounds.Width);
        Assert.Equal(1440f, primary.LogicalBounds.Height);
        Assert.Equal(2f, fastDisplay.EffectiveScale);

        WaylandOutputInfo? resolvedPrimary = manager.GetPrimaryOutput();
        Assert.NotNull(resolvedPrimary);
        Assert.Equal("DP-1", resolvedPrimary!.Name);
        Assert.Equal(240f, manager.GetHighestRefreshRateHz());
        Assert.Equal(2f, manager.GetMaxEffectiveScale());

        // Removing primary falls back to lowest-numbered remaining output
        manager.RemoveOutputGlobal(5u);
        Assert.Equal(4, changedCount);
        Assert.Equal(2, manager.GetOutputsSnapshot().Count);
        Assert.Equal(12u, manager.GetPrimaryOutput()!.GlobalName);

        // ClearOutputs resets all queries cleanly
        manager.ClearOutputs();
        Assert.Equal(5, changedCount);
        Assert.Empty(manager.GetOutputsSnapshot());
        Assert.Null(manager.GetPrimaryOutput());
        Assert.Equal(60f, manager.GetHighestRefreshRateHz());
        Assert.Equal(1f, manager.GetMaxEffectiveScale());
    }

    [Fact]
    public void WaylandScreenProvider_MultiMonitorDiscovery_MapsScreensPointsAndWindowOutputAssociations()
    {
        using var outputManager = new WaylandOutputManager();
        var provider = new WaylandScreenProvider(outputManager);
        IMacScreenProvider screenProvider = provider;

        Assert.False(provider.HasOutputs);
        Assert.Empty(screenProvider.GetAllScreens());
        Assert.Null(provider.GetPrimaryScreen());
        Assert.Null(screenProvider.GetScreenFromPoint(new MacPoint(100f, 100f)));
        Assert.Null(screenProvider.GetScreenFromWindow(new IntPtr(0x1001)));

        outputManager.RegisterSimulatedOutput(new WaylandOutputInfo(
            globalName: 10u,
            name: "DP-1",
            description: "Primary 4K",
            x: 0,
            y: 0,
            physicalWidthPx: 3840,
            physicalHeightPx: 2160,
            integerScale: 2,
            fractionalScale: 1.5f,
            refreshRateHz: 144f,
            isPrimary: true));

        outputManager.RegisterSimulatedOutput(new WaylandOutputInfo(
            globalName: 20u,
            name: "HDMI-A-1",
            description: "Secondary 1080p",
            x: 3840,
            y: 0,
            physicalWidthPx: 1920,
            physicalHeightPx: 1080,
            integerScale: 1,
            fractionalScale: 0f,
            refreshRateHz: 60f,
            isPrimary: false));

        Assert.True(provider.HasOutputs);

        IReadOnlyList<MacScreenInfo> screens = screenProvider.GetAllScreens();
        Assert.Equal(2, screens.Count);
        Assert.Equal("DP-1", screens[0].DeviceName);
        Assert.True(screens[0].IsPrimary);
        Assert.Equal(1.5f, screens[0].DpiScale);
        Assert.Equal(144, screens[0].RefreshRateHz);
        Assert.Equal(new MacRect(0f, 0f, 3840f, 2160f), screens[0].Bounds);
        Assert.Equal(new MacSize(2560f, 1440f), screens[0].LogicalSize);

        Assert.Equal("HDMI-A-1", screens[1].DeviceName);
        Assert.False(screens[1].IsPrimary);
        Assert.Equal(1f, screens[1].DpiScale);
        Assert.Equal(60, screens[1].RefreshRateHz);
        Assert.Equal(new MacRect(3840f, 0f, 1920f, 1080f), screens[1].Bounds);

        // Point-to-screen lookup (inside each monitor, nearest out-of-bounds, and NaN guard)
        Assert.Equal("DP-1", screenProvider.GetScreenFromPoint(new MacPoint(500f, 400f))!.DeviceName);
        Assert.Equal("HDMI-A-1", screenProvider.GetScreenFromPoint(new MacPoint(4000f, 500f))!.DeviceName);
        Assert.Equal("HDMI-A-1", screenProvider.GetScreenFromPoint(new MacPoint(6500f, 500f))!.DeviceName);
        Assert.Equal("DP-1", screenProvider.GetScreenFromPoint(new MacPoint(float.NaN, 100f))!.DeviceName);

        // Per-window wl_surface::enter association and disassociation
        var windowHandle = new IntPtr(0x2002);
        Assert.Equal("DP-1", screenProvider.GetScreenFromWindow(windowHandle)!.DeviceName);

        provider.AssociateWindowOutput(windowHandle, 20u);
        MacScreenInfo? associated = screenProvider.GetScreenFromWindow(windowHandle);
        Assert.NotNull(associated);
        Assert.Equal("HDMI-A-1", associated!.DeviceName);
        Assert.False(associated.IsPrimary);

        provider.DisassociateWindow(windowHandle);
        MacScreenInfo? afterDisassociate = screenProvider.GetScreenFromWindow(windowHandle);
        Assert.NotNull(afterDisassociate);
        Assert.Equal("DP-1", afterDisassociate!.DeviceName);
        Assert.True(afterDisassociate.IsPrimary);
    }

    [Fact]
    public void WaylandScreenProvider_WhenAssociatedOutputRemoved_FallsBackCleanlyToRemainingPrimary()
    {
        using var outputManager = new WaylandOutputManager();
        var provider = new WaylandScreenProvider(outputManager);

        outputManager.RegisterSimulatedOutput(new WaylandOutputInfo(
            globalName: 1u,
            name: "eDP-1",
            x: 0,
            y: 0,
            physicalWidthPx: 2560,
            physicalHeightPx: 1600,
            integerScale: 2,
            refreshRateHz: 120f,
            isPrimary: true));

        outputManager.RegisterSimulatedOutput(new WaylandOutputInfo(
            globalName: 2u,
            name: "DP-3",
            x: 2560,
            y: 0,
            physicalWidthPx: 1920,
            physicalHeightPx: 1080,
            integerScale: 1,
            refreshRateHz: 60f,
            isPrimary: false));

        var windowHandle = new IntPtr(0x3003);
        provider.AssociateWindowOutput(windowHandle, 2u);
        Assert.Equal("DP-3", provider.GetScreenFromWindow(windowHandle)!.DeviceName);

        // Unplugging associated monitor falls back to remaining primary without throwing
        outputManager.RemoveOutputGlobal(2u);
        MacScreenInfo onlyRemaining = Assert.Single(provider.GetAllScreens());
        Assert.Equal("eDP-1", onlyRemaining.DeviceName);
        Assert.Equal("eDP-1", provider.GetScreenFromWindow(windowHandle)!.DeviceName);

        // Unplugging last monitor reports empty state cleanly
        outputManager.RemoveOutputGlobal(1u);
        Assert.False(provider.HasOutputs);
        Assert.Empty(provider.GetAllScreens());
        Assert.Null(provider.GetScreenFromWindow(windowHandle));
    }

    // -------------------------------------------------------------------------
    // 5. WaylandKeyRepeatController
    // -------------------------------------------------------------------------

    [Fact]
    public void WaylandKeyRepeatController_DelayCadenceAndModifierUpdates_OperateDeterministically()
    {
        long nowMs = 1000L;
        var controller = new WaylandKeyRepeatController(() => nowMs);

        Assert.Equal(WaylandKeyRepeatController.DefaultRatePerSecond, controller.RatePerSecond);
        Assert.Equal(WaylandKeyRepeatController.DefaultDelayMs, controller.DelayMs);
        Assert.False(controller.IsRepeatingKeyActive);
        Assert.Equal(0u, controller.ActiveRawKeycode);
        Assert.Equal(int.MaxValue, controller.GetNextRepeatDelayMs());

        // Configure 25 Hz (40 ms period) and 300 ms initial delay
        controller.Configure(25, 300);
        controller.OnKeyPressed(rawKeycode: 30u, MacKey.A, "a", MacKeyModifiers.None);

        Assert.True(controller.IsRepeatingKeyActive);
        Assert.Equal(30u, controller.ActiveRawKeycode);
        Assert.Equal(300, controller.GetNextRepeatDelayMs());

        var emitted = new List<(MacKey Key, string? Text, MacKeyModifiers Modifiers)>();

        // Just before initial delay elapses: 0 repeats emitted
        nowMs = 1299L;
        Assert.Equal(1, controller.GetNextRepeatDelayMs());
        Assert.Equal(0, controller.Step((k, t, m) => emitted.Add((k, t, m))));
        Assert.Empty(emitted);

        // At exact initial delay: 1 repeat emitted
        nowMs = 1300L;
        Assert.Equal(0, controller.GetNextRepeatDelayMs());
        Assert.Equal(1, controller.Step((k, t, m) => emitted.Add((k, t, m))));
        Assert.Single(emitted);
        Assert.Equal((MacKey.A, "a", MacKeyModifiers.None), emitted[0]);
        Assert.Equal(40, controller.GetNextRepeatDelayMs());

        // Updating modifiers preserves repeat cadence and applies to subsequent repeats
        nowMs = 1310L;
        controller.UpdateModifiers(MacKeyModifiers.Shift);
        Assert.Equal(30, controller.GetNextRepeatDelayMs());

        nowMs = 1340L;
        Assert.Equal(1, controller.Step((k, t, m) => emitted.Add((k, t, m))));
        Assert.Equal(2, emitted.Count);
        Assert.Equal((MacKey.A, "a", MacKeyModifiers.Shift), emitted[1]);

        // Advancing 80 ms emits exactly 2 repeats
        nowMs = 1420L;
        Assert.Equal(2, controller.Step((k, t, m) => emitted.Add((k, t, m))));
        Assert.Equal(4, emitted.Count);
    }

    [Fact]
    public void WaylandKeyRepeatController_FractionalCadenceBurstCapReleaseAndCancel_BehaveSafely()
    {
        long nowMs = 1000L;
        var controller = new WaylandKeyRepeatController(() => nowMs);

        // Verify clamping bounds on Configure
        controller.Configure(-10, -5);
        Assert.Equal(0, controller.RatePerSecond);
        Assert.Equal(0, controller.DelayMs);

        controller.Configure(999, 99999);
        Assert.Equal(WaylandKeyRepeatController.MaxRatePerSecond, controller.RatePerSecond);
        Assert.Equal(WaylandKeyRepeatController.MaxDelayMs, controller.DelayMs);

        // Non-repeatable modifier evdev keycode (Left Shift = 42) is ignored
        controller.OnKeyPressed(rawKeycode: 42u, MacKey.Unknown, null, MacKeyModifiers.Shift);
        Assert.False(controller.IsRepeatingKeyActive);
        Assert.Equal(int.MaxValue, controller.GetNextRepeatDelayMs());

        // 30 Hz (33.333... ms period): verify sub-millisecond accumulation has zero drift over 1 second
        controller.Configure(30, 200);
        controller.OnKeyPressed(rawKeycode: 14u, MacKey.Backspace, null, MacKeyModifiers.None);

        int countInOneSecond = 0;
        for (int elapsed = 0; elapsed < 1000; elapsed += 10)
        {
            nowMs = 1200L + elapsed;
            countInOneSecond += controller.Step((_, _, _) => { });
        }

        Assert.Equal(30, countInOneSecond);

        // Next repeat falls cleanly on exact +1000 ms boundary
        nowMs = 2200L;
        Assert.Equal(1, controller.Step((_, _, _) => { }));

        // Simulated 10-second suspend: burst is capped and fast-forwarded so immediate re-step emits 0
        nowMs = 12200L;
        Assert.Equal(4, controller.Step((_, _, _) => { }, maxRepeatsPerStep: 4));
        Assert.Equal(0, controller.Step((_, _, _) => { }, maxRepeatsPerStep: 4));
        Assert.True(controller.GetNextRepeatDelayMs() > 0);

        // Releasing an unrelated keycode does not stop current repeat
        controller.OnKeyReleased(rawKeycode: 99u);
        Assert.True(controller.IsRepeatingKeyActive);

        // Releasing matching keycode stops repeat and restores idle int.MaxValue wake delay
        controller.OnKeyReleased(rawKeycode: 14u);
        Assert.False(controller.IsRepeatingKeyActive);
        Assert.Equal(int.MaxValue, controller.GetNextRepeatDelayMs());

        // CancelAll and Configure(rate: 0) both stop active repeat immediately
        controller.OnKeyPressed(rawKeycode: 14u, MacKey.Backspace, null, MacKeyModifiers.None);
        Assert.True(controller.IsRepeatingKeyActive);
        controller.CancelAll();
        Assert.False(controller.IsRepeatingKeyActive);

        controller.OnKeyPressed(rawKeycode: 14u, MacKey.Backspace, null, MacKeyModifiers.None);
        controller.Configure(0, 200);
        Assert.False(controller.IsRepeatingKeyActive);
        Assert.Equal(int.MaxValue, controller.GetNextRepeatDelayMs());
    }

    // -------------------------------------------------------------------------
    // 6. WaylandTextInputManager (zwp_text_input_v3)
    // -------------------------------------------------------------------------

    [Fact]
    public void WaylandTextInputManager_PreeditAndCommitSimulation_AppliesAtomicallyWithUtf16Offsets()
    {
        using var textInput = new WaylandTextInputManager();

        Assert.False(textInput.IsSupported);
        Assert.False(textInput.IsEnabled);
        Assert.Equal(string.Empty, textInput.ActivePreeditText);

        var eventOrder = new List<string>();
        var compositions = new List<MacImeCompositionEventArgs>();
        var commits = new List<MacTextInputEventArgs>();

        textInput.CompositionUpdated += args =>
        {
            eventOrder.Add(args.IsActive ? "preedit-active" : "preedit-end");
            compositions.Add(args);
        };
        textInput.TextCommitted += args =>
        {
            eventOrder.Add("commit");
            commits.Add(args);
        };

        // Preedit "你好🚀": UTF-8 offsets: "你"=0..3, "好"=3..6, "🚀"=6..10
        const string preedit = "\u4F60\u597D\U0001F680";
        textInput.SimulateProtocolEventsForTest(
            preeditUtf8: preedit,
            preeditCursorBeginUtf8: 3,
            preeditCursorEndUtf8: 10,
            commitUtf8: null,
            doneSerial: 1u);

        Assert.Equal(preedit, textInput.ActivePreeditText);
        Assert.Equal(1, textInput.ActivePreeditCursorBegin);
        Assert.Equal(4, textInput.ActivePreeditCursorEnd);
        Assert.Equal(1u, textInput.LastDoneSerial);

        MacImeCompositionEventArgs activeComp = Assert.Single(compositions);
        Assert.Equal(preedit, activeComp.CompositionText);
        Assert.Equal(4, activeComp.CursorIndex);
        Assert.True(activeComp.IsActive);
        Assert.False(activeComp.IsCommitted);
        Assert.Empty(commits);

        // Final commit on done must clear active preedit BEFORE emitting TextCommitted
        const string committed = "\u4F60\u597D\U0001F680\u4E16\u754C";
        textInput.SimulateProtocolEventsForTest(
            preeditUtf8: null,
            preeditCursorBeginUtf8: 0,
            preeditCursorEndUtf8: 0,
            commitUtf8: committed,
            doneSerial: 2u);

        Assert.Equal(string.Empty, textInput.ActivePreeditText);
        Assert.Equal(0, textInput.ActivePreeditCursorBegin);
        Assert.Equal(0, textInput.ActivePreeditCursorEnd);
        Assert.Equal(2u, textInput.LastDoneSerial);

        Assert.Equal(new[] { "preedit-active", "preedit-end", "commit" }, eventOrder);
        Assert.Equal(2, compositions.Count);
        Assert.False(compositions[1].IsActive);
        Assert.Equal(string.Empty, compositions[1].CompositionText);

        MacTextInputEventArgs commitArgs = Assert.Single(commits);
        Assert.Equal(committed, commitArgs.Text);
    }

    [Fact]
    public void WaylandTextInputManager_OfflineEnableSurroundingDeleteAndDisable_MaintainConsistentState()
    {
        using var textInput = new WaylandTextInputManager();

        var deletedRanges = new List<(int Before, int After)>();
        var compositions = new List<MacImeCompositionEventArgs>();
        textInput.DeleteSurroundingTextRequested += (before, after) => deletedRanges.Add((before, after));
        textInput.CompositionUpdated += args => compositions.Add(args);

        textInput.Enable(new MacRect(10f, 20f, 2f, 18f));
        Assert.True(textInput.IsEnabled);
        Assert.Equal(1u, textInput.CommitSerial);

        textInput.UpdateCaretRect(new MacRect(40f, 20f, 2f, 18f));
        Assert.Equal(2u, textInput.CommitSerial);

        textInput.UpdateSurroundingText("Hello \u4E16\u754C", cursorUtf16: 8, anchorUtf16: 6);
        Assert.Equal(3u, textInput.CommitSerial);

        textInput.SimulateDeleteSurroundingTextForTest(beforeLengthUtf8: 3, afterLengthUtf8: 6, doneSerial: 5u);
        Assert.Equal(5u, textInput.LastDoneSerial);
        Assert.Equal((3, 6), Assert.Single(deletedRanges));

        // Disabling while a preedit is active emits end composition and clears ActivePreeditText
        textInput.SimulateProtocolEventsForTest("\u62FC\u97F3", 0, 6, null, doneSerial: 6u);
        Assert.Equal("\u62FC\u97F3", textInput.ActivePreeditText);

        textInput.Disable();
        Assert.False(textInput.IsEnabled);
        Assert.Equal(string.Empty, textInput.ActivePreeditText);
        Assert.Equal(4u, textInput.CommitSerial);
        Assert.Equal(2, compositions.Count);
        Assert.False(compositions[1].IsActive);

        textInput.Dispose();
        textInput.Dispose();
    }

    // -------------------------------------------------------------------------
    // 7. WaylandClipboardAndDnd
    // -------------------------------------------------------------------------

    [Fact]
    public void WaylandClipboardAndDnd_OfflineSelfOwnershipClipboard_SupportsSetGetContainsAndClear()
    {
        using var clipboard = new WaylandClipboardAndDnd();
        IMacClipboard iface = clipboard;

        Assert.False(clipboard.IsProtocolConnected);
        Assert.False(iface.ContainsText());
        Assert.Null(iface.GetText());

        const string payload = "MacUI.Sharp Wayland \u526A\u8D34\u677F \U0001F680";
        iface.SetText(payload);
        Assert.True(iface.ContainsText());
        Assert.Equal(payload, iface.GetText());

        iface.SetText(string.Empty);
        Assert.False(iface.ContainsText());
        Assert.Equal(string.Empty, iface.GetText());

        iface.SetText("Second value");
        Assert.True(iface.ContainsText());

        iface.Clear();
        Assert.False(iface.ContainsText());
        Assert.Null(iface.GetText());

        // Idempotent disposal guards subsequent reads cleanly
        clipboard.Dispose();
        clipboard.Dispose();
        Assert.False(iface.ContainsText());
        Assert.Null(iface.GetText());
    }

    [Fact]
    public void WaylandClipboardAndDnd_SimulateFilesDropped_ParsesUriListAndRaisesFilesDropped()
    {
        using var dnd = new WaylandClipboardAndDnd();

        var drops = new List<(MacPoint Position, IReadOnlyList<string> Paths)>();
        dnd.FilesDropped += (pos, paths) => drops.Add((pos, paths));

        const string uriList =
            "# drop payload\r\n" +
            "file:///tmp/photo%201.png\r\n" +
            "file://localhost/home/%E6%96%87%E6%A1%A3.pdf\r\n" +
            "file:///tmp/photo%201.png\r\n" +
            "https://ignored.example/file.png\r\n";

        dnd.SimulateFilesDroppedForTest(new MacPoint(128f, 256f), uriList);

        var drop = Assert.Single(drops);
        Assert.Equal(new MacPoint(128f, 256f), drop.Position);
        Assert.Equal(2, drop.Paths.Count);
        Assert.Equal("/tmp/photo 1.png", drop.Paths[0]);
        Assert.Equal("/home/\u6587\u6863.pdf", drop.Paths[1]);

        // Payloads with no local file:// URIs must not fire FilesDropped
        dnd.SimulateFilesDroppedForTest(new MacPoint(10f, 10f), "# comment only\r\nhttps://example.com\r\n");
        Assert.Single(drops);
    }

    // -------------------------------------------------------------------------
    // 8. WaylandCursorManager
    // -------------------------------------------------------------------------

    [Fact]
    public void WaylandCursorManager_OfflineMode_TracksCurrentCursorAndReturnsFalseSafely()
    {
        using var cursorManager = new WaylandCursorManager();

        Assert.Equal(MacCursorType.Arrow, cursorManager.CurrentCursor);
        Assert.Equal("none", cursorManager.ActiveBackendName);

        Assert.False(cursorManager.ApplyCursor(MacCursorType.IBeam, pointerEnterSerial: 42u, dpiScale: 1.5f));
        Assert.Equal(MacCursorType.IBeam, cursorManager.CurrentCursor);
        Assert.Equal("none", cursorManager.ActiveBackendName);

        Assert.False(cursorManager.ApplyCursor(MacCursorType.ResizeNwSe, pointerEnterSerial: 0u, dpiScale: 2f));
        Assert.Equal(MacCursorType.ResizeNwSe, cursorManager.CurrentCursor);

        cursorManager.AttachPointer(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        cursorManager.DetachPointer();
        Assert.Equal("none", cursorManager.ActiveBackendName);

        // Disposal is idempotent and guards further mutations
        cursorManager.Dispose();
        cursorManager.Dispose();
        Assert.False(cursorManager.ApplyCursor(MacCursorType.Hand, pointerEnterSerial: 99u, dpiScale: 1f));
        Assert.Equal(MacCursorType.ResizeNwSe, cursorManager.CurrentCursor);
    }

    // -------------------------------------------------------------------------
    // 9. WaylandOsPopupWindow
    // -------------------------------------------------------------------------

    [Fact]
    public void WaylandOsPopupWindow_OfflineLifecycle_ClampsBoundsRendersHiDpiFrameAndDisposesCleanly()
    {
        using var popup = new WaylandOsPopupWindow(
            dipBoundsRelativeToOwner: new MacRect(720f, 520f, 200f, 160f),
            dpiScale: 1.5f,
            ownerViewportSize: new MacSize(800f, 600f));

        IOsPopupWindow popupInterface = popup;
        Assert.False(popup.IsLiveWaylandMode);
        Assert.False(popupInterface.IsVisible);

        // Flipped around anchor (720, 520) within 800x600 owner viewport per xdg_positioner FLIP_X|FLIP_Y semantics
        Assert.Equal(new MacRect(520f, 360f, 200f, 160f), popupInterface.BoundsRelativeToOwner);
        Assert.Equal(1.5f, popup.DpiScale);
        Assert.Equal(300, popup.PixelWidth);
        Assert.Equal(240, popup.PixelHeight);

        int renderCalls = 0;
        popupInterface.RenderFrame += (canvas, dipSize, _) =>
        {
            renderCalls++;
            canvas.DrawRect(
                new MacRect(0f, 0f, dipSize.Width, dipSize.Height),
                new MacSolidBrush(MacColor.FromArgb(255, 30, 120, 240)));
        };

        popupInterface.Show();
        Assert.True(popupInterface.IsVisible);
        Assert.True(renderCalls >= 1);
        Assert.True(popup.RenderedFrameCount >= 1);

        byte[] bgra = popup.CopyLastFrameBgra();
        Assert.Equal(300 * 240 * 4, bgra.Length);
        int centerPixelOffset = ((120 * 300) + 150) * 4;
        Assert.Equal((byte)255, bgra[centerPixelOffset + 3]);

        popupInterface.UpdateBounds(new MacRect(50f, 60f, 120f, 80f));
        Assert.Equal(new MacRect(50f, 60f, 120f, 80f), popupInterface.BoundsRelativeToOwner);
        Assert.Equal(180, popup.PixelWidth);
        Assert.Equal(120, popup.PixelHeight);

        popupInterface.Hide();
        Assert.False(popupInterface.IsVisible);

        popup.Dispose();
        popup.Dispose();
        Assert.True(popup.IsDisposed);
    }

    // -------------------------------------------------------------------------
    // 10. WaylandForeignExporter & LinuxFileDialogProvider Portal Parenting
    // -------------------------------------------------------------------------

    [Fact]
    public void WaylandForeignExporter_OfflineInstanceAndStaticRegistry_ResolveAndCleanupHandles()
    {
        using var exporter = new WaylandForeignExporter();
        Assert.False(exporter.IsBound);
        Assert.Null(exporter.ExportedHandle);
        Assert.Null(exporter.PortalParentWindow);
        Assert.False(exporter.TryExportToplevel(IntPtr.Zero, IntPtr.Zero));

        // Zero handle is always ignored safely
        WaylandForeignExporter.RegisterExportedHandle(IntPtr.Zero, "ignored-handle");
        Assert.Null(WaylandForeignExporter.TryResolveExportedHandle(IntPtr.Zero));
        Assert.Null(WaylandForeignExporter.TryResolvePortalParentWindow(IntPtr.Zero));

        var surfaceHandle = new IntPtr(0x004A1B2C);
        try
        {
            WaylandForeignExporter.RegisterExportedHandle(surfaceHandle, "  wl-export-v07rc1\r\n ");
            Assert.Equal("wl-export-v07rc1", WaylandForeignExporter.TryResolveExportedHandle(surfaceHandle));
            Assert.Equal("wayland:wl-export-v07rc1", WaylandForeignExporter.TryResolvePortalParentWindow(surfaceHandle));
            Assert.Equal("wayland:wl-export-v07rc1", LinuxFileDialogProvider.ResolvePortalParentWindow(surfaceHandle));

            WaylandForeignExporter.UnregisterExportedHandle(surfaceHandle);
            Assert.Null(WaylandForeignExporter.TryResolveExportedHandle(surfaceHandle));
            Assert.Null(WaylandForeignExporter.TryResolvePortalParentWindow(surfaceHandle));
        }
        finally
        {
            WaylandForeignExporter.UnregisterExportedHandle(surfaceHandle);
        }
    }

    [Fact]
    public void LinuxFileDialogProvider_ResolvePortalParentWindow_ClassifiesWaylandX11AndXWaylandSafely()
    {
        Assert.Equal(string.Empty, LinuxFileDialogProvider.ResolvePortalParentWindow(IntPtr.Zero));

        var validXidHandle = new IntPtr(0x004A1B2C);

        // Known Wayland window with exported handle -> "wayland:<handle>"
        string waylandWithExport = LinuxFileDialogProvider.ResolvePortalParentWindow(
            ownerHandle: validXidHandle,
            isKnownX11Window: false,
            isKnownWaylandWindow: true,
            displayEnv: ":0",
            waylandDisplayEnv: "wayland-0",
            xdgSessionTypeEnv: "wayland",
            waylandHandleResolver: _ => "handle-99");
        Assert.Equal("wayland:handle-99", waylandWithExport);

        // Known Wayland window without zxdg_exporter_v2 support -> empty (never misclassified as x11:)
        string waylandWithoutExport = LinuxFileDialogProvider.ResolvePortalParentWindow(
            ownerHandle: validXidHandle,
            isKnownX11Window: false,
            isKnownWaylandWindow: true,
            displayEnv: ":0",
            waylandDisplayEnv: "wayland-0",
            xdgSessionTypeEnv: "wayland",
            waylandHandleResolver: _ => null);
        Assert.Equal(string.Empty, waylandWithoutExport);

        // Unverified handle inside Wayland session with XWayland DISPLAY set -> empty
        string unverifiedUnderWayland = LinuxFileDialogProvider.ResolvePortalParentWindow(
            ownerHandle: validXidHandle,
            isKnownX11Window: false,
            isKnownWaylandWindow: false,
            displayEnv: ":0",
            waylandDisplayEnv: "wayland-0",
            xdgSessionTypeEnv: "wayland",
            waylandHandleResolver: _ => null);
        Assert.Equal(string.Empty, unverifiedUnderWayland);

        // Known X11 window -> "x11:<hex>"
        string knownX11 = LinuxFileDialogProvider.ResolvePortalParentWindow(
            ownerHandle: validXidHandle,
            isKnownX11Window: true,
            isKnownWaylandWindow: false,
            displayEnv: ":0",
            waylandDisplayEnv: null,
            xdgSessionTypeEnv: "x11",
            waylandHandleResolver: _ => null);
        Assert.Equal("x11:4a1b2c", knownX11);

        // Pure X11 session without Wayland env and valid 32-bit XID -> "x11:<hex>"
        string pureX11 = LinuxFileDialogProvider.ResolvePortalParentWindow(
            ownerHandle: validXidHandle,
            isKnownX11Window: false,
            isKnownWaylandWindow: false,
            displayEnv: ":0",
            waylandDisplayEnv: null,
            xdgSessionTypeEnv: "x11",
            waylandHandleResolver: _ => null);
        Assert.Equal("x11:4a1b2c", pureX11);
    }

    // -------------------------------------------------------------------------
    // 11. WaylandWindow Offline Capabilities
    // -------------------------------------------------------------------------

    [Fact]
    public void WaylandWindow_OfflineCapabilities_ExposePointerCaptureLossImeCompositionAndOsPopupHost()
    {
        using var window = new WaylandWindow(new MacWindowOptions
        {
            Title = "V0.7-RC1 Wayland Capabilities",
            Width = 640,
            Height = 400
        });

        IPlatformWindow platformWindow = window;
        IPointerCaptureLossCapability captureLoss = Assert.IsAssignableFrom<IPointerCaptureLossCapability>(platformWindow);
        IImeCompositionCapability imeComposition = Assert.IsAssignableFrom<IImeCompositionCapability>(platformWindow);
        IImeCompositionRefreshCapability imeRefresh = Assert.IsAssignableFrom<IImeCompositionRefreshCapability>(platformWindow);
        IOsPopupHostCapability popupHost = Assert.IsAssignableFrom<IOsPopupHostCapability>(platformWindow);

        int captureLossCount = 0;
        Action onCaptureLost = () => captureLossCount++;
        captureLoss.PointerCaptureLost += onCaptureLost;
        captureLoss.PointerCaptureLost -= onCaptureLost;
        Assert.Equal(0, captureLossCount);

        bool inlineSupported = true;
        imeComposition.SupportsInlineImeCompositionProvider = () => inlineSupported;
        Assert.NotNull(imeComposition.SupportsInlineImeCompositionProvider);
        Assert.True(imeComposition.SupportsInlineImeCompositionProvider!());

        window.SetImeCaretRect(new MacRect(24f, 48f, 2f, 20f));
        imeRefresh.RefreshImeCompositionMode();
        inlineSupported = false;
        imeRefresh.RefreshImeCompositionMode();
        window.SetImeCaretRect(MacRect.Empty);

        window.SetCursor(MacCursorType.Hand);
        window.SetCursor(MacCursorType.Arrow);

        if (!window.IsConnected)
        {
            Assert.False(popupHost.SupportsOsTopLevelPopups);
            Assert.Null(popupHost.CreateOsPopup(new MacRect(16f, 16f, 180f, 120f)));
        }
        else if (popupHost.SupportsOsTopLevelPopups)
        {
            using IOsPopupWindow? popup = popupHost.CreateOsPopup(new MacRect(16f, 16f, 180f, 120f));
            Assert.NotNull(popup);
        }
    }
}
