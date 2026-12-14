using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using Xunit;

namespace MacUI.Sharp.Tests.Layout;

public sealed class LayoutAndHitTestTests
{
    private sealed class TestBox : MacElement
    {
        public int EnteredCount { get; private set; }
        public int ExitedCount { get; private set; }
        public int PressedCount { get; private set; }
        public int MovedCount { get; private set; }
        public int ReleasedCount { get; private set; }
        public bool HandlePress { get; set; } = true;

        public TestBox(float width, float height)
        {
            Width = width;
            Height = height;
        }

        public override void OnPointerEntered(MacPointerEventArgs e) => EnteredCount++;
        public override void OnPointerExited(MacPointerEventArgs e) => ExitedCount++;
        public override void OnPointerMoved(MacPointerEventArgs e) => MovedCount++;

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            PressedCount++;
            if (HandlePress)
                e.Handled = true;
        }

        public override void OnPointerReleased(MacPointerEventArgs e) => ReleasedCount++;
    }

    [Fact]
    public void MacStackPanel_VerticalAndHorizontal_AppliesSpacingAndAlignment()
    {
        var vertical = new MacStackPanel(MacOrientation.Vertical, spacing: 10f)
        {
            Padding = new MacThickness(8f),
            HorizontalChildAlignment = MacHorizontalAlignment.Start
        };

        var a = new TestBox(100f, 30f);
        var b = new TestBox(140f, 40f);
        var c = new TestBox(80f, 20f);
        vertical.AddRange(a, b, c);

        MacSize measuredV = vertical.Measure(new MacSize(400f, 400f));
        // Width: max(100,140,80) + 16 = 156; Height: 30 + 10 + 40 + 10 + 20 + 16 = 126
        Assert.Equal(156f, measuredV.Width, precision: 2);
        Assert.Equal(126f, measuredV.Height, precision: 2);

        vertical.Arrange(new MacRect(0f, 0f, 300f, 200f));
        Assert.Equal(8f, a.Bounds.Y, precision: 2);
        Assert.Equal(48f, b.Bounds.Y, precision: 2); // 8 + 30 + 10
        Assert.Equal(98f, c.Bounds.Y, precision: 2); // 48 + 40 + 10

        var horizontal = new MacStackPanel(MacOrientation.Horizontal, spacing: 12f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        };
        var h1 = new TestBox(50f, 20f);
        var h2 = new TestBox(70f, 40f);
        horizontal.AddRange(h1, h2);

        MacSize measuredH = horizontal.Measure(new MacSize(400f, 100f));
        Assert.Equal(132f, measuredH.Width, precision: 2); // 50 + 12 + 70
        Assert.Equal(40f, measuredH.Height, precision: 2);

        horizontal.Arrange(new MacRect(10f, 20f, 200f, 60f));
        Assert.Equal(10f, h1.Bounds.X, precision: 2);
        Assert.Equal(40f, h1.Bounds.Y, precision: 2); // centered in [20, 80] for height 20
        Assert.Equal(72f, h2.Bounds.X, precision: 2); // 10 + 50 + 12
        Assert.Equal(30f, h2.Bounds.Y, precision: 2); // centered in [20, 80] for height 40
    }

    [Fact]
    public void MacGrid_PixelsAutoStarAndSpans_ComputesExactCells()
    {
        var grid = new MacGrid
        {
            ColumnSpacing = 10f,
            RowSpacing = 8f
        };

        grid.Columns.Add(MacGridLength.Pixels(100f));
        grid.Columns.Add(MacGridLength.Auto);
        grid.Columns.Add(MacGridLength.Star(1f));
        grid.Columns.Add(MacGridLength.Star(2f));

        grid.Rows.Add(MacGridLength.Pixels(40f));
        grid.Rows.Add(MacGridLength.Auto);
        grid.Rows.Add(MacGridLength.Star(1f));

        var fixedCell = new TestBox(80f, 30f);
        var autoCell = new TestBox(60f, 50f);
        var starOne = new TestBox(10f, 10f) { Width = null, Height = null };
        var starTwo = new TestBox(10f, 10f) { Width = null, Height = null };
        var spanned = new TestBox(10f, 10f) { Width = null, Height = null };

        grid.Add(fixedCell, row: 0, col: 0);
        grid.Add(autoCell, row: 1, col: 1);
        grid.Add(starOne, row: 0, col: 2);
        grid.Add(starTwo, row: 0, col: 3);
        grid.Add(spanned, row: 1, col: 2, rowSpan: 2, colSpan: 2);

        // Total width = 490 -> spacing = 30, fixed = 100, auto = 60 => remaining = 300 => 1*=100, 2*=200
        // Total height = 206 -> spacing = 16, fixed = 40, auto = 50 => remaining = 100 => 1*=100
        grid.Measure(new MacSize(490f, 206f));
        grid.Arrange(new MacRect(0f, 0f, 490f, 206f));

        Assert.Equal(0f, fixedCell.Bounds.X, precision: 2);
        Assert.Equal(110f, autoCell.Bounds.X, precision: 2);
        Assert.Equal(48f, autoCell.Bounds.Y, precision: 2);

        Assert.Equal(180f, starOne.Bounds.X, precision: 2);
        Assert.Equal(100f, starOne.Bounds.Width, precision: 2);

        Assert.Equal(290f, starTwo.Bounds.X, precision: 2);
        Assert.Equal(200f, starTwo.Bounds.Width, precision: 2);

        // Spanned covers col 2 + spacing + col 3 = 100 + 10 + 200 = 310
        // and row 1 + spacing + row 2 = 50 + 8 + 100 = 158
        Assert.Equal(180f, spanned.Bounds.X, precision: 2);
        Assert.Equal(48f, spanned.Bounds.Y, precision: 2);
        Assert.Equal(310f, spanned.Bounds.Width, precision: 2);
        Assert.Equal(158f, spanned.Bounds.Height, precision: 2);
    }

    [Fact]
    public void MacDockPanel_DocksEdgesAndFillsRemainingCenter()
    {
        var dock = new MacDockPanel { LastChildFill = true };
        var topBar = new TestBox(100f, 52f) { Width = null };
        var sidebar = new TestBox(220f, 100f) { Height = null };
        var statusBar = new TestBox(100f, 24f) { Width = null };
        var content = new TestBox(10f, 10f) { Width = null, Height = null };

        dock.Add(topBar, MacDock.Top);
        dock.Add(sidebar, MacDock.Left);
        dock.Add(statusBar, MacDock.Bottom);
        dock.Add(content, MacDock.Right); // LastChildFill fills remaining center

        dock.Measure(new MacSize(1000f, 700f));
        dock.Arrange(new MacRect(0f, 0f, 1000f, 700f));

        Assert.Equal(new MacRect(0f, 0f, 1000f, 52f), topBar.Bounds);
        Assert.Equal(new MacRect(0f, 52f, 220f, 648f), sidebar.Bounds);
        Assert.Equal(new MacRect(220f, 676f, 780f, 24f), statusBar.Bounds);
        Assert.Equal(new MacRect(220f, 52f, 780f, 624f), content.Bounds);
    }

    [Fact]
    public void MacResizablePane_ClampsMinAndMaxWidth_DuringPropertyAndDrag()
    {
        var side = new TestBox(10f, 10f) { Width = null, Height = null };
        var main = new TestBox(10f, 10f) { Width = null, Height = null };

        var pane = new MacResizablePane
        {
            SidePane = side,
            MainContent = main,
            MinPaneWidth = 180f,
            MaxPaneWidth = 360f,
            PaneWidth = 240f
        };

        float lastWidth = 0f;
        pane.PaneWidthChanged += w => lastWidth = w;

        pane.Measure(new MacSize(900f, 600f));
        pane.Arrange(new MacRect(0f, 0f, 900f, 600f));

        Assert.Equal(240f, side.Bounds.Width, precision: 2);
        Assert.Equal(241f, main.Bounds.X, precision: 2);

        // Programmatic clamping
        pane.PaneWidth = 50f;
        Assert.Equal(180f, pane.PaneWidth, precision: 2);
        Assert.Equal(180f, lastWidth, precision: 2);

        pane.PaneWidth = 800f;
        Assert.Equal(360f, pane.PaneWidth, precision: 2);

        // Pointer drag on splitter
        var router = new PointerRouter();
        pane.PaneWidth = 240f;
        router.RouteMove(pane, new MacPointerEventArgs(new MacPoint(240f, 200f)));
        Assert.Equal(MacCursorType.ResizeHorizontal, router.CurrentCursor);

        router.RoutePress(pane, new MacPointerEventArgs(new MacPoint(240f, 200f), MacPointerButton.Left));
        router.RouteMove(pane, new MacPointerEventArgs(new MacPoint(500f, 200f), MacPointerButton.Left));
        Assert.Equal(360f, pane.PaneWidth, precision: 2);

        router.RouteMove(pane, new MacPointerEventArgs(new MacPoint(10f, 200f), MacPointerButton.Left));
        Assert.Equal(180f, pane.PaneWidth, precision: 2);

        router.RouteRelease(pane, new MacPointerEventArgs(new MacPoint(10f, 200f), MacPointerButton.Left));
    }

    [Fact]
    public void MacScrollViewer_ClampsWheelScrollingWithinContentExtent()
    {
        var tallContent = new TestBox(300f, 1000f);
        var scroller = new MacScrollViewer { Content = tallContent };

        float observedOffset = -1f;
        scroller.Scrolled += y => observedOffset = y;

        scroller.Measure(new MacSize(320f, 250f));
        scroller.Arrange(new MacRect(0f, 0f, 320f, 250f));

        Assert.Equal(750f, scroller.MaxScrollOffsetY, precision: 2);
        Assert.Equal(0f, scroller.ScrollOffsetY, precision: 2);
        Assert.True(scroller.ScrollBar.CanScroll);

        // Scroll down (negative DeltaY pushes offset downward)
        var router = new PointerRouter();
        var wheelDown = new MacScrollEventArgs(new MacPoint(100f, 100f), deltaX: 0f, deltaY: -3f);
        router.RouteScroll(scroller, wheelDown);
        Assert.True(wheelDown.Handled);
        Assert.Equal(120f, scroller.ScrollOffsetY, precision: 2);
        Assert.Equal(120f, observedOffset, precision: 2);
        Assert.Equal(0f, tallContent.Bounds.Y, precision: 2);
        Assert.Equal(-120f, tallContent.GetTransformedBounds().Y, precision: 2);

        // Overshoot bottom clamps to MaxScrollOffsetY
        scroller.ScrollTo(5000f);
        Assert.Equal(750f, scroller.ScrollOffsetY, precision: 2);

        // Overshoot top clamps to 0
        var wheelUp = new MacScrollEventArgs(new MacPoint(100f, 100f), deltaX: 0f, deltaY: 50f);
        router.RouteScroll(scroller, wheelUp);
        Assert.Equal(0f, scroller.ScrollOffsetY, precision: 2);
    }

    [Fact]
    public void PointerRouter_TracksHoverCaptureAndCursorPropagation()
    {
        var root = new MacStackPanel(MacOrientation.Horizontal, spacing: 20f);
        var handBox = new TestBox(100f, 50f) { Cursor = MacCursorType.Hand };
        var beamBox = new TestBox(100f, 50f) { Cursor = MacCursorType.IBeam };
        root.AddRange(handBox, beamBox);

        root.Measure(new MacSize(300f, 100f));
        root.Arrange(new MacRect(0f, 0f, 300f, 100f));

        var router = new PointerRouter();
        var cursorHistory = new List<MacCursorType>();
        router.CursorChanged += c => cursorHistory.Add(c);

        // Hover handBox
        router.RouteMove(root, new MacPointerEventArgs(new MacPoint(40f, 25f)));
        Assert.Same(handBox, router.HoveredElement);
        Assert.True(handBox.IsHovered);
        Assert.Equal(1, handBox.EnteredCount);
        Assert.Equal(MacCursorType.Hand, router.CurrentCursor);

        // Press & capture handBox, then drag over beamBox: capture retains handBox!
        router.RoutePress(root, new MacPointerEventArgs(new MacPoint(40f, 25f), MacPointerButton.Left));
        Assert.Same(handBox, router.CapturedElement);
        Assert.True(handBox.IsPressed);

        router.RouteMove(root, new MacPointerEventArgs(new MacPoint(150f, 25f), MacPointerButton.Left));
        Assert.Same(handBox, router.CapturedElement);
        Assert.Equal(MacCursorType.Hand, router.CurrentCursor);
        Assert.Equal(0, beamBox.MovedCount);
        Assert.True(handBox.MovedCount >= 1);

        // Release over beamBox: capture clears, hover switches to beamBox and cursor to IBeam
        router.RouteRelease(root, new MacPointerEventArgs(new MacPoint(150f, 25f), MacPointerButton.Left));
        Assert.Null(router.CapturedElement);
        Assert.False(handBox.IsPressed);
        Assert.False(handBox.IsHovered);
        Assert.Equal(1, handBox.ExitedCount);
        Assert.True(beamBox.IsHovered);
        Assert.Equal(MacCursorType.IBeam, router.CurrentCursor);
        Assert.Contains(MacCursorType.Hand, cursorHistory);
        Assert.Contains(MacCursorType.IBeam, cursorHistory);

        // Window exit clears hover and resets cursor
        router.RouteExit(root);
        Assert.Null(router.HoveredElement);
        Assert.False(beamBox.IsHovered);
        Assert.Equal(MacCursorType.Arrow, router.CurrentCursor);
    }

    [Fact]
    public void FocusManager_CyclesTabAndShiftTab_SkippingDisabledAndHiddenElements()
    {
        var root = new MacStackPanel(MacOrientation.Vertical);
        var first = new TestBox(80f, 24f) { IsFocusable = true };
        var disabled = new TestBox(80f, 24f) { IsFocusable = true, IsEnabled = false };
        var hidden = new TestBox(80f, 24f) { IsFocusable = true, IsVisible = false };
        var nonFocusable = new TestBox(80f, 24f) { IsFocusable = false };
        var second = new TestBox(80f, 24f) { IsFocusable = true };
        var third = new TestBox(80f, 24f) { IsFocusable = true };

        root.AddRange(first, disabled, hidden, nonFocusable, second, third);

        var focus = new FocusManager();
        int changeCount = 0;
        focus.FocusChanged += (_, _) => changeCount++;

        Assert.False(focus.SetFocus(disabled));
        Assert.False(focus.SetFocus(hidden));
        Assert.False(focus.SetFocus(nonFocusable));
        Assert.Null(focus.FocusedElement);

        Assert.Same(first, focus.FocusNext(root));
        Assert.True(first.IsFocused);

        Assert.Same(second, focus.FocusNext(root));
        Assert.False(first.IsFocused);
        Assert.True(second.IsFocused);

        Assert.Same(third, focus.FocusNext(root));
        Assert.Same(first, focus.FocusNext(root)); // wraps around

        // Shift+Tab cycles backward
        Assert.Same(third, focus.FocusPrevious(root));
        Assert.Same(second, focus.FocusPrevious(root));

        focus.ClearFocus();
        Assert.Null(focus.FocusedElement);
        Assert.False(second.IsFocused);
        Assert.True(changeCount >= 7);
    }
}
