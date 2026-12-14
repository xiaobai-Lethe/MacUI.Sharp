using System.Diagnostics;
using System.Globalization;
using System.Xml;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Input;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.V05;

/// <summary>
/// Deterministic V0.5-RC2 P0 regression and <c>MacUI.Sharp.Desktop</c> coverage test suite
/// across all 5 target frameworks (<c>net48</c> and <c>net8.0</c>–<c>net11.0</c>).
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V05RC2P0RegressionTests
{
    // -------------------------------------------------------------------------
    // 1. MacUI.Sharp.Desktop Platform Bootstrap Idempotency
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDesktopApp_Create_And_UseDesktopPlatform_AreIdempotent()
    {
        // Repeated registration calls must remain thread-safe, reflection-free, and idempotent.
        MacDesktopApp.EnsurePlatformRegistered();
        MacDesktopApp.EnsurePlatformRegistered();

        MacAppBuilder builder1 = MacDesktopApp.Create();
        MacAppBuilder builder2 = MacDesktopApp.Create();
        MacAppBuilder fluent1 = MacApp.Create().UseDesktopPlatform();
        MacAppBuilder fluent2 = MacApp.Create().UseDesktopPlatform();

        Assert.NotNull(builder1);
        Assert.NotNull(builder2);
        Assert.NotNull(fluent1);
        Assert.NotNull(fluent2);
        Assert.NotSame(builder1, builder2);
        Assert.NotSame(fluent1, fluent2);

        // Chaining UseDesktopPlatform on an existing builder returns the same builder cleanly.
        MacAppBuilder chained = fluent1.UseDesktopPlatform();
        Assert.Same(fluent1, chained);
    }

    // -------------------------------------------------------------------------
    // 2. MacImage Static Encoded Image Animated-Decoder Memoization
    // -------------------------------------------------------------------------

    [Fact]
    public void MacImage_StaticImage_OnlyProbesAnimatedDecoderOnce()
    {
        IMacAnimatedImageDecoder? previousDecoder = MacImageSource.AnimatedDecoder;
        var countingDecoder = new CountingNullAnimatedDecoder();
        MacImageSource.AnimatedDecoder = countingDecoder;

        try
        {
            // Encoded static PNG header bytes so MacImageSource.TryGetAnimatedData probes AnimatedDecoder.
            byte[] staticPngHeader = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            MacImageSource source = MacImageSource.FromBytes(staticPngHeader, "static-logo.png");
            var image = new MacImage(source) { Width = 64f, Height = 64f };

            var canvas = new RecordingCanvas();
            for (int i = 0; i < 5; i++)
            {
                Assert.False(image.HasActiveAnimation);
                Assert.Null(image.GetNextAnimationWakeDelaySeconds());
                image.Measure(new MacSize(128f, 128f));
                image.Arrange(new MacRect(0f, 0f, 64f, 64f));
                image.Render(canvas);
            }

            Assert.False(image.IsAnimated);
            Assert.Equal(1, image.FrameCount);
            Assert.True(
                countingDecoder.CallCount <= 1,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Expected static MacImage to probe AnimatedDecoder at most once, got {0} invocations.",
                    countingDecoder.CallCount));
        }
        finally
        {
            MacImageSource.AnimatedDecoder = previousDecoder;
        }
    }

    // -------------------------------------------------------------------------
    // 3. MacFormField Required Failure Border Sync onto IMacValidatable Controls
    // -------------------------------------------------------------------------

    [Fact]
    public void MacFormField_RequiredFailure_SyncsErrorBorderToValidatableControl()
    {
        var textField = new MacTextField { Width = 220f, Height = 28f };
        var formField = new MacFormField("Username", textField)
        {
            IsRequired = true
        };

        MacValidationResult failed = formField.Validate();
        Assert.False(failed.IsValid);
        Assert.Equal(MacValidationSeverity.Error, failed.Severity);
        Assert.False(textField.ValidationState.IsValid);
        Assert.Equal(MacValidationSeverity.Error, textField.ValidationState.Severity);

        // Filling the required field and re-validating clears the synced error state.
        textField.Text = "ada";
        MacValidationResult passed = formField.Validate();
        Assert.True(passed.IsValid);
        Assert.True(textField.ValidationState.IsValid);
    }

    // -------------------------------------------------------------------------
    // 4. MacContextMenu Right-Button Release Guard & Focus Restoration
    // -------------------------------------------------------------------------

    [Fact]
    public void MacContextMenu_RightButtonRelease_DoesNotInvokeItemZero_AndRestoresFocus()
    {
        var textField = new MacTextField { Width = 220f, Height = 28f, Text = "Editable" };
        var root = new MacWindowRoot(MacTheme.Light())
        {
            EnableOverlayAnimations = false,
            Content = textField
        };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(480f, 320f));

        Assert.True(root.FocusManager.SetFocus(textField));
        Assert.Same(textField, root.FocusManager.FocusedElement);

        int item0InvokedCount = 0;
        var menu = new MacContextMenu();
        menu.AddItem("Cut", () => item0InvokedCount++);
        menu.AddItem("Copy");
        menu.AddItem("Paste");

        menu.Show(root.PopupLayer, new MacPoint(40f, 40f));
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(480f, 320f));

        Assert.True(menu.IsOpen);
        Assert.Same(menu, root.FocusManager.FocusedElement);

        // Right-button release over item 0 (e.g., completing the right-click that opened the menu)
        // must never accidentally invoke item 0 or close the menu.
        var item0Point = new MacPoint(
            menu.Bounds.Left + menu.Bounds.Width * 0.5f,
            menu.Bounds.Top + menu.Padding.Top + 10f);
        Assert.Same(menu, root.HitTest(item0Point));

        root.PointerRouter.RouteRelease(root, new MacPointerEventArgs(item0Point, MacPointerButton.Right));
        Assert.Equal(0, item0InvokedCount);
        Assert.True(menu.IsOpen);

        // Closing the menu restores focus back to the previously focused MacTextField.
        menu.Close();
        Assert.False(menu.IsOpen);
        Assert.Same(textField, root.FocusManager.FocusedElement);
        Assert.True(textField.IsFocused);
    }

    // -------------------------------------------------------------------------
    // 5. MacSelectionModel Large-Scale O(1) SelectAll / Toggle / ClampToCount
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSelectionModel_SelectAllOneMillion_IsFastAndAccurate()
    {
        // Warm up JIT on a small model first.
        var warmup = new MacSelectionModel(MacSelectionMode.Multiple);
        warmup.SelectAll(16);
        warmup.Toggle(8);
        warmup.ClampToCount(4);

        const int totalCount = 1_000_000;
        const long maxElapsedMs = 2000;

        var model = new MacSelectionModel(MacSelectionMode.Multiple);
        var sw = Stopwatch.StartNew();

        model.SelectAll(totalCount);

        Assert.Equal(totalCount, model.SelectedCount);
        Assert.Equal(totalCount, model.SelectedIndices.Count);
        Assert.True(model.IsSelected(0));
        Assert.True(model.IsSelected(500_000));
        Assert.True(model.IsSelected(999_999));
        Assert.False(model.IsSelected(totalCount));

        model.Toggle(500_000);

        Assert.Equal(999_999, model.SelectedCount);
        Assert.Equal(999_999, model.SelectedIndices.Count);
        Assert.False(model.IsSelected(500_000));
        Assert.True(model.IsSelected(499_999));
        Assert.True(model.IsSelected(500_001));

        model.ClampToCount(100);
        sw.Stop();

        Assert.Equal(100, model.SelectedCount);
        Assert.Equal(100, model.SelectedIndices.Count);
        Assert.True(model.IsSelected(0));
        Assert.True(model.IsSelected(99));
        Assert.False(model.IsSelected(100));
        Assert.True(
            sw.ElapsedMilliseconds < maxElapsedMs,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected 1,000,000-item SelectAll/Toggle/ClampToCount to complete in under {0} ms, took {1} ms.",
                maxElapsedMs,
                sw.ElapsedMilliseconds));
    }

    // -------------------------------------------------------------------------
    // 6. MathHelper.Clamp Cross-TFM Consistency for Inverted Min/Max
    // -------------------------------------------------------------------------

    [Fact]
    public void MathHelper_Clamp_InvertedMinMax_DoesNotThrowOnModernDotNet()
    {
        Assert.Equal(10f, MathHelper.Clamp(5f, 10f, 2f));
        Assert.Equal(10d, MathHelper.Clamp(5d, 10d, 2d));
        Assert.Equal(10, MathHelper.Clamp(5, 10, 2));

        // Standard ordered bounds continue to clamp accurately.
        Assert.Equal(5f, MathHelper.Clamp(5f, 2f, 10f));
        Assert.Equal(2d, MathHelper.Clamp(-1d, 2d, 10d));
        Assert.Equal(10, MathHelper.Clamp(99, 2, 10));
    }

    // -------------------------------------------------------------------------
    // 7. MacTheme Yellow Accent Dark Foreground & Instance Caching
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTheme_YellowAccentForeground_IsDarkReadable_AndThemeInstancesAreCached()
    {
        MacTheme yellowTheme = MacTheme.Create(
            MacThemeMode.Light,
            MacVisualStyle.LiquidGlass,
            MacAccentColor.Yellow);

        MacColor fg = yellowTheme.AccentForegroundColor;
        double luminance = (0.2126 * fg.R + 0.7152 * fg.G + 0.0722 * fg.B) / 255.0;

        Assert.True(fg.A >= 200);
        Assert.NotEqual(MacColor.White, fg);
        Assert.True(
            luminance < 0.4,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected dark readable AccentForegroundColor on Yellow accent, got {0} (luminance={1:0.000}).",
                fg.ToHex(),
                luminance));

        // MacTheme factory methods return cached immutable singleton instances.
        Assert.True(ReferenceEquals(MacTheme.Light(), MacTheme.Light()));
        Assert.True(ReferenceEquals(MacTheme.Dark(), MacTheme.Dark()));
        Assert.True(ReferenceEquals(
            yellowTheme,
            MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Yellow)));
    }

    // -------------------------------------------------------------------------
    // 8. MacSvgDocument XXE / DTD Rejection
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSvgDocument_RejectsDtdXmlPayload()
    {
        const string dtdSvg =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
            "<!DOCTYPE svg [ <!ENTITY lol \"lol\"> ]>" +
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\">" +
            "<rect x=\"0\" y=\"0\" width=\"24\" height=\"24\" fill=\"#FF0000\" />" +
            "</svg>";

        Assert.Throws<XmlException>(() => MacSvgDocument.Parse(dtdSvg));
        Assert.False(MacSvgDocument.TryParse(dtdSvg, out MacSvgDocument? parsed));
        Assert.Null(parsed);

        // Clean SVG without DTD still parses cleanly.
        const string validSvg =
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\">" +
            "<rect x=\"0\" y=\"0\" width=\"24\" height=\"24\" fill=\"#0A84FF\" />" +
            "</svg>";
        Assert.True(MacSvgDocument.TryParse(validSvg, out MacSvgDocument? validDoc));
        Assert.NotNull(validDoc);
        Assert.Equal(1, validDoc!.ElementCount);
    }

    // -------------------------------------------------------------------------
    // 9. SkiaTypefaceCache CJK Probe Must Never Dispose Cached Latin Bold Face
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaTypefaceCache_CjkProbe_DoesNotDisposeCachedLatinBoldTypeface()
    {
        using var cache = new SkiaTypefaceCache();

        // Probe both explicit "Segoe UI" (Windows) and the resolved platform default Latin Bold family (Windows & Linux).
        SKTypeface segoeBold = cache.Resolve("Segoe UI", MacFontWeight.Bold, "Hello");
        IntPtr segoeHandle = segoeBold.Handle;
        Assert.NotEqual(IntPtr.Zero, segoeHandle);

        SKTypeface defaultBold = cache.Resolve(null, MacFontWeight.Bold, "Hello");
        IntPtr defaultHandle = defaultBold.Handle;
        string? resolvedLatinFamily = defaultBold.FamilyName;
        Assert.NotEqual(IntPtr.Zero, defaultHandle);

        SKTypeface explicitLatinBold = cache.Resolve(resolvedLatinFamily, MacFontWeight.Bold, "Hello");
        IntPtr explicitLatinHandle = explicitLatinBold.Handle;
        Assert.NotEqual(IntPtr.Zero, explicitLatinHandle);

        // Trigger CJK resolves with the same families and MacFontWeight.Bold.
        SKTypeface cjkFromSegoe = cache.Resolve("Segoe UI", MacFontWeight.Bold, "\u4E2D\u6587");
        SKTypeface cjkFromExplicit = cache.Resolve(resolvedLatinFamily, MacFontWeight.Bold, "\u4E2D\u6587");

        Assert.NotEqual(IntPtr.Zero, cjkFromSegoe.Handle);
        Assert.NotEqual(IntPtr.Zero, cjkFromExplicit.Handle);
        Assert.NotEqual(IntPtr.Zero, segoeBold.Handle);
        Assert.Equal(segoeHandle, segoeBold.Handle);
        Assert.NotEqual(IntPtr.Zero, defaultBold.Handle);
        Assert.Equal(defaultHandle, defaultBold.Handle);
        Assert.NotEqual(IntPtr.Zero, explicitLatinBold.Handle);
        Assert.Equal(explicitLatinHandle, explicitLatinBold.Handle);
    }

    // -------------------------------------------------------------------------
    // 10. SkiaSurfaceHost Resize Fresh Backing Layer & Preserved Back-Buffer State
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaSurfaceHost_Resize_RequiresFullFrameForNewRetainedLayer()
    {
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(120, 80);

        Assert.False(host.IsGpuAccelerated);
        Assert.False(host.IsRetainedGpuLayerActive);
        Assert.True(host.SupportsPreservedBackBuffer);

        SkiaMacCanvas canvas = host.BorrowCanvas();
        canvas.Clear(MacColor.FromHex("#0A84FF"));
        host.Flush();

        byte[] initialPixels = host.CopyPixelsBgra();
        Assert.Equal(120 * 80 * 4, initialPixels.Length);
        Assert.Equal((byte)255, initialPixels[3]);

        // Resizing allocates a fresh blank surface at the new dimensions and rebinds the pooled canvas.
        host.Resize(200, 140);
        Assert.Equal(200, host.PixelWidth);
        Assert.Equal(140, host.PixelHeight);
        Assert.False(host.IsRetainedGpuLayerActive);
        Assert.True(host.SupportsPreservedBackBuffer);

        byte[] blankAfterResize = host.CopyPixelsBgra();
        Assert.Equal(200 * 140 * 4, blankAfterResize.Length);
        Assert.Equal((byte)0, blankAfterResize[3]);

        // Rendering a full frame onto the resized surface populates the fresh layer cleanly.
        SkiaMacCanvas resizedCanvas = host.BorrowCanvas();
        Assert.Same(canvas, resizedCanvas);
        resizedCanvas.Clear(MacColor.FromHex("#34C759"));
        host.Flush();

        Assert.True(host.SupportsPreservedBackBuffer);

        byte[] repainted = host.CopyPixelsBgra();
        int sampleOffset = ((120 * 200) + 180) * 4;
        Assert.Equal((byte)255, repainted[sampleOffset + 3]);
        Assert.True(repainted[sampleOffset + 1] > 180);

        // Disposing the host immediately disables preserved back-buffer availability.
        host.Dispose();
        Assert.False(host.SupportsPreservedBackBuffer);
    }

    // -------------------------------------------------------------------------
    // 11. FocusManager Re-Entrant SetFocus Inside Blur Callback
    // -------------------------------------------------------------------------

    [Fact]
    public void FocusManager_ReentrantSetFocusInBlur_NeverLeavesTwoFocusedElements()
    {
        var focusManager = new FocusManager();
        var second = new FocusableProbeElement();
        var third = new FocusableProbeElement();
        var first = new ReentrantBlurFocusableElement(focusManager, third);

        Assert.True(focusManager.SetFocus(first));
        Assert.Same(first, focusManager.FocusedElement);
        Assert.True(first.IsFocused);

        // Moving focus from first -> second triggers first.OnFocusChanged(false) -> SetFocus(third).
        focusManager.SetFocus(second);

        MacElement[] all = { first, second, third };
        var currentlyFocused = new List<MacElement>();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].IsFocused)
                currentlyFocused.Add(all[i]);
        }

        MacElement onlyFocused = Assert.Single(currentlyFocused);
        Assert.Same(focusManager.FocusedElement, onlyFocused);
        Assert.False(first.IsFocused);
    }

    // -------------------------------------------------------------------------
    // 12. PointerRouter Right-Click During Active Left-Drag Capture
    // -------------------------------------------------------------------------

    [Fact]
    public void PointerRouter_RightClickDuringLeftDrag_InvokesOnPointerCaptureLost()
    {
        var target = new CaptureTrackingElement { Width = 140f, Height = 60f };
        var root = new MacWindowRoot(MacTheme.Light()) { Content = target };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(300f, 200f));

        MacPoint center = target.Bounds.Center;
        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(center, MacPointerButton.Left));
        Assert.Same(target, root.PointerRouter.CapturedElement);
        Assert.Equal(0, target.CaptureLostCount);

        // Right-clicking while left-drag capture is active must notify OnPointerCaptureLost once and clear capture.
        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(center, MacPointerButton.Right));
        Assert.Null(root.PointerRouter.CapturedElement);
        Assert.Equal(1, target.CaptureLostCount);
    }

    // -------------------------------------------------------------------------
    // 13. X11Native.MapKeySym ISO_Left_Tab (Shift+Tab) Mapping
    // -------------------------------------------------------------------------

    [Fact]
    public void X11Native_MapKeySym_MapsIsoLeftTabToTab()
    {
        Assert.Equal(MacKey.Tab, X11Native.MapKeySym(0xFE20UL));
        Assert.Equal(MacKey.Tab, X11Native.MapKeySym(X11Native.XK_Tab));
    }

    // -------------------------------------------------------------------------
    // 14. Win32Native.LowWord Unsigned 16-Bit Extraction
    // -------------------------------------------------------------------------

    [Fact]
    public void Win32Native_LowWord_ReturnsUnsigned16BitValue()
    {
        Assert.Equal(65535, Win32Native.LowWord(new IntPtr(0x0000FFFF)));
        Assert.Equal(0x8000, Win32Native.LowWord(new IntPtr(0x00008000)));
        Assert.Equal(-1, Win32Native.SignedLowWord(new IntPtr(0x0000FFFF)));
    }

    // -------------------------------------------------------------------------
    // 15. MacTextField.IsReadOnly Blocks Edits While Allowing Selection & Copy
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTextField_IsReadOnly_BlocksTextInput_AllowsSelectionAndCopy()
    {
        var textField = new MacTextField
        {
            Width = 240f,
            Height = 28f,
            Text = "ReadOnlyContent",
            IsReadOnly = true
        };

        var root = new MacWindowRoot(MacTheme.Light()) { Content = textField };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(360f, 160f));

        Assert.True(root.FocusManager.SetFocus(textField));
        Assert.True(textField.IsFocused);
        Assert.True(textField.IsReadOnly);

        // Text input and editing mutations must be blocked while IsReadOnly is true.
        textField.OnTextInput(new MacTextInputEventArgs("abc"));
        Assert.Equal("ReadOnlyContent", textField.Text);

        textField.CaretIndex = textField.Text.Length;
        textField.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
        Assert.Equal("ReadOnlyContent", textField.Text);

        textField.CaretIndex = 0;
        textField.OnKeyDown(new MacKeyEventArgs(MacKey.Delete));
        Assert.Equal("ReadOnlyContent", textField.Text);

        root.Clipboard.SetText("ExternalPaste");
        textField.Paste();
        Assert.Equal("ReadOnlyContent", textField.Text);

        // Selection and Copy must continue working cleanly in read-only mode.
        textField.SelectAll();
        Assert.Equal("ReadOnlyContent", textField.SelectedText);

        textField.Cut();
        Assert.Equal("ReadOnlyContent", textField.Text);

        root.Clipboard.SetText(string.Empty);
        textField.Copy();
        Assert.Equal("ReadOnlyContent", root.Clipboard.GetText());
    }

    // -------------------------------------------------------------------------
    // Minimal Deterministic Test Doubles
    // -------------------------------------------------------------------------

    private sealed class CountingNullAnimatedDecoder : IMacAnimatedImageDecoder
    {
        public int CallCount { get; private set; }

        public bool TryDecode(byte[] encodedBytes, out MacAnimatedImageData? animatedData)
        {
            CallCount++;
            animatedData = null;
            return false;
        }
    }

    private class FocusableProbeElement : MacElement
    {
        public FocusableProbeElement()
        {
            IsFocusable = true;
        }
    }

    private sealed class ReentrantBlurFocusableElement : FocusableProbeElement
    {
        private readonly FocusManager _focusManager;
        private readonly MacElement _redirectTarget;
        private bool _reentered;

        public ReentrantBlurFocusableElement(FocusManager focusManager, MacElement redirectTarget)
        {
            _focusManager = focusManager;
            _redirectTarget = redirectTarget;
        }

        public override void OnFocusChanged(bool isFocused)
        {
            base.OnFocusChanged(isFocused);
            if (!isFocused && !_reentered)
            {
                _reentered = true;
                _focusManager.SetFocus(_redirectTarget);
            }
        }
    }

    private sealed class CaptureTrackingElement : MacElement
    {
        public int CaptureLostCount { get; private set; }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e != null && e.Button == MacPointerButton.Left)
                e.Handled = true;
        }

        public override void OnPointerCaptureLost()
        {
            base.OnPointerCaptureLost();
            CaptureLostCount++;
        }
    }
}
