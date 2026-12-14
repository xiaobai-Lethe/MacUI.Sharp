using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.V07;

/// <summary>
/// Cross-platform deterministic tests for <c>V0.7-RC2</c> Windows (Win32) Native Polish &amp; Self-Healing Graphics.
/// Runs cleanly across all 5 target frameworks (<c>net48</c> and <c>net8.0</c>–<c>net11.0</c>) on both
/// Windows and headless Linux CI runners without opening live HWNDs or requiring an interactive desktop session.
/// </summary>
public sealed class V07RC2Win32NativePolishTests
{
    // -------------------------------------------------------------------------
    // 1. Windows 11 Snap Layouts & Custom Chrome Hit-Testing
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWindowRoot_HitTestWindowChrome_ReturnsMaximizeButtonOnGreenTrafficLightWhenAllowed()
    {
        Assert.Equal(10, (int)MacHitTestResult.MaximizeButton);

        MacWindowRoot root = CreateArrangedWindowRoot(800f, 600f);
        Assert.True(root.EnableSnapLayoutHitTest);
        Assert.True(root.Resizable);
        Assert.True(root.CanMaximize);

        MacPoint redCenter = GetTrafficLightCenter(root, buttonIndex: 0);
        MacPoint yellowCenter = GetTrafficLightCenter(root, buttonIndex: 1);
        MacPoint greenCenter = GetTrafficLightCenter(root, buttonIndex: 2);

        // Green zoom traffic light resolves to MaximizeButton (HTMAXBUTTON) for Win11 Snap Layouts
        Assert.Equal(MacHitTestResult.MaximizeButton, root.HitTestWindowChrome(greenCenter));

        // Red close and yellow minimize buttons remain Client (never MaximizeButton or Caption)
        Assert.Equal(MacHitTestResult.Client, root.HitTestWindowChrome(redCenter));
        Assert.Equal(MacHitTestResult.Client, root.HitTestWindowChrome(yellowCenter));

        // Empty titlebar chrome resolves to Caption, edges to Resize*, interior body to Client
        Assert.Equal(MacHitTestResult.Caption, root.HitTestWindowChrome(new MacPoint(400f, 26f)));
        Assert.Equal(MacHitTestResult.ResizeLeft, root.HitTestWindowChrome(new MacPoint(1f, 300f)));
        Assert.Equal(MacHitTestResult.ResizeTopLeft, root.HitTestWindowChrome(new MacPoint(2f, 2f)));
        Assert.Equal(MacHitTestResult.ResizeBottomRight, root.HitTestWindowChrome(new MacPoint(799f, 599f)));
        Assert.Equal(MacHitTestResult.Client, root.HitTestWindowChrome(new MacPoint(400f, 300f)));

        // Non-finite coordinates fall back safely to Client
        Assert.Equal(MacHitTestResult.Client, root.HitTestWindowChrome(new MacPoint(float.NaN, 26f)));
        Assert.Equal(MacHitTestResult.Client, root.HitTestWindowChrome(new MacPoint(64f, float.PositiveInfinity)));
    }

    [Fact]
    public void MacWindowRoot_HitTestWindowChrome_ReturnsClientWhenSnapLayoutOrCanMaximizeOrResizableDisabled()
    {
        MacWindowRoot root = CreateArrangedWindowRoot(800f, 600f);
        root.EnableOverlayAnimations = false;
        MacPoint greenCenter = GetTrafficLightCenter(root, buttonIndex: 2);

        Assert.Equal(MacHitTestResult.MaximizeButton, root.HitTestWindowChrome(greenCenter));

        // OS non-client hover illuminates traffic-light glyphs and clears when Snap Layouts disabled
        root.SetOsMaximizeButtonHover(true);
        Assert.True(root.IsZoomButtonHoveredFromOs);
        Assert.True(root.TitleBar.TrafficLights.IsHovered);

        root.EnableSnapLayoutHitTest = false;
        Assert.Equal(MacHitTestResult.Client, root.HitTestWindowChrome(greenCenter));
        Assert.False(root.IsZoomButtonHoveredFromOs);

        // Re-enable Snap Layouts -> MaximizeButton restored
        root.EnableSnapLayoutHitTest = true;
        Assert.Equal(MacHitTestResult.MaximizeButton, root.HitTestWindowChrome(greenCenter));

        // Disabling CanMaximize blocks MaximizeButton hit-testing
        root.CanMaximize = false;
        Assert.Equal(MacHitTestResult.Client, root.HitTestWindowChrome(greenCenter));
        root.CanMaximize = true;
        Assert.Equal(MacHitTestResult.MaximizeButton, root.HitTestWindowChrome(greenCenter));

        // Disabling Resizable blocks both MaximizeButton and edge resize borders
        root.Resizable = false;
        Assert.Equal(MacHitTestResult.Client, root.HitTestWindowChrome(greenCenter));
        Assert.Equal(MacHitTestResult.Client, root.HitTestWindowChrome(new MacPoint(1f, 300f)));
        root.Resizable = true;
        Assert.Equal(MacHitTestResult.MaximizeButton, root.HitTestWindowChrome(greenCenter));

        // Active modal overlay blocks MaximizeButton and Caption hit-testing until dismissed
        root.ShowOverlay(new MacBorder());
        Assert.Equal(MacHitTestResult.Client, root.HitTestWindowChrome(greenCenter));
        Assert.Equal(MacHitTestResult.Client, root.HitTestWindowChrome(new MacPoint(400f, 26f)));

        root.DismissOverlay();
        Assert.Equal(MacHitTestResult.MaximizeButton, root.HitTestWindowChrome(greenCenter));
    }

    // -------------------------------------------------------------------------
    // 2. Window Size Constraints & Attention Capabilities
    // -------------------------------------------------------------------------

