using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave1;

public sealed class CoreEnginesTests
{
    private sealed class FixedBox : MacElement
    {
        public string TagLabel { get; }

        public FixedBox(float width, float height, string tagLabel = "box")
        {
            Width = width;
            Height = height;
            TagLabel = tagLabel;
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            canvas.DrawRect(Bounds, new MacSolidBrush(MacColor.FromHex("#007AFF")));
            canvas.DrawText(TagLabel, Bounds, MacTheme.Light().Typography.Body);
        }
    }

    // -------------------------------------------------------------------------
    // 1. MacObservableProperty<T>
    // -------------------------------------------------------------------------

    [Fact]
    public void MacObservableProperty_ValueChangedSubscribeAndPropertyChanged_WorkDeterministically()
    {
        var prop = new MacObservableProperty<int>(10);
        var pairs = new List<(int OldVal, int NewVal)>();
        var subValues = new List<int>();
        var propNames = new List<string?>();

        prop.ValueChanged += (oldV, newV) => pairs.Add((oldV, newV));
        prop.PropertyChanged += (_, args) => propNames.Add(args.PropertyName);

        IDisposable sub = prop.Subscribe(v => subValues.Add(v), emitInitial: true);
        Assert.Equal(new[] { 10 }, subValues);

        // Setting the same value is a no-op
        Assert.False(prop.SetValue(10));
        Assert.Empty(pairs);
        Assert.Empty(propNames);

        // Changing value triggers all notification channels
        Assert.True(prop.SetValue(42));
        Assert.Equal(42, prop.Value);
        Assert.Single(pairs);
        Assert.Equal((10, 42), pairs[0]);
        Assert.Equal(new[] { 10, 42 }, subValues);
        Assert.Equal(new string?[] { nameof(MacObservableProperty<int>.Value) }, propNames);

        // Disposing subscription stops further callbacks
        sub.Dispose();
        prop.Value = 99;
        Assert.Equal(new[] { 10, 42 }, subValues);
        Assert.Equal(2, pairs.Count);
        Assert.Equal("99", prop.ToString());
    }

    [Fact]
    public void MacObservableProperty_BindTwoWay_SyncsBidirectionallyWithoutInfiniteLoops()
    {
        var source = new MacObservableProperty<string>("Initial");
        var target = new MacObservableProperty<string>("Stale");

        int sourceChanges = 0;
        int targetChanges = 0;
        source.ValueChanged += (_, _) => sourceChanges++;
        target.ValueChanged += (_, _) => targetChanges++;

        using (IDisposable binding = source.BindTwoWay(target))
        {
            // Initial sync copies source -> target immediately
            Assert.Equal("Initial", target.Value);
            Assert.Equal(0, sourceChanges);
            Assert.Equal(1, targetChanges);

            // Update source -> propagates once to target without bouncing back
            source.Value = "FromSource";
            Assert.Equal("FromSource", target.Value);
            Assert.Equal(1, sourceChanges);
            Assert.Equal(2, targetChanges);

            // Update target -> propagates once to source without bouncing back
            target.Value = "FromTarget";
            Assert.Equal("FromTarget", source.Value);
            Assert.Equal(2, sourceChanges);
            Assert.Equal(3, targetChanges);

            // Re-assigning equal value triggers zero notifications
            source.Value = "FromTarget";
            Assert.Equal(2, sourceChanges);
            Assert.Equal(3, targetChanges);
        }

        // After disposal, properties are completely independent
        source.Value = "DetachedSource";
        Assert.Equal("FromTarget", target.Value);
        target.Value = "DetachedTarget";
        Assert.Equal("DetachedSource", source.Value);

        // Binding a property to itself is safe and loop-free
        using IDisposable selfBinding = source.BindTwoWay(source);
        source.Value = "SelfSafe";
        Assert.Equal("SelfSafe", source.Value);
    }

