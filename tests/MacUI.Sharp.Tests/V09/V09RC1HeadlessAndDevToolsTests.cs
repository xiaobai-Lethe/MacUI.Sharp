using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.V09;

/// <summary>
/// Comprehensive 5-TFM (<c>net48;net8.0;net9.0;net10.0;net11.0</c>) xUnit v3 verification suite for
/// <c>V0.9-RC1</c> (<c>0.9.0-rc.1</c>) Headless UI Testing SDK (<c>MacUI.Sharp.Headless</c>) &amp;
/// Built-In <c>F12</c> DevTools (<see cref="MacDevToolsOverlay"/>).
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V09RC1HeadlessAndDevToolsTests : IDisposable
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public V09RC1HeadlessAndDevToolsTests()
    {
        ResetGlobalState();
    }

    public void Dispose()
    {
        ResetGlobalState();
    }

    private static void ResetGlobalState()
    {
        MacWindowManager.CloseAll();
        MacWindowManager.UnbindHost();
        MacWindowManager.ShutdownMode = MacShutdownMode.OnLastWindowClose;
        MacWindowManager.MainWindow = null;
        MacScreen.RegisterProvider(null);
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        MacLocalization.Current.CurrentLanguage = MacLocalization.English;
    }

    private static void AssertValidPngHeader(byte[]? pngBytes)
    {
        Assert.NotNull(pngBytes);
        Assert.True(pngBytes!.Length > PngSignature.Length);
        for (int i = 0; i < PngSignature.Length; i++)
        {
            Assert.Equal(PngSignature[i], pngBytes[i]);
        }
    }

    private static void AssertCanvasCoordinatesFinite(RecordingCanvas canvas)
    {
        for (int i = 0; i < canvas.Records.Count; i++)
        {
            MacRect b = canvas.Records[i].Bounds;
            Assert.False(float.IsNaN(b.X) || float.IsInfinity(b.X), "Non-finite X in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Y) || float.IsInfinity(b.Y), "Non-finite Y in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Width) || float.IsInfinity(b.Width), "Non-finite Width in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Height) || float.IsInfinity(b.Height), "Non-finite Height in " + canvas.Records[i].Command);
        }
    }

    private sealed class PointerProbeElement : MacElement
    {
        public int LeftClickCount { get; private set; }
        public int DoubleClickCount { get; private set; }
        public int RightClickCount { get; private set; }

        public PointerProbeElement()
        {
            IsFocusable = true;
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button == MacPointerButton.Right)
            {
                RightClickCount++;
                e.Handled = true;
                return;
            }

            if (e.Button == MacPointerButton.Left)
            {
                if (e.ClickCount >= 2)
                    DoubleClickCount++;
                else
                    LeftClickCount++;

                e.Handled = true;
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float width = float.IsInfinity(availableSize.Width)
                ? 180f
                : Math.Min(180f, availableSize.Width);
            return new MacSize(width, 34f);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            canvas.DrawRect(Bounds, new MacSolidBrush(EffectiveTheme.AccentColor));
        }
    }

    private sealed class GridRecord
    {
        public GridRecord(int id, string name, string status)
        {
            Id = id;
            Name = name;
            Status = status;
        }

        public int Id { get; }
        public string Name { get; }
        public string Status { get; }
    }

    private static MacDataGrid CreateSampleDataGrid()
    {
        var grid = new MacDataGrid
        {
            Name = "SampleGrid",
            AutomationId = "sample.grid",
            Height = 200f,
            HeaderHeight = 32f,
            RowHeight = 30f
        };

        grid.AddColumn(new MacDataGridColumn("Id", "ID", width: 80f, MacTextAlignment.End)
        {
            ValueSelector = row => ((GridRecord)row).Id.ToString(CultureInfo.InvariantCulture)
        });
        grid.AddColumn(new MacDataGridColumn("Name", "Name", width: 180f)
        {
            ValueSelector = row => ((GridRecord)row).Name
        });
        grid.AddColumn(new MacDataGridColumn("Status", "Status", width: 140f)
        {
            ValueSelector = row => ((GridRecord)row).Status
        });

        grid.SetItems(new object[]
        {
            new GridRecord(1, "Alpha", "Active"),
            new GridRecord(2, "Beta", "Ready"),
            new GridRecord(3, "Gamma", "Idle"),
            new GridRecord(4, "Delta", "Paused")
        });

        return grid;
    }

    // =========================================================================
    // 1. Headless Platform Host & UseHeadless() (3 tests)
    // =========================================================================

    [Fact]
    public void MacHeadlessPlatformHost_WindowCreation_VirtualClock_PumpFrames_ScreenInfo_Clipboard_AndQuit()
    {
        using var host = new MacHeadlessPlatformHost(
            dpiScale: 1.5f,
            defaultScreenSize: new MacSize(1920f, 1080f),
            autoQuitOnRun: false);

        Assert.Equal("Headless (Skia Offscreen)", host.PlatformName);
        Assert.Equal(1.5f, host.DpiScale);
        Assert.Equal(new MacSize(1920f, 1080f), host.DefaultScreenSize);
        Assert.Equal(0.0, host.VirtualTimeSeconds);
        Assert.False(host.IsRunning);

        // Default virtual primary screen reflects configured DIP size and DPI scale.
        MacScreenInfo defaultPrimary = Assert.Single(host.GetAllScreens());
        Assert.True(defaultPrimary.IsPrimary);
        Assert.Equal(1.5f, defaultPrimary.DpiScale);
        Assert.Equal(2880f, defaultPrimary.Bounds.Width);
        Assert.Equal(1620f, defaultPrimary.Bounds.Height);

        // Custom dual-monitor topology & lookup queries.
        host.SetScreens(new[]
        {
            new MacScreenInfo("Primary", new MacRect(0f, 0f, 2560f, 1440f), new MacRect(0f, 0f, 2560f, 1400f), dpiScale: 2f, refreshRateHz: 120, isPrimary: true),
            new MacScreenInfo("Secondary", new MacRect(2560f, 0f, 1920f, 1080f), new MacRect(2560f, 0f, 1920f, 1040f), dpiScale: 1f, refreshRateHz: 60, isPrimary: false)
        });
        Assert.Equal(2, host.GetAllScreens().Count);
        Assert.Equal("Secondary", host.GetScreenFromPoint(new MacPoint(3000f, 300f))?.DeviceName);

        // Window creation, tracking, and shared InMemoryClipboard.
        MacHeadlessWindow window = host.CreateWindow(new MacWindowOptions
        {
            Title = "Headless Host Window",
            Width = 640,
            Height = 480
        });
        MacHeadlessWindow tracked = Assert.Single(host.Windows);
        Assert.Same(window, tracked);
        Assert.Same(window, host.MainWindow);
        Assert.Same(host.Clipboard, window.Clipboard);
        Assert.Equal("Primary", host.GetScreenFromWindow(window.NativeHandle)?.DeviceName);

        host.Clipboard.SetText("HeadlessClipboardPayload");
        Assert.Equal("HeadlessClipboardPayload", window.Clipboard.GetText());

        var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Content = new MacLabel("Host Render Probe")
        };
        window.Root = root;

        // Deterministic virtual clock advancement and multi-frame pumping.
        host.AdvanceTime(0.25);
        Assert.InRange(host.VirtualTimeSeconds, 0.249, 0.251);
        Assert.Equal(0, window.FrameCount);

        host.PumpFrames(3, 1.0 / 60.0);
        Assert.Equal(3, window.FrameCount);
        Assert.Equal(3, window.PresentCount);
        Assert.InRange(host.VirtualTimeSeconds, 0.299, 0.301);

        // Run loop processes queued UI actions and exits cleanly when Quit() is called.
        bool ranUiAction = false;
        host.PostToUiThread(() =>
        {
            ranUiAction = true;
            host.Quit();
        });
        Assert.Equal(1, host.PendingUiActionCount);

        host.Run(window);

        Assert.True(ranUiAction);
        Assert.False(host.IsRunning);
        Assert.True(window.IsVisible);
        Assert.Equal(0, host.PendingUiActionCount);
    }

    [Fact]
    public void MacHeadlessWindow_Resize_DpiScale_ShowHideClose_Activation_AndFrameCounters()
    {
        using var window = new MacHeadlessWindow("Lifecycle Window", 800f, 500f, dpiScale: 1f);
        var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Content = new MacPushButton("Ready", MacButtonVariant.Primary)
        };
        window.Root = root;

        var resizeLog = new List<MacSize>();
        var dpiLog = new List<float>();
        var activationLog = new List<bool>();
        int closedCount = 0;

        window.Resized += size => resizeLog.Add(size);
        window.DpiChanged += dpi => dpiLog.Add(dpi);
        window.ActivationChanged += active => activationLog.Add(active);
        window.Closed += () => closedCount++;

        Assert.False(window.IsVisible);
        Assert.False(window.IsClosed);
        Assert.Equal(0, window.FrameCount);
        Assert.Equal(0, window.PresentCount);

        window.Show();
        Assert.True(window.IsVisible);
        Assert.True(window.IsActive);

        window.Hide();
        Assert.False(window.IsVisible);
        Assert.False(window.IsActive);

        window.Activate();
        Assert.True(window.IsVisible);
        Assert.True(window.IsActive);
        Assert.Equal(new[] { false, true }, activationLog);

        window.Resize(1024f, 680f);
        Assert.Equal(1024f, window.Width);
        Assert.Equal(680f, window.Height);
        Assert.Equal(new MacSize(1024f, 680f), window.ClientSize);
        Assert.Equal(new MacSize(1024f, 680f), Assert.Single(resizeLog));

        window.SetDpiScale(2f);
        Assert.Equal(2f, window.DpiScale);
        Assert.Equal(2f, Assert.Single(dpiLog));
        Assert.True(window.InvalidationCount > 0);

        window.PumpFrame(deltaSeconds: 1.0 / 60.0, renderWithSkia: false);
        Assert.Equal(1, window.FrameCount);
        Assert.Equal(1, window.PresentCount);
        Assert.NotNull(window.LastRecordingCanvas);
        Assert.Equal(0, window.LastRecordingCanvas!.SaveDepth);
        Assert.NotEmpty(window.LastRecordingCanvas.Records);

        byte[] pngBytes = window.RenderToPngBytes();
        Assert.Equal(2, window.FrameCount);
        Assert.Equal(2, window.PresentCount);
        AssertValidPngHeader(pngBytes);
        Assert.Same(pngBytes, window.LastRenderedPngBytes);

        window.Close();
        Assert.True(window.IsClosed);
        Assert.False(window.IsVisible);
        Assert.False(window.IsActive);
        Assert.Equal(1, closedCount);
    }

    [Fact]
    public void MacAppBuilder_UseHeadless_And_UseDevTools_WiresHostWindowAndOverlay()
    {
        using var host = MacHeadlessExtensions.CreateHeadlessHost(
            dpiScale: 1.5f,
            defaultScreenSize: new MacSize(1600f, 900f));
        host.AutoQuitOnRun = true;
        host.AutoRunFrameCount = 2;

        MacWindowRoot? capturedRoot = null;
        MacHeadlessWindow? capturedWindow = null;
        bool sawDevToolsDuringConfigure = false;

        MacAppBuilder builder = MacApp.Create()
            .UseHeadless(host)
            .UseTitle("Headless App Builder")
            .UseSize(900, 600)
            .UseTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseDevTools(MacKey.F12, options =>
            {
                options.ShowPerformanceHud = true;
                options.DockPosition = MacDevToolsDockPosition.Bottom;
                options.PanelWidth = 300f;
            })
            .UseContent(_ => new MacLabel("Builder Content") { Name = "BuilderLabel" })
            .ConfigureWindow((root, win) =>
            {
                capturedRoot = root;
                capturedWindow = win as MacHeadlessWindow;
                sawDevToolsDuringConfigure = root.DevToolsOverlay != null;
            });

        Assert.Same(host, builder.PlatformHost);
        Assert.NotNull(builder.DevToolsOptions);
        Assert.Equal(MacKey.F12, builder.DevToolsOptions!.ToggleKey);
        Assert.True(builder.DevToolsOptions.ShowPerformanceHud);
        Assert.Equal(MacDevToolsDockPosition.Bottom, builder.DevToolsOptions.DockPosition);

        builder.Run();

        Assert.True(sawDevToolsDuringConfigure);
        Assert.NotNull(capturedRoot);
        Assert.NotNull(capturedWindow);
        Assert.Equal(2, capturedWindow!.FrameCount);
        Assert.Equal(2, capturedWindow.PresentCount);
        Assert.NotNull(capturedRoot!.DevToolsOverlay);
        Assert.True(capturedRoot.DevToolsOverlay!.ShowPerformanceHud);
        Assert.Equal(MacDevToolsDockPosition.Bottom, capturedRoot.DevToolsOverlay.Options.DockPosition);
        Assert.Equal(300f, capturedRoot.DevToolsOverlay.Options.PanelWidth);
        Assert.Equal("Builder Content", capturedRoot.FindByName<MacLabel>("BuilderLabel")?.Text);

        // Also verify UseHeadless(dpiScale) factory overload + BuildRoot(out IDisposable) DevTools attachment.
        MacWindowRoot headlessRoot = MacApp.Create()
            .UseHeadless(dpiScale: 2f)
            .UseDevTools(MacKey.F11)
            .UseContent(new MacPushButton("OK"))
            .BuildRoot(out IDisposable binding);

        using (binding)
        {
            Assert.NotNull(headlessRoot.DevToolsOverlay);
            Assert.Equal(MacKey.F11, headlessRoot.DevToolsOverlay!.Options.ToggleKey);
        }
    }

    // =========================================================================
    // 2. MacTestSession Interactive E2E Flows (6 tests)
    // =========================================================================

    [Fact]
    public void MacTestSession_PointerInteractions_Click_DoubleClick_RightClick_DragSlider_AndScrollWheel()
    {
        int buttonClicks = 0;
        var button = new MacPushButton("Trigger", MacButtonVariant.Primary)
        {
            Name = "TriggerBtn",
            Width = 140f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };
        button.Clicked += () => buttonClicks++;

        var probe = new PointerProbeElement
        {
            Name = "PointerProbe",
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };

        var slider = new MacSlider(0d, 100d, 15d)
        {
            Name = "VolumeSlider",
            Width = 260f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };
        int sliderChangedCount = 0;
        slider.ValueChanged += _ => sliderChangedCount++;

        var scrollContent = new MacStackPanel(MacOrientation.Vertical, 6f);
        for (int i = 0; i < 24; i++)
        {
            scrollContent.Add(new MacLabel("Scroll Row " + i.ToString(CultureInfo.InvariantCulture)));
        }

        var scrollViewer = new MacScrollViewer
        {
            Name = "MainScroller",
            Height = 160f,
            Content = scrollContent
        };

        var stack = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            Padding = new MacThickness(16f)
        }.AddRange(button, probe, slider, scrollViewer);

        using var session = MacTestSession.Create(stack, width: 720f, height: 520f);

        // Click, DoubleClick, RightClick
        session.Click(button);
        Assert.Equal(1, buttonClicks);

        session.Click(probe);
        session.DoubleClick(probe);
        session.RightClick(probe);
        Assert.Equal(2, probe.LeftClickCount); // 1 from Click + 1 from first press of DoubleClick
        Assert.Equal(1, probe.DoubleClickCount);
        Assert.Equal(1, probe.RightClickCount);

        // Drag slider from left end to right end
        MacPoint dragStart = slider.PointToWindow(new MacPoint(slider.Bounds.Left + 10f, slider.Bounds.CenterY));
        MacPoint dragEnd = slider.PointToWindow(new MacPoint(slider.Bounds.Right - 10f, slider.Bounds.CenterY));
        session.Drag(dragStart, dragEnd, steps: 10);
        Assert.True(sliderChangedCount > 0);
        Assert.InRange(slider.Value, 85d, 100d);

        // ScrollWheel updates ScrollOffsetY (negative deltaY scrolls down)
        Assert.Equal(0f, scrollViewer.ScrollOffsetY);
        Assert.True(scrollViewer.MaxScrollOffsetY > 0f);
        session.ScrollWheel(scrollViewer, deltaX: 0f, deltaY: -3f);
        session.PumpUntilIdle();
        Assert.True(scrollViewer.ScrollOffsetY > 0f);
    }

    [Fact]
    public void MacTestSession_Keyboard_Text_Clipboard_ImeComposition_AndFormEnterSubmit()
    {
        var primaryInput = new MacTextField("Enter name")
        {
            Name = "PrimaryInput",
            Width = 280f
        };
        var pasteTarget = new MacTextField("Paste here")
        {
            Name = "PasteTarget",
            Width = 280f
        };

        int submitCount = 0;
        var form = new MacForm(spacing: 10f)
        {
            Padding = new MacThickness(16f),
            SubmitOnEnter = true
        };
        form.AddField("Name", primaryInput, required: true);
        form.AddField("Mirror", pasteTarget, required: false);
        form.Submitted += () => submitCount++;

        using var session = MacTestSession.Create(form, width: 640f, height: 420f);

        // Click, TypeText, Ctrl+A, Ctrl+C
        session
            .Click(primaryInput)
            .TypeText("Hello");

        Assert.Same(primaryInput, session.FocusedElement);
        Assert.Equal("Hello", primaryInput.Text);

        session
            .PressKey(MacKey.A, MacKeyModifiers.Control)
            .PressKey(MacKey.C, MacKeyModifiers.Control);

        Assert.Equal("Hello", session.GetClipboardText());

        // Click second field and Ctrl+V paste from isolated session clipboard
        session
            .Click(pasteTarget)
            .PressKey(MacKey.V, MacKeyModifiers.Control);

        Assert.Equal("Hello", pasteTarget.Text);

        // Focus back to primaryInput and test IME pre-edit + commit
        session
            .Click(primaryInput)
            .SendImeComposition("nihao", cursorIndex: 5, isActive: true, isCommitted: false);

        Assert.True(primaryInput.IsImeComposing);
        Assert.Equal("nihao", primaryInput.ImeCompositionText);

        session.SendImeComposition("你好", cursorIndex: 2, isActive: false, isCommitted: true);

        Assert.False(primaryInput.IsImeComposing);
        Assert.Equal(string.Empty, primaryInput.ImeCompositionText);
        Assert.Contains("你好", primaryInput.Text, StringComparison.Ordinal);

        // Press Enter to trigger MacForm Enter submit
        session.PressKey(MacKey.Enter);
        Assert.Equal(1, submitCount);
    }

    [Fact]
    public void MacTestSession_VirtualClock_TooltipHoverShowDelay_AndPressDismiss()
    {
        var saveButton = new MacPushButton("Save", MacButtonVariant.Primary)
        {
            Name = "SaveButton",
            Tooltip = "Save current workspace",
            Width = 160f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };

        var container = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            Padding = new MacThickness(24f)
        }.Add(saveButton);

        using var session = MacTestSession.Create(container, width: 640f, height: 360f);

        double showDelay = session.Root.TooltipService.ShowDelaySeconds;
        Assert.True(showDelay > 0.0);
        Assert.False(session.Root.TooltipService.IsTooltipVisible);

        // Hover target: tooltip stays hidden before ShowDelaySeconds elapses.
        session.MoveTo(saveButton);
        session.StepTime(showDelay * 0.4, steps: 4);
        Assert.False(session.Root.TooltipService.IsTooltipVisible);

        // Advance past ShowDelaySeconds and pump fade-in to steady visibility.
        session.StepTime(showDelay * 0.75 + 0.05, steps: 10);
        session.PumpUntilIdle();

        Assert.True(session.Root.TooltipService.IsTooltipVisible);
        Assert.Equal("Save current workspace", session.Root.TooltipService.ActiveText);
        Assert.Same(saveButton, session.Root.TooltipService.ActiveTarget);
        Assert.True(session.VirtualClockSeconds >= showDelay);

        // Pressing pointer button immediately dismisses the visible tooltip.
        session.Click(saveButton);
        Assert.False(session.Root.TooltipService.IsTooltipVisible);
    }

    [Fact]
    public void MacTestSession_MultiControlE2E_TabStripSelectAndClose()
    {
        var tabStrip = new MacTabStrip
        {
            Name = "DocumentTabs",
            ShowAddButton = true
        };
        tabStrip
            .AddTab("Overview")
            .AddTab("Diagnostics")
            .AddTab("Logs");

        var selectedIndices = new List<int>();
        MacTabStripItem? closedItem = null;
        tabStrip.SelectionChanged += idx => selectedIndices.Add(idx);
        tabStrip.TabClosed += item => closedItem = item;

        var layout = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            Padding = new MacThickness(12f)
        }.Add(tabStrip);

        using var session = MacTestSession.Create(layout, width: 760f, height: 320f);

        Assert.Equal(3, tabStrip.Items.Count);
        Assert.Equal(0, tabStrip.SelectedIndex);

        // Click on the body (left side, avoiding close button) of the second tab ("Diagnostics").
        MacRect secondTabRect = tabStrip.GetTabBounds(1);
        Assert.False(secondTabRect.IsEmpty);
        MacPoint selectSecondTabPoint = tabStrip.PointToWindow(new MacPoint(secondTabRect.Left + 24f, secondTabRect.CenterY));
        session.Click(selectSecondTabPoint);

        Assert.Equal(1, tabStrip.SelectedIndex);
        Assert.Equal("Diagnostics", tabStrip.SelectedItem?.Title);
        Assert.Contains(1, selectedIndices);

        // Click the close button of the second tab ("Diagnostics").
        MacRect closeRect = tabStrip.GetCloseButtonBounds(1);
        Assert.False(closeRect.IsEmpty);
        MacPoint closePoint = tabStrip.PointToWindow(closeRect.Center);
        session.Click(closePoint);

        Assert.Equal(2, tabStrip.Items.Count);
        Assert.NotNull(closedItem);
        Assert.Equal("Diagnostics", closedItem!.Title);

        RecordingCanvas canvas = session.RenderToRecordingCanvas();
        Assert.Equal(0, canvas.SaveDepth);
    }

    [Fact]
    public void MacTestSession_MultiControlE2E_DataGridRowSelectAndCtrlCTsvCopy()
    {
        MacDataGrid grid = CreateSampleDataGrid();
        var container = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            Padding = new MacThickness(12f)
        }.Add(grid);

        using var session = MacTestSession.Create(container, width: 720f, height: 380f);

        Assert.Equal(4, grid.ViewItems.Count);
        Assert.False(grid.Selection.HasSelection);

        // Click row index 1 ("2", "Beta", "Ready") directly beneath the sticky header.
        float row1Y = grid.Bounds.Y + grid.HeaderHeight + grid.RowHeight * 1.5f;
        MacPoint row1Point = grid.PointToWindow(new MacPoint(grid.Bounds.X + 40f, row1Y));

        session
            .Click(row1Point)
            .PressKey(MacKey.C, MacKeyModifiers.Control);

        Assert.Same(grid, session.FocusedElement);
        Assert.True(grid.Selection.IsSelected(1));
        Assert.Equal("2\tBeta\tReady", session.GetClipboardText());
    }

    [Fact]
    public void MacTestSession_Resize_SetDpiScale_RenderToRecordingCanvas_AndRenderToPngBytes()
    {
        var content = new MacStackPanel(MacOrientation.Vertical, 10f)
        {
            Padding = new MacThickness(16f)
        }.AddRange(
            new MacLabel("Snapshot Header") { Name = "HeaderLabel" },
            new MacPushButton("Confirm", MacButtonVariant.Primary),
            new MacProgressBar(65d, 100d));

        using var session = MacTestSession.Create(content, width: 640f, height: 400f, dpiScale: 1f);

        Assert.Equal(new MacSize(640f, 400f), session.ViewportSize);
        Assert.Equal(1f, session.DpiScale);
        Assert.Equal(0, session.RenderedFrameCount);

        session.Resize(800f, 520f);
        Assert.Equal(new MacSize(800f, 520f), session.ViewportSize);
        Assert.Equal(800f, session.Root.Bounds.Width);
        Assert.Equal(520f, session.Root.Bounds.Height);

        session.SetDpiScale(2f);
        Assert.Equal(2f, session.DpiScale);

        RecordingCanvas recorded = session.RenderToRecordingCanvas();
        Assert.Equal(0, recorded.SaveDepth);
        Assert.NotEmpty(recorded.Records);
        AssertCanvasCoordinatesFinite(recorded);
        Assert.Equal(1, session.RenderedFrameCount);

        byte[] png = session.RenderToPngBytes();
        Assert.Equal(2, session.RenderedFrameCount);
        AssertValidPngHeader(png);

        // Verify 2x DPI physical pixel dimensions (800*2 x 520*2 = 1600x1040).
        MacImageDiffResult selfDiff = MacSnapshotAssert.ComparePngBytes(png, png);
        Assert.Equal(1600, selfDiff.Width);
        Assert.Equal(1040, selfDiff.Height);
    }

    // =========================================================================
    // 3. MacVisualTreeQuery DSL (3 tests)
    // =========================================================================

    [Fact]
    public void MacVisualTreeQuery_FindByName_FindByAutomationId_FindAll_AndFindFirst()
    {
        var titleLabel = new MacLabel("Settings") { Name = "TitleLabel" };
        var subtitleLabel = new MacLabel("Subtitle") { Name = "SubtitleLabel" };
        var emailField = new MacTextField("user@example.com") { Name = "EmailField", AutomationId = "form.email" };
        var primaryBtn = new MacPushButton("Save", MacButtonVariant.Primary) { Name = "PrimaryBtn", AutomationId = "form.save" };
        var disabledBtn = new MacPushButton("Archive") { Name = "ArchiveBtn", IsEnabled = false };
        var autoSaveBox = new MacCheckBox("Auto Save") { AutomationId = "form.autosave" };

        var panel = new MacStackPanel(MacOrientation.Vertical, 8f)
            .AddRange(titleLabel, subtitleLabel, emailField, primaryBtn, disabledBtn, autoSaveBox);

        using var session = MacTestSession.Create(panel, width: 640f, height: 420f);

        Assert.Same(primaryBtn, session.FindByName("PrimaryBtn"));
        Assert.Same(primaryBtn, session.FindByName<MacPushButton>("PrimaryBtn"));
        Assert.Null(session.FindByName<MacTextField>("PrimaryBtn"));
        Assert.Null(session.FindByName("DoesNotExist"));

        Assert.Same(emailField, session.FindByAutomationId("form.email"));
        Assert.Same(emailField, session.FindByAutomationId<MacTextField>("form.email"));
        Assert.Same(autoSaveBox, session.FindByAutomationId<MacCheckBox>("form.autosave"));
        Assert.Null(session.FindByAutomationId<MacPushButton>("form.email"));

        IReadOnlyList<MacPushButton> allButtons = session.FindAll<MacPushButton>();
        Assert.Equal(2, allButtons.Count);

        IReadOnlyList<MacPushButton> enabledButtons = session.FindAll<MacPushButton>(b => b.IsEnabled);
        Assert.Same(primaryBtn, Assert.Single(enabledButtons));

        MacLabel? foundSubtitle = session.FindFirst<MacLabel>(l => l.Text == "Subtitle");
        Assert.Same(subtitleLabel, foundSubtitle);

        // Verify direct MacElement extension overloads match session overloads.
        Assert.Same(primaryBtn, panel.FindByName<MacPushButton>("PrimaryBtn"));
        Assert.Same(emailField, panel.FindByAutomationId<MacTextField>("form.email"));
    }

    [Fact]
    public void MacVisualTreeQuery_FindByClass_FindByAccessibilityRole_AndFindAtPoint()
    {
        var primaryBtn = new MacPushButton("Deploy", MacButtonVariant.Primary)
        {
            Name = "DeployBtn",
            Width = 150f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };
        primaryBtn.AddClass("action-pill");

        var dangerBtn = new MacPushButton("Delete")
        {
            Name = "DeleteBtn",
            Width = 150f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };
        dangerBtn.AddClass("action-pill").AddClass("danger");

        var statusLabel = new MacLabel("Ready");
        statusLabel.AddClass("action-pill");

        var checkBox = new MacCheckBox("Enable Telemetry")
        {
            Name = "TelemetryCheck"
        };

        var panel = new MacStackPanel(MacOrientation.Vertical, 10f)
        {
            Padding = new MacThickness(20f)
        }.AddRange(primaryBtn, dangerBtn, statusLabel, checkBox);

        using var session = MacTestSession.Create(panel, width: 640f, height: 400f);

        IReadOnlyList<MacElement> pillElements = session.FindByClass("  ACTION-PILL ");
        Assert.Equal(3, pillElements.Count);
        Assert.Contains(primaryBtn, pillElements);
        Assert.Contains(dangerBtn, pillElements);
        Assert.Contains(statusLabel, pillElements);

        IReadOnlyList<MacPushButton> dangerButtons = session.FindByClass<MacPushButton>("danger");
        Assert.Same(dangerBtn, Assert.Single(dangerButtons));

        IReadOnlyList<MacElement> roleButtons = session.FindByAccessibilityRole(MacAccessibilityRole.Button);
        Assert.Contains(primaryBtn, roleButtons);
        Assert.Contains(dangerBtn, roleButtons);

        IReadOnlyList<MacElement> roleChecks = session.FindByAccessibilityRole(MacAccessibilityRole.CheckBox);
        Assert.Same(checkBox, Assert.Single(roleChecks));

        MacElement? hit = session.FindAtPoint(session.GetElementCenter(primaryBtn));
        Assert.Same(primaryBtn, hit);

        MacElement? outOfBounds = session.FindAtPoint(new MacPoint(-40f, -40f));
        Assert.Null(outOfBounds);
    }

    [Fact]
    public void MacVisualTreeQuery_DumpVisualTree_ContainsTypesNamesBoundsFocusAndVisibility()
    {
        var searchField = new MacTextField("Find")
        {
            Name = "SearchBox",
            AutomationId = "toolbar.search",
            Width = 220f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };
        searchField.AddClass("compact-input");

        var hiddenLabel = new MacLabel("Hidden Status")
        {
            Name = "HiddenNote",
            IsVisible = false
        };

        var panel = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            Padding = new MacThickness(12f)
        }.AddRange(searchField, hiddenLabel);

        using var session = MacTestSession.Create(panel, width: 640f, height: 360f);
        session.Click(searchField);
        Assert.True(searchField.IsFocused);

        string dump = session.DumpVisualTree(maxDepth: 16);

        Assert.Contains("MacWindowRoot", dump, StringComparison.Ordinal);
        Assert.Contains("MacTextField", dump, StringComparison.Ordinal);
        Assert.Contains("Name=\"SearchBox\"", dump, StringComparison.Ordinal);
        Assert.Contains("AutomationId=\"toolbar.search\"", dump, StringComparison.Ordinal);
        Assert.Contains("Bounds=(", dump, StringComparison.Ordinal);
        Assert.Contains("Visible=true", dump, StringComparison.Ordinal);
        Assert.Contains("Focused=true", dump, StringComparison.Ordinal);
        Assert.Contains("Classes=[compact-input]", dump, StringComparison.Ordinal);
        Assert.Contains("Name=\"HiddenNote\"", dump, StringComparison.Ordinal);
        Assert.Contains("Visible=false", dump, StringComparison.Ordinal);
        Assert.Contains("AccessibilityRole=", dump, StringComparison.Ordinal);
    }

    // =========================================================================
    // 4. MacSnapshotAssert Golden PNG & Perceptual Diff (4 tests)
    // =========================================================================

    [Fact]
    public void MacSnapshotAssert_IdenticalPngs_ReportZeroDiffAndExactMatch()
    {
        var content = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            Padding = new MacThickness(16f)
        }.AddRange(
            new MacLabel("Deterministic Frame"),
            new MacPushButton("Apply", MacButtonVariant.Primary));

        using var session = MacTestSession.Create(
            content,
            width: 360f,
            height: 220f,
            dpiScale: 1f,
            theme: MacTheme.Light(MacVisualStyle.LiquidGlass));

        byte[] firstPng = session.RenderToPngBytes();
        byte[] secondPng = session.RenderToPngBytes();

        MacImageDiffResult diff = MacSnapshotAssert.ComparePngBytes(
            firstPng,
            secondPng,
            channelTolerance: 0,
            generateDiffImage: true);

        Assert.True(diff.DimensionsMatch);
        Assert.Equal(360, diff.Width);
        Assert.Equal(220, diff.Height);
        Assert.Equal(0L, diff.DifferentPixels);
        Assert.Equal(0.0, diff.DifferentPixelRatio);
        Assert.Equal((byte)0, diff.MaxChannelDelta);
        Assert.Equal(0.0, diff.MeanAbsoluteError);
        Assert.True(diff.IsMatch(maxDifferentPixelRatio: 0.0, maxChannelDelta: 0));
        AssertValidPngHeader(diff.DiffPngBytes);

        diff.ThrowIfMismatch(maxDifferentPixelRatio: 0.0, context: "IdenticalSnapshot");
    }

    [Fact]
    public void MacSnapshotAssert_ModifiedUi_ReportsDifferentPixels_DiffPng_AndThrowIfMismatch()
    {
        var statusLabel = new MacLabel("Original State");
        var actionBtn = new MacPushButton("Run", MacButtonVariant.Primary);
        var panel = new MacStackPanel(MacOrientation.Vertical, 10f)
        {
            Padding = new MacThickness(16f)
        }.AddRange(statusLabel, actionBtn);

        using var session = MacTestSession.Create(
            panel,
            width: 360f,
            height: 220f,
            dpiScale: 1f,
            theme: MacTheme.Light(MacVisualStyle.LiquidGlass, MacAccentColor.Blue));

        byte[] baselinePng = session.RenderToPngBytes();

        // Modify both text and accent color to ensure visible pixel deltas.
        statusLabel.Text = "Updated Visual State!";
        session.Root.Theme = MacTheme.Light(MacVisualStyle.LiquidGlass, MacAccentColor.Pink);
        session.Layout();

        byte[] modifiedPng = session.RenderToPngBytes();

        MacImageDiffResult diff = MacSnapshotAssert.ComparePngBytes(
            baselinePng,
            modifiedPng,
            channelTolerance: 0,
            generateDiffImage: true);

        Assert.True(diff.DimensionsMatch);
        Assert.True(diff.DifferentPixels > 0L);
        Assert.True(diff.DifferentPixelRatio > 0.0);
        Assert.True(diff.MaxChannelDelta > 0);
        Assert.False(diff.IsMatch(maxDifferentPixelRatio: 0.0));
        AssertValidPngHeader(diff.DiffPngBytes);

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
            () => diff.ThrowIfMismatch(maxDifferentPixelRatio: 0.0, context: "ModifiedUi"));
        Assert.Contains("ModifiedUi", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MacSnapshotAssert_MismatchedDimensions_ReportsDimensionsMismatchAndRatioOne()
    {
        byte[] smallPng = MacSnapshotAssert.RenderToPngBytes(
            new MacPushButton("Small", MacButtonVariant.Primary),
            new MacSize(240f, 120f),
            dpiScale: 1f,
            clearColor: MacColor.White);

        byte[] largePng = MacSnapshotAssert.RenderToPngBytes(
            new MacPushButton("Large", MacButtonVariant.Primary),
            new MacSize(360f, 180f),
            dpiScale: 1f,
            clearColor: MacColor.White);

        MacImageDiffResult diff = MacSnapshotAssert.ComparePngBytes(
            smallPng,
            largePng,
            generateDiffImage: true);

        Assert.False(diff.DimensionsMatch);
        Assert.Equal(240, diff.ExpectedWidth);
        Assert.Equal(120, diff.ExpectedHeight);
        Assert.Equal(360, diff.Width);
        Assert.Equal(180, diff.Height);
        Assert.Equal(1.0, diff.DifferentPixelRatio);
        Assert.False(diff.IsMatch(maxDifferentPixelRatio: 1.0));
        AssertValidPngHeader(diff.DiffPngBytes);

        Assert.Throws<InvalidOperationException>(() => diff.ThrowIfMismatch(1.0, "DimensionMismatch"));
    }

    [Fact]
    public void MacSnapshotAssert_CompareGoldenFile_CreatesTempGoldenAndMatches_WithPerceptualHash()
    {
        string tempDir = Path.Combine(
            Path.GetTempPath(),
            "MacUISharp_V09RC1_Golden_" + Guid.NewGuid().ToString("N"));
        string goldenPath = Path.Combine(tempDir, "nested", "button-golden.png");

        try
        {
            using var session = MacTestSession.Create(
                new MacStackPanel(MacOrientation.Vertical, 8f)
                {
                    Padding = new MacThickness(14f)
                }.AddRange(
                    new MacLabel("Golden Baseline"),
                    new MacPushButton("Verify", MacButtonVariant.Primary)),
                width: 320f,
                height: 180f,
                dpiScale: 1f,
                theme: MacTheme.Dark(MacVisualStyle.LiquidGlass));

            byte[] actualPng = session.RenderToPngBytes();

            // Missing file throws FileNotFoundException when updateGoldenIfMissing is false.
            Assert.Throws<FileNotFoundException>(() =>
                MacSnapshotAssert.CompareGoldenFile(goldenPath, actualPng, updateGoldenIfMissing: false));

            // Recording mode creates missing parent folders and writes baseline PNG.
            MacImageDiffResult recorded = MacSnapshotAssert.CompareGoldenFile(
                goldenPath,
                actualPng,
                maxDifferentPixelRatio: 0.0,
                channelTolerance: 0,
                updateGoldenIfMissing: true);

            Assert.True(File.Exists(goldenPath));
            Assert.True(recorded.DimensionsMatch);
            Assert.Equal(0L, recorded.DifferentPixels);
            Assert.True(recorded.IsMatch(0.0));

            // Subsequent comparison against persisted golden file succeeds cleanly.
            MacImageDiffResult verified = MacSnapshotAssert.CompareGoldenFile(
                goldenPath,
                actualPng,
                maxDifferentPixelRatio: 0.0,
                channelTolerance: 0,
                updateGoldenIfMissing: false);

            Assert.True(verified.DimensionsMatch);
            Assert.Equal(0L, verified.DifferentPixels);
            Assert.True(verified.IsMatch(0.0));

            // Perceptual dHash & Hamming distance verification.
            byte[] goldenBytes = File.ReadAllBytes(goldenPath);
            ulong actualHash = MacSnapshotAssert.ComputePerceptualHash64(actualPng);
            ulong goldenHash = MacSnapshotAssert.ComputePerceptualHash64(goldenBytes);

            Assert.Equal(goldenHash, actualHash);
            Assert.Equal(0, MacSnapshotAssert.HammingDistance(actualHash, goldenHash));
            Assert.Equal(4, MacSnapshotAssert.HammingDistance(0x0FUL, 0x00UL));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    // =========================================================================
    // 5. Built-In MacDevToolsOverlay, Inspector & Telemetry (6 tests)
    // =========================================================================

    [Fact]
    public void MacDevToolsOverlay_F12Press_TogglesIsOpen_AndFiresOpenChanged()
    {
        using var session = MacTestSession.Create(
            new MacStackPanel(MacOrientation.Vertical, 8f)
                .AddRange(new MacLabel("Workspace"), new MacPushButton("Run")),
            width: 960f,
            height: 640f);

        MacDevToolsOverlay overlay = session.Root.EnableDevTools(MacKey.F12);
        var openHistory = new List<bool>();
        overlay.OpenChanged += isOpen => openHistory.Add(isOpen);

        Assert.Same(overlay, session.Root.DevToolsOverlay);
        Assert.False(overlay.IsOpen);

        session.PressKey(MacKey.F12);
        Assert.True(overlay.IsOpen);
        Assert.True(Assert.Single(openHistory));
        Assert.NotEmpty(overlay.LastVisualTree);

        session.PressKey(MacKey.F12);
        Assert.False(overlay.IsOpen);
        Assert.Equal(new[] { true, false }, openHistory);
    }

    [Fact]
    public void MacDevToolsOverlay_AllFiveTabs_RenderBalancedAcrossLightGlassAndDarkClassicThemes()
    {
        MacTheme[] themes =
        {
            MacTheme.Light(MacVisualStyle.LiquidGlass),
            MacTheme.Dark(MacVisualStyle.Classic)
        };

        MacDevToolsTab[] allTabs =
        {
            MacDevToolsTab.VisualTree,
            MacDevToolsTab.Properties,
            MacDevToolsTab.Events,
            MacDevToolsTab.Accessibility,
            MacDevToolsTab.Performance
        };

        for (int t = 0; t < themes.Length; t++)
        {
            var targetButton = new MacPushButton("Inspect Me", MacButtonVariant.Primary)
            {
                Name = "InspectBtn",
                Width = 160f,
                HorizontalAlignment = MacLayoutHorizontalAlignment.Left
            };
            var textField = new MacTextField("Sample") { Name = "SampleInput", Text = "DevTools" };
            MacDataGrid grid = CreateSampleDataGrid();

            var panel = new MacStackPanel(MacOrientation.Vertical, 10f)
            {
                Padding = new MacThickness(14f)
            }.AddRange(targetButton, textField, grid);

            using var session = MacTestSession.Create(panel, width: 1024f, height: 680f, theme: themes[t]);
            MacDevToolsOverlay overlay = session.Root.EnableDevTools(MacKey.F12);

            // Seed telemetry so Events and Performance tabs render live rows & sparklines.
            overlay.RecordEvent("PointerDown", targetButton, "Left (42,96)", handled: true);
            overlay.RecordFrameTiming(14.5, dirtyRectCount: 2, drawCommandCount: 95);
            overlay.RecordFrameTiming(16.2, dirtyRectCount: 1, drawCommandCount: 88);

            overlay.Open();
            overlay.SelectElement(targetButton);
            overlay.RefreshSnapshot(session.Root);

            for (int tabIndex = 0; tabIndex < allTabs.Length; tabIndex++)
            {
                overlay.ActiveTab = allTabs[tabIndex];
                RecordingCanvas canvas = session.RenderToRecordingCanvas();

                Assert.Equal(0, canvas.SaveDepth);
                Assert.NotEmpty(canvas.Records);
                AssertCanvasCoordinatesFinite(canvas);
                Assert.False(overlay.PanelBounds.IsEmpty);
            }
        }
    }

    [Fact]
    public void MacDevToolsOverlay_PickerMode_HoverAndClick_SelectsElement_PopulatesProperties_AndExitsPickerMode()
    {
        var targetButton = new MacPushButton("Inspect Target", MacButtonVariant.Primary)
        {
            Name = "InspectTargetBtn",
            AutomationId = "devtools.target",
            Width = 180f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };

        var panel = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            Padding = new MacThickness(24f)
        }.Add(targetButton);

        using var session = MacTestSession.Create(panel, width: 960f, height: 640f);
        MacDevToolsOverlay overlay = session.Root.EnableDevTools(MacKey.F12);
        overlay.Open();
        session.RenderToRecordingCanvas();

        // Confirm the left-aligned target sits outside the right-docked inspector panel.
        MacPoint targetCenter = session.GetElementCenter(targetButton);
        Assert.False(overlay.PanelBounds.Contains(targetCenter));

        MacElement? lastSelectedEventArg = null;
        overlay.SelectedElementChanged += el => lastSelectedEventArg = el;

        overlay.IsPickerMode = true;
        Assert.True(overlay.IsPickerMode);

        // Hover updates HoveredElement while keeping picker mode active.
        session.MoveTo(targetButton);
        Assert.Same(targetButton, overlay.HoveredElement);
        Assert.True(overlay.IsPickerMode);

        // Click selects element, extracts zero-reflection properties, switches to Properties tab, and exits picker mode.
        session.Click(targetButton);

        Assert.False(overlay.IsPickerMode);
        Assert.Null(overlay.HoveredElement);
        Assert.Same(targetButton, overlay.SelectedElement);
        Assert.Same(targetButton, lastSelectedEventArg);
        Assert.Equal(MacDevToolsTab.Properties, overlay.ActiveTab);
        Assert.NotEmpty(overlay.LastInspectedProperties);

        IReadOnlyList<MacDevToolsPropertyRow> directRows = MacDevToolsInspector.ExtractProperties(targetButton);
        Assert.Equal(directRows.Count, overlay.LastInspectedProperties.Count);
        Assert.Contains(overlay.LastInspectedProperties, r => r.Category == "Identity" && r.Name == "Type" && r.Value == "MacPushButton");
        Assert.Contains(overlay.LastInspectedProperties, r => r.Category == "Identity" && r.Name == "Name" && r.Value == "InspectTargetBtn");
        Assert.Contains(overlay.LastInspectedProperties, r => r.Category == "Control" && r.Name == "Text" && r.Value == "Inspect Target");
        Assert.Contains(overlay.LastInspectedProperties, r => r.Category == "Accessibility" && r.Name == "Role" && r.Value == "Button");
    }

    [Fact]
    public void MacDevToolsOverlay_LayoutBounds_DirtyRectHeatmapDecay_AndPerformanceHud_RenderCleanly()
    {
        var label = new MacLabel("Telemetry Dashboard") { Margin = new MacThickness(6f) };
        var actionBtn = new MacPushButton("Refresh", MacButtonVariant.Primary)
        {
            Margin = new MacThickness(6f),
            Width = 140f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };
        var panel = new MacStackPanel(MacOrientation.Vertical, 10f)
        {
            Padding = new MacThickness(18f)
        }.AddRange(label, actionBtn);

        using var session = MacTestSession.Create(panel, width: 960f, height: 600f);
        MacDevToolsOverlay overlay = session.Root.EnableDevTools(MacKey.F12, options =>
        {
            options.ShowLayoutBounds = true;
            options.ShowDirtyRectHeatmap = true;
            options.ShowPerformanceHud = true;
        });

        Assert.True(overlay.ShowLayoutBounds);
        Assert.True(overlay.ShowDirtyRectHeatmap);
        Assert.True(overlay.ShowPerformanceHud);
        Assert.True(overlay.HasVisualOverlay);

        // Warm up initial layout/render pass and reset dirty rects so decay assertions remain strictly deterministic.
        RecordingCanvas warmupCanvas = session.RenderToRecordingCanvas();
        Assert.Equal(0, warmupCanvas.SaveDepth);
        overlay.Telemetry.ClearDirtyRects();

        // Seed deterministic frame timing samples so FPS and P95 metrics are strictly positive.
        overlay.RecordFrameTiming(8.0, dirtyRectCount: 1, drawCommandCount: 64);
        overlay.RecordFrameTiming(12.0, dirtyRectCount: 2, drawCommandCount: 72);
        overlay.RecordFrameTiming(16.0, dirtyRectCount: 3, drawCommandCount: 90);

        Assert.True(overlay.Telemetry.AverageFps > 0.0);
        Assert.True(overlay.Telemetry.P95FrameTimeMs >= 16.0);

        // Record overlapping dirty rects to exercise coalescing + heat intensity.
        overlay.RecordDirtyRect(new MacRect(24f, 64f, 160f, 40f));
        overlay.RecordDirtyRect(new MacRect(40f, 70f, 150f, 36f));

        MacDevToolsDirtyRectEntry hotEntry = Assert.Single(overlay.Telemetry.DirtyRects);
        Assert.Equal(2, hotEntry.HitCount);
        Assert.Equal(1f, hotEntry.Intensity);
        Assert.True(overlay.Telemetry.HasActiveDirtyHeat);
        Assert.True(overlay.HasActiveAnimation);

        // Render with LayoutBounds, DirtyRectHeatmap, and PerformanceHud all active.
        RecordingCanvas activeCanvas = session.RenderToRecordingCanvas();
        Assert.Equal(0, activeCanvas.SaveDepth);
        Assert.NotEmpty(activeCanvas.Records);
        AssertCanvasCoordinatesFinite(activeCanvas);

        // Partial decay via virtual clock reduces intensity without pruning yet.
        session.StepTime(0.45, steps: 9);
        Assert.True(overlay.Telemetry.HasActiveDirtyHeat);
        MacDevToolsDirtyRectEntry midDecayEntry = Assert.Single(overlay.Telemetry.DirtyRects);
        Assert.InRange(midDecayEntry.Intensity, 0.03f, 0.80f);

        RecordingCanvas midCanvas = session.RenderToRecordingCanvas();
        Assert.Equal(0, midCanvas.SaveDepth);

        // Full decay past 0.9s prunes all dirty-rect heatmap entries cleanly.
        session.StepTime(0.75, steps: 15);
        Assert.Empty(overlay.Telemetry.DirtyRects);
        Assert.False(overlay.Telemetry.HasActiveDirtyHeat);
        Assert.False(overlay.HasActiveAnimation);
    }

    [Fact]
    public void MacDevToolsOverlay_EventLog_CapturesDispatchedInput_AndClearEventsResets()
    {
        var pingButton = new MacPushButton("Ping")
        {
            Name = "PingBtn",
            Width = 120f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };
        var inputField = new MacTextField("Type")
        {
            Name = "LogField",
            Width = 220f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };

        var panel = new MacStackPanel(MacOrientation.Vertical, 10f)
        {
            Padding = new MacThickness(16f)
        }.AddRange(pingButton, inputField);

        using var session = MacTestSession.Create(panel, width: 720f, height: 420f);
        MacDevToolsOverlay overlay = session.Root.EnableDevTools(MacKey.F12);

        Assert.Empty(overlay.Telemetry.EventLog);

        session
            .Click(pingButton)
            .Click(inputField)
            .TypeText("Hi")
            .PressKey(MacKey.Left);

        IReadOnlyList<MacDevToolsEventEntry> log = overlay.Telemetry.EventLog;
        Assert.NotEmpty(log);
        Assert.True(overlay.Telemetry.TotalEventsRecorded >= 4L);
        Assert.Contains(log, e => e.EventType == "PointerDown" && e.SourceName == "PingBtn");
        Assert.Contains(log, e => e.EventType == "PointerDown" && e.SourceName == "LogField");
        Assert.Contains(log, e => e.EventType == "TextInput" && e.Detail == "Hi");
        Assert.Contains(log, e => e.EventType == "KeyDown" && e.Detail.IndexOf("Left", StringComparison.Ordinal) >= 0);

        overlay.Telemetry.ClearEvents();
        Assert.Empty(overlay.Telemetry.EventLog);
        Assert.True(overlay.Telemetry.TotalEventsRecorded >= 4L);
    }

    [Fact]
    public void MacDevToolsInspector_FlattenVisualTreeSearchFilter_AndBuildAccessibilityPreviewWithVirtualChildren()
    {
        var tabStrip = new MacTabStrip { Name = "InspectorTabs" };
        tabStrip
            .AddTab("Console")
            .AddTab("Network");

        MacDataGrid grid = CreateSampleDataGrid();

        var deployButton = new MacPushButton("Deploy", MacButtonVariant.Primary)
        {
            Name = "DeployBtn",
            AutomationId = "ops.deploy"
        };

        var layout = new MacStackPanel(MacOrientation.Vertical, 10f)
        {
            Padding = new MacThickness(12f)
        }.AddRange(tabStrip, grid, deployButton);

        using var session = MacTestSession.Create(layout, width: 820f, height: 520f);

        // Full visual tree flattening includes root and all key controls.
        IReadOnlyList<MacDevToolsVisualNode> fullTree = MacDevToolsInspector.FlattenVisualTree(session.Root);
        Assert.NotEmpty(fullTree);
        Assert.Contains(fullTree, n => n.TypeName == "MacWindowRoot" && n.Depth == 0);
        Assert.Contains(fullTree, n => ReferenceEquals(n.Element, tabStrip));
        Assert.Contains(fullTree, n => ReferenceEquals(n.Element, grid));
        Assert.Contains(fullTree, n => ReferenceEquals(n.Element, deployButton));

        // Search filter matches case-insensitively by Name, AutomationId, and TypeName.
        IReadOnlyList<MacDevToolsVisualNode> byName = MacDevToolsInspector.FlattenVisualTree(session.Root, searchFilter: "deploybtn");
        Assert.Same(deployButton, Assert.Single(byName).Element);

        IReadOnlyList<MacDevToolsVisualNode> byAutomationId = MacDevToolsInspector.FlattenVisualTree(session.Root, searchFilter: "ops.deploy");
        Assert.Same(deployButton, Assert.Single(byAutomationId).Element);

        IReadOnlyList<MacDevToolsVisualNode> byType = MacDevToolsInspector.FlattenVisualTree(session.Root, searchFilter: "MacTabStrip");
        Assert.Same(tabStrip, Assert.Single(byType).Element);

        // Accessibility preview includes live controls AND virtual child nodes from MacTabStrip and MacDataGrid.
        IReadOnlyList<MacDevToolsA11yRow> a11yRows = MacDevToolsInspector.BuildAccessibilityPreview(session.Root);
        Assert.NotEmpty(a11yRows);
        Assert.Contains(a11yRows, r => r.Depth == 0 && r.Node.Role == MacAccessibilityRole.Window);
        Assert.Contains(a11yRows, r => r.Node.Role == MacAccessibilityRole.Button && r.Node.Name == "Deploy");
        Assert.Contains(a11yRows, r => r.Node.Role == MacAccessibilityRole.Tab);
        Assert.Contains(a11yRows, r => r.Node.Role == MacAccessibilityRole.TabItem && r.Node.Name == "Console");
        Assert.Contains(a11yRows, r => r.Node.Role == MacAccessibilityRole.TabItem && r.Node.Name == "Network");
        Assert.Contains(a11yRows, r => r.Node.Role == MacAccessibilityRole.DataGrid);
        Assert.Contains(a11yRows, r => r.Node.Role == MacAccessibilityRole.DataItem);
    }
}
