using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.V05;

/// <summary>
/// Comprehensive V0.5-RC feature and P0/P1/P2 regression test suite verifying visual tree lifecycle
/// and effective visibility, element alignment/ZIndex/2D RenderTransform, in-app drag &amp; drop,
/// rich clipboard, PointerRouter capture loss recovery, keyboard tunneling/bubbling, focus trap
/// and restoration, ScrollElementIntoView, mixed light-dismiss and OS top-level popup delegation,
/// MacNativeControlHost visibility/detach sync, MacAsyncRelayCommand, MacBindingScope,
/// INotifyDataErrorInfo validation binding, MacForm, the 342-icon vector library, HarfBuzz
/// combining-mark LetterSpacing and prefix/caret hit-test reciprocity, surrogate-pair-safe
/// MacTextArea word wrapping, MacScreen, MacPlatformRegistry, FollowSystemTheme startup sync,
/// Linux XDG Desktop Portal response parsing, ICommand button wiring, and boundary wheel bubbling.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V05FeatureAndRegressionTests
{
    // -------------------------------------------------------------------------
    // 1. Visual Tree Lifecycle & Effective Visibility
    // -------------------------------------------------------------------------

    [Fact]
    public void VisualTreeLifecycle_AddRemoveClearChildren_RecursivelyFiresAttachedAndDetachedEvents()
    {
        var events = new List<string>();
        var parent = new MacStackPanel(MacOrientation.Vertical, 6f) { Name = "Parent" };
        var child = new MacBorder { Name = "Child" };
        var grandchild = new MacPushButton("Leaf") { Name = "Grandchild" };

        void Track(MacElement el)
        {
            el.AttachedToVisualTree += () => events.Add("Attach:" + el.Name);
            el.DetachedFromVisualTree += () => events.Add("Detach:" + el.Name);
        }

        Track(parent);
        Track(child);
        Track(grandchild);

        // Building a detached subtree must not fire visual-tree lifecycle events prematurely.
        child.Content = grandchild;
        parent.AddChild(child);

        Assert.False(parent.IsAttachedToVisualTree);
        Assert.False(child.IsAttachedToVisualTree);
        Assert.False(grandchild.IsAttachedToVisualTree);
        Assert.Empty(events);

        // Mounting under a MacWindowRoot attaches the entire subtree top-down.
        var root = new MacWindowRoot(MacTheme.Light());
        Assert.True(root.IsAttachedToVisualTree);
        root.Content = parent;

        Assert.True(parent.IsAttachedToVisualTree);
        Assert.True(child.IsAttachedToVisualTree);
        Assert.True(grandchild.IsAttachedToVisualTree);
        Assert.Equal(
            new[] { "Attach:Parent", "Attach:Child", "Attach:Grandchild" },
            events);

        // RemoveChild detaches the removed branch recursively (bottom-up).
        events.Clear();
        Assert.True(parent.RemoveChild(child));

        Assert.True(parent.IsAttachedToVisualTree);
        Assert.False(child.IsAttachedToVisualTree);
        Assert.False(grandchild.IsAttachedToVisualTree);
        Assert.Equal(
            new[] { "Detach:Grandchild", "Detach:Child" },
            events);

        // Re-adding and calling ClearChildren detaches every remaining child recursively.
        var sibling = new MacPushButton("Sibling") { Name = "Sibling" };
        Track(sibling);
        events.Clear();

        parent.AddChild(child);
        parent.AddChild(sibling);
        Assert.True(child.IsAttachedToVisualTree);
        Assert.True(grandchild.IsAttachedToVisualTree);
        Assert.True(sibling.IsAttachedToVisualTree);

        events.Clear();
        parent.ClearChildren();

        Assert.False(child.IsAttachedToVisualTree);
        Assert.False(grandchild.IsAttachedToVisualTree);
        Assert.False(sibling.IsAttachedToVisualTree);
        Assert.Contains("Detach:Grandchild", events);
        Assert.Contains("Detach:Child", events);
        Assert.Contains("Detach:Sibling", events);
    }

    [Fact]
    public void EffectiveVisibility_HidingAndShowingAncestor_UpdatesIsEffectivelyVisibleAndNotifiesVisibleDescendants()
    {
        var outer = new MacStackPanel(MacOrientation.Vertical, 4f);
        var inner = new MacStackPanel(MacOrientation.Vertical, 4f);
        var visibleProbe = new VisibilityProbeElement();
        var alreadyHiddenProbe = new VisibilityProbeElement { IsVisible = false };

        inner.AddChild(visibleProbe);
        inner.AddChild(alreadyHiddenProbe);
        outer.AddChild(inner);

        Assert.True(visibleProbe.IsEffectivelyVisible);
        Assert.False(alreadyHiddenProbe.IsEffectivelyVisible);

        visibleProbe.Notifications.Clear();
        alreadyHiddenProbe.Notifications.Clear();

        // Hiding ancestor flips IsEffectivelyVisible on visible descendants without mutating their local IsVisible.
        outer.IsVisible = false;
        Assert.True(visibleProbe.IsVisible);
        Assert.False(visibleProbe.IsEffectivelyVisible);
        Assert.False(alreadyHiddenProbe.IsEffectivelyVisible);
        Assert.Equal(new[] { false }, visibleProbe.Notifications);
        Assert.Empty(alreadyHiddenProbe.Notifications);

        // Showing ancestor restores effective visibility on visible descendants only.
        outer.IsVisible = true;
        Assert.True(visibleProbe.IsEffectivelyVisible);
        Assert.False(alreadyHiddenProbe.IsEffectivelyVisible);
        Assert.Equal(new[] { false, true }, visibleProbe.Notifications);
        Assert.Empty(alreadyHiddenProbe.Notifications);

        // Hiding intermediate parent also propagates cleanly.
        inner.IsVisible = false;
        Assert.False(visibleProbe.IsEffectivelyVisible);
        inner.IsVisible = true;
        Assert.True(visibleProbe.IsEffectivelyVisible);
    }

    // -------------------------------------------------------------------------
    // 2. Alignment, ZIndex & 2D RenderTransform
    // -------------------------------------------------------------------------

    [Fact]
    public void ElementAlignment_HorizontalAndVerticalAlignment_PositionsWithinArrangeSlot()
    {
        var slot = new MacRect(10f, 20f, 200f, 100f);

        var topLeft = new MacBorder
        {
            Width = 80f,
            Height = 30f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left,
            VerticalAlignment = MacLayoutVerticalAlignment.Top
        };
        topLeft.Measure(slot.Size);
        topLeft.Arrange(slot);
        AssertRectApproximately(new MacRect(10f, 20f, 80f, 30f), topLeft.Bounds);

        var centered = new MacBorder
        {
            Width = 80f,
            Height = 30f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Center,
            VerticalAlignment = MacLayoutVerticalAlignment.Center
        };
        centered.Measure(slot.Size);
        centered.Arrange(slot);
        AssertRectApproximately(new MacRect(70f, 55f, 80f, 30f), centered.Bounds);

        var bottomRight = new MacBorder
        {
            Width = 80f,
            Height = 30f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Right,
            VerticalAlignment = MacLayoutVerticalAlignment.Bottom
        };
        bottomRight.Measure(slot.Size);
        bottomRight.Arrange(slot);
        AssertRectApproximately(new MacRect(130f, 90f, 80f, 30f), bottomRight.Bounds);

        var stretched = new MacBorder
        {
            HorizontalAlignment = MacLayoutHorizontalAlignment.Stretch,
            VerticalAlignment = MacLayoutVerticalAlignment.Stretch
        };
        stretched.Measure(slot.Size);
        stretched.Arrange(slot);
        AssertRectApproximately(slot, stretched.Bounds);
    }

    [Fact]
    public void ZIndex_OverlappingSiblings_HitTestsHighestZIndexFirstAndPreservesTreeOrderOnTies()
    {
        var container = new OverlappingContainer { Width = 140f, Height = 90f };
        var elemA = new MacPushButton("A");
        var elemB = new MacPushButton("B");
        var elemC = new MacPushButton("C");

        container.AddChild(elemA);
        container.AddChild(elemB);
        container.AddChild(elemC);

        container.Measure(new MacSize(140f, 90f));
        container.Arrange(new MacRect(0f, 0f, 140f, 90f));

        var center = new MacPoint(70f, 45f);

        // All ZIndex = 0: last-inserted child C wins hit-testing.
        Assert.Same(elemC, container.HitTest(center));

        // Explicit ZIndex order: highest ZIndex (A = 10) wins hit-testing.
        elemA.ZIndex = 10;
        elemB.ZIndex = 5;
        elemC.ZIndex = 1;
        Assert.Same(elemA, container.HitTest(center));

        // Ties preserve visual-tree insertion order: B (later than A, both ZIndex = 10) wins.
        elemB.ZIndex = 10;
        Assert.Same(elemB, container.HitTest(center));

        // Rendering with mixed ZIndex values executes cleanly with balanced canvas save/restore.
        var canvas = new RecordingCanvas();
        container.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
    }

    [Fact]
    public void RenderTransform2D_TransformAndInverseRoundtrip_AndTransformedElementHitTest()
    {
        // 2a. Combined translation + non-uniform scale + rotation exact inverse roundtrip.
        var transform = new MacTransform2D(
            translateX: 35f,
            translateY: -18f,
            scaleX: 1.5f,
            scaleY: 0.75f,
            rotationDegrees: 37f);
        var origin = new MacPoint(100f, 60f);

        MacPoint[] samplePoints =
        {
            new(120f, 85f),
            new(40f, 10f),
            new(100f, 60f),
            new(-12.5f, 204.25f)
        };

        for (int i = 0; i < samplePoints.Length; i++)
        {
            MacPoint pt = samplePoints[i];
            MacPoint forward = transform.TransformPoint(pt, origin);
            Assert.True(transform.TryInverseTransformPoint(forward, origin, out MacPoint roundtrip));
            Assert.InRange(Math.Abs(roundtrip.X - pt.X), 0f, 0.005f);
            Assert.InRange(Math.Abs(roundtrip.Y - pt.Y), 0f, 0.005f);
        }

        // Singular (zero-scale) transform cannot be inverted.
        MacTransform2D singular = MacTransform2D.FromScale(0f, 1f);
        Assert.False(singular.TryInverseTransformPoint(new MacPoint(10f, 10f), origin, out _));

        // 2b. Translated and rotated MacElement.HitTest maps window points accurately.
        var button = new MacPushButton("Transformed") { Width = 80f, Height = 40f };
        button.Measure(new MacSize(200f, 200f));
        button.Arrange(new MacRect(20f, 20f, 80f, 40f)); // unrotated center = (60, 40)

        button.RenderTransform = MacTransform2D.FromTranslation(100f, 50f);
        Assert.Null(button.HitTest(new MacPoint(60f, 40f)));
        Assert.Same(button, button.HitTest(new MacPoint(160f, 90f)));

        // Rotating 80x40 around center (60, 40) by 90 degrees swaps width/height to X=[40..80], Y=[0..80].
        button.RenderTransform = MacTransform2D.FromRotation(90f);
        Assert.Same(button, button.HitTest(new MacPoint(60f, 5f)));
        Assert.Null(button.HitTest(new MacPoint(25f, 40f)));

        var canvas = new RecordingCanvas();
        button.Render(canvas);
        Assert.True(canvas.HasCommand(nameof(RecordingCanvas.Rotate)));
        Assert.Equal(0, canvas.SaveDepth);
    }

    // -------------------------------------------------------------------------
    // 3. In-App Drag & Drop (MacDragDropManager) + MacDataObject
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDataObject_MultiFormatClone_IsolatesMutablePayloads()
    {
        var rawBytes = new byte[] { 1, 2, 3, 4 };
        var image = MacImageSource.CreateGradientBitmap(4, 4, MacColor.Black, MacColor.White, "sample");

        var original = new MacDataObject
        {
            Text = "Hello",
            Html = "<b>Hello</b>",
            Rtf = @"{\rtf1 Hello}",
            Image = image,
            Files = new[] { "/tmp/alpha.txt", "/tmp/beta.png" }
        };
        original.SetData("application/x-custom", rawBytes);

        Assert.False(original.IsEmpty);
        Assert.True(original.ContainsFormat(MacDataFormats.Text));
        Assert.True(original.ContainsFormat("TEXT/HTML"));
        Assert.True(original.ContainsFormat("application/x-custom"));

        MacDataObject clone = original.Clone();

        // Mutate original formats and byte buffer after cloning.
        original.Text = "Mutated";
        original.Files = new[] { "/tmp/changed.txt" };
        rawBytes[0] = 99;

        Assert.Equal("Hello", clone.Text);
        Assert.Equal("<b>Hello</b>", clone.Html);
        Assert.Equal(@"{\rtf1 Hello}", clone.Rtf);
        Assert.Same(image, clone.Image);
        Assert.NotNull(clone.Files);
        Assert.Equal(2, clone.Files!.Count);
        Assert.Equal("/tmp/alpha.txt", clone.Files[0]);
        Assert.Equal("/tmp/beta.png", clone.Files[1]);

        byte[]? clonedBytes = clone.GetData<byte[]>("application/x-custom");
        Assert.NotNull(clonedBytes);
        Assert.Equal((byte)1, clonedBytes![0]);
    }

    [Fact]
    public void MacDragDropManager_ThresholdPromotionAndTargetRouting_FiresEnterOverLeaveAndDrop()
    {
        var source = new MacPushButton("Source") { Width = 110f, Height = 60f };
        var targetA = new RecordingDropTarget(MacDragDropEffects.Copy) { Width = 110f, Height = 60f };
        var targetB = new RecordingDropTarget(MacDragDropEffects.Move) { Width = 110f, Height = 60f };

        var row = new MacStackPanel(MacOrientation.Horizontal, 12f)
        {
            Padding = new MacThickness(16f)
        };
        row.AddChild(source);
        row.AddChild(targetA);
        row.AddChild(targetB);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = row };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(520f, 220f));

        int startedCount = 0;
        MacDragDropEffects? completedEffect = null;
        root.DragDropManager.DragStarted += () => startedCount++;
        root.DragDropManager.DragCompleted += effect => completedEffect = effect;

        MacPoint start = source.Bounds.Center;
        root.DragDropManager.BeginPendingDrag(
            source,
            start,
            () => MacDataObject.FromText("Dragged Item"),
            MacDragDropEffects.Copy | MacDragDropEffects.Move,
            previewLabel: "Card",
            thresholdDip: 8f);

        Assert.True(root.DragDropManager.HasPendingDrag);
        Assert.False(root.DragDropManager.IsDragging);

        // Small movement below 8 DIP threshold keeps drag pending.
        root.PointerRouter.RouteMove(root, new MacPointerEventArgs(start.Offset(3f, 2f)));
        Assert.True(root.DragDropManager.HasPendingDrag);
        Assert.False(root.DragDropManager.IsDragging);
        Assert.Equal(0, startedCount);

        // Movement exceeding 8 DIP threshold promotes into an active drag session.
        root.PointerRouter.RouteMove(root, new MacPointerEventArgs(start.Offset(12f, 0f)));
        Assert.False(root.DragDropManager.HasPendingDrag);
        Assert.True(root.DragDropManager.IsDragging);
        Assert.Equal(1, startedCount);
        Assert.Equal("Card", root.DragDropManager.DragPreviewText);

        // Hover over targetA -> OnDragEnter + OnDragOver with Copy effect.
        root.PointerRouter.RouteMove(root, new MacPointerEventArgs(targetA.Bounds.Center));
        Assert.Same(targetA, root.DragDropManager.CurrentTarget);
        Assert.Equal(1, targetA.EnterCount);
        Assert.True(targetA.OverCount >= 1);
        Assert.Equal(0, targetA.LeaveCount);
        Assert.Equal(MacDragDropEffects.Copy, root.DragDropManager.CurrentEffects);

        // Move from targetA to targetB -> targetA receives OnDragLeave, targetB receives OnDragEnter/Over.
        root.PointerRouter.RouteMove(root, new MacPointerEventArgs(targetB.Bounds.Center));
        Assert.Equal(1, targetA.LeaveCount);
        Assert.Same(targetB, root.DragDropManager.CurrentTarget);
        Assert.Equal(1, targetB.EnterCount);
        Assert.True(targetB.OverCount >= 1);
        Assert.Equal(MacDragDropEffects.Move, root.DragDropManager.CurrentEffects);

        // Release over targetB completes drop and cleans up drag state.
        root.PointerRouter.RouteRelease(root, new MacPointerEventArgs(targetB.Bounds.Center, MacPointerButton.Left));
        Assert.False(root.DragDropManager.IsDragging);
        Assert.Null(root.DragDropManager.CurrentTarget);
        Assert.Equal(1, targetB.DropCount);
        Assert.Equal("Dragged Item", targetB.LastDroppedText);
        Assert.Equal(MacDragDropEffects.Move, completedEffect);
    }

    [Fact]
    public void MacFileUploadDragger_LiveDragEnterLeaveAndDrop_IlluminatesIsDragOverAndAddsFiles()
    {
        var dragger = new MacFileUploadDragger { Width = 280f, Height = 160f };
        var outside = new MacBorder { Width = 120f, Height = 160f };

        var row = new MacStackPanel(MacOrientation.Horizontal, 16f)
        {
            Padding = new MacThickness(16f)
        };
        row.AddChild(dragger);
        row.AddChild(outside);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = row };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(520f, 260f));

        Assert.True(dragger.AllowDrop);
        Assert.False(dragger.IsDragOver);

        MacDataObject payload = MacDataObject.FromFiles(new[] { "/tmp/release.zip", "/tmp/notes.md" });
        root.DragDropManager.BeginDrag(
            source: null,
            data: payload,
            allowedEffects: MacDragDropEffects.Copy,
            startPosition: outside.Bounds.Center,
            isExternalOsDrag: true);

        // Enter dragger bounds -> IsDragOver lights up and advertises Copy.
        MacDragDropEffects enterEffect = root.DragDropManager.UpdateDrag(root, dragger.Bounds.Center);
        Assert.Equal(MacDragDropEffects.Copy, enterEffect);
        Assert.True(dragger.IsDragOver);

        // Leave dragger bounds -> IsDragOver turns off cleanly.
        root.DragDropManager.UpdateDrag(root, outside.Bounds.Center);
        Assert.False(dragger.IsDragOver);

        // Re-enter and drop -> IsDragOver clears and files are added.
        root.DragDropManager.UpdateDrag(root, dragger.Bounds.Center);
        Assert.True(dragger.IsDragOver);

        MacDragDropEffects dropEffect = root.DragDropManager.CompleteDrop(root, dragger.Bounds.Center);
        Assert.Equal(MacDragDropEffects.Copy, dropEffect);
        Assert.False(dragger.IsDragOver);
        Assert.Equal(2, dragger.Files.Count);
        Assert.Contains("/tmp/release.zip", dragger.Files);
        Assert.Contains("/tmp/notes.md", dragger.Files);
    }

    // -------------------------------------------------------------------------
    // 4. Rich Clipboard (IRichClipboard)
    // -------------------------------------------------------------------------

    [Fact]
    public void InMemoryClipboard_RichFormats_SupportsDataObjectHtmlImageFilesAndClear()
    {
        IRichClipboard clipboard = new InMemoryClipboard();

        // HTML with plain-text fallback.
        clipboard.SetHtml("<p>Hello <b>MacUI</b></p>", "Hello MacUI");
        Assert.True(clipboard.ContainsHtml());
        Assert.Equal("<p>Hello <b>MacUI</b></p>", clipboard.GetHtml());
        Assert.True(clipboard.ContainsText());
        Assert.Equal("Hello MacUI", clipboard.GetText());
        Assert.False(clipboard.ContainsImage());
        Assert.False(clipboard.ContainsFiles());

        // Image format.
        var img = MacImageSource.CreateGradientBitmap(8, 8, MacColor.FromHex("#0A84FF"), MacColor.White, "clip");
        clipboard.SetImage(img);
        Assert.True(clipboard.ContainsImage());
        Assert.Same(img, clipboard.GetImage());
        Assert.False(clipboard.ContainsHtml());

        // Files format (returns isolated list copy).
        clipboard.SetFiles(new[] { "/path/one.png", "/path/two.pdf" });
        Assert.True(clipboard.ContainsFiles());
        IReadOnlyList<string>? files = clipboard.GetFiles();
        Assert.NotNull(files);
        Assert.Equal(2, files!.Count);
        Assert.Equal("/path/one.png", files[0]);
        Assert.Equal("/path/two.pdf", files[1]);

        // Multi-format SetDataObject / GetDataObject clone isolation.
        var rich = new MacDataObject
        {
            Text = "Summary",
            Html = "<em>Summary</em>",
            Image = img,
            Files = new[] { "/path/doc.md" }
        };
        clipboard.SetDataObject(rich);
        rich.Text = "MutatedExternal";

        MacDataObject? fetched = clipboard.GetDataObject();
        Assert.NotNull(fetched);
        Assert.Equal("Summary", fetched!.Text);
        Assert.Equal("<em>Summary</em>", fetched.Html);
        Assert.Same(img, fetched.Image);
        Assert.True(clipboard.ContainsText());
        Assert.True(clipboard.ContainsHtml());
        Assert.True(clipboard.ContainsImage());
        Assert.True(clipboard.ContainsFiles());

        // Clear resets every rich format.
        clipboard.Clear();
        Assert.False(clipboard.ContainsText());
        Assert.False(clipboard.ContainsHtml());
        Assert.False(clipboard.ContainsImage());
        Assert.False(clipboard.ContainsFiles());
        Assert.Null(clipboard.GetDataObject());
    }

    // -------------------------------------------------------------------------
    // 5. [P1-1] PointerRouter.CancelCapture() -> OnPointerCaptureLost()
    // -------------------------------------------------------------------------

    [Fact]
    public void PointerRouter_CancelCapture_NotifiesOnPointerCaptureLostAcrossScrollBarSliderAndTextField()
    {
        var scrollBar = new MacScrollBar
        {
            Width = 14f,
            Height = 110f,
            ViewportSize = 100f,
            ExtentSize = 400f,
            AutoHide = false
        };
        var slider = new MacSlider(0d, 100d, 25d) { Width = 200f, Height = 28f };
        var textField = new MacTextField { Width = 220f, Height = 28f, Text = "Hello MacUI Pointer Capture" };

        var stack = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            Padding = new MacThickness(16f)
        };
        stack.AddChild(scrollBar);
        stack.AddChild(slider);
        stack.AddChild(textField);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(400f, 340f));

        // 5a. MacScrollBar dragging -> stationary drag does not spin idle frames, and CancelCapture resets IsDragging to false.
        Assert.False(scrollBar.IsDragging);
        Assert.False(scrollBar.HasActiveAnimation);

        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(scrollBar.Bounds.Center, MacPointerButton.Left));
        Assert.Same(scrollBar, root.PointerRouter.CapturedElement);
        Assert.True(scrollBar.IsDragging);
        Assert.False(scrollBar.HasActiveAnimation);

        root.PointerRouter.CancelCapture();
        Assert.Null(root.PointerRouter.CapturedElement);
        Assert.False(scrollBar.IsDragging);
        Assert.False(scrollBar.HasActiveAnimation);

        float offsetAfterCancel = scrollBar.Offset;
        scrollBar.OnPointerMoved(new MacPointerEventArgs(new MacPoint(scrollBar.Bounds.CenterX, scrollBar.Bounds.Bottom - 2f)));
        Assert.Equal(offsetAfterCancel, scrollBar.Offset);

        // 5b. MacSlider dragging -> CancelCapture stops drag so subsequent moves do not change Value.
        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(slider.Bounds.Center, MacPointerButton.Left));
        Assert.Same(slider, root.PointerRouter.CapturedElement);
        double sliderValueAtCancel = slider.Value;

        root.PointerRouter.CancelCapture();
        Assert.Null(root.PointerRouter.CapturedElement);

        slider.OnPointerMoved(new MacPointerEventArgs(new MacPoint(slider.Bounds.Right - 2f, slider.Bounds.CenterY)));
        Assert.Equal(sliderValueAtCancel, slider.Value, 6);

        // 5c. MacTextField pointer selection -> CancelCapture stops drag-selection cleanly.
        var fieldLeft = new MacPoint(textField.Bounds.Left + 12f, textField.Bounds.CenterY);
        var fieldRight = new MacPoint(textField.Bounds.Right - 8f, textField.Bounds.CenterY);

        root.PointerRouter.RoutePress(root, new MacPointerEventArgs(fieldLeft, MacPointerButton.Left), root.FocusManager);
        Assert.Same(textField, root.PointerRouter.CapturedElement);
        Assert.True(textField.Selection.IsEmpty);

        root.PointerRouter.CancelCapture();
        Assert.Null(root.PointerRouter.CapturedElement);

        textField.OnPointerMoved(new MacPointerEventArgs(fieldRight));
        Assert.True(textField.Selection.IsEmpty);
    }

    // -------------------------------------------------------------------------
    // 6. Key Tunneling & Bubbling + Focus Trap & Restoration + ScrollIntoView
    // -------------------------------------------------------------------------

    [Fact]
    public void KeyRouting_PreviewKeyDownTunnelsTopDownAndUnhandledKeyDownBubblesBottomUp()
    {
        var log = new List<string>();
        var outer = new KeyProbeElement("Outer", log);
        var inner = new KeyProbeElement("Inner", log);
        var leaf = new KeyProbeElement("Leaf", log) { IsFocusable = true };

        inner.AddChild(leaf);
        outer.AddChild(inner);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = outer };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(400f, 240f));

        Assert.True(root.FocusManager.SetFocus(leaf));

        // 6a. Unhandled leaf/inner keys bubble up to outer after full top-down preview tunnel.
        outer.HandleBubble = true;
        var bubbleKey = new MacKeyEventArgs(MacKey.K);
        root.OnKeyDown(bubbleKey);

        Assert.True(bubbleKey.Handled);
        Assert.Equal(
            new[]
            {
                "Outer:Preview",
                "Inner:Preview",
                "Leaf:Preview",
                "Leaf:KeyDown",
                "Inner:KeyDown",
                "Outer:KeyDown"
            },
            log);

        // 6b. Cancelling inside ancestor OnPreviewKeyDown stops tunneling before focused leaf sees OnKeyDown.
        log.Clear();
        outer.HandleBubble = false;
        outer.HandlePreview = true;

        var interceptedKey = new MacKeyEventArgs(MacKey.K);
        root.OnKeyDown(interceptedKey);

        Assert.True(interceptedKey.Handled);
        Assert.Equal(new[] { "Outer:Preview" }, log);
    }

    [Fact]
    public void FocusManager_TabIndexIsTabStopOrdering_AndOverlayFocusTrapAndRestoration()
    {
        var btnTab2First = new MacPushButton("Tab2A") { Width = 90f, Height = 28f, TabIndex = 2 };
        var btnNotTabStop = new MacPushButton("Skip") { Width = 90f, Height = 28f, TabIndex = 0, IsTabStop = false };
        var btnTab1 = new MacPushButton("Tab1") { Width = 90f, Height = 28f, TabIndex = 1 };
        var btnTab2Second = new MacPushButton("Tab2B") { Width = 90f, Height = 28f, TabIndex = 2 };

        var panel = new MacStackPanel(MacOrientation.Vertical, 6f) { Padding = new MacThickness(12f) };
        panel.AddChild(btnTab2First);
        panel.AddChild(btnNotTabStop);
        panel.AddChild(btnTab1);
        panel.AddChild(btnTab2Second);

        var root = new MacWindowRoot(MacTheme.Light())
        {
            EnableOverlayAnimations = false,
            Content = panel
        };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(400f, 300f));

        // Tab order respects TabIndex ascending, ties in tree order, and skips IsTabStop == false.
        Assert.Same(btnTab1, root.FocusManager.FocusNext(root));
        Assert.Same(btnTab2First, root.FocusManager.FocusNext(root));
        Assert.Same(btnTab2Second, root.FocusManager.FocusNext(root));
        Assert.Same(btnTab1, root.FocusManager.FocusNext(root));

        // SaveFocus / RestoreSavedFocus roundtrip around modal overlay open/dismiss with Tab trap.
        Assert.True(root.FocusManager.SetFocus(btnTab2First));
        Assert.Equal(0, root.FocusManager.SavedFocusDepth);

        var modalOk = new MacPushButton("OK") { Width = 90f, Height = 28f };
        var modalCancel = new MacPushButton("Cancel") { Width = 90f, Height = 28f };
        var modalOverlay = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            Width = 220f,
            Height = 60f,
            Padding = new MacThickness(10f)
        };
        modalOverlay.AddChild(modalOk);
        modalOverlay.AddChild(modalCancel);

        root.ShowOverlay(modalOverlay);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(400f, 300f));
        Assert.Equal(1, root.FocusManager.SavedFocusDepth);

        // Tab stays strictly trapped inside modalOverlay.
        root.OnKeyDown(new MacKeyEventArgs(MacKey.Tab));
        Assert.Same(modalOk, root.FocusManager.FocusedElement);
        root.OnKeyDown(new MacKeyEventArgs(MacKey.Tab));
        Assert.Same(modalCancel, root.FocusManager.FocusedElement);
        root.OnKeyDown(new MacKeyEventArgs(MacKey.Tab));
        Assert.Same(modalOk, root.FocusManager.FocusedElement);

        // Dismissing overlay restores focus automatically to btnTab2First.
        root.DismissOverlay();
        Assert.Equal(0, root.FocusManager.SavedFocusDepth);
        Assert.Same(btnTab2First, root.FocusManager.FocusedElement);
    }

    [Fact]
    public void MacScrollViewer_ScrollElementIntoView_RevealsOffscreenChildAndIntegratesWithFocusManager()
    {
        var list = new MacStackPanel(MacOrientation.Vertical, 8f);
        var buttons = new List<MacPushButton>();
        for (int i = 0; i < 12; i++)
        {
            var btn = new MacPushButton("Row " + i) { Width = 200f, Height = 32f };
            buttons.Add(btn);
            list.AddChild(btn);
        }

        var scrollViewer = new MacScrollViewer
        {
            Width = 260f,
            Height = 120f,
            SmoothScrolling = false,
            Content = list
        };

        var root = new MacWindowRoot(MacTheme.Light()) { Content = scrollViewer };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(360f, 260f));

        MacPushButton first = buttons[0];
        MacPushButton last = buttons[buttons.Count - 1];

        Assert.Equal(0f, scrollViewer.ScrollOffsetY);
        Assert.True(last.Bounds.Bottom > scrollViewer.Bounds.Bottom);

        // Explicit ScrollElementIntoView scrolls down to make the bottom item fully visible.
        scrollViewer.ScrollElementIntoView(last);
        float scrolledDown = scrollViewer.ScrollOffsetY;
        Assert.True(scrolledDown > 0f);
        MacRect lastVisualBounds = last.GetTransformedBounds();
        Assert.True(lastVisualBounds.Top >= scrollViewer.Bounds.Top - 0.5f);
        Assert.True(lastVisualBounds.Bottom <= scrollViewer.Bounds.Bottom + 0.5f);

        // Focusing the top item through FocusManager invokes IMacScrollIntoViewHost automatically.
        Assert.True(root.FocusManager.SetFocus(first));
        Assert.True(scrollViewer.ScrollOffsetY < scrolledDown);
        MacRect firstVisualBounds = first.GetTransformedBounds();
        Assert.True(firstVisualBounds.Top >= scrollViewer.Bounds.Top - 0.5f);
        Assert.True(firstVisualBounds.Bottom <= scrollViewer.Bounds.Bottom + 0.5f);
    }

    // -------------------------------------------------------------------------
    // 7. [P2-2] MacPopupLayer Mixed Light-Dismiss & OS Top-Level Delegation
    // -------------------------------------------------------------------------

    [Fact]
    public void MacPopupLayer_NonLightDismissAboveLightDismiss_DoesNotSwallowOutsideClicks()
    {
        int bgClicks = 0;
        var bgButton = new MacPushButton("Background Action") { Width = 160f, Height = 36f };
        bgButton.Clicked += () => bgClicks++;

        var hostPanel = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            Padding = new MacThickness(16f)
        };
        hostPanel.AddChild(bgButton);

        var window = new TestV05PlatformWindow();
        var root = new MacWindowRoot(MacTheme.Light()) { Content = hostPanel };
        root.AttachPlatformWindow(window);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(600f, 400f));

        // Open a light-dismiss popup at the bottom-left, then stack a non-light-dismiss non-modal popup above it.
        var lowerContent = new MacBorder { Width = 110f, Height = 40f };
        var topContent = new MacBorder { Width = 110f, Height = 40f };

        root.PopupLayer.Open(lowerContent, new MacRect(20f, 220f, 80f, 24f), lightDismiss: true, isModal: false);
        root.PopupLayer.Open(topContent, new MacRect(220f, 220f, 80f, 24f), lightDismiss: false, isModal: false);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(600f, 400f));

        MacPoint outsideClick = bgButton.Bounds.Center;
        Assert.False(lowerContent.Bounds.Contains(outsideClick));
        Assert.False(topContent.Bounds.Contains(outsideClick));

        // Topmost popup is non-light-dismiss & non-modal: HitTest must return null so outside clicks pass through.
        Assert.Null(root.PopupLayer.HitTest(outsideClick));

        window.RaisePointerPressed(new MacPointerEventArgs(outsideClick, MacPointerButton.Left));
        window.RaisePointerReleased(new MacPointerEventArgs(outsideClick, MacPointerButton.Left));
        Assert.Equal(1, bgClicks);
        Assert.Equal(2, root.PopupLayer.Entries.Count);

        // Removing the pinned popup restores light-dismiss interception on the remaining popup.
        root.PopupLayer.Close(topContent);
        Assert.Same(root.PopupLayer, root.PopupLayer.HitTest(outsideClick));

        window.RaisePointerPressed(new MacPointerEventArgs(outsideClick, MacPointerButton.Left));
        Assert.False(root.PopupLayer.HasOpenPopups);
    }

    [Fact]
    public void MacPopupLayer_UseNativeTopLevelWindow_CreatesShowsRendersAndDisposesOsPopupCleanly()
    {
        var osHost = new TestOsPopupHost();
        var root = new MacWindowRoot(MacTheme.Light()) { Content = new MacBorder() };
        root.PopupLayer.AttachOsPopupHost(osHost);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(500f, 360f));

        int closedCallbackCount = 0;
        var popupContent = new MacPushButton("Floating Menu") { Width = 150f, Height = 36f };
        MacPopupEntry entry = root.PopupLayer.Open(
            popupContent,
            new MacRect(40f, 80f, 100f, 28f),
            new MacPopupOptions
            {
                Placement = MacPopupPlacement.BottomStart,
                LightDismiss = true,
                UseNativeTopLevelWindow = true,
                OnClosed = () => closedCallbackCount++
            });

        TestOsPopupWindow osPopup = Assert.Single(osHost.CreatedPopups);
        Assert.True(entry.IsOpen);
        Assert.True(entry.IsHostedInOsPopup);
        Assert.True(osPopup.IsVisible);
        Assert.Equal(1, osPopup.ShowCount);
        Assert.Equal(0, osPopup.DisposeCount);

        // Simulate OS popup render frame callback.
        var canvas = new RecordingCanvas();
        osPopup.RaiseRenderFrame(canvas, osPopup.BoundsRelativeToOwner.Size, 1f);
        Assert.True(canvas.HasCommand(nameof(RecordingCanvas.Clear)));

        // DismissRequested from OS window closes the entry and cleanly hides + disposes IOsPopupWindow.
        osPopup.RaiseDismissRequested();
        Assert.False(entry.IsOpen);
        Assert.False(entry.IsHostedInOsPopup);
        Assert.False(root.PopupLayer.HasOpenPopups);
        Assert.False(osPopup.IsVisible);
        Assert.True(osPopup.HideCount >= 1);
        Assert.Equal(1, osPopup.DisposeCount);
        Assert.Equal(1, closedCallbackCount);
    }

    // -------------------------------------------------------------------------
    // 8. [P1-4] MacNativeControlHost Visibility & Detach
    // -------------------------------------------------------------------------

    [Fact]
    public void MacNativeControlHost_HidingAncestorOrDetaching_ImmediatelyHidesAndDetachesNativeHandle()
    {
        var nativeHost = new TestNativeChildHost();
        var window = new TestV05PlatformWindow
        {
            DpiScale = 2.0f,
            NativeChildHost = nativeHost
        };

        var childHandle = new IntPtr(0x55AA);
        var hostElement = new MacNativeControlHost(childHandle, "WebView2")
        {
            Width = 200f,
            Height = 100f
        };
        var container = new MacStackPanel(MacOrientation.Vertical, 0f);
        container.AddChild(hostElement);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = container };
        root.AttachPlatformWindow(window);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(500f, 300f));

        Assert.True(hostElement.IsHandleAttached);
        Assert.Equal(1, nativeHost.AttachCount);
        Assert.Equal(childHandle, nativeHost.LastHandle);
        Assert.True(nativeHost.LastVisible);
        Assert.Equal(400f, nativeHost.LastBounds.Width);
        Assert.Equal(200f, nativeHost.LastBounds.Height);

        // Hiding ancestor immediately hides the native child handle without waiting for a render pass.
        container.IsVisible = false;
        Assert.False(nativeHost.LastVisible);

        // Re-showing ancestor restores visibility.
        container.IsVisible = true;
        Assert.True(nativeHost.LastVisible);

        // Removing MacNativeControlHost from the visual tree immediately hides & detaches its native handle.
        Assert.True(container.RemoveChild(hostElement));
        Assert.False(hostElement.IsHandleAttached);
        Assert.False(nativeHost.LastVisible);
        Assert.Equal(1, nativeHost.DetachCount);
    }

    // -------------------------------------------------------------------------
    // 9. MacAsyncRelayCommand, MacBindingScope, INotifyDataErrorInfo & MacForm
    // -------------------------------------------------------------------------

    [Fact]
    public async Task MacAsyncRelayCommand_BlocksReEntrancySupportsCancelAndRaisesCanExecuteChanged()
    {
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int runCount = 0;
        int canExecuteChangedCount = 0;
        var runningHistory = new List<bool>();

        var command = new MacAsyncRelayCommand(async () =>
        {
            Interlocked.Increment(ref runCount);
            await gate.Task;
        });

        command.CanExecuteChanged += (_, _) => canExecuteChangedCount++;
        command.IsRunningChanged += running => runningHistory.Add(running);

        Assert.False(command.IsRunning);
        Assert.True(command.CanExecute());

        Task firstExecution = command.ExecuteAsync();

        Assert.True(command.IsRunning);
        Assert.False(command.CanExecute());
        Assert.True(canExecuteChangedCount >= 1);
        Assert.Equal(1, Volatile.Read(ref runCount));

        // Attempting re-entrant execution while running is ignored.
        await command.ExecuteAsync();
        Assert.Equal(1, Volatile.Read(ref runCount));

        gate.SetResult(true);
        await firstExecution;

        Assert.False(command.IsRunning);
        Assert.True(command.CanExecute());
        Assert.Equal(new[] { true, false }, runningHistory);

        // Cooperative cancellation via Cancel().
        var startedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceledTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool observedCancellation = false;

        var cancellableCommand = new MacAsyncRelayCommand(async ct =>
        {
            startedTcs.TrySetResult(true);
            using (ct.Register(() => canceledTcs.TrySetResult(true)))
            {
                await canceledTcs.Task;
                observedCancellation = ct.IsCancellationRequested;
                ct.ThrowIfCancellationRequested();
            }
        });

        Task cancelRun = cancellableCommand.ExecuteAsync();
        await startedTcs.Task;

        Assert.True(cancellableCommand.IsRunning);
        Assert.True(cancellableCommand.CanBeCanceled);

        cancellableCommand.Cancel();
        await cancelRun;

        Assert.True(observedCancellation);
        Assert.False(cancellableCommand.IsRunning);
        Assert.False(cancellableCommand.CanBeCanceled);
        Assert.True(cancellableCommand.CanExecute());
    }

    [Fact]
    public void MacBindingScope_AttachToElement_AutoDisposesBindingsOnRemoveChild()
    {
        var vm = new ValidatableUserViewModel { Name = "Alice" };
        var label = new MacLabel();
        var panel = new MacStackPanel(MacOrientation.Vertical, 4f);
        panel.AddChild(label);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = panel };
        Assert.True(label.IsAttachedToVisualTree);

        var sentinel = new TrackingDisposable();
        MacBindingScope scope = MacBindingScope.AttachTo(label);
        scope.Add(sentinel);
        label.BindText(vm, nameof(vm.Name), v => v.Name).DisposeWith(label);

        Assert.Equal("Alice", label.Text);
        Assert.False(scope.IsDisposed);
        Assert.Equal(2, scope.Count);

        vm.Name = "Bob";
        Assert.Equal("Bob", label.Text);

        // Removing label from the visual tree disposes the scope and unsubscribes all bindings.
        Assert.True(panel.RemoveChild(label));
        Assert.True(scope.IsDisposed);
        Assert.Equal(1, sentinel.DisposeCount);

        vm.Name = "Charlie";
        Assert.Equal("Bob", label.Text);
    }

    [Fact]
    public void MacBindableValidationObject_AndBindValidation_UpdatesControlValidationState()
    {
        var vm = new ValidatableUserViewModel();
        var textField = new MacTextField();
        var formField = new MacFormField("Email", new MacTextField());

        var errorChangedProps = new List<string>();
        vm.ErrorsChanged += (_, args) =>
        {
            if (args.PropertyName != null)
                errorChangedProps.Add(args.PropertyName);
        };

        using IDisposable subField = textField.BindValidation(vm, nameof(vm.Email));
        using IDisposable subFormField = formField.BindValidation(vm, nameof(vm.Email));

        Assert.False(vm.HasErrors);
        Assert.True(textField.ValidationState.IsValid);
        Assert.True(formField.ValidationState.IsValid);

        vm.SetError(nameof(vm.Email), "Invalid email address");
        Assert.True(vm.HasErrors);
        Assert.Contains(nameof(vm.Email), errorChangedProps);
        Assert.False(textField.ValidationState.IsValid);
        Assert.Equal("Invalid email address", textField.ValidationState.Message);
        Assert.False(formField.ValidationState.IsValid);
        Assert.Equal("Invalid email address", formField.ValidationState.Message);

        vm.ClearErrors(nameof(vm.Email));
        Assert.False(vm.HasErrors);
        Assert.True(textField.ValidationState.IsValid);
        Assert.True(formField.ValidationState.IsValid);
    }

    [Fact]
    public void MacForm_AddFieldValidateAllAndTrySubmit_GatesSubmitButtonAndSubmitsOnlyWhenValid()
    {
        var nameInput = new MacTextField { Width = 220f, Height = 28f };
        var emailInput = new MacTextField { Width = 220f, Height = 28f };
        var submitButton = new MacPushButton("Submit", MacButtonVariant.Primary) { Width = 120f, Height = 30f };

        var form = new MacForm(spacing: 10f);
        form.AddField("Name", nameInput, required: true);
        form.AddField(
            "Email",
            emailInput,
            required: true,
            validator: () => MacValidationRules.Email(emailInput.Text)
                ? MacValidationResult.Success
                : MacValidationResult.Error("Please enter a valid email."));
        form.SubmitButton = submitButton;

        int submittedCount = 0;
        form.Submitted += () => submittedCount++;

        var host = new MacStackPanel(MacOrientation.Vertical, 10f) { Padding = new MacThickness(12f) };
        host.AddChild(form);
        host.AddChild(submitButton);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = host };
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(400f, 340f));

        // Submitting empty form fails validation, disables SubmitButton, focuses first invalid field, and skips Submitted.
        Assert.False(form.TrySubmit());
        Assert.Equal(0, submittedCount);
        Assert.False(form.IsValid);
        Assert.False(submitButton.IsEnabled);
        Assert.Equal(2, form.Errors.Count);
        Assert.Same(nameInput, root.FocusManager.FocusedElement);

        // Partial valid input still keeps form invalid and SubmitButton gated.
        nameInput.Text = "Grace";
        emailInput.Text = "bad-email";
        MacValidationResult partial = form.ValidateAll();
        Assert.False(partial.IsValid);
        Assert.False(submitButton.IsEnabled);
        Assert.False(form.TrySubmit());
        Assert.Equal(0, submittedCount);

        // Validating with valid inputs enables SubmitButton and clicking submits cleanly.
        emailInput.Text = "grace@example.com";
        MacValidationResult valid = form.ValidateAll();
        Assert.True(valid.IsValid);
        Assert.True(form.IsValid);
        Assert.True(submitButton.IsEnabled);

        submitButton.Click();
        Assert.Equal(1, submittedCount);
    }

    // -------------------------------------------------------------------------
    // 10. 342-Icon Library (MacIconGlyph & MacIconCatalog)
    // -------------------------------------------------------------------------

    [Fact]
    public void IconLibrary_PreservesOriginal20EnumIndicesHas342IconsWithPathsAndSearchWorks()
    {
        // All 20 original V0.1-V0.4 enum indices 0..19 must remain verbatim.
        Assert.Equal(0, (int)MacIconGlyph.None);
        Assert.Equal(1, (int)MacIconGlyph.Overview);
        Assert.Equal(2, (int)MacIconGlyph.Sparkles);
        Assert.Equal(3, (int)MacIconGlyph.Sliders);
        Assert.Equal(4, (int)MacIconGlyph.Layers);
        Assert.Equal(5, (int)MacIconGlyph.Bell);
        Assert.Equal(6, (int)MacIconGlyph.Search);
        Assert.Equal(7, (int)MacIconGlyph.Sun);
        Assert.Equal(8, (int)MacIconGlyph.Moon);
        Assert.Equal(9, (int)MacIconGlyph.Settings);
        Assert.Equal(10, (int)MacIconGlyph.Folder);
        Assert.Equal(11, (int)MacIconGlyph.Check);
        Assert.Equal(12, (int)MacIconGlyph.Close);
        Assert.Equal(13, (int)MacIconGlyph.Plus);
        Assert.Equal(14, (int)MacIconGlyph.Minus);
        Assert.Equal(15, (int)MacIconGlyph.ChevronRight);
        Assert.Equal(16, (int)MacIconGlyph.Info);
        Assert.Equal(17, (int)MacIconGlyph.Warning);
        Assert.Equal(18, (int)MacIconGlyph.Shield);
        Assert.Equal(19, (int)MacIconGlyph.Palette);

        // Catalog contains exact 342 non-None icons (>= 300).
        Assert.True(MacIconCatalog.All.Count >= 300);
        Assert.Equal(342, MacIconCatalog.All.Count);

        // Every non-None MacIconGlyph must yield a non-empty vector path and metadata entry.
        var bounds = new MacRect(0f, 0f, 24f, 24f);
        var allValues = (MacIconGlyph[])Enum.GetValues(typeof(MacIconGlyph));
        int nonEmptyCount = 0;

        for (int i = 0; i < allValues.Length; i++)
        {
            MacIconGlyph glyph = allValues[i];
            MacVectorPath path = MacGlyphPaths.CreatePath(glyph, bounds);

            if (glyph == MacIconGlyph.None)
            {
                Assert.Empty(path.Commands);
                Assert.Null(MacIconCatalog.GetMetadata(glyph));
                continue;
            }

            Assert.True(
                path.Commands.Count > 0,
                $"MacIconGlyph.{glyph} produced an empty MacVectorPath.");
            Assert.NotNull(MacIconCatalog.GetMetadata(glyph));
            nonEmptyCount++;
        }

        Assert.Equal(MacIconCatalog.All.Count, nonEmptyCount);

        // Search, category filtering, and case-insensitive TryParse.
        IReadOnlyList<MacIconMetadata> gitMatches = MacIconCatalog.Search("git");
        Assert.NotEmpty(gitMatches);
        Assert.Contains(gitMatches, m => m.Glyph == MacIconGlyph.GitBranch);

        IReadOnlyList<MacIconMetadata> developerIcons = MacIconCatalog.GetByCategory(MacIconCategory.Developer);
        Assert.NotEmpty(developerIcons);
        Assert.Contains(developerIcons, m => m.Glyph == MacIconGlyph.Terminal);

        Assert.True(MacIconCatalog.TryParse("Rocket", out MacIconGlyph rocket));
        Assert.Equal(MacIconGlyph.Rocket, rocket);
        Assert.True(MacIconCatalog.TryParse("rocket", out MacIconGlyph rocketLower));
        Assert.Equal(MacIconGlyph.Rocket, rocketLower);
        Assert.False(MacIconCatalog.TryParse("DoesNotExistIcon", out _));
    }

    // -------------------------------------------------------------------------
    // 11. [P2-4] HarfBuzz Combining-Mark LetterSpacing & Caret Hit-Test Inverse
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaTextShaping_CombiningMarkDoesNotInflateLetterSpacing_AndHitTestInvertsMeasurePrefixWidth()
    {
        var baseStyle = new MacTextStyle("SF Pro Text", 16f, MacFontWeight.Regular, LetterSpacing: 0f);
        var spacedStyle = baseStyle with { LetterSpacing = 4f };

        // 11a. Single-cluster base + combining acute ("e\u0301") must not gain spurious inter-glyph tracking.
        const string combiningSingle = "e\u0301";
        MacTextShapingResult shaped0 = SkiaHarfBuzzTextShaper.Shared.Shape(combiningSingle, baseStyle);
        MacTextShapingResult shaped4 = SkiaHarfBuzzTextShaper.Shared.Shape(combiningSingle, spacedStyle);

        Assert.True(shaped0.AdvanceWidth > 0f);
        if (shaped0.UsedHarfBuzz && shaped4.UsedHarfBuzz)
        {
            Assert.InRange(Math.Abs(shaped4.AdvanceWidth - shaped0.AdvanceWidth), 0f, 0.05f);

            // Two advancing clusters ("e\u0301a") add exactly 1x LetterSpacing (~4f), not 2x (~8f).
            const string combiningPair = "e\u0301a";
            MacTextShapingResult pair0 = SkiaHarfBuzzTextShaper.Shared.Shape(combiningPair, baseStyle);
            MacTextShapingResult pair4 = SkiaHarfBuzzTextShaper.Shared.Shape(combiningPair, spacedStyle);
            if (pair0.UsedHarfBuzz && pair4.UsedHarfBuzz)
            {
                float delta = pair4.AdvanceWidth - pair0.AdvanceWidth;
                Assert.InRange(delta, 3.5f, 4.5f);
            }
        }

        float measured0 = SkiaTextMeasurer.Shared.MeasureSingleLineWidth(combiningSingle, baseStyle);
        float measured4 = SkiaTextMeasurer.Shared.MeasureSingleLineWidth(combiningSingle, spacedStyle);
        if (SkiaHarfBuzzTextShaper.Shared.IsHarfBuzzAvailable)
        {
            Assert.InRange(Math.Abs(measured4 - measured0), 0f, 0.05f);
        }

        // 11b. HitTestCaretIndex(text, MeasurePrefixWidth(text, k, style), style) == k for 0f, 2.5f, -0.5f.
        const string sample = "MacUI05Text";
        float[] spacings = { 0f, 2.5f, -0.5f };

        for (int s = 0; s < spacings.Length; s++)
        {
            MacTextStyle style = baseStyle with { LetterSpacing = spacings[s] };
            for (int k = 0; k <= sample.Length; k++)
            {
                float prefixX = SkiaTextMeasurer.Shared.MeasurePrefixWidth(sample, k, style);
                int hitIndex = SkiaTextMeasurer.Shared.HitTestCaretIndex(sample, prefixX, style);
                Assert.Equal(k, hitIndex);
            }
        }
    }

    // -------------------------------------------------------------------------
    // 12. [P2-3] MacTextArea Surrogate-Pair-Safe Word Wrap
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTextArea_SurrogatePairWordWrap_NeverSplitsSurrogatePairsAcrossNarrowWidths()
    {
        const string sample = "Hello \uD83D\uDE80\uD83D\uDE80\uD83D\uDE80 World";
        float[] widths = { 44f, 52f, 60f, 70f, 82f, 96f };
        bool observedMultiLineWrap = false;

        for (int w = 0; w < widths.Length; w++)
        {
            var area = new MacTextArea
            {
                Width = widths[w],
                Height = 400f,
                WordWrap = true,
                ShowLineNumbers = false,
                Text = sample
            };

            area.Measure(new MacSize(widths[w], 400f));
            area.Arrange(new MacRect(0f, 0f, widths[w], 400f));

            var canvas = new RecordingCanvas();
            area.Render(canvas);

            var drawnLines = new List<string>();
            for (int i = 0; i < canvas.Records.Count; i++)
            {
                DrawRecord rec = canvas.Records[i];
                if (string.Equals(rec.Command, nameof(RecordingCanvas.DrawText), StringComparison.Ordinal) &&
                    rec.Detail != null)
                {
                    drawnLines.Add(rec.Detail);
                }
            }

            Assert.NotEmpty(drawnLines);
            if (drawnLines.Count >= 2)
                observedMultiLineWrap = true;

            var rejoined = new StringBuilder(sample.Length);
            for (int i = 0; i < drawnLines.Count; i++)
            {
                AssertNoUnpairedSurrogates(drawnLines[i]);
                rejoined.Append(drawnLines[i]);
            }

            Assert.Equal(sample, rejoined.ToString());
        }

        Assert.True(observedMultiLineWrap);
    }

    // -------------------------------------------------------------------------
    // 13. [P2-5, P1-8 & P2-1] MacScreen, MacPlatformRegistry, FollowSystemTheme,
    //     LinuxFileDialogProvider Portal Parser, ICommand Button & Boundary Wheel
    // -------------------------------------------------------------------------

    [Fact]
    public void MacScreen_MacPlatformRegistry_AndFollowSystemThemeStartupSync_WorkEndToEnd()
    {
        // 13a. MacScreen multi-monitor provider registration, PrimaryScreen, and FromPoint.
        var primary = new MacScreenInfo(
            "Primary",
            new MacRect(0f, 0f, 1920f, 1080f),
            new MacRect(0f, 0f, 1920f, 1040f),
            dpiScale: 1f,
            refreshRateHz: 120,
            isPrimary: true);
        var secondary = new MacScreenInfo(
            "Secondary",
            new MacRect(1920f, 0f, 2560f, 1440f),
            new MacRect(1920f, 0f, 2560f, 1400f),
            dpiScale: 2f,
            refreshRateHz: 60,
            isPrimary: false);

        MacScreen.RegisterProvider(new TestScreenProvider(new[] { secondary, primary }));
        try
        {
            Assert.Equal(2, MacScreen.AllScreens.Count);
            Assert.Equal("Primary", MacScreen.PrimaryScreen.DeviceName);
            Assert.Equal("Secondary", MacScreen.FromPoint(new MacPoint(2200f, 400f)).DeviceName);
            Assert.Equal("Primary", MacScreen.FromPoint(new MacPoint(400f, 300f)).DeviceName);
            Assert.Equal(new MacSize(1280f, 720f), secondary.LogicalSize);
        }
        finally
        {
            MacScreen.RegisterProvider(null);
        }

        // 13b. MacPlatformRegistry AOT-safe host factory registration.
        var fakeHost = new TestPlatformHost();
        try
        {
            MacPlatformRegistry.RegisterWin32HostFactory(() => fakeHost);
            Assert.Same(fakeHost, MacPlatformRegistry.TryCreateWin32Host());
        }
        finally
        {
            MacPlatformRegistry.RegisterWin32HostFactory(() => new Win32PlatformHost());
            MacPlatformRegistry.RegisterLinuxHostFactory(() => new LinuxPlatformHost());
        }

        // 13c. MacConfig.FollowSystemTheme = true immediately queries IAdvancedWindowCapability and syncs Dark Mode.
        MacTheme savedTheme = MacConfig.Theme;
        bool savedFollow = MacConfig.FollowSystemTheme;
        try
        {
            MacConfig.FollowSystemTheme = false;
            MacConfig.SetDarkMode(false);
            Assert.False(MacConfig.IsDark);

            var advWindow = new TestV05PlatformWindow { SystemThemeMode = MacThemeMode.Dark };
            var root = new MacWindowRoot(MacTheme.Light());
            root.AttachPlatformWindow(advWindow);
            try
            {
                using IDisposable binding = MacConfig.AttachWindow(root, advWindow);
                Assert.False(MacConfig.IsDark);
                Assert.False(root.Theme.IsDark);

                MacConfig.FollowSystemTheme = true;

                Assert.True(advWindow.QuerySystemThemeCount >= 1);
                Assert.True(MacConfig.IsDark);
                Assert.True(root.Theme.IsDark);
            }
            finally
            {
                root.DetachPlatformWindow();
            }
        }
        finally
        {
            MacConfig.FollowSystemTheme = savedFollow;
            MacConfig.SetTheme(savedTheme);
        }
    }

    [Fact]
    public void LinuxFileDialogProvider_XdgPortalParser_AndMacPushButtonCommandWiring()
    {
        // 13d. LinuxFileDialogProvider XDG Desktop Portal response parser & options GVariant builder.
        const string okResponse =
            "/org/freedesktop/portal/desktop/request/1_2/macui: org.freedesktop.portal.Request.Response " +
            "(uint32 0, {'uris': <['file:///home/user/My%20Report.pdf', 'file:///tmp/%E6%B5%8B%E8%AF%95.txt']>})";

        Assert.True(LinuxFileDialogProvider.TryParseXdgPortalResponse(okResponse, out int okCode, out IReadOnlyList<string> okPaths));
        Assert.Equal(0, okCode);
        Assert.Equal(2, okPaths.Count);
        Assert.Equal("/home/user/My Report.pdf", okPaths[0]);
        Assert.Equal("/tmp/\u6D4B\u8BD5.txt", okPaths[1]);

        const string cancelResponse = "org.freedesktop.portal.Request.Response (uint32 1, @a{sv} {})";
        Assert.True(LinuxFileDialogProvider.TryParseXdgPortalResponse(cancelResponse, out int cancelCode, out IReadOnlyList<string> cancelPaths));
        Assert.Equal(1, cancelCode);
        Assert.Empty(cancelPaths);

        Assert.False(LinuxFileDialogProvider.TryParseXdgPortalResponse(null, out _, out _));
        Assert.False(LinuxFileDialogProvider.TryParseXdgPortalResponse("not-a-portal-response", out _, out _));

        string variant = LinuxFileDialogProvider.BuildXdgPortalOptionsVariant(
            handleToken: "tok_1",
            allowMultiple: true,
            directoryOnly: false,
            initialDirectory: "/tmp",
            suggestedFileName: "doc",
            defaultExtension: "md",
            filters: new[] { new MacFileDialogFilter("Markdown", "md") });
        Assert.Contains("'handle_token': <'tok_1'>", variant, StringComparison.Ordinal);
        Assert.Contains("'multiple': <true>", variant, StringComparison.Ordinal);
        Assert.Contains("'current_name': <'doc.md'>", variant, StringComparison.Ordinal);

        // 13e. [P1-8] MacPushButton.Command syncs CanExecute -> IsEnabled and executes on Click.
        bool canRun = false;
        int execCount = 0;
        var cmd = new MacRelayCommand(() => execCount++, () => canRun);
        var button = new MacPushButton("Run") { Command = cmd };

        Assert.False(button.IsEnabled);
        button.Click();
        Assert.Equal(0, execCount);

        canRun = true;
        cmd.NotifyCanExecuteChanged();
        Assert.True(button.IsEnabled);

        button.Click();
        Assert.Equal(1, execCount);

        // Typed CommandParameter forwarding.
        string? receivedParam = null;
        var paramCmd = new MacRelayCommand<string>(p => receivedParam = p, p => !string.IsNullOrEmpty(p));
        button.CommandParameter = null;
        button.Command = paramCmd;
        Assert.False(button.IsEnabled);

        button.CommandParameter = "deploy";
        Assert.True(button.IsEnabled);
        button.Click();
        Assert.Equal("deploy", receivedParam);
    }

    [Fact]
    public void ScrollableControls_TreeViewAndMarkdownView_LeaveBoundaryWheelEventsUnhandled()
    {
        // 13f-1. [P2-1] MacTreeView boundary wheel behavior.
        var tree = new MacTreeView { Width = 280f, Height = 120f };
        for (int i = 0; i < 24; i++)
        {
            tree.AddRoot(new MacTreeNode("n" + i, "Node " + i));
        }

        var treeRoot = new MacWindowRoot(MacTheme.Light()) { Content = tree };
        treeRoot.RenderToCanvas(new RecordingCanvas(), new MacSize(360f, 220f));

        Assert.True(tree.MaxScrollOffsetY > 50f);
        Assert.Equal(0f, tree.ScrollOffsetY);

        var treeUpAtTop = new MacScrollEventArgs(tree.Bounds.Center, 0f, deltaY: 1f);
        tree.OnScrollWheel(treeUpAtTop);
        Assert.False(treeUpAtTop.Handled);
        Assert.Equal(0f, tree.ScrollOffsetY);

        var treeDownMid = new MacScrollEventArgs(tree.Bounds.Center, 0f, deltaY: -1f);
        tree.OnScrollWheel(treeDownMid);
        Assert.True(treeDownMid.Handled);
        Assert.True(tree.ScrollOffsetY > 0f);

        tree.ScrollOffsetY = tree.MaxScrollOffsetY;
        var treeDownAtBottom = new MacScrollEventArgs(tree.Bounds.Center, 0f, deltaY: -1f);
        tree.OnScrollWheel(treeDownAtBottom);
        Assert.False(treeDownAtBottom.Handled);

        // 13f-2. [P2-1] MacMarkdownView boundary wheel behavior.
        var mdBuilder = new StringBuilder();
        mdBuilder.AppendLine("# Document Title");
        for (int i = 0; i < 20; i++)
        {
            mdBuilder.AppendLine("Paragraph " + i + ": MacUI.Sharp boundary scroll regression check.");
            mdBuilder.AppendLine();
        }

        var markdownView = new MacMarkdownView(mdBuilder.ToString())
        {
            Width = 300f,
            Height = 120f
        };

        var mdRoot = new MacWindowRoot(MacTheme.Light()) { Content = markdownView };
        mdRoot.RenderToCanvas(new RecordingCanvas(), new MacSize(380f, 220f));

        Assert.True(markdownView.MaxScrollOffsetY > 50f);
        Assert.Equal(0f, markdownView.ScrollOffsetY);

        var mdUpAtTop = new MacScrollEventArgs(markdownView.Bounds.Center, 0f, deltaY: 1f);
        markdownView.OnScrollWheel(mdUpAtTop);
        Assert.False(mdUpAtTop.Handled);
        Assert.Equal(0f, markdownView.ScrollOffsetY);

        var mdDownMid = new MacScrollEventArgs(markdownView.Bounds.Center, 0f, deltaY: -1f);
        markdownView.OnScrollWheel(mdDownMid);
        Assert.True(mdDownMid.Handled);
        Assert.True(markdownView.ScrollOffsetY > 0f);

        markdownView.ScrollTo(markdownView.MaxScrollOffsetY);
        var mdDownAtBottom = new MacScrollEventArgs(markdownView.Bounds.Center, 0f, deltaY: -1f);
        markdownView.OnScrollWheel(mdDownAtBottom);
        Assert.False(mdDownAtBottom.Handled);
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

    private static void AssertNoUnpairedSurrogates(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c))
            {
                Assert.True(
                    i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]),
                    $"Found unpaired high surrogate at UTF-16 index {i} in '{text}'.");
                i++;
            }
            else
            {
                Assert.False(
                    char.IsLowSurrogate(c),
                    $"Found unpaired low surrogate at UTF-16 index {i} in '{text}'.");
            }
        }
    }

    private sealed class VisibilityProbeElement : MacElement
    {
        public List<bool> Notifications { get; } = new();

        protected override void OnEffectiveVisibilityChanged(bool isEffectivelyVisible)
        {
            base.OnEffectiveVisibilityChanged(isEffectivelyVisible);
            Notifications.Add(isEffectivelyVisible);
        }
    }

    private sealed class OverlappingContainer : MacElement
    {
    }

    private sealed class RecordingDropTarget : MacElement
    {
        private readonly MacDragDropEffects _acceptedEffect;

        public RecordingDropTarget(MacDragDropEffects acceptedEffect)
        {
            _acceptedEffect = acceptedEffect;
            AllowDrop = true;
        }

        public int EnterCount { get; private set; }
        public int OverCount { get; private set; }
        public int LeaveCount { get; private set; }
        public int DropCount { get; private set; }
        public string? LastDroppedText { get; private set; }

        public override void OnDragEnter(MacDragEventArgs e)
        {
            EnterCount++;
            e.Effects = _acceptedEffect;
            e.Handled = true;
        }

        public override void OnDragOver(MacDragEventArgs e)
        {
            OverCount++;
            e.Effects = _acceptedEffect;
            e.Handled = true;
        }

        public override void OnDragLeave()
        {
            LeaveCount++;
        }

        public override void OnDrop(MacDragEventArgs e)
        {
            DropCount++;
            LastDroppedText = e.Data.Text;
            e.Effects = _acceptedEffect;
            e.Handled = true;
        }
    }

    private sealed class KeyProbeElement : MacElement
    {
        private readonly string _tag;
        private readonly List<string> _log;

        public KeyProbeElement(string tag, List<string> log)
        {
            _tag = tag;
            _log = log;
        }

        public bool HandlePreview { get; set; }
        public bool HandleBubble { get; set; }

        public override void OnPreviewKeyDown(MacKeyEventArgs e)
        {
            _log.Add(_tag + ":Preview");
            if (HandlePreview)
                e.Handled = true;
        }

        public override void OnKeyDown(MacKeyEventArgs e)
        {
            _log.Add(_tag + ":KeyDown");
            if (HandleBubble)
                e.Handled = true;
        }
    }

    private sealed class ValidatableUserViewModel : MacBindableValidationObject
    {
        private string _name = string.Empty;
        private string _email = string.Empty;

        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value ?? string.Empty);
        }

        public string Email
        {
            get => _email;
            set => SetProperty(ref _email, value ?? string.Empty);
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

    private sealed class TestNativeChildHost : IMacNativeChildHost
    {
        public int AttachCount { get; private set; }
        public int DetachCount { get; private set; }
        public IntPtr LastHandle { get; private set; }
        public MacRect LastBounds { get; private set; } = MacRect.Empty;
        public bool LastVisible { get; private set; }

        public bool AttachChildHandle(IntPtr childHandle)
        {
            AttachCount++;
            LastHandle = childHandle;
            return childHandle != IntPtr.Zero;
        }

        public void UpdateChildBounds(IntPtr childHandle, MacRect physicalPixelBounds, bool visible)
        {
            LastHandle = childHandle;
            LastBounds = physicalPixelBounds;
            LastVisible = visible;
        }

        public void DetachChildHandle(IntPtr childHandle)
        {
            DetachCount++;
            LastHandle = childHandle;
        }
    }

    private sealed class TestOsPopupHost : IOsPopupHostCapability
    {
        public bool SupportsOsTopLevelPopups => true;
        public List<TestOsPopupWindow> CreatedPopups { get; } = new();

        public IOsPopupWindow? CreateOsPopup(MacRect dipBoundsRelativeToOwner)
        {
            var popup = new TestOsPopupWindow(dipBoundsRelativeToOwner);
            CreatedPopups.Add(popup);
            return popup;
        }
    }

    private sealed class TestOsPopupWindow : IOsPopupWindow
    {
        public TestOsPopupWindow(MacRect initialBounds)
        {
            BoundsRelativeToOwner = initialBounds;
        }

        public MacRect BoundsRelativeToOwner { get; private set; }
        public bool IsVisible { get; private set; }
        public int ShowCount { get; private set; }
        public int HideCount { get; private set; }
        public int InvalidateCount { get; private set; }
        public int DisposeCount { get; private set; }

        public void UpdateBounds(MacRect dipBoundsRelativeToOwner) => BoundsRelativeToOwner = dipBoundsRelativeToOwner;

        public void Show()
        {
            IsVisible = true;
            ShowCount++;
        }

        public void Hide()
        {
            IsVisible = false;
            HideCount++;
        }

        public void Invalidate() => InvalidateCount++;

        public void Dispose()
        {
            IsVisible = false;
            DisposeCount++;
        }

        public void RaiseRenderFrame(IMacCanvas canvas, MacSize size, float dpiScale) =>
            RenderFrame?.Invoke(canvas, size, dpiScale);

        public void RaiseDismissRequested() => DismissRequested?.Invoke();

        public event Action<IMacCanvas, MacSize, float>? RenderFrame;
        public event Action<MacPointerEventArgs>? PointerMoved { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerPressed { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerReleased { add { } remove { } }
        public event Action<MacScrollEventArgs>? ScrollWheel { add { } remove { } }
        public event Action? PointerExited { add { } remove { } }
        public event Action? DismissRequested;
    }

    private sealed class TestScreenProvider : IMacScreenProvider
    {
        private readonly IReadOnlyList<MacScreenInfo> _screens;

        public TestScreenProvider(IReadOnlyList<MacScreenInfo> screens)
        {
            _screens = screens;
        }

        public IReadOnlyList<MacScreenInfo> GetAllScreens() => _screens;

        public MacScreenInfo? GetScreenFromWindow(IntPtr nativeHandle) =>
            _screens.Count > 0 ? _screens[0] : null;

        public MacScreenInfo? GetScreenFromPoint(MacPoint screenPoint)
        {
            for (int i = 0; i < _screens.Count; i++)
            {
                if (_screens[i].Bounds.Contains(screenPoint))
                    return _screens[i];
            }

            return null;
        }
    }

    private sealed class TestPlatformHost : IPlatformHost
    {
        public string PlatformName => "TestHost";

        public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null) =>
            new TestV05PlatformWindow();

        public void Run(IPlatformWindow mainWindow) { }
        public void RequestExit() { }
        public void PostToUiThread(Action action) => action?.Invoke();
        public void Dispose() { }
    }

    private sealed class TestV05PlatformWindow : IPlatformWindow, IAdvancedWindowCapability, IPointerCaptureLossCapability
    {
        public IntPtr NativeHandle => new IntPtr(0x5050);
        public MacSize ClientSize { get; private set; } = new(600f, 400f);
        public float DpiScale { get; set; } = 1f;
        public MacWindowState WindowState => IsFullscreen ? MacWindowState.Fullscreen : MacWindowState.Normal;
        public bool IsActive => true;
        public bool SupportsPerPixelTransparency => true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend => RenderBackendType.Software;
        public string RendererDescription => "TestV05Software";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "TestV05Software", Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; }
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost { get; set; }
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

        public MacPoint Position { get; set; } = MacPoint.Zero;
        public bool IsFullscreen { get; private set; }
        public bool TopMost { get; set; }
        public bool ShowInTaskbar { get; set; } = true;
        public float WindowOpacity { get; set; } = 1f;
        public bool ClickThrough { get; set; }
        public bool CanMinimize { get; set; } = true;
        public bool CanMaximize { get; set; } = true;
        public MacThemeMode SystemThemeMode { get; set; } = MacThemeMode.Light;
        public int QuerySystemThemeCount { get; private set; }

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
        public void Resize(double logicalWidth, double logicalHeight) => ClientSize = new MacSize((float)logicalWidth, (float)logicalHeight);
        public void Hide() { }
        public void Activate() { }
        public void Restore() => IsFullscreen = false;
        public void SetFullscreen(bool fullscreen) => IsFullscreen = fullscreen;

        public MacThemeMode QueryCurrentSystemThemeMode()
        {
            QuerySystemThemeCount++;
            return SystemThemeMode;
        }

        public void Dispose() { }

        public void RaisePointerPressed(MacPointerEventArgs args) => PointerPressed?.Invoke(args);
        public void RaisePointerReleased(MacPointerEventArgs args) => PointerReleased?.Invoke(args);

        public event Action<IMacCanvas, MacSize, float>? RenderFrame { add { } remove { } }
        public event Action<MacSize>? Resized { add { } remove { } }
        public event Action<float>? DpiChanged { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerMoved { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerPressed;
        public event Action<MacPointerEventArgs>? PointerReleased;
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
        public event Action? PointerCaptureLost { add { } remove { } }
    }
}