    [Fact]
    public void MacObservableProperty_SelectAndCombine_ProjectDerivedValuesAndDetachCleanly()
    {
        var price = new MacObservableProperty<double>(25.0);
        var quantity = new MacObservableProperty<int>(2);

        MacObservableProperty<string> formattedPrice = price.Select(p => "$" + p.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        MacObservableProperty<double> total = price.Combine(quantity, (p, q) => p * q);

        Assert.Equal("$25.00", formattedPrice.Value);
        Assert.Equal(50.0, total.Value, precision: 3);

        var totalHistory = new List<double>();
        using IDisposable totalSub = total.Subscribe(v => totalHistory.Add(v), emitInitial: false);

        price.Value = 40.0;
        Assert.Equal("$40.00", formattedPrice.Value);
        Assert.Equal(80.0, total.Value, precision: 3);

        quantity.Value = 3;
        Assert.Equal(120.0, total.Value, precision: 3);
        Assert.Equal(new[] { 80.0, 120.0 }, totalHistory);

        // Detach severs upstream propagation
        formattedPrice.Detach();
        total.Detach();
        price.Value = 999.0;
        quantity.Value = 10;
        Assert.Equal("$40.00", formattedPrice.Value);
        Assert.Equal(120.0, total.Value, precision: 3);
    }

    // -------------------------------------------------------------------------
    // 2. MacObservableList<T>
    // -------------------------------------------------------------------------

    [Fact]
    public void MacObservableList_SupportsMutationsBatchesMovesAndNotifications()
    {
        var list = new MacObservableList<string>();
        var actions = new List<NotifyCollectionChangedAction>();
        var propChanges = new List<string?>();
        int changedTicks = 0;

        list.CollectionChanged += (_, e) => actions.Add(e.Action);
        list.PropertyChanged += (_, e) => propChanges.Add(e.PropertyName);
        list.Changed += () => changedTicks++;

        list.Add("Alpha");
        list.AddRange(new[] { "Beta", "Gamma", "Delta" });
        Assert.Equal(4, list.Count);
        Assert.Equal(2, actions.Count);
        Assert.Equal(NotifyCollectionChangedAction.Add, actions[0]);
        Assert.Equal(NotifyCollectionChangedAction.Add, actions[1]);

        list.Insert(1, "Alpha2");
        Assert.Equal("Alpha2", list[1]);

        list[1] = "AlphaPrime";
        Assert.Equal("AlphaPrime", list[1]);
        Assert.Equal(NotifyCollectionChangedAction.Replace, actions[actions.Count - 1]);

        list.Move(0, 3);
        Assert.Equal("Alpha", list[3]);
        Assert.Equal(NotifyCollectionChangedAction.Move, actions[actions.Count - 1]);

        Assert.True(list.Remove("Gamma"));
        Assert.False(list.Remove("Missing"));
        Assert.Equal(NotifyCollectionChangedAction.Remove, actions[actions.Count - 1]);

        int removedCount = list.RemoveAll(s => s.StartsWith("Alpha", StringComparison.Ordinal));
        Assert.Equal(2, removedCount);
        Assert.Equal(NotifyCollectionChangedAction.Reset, actions[actions.Count - 1]);

        list.Reset(new[] { "One", "Two" });
        Assert.Equal(new[] { "One", "Two" }, list);

        list.Clear();
        Assert.Empty(list);
        Assert.True(changedTicks >= 8);
        Assert.Contains(nameof(MacObservableList<string>.Count), propChanges);
        Assert.Contains("Item[]", propChanges);
    }

    // -------------------------------------------------------------------------
    // 3. IMacCommand / MacRelayCommand / MacRelayCommand<T>
    // -------------------------------------------------------------------------

    [Fact]
    public void MacRelayCommand_HonorsCanExecuteAndRaisesCanExecuteChanged()
    {
        bool allowed = false;
        int executed = 0;
        int canExecChanged = 0;

        IMacCommand cmd = new MacRelayCommand(() => executed++, () => allowed);
        cmd.CanExecuteChanged += (_, _) => canExecChanged++;

        Assert.False(cmd.CanExecute(null));
        cmd.Execute(null);
        Assert.Equal(0, executed);

        allowed = true;
        cmd.NotifyCanExecuteChanged();
        Assert.Equal(1, canExecChanged);
        Assert.True(cmd.CanExecute(null));

        cmd.Execute(null);
        Assert.Equal(1, executed);
    }

    [Fact]
    public void MacRelayCommandGeneric_ValidatesParameterTypesAndExecutes()
    {
        int sum = 0;
        var addCmd = new MacRelayCommand<int>(
            v => sum += v,
            v => v > 0);

        Assert.True(addCmd.CanExecute(5));
        Assert.False(addCmd.CanExecute(-1));
        Assert.False(addCmd.CanExecute("wrong-type"));
        Assert.False(addCmd.CanExecute(null)); // non-nullable value type rejects null

        addCmd.Execute("wrong-type");
        addCmd.Execute(-5);
        Assert.Equal(0, sum);

        addCmd.Execute(7);
        Assert.Equal(7, sum);

        // Reference type accepts null parameter
        string? observed = "unset";
        var nullableCmd = new MacRelayCommand<string>(s => observed = s);
        Assert.True(nullableCmd.CanExecute(null));
        nullableCmd.Execute(null);
        Assert.Null(observed);
    }

    // -------------------------------------------------------------------------
    // 4. MacValidator<T> & MacValidationRules
    // -------------------------------------------------------------------------

    [Fact]
    public void MacValidator_EvaluatesPrioritiesAndBuiltInValidationRules()
    {
        var emailValidator = new MacValidator<string?>()
            .AddRule(MacValidationRules.Required(), "Email is required.", MacValidationSeverity.Error)
            .AddRule(MacValidationRules.MinLength(6), "Email is too short.", MacValidationSeverity.Warning)
            .AddRule(MacValidationRules.MaxLength(64), "Email is too long.", MacValidationSeverity.Error)
            .AddRule(MacValidationRules.Email(), "Email format is invalid.", MacValidationSeverity.Error);

        Assert.Equal(4, emailValidator.RuleCount);

        MacValidationResult emptyResult = emailValidator.Validate("   ");
        Assert.False(emptyResult.IsValid);
        Assert.Equal(MacValidationSeverity.Error, emptyResult.Severity);
        Assert.Equal("Email is required.", emptyResult.Message);

        IReadOnlyList<MacValidationResult> allFailures = emailValidator.ValidateAll("a@b");
        Assert.Equal(2, allFailures.Count); // MinLength(6) warning + Email() error

        MacValidationResult validResult = emailValidator.Validate("engineer@apple.com");
        Assert.True(validResult.IsValid);
        Assert.Equal(MacValidationSeverity.None, validResult.Severity);
        Assert.Empty(emailValidator.ValidateAll("engineer@apple.com"));

        // Highest severity wins when Info + Warning fail without Error
        var tieredValidator = new MacValidator<string>()
            .AddRule(s => s.Length >= 10, "Consider a longer passphrase.", MacValidationSeverity.Info)
            .AddRule(MacValidationRules.Pattern("^[A-Z]"), "Should start with uppercase.", MacValidationSeverity.Warning);

        MacValidationResult tiered = tieredValidator.Validate("abc");
        Assert.True(tiered.IsValid);
        Assert.Equal(MacValidationSeverity.Warning, tiered.Severity);
        Assert.Equal("Should start with uppercase.", tiered.Message);

        // Direct rule helpers
        Assert.True(MacValidationRules.Range(50, 0, 100));
        Assert.False(MacValidationRules.Range(101, 0, 100));
        Assert.True(MacValidationRules.Email("user.name@sub.example.com"));
        Assert.False(MacValidationRules.Email("bad..dots@example.com"));
        Assert.False(MacValidationRules.Email("no-at-sign.com"));
        Assert.False(MacValidationRules.Email("spaces in@example.com"));
        Assert.True(MacValidationRules.Pattern("MAC-2026", "^MAC-[0-9]{4}$"));
        Assert.False(MacValidationRules.Pattern("WIN-2026", "^MAC-[0-9]{4}$"));

        emailValidator.ClearRules();
        Assert.Equal(0, emailValidator.RuleCount);
        Assert.True(emailValidator.Validate(null).IsValid);
    }

    // -------------------------------------------------------------------------
    // 5. PopupPositioner.CalculateBounds
    // -------------------------------------------------------------------------

    [Fact]
    public void PopupPositioner_FlipsBottomToTopRightToLeftAndClampsToViewportMargin()
    {
        var viewport = new MacRect(0f, 0f, 800f, 600f);
        var popupSize = new MacSize(200f, 150f);

        // 1. Standard BottomStart with ample space stays below anchor
        var topAnchor = new MacRect(100f, 80f, 120f, 30f);
        MacRect standard = PopupPositioner.CalculateBounds(
            topAnchor, popupSize, viewport, MacPopupPlacement.BottomStart, offset: 6f, margin: 8f, out MacPopupPlacement standardResolved);
        Assert.Equal(MacPopupPlacement.BottomStart, standardResolved);
        Assert.Equal(100f, standard.X, precision: 2);
        Assert.Equal(116f, standard.Y, precision: 2);

        // 2. Bottom overflow flips cleanly to TopStart
        var nearBottomAnchor = new MacRect(100f, 540f, 120f, 30f);
        MacRect flippedUp = PopupPositioner.CalculateBounds(
            nearBottomAnchor, popupSize, viewport, MacPopupPlacement.BottomStart, offset: 6f, margin: 8f, out MacPopupPlacement upResolved);
        Assert.Equal(MacPopupPlacement.TopStart, upResolved);
        Assert.Equal(540f - 6f - 150f, flippedUp.Y, precision: 2);
        Assert.True(flippedUp.Bottom <= nearBottomAnchor.Top);

        // 3. Right overflow flips cleanly from RightStart to LeftStart
        var nearRightAnchor = new MacRect(660f, 200f, 100f, 32f);
        MacRect flippedLeft = PopupPositioner.CalculateBounds(
            nearRightAnchor, popupSize, viewport, MacPopupPlacement.RightStart, offset: 8f, margin: 8f, out MacPopupPlacement leftResolved);
        Assert.Equal(MacPopupPlacement.LeftStart, leftResolved);
        Assert.Equal(660f - 8f - 200f, flippedLeft.X, precision: 2);
        Assert.True(flippedLeft.Right <= nearRightAnchor.Left);

        // 4. Horizontal viewport clamping keeps popup within [margin, viewport.Right - margin]
        var farRightAnchor = new MacRect(740f, 100f, 50f, 30f);
        MacRect clamped = PopupPositioner.CalculateBounds(
            farRightAnchor, popupSize, viewport, MacPopupPlacement.BottomStart, offset: 6f, margin: 8f);
        Assert.True(clamped.Left >= 8f);
        Assert.True(clamped.Right <= 800f - 8f);
        Assert.True(clamped.Top >= 8f);
        Assert.True(clamped.Bottom <= 600f - 8f);

        // 5. Oversized popup shrinks cleanly to usable viewport area
        MacRect oversized = PopupPositioner.CalculateBounds(
            topAnchor, new MacSize(2000f, 1500f), viewport, MacPopupPlacement.Center, offset: 0f, margin: 12f);
        Assert.Equal(800f - 24f, oversized.Width, precision: 2);
        Assert.Equal(600f - 24f, oversized.Height, precision: 2);
        Assert.Equal(12f, oversized.X, precision: 2);
        Assert.Equal(12f, oversized.Y, precision: 2);
    }

    // -------------------------------------------------------------------------
    // 6. MacPopupLayer
    // -------------------------------------------------------------------------

    [Fact]
    public void MacPopupLayer_HandlesZOrderLightDismissEscapeAndRendering()
    {
        var layer = new MacPopupLayer();
        layer.Measure(new MacSize(800f, 600f));
        layer.Arrange(new MacRect(0f, 0f, 800f, 600f));

        int openedCount = 0;
        int closedCount = 0;
        bool firstCallbackFired = false;
        layer.PopupOpened += _ => openedCount++;
        layer.PopupClosed += _ => closedCount++;

        var popup1 = new FixedBox(180f, 120f, "MenuLevel1");
        var popup2 = new FixedBox(180f, 120f, "MenuLevel2");

        MacPopupEntry entry1 = layer.Open(
            popup1,
            anchor: new MacRect(100f, 80f, 100f, 28f),
            placement: MacPopupPlacement.BottomStart,
            lightDismiss: true,
            closeOnEscape: true,
            onClosed: () => firstCallbackFired = true);

        MacPopupEntry entry2 = layer.Open(
            popup2,
            anchor: new MacRect(120f, 90f, 100f, 28f),
            placement: MacPopupPlacement.BottomStart,
            lightDismiss: true,
            closeOnEscape: true);

        Assert.True(layer.HasOpenPopups);
        Assert.Equal(2, layer.Entries.Count);
        Assert.Same(entry2, layer.TopEntry);
        Assert.Equal(2, openedCount);

        // Render bottom-to-top with balanced SaveDepth == 0
        var canvas = new RecordingCanvas();
        layer.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        int idx1 = -1, idx2 = -1;
        for (int i = 0; i < canvas.Records.Count; i++)
        {
            if (canvas.Records[i].Command == "DrawText" && canvas.Records[i].Detail == "MenuLevel1") idx1 = i;
            if (canvas.Records[i].Command == "DrawText" && canvas.Records[i].Detail == "MenuLevel2") idx2 = i;
        }
        Assert.True(idx1 >= 0 && idx2 > idx1, "Topmost popup must render after lower popup.");

        // Overlapping HitTest resolves topmost popup first
        MacPoint overlapPoint = new(150f, 150f);
        Assert.Same(popup2, layer.HitTest(overlapPoint));

        // Escape closes ONLY topmost popup
        var escArgs = new MacKeyEventArgs(MacKey.Escape);
        layer.OnKeyDown(escArgs);
        Assert.True(escArgs.Handled);
        Assert.Single(layer.Entries);
        Assert.Same(entry1, layer.TopEntry);
        Assert.False(entry2.IsOpen);

        // Clicking inside remaining popup does NOT dismiss it
        Assert.False(layer.HandlePointerPressed(popup1.Bounds.Center));
        Assert.True(layer.HasOpenPopups);

        // Clicking outside dismisses remaining light-dismiss popup
        var outsidePress = new MacPointerEventArgs(new MacPoint(750f, 550f), MacPointerButton.Left);
        layer.OnPointerPressed(outsidePress);
        Assert.True(outsidePress.Handled);
        Assert.False(layer.HasOpenPopups);
        Assert.True(firstCallbackFired);
        Assert.Equal(2, closedCount);

        // Non-light-dismiss & non-escape popup resists outside click and Escape until explicitly closed
        var sticky = new FixedBox(140f, 80f, "Sticky");
        layer.Open(sticky, new MacRect(200f, 200f, 80f, 24f), lightDismiss: false, closeOnEscape: false);
        Assert.False(layer.HandlePointerPressed(new MacPoint(10f, 10f)));
        var escIgnored = new MacKeyEventArgs(MacKey.Escape);
        layer.OnKeyDown(escIgnored);
        Assert.False(escIgnored.Handled);
        Assert.True(layer.HasOpenPopups);

        layer.CloseAll();
        Assert.False(layer.HasOpenPopups);
    }

    // -------------------------------------------------------------------------
    // 7. MacTextSelection & MacUndoRedoStack<T>
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTextSelection_HandlesDirectionalSelectionAndReplacement()
    {
        const string source = "Hello macOS World";

        MacTextSelection all = MacTextSelection.SelectAll(source);
        Assert.Equal(0, all.Start);
        Assert.Equal(source.Length, all.End);
        Assert.Equal(source, all.GetSelectedText(source));
        Assert.False(all.IsEmpty);
        Assert.False(all.IsBackward);

        // Backward selection from index 11 back to 6 ("macOS")
        var backward = new MacTextSelection(Anchor: 11, Caret: 6);
        Assert.True(backward.IsBackward);
        Assert.Equal(6, backward.Start);
        Assert.Equal(11, backward.End);
        Assert.Equal(5, backward.Length);
        Assert.Equal("macOS", backward.GetSelectedText(source));

        string replaced = backward.ReplaceSelection(source, "Liquid Glass", out int newCaret);
        Assert.Equal("Hello Liquid Glass World", replaced);
        Assert.Equal(6 + "Liquid Glass".Length, newCaret);

        // Caret insertion without selection
        MacTextSelection caret = MacTextSelection.CaretAt(5);
        Assert.True(caret.IsEmpty);
        string inserted = caret.ReplaceSelection("HelloWorld", " ", out int caretAfter);
        Assert.Equal("Hello World", inserted);
        Assert.Equal(6, caretAfter);

        // Clamp, collapse, and extend helpers
        MacTextSelection clamped = new MacTextSelection(-4, 999).Clamp(10);
        Assert.Equal(0, clamped.Start);
        Assert.Equal(10, clamped.End);
        Assert.Equal(new MacTextSelection(0, 0), clamped.CollapseToStart());
        Assert.Equal(new MacTextSelection(10, 10), clamped.CollapseToEnd());
        Assert.Equal(new MacTextSelection(2, 7), MacTextSelection.CaretAt(2).ExtendTo(7));
    }

    [Fact]
    public void MacUndoRedoStack_SupportsUndoRedoBranchClearingAndBoundedCapacity()
    {
        var stack = new MacUndoRedoStack<string>(maxCapacity: 3);
        Assert.False(stack.CanUndo);
        Assert.False(stack.CanRedo);

        string current = "v0";
        stack.Push(current); current = "v1";
        stack.Push(current); current = "v2";
        stack.Push(current); current = "v3";
        stack.Push(current); current = "v4"; // evicts v0 because maxCapacity == 3

        Assert.Equal(3, stack.UndoCount);
        Assert.True(stack.TryUndo(current, out string prev1));
        Assert.Equal("v3", prev1);
        current = prev1;

        Assert.True(stack.TryUndo(current, out string prev2));
        Assert.Equal("v2", prev2);
        current = prev2;

        Assert.True(stack.CanRedo);
        Assert.Equal(2, stack.RedoCount);

        Assert.True(stack.TryRedo(current, out string next1));
        Assert.Equal("v3", next1);
        current = next1;

        // Pushing a new edit clears the redo branch
        stack.Push(current);
        current = "v3-branch";
        Assert.False(stack.CanRedo);
        Assert.Equal(0, stack.RedoCount);

        stack.Clear();
        Assert.False(stack.CanUndo);
        Assert.False(stack.CanRedo);
    }

    // -------------------------------------------------------------------------
    // 8. MacSelectionModel
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSelectionModel_SingleMultipleRangeAndClamp_BehaveAccurately()
    {
        var model = new MacSelectionModel(MacSelectionMode.Multiple);
        int changes = 0;
        model.SelectionChanged += () => changes++;

        model.Select(2);
        Assert.Equal(new[] { 2 }, model.SelectedIndices);
        Assert.Equal(2, model.PrimaryIndex);
        Assert.Equal(2, model.AnchorIndex);

        model.Toggle(5);
        Assert.Equal(new[] { 2, 5 }, model.SelectedIndices);
        Assert.True(model.IsSelected(2));
        Assert.True(model.IsSelected(5));

        model.Toggle(2);
        Assert.Equal(new[] { 5 }, model.SelectedIndices);

        // Descending range from 6 down to 3 selects {3, 4, 5, 6}
        model.SelectRange(6, 3);
        Assert.Equal(new[] { 3, 4, 5, 6 }, model.SelectedIndices);
        Assert.Equal(6, model.AnchorIndex);
        Assert.Equal(3, model.PrimaryIndex);

        // SelectAll
        model.SelectAll(5);
        Assert.Equal(5, model.SelectedCount);
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, model.SelectedIndices);

        // ClampToCount trims out-of-range indices
        model.ClampToCount(3);
        Assert.Equal(new[] { 0, 1, 2 }, model.SelectedIndices);

        // Switching to Single retains primary (2) only
        model.SelectionMode = MacSelectionMode.Single;
        Assert.Equal(new[] { 2 }, model.SelectedIndices);

        // Switching to None clears selection and ignores new selections
        model.SelectionMode = MacSelectionMode.None;
        Assert.False(model.HasSelection);
        model.Select(1);
        Assert.False(model.HasSelection);
        Assert.True(changes >= 7);
    }

