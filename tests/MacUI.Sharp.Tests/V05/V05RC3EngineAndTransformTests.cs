using System.Windows.Input;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.V05;

/// <summary>
/// Comprehensive V0.5-RC3 regression test suite verifying unified 2D coordinate transforms
/// (<c>PointFromWindow</c>, <c>PointToWindow</c>, <c>GetTransformedBounds</c>, and <c>HitTestCore</c>),
/// <see cref="MacViewbox"/> scaled pointer routing, zero-rearrange canvas-translated
/// <see cref="MacScrollViewer"/> scrolling and off-screen dirty-rect clipping, visual-tree cycle
/// protection and detach parent readability, <see cref="MacWindowRoot.DetachPlatformWindow"/>
/// lifecycle/binding cleanup, <see cref="MacWindowRoot.FeedbackOverlay"/> persistence across content
/// swaps, <see cref="MacSplitView"/> pane replacement stability, modal overlay hotkey isolation,
/// accessibility checked/read-only-range semantics, and regional BCP-47 localization preservation.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V05RC3EngineAndTransformTests : IDisposable
{
    public V05RC3EngineAndTransformTests()
    {
        ResetGlobals();
    }

    public void Dispose()
    {
        ResetGlobals();
    }

    private static void ResetGlobals()
    {
        MacMessage.Clear();
        MacUIContext.Clear();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
    }

    // -------------------------------------------------------------------------
    // 1. RenderTransform Pointer Routing & Transformed Bounds
    // -------------------------------------------------------------------------

    [Fact]
    public void RenderTransform_TranslatedAndScaledButton_ReceivesTransformedPointerClick()
    {
        int clickCount = 0;
        var button = new MacPushButton("Transformed")
        {
            Width = 100f,
            Height = 32f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left,
            VerticalAlignment = MacLayoutVerticalAlignment.Top,
            RenderTransform = MacTransform2D.FromTranslation(100f, 50f)
        };
        button.Clicked += () => clickCount++;

        var panel = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            Padding = new MacThickness(16f)
        };
        panel.AddChild(button);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = panel };
        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, new MacSize(600f, 400f));

        // Phase 1: Pure translation (100, 50) shifts hit area away from untransformed bounds.
        MacRect translatedBounds = button.GetTransformedBounds();
        AssertRectApproximately(button.Bounds.Offset(100f, 50f), translatedBounds, tolerance: 0.5f);

        MacPoint untransformedCenter = button.Bounds.Center;
        Assert.NotSame(button, root.HitTest(untransformedCenter));
        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(untransformedCenter, MacPointerButton.Left), root.FocusManager);
        root.PointerRouter.RouteRelease(root, new MacPointerEventArgs(untransformedCenter, MacPointerButton.Left));
        Assert.Equal(0, clickCount);

        MacPoint translatedCenter = translatedBounds.Center;
        Assert.Same(button, root.HitTest(translatedCenter));
        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(translatedCenter, MacPointerButton.Left), root.FocusManager);
        root.PointerRouter.RouteRelease(root, new MacPointerEventArgs(translatedCenter, MacPointerButton.Left));
        Assert.Equal(1, clickCount);

        // Phase 2: Combined translation + 1.5x scale expands clickable area around transformed center.
        button.RenderTransform = new MacTransform2D(
            translateX: 100f,
            translateY: 50f,
            scaleX: 1.5f,
            scaleY: 1.5f);

        MacRect scaledBounds = button.GetTransformedBounds();
        Assert.InRange(Math.Abs(scaledBounds.Width - 150f), 0f, 0.5f);
        Assert.InRange(Math.Abs(scaledBounds.Height - 48f), 0f, 0.5f);

        // 60 DIP right of center is outside the original 50 DIP half-width, but inside the 1.5x scaled 75 DIP half-width.
        var scaledEdgePoint = new MacPoint(scaledBounds.CenterX + 60f, scaledBounds.CenterY);
        Assert.Same(button, root.HitTest(scaledEdgePoint));
        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(scaledEdgePoint, MacPointerButton.Left), root.FocusManager);
        root.PointerRouter.RouteRelease(root, new MacPointerEventArgs(scaledEdgePoint, MacPointerButton.Left));
        Assert.Equal(2, clickCount);
    }

    // -------------------------------------------------------------------------
    // 2. MacViewbox Scaled Pointer Routing
    // -------------------------------------------------------------------------

    [Fact]
    public void MacViewbox_ScaledButton_ReceivesTransformedPointerClick()
    {
        bool clicked = false;
        var button = new MacPushButton("Scaled")
        {
            Width = 100f,
            Height = 40f
        };
        button.Clicked += () => clicked = true;

        var viewbox = new MacViewbox(button, MacImageStretch.Uniform)
        {
            Width = 200f,
            Height = 80f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left,
            VerticalAlignment = MacLayoutVerticalAlignment.Top,
            Margin = new MacThickness(24f)
        };

        var root = new MacWindowRoot(MacTheme.Light()) { Content = viewbox };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(520f, 320f));

        Assert.InRange(Math.Abs(viewbox.ScaleX - 2f), 0f, 0.01f);
        Assert.InRange(Math.Abs(viewbox.ScaleY - 2f), 0f, 0.01f);

        MacPoint scaledCenter = viewbox.Bounds.Center;
        Assert.False(button.Bounds.Contains(scaledCenter));
        AssertRectApproximately(viewbox.Bounds, button.GetTransformedBounds(), tolerance: 0.5f);
        Assert.Same(button, root.HitTest(scaledCenter));

        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(scaledCenter, MacPointerButton.Left), root.FocusManager);
        root.PointerRouter.RouteRelease(root, new MacPointerEventArgs(scaledCenter, MacPointerButton.Left));

        Assert.True(clicked);
    }

    // -------------------------------------------------------------------------
    // 3. HitTestCore Preserves Element RenderTransform on Containers
    // -------------------------------------------------------------------------

    [Fact]
    public void HitTestCore_ContainersWithRenderTransform_StillApplyElementRenderTransform()
    {
        // 3a. MacScrollViewer with RenderTransform translation hits at translated point and misses at untranslated point.
        var scrollButton = new MacPushButton("Inside Scroll")
        {
            Width = 100f,
            Height = 32f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left,
            VerticalAlignment = MacLayoutVerticalAlignment.Top
        };
        var scrollViewer = new MacScrollViewer
        {
            Width = 160f,
            Height = 90f,
            SmoothScrolling = false,
            Content = scrollButton,
            RenderTransform = MacTransform2D.FromTranslation(200f, 110f)
        };
        scrollViewer.Measure(new MacSize(500f, 400f));
        scrollViewer.Arrange(new MacRect(10f, 10f, 160f, 90f));

        MacPoint untranslatedScrollPoint = scrollButton.Bounds.Center;
        MacPoint translatedScrollPoint = untranslatedScrollPoint.Offset(200f, 110f);

        Assert.Null(scrollViewer.HitTest(untranslatedScrollPoint));
        Assert.Same(scrollButton, scrollViewer.HitTest(translatedScrollPoint));

        // 3b. MacTabView with RenderTransform translation hits at translated point and misses at untranslated point.
        var tabButton = new MacPushButton("Inside Tab")
        {
            Width = 100f,
            Height = 32f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left,
            VerticalAlignment = MacLayoutVerticalAlignment.Top
        };
        var tabView = new MacTabView
        {
            Width = 180f,
            Height = 120f,
            RenderTransform = MacTransform2D.FromTranslation(220f, 140f)
        };
        tabView.AddTab("general", "General", tabButton);
        tabView.Measure(new MacSize(600f, 400f));
        tabView.Arrange(new MacRect(10f, 10f, 180f, 120f));

        MacPoint untranslatedTabPoint = tabButton.Bounds.Center;
        MacPoint translatedTabPoint = untranslatedTabPoint.Offset(220f, 140f);

        Assert.Null(tabView.HitTest(untranslatedTabPoint));
        Assert.Same(tabButton, tabView.HitTest(translatedTabPoint));
    }

    // -------------------------------------------------------------------------
    // 4. Visual Tree Ancestor Cycle Protection
    // -------------------------------------------------------------------------

    [Fact]
    public void MacElement_AddChild_ThrowsOnAncestorCycle()
    {
        var grandParent = new MacStackPanel(MacOrientation.Vertical, 4f);
        var parent = new MacStackPanel(MacOrientation.Vertical, 4f);
        var child = new MacStackPanel(MacOrientation.Vertical, 4f);

        grandParent.AddChild(parent);
        parent.AddChild(child);

        Assert.Throws<InvalidOperationException>(() => child.AddChild(parent));
        Assert.Throws<InvalidOperationException>(() => child.AddChild(grandParent));
        Assert.Throws<InvalidOperationException>(() => child.InsertChild(0, parent));

        Assert.Same(grandParent, parent.Parent);
        Assert.Same(parent, child.Parent);
        Assert.Empty(child.Children);
    }

    // -------------------------------------------------------------------------
    // 5. RemoveChild Preserves Parent Readability During OnDetachedFromVisualTree
    // -------------------------------------------------------------------------

    [Fact]
    public void MacElement_RemoveChild_KeepsParentReadableDuringOnDetachedFromVisualTree()
    {
        var parent = new MacStackPanel(MacOrientation.Vertical, 4f);
        var child = new DetachParentProbeElement();
        parent.AddChild(child);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = parent };
        Assert.True(child.IsAttachedToVisualTree);
        Assert.Same(parent, child.Parent);

        bool removed = parent.RemoveChild(child);

        Assert.True(removed);
        Assert.True(child.ParentWasReadableDuringDetach);
        Assert.Same(parent, child.ObservedParentDuringDetach);
        Assert.Same(root, child.ObservedRootDuringDetach);
        Assert.Null(child.Parent);
        Assert.False(child.IsAttachedToVisualTree);
    }

    // -------------------------------------------------------------------------
    // 6. MacWindowRoot.DetachPlatformWindow Detaches Visual Tree & Binding Scope
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWindowRoot_DetachPlatformWindow_DetachesVisualTreeAndDisposesBindingScope()
    {
        var command = new SubscriptionTrackingCommand();
        var button = new MacPushButton("Apply")
        {
            Width = 110f,
            Height = 32f,
            Command = command
        };

        var root = new MacWindowRoot(MacTheme.Light());
        var platformWindow = new TestRC3PlatformWindow();
        root.AttachPlatformWindow(platformWindow);
        root.Content = button;

        var subscription = new TrackingDisposable();
        MacBindingScope scope = MacBindingScope.AttachTo(button).Add(subscription);

        Assert.True(button.IsAttachedToVisualTree);
        Assert.False(scope.IsDisposed);
        Assert.Equal(0, subscription.DisposeCount);
        Assert.Equal(1, command.CanExecuteChangedSubscriberCount);

        root.DetachPlatformWindow();

        Assert.Null(root.AttachedWindow);
        Assert.False(button.IsAttachedToVisualTree);
        Assert.True(scope.IsDisposed);
        Assert.Equal(1, subscription.DisposeCount);
        Assert.Equal(0, command.CanExecuteChangedSubscriberCount);
    }

    // -------------------------------------------------------------------------
    // 7. MacFeedbackHost on FeedbackOverlay Survives Root Content Swap
    // -------------------------------------------------------------------------

    [Fact]
    public void MacFeedbackHost_OnFeedbackOverlay_SurvivesContentSwap()
    {
        MacUIContext.Clear();

        MacWindowRoot root = MacApp.Create()
            .UseTitle("RC3 Feedback Persistence")
            .UseContent(new MacLabel("Page 1"))
            .BuildRoot();

        Assert.NotNull(root.FeedbackOverlay);
        Assert.True(root.FeedbackOverlay!.IsAttachedToVisualTree);

        var page2 = new MacLabel("Page 2");
        root.Content = page2;

        Assert.Same(page2, root.Content);
        Assert.True(page2.IsAttachedToVisualTree);
        Assert.NotNull(root.FeedbackOverlay);
        Assert.True(root.FeedbackOverlay!.IsAttachedToVisualTree);

        Assert.True(MacMessage.Success("Still alive"));
        Assert.NotNull(MacUIContext.ToastManager);
        Assert.Single(MacUIContext.ToastManager!.Items);
        Assert.Equal("Still alive", MacUIContext.ToastManager.Items[0].Message);

        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, new MacSize(640f, 400f));
        Assert.Equal(0, canvas.SaveDepth);
    }

    // -------------------------------------------------------------------------
    // 8. MacScrollViewer Off-Screen Child Invalidation Does Not Force Full Dirty
    // -------------------------------------------------------------------------

    [Fact]
    public void MacScrollViewer_OffScreenChildInvalidation_DoesNotMarkWindowRootFullDirty()
    {
        var onScreenButton = new MacPushButton("Visible Top")
        {
            Width = 100f,
            Height = 32f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };
        var topSpacer = new MacBorder { Height = 1468f };
        var offScreenChild = new MacBorder { Height = 60f };
        var bottomSpacer = new MacBorder { Height = 440f };

        var stack = new MacStackPanel(MacOrientation.Vertical, 0f);
        stack.AddChild(onScreenButton);
        stack.AddChild(topSpacer);
        stack.AddChild(offScreenChild);
        stack.AddChild(bottomSpacer);

        var scrollViewer = new MacScrollViewer
        {
            SmoothScrolling = false,
            Content = stack
        };
        scrollViewer.ScrollBar.AutoHide = false;

        var root = new MacWindowRoot(MacTheme.Light())
        {
            EnablePartialRepaint = true,
            Content = scrollViewer
        };

        var viewport = new MacSize(600f, 400f);
        var canvas = new RecordingCanvas();

        // Render baseline frame to establish layout and clear initial dirty state.
        root.RenderToCanvas(canvas, viewport);
        Assert.False(root.HasPendingRender);
        Assert.True(offScreenChild.GetTransformedBounds().Top > scrollViewer.Bounds.Bottom);

        // Invalidate the off-screen child at Y ~= 1500.
        offScreenChild.InvalidateVisual();

        if (root.HasPendingRender)
        {
            canvas.Reset();
            root.RenderToCanvas(canvas, viewport);
            Assert.True(
                root.LastFrameWasPartialRepaint ||
                !root.LastFrameDirtyRect.HasValue ||
                root.LastFrameDirtyRect.Value.IsEmpty ||
                root.Telemetry.LastDirtyAreaPercent < 50f,
                "Off-screen child invalidation inside MacScrollViewer must not require a full-window repaint.");
        }

        // Combining off-screen invalidation with a small visible button invalidation must still
        // stay a compact partial repaint rather than escalating to a full-window dirty rect.
        offScreenChild.InvalidateVisual();
        onScreenButton.InvalidateVisual();
        canvas.Reset();
        root.RenderToCanvas(canvas, viewport);

        Assert.True(root.LastFrameWasPartialRepaint);
        Assert.True(root.Telemetry.LastDirtyAreaPercent < 25f);
        Assert.Equal(0, canvas.SaveDepth);
    }

    // -------------------------------------------------------------------------
    // 9. MacScrollViewer Scrolled Child Hits Accurately Without Subtree Rearrange
    // -------------------------------------------------------------------------

    [Fact]
    public void MacScrollViewer_ScrolledChild_HitsAccuratelyWithoutSubtreeRearrange()
    {
        bool clicked = false;
        var topSpacer = new MacBorder { Height = 200f, Width = 240f };
        var targetButton = new MacPushButton("Scrolled Target")
        {
            Width = 200f,
            Height = 40f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };
        targetButton.Clicked += () => clicked = true;
        var bottomSpacer = new MacBorder { Height = 300f, Width = 240f };

        var stack = new MacStackPanel(MacOrientation.Vertical, 0f);
        stack.AddChild(topSpacer);
        stack.AddChild(targetButton);
        stack.AddChild(bottomSpacer);

        var scrollViewer = new MacScrollViewer
        {
            Width = 320f,
            Height = 160f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left,
            VerticalAlignment = MacLayoutVerticalAlignment.Top,
            SmoothScrolling = false,
            Content = stack
        };

        var root = new MacWindowRoot(MacTheme.Light()) { Content = scrollViewer };
        var canvas = new RecordingCanvas();
        var viewport = new MacSize(480f, 320f);
        root.RenderToCanvas(canvas, viewport);

        MacRect boundsBeforeScroll = targetButton.Bounds;
        Assert.True(boundsBeforeScroll.Top >= scrollViewer.Bounds.Bottom);

        scrollViewer.ScrollTo(120f);
        Assert.InRange(Math.Abs(scrollViewer.ScrollOffsetY - 120f), 0f, 0.05f);

        // Scrolling translates content visually without re-arranging the child subtree.
        Assert.Equal(boundsBeforeScroll, targetButton.Bounds);

        MacRect visualBounds = targetButton.GetTransformedBounds();
        MacPoint visualCenter = visualBounds.Center;
        Assert.True(scrollViewer.Bounds.Contains(visualCenter));
        Assert.InRange(Math.Abs(visualCenter.Y - (boundsBeforeScroll.CenterY - 120f)), 0f, 0.5f);
        Assert.Same(targetButton, root.HitTest(visualCenter));

        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(visualCenter, MacPointerButton.Left), root.FocusManager);
        root.PointerRouter.RouteRelease(root, new MacPointerEventArgs(visualCenter, MacPointerButton.Left));

        Assert.True(clicked);

        canvas.Reset();
        root.RenderToCanvas(canvas, viewport);
        Assert.Equal(0, canvas.SaveDepth);
    }

    // -------------------------------------------------------------------------
    // 10. MacSplitView Replacing TrailingPane Does Not Detach LeadingPane
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSplitView_ReplacingTrailingPane_DoesNotDetachLeadingPane()
    {
        var leading = new MacBorder { Name = "LeadingPane" };
        var trailing1 = new MacLabel("Trailing 1");
        var trailing2 = new MacLabel("Trailing 2");

        var split = new MacSplitView
        {
            LeadingPane = leading,
            TrailingPane = trailing1
        };

        var root = new MacWindowRoot(MacTheme.Light()) { Content = split };
        Assert.True(root.IsAttachedToVisualTree);
        Assert.True(leading.IsAttachedToVisualTree);
        Assert.True(trailing1.IsAttachedToVisualTree);

        int leadingDetachCount = 0;
        int leadingAttachCount = 0;
        int trailing1DetachCount = 0;

        leading.DetachedFromVisualTree += () => leadingDetachCount++;
        leading.AttachedToVisualTree += () => leadingAttachCount++;
        trailing1.DetachedFromVisualTree += () => trailing1DetachCount++;

        split.TrailingPane = trailing2;

        Assert.Equal(0, leadingDetachCount);
        Assert.Equal(0, leadingAttachCount);
        Assert.True(leading.IsAttachedToVisualTree);
        Assert.Equal(1, trailing1DetachCount);
        Assert.False(trailing1.IsAttachedToVisualTree);
        Assert.True(trailing2.IsAttachedToVisualTree);
    }

    // -------------------------------------------------------------------------
    // 11. MacWindowRoot Modal Overlay Blocks Background Hotkeys
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWindowRoot_ModalOverlay_BlocksBackgroundHotkeys()
    {
        int hotkeyExecutions = 0;
        var root = new MacWindowRoot(MacTheme.Light())
        {
            EnableOverlayAnimations = false,
            Content = new MacLabel("Main Document")
        };
        root.Hotkeys.Register(MacKey.S, MacKeyModifiers.Control, () => hotkeyExecutions++, "save-doc");
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(600f, 400f));

        // Baseline: hotkey fires normally when no modal overlay is open.
        var baselineKey = new MacKeyEventArgs(MacKey.S, MacKeyModifiers.Control);
        root.OnKeyDown(baselineKey);
        Assert.Equal(1, hotkeyExecutions);
        Assert.True(baselineKey.Handled);

        // Open a modal MacAlertDialog overlay; background hotkeys must be blocked.
        var alert = new MacAlertDialog("Delete File?", "This cannot be undone.", "Delete", "Cancel");
        root.ShowOverlay(alert);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(600f, 400f));

        var blockedKey = new MacKeyEventArgs(MacKey.S, MacKeyModifiers.Control);
        root.OnKeyDown(blockedKey);
        Assert.Equal(1, hotkeyExecutions);

        // Dismissing the modal overlay restores normal hotkey dispatch.
        root.DismissOverlay();
        var restoredKey = new MacKeyEventArgs(MacKey.S, MacKeyModifiers.Control);
        root.OnKeyDown(restoredKey);
        Assert.Equal(2, hotkeyExecutions);
        Assert.True(restoredKey.Handled);
    }

    // -------------------------------------------------------------------------
    // 12. MacAccessibilityTreeBuilder ToggleButton Checked & Read-Only ProgressBar
    // -------------------------------------------------------------------------

    [Fact]
    public void MacAccessibilityTreeBuilder_ToggleButtonChecked_AndReadOnlyProgressBarRangeRejected()
    {
        var toggleButton = new MacToggleButton("Bold", isChecked: true)
        {
            Width = 100f,
            Height = 32f
        };
        var progressBar = new MacProgressBar(value: 45d, maximum: 100d)
        {
            Width = 200f
        };

        var stack = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            Padding = new MacThickness(16f)
        };
        stack.AddChild(toggleButton);
        stack.AddChild(progressBar);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(400f, 240f));

        var builder = new MacAccessibilityTreeBuilder(root);
        MacAccessibilityNode tree = builder.BuildAccessibilityTree();

        int toggleId = MacAccessibilityTreeBuilder.GetRuntimeId(toggleButton);
        int progressId = MacAccessibilityTreeBuilder.GetRuntimeId(progressBar);

        MacAccessibilityNode? toggleNode = FindAccessibilityNode(tree, toggleId);
        Assert.NotNull(toggleNode);
        Assert.True(toggleNode!.IsChecked);

        // Toggling off updates the reported accessibility checked state to false.
        toggleButton.IsChecked = false;
        MacAccessibilityNode updatedTree = builder.BuildAccessibilityTree();
        MacAccessibilityNode? uncheckedToggleNode = FindAccessibilityNode(updatedTree, toggleId);
        Assert.NotNull(uncheckedToggleNode);
        Assert.False(uncheckedToggleNode!.IsChecked);

        // MacProgressBar exposes read-only range telemetry, but rejects range mutations.
        Assert.True(builder.TryGetAccessibilityNodeRange(progressId, out double value, out double min, out double max));
        Assert.Equal(45d, value, 3);
        Assert.Equal(0d, min, 3);
        Assert.Equal(100d, max, 3);

        bool mutated = builder.SetAccessibilityNodeRangeValue(progressId, 85d);
        Assert.False(mutated);
        Assert.Equal(45d, progressBar.Value, 3);
    }

    // -------------------------------------------------------------------------
    // 13. MacLocalization Preserves Regional en-GB Without Collapsing to en-US
    // -------------------------------------------------------------------------

    [Fact]
    public void MacLocalization_PreservesRegionalEnGb_WithoutCollapsingToEnUs()
    {
        var loc = new MacLocalization();
        loc.SetTranslation("en-GB", "colour", "Colour");
        loc.SetTranslation("en-US", "colour", "Color");

        loc.CurrentLanguage = "en-GB";
        Assert.Equal("en-GB", loc.CurrentLanguage, ignoreCase: true);
        Assert.Equal("Colour", loc.Get("colour"));

        // Standard English fallback entries remain available when not overridden in en-GB.
        Assert.Equal("Cancel", loc.Get("common.cancel"));

        // Switching to en-US preserves the distinct US translation cleanly.
        loc.CurrentLanguage = "en-US";
        Assert.Equal("en-US", loc.CurrentLanguage);
        Assert.Equal("Color", loc.Get("colour"));
    }

    // -------------------------------------------------------------------------
    // Helpers & Minimal Test Doubles
    // -------------------------------------------------------------------------

    private static void AssertRectApproximately(MacRect expected, MacRect actual, float tolerance = 0.05f)
    {
        Assert.InRange(Math.Abs(actual.X - expected.X), 0f, tolerance);
        Assert.InRange(Math.Abs(actual.Y - expected.Y), 0f, tolerance);
        Assert.InRange(Math.Abs(actual.Width - expected.Width), 0f, tolerance);
        Assert.InRange(Math.Abs(actual.Height - expected.Height), 0f, tolerance);
    }

    private static MacAccessibilityNode? FindAccessibilityNode(MacAccessibilityNode node, int runtimeId)
    {
        if (node.RuntimeId == runtimeId)
            return node;

        for (int i = 0; i < node.Children.Count; i++)
        {
            MacAccessibilityNode? found = FindAccessibilityNode(node.Children[i], runtimeId);
            if (found != null)
                return found;
        }

        return null;
    }

    private sealed class DetachParentProbeElement : MacElement
    {
        public bool ParentWasReadableDuringDetach { get; private set; }
        public MacElement? ObservedParentDuringDetach { get; private set; }
        public MacWindowRoot? ObservedRootDuringDetach { get; private set; }

        protected override void OnDetachedFromVisualTree()
        {
            ParentWasReadableDuringDetach = Parent != null;
            ObservedParentDuringDetach = Parent;
            ObservedRootDuringDetach = MacWindowRoot.FindFor(this);
            base.OnDetachedFromVisualTree();
        }
    }

    private sealed class TrackingDisposable : IDisposable
    {
        public int DisposeCount { get; private set; }

        public void Dispose()
        {
            DisposeCount++;
        }
    }

    private sealed class SubscriptionTrackingCommand : ICommand
    {
        private EventHandler? _canExecuteChanged;

        public int CanExecuteChangedSubscriberCount { get; private set; }

        public event EventHandler? CanExecuteChanged
        {
            add
            {
                if (value != null)
                {
                    _canExecuteChanged += value;
                    CanExecuteChangedSubscriberCount++;
                }
            }
            remove
            {
                if (value != null)
                {
                    _canExecuteChanged -= value;
                    CanExecuteChangedSubscriberCount = Math.Max(0, CanExecuteChangedSubscriberCount - 1);
                }
            }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
            _canExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class TestRC3PlatformWindow : IPlatformWindow
    {
        public IntPtr NativeHandle => new IntPtr(0x5053);
        public MacSize ClientSize => new(640f, 400f);
        public float DpiScale => 1f;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive => true;
        public bool SupportsPerPixelTransparency => true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend => RenderBackendType.Software;
        public string RendererDescription => "TestRC3Software";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "TestRC3Software", Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; } = MacWindowMinimizeEffect.None;
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost => null;
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

        public void Show() { }
        public void Close() { }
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
        public event Action<MacImeCompositionEventArgs>? ImeComposition { add { } remove { } }
        public event Action<bool>? ActivationChanged { add { } remove { } }
        public event Action<MacWindowClosingEventArgs>? Closing { add { } remove { } }
        public event Action<MacFileDropEventArgs>? FilesDropped { add { } remove { } }
        public event Action<MacThemeMode>? SystemThemeChanged { add { } remove { } }
        public event Action? Closed { add { } remove { } }
    }
}