    [Fact]
    public void WindowOptionsAndCapabilities_MaxSizeFlashModeAndWin32Contracts_AreWellDefined()
    {
        var options = new MacWindowOptions();
        Assert.Equal(0, options.MaxWidth);
        Assert.Equal(0, options.MaxHeight);

        options.MaxWidth = 1600;
        options.MaxHeight = 960;
        Assert.Equal(1600, options.MaxWidth);
        Assert.Equal(960, options.MaxHeight);

        Assert.Equal(0, (int)MacWindowFlashMode.Stop);
        Assert.Equal(1, (int)MacWindowFlashMode.Caption);
        Assert.Equal(2, (int)MacWindowFlashMode.Tray);
        Assert.Equal(3, (int)MacWindowFlashMode.All);
        Assert.Equal(4, (int)MacWindowFlashMode.UntilForeground);

        // Verify Win32Window statically exposes both V0.7-RC2 capabilities without creating an HWND
        Assert.True(typeof(IWindowAttentionCapability).IsAssignableFrom(typeof(Win32Window)));
        Assert.True(typeof(IWindowSizeConstraintsCapability).IsAssignableFrom(typeof(Win32Window)));

        // Verify capability contracts and default parameter semantics via lightweight fake
        var cap = new FakeWindowCapabilities();
        IWindowSizeConstraintsCapability sizeCap = cap;
        IWindowAttentionCapability attentionCap = cap;

        sizeCap.MaxWidth = 1440;
        sizeCap.MaxHeight = 900;
        Assert.Equal(1440, sizeCap.MaxWidth);
        Assert.Equal(900, sizeCap.MaxHeight);

        attentionCap.FlashWindow();
        Assert.Equal(MacWindowFlashMode.UntilForeground, cap.LastFlashMode);
        Assert.Equal(3, cap.LastFlashCount);

        attentionCap.FlashWindow(MacWindowFlashMode.Stop, 0);
        Assert.Equal(MacWindowFlashMode.Stop, cap.LastFlashMode);
        Assert.Equal(0, cap.LastFlashCount);

        attentionCap.SetTaskbarOverlayIcon(null, "Clear badge");
        Assert.Null(cap.LastOverlayIcon);
        Assert.Equal("Clear badge", cap.LastOverlayDescription);
    }

    // -------------------------------------------------------------------------
    // 3. Rich CJK IME Composition Clauses
    // -------------------------------------------------------------------------

    [Fact]
    public void ParseImeCompositionClauses_MultiClauseCjkComposition_MapsConvertedTargetAndInputSpans()
    {
        // "東京天気よ" (5 UTF-16 chars): [0..2) Converted, [2..4) TargetConverted, [4..5) Input
        const string composition = "\u6771\u4EAC\u5929\u6C17\u3088";
        byte[] compAttr =
        {
            Win32Native.ATTR_CONVERTED,
            Win32Native.ATTR_CONVERTED,
            Win32Native.ATTR_TARGET_CONVERTED,
            Win32Native.ATTR_TARGET_CONVERTED,
            Win32Native.ATTR_INPUT
        };
        int[] compClause = { 0, 2, 4, 5 };

        IReadOnlyList<MacImeClauseSpan> spans = Win32Window.ParseImeCompositionClauses(composition, compAttr, compClause);
        Assert.Equal(3, spans.Count);
        Assert.Equal(new MacImeClauseSpan(0, 2, MacImeClauseAttribute.Converted), spans[0]);
        Assert.Equal(new MacImeClauseSpan(2, 2, MacImeClauseAttribute.TargetConverted), spans[1]);
        Assert.Equal(new MacImeClauseSpan(4, 1, MacImeClauseAttribute.Input), spans[2]);

        // Win32ImeHelper wrapper produces identical clause spans
        IReadOnlyList<MacImeClauseSpan> helperSpans = Win32ImeHelper.ParseImeCompositionClauses(composition, compAttr, compClause);
        Assert.Equal(spans, helperSpans);

        // Event payload default Clauses is empty and init initializer carries parsed spans
        var defaultArgs = new MacImeCompositionEventArgs(composition, cursorIndex: 4);
        Assert.Empty(defaultArgs.Clauses);

        var richArgs = new MacImeCompositionEventArgs(composition, cursorIndex: 4, isActive: true, isCommitted: false)
        {
            Clauses = spans
        };
        Assert.Equal(3, richArgs.Clauses.Count);
        Assert.Equal(MacImeClauseAttribute.TargetConverted, richArgs.Clauses[1].Attribute);

        // Mixed TargetNotConverted + InputError attributes inside a single clause split cleanly into runs
        byte[] mixedAttr =
        {
            Win32Native.ATTR_CONVERTED,
            Win32Native.ATTR_TARGET_NOTCONVERTED,
            Win32Native.ATTR_TARGET_NOTCONVERTED,
            Win32Native.ATTR_INPUT_ERROR
        };
        IReadOnlyList<MacImeClauseSpan> mixedSpans = Win32Window.ParseImeCompositionClauses(
            "\u4E2D\u6587\u8F93\u5165",
            mixedAttr,
            new[] { 0, 4 });

        Assert.Equal(3, mixedSpans.Count);
        Assert.Equal(new MacImeClauseSpan(0, 1, MacImeClauseAttribute.Converted), mixedSpans[0]);
        Assert.Equal(new MacImeClauseSpan(1, 2, MacImeClauseAttribute.TargetNotConverted), mixedSpans[1]);
        Assert.Equal(new MacImeClauseSpan(3, 1, MacImeClauseAttribute.InputError), mixedSpans[2]);
    }