    // -------------------------------------------------------------------------
    // 9. MacVirtualizingViewport (100,000-row O(1) test + variable heights)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacVirtualizingViewport_100000RowsFixedHeight_ComputesExactSliceInO1Time()
    {
        const int totalRows = 100_000;
        const float rowHeight = 32f;
        const float viewportHeight = 640f; // 20 visible rows
        const float scrollOffsetY = 1_600_000f; // row 50,000 exactly

        MacVisibleRange range = MacVirtualizingViewport.ComputeFixedHeightRange(
            totalRows, rowHeight, scrollOffsetY, viewportHeight, overscan: 3);

        Assert.False(range.IsEmpty);
        Assert.Equal(49_997, range.StartIndex);
        Assert.Equal(50_022, range.EndIndex);
        Assert.Equal(26, range.Count); // 20 visible + 3 above + 3 below
        Assert.Equal(49_997f * rowHeight, range.OffsetY, precision: 1);
        Assert.Equal(totalRows * rowHeight, range.TotalHeight, precision: 1);

        Assert.Equal(50_000, MacVirtualizingViewport.ComputeIndexAtOffset(totalRows, rowHeight, scrollOffsetY));
        Assert.Equal(scrollOffsetY, MacVirtualizingViewport.ComputeOffsetForIndex(50_000, rowHeight), precision: 1);
        Assert.Equal(-1, MacVirtualizingViewport.ComputeIndexAtOffset(totalRows, rowHeight, -10f));
        Assert.Equal(-1, MacVirtualizingViewport.ComputeIndexAtOffset(totalRows, rowHeight, totalRows * rowHeight + 1f));

        // O(1) performance sanity check: 10,000 viewport calculations on 100,000 rows should complete effortlessly
        var sw = Stopwatch.StartNew();
        int checksum = 0;
        for (int i = 0; i < 10_000; i++)
        {
            MacVisibleRange r = MacVirtualizingViewport.ComputeFixedHeightRange(
                totalRows, rowHeight, i * 250f, viewportHeight, overscan: 2);
            checksum += r.Count;
        }
        sw.Stop();

        Assert.True(checksum > 0);
        Assert.True(sw.ElapsedMilliseconds < 2000, $"Expected O(1) range queries to be fast, took {sw.ElapsedMilliseconds}ms.");
    }

