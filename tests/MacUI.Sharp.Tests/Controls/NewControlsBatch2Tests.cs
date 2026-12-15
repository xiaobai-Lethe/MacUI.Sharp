using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Controls;

public sealed class NewControlsBatch2Tests
{
    private static MacWindowRoot HostInWindow(
        MacElement content,
        out InMemoryClipboard clipboard,
        float width = 640f,
        float height = 360f,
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
        float width = 640f,
        float height = 320f,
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
    // 1. MacCodeEditor & MacCodeSyntaxTokenizer
    // -------------------------------------------------------------------------

    [Fact]
    public void MacCodeSyntaxTokenizer_HighlightsCSharpJsonXmlSqlAndMarkdownAccurately()
    {
        // C# single-line & multi-line block comment
        string csharpDoc =
            "#region Demo\n" +
            "/* block comment start\n" +
            "   still inside comment */\n" +
            "public sealed class MacThemeDemo { int count = 42; string s = \"Xcode\"; // tail\n";
        IReadOnlyList<IReadOnlyList<MacCodeToken>> csLines = MacCodeSyntaxTokenizer.TokenizeDocument(csharpDoc, MacCodeLanguage.CSharp);
        Assert.Equal(5, csLines.Count);
        Assert.Contains(csLines[0], t => t.Kind == MacCodeTokenKind.Preprocessor);
        Assert.Contains(csLines[1], t => t.Kind == MacCodeTokenKind.Comment);
        Assert.Contains(csLines[2], t => t.Kind == MacCodeTokenKind.Comment);
        Assert.Contains(csLines[3], t => t.Kind == MacCodeTokenKind.Keyword);
        Assert.Contains(csLines[3], t => t.Kind == MacCodeTokenKind.TypeName);
        Assert.Contains(csLines[3], t => t.Kind == MacCodeTokenKind.Number);
        Assert.Contains(csLines[3], t => t.Kind == MacCodeTokenKind.String);
        Assert.Contains(csLines[3], t => t.Kind == MacCodeTokenKind.Comment);

        // JSON property key vs string value, number, boolean/null literals
        string jsonLine = "{\"theme\": \"LiquidGlass\", \"radius\": 12.5, \"glass\": true, \"empty\": null}";
        IReadOnlyList<MacCodeToken> jsonTokens = MacCodeSyntaxTokenizer.TokenizeLine(jsonLine, MacCodeLanguage.Json);
        Assert.Contains(jsonTokens, t => t.Kind == MacCodeTokenKind.PropertyKey && jsonLine.Substring(t.Start, t.Length) == "\"theme\"");
        Assert.Contains(jsonTokens, t => t.Kind == MacCodeTokenKind.String && jsonLine.Substring(t.Start, t.Length) == "\"LiquidGlass\"");
        Assert.Contains(jsonTokens, t => t.Kind == MacCodeTokenKind.Number && jsonLine.Substring(t.Start, t.Length) == "12.5");
        Assert.Contains(jsonTokens, t => t.Kind == MacCodeTokenKind.Keyword && jsonLine.Substring(t.Start, t.Length) == "true");
        Assert.Contains(jsonTokens, t => t.Kind == MacCodeTokenKind.Keyword && jsonLine.Substring(t.Start, t.Length) == "null");

        // XML tags, attributes, strings, and multi-line comments
        string xmlDoc =
            "<?xml version=\"1.0\"?>\n" +
            "<!-- multi\n" +
            "     comment -->\n" +
            "<Window Title=\"MacUI\" Width=\"800\" />";
        IReadOnlyList<IReadOnlyList<MacCodeToken>> xmlLines = MacCodeSyntaxTokenizer.TokenizeDocument(xmlDoc, MacCodeLanguage.Xml);
        Assert.Contains(xmlLines[0], t => t.Kind == MacCodeTokenKind.Preprocessor);
        Assert.Contains(xmlLines[1], t => t.Kind == MacCodeTokenKind.Comment);
        Assert.Contains(xmlLines[2], t => t.Kind == MacCodeTokenKind.Comment);
        Assert.Contains(xmlLines[3], t => t.Kind == MacCodeTokenKind.Tag);
        Assert.Contains(xmlLines[3], t => t.Kind == MacCodeTokenKind.Attribute);
        Assert.Contains(xmlLines[3], t => t.Kind == MacCodeTokenKind.String);

        // SQL keywords, types, strings, numbers, and -- comments
        string sqlLine = "SELECT Id, CAST(Name AS VARCHAR) FROM Users WHERE Score >= 95 AND Status = 'Active' -- ok";
        IReadOnlyList<MacCodeToken> sqlTokens = MacCodeSyntaxTokenizer.TokenizeLine(sqlLine, MacCodeLanguage.Sql);
        Assert.Contains(sqlTokens, t => t.Kind == MacCodeTokenKind.Keyword && sqlLine.Substring(t.Start, t.Length) == "SELECT");
        Assert.Contains(sqlTokens, t => t.Kind == MacCodeTokenKind.TypeName && sqlLine.Substring(t.Start, t.Length) == "VARCHAR");
        Assert.Contains(sqlTokens, t => t.Kind == MacCodeTokenKind.Number && sqlLine.Substring(t.Start, t.Length) == "95");
        Assert.Contains(sqlTokens, t => t.Kind == MacCodeTokenKind.String && sqlLine.Substring(t.Start, t.Length) == "'Active'");
        Assert.Contains(sqlTokens, t => t.Kind == MacCodeTokenKind.Comment);

        // Markdown headings, inline code, bold, and fenced code blocks
        string mdDoc = "# MacUI.Sharp\nUse `MacCodeEditor` with **Xcode** colors.\n```csharp\nvar x = 1;\n```";
        IReadOnlyList<IReadOnlyList<MacCodeToken>> mdLines = MacCodeSyntaxTokenizer.TokenizeDocument(mdDoc, MacCodeLanguage.Markdown);
        Assert.Contains(mdLines[0], t => t.Kind == MacCodeTokenKind.Heading);
        Assert.Contains(mdLines[1], t => t.Kind == MacCodeTokenKind.InlineCode);
        Assert.Contains(mdLines[1], t => t.Kind == MacCodeTokenKind.Keyword);
        Assert.Contains(mdLines[2], t => t.Kind == MacCodeTokenKind.Preprocessor);
        Assert.Contains(mdLines[3], t => t.Kind == MacCodeTokenKind.InlineCode);
        Assert.Contains(mdLines[4], t => t.Kind == MacCodeTokenKind.Preprocessor);

        // Xcode Light vs Xcode Dark palettes are distinct
        MacColor lightKw = MacCodeSyntaxTokenizer.ResolveTokenColor(MacCodeTokenKind.Keyword, MacTheme.Light());
        MacColor darkKw = MacCodeSyntaxTokenizer.ResolveTokenColor(MacCodeTokenKind.Keyword, MacTheme.Dark());
        Assert.NotEqual(lightKw, darkKw);
    }

    [Fact]
    public void MacCodeEditor_SupportsEditingAutoIndentTabUndoRedoClipboardAndEvents()
    {
        var editor = new MacCodeEditor
        {
            Language = MacCodeLanguage.CSharp,
            TabSize = 4,
            ShowLineNumbers = true,
            HighlightCurrentLine = true
        };

        var textChanges = new List<string>();
        var caretMoves = new List<(int Line, int Column)>();
        editor.TextChanged += t => textChanges.Add(t);
        editor.CaretMoved += (line, col) => caretMoves.Add((line, col));

        MacWindowRoot root = HostInWindow(editor, out InMemoryClipboard clipboard, 600f, 300f);
        root.FocusManager.SetFocus(editor);
        Assert.True(editor.IsFocused);

        // Tab inserts 4 spaces + text input + Enter preserves indentation and adds extra level after '{'
        editor.OnKeyDown(new MacKeyEventArgs(MacKey.Tab));
        editor.OnTextInput(new MacTextInputEventArgs("if (ok) {"));
        Assert.Equal("    if (ok) {", editor.Text);
        Assert.Equal(0, editor.CaretLine);
        Assert.Equal(13, editor.CaretColumn);

        editor.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal("    if (ok) {\n        ", editor.Text);
        Assert.Equal(1, editor.CaretLine);
        Assert.Equal(8, editor.CaretColumn);
        Assert.Equal(2, editor.LineCount);

        // Type statement then press Enter -> preserves 8 spaces of indentation
        editor.OnTextInput(new MacTextInputEventArgs("return;"));
        editor.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal("    if (ok) {\n        return;\n        ", editor.Text);
        Assert.Equal(2, editor.CaretLine);
        Assert.Equal(8, editor.CaretColumn);

        // Undo & Redo restore text and caret position
        Assert.True(editor.CanUndo);
        editor.OnKeyDown(new MacKeyEventArgs(MacKey.Z, MacKeyModifiers.Control));
        Assert.Equal("    if (ok) {\n        return;", editor.Text);
        Assert.Equal(1, editor.CaretLine);
        Assert.True(editor.CanRedo);

        editor.OnKeyDown(new MacKeyEventArgs(MacKey.Y, MacKeyModifiers.Control));
        Assert.Equal("    if (ok) {\n        return;\n        ", editor.Text);

        // Ctrl+A / Ctrl+C / Ctrl+X / Ctrl+V clipboard round-trip
        editor.OnKeyDown(new MacKeyEventArgs(MacKey.A, MacKeyModifiers.Control));
        editor.OnKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control));
        Assert.Equal(editor.Text, clipboard.GetText());