    [Fact]
    public void ParseImeCompositionClauses_NullEmptyAttributesAndOutOfBoundsOffsets_ClampSafelyWithoutThrowing()
    {
        // Empty text or both arrays missing -> empty
        Assert.Empty(Win32Window.ParseImeCompositionClauses(string.Empty, new byte[] { Win32Native.ATTR_INPUT }, new[] { 0, 1 }));
        Assert.Empty(Win32Window.ParseImeCompositionClauses("\u4F60\u597D", null, null));
        Assert.Empty(Win32Window.ParseImeCompositionClauses("\u4F60\u597D", Array.Empty<byte>(), new[] { 0 }));

        // Valid clause boundaries with null / empty attributes default every span to Input
        const string fiveChars = "\u4F60\u597D\u4E16\u754C\u5440";
        IReadOnlyList<MacImeClauseSpan> nullAttrSpans = Win32Window.ParseImeCompositionClauses(
            fiveChars,
            compAttr: null,
            compClause: new[] { 0, 2, 5 });
        Assert.Equal(2, nullAttrSpans.Count);
        Assert.Equal(new MacImeClauseSpan(0, 2, MacImeClauseAttribute.Input), nullAttrSpans[0]);
        Assert.Equal(new MacImeClauseSpan(2, 3, MacImeClauseAttribute.Input), nullAttrSpans[1]);

        IReadOnlyList<MacImeClauseSpan> emptyAttrSpans = Win32Window.ParseImeCompositionClauses(
            fiveChars,
            compAttr: Array.Empty<byte>(),
            compClause: new[] { 0, 3, 5 });
        Assert.Equal(2, emptyAttrSpans.Count);
        Assert.Equal(new MacImeClauseSpan(0, 3, MacImeClauseAttribute.Input), emptyAttrSpans[0]);
        Assert.Equal(new MacImeClauseSpan(3, 2, MacImeClauseAttribute.Input), emptyAttrSpans[1]);

        // Out-of-bounds, negative, non-monotonic clause offsets + short/unknown attribute array
        byte[] shortAttr = { Win32Native.ATTR_TARGET_CONVERTED, 0xFE };
        IReadOnlyList<MacImeClauseSpan> clamped = Win32Window.ParseImeCompositionClauses(
            fiveChars,
            shortAttr,
            new[] { -10, 2, 1, 999 });

        Assert.NotEmpty(clamped);
        Assert.Equal(0, clamped[0].StartIndex);
        Assert.Equal(MacImeClauseAttribute.TargetConverted, clamped[0].Attribute);

        int expectedCursor = 0;
        for (int i = 0; i < clamped.Count; i++)
        {
            MacImeClauseSpan span = clamped[i];
            Assert.True(span.StartIndex >= 0);
            Assert.True(span.Length > 0);
            Assert.Equal(expectedCursor, span.StartIndex);
            expectedCursor += span.Length;
        }
        Assert.Equal(fiveChars.Length, expectedCursor);

        // Short clause array ending early still appends trailing uncovered characters
        IReadOnlyList<MacImeClauseSpan> trailingCovered = Win32Window.ParseImeCompositionClauses(
            fiveChars,
            new byte[]
            {
                Win32Native.ATTR_CONVERTED,
                Win32Native.ATTR_CONVERTED,
                Win32Native.ATTR_INPUT,
                Win32Native.ATTR_INPUT,
                Win32Native.ATTR_INPUT
            },
            new[] { 0, 2 });

        Assert.Equal(2, trailingCovered.Count);
        Assert.Equal(new MacImeClauseSpan(0, 2, MacImeClauseAttribute.Converted), trailingCovered[0]);
        Assert.Equal(new MacImeClauseSpan(2, 3, MacImeClauseAttribute.Input), trailingCovered[1]);

        // Attributes only (no clauses) still groups contiguous attribute runs cleanly
        IReadOnlyList<MacImeClauseSpan> attrsOnly = Win32Window.ParseImeCompositionClauses(
            "\u62FC\u97F3\u8BCD",
            new byte[] { Win32Native.ATTR_CONVERTED, Win32Native.ATTR_TARGET_CONVERTED, Win32Native.ATTR_TARGET_CONVERTED },
            compClause: null);
        Assert.Equal(2, attrsOnly.Count);
        Assert.Equal(new MacImeClauseSpan(0, 1, MacImeClauseAttribute.Converted), attrsOnly[0]);
        Assert.Equal(new MacImeClauseSpan(1, 2, MacImeClauseAttribute.TargetConverted), attrsOnly[1]);
    }

    // -------------------------------------------------------------------------
    // 4. Precision Touchpad & Discrete Mouse Wheel Scrolling
    // -------------------------------------------------------------------------

    [Fact]
    public void ComputeWin32WheelScroll_DiscreteMouseTicksAndSystemLines_ScaleAccurately()
    {
        var zero = Win32Window.ComputeWin32WheelScroll(0, 3, isHorizontal: false);
        Assert.Equal(0f, zero.ScaledDelta);
        Assert.False(zero.IsPrecisionTouchpad);

        // Standard 3-line Windows default setting
        var up = Win32Window.ComputeWin32WheelScroll(120, 3, isHorizontal: false);
        Assert.Equal(1f, up.ScaledDelta);
        Assert.False(up.IsPrecisionTouchpad);

        var down = Win32Window.ComputeWin32WheelScroll(-120, 3, isHorizontal: false);
        Assert.Equal(-1f, down.ScaledDelta);
        Assert.False(down.IsPrecisionTouchpad);

        var doubleTick = Win32Window.ComputeWin32WheelScroll(240, 3, isHorizontal: false);
        Assert.Equal(2f, doubleTick.ScaledDelta);
        Assert.False(doubleTick.IsPrecisionTouchpad);

        // 6-line Windows wheel setting doubles discrete scroll step
        var sixLinesUp = Win32Window.ComputeWin32WheelScroll(120, 6, isHorizontal: false);
        Assert.Equal(2f, sixLinesUp.ScaledDelta);
        Assert.False(sixLinesUp.IsPrecisionTouchpad);

        var sixLinesDown = Win32Window.ComputeWin32WheelScroll(-120, 6, isHorizontal: false);
        Assert.Equal(-2f, sixLinesDown.ScaledDelta);
        Assert.False(sixLinesDown.IsPrecisionTouchpad);

        // 1-line setting scales to 1/3
        var oneLine = Win32Window.ComputeWin32WheelScroll(120, 1, isHorizontal: false);
        Assert.Equal(1.0 / 3.0, oneLine.ScaledDelta, precision: 5);
        Assert.False(oneLine.IsPrecisionTouchpad);

        // WHEEL_PAGESCROLL (-1 / 0xFFFFFFFF) maps to 12 equivalent lines (4x default)
        var pageScroll = Win32Window.ComputeWin32WheelScroll(120, unchecked((int)0xFFFFFFFFu), isHorizontal: false);
        Assert.Equal(4f, pageScroll.ScaledDelta);
        Assert.False(pageScroll.IsPrecisionTouchpad);

        // Non-positive falls back to 3 lines; excessive values clamp to 100 lines
        Assert.Equal(1f, Win32Window.ComputeWin32WheelScroll(120, 0, isHorizontal: false).ScaledDelta);
        Assert.Equal(1f, Win32Window.ComputeWin32WheelScroll(120, -5, isHorizontal: false).ScaledDelta);
        Assert.Equal(100.0 / 3.0, Win32Window.ComputeWin32WheelScroll(120, 500, isHorizontal: false).ScaledDelta, precision: 4);
    }

    [Fact]
    public void ComputeWin32WheelScroll_PrecisionTouchpadSub120AndHorizontalInversion_WorkDeterministically()
    {
        // Sub-120 Precision Touchpad deltas report IsPrecisionTouchpad=true and scale linearly without line multiplier
        var p15 = Win32Window.ComputeWin32WheelScroll(15, 3, isHorizontal: false);
        Assert.Equal(0.125f, p15.ScaledDelta);
        Assert.True(p15.IsPrecisionTouchpad);

        var p15WithSixLines = Win32Window.ComputeWin32WheelScroll(15, 6, isHorizontal: false);
        Assert.Equal(0.125f, p15WithSixLines.ScaledDelta);
        Assert.True(p15WithSixLines.IsPrecisionTouchpad);

        var pNeg30 = Win32Window.ComputeWin32WheelScroll(-30, 3, isHorizontal: false);
        Assert.Equal(-0.25f, pNeg30.ScaledDelta);
        Assert.True(pNeg30.IsPrecisionTouchpad);

        var p45 = Win32Window.ComputeWin32WheelScroll(45, 6, isHorizontal: false);
        Assert.Equal(0.375f, p45.ScaledDelta);
        Assert.True(p45.IsPrecisionTouchpad);

        // Non-multiple above 120 also retains precision touchpad classification
        var p135 = Win32Window.ComputeWin32WheelScroll(135, 3, isHorizontal: false);
        Assert.Equal(1.125f, p135.ScaledDelta);
        Assert.True(p135.IsPrecisionTouchpad);

        // Horizontal WM_MOUSEHWHEEL inverts sign to match MacUI.Sharp horizontal scroll convention
        var hDiscreteRight = Win32Window.ComputeWin32WheelScroll(120, 3, isHorizontal: true);
        Assert.Equal(-1f, hDiscreteRight.ScaledDelta);
        Assert.False(hDiscreteRight.IsPrecisionTouchpad);

        var hDiscreteLeftSixLines = Win32Window.ComputeWin32WheelScroll(-120, 6, isHorizontal: true);
        Assert.Equal(2f, hDiscreteLeftSixLines.ScaledDelta);
        Assert.False(hDiscreteLeftSixLines.IsPrecisionTouchpad);

        var hTouchpadRight = Win32Window.ComputeWin32WheelScroll(30, 3, isHorizontal: true);
        Assert.Equal(-0.25f, hTouchpadRight.ScaledDelta);
        Assert.True(hTouchpadRight.IsPrecisionTouchpad);

        var hTouchpadLeft = Win32Window.ComputeWin32WheelScroll(-45, 6, isHorizontal: true);
        Assert.Equal(0.375f, hTouchpadLeft.ScaledDelta);
        Assert.True(hTouchpadLeft.IsPrecisionTouchpad);
    }