    [Fact]
    public void MacVirtualizingViewport_VariableHeightAndPrefixSums_MatchExactly()
    {
        float[] heights = { 24f, 48f, 32f, 64f, 28f, 40f, 52f, 36f };
        float[] cumulative = new float[heights.Length];
        float sum = 0f;
        for (int i = 0; i < heights.Length; i++)
        {
            sum += heights[i];
            cumulative[i] = sum;
        }

        // Scroll to Y=72 (row 2 starts at 72: 24 + 48 = 72), viewport 100 => rows 2 (72..104), 3 (104..168), 4 (168..196)
        MacVisibleRange linear = MacVirtualizingViewport.ComputeVariableHeightRange(heights, scrollOffsetY: 72f, viewportHeight: 100f, overscan: 1);
        MacVisibleRange binary = MacVirtualizingViewport.ComputeVariableHeightRangeFromPrefixSums(cumulative, scrollOffsetY: 72f, viewportHeight: 100f, overscan: 1);

        Assert.Equal(linear, binary);
        Assert.Equal(1, linear.StartIndex); // firstVisible 2 - overscan 1
        Assert.Equal(5, linear.EndIndex);   // lastVisible 4 + overscan 1
        Assert.Equal(24f, linear.OffsetY, precision: 2);
        Assert.Equal(sum, linear.TotalHeight, precision: 2);
    }

    // -------------------------------------------------------------------------
    // 10. InMemoryClipboard
    // -------------------------------------------------------------------------

    [Fact]
    public void InMemoryClipboard_StoresReadsClearsAndHandlesEmptyState()
    {
        IMacClipboard clipboard = new InMemoryClipboard();
        Assert.False(clipboard.ContainsText());
        Assert.Null(clipboard.GetText());

        clipboard.SetText("MacUI.Sharp Liquid Glass");
        Assert.True(clipboard.ContainsText());
        Assert.Equal("MacUI.Sharp Liquid Glass", clipboard.GetText());

        clipboard.SetText(string.Empty);
        Assert.False(clipboard.ContainsText());
        Assert.Equal(string.Empty, clipboard.GetText());

        clipboard.SetText("Restored");
        clipboard.Clear();
        Assert.False(clipboard.ContainsText());
        Assert.Null(clipboard.GetText());
    }
}
