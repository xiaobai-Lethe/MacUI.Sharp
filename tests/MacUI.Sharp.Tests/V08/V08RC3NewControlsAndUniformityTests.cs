using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.V08;

/// <summary>
/// Comprehensive 5-TFM (<c>net48;net8.0;net9.0;net10.0;net11.0</c>) xUnit v3 verification suite for
/// <c>V0.8-RC3</c> (<c>0.8.0-rc.3</c>) New Controls, Enterprise Charts/Workspace &amp; Cross-Control Uniformity:
/// <list type="bullet">
/// <item><description><see cref="MacTooltipService"/>, <see cref="MacElement.Tooltip"/>, <see cref="MacIconButton.TooltipText"/>, and <see cref="MacStatusBarItem.Tooltip"/></description></item>
/// <item><description><see cref="MacWebView"/> offline navigation, title extraction, history, cancelable navigation, scripting, messaging, and <see cref="IMacWebViewAdapter"/></description></item>
/// <item><description><see cref="MacDateTimePicker"/> calendar/time editing, min/max clamping, clear button, format, validation, and detach auto-close</description></item>
/// <item><description><see cref="MacTabStrip"/> CRUD, cancelable closing, pinned tabs, drag-reorder, tear-off, overflow menu, and keyboard shortcuts</description></item>
/// <item><description><see cref="MacCollectionView"/> 10k O(visible) virtualization + responsive columns + 2D nav + multi-select, and <see cref="MacVirtualListView"/> variable-height O(log N) lookup</description></item>
/// <item><description><see cref="MacChart"/> Scatter, Bubble, HorizontalBar, Gauge, Sparkline, Dual-Y, NaN/Infinity safety, and Zoom/Pan</description></item>
/// <item><description><see cref="MacToolbar"/> overflow menu and <see cref="MacSidebar"/> vertical scrolling</description></item>
/// <item><description><see cref="MacMenuBar"/> overflow menus, Alt access mode, keyboard navigation, and focus restoration</description></item>
/// <item><description><see cref="MacDockWorkspace"/> drag-docking and JSON layout persistence round-trip</description></item>
/// <item><description><see cref="MacPropertyGrid"/> typed <see cref="MacPropertyGrid.BindTarget{T}"/>, <see cref="MacPropertyGrid.BindObject"/>, and interactive Enum/Color popups</description></item>
/// <item><description><see cref="MacMarkdownView"/> text selection/copy, syntax-highlighted code blocks, copy pill, and stable <see cref="MacMarkdownView.LayoutRebuildCount"/></description></item>
/// <item><description>Cross-control uniformity sweep: 7 popup detach auto-close, <see cref="MacElement.OnPointerCaptureLost"/>, <see cref="System.Windows.Input.ICommand"/> toggles, <see cref="MacNumericUpDown"/>/<see cref="MacOtpInput"/> validation + IME, and two-way <see cref="MacBindableExtensions"/> round-trips</description></item>
/// </list>
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V08RC3NewControlsAndUniformityTests : IDisposable
{
    private enum SampleVisualMode
    {
        Classic,
        LiquidGlass,
        HighContrast
    }

    private sealed class TypedGridTarget
    {
        public string Name { get; set; } = "Initial";
        public double Opacity { get; set; } = 75.0;
        public bool Enabled { get; set; } = true;
        public string Mode { get; set; } = "Classic";
        public MacColor Accent { get; set; } = MacColor.FromRgb(10, 120, 255);
    }

    private sealed class PocoGridTarget
    {
        [Category("General")]
        [DisplayName("Title")]
        [Description("Display title for the workspace.")]
        public string Title { get; set; } = "Alpha";

        [Category("General")]
        public int Count { get; set; } = 12;

        [Category("Appearance")]
        public bool IsActive { get; set; } = true;

        [Category("Appearance")]
        public SampleVisualMode StyleMode { get; set; } = SampleVisualMode.Classic;

        [Category("Appearance")]
        public MacColor Tint { get; set; } = MacColor.FromRgb(48, 209, 88);
    }

    private sealed class MockWebViewAdapter : IMacWebViewAdapter
    {
        public IntPtr NativeHandle { get; set; } = new IntPtr(0x123456);
        public List<Uri> NavigatedUris { get; } = new();
        public List<string> NavigatedHtml { get; } = new();
        public List<string> ExecutedScripts { get; } = new();
        public List<string> PostedMessages { get; } = new();
        public int GoBackCount { get; private set; }
        public int GoForwardCount { get; private set; }
        public int ReloadCount { get; private set; }
        public int StopCount { get; private set; }
        public double LastZoomFactor { get; private set; } = 1.0d;
        public bool IsDisposed { get; private set; }

        public event Action<MacWebViewNavigationStartingEventArgs>? NavigationStarting;
        public event Action<MacWebViewNavigationCompletedEventArgs>? NavigationCompleted;
        public event Action<string>? DocumentTitleChanged;
        public event Action<MacWebViewWebMessageReceivedEventArgs>? WebMessageReceived;

        public void Navigate(Uri uri)
        {
            NavigatedUris.Add(uri);
            NavigationCompleted?.Invoke(new MacWebViewNavigationCompletedEventArgs(uri, isSuccess: true, httpStatusCode: 200));
        }

        public void NavigateToString(string html)
        {
            NavigatedHtml.Add(html);
            NavigationCompleted?.Invoke(new MacWebViewNavigationCompletedEventArgs(null, isSuccess: true, httpStatusCode: 200));
        }

        public void GoBack() => GoBackCount++;
        public void GoForward() => GoForwardCount++;
        public void Reload() => ReloadCount++;
        public void Stop() => StopCount++;
        public void SetZoomFactor(double zoomFactor) => LastZoomFactor = zoomFactor;

        public Task<string?> ExecuteScriptAsync(string script, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ExecutedScripts.Add(script);
            return Task.FromResult<string?>("\"adapter-ok:" + script + "\"");
        }

        public void PostWebMessageAsString(string message)
        {
            PostedMessages.Add(message);
        }

        public void RaiseNavigationStarting(Uri? uri) =>
            NavigationStarting?.Invoke(new MacWebViewNavigationStartingEventArgs(uri));

        public void RaiseTitleChanged(string title) => DocumentTitleChanged?.Invoke(title);

        public void RaiseWebMessage(string message, Uri? source = null) =>
            WebMessageReceived?.Invoke(new MacWebViewWebMessageReceivedEventArgs(message, source));

        public void Dispose() => IsDisposed = true;
    }

    public V08RC3NewControlsAndUniformityTests()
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
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        MacLocalization.Current.CurrentLanguage = MacLocalization.English;
    }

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

    private static RecordingCanvas RenderBalanced(MacElement element)
    {
        var canvas = new RecordingCanvas();
        element.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    private static void AssertCanvasCoordinatesFinite(RecordingCanvas canvas)
    {
        for (int i = 0; i < canvas.Records.Count; i++)
        {
            MacRect b = canvas.Records[i].Bounds;
            Assert.False(float.IsNaN(b.X) || float.IsInfinity(b.X), "Non-finite X in draw record " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Y) || float.IsInfinity(b.Y), "Non-finite Y in draw record " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Width) || float.IsInfinity(b.Width), "Non-finite Width in draw record " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Height) || float.IsInfinity(b.Height), "Non-finite Height in draw record " + canvas.Records[i].Command);
        }
    }

    private static T? FindDescendant<T>(MacElement root) where T : MacElement
    {
        if (root is T match)
            return match;

        IReadOnlyList<MacElement> children = root.Children;
        for (int i = 0; i < children.Count; i++)
        {
            T? found = FindDescendant<T>(children[i]);
            if (found != null)
                return found;
        }

        return null;
    }

    // =========================================================================
    // 1. MacTooltipService + MacElement.Tooltip + MacIconButton + MacStatusBarItem (2 tests)
    // =========================================================================

    [Fact]
    public void MacTooltipService_HoverDelayWarmWindowClampingAndControlResolution_WorkAndRenderBalanced()
    {
        var button = new MacPushButton("Save")
        {
            Tooltip = "Save current document",
            TooltipShortcut = "Ctrl+S"
        };
        var iconButton = new MacIconButton(MacIconGlyph.Refresh)
        {
            TooltipText = "Reload workspace",
            TooltipShortcut = "F5"
        };
        var statusBar = new MacStatusBar();
        statusBar.AddLeftItem("branch", "main", tooltip: "Active Git branch: main");

        var stack = new MacStackPanel
        {
            Orientation = MacOrientation.Vertical,
            Spacing = 12f,
            Padding = new MacThickness(16f)
        };
        stack.AddChild(button);
        stack.AddChild(iconButton);
        stack.AddChild(statusBar);

        MacWindowRoot root = HostInWindow(stack, out _, width: 640f, height: 360f);
        MacTooltipService service = root.TooltipService;

        // 1. Cold hover arms delay timer (not visible yet)
        service.OnPointerMoved(button, button.Bounds.Center);
        Assert.False(service.IsTooltipVisible);
        Assert.True(service.HasActiveAnimation);
        Assert.NotNull(service.GetNextWakeDelaySeconds());

        // Partial delay still hidden
        service.Step(0.20);
        Assert.False(service.IsTooltipVisible);

        // Exceed ShowDelaySeconds -> becomes visible
        Assert.True(service.Step(0.35));
        Assert.True(service.IsTooltipVisible);
        Assert.Same(button, service.ActiveTarget);
        Assert.Equal("Save current document", service.ActiveText);
        Assert.Equal("Ctrl+S", service.ActiveShortcut);

        // Complete fade-in -> steady full opacity with zero idle CPU wake delay
        service.Step(0.25);
        Assert.Equal(1f, service.Opacity, precision: 3);
        Assert.False(service.HasActiveAnimation);
        Assert.Null(service.GetNextWakeDelaySeconds());

        // Render full window with tooltip overlay and verify balanced SaveDepth + tooltip text drawn
        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, new MacSize(640f, 360f));
        Assert.Equal(0, canvas.SaveDepth);
        Assert.Contains(canvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "Save current document");
        Assert.Contains(canvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "Ctrl+S");

        // 2. Warm-window instant switch to MacIconButton.TooltipText (zero delay)
        service.OnPointerMoved(iconButton, iconButton.Bounds.Center);
        Assert.True(service.IsTooltipVisible);
        Assert.Same(iconButton, service.ActiveTarget);
        Assert.Equal("Reload workspace", service.ActiveText);
        Assert.Equal("F5", service.ActiveShortcut);

        // 3. Warm switch to MacStatusBarItem.Tooltip
        MacPoint statusItemPt = new(statusBar.Bounds.X + 24f, statusBar.Bounds.CenterY);
        string? resolvedStatusTooltip = statusBar.ResolveTooltipText(statusItemPt, out _);
        Assert.Equal("Active Git branch: main", resolvedStatusTooltip);

        service.OnPointerMoved(statusBar, statusItemPt);
        Assert.True(service.IsTooltipVisible);
        Assert.Same(statusBar, service.ActiveTarget);
        Assert.Equal("Active Git branch: main", service.ActiveText);

        // 4. Viewport clamping keeps oversized bottom-right tooltip strictly inside viewport with margin
        MacRect viewport = new(0f, 0f, 640f, 360f);
        MacRect cornerTarget = new(610f, 336f, 24f, 20f);
        MacRect placed = service.ComputePlacement(
            new MacSize(180f, 28f),
            cornerTarget,
            new MacPoint(630f, 350f),
            viewport,
            MacTooltipPlacement.Auto);

        Assert.True(placed.Left >= viewport.Left + 8f - 0.01f);
        Assert.True(placed.Top >= viewport.Top + 8f - 0.01f);
        Assert.True(placed.Right <= viewport.Right - 8f + 0.01f);
        Assert.True(placed.Bottom <= viewport.Bottom - 8f + 0.01f);
    }

    [Fact]
    public void MacTooltipService_PointerPressKeyDownWindowDeactivateAndDetach_DismissImmediately()
    {
        var button = new MacPushButton("Inspect")
        {
            Tooltip = "Inspect element details"
        };

        MacWindowRoot root = HostInWindow(button, out _, width: 520f, height: 280f);
        MacTooltipService service = root.TooltipService;

        // Show via warm/immediate helper and dismiss on pointer press
        service.ShowImmediate(button, "Inspect element details");
        Assert.True(service.IsTooltipVisible);
        service.OnPointerPressed();
        Assert.False(service.IsTooltipVisible);
        Assert.Null(service.ActiveTarget);

        // Dismiss on window key down
        service.ShowImmediate(button, "Inspect element details");
        Assert.True(service.IsTooltipVisible);
        root.OnKeyDown(new MacKeyEventArgs(MacKey.Escape));
        Assert.False(service.IsTooltipVisible);

        // Dismiss on window deactivation
        service.ShowImmediate(button, "Inspect element details");
        Assert.True(service.IsTooltipVisible);
        root.IsWindowActive = false;
        Assert.False(service.IsTooltipVisible);
        root.IsWindowActive = true;

        // Dismiss automatically when target element is detached from the visual tree
        service.ShowImmediate(button, "Inspect element details");
        Assert.True(service.IsTooltipVisible);
        Assert.Same(button, service.ActiveTarget);

        root.Content = null;
        Assert.False(service.IsTooltipVisible);
        Assert.Null(service.ActiveTarget);
    }

    // =========================================================================
    // 2. MacWebView (2 tests)
    // =========================================================================

    [Fact]
    public async Task MacWebView_OfflineNavigationHistoryTitleExtractionCancelScriptingAndRender_WorkEndToEnd()
    {
        using var webView = new MacWebView
        {
            ShowAddressChrome = true
        };

        int completedCount = 0;
        string? lastTitle = null;
        string? receivedMessage = null;
        bool blockNext = false;

        webView.NavigationStarting += args =>
        {
            if (blockNext)
                args.Cancel = true;
        };
        webView.NavigationCompleted += args =>
        {
            if (args.IsSuccess)
                completedCount++;
        };
        webView.DocumentTitleChanged += title => lastTitle = title;
        webView.WebMessageReceived += args => receivedMessage = args.Message;

        // 1. Navigate to URI
        Assert.True(webView.Navigate("https://example.com/docs"));
        Assert.Equal("https://example.com/docs", webView.Source?.AbsoluteUri);
        Assert.Equal(MacWebViewNavigationState.Completed, webView.NavigationState);
        Assert.False(webView.CanGoBack);
        Assert.False(webView.CanGoForward);
        Assert.Equal(1, completedCount);

        // 2. NavigateToString extracts <title> and pushes history
        Assert.True(webView.NavigateToString(
            "<html><head><title>MacUI WebView Demo</title></head><body><h1>Hello</h1></body></html>",
            new Uri("https://example.com/inline")));
        Assert.Equal("MacUI WebView Demo", webView.DocumentTitle);
        Assert.Equal("MacUI WebView Demo", lastTitle);
        Assert.True(webView.CanGoBack);
        Assert.False(webView.CanGoForward);

        // 3. History Back / Forward / Reload
        Assert.True(webView.GoBack());
        Assert.Equal("https://example.com/docs", webView.Source?.AbsoluteUri);
        Assert.False(webView.CanGoBack);
        Assert.True(webView.CanGoForward);

        Assert.True(webView.GoForward());
        Assert.Equal("MacUI WebView Demo", webView.DocumentTitle);
        Assert.True(webView.CanGoBack);
        Assert.False(webView.CanGoForward);

        int beforeReload = completedCount;
        webView.Reload();
        Assert.Equal(beforeReload + 1, completedCount);

        // 4. Cancelable NavigationStarting blocks navigation cleanly
        blockNext = true;
        Assert.False(webView.Navigate("https://blocked.example.com/"));
        Assert.Equal("MacUI WebView Demo", webView.DocumentTitle);
        blockNext = false;

        // 5. Offline ExecuteScriptAsync + PostWebMessageAsString loopback
        CancellationToken ct = TestContext.Current.CancellationToken;
        string? titleScript = await webView.ExecuteScriptAsync("document.title", ct);
        string? mathScript = await webView.ExecuteScriptAsync("1+1", ct);
        Assert.Equal("\"MacUI WebView Demo\"", titleScript);
        Assert.Equal("2", mathScript);

        webView.PostWebMessageAsString("hello-from-host");
        Assert.Equal("hello-from-host", receivedMessage);

        // 6. Balanced offline render with ShowAddressChrome true & false across Light/Dark themes
        RecordingCanvas chromeCanvas = LayoutAndRender(webView, 640f, 360f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.NotEmpty(chromeCanvas.Records);

        webView.ShowAddressChrome = false;
        RecordingCanvas bareCanvas = LayoutAndRender(webView, 640f, 360f, MacTheme.Dark(MacVisualStyle.Classic));
        Assert.NotEmpty(bareCanvas.Records);
    }

    [Fact]
    public async Task MacWebView_WithMockAdapter_DelegatesNavigationScriptsMessagesAndLifecycle()
    {
        using var adapter = new MockWebViewAdapter();
        using var webView = new MacWebView(adapter)
        {
            ShowAddressChrome = true
        };

        string? observedTitle = null;
        string? observedMsg = null;
        webView.DocumentTitleChanged += t => observedTitle = t;
        webView.WebMessageReceived += e => observedMsg = e.Message;

        MacWindowRoot root = HostInWindow(webView, out _, width: 640f, height: 360f);
        Assert.Equal(adapter.NativeHandle, webView.ChildHandle);

        Assert.True(webView.Navigate("https://macui.dev/start"));
        Assert.Single(adapter.NavigatedUris);
        Assert.Equal("https://macui.dev/start", adapter.NavigatedUris[0].AbsoluteUri);

        Assert.True(webView.NavigateToString("<title>Adapter Page</title><p>Body</p>"));
        Assert.Single(adapter.NavigatedHtml);

        webView.ZoomFactor = 1.75d;
        Assert.Equal(1.75d, adapter.LastZoomFactor, precision: 3);

        webView.Reload();
        Assert.Equal(1, adapter.ReloadCount);

        CancellationToken ct = TestContext.Current.CancellationToken;
        string? scriptResult = await webView.ExecuteScriptAsync("window.appVersion", ct);
        Assert.Equal("\"adapter-ok:window.appVersion\"", scriptResult);
        Assert.Single(adapter.ExecutedScripts);

        webView.PostWebMessageAsString("sync-token");
        Assert.Single(adapter.PostedMessages);
        Assert.Equal("sync-token", adapter.PostedMessages[0]);

        // Adapter -> Host inbound events
        adapter.RaiseTitleChanged("Live Adapter Title");
        adapter.RaiseWebMessage("ack-token", new Uri("https://macui.dev/start"));
        Assert.Equal("Live Adapter Title", webView.DocumentTitle);
        Assert.Equal("Live Adapter Title", observedTitle);
        Assert.Equal("ack-token", observedMsg);

        // Detach + dispose cleanly: MacWebView unsubscribes without prematurely disposing caller-owned adapter
        root.Content = null;
        webView.Dispose();
        Assert.Null(webView.Adapter);
        adapter.RaiseTitleChanged("Ignored After Dispose");
        Assert.Equal("Live Adapter Title", webView.DocumentTitle);
        adapter.Dispose();
        Assert.True(adapter.IsDisposed);
    }

    // =========================================================================
    // 3. MacDateTimePicker (2 tests)
    // =========================================================================

    [Fact]
    public void MacDateTimePicker_CalendarAndTimeEditingClampingFormatClearSelectNowAndKeyboard_WorkCleanly()
    {
        var min = new DateTime(2026, 1, 1, 8, 0, 0);
        var max = new DateTime(2026, 12, 31, 20, 0, 0);
        var initial = new DateTime(2026, 6, 15, 14, 30, 0);

        var picker = new MacDateTimePicker(initial)
        {
            MinDateTime = min,
            MaxDateTime = max,
            IsClearable = true,
            Format = "yyyy/MM/dd HH:mm"
        };

        MacWindowRoot root = HostInWindow(picker, out _, width: 520f, height: 380f);
        Assert.Equal("2026/06/15 14:30", picker.DisplayText);

        // MinDateTime / MaxDateTime clamping
        picker.SelectedDateTime = new DateTime(2020, 1, 1, 0, 0, 0);
        Assert.Equal(min, picker.SelectedDateTime);

        picker.SelectedDateTime = new DateTime(2030, 5, 5, 12, 0, 0);
        Assert.Equal(max, picker.SelectedDateTime);

        picker.SelectedDateTime = initial;

        // Keyboard time adjustment while closed (+1 min / -1 min)
        picker.OnKeyDown(new MacKeyEventArgs(MacKey.Up));
        Assert.Equal(new DateTime(2026, 6, 15, 14, 31, 0), picker.SelectedDateTime);

        picker.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        Assert.Equal(initial, picker.SelectedDateTime);

        // Keyboard open/close (Space opens, Escape closes)
        picker.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
        Assert.True(picker.IsOpen);
        Assert.True(root.PopupLayer.HasOpenPopups);

        // Calendar selection inside open popup preserves time portion
        MacCalendar? popupCalendar = FindDescendant<MacCalendar>(root.PopupLayer);
        Assert.NotNull(popupCalendar);
        popupCalendar!.SelectDate(new DateTime(2026, 6, 20));
        Assert.Equal(new DateTime(2026, 6, 20, 14, 30, 0), picker.SelectedDateTime);

        // Render full window with open popup balanced
        var openCanvas = new RecordingCanvas();
        root.RenderToCanvas(openCanvas, new MacSize(520f, 380f));
        Assert.Equal(0, openCanvas.SaveDepth);

        picker.OnKeyDown(new MacKeyEventArgs(MacKey.Escape));
        Assert.False(picker.IsOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);

        // Click Clear button inside picker bounds
        MacRect clearBounds = picker.ClearButtonBounds;
        Assert.False(clearBounds.IsEmpty);
        picker.OnPointerPressed(new MacPointerEventArgs(clearBounds.Center, MacPointerButton.Left));
        picker.OnPointerReleased(new MacPointerEventArgs(clearBounds.Center, MacPointerButton.Left));
        Assert.Null(picker.SelectedDateTime);

        // SelectNow() sets a value clamped inside [min, max]
        picker.SelectNow();
        Assert.NotNull(picker.SelectedDateTime);
        Assert.True(picker.SelectedDateTime!.Value >= min && picker.SelectedDateTime.Value <= max);
    }

    [Fact]
    public void MacDateTimePicker_ValidatableContractAndDetachAutoClose_EnforceLifecycle()
    {
        var cutoff = new DateTime(2026, 6, 1, 0, 0, 0);
        var picker = new MacDateTimePicker(new DateTime(2026, 5, 10, 9, 0, 0))
        {
            Validator = dt => dt.HasValue && dt.Value >= cutoff
                ? MacValidationResult.Success
                : MacValidationResult.Error("Date must be on or after 2026-06-01.")
        };

        IMacValidatable validatable = picker;
        MacValidationResult? lastEventState = null;
        picker.ValidationStateChanged += state => lastEventState = state;

        MacValidationResult first = validatable.Validate();
        Assert.False(first.IsValid);
        Assert.False(validatable.ValidationState.IsValid);
        Assert.Equal("Date must be on or after 2026-06-01.", picker.ValidationMessage);
        Assert.NotNull(lastEventState);
        Assert.False(lastEventState!.IsValid);

        picker.SelectedDateTime = new DateTime(2026, 6, 12, 10, 15, 0);
        Assert.True(validatable.Validate().IsValid);
        Assert.True(validatable.ValidationState.IsValid);

        // Detaching from visual tree auto-closes the open popup cleanly
        MacWindowRoot root = HostInWindow(picker, out _, width: 520f, height: 360f);
        picker.Open();
        Assert.True(picker.IsOpen);
        Assert.True(root.PopupLayer.HasOpenPopups);

        root.Content = null;
        Assert.False(picker.IsOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);
    }

    // =========================================================================
    // 4. MacTabStrip (2 tests)
    // =========================================================================

    [Fact]
    public void MacTabStrip_AddInsertRemoveCancelableClosingPinnedTabsAndOverflowMenu_WorkCorrectly()
    {
        var strip = new MacTabStrip
        {
            MinTabWidth = 96f,
            MaxTabWidth = 160f,
            PinnedTabWidth = 42f
        };

        var tab1 = new MacTabStripItem("Overview", MacIconGlyph.Home, isClosable: true);
        var tab2 = new MacTabStripItem("Editor.cs", MacIconGlyph.Folder, isClosable: true) { IsDirty = true };
        var pinned = new MacTabStripItem("Pinned", MacIconGlyph.Star, isClosable: false, isPinned: true);

        strip.AddTab(tab1).AddTab(tab2);
        strip.InsertTab(0, pinned);

        Assert.Equal(3, strip.Items.Count);
        Assert.Same(pinned, strip.Items[0]);

        // Cancelable TabClosing blocks dirty tab until IsDirty is cleared
        int closedEvents = 0;
        strip.TabClosing += args =>
        {
            if (args.Item.IsDirty)
                args.Cancel = true;
        };
        strip.TabClosed += _ => closedEvents++;

        Assert.False(strip.RemoveTab(tab2));
        Assert.Equal(3, strip.Items.Count);
        Assert.Equal(0, closedEvents);

        tab2.IsDirty = false;
        Assert.True(strip.RemoveTab(tab2));
        Assert.Equal(2, strip.Items.Count);
        Assert.Equal(1, closedEvents);

        // Add enough tabs to trigger overflow in a narrow viewport
        for (int i = 0; i < 6; i++)
            strip.AddTab(new MacTabStripItem("Document " + i));

        RecordingCanvas narrowCanvas = LayoutAndRender(strip, 260f, 36f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.NotEmpty(narrowCanvas.Records);
        Assert.True(strip.IsOverflowVisible);
        Assert.NotEmpty(strip.OverflowItems);

        // Pinned tab keeps compact pinned width
        MacRect pinnedBounds = strip.GetTabBounds(0);
        Assert.InRange(pinnedBounds.Width, 36f, 48f);

        // BuildOverflowMenu returns actionable items that activate the overflow tab
        MacContextMenu overflowMenu = strip.BuildOverflowMenu();
        Assert.Equal(strip.OverflowItems.Count, overflowMenu.Items.Count);

        MacTabStripItem targetOverflowTab = strip.OverflowItems[strip.OverflowItems.Count - 1];
        overflowMenu.InvokeItem(overflowMenu.Items.Count - 1);
        Assert.Same(targetOverflowTab, strip.SelectedItem);
    }

    [Fact]
    public void MacTabStrip_MoveTabDragReorderVerticalTearOffAndKeyboardNavigation_WorkCleanly()
    {
        var strip = new MacTabStrip
        {
            AllowTabReorder = true,
            AllowTearOff = true,
            TearOffThreshold = 36f,
            MinTabWidth = 96f,
            MaxTabWidth = 140f
        };

        var a = new MacTabStripItem("Alpha");
        var b = new MacTabStripItem("Beta");
        var c = new MacTabStripItem("Gamma");
        var d = new MacTabStripItem("Delta");
        strip.AddTab(a).AddTab(b).AddTab(c).AddTab(d);
        strip.SelectedIndex = 0;

        LayoutAndRender(strip, 620f, 36f, MacTheme.Dark(MacVisualStyle.Classic));

        // 1. Programmatic MoveTab raises TabReordered
        int reorderedCount = 0;
        MacTabStripItem? lastReorderedItem = null;
        strip.TabReordered += (item, _, _) =>
        {
            reorderedCount++;
            lastReorderedItem = item;
        };

        Assert.True(strip.MoveTab(0, 2));
        Assert.Same(a, strip.Items[2]);
        Assert.Equal(1, reorderedCount);
        Assert.Same(a, lastReorderedItem);

        LayoutAndRender(strip, 620f, 36f);

        // 2. Pointer horizontal drag-reorder moves index 0 ("Beta") across index 2
        MacRect firstBounds = strip.GetTabBounds(0);
        MacRect thirdBounds = strip.GetTabBounds(2);
        Assert.False(firstBounds.IsEmpty);
        Assert.False(thirdBounds.IsEmpty);

        MacPoint dragStart = firstBounds.Center;
        MacPoint dragTarget = new(thirdBounds.Right - 4f, firstBounds.CenterY);
        strip.OnPointerPressed(new MacPointerEventArgs(dragStart, MacPointerButton.Left));
        strip.OnPointerMoved(new MacPointerEventArgs(dragTarget, MacPointerButton.Left));
        RenderBalanced(strip);
        strip.OnPointerReleased(new MacPointerEventArgs(dragTarget, MacPointerButton.Left));

        Assert.Equal(2, reorderedCount);
        Assert.Same(b, lastReorderedItem);

        LayoutAndRender(strip, 620f, 36f);

        // 3. Vertical tear-off raises TabTearOffRequested when dragged beyond TearOffThreshold
        MacTabStripItem? tornOffItem = null;
        MacPoint tornOffPoint = MacPoint.Zero;
        strip.TabTearOffRequested += (item, pt) =>
        {
            tornOffItem = item;
            tornOffPoint = pt;
        };

        MacRect tab1Bounds = strip.GetTabBounds(1);
        MacTabStripItem expectedTearItem = strip.Items[1];
        MacPoint tearStart = tab1Bounds.Center;
        MacPoint tearEnd = new(tearStart.X, tearStart.Y + strip.TearOffThreshold + 24f);

        strip.OnPointerPressed(new MacPointerEventArgs(tearStart, MacPointerButton.Left));
        strip.OnPointerMoved(new MacPointerEventArgs(tearEnd, MacPointerButton.Left));
        strip.OnPointerReleased(new MacPointerEventArgs(tearEnd, MacPointerButton.Left));

        Assert.Same(expectedTearItem, tornOffItem);
        Assert.Equal(tearEnd.Y, tornOffPoint.Y, precision: 2);

        // 4. Keyboard Left / Right / Ctrl+T / Ctrl+W
        int addTabRequests = 0;
        strip.AddTabRequested += () => addTabRequests++;

        strip.SelectedIndex = 1;
        strip.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(2, strip.SelectedIndex);

        strip.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(1, strip.SelectedIndex);

        strip.OnKeyDown(new MacKeyEventArgs(MacKey.T, MacKeyModifiers.Control));
        Assert.Equal(1, addTabRequests);

        int countBeforeClose = strip.Items.Count;
        strip.OnKeyDown(new MacKeyEventArgs(MacKey.W, MacKeyModifiers.Control));
        Assert.Equal(countBeforeClose - 1, strip.Items.Count);
    }

    // =========================================================================
    // 5. MacCollectionView + MacVirtualListView Variable-Height (2 tests)
    // =========================================================================

    [Fact]
    public void MacCollectionView_TenThousandItemsVirtualizationResponsiveColumns2DNavAndMultiSelect()
    {
        var view = new MacCollectionView
        {
            ItemWidth = 120f,
            ItemHeight = 90f,
            ColumnSpacing = 10f,
            RowSpacing = 10f,
            SelectionMode = MacSelectionMode.Multiple
        };
        view.SetItemCount(10_000);

        // Wide layout: O(visible) virtualization (only ~15-35 items rendered out of 10,000!)
        LayoutAndRender(view, 640f, 360f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        int wideCols = view.ColumnsCount;
        Assert.True(wideCols >= 4, "Expected at least 4 columns at 640px width, got " + wideCols);
        Assert.InRange(view.LastRenderedItemCount, 1, 60);

        // Narrow layout: responsive column count decreases automatically
        LayoutAndRender(view, 290f, 360f);
        int narrowCols = view.ColumnsCount;
        Assert.True(narrowCols < wideCols, "Expected fewer columns at narrower viewport.");
        Assert.True(narrowCols >= 1);

        // Restore wide layout and verify 2D keyboard navigation
        LayoutAndRender(view, 640f, 360f);
        int cols = view.ColumnsCount;
        view.SelectedIndex = 0;

        view.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(1, view.SelectedIndex);

        view.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        Assert.Equal(1 + cols, view.SelectedIndex);

        view.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(cols, view.SelectedIndex);

        view.OnKeyDown(new MacKeyEventArgs(MacKey.Up));
        Assert.Equal(0, view.SelectedIndex);

        // Multi-select range with Shift+Right and O(1) SelectAll across 10,000 items
        view.OnKeyDown(new MacKeyEventArgs(MacKey.Right, MacKeyModifiers.Shift));
        view.OnKeyDown(new MacKeyEventArgs(MacKey.Right, MacKeyModifiers.Shift));
        Assert.Equal(3, view.SelectedIndices.Count);
        Assert.True(view.IsIndexSelected(0));
        Assert.True(view.IsIndexSelected(1));
        Assert.True(view.IsIndexSelected(2));

        view.SelectAll();
        Assert.Equal(10_000, view.SelectedIndices.Count);

        view.ClearSelection();
        Assert.Empty(view.SelectedIndices);
    }

    [Fact]
    public void MacVirtualListView_VariableHeightOffsetsExtentAndBinarySearchFindIndex_AreExact()
    {
        float scale = 1f;
        var list = new MacVirtualListView
        {
            ItemCount = 500,
            ItemHeightProvider = index => (24f + (index % 5) * 16f) * scale,
            TextProvider = index => "Row " + index
        };

        // Pattern per 5 items: 24 + 40 + 56 + 72 + 88 = 280; 100 groups = 28,000 DIP
        Assert.Equal(28_000f, list.GetTotalContentHeight(), precision: 2);
        Assert.Equal(0f, list.GetItemOffset(0), precision: 2);
        Assert.Equal(24f, list.GetItemOffset(1), precision: 2);
        Assert.Equal(64f, list.GetItemOffset(2), precision: 2);
        Assert.Equal(120f, list.GetItemOffset(3), precision: 2);
        Assert.Equal(280f, list.GetItemOffset(5), precision: 2);
        Assert.Equal(14_000f, list.GetItemOffset(250), precision: 2);

        // O(log N) prefix-sum binary search hit-testing
        Assert.Equal(0, list.FindIndexAtOffset(0f));
        Assert.Equal(0, list.FindIndexAtOffset(23.5f));
        Assert.Equal(1, list.FindIndexAtOffset(24.5f));
        Assert.Equal(1, list.FindIndexAtOffset(63.5f));
        Assert.Equal(2, list.FindIndexAtOffset(64.5f));
        Assert.Equal(250, list.FindIndexAtOffset(14_000f));
        Assert.Equal(499, list.FindIndexAtOffset(27_999f));

        // Scroll to mid-list and verify O(visible) row virtualization + balanced render
        list.Measure(new MacSize(400f, 240f));
        list.Arrange(new MacRect(0f, 0f, 400f, 240f));
        list.ScrollToIndex(250);
        Assert.True(list.ScrollOffsetY > 0f);

        RenderBalanced(list);
        Assert.InRange(list.LastRenderedRowCount, 1, 20);

        // Invalidating dynamic item heights recomputes total extent cleanly
        scale = 1.5f;
        list.InvalidateItemHeights();
        Assert.Equal(42_000f, list.GetTotalContentHeight(), precision: 2);
    }

    // =========================================================================
    // 6. MacChart (2 tests)
    // =========================================================================

    [Fact]
    public void MacChart_ScatterBubbleHorizontalBarGaugeSparklineAndDualY_RenderBalanced()
    {
        MacChartPoint[] samplePoints =
        {
            new("Q1", 24),
            new("Q2", 52),
            new("Q3", 38),
            new("Q4", 84)
        };

        // 1. Scatter
        var scatter = new MacChart(title: "Latency vs Throughput", chartType: MacChartType.Scatter)
            .AddSeries(new MacChartSeries("Nodes", samplePoints)
            {
                XValues = new double[] { 10, 25, 40, 75 }
            });
        Assert.NotEmpty(LayoutAndRender(scatter, 480f, 280f, MacTheme.Light(MacVisualStyle.LiquidGlass)).Records);

        // 2. Bubble
        var bubble = new MacChart(title: "Cluster Load", chartType: MacChartType.Bubble)
            .AddSeries(new MacChartSeries("Regions", samplePoints)
            {
                XValues = new double[] { 5, 15, 30, 50 },
                BubbleSizes = new double[] { 12, 48, 28, 96 }
            });
        Assert.NotEmpty(LayoutAndRender(bubble, 480f, 280f, MacTheme.Dark(MacVisualStyle.LiquidGlass)).Records);

        // 3. HorizontalBar
        var hBar = new MacChart(title: "Top Services", chartType: MacChartType.HorizontalBar)
            .AddSeries("Requests", samplePoints);
        Assert.NotEmpty(LayoutAndRender(hBar, 480f, 280f, MacTheme.Light(MacVisualStyle.Classic)).Records);

        // 4. Gauge
        var gauge = new MacChart(title: "CPU Utilization", chartType: MacChartType.Gauge)
        {
            GaugeMin = 0,
            GaugeMax = 100,
            GaugeValue = 72.5,
            GaugeTarget = 85,
            GaugeUnit = "%"
        };
        RecordingCanvas gaugeCanvas = LayoutAndRender(gauge, 320f, 260f, MacTheme.Dark(MacVisualStyle.Classic));
        Assert.NotEmpty(gaugeCanvas.Records);

        // 5. Sparkline
        var sparkline = new MacChart(chartType: MacChartType.Sparkline)
            .AddSeries("Trend", samplePoints);
        Assert.NotEmpty(LayoutAndRender(sparkline, 180f, 48f, MacTheme.Light(MacVisualStyle.LiquidGlass)).Records);

        // 6. Dual-Y Cartesian chart (Primary + Secondary axis)
        var dualY = new MacChart(title: "Revenue & Volume", chartType: MacChartType.Line)
        {
            ShowSecondaryYAxis = true,
            SecondaryYAxisTitle = "Volume"
        };
        dualY.AddSeries(new MacChartSeries("Revenue", samplePoints)
        {
            AxisSide = MacChartAxisSide.Primary
        });
        dualY.AddSeries(new MacChartSeries("Volume", new MacChartPoint[]
        {
            new("Q1", 1200),
            new("Q2", 4800),
            new("Q3", 3100),
            new("Q4", 9400)
        })
        {
            AxisSide = MacChartAxisSide.Secondary
        });

        RecordingCanvas dualCanvas = LayoutAndRender(dualY, 560f, 300f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.NotEmpty(dualCanvas.Records);
        AssertCanvasCoordinatesFinite(dualCanvas);
    }

    [Fact]
    public void MacChart_NaNInfinityResilienceAndZoomPanControls_StayFiniteAndClamp()
    {
        MacChartPoint[] hazardousPoints =
        {
            new("A", double.NaN),
            new("B", 18.0),
            new("C", double.PositiveInfinity),
            new("D", 64.0),
            new("E", double.NegativeInfinity),
            new("F", 42.0)
        };

        MacChartType[] allNewAndLineTypes =
        {
            MacChartType.Line,
            MacChartType.Scatter,
            MacChartType.Bubble,
            MacChartType.HorizontalBar,
            MacChartType.Gauge,
            MacChartType.Sparkline
        };

        foreach (MacChartType chartType in allNewAndLineTypes)
        {
            var chart = new MacChart(chartType: chartType)
            {
                GaugeValue = double.NaN
            };
            chart.AddSeries(new MacChartSeries("Hazard", hazardousPoints)
            {
                XValues = new[] { double.NaN, 1.0, double.PositiveInfinity, 3.0, double.NegativeInfinity, 5.0 },
                BubbleSizes = new[] { double.NaN, 10.0, double.PositiveInfinity, 30.0, -5.0, 20.0 }
            });

            RecordingCanvas canvas = LayoutAndRender(chart, 420f, 240f);
            AssertCanvasCoordinatesFinite(canvas);
        }

        // Zoom and Pan controls
        var zoomChart = new MacChart(title: "Telemetry", chartType: MacChartType.Line)
        {
            AllowZoomAndPan = true
        };
        zoomChart.AddSeries("Series", new MacChartPoint[]
        {
            new("T1", 10),
            new("T2", 30),
            new("T3", 20),
            new("T4", 60),
            new("T5", 45),
            new("T6", 80)
        });

        int zoomEvents = 0;
        zoomChart.ZoomPanChanged += (_, _) => zoomEvents++;

        LayoutAndRender(zoomChart, 520f, 280f);
        Assert.Equal(1f, zoomChart.ZoomX, precision: 3);
        Assert.Equal(0f, zoomChart.PanOffsetX, precision: 3);

        zoomChart.ZoomIn(2.0f);
        Assert.Equal(2.0f, zoomChart.ZoomX, precision: 2);
        Assert.True(zoomEvents >= 1);

        zoomChart.PanOffsetX = 0.75f;
        Assert.Equal(0.75f, zoomChart.PanOffsetX, precision: 3);

        zoomChart.PanOffsetX = 99f;
        Assert.Equal(1.0f, zoomChart.PanOffsetX, precision: 3);

        zoomChart.ZoomIn(50f);
        Assert.InRange(zoomChart.ZoomX, 1f, 20f);

        float zoomedBeforeOut = zoomChart.ZoomX;
        zoomChart.ZoomOut(2.0f);
        Assert.True(zoomChart.ZoomX < zoomedBeforeOut);

        zoomChart.ResetZoom();
        Assert.Equal(1f, zoomChart.ZoomX, precision: 3);
        Assert.Equal(0f, zoomChart.PanOffsetX, precision: 3);

        // Render zoomed state cleanly
        zoomChart.ZoomIn(2.5f);
        RecordingCanvas zoomedCanvas = RenderBalanced(zoomChart);
        AssertCanvasCoordinatesFinite(zoomedCanvas);
    }

    // =========================================================================
    // 7. MacToolbar Overflow + MacSidebar Vertical Scrolling (2 tests)
    // =========================================================================

    [Fact]
    public void MacToolbar_OverflowMenu_DetectsOverflowAndInvokesOverflowItems()
    {
        int lastButtonClicks = 0;
        var toolbar = new MacToolbar { EnableOverflowMenu = true };

        for (int i = 0; i < 6; i++)
        {
            var btn = new MacPushButton("Action " + i);
            if (i == 5)
                btn.Clicked += () => lastButtonClicks++;
            toolbar.AddItem(btn);
        }

        // Wide layout fits all items -> no overflow
        LayoutAndRender(toolbar, 780f, 44f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.False(toolbar.IsOverflowVisible);
        Assert.Empty(toolbar.OverflowItems);

        // Narrow layout overflows trailing items into » menu
        LayoutAndRender(toolbar, 220f, 44f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(toolbar.IsOverflowVisible);
        Assert.NotEmpty(toolbar.OverflowItems);
        Assert.False(toolbar.OverflowButtonBounds.IsEmpty);

        MacContextMenu overflowMenu = toolbar.BuildOverflowMenu();
        Assert.Equal(toolbar.OverflowItems.Count, overflowMenu.Items.Count);

        // Invoking the last overflow item clicks "Action 5"
        overflowMenu.InvokeItem(overflowMenu.Items.Count - 1);
        Assert.Equal(1, lastButtonClicks);
    }

    [Fact]
    public void MacSidebar_VerticalScrollingWheelAndEnsureSelectedItemVisible_WorkCleanly()
    {
        var sidebar = new MacSidebar();
        for (int i = 0; i < 24; i++)
        {
            string? section = i % 8 == 0 ? "Section " + (i / 8 + 1) : null;
            sidebar.AddItem(new MacSidebarItem("item-" + i, "Item " + i, MacIconGlyph.Folder, Section: section));
        }

        LayoutAndRender(sidebar, 220f, 200f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(sidebar.MaxScrollOffsetY > 0f);
        Assert.Equal(0f, sidebar.ScrollOffsetY, precision: 2);

        // Wheel scroll advances ScrollOffsetY cleanly
        var wheelDown = new MacScrollEventArgs(new MacPoint(100f, 100f), deltaX: 0f, deltaY: -120f);
        sidebar.OnScrollWheel(wheelDown);
        Assert.True(wheelDown.Handled);
        Assert.True(sidebar.ScrollOffsetY > 0f);

        // Reset to top, select bottom item, EnsureSelectedItemVisible brings it into view
        sidebar.ScrollOffsetY = 0f;
        Assert.True(sidebar.Select("item-23"));
        sidebar.EnsureSelectedItemVisible();
        float bottomOffset = sidebar.ScrollOffsetY;
        Assert.True(bottomOffset > 0f);

        // Select top item, EnsureSelectedItemVisible scrolls back toward top
        Assert.True(sidebar.Select("item-0"));
        sidebar.EnsureSelectedItemVisible();
        Assert.True(sidebar.ScrollOffsetY < bottomOffset);

        RenderBalanced(sidebar);
    }

    // =========================================================================
    // 8. MacMenuBar Overflow + Alt-Key Access Mode (2 tests)
    // =========================================================================

    [Fact]
    public void MacMenuBar_NarrowWidthOverflow_PopulatesOverflowMenusAndBuildsSubmenu()
    {
        var menuBar = new MacMenuBar();
        string[] titles = { "File", "Edit", "View", "Navigate", "Build", "Tools", "Help" };
        foreach (string title in titles)
        {
            menuBar.AddMenu(title, new[]
            {
                MacMenuItem.Action(title + " Action 1"),
                MacMenuItem.Action(title + " Action 2")
            });
        }

        // Wide layout fits all 7 menus
        LayoutAndRender(menuBar, 720f, MacMenuBar.DefaultHeight, MacTheme.Light(MacVisualStyle.Classic));
        Assert.False(menuBar.IsOverflowVisible);
        Assert.Empty(menuBar.OverflowMenus);
        Assert.Equal(7, menuBar.VisibleMenuCount);

        // Narrow layout moves trailing menus into OverflowMenus
        LayoutAndRender(menuBar, 190f, MacMenuBar.DefaultHeight, MacTheme.Light(MacVisualStyle.Classic));
        Assert.True(menuBar.IsOverflowVisible);
        Assert.NotEmpty(menuBar.OverflowMenus);
        Assert.True(menuBar.VisibleMenuCount < 7);

        MacContextMenu overflowMenu = menuBar.BuildOverflowMenu();
        Assert.Equal(menuBar.OverflowMenus.Count, overflowMenu.Items.Count);
        Assert.Equal(menuBar.OverflowMenus[0].Title, overflowMenu.Items[0].Title);
        Assert.NotEmpty(overflowMenu.Items[0].SubItems);
    }

    [Fact]
    public void MacMenuBar_AltAccessModeKeyboardNavigationAndEscapeFocusRestoration_WorkCleanly()
    {
        var menuBar = new MacMenuBar();
        menuBar.AddMenu("File", new[] { MacMenuItem.Action("New") });
        menuBar.AddMenu("Edit", new[] { MacMenuItem.Action("Undo") });
        menuBar.AddMenu("View", new[] { MacMenuItem.Action("Zoom") });

        var editorField = new MacTextField("Focus target");

        var stack = new MacStackPanel
        {
            Orientation = MacOrientation.Vertical,
            Spacing = 12f
        };
        stack.AddChild(menuBar);
        stack.AddChild(editorField);

        MacWindowRoot root = HostInWindow(stack, out _, width: 640f, height: 320f);
        root.FocusManager.SetFocus(editorField, fromPointer: false);
        Assert.Same(editorField, root.FocusManager.FocusedElement);

        List<bool> modeHistory = new();
        menuBar.MenuAccessModeChanged += active => modeHistory.Add(active);

        // Enter Alt access mode -> focuses menu bar and remembers editorField
        menuBar.ActivateAccessMode(0);
        Assert.True(menuBar.IsMenuAccessActive);
        Assert.Equal(0, menuBar.FocusedMenuIndex);
        Assert.Same(menuBar, root.FocusManager.FocusedElement);
        Assert.Single(modeHistory);
        Assert.True(modeHistory[0]);

        // Left / Right move highlighted menu slot
        menuBar.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(1, menuBar.FocusedMenuIndex);

        menuBar.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(2, menuBar.FocusedMenuIndex);

        menuBar.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(1, menuBar.FocusedMenuIndex);

        // Escape exits access mode and restores focus to editorField
        menuBar.OnKeyDown(new MacKeyEventArgs(MacKey.Escape));
        Assert.False(menuBar.IsMenuAccessActive);
        Assert.Same(editorField, root.FocusManager.FocusedElement);
        Assert.Equal(2, modeHistory.Count);
        Assert.False(modeHistory[1]);

        // Direct DeactivateAccessMode(restoreFocus: true) also restores focus
        menuBar.ActivateAccessMode(1);
        Assert.True(menuBar.IsMenuAccessActive);
        menuBar.DeactivateAccessMode(restoreFocus: true);
        Assert.False(menuBar.IsMenuAccessActive);
        Assert.Same(editorField, root.FocusManager.FocusedElement);
    }

    // =========================================================================
    // 9. MacDockWorkspace Drag-Docking & JSON Layout Persistence (2 tests)
    // =========================================================================

    [Fact]
    public void MacDockWorkspace_ProgrammaticAndPointerDragDocking_MovePaneAndRaisePaneDocked()
    {
        var ws = new MacDockWorkspace
        {
            LeftWidth = 200f,
            RightWidth = 200f,
            BottomHeight = 140f
        };

        var explorer = new MacDockPane("explorer", "Explorer", new MacLabel("Files"), MacDockZone.Left);
        var editor = new MacDockPane("editor", "Program.cs", new MacLabel("Code"), MacDockZone.Center);
        var inspector = new MacDockPane("inspector", "Inspector", new MacLabel("Props"), MacDockZone.Right);
        var terminal = new MacDockPane("terminal", "Terminal", new MacLabel("Shell"), MacDockZone.Bottom);

        ws.AddPane(explorer).AddPane(editor).AddPane(inspector).AddPane(terminal);
        LayoutAndRender(ws, 800f, 480f, MacTheme.Light(MacVisualStyle.LiquidGlass));

        List<(MacDockPane Pane, MacDockZone Zone)> dockedEvents = new();
        int layoutChangedCount = 0;
        ws.PaneDocked += (pane, zone) => dockedEvents.Add((pane, zone));
        ws.LayoutChanged += () => layoutChangedCount++;

        // 1. Programmatic DockPane
        Assert.True(ws.DockPane("terminal", MacDockZone.Right));
        Assert.Equal(MacDockZone.Right, terminal.Zone);
        Assert.Contains(terminal, ws.RightPanes);
        Assert.DoesNotContain(terminal, ws.BottomPanes);
        Assert.Single(dockedEvents);
        Assert.Same(terminal, dockedEvents[0].Pane);
        Assert.Equal(MacDockZone.Right, dockedEvents[0].Zone);
        Assert.True(layoutChangedCount >= 1);

        LayoutAndRender(ws, 800f, 480f);

        // 2. Interactive pointer drag-docking from Left header to Right drop region
        MacPoint startPt = new(ws.Bounds.X + 40f, ws.Bounds.Y + 16f);
        MacPoint dropPt = new(ws.Bounds.X + ws.Bounds.Width * 0.88f, ws.Bounds.Y + ws.Bounds.Height * 0.5f);

        ws.OnPointerPressed(new MacPointerEventArgs(startPt, MacPointerButton.Left));
        ws.OnPointerMoved(new MacPointerEventArgs(dropPt, MacPointerButton.Left));
        Assert.Same(explorer, ws.ActiveDragPane);
        Assert.Equal(MacDockZone.Right, ws.ActiveDropZone);
        RenderBalanced(ws);

        ws.OnPointerReleased(new MacPointerEventArgs(dropPt, MacPointerButton.Left));
        Assert.Null(ws.ActiveDragPane);
        Assert.Equal(MacDockZone.Right, explorer.Zone);
        Assert.Equal(2, dockedEvents.Count);
        Assert.Same(explorer, dockedEvents[1].Pane);
        Assert.Equal(MacDockZone.Right, dockedEvents[1].Zone);
    }

    [Fact]
    public void MacDockWorkspace_SaveAndRestoreLayoutJson_RoundTripsAndRejectsMalformedJson()
    {
        var ws = new MacDockWorkspace
        {
            LeftWidth = 235f,
            RightWidth = 215f,
            BottomHeight = 165f
        };

        var explorer = new MacDockPane("explorer", "Explorer", new MacLabel("Files"), MacDockZone.Left);
        var editor1 = new MacDockPane("editor1", "Main.cs", new MacLabel("Code 1"), MacDockZone.Center);
        var editor2 = new MacDockPane("editor2", "App.cs", new MacLabel("Code 2"), MacDockZone.Center);
        var inspector = new MacDockPane("inspector", "Inspector", new MacLabel("Props"), MacDockZone.Right);
        var terminal = new MacDockPane("terminal", "Terminal", new MacLabel("Shell"), MacDockZone.Bottom);

        ws.AddPane(explorer).AddPane(editor1).AddPane(editor2).AddPane(inspector).AddPane(terminal);
        ws.ActivatePane("editor2");
        ws.DockPane("terminal", MacDockZone.Left);
        ws.SetZoneVisibility(MacDockZone.Right, false);

        string json = ws.SaveLayoutJson();
        Assert.False(string.IsNullOrWhiteSpace(json));

        // Mutate workspace completely before restoring
        ws.LeftWidth = 140f;
        ws.RightWidth = 140f;
        ws.BottomHeight = 110f;
        ws.SetZoneVisibility(MacDockZone.Right, true);
        ws.DockPane("terminal", MacDockZone.Bottom);
        ws.ActivatePane("editor1");

        Assert.True(ws.RestoreLayoutJson(json));
        Assert.Equal(235f, ws.LeftWidth, precision: 1);
        Assert.Equal(215f, ws.RightWidth, precision: 1);
        Assert.Equal(165f, ws.BottomHeight, precision: 1);
        Assert.False(ws.IsZoneVisible(MacDockZone.Right));
        Assert.Equal(MacDockZone.Left, terminal.Zone);
        Assert.Equal("editor2", ws.ActiveCenterPaneId);

        // Malformed JSON payloads fail gracefully without throwing or corrupting state
        Assert.False(ws.RestoreLayoutJson(string.Empty));
        Assert.False(ws.RestoreLayoutJson("   "));
        Assert.False(ws.RestoreLayoutJson("{not-valid-json"));
        Assert.False(ws.RestoreLayoutJson("[]"));
        Assert.False(ws.RestoreLayoutJson("{\"version\":999}"));
        Assert.Equal("editor2", ws.ActiveCenterPaneId);
        Assert.Equal(MacDockZone.Left, terminal.Zone);
    }

    // =========================================================================
    // 10. MacPropertyGrid Typed BindTarget<T>, BindObject & Interactive Popups (2 tests)
    // =========================================================================

    [Fact]
#if NET8_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
        "Trimming",
        "IL2026",
        Justification = "Explicitly verifies reflection-based MacPropertyGrid.BindObject alongside NativeAOT BindTarget<T>.")]
#endif
    public void MacPropertyGrid_BindTargetAndBindObject_WriteBackLiveAndRefreshValues()
    {
        var grid = new MacPropertyGrid();
        var typedTarget = new TypedGridTarget();

        MacPropertyDescriptor<TypedGridTarget>[] descriptors =
        {
            new("Name", "Name", "General", MacPropertyKind.Text, t => t.Name, (t, v) => t.Name = v?.ToString() ?? string.Empty),
            new("Opacity", "Opacity", "Appearance", MacPropertyKind.Slider, t => t.Opacity, (t, v) => t.Opacity = v is double d ? d : v is float f ? f : 0.0, min: 0, max: 100, step: 5),
            new("Enabled", "Enabled", "General", MacPropertyKind.Toggle, t => t.Enabled, (t, v) => t.Enabled = v is bool b && b),
            new("Mode", "Mode", "Appearance", MacPropertyKind.Enum, t => t.Mode, (t, v) => t.Mode = v?.ToString() ?? "Classic", options: new[] { "Classic", "LiquidGlass", "HighContrast" }),
            new("Accent", "Accent", "Appearance", MacPropertyKind.Color, t => t.Accent, (t, v) => { if (v is MacColor c) t.Accent = c; })
        };

        grid.BindTarget(typedTarget, descriptors);
        Assert.Same(typedTarget, grid.SelectedObject);
        Assert.Equal(5, grid.Items.Count);

        // Live write-back from grid edits -> typedTarget
        Assert.True(grid.SetPropertyValue("Name", "Renamed"));
        Assert.Equal("Renamed", typedTarget.Name);

        MacPropertyItem? enabledItem = grid.FindItem("Enabled");
        Assert.NotNull(enabledItem);
        Assert.True(grid.ToggleProperty(enabledItem!));
        Assert.False(typedTarget.Enabled);

        // External mutation -> RefreshValues updates property row without throwing
        typedTarget.Name = "ExternalSync";
        grid.RefreshValues();
        Assert.Equal("ExternalSync", grid.FindItem("Name")?.Value);

        // POCO reflection path via BindObject
        var poco = new PocoGridTarget();
        grid.BindObject(poco);
        Assert.Same(poco, grid.SelectedObject);

        MacPropertyItem? titleItem = grid.FindItem(nameof(PocoGridTarget.Title));
        MacPropertyItem? countItem = grid.FindItem(nameof(PocoGridTarget.Count));
        MacPropertyItem? modeItem = grid.FindItem(nameof(PocoGridTarget.StyleMode));
        MacPropertyItem? tintItem = grid.FindItem(nameof(PocoGridTarget.Tint));

        Assert.NotNull(titleItem);
        Assert.NotNull(countItem);
        Assert.NotNull(modeItem);
        Assert.NotNull(tintItem);
        Assert.Equal(MacPropertyKind.Enum, modeItem!.Kind);
        Assert.Equal(MacPropertyKind.Color, tintItem!.Kind);

        Assert.True(grid.SetPropertyValue(titleItem!, "Beta"));
        Assert.True(grid.SetPropertyValue(countItem!, 42));
        Assert.True(grid.SetPropertyValue(modeItem, nameof(SampleVisualMode.LiquidGlass)));
        MacColor updatedTint = MacColor.FromRgb(255, 69, 58);
        Assert.True(grid.SetPropertyValue(tintItem, updatedTint));

        Assert.Equal("Beta", poco.Title);
        Assert.Equal(42, poco.Count);
        Assert.Equal(SampleVisualMode.LiquidGlass, poco.StyleMode);
        Assert.Equal(updatedTint, poco.Tint);

        LayoutAndRender(grid, 420f, 360f);
    }

    [Fact]
    public void MacPropertyGrid_InteractiveEnumAndColorPopups_WriteBackAndCloseOnDetach()
    {
        var grid = new MacPropertyGrid();
        var target = new TypedGridTarget();

        grid.BindTarget(target, new MacPropertyDescriptor<TypedGridTarget>[]
        {
            new("Mode", "Mode", "Appearance", MacPropertyKind.Enum, t => t.Mode, (t, v) => t.Mode = v?.ToString() ?? "Classic", options: new[] { "Classic", "LiquidGlass", "HighContrast" }),
            new("Accent", "Accent", "Appearance", MacPropertyKind.Color, t => t.Accent, (t, v) => { if (v is MacColor c) t.Accent = c; })
        });

        MacWindowRoot root = HostInWindow(grid, out _, width: 560f, height: 380f);
        RenderBalanced(grid);

        MacPropertyItem modeItem = grid.FindItem("Mode")!;
        MacPropertyItem accentItem = grid.FindItem("Accent")!;

        // 1. Enum dropdown popup writes back live and closes on selection
        Assert.True(grid.OpenChoicePopup(modeItem));
        Assert.True(grid.IsPopupOpen);
        Assert.NotNull(grid.ActiveChoiceMenu);
        Assert.Same(modeItem, grid.ActivePopupItem);

        Assert.True(grid.ActiveChoiceMenu!.InvokeItem(1));
        Assert.Equal("LiquidGlass", modeItem.Value);
        Assert.Equal("LiquidGlass", target.Mode);
        Assert.False(grid.IsPopupOpen);

        // 2. Color picker popup writes back live
        MacColor chosenColor = MacColor.FromRgb(191, 90, 242);
        Assert.True(grid.OpenColorPopup(accentItem));
        Assert.True(grid.IsPopupOpen);
        Assert.NotNull(grid.ActiveColorPicker);
        Assert.Same(accentItem, grid.ActivePopupItem);

        grid.ActiveColorPicker!.SetColor(chosenColor);
        Assert.Equal(chosenColor, accentItem.Value);
        Assert.Equal(chosenColor, target.Accent);

        // 3. Detaching from visual tree automatically closes open color popup
        root.Content = null;
        Assert.False(grid.IsPopupOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);
    }

    // =========================================================================
    // 11. MacMarkdownView Selection, Syntax-Highlighted Code Blocks & Layout Cache (1 test)
    // =========================================================================

    [Fact]
    public void MacMarkdownView_SelectionCopySyntaxHighlightedCodeCopyPillAndStableLayoutRebuildCount()
    {
        const string markdown =
            "# Release Notes\n\n" +
            "MacUI.Sharp renders crisp **Markdown** documents.\n\n" +
            "```csharp\n" +
            "public int Add(int a, int b) => a + b;\n" +
            "```\n\n" +
            "Footer paragraph with more details.";

        var view = new MacMarkdownView(markdown);
        MacWindowRoot root = HostInWindow(view, out InMemoryClipboard clipboard, width: 560f, height: 360f);

        Assert.Equal(1, view.CodeBlockCount);
        Assert.Equal(MacCodeLanguage.CSharp, MacMarkdownView.ResolveCodeLanguage("csharp"));

        // First render builds layout cache once
        RecordingCanvas firstCanvas = RenderBalanced(view);
        Assert.NotEmpty(firstCanvas.Records);
        long initialRebuilds = view.LayoutRebuildCount;
        Assert.Equal(1L, initialRebuilds);

        // Repeated repaints, scrolling, and selection changes must NOT rebuild document layout
        RenderBalanced(view);
        view.SelectAll();
        RenderBalanced(view);
        view.ClearSelection();
        RenderBalanced(view);
        Assert.Equal(initialRebuilds, view.LayoutRebuildCount);

        // SelectAll + CopySelection + Ctrl+C shortcut
        view.SelectAll();
        Assert.True(view.HasSelection);
        Assert.Contains("Release Notes", view.SelectedText, StringComparison.Ordinal);
        Assert.Contains("public int Add", view.SelectedText, StringComparison.Ordinal);

        string copied = view.CopySelection();
        Assert.Equal(view.SelectedText, copied);
        Assert.Equal(copied, clipboard.GetText());

        clipboard.SetText(string.Empty);
        var ctrlC = new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control);
        view.OnKeyDown(ctrlC);
        Assert.True(ctrlC.Handled);
        Assert.Equal(copied, clipboard.GetText());

        // Code block Copy pill click fires CodeBlockCopied and copies exact raw code
        string? copiedCode = null;
        string? copiedLang = null;
        view.CodeBlockCopied += (code, lang) =>
        {
            copiedCode = code;
            copiedLang = lang;
        };

        MacRect copyPillBounds = view.GetCodeBlockCopyButtonBounds(0);
        Assert.False(copyPillBounds.IsEmpty);

        view.OnPointerPressed(new MacPointerEventArgs(copyPillBounds.Center, MacPointerButton.Left));
        view.OnPointerReleased(new MacPointerEventArgs(copyPillBounds.Center, MacPointerButton.Left));

        Assert.Equal("public int Add(int a, int b) => a + b;", copiedCode);
        Assert.Equal("csharp", copiedLang);
        Assert.Equal(copiedCode, clipboard.GetText());

        // Keep root referenced cleanly until end of test
        Assert.Same(view, root.Content);
    }

    // =========================================================================
    // 12. Cross-Control Uniformity Sweep (3 tests)
    // =========================================================================

    [Fact]
    public void Uniformity_AllSevenPopupControls_AutoCloseOpenPopupsOnDetachFromVisualTree()
    {
        var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass));

        void VerifyDetachAutoClose(MacElement control, Action openPopup, Func<bool> isOpen)
        {
            root.Content = control;
            root.Measure(new MacSize(640f, 360f));
            root.Arrange(new MacRect(0f, 0f, 640f, 360f));

            openPopup();
            Assert.True(isOpen(), control.GetType().Name + " should report open after opening popup.");
            Assert.True(root.PopupLayer.HasOpenPopups, control.GetType().Name + " should register popup on PopupLayer.");

            root.Content = null;
            Assert.False(isOpen(), control.GetType().Name + " must auto-close popup on OnDetachedFromVisualTree.");
            Assert.False(root.PopupLayer.HasOpenPopups, control.GetType().Name + " must leave zero orphan popups on PopupLayer.");
        }

        // 1. MacDatePicker
        var datePicker = new MacDatePicker(new DateTime(2026, 6, 15));
        VerifyDetachAutoClose(datePicker, datePicker.OpenCalendar, () => datePicker.IsCalendarOpen);

        // 2. MacDateRangePicker
        var rangePicker = new MacDateRangePicker();
        VerifyDetachAutoClose(rangePicker, rangePicker.OpenDropDown, () => rangePicker.IsOpen);

        // 3. MacTimePicker
        var timePicker = new MacTimePicker(new TimeSpan(10, 30, 0));
        VerifyDetachAutoClose(timePicker, timePicker.OpenClock, () => timePicker.IsClockOpen);

        // 4. MacColorWell
        var colorWell = new MacColorWell(MacColor.FromRgb(0, 122, 255));
        VerifyDetachAutoClose(colorWell, colorWell.OpenPicker, () => colorWell.IsPickerOpen);

        // 5. MacPopUpButton
        var popUpButton = new MacPopUpButton();
        popUpButton.AddItem("a", "Alpha").AddItem("b", "Beta");
        VerifyDetachAutoClose(popUpButton, popUpButton.OpenDropDown, () => popUpButton.IsOpen);

        // 6. MacMultiSelect
        var multiSelect = new MacMultiSelect();
        multiSelect.AddItem("x", "X-Ray").AddItem("y", "Yankee");
        VerifyDetachAutoClose(multiSelect, multiSelect.OpenDropDown, () => multiSelect.IsOpen);

        // 7. MacCascader
        var cascader = new MacCascader();
        var rootNode = new MacCascaderNode("us", "United States").AddChild("ca", "California");
        cascader.AddOptions(new[] { rootNode });
        VerifyDetachAutoClose(cascader, cascader.OpenPopup, () => cascader.IsOpen);
    }

    [Fact]
    public void Uniformity_PointerCaptureLost_ICommandToggles_And_NumericOtpValidatableIme()
    {
        // --- Part A: OnPointerCaptureLost resets pressed / dragging state ---
        var slider = new MacSlider { Minimum = 0, Maximum = 100, Value = 20 };
        LayoutAndRender(slider, 240f, 32f);
        slider.OnPointerPressed(new MacPointerEventArgs(new MacPoint(50f, 16f), MacPointerButton.Left));
        double sliderAfterPress = slider.Value;
        slider.OnPointerCaptureLost();
        slider.OnPointerMoved(new MacPointerEventArgs(new MacPoint(220f, 16f), MacPointerButton.Left));
        Assert.Equal(sliderAfterPress, slider.Value, precision: 3);

        var rangeSlider = new MacRangeSlider { Minimum = 0, Maximum = 100, LowerValue = 20, UpperValue = 80 };
        LayoutAndRender(rangeSlider, 240f, 32f);
        rangeSlider.OnPointerPressed(new MacPointerEventArgs(new MacPoint(50f, 16f), MacPointerButton.Left));
        double lowerAfterPress = rangeSlider.LowerValue;
        double upperAfterPress = rangeSlider.UpperValue;
        rangeSlider.OnPointerCaptureLost();
        rangeSlider.OnPointerMoved(new MacPointerEventArgs(new MacPoint(180f, 16f), MacPointerButton.Left));
        Assert.Equal(lowerAfterPress, rangeSlider.LowerValue, precision: 3);
        Assert.Equal(upperAfterPress, rangeSlider.UpperValue, precision: 3);

        var scrollBar = new MacScrollBar
        {
            Orientation = MacOrientation.Vertical,
            ExtentSize = 1000f,
            ViewportSize = 200f,
            Offset = 0f
        };
        LayoutAndRender(scrollBar, 14f, 200f);
        scrollBar.OnPointerPressed(new MacPointerEventArgs(new MacPoint(7f, 15f), MacPointerButton.Left));
        Assert.True(scrollBar.IsDragging);
        scrollBar.OnPointerCaptureLost();
        Assert.False(scrollBar.IsDragging);
        float offsetAfterCancel = scrollBar.Offset;
        scrollBar.OnPointerMoved(new MacPointerEventArgs(new MacPoint(7f, 160f), MacPointerButton.Left));
        Assert.Equal(offsetAfterCancel, scrollBar.Offset, precision: 2);

        int pushClicks = 0;
        var pushButton = new MacPushButton("Run");
        pushButton.Clicked += () => pushClicks++;
        LayoutAndRender(pushButton, 120f, 32f);
        pushButton.OnPointerPressed(new MacPointerEventArgs(pushButton.Bounds.Center, MacPointerButton.Left));
        pushButton.OnPointerCaptureLost();
        pushButton.OnPointerReleased(new MacPointerEventArgs(pushButton.Bounds.Center, MacPointerButton.Left));
        Assert.Equal(0, pushClicks);

        var capToggle = new MacToggleButton("Mute");
        LayoutAndRender(capToggle, 120f, 32f);
        capToggle.OnPointerPressed(new MacPointerEventArgs(capToggle.Bounds.Center, MacPointerButton.Left));
        capToggle.OnPointerCaptureLost();
        capToggle.OnPointerReleased(new MacPointerEventArgs(capToggle.Bounds.Center, MacPointerButton.Left));
        Assert.False(capToggle.IsChecked);

        // --- Part B: ICommand CanExecute -> IsEnabled & Execute on Toggle/Select across 4 controls ---
        bool canRun = false;
        int executed = 0;
        var command = new MacRelayCommand(() => executed++, () => canRun);

        var toggleButton = new MacToggleButton("Pin") { Command = command };
        var checkBox = new MacCheckBox("Agree") { Command = command };
        var toggleSwitch = new MacSwitch { Command = command };
        var radioButton = new MacRadioButton("Option A", "grp") { Command = command };

        Assert.False(toggleButton.IsEnabled);
        Assert.False(checkBox.IsEnabled);
        Assert.False(toggleSwitch.IsEnabled);
        Assert.False(radioButton.IsEnabled);

        canRun = true;
        command.NotifyCanExecuteChanged();

        Assert.True(toggleButton.IsEnabled);
        Assert.True(checkBox.IsEnabled);
        Assert.True(toggleSwitch.IsEnabled);
        Assert.True(radioButton.IsEnabled);

        toggleButton.Toggle();
        checkBox.Toggle();
        toggleSwitch.Toggle();
        radioButton.Select();
        Assert.Equal(4, executed);

        // --- Part C: MacNumericUpDown & MacOtpInput IMacValidatable + IME digit commit ---
        var numeric = new MacNumericUpDown(minimum: 0, maximum: 100, value: 5)
        {
            Validator = v => v >= 10 && v <= 50
                ? MacValidationResult.Success
                : MacValidationResult.Error("Must be 10..50.")
        };
        IMacValidatable numericValidatable = numeric;
        Assert.False(numericValidatable.Validate().IsValid);

        numeric.OnImeComposition(new MacImeCompositionEventArgs("42", cursorIndex: 2, isActive: true, isCommitted: false));
        Assert.True(numeric.IsImeComposing);
        Assert.Equal("42", numeric.ImeCompositionText);

        numeric.OnImeComposition(new MacImeCompositionEventArgs("42", cursorIndex: 2, isActive: false, isCommitted: true));
        Assert.False(numeric.IsImeComposing);
        Assert.Equal(42.0, numeric.Value, precision: 3);
        Assert.True(numericValidatable.Validate().IsValid);

        var otp = new MacOtpInput(length: 6)
        {
            Validator = code => code.Length == 6
                ? MacValidationResult.Success
                : MacValidationResult.Error("Enter all 6 digits.")
        };
        IMacValidatable otpValidatable = otp;
        Assert.False(otpValidatable.Validate().IsValid);

        otp.OnImeComposition(new MacImeCompositionEventArgs("123", cursorIndex: 3, isActive: true, isCommitted: false));
        Assert.True(otp.IsImeComposing);

        otp.OnImeComposition(new MacImeCompositionEventArgs("123456", cursorIndex: 6, isActive: false, isCommitted: true));
        Assert.False(otp.IsImeComposing);
        Assert.Equal("123456", otp.Code);
        Assert.True(otp.IsComplete);
        Assert.True(otpValidatable.Validate().IsValid);
    }

    [Fact]
    public void Uniformity_BindTwoWay_RoundTripsAcrossAllNineControlsAndDetachesOnScopeDispose()
    {
        using var scope = new MacBindingScope();

        // 1. MacDateTimePicker
        var dtProp = new MacObservableProperty<DateTime?>(new DateTime(2026, 4, 1, 9, 0, 0));
        var dateTimePicker = new MacDateTimePicker();
        dateTimePicker.BindTwoWay(dtProp, scope);
        Assert.Equal(dtProp.Value, dateTimePicker.SelectedDateTime);
        DateTime nextDt = new(2026, 8, 20, 16, 45, 0);
        dateTimePicker.SelectedDateTime = nextDt;
        Assert.Equal(nextDt, dtProp.Value);
        DateTime propDt = new(2026, 9, 5, 11, 15, 0);
        dtProp.Value = propDt;
        Assert.Equal(propDt, dateTimePicker.SelectedDateTime);

        // 2. MacTabStrip
        var tabProp = new MacObservableProperty<int>(1);
        var tabStrip = new MacTabStrip()
            .AddTab(new MacTabStripItem("One"))
            .AddTab(new MacTabStripItem("Two"))
            .AddTab(new MacTabStripItem("Three"));
        tabStrip.BindTwoWay(tabProp, scope);
        Assert.Equal(1, tabStrip.SelectedIndex);
        tabStrip.SelectedIndex = 2;
        Assert.Equal(2, tabProp.Value);
        tabProp.Value = 0;
        Assert.Equal(0, tabStrip.SelectedIndex);

        // 3. MacNumericUpDown
        var numProp = new MacObservableProperty<double>(15.0);
        var numeric = new MacNumericUpDown(minimum: 0, maximum: 100);
        numeric.BindTwoWay(numProp, scope);
        Assert.Equal(15.0, numeric.Value, precision: 3);
        numeric.Value = 64.0;
        Assert.Equal(64.0, numProp.Value, precision: 3);
        numProp.Value = 28.0;
        Assert.Equal(28.0, numeric.Value, precision: 3);

        // 4. MacTextArea
        var areaProp = new MacObservableProperty<string>("Line 1");
        var textArea = new MacTextArea();
        textArea.BindTwoWay(areaProp, scope);
        Assert.Equal("Line 1", textArea.Text);
        textArea.Text = "Updated Area";
        Assert.Equal("Updated Area", areaProp.Value);
        areaProp.Value = "Synced Area";
        Assert.Equal("Synced Area", textArea.Text);

        // 5. MacCodeEditor
        var codeProp = new MacObservableProperty<string>("var x = 1;");
        var codeEditor = new MacCodeEditor();
        codeEditor.BindTwoWay(codeProp, scope);
        Assert.Equal("var x = 1;", codeEditor.Text);
        codeEditor.Text = "var x = 2;";
        Assert.Equal("var x = 2;", codeProp.Value);
        codeProp.Value = "var x = 3;";
        Assert.Equal("var x = 3;", codeEditor.Text);

        // 6. MacToggleButton
        var toggleProp = new MacObservableProperty<bool>(true);
        var toggleButton = new MacToggleButton("Auto");
        toggleButton.BindTwoWay(toggleProp, scope);
        Assert.True(toggleButton.IsChecked);
        toggleButton.IsChecked = false;
        Assert.False(toggleProp.Value);
        toggleProp.Value = true;
        Assert.True(toggleButton.IsChecked);

        // 7. MacEditableComboBox
        var comboProp = new MacObservableProperty<string>("Alpha");
        var comboBox = new MacEditableComboBox();
        comboBox.AddItem("a", "Alpha").AddItem("b", "Beta");
        comboBox.BindTwoWay(comboProp, scope);
        Assert.Equal("Alpha", comboBox.Text);
        comboBox.Text = "Custom Combo";
        Assert.Equal("Custom Combo", comboProp.Value);
        comboProp.Value = "Beta";
        Assert.Equal("Beta", comboBox.Text);

        // 8. MacAutoCompleteBox
        var autoProp = new MacObservableProperty<string>("Mac");
        var autoBox = new MacAutoCompleteBox();
        autoBox.BindTwoWay(autoProp, scope);
        Assert.Equal("Mac", autoBox.Text);
        autoBox.Text = "MacUI";
        Assert.Equal("MacUI", autoProp.Value);
        autoProp.Value = "MacUI.Sharp";
        Assert.Equal("MacUI.Sharp", autoBox.Text);

        // 9. MacColorWell
        MacColor initialColor = MacColor.FromRgb(0, 122, 255);
        MacColor controlColor = MacColor.FromRgb(255, 149, 0);
        MacColor propertyColor = MacColor.FromRgb(52, 199, 89);
        var colorProp = new MacObservableProperty<MacColor>(initialColor);
        var colorWell = new MacColorWell();
        colorWell.BindTwoWay(colorProp, scope);
        Assert.Equal(initialColor, colorWell.Color);
        colorWell.Color = controlColor;
        Assert.Equal(controlColor, colorProp.Value);
        colorProp.Value = propertyColor;
        Assert.Equal(propertyColor, colorWell.Color);

        // Disposing scope cleanly severs all two-way subscriptions
        scope.Dispose();
        numProp.Value = 99.0;
        Assert.Equal(28.0, numeric.Value, precision: 3);
    }
}