    // -------------------------------------------------------------------------
    // 5. Self-Healing Graphics Recovery & Software DIB Fallback
    // -------------------------------------------------------------------------

    [Fact]
    public void Win32AngleEglPresenter_IsRecoverableEglError_ClassifiesContextAndSurfaceLossCodes()
    {
        const int eglSuccess = 0x3000;
        const int eglNotInitialized = 0x3001;
        const int eglBadAccess = 0x3002;
        const int eglBadAlloc = 0x3003;
        const int eglBadContext = 0x3006;
        const int eglBadDisplay = 0x3008;
        const int eglBadNativeWindow = 0x300B;
        const int eglBadSurface = 0x300D;
        const int eglContextLost = 0x300E;

        Assert.True(Win32AngleEglPresenter.IsRecoverableEglError(eglContextLost));
        Assert.True(Win32AngleEglPresenter.IsRecoverableEglError(eglBadSurface));
        Assert.True(Win32AngleEglPresenter.IsRecoverableEglError(eglBadContext));

        Assert.False(Win32AngleEglPresenter.IsRecoverableEglError(eglSuccess));
        Assert.False(Win32AngleEglPresenter.IsRecoverableEglError(eglNotInitialized));
        Assert.False(Win32AngleEglPresenter.IsRecoverableEglError(eglBadAccess));
        Assert.False(Win32AngleEglPresenter.IsRecoverableEglError(eglBadAlloc));
        Assert.False(Win32AngleEglPresenter.IsRecoverableEglError(eglBadDisplay));
        Assert.False(Win32AngleEglPresenter.IsRecoverableEglError(eglBadNativeWindow));
        Assert.False(Win32AngleEglPresenter.IsRecoverableEglError(0));
        Assert.False(Win32AngleEglPresenter.IsRecoverableEglError(-1));

        // Null HWND initialization fails cleanly without throwing on both Windows and Linux
        var (presenter, _, reason) = Win32AngleEglPresenter.TryCreate(IntPtr.Zero, 128, 128, new MacPlatformOptions());
        Assert.Null(presenter);
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void Win32WglPresenter_IsGraphicsResetStatus_DetectsAllArbContextResetCodes()
    {
        Assert.True(Win32WglPresenter.IsGraphicsResetStatus(Win32Native.GL_GUILTY_CONTEXT_RESET_ARB));
        Assert.True(Win32WglPresenter.IsGraphicsResetStatus(Win32Native.GL_INNOCENT_CONTEXT_RESET_ARB));
        Assert.True(Win32WglPresenter.IsGraphicsResetStatus(Win32Native.GL_UNKNOWN_CONTEXT_RESET_ARB));

        Assert.False(Win32WglPresenter.IsGraphicsResetStatus(Win32Native.GL_NO_ERROR));
        Assert.False(Win32WglPresenter.IsGraphicsResetStatus(0x0500u));
        Assert.False(Win32WglPresenter.IsGraphicsResetStatus(0x0505u));
        Assert.False(Win32WglPresenter.IsGraphicsResetStatus(0x8252u));
        Assert.False(Win32WglPresenter.IsGraphicsResetStatus(0x8256u));
        Assert.False(Win32WglPresenter.IsGraphicsResetStatus(uint.MaxValue));

        // Null HWND initialization fails cleanly without throwing on both Windows and Linux
        var (presenter, _, reason) = Win32WglPresenter.TryCreate(IntPtr.Zero, 128, 128, new MacPlatformOptions());
        Assert.Null(presenter);
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void Win32PresenterFactory_SoftwareFallbackRecovery_PreservesDiagnosticsAndTelemetry()
    {
        Assert.True(Win32PresenterFactory.IsGpuBackend(RenderBackendType.AngleEgl));
        Assert.True(Win32PresenterFactory.IsGpuBackend(RenderBackendType.Wgl));
        Assert.True(Win32PresenterFactory.IsGpuBackend(RenderBackendType.Vulkan));
        Assert.False(Win32PresenterFactory.IsGpuBackend(RenderBackendType.Software));
        Assert.False(Win32PresenterFactory.IsGpuBackend(RenderBackendType.Auto));

        long transitionsBefore = Win32PresenterFactory.TotalFallbackTransitions;
        const string lossReason = "EGL_CONTEXT_LOST (DXGI TDR)";

        var (presenter, diagnostics) = Win32PresenterFactory.RecoverPresenter(
            hwnd: IntPtr.Zero,
            pixelWidth: 160,
            pixelHeight: 120,
            options: new MacPlatformOptions(),
            preferDirectComposition: false,
            forceSoftwareFallback: true,
            lossReason: lossReason,
            lostBackend: RenderBackendType.AngleEgl);

        using (presenter)
        {
            Assert.Equal(RenderBackendType.Software, presenter.BackendType);
            Assert.Contains(lossReason, presenter.RendererDescription, StringComparison.Ordinal);
            Assert.Equal(RenderBackendType.Software, diagnostics.SelectedBackend);
            Assert.Equal(2, diagnostics.Attempts.Count);
            Assert.Equal(RenderBackendType.AngleEgl, diagnostics.Attempts[0].Backend);
            Assert.False(diagnostics.Attempts[0].Succeeded);
            Assert.Equal(lossReason, diagnostics.Attempts[0].Reason);
            Assert.Equal(RenderBackendType.Software, diagnostics.Attempts[1].Backend);
            Assert.True(diagnostics.Attempts[1].Succeeded);

            Assert.True(Win32PresenterFactory.TotalFallbackTransitions > transitionsBefore);
            Assert.False(string.IsNullOrWhiteSpace(Win32PresenterFactory.LastFallbackReason));

            // Headless Software DIB presenter remains immediately usable for rendering after fallback
            IMacCanvas? canvas = presenter.BeginFrame(160, 120, 1f);
            Assert.NotNull(canvas);
            presenter.EndFrame();
        }
    }

    // -------------------------------------------------------------------------
    // 6. Vista+ COM File Dialog Filter Specs
    // -------------------------------------------------------------------------

    [Fact]
    public void Win32FileDialogProvider_BuildComFilterSpecs_NormalizesAndDeduplicatesExtensions()
    {
        var filters = new[]
        {
            new MacFileDialogFilter("Images", "png", ".jpg", "*.svg", "PNG", " .JPG ", "  ", "*.SVG"),
            new MacFileDialogFilter("Vector Graphics (*.svg)", "svg"),
            new MacFileDialogFilter("Any File", "*", ".*", "*.*")
        };

        IReadOnlyList<(string DisplayName, string Spec)> specs = Win32FileDialogProvider.BuildComFilterSpecs(filters);
        Assert.Equal(3, specs.Count);

        Assert.Equal("Images (*.png;*.jpg;*.svg)", specs[0].DisplayName);
        Assert.Equal("*.png;*.jpg;*.svg", specs[0].Spec);

        // Display names already containing parentheses are preserved verbatim without duplicating patterns
        Assert.Equal("Vector Graphics (*.svg)", specs[1].DisplayName);
        Assert.Equal("*.svg", specs[1].Spec);

        // Wildcard aliases collapse cleanly to a single "*.*"
        Assert.Equal("Any File (*.*)", specs[2].DisplayName);
        Assert.Equal("*.*", specs[2].Spec);

        // Double-null-terminated OPENFILENAMEW filter string stays consistent with BuildComFilterSpecs
        string legacyFilter = Win32FileDialogProvider.BuildFilterString(new[] { filters[0] });
        Assert.Equal("Images (*.png;*.jpg;*.svg)\0*.png;*.jpg;*.svg\0\0", legacyFilter);
    }

    [Fact]
    public void Win32FileDialogProvider_BuildComFilterSpecs_EmptyNullAndInvalidFiltersFallBackToAllFiles()
    {
        var fromNull = Assert.Single(Win32FileDialogProvider.BuildComFilterSpecs(null));
        Assert.Equal("All Files (*.*)", fromNull.DisplayName);
        Assert.Equal("*.*", fromNull.Spec);

        var fromEmpty = Assert.Single(Win32FileDialogProvider.BuildComFilterSpecs(Array.Empty<MacFileDialogFilter>()));
        Assert.Equal("All Files (*.*)", fromEmpty.DisplayName);
        Assert.Equal("*.*", fromEmpty.Spec);

        var fromNullEntries = Assert.Single(Win32FileDialogProvider.BuildComFilterSpecs(new MacFileDialogFilter[] { null!, null! }));
        Assert.Equal("All Files (*.*)", fromNullEntries.DisplayName);
        Assert.Equal("*.*", fromNullEntries.Spec);

        // Filter whose extensions are all blank falls back to "*.*"
        var blankExtensions = Assert.Single(Win32FileDialogProvider.BuildComFilterSpecs(new[]
        {
            new MacFileDialogFilter("Blank", "   ", string.Empty)
        }));
        Assert.Equal("Blank (*.*)", blankExtensions.DisplayName);
        Assert.Equal("*.*", blankExtensions.Spec);

        // Blank filter name defaults via MacFileDialogFilter while preserving normalized extension
        var defaultName = Assert.Single(Win32FileDialogProvider.BuildComFilterSpecs(new[]
        {
            new MacFileDialogFilter("   ", "txt")
        }));
        Assert.Equal("All Files (*.txt)", defaultName.DisplayName);
        Assert.Equal("*.txt", defaultName.Spec);
    }

    // -------------------------------------------------------------------------
    // 7. Rich OLE Drag-and-Drop & CF_HTML Codec
    // -------------------------------------------------------------------------

    [Fact]
    public void Win32OleDragDrop_CfHtmlRoundTrip_PreservesAsciiChineseAndEmojiMultiByteUtf8()
    {
        string[] fragments =
        {
            "<p>Hello <strong>MacUI.Sharp</strong>!</p>",
            "<div class=\"cn\">\u4F60\u597D\u4E16\u754C\uFF1A\u6E32\u67D3API \u539F\u751F\u6253\u78E8</div>",
            "<span>\U0001F680\U0001F3A8\u2728 \u4E2D\u6587 + ASCII + \U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466</span>",
            string.Empty
        };

        for (int i = 0; i < fragments.Length; i++)
        {
            string expected = fragments[i];
            byte[] payload = Win32OleDragDrop.BuildCfHtmlPayload(expected);

            Assert.NotEmpty(payload);
            Assert.Equal((byte)0, payload[payload.Length - 1]);

            string? parsed = Win32OleDragDrop.ParseCfHtmlFragment(payload);
            Assert.Equal(expected, parsed);
        }

        // SourceURL with multi-byte fragment and CRLF/NUL sanitization preserves exact UTF-8 byte offsets
        const string richFragment = "<p>\u4E2D\u6587 \U0001F680 <em>CF_HTML</em></p>";
        byte[] withUrl = Win32OleDragDrop.BuildCfHtmlPayload(
            richFragment,
            "https://example.com/docs\r\nSpoofedHeader:999\0");

        string rawText = Encoding.UTF8.GetString(withUrl, 0, withUrl.Length - 1);
        Assert.Contains("SourceURL:https://example.com/docsSpoofedHeader:999\r\n", rawText, StringComparison.Ordinal);
        Assert.Equal(richFragment, Win32OleDragDrop.ParseCfHtmlFragment(withUrl));
    }

    [Fact]
    public void Win32OleDragDrop_ParseCfHtmlFragment_HandlesMalformedOffsetsMarkersBomAndNulls()
    {
        Assert.Null(Win32OleDragDrop.ParseCfHtmlFragment(null));
        Assert.Null(Win32OleDragDrop.ParseCfHtmlFragment(Array.Empty<byte>()));
        Assert.Null(Win32OleDragDrop.ParseCfHtmlFragment(new byte[] { 0 }));

        // Out-of-bounds StartFragment/EndFragment falls back cleanly to <!--StartFragment--> markers
        const string badOffsetWithMarkers =
            "Version:0.9\r\n" +
            "StartHTML:0000009999\r\n" +
            "EndHTML:0000019999\r\n" +
            "StartFragment:0000009999\r\n" +
            "EndFragment:0000019999\r\n" +
            "<html><body><!--StartFragment--><b>\u56DE\u9000\u6807\u8BB0 \U0001F389</b><!--EndFragment--></body></html>";
        Assert.Equal(
            "<b>\u56DE\u9000\u6807\u8BB0 \U0001F389</b>",
            Win32OleDragDrop.ParseCfHtmlFragment(Encoding.UTF8.GetBytes(badOffsetWithMarkers)));

        // Raw UTF-8 HTML with BOM and no CF_HTML header strips leading BOM
        byte[] bomHtml = Encoding.UTF8.GetBytes("\uFEFF<p>Plain HTML</p>");
        Assert.Equal("<p>Plain HTML</p>", Win32OleDragDrop.ParseCfHtmlFragment(bomHtml));

        // Body lines that resemble CF_HTML headers after '<' cannot hijack header offset parsing
        const string spoofedBody = "<div>\r\nStartFragment:0000000000\r\nEndFragment:0000000005\r\n</div>";
        Assert.Equal(spoofedBody, Win32OleDragDrop.ParseCfHtmlFragment(Encoding.UTF8.GetBytes(spoofedBody)));
    }

    [Fact]
    public void Win32OleDropData_ImmutableSnapshotAndMacDataObjectConversion_PreservesAllFormats()
    {
        Win32OleDropData empty = Win32OleDropData.Empty;
        Assert.True(empty.IsEmpty);
        Assert.False(empty.HasFiles);
        Assert.False(empty.HasImage);
        Assert.Empty(empty.Files);
        Assert.Empty(empty.CustomFormats);

        byte[] pngHeader = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02 };
        byte[] customRaw = { 0xDE, 0xAD, 0xBE, 0xEF };
        var customDict = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["application/x-macui-custom"] = customRaw,
            ["   "] = new byte[] { 0x01 }
        };

        var drop = new Win32OleDropData(
            files: new[] { "C:\\Docs\\Report.pdf", "   ", "C:\\Images\\Icon.png" },
            text: "Plain text",
            html: "<p>Rich</p>",
            rtf: "{\\rtf1 Hello}",
            imageBytes: pngHeader,
            imageFormat: null,
            customFormats: customDict);

        // Mutating caller arrays must not corrupt immutable Win32OleDropData snapshot
        pngHeader[0] = 0x00;
        customRaw[0] = 0x00;

        Assert.False(drop.IsEmpty);
        Assert.True(drop.HasFiles);
        Assert.True(drop.HasImage);
        Assert.Equal(2, drop.Files.Count);
        Assert.Equal("C:\\Docs\\Report.pdf", drop.Files[0]);
        Assert.Equal("C:\\Images\\Icon.png", drop.Files[1]);
        Assert.Equal(MacDataFormats.ImagePng, drop.ImageFormat);
        Assert.Equal((byte)0x89, drop.ImageBytes![0]);
        Assert.Single(drop.CustomFormats);
        Assert.True(drop.CustomFormats.TryGetValue("APPLICATION/X-MACUI-CUSTOM", out byte[]? storedCustom));
        Assert.NotNull(storedCustom);
        Assert.Equal(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, storedCustom!);

        // BMP signature inference
        var bmpDrop = new Win32OleDropData(imageBytes: new byte[] { (byte)'B', (byte)'M', 0x36, 0x00 });
        Assert.Equal("image/bmp", bmpDrop.ImageFormat);

        // Conversion to cross-platform MacDataObject preserves every format
        MacDataObject macData = drop.ToMacDataObject();
        Assert.Equal("Plain text", macData.Text);
        Assert.Equal("<p>Rich</p>", macData.Html);
        Assert.Equal("{\\rtf1 Hello}", macData.Rtf);
        Assert.NotNull(macData.Files);
        Assert.Equal(2, macData.Files!.Count);
        Assert.NotNull(macData.Image);
        byte[]? convertedCustom = macData.GetData<byte[]>("application/x-macui-custom");
        Assert.NotNull(convertedCustom);
        Assert.Equal(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, convertedCustom!);
    }

