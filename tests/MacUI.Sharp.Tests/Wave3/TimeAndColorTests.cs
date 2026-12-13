using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave3;

public sealed class TimeAndColorTests
{
    private static MacWindowRoot HostInWindow(
        MacElement content,
        float width = 900f,
        float height = 640f,
        MacTheme? theme = null)
    {
        var root = new MacWindowRoot(theme ?? MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Content = content
        };
        root.Measure(new MacSize(width, height));
        root.Arrange(new MacRect(0f, 0f, width, height));
        return root;
    }

    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width,
        float height,
        MacTheme? theme = null)
    {
        if (theme != null)
            element.LocalTheme = theme;

        element.Measure(new MacSize(width, height));
        element.Arrange(new MacRect(0f, 0f, width, height));

        var canvas = new RecordingCanvas();
        element.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    private static RecordingCanvas RenderRootBalanced(MacWindowRoot root)
    {
        var canvas = new RecordingCanvas();
        root.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    // -------------------------------------------------------------------------
    // 1. MacTimePicker: 24h / 12h AM/PM Wrap-Around, Seconds & Clock Popover
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTimePicker_Handles24hAnd12hAmPmWrapAroundSecondsAndClockPopover()
    {
        var picker = new MacTimePicker(
            initialTime: new TimeSpan(23, 59, 59),
            style: MacTimePickerStyle.Combined)
        {
            Use24HourFormat = true,
            ShowSeconds = true
        };

        var timeEvents = new List<TimeSpan>();
        var openEvents = new List<bool>();
        picker.SelectedTimeChanged += t => timeEvents.Add(t);
        picker.ClockOpenChanged += open => openEvents.Add(open);

        // 24-hour Hour wrap-around (23 -> 00 -> 23)
        picker.ActiveSegment = 0;
        picker.IncrementActiveSegment();
        Assert.Equal(new TimeSpan(0, 59, 59), picker.SelectedTime);
        picker.DecrementActiveSegment();
        Assert.Equal(new TimeSpan(23, 59, 59), picker.SelectedTime);

        // Minute wrap-around (59 -> 00 -> 59)
        picker.ActiveSegment = 1;
        picker.IncrementActiveSegment();
        Assert.Equal(new TimeSpan(23, 0, 59), picker.SelectedTime);
        picker.DecrementActiveSegment();
        Assert.Equal(new TimeSpan(23, 59, 59), picker.SelectedTime);

        // Second wrap-around (59 -> 00 -> 59)
        picker.ActiveSegment = 2;
        picker.IncrementActiveSegment();
        Assert.Equal(new TimeSpan(23, 59, 0), picker.SelectedTime);
        picker.DecrementActiveSegment();
        Assert.Equal(new TimeSpan(23, 59, 59), picker.SelectedTime);

        // SetTime modulo-24h wrapping (positive overflow and negative underflow)
        picker.SetTime(25, 30, 15);
        Assert.Equal(new TimeSpan(1, 30, 15), picker.SelectedTime);
        picker.SetTime(-1, 15, 0);
        Assert.Equal(new TimeSpan(23, 15, 0), picker.SelectedTime);

        // Render 24h TextualStepper with seconds
        picker.Style = MacTimePickerStyle.TextualStepper;
        RecordingCanvas h24Canvas = LayoutAndRender(picker, 170f, 30f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(h24Canvas.Records, r => r.Command == "DrawText" && r.Detail == "23");
        Assert.Contains(h24Canvas.Records, r => r.Command == "DrawText" && r.Detail == "15");
        Assert.Contains(h24Canvas.Records, r => r.Command == "DrawText" && r.Detail == "00");

        // Switch to 12-hour AM/PM mode without seconds
        picker.Use24HourFormat = false;
        picker.ShowSeconds = false;
        picker.SelectedTime = new TimeSpan(11, 30, 0);

        RecordingCanvas amCanvas = LayoutAndRender(picker, 170f, 30f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(amCanvas.Records, r => r.Command == "DrawText" && r.Detail == "11");
        Assert.Contains(amCanvas.Records, r => r.Command == "DrawText" && r.Detail == "30");
        Assert.Contains(amCanvas.Records, r => r.Command == "DrawText" && r.Detail == "AM");

        // Segment 3 (AM/PM) toggles +12h / -12h cleanly
        picker.ActiveSegment = 3;
        picker.IncrementActiveSegment();
        Assert.Equal(new TimeSpan(23, 30, 0), picker.SelectedTime);

        RecordingCanvas pmCanvas = LayoutAndRender(picker, 170f, 30f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(pmCanvas.Records, r => r.Command == "DrawText" && r.Detail == "PM");

        picker.DecrementActiveSegment();
        Assert.Equal(new TimeSpan(11, 30, 0), picker.SelectedTime);

        // Keyboard A / P meridiem shortcuts
        picker.OnKeyDown(new MacKeyEventArgs(MacKey.P));
        Assert.Equal(new TimeSpan(23, 30, 0), picker.SelectedTime);
        picker.OnKeyDown(new MacKeyEventArgs(MacKey.A));
        Assert.Equal(new TimeSpan(11, 30, 0), picker.SelectedTime);

        // Combined style opens floating analog clock popover via MacPopupLayer
        picker.Style = MacTimePickerStyle.Combined;
        MacWindowRoot root = HostInWindow(picker);
        picker.OpenClock();
        Assert.True(picker.IsClockOpen);
        Assert.True(root.PopupLayer.HasOpenPopups);

        RecordingCanvas popoverCanvas = RenderRootBalanced(root);
        Assert.True(popoverCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(popoverCanvas.Records, r => r.Command == "DrawText" && r.Detail == "12");
        Assert.Contains(popoverCanvas.Records, r => r.Command == "DrawText" && r.Detail == "3");
        Assert.Contains(popoverCanvas.Records, r => r.Command == "DrawText" && r.Detail == "6");
        Assert.Contains(popoverCanvas.Records, r => r.Command == "DrawText" && r.Detail == "9");

        picker.CloseClock();
        Assert.False(picker.IsClockOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);
        Assert.Equal(new[] { true, false }, openEvents);
        Assert.True(timeEvents.Count >= 8);
    }

    // -------------------------------------------------------------------------
    // 2. MacTimePicker: Analog Clock Dial Rendering & Pointer Drag Angle
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTimePicker_AnalogClockDialRendersTicksAndConvertsPointerDragAngles()
    {
        var clockPicker = new MacTimePicker(
            initialTime: new TimeSpan(9, 0, 0),
            style: MacTimePickerStyle.GraphicalClock)
        {
            Use24HourFormat = false
        };

        // Render 180x180 inline analog clock dial (center = 90, 90; radius = 90)
        RecordingCanvas lightDial = LayoutAndRender(clockPicker, 180f, 180f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(lightDial.Records, r => r.Command == "DrawText" && r.Detail == "12");
        Assert.Contains(lightDial.Records, r => r.Command == "DrawText" && r.Detail == "3");
        Assert.Contains(lightDial.Records, r => r.Command == "DrawText" && r.Detail == "6");
        Assert.Contains(lightDial.Records, r => r.Command == "DrawText" && r.Detail == "9");
        Assert.Contains(lightDial.Records, r => r.Command == "DrawText" && r.Detail == "AM");
        Assert.True(lightDial.CountCommands("DrawLine") >= 66); // 60 perimeter ticks + 3 shadowed hands
        Assert.True(lightDial.CountCommands("DrawEllipse") >= 5);

        // Outer ring pointer drag (r = 70 > 0.64 * 90) drags the Minute hand around the dial
        clockPicker.OnPointerPressed(new MacPointerEventArgs(new MacPoint(160f, 90f), MacPointerButton.Left)); // 3 o'clock = 90° -> 15 min
        Assert.Equal(9, clockPicker.SelectedTime.Hours);
        Assert.Equal(15, clockPicker.SelectedTime.Minutes);

        clockPicker.OnPointerMoved(new MacPointerEventArgs(new MacPoint(90f, 160f))); // 6 o'clock = 180° -> 30 min
        Assert.Equal(30, clockPicker.SelectedTime.Minutes);

        clockPicker.OnPointerMoved(new MacPointerEventArgs(new MacPoint(20f, 90f))); // 9 o'clock = 270° -> 45 min
        Assert.Equal(45, clockPicker.SelectedTime.Minutes);

        // Crossing 12 o'clock clockwise from 45 min -> 0 min increments hour from 9 -> 10
        clockPicker.OnPointerMoved(new MacPointerEventArgs(new MacPoint(90f, 20f))); // 12 o'clock = 0° -> 0 min
        Assert.Equal(10, clockPicker.SelectedTime.Hours);
        Assert.Equal(0, clockPicker.SelectedTime.Minutes);
        clockPicker.OnPointerReleased(new MacPointerEventArgs(new MacPoint(90f, 20f), MacPointerButton.Left));

        // Clicking the inline 12-hour AM/PM chip in the lower dial half toggles AM <-> PM (10:00 -> 22:00 -> 10:00)
        DrawRecord amChip = lightDial.Records.First(r => r.Command == "DrawText" && r.Detail == "AM");
        clockPicker.OnPointerPressed(new MacPointerEventArgs(amChip.Bounds.Center, MacPointerButton.Left));
        clockPicker.OnPointerReleased(new MacPointerEventArgs(amChip.Bounds.Center, MacPointerButton.Left));
        Assert.Equal(22, clockPicker.SelectedTime.Hours);

        clockPicker.OnPointerPressed(new MacPointerEventArgs(amChip.Bounds.Center, MacPointerButton.Left));
        clockPicker.OnPointerReleased(new MacPointerEventArgs(amChip.Bounds.Center, MacPointerButton.Left));
        Assert.Equal(10, clockPicker.SelectedTime.Hours);

        // Inner ring pointer drag (r = 25 < 0.48 * 90) drags the Hour hand directly
        clockPicker.OnPointerPressed(new MacPointerEventArgs(new MacPoint(65f, 90f), MacPointerButton.Left)); // 9 o'clock -> 9:00 AM
        Assert.Equal(9, clockPicker.SelectedTime.Hours);

        clockPicker.OnPointerMoved(new MacPointerEventArgs(new MacPoint(115f, 90f))); // 3 o'clock -> 3:00 AM
        Assert.Equal(3, clockPicker.SelectedTime.Hours);
        clockPicker.OnPointerReleased(new MacPointerEventArgs(new MacPoint(115f, 90f), MacPointerButton.Left));

        // Dark Classic theme render stays balanced
        LayoutAndRender(clockPicker, 180f, 180f, MacTheme.Dark(MacVisualStyle.Classic));
    }

    // -------------------------------------------------------------------------
    // 3. MacColorSpaceMath: HSV <-> RGB Roundtrip & Hex Parsing
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(255, 0, 0, 0.0, 1.0, 1.0)]       // Primary Red
    [InlineData(0, 255, 0, 120.0, 1.0, 1.0)]     // Primary Green
    [InlineData(0, 0, 255, 240.0, 1.0, 1.0)]     // Primary Blue
    [InlineData(255, 255, 0, 60.0, 1.0, 1.0)]    // Secondary Yellow
    [InlineData(0, 255, 255, 180.0, 1.0, 1.0)]   // Secondary Cyan
    [InlineData(255, 0, 255, 300.0, 1.0, 1.0)]   // Secondary Magenta
    [InlineData(0, 0, 0, 0.0, 0.0, 0.0)]         // Black
    [InlineData(128, 128, 128, 0.0, 0.0, 0.502)] // Neutral Gray
    [InlineData(255, 255, 255, 0.0, 0.0, 1.0)]   // White
    public void MacColorSpaceMath_RoundtripsPrimariesSecondariesAndGraysAccurately(
        byte r,
        byte g,
        byte b,
        double expectedH,
        double expectedS,
        double expectedV)
    {
        MacColor original = new(200, r, g, b);
        (double h, double s, double v) = MacColorSpaceMath.RgbToHsv(original);

        Assert.InRange(h, expectedH - 0.5, expectedH + 0.5);
        Assert.InRange(s, expectedS - 0.005, expectedS + 0.005);
        Assert.InRange(v, expectedV - 0.005, expectedV + 0.005);

        MacColor roundtripped = MacColorSpaceMath.HsvToRgb(h, s, v, original.A);
        Assert.Equal(original, roundtripped);
    }

    [Fact]
    public void MacColorSpaceMath_RoundtripsApplePaletteAndParsesHexVariants()
    {
        MacColor[] samples =
        {
            MacSystemColors.SystemBlue.Light,
            MacSystemColors.SystemPurple.Light,
            MacSystemColors.SystemPink.Light,
            MacSystemColors.SystemOrange.Light,
            MacSystemColors.SystemGreen.Light,
            MacSystemColors.SystemTeal.Light,
            MacColor.FromArgb(140, 52, 120, 246)
        };

        foreach (MacColor c in samples)
        {
            (double h, double s, double v) = MacColorSpaceMath.RgbToHsv(c);
            MacColor back = MacColorSpaceMath.HsvToRgb(h, s, v, c.A);
            Assert.Equal(c, back);
        }

        Assert.True(MacColorSpaceMath.TryParseHex("#F80", out MacColor rgb3));
        Assert.Equal(new MacColor(255, 255, 136, 0), rgb3);

        Assert.True(MacColorSpaceMath.TryParseHex("#8F0F", out MacColor argb4));
        Assert.Equal(new MacColor(136, 255, 0, 255), argb4);

        Assert.True(MacColorSpaceMath.TryParseHex("007AFF", out MacColor rrggbb));
        Assert.Equal(new MacColor(255, 0, 122, 255), rrggbb);

        Assert.True(MacColorSpaceMath.TryParseHex("#8034C759", out MacColor aarrggbb));
        Assert.Equal(new MacColor(128, 52, 199, 89), aarrggbb);

        Assert.False(MacColorSpaceMath.TryParseHex("#ZZZZZZ", out _));
        Assert.False(MacColorSpaceMath.TryParseHex("", out _));
    }

    // -------------------------------------------------------------------------
    // 4. MacColorWell: Alpha Checkerboard & Popover Trigger
    // -------------------------------------------------------------------------

    [Fact]
    public void MacColorWell_RendersAlphaCheckerboardAndTriggersSyncedColorPickerPopover()
    {
        MacColor translucentBlue = MacColor.FromArgb(128, 0, 122, 255);
        var well = new MacColorWell(translucentBlue)
        {
            ShowAlphaCheckerboard = true,
            ShowHexLabel = true
        };

        int clicks = 0;
        var openEvents = new List<bool>();
        var colorEvents = new List<MacColor>();
        well.Clicked += () => clicks++;
        well.PickerOpenChanged += open => openEvents.Add(open);
        well.ColorChanged += c => colorEvents.Add(c);

        // Translucent swatch draws checkerboard cells + swatch fill + gloss (more DrawRects than opaque)
        RecordingCanvas translucentCanvas = LayoutAndRender(well, 128f, 28f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        int translucentRectCount = translucentCanvas.CountCommands("DrawRect");
        Assert.True(translucentRectCount >= 6);
        Assert.Contains(translucentCanvas.Records, r => r.Command == "DrawText" && r.Detail == "#80007AFF");

        well.Color = MacColor.FromHex("#007AFF");
        RecordingCanvas opaqueCanvas = LayoutAndRender(well, 128f, 28f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(opaqueCanvas.CountCommands("DrawRect") < translucentRectCount);
        Assert.Contains(opaqueCanvas.Records, r => r.Command == "DrawText" && r.Detail == "#007AFF");

        // Host inside MacWindowRoot and click the well to trigger the frosted MacColorPicker popover
        MacWindowRoot root = HostInWindow(well);
        MacPoint wellCenter = well.Bounds.Center;
        well.OnPointerPressed(new MacPointerEventArgs(wellCenter, MacPointerButton.Left));
        well.OnPointerReleased(new MacPointerEventArgs(wellCenter, MacPointerButton.Left));

        Assert.Equal(1, clicks);
        Assert.True(well.IsPickerOpen);
        Assert.True(root.PopupLayer.HasOpenPopups);
        Assert.NotNull(well.ActiveColorPicker);

        RecordingCanvas popoverCanvas = RenderRootBalanced(root);
        Assert.True(popoverCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(popoverCanvas.Records, r => r.Command == "DrawText" && r.Detail != null && r.Detail.StartsWith("OKLCH", StringComparison.Ordinal));

        // Selecting a new color in the popover picker syncs back to the well
        Assert.True(well.ActiveColorPicker!.SetFromHex("#FF3B30"));
        Assert.Equal(MacColor.FromHex("#FF3B30"), well.Color);
        Assert.Contains(MacColor.FromHex("#FF3B30"), colorEvents);

        // Closing popover removes it cleanly
        well.ClosePicker();
        Assert.False(well.IsPickerOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);
        Assert.Equal(new[] { true, false }, openEvents);
    }

    // -------------------------------------------------------------------------
    // 5. MacColorPicker / MacColorView: APIs, Spectrum, Sliders, Presets, OKLCH
    // -------------------------------------------------------------------------

    [Fact]
    public void MacColorPickerAndView_SupportSetApisSpectrumDragHueAlphaSlidersPresetsAndOklchReadout()
    {
        MacColorPicker picker = new MacColorView(MacSystemColors.SystemBlue.Light);
        var changedColors = new List<MacColor>();
        picker.ColorChanged += c => changedColors.Add(c);

        // SetColor / SetFromHex / SetHsv
        picker.SetColor(MacColor.FromHex("#FF9500"));
        Assert.Equal(MacColor.FromHex("#FF9500"), picker.SelectedColor);

        Assert.False(picker.SetFromHex("not-hex"));
        Assert.Equal(MacColor.FromHex("#FF9500"), picker.SelectedColor);

        Assert.True(picker.SetFromHex("#8034C759"));
        Assert.Equal(new MacColor(128, 52, 199, 89), picker.SelectedColor);

        picker.SetHsv(120.0, 1.0, 1.0, 0.5);
        Assert.Equal(0, picker.SelectedColor.R);
        Assert.Equal(255, picker.SelectedColor.G);
        Assert.Equal(0, picker.SelectedColor.B);
        Assert.Equal(128, picker.SelectedColor.A);

        // Measure natural height (311 DIP -> exact 148 DIP spectrum height) and verify Hex, Alpha %, and OKLCH readouts with SaveDepth == 0
        MacSize measured = picker.Measure(new MacSize(264f, float.PositiveInfinity));
        RecordingCanvas initialCanvas = LayoutAndRender(picker, measured.Width, measured.Height, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(initialCanvas.Records, r => r.Command == "DrawText" && r.Detail == "#8000FF00");
        Assert.Contains(initialCanvas.Records, r => r.Command == "DrawText" && r.Detail == "50%");
        Assert.Contains(initialCanvas.Records, r => r.Command == "DrawText" && r.Detail != null && r.Detail.StartsWith("OKLCH  L ", StringComparison.Ordinal));

        // 1. Spectrum drag (Padding=12 -> spectrum X: 12..252, Y: 12..160)
        picker.OnPointerPressed(new MacPointerEventArgs(new MacPoint(132f, 86f), MacPointerButton.Left));
        Assert.InRange(picker.Saturation, 0.48, 0.52);
        Assert.InRange(picker.Brightness, 0.48, 0.52);

        picker.OnPointerMoved(new MacPointerEventArgs(new MacPoint(252f, 12f))); // S=1, V=1
        Assert.InRange(picker.Saturation, 0.98, 1.0);
        Assert.InRange(picker.Brightness, 0.98, 1.0);

        picker.OnPointerMoved(new MacPointerEventArgs(new MacPoint(12f, 160f))); // S=0, V=0 (Black)
        Assert.InRange(picker.Saturation, 0.0, 0.02);
        Assert.InRange(picker.Brightness, 0.0, 0.02);
        Assert.Equal(0, picker.SelectedColor.R);
        Assert.Equal(0, picker.SelectedColor.G);
        Assert.Equal(0, picker.SelectedColor.B);
        picker.OnPointerReleased(new MacPointerEventArgs(new MacPoint(12f, 160f), MacPointerButton.Left));

        // Restore full saturation/brightness before slider tests
        picker.SetHsv(0.0, 1.0, 1.0, 1.0);

        // 2. Rainbow Hue slider drag (Y = 170..190, track X = 20.5..243.5, midpoint X = 132 -> H = 180° Cyan)
        picker.OnPointerPressed(new MacPointerEventArgs(new MacPoint(132f, 180f), MacPointerButton.Left));
        Assert.InRange(picker.Hue, 178.0, 182.0);
        Assert.Equal(0, picker.SelectedColor.R);
        Assert.Equal(255, picker.SelectedColor.G);
        Assert.Equal(255, picker.SelectedColor.B);
        picker.OnPointerReleased(new MacPointerEventArgs(new MacPoint(132f, 180f), MacPointerButton.Left));

        // 3. Checkerboard Alpha slider drag (Y = 196..216, track X = 20.5..243.5, midpoint X = 132 -> A ≈ 0.5)
        picker.OnPointerPressed(new MacPointerEventArgs(new MacPoint(132f, 206f), MacPointerButton.Left));
        Assert.InRange(picker.Alpha, 0.48, 0.52);
        Assert.InRange(picker.SelectedColor.A, 124, 132);
        picker.OnPointerReleased(new MacPointerEventArgs(new MacPoint(132f, 206f), MacPointerButton.Left));

        // 4. Clicking an Apple preset swatch (row Y = 281..299; index 3 = SystemRed.Light around X = 89)
        picker.OnPointerPressed(new MacPointerEventArgs(new MacPoint(89f, 290f), MacPointerButton.Left));
        Assert.Equal(MacSystemColors.SystemRed.Light, picker.SelectedColor);

        // Keyboard fine HSV stepping & Dark Liquid Glass render stay balanced
        double satBefore = picker.Saturation;
        picker.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.True(picker.Saturation < satBefore);

        RecordingCanvas darkCanvas = LayoutAndRender(picker, measured.Width, measured.Height, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(darkCanvas.HasCommand("DrawBackdropBlur"));
        Assert.True(changedColors.Count >= 6);
    }
}
