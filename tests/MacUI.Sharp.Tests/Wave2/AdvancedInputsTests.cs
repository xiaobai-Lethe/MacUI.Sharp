using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave2;

public sealed class AdvancedInputsTests
{
    private static MacWindowRoot HostInWindow(
        MacElement content,
        out InMemoryClipboard clipboard,
        float width = 480f,
        float height = 320f,
        MacTheme? theme = null)
    {
        clipboard = new InMemoryClipboard();
        var root = new MacWindowRoot(theme ?? MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Clipboard = clipboard,
            Content = content
        };
        root.Measure(new MacSize(width, height));
        root.Arrange(new MacRect(0f, 0f, width, height));
        return root;
    }

    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width = 320f,
        float height = 60f,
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

    // -------------------------------------------------------------------------
    // 1. Upgraded MacTextField (Selection, Clipboard, Undo/Redo, Shift+Arrow, Validation)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTextField_SupportsSelectionShiftArrowsClipboardUndoRedoAndValidationErrorHalo()
    {
        var field = new MacTextField("Username") { Text = "Hello macOS" };
        MacWindowRoot root = HostInWindow(field, out InMemoryClipboard clipboard);
        root.FocusManager.SetFocus(field);
        Assert.True(field.IsFocused);

        // Home + Shift+Right x5 selects "Hello"
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        for (int i = 0; i < 5; i++)
            field.OnKeyDown(new MacKeyEventArgs(MacKey.Right, MacKeyModifiers.Shift));

        Assert.Equal(new MacTextSelection(0, 5), field.Selection);
        Assert.Equal("Hello", field.SelectedText);

        // Ctrl+C copies "Hello" to InMemoryClipboard
        field.OnKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control));
        Assert.Equal("Hello", clipboard.GetText());

        // Ctrl+X cuts "Hello", leaving " macOS"
        field.OnKeyDown(new MacKeyEventArgs(MacKey.X, MacKeyModifiers.Control));
        Assert.Equal(" macOS", field.Text);
        Assert.True(field.CanUndo);

        // Ctrl+V pastes "Hello" back at caret 0
        field.OnKeyDown(new MacKeyEventArgs(MacKey.V, MacKeyModifiers.Control));
        Assert.Equal("Hello macOS", field.Text);

        // Ctrl+A selects all, typing replaces selection cleanly
        field.OnKeyDown(new MacKeyEventArgs(MacKey.A, MacKeyModifiers.Control));
        Assert.Equal("Hello macOS", field.SelectedText);
        field.OnTextInput(new MacTextInputEventArgs("Tahoe"));
        Assert.Equal("Tahoe", field.Text);

        // Ctrl+Z undoes back to "Hello macOS", Ctrl+Y redoes back to "Tahoe"
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Z, MacKeyModifiers.Control));
        Assert.Equal("Hello macOS", field.Text);
        Assert.True(field.CanRedo);

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Y, MacKeyModifiers.Control));
        Assert.Equal("Tahoe", field.Text);

        // Validation error renders red focus ring halo & error caption underneath
        field.Validation = MacValidationResult.Error("Invalid username format.");
        field.SelectAll();

        RecordingCanvas canvas = LayoutAndRender(field, 280f, 52f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Invalid username format.");
        Assert.Contains(canvas.Records, r => r.Command == "DrawRoundRect" && r.Color.HasValue && r.Color.Value.R > 220 && r.Color.Value.G < 90);
    }

    // -------------------------------------------------------------------------
    // 2. MacTextArea
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTextArea_SupportsMultiLineEditingNavigationSelectionUndoRedoClipboardAndLineNumbers()
    {
        var area = new MacTextArea("Write notes...")
        {
            ShowLineNumbers = true,
            WordWrap = true
        };

        MacWindowRoot root = HostInWindow(area, out InMemoryClipboard clipboard, 420f, 220f);
        root.FocusManager.SetFocus(area);

        // Type 3 lines using Enter
        area.OnTextInput(new MacTextInputEventArgs("Line One"));
        area.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        area.OnTextInput(new MacTextInputEventArgs("Line Two"));
        area.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        area.OnTextInput(new MacTextInputEventArgs("Line Three"));

        Assert.Equal("Line One\nLine Two\nLine Three", area.Text);
        Assert.Equal(3, area.LineCount);

        // Render with Xcode-style line-number gutter and balanced SaveDepth == 0
        RecordingCanvas gutterCanvas = LayoutAndRender(area, 360f, 160f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(gutterCanvas.Records, r => r.Command == "DrawText" && r.Detail == "1");
        Assert.Contains(gutterCanvas.Records, r => r.Command == "DrawText" && r.Detail == "2");
        Assert.Contains(gutterCanvas.Records, r => r.Command == "DrawText" && r.Detail == "3");
        Assert.Contains(gutterCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Line One");
        Assert.Contains(gutterCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Line Three");

        // Up arrow moves from line 3 ("Line Three") up to line 2 ("Line Two")
        int caretOnLine3 = area.CaretIndex;
        area.OnKeyDown(new MacKeyEventArgs(MacKey.Up));
        Assert.True(area.CaretIndex < caretOnLine3);
        Assert.InRange(area.CaretIndex, 9, 17); // within "Line Two"

        // Home + Shift+End selects "Line Two"
        area.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        area.OnKeyDown(new MacKeyEventArgs(MacKey.End, MacKeyModifiers.Shift));
        Assert.Equal("Line Two", area.SelectedText);

        // Ctrl+C copies selected line, Ctrl+X cuts it, Ctrl+Z restores it, Ctrl+Y redoes cut
        area.OnKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control));
        Assert.Equal("Line Two", clipboard.GetText());

        area.OnKeyDown(new MacKeyEventArgs(MacKey.X, MacKeyModifiers.Control));
        Assert.Equal("Line One\n\nLine Three", area.Text);
        Assert.True(area.CanUndo);

        area.OnKeyDown(new MacKeyEventArgs(MacKey.Z, MacKeyModifiers.Control));
        Assert.Equal("Line One\nLine Two\nLine Three", area.Text);
        Assert.True(area.CanRedo);

        area.OnKeyDown(new MacKeyEventArgs(MacKey.Y, MacKeyModifiers.Control));
        Assert.Equal("Line One\n\nLine Three", area.Text);

        // Position caret on blank middle line (index 9) and Ctrl+V pastes "Line Two" back in place
        area.CaretIndex = 9;
        area.OnKeyDown(new MacKeyEventArgs(MacKey.V, MacKeyModifiers.Control));
        Assert.Equal("Line One\nLine Two\nLine Three", area.Text);

        // Down arrow moves back onto line 3
        area.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        Assert.True(area.CaretIndex >= 18);

        // Render with selection highlight active
        area.SelectAll();
        RecordingCanvas selectedCanvas = LayoutAndRender(area, 360f, 160f, MacTheme.Dark());
        Assert.True(selectedCanvas.CountCommands("DrawRoundRect") >= 3);

        // ReadOnly ignores typing/undo while still permitting Copy
        area.IsReadOnly = true;
        area.OnTextInput(new MacTextInputEventArgs("Blocked"));
        Assert.Equal("Line One\nLine Two\nLine Three", area.Text);
    }

    // -------------------------------------------------------------------------
    // 3. MacNumericUpDown
    // -------------------------------------------------------------------------

    [Fact]
    public void MacNumericUpDown_IncrementsDecrementsClampsFormatsPrefixSuffixAndRenders()
    {
        var numeric = new MacNumericUpDown(
            value: 10.0,
            minimum: 0.0,
            maximum: 25.0,
            step: 2.5,
            decimalPlaces: 2)
        {
            Prefix = "$",
            Suffix = " USD"
        };

        var changes = new List<double>();
        numeric.ValueChanged += v => changes.Add(v);

        Assert.Equal("$10.00 USD", numeric.DisplayText);

        numeric.Increment();
        Assert.Equal(12.5, numeric.Value, precision: 3);
        Assert.Equal("$12.50 USD", numeric.DisplayText);

        numeric.Decrement();
        numeric.Decrement();
        Assert.Equal(7.5, numeric.Value, precision: 3);

        // Clamping at maximum and minimum
        numeric.Value = 999.0;
        Assert.Equal(25.0, numeric.Value, precision: 3);
        numeric.Increment();
        Assert.Equal(25.0, numeric.Value, precision: 3);

        numeric.Value = -50.0;
        Assert.Equal(0.0, numeric.Value, precision: 3);
        numeric.Decrement();
        Assert.Equal(0.0, numeric.Value, precision: 3);

        // Focus & keyboard Up/Down + direct numeric text typing (non-digits filtered)
        MacWindowRoot root = HostInWindow(numeric, out _);
        root.FocusManager.SetFocus(numeric);
        numeric.OnTextInput(new MacTextInputEventArgs("abc14.75xyz"));
        numeric.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(14.75, numeric.Value, precision: 3);
        Assert.Equal("$14.75 USD", numeric.DisplayText);

        numeric.OnKeyDown(new MacKeyEventArgs(MacKey.Up));
        Assert.Equal(17.25, numeric.Value, precision: 3);

        // Embedded MacStepper stays synchronized
        Assert.Equal(17.25, numeric.Stepper.Value, precision: 3);

        RecordingCanvas canvas = LayoutAndRender(numeric, 180f, 34f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "$17.25 USD");
        Assert.True(changes.Count >= 5);
    }

    // -------------------------------------------------------------------------
    // 4. MacOtpInput
    // -------------------------------------------------------------------------

    [Fact]
    public void MacOtpInput_AutoAdvancesHandlesBackspaceClipboardPasteAndFiresCompleted()
    {
        var otp = new MacOtpInput(length: 6);
        MacWindowRoot root = HostInWindow(otp, out InMemoryClipboard clipboard, 400f, 120f);
        root.FocusManager.SetFocus(otp);

        var changedCodes = new List<string>();
        var completedCodes = new List<string>();
        otp.CodeChanged += c => changedCodes.Add(c);
        otp.Completed += c => completedCodes.Add(c);

        // Typing single digits auto-advances ActiveIndex; non-digits are ignored while DigitsOnly == true
        otp.OnTextInput(new MacTextInputEventArgs("4"));
        Assert.Equal(1, otp.ActiveIndex);
        otp.OnTextInput(new MacTextInputEventArgs("A")); // ignored
        Assert.Equal(1, otp.ActiveIndex);
        otp.OnTextInput(new MacTextInputEventArgs("8"));
        Assert.Equal(2, otp.ActiveIndex);
        Assert.Equal("48", otp.Code);
        Assert.False(otp.IsComplete);

        // Backspace on empty slot 2 steps back to slot 1 and clears '8'
        otp.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
        Assert.Equal(1, otp.ActiveIndex);
        Assert.Equal("4", otp.Code);

        // Paste full 6-digit 2FA code via InMemoryClipboard (hyphens/spaces stripped automatically)
        clipboard.SetText("123-456");
        otp.OnKeyDown(new MacKeyEventArgs(MacKey.V, MacKeyModifiers.Control));
        Assert.Equal("123456", otp.Code);
        Assert.True(otp.IsComplete);
        Assert.Equal(new[] { "123456" }, completedCodes);

        // Render 6-digit Liquid Glass boxes + 3-3 midpoint dash
        RecordingCanvas canvas = LayoutAndRender(otp, 340f, 64f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(canvas.HasCommand("DrawBackdropBlur"));
        Assert.True(canvas.HasCommand("DrawLine")); // 3-3 midpoint separator dash
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "1");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "6");

        // Masked mode renders security bullets instead of raw digits
        otp.IsMasked = true;
        RecordingCanvas maskedCanvas = LayoutAndRender(otp, 340f, 64f, MacTheme.Dark(MacVisualStyle.Classic));
        Assert.Equal(6, maskedCanvas.Records.Count(r => r.Command == "DrawText" && r.Detail == "\u2022"));
        Assert.True(changedCodes.Count >= 3);
    }

    // -------------------------------------------------------------------------
    // 5. MacFileUploadDragger
    // -------------------------------------------------------------------------

    [Fact]
    public void MacFileUploadDragger_FiltersExtensionsManagesFilesFiresBrowseAndRendersChips()
    {
        var dragger = new MacFileUploadDragger("Upload Assets", "PNG or PDF only")
        {
            AcceptedExtensions = new[] { ".png", "pdf" }
        };

        int browseClicks = 0;
        var lastCount = -1;
        dragger.BrowseClicked += () => browseClicks++;
        dragger.FilesChanged += files => lastCount = files.Count;

        // Add mixed extensions & duplicates -> only accepted unique files kept
        dragger.AddFiles(new[]
        {
            "/Users/dev/icon.png",
            "/Users/dev/spec.PDF",
            "/Users/dev/script.exe",
            "/Users/dev/ICON.PNG"
        });

        Assert.Equal(2, dragger.Files.Count);
        Assert.Equal(2, lastCount);

        // Render with IsDragOver active and verify dashed border + upload icon + file chips + SaveDepth == 0
        dragger.IsDragOver = true;
        RecordingCanvas canvas = LayoutAndRender(dragger, 420f, 220f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(canvas.HasCommand("DrawBackdropBlur"));
        Assert.True(canvas.CountCommands("DrawPath") >= 2); // dashed border + cloud upload + document/close glyphs
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Upload Assets");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "icon.png");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "spec.PDF");

        // Clicking drop zone fires BrowseClicked
        MacPoint zonePt = new(210f, 60f);
        dragger.OnPointerPressed(new MacPointerEventArgs(zonePt, MacPointerButton.Left));
        dragger.OnPointerReleased(new MacPointerEventArgs(zonePt, MacPointerButton.Left));
        Assert.Equal(1, browseClicks);

        // Keyboard Enter fires BrowseClicked when focused
        MacWindowRoot draggerRoot = HostInWindow(dragger, out _);
        draggerRoot.FocusManager.SetFocus(dragger);
        dragger.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(2, browseClicks);

        // RemoveFile & ClearFiles
        Assert.True(dragger.RemoveFile("/Users/dev/icon.png"));
        Assert.Single(dragger.Files);
        Assert.Equal(1, lastCount);

        dragger.ClearFiles();
        Assert.Empty(dragger.Files);
        Assert.Equal(0, lastCount);
    }

    // -------------------------------------------------------------------------
    // 6. MacSearchHighlightText
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSearchHighlightText_CountsMatchesAndDrawsMacOSYellowHighlightCapsules()
    {
        var highlight = new MacSearchHighlightText(
            text: "macOS Tahoe brings Liquid Glass to macOS apps on Mac.",
            highlightQuery: "macOS");

        Assert.Equal(2, highlight.MatchCount);

        // Light mode draws macOS Find yellow (#FFE500) rounded capsules behind both matches
        RecordingCanvas lightCanvas = LayoutAndRender(highlight, 420f, 36f, MacTheme.Light());
        MacColor lightYellow = MacColor.FromHex("#FFE500");
        Assert.Equal(2, lightCanvas.Records.Count(r => r.Command == "DrawRoundRect" && r.Color == lightYellow));
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == highlight.Text);

        // Dark mode uses Dark Find yellow (#D4A100)
        RecordingCanvas darkCanvas = LayoutAndRender(highlight, 420f, 36f, MacTheme.Dark());
        MacColor darkYellow = MacColor.FromHex("#D4A100");
        Assert.Equal(2, darkCanvas.Records.Count(r => r.Command == "DrawRoundRect" && r.Color == darkYellow));

        // Empty query produces 0 matches and 0 highlight capsules
        highlight.HighlightQuery = string.Empty;
        Assert.Equal(0, highlight.MatchCount);
        RecordingCanvas emptyQueryCanvas = LayoutAndRender(highlight, 420f, 36f, MacTheme.Light());
        Assert.Equal(0, emptyQueryCanvas.CountCommands("DrawRoundRect"));
    }

    // -------------------------------------------------------------------------
    // 7. MacSelectableText
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSelectableText_SupportsSelectionHighlightingAndClipboardCopy()
    {
        var selectable = new MacSelectableText("Photorealistic macOS Liquid Glass");
        MacWindowRoot root = HostInWindow(selectable, out InMemoryClipboard clipboard, 400f, 80f);
        root.FocusManager.SetFocus(selectable);

        MacTextSelection? lastSelection = null;
        selectable.SelectionChanged += s => lastSelection = s;

        // Ctrl+A selects entire label
        selectable.OnKeyDown(new MacKeyEventArgs(MacKey.A, MacKeyModifiers.Control));
        Assert.Equal("Photorealistic macOS Liquid Glass", selectable.SelectedText);
        Assert.NotNull(lastSelection);
        Assert.False(lastSelection!.Value.IsEmpty);

        // Ctrl+C copies selected text into InMemoryClipboard
        selectable.OnKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control));
        Assert.Equal("Photorealistic macOS Liquid Glass", clipboard.GetText());

        // Renders selection highlight pill behind text with SaveDepth == 0
        RecordingCanvas selectedCanvas = LayoutAndRender(selectable, 360f, 40f, MacTheme.Light());
        Assert.True(selectedCanvas.HasCommand("DrawRoundRect"));
        Assert.Contains(selectedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Photorealistic macOS Liquid Glass");

        // Home + Shift+Right selects a sub-range and copies only that slice
        selectable.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        for (int i = 0; i < 14; i++)
            selectable.OnKeyDown(new MacKeyEventArgs(MacKey.Right, MacKeyModifiers.Shift));
        Assert.Equal("Photorealistic", selectable.SelectedText);

        selectable.OnKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control));
        Assert.Equal("Photorealistic", clipboard.GetText());

        // Escape clears selection
        selectable.OnKeyDown(new MacKeyEventArgs(MacKey.Escape));
        Assert.True(selectable.Selection.IsEmpty);
    }
}