    // -------------------------------------------------------------------------
    // 8. HiDPI Tray Menu Work-Area Clamping
    // -------------------------------------------------------------------------

    [Fact]
    public void Win32TrayIcon_ComputeClampedTrayMenuPoint_ClampsBottomRightTopLeftCenterAndEdgeCases()
    {
        var menuSize = new MacSize(220f, 180f);

        // 1. Bottom-right taskbar (work area ends at Y=1040 on 1920x1080 display)
        var bottomTaskbarWorkArea = new MacRect(0f, 0f, 1920f, 1040f);
        MacPoint nearBottomRight = Win32TrayIcon.ComputeClampedTrayMenuPoint(
            new MacPoint(1890f, 1030f),
            bottomTaskbarWorkArea,
            menuSize);
        Assert.Equal(new MacPoint(1700f, 860f), nearBottomRight);

        // 2. Center of monitor remains unclamped
        MacPoint centered = Win32TrayIcon.ComputeClampedTrayMenuPoint(
            new MacPoint(600f, 400f),
            bottomTaskbarWorkArea,
            menuSize);
        Assert.Equal(new MacPoint(600f, 400f), centered);

        // 3. Top-left taskbar (work area starts at Y=48)
        var topTaskbarWorkArea = new MacRect(0f, 48f, 1920f, 1032f);
        MacPoint nearTopLeft = Win32TrayIcon.ComputeClampedTrayMenuPoint(
            new MacPoint(10f, 10f),
            topTaskbarWorkArea,
            menuSize);
        Assert.Equal(new MacPoint(10f, 48f), nearTopLeft);

        MacPoint outsideTopLeft = Win32TrayIcon.ComputeClampedTrayMenuPoint(
            new MacPoint(-25f, 12f),
            topTaskbarWorkArea,
            menuSize);
        Assert.Equal(new MacPoint(0f, 48f), outsideTopLeft);

        // 4. Secondary monitor positioned to the left of primary (negative X work area)
        var leftMonitorWorkArea = new MacRect(-1920f, 0f, 1920f, 1040f);
        MacPoint leftMonitorRightEdge = Win32TrayIcon.ComputeClampedTrayMenuPoint(
            new MacPoint(-50f, 950f),
            leftMonitorWorkArea,
            menuSize);
        Assert.Equal(new MacPoint(-220f, 860f), leftMonitorRightEdge);

        // 5. Menu larger than work area anchors safely at top-left of work area
        MacPoint oversized = Win32TrayIcon.ComputeClampedTrayMenuPoint(
            new MacPoint(500f, 500f),
            new MacRect(100f, 80f, 200f, 120f),
            new MacSize(400f, 300f));
        Assert.Equal(new MacPoint(100f, 80f), oversized);

        // 6. Empty work area preserves sanitized cursor; NaN cursor sanitizes to 0
        Assert.Equal(
            new MacPoint(320f, 240f),
            Win32TrayIcon.ComputeClampedTrayMenuPoint(new MacPoint(320f, 240f), MacRect.Empty, menuSize));
        Assert.Equal(
            new MacPoint(0f, 48f),
            Win32TrayIcon.ComputeClampedTrayMenuPoint(new MacPoint(float.NaN, float.NegativeInfinity), topTaskbarWorkArea, menuSize));
    }

