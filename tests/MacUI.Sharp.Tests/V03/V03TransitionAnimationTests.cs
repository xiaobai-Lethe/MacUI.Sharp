using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.V03;

/// <summary>
/// Comprehensive V0.3 transition animation test suite covering <see cref="MacPageTransitionEvaluator"/>,
/// <see cref="IMacCanvas.SaveLayer"/> (RecordingCanvas and offscreen SkiaMacCanvas),
/// <see cref="MacTransitionContentControl"/>, <see cref="MacTabView"/> directional tab transitions,
/// <see cref="MacWindowRoot"/> overlay enter/exit and theme veil transitions,
/// <see cref="MacPopupLayer"/> pop-in animations, and <see cref="MacConfig"/> transition &amp; ReduceMotion settings.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V03TransitionAnimationTests
{
    [Fact]
    public void MacPageTransitionEvaluator_AllEightKinds_StartMidAndEndValuesAreValidAndBounded()
    {
        Array allValues = Enum.GetValues(typeof(MacPageTransitionKind));
        Assert.Equal(8, allValues.Length);

        var boundsSize = new MacSize(800f, 600f);
        float[] samplePoints = { 0f, 0.5f, 1.0f };
        MacTransitionDirection[] directions = { MacTransitionDirection.Forward, MacTransitionDirection.Backward };

        foreach (object rawValue in allValues)
        {
            var kind = (MacPageTransitionKind)rawValue;

            for (int d = 0; d < directions.Length; d++)
            {
                MacTransitionDirection direction = directions[d];

                for (int pIdx = 0; pIdx < samplePoints.Length; pIdx++)
                {
                    float p = samplePoints[pIdx];
                    MacTransitionFrameTransform frame = MacPageTransitionEvaluator.Evaluate(
                        kind,
                        p,
                        boundsSize,
                        direction,
                        distanceDip: 44f);

                    AssertFiniteAndBounded(frame, kind, p);

                    if (kind == MacPageTransitionKind.None || p >= 1.0f)
                    {
                        AssertSettled(frame);
                    }
                    else if (p <= 0f)
                    {
                        Assert.Equal(1f, frame.OutgoingOpacity, 4);
                        Assert.Equal(0f, frame.IncomingOpacity, 4);
                    }
                }
            }
        }

        // Verify EaseOutBack endpoints and subtle overshoot behavior
        Assert.Equal(0f, MacPageTransitionEvaluator.EaseOutBack(0f), 4);
        Assert.Equal(1f, MacPageTransitionEvaluator.EaseOutBack(1f), 4);
        float overshootSample = MacPageTransitionEvaluator.EaseOutBack(0.65f, overshoot: 0.75f);
        Assert.True(overshootSample > 1.0f && overshootSample < 1.15f,
            string.Format(CultureInfo.InvariantCulture, "Expected subtle spring overshoot > 1.0, got {0}", overshootSample));

        // Verify NaN / out-of-range progress clamps safely
        AssertSettled(MacPageTransitionEvaluator.Evaluate(MacPageTransitionKind.CrossFade, float.NaN, boundsSize));
        AssertSettled(MacPageTransitionEvaluator.Evaluate(MacPageTransitionKind.SlideHorizontal, 2.5f, boundsSize));
    }

    [Fact]
    public void MacPageTransitionEvaluator_DirectionalSlides_ReverseSignForForwardVsBackward()
    {
        var boundsSize = new MacSize(640f, 480f);
        const float progress = 0.25f;

        // 1. SlideHorizontal: X offsets strictly invert sign
        MacTransitionFrameTransform horizFwd = MacPageTransitionEvaluator.Evaluate(
            MacPageTransitionKind.SlideHorizontal, progress, boundsSize, MacTransitionDirection.Forward, 40f);
        MacTransitionFrameTransform horizBwd = MacPageTransitionEvaluator.Evaluate(
            MacPageTransitionKind.SlideHorizontal, progress, boundsSize, MacTransitionDirection.Backward, 40f);

        Assert.True(horizFwd.OutgoingOffsetX < 0f);
        Assert.True(horizFwd.IncomingOffsetX > 0f);
        Assert.True(horizBwd.OutgoingOffsetX > 0f);
        Assert.True(horizBwd.IncomingOffsetX < 0f);
        Assert.Equal(-horizFwd.OutgoingOffsetX, horizBwd.OutgoingOffsetX, 4);
        Assert.Equal(-horizFwd.IncomingOffsetX, horizBwd.IncomingOffsetX, 4);

        // 2. SlideVertical: Y offsets strictly invert sign
        MacTransitionFrameTransform vertFwd = MacPageTransitionEvaluator.Evaluate(
            MacPageTransitionKind.SlideVertical, progress, boundsSize, MacTransitionDirection.Forward, 40f);
        MacTransitionFrameTransform vertBwd = MacPageTransitionEvaluator.Evaluate(
            MacPageTransitionKind.SlideVertical, progress, boundsSize, MacTransitionDirection.Backward, 40f);

        Assert.True(vertFwd.OutgoingOffsetY < 0f);
        Assert.True(vertFwd.IncomingOffsetY > 0f);
        Assert.True(vertBwd.OutgoingOffsetY > 0f);
        Assert.True(vertBwd.IncomingOffsetY < 0f);
        Assert.Equal(-vertFwd.OutgoingOffsetY, vertBwd.OutgoingOffsetY, 4);
        Assert.Equal(-vertFwd.IncomingOffsetY, vertBwd.IncomingOffsetY, 4);

        // 3. SpringReveal: vertical spring offsets invert sign
        MacTransitionFrameTransform springFwd = MacPageTransitionEvaluator.Evaluate(
            MacPageTransitionKind.SpringReveal, progress, boundsSize, MacTransitionDirection.Forward, 40f);
        MacTransitionFrameTransform springBwd = MacPageTransitionEvaluator.Evaluate(
            MacPageTransitionKind.SpringReveal, progress, boundsSize, MacTransitionDirection.Backward, 40f);

        Assert.True(springFwd.OutgoingOffsetY < 0f);
        Assert.True(springFwd.IncomingOffsetY > 0f);
        Assert.True(springBwd.OutgoingOffsetY > 0f);
        Assert.True(springBwd.IncomingOffsetY < 0f);
        Assert.Equal(-springFwd.OutgoingOffsetY, springBwd.OutgoingOffsetY, 4);
        Assert.Equal(-springFwd.IncomingOffsetY, springBwd.IncomingOffsetY, 4);

        // 4. ScalePush: depth push vs pop inverts horizontal travel and receding scale role
        MacTransitionFrameTransform pushFwd = MacPageTransitionEvaluator.Evaluate(
            MacPageTransitionKind.ScalePush, progress, boundsSize, MacTransitionDirection.Forward, 40f);
        MacTransitionFrameTransform pushBwd = MacPageTransitionEvaluator.Evaluate(
            MacPageTransitionKind.ScalePush, progress, boundsSize, MacTransitionDirection.Backward, 40f);

        Assert.True(pushFwd.OutgoingOffsetX < 0f);
        Assert.True(pushFwd.IncomingOffsetX > 0f);
        Assert.True(pushFwd.OutgoingScaleX < 1f);
        Assert.Equal(1f, pushFwd.IncomingScaleX, 4);

        Assert.True(pushBwd.OutgoingOffsetX > 0f);
        Assert.True(pushBwd.IncomingOffsetX < 0f);
        Assert.Equal(1f, pushBwd.OutgoingScaleX, 4);
        Assert.True(pushBwd.IncomingScaleX < 1f);
    }

    [Fact]
    public void IMacCanvas_SaveLayer_RecordingAndSkiaCanvas_KeepBalancedSaveDepthAndRenderOffscreen()
    {
        // Part A: RecordingCanvas SaveLayer / Save / Restore depth balance
        var recording = new RecordingCanvas();
        var layerBounds = new MacRect(10f, 12f, 120f, 80f);

        recording.SaveLayer(0.5f, layerBounds);
        Assert.Equal(1, recording.SaveDepth);
        recording.Save();
        Assert.Equal(2, recording.SaveDepth);
        recording.DrawRect(layerBounds, new MacSolidBrush(MacColor.FromRgba(0, 122, 255, 255)));
        recording.Restore();
        Assert.Equal(1, recording.SaveDepth);
        recording.Restore();
        Assert.Equal(0, recording.SaveDepth);

        Assert.Equal(1, recording.CountCommands(nameof(IMacCanvas.SaveLayer)));
        Assert.Equal(1, recording.CountCommands(nameof(IMacCanvas.Save)));
        Assert.Equal(2, recording.CountCommands(nameof(IMacCanvas.Restore)));

        DrawRecord saveLayerRecord = recording.Records[0];
        Assert.Equal(nameof(IMacCanvas.SaveLayer), saveLayerRecord.Command);
        Assert.Equal(layerBounds, saveLayerRecord.Bounds);
        Assert.NotNull(saveLayerRecord.Detail);
        Assert.Contains("opacity=0.5", saveLayerRecord.Detail!, StringComparison.Ordinal);

        // ApplyLayerTransform pairs SaveLayer + Translate + Scale + Restore cleanly
        recording.Reset();
        bool contentRendered = false;
        MacPageTransitionEvaluator.ApplyLayerTransform(
            recording,
            layerBounds,
            opacity: 0.45f,
            offsetX: 16f,
            offsetY: -8f,
            scaleX: 0.96f,
            scaleY: 0.96f,
            renderContent: () =>
            {
                contentRendered = true;
                recording.DrawRect(layerBounds, new MacSolidBrush(MacColor.White));
            });

        Assert.True(contentRendered);
        Assert.Equal(0, recording.SaveDepth);
        Assert.Equal(1, recording.CountCommands(nameof(IMacCanvas.SaveLayer)));
        Assert.True(recording.HasCommand(nameof(IMacCanvas.Translate)));
        Assert.True(recording.HasCommand(nameof(IMacCanvas.Scale)));
        Assert.Equal(1, recording.CountCommands(nameof(IMacCanvas.Restore)));

        // Zero-opacity layer skips render callback completely without pushing a layer
        recording.Reset();
        bool zeroOpacityRendered = false;
        MacPageTransitionEvaluator.ApplyLayerTransform(
            recording,
            layerBounds,
            opacity: 0f,
            offsetX: 0f,
            offsetY: 0f,
            scaleX: 1f,
            scaleY: 1f,
            renderContent: () => zeroOpacityRendered = true);
        Assert.False(zeroOpacityRendered);
        Assert.Equal(0, recording.SaveDepth);
        Assert.Empty(recording.Records);

        // Part B: Real SkiaSurfaceHost offscreen software rendering with SaveLayer(0.5f, rect)
        const int width = 64;
        const int height = 64;
        using SkiaSurfaceHost surfaceHost = SkiaSurfaceHost.CreateSoftware(width, height);
        using (SkiaMacCanvas skiaCanvas = surfaceHost.CreateCanvas())
        {
            int baseSaveCount = skiaCanvas.NativeCanvas.SaveCount;
            skiaCanvas.Clear(MacColor.Transparent);

            skiaCanvas.SaveLayer(0.5f, new MacRect(0f, 0f, width, height));
            Assert.True(skiaCanvas.NativeCanvas.SaveCount > baseSaveCount);

            skiaCanvas.DrawRect(
                new MacRect(8f, 8f, 48f, 48f),
                new MacSolidBrush(MacColor.FromRgba(255, 0, 0, 255)));

            skiaCanvas.Restore();
            Assert.Equal(baseSaveCount, skiaCanvas.NativeCanvas.SaveCount);

            // Also verify full-opacity fast path and unbounded SaveLayer stay balanced
            skiaCanvas.SaveLayer(1.0f);
            skiaCanvas.Restore();
            Assert.Equal(baseSaveCount, skiaCanvas.NativeCanvas.SaveCount);

            skiaCanvas.SaveLayer(0.5f, bounds: null);
            skiaCanvas.Restore();
            Assert.Equal(baseSaveCount, skiaCanvas.NativeCanvas.SaveCount);
        }

        surfaceHost.Flush();
        byte[] pixels = surfaceHost.CopyPixelsBgra();
        Assert.Equal(width * height * 4, pixels.Length);

        // Center pixel (32, 32) should have ~50% premultiplied red & alpha
        int centerOffset = (32 * width + 32) * 4;
        byte centerB = pixels[centerOffset + 0];
        byte centerG = pixels[centerOffset + 1];
        byte centerR = pixels[centerOffset + 2];
        byte centerA = pixels[centerOffset + 3];

        Assert.Equal((byte)0, centerB);
        Assert.Equal((byte)0, centerG);
        Assert.InRange(centerA, (byte)118, (byte)138);
        Assert.InRange(centerR, (byte)118, (byte)138);

        // Outer corner (2, 2) remains transparent
        int cornerOffset = (2 * width + 2) * 4;
        Assert.Equal((byte)0, pixels[cornerOffset + 3]);
    }

    [Fact]
    public void MacTransitionContentControl_AnimatesOutgoingAndIncoming_CompletesAndFiresEvent()
    {
        try
        {
            MacConfig.ResetDefaults();

            var pageA = new MacPushButton("Page A");
            var pageB = new MacPushButton("Page B");

            var host = new MacTransitionContentControl(pageA)
            {
                Transition = MacPageTransitionKind.SlideHorizontal,
                DurationSeconds = 0.28
            };

            var size = new MacSize(400f, 260f);
            var rect = new MacRect(0f, 0f, size.Width, size.Height);
            var canvas = new RecordingCanvas();

            // First render establishes baseline so subsequent transitions animate
            host.Measure(size);
            host.Arrange(rect);
            host.Render(canvas);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.False(host.IsTransitioning);
            Assert.False(host.HasActiveAnimation);

            int completedEvents = 0;
            host.TransitionCompleted += () => completedEvents++;

            // Trigger transition A -> B
            host.TransitionTo(pageB, MacTransitionDirection.Forward);
            Assert.Same(pageB, host.Content);
            Assert.True(host.IsTransitioning);
            Assert.True(host.HasActiveAnimation);
            Assert.Equal(0f, host.TransitionProgress, 4);
            Assert.Equal(2, host.Children.Count);

            host.Measure(size);
            host.Arrange(rect);

            // HitTest must route to incoming pageB and completely ignore outgoing pageA
            MacPoint center = rect.Center;
            MacElement? activeHit = host.HitTest(center);
            Assert.Same(pageB, activeHit);
            Assert.NotSame(pageA, activeHit);

            pageB.IsHitTestVisible = false;
            MacElement? hitWithCurrentDisabled = host.HitTest(center);
            Assert.Same(host, hitWithCurrentDisabled);
            Assert.NotSame(pageA, hitWithCurrentDisabled);
            pageB.IsHitTestVisible = true;

            // Step to p = 0.25 where both outgoing (~0.34) and incoming (~0.58) use SaveLayer
            host.OnAnimationTick(0.07);
            Assert.True(host.IsTransitioning);
            Assert.InRange(host.TransitionProgress, 0.20f, 0.30f);
            Assert.Equal(0, completedEvents);

            canvas.Reset();
            host.Render(canvas);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.True(canvas.CountCommands(nameof(IMacCanvas.SaveLayer)) >= 2,
                "Expected SaveLayer draw calls for both outgoing and incoming views.");

            // Step past duration -> transition completes, fires event, and removes outgoing child
            host.OnAnimationTick(0.25);
            Assert.False(host.IsTransitioning);
            Assert.False(host.HasActiveAnimation);
            Assert.Equal(1f, host.TransitionProgress, 4);
            Assert.Equal(1, completedEvents);
            Assert.Single(host.Children);
            Assert.Same(pageB, host.Children[0]);
            Assert.Null(pageA.Parent);

            // Settled render no longer allocates SaveLayer
            canvas.Reset();
            host.Render(canvas);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.False(canvas.HasCommand(nameof(IMacCanvas.SaveLayer)));
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public void MacTransitionContentControl_RapidInterruptAndSnapTransition_NeverLeaksOutgoingChildren()
    {
        try
        {
            MacConfig.ResetDefaults();

            var pageA = new MacLabel("Page A");
            var pageB = new MacLabel("Page B");
            var pageC = new MacLabel("Page C");
            var pageD = new MacLabel("Page D");

            var host = new MacTransitionContentControl(pageA)
            {
                Transition = MacPageTransitionKind.ScalePush,
                DurationSeconds = 0.30
            };

            var size = new MacSize(420f, 280f);
            var rect = new MacRect(0f, 0f, size.Width, size.Height);
            var canvas = new RecordingCanvas();

            host.Measure(size);
            host.Arrange(rect);
            host.Render(canvas);

            int completedCount = 0;
            host.TransitionCompleted += () => completedCount++;

            // Rapidly switch A -> B -> C -> D mid-flight
            host.TransitionTo(pageB, MacTransitionDirection.Forward);
            Assert.True(host.IsTransitioning);
            Assert.Equal(2, host.Children.Count);

            host.OnAnimationTick(0.05);
            host.TransitionTo(pageC, MacTransitionDirection.Forward);
            Assert.Null(pageA.Parent);
            Assert.Equal(2, host.Children.Count);
            Assert.Same(pageC, host.Content);

            host.OnAnimationTick(0.05);
            host.TransitionTo(pageD, MacTransitionDirection.Backward);
            Assert.Null(pageB.Parent);
            Assert.Equal(2, host.Children.Count);
            Assert.Same(pageD, host.Content);

            host.Measure(size);
            host.Arrange(rect);
            canvas.Reset();
            host.Render(canvas);
            Assert.Equal(0, canvas.SaveDepth);

            // SnapTransition settles immediately, removes pageC, and raises TransitionCompleted once
            host.SnapTransition();
            Assert.False(host.IsTransitioning);
            Assert.False(host.HasActiveAnimation);
            Assert.Equal(1f, host.TransitionProgress, 4);
            Assert.Single(host.Children);
            Assert.Same(pageD, host.Children[0]);
            Assert.Null(pageC.Parent);
            Assert.Equal(1, completedCount);

            // Repeated SnapTransition is a safe no-op
            host.SnapTransition();
            Assert.Equal(1, completedCount);
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public void MacTransitionContentControl_ReduceMotionAndNoneKind_SwitchImmediatelyWithoutAnimation()
    {
        try
        {
            MacConfig.ResetDefaults();

            var pageA = new MacLabel("Page A");
            var pageB = new MacLabel("Page B");
            var pageC = new MacLabel("Page C");
            var pageD = new MacLabel("Page D");

            var host = new MacTransitionContentControl(pageA)
            {
                Transition = MacPageTransitionKind.SpringReveal,
                DurationSeconds = 0.28
            };

            var size = new MacSize(360f, 220f);
            var rect = new MacRect(0f, 0f, size.Width, size.Height);
            var canvas = new RecordingCanvas();

            host.Measure(size);
            host.Arrange(rect);
            host.Render(canvas);

            // 1. ReduceMotion = true bypasses animation completely
            MacConfig.ReduceMotion = true;
            host.TransitionTo(pageB, MacTransitionDirection.Forward);
            Assert.False(host.IsTransitioning);
            Assert.False(host.HasActiveAnimation);
            Assert.Same(pageB, host.Content);
            Assert.Single(host.Children);
            Assert.Null(pageA.Parent);

            // 2. AnimationEnabled = false also switches immediately
            MacConfig.ReduceMotion = false;
            MacConfig.AnimationEnabled = false;
            host.TransitionTo(pageC, MacTransitionDirection.Forward);
            Assert.False(host.IsTransitioning);
            Assert.False(host.HasActiveAnimation);
            Assert.Same(pageC, host.Content);
            Assert.Single(host.Children);
            Assert.Null(pageB.Parent);

            // 3. MacPageTransitionKind.None switches immediately even when global animations are enabled
            MacConfig.ResetDefaults();
            host.Transition = MacPageTransitionKind.None;
            host.TransitionTo(pageD, MacTransitionDirection.Forward);
            Assert.False(host.IsTransitioning);
            Assert.False(host.HasActiveAnimation);
            Assert.Same(pageD, host.Content);
            Assert.Single(host.Children);
            Assert.Null(pageC.Parent);
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public void MacTabView_DirectionalContentTransition_AnimatesForwardBackwardAndSnapsCleanly()
    {
        try
        {
            MacConfig.ResetDefaults();

            var tabView = new MacTabView
            {
                ContentTransition = MacPageTransitionKind.SlideHorizontal,
                TransitionDurationSeconds = 0.24
            };
            tabView.AddTab("general", "General", new MacLabel("General Settings"));
            tabView.AddTab("appearance", "Appearance", new MacLabel("Appearance Settings"));
            tabView.AddTab("shortcuts", "Shortcuts", new MacLabel("Keyboard Shortcuts"));

            var size = new MacSize(520f, 300f);
            var rect = new MacRect(0f, 0f, size.Width, size.Height);
            var canvas = new RecordingCanvas();

            // First render completes initialization
            tabView.Measure(size);
            tabView.Arrange(rect);
            tabView.Render(canvas);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.False(tabView.IsContentTransitioning);
            Assert.False(tabView.HasActiveAnimation);

            // Forward switch: tab 0 -> tab 1
            tabView.SelectTab(1);
            Assert.Equal(1, tabView.SelectedIndex);
            Assert.True(tabView.IsContentTransitioning);
            Assert.True(tabView.HasActiveAnimation);

            tabView.Measure(size);
            tabView.Arrange(rect);
            tabView.OnAnimationTick(0.06); // p = 0.25

            canvas.Reset();
            tabView.Render(canvas);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.True(canvas.HasCommand(nameof(IMacCanvas.SaveLayer)));
            Assert.True(canvas.HasCommand(nameof(IMacCanvas.Translate)));

            // Advance past duration -> transition completes cleanly
            tabView.OnAnimationTick(0.22);
            Assert.False(tabView.IsContentTransitioning);
            Assert.False(tabView.HasActiveAnimation);

            // Backward switch: tab 1 -> tab 0
            tabView.SelectTab(0);
            Assert.Equal(0, tabView.SelectedIndex);
            Assert.True(tabView.IsContentTransitioning);
            Assert.True(tabView.HasActiveAnimation);

            tabView.Measure(size);
            tabView.Arrange(rect);
            tabView.OnAnimationTick(0.06);

            canvas.Reset();
            tabView.Render(canvas);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.True(canvas.HasCommand(nameof(IMacCanvas.SaveLayer)));

            // SnapAnimation settles immediately
            tabView.SnapAnimation();
            Assert.False(tabView.IsContentTransitioning);
            Assert.False(tabView.HasActiveAnimation);
            Assert.False(tabView.Header.HasActiveAnimation);

            canvas.Reset();
            tabView.Render(canvas);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.False(canvas.HasCommand(nameof(IMacCanvas.SaveLayer)));
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public void MacWindowRoot_OverlayEnterExitAnimations_KeepImmediateActiveOverlayNullAndBalancedDepth()
    {
        try
        {
            MacConfig.ResetDefaults();

            var root = new MacWindowRoot(MacTheme.Light())
            {
                Content = new MacLabel("Main Workspace")
            };
            var viewport = new MacSize(800f, 520f);
            var canvas = new RecordingCanvas();

            // Render first frame so overlay enter/exit animations activate
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.False(root.HasActiveAnimation);

            // 1. Show alert overlay -> enters with spring scale + SaveLayer
            var alert = new MacAlertDialog("Delete File", "Move item to Trash?", "Move", "Cancel");
            root.ShowOverlay(alert);
            Assert.Same(alert, root.ActiveOverlay);
            Assert.True(root.HasActiveAnimation);
            Assert.True(root.HasPendingRender);

            root.StepAnimations(0.08);
            canvas.Reset();
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.True(canvas.HasCommand(nameof(IMacCanvas.SaveLayer)));

            // Complete enter animation (> 0.22s)
            root.StepAnimations(0.20);
            Assert.False(root.HasActiveAnimation);
            canvas.Reset();
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);

            // 2. DismissOverlay sets ActiveOverlay == null immediately while exit animation runs
            root.DismissOverlay();
            Assert.Null(root.ActiveOverlay);
            Assert.True(root.HasActiveAnimation);
            Assert.Same(root, alert.Parent);

            root.StepAnimations(0.06);
            canvas.Reset();
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.True(canvas.HasCommand(nameof(IMacCanvas.SaveLayer)));

            // 3. Showing a new sheet overlay mid-exit immediately cancels the previous exiting alert
            var sheet = new MacSheet("Export Settings", "Choose format")
            {
                Content = new MacLabel("PNG / PDF")
            };
            root.ShowOverlay(sheet);
            Assert.Null(alert.Parent);
            Assert.Same(sheet, root.ActiveOverlay);
            Assert.True(root.HasActiveAnimation);

            root.StepAnimations(0.08);
            canvas.Reset();
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.True(canvas.HasCommand(nameof(IMacCanvas.SaveLayer)));

            // Dismiss sheet and let exit finish cleanly
            root.DismissOverlay();
            Assert.Null(root.ActiveOverlay);
            Assert.True(root.HasActiveAnimation);

            root.StepAnimations(0.06);
            canvas.Reset();
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.True(canvas.HasCommand(nameof(IMacCanvas.SaveLayer)));

            root.StepAnimations(0.15);
            Assert.Null(sheet.Parent);
            Assert.False(root.HasActiveAnimation);

            canvas.Reset();
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.False(root.HasPendingRender);
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public void MacWindowRoot_ThemeSwitchVeil_AnimatesWhenEnabledAndSkipsWhenReduceMotion()
    {
        try
        {
            MacConfig.ResetDefaults();

            var root = new MacWindowRoot(MacTheme.Light())
            {
                Content = new MacLabel("Theme Switch Surface")
            };
            var viewport = new MacSize(640f, 400f);
            var canvas = new RecordingCanvas();

            // Baseline initial frame
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.False(root.HasActiveAnimation);
            Assert.False(root.HasPendingRender);

            // Runtime Light -> Dark triggers smooth fading theme veil
            root.Theme = MacTheme.Dark();
            Assert.True(root.HasActiveAnimation);
            Assert.True(root.HasPendingRender);

            root.StepAnimations(0.08);
            canvas.Reset();
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.True(root.HasActiveAnimation);

            // Stepping past 0.22s settles veil completely and clears HasPendingRender after render
            root.StepAnimations(0.20);
            Assert.False(root.HasActiveAnimation);

            canvas.Reset();
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.False(root.HasPendingRender);

            // ReduceMotion = true skips theme veil animation cleanly
            MacConfig.ReduceMotion = true;
            root.Theme = MacTheme.Light();
            Assert.False(root.HasActiveAnimation);

            canvas.Reset();
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.False(root.HasPendingRender);

            // EnableThemeTransition = false also skips theme veil animation
            MacConfig.ReduceMotion = false;
            MacConfig.EnableThemeTransition = false;
            root.Theme = MacTheme.Dark();
            Assert.False(root.HasActiveAnimation);

            canvas.Reset();
            root.RenderToCanvas(canvas, viewport);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.False(root.HasPendingRender);
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public void MacPopupLayer_PopInAnimation_TicksToSettledWithBalancedSaveDepth()
    {
        try
        {
            MacConfig.ResetDefaults();

            var popupLayer = new MacPopupLayer();
            var viewportSize = new MacSize(640f, 400f);
            var viewportRect = new MacRect(0f, 0f, viewportSize.Width, viewportSize.Height);
            popupLayer.Measure(viewportSize);
            popupLayer.Arrange(viewportRect);

            var menuContent = new MacLabel("Popup Menu") { Width = 160f, Height = 80f };
            MacPopupEntry entry = popupLayer.Open(
                menuContent,
                new MacRect(48f, 48f, 100f, 28f),
                MacPopupPlacement.BottomStart);

            Assert.True(entry.IsOpen);
            Assert.True(popupLayer.HasOpenPopups);
            Assert.True(popupLayer.HasActiveAnimation);

            // Mid-entrance frame renders with SaveLayer + Scale and balanced SaveDepth
            popupLayer.OnAnimationTick(0.06);
            Assert.True(popupLayer.HasActiveAnimation);

            var canvas = new RecordingCanvas();
            popupLayer.Render(canvas);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.True(canvas.HasCommand(nameof(IMacCanvas.SaveLayer)));
            Assert.True(canvas.HasCommand(nameof(IMacCanvas.Scale)));

            // Tick past 0.16s entrance duration -> settles cleanly
            popupLayer.OnAnimationTick(0.14);
            Assert.False(popupLayer.HasActiveAnimation);

            canvas.Reset();
            popupLayer.Render(canvas);
            Assert.Equal(0, canvas.SaveDepth);
            Assert.False(canvas.HasCommand(nameof(IMacCanvas.SaveLayer)));

            // Second popup snaps immediately on SnapAnimations()
            var popoverContent = new MacLabel("Quick Popover") { Width = 140f, Height = 64f };
            popupLayer.Open(popoverContent, new MacRect(180f, 90f, 80f, 28f));
            Assert.True(popupLayer.HasActiveAnimation);

            popupLayer.SnapAnimations();
            Assert.False(popupLayer.HasActiveAnimation);

            // ReduceMotion opens without pop-in animation
            popupLayer.CloseAll();
            MacConfig.ReduceMotion = true;
            popupLayer.Open(new MacLabel("Instant Popup") { Width = 120f, Height = 48f }, new MacRect(20f, 20f, 80f, 24f));
            Assert.False(popupLayer.HasActiveAnimation);
        }
        finally
        {
            MacConfig.ResetDefaults();
        }
    }

    [Fact]
    public void MacConfig_PageTransitionAndReduceMotion_NotifySubscribersAndResetCleanly()
    {
        var transitionEvents = new List<(MacPageTransitionKind Kind, double Duration)>();
        var reduceMotionEvents = new List<bool>();

        void OnPageTransitionChanged(MacPageTransitionKind kind, double duration) =>
            transitionEvents.Add((kind, duration));
        void OnReduceMotionChanged(bool reduced) =>
            reduceMotionEvents.Add(reduced);

        try
        {
            MacConfig.ResetDefaults();

            // Verify defaults
            Assert.Equal(MacPageTransitionKind.SlideVertical, MacConfig.DefaultPageTransition);
            Assert.Equal(0.28, MacConfig.PageTransitionDurationSeconds, 4);
            Assert.False(MacConfig.ReduceMotion);
            Assert.True(MacConfig.EnableThemeTransition);

            MacConfig.PageTransitionChanged += OnPageTransitionChanged;
            MacConfig.ReduceMotionChanged += OnReduceMotionChanged;

            // Update page transition & verify notification + idempotency
            MacConfig.SetPageTransition(MacPageTransitionKind.ScalePush, 0.42);
            Assert.Equal(MacPageTransitionKind.ScalePush, MacConfig.DefaultPageTransition);
            Assert.Equal(0.42, MacConfig.PageTransitionDurationSeconds, 4);
            Assert.Single(transitionEvents);
            Assert.Equal(MacPageTransitionKind.ScalePush, transitionEvents[0].Kind);
            Assert.Equal(0.42, transitionEvents[0].Duration, 4);

            // Setting identical values does not re-notify
            MacConfig.SetPageTransition(MacPageTransitionKind.ScalePush, 0.42);
            Assert.Single(transitionEvents);

            // Verify duration clamping [0.06 .. 1.5] and NaN fallback to 0.28
            MacConfig.SetPageTransition(MacPageTransitionKind.SpringReveal, 0.001);
            Assert.Equal(0.06, MacConfig.PageTransitionDurationSeconds, 4);

            MacConfig.SetPageTransition(MacPageTransitionKind.SpringReveal, 9.5);
            Assert.Equal(1.5, MacConfig.PageTransitionDurationSeconds, 4);

            MacConfig.SetPageTransition(MacPageTransitionKind.FlipFade, double.NaN);
            Assert.Equal(0.28, MacConfig.PageTransitionDurationSeconds, 4);

            // Verify ReduceMotionChanged fires only on actual change
            MacConfig.ReduceMotion = true;
            MacConfig.ReduceMotion = true;
            Assert.True(MacConfig.ReduceMotion);
            Assert.Single(reduceMotionEvents);
            Assert.True(reduceMotionEvents[0]);

            // ResetDefaults restores all fields and notifies subscribers
            MacConfig.EnableThemeTransition = false;
            MacConfig.ResetDefaults();

            Assert.Equal(MacPageTransitionKind.SlideVertical, MacConfig.DefaultPageTransition);
            Assert.Equal(0.28, MacConfig.PageTransitionDurationSeconds, 4);
            Assert.False(MacConfig.ReduceMotion);
            Assert.True(MacConfig.EnableThemeTransition);
            Assert.True(MacConfig.AnimationEnabled);

            Assert.Equal(2, reduceMotionEvents.Count);
            Assert.False(reduceMotionEvents[1]);
            Assert.Equal(MacPageTransitionKind.SlideVertical, transitionEvents[transitionEvents.Count - 1].Kind);
            Assert.Equal(0.28, transitionEvents[transitionEvents.Count - 1].Duration, 4);
        }
        finally
        {
            MacConfig.PageTransitionChanged -= OnPageTransitionChanged;
            MacConfig.ReduceMotionChanged -= OnReduceMotionChanged;
            MacConfig.ResetDefaults();
        }
    }

    private static void AssertFiniteAndBounded(MacTransitionFrameTransform frame, MacPageTransitionKind kind, float progress)
    {
        AssertFinite(frame.OutgoingOpacity, kind, progress, nameof(frame.OutgoingOpacity));
        AssertFinite(frame.OutgoingOffsetX, kind, progress, nameof(frame.OutgoingOffsetX));
        AssertFinite(frame.OutgoingOffsetY, kind, progress, nameof(frame.OutgoingOffsetY));
        AssertFinite(frame.OutgoingScaleX, kind, progress, nameof(frame.OutgoingScaleX));
        AssertFinite(frame.OutgoingScaleY, kind, progress, nameof(frame.OutgoingScaleY));

        AssertFinite(frame.IncomingOpacity, kind, progress, nameof(frame.IncomingOpacity));
        AssertFinite(frame.IncomingOffsetX, kind, progress, nameof(frame.IncomingOffsetX));
        AssertFinite(frame.IncomingOffsetY, kind, progress, nameof(frame.IncomingOffsetY));
        AssertFinite(frame.IncomingScaleX, kind, progress, nameof(frame.IncomingScaleX));
        AssertFinite(frame.IncomingScaleY, kind, progress, nameof(frame.IncomingScaleY));

        Assert.InRange(frame.OutgoingOpacity, 0f, 1f);
        Assert.InRange(frame.IncomingOpacity, 0f, 1f);
        Assert.InRange(frame.OutgoingScaleX, 0.5f, 1.5f);
        Assert.InRange(frame.OutgoingScaleY, 0.5f, 1.5f);
        Assert.InRange(frame.IncomingScaleX, 0.5f, 1.5f);
        Assert.InRange(frame.IncomingScaleY, 0.5f, 1.5f);
    }

    private static void AssertFinite(float value, MacPageTransitionKind kind, float progress, string fieldName)
    {
        Assert.False(
            float.IsNaN(value) || float.IsInfinity(value),
            string.Format(CultureInfo.InvariantCulture, "{0} at p={1:0.##} produced non-finite {2}: {3}", kind, progress, fieldName, value));
    }

    private static void AssertSettled(MacTransitionFrameTransform frame)
    {
        Assert.Equal(0f, frame.OutgoingOpacity, 4);
        Assert.Equal(0f, frame.OutgoingOffsetX, 4);
        Assert.Equal(0f, frame.OutgoingOffsetY, 4);
        Assert.Equal(1f, frame.OutgoingScaleX, 4);
        Assert.Equal(1f, frame.OutgoingScaleY, 4);

        Assert.Equal(1f, frame.IncomingOpacity, 4);
        Assert.Equal(0f, frame.IncomingOffsetX, 4);
        Assert.Equal(0f, frame.IncomingOffsetY, 4);
        Assert.Equal(1f, frame.IncomingScaleX, 4);
        Assert.Equal(1f, frame.IncomingScaleY, 4);
    }
}
