using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.V08;

/// <summary>
/// Comprehensive 5-TFM (<c>net48;net8.0;net9.0;net10.0;net11.0</c>) xUnit v3 verification suite for
/// <c>V0.8-RC1</c> Core Engine V1.0 Architecture Completion:
/// <list type="bullet">
/// <item><description>Unified routed events (<see cref="MacRoutedEvent{TArgs}"/>, Tunnel/Bubble/Direct, Handled, handledEventsToo, RemoveHandler, OriginalSource)</description></item>
/// <item><description>Group <see cref="MacElement.Opacity"/> <see cref="IMacCanvas.SaveLayer"/> compositing (RecordingCanvas + Skia pixel verification)</description></item>
/// <item><description>Declarative <see cref="MacPropertyAnimation{T}"/>, <see cref="MacKeyFrame{T}"/>, <see cref="MacInterpolators"/> &amp; <see cref="MacStoryboard"/></description></item>
/// <item><description>Custom brand OKLCH <see cref="MacTheme"/>, typography scaling/overrides &amp; <see cref="MacStyle"/> / <see cref="MacStyleSheet"/></description></item>
/// <item><description><see cref="MacCanvas"/>, observable <see cref="MacGrid"/> tracks &amp; <see cref="MacGridSplitter"/></description></item>
/// <item><description><see cref="MacKeyChord"/>, <see cref="MacKeyBinding"/>, <see cref="MacMouseBinding"/>, <see cref="MacChordGestureRouter"/> &amp; expanded input/cursor enums</description></item>
/// <item><description>Command-based <see cref="MacUndoHistory"/> with coalescing, nested transactions, rollback &amp; bounded depth</description></item>
/// <item><description><see cref="MacWindowManager"/> <c>ShowDialogAsync&lt;TResult&gt;</c>, <see cref="MacShutdownMode"/> &amp; <see cref="MacDispatcherTimer"/></description></item>
/// <item><description>Enhanced <see cref="MacLocalization"/> (cross-TFM JSON dictionaries, CLDR plurals, BCP-47 fallback &amp; built-in <c>macui.*</c> keys)</description></item>
/// </list>
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V08RC1CoreEngineV1Tests : IDisposable
{
    public V08RC1CoreEngineV1Tests()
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

    // -------------------------------------------------------------------------
    // 1. MacRoutedEvent<TArgs>
    // -------------------------------------------------------------------------

    [Fact]
    public void MacRoutedEvent_TunnelBubbleAndDirect_FollowExactVisualTreeOrderAndPreserveOriginalSource()
    {
        var tunnelEvent = MacRoutedEvents.Register<MacRoutedEventArgs>(
            "TestTunnel",
            MacRoutingStrategy.Tunnel,
            typeof(TestPanelElement));
        var bubbleEvent = MacRoutedEvents.Register<MacRoutedEventArgs>(
            "TestBubble",
            MacRoutingStrategy.Bubble,
            typeof(TestPanelElement));
        var directEvent = MacRoutedEvents.Register<MacRoutedEventArgs>(
            "TestDirect",
            MacRoutingStrategy.Direct,
            typeof(TestPanelElement));

        // Verify built-in framework routed event descriptors as well.
        Assert.Equal(MacRoutingStrategy.Tunnel, MacRoutedEvents.PreviewPointerPressed.RoutingStrategy);
        Assert.Equal(MacRoutingStrategy.Bubble, MacRoutedEvents.PointerPressed.RoutingStrategy);
        Assert.Equal(MacRoutingStrategy.Tunnel, MacRoutedEvents.PreviewKeyDown.RoutingStrategy);
        Assert.Equal(MacRoutingStrategy.Bubble, MacRoutedEvents.KeyDown.RoutingStrategy);
        Assert.Equal(MacRoutingStrategy.Bubble, MacRoutedEvents.Click.RoutingStrategy);
        Assert.Equal(MacRoutingStrategy.Direct, MacRoutedEvents.GotFocus.RoutingStrategy);
        Assert.Equal(MacRoutingStrategy.Direct, MacRoutedEvents.LostFocus.RoutingStrategy);

        var root = new TestPanelElement { Name = "root" };
        var mid = new TestPanelElement { Name = "mid" };
        var leaf = new SolidBoxElement(MacColor.Black) { Name = "leaf" };
        root.AddChild(mid);
        mid.AddChild(leaf);

        var tunnelLog = new List<string>();
        root.AddHandler(tunnelEvent, (sender, e) =>
        {
            Assert.Same(root, sender);
            Assert.Same(leaf, e.OriginalSource);
            Assert.Equal(MacRoutingStrategy.Tunnel, e.Route);
            tunnelLog.Add("root");
        });
        mid.AddHandler(tunnelEvent, (sender, e) =>
        {
            Assert.Same(mid, sender);
            Assert.Same(leaf, e.OriginalSource);
            tunnelLog.Add("mid");
        });
        leaf.AddHandler(tunnelEvent, (sender, e) =>
        {
            Assert.Same(leaf, sender);
            Assert.Same(leaf, e.OriginalSource);
            tunnelLog.Add("leaf");
        });

        leaf.RaiseEvent(new MacRoutedEventArgs(tunnelEvent));
        Assert.Equal(new[] { "root", "mid", "leaf" }, tunnelLog);

        // Bubble: leaf -> mid -> root, preserving OriginalSource even if Source is retargeted mid-route.
        var bubbleLog = new List<string>();
        leaf.AddHandler(bubbleEvent, (sender, e) =>
        {
            Assert.Same(leaf, sender);
            Assert.Same(leaf, e.OriginalSource);
            Assert.Same(leaf, e.Source);
            Assert.Equal(MacRoutingStrategy.Bubble, e.Route);
            bubbleLog.Add("leaf");
        });
        mid.AddHandler(bubbleEvent, (sender, e) =>
        {
            Assert.Same(mid, sender);
            Assert.Same(leaf, e.OriginalSource);
            e.Source = mid;
            bubbleLog.Add("mid");
        });
        root.AddHandler(bubbleEvent, (sender, e) =>
        {
            Assert.Same(root, sender);
            Assert.Same(mid, e.Source);
            Assert.Same(leaf, e.OriginalSource);
            bubbleLog.Add("root");
        });

        var bubbleArgs = new MacRoutedEventArgs(bubbleEvent);
        leaf.RaiseEvent(bubbleArgs);
        Assert.Equal(new[] { "leaf", "mid", "root" }, bubbleLog);
        Assert.Same(leaf, bubbleArgs.OriginalSource);

        // Direct: leaf only; ancestors never run.
        var directLog = new List<string>();
        root.AddHandler(directEvent, (_, _) => directLog.Add("root"));
        mid.AddHandler(directEvent, (_, _) => directLog.Add("mid"));
        leaf.AddHandler(directEvent, (sender, e) =>
        {
            Assert.Same(leaf, sender);
            Assert.Same(leaf, e.OriginalSource);
            Assert.Equal(MacRoutingStrategy.Direct, e.Route);
            directLog.Add("leaf");
        });

        leaf.RaiseEvent(new MacRoutedEventArgs(directEvent));
        Assert.Equal(new[] { "leaf" }, directLog);
    }

    [Fact]
    public void MacRoutedEvent_HandledStopsNormalHandlers_HandledEventsTooStillRuns_AndRemoveHandlerDetaches()
    {
        var bubbleEvent = MacRoutedEvents.Register<MacRoutedEventArgs>(
            "TestHandledBubble",
            MacRoutingStrategy.Bubble,
            typeof(TestPanelElement));

        var root = new TestPanelElement { Name = "root" };
        var mid = new TestPanelElement { Name = "mid" };
        var leaf = new SolidBoxElement(MacColor.Black) { Name = "leaf" };
        root.AddChild(mid);
        mid.AddChild(leaf);

        var trace = new List<string>();
        leaf.AddHandler(bubbleEvent, (_, _) => trace.Add("leaf-normal"));
        mid.AddHandler(bubbleEvent, (_, e) =>
        {
            trace.Add("mid-handle");
            e.Handled = true;
        });
        mid.AddHandler(bubbleEvent, (_, _) => trace.Add("mid-normal-skipped"));
        mid.AddHandler(bubbleEvent, (_, e) =>
        {
            Assert.True(e.Handled);
            trace.Add("mid-handledToo");
        }, handledEventsToo: true);
        root.AddHandler(bubbleEvent, (_, _) => trace.Add("root-normal-skipped"));
        root.AddHandler(bubbleEvent, (_, e) =>
        {
            Assert.True(e.Handled);
            Assert.Same(leaf, e.OriginalSource);
            trace.Add("root-handledToo");
        }, handledEventsToo: true);

        leaf.RaiseEvent(new MacRoutedEventArgs(bubbleEvent));
        Assert.Equal(
            new[] { "leaf-normal", "mid-handle", "mid-handledToo", "root-handledToo" },
            trace);

        // Verify MacPointerRoutedEventArgs & MacKeyRoutedEventArgs synchronize Handled with underlying input args.
        var rawPointer = new MacPointerEventArgs(new MacPoint(12f, 24f), MacPointerButton.Left);
        var routedPointer = new MacPointerRoutedEventArgs(rawPointer, MacRoutedEvents.PointerPressed, leaf);
        root.AddHandler(MacRoutedEvents.PointerPressed, (_, e) => e.Handled = true);
        leaf.RaiseEvent(routedPointer);
        Assert.True(rawPointer.Handled);
        Assert.True(routedPointer.Handled);

        var rawKey = new MacKeyEventArgs(MacKey.S, MacKeyModifiers.Control);
        var routedKey = new MacKeyRoutedEventArgs(rawKey, MacRoutedEvents.PreviewKeyDown, leaf);
        root.AddHandler(MacRoutedEvents.PreviewKeyDown, (_, e) => e.Handled = true);
        leaf.RaiseEvent(routedKey);
        Assert.True(rawKey.Handled);
        Assert.True(routedKey.Handled);

        // Verify RemoveHandler detaches cleanly and returns false on redundant calls.
        int removableCalls = 0;
        Action<object, MacRoutedEventArgs> removableHandler = (_, _) => removableCalls++;
        var pingEvent = MacRoutedEvents.Register<MacRoutedEventArgs>(
            "TestPing",
            MacRoutingStrategy.Direct,
            typeof(SolidBoxElement));

        leaf.AddHandler(pingEvent, removableHandler);
        leaf.RaiseEvent(new MacRoutedEventArgs(pingEvent));
        Assert.Equal(1, removableCalls);

        Assert.True(leaf.RemoveHandler(pingEvent, removableHandler));
        Assert.False(leaf.RemoveHandler(pingEvent, removableHandler));

        leaf.RaiseEvent(new MacRoutedEventArgs(pingEvent));
        Assert.Equal(1, removableCalls);
    }

    // -------------------------------------------------------------------------
    // 2. Group Opacity SaveLayer Compositing
    // -------------------------------------------------------------------------

    [Fact]
    public void GroupOpacity_RecordingCanvas_CompositeUsesSingleSaveLayerWhileLeafSkipsSaveLayer()
    {
        var container = new MacCanvas
        {
            Width = 100f,
            Height = 100f,
            Opacity = 0.5f
        };

        var childA = new SolidBoxElement(MacColor.FromRgb(255, 0, 0)) { Width = 40f, Height = 40f };
        var childB = new SolidBoxElement(MacColor.FromRgb(0, 0, 255)) { Width = 40f, Height = 40f };
        container.AddChild(childA, left: 10f, top: 10f);
        container.AddChild(childB, left: 30f, top: 30f);

        container.Measure(new MacSize(100f, 100f));
        container.Arrange(new MacRect(0f, 0f, 100f, 100f));

        var recorder = new RecordingCanvas();
        container.Render(recorder);

        // Composite container emits SaveLayer(0.5f) ONCE around both children (not per child).
        IReadOnlyList<DrawRecord> saveLayers = recorder.GetRecords(nameof(IMacCanvas.SaveLayer));
        DrawRecord singleLayer = Assert.Single(saveLayers);
        Assert.Contains("opacity=0.5", singleLayer.Detail ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(new MacRect(0f, 0f, 100f, 100f), singleLayer.Bounds);
        Assert.Equal(0, recorder.SaveDepth);

        // Verify SaveLayer wraps both DrawRect calls before Restore.
        int saveLayerIndex = -1;
        int restoreIndex = -1;
        var drawRectIndices = new List<int>();
        for (int i = 0; i < recorder.Records.Count; i++)
        {
            string cmd = recorder.Records[i].Command;
            if (cmd == nameof(IMacCanvas.SaveLayer) && saveLayerIndex < 0)
                saveLayerIndex = i;
            else if (cmd == nameof(IMacCanvas.DrawRect))
                drawRectIndices.Add(i);
            else if (cmd == nameof(IMacCanvas.Restore))
                restoreIndex = i;
        }

        Assert.Equal(2, drawRectIndices.Count);
        Assert.True(saveLayerIndex >= 0 && saveLayerIndex < drawRectIndices[0]);
        Assert.True(drawRectIndices[1] < restoreIndex);

        // Inside the group opacity layer, children draw at full EffectiveOpacity == 1f (no double multiplication).
        Assert.InRange(childA.LastRenderedEffectiveOpacity, 0.999f, 1.001f);
        Assert.InRange(childB.LastRenderedEffectiveOpacity, 0.999f, 1.001f);
        Assert.InRange(childA.EffectiveOpacity, 0.499f, 0.501f);

        // Leaf element with Opacity = 0.5f skips SaveLayer entirely (zero-layer fast path).
        var leaf = new SolidBoxElement(MacColor.FromRgb(255, 0, 0))
        {
            Width = 40f,
            Height = 40f,
            Opacity = 0.5f
        };
        leaf.Measure(new MacSize(40f, 40f));
        leaf.Arrange(new MacRect(0f, 0f, 40f, 40f));

        recorder.Reset();
        leaf.Render(recorder);

        Assert.Empty(recorder.GetRecords(nameof(IMacCanvas.SaveLayer)));
        Assert.Equal(0, recorder.SaveDepth);
        Assert.InRange(leaf.LastRenderedEffectiveOpacity, 0.499f, 0.501f);
        DrawRecord leafDraw = Assert.Single(recorder.GetRecords(nameof(IMacCanvas.DrawRect)));
        Assert.True(leafDraw.Color.HasValue);
        Assert.InRange(leafDraw.Color!.Value.A, (byte)126, (byte)129);
    }

    [Fact]
    public void GroupOpacity_SkiaPixelCheck_OverlappingSquaresInHalfOpacityCanvasHaveZeroBleedThrough()
    {
        var canvasContainer = new MacCanvas
        {
            Width = 100f,
            Height = 100f,
            Opacity = 0.5f
        };

        // Bottom opaque red square [10..70, 10..70] and top opaque blue square [30..90, 30..90].
        // Overlap region [30..70, 30..70] must composite strictly as 50% blue over white (zero red bleed-through).
        var bottomRed = new SolidBoxElement(MacColor.FromRgb(255, 0, 0)) { Width = 60f, Height = 60f };
        var topBlue = new SolidBoxElement(MacColor.FromRgb(0, 0, 255)) { Width = 60f, Height = 60f };
        canvasContainer.AddChild(bottomRed, left: 10f, top: 10f, zIndex: 0);
        canvasContainer.AddChild(topBlue, left: 30f, top: 30f, zIndex: 1);

        canvasContainer.Measure(new MacSize(100f, 100f));
        canvasContainer.Arrange(new MacRect(0f, 0f, 100f, 100f));

        byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(100f, 100f),
            dpiScale: 1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.White);
                canvasContainer.Render(canvas);
            });

        using SKBitmap? bitmap = SKBitmap.Decode(pngBytes);
        Assert.NotNull(bitmap);

        SKColor whitePx = bitmap!.GetPixel(4, 4);
        SKColor redOnlyPx = bitmap.GetPixel(20, 20);
        SKColor blueOnlyPx = bitmap.GetPixel(80, 80);
        SKColor overlapPx = bitmap.GetPixel(50, 50);

        Assert.Equal(255, whitePx.Red);
        Assert.Equal(255, whitePx.Green);
        Assert.Equal(255, whitePx.Blue);

        // Red-only region: 50% opaque red over white -> ~(255, 127..128, 127..128).
        Assert.InRange(redOnlyPx.Red, (byte)253, (byte)255);
        Assert.InRange(redOnlyPx.Green, (byte)124, (byte)132);
        Assert.InRange(redOnlyPx.Blue, (byte)124, (byte)132);

        // Blue-only region: 50% opaque blue over white -> ~(127..128, 127..128, 255).
        Assert.InRange(blueOnlyPx.Red, (byte)124, (byte)132);
        Assert.InRange(blueOnlyPx.Green, (byte)124, (byte)132);
        Assert.InRange(blueOnlyPx.Blue, (byte)253, (byte)255);

        // Overlap region MUST match blue-only uniformly (naive per-child opacity would produce ~(127, 64, 191)!).
        Assert.InRange(overlapPx.Red, (byte)124, (byte)132);
        Assert.InRange(overlapPx.Green, (byte)124, (byte)132);
        Assert.InRange(overlapPx.Blue, (byte)253, (byte)255);
        Assert.True(
            Math.Abs(overlapPx.Red - blueOnlyPx.Red) <= 2 &&
            Math.Abs(overlapPx.Green - blueOnlyPx.Green) <= 2 &&
            Math.Abs(overlapPx.Blue - blueOnlyPx.Blue) <= 2,
            $"Expected uniform 50% top-square blend without red bleed-through: overlap=({overlapPx.Red},{overlapPx.Green},{overlapPx.Blue}) vs blueOnly=({blueOnlyPx.Red},{blueOnlyPx.Green},{blueOnlyPx.Blue}).");
    }

    // -------------------------------------------------------------------------
    // 3. MacPropertyAnimation<T> & MacStoryboard
    // -------------------------------------------------------------------------

    [Fact]
    public void MacPropertyAnimation_FloatAndColor_DelayAutoReverseAndRepeatCountTwo()
    {
        float lastApplied = -1f;
        int setterCalls = 0;

        var floatAnim = new MacPropertyAnimation<float>(
            from: 10f,
            to: 110f,
            durationSeconds: 1.0,
            setter: v =>
            {
                lastApplied = v;
                setterCalls++;
            })
        {
            DelaySeconds = 0.5,
            AutoReverse = true,
            RepeatCount = 2
        };

        // Still inside DelaySeconds (0.25 < 0.5): does not advance active progress or invoke Setter.
        Assert.True(floatAnim.Step(0.25));
        Assert.False(floatAnim.IsCompleted);
        Assert.Equal(0.0, floatAnim.Progress);
        Assert.Equal(0, setterCalls);

        // Reach end of delay (elapsed = 0.5 -> active = 0.0).
        Assert.True(floatAnim.Step(0.25));
        Assert.Equal(0.0, floatAnim.Progress);
        Assert.InRange(floatAnim.CurrentValue, 9.99f, 10.01f);
        Assert.Equal(1, setterCalls);

        // Halfway through cycle 1 forward (active = 0.5 -> value = 60).
        Assert.True(floatAnim.Step(0.5));
        Assert.InRange(floatAnim.Progress, 0.499, 0.501);
        Assert.InRange(floatAnim.CurrentValue, 59.99f, 60.01f);

        // Quarter into cycle 2 auto-reversing (active = 1.25 -> reversed progress = 0.75 -> value = 85).
        Assert.True(floatAnim.Step(0.75));
        Assert.InRange(floatAnim.Progress, 0.749, 0.751);
        Assert.InRange(floatAnim.CurrentValue, 84.99f, 85.01f);

        // Finish cycle 2 (active = 2.0): AutoReverse + even RepeatCount ends cleanly back at From (10).
        Assert.False(floatAnim.Step(0.75));
        Assert.True(floatAnim.IsCompleted);
        Assert.Equal(0.0, floatAnim.Progress);
        Assert.InRange(floatAnim.CurrentValue, 9.99f, 10.01f);
        Assert.InRange(lastApplied, 9.99f, 10.01f);

        // Color animation with built-in zero-reflection MacInterpolators.Color.
        MacColor observedColor = MacColor.Transparent;
        var colorAnim = new MacPropertyAnimation<MacColor>(
            from: MacColor.FromArgb(255, 0, 100, 200),
            to: MacColor.FromArgb(255, 200, 200, 0),
            durationSeconds: 1.0,
            setter: c => observedColor = c);

        Assert.True(colorAnim.Step(0.5));
        Assert.Equal(MacColor.FromArgb(255, 100, 150, 100), observedColor);
        Assert.False(colorAnim.Step(0.5));
        Assert.True(colorAnim.IsCompleted);
        Assert.Equal(MacColor.FromArgb(255, 200, 200, 0), observedColor);
    }

    [Fact]
    public void MacPropertyAnimation_MultiStopKeyFrames_SortsStopsAndAppliesPerSegmentEasing()
    {
        float value = -1f;
        var anim = new MacPropertyAnimation<float>
        {
            DurationSeconds = 1.0,
            Setter = v => value = v
        };

        // Intentionally insert keyframes out of order to verify deterministic sorting by Progress.
        anim.AddKeyFrame(1.0, 200f, static t => t * t);
        anim.AddKeyFrame(0.0, 0f);
        anim.AddKeyFrame(0.5, 100f, MacEasingType.Linear);

        // u = 0.25 -> midpoint of [0.0..0.5] with Linear easing -> 50.
        Assert.True(anim.Step(0.25));
        Assert.InRange(value, 49.99f, 50.01f);

        // u = 0.50 -> exact middle stop -> 100.
        Assert.True(anim.Step(0.25));
        Assert.InRange(value, 99.99f, 100.01f);

        // u = 0.75 -> localT = 0.5 in [0.5..1.0], quadratic easing t^2 = 0.25 -> 100 + 100 * 0.25 = 125.
        Assert.True(anim.Step(0.25));
        Assert.InRange(value, 124.99f, 125.01f);

        // u = 1.00 -> completes at 200.
        Assert.False(anim.Step(0.25));
        Assert.True(anim.IsCompleted);
        Assert.InRange(value, 199.99f, 200.01f);

        // Verify zero-reflection default interpolators exist for geometry and transform primitives.
        Assert.NotNull(MacInterpolators.TryGetDefault<MacPoint>());
        Assert.NotNull(MacInterpolators.TryGetDefault<MacSize>());
        Assert.NotNull(MacInterpolators.TryGetDefault<MacRect>());
        Assert.NotNull(MacInterpolators.TryGetDefault<MacThickness>());
        Assert.NotNull(MacInterpolators.TryGetDefault<MacTransform2D>());
    }

    [Fact]
    public void MacStoryboard_ParallelSequentialPauseResumeCompleted_AndReduceMotionInstantCompletion()
    {
        // 1. Parallel execution + Pause() / Resume() + Completed event.
        float p1 = 0f;
        float p2 = 0f;
        int parallelCompleted = 0;

        using var parallel = new MacStoryboard { Mode = MacStoryboardMode.Parallel }
            .Add(new MacPropertyAnimation<float>(0f, 100f, 1.0, v => p1 = v))
            .Add(new MacPropertyAnimation<float>(0f, 200f, 2.0, v => p2 = v));
        parallel.Completed += () => parallelCompleted++;

        parallel.Begin();
        Assert.True(parallel.IsRunning);
        Assert.False(parallel.IsPaused);
        Assert.False(parallel.IsCompleted);

        Assert.True(parallel.Step(0.5, reduceMotionOverride: false));
        Assert.InRange(p1, 49.99f, 50.01f);
        Assert.InRange(p2, 49.99f, 50.01f);
        Assert.Equal(0, parallelCompleted);

        // Pausing holds exact progress while Step returns true.
        parallel.Pause();
        Assert.True(parallel.IsPaused);
        Assert.True(parallel.Step(1.0, reduceMotionOverride: false));
        Assert.InRange(p1, 49.99f, 50.01f);
        Assert.InRange(p2, 49.99f, 50.01f);

        parallel.Resume();
        Assert.False(parallel.IsPaused);
        Assert.True(parallel.Step(0.5, reduceMotionOverride: false));
        Assert.InRange(p1, 99.99f, 100.01f);
        Assert.InRange(p2, 99.99f, 100.01f);
        Assert.False(parallel.IsCompleted);

        Assert.False(parallel.Step(1.0, reduceMotionOverride: false));
        Assert.InRange(p2, 199.99f, 200.01f);
        Assert.True(parallel.IsCompleted);
        Assert.False(parallel.IsRunning);
        Assert.Equal(1, parallelCompleted);

        // 2. Sequential execution with exact overflow carry-over.
        float s1 = 0f;
        float s2 = 0f;
        int seqCompleted = 0;

        using var sequential = new MacStoryboard { Mode = MacStoryboardMode.Sequential }
            .Add(new MacPropertyAnimation<float>(0f, 10f, 1.0, v => s1 = v))
            .Add(new MacPropertyAnimation<float>(0f, 100f, 1.0, v => s2 = v));
        sequential.Completed += () => seqCompleted++;

        sequential.Begin();
        Assert.True(sequential.Step(0.5, reduceMotionOverride: false));
        Assert.InRange(s1, 4.99f, 5.01f);
        Assert.InRange(s2, -0.01f, 0.01f);

        // 1.0s step finishes s1 (needs 0.5s) and carries leftover 0.5s directly into s2 (value = 50).
        Assert.True(sequential.Step(1.0, reduceMotionOverride: false));
        Assert.InRange(s1, 9.99f, 10.01f);
        Assert.InRange(s2, 49.99f, 50.01f);
        Assert.Equal(0, seqCompleted);

        Assert.False(sequential.Step(0.5, reduceMotionOverride: false));
        Assert.InRange(s2, 99.99f, 100.01f);
        Assert.True(sequential.IsCompleted);
        Assert.Equal(1, seqCompleted);

        // 3. reduceMotion: true snaps both standalone animations and full storyboards immediately.
        float rmA = 0f;
        float rmB = 0f;
        int rmCompleted = 0;

        using var reduceMotionBoard = new MacStoryboard { Mode = MacStoryboardMode.Sequential }
            .Add(new MacPropertyAnimation<float>(0f, 42f, 2.0, v => rmA = v))
            .Add(new MacPropertyAnimation<float>(0f, 84f, 3.0, v => rmB = v));
        reduceMotionBoard.Completed += () => rmCompleted++;

        reduceMotionBoard.Begin();
        Assert.False(reduceMotionBoard.Step(0.016, reduceMotionOverride: true));
        Assert.True(reduceMotionBoard.IsCompleted);
        Assert.InRange(rmA, 41.99f, 42.01f);
        Assert.InRange(rmB, 83.99f, 84.01f);
        Assert.Equal(1, rmCompleted);

        float soloValue = 0f;
        var soloAnim = new MacPropertyAnimation<float>(0f, 99f, 5.0, v => soloValue = v);
        Assert.False(soloAnim.Step(0.016, reduceMotion: true));
        Assert.True(soloAnim.IsCompleted);
        Assert.InRange(soloValue, 98.99f, 99.01f);
    }

    // -------------------------------------------------------------------------
    // 4. MacTheme Custom Brand OKLCH & MacStyle / MacStyleSheet
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTheme_CreateCustomAndCreateFromHex_DerivesDistinctOklchPalettesAndWcagForegrounds()
    {
        MacTheme tealLight = MacTheme.CreateFromHex(MacThemeMode.Light, MacVisualStyle.Classic, "#00C2A8");
        MacTheme goldLight = MacTheme.CreateFromHex(MacThemeMode.Light, MacVisualStyle.Classic, "#F5B700");
        MacTheme tealDark = MacTheme.CreateCustom(
            MacThemeMode.Dark,
            MacVisualStyle.LiquidGlass,
            MacColor.FromHex("#00C2A8"));
        MacTheme navyDark = MacTheme.CreateFromHex(MacThemeMode.Dark, MacVisualStyle.Classic, "#1A237E");

        Assert.True(tealLight.HasCustomAccent);
        Assert.True(goldLight.HasCustomAccent);
        Assert.True(tealDark.HasCustomAccent);
        Assert.True(navyDark.HasCustomAccent);

        Assert.Equal(MacColor.FromHex("#00C2A8"), tealLight.AccentColor);
        Assert.Equal(MacColor.FromHex("#F5B700"), goldLight.AccentColor);

        // Distinct perceptually derived tokens between the two brand hues and across interactive states.
        Assert.NotEqual(tealLight.AccentColor, goldLight.AccentColor);
        Assert.NotEqual(tealLight.AccentLight, goldLight.AccentLight);
        Assert.NotEqual(tealLight.AccentSelection, goldLight.AccentSelection);
        Assert.NotEqual(tealLight.FocusRingColor, goldLight.FocusRingColor);

        Assert.NotEqual(tealLight.AccentHover, tealLight.AccentColor);
        Assert.NotEqual(tealLight.AccentPressed, tealLight.AccentColor);
        Assert.NotEqual(tealLight.AccentHover, tealLight.AccentPressed);
        Assert.NotEqual(tealLight.AccentLight, tealLight.AccentDark);
        Assert.NotEqual(tealLight.AccentDark, tealLight.AccentDark2);
        Assert.NotEqual(tealLight.LinkColor, tealDark.LinkColor);

        // WCAG-AA contrast ratio >= 4.5:1 guaranteed for every custom brand accent.
        Assert.True(MacTheme.ComputeContrastRatio(tealLight.AccentForegroundColor, tealLight.AccentColor) >= 4.5);
        Assert.True(MacTheme.ComputeContrastRatio(goldLight.AccentForegroundColor, goldLight.AccentColor) >= 4.5);
        Assert.True(MacTheme.ComputeContrastRatio(tealDark.AccentForegroundColor, tealDark.AccentColor) >= 4.5);
        Assert.True(MacTheme.ComputeContrastRatio(navyDark.AccentForegroundColor, navyDark.AccentColor) >= 4.5);

        // Bright gold chooses dark foreground while deep navy chooses crisp white.
        Assert.True(goldLight.AccentForegroundColor.R < 50);
        Assert.Equal(MacColor.White, navyDark.AccentForegroundColor);
    }

    [Fact]
    public void MacTheme_WithFontFamilyFontScaleAndOverrides_ProducesImmutableCustomTokenVariants()
    {
        MacTheme baseTheme = MacTheme.Light(MacVisualStyle.Classic, MacAccentColor.Blue);
        MacColor customWindowBg = MacColor.FromHex("#FAFBFD");
        MacColor customBorder = MacColor.FromHex("#D0D7DE");
        MacColor customBadge = MacColor.FromHex("#FF5A36");
        MacColor customChip = MacColor.FromHex("#0F766E");

        MacTheme customized = baseTheme
            .WithFontFamily("Inter", "JetBrains Mono")
            .WithFontScale(1.25f)
            .WithOverrides(new MacThemeOverrides
            {
                WindowBackground = customWindowBg,
                BorderColor = customBorder,
                CornerRadiusScale = 1.5f,
                CustomTokens = new Dictionary<string, MacColor>
                {
                    ["brand.badge"] = customBadge,
                    ["brand.chip"] = customChip
                }
            });

        // Base theme remains immutable and untouched.
        Assert.False(baseTheme.HasOverrides);
        Assert.Null(baseTheme.CustomFontFamily);
        Assert.InRange(baseTheme.FontScale, 0.999f, 1.001f);
        Assert.False(baseTheme.TryGetToken("brand.badge", out _));

        // Customized theme applies typography, scale, surfaces, radius multiplier, and custom tokens.
        Assert.True(customized.HasOverrides);
        Assert.Equal("Inter", customized.FontFamily);
        Assert.Equal("Inter", customized.CustomFontFamily);
        Assert.Equal("JetBrains Mono", customized.MonospaceFontFamily);
        Assert.InRange(customized.FontScale, 1.249f, 1.251f);
        Assert.Equal("Inter", customized.Typography.Body.FontFamily);
        Assert.InRange(
            customized.Typography.Body.FontSize,
            baseTheme.Typography.Body.FontSize * 1.25f - 0.01f,
            baseTheme.Typography.Body.FontSize * 1.25f + 0.01f);

        Assert.Equal(customWindowBg, customized.WindowBackground);
        Assert.Equal(customBorder, customized.BorderColor);
        Assert.InRange(
            customized.WindowCornerRadius,
            baseTheme.WindowCornerRadius * 1.5f - 0.01f,
            baseTheme.WindowCornerRadius * 1.5f + 0.01f);

        Assert.True(customized.TryGetCustomToken("brand.badge", out MacColor resolvedBadge));
        Assert.Equal(customBadge, resolvedBadge);
        Assert.True(customized.TryGetToken("BRAND.CHIP", out MacColor resolvedChip));
        Assert.Equal(customChip, resolvedChip);
        Assert.False(customized.TryGetToken("brand.missing", out _));
    }

    [Fact]
    public void MacStyleAndStyleSheet_ForClassForTypeApplyToSubtree_AndDynamicClassMutations()
    {
        MacColor primaryTeal = MacColor.FromHex("#00C2A8");

        var sheet = new MacStyleSheet()
            .Add(MacStyle.ForType<MacLabel>().Set<MacLabel>(l => l.FontSize = 16f))
            .Add(MacStyle.ForClass("primary").Set(e => e.Opacity = 0.85f))
            .Add(MacStyle.ForType<MacLabel>("primary").Set<MacLabel>(l => l.Color = primaryTeal))
            .Add(MacStyle.ForClass("muted").Set(e => e.Opacity = 0.4f));

        var root = new TestPanelElement();
        var primaryLabel = new MacLabel("Primary");
        primaryLabel.AddClass("primary");

        var plainLabel = new MacLabel("Plain");

        var primaryBox = new SolidBoxElement(MacColor.Black);
        primaryBox.AddClass("primary");

        root.AddChild(primaryLabel);
        root.AddChild(plainLabel);
        root.AddChild(primaryBox);

        int appliedCount = sheet.ApplyToSubtree(root);
        // primaryLabel matches 3 rules, plainLabel matches 1 rule, primaryBox matches 1 rule -> 5 total.
        Assert.Equal(5, appliedCount);

        Assert.Equal(16f, primaryLabel.FontSize);
        Assert.InRange(primaryLabel.Opacity, 0.849f, 0.851f);
        Assert.Equal(primaryTeal, primaryLabel.Color);

        Assert.Equal(16f, plainLabel.FontSize);
        Assert.InRange(plainLabel.Opacity, 0.999f, 1.001f);
        Assert.Null(plainLabel.Color);

        Assert.InRange(primaryBox.Opacity, 0.849f, 0.851f);

        // Attach scoped StyleSheet to root and verify live AddClass / ToggleClass / RemoveClass re-application.
        root.StyleSheet = sheet;

        plainLabel.AddClass("PRIMARY");
        Assert.True(plainLabel.HasClass("primary"));
        Assert.InRange(plainLabel.Opacity, 0.849f, 0.851f);
        Assert.Equal(primaryTeal, plainLabel.Color);

        plainLabel.ToggleClass("muted", true);
        Assert.True(plainLabel.HasClass("muted"));
        Assert.InRange(plainLabel.Opacity, 0.399f, 0.401f);

        plainLabel.ToggleClass("muted", false);
        Assert.False(plainLabel.HasClass("muted"));
        Assert.InRange(plainLabel.Opacity, 0.849f, 0.851f);

        Assert.True(plainLabel.RemoveClass("primary"));
        Assert.False(plainLabel.RemoveClass("primary"));
        Assert.False(plainLabel.HasClass("primary"));
    }

    // -------------------------------------------------------------------------
    // 5. MacCanvas, MacGridSplitter & Observable MacGrid
    // -------------------------------------------------------------------------

    [Fact]
    public void MacCanvas_AttachedOffsetsStretchAndZIndex_AscendingRenderVsDescendingHitTest()
    {
        var canvas = new MacCanvas { Width = 200f, Height = 120f };

        var leftTop = new SolidBoxElement(MacColor.FromRgb(10, 20, 30)) { Width = 40f, Height = 30f };
        MacCanvas.SetLeft(leftTop, 10f);
        MacCanvas.SetTop(leftTop, 15f);

        var rightBottom = new SolidBoxElement(MacColor.FromRgb(40, 50, 60)) { Width = 50f, Height = 20f };
        MacCanvas.SetRight(rightBottom, 12f);
        MacCanvas.SetBottom(rightBottom, 8f);

        var stretched = new SolidBoxElement(MacColor.FromRgb(70, 80, 90));
        MacCanvas.SetLeft(stretched, 20f);
        MacCanvas.SetRight(stretched, 30f);
        MacCanvas.SetTop(stretched, 10f);
        MacCanvas.SetBottom(stretched, 25f);

        canvas.Add(leftTop).Add(rightBottom).Add(stretched);
        canvas.Measure(new MacSize(200f, 120f));
        canvas.Arrange(new MacRect(0f, 0f, 200f, 120f));

        Assert.Equal(new MacRect(10f, 15f, 40f, 30f), leftTop.Bounds);
        Assert.Equal(new MacRect(138f, 92f, 50f, 20f), rightBottom.Bounds);
        Assert.Equal(new MacRect(20f, 10f, 150f, 85f), stretched.Bounds);

        // ZIndex ordering: ascending for rendering, descending (top-most wins) for HitTest.
        var zCanvas = new MacCanvas { Width = 100f, Height = 100f };
        MacColor red = MacColor.FromRgb(220, 20, 20);
        MacColor green = MacColor.FromRgb(20, 200, 20);
        MacColor blue = MacColor.FromRgb(20, 60, 220);

        var highZ = new SolidBoxElement(red) { Width = 60f, Height = 60f };
        var lowZ = new SolidBoxElement(green) { Width = 60f, Height = 60f };
        var midZ = new SolidBoxElement(blue) { Width = 60f, Height = 60f };

        zCanvas.AddChild(highZ, left: 10f, top: 10f, zIndex: 10);
        zCanvas.AddChild(lowZ, left: 10f, top: 10f, zIndex: -5);
        zCanvas.AddChild(midZ, left: 10f, top: 10f, zIndex: 3);

        zCanvas.Measure(new MacSize(100f, 100f));
        zCanvas.Arrange(new MacRect(0f, 0f, 100f, 100f));

        var recorder = new RecordingCanvas();
        zCanvas.Render(recorder);

        IReadOnlyList<DrawRecord> draws = recorder.GetRecords(nameof(IMacCanvas.DrawRect));
        Assert.Equal(3, draws.Count);
        Assert.Equal(green, draws[0].Color);
        Assert.Equal(blue, draws[1].Color);
        Assert.Equal(red, draws[2].Color);

        Assert.Same(highZ, zCanvas.HitTest(new MacPoint(30f, 30f)));

        // Promote midZ above highZ dynamically and verify both HitTest and Render update.
        MacCanvas.SetZIndex(midZ, 20);
        Assert.Same(midZ, zCanvas.HitTest(new MacPoint(30f, 30f)));

        recorder.Reset();
        zCanvas.Render(recorder);
        draws = recorder.GetRecords(nameof(IMacCanvas.DrawRect));
        Assert.Equal(3, draws.Count);
        Assert.Equal(green, draws[0].Color);
        Assert.Equal(red, draws[1].Color);
        Assert.Equal(blue, draws[2].Color);
    }

    [Fact]
    public void MacGrid_ObservableDefinitionsAndTrackLengthChanges_InvalidateLayoutAndUpdateBounds()
    {
        var grid = new MacGrid();
        grid.ColumnDefinitions.Add(new MacColumnDefinition(MacGridLength.Pixels(100f)));
        grid.ColumnDefinitions.Add(new MacColumnDefinition(MacGridLength.Star(1f)));
        grid.RowDefinitions.Add(new MacRowDefinition(MacGridLength.Pixels(40f)));
        grid.RowDefinitions.Add(new MacRowDefinition(MacGridLength.Star(1f)));

        var topLeft = new SolidBoxElement(MacColor.Black);
        var bottomRight = new SolidBoxElement(MacColor.Black);
        grid.Add(topLeft, row: 0, col: 0);
        grid.Add(bottomRight, row: 1, col: 1);

        grid.Measure(new MacSize(400f, 200f));
        grid.Arrange(new MacRect(0f, 0f, 400f, 200f));

        Assert.False(grid.IsMeasureDirty);
        Assert.False(grid.IsArrangeDirty);
        Assert.InRange(grid.ColumnDefinitions[0].ActualWidth, 99.9f, 100.1f);
        Assert.InRange(grid.ColumnDefinitions[1].ActualWidth, 299.9f, 300.1f);
        Assert.InRange(grid.RowDefinitions[0].ActualHeight, 39.9f, 40.1f);
        Assert.InRange(grid.RowDefinitions[1].ActualHeight, 159.9f, 160.1f);
        Assert.Equal(new MacRect(100f, 40f, 300f, 160f), bottomRight.Bounds);

        int colChanges = 0;
        int rowChanges = 0;
        grid.ColumnDefinitions.Changed += () => colChanges++;
        grid.RowDefinitions.Changed += () => rowChanges++;

        // Mutating an existing track's Length invalidates measure/arrange cleanly.
        grid.ColumnDefinitions[0].Length = MacGridLength.Pixels(150f);
        Assert.True(grid.IsMeasureDirty);
        Assert.Equal(1, colChanges);

        grid.Measure(new MacSize(400f, 200f));
        grid.Arrange(new MacRect(0f, 0f, 400f, 200f));
        Assert.InRange(grid.ColumnDefinitions[0].ActualWidth, 149.9f, 150.1f);
        Assert.InRange(grid.ColumnDefinitions[1].ActualWidth, 249.9f, 250.1f);
        Assert.Equal(new MacRect(150f, 40f, 250f, 160f), bottomRight.Bounds);

        // Mutating RowDefinition MinHeight invalidates layout and enforces minimum track size.
        grid.RowDefinitions[0].MinHeight = 60f;
        Assert.True(grid.IsMeasureDirty);
        Assert.Equal(1, rowChanges);

        grid.Measure(new MacSize(400f, 200f));
        grid.Arrange(new MacRect(0f, 0f, 400f, 200f));
        Assert.InRange(grid.RowDefinitions[0].ActualHeight, 59.9f, 60.1f);
        Assert.InRange(grid.RowDefinitions[1].ActualHeight, 139.9f, 140.1f);

        // Dynamic Add / Remove on ColumnDefinitions and RowDefinitions updates layout & synced Columns view.
        grid.ColumnDefinitions.Add(new MacColumnDefinition(MacGridLength.Pixels(50f)));
        Assert.True(grid.IsMeasureDirty);
        Assert.Equal(3, grid.Columns.Count);

        grid.Measure(new MacSize(400f, 200f));
        grid.Arrange(new MacRect(0f, 0f, 400f, 200f));
        Assert.InRange(grid.ColumnDefinitions[1].ActualWidth, 199.9f, 200.1f);
        Assert.InRange(grid.ColumnDefinitions[2].ActualWidth, 49.9f, 50.1f);

        grid.RowDefinitions.RemoveAt(0);
        Assert.True(grid.IsMeasureDirty);
        Assert.Single(grid.RowDefinitions);
        Assert.Single(grid.Rows);
    }

    [Fact]
    public void MacGridSplitter_PointerDragAndCaptureLoss_ResizesColumnsRespectingMinMaxConstraints()
    {
        var grid = new MacGrid();
        grid.ColumnDefinitions.Add(new MacColumnDefinition(MacGridLength.Pixels(200f), minWidth: 100f, maxWidth: 260f));
        grid.ColumnDefinitions.Add(new MacColumnDefinition(MacGridLength.Pixels(6f)));
        grid.ColumnDefinitions.Add(new MacColumnDefinition(MacGridLength.Pixels(200f), minWidth: 120f, maxWidth: 300f));
        grid.RowDefinitions.Add(new MacRowDefinition(MacGridLength.Star(1f)));

        var leftPane = new SolidBoxElement(MacColor.Black);
        var splitter = new MacGridSplitter { DragIncrement = 1f };
        var rightPane = new SolidBoxElement(MacColor.Black);

        grid.Add(leftPane, row: 0, col: 0);
        grid.Add(splitter, row: 0, col: 1);
        grid.Add(rightPane, row: 0, col: 2);

        grid.Measure(new MacSize(406f, 200f));
        grid.Arrange(new MacRect(0f, 0f, 406f, 200f));

        Assert.Equal(MacGridResizeDirection.Columns, splitter.EffectiveResizeDirection);
        Assert.Equal(MacCursorType.ResizeHorizontal, splitter.Cursor);

        var appliedDeltas = new List<float>();
        splitter.DragDeltaApplied += d => appliedDeltas.Add(d);

        // Press at center of splitter and drag +40 right.
        var press = new MacPointerEventArgs(new MacPoint(203f, 100f), MacPointerButton.Left);
        splitter.OnPointerPressed(press);
        Assert.True(press.Handled);
        Assert.True(splitter.IsDragging);

        splitter.OnPointerMoved(new MacPointerEventArgs(new MacPoint(243f, 100f), MacPointerButton.Left));
        Assert.InRange(grid.ColumnDefinitions[0].Length.Value, 239.9f, 240.1f);
        Assert.InRange(grid.ColumnDefinitions[2].Length.Value, 159.9f, 160.1f);
        Assert.Single(appliedDeltas);
        Assert.InRange(appliedDeltas[0], 39.9f, 40.1f);

        // Drag far right: clamped by Col 0 MaxWidth = 260 (+60 total from 200; Col 2 becomes 140 >= MinWidth 120).
        splitter.OnPointerMoved(new MacPointerEventArgs(new MacPoint(400f, 100f), MacPointerButton.Left));
        Assert.InRange(grid.ColumnDefinitions[0].Length.Value, 259.9f, 260.1f);
        Assert.InRange(grid.ColumnDefinitions[2].Length.Value, 139.9f, 140.1f);

        // Drag far left: clamped by Col 0 MinWidth = 100 and Col 2 MaxWidth = 300 (-100 total from 200).
        splitter.OnPointerMoved(new MacPointerEventArgs(new MacPoint(0f, 100f), MacPointerButton.Left));
        Assert.InRange(grid.ColumnDefinitions[0].Length.Value, 99.9f, 100.1f);
        Assert.InRange(grid.ColumnDefinitions[2].Length.Value, 299.9f, 300.1f);

        grid.Measure(new MacSize(406f, 200f));
        grid.Arrange(new MacRect(0f, 0f, 406f, 200f));
        Assert.InRange(grid.ColumnDefinitions[0].ActualWidth, 99.9f, 100.1f);
        Assert.InRange(grid.ColumnDefinitions[2].ActualWidth, 299.9f, 300.1f);

        // OnPointerCaptureLost cleanly aborts drag state so subsequent moves are ignored.
        splitter.OnPointerCaptureLost();
        Assert.False(splitter.IsDragging);

        splitter.OnPointerMoved(new MacPointerEventArgs(new MacPoint(260f, 100f), MacPointerButton.Left));
        Assert.InRange(grid.ColumnDefinitions[0].Length.Value, 99.9f, 100.1f);
        Assert.InRange(grid.ColumnDefinitions[2].Length.Value, 299.9f, 300.1f);

        // Starting a new drag and pressing Escape restores original lengths cleanly.
        splitter.OnPointerPressed(new MacPointerEventArgs(new MacPoint(103f, 100f), MacPointerButton.Left));
        splitter.OnPointerMoved(new MacPointerEventArgs(new MacPoint(153f, 100f), MacPointerButton.Left));
        Assert.InRange(grid.ColumnDefinitions[0].Length.Value, 149.9f, 150.1f);

        var esc = new MacKeyEventArgs(MacKey.Escape);
        splitter.OnKeyDown(esc);
        Assert.True(esc.Handled);
        Assert.False(splitter.IsDragging);
        Assert.InRange(grid.ColumnDefinitions[0].Length.Value, 99.9f, 100.1f);
        Assert.InRange(grid.ColumnDefinitions[2].Length.Value, 299.9f, 300.1f);
    }

    [Fact]
    public void MacGridSplitter_KeyboardArrowResizing_ResizesAdjacentColumnsAndRowsRespectingLimits()
    {
        // Part A: Star-sized columns resized via Left / Right arrow keys.
        var colGrid = new MacGrid();
        colGrid.ColumnDefinitions.Add(new MacColumnDefinition(MacGridLength.Star(1f), minWidth: 100f, maxWidth: 300f));
        colGrid.ColumnDefinitions.Add(new MacColumnDefinition(MacGridLength.Pixels(6f)));
        colGrid.ColumnDefinitions.Add(new MacColumnDefinition(MacGridLength.Star(1f), minWidth: 100f, maxWidth: 300f));
        colGrid.RowDefinitions.Add(new MacRowDefinition(MacGridLength.Star(1f)));

        var colSplitter = new MacGridSplitter { KeyboardIncrement = 25f };
        colGrid.Add(new SolidBoxElement(MacColor.Black), row: 0, col: 0);
        colGrid.Add(colSplitter, row: 0, col: 1);
        colGrid.Add(new SolidBoxElement(MacColor.Black), row: 0, col: 2);

        colGrid.Measure(new MacSize(406f, 200f));
        colGrid.Arrange(new MacRect(0f, 0f, 406f, 200f));
        Assert.InRange(colGrid.ColumnDefinitions[0].ActualWidth, 199.9f, 200.1f);
        Assert.InRange(colGrid.ColumnDefinitions[2].ActualWidth, 199.9f, 200.1f);

        var rightKey = new MacKeyEventArgs(MacKey.Right);
        colSplitter.OnKeyDown(rightKey);
        Assert.True(rightKey.Handled);

        colGrid.Measure(new MacSize(406f, 200f));
        colGrid.Arrange(new MacRect(0f, 0f, 406f, 200f));
        Assert.InRange(colGrid.ColumnDefinitions[0].ActualWidth, 224.5f, 225.5f);
        Assert.InRange(colGrid.ColumnDefinitions[2].ActualWidth, 174.5f, 175.5f);

        // Two Left presses shift back -50 (225 -> 175).
        colSplitter.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        colSplitter.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        colGrid.Measure(new MacSize(406f, 200f));
        colGrid.Arrange(new MacRect(0f, 0f, 406f, 200f));
        Assert.InRange(colGrid.ColumnDefinitions[0].ActualWidth, 174.5f, 175.5f);
        Assert.InRange(colGrid.ColumnDefinitions[2].ActualWidth, 224.5f, 225.5f);

        // Repeated Right presses clamp cleanly at Col 0 MaxWidth = 300 / Col 2 MinWidth = 100.
        for (int i = 0; i < 10; i++)
            colSplitter.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        colGrid.Measure(new MacSize(406f, 200f));
        colGrid.Arrange(new MacRect(0f, 0f, 406f, 200f));
        Assert.InRange(colGrid.ColumnDefinitions[0].ActualWidth, 299.5f, 300.5f);
        Assert.InRange(colGrid.ColumnDefinitions[2].ActualWidth, 99.5f, 100.5f);

        // Part B: Pixel-sized rows resized via Up / Down arrow keys.
        var rowGrid = new MacGrid();
        rowGrid.ColumnDefinitions.Add(new MacColumnDefinition(MacGridLength.Star(1f)));
        rowGrid.RowDefinitions.Add(new MacRowDefinition(MacGridLength.Pixels(120f), minHeight: 60f, maxHeight: 180f));
        rowGrid.RowDefinitions.Add(new MacRowDefinition(MacGridLength.Pixels(6f)));
        rowGrid.RowDefinitions.Add(new MacRowDefinition(MacGridLength.Pixels(120f), minHeight: 60f, maxHeight: 180f));

        var rowSplitter = new MacGridSplitter { KeyboardIncrement = 20f };
        rowGrid.Add(new SolidBoxElement(MacColor.Black), row: 0, col: 0);
        rowGrid.Add(rowSplitter, row: 1, col: 0);
        rowGrid.Add(new SolidBoxElement(MacColor.Black), row: 2, col: 0);

        rowGrid.Measure(new MacSize(300f, 246f));
        rowGrid.Arrange(new MacRect(0f, 0f, 300f, 246f));

        Assert.Equal(MacGridResizeDirection.Rows, rowSplitter.EffectiveResizeDirection);
        Assert.Equal(MacCursorType.ResizeVertical, rowSplitter.Cursor);

        var downKey = new MacKeyEventArgs(MacKey.Down);
        rowSplitter.OnKeyDown(downKey);
        Assert.True(downKey.Handled);
        Assert.InRange(rowGrid.RowDefinitions[0].Height.Value, 139.9f, 140.1f);
        Assert.InRange(rowGrid.RowDefinitions[2].Height.Value, 99.9f, 100.1f);

        for (int i = 0; i < 6; i++)
            rowSplitter.OnKeyDown(new MacKeyEventArgs(MacKey.Up));
        Assert.InRange(rowGrid.RowDefinitions[0].Height.Value, 59.9f, 60.1f);
        Assert.InRange(rowGrid.RowDefinitions[2].Height.Value, 179.9f, 180.1f);
    }

    // -------------------------------------------------------------------------
    // 6. MacKeyChord, MacKeyBinding, MacMouseBinding & MacChordGestureRouter
    // -------------------------------------------------------------------------

    [Fact]
    public void MacChordGestureRouter_SingleStepTwoStepTimeoutAndEscapeCancel_WorkDeterministically()
    {
        MacKeyChord saveChord = MacKeyChord.Parse("Ctrl+S");
        MacKeyChord commentChord = MacKeyChord.Parse("Ctrl+K, Ctrl+C");

        Assert.False(saveChord.IsTwoStep);
        Assert.Equal("Ctrl+S", saveChord.ToDisplayString());
        Assert.True(commentChord.IsTwoStep);
        Assert.Equal("Ctrl+K, Ctrl+C", commentChord.ToDisplayString());

        int saveCount = 0;
        int commentCount = 0;

        MacInputBinding[] bindings =
        {
            new MacKeyBinding(saveChord, new MacRelayCommand(() => saveCount++)),
            new MacKeyBinding(commentChord, new MacRelayCommand(() => commentCount++))
        };

        var router = new MacChordGestureRouter { ChordTimeoutSeconds = 1.5 };
        var prefixTransitions = new List<MacKeyGesture?>();
        router.PendingPrefixChanged += p => prefixTransitions.Add(p);

        // 1. Single-step Ctrl+S executes immediately.
        var saveArgs = new MacKeyEventArgs(MacKey.S, MacKeyModifiers.Control);
        Assert.True(router.ProcessKeyDown(saveArgs, bindings, nowSeconds: 1.0));
        Assert.True(saveArgs.Handled);
        Assert.Equal(1, saveCount);
        Assert.False(router.HasPendingChord);

        // 2. Two-step Ctrl+K, Ctrl+C arms prefix then executes on second step.
        var step1 = new MacKeyEventArgs(MacKey.K, MacKeyModifiers.Control);
        Assert.True(router.ProcessKeyDown(step1, bindings, nowSeconds: 2.0));
        Assert.True(step1.Handled);
        Assert.True(router.HasPendingChord);
        Assert.Equal(new MacKeyGesture(MacKey.K, MacKeyModifiers.Control), router.PendingPrefix);
        Assert.Equal(0, commentCount);

        var step2 = new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control);
        Assert.True(router.ProcessKeyDown(step2, bindings, nowSeconds: 2.5));
        Assert.True(step2.Handled);
        Assert.False(router.HasPendingChord);
        Assert.Equal(1, commentCount);

        // 3. Chord timeout resets pending prefix deterministically when elapsed > ChordTimeoutSeconds.
        Assert.True(router.ProcessKeyDown(
            new MacKeyEventArgs(MacKey.K, MacKeyModifiers.Control),
            bindings,
            nowSeconds: 10.0));
        Assert.True(router.HasPendingChord);

        var lateStep2 = new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control);
        Assert.False(router.ProcessKeyDown(lateStep2, bindings, nowSeconds: 12.0));
        Assert.False(lateStep2.Handled);
        Assert.False(router.HasPendingChord);
        Assert.Equal(1, commentCount);

        // 4. Escape cancels an armed chord and marks Escape handled so it doesn't leak.
        Assert.True(router.ProcessKeyDown(
            new MacKeyEventArgs(MacKey.K, MacKeyModifiers.Control),
            bindings,
            nowSeconds: 20.0));
        Assert.True(router.HasPendingChord);

        var escapeArgs = new MacKeyEventArgs(MacKey.Escape);
        Assert.True(router.ProcessKeyDown(escapeArgs, bindings, nowSeconds: 20.2));
        Assert.True(escapeArgs.Handled);
        Assert.False(router.HasPendingChord);

        Assert.False(router.ProcessKeyDown(
            new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control),
            bindings,
            nowSeconds: 20.4));
        Assert.Equal(1, commentCount);
        Assert.NotEmpty(prefixTransitions);
    }

    [Fact]
    public void MacMouseBinding_XButton1AndXButton2_AndExpandedInputAndCursorEnums()
    {
        int backCalls = 0;
        int forwardCalls = 0;
        int doubleClickCalls = 0;

        MacInputBinding[] bindings =
        {
            new MacMouseBinding(
                MacPointerButton.XButton1,
                MacKeyModifiers.None,
                clickCount: 1,
                command: new MacRelayCommand(() => backCalls++)),
            new MacMouseBinding(
                MacPointerButton.XButton2,
                MacKeyModifiers.Shift,
                clickCount: 1,
                command: new MacRelayCommand(() => forwardCalls++)),
            new MacMouseBinding(
                MacPointerButton.Left,
                MacKeyModifiers.None,
                clickCount: 2,
                command: new MacRelayCommand(() => doubleClickCalls++))
        };

        var router = new MacChordGestureRouter();

        var x1 = new MacPointerEventArgs(new MacPoint(10f, 10f), MacPointerButton.XButton1);
        Assert.True(router.ProcessMouseDown(x1, bindings));
        Assert.True(x1.Handled);
        Assert.Equal(1, backCalls);

        // XButton2 without Shift does not match; with Shift it executes.
        var x2Plain = new MacPointerEventArgs(new MacPoint(10f, 10f), MacPointerButton.XButton2);
        Assert.False(router.ProcessMouseDown(x2Plain, bindings));
        Assert.Equal(0, forwardCalls);

        var x2Shift = new MacPointerEventArgs(
            new MacPoint(10f, 10f),
            MacPointerButton.XButton2,
            MacKeyModifiers.Shift);
        Assert.True(router.ProcessMouseDown(x2Shift, bindings));
        Assert.True(x2Shift.Handled);
        Assert.Equal(1, forwardCalls);

        // Left single-click does not match double-click binding; clickCount == 2 does.
        Assert.False(router.ProcessMouseDown(
            new MacPointerEventArgs(new MacPoint(10f, 10f), MacPointerButton.Left, clickCount: 1),
            bindings));
        Assert.True(router.ProcessMouseDown(
            new MacPointerEventArgs(new MacPoint(10f, 10f), MacPointerButton.Left, clickCount: 2),
            bindings));
        Assert.Equal(1, doubleClickCalls);

        // Verify expanded MacKey, MacPointerButton, and MacCursorType enum members are distinct and defined.
        MacKey[] expandedKeys =
        {
            MacKey.F13, MacKey.F24,
            MacKey.PrintScreen, MacKey.Pause, MacKey.CapsLock, MacKey.NumLock, MacKey.ScrollLock, MacKey.ContextMenu,
            MacKey.Numpad0, MacKey.Numpad9, MacKey.NumpadAdd, MacKey.NumpadSubtract,
            MacKey.NumpadMultiply, MacKey.NumpadDivide, MacKey.NumpadDecimal, MacKey.NumpadEnter,
            MacKey.VolumeMute, MacKey.VolumeDown, MacKey.VolumeUp,
            MacKey.MediaPlayPause, MacKey.MediaStop, MacKey.MediaNext, MacKey.MediaPrevious
        };
        Assert.Equal(expandedKeys.Length, new HashSet<MacKey>(expandedKeys).Count);

        MacCursorType[] expandedCursors =
        {
            MacCursorType.Arrow, MacCursorType.Hand, MacCursorType.IBeam,
            MacCursorType.ResizeHorizontal, MacCursorType.ResizeVertical,
            MacCursorType.ResizeNwSe, MacCursorType.ResizeNeSw,
            MacCursorType.Crosshair, MacCursorType.Wait, MacCursorType.NotAllowed,
            MacCursorType.Grab, MacCursorType.Grabbing, MacCursorType.Move,
            MacCursorType.Help, MacCursorType.ZoomIn, MacCursorType.ZoomOut
        };
        Assert.Equal(expandedCursors.Length, new HashSet<MacCursorType>(expandedCursors).Count);
    }

    // -------------------------------------------------------------------------
    // 7. MacUndoHistory
    // -------------------------------------------------------------------------

    [Fact]
    public void MacUndoHistory_ExecuteUndoRedoTryMergeAndMaxDepthEviction_UpdateCommandsCleanly()
    {
        var history = new MacUndoHistory(maxDepth: 3);
        int undoCanExecuteEvents = 0;
        int redoCanExecuteEvents = 0;
        int historyChangedEvents = 0;

        history.UndoCommand.CanExecuteChanged += (_, _) => undoCanExecuteEvents++;
        history.RedoCommand.CanExecuteChanged += (_, _) => redoCanExecuteEvents++;
        history.HistoryChanged += () => historyChangedEvents++;

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.False(history.UndoCommand.CanExecute(null));
        Assert.False(history.RedoCommand.CanExecute(null));

        int value = 0;

        // Coalescing slider drags via TryMerge collapse into a single undo entry.
        history.ExecuteAndPush(new CoalescingIntAction("opacity", "Adjust Opacity", 0, 10, v => value = v));
        history.ExecuteAndPush(new CoalescingIntAction("opacity", "Adjust Opacity", 10, 25, v => value = v));
        history.ExecuteAndPush(new CoalescingIntAction("opacity", "Adjust Opacity", 25, 40, v => value = v));

        Assert.Equal(40, value);
        Assert.Equal(1, history.UndoCount);
        Assert.Equal("Adjust Opacity", history.NextUndoDescription);
        Assert.True(history.UndoCommand.CanExecute(null));
        Assert.False(history.RedoCommand.CanExecute(null));
        Assert.True(undoCanExecuteEvents > 0);
        Assert.True(historyChangedEvents > 0);

        // Undo via UndoCommand reverts all coalesced changes back to 0 in one step.
        history.UndoCommand.Execute(null);
        Assert.Equal(0, value);
        Assert.False(history.CanUndo);
        Assert.True(history.CanRedo);
        Assert.Equal("Adjust Opacity", history.NextRedoDescription);
        Assert.True(history.RedoCommand.CanExecute(null));
        Assert.True(redoCanExecuteEvents > 0);

        // Redo via RedoCommand jumps straight back to 40.
        history.RedoCommand.Execute(null);
        Assert.Equal(40, value);
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);

        // MaxDepth eviction: pushing 4 more non-merging actions evicts oldest entries (keeping newest 3).
        history.Clear();
        for (int i = 1; i <= 5; i++)
        {
            int target = i;
            int prev = i - 1;
            history.ExecuteAndPush($"Step {i}", () => value = target, () => value = prev);
        }

        Assert.Equal(3, history.UndoCount);
        Assert.Equal(new[] { "Step 5", "Step 4", "Step 3" }, history.GetUndoDescriptions());

        // Shrinking MaxDepth immediately trims the oldest remaining entry.
        history.MaxDepth = 2;
        Assert.Equal(2, history.UndoCount);
        Assert.Equal(new[] { "Step 5", "Step 4" }, history.GetUndoDescriptions());
    }

    [Fact]
    public void MacUndoHistory_NestedTransactionsAndCancelTransaction_AreAtomicWithReverseRollback()
    {
        var history = new MacUndoHistory();
        var log = new List<string>();

        history.ExecuteAndPush("Init", () => log.Add("+Init"), () => log.Add("-Init"));
        Assert.Equal(1, history.UndoCount);

        using (history.BeginTransaction("Outer Batch"))
        {
            Assert.True(history.IsInTransaction);
            Assert.False(history.CanUndo);
            Assert.False(history.UndoCommand.CanExecute(null));

            history.ExecuteAndPush("A", () => log.Add("+A"), () => log.Add("-A"));

            using (history.BeginTransaction("Inner Batch"))
            {
                history.ExecuteAndPush("B", () => log.Add("+B"), () => log.Add("-B"));
                history.ExecuteAndPush("C", () => log.Add("+C"), () => log.Add("-C"));
            }

            // Inner transaction folded into outer; still inside outer transaction.
            Assert.True(history.IsInTransaction);
            history.ExecuteAndPush("D", () => log.Add("+D"), () => log.Add("-D"));
        }

        Assert.False(history.IsInTransaction);
        Assert.True(history.CanUndo);
        Assert.Equal(2, history.UndoCount);
        Assert.Equal(new[] { "Outer Batch", "Init" }, history.GetUndoDescriptions());

        // Single Undo reverts D -> C -> B -> A in strict reverse order.
        log.Clear();
        Assert.True(history.Undo());
        Assert.Equal(new[] { "-D", "-C", "-B", "-A" }, log);
        Assert.Equal(1, history.UndoCount);
        Assert.Equal(1, history.RedoCount);

        // Single Redo replays A -> B -> C -> D in forward order.
        log.Clear();
        Assert.True(history.Redo());
        Assert.Equal(new[] { "+A", "+B", "+C", "+D" }, log);
        Assert.Equal(2, history.UndoCount);
        Assert.Equal(0, history.RedoCount);

        // CancelTransaction rolls back partial changes in reverse order and discards the transaction.
        log.Clear();
        using (history.BeginTransaction("Aborted"))
        {
            history.ExecuteAndPush("X", () => log.Add("+X"), () => log.Add("-X"));
            history.ExecuteAndPush("Y", () => log.Add("+Y"), () => log.Add("-Y"));
            history.CancelTransaction();
        }

        Assert.False(history.IsInTransaction);
        Assert.Equal(new[] { "+X", "+Y", "-Y", "-X" }, log);
        Assert.Equal(2, history.UndoCount);
        Assert.Equal(new[] { "Outer Batch", "Init" }, history.GetUndoDescriptions());
    }

    // -------------------------------------------------------------------------
    // 8. MacWindowManager.ShowDialogAsync<TResult>, MacShutdownMode & MacDispatcherTimer
    // -------------------------------------------------------------------------

    [Fact]
    public async Task MacWindowManager_ShowDialogAsync_ReturnsResultDefaultOnCloseAndCancelsOnToken()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using var host = new TestDialogHost();

        try
        {
            // 1. Completing via callback returns strongly typed result and closes the dialog window.
            Action<string?>? completeCallback = null;
            Task<string?> savedTask = MacWindowManager.ShowDialogAsync<string>(
                host,
                new MacWindowOptions { Title = "Save Dialog", Width = 420, Height = 260 },
                (_, complete) =>
                {
                    completeCallback = complete;
                    return new MacLabel("Save changes?");
                },
                ct);

            Assert.NotNull(completeCallback);
            TestDialogWindow savedWindow = Assert.Single(host.CreatedWindows);
            Assert.Equal(1, savedWindow.ShowCount);
            Assert.False(savedTask.IsCompleted);

            completeCallback!("saved");
            string? savedResult = await savedTask;
            Assert.Equal("saved", savedResult);
            Assert.True(savedWindow.IsClosed);

            // 2. Closing the window directly without invoking complete resolves with default (null).
            Task<string?> closedTask = MacWindowManager.ShowDialogAsync<string>(
                host,
                new MacWindowOptions { Title = "Dismissed Dialog", Width = 420, Height = 260 },
                (_, _) => new MacLabel("Dismiss me"),
                ct);

            TestDialogWindow dismissedWindow = host.CreatedWindows[1];
            Assert.False(closedTask.IsCompleted);
            dismissedWindow.Close();

            string? closedResult = await closedTask;
            Assert.Null(closedResult);
            Assert.True(dismissedWindow.IsClosed);

            // 3. Cancelling CancellationToken closes the open dialog window and cancels the task.
            using var cts = new CancellationTokenSource();
            Task<string?> canceledTask = MacWindowManager.ShowDialogAsync<string>(
                host,
                new MacWindowOptions { Title = "Cancelable Dialog", Width = 420, Height = 260 },
                (_, _) => new MacLabel("Waiting..."),
                cts.Token);

            TestDialogWindow canceledWindow = host.CreatedWindows[2];
            Assert.False(canceledTask.IsCompleted);

            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceledTask);
            Assert.True(canceledWindow.IsClosed);

            // 4. Pre-canceled token returns immediately canceled without opening a window.
            int countBeforePreCanceled = host.CreatedWindows.Count;
            Task<string?> preCanceledTask = MacWindowManager.ShowDialogAsync<string>(
                host,
                new MacWindowOptions { Title = "Never Shown" },
                (_, _) => new MacLabel("Never"),
                cts.Token);

            Assert.True(preCanceledTask.IsCanceled);
            Assert.Equal(countBeforePreCanceled, host.CreatedWindows.Count);
        }
        finally
        {
            MacWindowManager.CloseAll();
            MacWindowManager.UnbindHost();
        }
    }

    [Fact]
    public void MacWindowManager_ShouldShutdownOnWindowClosed_HonorsAllThreeShutdownModes()
    {
        MacShutdownMode originalMode = MacWindowManager.ShutdownMode;
        IPlatformWindow? originalMain = MacWindowManager.MainWindow;
        int shutdownRequests = 0;
        Action onShutdownRequested = () => shutdownRequests++;

        using var host = new TestDialogHost();
        var mainWindow = new TestDialogWindow { Title = "Main" };
        var toolWindow = new TestDialogWindow { Title = "Inspector" };

        try
        {
            MacWindowManager.BindHost(host);
            MacWindowManager.MainWindow = mainWindow;
            MacWindowManager.ShutdownRequested += onShutdownRequested;

            // Mode 1: OnLastWindowClose -> shutdown only when remainingOpenWindowCount <= 0.
            MacWindowManager.ShutdownMode = MacShutdownMode.OnLastWindowClose;
            Assert.False(MacWindowManager.ShouldShutdownOnWindowClosed(mainWindow, remainingOpenWindowCount: 1));
            Assert.False(MacWindowManager.ShouldShutdownOnWindowClosed(toolWindow, remainingOpenWindowCount: 1));
            Assert.True(MacWindowManager.ShouldShutdownOnWindowClosed(toolWindow, remainingOpenWindowCount: 0));
            Assert.True(MacWindowManager.ShouldShutdownOnWindowClosed(mainWindow, remainingOpenWindowCount: 0));

            // Mode 2: OnMainWindowClose -> shutdown strictly when closedWindow == MainWindow.
            MacWindowManager.ShutdownMode = MacShutdownMode.OnMainWindowClose;
            Assert.False(MacWindowManager.ShouldShutdownOnWindowClosed(toolWindow, remainingOpenWindowCount: 1));
            Assert.False(MacWindowManager.ShouldShutdownOnWindowClosed(toolWindow, remainingOpenWindowCount: 0));
            Assert.True(MacWindowManager.ShouldShutdownOnWindowClosed(mainWindow, remainingOpenWindowCount: 2));
            Assert.True(MacWindowManager.ShouldShutdownOnWindowClosed(mainWindow, remainingOpenWindowCount: 0));

            // Mode 3: OnExplicitShutdown -> never automatically shuts down on window close.
            MacWindowManager.ShutdownMode = MacShutdownMode.OnExplicitShutdown;
            Assert.False(MacWindowManager.ShouldShutdownOnWindowClosed(mainWindow, remainingOpenWindowCount: 0));
            Assert.False(MacWindowManager.ShouldShutdownOnWindowClosed(toolWindow, remainingOpenWindowCount: 0));

            // Explicit RequestShutdown fires ShutdownRequested and asks the host to exit.
            MacWindowManager.RequestShutdown();
            Assert.Equal(1, shutdownRequests);
            Assert.Equal(1, host.ExitRequestCount);
        }
        finally
        {
            MacWindowManager.ShutdownRequested -= onShutdownRequested;
            MacWindowManager.ShutdownMode = originalMode;
            MacWindowManager.MainWindow = originalMain;
            MacWindowManager.CloseAll();
            MacWindowManager.UnbindHost();
        }
    }

    [Fact]
    public void MacDispatcherTimer_StepDeterministic_FiresExactTickCountsWithoutWallClockSleeps()
    {
        // Use a long interval (1 hour) so the underlying OS timer never races deterministic Step() calls.
        using var timer = new MacDispatcherTimer(TimeSpan.FromHours(1)) { Tag = "deterministic-timer" };

        int totalTicks = 0;
        object? lastSender = null;
        int reentrantStepResult = -1;
        bool tryReentrantStep = false;

        timer.Tick += (sender, _) =>
        {
            totalTicks++;
            lastSender = sender;
            if (tryReentrantStep)
            {
                reentrantStepResult = timer.Step(TimeSpan.FromHours(2));
            }
        };

        // Stopped timer ignores Step() completely.
        Assert.False(timer.IsEnabled);
        Assert.Equal(0, timer.Step(TimeSpan.FromHours(5)));
        Assert.Equal(0, totalTicks);

        // Partial accumulation across two 30m steps triggers exactly 1 tick at 1h.
        timer.Start();
        Assert.True(timer.IsEnabled);
        Assert.Equal(0, timer.Step(TimeSpan.FromMinutes(30)));
        Assert.Equal(0, totalTicks);

        Assert.Equal(1, timer.Step(TimeSpan.FromMinutes(30)));
        Assert.Equal(1, totalTicks);
        Assert.Same(timer, lastSender);

        // 200 minutes = 3 full 60m intervals + 20m remainder.
        Assert.Equal(3, timer.Step(TimeSpan.FromMinutes(200)));
        Assert.Equal(4, totalTicks);

        // Remaining 20m + 40m = 1 more exact tick.
        Assert.Equal(1, timer.Step(TimeSpan.FromMinutes(40)));
        Assert.Equal(5, totalTicks);

        // Non-reentrant guard ignores Step() invoked from inside a Tick handler.
        tryReentrantStep = true;
        Assert.Equal(1, timer.Step(TimeSpan.FromHours(1)));
        Assert.Equal(0, reentrantStepResult);
        Assert.Equal(6, totalTicks);
        tryReentrantStep = false;

        // Stop() clears any partially accumulated time.
        Assert.Equal(0, timer.Step(TimeSpan.FromMinutes(45)));
        timer.Stop();
        Assert.False(timer.IsEnabled);
        timer.Start();
        Assert.Equal(0, timer.Step(TimeSpan.FromMinutes(30)));
        Assert.Equal(6, totalTicks);

        // Validation & disposal guards.
        Assert.Throws<ArgumentOutOfRangeException>(() => timer.Interval = TimeSpan.Zero);
        Assert.Throws<ArgumentOutOfRangeException>(() => timer.Step(TimeSpan.FromMilliseconds(-1)));

        timer.Dispose();
        Assert.False(timer.IsEnabled);
        Assert.Throws<ObjectDisposedException>(() => timer.Start());
    }

    // -------------------------------------------------------------------------
    // 9. MacLocalization
    // -------------------------------------------------------------------------

    [Fact]
    public void MacLocalization_LoadJsonDictionary_ParsesFlatNestedAndUnicodeEscapesAcrossAllTfms()
    {
        var loc = new MacLocalization(MacLocalization.English);

        // Exercises System.Text.Json on net8.0-net11.0 AND the zero-dependency JSON parser on net48.
        const string json =
            "\uFEFF{" +
            "\"appTitle\": \"MacUI \\\"Core\\\"\"," +
            "\"dialog\": { \"ok\": \"Confirm\", \"nested\": { \"hint\": \"Line1\\nLine2\\\\End\" } }," +
            "\"unicode\": { \"cjk\": \"\\u4E2D\\u6587\", \"copyright\": \"\\u00A9 2026\", \"rocket\": \"\\uD83D\\uDE80\" }," +
            "\"ignoredNumber\": 42," +
            "\"ignoredBool\": true" +
            "}";

        int loaded = loc.LoadJsonDictionary("fr-FR", json);
        Assert.Equal(6, loaded);

        loc.CurrentLanguage = "fr-FR";
        Assert.Equal("MacUI \"Core\"", loc.Get("appTitle"));
        Assert.Equal("Confirm", loc.Get("dialog.ok"));
        Assert.Equal("Line1\nLine2\\End", loc.Get("dialog.nested.hint"));
        Assert.Equal("中文", loc.Get("unicode.cjk"));
        Assert.Equal("© 2026", loc.Get("unicode.copyright"));
        Assert.Equal("🚀", loc.Get("unicode.rocket"));

        // Invalid roots and malformed JSON throw FormatException consistently on all TFMs.
        Assert.Throws<FormatException>(() => loc.LoadJsonDictionary("fr-FR", "[1, 2, 3]"));
        Assert.Throws<FormatException>(() => loc.LoadJsonDictionary("fr-FR", "{\"broken\": }"));
    }

    [Fact]
    public void MacLocalization_GetPlural_FollowsCldrRulesForEnglishChineseAndRussian()
    {
        var loc = new MacLocalization(MacLocalization.English);

        // English: .zero / .one / .other
        loc.RegisterDictionary(MacLocalization.English, new Dictionary<string, string>
        {
            ["test.files.zero"] = "No files",
            ["test.files.one"] = "{0} file",
            ["test.files.other"] = "{0} files"
        });

        Assert.Equal("No files", loc.GetPlural("test.files", 0));
        Assert.Equal("1 file", loc.GetPlural("test.files", 1));
        Assert.Equal("2 files", loc.GetPlural("test.files", 2));
        Assert.Equal("42 files", loc.GetPlural("test.files", 42));

        // Chinese: single-form East Asian rule selects .other even when count == 1 (unless explicit .zero matches 0).
        loc.RegisterDictionary(MacLocalization.ChineseSimplified, new Dictionary<string, string>
        {
            ["test.docs.one"] = "不应选中单数",
            ["test.docs.other"] = "{0} 份文档"
        });
        loc.CurrentLanguage = MacLocalization.ChineseSimplified;

        Assert.Equal("0 份文档", loc.GetPlural("test.docs", 0));
        Assert.Equal("1 份文档", loc.GetPlural("test.docs", 1));
        Assert.Equal("5 份文档", loc.GetPlural("test.docs", 5));

        // Russian: three-form Slavic rule (.one / .few / .other).
        loc.RegisterDictionary("ru-RU", new Dictionary<string, string>
        {
            ["ru.files.one"] = "{0} файл",
            ["ru.files.few"] = "{0} файла",
            ["ru.files.other"] = "{0} файлов"
        });
        loc.CurrentLanguage = "ru-RU";

        Assert.Equal("1 файл", loc.GetPlural("ru.files", 1));
        Assert.Equal("21 файл", loc.GetPlural("ru.files", 21));
        Assert.Equal("101 файл", loc.GetPlural("ru.files", 101));

        Assert.Equal("2 файла", loc.GetPlural("ru.files", 2));
        Assert.Equal("3 файла", loc.GetPlural("ru.files", 3));
        Assert.Equal("4 файла", loc.GetPlural("ru.files", 4));
        Assert.Equal("22 файла", loc.GetPlural("ru.files", 22));

        Assert.Equal("0 файлов", loc.GetPlural("ru.files", 0));
        Assert.Equal("5 файлов", loc.GetPlural("ru.files", 5));
        Assert.Equal("11 файлов", loc.GetPlural("ru.files", 11));
        Assert.Equal("12 файлов", loc.GetPlural("ru.files", 12));
        Assert.Equal("14 файлов", loc.GetPlural("ru.files", 14));
        Assert.Equal("25 файлов", loc.GetPlural("ru.files", 25));
        Assert.Equal("111 файлов", loc.GetPlural("ru.files", 111));
    }

    [Fact]
    public void MacLocalization_HierarchicalBcp47FallbackAndBuiltInMacUiKeys_ResolveAccurately()
    {
        // 1. Hierarchical BCP-47 fallback chain: zh-Hant-TW -> zh-Hant -> zh -> en-US.
        var loc = new MacLocalization("zh-Hant-TW");
        loc.RegisterDictionary("zh", new Dictionary<string, string>
        {
            ["tier.tw"] = "ZH-BASE",
            ["tier.hant"] = "ZH-BASE",
            ["tier.zh"] = "中文基础回退"
        });
        loc.RegisterDictionary("zh-Hant", new Dictionary<string, string>
        {
            ["tier.tw"] = "HANT-BASE",
            ["tier.hant"] = "繁體共用"
        });
        loc.RegisterDictionary("zh-Hant-TW", new Dictionary<string, string>
        {
            ["tier.tw"] = "台灣地區"
        });
        loc.RegisterDictionary(MacLocalization.English, new Dictionary<string, string>
        {
            ["tier.enOnly"] = "English Default"
        });

        Assert.Equal("zh-Hant-TW", loc.CurrentLanguage);
        Assert.Equal("台灣地區", loc.Get("tier.tw"));
        Assert.Equal("繁體共用", loc.Get("tier.hant"));
        Assert.Equal("中文基础回退", loc.Get("tier.zh"));
        Assert.Equal("English Default", loc.Get("tier.enOnly"));

        // 2. Built-in macui.* keys on MacLocalization.Current with strict try/finally restoration.
        string originalLanguage = MacLocalization.Current.CurrentLanguage;
        try
        {
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;
            Assert.Equal("OK", MacLocalization.Current.Get("macui.ok"));
            Assert.Equal("Cancel", MacLocalization.Current.Get("macui.cancel"));
            Assert.Equal("Yes", MacLocalization.Current.Get("macui.yes"));
            Assert.Equal("No", MacLocalization.Current.Get("macui.no"));
            Assert.Equal("Close", MacLocalization.Current.Get("macui.close"));
            Assert.Equal("Apply", MacLocalization.Current.Get("macui.apply"));
            Assert.Equal("Reset", MacLocalization.Current.Get("macui.reset"));
            Assert.Equal("Copy", MacLocalization.Current.Get("macui.copy"));
            Assert.Equal("Cut", MacLocalization.Current.Get("macui.cut"));
            Assert.Equal("Paste", MacLocalization.Current.Get("macui.paste"));
            Assert.Equal("Select All", MacLocalization.Current.Get("macui.selectAll"));
            Assert.Equal("Undo", MacLocalization.Current.Get("macui.undo"));
            Assert.Equal("Redo", MacLocalization.Current.Get("macui.redo"));
            Assert.Equal("Search", MacLocalization.Current.Get("macui.search"));
            Assert.Equal("Clear", MacLocalization.Current.Get("macui.clear"));
            Assert.Equal("Loading...", MacLocalization.Current.Get("macui.loading"));
            Assert.Equal("No Data", MacLocalization.Current.Get("macui.noData"));
            Assert.Equal("No items", MacLocalization.Current.GetPlural("macui.itemsCount", 0));
            Assert.Equal("1 item", MacLocalization.Current.GetPlural("macui.itemsCount", 1));
            Assert.Equal("3 items", MacLocalization.Current.GetPlural("macui.itemsCount", 3));

            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;
            Assert.Equal("好", MacLocalization.Current.Get("macui.ok"));
            Assert.Equal("取消", MacLocalization.Current.Get("macui.cancel"));
            Assert.Equal("撤销", MacLocalization.Current.Get("macui.undo"));
            Assert.Equal("重做", MacLocalization.Current.Get("macui.redo"));
            Assert.Equal("正在加载...", MacLocalization.Current.Get("macui.loading"));
            Assert.Equal("暂无数据", MacLocalization.Current.Get("macui.noData"));
            Assert.Equal("无项目", MacLocalization.Current.GetPlural("macui.itemsCount", 0));
            Assert.Equal("1 项", MacLocalization.Current.GetPlural("macui.itemsCount", 1));
            Assert.Equal("3 项", MacLocalization.Current.GetPlural("macui.itemsCount", 3));
        }
        finally
        {
            MacLocalization.Current.CurrentLanguage = originalLanguage;
        }
    }

    // -------------------------------------------------------------------------
    // Test Doubles & Helpers
    // -------------------------------------------------------------------------

    private sealed class TestPanelElement : MacElement
    {
    }

    private sealed class SolidBoxElement : MacElement
    {
        public SolidBoxElement(MacColor fillColor)
        {
            FillColor = fillColor;
        }

        public MacColor FillColor { get; }

        public float LastRenderedEffectiveOpacity { get; private set; } = -1f;

        protected override void OnRender(IMacCanvas canvas)
        {
            LastRenderedEffectiveOpacity = EffectiveOpacity;
            canvas.DrawRect(Bounds, new MacSolidBrush(ApplyElementOpacity(FillColor)));
        }
    }

    private sealed class CoalescingIntAction : IMacUndoableAction
    {
        private readonly string _mergeKey;
        private readonly int _oldValue;
        private int _newValue;
        private readonly Action<int> _apply;

        public CoalescingIntAction(string mergeKey, string description, int oldValue, int newValue, Action<int> apply)
        {
            _mergeKey = mergeKey;
            Description = description;
            _oldValue = oldValue;
            _newValue = newValue;
            _apply = apply;
        }

        public string Description { get; }

        public void Execute() => _apply(_newValue);

        public void Undo() => _apply(_oldValue);

        public bool TryMerge(IMacUndoableAction next)
        {
            if (next is not CoalescingIntAction other)
                return false;
            if (!string.Equals(_mergeKey, other._mergeKey, StringComparison.Ordinal))
                return false;

            _newValue = other._newValue;
            return true;
        }
    }

    private sealed class TestDialogHost : IPlatformHost
    {
        public string PlatformName => "V08RC1TestHost";

        public List<TestDialogWindow> CreatedWindows { get; } = new();

        public int ExitRequestCount { get; private set; }

        public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
        {
            var window = new TestDialogWindow
            {
                Title = windowOptions.Title,
                ClientSize = new MacSize(windowOptions.Width, windowOptions.Height)
            };
            CreatedWindows.Add(window);
            return window;
        }

        public void Run(IPlatformWindow mainWindow)
        {
        }

        public void RequestExit()
        {
            ExitRequestCount++;
        }

        public void PostToUiThread(Action action)
        {
            action?.Invoke();
        }

        public void Dispose()
        {
        }
    }

    private sealed class TestDialogWindow : IPlatformWindow
    {
        private Action? _closed;

        public IntPtr NativeHandle => IntPtr.Zero;
        public MacSize ClientSize { get; set; } = new(420f, 260f);
        public float DpiScale => 1f;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive => !IsClosed;
        public bool SupportsPerPixelTransparency => true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend => RenderBackendType.Software;
        public string RendererDescription => "V08RC1TestSoftware";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "V08RC1TestSoftware", Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; } = MacWindowMinimizeEffect.None;
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.None;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost => null;
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

        public int ShowCount { get; private set; }
        public bool IsClosed { get; private set; }

        public void Show()
        {
            ShowCount++;
        }

        public void Close()
        {
            if (IsClosed)
                return;

            IsClosed = true;
            _closed?.Invoke();
        }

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

        public event Action? Closed
        {
            add => _closed += value;
            remove => _closed -= value;
        }
    }
}