    // -------------------------------------------------------------------------
    // 9. Per-Monitor DPI Normalization & Mixed-DPI OS Popups
    // -------------------------------------------------------------------------

    [Fact]
    public void Win32ScreenProvider_NormalizeMonitorDpiScale_HandlesStandardBoundsAndOutOfRangeValues()
    {
        // Standard Windows DPI tiers
        Assert.Equal(1f, Win32ScreenProvider.NormalizeMonitorDpiScale(96u));
        Assert.Equal(1.25f, Win32ScreenProvider.NormalizeMonitorDpiScale(120u));
        Assert.Equal(1.5f, Win32ScreenProvider.NormalizeMonitorDpiScale(144u));
        Assert.Equal(1.75f, Win32ScreenProvider.NormalizeMonitorDpiScale(168u));
        Assert.Equal(2f, Win32ScreenProvider.NormalizeMonitorDpiScale(192u));
        Assert.Equal(3f, Win32ScreenProvider.NormalizeMonitorDpiScale(288u));

        // Exact inclusive lower/upper bounds [48 .. 960]
        Assert.Equal(0.5f, Win32ScreenProvider.NormalizeMonitorDpiScale(48u));
        Assert.Equal(10f, Win32ScreenProvider.NormalizeMonitorDpiScale(960u));

        // Out-of-range DPI values fall back safely to 1.0f
        Assert.Equal(1f, Win32ScreenProvider.NormalizeMonitorDpiScale(0u));
        Assert.Equal(1f, Win32ScreenProvider.NormalizeMonitorDpiScale(47u));
        Assert.Equal(1f, Win32ScreenProvider.NormalizeMonitorDpiScale(961u));
        Assert.Equal(1f, Win32ScreenProvider.NormalizeMonitorDpiScale(uint.MaxValue));

        // Offline / invalid-input safety on both Windows and Linux
        var provider = new Win32ScreenProvider();
        Assert.Null(provider.GetScreenFromWindow(IntPtr.Zero));
        Assert.Null(provider.GetScreenFromPoint(new MacPoint(float.NaN, 10f)));
        Assert.Null(provider.GetScreenFromPoint(new MacPoint(10f, float.PositiveInfinity)));
        if (!PlatformInfo.IsWindows)
            Assert.Empty(provider.GetAllScreens());
    }

