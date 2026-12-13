using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.Integration;

public sealed class PlatformClipboardAndBindingIntegrationTests
{
    private static RecordingCanvas RenderRootBalanced(MacWindowRoot root)
    {
        var canvas = new RecordingCanvas();
        root.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    // -------------------------------------------------------------------------
    // 1. End-to-End Clipboard Handoff: MacWindowRoot + InMemoryClipboard + MacTextField + MacTextArea
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWindowRoot_SharedInMemoryClipboard_HandsOffCopyCutPasteBetweenTextFieldAndTextArea()
    {
        var clipboard = new InMemoryClipboard();
        var textField = new MacTextField("Command title") { Width = 360f, Height = 30f };
        var textArea = new MacTextArea("Multiline scratchpad")
        {
            Width = 360f,
            Height = 140f,
            ShowLineNumbers = true
        };
        var selectable = new MacSelectableText("RELEASE-2026-TAHOE") { Width = 360f, Height = 26f };

        var stack = new MacStackPanel(MacOrientation.Vertical, spacing: 12f)
        {
            Padding = new MacThickness(16f)
        };
        stack.AddRange(textField, textArea, selectable);

        var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Clipboard = clipboard,
            Content = stack
        };

        root.Measure(new MacSize(640f, 420f));
        root.Arrange(new MacRect(0f, 0f, 640f, 420f));

        // 1. Focus MacTextField, type text, Select All (Ctrl+A), and Copy (Ctrl+C)
        Assert.True(root.FocusManager.SetFocus(textField));
        Assert.True(textField.IsFocused);

        textField.OnTextInput(new MacTextInputEventArgs("Liquid Glass Engine"));
        Assert.Equal("Liquid Glass Engine", textField.Text);

        textField.OnKeyDown(new MacKeyEventArgs(MacKey.A, MacKeyModifiers.Control));
        Assert.Equal("Liquid Glass Engine", textField.SelectedText);

        textField.OnKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control));
        Assert.True(clipboard.ContainsText());
        Assert.Equal("Liquid Glass Engine", clipboard.GetText());

        // 2. Focus MacTextArea inside the SAME MacWindowRoot, type header + Enter, then Paste (Ctrl+V)
        Assert.True(root.FocusManager.SetFocus(textArea));
        Assert.False(textField.IsFocused);
        Assert.True(textArea.IsFocused);

        textArea.OnTextInput(new MacTextInputEventArgs("Component:"));
        textArea.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        textArea.OnKeyDown(new MacKeyEventArgs(MacKey.V, MacKeyModifiers.Control));

        Assert.Equal("Component:\nLiquid Glass Engine", textArea.Text);
        Assert.Equal(2, textArea.LineCount);

        // 3. Reverse handoff: select line 2 in MacTextArea, append tag, Cut (Ctrl+X), and paste into MacTextField
        textArea.OnTextInput(new MacTextInputEventArgs(" v2"));
        Assert.Equal("Component:\nLiquid Glass Engine v2", textArea.Text);

        textArea.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        textArea.OnKeyDown(new MacKeyEventArgs(MacKey.End, MacKeyModifiers.Shift));
        Assert.Equal("Liquid Glass Engine v2", textArea.SelectedText);

        textArea.OnKeyDown(new MacKeyEventArgs(MacKey.X, MacKeyModifiers.Control));
        Assert.Equal("Component:\n", textArea.Text);
        Assert.Equal("Liquid Glass Engine v2", clipboard.GetText());

        // Focus MacTextField again -> Ctrl+A -> Ctrl+V replaces its text with cut line from MacTextArea
        Assert.True(root.FocusManager.SetFocus(textField));
        textField.OnKeyDown(new MacKeyEventArgs(MacKey.A, MacKeyModifiers.Control));
        textField.OnKeyDown(new MacKeyEventArgs(MacKey.V, MacKeyModifiers.Control));
        Assert.Equal("Liquid Glass Engine v2", textField.Text);

        // Undo in MacTextArea restores the cut line independently of MacTextField's undo stack
        textArea.OnKeyDown(new MacKeyEventArgs(MacKey.Z, MacKeyModifiers.Control));
        Assert.Equal("Component:\nLiquid Glass Engine v2", textArea.Text);

        // 4. Copy from MacSelectableText in the same MacWindowRoot and paste into MacTextField
        Assert.True(root.FocusManager.SetFocus(selectable));
        selectable.SelectAll();
        selectable.OnKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control));
        Assert.Equal("RELEASE-2026-TAHOE", clipboard.GetText());

        Assert.True(root.FocusManager.SetFocus(textField));
        textField.OnKeyDown(new MacKeyEventArgs(MacKey.A, MacKeyModifiers.Control));
        textField.OnKeyDown(new MacKeyEventArgs(MacKey.V, MacKeyModifiers.Control));
        Assert.Equal("RELEASE-2026-TAHOE", textField.Text);

        // Render complete window and confirm both controls draw their final text with SaveDepth == 0
        RecordingCanvas canvas = RenderRootBalanced(root);
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "RELEASE-2026-TAHOE");
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Liquid Glass Engine v2");
    }

    // -------------------------------------------------------------------------
    // 2. Reactive Binding + Validation + Command Integration in MacWindowRoot
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWindowRoot_ObservableBindingValidatorAndRelayCommand_CoordinateEndToEnd()
    {
        var emailProperty = new MacObservableProperty<string>(string.Empty);
        var optInProperty = new MacObservableProperty<bool>(false);
        var validator = new MacValidator<string?>()
            .AddRule(MacValidationRules.Required(), "Email required.")
            .AddRule(MacValidationRules.Email(), "Invalid email.");

        var emailField = new MacTextField("Work email");
        var optInSwitch = new MacSwitch(isOn: false, label: "Subscribe");
        var submitButton = new MacPushButton("Submit", MacButtonVariant.Primary);

        int submissions = 0;
        string? lastSubmittedEmail = null;
        var submitCommand = new MacRelayCommand(
            execute: () =>
            {
                submissions++;
                lastSubmittedEmail = emailProperty.Value;
            },
            canExecute: () => optInProperty.Value && validator.Validate(emailProperty.Value).IsValid);

        // Wire two-way sync between controls, observable properties, validator, and command
        emailField.TextChanged += text => emailProperty.Value = text;
        optInSwitch.Toggled += isOn => optInProperty.Value = isOn;

        void RefreshSubmitState()
        {
            emailField.Validation = validator.Validate(emailProperty.Value);
            submitCommand.NotifyCanExecuteChanged();
            submitButton.IsEnabled = submitCommand.CanExecute(null);
        }

        using IDisposable subEmail = emailProperty.Subscribe(_ => RefreshSubmitState(), emitInitial: true);
        using IDisposable subOptIn = optInProperty.Subscribe(_ => RefreshSubmitState(), emitInitial: false);
        submitButton.Clicked += () => submitCommand.Execute(null);

        var root = new MacWindowRoot(MacTheme.Dark(MacVisualStyle.LiquidGlass))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, spacing: 10f)
                .WithPadding(16f)
                .AddRange(emailField, optInSwitch, submitButton)
        };
        root.Measure(new MacSize(480f, 260f));
        root.Arrange(new MacRect(0f, 0f, 480f, 260f));

        // Initially invalid & disabled
        Assert.False(submitButton.IsEnabled);
        submitButton.Click();
        Assert.Equal(0, submissions);

        // Enter invalid email -> still disabled with validation error
        emailField.Text = "not-an-email";
        Assert.NotNull(emailField.Validation);
        Assert.False(emailField.Validation!.IsValid);
        Assert.False(submitButton.IsEnabled);

        // Enter valid email, opt-in still false -> still disabled
        emailField.Text = "architect@macui.dev";
        Assert.NotNull(emailField.Validation);
        Assert.True(emailField.Validation!.IsValid);
        Assert.False(submitButton.IsEnabled);

        // Toggle switch ON -> command becomes executable and button click submits
        optInSwitch.Toggle();
        Assert.True(submitButton.IsEnabled);
        submitButton.Click();
        Assert.Equal(1, submissions);
        Assert.Equal("architect@macui.dev", lastSubmittedEmail);

        RecordingCanvas canvas = RenderRootBalanced(root);
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "architect@macui.dev");
    }

    // -------------------------------------------------------------------------
    // 3. MacPopupLayer Z-Order Opening & Closing from MacPopUpButton + MacContextMenu
    // -------------------------------------------------------------------------

    [Fact]
    public void MacPopupLayer_ZOrderStackingAndClosing_FromPopUpButtonAndContextMenuInsideWindowRoot()
    {
        var popUp = new MacPopUpButton("Select Region") { Width = 200f, Height = 30f }
            .AddItem("us", "United States")
            .AddItem("eu", "Europe")
            .AddItem("jp", "Japan");
        var targetLabel = new MacLabel("Workspace Target Area") { Width = 240f, Height = 26f };

        var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, spacing: 12f)
                .WithPadding(24f)
                .AddRange(popUp, targetLabel)
        };

        root.Measure(new MacSize(840f, 560f));
        root.Arrange(new MacRect(0f, 0f, 840f, 560f));

        // 1. Open MacPopUpButton dropdown inside root.PopupLayer
        popUp.OpenDropDown();
        Assert.True(popUp.IsOpen);
        Assert.True(root.PopupLayer.HasOpenPopups);
        Assert.Single(root.PopupLayer.Entries);

        RecordingCanvas popUpCanvas = RenderRootBalanced(root);
        int bgLabelIdx = -1;
        int popUpOptionIdx = -1;
        for (int i = 0; i < popUpCanvas.Records.Count; i++)
        {
            DrawRecord rec = popUpCanvas.Records[i];
            if (rec.Command != "DrawText") continue;
            if (rec.Detail == "Workspace Target Area") bgLabelIdx = i;
            else if (rec.Detail == "United States") popUpOptionIdx = i;
        }
        Assert.True(bgLabelIdx >= 0 && popUpOptionIdx > bgLabelIdx, "PopUpButton dropdown must render on top of window content.");

        // 2. Opening a MacContextMenu via ShowFor transfers focus, cleanly auto-dismissing the PopUpButton dropdown
        int exportPngCount = 0;
        var contextMenu = new MacContextMenu();
        contextMenu.AddItem("Copy Value", shortcutText: "\u2318C");
        contextMenu.AddItem(MacMenuItem.Submenu("Export As", new[]
        {
            MacMenuItem.Action("PNG Retina", () => exportPngCount++, shortcutText: "\u21E7\u2318P"),
            MacMenuItem.Action("SVG Vector")
        }));
        contextMenu.AddSeparator();
        contextMenu.AddItem("Reset Field", isDestructive: true);

        Assert.True(contextMenu.ShowFor(targetLabel, new MacPoint(120f, 140f)));
        Assert.True(contextMenu.IsOpen);
        Assert.False(popUp.IsOpen);
        Assert.Single(root.PopupLayer.Entries);
        Assert.Same(contextMenu, root.PopupLayer.TopEntry!.Content);

        // Close context menu via Escape
        var closeMenuEsc = new MacKeyEventArgs(MacKey.Escape);
        root.PopupLayer.OnKeyDown(closeMenuEsc);
        Assert.True(closeMenuEsc.Handled);
        Assert.False(contextMenu.IsOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);

        // 3. Multi-level z-order stack in MacPopupLayer: MacPopover (z=0) -> MacContextMenu (z=1) -> Nested Submenu (z=2)
        var popover = new MacPopover("Inspector Popover", new MacLabel("Popover Body"))
        {
            Placement = MacPopupPlacement.BottomStart,
            ShowArrow = true
        };
        popover.Open(root.PopupLayer, new MacRect(80f, 90f, 140f, 28f));
        Assert.True(popover.IsOpen);
        Assert.Single(root.PopupLayer.Entries);

        contextMenu.Show(root.PopupLayer, new MacPoint(130f, 150f));
        Assert.True(contextMenu.IsOpen);
        Assert.Equal(2, root.PopupLayer.Entries.Count);
        Assert.Same(contextMenu, root.PopupLayer.TopEntry!.Content);

        contextMenu.OnKeyDown(new MacKeyEventArgs(MacKey.Down)); // index 0: Copy Value
        contextMenu.OnKeyDown(new MacKeyEventArgs(MacKey.Down)); // index 1: Export As
        contextMenu.OnKeyDown(new MacKeyEventArgs(MacKey.Right)); // opens nested submenu (z=2)
        Assert.NotNull(contextMenu.OpenSubmenu);
        Assert.Equal(3, root.PopupLayer.Entries.Count);
        Assert.Same(contextMenu.OpenSubmenu, root.PopupLayer.TopEntry!.Content);

        // Verify strict painter's z-order in RecordingCanvas (Popover < ContextMenu < Submenu) & SaveDepth == 0
        RecordingCanvas stackedCanvas = RenderRootBalanced(root);
        int popoverTextIdx = -1;
        int contextItemIdx = -1;
        int submenuItemIdx = -1;
        for (int i = 0; i < stackedCanvas.Records.Count; i++)
        {
            DrawRecord rec = stackedCanvas.Records[i];
            if (rec.Command != "DrawText") continue;
            if (rec.Detail == "Popover Body") popoverTextIdx = i;
            else if (rec.Detail == "Copy Value") contextItemIdx = i;
            else if (rec.Detail == "PNG Retina") submenuItemIdx = i;
        }

        Assert.True(popoverTextIdx >= 0, "Expected Popover content to render.");
        Assert.True(contextItemIdx > popoverTextIdx, "ContextMenu must render on top of Popover.");
        Assert.True(submenuItemIdx > contextItemIdx, "Cascading submenu must render on top of parent ContextMenu.");

        // HitTest over contextMenu resolves contextMenu ahead of lower popover
        Assert.Same(contextMenu, root.HitTest(contextMenu.Bounds.Center));
        Assert.Same(contextMenu.OpenSubmenu, root.HitTest(contextMenu.OpenSubmenu!.Bounds.Center));

        // 4. LIFO Escape unwinding: Submenu -> ContextMenu -> Popover
        var esc1 = new MacKeyEventArgs(MacKey.Escape);
        root.PopupLayer.OnKeyDown(esc1);
        Assert.True(esc1.Handled);
        Assert.Equal(2, root.PopupLayer.Entries.Count);
        Assert.Null(contextMenu.OpenSubmenu);
        Assert.True(contextMenu.IsOpen);
        Assert.True(popover.IsOpen);

        var esc2 = new MacKeyEventArgs(MacKey.Escape);
        root.PopupLayer.OnKeyDown(esc2);
        Assert.True(esc2.Handled);
        Assert.Single(root.PopupLayer.Entries);
        Assert.False(contextMenu.IsOpen);
        Assert.True(popover.IsOpen);

        var esc3 = new MacKeyEventArgs(MacKey.Escape);
        root.PopupLayer.OnKeyDown(esc3);
        Assert.True(esc3.Handled);
        Assert.False(root.PopupLayer.HasOpenPopups);
        Assert.False(popover.IsOpen);

        // 5. Verify action invocation closes context menu cleanly & selecting PopUpButton closes dropdown cleanly
        contextMenu.Show(root.PopupLayer, new MacPoint(160f, 160f));
        contextMenu.OnKeyDown(new MacKeyEventArgs(MacKey.Down));  // Copy Value
        contextMenu.OnKeyDown(new MacKeyEventArgs(MacKey.Down));  // Export As
        contextMenu.OnKeyDown(new MacKeyEventArgs(MacKey.Right)); // Submenu (PNG Retina)
        contextMenu.OpenSubmenu!.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(1, exportPngCount);
        Assert.False(contextMenu.IsOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);

        popUp.OpenDropDown();
        Assert.True(popUp.IsOpen);
        popUp.OnKeyDown(new MacKeyEventArgs(MacKey.Down)); // United States -> Europe
        popUp.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.False(popUp.IsOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);
        Assert.Equal("eu", popUp.SelectedValue);
    }

    // -------------------------------------------------------------------------
    // 4. Win32PresenterFactory & X11PresenterFactory Fallback Diagnostics
    // -------------------------------------------------------------------------

    [Fact]
    public void Win32PresenterFactory_HeadlessNullHwnd_RecordsOrderedFallbackDiagnosticsAndRendersSoftwareFrame()
    {
        var optionsWithVulkan = new MacPlatformOptions { EnableVulkan = true };
        var (presenter, diagnostics) = Win32PresenterFactory.CreatePresenter(
            hwnd: IntPtr.Zero,
            width: 640,
            height: 480,
            options: optionsWithVulkan);

        using (presenter)
        {
            Assert.NotNull(presenter);
            Assert.Equal(RenderBackendType.Software, presenter.BackendType);
            Assert.Equal(RenderBackendType.Software, diagnostics.SelectedBackend);
            Assert.False(string.IsNullOrWhiteSpace(diagnostics.RendererDescription));

            // AngleEgl -> Wgl -> Vulkan -> Software
            Assert.Equal(4, diagnostics.Attempts.Count);
            Assert.Equal(RenderBackendType.AngleEgl, diagnostics.Attempts[0].Backend);
            Assert.False(diagnostics.Attempts[0].Succeeded);
            Assert.False(string.IsNullOrWhiteSpace(diagnostics.Attempts[0].Reason));

            Assert.Equal(RenderBackendType.Wgl, diagnostics.Attempts[1].Backend);
            Assert.False(diagnostics.Attempts[1].Succeeded);
            Assert.False(string.IsNullOrWhiteSpace(diagnostics.Attempts[1].Reason));

            Assert.Equal(RenderBackendType.Vulkan, diagnostics.Attempts[2].Backend);
            Assert.False(diagnostics.Attempts[2].Succeeded);
            Assert.False(string.IsNullOrWhiteSpace(diagnostics.Attempts[2].Reason));

            Assert.Equal(RenderBackendType.Software, diagnostics.Attempts[3].Backend);
            Assert.True(diagnostics.Attempts[3].Succeeded);

            // Verify full software presenter frame lifecycle works cleanly with MacWindowRoot
            var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass))
            {
                Content = new MacCard("Win32 Software Fallback", diagnostics.RendererDescription)
            };

            IMacCanvas? frameCanvas = presenter.BeginFrame(640, 480, dpiScale: 1f);
            Assert.NotNull(frameCanvas);
            root.RenderToCanvas(frameCanvas!, new MacSize(640f, 480f));
            presenter.EndFrame();

            presenter.Resize(320, 240);
            IMacCanvas? resizedCanvas = presenter.BeginFrame(320, 240, dpiScale: 1.5f);
            Assert.NotNull(resizedCanvas);
            root.RenderToCanvas(resizedCanvas!, new MacSize(320f / 1.5f, 240f / 1.5f));
            presenter.EndFrame();
        }

        // Software-only preference short-circuits directly on first attempt
        var (directSw, directDiag) = Win32PresenterFactory.CreatePresenter(
            hwnd: IntPtr.Zero,
            width: 320,
            height: 200,
            options: new MacPlatformOptions { PreferredBackends = new[] { RenderBackendType.Software } });

        using (directSw)
        {
            Assert.Equal(RenderBackendType.Software, directDiag.SelectedBackend);
            Assert.Single(directDiag.Attempts);
            Assert.True(directDiag.Attempts[0].Succeeded);
        }
    }

    [Fact]
    public void X11PresenterFactory_HeadlessNullDisplay_RecordsOrderedFallbackDiagnosticsAndRendersSoftwareFrame()
    {
        var optionsWithVulkan = new MacPlatformOptions { EnableVulkan = true };
        var (presenter, diagnostics) = X11PresenterFactory.CreatePresenter(
            display: IntPtr.Zero,
            window: IntPtr.Zero,
            visualInfo: IntPtr.Zero,
            width: 640,
            height: 480,
            options: optionsWithVulkan);

        using (presenter)
        {
            Assert.NotNull(presenter);
            Assert.Equal(RenderBackendType.Software, presenter.BackendType);
            Assert.Equal(RenderBackendType.Software, diagnostics.SelectedBackend);
            Assert.False(string.IsNullOrWhiteSpace(diagnostics.RendererDescription));

            // Egl -> Glx -> Vulkan -> Software
            Assert.Equal(4, diagnostics.Attempts.Count);
            Assert.Equal(RenderBackendType.Egl, diagnostics.Attempts[0].Backend);
            Assert.False(diagnostics.Attempts[0].Succeeded);
            Assert.False(string.IsNullOrWhiteSpace(diagnostics.Attempts[0].Reason));

            Assert.Equal(RenderBackendType.Glx, diagnostics.Attempts[1].Backend);
            Assert.False(diagnostics.Attempts[1].Succeeded);
            Assert.False(string.IsNullOrWhiteSpace(diagnostics.Attempts[1].Reason));

            Assert.Equal(RenderBackendType.Vulkan, diagnostics.Attempts[2].Backend);
            Assert.False(diagnostics.Attempts[2].Succeeded);
            Assert.False(string.IsNullOrWhiteSpace(diagnostics.Attempts[2].Reason));

            Assert.Equal(RenderBackendType.Software, diagnostics.Attempts[3].Backend);
            Assert.True(diagnostics.Attempts[3].Succeeded);

            // Verify full X11 software presenter frame lifecycle works headlessly without native X11 calls
            var root = new MacWindowRoot(MacTheme.Dark(MacVisualStyle.LiquidGlass))
            {
                Content = new MacCard("X11 Software Fallback", diagnostics.RendererDescription)
            };

            IMacCanvas? frameCanvas = presenter.BeginFrame(640, 480, dpiScale: 1f);
            Assert.NotNull(frameCanvas);
            root.RenderToCanvas(frameCanvas!, new MacSize(640f, 480f));
            presenter.EndFrame();

            presenter.Resize(400, 300);
            IMacCanvas? resizedCanvas = presenter.BeginFrame(400, 300, dpiScale: 2f);
            Assert.NotNull(resizedCanvas);
            root.RenderToCanvas(resizedCanvas!, new MacSize(200f, 150f));
            presenter.EndFrame();
        }

        // Software-only preference succeeds in a single attempt
        var (directSw, directDiag) = X11PresenterFactory.CreatePresenter(
            display: IntPtr.Zero,
            window: IntPtr.Zero,
            visualInfo: IntPtr.Zero,
            width: 320,
            height: 200,
            options: new MacPlatformOptions { PreferredBackends = new[] { RenderBackendType.Software } });

        using (directSw)
        {
            Assert.Equal(RenderBackendType.Software, directDiag.SelectedBackend);
            Assert.Single(directDiag.Attempts);
            Assert.True(directDiag.Attempts[0].Succeeded);
        }
    }
}
