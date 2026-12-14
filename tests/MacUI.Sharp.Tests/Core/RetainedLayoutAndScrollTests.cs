using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Core;

public sealed class RetainedLayoutAndScrollTests
{
    private sealed class CountingElement : MacElement
    {
        public int MeasureCount { get; private set; }
        public int ArrangeCount { get; private set; }
        public bool Animating { get; set; }

        public CountingElement(float width = 80f, float height = 30f)
        {
            Width = width;
            Height = height;
        }

        public override bool HasActiveAnimation => Animating;

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            MeasureCount++;
            return base.MeasureOverride(availableSize);
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            ArrangeCount++;
            base.ArrangeOverride(bounds);
        }
    }

    private sealed class CountingContainer : MacElement
    {
        public int MeasureCount { get; private set; }
        public int ArrangeCount { get; private set; }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            MeasureCount++;
            return base.MeasureOverride(availableSize);
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            ArrangeCount++;
            base.ArrangeOverride(bounds);
        }
    }

    private sealed class FakeTextMeasurer : IMacTextMeasurer
    {
        private readonly string _sentinel;
        private readonly IMacTextMeasurer? _fallback;

        public FakeTextMeasurer(string sentinel, IMacTextMeasurer? fallback)
        {
            _sentinel = sentinel;
            _fallback = fallback;
        }

        public int SingleLineCalls { get; private set; }
        public int PrefixCalls { get; private set; }
        public int HitTestCalls { get; private set; }
        public int MeasureCalls { get; private set; }

        public float MeasureSingleLineWidth(string text, MacTextStyle style)
        {
            if (string.Equals(text, _sentinel, StringComparison.Ordinal))
            {
                SingleLineCalls++;
                return text.Length * 11f;
            }

            return _fallback != null
                ? _fallback.MeasureSingleLineWidth(text, style)
                : text.Length * style.FontSize * 0.6f;
        }

        public float MeasurePrefixWidth(string text, int length, MacTextStyle style)
        {
            if (string.Equals(text, _sentinel, StringComparison.Ordinal))
            {
                PrefixCalls++;
                return length * 11f;
            }

            return _fallback != null
                ? _fallback.MeasurePrefixWidth(text, length, style)
                : length * style.FontSize * 0.6f;
        }

        public int HitTestCaretIndex(string text, float localX, MacTextStyle style)
        {
            if (string.Equals(text, _sentinel, StringComparison.Ordinal))
            {
                HitTestCalls++;
                return (int)(localX / 11f);
            }

            return _fallback != null
                ? _fallback.HitTestCaretIndex(text, localX, style)
                : 0;
        }

        public MacSize Measure(string? text, MacTextStyle style, float maxWidth = float.PositiveInfinity)
        {
            if (string.Equals(text, _sentinel, StringComparison.Ordinal))
            {
                MeasureCalls++;
                return new MacSize(text!.Length * 11f, 22f);
            }

            if (_fallback != null)
                return _fallback.Measure(text, style, maxWidth);

            int len = string.IsNullOrEmpty(text) ? 0 : text!.Length;
            return new MacSize(len * style.FontSize * 0.6f, style.LineHeight > 0f ? style.LineHeight : style.FontSize * 1.32f);
        }
    }

    private sealed class MockPlatformWindow : IPlatformWindow
    {
        public IntPtr NativeHandle => IntPtr.Zero;
        public MacSize ClientSize => new(640f, 400f);
        public float DpiScale => 1f;
        public bool SupportsPerPixelTransparency { get; set; } = true;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive => true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend => RenderBackendType.Software;
        public string RendererDescription => "MockSoftware";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "MockSoftware", Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; } = MacWindowMinimizeEffect.None;
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost { get; set; }
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

        public int InvalidateCount { get; private set; }
        public int ImeCaretRectCalls { get; private set; }
        public MacRect LastImeCaretRect { get; private set; } = MacRect.Empty;

        public void Show() { }
        public void Close() { }
        public void Minimize() { }
        public void ToggleMaximize() { }
        public void BeginWindowDrag() { }
        public void SetCursor(MacCursorType cursor) { }
        public void Invalidate() => InvalidateCount++;
        public void PlayMinimizeEffectPreview() { }
        public void PlayMaximizeEffectPreview() { }
        public void SetWindowIcon(MacImageSource? icon) { }
        public void SetBackdrop(MacWindowBackdropType backdrop) { }
        public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0) { }
        public void Dispose() { }

        public void SetImeCaretRect(MacRect dipRect)
        {
            ImeCaretRectCalls++;
            LastImeCaretRect = dipRect;
        }

        public void RaiseImeComposition(MacImeCompositionEventArgs e) => ImeComposition?.Invoke(e);

        public event Action<IMacCanvas, MacSize, float>? RenderFrame { add { } remove { } }
        public event Action<MacSize>? Resized { add { } remove { } }
        public event Action<float>? DpiChanged { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerMoved { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerPressed { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerReleased { add { } remove { } }
        public event Action? PointerExited { add { } remove { } }
        public event Action<MacScrollEventArgs>? ScrollWheel { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyDown { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyUp { add { } remove { } }
        public event Action<MacTextInputEventArgs>? TextInput { add { } remove { } }
        public event Action<MacImeCompositionEventArgs>? ImeComposition;
        public event Action<bool>? ActivationChanged { add { } remove { } }
        public event Action<MacWindowClosingEventArgs>? Closing { add { } remove { } }
        public event Action<MacFileDropEventArgs>? FilesDropped { add { } remove { } }
        public event Action<MacThemeMode>? SystemThemeChanged { add { } remove { } }
        public event Action? Closed { add { } remove { } }
    }

    // -------------------------------------------------------------------------
    // 1. Retained Layout Caching & Dirty Flag Bubbling
    // -------------------------------------------------------------------------

    [Fact]
    public void RetainedLayout_SkipsCleanMeasureAndArrange_AndInvalidatesOnGeometryOrChildChanges()
    {
        var container = new CountingContainer();
        var child = new CountingElement(100f, 40f);
        container.AddChild(child);

        Assert.True(container.IsMeasureDirty);
        Assert.True(container.IsArrangeDirty);
        Assert.True(child.IsMeasureDirty);
        Assert.True(child.IsArrangeDirty);

        var constraint = new MacSize(300f, 200f);
        var slot = new MacRect(0f, 0f, 300f, 200f);

        container.Measure(constraint);
        container.Arrange(slot);

        Assert.Equal(1, container.MeasureCount);
        Assert.Equal(1, container.ArrangeCount);
        Assert.Equal(1, child.MeasureCount);
        Assert.Equal(1, child.ArrangeCount);
        Assert.False(container.IsMeasureDirty);
        Assert.False(container.IsArrangeDirty);
        Assert.False(child.IsMeasureDirty);
        Assert.False(child.IsArrangeDirty);

        // Identical pass while clean skips MeasureOverride and ArrangeOverride completely
        container.Measure(constraint);
        container.Arrange(slot);

        Assert.Equal(1, container.MeasureCount);
        Assert.Equal(1, container.ArrangeCount);
        Assert.Equal(1, child.MeasureCount);
        Assert.Equal(1, child.ArrangeCount);

        // Changing child Width invalidates measure & arrange up to parent
        child.Width = 140f;
        Assert.True(child.IsMeasureDirty);
        Assert.True(container.IsMeasureDirty);

        container.Measure(constraint);
        container.Arrange(slot);

        Assert.Equal(2, container.MeasureCount);
        Assert.Equal(2, container.ArrangeCount);
        Assert.Equal(2, child.MeasureCount);
        Assert.Equal(2, child.ArrangeCount);
        Assert.Equal(140f, child.Bounds.Width, precision: 2);

        // Changing child Margin also invalidates layout
        child.Margin = new MacThickness(6f);
        Assert.True(child.IsMeasureDirty);
        Assert.True(container.IsMeasureDirty);

        container.Measure(constraint);
        container.Arrange(slot);

        Assert.Equal(3, container.MeasureCount);
        Assert.Equal(3, container.ArrangeCount);
        Assert.Equal(3, child.MeasureCount);
        Assert.Equal(3, child.ArrangeCount);

        // InvalidateArrange alone skips MeasureOverride while re-running ArrangeOverride
        child.InvalidateArrange();
        Assert.False(child.IsMeasureDirty);
        Assert.False(container.IsMeasureDirty);
        Assert.True(child.IsArrangeDirty);
        Assert.True(container.IsArrangeDirty);

        container.Measure(constraint);
        container.Arrange(slot);

        Assert.Equal(3, container.MeasureCount);
        Assert.Equal(4, container.ArrangeCount);
        Assert.Equal(3, child.MeasureCount);
        Assert.Equal(4, child.ArrangeCount);

        // Adding another child invalidates parent layout
        var sibling = new CountingElement(60f, 20f);
        container.AddChild(sibling);
        Assert.True(container.IsMeasureDirty);

        container.Measure(constraint);
        container.Arrange(slot);

        Assert.Equal(4, container.MeasureCount);
        Assert.Equal(5, container.ArrangeCount);
        Assert.Equal(1, sibling.MeasureCount);
        Assert.Equal(1, sibling.ArrangeCount);
    }

    // -------------------------------------------------------------------------
    // 2. MacTextMetrics CJK Wrapping & CustomMeasurer Delegation
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTextMetrics_WrapsCjkCharactersAndDelegatesToCustomMeasurer()
    {
        IMacTextMeasurer? previous = MacTextMetrics.CustomMeasurer;
        try
        {
            MacTextMetrics.CustomMeasurer = null;

            MacTextStyle style = MacTheme.Light().Typography.GetStyle(MacTypographyRole.Body) with
            {
                FontSize = 13f,
                LineHeight = 18f,
                WordWrap = true
            };

            string cjkParagraph = "这是一个用于验证无空格中文段落自动换行的测试文本内容";
            MacSize singleLine = MacTextMetrics.Measure(cjkParagraph, style, float.PositiveInfinity);
            MacSize wrapped = MacTextMetrics.Measure(cjkParagraph, style, maxWidth: 80f);

            Assert.True(singleLine.Width > 200f);
            Assert.Equal(18f, singleLine.Height, precision: 2);
            Assert.True(wrapped.Width <= 82f);
            Assert.True(wrapped.Height >= 18f * 4f, $"Expected wrapped CJK text to span >= 4 lines, got height {wrapped.Height}.");

            // CustomMeasurer delegation across all 4 measurement methods (sentinel-scoped for parallel test safety)
            const string probe = "__DelegationProbe__";
            var fake = new FakeTextMeasurer(probe, previous);
            MacTextMetrics.CustomMeasurer = fake;

            Assert.Equal(probe.Length * 11f, MacTextMetrics.MeasureSingleLineWidth(probe, style), precision: 2);
            Assert.Equal(33f, MacTextMetrics.MeasurePrefixWidth(probe, 3, style), precision: 2);
            Assert.Equal(2, MacTextMetrics.HitTestCaretIndex(probe, 25f, style));
            MacSize delegated = MacTextMetrics.Measure(probe, style, 100f);
            Assert.Equal(probe.Length * 11f, delegated.Width, precision: 2);
            Assert.Equal(22f, delegated.Height, precision: 2);

            Assert.Equal(1, fake.SingleLineCalls);
            Assert.Equal(1, fake.PrefixCalls);
            Assert.Equal(1, fake.HitTestCalls);
            Assert.Equal(1, fake.MeasureCalls);
        }
        finally
        {
            MacTextMetrics.CustomMeasurer = previous;
        }
    }

    // -------------------------------------------------------------------------
    // 3. MacWindowRoot On-Demand Render, Animation Tracking & Platform IME Sync
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWindowRoot_HasPendingRenderTracksDirtyAnimationsAndPlatformImeRouting()
    {
        var content = new CountingElement(200f, 100f);
        var root = new MacWindowRoot(MacTheme.Light()) { Content = content };
        var window = new MockPlatformWindow();
        root.AttachPlatformWindow(window);

        Assert.NotNull(window.HasPendingRenderCallback);
        Assert.True(root.HasPendingRender);
        Assert.True(window.HasPendingRenderCallback!());

        var canvas = new RecordingCanvas();
        var viewport = new MacSize(640f, 400f);

        root.RenderToCanvas(canvas, viewport);
        Assert.False(root.HasPendingRender);
        Assert.False(window.HasPendingRenderCallback!());
        Assert.Equal(1, content.MeasureCount);
        Assert.Equal(1, content.ArrangeCount);

        // Second render at identical viewport skips Measure & Arrange
        canvas.Reset();
        root.RenderToCanvas(canvas, viewport);
        Assert.Equal(1, content.MeasureCount);
        Assert.Equal(1, content.ArrangeCount);
        Assert.False(root.HasPendingRender);

        // Visual invalidation flips HasPendingRender back to true until rendered
        root.InvalidateVisual();
        Assert.True(root.HasPendingRender);
        root.RenderToCanvas(canvas, viewport);
        Assert.False(root.HasPendingRender);

        // Active element animation keeps HasPendingRender true
        content.Animating = true;
        Assert.True(root.HasPendingRender);
        content.Animating = false;
        Assert.False(root.HasPendingRender);

        // Active AnimationClock callback keeps HasPendingRender true until completed
        bool keepRunning = true;
        root.AnimationClock.Register(_ => keepRunning);
        Assert.True(root.HasPendingRender);
        keepRunning = false;
        root.StepAnimations(0.016);
        Assert.False(root.HasPendingRender);

        // IME routing and caret sync via attached IPlatformWindow
        var field = new MacTextField("Type here");
        root.Content = field;
        root.RenderToCanvas(canvas, viewport);
        root.FocusManager.SetFocus(field);
        Assert.True(root.HasPendingRender); // focused text field blinks caret
        Assert.True(window.ImeCaretRectCalls >= 1);
        Assert.False(window.LastImeCaretRect.IsEmpty);
        Assert.True(field.Bounds.Contains(window.LastImeCaretRect.Location));

        window.RaiseImeComposition(new MacImeCompositionEventArgs("zhongwen", cursorIndex: 4, isActive: true, isCommitted: false));
        Assert.True(field.IsImeComposing);
        Assert.Equal("zhongwen", field.ImeCompositionText);

        window.RaiseImeComposition(new MacImeCompositionEventArgs("中文", cursorIndex: 2, isActive: false, isCommitted: true));
        Assert.False(field.IsImeComposing);
        Assert.Equal("中文", field.Text);
    }

    // -------------------------------------------------------------------------
    // 4. MacTextField & MacTextArea IME Pre-Edit, Commit, Cancel & Caret Rect
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTextField_SupportsImePreEditRenderCommitCancelAndCaretRect()
    {
        var field = new MacTextField("Placeholder");
        var root = new MacWindowRoot(MacTheme.Light()) { Content = field };
        root.Measure(new MacSize(400f, 120f));
        root.Arrange(new MacRect(0f, 0f, 400f, 120f));

        Assert.False(field.HasActiveAnimation);
        Assert.Null(field.GetImeCaretRect());

        root.FocusManager.SetFocus(field);
        Assert.True(field.HasActiveAnimation);

        MacRect? initialCaret = field.GetImeCaretRect();
        Assert.True(initialCaret.HasValue);
        Assert.False(initialCaret!.Value.IsEmpty);

        // Pre-edit state does not mutate committed Text yet
        var preEdit = new MacImeCompositionEventArgs("nihao", cursorIndex: 3, isActive: true, isCommitted: false);
        field.OnImeComposition(preEdit);
        Assert.True(preEdit.Handled);
        Assert.True(field.IsImeComposing);
        Assert.Equal("nihao", field.ImeCompositionText);
        Assert.Equal(string.Empty, field.Text);

        MacRect? composingCaret = field.GetImeCaretRect();
        Assert.True(composingCaret.HasValue);
        Assert.True(composingCaret!.Value.X > initialCaret.Value.X);

        var canvas = new RecordingCanvas();
        field.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "nihao");
        Assert.True(canvas.CountCommands("DrawLine") >= 2); // IME underline + caret

        // Cancel clears pre-edit without mutating Text
        var cancel = new MacImeCompositionEventArgs(string.Empty, cursorIndex: 0, isActive: false, isCommitted: false);
        field.OnImeComposition(cancel);
        Assert.False(field.IsImeComposing);
        Assert.Equal(string.Empty, field.ImeCompositionText);
        Assert.Equal(string.Empty, field.Text);

        // Commit inserts finalized CJK text cleanly
        field.OnImeComposition(new MacImeCompositionEventArgs("ni", cursorIndex: 2, isActive: true, isCommitted: false));
        var commit = new MacImeCompositionEventArgs("你好", cursorIndex: 2, isActive: false, isCommitted: true);
        field.OnImeComposition(commit);
        Assert.True(commit.Handled);
        Assert.False(field.IsImeComposing);
        Assert.Equal("你好", field.Text);
        Assert.Equal(2, field.CaretIndex);
    }

    [Fact]
    public void MacTextArea_SupportsImePreEditRenderCommitCancelAndMultiLineCaretRect()
    {
        var area = new MacTextArea("Write...") { Text = "Line 1\nLine 2" };
        var root = new MacWindowRoot(MacTheme.Dark()) { Content = area };
        root.Measure(new MacSize(400f, 220f));
        root.Arrange(new MacRect(0f, 0f, 400f, 220f));

        Assert.False(area.HasActiveAnimation);
        Assert.Null(area.GetImeCaretRect());

        root.FocusManager.SetFocus(area);
        Assert.True(area.HasActiveAnimation);

        area.CaretIndex = 0;
        MacRect? line1Caret = area.GetImeCaretRect();
        Assert.True(line1Caret.HasValue);

        area.CaretIndex = area.Text.Length;
        MacRect? line2Caret = area.GetImeCaretRect();
        Assert.True(line2Caret.HasValue);
        Assert.True(line2Caret!.Value.Y > line1Caret!.Value.Y);

        // Pre-edit inline composition on line 2
        var preEdit = new MacImeCompositionEventArgs("ceshi", cursorIndex: 2, isActive: true, isCommitted: false);
        area.OnImeComposition(preEdit);
        Assert.True(preEdit.Handled);
        Assert.True(area.IsImeComposing);
        Assert.Equal("Line 1\nLine 2", area.Text);

        var canvas = new RecordingCanvas();
        area.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Line 2ceshi");
        Assert.True(canvas.CountCommands("DrawLine") >= 2); // IME underline + caret

        // Cancel composition
        area.OnImeComposition(new MacImeCompositionEventArgs(string.Empty, 0, isActive: false, isCommitted: false));
        Assert.False(area.IsImeComposing);
        Assert.Equal("Line 1\nLine 2", area.Text);

        // Commit composition
        var commit = new MacImeCompositionEventArgs("测试", 2, isActive: false, isCommitted: true);
        area.OnImeComposition(commit);
        Assert.True(commit.Handled);
        Assert.False(area.IsImeComposing);
        Assert.Equal("Line 1\nLine 2测试", area.Text);

        // Read-only disables active blinking animation and IME caret reporting
        area.IsReadOnly = true;
        Assert.False(area.HasActiveAnimation);
        Assert.Null(area.GetImeCaretRect());
    }

    // -------------------------------------------------------------------------
    // 5. Bidirectional MacScrollBar & MacScrollViewer Smooth Scrolling
    // -------------------------------------------------------------------------

    [Fact]
    public void MacScrollBar_HorizontalOrientation_SupportsDraggingTrackJumpClampingAndFadeIdle()
    {
        var bar = new MacScrollBar
        {
            Orientation = MacOrientation.Horizontal,
            ViewportSize = 200f,
            ExtentSize = 1000f,
            AutoHide = true
        };

        Assert.Equal(MacOrientation.Horizontal, bar.Orientation);
        Assert.Equal(10f, bar.Height);
        Assert.Null(bar.Width);
        Assert.Equal(800f, bar.MaxOffset, precision: 2);

        MacSize measured = bar.Measure(new MacSize(240f, 80f));
        Assert.Equal(240f, measured.Width, precision: 2);
        Assert.Equal(10f, measured.Height, precision: 2);

        bar.Arrange(new MacRect(0f, 0f, 200f, 10f));

        var canvas = new RecordingCanvas();
        bar.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        Assert.True(canvas.HasCommand("DrawRoundRect"));

        // Click near right end of horizontal track jumps offset rightward
        bar.OnPointerPressed(new MacPointerEventArgs(new MacPoint(180f, 5f), MacPointerButton.Left));
        Assert.True(bar.IsDragging);
        // Stationary drag after visibility snaps to 1f should not spin continuous 120fps frames
        Assert.False(bar.HasActiveAnimation);
        Assert.True(bar.Offset > 400f);

        // Drag far right clamps cleanly to MaxOffset
        bar.OnPointerMoved(new MacPointerEventArgs(new MacPoint(400f, 5f), MacPointerButton.Left));
        Assert.Equal(800f, bar.Offset, precision: 2);

        // Drag far left clamps cleanly to 0
        bar.OnPointerMoved(new MacPointerEventArgs(new MacPoint(-200f, 5f), MacPointerButton.Left));
        Assert.Equal(0f, bar.Offset, precision: 2);

        bar.OnPointerReleased(new MacPointerEventArgs(new MacPoint(10f, 5f), MacPointerButton.Left));
        Assert.False(bar.IsDragging);

        // Idle ticks fade overlay down and clear HasActiveAnimation
        for (int i = 0; i < 60; i++)
            bar.OnAnimationTick(0.05);

        Assert.False(bar.HasActiveAnimation);
    }

    [Fact]
    public void MacScrollViewer_BidirectionalScrollCornerClearanceAndSmoothDampingConvergeCleanly()
    {
        var bigContent = new CountingElement(1000f, 800f);
        var scroller = new MacScrollViewer
        {
            Content = bigContent,
            HorizontalScrollEnabled = true,
            VerticalScrollEnabled = true,
            SmoothScrolling = true
        };

        Assert.True(scroller.ShowHorizontalScrollBar);

        scroller.Measure(new MacSize(300f, 200f));
        scroller.Arrange(new MacRect(0f, 0f, 300f, 200f));

        Assert.Equal(700f, scroller.MaxScrollOffsetX, precision: 2);
        Assert.Equal(600f, scroller.MaxScrollOffsetY, precision: 2);
        Assert.True(scroller.ScrollBar.IsVisible);
        Assert.True(scroller.HorizontalScrollBar.IsVisible);
        Assert.Equal(MacOrientation.Horizontal, scroller.HorizontalScrollBar.Orientation);

        // Corner clearance guarantees vertical and horizontal scrollbars do not overlap
        Assert.False(scroller.ScrollBar.Bounds.IntersectsWith(scroller.HorizontalScrollBar.Bounds));
        Assert.True(scroller.ScrollBar.Bounds.Bottom < scroller.Bounds.Bottom - 10f);
        Assert.True(scroller.HorizontalScrollBar.Bounds.Right < scroller.Bounds.Right - 10f);

        // Smooth wheel scrolling animates toward target offsets across animation ticks
        var wheelEvent = new MacScrollEventArgs(new MacPoint(120f, 100f), deltaX: -2f, deltaY: -3f);
        scroller.OnScrollWheel(wheelEvent);
        Assert.True(wheelEvent.Handled);
        Assert.True(scroller.HasActiveAnimation);
        Assert.True(scroller.ScrollOffsetX < 80f);
        Assert.True(scroller.ScrollOffsetY < 120f);

        float prevX = scroller.ScrollOffsetX;
        float prevY = scroller.ScrollOffsetY;
        for (int i = 0; i < 60; i++)
        {
            scroller.OnAnimationTick(1.0 / 60.0);
            Assert.True(scroller.ScrollOffsetX >= prevX);
            Assert.True(scroller.ScrollOffsetY >= prevY);
            prevX = scroller.ScrollOffsetX;
            prevY = scroller.ScrollOffsetY;
        }

        Assert.Equal(80f, scroller.ScrollOffsetX, precision: 1);
        Assert.Equal(120f, scroller.ScrollOffsetY, precision: 1);
        Assert.False(scroller.HasActiveAnimation);
        Assert.Equal(-80f, bigContent.GetTransformedBounds().X, precision: 1);
        Assert.Equal(-120f, bigContent.GetTransformedBounds().Y, precision: 1);

        // Shift + vertical wheel routes to horizontal scroll when HorizontalScrollEnabled
        var shiftWheel = new MacScrollEventArgs(new MacPoint(120f, 100f), deltaX: 0f, deltaY: -2f, MacKeyModifiers.Shift);
        scroller.OnScrollWheel(shiftWheel);
        Assert.True(shiftWheel.Handled);
        Assert.True(scroller.HasActiveAnimation);

        for (int i = 0; i < 60; i++)
            scroller.OnAnimationTick(1.0 / 60.0);

        Assert.Equal(160f, scroller.ScrollOffsetX, precision: 1);
        Assert.Equal(120f, scroller.ScrollOffsetY, precision: 1);
        Assert.False(scroller.HasActiveAnimation);

        // Direct ScrollTo(x, y) snaps immediately and renders cleanly
        scroller.ScrollTo(250f, 300f);
        Assert.Equal(250f, scroller.ScrollOffsetX, precision: 2);
        Assert.Equal(300f, scroller.ScrollOffsetY, precision: 2);
        Assert.False(scroller.HasActiveAnimation);

        var canvas = new RecordingCanvas();
        scroller.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
    }

    [Fact]
    public void MacWindowRoot_OpaqueWindowFillsCornersWithoutBlackGap_WhileTransparentWindowClipsSquircle()
    {
        var theme = MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue);
        var size = new MacSize(240f, 160f);

        // 1. Opaque native window (e.g., Windows 11 DWM DWMWCP_ROUND): must fill top-left pixel with WindowBackground (no black crescent).
        var opaqueWindow = new MockPlatformWindow { SupportsPerPixelTransparency = false };
        var opaqueRoot = new MacWindowRoot(theme);
        opaqueRoot.AttachPlatformWindow(opaqueWindow);

        var opaqueRec = new RecordingCanvas();
        opaqueRoot.RenderToCanvas(opaqueRec, size);
        Assert.Equal(0, opaqueRec.SaveDepth);
        Assert.True(opaqueRec.Records.Count > 0);
        Assert.Equal("Clear", opaqueRec.Records[0].Command);
        Assert.Equal(theme.WindowBackground, opaqueRec.Records[0].Color);

        using (SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(240, 160))
        using (SkiaMacCanvas skiaCanvas = host.CreateCanvas())
        {
            opaqueRoot.RenderToCanvas(skiaCanvas, size);
            host.Flush();
            byte[] bgra = host.CopyPixelsBgra();
            // Pixel (0, 0) in BGRA8888 must be fully opaque and light (never black 0,0,0)
            Assert.Equal(255, bgra[3]);
            Assert.True(bgra[0] > 200 && bgra[1] > 200 && bgra[2] > 200,
                $"Expected light WindowBackground at (0,0), got BGRA=({bgra[0]},{bgra[1]},{bgra[2]},{bgra[3]}).");
        }

        // 2. Per-pixel transparent window / offscreen PNG snapshot: preserves transparent Squircle corners.
        var transparentRoot = new MacWindowRoot(theme);
        var transRec = new RecordingCanvas();
        transparentRoot.RenderToCanvas(transRec, size);
        Assert.Equal("Clear", transRec.Records[0].Command);
        Assert.Equal(MacColor.Transparent, transRec.Records[0].Color);

        using (SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(240, 160))
        using (SkiaMacCanvas skiaCanvas = host.CreateCanvas())
        {
            transparentRoot.RenderToCanvas(skiaCanvas, size);
            host.Flush();
            byte[] bgra = host.CopyPixelsBgra();
            // Corner pixel (0, 0) outside Squircle clip remains fully transparent
            Assert.Equal(0, bgra[3]);
        }
    }

    [Fact]
    public void SkiaTextRenderingModes_RenderCrisplyAcrossHiDpiScalesAndFractionalTranslations()
    {
        MacTextRenderingMode previous = MacTextMetrics.TextRenderingMode;
        try
        {
            MacTextRenderingMode[] modes =
            {
                MacTextRenderingMode.Auto,
                MacTextRenderingMode.ClearTypeGridFit,
                MacTextRenderingMode.AntiAliasGridFit,
                MacTextRenderingMode.SmoothAntiAlias
            };

            float[] scales = { 1.0f, 1.25f, 1.5f, 2.0f };
            var style = new MacTextStyle(
                FontFamily: "SF Pro Text",
                FontSize: 13f,
                Weight: MacFontWeight.Regular,
                Color: MacColor.Black,
                Alignment: MacTextAlignment.Start,
                VerticalAlignment: MacVerticalAlignment.Center);

            for (int m = 0; m < modes.Length; m++)
            {
                MacTextMetrics.TextRenderingMode = modes[m];
                for (int s = 0; s < scales.Length; s++)
                {
                    float dpi = scales[s];
                    int pxW = (int)Math.Ceiling(260f * dpi);
                    int pxH = (int)Math.Ceiling(48f * dpi);

                    using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(pxW, pxH);
                    using SkiaMacCanvas canvas = host.CreateCanvas();
                    canvas.Clear(MacColor.White);
                    canvas.Save();
                    canvas.Scale(dpi, dpi);
                    canvas.Translate(0.37f, 0.41f);
                    canvas.DrawText("高分屏清晰文字 ClearType 125%", new MacRect(6f, 4f, 240f, 32f), style);
                    canvas.Restore();
                    host.Flush();

                    byte[] bgra = host.CopyPixelsBgra();
                    bool hasInk = false;
                    for (int i = 0; i < bgra.Length; i += 4)
                    {
                        if (bgra[i] < 220 || bgra[i + 1] < 220 || bgra[i + 2] < 220)
                        {
                            hasInk = true;
                            break;
                        }
                    }

                    Assert.True(hasInk, $"Expected rendered text ink for mode={modes[m]} at dpi={dpi}.");
                }
            }
        }
        finally
        {
            MacTextMetrics.TextRenderingMode = previous;
        }
    }
}