    [Fact]
    public void Win32OsPopupWindow_ComputeMixedDpiScreenRect_ScalesAnchorByOwnerAndSizeByPopupMonitor()
    {
        // Same-DPI baseline (150% -> 150%)
        MacRect sameDpi = Win32OsPopupWindow.ComputeMixedDpiScreenRect(
            ownerClientOriginPx: new MacPoint(100f, 200f),
            boundsRelativeToOwnerDip: new MacRect(40f, 60f, 200f, 100f),
            ownerDpiScale: 1.5f,
            popupTargetDpiScale: 1.5f);
        Assert.Equal(new MacRect(160f, 290f, 300f, 150f), sameDpi);

        // Transitioning 100% owner -> 200% popup monitor:
        // Anchor stays scaled by 1.0x relative to owner client origin, popup surface scales by 2.0x.
        MacRect upScaled = Win32OsPopupWindow.ComputeMixedDpiScreenRect(
            ownerClientOriginPx: new MacPoint(1800f, 200f),
            boundsRelativeToOwnerDip: new MacRect(150f, 40f, 200f, 120f),
            ownerDpiScale: 1.0f,
            popupTargetDpiScale: 2.0f);
        Assert.Equal(new MacRect(1950f, 240f, 400f, 240f), upScaled);

        // Transitioning 150% owner -> 100% popup monitor:
        // Anchor scales by 1.5x relative to owner client origin, popup surface scales by 1.0x.
        MacRect downScaled = Win32OsPopupWindow.ComputeMixedDpiScreenRect(
            ownerClientOriginPx: new MacPoint(100f, 50f),
            boundsRelativeToOwnerDip: new MacRect(200f, 100f, 180f, 90f),
            ownerDpiScale: 1.5f,
            popupTargetDpiScale: 1.0f);
        Assert.Equal(new MacRect(400f, 200f, 180f, 90f), downScaled);

        // Negative relative coordinates (popup extending left/above owner)
        MacRect negativeOffset = Win32OsPopupWindow.ComputeMixedDpiScreenRect(
            ownerClientOriginPx: new MacPoint(500f, 400f),
            boundsRelativeToOwnerDip: new MacRect(-40f, -100f, 120f, 80f),
            ownerDpiScale: 1.25f,
            popupTargetDpiScale: 1.5f);
        Assert.Equal(new MacRect(450f, 275f, 180f, 120f), negativeOffset);

        // Clamping: zero/negative sizes -> 1px, huge sizes -> 8192px, invalid popup scale -> owner scale
        MacRect tiny = Win32OsPopupWindow.ComputeMixedDpiScreenRect(
            new MacPoint(10f, 20f),
            new MacRect(0f, 0f, 0f, -5f),
            ownerDpiScale: 2f,
            popupTargetDpiScale: float.NaN);
        Assert.Equal(new MacRect(10f, 20f, 1f, 1f), tiny);

        MacRect huge = Win32OsPopupWindow.ComputeMixedDpiScreenRect(
            MacPoint.Zero,
            new MacRect(0f, 0f, 10000f, 9000f),
            ownerDpiScale: 1f,
            popupTargetDpiScale: 2f);
        Assert.Equal(new MacRect(0f, 0f, 8192f, 8192f), huge);

        // Invalid popupTargetDpiScale falls back to valid ownerDpiScale; invalid ownerDpiScale falls back to 1f
        MacRect fallbackToOwner = Win32OsPopupWindow.ComputeMixedDpiScreenRect(
            new MacPoint(0f, 0f),
            new MacRect(10f, 20f, 100f, 50f),
            ownerDpiScale: 1.5f,
            popupTargetDpiScale: 0f);
        Assert.Equal(new MacRect(15f, 30f, 150f, 75f), fallbackToOwner);

        MacRect fallbackBoth = Win32OsPopupWindow.ComputeMixedDpiScreenRect(
            new MacPoint(float.NaN, float.PositiveInfinity),
            new MacRect(10f, 20f, 100f, 50f),
            ownerDpiScale: -1f,
            popupTargetDpiScale: float.NaN);
        Assert.Equal(new MacRect(10f, 20f, 100f, 50f), fallbackBoth);
    }

