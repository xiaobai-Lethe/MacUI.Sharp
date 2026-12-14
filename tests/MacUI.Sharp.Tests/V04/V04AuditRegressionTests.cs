using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.V04;

/// <summary>
/// Deterministic regression test suite verifying all V0.4-RC audit fixes across input routing,
/// disabled ancestor propagation, DataGrid F2 inline editing, modal/sheet/popup lifecycles,
/// Skia typeface/surface/letter-spacing rendering, UTF-16 surrogate pair safety, scroll boundary
/// bubbling &amp; ReduceMotion, MVVM two-way coercion, Zenity 4 CLI compatibility, and focus/capture liveness.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V04AuditRegressionTests
{
    // -------------------------------------------------------------------------
    // 1. MacWindowRoot Tab Routing (Editors / DataGrid vs Focus Advancement)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWindowRoot_TabRouting_EditorAndDataGridConsumeTabWhileButtonsAdvanceFocus()
    {
        var textArea = new MacTextArea { Width = 240f, Height = 70f, Text = "hello" };
        var codeEditor = new MacCodeEditor { Width = 240f, Height = 80f, Text = "x = 1;" };

        var dataGrid = new MacDataGrid { Width = 320f, Height = 120f };
        dataGrid.AddColumn("col1", "Col 1", width: 140f, isEditable: true);
        dataGrid.AddColumn("col2", "Col 2", width: 140f, isEditable: true);
        dataGrid.SetItems(new object[]
        {
            new MacDataGridRow(new Dictionary<string, object?> { ["col1"] = "A1", ["col2"] = "B1" })
        });

        var firstButton = new MacPushButton("First") { Width = 90f, Height = 28f };
        var secondButton = new MacPushButton("Second") { Width = 90f, Height = 28f };

        var stack = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            Padding = new MacThickness(12f)
        };
        stack.AddChild(textArea);
        stack.AddChild(codeEditor);
        stack.AddChild(dataGrid);
        stack.AddChild(firstButton);
        stack.AddChild(secondButton);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 520f));

        // 1a. Focused MacTextArea consumes Tab for indentation and retains focus.
        Assert.True(root.FocusManager.SetFocus(textArea));
        textArea.CaretIndex = 0;
        var taTab = new MacKeyEventArgs(MacKey.Tab);
        root.OnKeyDown(taTab);
        Assert.True(taTab.Handled);
        Assert.Same(textArea, root.FocusManager.FocusedElement);
        Assert.Equal("    hello", textArea.Text);

        // 1b. Focused MacCodeEditor consumes Tab for indentation and retains focus.
        Assert.True(root.FocusManager.SetFocus(codeEditor));
        codeEditor.CaretIndex = 0;
        var ceTab = new MacKeyEventArgs(MacKey.Tab);
        root.OnKeyDown(ceTab);
        Assert.True(ceTab.Handled);
        Assert.Same(codeEditor, root.FocusManager.FocusedElement);
        Assert.StartsWith(" ", codeEditor.Text, StringComparison.Ordinal);
        Assert.EndsWith("x = 1;", codeEditor.Text, StringComparison.Ordinal);
        Assert.True(codeEditor.Text.Length > "x = 1;".Length);

        // 1c. Focused MacDataGrid in inline edit mode consumes Tab to advance cells and retains focus.
        Assert.True(root.FocusManager.SetFocus(dataGrid));
        dataGrid.BeginEdit(0, "col1");
        Assert.True(dataGrid.IsEditing);
        Assert.Equal("col1", dataGrid.EditingColumnKey);

        var gridTab = new MacKeyEventArgs(MacKey.Tab);
        root.OnKeyDown(gridTab);
        Assert.True(gridTab.Handled);
        Assert.Same(dataGrid, root.FocusManager.FocusedElement);
        Assert.True(dataGrid.IsEditing);
        Assert.Equal("col2", dataGrid.EditingColumnKey);
        dataGrid.CancelEdit();

        // 1d. Focused MacPushButton does not handle Tab, so MacWindowRoot advances focus to next control.
        Assert.True(root.FocusManager.SetFocus(firstButton));
        var btnTab = new MacKeyEventArgs(MacKey.Tab);
        root.OnKeyDown(btnTab);
        Assert.True(btnTab.Handled);
        Assert.Same(secondButton, root.FocusManager.FocusedElement);
    }

    // -------------------------------------------------------------------------
    // 2. Disabled Ancestor Container Propagation & Pointer Blocking
    // -------------------------------------------------------------------------

    [Fact]
    public void DisabledAncestorContainer_PropagatesIsEffectivelyEnabledDimsOpacityAndBlocksClicks()
    {
        var button = new MacPushButton("Submit", MacButtonVariant.Primary)
        {
            Width = 120f,
            Height = 32f
        };
        int clickCount = 0;
        button.Clicked += () => clickCount++;

        var panel = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            Padding = new MacThickness(16f)
        };
        panel.AddChild(button);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = panel };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(400f, 240f));

        Assert.True(button.IsEffectivelyEnabled);
        Assert.True(Math.Abs(button.EffectiveOpacity - 1f) < 0.001f);

        // Disabling ancestor disables child effectively, dims EffectiveOpacity once, and blocks PointerRouter clicks.
        panel.IsEnabled = false;

        Assert.True(button.IsEnabled);
        Assert.False(button.IsEffectivelyEnabled);
        float ancestorDisabledOpacity = button.EffectiveOpacity;
        Assert.True(
            ancestorDisabledOpacity < 0.6f && ancestorDisabledOpacity > 0.3f,
            $"Expected disabled ancestor to dim child EffectiveOpacity to ~0.45, got {ancestorDisabledOpacity:F3}.");

        // Disabling child as well must not double-dim EffectiveOpacity.
        button.IsEnabled = false;
        Assert.True(
            Math.Abs(button.EffectiveOpacity - ancestorDisabledOpacity) < 0.001f,
            $"Expected disabled dimming to apply once, got {button.EffectiveOpacity:F3} vs {ancestorDisabledOpacity:F3}.");
        button.IsEnabled = true;

        MacPoint btnCenter = button.Bounds.Center;
        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(btnCenter, MacPointerButton.Left), root.FocusManager);
        root.PointerRouter.RouteRelease(root, new MacPointerEventArgs(btnCenter, MacPointerButton.Left));

        Assert.Equal(0, clickCount);
        Assert.Null(root.FocusManager.FocusedElement);

        // Re-enabling ancestor restores click routing and EffectiveOpacity.
        panel.IsEnabled = true;
        Assert.True(button.IsEffectivelyEnabled);
        Assert.True(Math.Abs(button.EffectiveOpacity - 1f) < 0.001f);

        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(btnCenter, MacPointerButton.Left), root.FocusManager);
        root.PointerRouter.RouteRelease(root, new MacPointerEventArgs(btnCenter, MacPointerButton.Left));
        Assert.Equal(1, clickCount);
    }

    // -------------------------------------------------------------------------
    // 3. MacDataGrid F2 Inline Editing
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDataGrid_F2Key_EntersInlineCellEditMode()
    {
        var grid = new MacDataGrid { Width = 360f, Height = 160f };
        grid.AddColumn("id", "ID", width: 80f, isEditable: false);
        grid.AddColumn("name", "Name", width: 180f, isEditable: true);
        grid.SetItems(new object[]
        {
            new MacDataGridRow(new Dictionary<string, object?> { ["id"] = 1, ["name"] = "Alpha" }),
            new MacDataGridRow(new Dictionary<string, object?> { ["id"] = 2, ["name"] = "Beta" })
        });

        var root = new MacWindowRoot(MacTheme.Light()) { Content = grid };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(480f, 260f));

        grid.Selection.Select(1);
        Assert.True(root.FocusManager.SetFocus(grid));
        Assert.False(grid.IsEditing);

        var f2 = new MacKeyEventArgs(MacKey.F2);
        root.OnKeyDown(f2);

        Assert.True(f2.Handled);
        Assert.True(grid.IsEditing);
        Assert.Equal(1, grid.EditingRowIndex);
        Assert.Equal("name", grid.EditingColumnKey);
        Assert.Equal("Beta", grid.EditingText);
    }

    // -------------------------------------------------------------------------
    // 4. MacAlertDialog & MacSheet Escape / Enter / Backdrop / onCancel Once
    // -------------------------------------------------------------------------

    [Fact]
    public void MacAlertDialog_EnterTriggersPrimaryAndEscapeDismissesOnce()
    {
        var root = new MacWindowRoot(MacTheme.Light())
        {
            EnableOverlayAnimations = false,
            Content = new MacLabel("Host")
        };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));

        // 4a. Enter triggers primary action and fires Dismissed exactly once.
        var alertEnter = new MacAlertDialog(
            title: "Save Changes",
            message: "Apply pending edits?",
            primaryButtonText: "Save",
            secondaryButtonText: "Cancel");

        int primaryCount = 0;
        int enterDismissCount = 0;
        alertEnter.PrimaryClicked += () => primaryCount++;
        alertEnter.Dismissed += () => enterDismissCount++;

        root.ShowOverlay(alertEnter);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));

        var enterKey = new MacKeyEventArgs(MacKey.Enter);
        root.OnKeyDown(enterKey);

        Assert.True(enterKey.Handled);
        Assert.Equal(1, primaryCount);
        Assert.Equal(1, enterDismissCount);
        Assert.Null(root.ActiveOverlay);

        // 4b. Escape triggers secondary/cancel dismissal and fires Dismissed exactly once.
        var alertEscape = new MacAlertDialog(
            title: "Discard Draft",
            message: "Are you sure?",
            primaryButtonText: "Discard",
            secondaryButtonText: "Cancel");

        int secondaryCount = 0;
        int escapeDismissCount = 0;
        alertEscape.SecondaryClicked += () => secondaryCount++;
        alertEscape.Dismissed += () => escapeDismissCount++;

        root.ShowOverlay(alertEscape);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));

        var escapeKey = new MacKeyEventArgs(MacKey.Escape);
        root.OnKeyDown(escapeKey);

        Assert.True(escapeKey.Handled);
        Assert.Equal(1, secondaryCount);
        Assert.Equal(1, escapeDismissCount);
        Assert.Null(root.ActiveOverlay);
    }

    [Fact]
    public void MacSheet_EscapeAndBackdropClick_FireDismissRequestedAndModalOnCancelExactlyOnce()
    {
        var window = new TestPlatformWindow();
        var root = new MacWindowRoot(MacTheme.Light())
        {
            EnableOverlayAnimations = false,
            Content = new MacLabel("Workspace")
        };
        root.AttachPlatformWindow(window);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));

        using (MacUIContext.Register(root))
        {
            // 4c. Escape dismisses MacModal.ShowSheet and fires DismissRequested & onCancel exactly once.
            int escConfirm = 0;
            int escCancel = 0;
            Assert.True(MacModal.ShowSheet(
                "Preferences",
                new MacLabel("Sheet body"),
                onConfirm: () => escConfirm++,
                onCancel: () => escCancel++));
            root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));

            var sheet1 = Assert.IsType<MacSheet>(root.ActiveOverlay);
            int sheet1DismissCount = 0;
            sheet1.DismissRequested += () => sheet1DismissCount++;

            var escapeKey = new MacKeyEventArgs(MacKey.Escape);
            root.OnKeyDown(escapeKey);

            Assert.True(escapeKey.Handled);
            Assert.Null(root.ActiveOverlay);
            Assert.Equal(1, sheet1DismissCount);
            Assert.Equal(1, escCancel);
            Assert.Equal(0, escConfirm);

            // Duplicate RequestDismiss calls remain idempotent.
            sheet1.RequestDismiss();
            Assert.Equal(1, sheet1DismissCount);
            Assert.Equal(1, escCancel);

            // 4d. Backdrop click dismisses MacModal.ShowSheet and fires DismissRequested & onCancel exactly once.
            int backdropCancel = 0;
            Assert.True(MacModal.ShowSheet(
                "Export Options",
                new MacLabel("Format settings"),
                onConfirm: () => { },
                onCancel: () => backdropCancel++));
            root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));

            var sheet2 = Assert.IsType<MacSheet>(root.ActiveOverlay);
            int sheet2DismissCount = 0;
            sheet2.DismissRequested += () => sheet2DismissCount++;

            var backdropPt = new MacPoint(12f, 460f);
            Assert.False(sheet2.Bounds.Contains(backdropPt));
            window.RaisePointerPressed(new MacPointerEventArgs(backdropPt, MacPointerButton.Left));

            Assert.Null(root.ActiveOverlay);
            Assert.Equal(1, sheet2DismissCount);
            Assert.Equal(1, backdropCancel);
        }
    }

    // -------------------------------------------------------------------------
    // 5. MacWindowRoot Popup + Overlay Interaction & TitleBar Hit-Test
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWindowRoot_PopupInsideOverlay_ClickOutsideDismissesPopupFirstAndTitleBarHitTestReturnsClient()
    {
        var window = new TestPlatformWindow();
        var root = new MacWindowRoot(MacTheme.Light())
        {
            EnableOverlayAnimations = false,
            Content = new MacLabel("Main")
        };
        root.AttachPlatformWindow(window);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));

        // Center of titlebar (well inside draggable caption, outside 6px resize border and traffic lights).
        var captionPoint = new MacPoint(320f, 18f);
        Assert.NotNull(window.HitTestCallback);
        Assert.Equal(MacHitTestResult.Caption, window.HitTestCallback!(captionPoint));

        // While a popup is open, titlebar hit-test must return Client (not Caption) so dragging cannot trap the popup.
        var topPopup = new MacLabel("Menu Item") { Width = 140f, Height = 36f };
        root.PopupLayer.Open(topPopup, new MacRect(120f, 70f, 100f, 26f), lightDismiss: true);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));
        Assert.Equal(MacHitTestResult.Client, window.HitTestCallback!(captionPoint));
        root.PopupLayer.CloseAll();
        Assert.Equal(MacHitTestResult.Caption, window.HitTestCallback!(captionPoint));

        // Open a MacSheet overlay, then open a light-dismiss popup from inside the sheet.
        var sheet = new MacSheet("Sheet With Dropdown") { Content = new MacLabel("Body") };
        root.ShowOverlay(sheet);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));

        var dropdown = new MacLabel("Option A") { Width = 120f, Height = 36f };
        root.PopupLayer.Open(
            dropdown,
            new MacRect(sheet.Bounds.X + 24f, sheet.Bounds.Y + 40f, 120f, 28f),
            lightDismiss: true);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));

        Assert.True(root.PopupLayer.HasOpenPopups);
        Assert.Same(sheet, root.ActiveOverlay);

        // Clicking outside the popup dismisses the popup cleanly without dismissing the sheet or orphaning the popup.
        var outsidePoint = new MacPoint(12f, 460f);
        window.RaisePointerPressed(new MacPointerEventArgs(outsidePoint, MacPointerButton.Left));
        Assert.False(root.PopupLayer.HasOpenPopups);
        Assert.Same(sheet, root.ActiveOverlay);

        // Opening another light-dismiss popup and dismissing the overlay also clears the popup (never orphaned).
        root.PopupLayer.Open(
            new MacLabel("Option B") { Width = 120f, Height = 36f },
            new MacRect(sheet.Bounds.X + 24f, sheet.Bounds.Y + 40f, 120f, 28f),
            lightDismiss: true);
        Assert.True(root.PopupLayer.HasOpenPopups);

        root.DismissOverlay();
        Assert.Null(root.ActiveOverlay);
        Assert.False(root.PopupLayer.HasOpenPopups);
    }

    // -------------------------------------------------------------------------
    // 6. SkiaTypefaceCache Emoji-Before-CJK Anti-Poisoning
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaTypefaceCache_EmojiResolvedBeforeCjk_DoesNotPoisonCjkCache()
    {
        Assert.False(SkiaTypefaceCache.IsCjkCodePoint(0x1F680)); // 🚀
        Assert.True(SkiaTypefaceCache.IsCjkCodePoint('中'));

        using var cleanCache = new SkiaTypefaceCache();
        using var emojiFirstCache = new SkiaTypefaceCache();

        SKTypeface baselineCjk = cleanCache.Resolve("SF Pro Text", MacFontWeight.Regular, "中文测试");
        Assert.NotNull(baselineCjk);

        // Resolve Emoji (U+1F680) FIRST, then resolve CJK text in the same cache.
        SKTypeface emojiFace = emojiFirstCache.Resolve("SF Pro Text", MacFontWeight.Regular, "\uD83D\uDE80");
        Assert.NotNull(emojiFace);

        SKTypeface afterEmojiCjk = emojiFirstCache.Resolve("SF Pro Text", MacFontWeight.Regular, "中文测试");
        Assert.NotNull(afterEmojiCjk);

        Assert.Equal(baselineCjk.FamilyName, afterEmojiCjk.FamilyName);

        if (PlatformInfo.IsWindows || baselineCjk.ContainsGlyph('中'))
        {
            Assert.True(
                afterEmojiCjk.ContainsGlyph('中'),
                $"Expected resolved CJK typeface '{afterEmojiCjk.FamilyName}' to contain glyph '中' after resolving Emoji '{emojiFace.FamilyName}'.");
        }
    }

    // -------------------------------------------------------------------------
    // 7. SkiaSurfaceHost Pixel Geometry & SkiaMacCanvas LetterSpacing Rendering
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaSurfaceHost_PerPixelAlphaFlagAndLetterSpacedDrawText_RenderCleanly()
    {
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(260, 96);

        Assert.False(host.IsGpuAccelerated);
        Assert.False(host.IsGpuContextLost);
        Assert.True(host.SupportsPreservedBackBuffer);
        Assert.False(host.RequiresPerPixelAlpha);

        host.SetRequiresPerPixelAlpha(true);
        Assert.True(host.RequiresPerPixelAlpha);

        host.SetRequiresPerPixelAlpha(false);
        Assert.False(host.RequiresPerPixelAlpha);

        SkiaMacCanvas canvas = host.BorrowCanvas();
        canvas.Clear(MacColor.White);

        var positiveSpacing = new MacTextStyle(
            "SF Pro Text",
            14f,
            MacFontWeight.Medium,
            Color: MacColor.Black,
            LetterSpacing: 2.5f);
        var negativeSpacing = new MacTextStyle(
            "SF Pro Text",
            14f,
            MacFontWeight.Regular,
            Color: MacColor.Black,
            LetterSpacing: -0.4f);

        canvas.DrawText("MacUI 中文 \uD83D\uDE80", new MacRect(10f, 10f, 240f, 32f), positiveSpacing);
        canvas.DrawText("Tracked Typography", new MacRect(10f, 48f, 240f, 32f), negativeSpacing);
        host.Flush();

        byte[] bgra = host.CopyPixelsBgra();
        int inkPixels = 0;
        for (int i = 0; i < bgra.Length; i += 4)
        {
            if (bgra[i] < 245 || bgra[i + 1] < 245 || bgra[i + 2] < 245)
                inkPixels++;
        }

        Assert.True(inkPixels > 50, $"Expected visible ink pixels for letter-spaced text, got {inkPixels}.");
    }

    // -------------------------------------------------------------------------
    // 8. UTF-16 Surrogate Pair Safety in Text Controls
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTextField_AndMacTextArea_SurrogatePairNavigationAndDeletion_NeverProduceUnpairedSurrogates()
    {
        const string sample = "A\uD83D\uDE80B"; // "A🚀B" (UTF-16 length = 4)
        Assert.Equal(4, sample.Length);

        var field = new MacTextField { Width = 240f, Height = 28f };
        var area = new MacTextArea { Width = 240f, Height = 80f };
        var stack = new MacStackPanel(MacOrientation.Vertical, 6f);
        stack.AddChild(field);
        stack.AddChild(area);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(400f, 240f));

        // 8a. MacTextField Left/Right navigation steps cleanly over surrogate pair (4 -> 3 -> 1 -> 0 -> 1 -> 3 -> 4).
        Assert.True(root.FocusManager.SetFocus(field));
        field.Text = sample;
        field.CaretIndex = sample.Length;

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(3, field.CaretIndex);
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(1, field.CaretIndex);
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(0, field.CaretIndex);

        field.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(1, field.CaretIndex);
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(3, field.CaretIndex);
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(4, field.CaretIndex);

        // 8b. Backspace immediately after surrogate pair deletes the entire code point cleanly.
        field.Text = sample;
        field.CaretIndex = 3;
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
        Assert.Equal("AB", field.Text);
        Assert.Equal(1, field.CaretIndex);
        AssertNoUnpairedSurrogates(field.Text);

        // 8c. Delete immediately before surrogate pair deletes the entire code point cleanly.
        field.Text = sample;
        field.CaretIndex = 1;
        field.OnKeyDown(new MacKeyEventArgs(MacKey.Delete));
        Assert.Equal("AB", field.Text);
        Assert.Equal(1, field.CaretIndex);
        AssertNoUnpairedSurrogates(field.Text);

        // 8d. MacTextArea Backspace & Delete over surrogate pair never leave unpaired surrogates.
        Assert.True(root.FocusManager.SetFocus(area));
        area.Text = sample;
        area.CaretIndex = 3;
        area.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
        Assert.Equal("AB", area.Text);
        AssertNoUnpairedSurrogates(area.Text);

        area.Text = sample;
        area.CaretIndex = 1;
        area.OnKeyDown(new MacKeyEventArgs(MacKey.Delete));
        Assert.Equal("AB", area.Text);
        AssertNoUnpairedSurrogates(area.Text);
    }

    // -------------------------------------------------------------------------
    // 9. MacScrollViewer Boundary Bubbling & ReduceMotion Snap
    // -------------------------------------------------------------------------

    [Fact]
    public void MacScrollViewer_BoundaryScrollLeavesEventUnhandled_AndReduceMotionSnapsImmediately()
    {
        bool savedReduceMotion = MacConfig.ReduceMotion;
        bool savedAnimEnabled = MacConfig.AnimationEnabled;
        try
        {
            MacConfig.ReduceMotion = false;
            MacConfig.AnimationEnabled = true;

            var tallContent = new MacStackPanel(MacOrientation.Vertical, 0f) { Height = 1000f };
            var scrollViewer = new MacScrollViewer
            {
                Width = 320f,
                Height = 200f,
                SmoothScrolling = true,
                Content = tallContent
            };

            var root = new MacWindowRoot(MacTheme.Light()) { Content = scrollViewer };
            root.RenderToCanvas(new RecordingCanvas(), new MacSize(400f, 300f));

            Assert.True(scrollViewer.MaxScrollOffsetY > 100f);
            Assert.Equal(0f, scrollViewer.ScrollOffsetY);

            // At top boundary (offset 0), scrolling UP (positive DeltaY) must not consume the wheel event.
            var upAtTop = new MacScrollEventArgs(scrollViewer.Bounds.Center, deltaX: 0f, deltaY: 1f);
            scrollViewer.OnScrollWheel(upAtTop);
            Assert.False(upAtTop.Handled);
            Assert.Equal(0f, scrollViewer.ScrollOffsetY);

            // With ReduceMotion enabled, scrolling DOWN (negative DeltaY) snaps offset immediately with zero smooth animation.
            MacConfig.ReduceMotion = true;
            var downReduceMotion = new MacScrollEventArgs(scrollViewer.Bounds.Center, deltaX: 0f, deltaY: -1f);
            scrollViewer.OnScrollWheel(downReduceMotion);
            Assert.True(downReduceMotion.Handled);
            Assert.True(scrollViewer.ScrollOffsetY >= 39f, $"Expected immediate snapped scroll offset, got {scrollViewer.ScrollOffsetY}.");
            Assert.False(scrollViewer.HasActiveAnimation);
        }
        finally
        {
            MacConfig.ReduceMotion = savedReduceMotion;
            MacConfig.AnimationEnabled = savedAnimEnabled;
        }
    }

    // -------------------------------------------------------------------------
    // 10. Two-Way MVVM Binding Coercion Sync-Back
    // -------------------------------------------------------------------------

    [Fact]
    public void TwoWayMvvmBindings_WhenViewModelCoercesValue_SyncControlBackImmediately()
    {
        var vm = new CoercingViewModel();
        var textField = new MacTextField();
        var slider = new MacSlider(minimum: 0.0, maximum: 100.0, value: 0.0);

        using IDisposable textBinding = textField.BindText(vm, nameof(vm.Code), v => v.Code, (v, s) => v.Code = s);
        using IDisposable sliderBinding = slider.BindValue(vm, nameof(vm.Level), v => v.Level, (v, d) => v.Level = d);

        // Coercion that alters value and raises PropertyChanged.
        textField.Text = "  ab1234  ";
        Assert.Equal("AB12", vm.Code);
        Assert.Equal("AB12", textField.Text);

        slider.Value = 37.3;
        Assert.Equal(35.0, vm.Level, 3);
        Assert.Equal(35.0, slider.Value, 3);

        // Coercion that clamps to the exact previous ViewModel value (no PropertyChanged fired) must still sync control back.
        slider.Value = 80.0;
        Assert.Equal(50.0, vm.Level, 3);
        Assert.Equal(50.0, slider.Value, 3);

        slider.Value = 95.0;
        Assert.Equal(50.0, vm.Level, 3);
        Assert.Equal(50.0, slider.Value, 3);
    }

    // -------------------------------------------------------------------------
    // 11. LinuxFileDialogProvider Zenity 4 Compatibility
    // -------------------------------------------------------------------------

    [Fact]
    public void LinuxFileDialogProvider_BuildZenityArgs_SupportsZenity4WithoutDeprecatedConfirmOverwriteFlag()
    {
        Assert.True(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite("3.44.0"));
        Assert.False(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite("4.0.1"));
        Assert.False(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite("4.2.0"));
        Assert.False(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite(null));
        Assert.False(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite("unknown"));

        var saveOptions = new MacSaveFileOptions
        {
            Title = "Save Document",
            InitialDirectory = "/tmp",
            SuggestedFileName = "notes",
            DefaultExtension = "md"
        };

        IReadOnlyList<string> zenity4Args = LinuxFileDialogProvider.BuildZenityArgs(saveOptions, includeConfirmOverwrite: false);
        Assert.Contains("--file-selection", zenity4Args);
        Assert.Contains("--save", zenity4Args);
        Assert.Contains("--title=Save Document", zenity4Args);
        Assert.Contains("--filename=/tmp/notes.md", zenity4Args);
        Assert.DoesNotContain("--confirm-overwrite", zenity4Args);

        IReadOnlyList<string> zenity3Args = LinuxFileDialogProvider.BuildZenityArgs(saveOptions, includeConfirmOverwrite: true);
        Assert.Contains("--confirm-overwrite", zenity3Args);
    }

    // -------------------------------------------------------------------------
    // 12. Focus & Pointer Capture Liveness
    // -------------------------------------------------------------------------

    [Fact]
    public void FocusAndCaptureLiveness_HidingFocusedControlClearsFocusAndCancelCaptureReleasesStuckCapture()
    {
        var window = new TestPlatformWindow();
        var textField = new MacTextField { Width = 200f, Height = 28f, Text = "keep" };
        var button = new MacPushButton("Hold") { Width = 110f, Height = 30f };
        var stack = new MacStackPanel(MacOrientation.Vertical, 8f) { Padding = new MacThickness(12f) };
        stack.AddChild(textField);
        stack.AddChild(button);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        root.AttachPlatformWindow(window);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(400f, 240f));

        // 12a. Hiding a focused control clears stale focus before routing keystrokes.
        Assert.True(root.FocusManager.SetFocus(textField));
        textField.CaretIndex = textField.Text.Length;
        textField.IsVisible = false;

        root.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
        Assert.Null(root.FocusManager.FocusedElement);
        Assert.False(textField.IsFocused);
        Assert.Equal("keep", textField.Text);

        // 12b. PointerRouter.CancelCapture() releases stuck captures & resets pressed/cursor state.
        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(button.Bounds.Center, MacPointerButton.Left), root.FocusManager);
        Assert.Same(button, root.PointerRouter.CapturedElement);
        Assert.True(button.IsPressed);

        root.PointerRouter.CancelCapture();
        Assert.Null(root.PointerRouter.CapturedElement);
        Assert.False(button.IsPressed);
        Assert.Null(root.PointerRouter.HoveredElement);
        Assert.Equal(MacCursorType.Arrow, root.PointerRouter.CurrentCursor);

        // 12c. OS PointerCaptureLost notification through IPointerCaptureLossCapability also cancels capture.
        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(button.Bounds.Center, MacPointerButton.Left), root.FocusManager);
        Assert.Same(button, root.PointerRouter.CapturedElement);

        window.RaisePointerCaptureLost();
        Assert.Null(root.PointerRouter.CapturedElement);
        Assert.False(button.IsPressed);
    }

    // -------------------------------------------------------------------------
    // Helpers & Minimal Test Doubles
    // -------------------------------------------------------------------------

    private static void AssertNoUnpairedSurrogates(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c))
            {
                Assert.True(
                    i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]),
                    $"Found unpaired high surrogate at UTF-16 index {i}.");
                i++;
            }
            else
            {
                Assert.False(
                    char.IsLowSurrogate(c),
                    $"Found unpaired low surrogate at UTF-16 index {i}.");
            }
        }
    }

    private sealed class CoercingViewModel : MacBindableObject
    {
        private string _code = string.Empty;
        private double _level = 10.0;

        public string Code
        {
            get => _code;
            set
            {
                string coerced = (value ?? string.Empty).Trim().ToUpperInvariant();
                if (coerced.Length > 4)
                    coerced = coerced.Substring(0, 4);
                SetProperty(ref _code, coerced);
            }
        }

        public double Level
        {
            get => _level;
            set
            {
                double clamped = MathHelper.Clamp(value, 10.0, 50.0);
                double snapped = Math.Round(clamped / 5.0) * 5.0;
                SetProperty(ref _level, snapped);
            }
        }
    }

    private sealed class TestPlatformWindow : IPlatformWindow, IPointerCaptureLossCapability
    {
        public IntPtr NativeHandle => new IntPtr(0x4040);
        public MacSize ClientSize => new(640f, 480f);
        public float DpiScale => 1f;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive => true;
        public bool SupportsPerPixelTransparency => true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend => RenderBackendType.Software;
        public string RendererDescription => "TestSoftware";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "TestSoftware", Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; }
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost => null;
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

        public void Show() { }
        public void Close() => Closed?.Invoke();
        public void Minimize() { }
        public void ToggleMaximize() { }
        public void BeginWindowDrag() { }
        public void SetCursor(MacCursorType cursor) { }
        public void Invalidate() { }
        public void PlayMinimizeEffectPreview() { }
        public void PlayMaximizeEffectPreview() { }
        public void SetImeCaretRect(MacRect dipRect) { }
        public void SetWindowIcon(MacImageSource? icon) { }
        public void SetBackdrop(MacWindowBackdropType backdrop) { }
        public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0) { }
        public void Dispose() { }

        public void RaisePointerPressed(MacPointerEventArgs args) => PointerPressed?.Invoke(args);
        public void RaisePointerCaptureLost() => PointerCaptureLost?.Invoke();

        public event Action<IMacCanvas, MacSize, float>? RenderFrame { add { } remove { } }
        public event Action<MacSize>? Resized { add { } remove { } }
        public event Action<float>? DpiChanged { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerMoved { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerPressed;
        public event Action<MacPointerEventArgs>? PointerReleased { add { } remove { } }
        public event Action? PointerExited { add { } remove { } }
        public event Action<MacScrollEventArgs>? ScrollWheel { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyDown { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyUp { add { } remove { } }
        public event Action<MacTextInputEventArgs>? TextInput { add { } remove { } }
        public event Action<MacImeCompositionEventArgs>? ImeComposition { add { } remove { } }
        public event Action<bool>? ActivationChanged { add { } remove { } }
        public event Action<MacWindowClosingEventArgs>? Closing { add { } remove { } }
        public event Action<MacFileDropEventArgs>? FilesDropped { add { } remove { } }
        public event Action<MacThemeMode>? SystemThemeChanged { add { } remove { } }
        public event Action? Closed;
        public event Action? PointerCaptureLost;
    }
}