        editor.OnKeyDown(new MacKeyEventArgs(MacKey.X, MacKeyModifiers.Control));
        Assert.Equal(string.Empty, editor.Text);

        editor.OnKeyDown(new MacKeyEventArgs(MacKey.V, MacKeyModifiers.Control));
        Assert.Equal("    if (ok) {\n        return;\n        ", editor.Text);

        // Home/End/Up/Down navigation
        editor.OnKeyDown(new MacKeyEventArgs(MacKey.Up));
        Assert.Equal(1, editor.CaretLine);
        editor.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        Assert.Equal(0, editor.CaretColumn);
        editor.OnKeyDown(new MacKeyEventArgs(MacKey.End));
        Assert.Equal(15, editor.CaretColumn);

        // ReadOnly blocks mutations
        editor.IsReadOnly = true;
        string snapshot = editor.Text;
        editor.OnTextInput(new MacTextInputEventArgs("blocked"));
        editor.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
        Assert.Equal(snapshot, editor.Text);

        Assert.NotEmpty(textChanges);
        Assert.NotEmpty(caretMoves);
    }

    [Fact]
    public void MacCodeEditor_FindsMatchingBracketsHighlightsQueriesAndVirtualizesTenThousandLines()
    {
        var editor = new MacCodeEditor
        {
            Language = MacCodeLanguage.CSharp,
            Text = "var result = Compute((1 + 2), items[0]);",
            HighlightQuery = "compute"
        };

        // Case-insensitive search match count
        Assert.Equal(1, editor.HighlightMatchCount);

        // Matching nested parentheses when caret sits on outer '('
        int outerParen = editor.Text.IndexOf('(');
        editor.CaretIndex = outerParen;
        Assert.True(editor.TryFindMatchingBracket(out int srcIdx, out int matchIdx));
        Assert.Equal(outerParen, srcIdx);
        Assert.Equal(editor.Text.LastIndexOf(')'), matchIdx);

        // Matching brackets when caret sits on ']' and immediately after outer ')'
        int closeSquare = editor.Text.IndexOf(']');
        editor.CaretIndex = closeSquare;
        Assert.True(editor.TryFindMatchingBracket(out int sqSrc, out int sqMatch));
        Assert.Equal(closeSquare, sqSrc);
        Assert.Equal(editor.Text.IndexOf('['), sqMatch);

        int outerCloseParen = editor.Text.LastIndexOf(')');
        editor.CaretIndex = outerCloseParen + 1; // sits on ';', falls back to preceding ')'
        Assert.True(editor.TryFindMatchingBracket(out int parenSrc, out int parenMatch));
        Assert.Equal(outerCloseParen, parenSrc);
        Assert.Equal(outerParen, parenMatch);

        // Render with brackets & query highlights in Light LiquidGlass & Dark Classic
        RecordingCanvas lightCanvas = LayoutAndRender(editor, 560f, 180f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(lightCanvas.HasCommand("DrawBackdropBlur"));
        Assert.True(lightCanvas.HasCommand("DrawText"));

        RecordingCanvas darkCanvas = LayoutAndRender(editor, 560f, 180f, MacTheme.Dark(MacVisualStyle.Classic));
        Assert.True(darkCanvas.HasCommand("DrawText"));

        // 10,000-line virtualized stress test: only visible lines should be drawn!
        var sb = new StringBuilder(300000);
        for (int i = 1; i <= 10000; i++)
        {
            if (i > 1) sb.Append('\n');
            sb.Append("public int Line");
            sb.Append(i.ToString(CultureInfo.InvariantCulture));
            sb.Append(" = ");
            sb.Append(i.ToString(CultureInfo.InvariantCulture));
            sb.Append(';');
        }

        editor.HighlightQuery = null;
        editor.Text = sb.ToString();
        Assert.Equal(10000, editor.LineCount);

        RecordingCanvas virtTop = LayoutAndRender(editor, 640f, 220f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        int drawTextCount = virtTop.CountCommands("DrawText");
        Assert.True(drawTextCount > 0 && drawTextCount < 400,
            "Virtualized editor should only draw visible lines, not all 10,000 lines.");
        Assert.Contains(virtTop.Records, r => r.Command == "DrawText" && r.Detail == "1");
        Assert.DoesNotContain(virtTop.Records, r => r.Command == "DrawText" && r.Detail == "9995");

        // Scroll deep down into the 10,000-line file and verify late lines render cleanly
        editor.ScrollOffsetY = 9500f * 20f;
        RecordingCanvas virtDeep = LayoutAndRender(editor, 640f, 220f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.DoesNotContain(virtDeep.Records, r => r.Command == "DrawText" && r.Detail == "1");
        Assert.True(virtDeep.CountCommands("DrawText") < 400);
    }

    // -------------------------------------------------------------------------
    // 2. MacPropertyGrid
    // -------------------------------------------------------------------------

    [Fact]
    public void MacPropertyGrid_SupportsCategoryCollapseSearchFilterInteractiveEditorsAndRendering()
    {
        var grid = new MacPropertyGrid
        {
            ShowSearchBox = true,
            ShowDescriptionFooter = true
        };

        var titleItem = new MacPropertyItem("title", "Title", "General", MacPropertyKind.Text, "Hello", "Window title text.");
        var visibleItem = new MacPropertyItem("visible", "Visible", "General", MacPropertyKind.Toggle, true, "Controls element visibility.");
        var radiusItem = new MacPropertyItem("radius", "Corner Radius", "Appearance", MacPropertyKind.Number, 12, "Squircle radius.", minValue: 0f, maxValue: 32f, step: 2f, unit: "px");
        var opacityItem = new MacPropertyItem("opacity", "Opacity", "Appearance", MacPropertyKind.Slider, 80f, "Surface alpha.", minValue: 0f, maxValue: 100f, step: 5f, unit: "%");
        var styleItem = new MacPropertyItem("style", "Visual Style", "Appearance", MacPropertyKind.Choice, "Classic", "macOS style generation.", choices: new[] { "Classic", "Liquid Glass" });
        var accentItem = new MacPropertyItem("accent", "Tint", "Appearance", MacPropertyKind.Color, MacColor.FromHex("#007AFF"), "Accent tint color.");
        var idItem = new MacPropertyItem("id", "Object ID", "Diagnostics", MacPropertyKind.ReadOnly, "0x7F001", "Immutable runtime handle.");

        grid.AddItem(titleItem)
            .AddItem(visibleItem)
            .AddItem(radiusItem)
            .AddItem(opacityItem)
            .AddItem(styleItem)
            .AddItem(accentItem)
            .AddItem(idItem);

        var valueChanges = new List<(string Key, object? Value)>();
        var selectionChanges = new List<string?>();
        grid.PropertyValueChanged += (item, val) => valueChanges.Add((item.Key, val));
        grid.SelectedPropertyChanged += item => selectionChanges.Add(item?.Key);

        MacWindowRoot root = HostInWindow(grid, out _, 380f, 440f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        root.FocusManager.SetFocus(grid);

        Assert.Equal(7, grid.GetVisibleItems().Count);
        Assert.Equal(3, grid.GetCategories().Count);

        // Collapsing a category hides its properties cleanly
        Assert.True(grid.ToggleCategory("Appearance"));
        Assert.True(grid.IsCategoryCollapsed("Appearance"));
        Assert.Equal(3, grid.GetVisibleItems().Count);
        Assert.DoesNotContain(grid.GetVisibleItems(), p => p.Key == "radius");

        // Clicking the collapsed category header expands it again
        Assert.True(grid.TryGetCategoryHeaderRect("Appearance", out MacRect appearanceHeader));
        grid.OnPointerPressed(new MacPointerEventArgs(appearanceHeader.Center, MacPointerButton.Left));
        Assert.False(grid.IsCategoryCollapsed("Appearance"));
        Assert.Equal(7, grid.GetVisibleItems().Count);

        // Search filtering narrows visible rows case-insensitively
        grid.SearchQuery = "radius";
        IReadOnlyList<MacPropertyItem> filtered = grid.GetVisibleItems();
        Assert.Single(filtered);
        Assert.Equal("radius", filtered[0].Key);

        grid.SearchQuery = string.Empty;
        Assert.Equal(7, grid.GetVisibleItems().Count);

        // Interactive Toggle click flips boolean and raises PropertyValueChanged
        Assert.True(grid.TryGetEditorRect("visible", out MacRect toggleEditor));
        grid.OnPointerPressed(new MacPointerEventArgs(toggleEditor.Center, MacPointerButton.Left));
        Assert.Equal(false, visibleItem.Value);

        // Interactive Number stepper (+ and −) clicks
        Assert.True(grid.TryGetEditorRect("radius", out MacRect numberEditor));
        MacPoint plusClick = new(numberEditor.Right - 8f, numberEditor.CenterY);
        MacPoint minusClick = new(numberEditor.Right - 30f, numberEditor.CenterY);
        grid.OnPointerPressed(new MacPointerEventArgs(plusClick, MacPointerButton.Left));
        Assert.Equal(14, radiusItem.Value);
        grid.OnPointerPressed(new MacPointerEventArgs(minusClick, MacPointerButton.Left));
        Assert.Equal(12, radiusItem.Value);

        // Interactive Choice click opens real frosted dropdown menu (V0.8-RC3)
        Assert.True(grid.TryGetEditorRect("style", out MacRect choiceEditor));
        grid.OnPointerPressed(new MacPointerEventArgs(choiceEditor.Center, MacPointerButton.Left));
        Assert.True(grid.IsPopupOpen);
        Assert.NotNull(grid.ActiveChoiceMenu);
        Assert.True(grid.ActiveChoiceMenu!.InvokeItem(1));
        Assert.Equal("Liquid Glass", styleItem.Value);
        Assert.False(grid.IsPopupOpen);

        // Interactive Color click opens real frosted MacColorPicker popover (V0.8-RC3)
        Assert.True(grid.TryGetEditorRect("accent", out MacRect colorEditor));
        MacColor beforeColor = (MacColor)accentItem.Value!;
        grid.OnPointerPressed(new MacPointerEventArgs(colorEditor.Center, MacPointerButton.Left));
        Assert.True(grid.IsPopupOpen);
        Assert.NotNull(grid.ActiveColorPicker);
        grid.ActiveColorPicker!.SelectedColor = MacColor.FromHex("#FF2D55");
        Assert.NotEqual(beforeColor, accentItem.Value);
        grid.CloseActivePopup();

        // Interactive Slider drag
        Assert.True(grid.TryGetEditorRect("opacity", out MacRect sliderEditor));
        grid.OnPointerPressed(new MacPointerEventArgs(new MacPoint(sliderEditor.X + 8f, sliderEditor.CenterY), MacPointerButton.Left));
        grid.OnPointerMoved(new MacPointerEventArgs(new MacPoint(sliderEditor.X + 60f, sliderEditor.CenterY), MacPointerButton.Left));
        grid.OnPointerReleased(new MacPointerEventArgs(new MacPoint(sliderEditor.X + 60f, sliderEditor.CenterY), MacPointerButton.Left));
        Assert.True((float)opacityItem.Value! >= 0f && (float)opacityItem.Value! <= 100f);

        // Inline Text editing via click + OnTextInput + Backspace + Enter
        Assert.True(grid.TryGetEditorRect("title", out MacRect textEditor));
        grid.OnPointerPressed(new MacPointerEventArgs(textEditor.Center, MacPointerButton.Left));
        Assert.True(grid.IsEditingText);
        grid.OnTextInput(new MacTextInputEventArgs("!"));
        Assert.Equal("Hello!", titleItem.Value);
        grid.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
        Assert.Equal("Hello", titleItem.Value);
        grid.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.False(grid.IsEditingText);

        // ReadOnly property cannot be mutated but updates SelectedProperty for footer description
        Assert.False(grid.SetPropertyValue("id", "mutated"));
        Assert.Equal("0x7F001", idItem.Value);
        grid.SelectedProperty = idItem;

        // Render in all 4 theme combinations & check localized search placeholder
        string previousLang = MacLocalization.Current.CurrentLanguage;
        try
        {
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;
            RecordingCanvas lightGlass = LayoutAndRender(grid, 380f, 440f, MacTheme.Light(MacVisualStyle.LiquidGlass));
            Assert.True(lightGlass.HasCommand("DrawBackdropBlur"));
            Assert.Contains(lightGlass.Records, r => r.Command == "DrawText" && r.Detail == "Immutable runtime handle.");
            Assert.Contains(lightGlass.Records, r => r.Command == "DrawText" && r.Detail == "Filter properties...");

            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;
            RecordingCanvas darkClassic = LayoutAndRender(grid, 380f, 440f, MacTheme.Dark(MacVisualStyle.Classic));
            Assert.Contains(darkClassic.Records, r => r.Command == "DrawText" && r.Detail == "过滤属性...");
        }
        finally
        {
            MacLocalization.Current.CurrentLanguage = previousLang;
        }

        Assert.True(valueChanges.Count >= 6);
        Assert.NotEmpty(selectionChanges);
    }

    // -------------------------------------------------------------------------
    // 3. MacSvgPathParser, MacSvgPresets & MacSvgIcon
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSvgPathParser_ParsesAllSvgCommandsCompactSyntaxAndEllipticalArcs()
    {
        // M/m (with implicit L/l), L/l, H/h, V/v, C/c, S/s, Q/q, T/t, A/a, Z/z
        string complexPath =
            "M 0 0 10 0 l 0 10 H 20 h -5 V 20 v -5 " +
            "C 16 15 18 17 20 20 s 4 5 6 0 " +
            "Q 28 -4 30 0 t 4 0 " +
            "A 5 5 0 0 1 44 0 a5 5 0 01-5 5 Z";

        MacVectorPath parsed = MacSvgPathParser.Parse(complexPath);
        Assert.True(parsed.Commands.Count >= 14);
        Assert.Contains(parsed.Commands, c => c.Verb == MacPathVerb.MoveTo);
        Assert.Contains(parsed.Commands, c => c.Verb == MacPathVerb.LineTo);
        Assert.Contains(parsed.Commands, c => c.Verb == MacPathVerb.CubicTo);
        Assert.Contains(parsed.Commands, c => c.Verb == MacPathVerb.QuadTo);
        Assert.Contains(parsed.Commands, c => c.Verb == MacPathVerb.Close);

        // Verify smooth cubic reflection (S after C): C(16,15, 18,17, 20,20) -> reflected cp1 = (2*20 - 18, 2*20 - 17) = (22, 23)
        MacPathCommand smoothCubic = parsed.Commands.First(c =>
            c.Verb == MacPathVerb.CubicTo &&
            Math.Abs(c.X1 - 22f) < 0.01f &&
            Math.Abs(c.Y1 - 23f) < 0.01f);
        Assert.Equal(26f, smoothCubic.X3, precision: 2);
        Assert.Equal(20f, smoothCubic.Y3, precision: 2);

        // Verify smooth quadratic reflection (T after Q): Q(28,-4, 30,0) -> reflected cp = (2*30 - 28, 2*0 - (-4)) = (32, 4)
        MacPathCommand smoothQuad = parsed.Commands.First(c =>
            c.Verb == MacPathVerb.QuadTo &&
            Math.Abs(c.X1 - 32f) < 0.01f &&
            Math.Abs(c.Y1 - 4f) < 0.01f);
        Assert.Equal(34f, smoothQuad.X2, precision: 2);
        Assert.Equal(0f, smoothQuad.Y2, precision: 2);

        // Compact negative numbers, chained decimals, and scientific notation
        MacVectorPath compact = MacSvgPathParser.Parse("M10-5L.5.5l1e-3-2.5E+1z");
        Assert.Equal(4, compact.Commands.Count);
        Assert.Equal(MacPathVerb.MoveTo, compact.Commands[0].Verb);
        Assert.Equal(10f, compact.Commands[0].X1, precision: 3);
        Assert.Equal(-5f, compact.Commands[0].Y1, precision: 3);
        Assert.Equal(0.5f, compact.Commands[1].X1, precision: 3);
        Assert.Equal(0.5f, compact.Commands[1].Y1, precision: 3);
        Assert.Equal(0.501f, compact.Commands[2].X1, precision: 3);
        Assert.Equal(-24.5f, compact.Commands[2].Y1, precision: 3);
        Assert.Equal(MacPathVerb.Close, compact.Commands[3].Verb);

        // Malformed path input terminates cleanly without throwing
        MacVectorPath malformed = MacSvgPathParser.Parse("M10 10 L-. ??? Z");
        Assert.NotEmpty(malformed.Commands);
    }

    [Fact]
    public void MacSvgPresets_ContainsAtLeast26CuratedPresetsAndAllParseCleanly()
    {
        Assert.True(MacSvgPresets.All.Count >= 26);
        Assert.Equal(MacSvgPresets.All.Count, MacSvgPresets.Names.Count);

        string[] requiredNames =
        {
            "Sparkles", "Command", "Layers", "Cpu", "Globe", "Shield", "Terminal", "Code",
            "Folder", "FileCode", "Palette", "Sliders", "Search", "Bell", "Heart", "Star",
            "Bolt", "Cloud", "Lock", "Unlock", "Play", "Pause", "Camera", "Compass",
            "Rocket", "CheckCircle"
        };

        for (int i = 0; i < requiredNames.Length; i++)
        {
            string name = requiredNames[i];
            Assert.True(MacSvgPresets.TryGet(name, out string d), "Missing preset: " + name);
            Assert.True(MacSvgPresets.TryGet(name.ToLowerInvariant(), out string lowerD));
            Assert.Equal(d, lowerD);

            MacVectorPath path = MacSvgPathParser.Parse(d);
            Assert.True(path.Commands.Count >= 3, "Preset produced too few path commands: " + name);

            for (int c = 0; c < path.Commands.Count; c++)
            {
                MacPathCommand cmd = path.Commands[c];
                Assert.False(float.IsNaN(cmd.X1) || float.IsInfinity(cmd.X1));
                Assert.False(float.IsNaN(cmd.Y1) || float.IsInfinity(cmd.Y1));
                Assert.False(float.IsNaN(cmd.X2) || float.IsInfinity(cmd.X2));
                Assert.False(float.IsNaN(cmd.Y2) || float.IsInfinity(cmd.Y2));
                Assert.False(float.IsNaN(cmd.X3) || float.IsInfinity(cmd.X3));
                Assert.False(float.IsNaN(cmd.Y3) || float.IsInfinity(cmd.Y3));
            }
        }
    }

    [Fact]
    public void MacSvgIcon_CachesParsedPathScalesAspectRatioAndRendersInLightAndDarkModes()
    {
        var icon = new MacSvgIcon("Sparkles", 24f);
        MacVectorPath firstParse = icon.ParsedPath;
        Assert.NotEmpty(firstParse.Commands);
        Assert.Same(firstParse, icon.ParsedPath);

        // Changing PresetName invalidates parsed cache cleanly
        icon.PresetName = "Rocket";
        MacVectorPath secondParse = icon.ParsedPath;
        Assert.NotSame(firstParse, secondParse);
        Assert.NotEmpty(secondParse.Commands);

        // Render in Light stroke mode (uses EffectiveTheme.LabelColor by default)
        RecordingCanvas lightCanvas = LayoutAndRender(icon, 64f, 32f, MacTheme.Light(MacVisualStyle.Classic));
        DrawRecord lightDraw = Assert.Single(lightCanvas.Records, r => r.Command == "DrawPath");
        Assert.Equal(MacTheme.Light().LabelColor, lightDraw.Color);
        // Preserves 1:1 aspect ratio inside 64x32 bounds (centered horizontally around x=32)
        Assert.True(lightDraw.Bounds.Left >= 15f && lightDraw.Bounds.Right <= 49f);

        // Render in Dark Liquid Glass solid fill mode with gradient & rotation
        icon.UseStrokeMode = false;
        icon.GradientBrush = MacLinearGradientBrush.Vertical(MacColor.FromHex("#5AC8FA"), MacColor.FromHex("#007AFF"));
        icon.RotationDegrees = 45f;

        RecordingCanvas darkCanvas = LayoutAndRender(icon, 40f, 40f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(darkCanvas.HasCommand("Rotate"));
        Assert.True(darkCanvas.HasCommand("DrawPath"));
        Assert.Equal(0, darkCanvas.SaveDepth);
    }
}