    // -------------------------------------------------------------------------
    // 10. System Accent Classification, High Contrast & Offline Theme Queries
    // -------------------------------------------------------------------------

    [Fact]
    public void Win32SystemThemeProvider_MapWindowsAccentToMacAccent_CoversAllEightAccentBuckets()
    {
        var cases = new (MacColor Input, MacAccentColor Expected)[]
        {
            // Blue
            (MacColor.FromRgb(0, 120, 215), MacAccentColor.Blue),
            (MacColor.FromRgb(0, 99, 177), MacAccentColor.Blue),

            // Purple
            (MacColor.FromRgb(136, 23, 152), MacAccentColor.Purple),
            (MacColor.FromRgb(116, 77, 169), MacAccentColor.Purple),

            // Pink
            (MacColor.FromRgb(227, 0, 140), MacAccentColor.Pink),
            (MacColor.FromRgb(255, 64, 160), MacAccentColor.Pink),

            // Red (both upper wrap-around >= 352 deg and lower < 15 deg)
            (MacColor.FromRgb(232, 17, 35), MacAccentColor.Red),
            (MacColor.FromRgb(220, 40, 20), MacAccentColor.Red),

            // Orange
            (MacColor.FromRgb(247, 99, 12), MacAccentColor.Orange),
            (MacColor.FromRgb(255, 140, 0), MacAccentColor.Orange),

            // Yellow
            (MacColor.FromRgb(255, 185, 0), MacAccentColor.Yellow),
            (MacColor.FromRgb(240, 220, 20), MacAccentColor.Yellow),

            // Green
            (MacColor.FromRgb(16, 124, 16), MacAccentColor.Green),
            (MacColor.FromRgb(0, 178, 148), MacAccentColor.Green),

            // Graphite (achromatic, near-black, near-white, and low-saturation slate)
            (MacColor.FromRgb(128, 128, 128), MacAccentColor.Graphite),
            (MacColor.FromRgb(12, 14, 16), MacAccentColor.Graphite),
            (MacColor.FromRgb(250, 250, 252), MacAccentColor.Graphite),
            (MacColor.FromRgb(110, 118, 124), MacAccentColor.Graphite),
            (MacColor.FromRgb(110, 125, 140), MacAccentColor.Graphite)
        };

        var observedBuckets = new HashSet<MacAccentColor>();
        for (int i = 0; i < cases.Length; i++)
        {
            MacAccentColor actual = Win32SystemThemeProvider.MapWindowsAccentToMacAccent(cases[i].Input);
            Assert.Equal(cases[i].Expected, actual);
            observedBuckets.Add(actual);
        }

        // Verify all 8 MacAccentColor buckets were explicitly covered
        MacAccentColor[] allBuckets =
        {
            MacAccentColor.Blue,
            MacAccentColor.Purple,
            MacAccentColor.Pink,
            MacAccentColor.Red,
            MacAccentColor.Orange,
            MacAccentColor.Yellow,
            MacAccentColor.Green,
            MacAccentColor.Graphite
        };
        Assert.Equal(allBuckets.Length, observedBuckets.Count);
        for (int i = 0; i < allBuckets.Length; i++)
            Assert.Contains(allBuckets[i], observedBuckets);
    }

    [Fact]
    public void Win32SystemThemeProvider_RuntimeThemeHighContrastAndAccentQueries_AreOfflineSafeCrossPlatform()
    {
        Assert.Equal(MacThemeMode.Dark, Win32SystemThemeProvider.InterpretAppsUseLightThemeValue(0));
        Assert.Equal(MacThemeMode.Light, Win32SystemThemeProvider.InterpretAppsUseLightThemeValue(1));
        Assert.Equal(MacThemeMode.Light, Win32SystemThemeProvider.InterpretAppsUseLightThemeValue(42));

        using var provider = new Win32SystemThemeProvider();
        bool highContrast = provider.IsHighContrastEnabled();
        bool staticHighContrast = Win32SystemThemeProvider.DetectHighContrastEnabled();
        MacColor? accent = provider.QuerySystemAccentColor();
        MacColor? staticAccent = Win32SystemThemeProvider.DetectCurrentSystemAccentColor();
        MacThemeMode mode = provider.DetectSystemThemeMode();

        if (!PlatformInfo.IsWindows)
        {
            // Headless Linux / non-Windows runners must return safe defaults without P/Invoke failures
            Assert.False(highContrast);
            Assert.False(staticHighContrast);
            Assert.Null(accent);
            Assert.Null(staticAccent);
            Assert.Equal(MacThemeMode.Light, mode);
        }
        else
        {
            Assert.Equal(staticHighContrast, highContrast);
            Assert.Equal(staticAccent, accent);
            Assert.True(mode == MacThemeMode.Light || mode == MacThemeMode.Dark);
            if (accent.HasValue)
            {
                Assert.Equal((byte)255, accent.Value.A);
                MacAccentColor mapped = Win32SystemThemeProvider.MapWindowsAccentToMacAccent(accent.Value);
                Assert.True(
                    mapped >= MacAccentColor.Blue &&
                    mapped <= MacAccentColor.Graphite);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private static MacWindowRoot CreateArrangedWindowRoot(float width, float height)
    {
        var root = new MacWindowRoot(MacTheme.Light());
        root.Measure(new MacSize(width, height));
        root.Arrange(new MacRect(0f, 0f, width, height));
        return root;
    }

    private static MacPoint GetTrafficLightCenter(MacWindowRoot root, int buttonIndex)
    {
        MacRect tlBounds = root.TitleBar.TrafficLights.Bounds;
        float diameter = MacTrafficLights.CircleDiameter;
        float spacing = MacTrafficLights.CircleSpacing;
        float centerX = tlBounds.X + buttonIndex * (diameter + spacing) + diameter * 0.5f;
        float centerY = tlBounds.Y + tlBounds.Height * 0.5f;
        return new MacPoint(centerX, centerY);
    }

    private sealed class FakeWindowCapabilities : IWindowAttentionCapability, IWindowSizeConstraintsCapability
    {
        public int MaxWidth { get; set; }
        public int MaxHeight { get; set; }
        public MacWindowFlashMode LastFlashMode { get; private set; }
        public int LastFlashCount { get; private set; }
        public MacImageSource? LastOverlayIcon { get; private set; }
        public string? LastOverlayDescription { get; private set; }

        public void FlashWindow(MacWindowFlashMode mode = MacWindowFlashMode.UntilForeground, int count = 3)
        {
            LastFlashMode = mode;
            LastFlashCount = count;
        }

        public void SetTaskbarOverlayIcon(MacImageSource? badgeIcon, string? description = null)
        {
            LastOverlayIcon = badgeIcon;
            LastOverlayDescription = description;
        }
    }
}
