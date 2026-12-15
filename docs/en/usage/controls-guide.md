# Controls & Core Engine Guide

This guide covers the **Core Engine V1.0** primitives and the flagship control suites in **MacUI.Sharp V0.9-RC3 (`0.9.0-rc.3`)**. Every component is built in pure C# with zero XAML, follows Apple macOS Sequoia (Classic) and macOS 26 (Liquid Glass) visual specifications, and targets **Windows (Win32)** and **Linux (X11 + Native Wayland)** across all five supported target frameworks (**`net48;net8.0;net9.0;net10.0;net11.0`**) with NativeAOT and trimming readiness on .NET 8–11.

| Section | Focus | Highlights |
| :---: | :--- | :--- |
| **1** | [Core Engine V1.0](#core-engine) | `MacRoutedEvent` (`Tunnel` / `Bubble` / `Direct`), group `SaveLayer` `Opacity` compositing, `MacCanvas` & `MacGridSplitter`, `MacInputBindings` chords, `MacUndoHistory`, `MacTooltipService` + `MacElement.Tooltip`, `MacFluentExtensions` |
| **2** | [Enterprise Data & Virtualization](#enterprise-data) | `MacDataGrid`, `MacTreeView`, `MacTreeDataGrid`, `MacCollectionView` (2D virtual grid), `MacVirtualListView` (O(log N) variable-height list) |
| **3** | [Editors, Rich Content & Pickers](#editors-and-pickers) | `MacTextField`, `MacCodeEditor`, `MacTextArea`, `MacMarkdownView`, `MacDateTimePicker`, `MacTabStrip`, `MacWebView`, `MacChart` (11 chart types), `MacDockWorkspace`, `MacPropertyGrid` |
| **4** | [Data Binding & Forms](#data-binding-and-forms) | `MacBindableObject`, `MacObservableProperty<T>`, `MacBindableExtensions.BindTwoWay`, full `ICommand` parity, `MacForm` & `MacFormField` |

> Looking for project setup, theming, or platform integration? See [Getting Started](/en/usage/getting-started), [Theming & Liquid Glass](/en/usage/theming-and-liquid-glass), [Headless Testing & DevTools](/en/usage/headless-and-devtools), [Platforms & Accessibility](/en/development/platforms-and-accessibility), and [NativeAOT & Packaging](/en/development/nativeaot-and-packaging).

---

## 1. Core Engine V1.0 {#core-engine}

MacUI.Sharp's retained visual tree (`MacElement`) combines deterministic dirty-rect layout (`Measure` / `Arrange`), zero-reflection routed events, hardware/software group compositing, keyboard chords, transactional undo history, and fluent C# builders.

### 1.1 Routed Events (`MacRoutedEvent`)

`MacUI.Sharp.Input.MacRoutedEvent` provides a strongly typed, zero-reflection, NativeAOT-safe routed event system supporting all three propagation strategies defined in `MacRoutingStrategy`:

- **`Tunnel`** — traverses top-down from the visual tree root to the originating element (preview/interception phase).
- **`Bubble`** — traverses bottom-up from the originating element toward the root (standard handling phase).
- **`Direct`** — invokes handlers registered on the originating element only, without walking ancestors.

```mermaid
flowchart LR
    Root["MacWindowRoot"] -->|"1. Tunnel (Preview)"| Panel["Container Panel"]
    Panel -->|"1. Tunnel (Preview)"| Target["Originating MacElement"]
    Target -->|"Direct (Target Only)"| Target
    Target -->|"2. Bubble"| Panel2["Container Panel"]
    Panel2 -->|"2. Bubble"| Root2["MacWindowRoot"]
```

Framework descriptors live in `MacRoutedEvents`:

| Built-In Event | Args Type | Strategy | Description |
| :--- | :--- | :--- | :--- |
| `MacRoutedEvents.PreviewPointerPressed` | `MacPointerRoutedEventArgs` | `Tunnel` | Top-down pointer press preview |
| `MacRoutedEvents.PointerPressed` | `MacPointerRoutedEventArgs` | `Bubble` | Bottom-up pointer press |
| `MacRoutedEvents.PreviewKeyDown` | `MacKeyRoutedEventArgs` | `Tunnel` | Top-down key-down preview |
| `MacRoutedEvents.KeyDown` | `MacKeyRoutedEventArgs` | `Bubble` | Bottom-up key-down |
| `MacRoutedEvents.Click` | `MacRoutedEventArgs` | `Bubble` | Interactive activation event |
| `MacRoutedEvents.GotFocus` | `MacRoutedEventArgs` | `Direct` | Raised on the element gaining focus |
| `MacRoutedEvents.LostFocus` | `MacRoutedEventArgs` | `Direct` | Raised on the element losing focus |

Subscribe with `element.AddHandler(...)` (or the fluent `.WithEventHandler(...)`), unsubscribe with `element.RemoveHandler(...)`, and dispatch via `element.RaiseEvent(args)`. Setting `args.Handled = true` stops subsequent handlers unless a listener explicitly passes `handledEventsToo: true`. You can also register custom domain events with `MacRoutedEvents.Register<TArgs>(...)`:

```csharp
using System;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;

// 1. Define a custom routed event payload and descriptor (zero reflection)
public sealed class ItemActivatedRoutedEventArgs : MacRoutedEventArgs
{
    public ItemActivatedRoutedEventArgs(MacRoutedEvent routedEvent, object source, string itemId)
        : base(routedEvent, source)
    {
        ItemId = itemId;
    }

    public string ItemId { get; }
}

public static class WorkspaceEvents
{
    public static readonly MacRoutedEvent<ItemActivatedRoutedEventArgs> ItemActivated =
        MacRoutedEvents.Register<ItemActivatedRoutedEventArgs>(
            nameof(ItemActivated),
            MacRoutingStrategy.Bubble,
            typeof(MacElement));
}

// 2. Attach Tunnel/Bubble handlers and raise routed events
var container = new MacStackPanel(MacOrientation.Vertical, 8f);
var openButton = new MacPushButton("Open File", MacButtonVariant.Primary);
container.Add(openButton);

// Intercept during Preview (Tunnel) or handle during Bubble
container.AddHandler(MacRoutedEvents.PreviewKeyDown, (sender, e) =>
{
    if (e.Key == MacKey.Escape)
        e.Handled = true;
});

// Observe custom bubbling events (even if already handled when handledEventsToo: true)
container.WithEventHandler(
    WorkspaceEvents.ItemActivated,
    (sender, e) => Console.WriteLine($"Activated '{e.ItemId}' from {e.OriginalSource}"),
    handledEventsToo: false);

openButton.Clicked += () =>
{
    openButton.RaiseEvent(new ItemActivatedRoutedEventArgs(
        WorkspaceEvents.ItemActivated,
        openButton,
        itemId: "Program.cs"));
};
```

### 1.2 Group `Opacity` Compositing (`SaveLayer`)

Every `MacElement` exposes `Opacity` (clamped to `[0..1]`). Rather than tinting each child individually—which causes overlapping borders, shadows, and labels inside a semi-transparent container to bleed through one another—`MacElement.Render(IMacCanvas)` automatically switches to **group `SaveLayer` compositing** for composite containers:

- **Composite containers (`Children.Count > 0` and `Opacity < 0.999f`)**: `MacElement.Render` calls `canvas.SaveLayer(layerOpacity, Bounds)`, renders the container and its entire subtree at full internal opacity, and composites the offscreen layer back onto the parent canvas once in `canvas.Restore()`.
- **No double-multiplication**: While rendering inside an active group layer, `MacElement` tracks the owning thread ID so `EffectiveOpacity` automatically excludes the layer owner's own `Opacity` from itself and its descendants.
- **Zero-layer fast path for leaf controls**: Elements with `Children.Count == 0` skip `SaveLayer` completely and apply `EffectiveOpacity` directly to their brushes and text styles.
- **Single-pass disabled dimming**: When `IsEnabled` is `false` on an element or any ancestor, `EffectiveOpacity` multiplies by `0.45f` exactly once across the disabled subtree.

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;

// Overlapping children composite cleanly as a single 60% opaque group via SaveLayer
var overlayCard = new MacCard("Synchronizing", "Uploading 14 artifacts…")
    .WithOpacity(0.60f);

var content = new MacStackPanel(MacOrientation.Vertical, 8f)
    .AddRange(
        new MacProgressBar { Value = 65 },
        new MacPushButton("Cancel", MacButtonVariant.Secondary));

overlayCard.Content = content;
```

### 1.3 `MacCanvas` & `MacGridSplitter`

Both layout controls live in `MacUI.Sharp.Layout` and pair with fluent helpers in `MacFluentExtensions`:

- **`MacCanvas`**: Absolute-coordinate panel using attached `Left`, `Top`, `Right`, `Bottom`, and `ZIndex` slots (`SetLeft`/`GetLeft`, `SetTop`/`GetTop`, `SetRight`/`GetRight`, `SetBottom`/`GetBottom`, `SetZIndex`/`GetZIndex`).
  - Setting **both `Left` and `Right`** stretches the child horizontally between both insets; setting **both `Top` and `Bottom`** stretches vertically.
  - Children paint in ascending stable `ZIndex` order and hit-test in reverse `ZIndex` order, using a zero-allocation fast path when all visible children have `ZIndex == 0`.
- **`MacGridSplitter`**: Interactive draggable divider embedded inside a `MacGrid` track.
  - `ResizeDirection` defaults to `MacGridResizeDirection.Auto`, automatically resolving to `Columns` or `Rows` based on adjacent tracks and aspect ratio.
  - Respects `MinWidth` / `MaxWidth` / `MinHeight` / `MaxHeight` on adjacent `MacColumnDefinition` and `MacRowDefinition` tracks.
  - Supports `DragIncrement` quantization (default `1` DIP), keyboard arrow resizing by `KeyboardIncrement` (default `10` DIP) when focused, `Esc` to cancel an in-progress drag and restore original track lengths, and the `DragDeltaApplied` event.

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;

// 1. MacCanvas: dual-edge stretching + ZIndex stacking
var diagramCanvas = new MacCanvas()
    .WithSize(460f, 180f)
    .WithClipToBounds(true);

var headerBanner = new MacCard("Pipeline Stage", "Stretches with Left=12 and Right=12")
    .AtLeft(12f)
    .AtRight(12f)
    .AtTop(12f)
    .WithZIndex(1);

var statusBadge = new MacTag("LIVE", MacTagColor.Green)
    .AtPosition(24f, 24f)
    .WithZIndex(10);

diagramCanvas.Add(headerBanner).Add(statusBadge);

// 2. MacGrid + MacGridSplitter with min/max column constraints
var workspaceGrid = new MacGrid()
    .AddColumn(MacGridLength.Pixels(220f), minWidth: 140f, maxWidth: 360f)
    .AddColumn(MacGridLength.Pixels(6f))
    .AddColumn(MacGridLength.Star(1f), minWidth: 260f)
    .AddRow(MacGridLength.Star(1f));

var splitter = new MacGridSplitter()
    .WithSplitterDirection(MacGridResizeDirection.Columns)
    .WithKeyboardIncrement(12f);
splitter.ShowGripPill = true;
splitter.DragDeltaApplied += delta => Console.WriteLine($"Column delta: {delta:+0.#;-0.#} DIP");

workspaceGrid
    .Add(new MacCard("Explorer", "Drag or use Left/Right arrows when focused"), row: 0, col: 0)
    .Add(splitter, row: 0, col: 1)
    .Add(new MacCard("Editor", "Proportional Star track"), row: 0, col: 2);
```

### 1.4 Keyboard Chords & Input Bindings (`MacInputBindings`)

`MacUI.Sharp.Input` provides declarative input-to-`ICommand` bindings that attach directly to `MacElement.InputBindings`:

- **`MacKeyChord`**: Represents either a single-step shortcut (`Ctrl+S`) or a two-step chord (`Ctrl+K, Ctrl+C`). Supports `MacKeyChord.Parse(...)`, `TryParse(...)`, and `ToDisplayString(macSymbols: ...)`.
- **`MacKeyBinding`** & **`MacMouseBinding`**: Derive from `MacInputBinding`, binding a `MacKeyChord` (or pointer `Button` + `Modifiers` + `ClickCount`) to any `ICommand` with optional `CommandParameter` and `IsEnabled`.
- **`MacChordGestureRouter`**: Stateful router executing single-step shortcuts, two-step chords with configurable expiration (`ChordTimeoutSeconds`, default `1.5s`), `Escape` cancellation of a pending chord prefix, `PendingPrefix` / `PendingPrefixChanged` status feedback, and `ProcessMouseDown` matching.

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Input;

var saveCommand = new MacRelayCommand(() => Console.WriteLine("Document saved"));
var commentCommand = new MacRelayCommand(() => Console.WriteLine("Commented selection"));
var inspectCommand = new MacRelayCommand(() => Console.WriteLine("Middle double-click inspect"));

var editor = new MacCodeEditor()
    .WithKeyBinding(new MacKeyGesture(MacKey.S, MacKeyModifiers.Control), saveCommand)
    .WithKeyChord(MacKeyChord.Parse("Ctrl+K, Ctrl+C"), commentCommand);

editor.InputBindings.Add(new MacMouseBinding(
    MacPointerButton.Middle,
    MacKeyModifiers.Control,
    clickCount: 2,
    command: inspectCommand));

// Evaluate element bindings through MacChordGestureRouter
var chordRouter = new MacChordGestureRouter { ChordTimeoutSeconds = 1.5 };
chordRouter.PendingPrefixChanged += prefix =>
{
    string status = prefix.HasValue
        ? $"Waiting for second key of chord ({prefix.Value.FormatDisplay(macSymbols: false)})…"
        : string.Empty;
    Console.WriteLine(status);
};

// Dispatch a key or pointer press against the active element's InputBindings
void HandleKey(MacKeyEventArgs e)
{
    if (editor.HasInputBindings)
        chordRouter.ProcessKeyDown(e, editor.InputBindings);
}
```

### 1.5 Application Undo/Redo History (`MacUndoHistory`)

`MacUI.Sharp.Core.MacUndoHistory` is a command-driven application undo/redo stack with bounded memory (`MaxDepth`, default `100`), continuous-edit coalescing (`TryMerge`), nested transactional grouping (`BeginTransaction` / `CancelTransaction`), re-entrancy guards (`IsExecutingHistory`), and ready-to-bind `UndoCommand` / `RedoCommand` endpoints:

- **`ExecuteAndPush(...)`**: Executes the action and pushes it onto the undo stack (clearing the redo stack).
- **`PushExecuted(...)`**: Records a mutation already applied by a UI control without calling `Execute()` a second time (re-entrant calls during `Undo`/`Redo` are ignored automatically).
- **`BeginTransaction(description)`**: Groups every action recorded until the returned `IDisposable` is disposed into a single atomic `MacCompositeUndoAction` (executing forward `[0..n-1]`, undoing in reverse `[n-1..0]`). Supports arbitrary nesting and full reverse rollback via `CancelTransaction()`.

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;

var history = new MacUndoHistory(maxDepth: 200);
float layerX = 100f;
float layerOpacity = 1.0f;

// 1. Bind toolbar buttons directly to UndoCommand / RedoCommand
var undoButton = new MacIconButton(MacIconGlyph.Undo) { Command = history.UndoCommand };
var redoButton = new MacIconButton(MacIconGlyph.Redo) { Command = history.RedoCommand };

history.HistoryChanged += () =>
{
    undoButton.Tooltip = history.NextUndoDescription is string u ? $"Undo {u}" : "Undo";
    redoButton.Tooltip = history.NextRedoDescription is string r ? $"Redo {r}" : "Redo";
};

// 2. Atomic multi-step transaction (single Undo step reverts both mutations in reverse order)
using (history.BeginTransaction("Transform Layer"))
{
    float prevX = layerX;
    history.ExecuteAndPush("Move Layer", () => layerX = 240f, () => layerX = prevX);

    float prevOpacity = layerOpacity;
    history.ExecuteAndPush("Adjust Opacity", () => layerOpacity = 0.75f, () => layerOpacity = prevOpacity);
}

history.Undo(); // Restores layerOpacity = 1.0f, then layerX = 100f
history.Redo(); // Reapplies layerX = 240f, then layerOpacity = 0.75f
```

### 1.6 Managed Hover Tooltips (`MacTooltipService` & `MacElement.Tooltip`)

Every `MacElement` includes `Tooltip`, `TooltipShortcut`, and `TooltipPlacement` (`Auto`, `Top`, `Bottom`, `Left`, `Right`). `MacWindowRoot.TooltipService` automatically manages:

- **Cold hover delay** (`ShowDelaySeconds`, default `0.45s`) and smooth fade-out (`HideDelaySeconds`, default `0.10s`).
- **Warm-window transitions** (`WarmWindowSeconds`, default `0.30s`): moving immediately across neighboring toolbar buttons displays subsequent tooltips instantaneously without waiting for the cold delay again.
- **Viewport-safe placement**: `ComputePlacement(...)` flips opposite edges when clipped and clamps strictly inside the viewport with an 8 DIP margin.
- **Zero idle CPU**: `GetNextWakeDelaySeconds()` returns `null` when idle so the host event loop sleeps cleanly.
- **Composite controls**: Custom controls can override `MacElement.ResolveTooltipText(MacPoint windowPoint, out string? shortcut)` to supply per-item tooltips (used by `MacTabStrip`, toolbars, and status bars).

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Overlay;

var root = new MacWindowRoot();

var saveBtn = new MacPushButton("Save", MacButtonVariant.Primary)
    .WithTooltip("Save active document", shortcut: "Ctrl+S", placement: MacTooltipPlacement.Bottom);

var syncBtn = new MacIconButton(MacIconGlyph.Refresh, showBackground: true)
    .WithTooltip("Sync workspace", shortcut: "Ctrl+Shift+R", placement: MacTooltipPlacement.Top);

// Tune window-level timing or trigger programmatically
root.TooltipService.ShowDelaySeconds = 0.35;
root.TooltipService.WarmWindowSeconds = 0.30;
root.TooltipService.ShowImmediate(saveBtn, "Auto-save enabled", shortcut: "Ctrl+S");
root.TooltipService.Hide();
```

### 1.7 Fluent Builder Extensions (`MacFluentExtensions`)

`MacUI.Sharp.Core.MacFluentExtensions` eliminates boilerplate across the visual tree while keeping strict static typing (100% NativeAOT-safe):

| Category | Key Fluent Methods |
| :--- | :--- |
| **Geometry & Alignment** | `WithName`, `WithSize`, `WithWidth`, `WithHeight`, `WithMinSize`, `WithMaxSize`, `WithMargin`, `WithPadding`, `WithHorizontalAlignment`, `WithVerticalAlignment`, `WithZIndex`, `WithClipToBounds` |
| **Visuals & Transforms** | `WithOpacity`, `WithEnabled`, `WithVisible`, `WithTheme`, `WithCursor`, `WithRenderTransform`, `WithClass`, `WithStyleSheet`, `WithCustomTheme` |
| **Accessibility, Tooltips & Input** | `WithAutomationId`, `WithLiveRegion`, `WithTooltip`, `WithTabIndex`, `WithTag`, `WithAllowDrop`, `WithEventHandler`, `WithKeyBinding`, `WithKeyChord` |
| **Layout Positioning** | `AtLeft`, `AtTop`, `AtRight`, `AtBottom`, `AtPosition`, `InGridCell`, `WithSplitterDirection`, `WithKeyboardIncrement` |
| **Editors & Rich Content** | `WithPasswordReveal`, `WithClearButton`, `WithMaxLength`, `WithWordWrap`, `WithTabSize`, `WithFormattedText`, `WithAllowSelection`, `WithRenderCallback`, `WithAnimatedRenderCallback` |
| **Pickers, Tabs & Web** | `WithSelectedDateTime`, `WithDateTimeRange`, `WithDateTimeFormat`, `WithClearable`, `WithShowAddButton`, `WithAllowTabReorder`, `WithAllowTearOff`, `WithSource`, `WithHtml`, `WithAddressChrome`, `WithZoomFactor` |
| **Data, Charts, Forms & DevTools** | `WithAllowColumnReorder`, `WithRowContextMenu`, `WithSelectionMode`, `WithItemSize`, `WithGridSpacing`, `WithFixedColumns`, `WithChartType`, `WithSecondaryYAxis`, `WithZoomAndPan`, `WithGaugeRange`, `WithFormLayout`, `WithSubmitOnEnter`, `WithDevTools` |

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

var root = new MacWindowRoot()
    .WithCustomTheme(MacColor.FromHex("#14B8A6"), MacThemeMode.Dark, MacVisualStyle.LiquidGlass)
    .WithDevTools();

var submitButton = new MacPushButton("Deploy", MacButtonVariant.Primary)
    .WithName("DeployButton")
    .WithAutomationId("deploy-btn")
    .WithSize(140f, 32f)
    .WithTooltip("Deploy release build", "Ctrl+Shift+D")
    .WithClass("primary-cta");
```

---

## 2. Enterprise Data & Virtualization {#enterprise-data}

All data-intensive controls use `MacVirtualizingViewport` and `MacSelectionModel` (`MacUI.Sharp.Data`) to achieve strict **O(visible)** rendering regardless of dataset scale (100,000+ rows or cards).

### 2.1 Enterprise Data Grid (`MacDataGrid`)

`MacDataGrid` (`MacUI.Sharp.Controls`) delivers Finder/Numbers-grade data browsing with zero-reflection binding support for NativeAOT:

| Feature | Key APIs |
| :--- | :--- |
| **Frozen Columns (Left & Right)** | `MacDataGridColumn.FreezePosition = MacDataGridFreezePosition.Left` / `None` / `Right` (renders pinned bands with crisp edge shadows while the center band scrolls horizontally) |
| **Column Sizing Modes** | `MacDataGridColumn.WidthMode = MacDataGridColumnWidthMode.Pixel` / `Star` (`StarWeight`) / `Auto` / `Fill`, constrained by `MinWidth` & `MaxWidth` |
| **Header Drag-Reorder** | `AllowColumnReorder = true`, `ReorderColumn(col, newDisplayIndex)`, `MacDataGridColumn.DisplayIndex`, `ColumnReordered` event |
| **Column Visibility Menu** | `MacDataGridColumn.IsVisible`, `ToggleColumnVisibility(col, visible)`, `BuildColumnVisibilityMenu()` (returns a ready-to-show `MacContextMenu`) |
| **Shift Multi-Column Sort** | Hold `Shift` and click column headers, or call `ApplyColumnSort(col, appendMultiSort: true)` / `SortByColumns(...)`; inspect active levels via `SortDescriptors` |
| **Global & Per-Column Filters** | Global `FilterText` / `CustomFilter`; per-column `MacDataGridColumn.IsFilterable`, `FilterText`, `FilterPredicate`, `SetColumnFilter(col, text)`, `ClearColumnFilters()` |
| **Native Checkbox Columns** | `IsCheckBoxColumn = true` paired with zero-reflection `CheckStateSelector` & `CheckStateSetter` |
| **TSV & CSV Export** | `CopySelectionAsTsv(includeHeaders: false)` and `ExportSelectionAsCsv(includeHeaders: true)` (with RFC 4180 quoting) |
| **Inline IME Editing & Summary** | `IsEditable = true` + `ValueSetter`, `BeginEdit` / `CommitEdit` / `CancelEdit`, `CellEdited`, `ShowSummaryRow = true` + `SummarySelector`, `RowContextMenu` |

> **NativeAOT Best Practice**: Always supply `ValueSelector` / `ValueSetter` (and `CheckStateSelector` / `CheckStateSetter` for checkbox columns) on `MacDataGridColumn`, or bind `MacDataGridRow` dictionary rows. This keeps `MacDataGrid` 100% reflection-free under trimming and NativeAOT.

```csharp
using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;

public sealed class TaskItem
{
    public int Id { get; set; }
    public bool IsDone { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Owner { get; set; } = string.Empty;
    public double Hours { get; set; }
}

var grid = new MacDataGrid
{
    RowHeight = 30f,
    AlternatingRows = true,
    ShowSummaryRow = true
}
.WithSelectionMode(MacSelectionMode.Multiple)
.WithAllowColumnReorder(true);

var doneCol = new MacDataGridColumn("IsDone", "Done", 64f, MacTextAlignment.Center)
{
    FreezePosition = MacDataGridFreezePosition.Left,
    IsCheckBoxColumn = true,
    CheckStateSelector = item => ((TaskItem)item).IsDone,
    CheckStateSetter = (item, isChecked) => ((TaskItem)item).IsDone = isChecked
};

var idCol = new MacDataGridColumn("Id", "ID", 72f, MacTextAlignment.End)
{
    FreezePosition = MacDataGridFreezePosition.Left,
    WidthMode = MacDataGridColumnWidthMode.Pixel,
    ValueSelector = item => ((TaskItem)item).Id.ToString(CultureInfo.InvariantCulture)
};

var titleCol = new MacDataGridColumn("Title", "Task Title")
{
    WidthMode = MacDataGridColumnWidthMode.Star,
    StarWeight = 2f,
    MinWidth = 180f,
    IsEditable = true,
    ValueSelector = item => ((TaskItem)item).Title,
    ValueSetter = (item, text) => ((TaskItem)item).Title = text
};

var ownerCol = new MacDataGridColumn("Owner", "Owner")
{
    WidthMode = MacDataGridColumnWidthMode.Auto,
    MinWidth = 100f,
    ValueSelector = item => ((TaskItem)item).Owner
};

var hoursCol = new MacDataGridColumn("Hours", "Hours", 96f, MacTextAlignment.End)
{
    FreezePosition = MacDataGridFreezePosition.Right,
    WidthMode = MacDataGridColumnWidthMode.Pixel,
    ValueSelector = item => ((TaskItem)item).Hours.ToString("0.0", CultureInfo.InvariantCulture),
    SummarySelector = rows =>
    {
        double total = 0;
        for (int i = 0; i < rows.Count; i++)
            total += ((TaskItem)rows[i]).Hours;
        return $"{total:0.0}h";
    }
};

grid.AddColumn(doneCol)
    .AddColumn(idCol)
    .AddColumn(titleCol)
    .AddColumn(ownerCol)
    .AddColumn(hoursCol);

grid.SetItems(new[]
{
    new TaskItem { Id = 101, IsDone = true,  Title = "Wayland clipboard bridge", Owner = "Alice", Hours = 6.5 },
    new TaskItem { Id = 102, IsDone = false, Title = "Win32 UIA tree sync",      Owner = "Bob",   Hours = 8.0 },
    new TaskItem { Id = 103, IsDone = false, Title = "Skia SaveLayer audit",     Owner = "Alice", Hours = 4.5 }
});

// Multi-column sort (Owner ASC, then Hours DESC)
grid.SortByColumns(
    new MacDataGridSortDescriptor(ownerCol, ascending: true, orderIndex: 0),
    new MacDataGridSortDescriptor(hoursCol, ascending: false, orderIndex: 1));

// Per-column filter + built-in visibility menu + TSV/CSV export
grid.SetColumnFilter(ownerCol, "Alice");
MacContextMenu columnsMenu = grid.BuildColumnVisibilityMenu();
grid.Selection.SelectAll(grid.ViewItems.Count);
string csv = grid.ExportSelectionAsCsv(includeHeaders: true);
string tsv = grid.CopySelectionAsTsv(includeHeaders: false);
```

### 2.2 Hierarchical Trees (`MacTreeView` & `MacTreeDataGrid`)

Both controls share the `MacTreeNode` hierarchy model and render flattened visible rows in **O(visible)** time:

| Capability | `MacTreeView` | `MacTreeDataGrid` |
| :--- | :--- | :--- |
| **Multi-Select** | `SelectionMode = Multiple`, `SelectedNodes`, `SelectedNodesChanged`, `SelectAllVisible()`, `Ctrl+Click` / `Shift+Click` | `SelectionMode = Multiple`, `SelectedNodes`, `SelectNodes(...)`, `ToggleNodeSelection(...)`, `SelectRange(...)`, `SelectAll()` |
| **Drag-Reparent & Cycle Guard** | `AllowDragReorder = true`, `TryMoveNode(node, newParent, index)`, `NodeMoved`, `MacTreeNode.CanDrag` / `CanDrop` + Floyd `IsDescendantOf` cycle guard | Structural mutations via `MacTreeNode` enforce the same `IsDescendantOf` cycle guard |
| **Async Lazy Loading** | `node.HasUnrealizedChildren = true` + `node.ChildrenLoader` (auto-invoked on expand with inline spinner) | Same `MacTreeNode.ChildrenLoader`, plus explicit `await treeGrid.ExpandAsync(node, ct)` |
| **F2 Inline Rename** | `AllowInlineRename = true`, `BeginRename()`, `CommitRename()`, `CancelRename()`, `NodeRenamed`, `node.CanRename` | `BeginRename()`, `CommitRename()`, `CancelRename()`, `NodeRenamed` with inline IME support |
| **Extra Specialties** | Cascading tri-state checkboxes (`ShowCheckBoxes`, `CascadeCheckState`, `GetCheckedNodes()`) | Sticky sortable columns (`MacTreeColumn` with `SortComparer`, `SortByColumn`), ancestor-preserving `FilterText` & `FilterPredicate` |

```csharp
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;

// 1. Lazy-loaded node with async ChildrenLoader
var remoteRoot = new MacTreeNode("remote", "Cloud Buckets", MacIconGlyph.Folder)
{
    HasUnrealizedChildren = true,
    ChildrenLoader = async (parent, ct) =>
    {
        await Task.Delay(120, ct);
        return new[]
        {
            new MacTreeNode("b1", "prod-assets", MacIconGlyph.Folder,
                columnValues: new Dictionary<string, string> { ["region"] = "us-east", ["size"] = "4.2 GB" }),
            new MacTreeNode("b2", "ci-artifacts", MacIconGlyph.Folder,
                columnValues: new Dictionary<string, string> { ["region"] = "eu-west", ["size"] = "1.8 GB" })
        };
    }
};

// 2. MacTreeView with multi-select, drag-reparenting (cycle-guarded), and F2 rename
var treeView = new MacTreeView
{
    SelectionMode = MacSelectionMode.Multiple,
    AllowDragReorder = true,
    AllowInlineRename = true,
    ShowCheckBoxes = true,
    CascadeCheckState = true
};
treeView.AddRoot(remoteRoot);
treeView.NodeMoved += (moved, newParent, idx) =>
    Console.WriteLine($"Moved '{moved.Label}' under '{newParent?.Label ?? "<root>"}' at {idx}");
treeView.NodeRenamed += (node, oldLabel, newLabel) =>
    Console.WriteLine($"Renamed '{oldLabel}' -> '{newLabel}'");

// Programmatic cycle-safe move (returns false if newParent is self or a descendant)
// bool ok = treeView.TryMoveNode(childNode, targetFolder, insertIndex: 0);

// 3. Multi-column MacTreeDataGrid sharing the same MacTreeNode model
var treeGrid = new MacTreeDataGrid
{
    SelectionMode = MacSelectionMode.Multiple,
    AlternatingRows = true
}
.AddColumn(new MacTreeColumn("name", "Resource", 220f))
.AddColumn(new MacTreeColumn("region", "Region", 120f))
.AddColumn(new MacTreeColumn("size", "Size", 100f, MacTextAlignment.End));

treeGrid.AddRoot(remoteRoot);
treeGrid.SortByColumn(0, ascending: true);
```

### 2.3 2D Virtual Card Grid (`MacCollectionView`)

`MacCollectionView` renders responsive multi-column card galleries scaling smoothly to **100,000+ items** by virtualizing rows and only painting visible cards (`LastRenderedItemCount`):

- **Data Modes**: Pass a backing list with `SetItems(items)` or operate with zero object allocation via `SetItemCount(100_000)`.
- **Responsive or Fixed Columns**: Automatically derives `ColumnsCount` from viewport width, `ItemWidth`, and `ColumnSpacing`, or locks to `FixedColumnCount`.
- **O(1) Range Selection & 2D Keyboard Navigation**: Supports `Up`/`Down`/`Left`/`Right`/`Home`/`End`/`PageUp`/`PageDown`, `Shift+Click` range select, and O(1) memory `SelectAll()`.
- **Rendering**: Built-in squircle macOS cards via `ItemLabelSelector` / `ItemSubtitleSelector`, or full custom painting via `ItemRenderer`.

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;

var gallery = new MacCollectionView
{
    SelectionMode = MacSelectionMode.Multiple,
    ItemLabelSelector = item => item?.ToString() ?? "Asset",
    ItemSubtitleSelector = _ => "PNG · 2048×2048"
}
.WithItemSize(180f, 132f)
.WithGridSpacing(12f, 12f)
.WithFixedColumns(null); // Responsive auto-columns

gallery.SetItemCount(100_000);
gallery.ItemActivated += (index, _) => Console.WriteLine($"Opened card #{index}");
gallery.ScrollToIndex(25_000);
```

### 2.4 Variable-Height Virtual List (`MacVirtualListView`)

`MacVirtualListView` supports **1,000,000+ rows** with two automatic execution paths:

- **Fixed-height O(1) fast path** (when `ItemHeightProvider == null`): Uses uniform `ItemHeight` and constant-time arithmetic via `MacVirtualizingViewport.ComputeFixedHeightRange`.
- **Variable-height O(log N) path** (when `ItemHeightProvider != null`): Lazily caches a double-precision cumulative prefix-sum table of heights (clamped to `MinVariableItemHeight`, default `24` DIP) and resolves scroll hit-testing and visible ranges via **O(log N) binary search** (`FindIndexAtOffset`, `GetItemOffset`, `GetItemHeight`, `GetTotalContentHeight`). Call `InvalidateItemHeights()` whenever dynamic item heights change in place.

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;

var logList = new MacVirtualListView
{
    ItemCount = 250_000,
    MinVariableItemHeight = 28f,
    ItemHeightProvider = index => (index % 5 == 0) ? 68f : 34f,
    TextProvider = index => $"Event #{index:N0}",
    SubtitleProvider = index => (index % 5 == 0) ? "Multi-line stack trace payload" : "INFO"
};
logList.Selection.SelectionMode = MacSelectionMode.Multiple;
logList.ItemActivated += index => Console.WriteLine($"Inspecting row {index}");

// O(log N) lookup and O(1) offset jump
int rowAtOffset = logList.FindIndexAtOffset(12_000f);
logList.ScrollToIndex(50_000);
```

---

## 3. Editors, Rich Content & Pickers {#editors-and-pickers}

### 3.1 Single-Line Input & Rich IME (`MacTextField`)

`MacTextField` provides single-line editing with undo/redo (`CanUndo`/`CanRedo`), right-click edit context menu, validation integration, and three production-ready UX additions:

- **Password Reveal Eye**: Set `IsPassword = true` and `ShowPasswordRevealButton = true` (or `.WithPasswordReveal(show: true, hideOnBlur: true)`). Clicking the trailing eye icon toggles `IsPasswordRevealed` and raises `PasswordRevealedChanged`; when `HidePasswordOnBlur` is `true` (default), focus loss automatically re-masks the secret.
- **Built-In Clear Button**: Enable `ShowClearButton = true` (or `.WithClearButton()`) to show a trailing `×` button whenever text is non-empty, clearing the field and raising `Cleared`.
- **Rich CJK IME Clauses**: Implements `SupportsInlineImeComposition` and renders native pre-edit spans (`ImeCompositionText` and `ImeCompositionClauses` of `MacImeClauseSpan`) with distinct visual underlines matching Win32/Linux `MacImeClauseAttribute` (`Input`, `TargetConverted`, `Converted`, `TargetNotConverted`, `InputError`).

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;

var apiKeyField = new MacTextField("Enter API token…")
{
    IsPassword = true
}
.WithPasswordReveal(show: true, hideOnBlur: true)
.WithClearButton(true)
.WithMaxLength(128);

apiKeyField.PasswordRevealedChanged += revealed =>
    Console.WriteLine(revealed ? "Token visible" : "Token masked");
apiKeyField.Cleared += () => Console.WriteLine("Token cleared");
```

### 3.2 Code & Multi-Line Text Editors (`MacCodeEditor` & `MacTextArea`)

Both `MacCodeEditor` and `MacTextArea` share a consistent editing model designed for developer tools and long-form authoring:

- **WordWrap vs. Horizontal Scrolling**: Set `WordWrap = true` for soft line wrapping to the viewport width, or `WordWrap = false` to enable horizontal scrolling (`ScrollOffsetX` + embedded `HorizontalScrollBar`).
- **Built-In Find & Replace (`Ctrl+F` / `Ctrl+H`)**:
  - Press **`Ctrl+F`** (or call `OpenFind()`) for the inline frosted Find bar; press **`Ctrl+H`** (or call `OpenReplace()`) to expand Replace controls.
  - Programmatic APIs: `FindQuery`, `ReplaceQuery`, `FindMatchCase`, `FindWholeWord` (`MacCodeEditor`), `FindMatchCount`, `ActiveFindMatchIndex`, `FindNext()`, `FindPrevious()`, `ReplaceCurrent()`, `ReplaceAll()`, `CloseFindReplace()`.
- **Indentation (`Tab` & `Shift+Tab`)**: Pressing `Tab` indents the selection or inserts spaces/tab stops according to `TabSize`; pressing **`Shift+Tab`** unindents the active line or every line covered by a multi-line selection (on `MacTextArea`, controlled by `AcceptsTab = true`).
- **Syntax Highlighting (`MacCodeEditor`)**: Zero-dependency `MacCodeSyntaxTokenizer` supporting `MacCodeLanguage.PlainText`, `CSharp`, `Json`, `Xml`, `Markdown`, and `Sql`, plus line numbers (`ShowLineNumbers`), current-line highlight (`HighlightCurrentLine`), bracket matching (`HighlightMatchingBrackets`), and monospace ligatures (`EnableLigatures`).

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;

var codeEditor = new MacCodeEditor
{
    Language = MacCodeLanguage.CSharp,
    ShowLineNumbers = true,
    HighlightCurrentLine = true,
    HighlightMatchingBrackets = true,
    EnableLigatures = true,
    Text = "public sealed class Greeter\n{\n    public string Hello() => \"MacUI.Sharp\";\n}"
}
.WithWordWrap(false) // Horizontal scroll mode (HorizontalScrollBar auto-activates)
.WithTabSize(4);

// Programmatic Find & Replace (mirrors Ctrl+F / Ctrl+H)
codeEditor.OpenReplace("Greeter");
codeEditor.ReplaceQuery = "AppGreeter";
codeEditor.FindMatchCase = true;
codeEditor.FindWholeWord = true;
int replaced = codeEditor.ReplaceAll();
codeEditor.CloseFindReplace();

var notesArea = new MacTextArea("Release notes…")
    .WithWordWrap(true)
    .WithTabSize(2);
notesArea.ShowLineNumbers = true;
notesArea.AcceptsTab = true; // Enables Tab indent and Shift+Tab unindent
```

### 3.3 Interactive Markdown Viewer (`MacMarkdownView`)

`MacMarkdownView` (`MacUI.Sharp.Controls`) renders headings, rich inline runs, tables, blockquotes, task lists (`StrikethroughCompletedTasks`), clickable links (`LinkClicked`), and two interactive capabilities:

- **Text Selection & Copy**: With `AllowSelection = true`, users can drag-select across paragraphs, lists, tables, and code blocks, or press `Ctrl+A` / `Ctrl+C`. Programmatic APIs include `Select(start, length)`, `SelectAll()`, `ClearSelection()`, `CopySelection()`, `SelectedText`, and `SelectionChanged`.
- **Syntax-Highlighted Code Blocks with One-Click Copy**: Fenced code blocks (` ```csharp `, ` ```json `, ` ```sql `, ` ```xml `, etc.) are tokenized by `MacCodeSyntaxTokenizer` and include a header pill plus a built-in copy button (`CodeBlockCount`, `CopyCodeBlock(index)`, `CodeBlockCopied`, `GetCodeBlockCopyButtonBounds(index)`).

````csharp
using System;
using MacUI.Sharp.Controls;

var markdownView = new MacMarkdownView(
"""
# MacUI.Sharp V0.9-RC3

- [x] Win32 & Linux (X11 + Wayland)
- [x] NativeAOT & Trimming Ready

```csharp
var root = new MacWindowRoot();
```
""")
{
    AllowSelection = true,
    StrikethroughCompletedTasks = true
};

markdownView.LinkClicked += url => Console.WriteLine($"Open link: {url}");
markdownView.CodeBlockCopied += (code, lang) => Console.WriteLine($"Copied {lang} snippet ({code.Length} chars)");
````

### 3.4 Unified Date & Time Picker (`MacDateTimePicker`)

`MacDateTimePicker` combines a calendar grid and hour/minute/(optional) second steppers inside a single frosted popover with `Now`, `Clear`, and `Done` actions:

```csharp
using System;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;

var releasePicker = new MacDateTimePicker()
    .WithSelectedDateTime(DateTime.Now)
    .WithDateTimeRange(DateTime.Today.AddDays(-7), DateTime.Today.AddMonths(3))
    .WithDateTimeFormat("yyyy-MM-dd HH:mm:ss", use24Hour: true, showSeconds: true)
    .WithClearable(true);

releasePicker.SelectedDateTimeChanged += dt =>
    Console.WriteLine(dt.HasValue ? dt.Value.ToString("O") : "<cleared>");
```

### 3.5 Browser & Document Tab Strip (`MacTabStrip`)

`MacTabStrip` models Safari and Xcode document tabs with compact pinned icon tabs, dirty indicator dots (`IsDirty`), badges (`BadgeText`), trailing `+` button (`Ctrl+T`), horizontal drag-reordering, vertical tear-off detection, cancellable closing, and an automatic `»` overflow popup menu when tabs exceed available width:

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;

var tabs = new MacTabStrip()
    .WithShowAddButton(true)
    .WithAllowTabReorder(true)
    .WithAllowTearOff(true);

tabs.AddTab(new MacTabStripItem("Overview", MacIconGlyph.Home, isClosable: false, isPinned: true))
    .AddTab(new MacTabStripItem("Program.cs", MacIconGlyph.FileCode) { IsDirty = true, Tooltip = "src/Program.cs" })
    .AddTab(new MacTabStripItem("Logs", MacIconGlyph.FileText) { BadgeText = "12" });

tabs.TabClosing += args =>
{
    if (args.Item.IsDirty)
        args.Cancel = true; // Prompt user before closing unsaved tab
};
tabs.AddTabRequested += () => tabs.AddTab($"Untitled {tabs.Items.Count + 1}", MacIconGlyph.File);
tabs.TabTearOffRequested += (item, releasePos) =>
    Console.WriteLine($"Detach tab '{item.Title}' at ({releasePos.X:0}, {releasePos.Y:0})");
```

### 3.6 Embedded Web Content (`MacWebView`)

`MacWebView` inherits from `MacNativeControlHost` and hosts any pluggable, zero-reflection **`IMacWebViewAdapter`** (such as WebView2 on Windows or WebKitGTK/CEF on Linux) without hard third-party NuGet dependencies:

- **Safari-Style Address Chrome**: Setting `ShowAddressChrome = true` displays Back, Forward, Reload/Stop buttons and a URL pill while automatically offsetting the embedded native child handle bounds below the chrome bar.
- **Navigation & Messaging**: Supports `Source`, `Navigate(string/Uri)`, `NavigateToString(html, baseUri)`, `GoBack()`, `GoForward()`, `Reload()`, `Stop()`, `ZoomFactor` (`0.25..5.0`), `ExecuteScriptAsync(...)`, `PostWebMessageAsString(...)`, cancellable `NavigationStarting`, `NavigationCompleted`, `DocumentTitleChanged`, and `WebMessageReceived`.
- **Deterministic Headless Mode**: When no native adapter is attached (for example in headless CI tests), `MacWebView` deterministically manages history, extracts `<title>` tags, renders an offline preview card, evaluates common expressions in `ExecuteScriptAsync`, and loops back `PostWebMessageAsString` to `WebMessageReceived`.

```csharp
using System;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;

var webView = new MacWebView(adapter: null) // Pass a Win32 WebView2 or Linux WebKitGTK IMacWebViewAdapter at runtime
    .WithAddressChrome(true)
    .WithZoomFactor(1.0)
    .WithHtml("<html><head><title>Release Notes</title></head><body><h1>MacUI.Sharp V0.9-RC3</h1></body></html>");

webView.NavigationStarting += args =>
{
    if (args.Uri?.Host.EndsWith("blocked.example", StringComparison.OrdinalIgnoreCase) == true)
        args.Cancel = true;
};

webView.WebMessageReceived += e => Console.WriteLine($"Web message: {e.Message}");
webView.PostWebMessageAsString("{\"action\":\"ping\"}");
```

### 3.7 Native Vector Charts (`MacChart`)

`MacChart` renders **11 native vector chart types** (`MacChartType`) using Catmull-Rom cubic Bezier curves, Squircle bars, cubic Bezier pie/gauge arcs, Heckbert nice-scale axes (`MacChartScaleMath`), NaN/Infinity gap handling, clickable legend pills, hover crosshairs, and frosted Liquid Glass tooltips:

| `MacChartType` | Best Used For | Key Configuration |
| :--- | :--- | :--- |
| `Line` | Multi-series time/category trends | `MacChartSeries.SmoothCurve`, `StrokeWidth`, `ShowDataPoints` |
| `Area` | Trend volume with vertical gradient wash | `SmoothCurve`, `AxisSide` |
| `Bar` | Grouped vertical column comparisons | `MacChartPoint.Color` overrides |
| `StackedBar` | Cumulative multi-series breakdown | Multiple `MacChartSeries` |
| `HorizontalBar` | Ranked category comparisons with left labels | Long category names |
| `Pie` | Proportional part-to-whole wedges | Spring pop-out on hover, clickable slice legend |
| `Donut` | Ring breakdown with centered KPI readout | `DonutInnerRatio` (`0.25..0.85`) |
| `Scatter` | Continuous numeric X/Y correlations | `MacChartSeries.XValues` |
| `Bubble` | Three-variable X/Y/size distributions | `MacChartSeries.XValues` + `MacChartSeries.BubbleSizes` |
| `Gauge` | 240° radial arc KPI / SLA meter | `GaugeMin`, `GaugeMax`, `GaugeValue`, `GaugeTarget`, `GaugeUnit` |
| `Sparkline` | Compact chromeless inline trend | Auto-hides surface, legend, and gridlines |

- **Dual-Y Axis**: Assign `AxisSide = MacChartAxisSide.Secondary` on any series (or call `.WithSecondaryYAxis(true, "Latency (ms)")`) to render an independently scaled right-hand Y-axis.
- **Interactive X-Axis Zoom & Pan**: Enable `AllowZoomAndPan = true` (or `.WithZoomAndPan()`) for mouse-wheel zooming (`ZoomX` in `[1..20]`) and horizontal drag-panning (`PanOffsetX` in `[0..1]`), alongside `ZoomIn()`, `ZoomOut()`, `ResetZoom()`, and `ZoomPanChanged`.

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

// 1. Dual-Y Line + Zoom & Pan
var perfChart = new MacChart("Throughput vs. Latency", "Last 6 builds", MacChartType.Line)
    .WithSecondaryYAxis(true, "p99 Latency (ms)")
    .WithZoomAndPan(true)
    .AddSeries(new MacChartSeries("Requests/s", new[]
    {
        new MacChartPoint("B1", 1200),
        new MacChartPoint("B2", 1480),
        new MacChartPoint("B3", 1720),
        new MacChartPoint("B4", 2150)
    }, MacColor.FromHex("#007AFF")) { AxisSide = MacChartAxisSide.Primary })
    .AddSeries(new MacChartSeries("p99 Latency", new[]
    {
        new MacChartPoint("B1", 14.2),
        new MacChartPoint("B2", 12.8),
        new MacChartPoint("B3", 11.4),
        new MacChartPoint("B4", 9.6)
    }, MacColor.FromHex("#FF9500")) { AxisSide = MacChartAxisSide.Secondary });

// 2. Bubble chart with continuous XValues and BubbleSizes
var bubbleChart = new MacChart("Cluster Utilization", null, MacChartType.Bubble)
    .AddSeries(new MacChartSeries("Nodes", new[]
    {
        new MacChartPoint("us-1", 42),
        new MacChartPoint("eu-1", 68),
        new MacChartPoint("ap-1", 81)
    }, MacColor.FromHex("#34C759"))
    {
        XValues = new[] { 12.0, 28.0, 46.0 },
        BubbleSizes = new[] { 18.0, 45.0, 72.0 }
    });

// 3. Radial Gauge & Inline Sparkline
var cpuGauge = new MacChart("Frame Budget", null, MacChartType.Gauge)
    .WithGaugeRange(0, 100, target: 85, unit: "%");
cpuGauge.GaugeValue = 74;

var sparkline = new MacChart(chartType: MacChartType.Sparkline)
    .WithSize(120f, 30f)
    .AddSeries("FPS", new[]
    {
        new MacChartPoint("1", 118),
        new MacChartPoint("2", 120),
        new MacChartPoint("3", 119),
        new MacChartPoint("4", 120)
    });
```

### 3.8 Dockable Multi-Pane Workspace (`MacDockWorkspace`)

`MacDockWorkspace` implements an Xcode-inspired four-zone layout (`MacDockZone.Left`, `Center`, `Right`, `Bottom`) with draggable hairline splitters, interactive drag-docking between zones, and zero-reflection JSON layout persistence that works identically on `net48` and `net8.0–net11.0` NativeAOT:

```csharp
using MacUI.Sharp.Controls;

var workspace = new MacDockWorkspace
{
    AllowDragDocking = true,
    LeftWidth = 240f,
    RightWidth = 280f,
    BottomHeight = 180f
};

workspace
    .AddPane(new MacDockPane("explorer", "Explorer", new MacTreeView(), MacDockZone.Left, MacIconGlyph.Folder, canClose: false))
    .AddPane(new MacDockPane("editor", "Program.cs", new MacCodeEditor(), MacDockZone.Center, MacIconGlyph.FileCode))
    .AddPane(new MacDockPane("inspector", "Inspector", new MacPropertyGrid(), MacDockZone.Right, MacIconGlyph.Sliders))
    .AddPane(new MacDockPane("console", "Output", new MacTextArea { IsReadOnly = true }, MacDockZone.Bottom, MacIconGlyph.FileText));

workspace.PaneDocked += (pane, zone) => Console.WriteLine($"Docked '{pane.Title}' -> {zone}");

// Programmatic re-docking + JSON persistence (zero reflection)
workspace.DockPane("console", MacDockZone.Right);
string savedLayoutJson = workspace.SaveLayoutJson();

// Later on app startup:
bool restored = workspace.RestoreLayoutJson(savedLayoutJson);
```

### 3.9 Typed Property Inspector (`MacPropertyGrid`)

`MacPropertyGrid` provides an Xcode-style categorized inspector with live search filtering, collapsible categories, a description footer, and two major V0.9 upgrades:

- **NativeAOT-Safe `BindTarget<T>`**: Bind any strongly typed model via `MacPropertyDescriptor<T>` delegates (`Getter` / `Setter`) with zero reflection and live write-back (call `RefreshValues()` if the model mutates externally). A reflection-based `BindObject(object?)` helper is also available for non-trimmed desktop applications.
- **Real Frosted Popups for Enum & Color Rows**: Clicking a `MacPropertyKind.Enum` (`Choice`) row opens a real `MacContextMenu` dropdown (`OpenChoicePopup`, `ActiveChoiceMenu`); clicking a `MacPropertyKind.Color` row opens a real interactive `MacColorPicker` popover (`OpenColorPopup`, `ActiveColorPicker`), dismissing cleanly with `CloseActivePopup()`.

```csharp
using System;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

public sealed class CanvasLayerSettings
{
    public string Name { get; set; } = "Hero Glass";
    public string BlendMode { get; set; } = "Normal";
    public double Opacity { get; set; } = 0.85;
    public bool ClipToBounds { get; set; } = true;
    public MacColor Tint { get; set; } = MacColor.FromHex("#007AFF");
}

var settings = new CanvasLayerSettings();
var inspector = new MacPropertyGrid
{
    ShowSearchBox = true,
    ShowDescriptionFooter = true,
    LabelColumnRatio = 0.42f
};

inspector.BindTarget(settings, new[]
{
    new MacPropertyDescriptor<CanvasLayerSettings>(
        key: "name", name: "Layer Name", category: "General", kind: MacPropertyKind.Text,
        getter: s => s.Name, setter: (s, v) => s.Name = v?.ToString() ?? string.Empty,
        description: "Display name shown in the layer tree."),

    new MacPropertyDescriptor<CanvasLayerSettings>(
        key: "blend", name: "Blend Mode", category: "Compositing", kind: MacPropertyKind.Enum,
        getter: s => s.BlendMode, setter: (s, v) => s.BlendMode = v?.ToString() ?? "Normal",
        description: "Opens a frosted MacContextMenu dropdown.",
        options: new[] { "Normal", "Multiply", "Screen", "Overlay" }),

    new MacPropertyDescriptor<CanvasLayerSettings>(
        key: "opacity", name: "Opacity", category: "Compositing", kind: MacPropertyKind.Slider,
        getter: s => s.Opacity, setter: (s, v) => s.Opacity = Convert.ToDouble(v),
        description: "Group compositing opacity.", min: 0.0, max: 1.0, step: 0.05),

    new MacPropertyDescriptor<CanvasLayerSettings>(
        key: "clip", name: "Clip To Bounds", category: "Layout", kind: MacPropertyKind.Toggle,
        getter: s => s.ClipToBounds, setter: (s, v) => s.ClipToBounds = v is bool b && b),

    new MacPropertyDescriptor<CanvasLayerSettings>(
        key: "tint", name: "Tint Color", category: "Appearance", kind: MacPropertyKind.Color,
        getter: s => s.Tint, setter: (s, v) => { if (v is MacColor c) s.Tint = c; },
        description: "Opens an interactive MacColorPicker popover.")
});
```

---

## 4. Data Binding & Forms {#data-binding-and-forms}

`MacUI.Sharp.Binding` delivers zero-reflection MVVM primitives that work seamlessly on `.NET Framework 4.8` and `.NET 8–11` (including NativeAOT) with automatic UI-thread marshaling via `MacDispatcher.Post` whenever notifications originate on background threads.

### 4.1 `MacBindableObject`, `MacObservableProperty<T>` & `MacBindingScope`

- **`MacBindableObject`**: Lightweight `INotifyPropertyChanged` base class with `SetProperty(ref field, value)` and deterministic `Subscribe(propertyName, handler)`.
- **`MacBindableValidationObject`**: Extends `MacBindableObject` with full `INotifyDataErrorInfo` support (`SetError`, `AddError`, `SetErrors`, `SetValidationResult`, `ClearErrors`, `HasErrors`, `ErrorsChanged`).
- **`MacObservableProperty<T>`**: Standalone reactive cell supporting `Value`, `ValueChanged`, `Subscribe(observer, emitInitial)`, loop-safe peer `BindTwoWay(other)`, derived projections `Select(...)` and `Combine(...)`, and `Detach()`.
- **`MacBindingScope`**: Deterministic subscription bag that disposes all tracked bindings manually or automatically when an attached `MacElement` detaches from the visual tree (`.DisposeWith(scope)` or `.DisposeWith(element)`).

```csharp
using MacUI.Sharp.Binding;

public sealed class ProfileViewModel : MacBindableValidationObject
{
    private string _displayName = "Alex";

    public string DisplayName
    {
        get => _displayName;
        set
        {
            if (SetProperty(ref _displayName, value))
            {
                SetError(nameof(DisplayName),
                    string.IsNullOrWhiteSpace(value) ? "Display name is required." : null);
            }
        }
    }

    // Reactive standalone properties with computed projection
    public MacObservableProperty<double> Scale { get; } = new(1.0);
    public MacObservableProperty<bool> CompactMode { get; } = new(false);
    public MacObservableProperty<string> Summary { get; }

    public ProfileViewModel()
    {
        Summary = Scale.Combine(CompactMode, (s, compact) =>
            $"{s:0.0}x ({(compact ? "Compact" : "Standard")})");
    }
}
```

### 4.2 Loop-Safe Bindings (`MacBindableExtensions.BindTwoWay`)

`MacBindableExtensions` provides one-line, re-entrancy-safe two-way bindings between `MacObservableProperty<T>` and controls (optionally registering directly with a `MacBindingScope`), plus `INotifyPropertyChanged` / `INotifyDataErrorInfo` helpers (`BindText`, `BindChecked`, `BindIsOn`, `BindValue`, `BindEnabled`, `BindVisible`, `BindValidation`):

| Control | Two-Way Bound Property (`BindTwoWay`) | Observable Type |
| :--- | :--- | :--- |
| `MacTextField`, `MacTextArea`, `MacCodeEditor`, `MacAutoCompleteBox` | `Text` | `MacObservableProperty<string>` |
| `MacEditableComboBox` | `Text` or `SelectedIndex` | `MacObservableProperty<string>` / `<int>` |
| `MacCheckBox`, `MacToggleButton` | `IsChecked` | `MacObservableProperty<bool>` |
| `MacSwitch` | `IsOn` | `MacObservableProperty<bool>` |
| `MacRadioButton` | `IsSelected` | `MacObservableProperty<bool>` |
| `MacSlider`, `MacNumericUpDown` | `Value` | `MacObservableProperty<double>` |
| `MacSegmentedControl`, `MacPopUpButton`, `MacComboBox`, `MacTabStrip` | `SelectedIndex` | `MacObservableProperty<int>` |
| `MacDatePicker` / `MacTimePicker` / `MacDateTimePicker` | `SelectedDate` / `SelectedTime` / `SelectedDateTime` | `DateTime` / `TimeSpan` / `DateTime?` |
| `MacColorWell` | `Color` | `MacObservableProperty<MacColor>` |

```csharp
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;

var vm = new ProfileViewModel();
var panel = new MacStackPanel(MacOrientation.Vertical, 10f);
var scope = MacBindingScope.AttachTo(panel); // Auto-disposes when panel detaches

var nameField = new MacTextField("Display name");
var scaleSlider = new MacSlider { Minimum = 0.5, Maximum = 2.0 };
var compactSwitch = new MacSwitch();
var summaryLabel = new MacLabel();

// INotifyPropertyChanged + INotifyDataErrorInfo bindings
nameField.BindText(vm, nameof(vm.DisplayName), m => m.DisplayName, (m, v) => m.DisplayName = v).DisposeWith(scope);
nameField.BindValidation(vm, nameof(vm.DisplayName)).DisposeWith(scope);

// Direct MacObservableProperty<T> two-way bindings
scaleSlider.BindTwoWay(vm.Scale, scope);
compactSwitch.BindTwoWay(vm.CompactMode, scope);
summaryLabel.BindText(vm.Summary, nameof(vm.Summary.Value), p => p.Value).DisposeWith(scope);

panel.AddRange(nameField, scaleSlider, compactSwitch, summaryLabel);
```

### 4.3 Full `ICommand` Parity

MacUI.Sharp extends `System.Windows.Input.ICommand` with `IMacCommand` (`NotifyCanExecuteChanged`) and `IMacAsyncCommand` (`IsRunning`, `CanBeCanceled`, `ExecuteAsync`, `Cancel`, `IsRunningChanged`), implemented by:

- **`MacRelayCommand`** & **`MacRelayCommand<T>`** — synchronous delegate commands.
- **`MacAsyncRelayCommand`** & **`MacAsyncRelayCommand<T>`** — re-entrancy-safe async commands with cooperative `CancellationToken` cancellation and safe `onException` routing for fire-and-forget `ICommand.Execute`.

Every primary interactive control exposes `Command` and `CommandParameter` and automatically synchronizes `IsEnabled` with `ICommand.CanExecute(CommandParameter)` using a **leak-free weak `CanExecuteChanged` listener**:

- **Buttons**: `MacPushButton`, `MacIconButton`, `MacToggleButton`, `MacBackButton`, `MacFloatButton`, `MacHyperlinkButton`
- **Toggles & Selection**: `MacCheckBox`, `MacRadioButton`, `MacSwitch`
- **Menus, Shortcuts & History**: `MacMenuItem`, `MacInputBinding` (`MacKeyBinding` / `MacMouseBinding`), and `MacUndoHistory` (`UndoCommand` / `RedoCommand`)

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;

var deployCmd = new MacAsyncRelayCommand(
    execute: async ct => await Task.Delay(1500, ct),
    onException: ex => Console.Error.WriteLine(ex.Message));

var cancelCmd = new MacRelayCommand(
    execute: () => deployCmd.Cancel(),
    canExecute: () => deployCmd.CanBeCanceled);

deployCmd.CanExecuteChanged += (_, _) => cancelCmd.NotifyCanExecuteChanged();

var deployBtn = new MacPushButton("Deploy", MacButtonVariant.Primary) { Command = deployCmd };
var cancelBtn = new MacPushButton("Cancel", MacButtonVariant.Destructive) { Command = cancelCmd };
var menuDeploy = MacMenuItem.Action("Deploy Now", shortcutText: "Ctrl+Shift+D");
menuDeploy.Command = deployCmd;
```

### 4.4 Declarative Forms (`MacForm` & `MacFormField`)

`MacForm` orchestrates multi-field layout, synchronous & asynchronous validation, dirty tracking (`IsDirty`), Enter-to-submit, submit-button state binding, and complete state reset:

- **Horizontal & Vertical Layouts**: Toggle `LayoutMode` between `MacFormLayoutMode.Vertical` (label above input) and `MacFormLayoutMode.Horizontal` (fixed `LabelWidth` column + `LabelGap` with `LabelAlignment` defaulting to `End`), or configure in one line with `.WithFormLayout(MacFormLayoutMode.Horizontal, labelWidth: 130f, labelGap: 12f)`. Helper hints and validation messages automatically align under the input column.
- **Enter-to-Submit**: `SubmitOnEnter` defaults to `true` (`.WithSubmitOnEnter(true)`). Pressing `Enter` inside a single-line input calls `Submit()` / `TrySubmit()`, validates every field, focuses and scrolls the first invalid field into view on failure, or raises `Submitted` when valid.
- **Complete `Reset()`**: Calling `form.Reset()` cancels any in-flight `SubmitAsync()`, clears `IsSubmitting`, restores each `MacFormField` to its configured `InitialValue`, runs custom `OnReset` callbacks, clears all validation errors and red error borders, resets `IsDirty` to `false`, refreshes `SubmitButton`, and raises `FormReset`.

```csharp
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;

var emailInput = new MacTextField("dev@company.com");
var passwordInput = new MacTextField("At least 8 characters") { IsPassword = true }
    .WithPasswordReveal(show: true);
var rememberCheck = new MacCheckBox("Keep me signed in", isChecked: true);

var submitBtn = new MacPushButton("Sign In", MacButtonVariant.Primary);
var resetBtn = new MacPushButton("Reset", MacButtonVariant.Secondary);

var form = new MacForm(spacing: 12f)
    .WithFormLayout(MacFormLayoutMode.Horizontal, labelWidth: 120f, labelGap: 12f)
    .WithSubmitOnEnter(true)
    .BindSubmitButton(submitBtn);

form.ValidateOnChange = true;
form.DisableSubmitWhenInvalid = true;

form.AddField(new MacFormField(
        label: "Email",
        input: emailInput,
        isRequired: true,
        validator: () => MacValidationRules.Email(emailInput.Text)
            ? MacValidationResult.Success
            : MacValidationResult.Error("Enter a valid email address."),
        hint: "Work or personal address")
    {
        InitialValue = string.Empty
    })
    .AddAsyncField(
        label: "Password",
        input: passwordInput,
        asyncValidator: async ct =>
        {
            await Task.Delay(50, ct);
            return passwordInput.Text.Length >= 8
                ? MacValidationResult.Success
                : MacValidationResult.Error("Password must be at least 8 characters.");
        },
        required: true)
    .AddField(new MacFormField("Session", rememberCheck) { InitialValue = true });

form.Submitted += () => Console.WriteLine($"Signed in as {emailInput.Text}");
form.FormReset += () => Console.WriteLine("Form restored to initial values");

submitBtn.Clicked += () => _ = form.SubmitAsync();
resetBtn.Clicked += () => form.Reset();
```

---

## Related Guides

- [Home](/en/) — Framework overview and capabilities
- [Getting Started](/en/usage/getting-started) — Single-package setup for `net48` and `net8.0–net11.0` on Windows & Linux
- [Theming & Liquid Glass](/en/usage/theming-and-liquid-glass) — Classic vs. Liquid Glass styles, OKLCH custom accents, and localization
- [Headless Testing & DevTools](/en/usage/headless-and-devtools) — Deterministic headless testing and the built-in F12 DevTools inspector
- [Platforms & Accessibility](/en/development/platforms-and-accessibility) — Win32, Linux X11/Wayland backends, UIA, and AT-SPI2
- [NativeAOT & Packaging](/en/development/nativeaot-and-packaging) — Trimming, NativeAOT publishing, and NuGet packaging
- [FAQ & Troubleshooting](/en/help/faq-and-troubleshooting) — Common build, rendering, and platform diagnostics
