using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave2;

public sealed class SelectorsTests
{
    private static MacWindowRoot HostInWindow(
        MacElement content,
        float width = 640f,
        float height = 420f,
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
        float width = 320f,
        float height = 44f,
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
    // 1. MacPopUpButton & MacComboBox
    // -------------------------------------------------------------------------

    [Fact]
    public void MacPopUpButton_And_MacComboBox_HandlePopupSelectionDisabledItemsAndKeyboard()
    {
        var popUp = new MacPopUpButton("Choose Region")
            .AddItem("us", "United States", group: "Americas", icon: MacIconGlyph.Overview)
            .AddItem("ca", "Canada", group: "Americas", isEnabled: false)
            .AddItem("jp", "Japan", group: "Asia");

        MacSelectOption? lastSelected = null;
        var openEvents = new List<bool>();
        popUp.SelectionChanged += opt => lastSelected = opt;
        popUp.OpenChanged += open => openEvents.Add(open);

        MacWindowRoot root = HostInWindow(popUp);

        // Disabled option cannot be selected
        popUp.Select(1);
        Assert.Equal(-1, popUp.SelectedIndex);
        Assert.Null(popUp.SelectedOption);

        // Space opens frosted dropdown inside MacPopupLayer
        popUp.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
        Assert.True(popUp.IsOpen);
        Assert.True(root.PopupLayer.HasOpenPopups);

        RecordingCanvas openCanvas = RenderRootBalanced(root);
        Assert.True(openCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(openCanvas.Records, r => r.Command == "DrawText" && r.Detail == "United States");
        Assert.Contains(openCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Japan");

        // Down skips disabled "Canada" (index 1) and lands on "Japan" (index 2); Enter selects & closes
        popUp.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        popUp.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.False(popUp.IsOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);
        Assert.Equal(2, popUp.SelectedIndex);
        Assert.Equal("jp", popUp.SelectedValue);
        Assert.Equal("Japan", lastSelected?.Label);
        Assert.Equal(new[] { true, false }, openEvents);

        // MacComboBox defaults to SingleChevronCapsule and supports type-to-select
        var combo = new MacComboBox("Select Engine")
            .AddItem("skia", "Skia")
            .AddItem("metal", "Metal")
            .AddItem("vulkan", "Vulkan");

        Assert.Equal(MacPopUpIndicatorStyle.SingleChevronCapsule, combo.IndicatorStyle);
        combo.OnTextInput(new MacTextInputEventArgs("M"));
        Assert.Equal("metal", combo.SelectedValue);

        RecordingCanvas comboCanvas = LayoutAndRender(combo, 220f, 32f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(comboCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Metal");
    }

    // -------------------------------------------------------------------------
    // 2. MacEditableComboBox
    // -------------------------------------------------------------------------

    [Fact]
    public void MacEditableComboBox_FiltersOnTypeSelectsOptionAndSupportsFreeformSubmit()
    {
        var editable = new MacEditableComboBox("Font Family")
            .AddItem("sf", "SF Pro Display")
            .AddItem("sfmono", "SF Mono")
            .AddItem("ny", "New York")
            .AddItem("menlo", "Menlo");

        string? submitted = null;
        editable.Submitted += t => submitted = t;

        MacWindowRoot root = HostInWindow(editable);
        root.FocusManager.SetFocus(editable);

        // Typing filters live and auto-opens dropdown
        editable.OnTextInput(new MacTextInputEventArgs("SF"));
        Assert.Equal("SF", editable.Text);
        Assert.True(editable.IsOpen);
        Assert.Equal(2, editable.FilteredItems.Count);
        Assert.True(root.PopupLayer.HasOpenPopups);

        RecordingCanvas openCanvas = RenderRootBalanced(root);
        Assert.Contains(openCanvas.Records, r => r.Command == "DrawText" && r.Detail == "SF Mono");

        // Down highlights "SF Mono" (index 1) and Enter selects it
        editable.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        editable.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.False(editable.IsOpen);
        Assert.Equal("SF Mono", editable.Text);
        Assert.Equal("sfmono", editable.SelectedValue);

        // Typing custom non-matching text & pressing Enter fires Submitted with null SelectedOption
        editable.Text = "CustomFont";
        editable.CloseDropDown();
        editable.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal("CustomFont", submitted);
        Assert.Null(editable.SelectedOption);

        LayoutAndRender(editable, 240f, 32f, MacTheme.Dark(MacVisualStyle.Classic));
    }

    // -------------------------------------------------------------------------
    // 3. MacAutoCompleteBox
    // -------------------------------------------------------------------------

    [Fact]
    public void MacAutoCompleteBox_RanksPrefixAheadOfSubstringOpensDropdownAndSelectsSuggestion()
    {
        var auto = new MacAutoCompleteBox("Search cities...")
        {
            MaxSuggestions = 5,
            MinimumPrefixLength = 1
        };
        auto.AddItems(new[]
        {
            "San Francisco",
            "Santa Clara",
            "Cupertino",
            "Mountain View",
            "Los Angeles"
        });

        string? selectedCity = null;
        auto.ItemSelected += s => selectedCity = s;

        MacWindowRoot root = HostInWindow(auto);
        root.FocusManager.SetFocus(auto);

        // Query "an" matches "San Francisco", "Santa Clara", "Los Angeles" (substring), while "Cu" prefix-matches Cupertino
        auto.OnTextInput(new MacTextInputEventArgs("an"));
        Assert.True(auto.IsDropDownOpen);
        Assert.Equal(3, auto.FilteredItems.Count);

        RecordingCanvas dropCanvas = RenderRootBalanced(root);
        Assert.True(dropCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(dropCanvas.Records, r => r.Command == "DrawText" && r.Detail == "San Francisco");

        // Ranking check: add an item starting with "An" -> must rank ahead of mid-string "an" matches
        auto.AddItem("Anchorage");
        Assert.Equal("Anchorage", auto.FilteredItems[0]);

        // Down -> index 0 ("Anchorage"), Down -> index 1 ("San Francisco"), Enter -> selects & closes
        auto.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        auto.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        auto.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));

        Assert.Equal("San Francisco", selectedCity);
        Assert.Equal("San Francisco", auto.Text);
        Assert.False(auto.IsDropDownOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);
    }

    // -------------------------------------------------------------------------
    // 4. MacMultiSelect
    // -------------------------------------------------------------------------

    [Fact]
    public void MacMultiSelect_TogglesChipsDisplaysOverflowPillSupportsClearAndRendersCleanly()
    {
        var multi = new MacMultiSelect("Select frameworks...")
        {
            MaxVisibleTags = 2,
            ShowClearButton = true
        };
        multi
            .AddItem("net48", ".NET 4.8")
            .AddItem("net8", ".NET 8")
            .AddItem("net9", ".NET 9")
            .AddItem("net10", ".NET 10", isEnabled: false);

        var changeCount = 0;
        multi.SelectionChanged += _ => changeCount++;

        MacWindowRoot root = HostInWindow(multi);

        multi.ToggleValue("net48");
        multi.ToggleValue("net8");
        multi.ToggleValue("net9");
        multi.ToggleValue("net10"); // disabled -> ignored

        Assert.Equal(new[] { "net48", "net8", "net9" }, multi.SelectedValues);
        Assert.Equal(3, multi.SelectedOptions.Count);
        Assert.Equal(3, changeCount);

        // MaxVisibleTags == 2 renders first 2 chips plus "+1" overflow badge
        RecordingCanvas chipCanvas = LayoutAndRender(multi, 320f, 36f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(chipCanvas.Records, r => r.Command == "DrawText" && r.Detail == ".NET 4.8");
        Assert.Contains(chipCanvas.Records, r => r.Command == "DrawText" && r.Detail == ".NET 8");
        Assert.Contains(chipCanvas.Records, r => r.Command == "DrawText" && r.Detail == "+1");

        // Open checkbox dropdown inside MacPopupLayer and verify balanced render
        multi.OpenDropDown();
        Assert.True(multi.IsOpen);
        Assert.True(root.PopupLayer.HasOpenPopups);
        RenderRootBalanced(root);
        multi.CloseDropDown();

        // Backspace removes last selected tag ("net9")
        multi.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
        Assert.Equal(new[] { "net48", "net8" }, multi.SelectedValues);

        // ClearSelection empties everything
        multi.ClearSelection();
        Assert.Empty(multi.SelectedValues);
    }

    // -------------------------------------------------------------------------
    // 5. MacTagInput
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTagInput_CommitsOnEnterAndCommaRemovesOnBackspaceAndEnforcesDuplicateControl()
    {
        var tagInput = new MacTagInput("Add label...")
        {
            AllowDuplicates = false,
            MaxTags = 4
        };

        var tagSnapshots = new List<IReadOnlyList<string>>();
        tagInput.TagsChanged += tags => tagSnapshots.Add(tags);

        // Type "swift" + Enter commits first tag
        tagInput.OnTextInput(new MacTextInputEventArgs("swift"));
        Assert.Equal("swift", tagInput.InputText);
        tagInput.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(new[] { "swift" }, tagInput.Tags);
        Assert.Equal(string.Empty, tagInput.InputText);

        // Comma-delimited text input commits multiple tags & rejects case-insensitive duplicate "SWIFT"
        tagInput.OnTextInput(new MacTextInputEventArgs("csharp,SWIFT,skia,"));
        Assert.Equal(new[] { "swift", "csharp", "skia" }, tagInput.Tags);
        Assert.Equal(string.Empty, tagInput.InputText);

        // Enabling AllowDuplicates allows duplicate commit up to MaxTags == 4
        tagInput.AllowDuplicates = true;
        Assert.True(tagInput.AddTag("swift"));
        Assert.Equal(4, tagInput.Tags.Count);
        Assert.False(tagInput.AddTag("overflow")); // blocked by MaxTags == 4

        // Backspace on empty InputText removes last tag
        tagInput.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
        Assert.Equal(new[] { "swift", "csharp", "skia" }, tagInput.Tags);

        RecordingCanvas canvas = LayoutAndRender(tagInput, 320f, 44f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "swift");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "csharp");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "skia");
        Assert.True(tagSnapshots.Count >= 4);
    }

    // -------------------------------------------------------------------------
    // 6. MacCheckBoxList
    // -------------------------------------------------------------------------

    [Fact]
    public void MacCheckBoxList_SupportsSelectAllClearToggleDisabledItemsAndRendersSafely()
    {
        var list = new MacCheckBoxList { ShowSelectAll = true }
            .AddItem("audio", "Spatial Audio", "Head tracking enabled")
            .AddItem("hdr", "HDR Video", "Dolby Vision & HDR10")
            .AddItem("legacy", "Legacy Codec", "Deprecated", isEnabled: false);

        IReadOnlyList<string>? lastChecked = null;
        list.CheckedChanged += vals => lastChecked = vals;

        // Toggle single item -> partial / indeterminate state
        list.ToggleItem("audio");
        Assert.True(list.IsChecked("audio"));
        Assert.Equal(new[] { "audio" }, list.CheckedValues);
        Assert.Equal(new[] { "audio" }, lastChecked);

        // Disabled item ignores ToggleItem
        list.ToggleItem("legacy");
        Assert.False(list.IsChecked("legacy"));

        // SelectAll checks all enabled items (audio + hdr)
        list.SelectAll();
        Assert.Equal(new[] { "audio", "hdr" }, list.CheckedValues);

        RecordingCanvas checkedCanvas = LayoutAndRender(list, 300f, 200f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(checkedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Select All");
        Assert.Contains(checkedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "2 / 2");
        Assert.Contains(checkedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Spatial Audio");

        // ClearAll empties checked state
        list.ClearAll();
        Assert.Empty(list.CheckedValues);
        RecordingCanvas emptyCanvas = LayoutAndRender(list, 300f, 200f, MacTheme.Dark());
        Assert.Contains(emptyCanvas.Records, r => r.Command == "DrawText" && r.Detail == "0 / 2");

        // Keyboard Down + Space toggles first item
        list.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        list.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
        Assert.Equal(new[] { "audio" }, list.CheckedValues);
    }

    // -------------------------------------------------------------------------
    // 7. MacTransfer
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTransfer_MovesItemsLeftAndRightUpdatesCountsAndRendersBothPanesSafely()
    {
        var transfer = new MacTransfer("Available Plugins", "Active Plugins");
        transfer.SetSourceItems(new[]
        {
            new MacSelectOption("git", "Git Integration"),
            new MacSelectOption("lsp", "C# Language Server"),
            new MacSelectOption("docker", "Docker Tools"),
            new MacSelectOption("locked", "System Core", IsEnabled: false)
        });
        transfer.SetTargetItems(new[]
        {
            new MacSelectOption("theme", "Liquid Glass Theme")
        });

        int transferEvents = 0;
        int lastSourceCount = -1;
        int lastTargetCount = -1;
        transfer.Transferred += (src, tgt) =>
        {
            transferEvents++;
            lastSourceCount = src.Count;
            lastTargetCount = tgt.Count;
        };

        Assert.Equal(4, transfer.SourceItems.Count);
        Assert.Single(transfer.TargetItems);

        // Check two source items and disabled item (ignored), then move right
        transfer.ToggleSourceChecked("git");
        transfer.ToggleSourceChecked("docker");
        transfer.ToggleSourceChecked("locked");
        Assert.Equal(new[] { "git", "docker" }, transfer.SourceCheckedValues);

        transfer.MoveCheckedToTarget();
        Assert.Equal(2, transfer.SourceItems.Count);
        Assert.Equal(3, transfer.TargetItems.Count);
        Assert.Empty(transfer.SourceCheckedValues);
        Assert.Equal(1, transferEvents);
        Assert.Equal(2, lastSourceCount);
        Assert.Equal(3, lastTargetCount);

        // Move one item back from right -> left
        transfer.ToggleTargetChecked("theme");
        transfer.MoveCheckedToSource();
        Assert.Equal(3, transfer.SourceItems.Count);
        Assert.Equal(2, transfer.TargetItems.Count);
        Assert.Equal(2, transferEvents);

        // Render full dual-pane transfer control and assert balanced SaveDepth == 0
        RecordingCanvas canvas = LayoutAndRender(transfer, 620f, 300f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Available Plugins");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Active Plugins");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "C# Language Server");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Git Integration");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Docker Tools");

        // Search filter narrows visible source items without losing underlying data
        transfer.SourceSearchText = "Language";
        RecordingCanvas filteredCanvas = LayoutAndRender(transfer, 620f, 300f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(filteredCanvas.Records, r => r.Command == "DrawText" && r.Detail == "C# Language Server");
        Assert.DoesNotContain(filteredCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Liquid Glass Theme");
        Assert.Equal(3, transfer.SourceItems.Count);
    }
}
