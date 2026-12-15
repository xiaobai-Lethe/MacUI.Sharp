# 企业级数据网格、层级树、原生图表与工作区指南

本文档详细介绍 **MacUI.Sharp（V0.8-RC4 / `0.8.0-rc.4`）** 企业级数据与专业工作区套件的完整用法，涵盖十万行级企业数据网格（`MacDataGrid` / `MacTableView`）、层级树与多列树表格（`MacTreeNode` / `MacTreeView` / `MacTreeDataGrid` / `MacTreeSelect`）、变高虚拟列表与响应式卡片画廊（`MacVirtualListView` / `MacCollectionView`）、原生 **11 合一**图表引擎（`MacChart` / `MacChartScaleMath`）、Xcode 风格四区可停靠工作区（`MacDockWorkspace`）、Finder 原生文件对话框（`MacFileDialogView`）以及 Apple Messages (iMessage) 风格会话视图（`MacChatView`）。

所有控件均遵循 Apple macOS Sequoia & Liquid Glass 视觉语言，内置 Squircle 超椭圆圆角、顶部高光倒角、悬浮 `MacScrollBar`、严格 O(visible) 虚拟化渲染API与完整键鼠交互，并在 `.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`（Windows / Linux）下行为完全一致。

---

## 目录

1. [整体企业级架构总览](#_1-整体企业级架构总览)
2. [虚拟化数据网格与表格：`MacDataGrid` 与 `MacTableView`](#_2-虚拟化数据网格与表格-macdatagrid-与-mactableview)
3. [层级树视图：`MacTreeNode` 与 `MacTreeView`](#_3-层级树视图-mactreenode-与-mactreeview)
4. [多列树表格：`MacTreeDataGrid`](#_4-多列树表格-mactreedatagrid)
5. [毛玻璃树形下拉选择器：`MacTreeSelect`](#_5-毛玻璃树形下拉选择器-mactreeselect)
6. [虚拟列表与网格画廊：`MacVirtualListView` 与 `MacCollectionView`](#_6-虚拟列表与网格画廊-macvirtuallistview-与-maccollectionview)
7. [原生数据可视化图表：`MacChart` 与 `MacChartScaleMath`](#_7-原生数据可视化图表-macchart-与-macchartscalemath)
8. [Xcode 风格四区可停靠工作区：`MacDockWorkspace`](#_8-xcode-风格四区可停靠工作区-macdockworkspace)
9. [Finder 风格文件对话框：`MacFileDialogView`](#_9-finder-风格文件对话框-macfiledialogview)
10. [iMessage 风格聊天视图：`MacChatView`](#_10-imessage-风格聊天视图-macchatview)

---

## 1. 整体企业级架构总览

```mermaid
flowchart LR
    Suite["MacUI.Sharp V0.8 企业级套件"]
    Suite --> Grid["虚拟化表格"]
    Suite --> Tree["层级树与虚拟集合"]
    Suite --> Charts["11 合一原生图表"]
    Suite --> Workspace["工作区与专业视图"]

    Grid --> G1["MacDataGrid - 冻结列/多列排序/列过滤/TSV-CSV"]
    Grid --> G2["MacTableView - Finder 斑马纹快捷封装"]

    Tree --> T1["MacTreeView - 多选/拖拽重挂/懒加载/F2 重命名"]
    Tree --> T2["MacTreeDataGrid - 递归排序/祖先保留过滤"]
    Tree --> T3["MacTreeSelect - MacPopupLayer 可搜索下拉树"]
    Tree --> T4["MacVirtualListView & MacCollectionView - 变高列表与卡片画廊"]

    Charts --> C1["MacChart - 11 种图表 + 双 Y 轴 + 缩放平移"]
    Charts --> C2["MacChartScaleMath - Heckbert 友好刻度与 NaN 容错"]

    Workspace --> W1["MacDockWorkspace - Left / Center / Right / Bottom 分栏"]
    Workspace --> W2["MacFileDialogView - Open / Save / SelectFolder"]
    Workspace --> W3["MacChatView - iMessage 气泡与 Tapback 徽章"]
```

---

## 2. 虚拟化数据网格与表格：`MacDataGrid` 与 `MacTableView`

### 2.1 虚拟化渲染数据流

`MacDataGrid` 内部依托 `MacVirtualizingViewport.ComputeFixedHeightRange` 与 `MacSelectionModel`，即便载入 **100,000+** 行数据，每一帧也只绘制视口内可见行及少量预渲染行（通常 `< 40` 行，可通过 `LastRenderedRowCount` 观测），彻底消除大数据集卡顿。

```mermaid
flowchart TB
    Raw["Items 原始数据源 - 100,000+ 行"] --> Filter["全局 FilterText / CustomFilter + 按列 FilterText / FilterPredicate"]
    Filter --> Sort["单列 SortBy / Shift 多列 SortDescriptors"]
    Sort --> View["ViewItems 投影列表"]
    View --> VP["MacVirtualizingViewport.ComputeFixedHeightRange"]
    VP --> Paint["OnRender 分区绘制左冻结 / 中部可滚 / 右冻结 O(visible) 行"]
    View --> Summary["ShowSummaryRow 底部固定汇总栏"]
```

### 2.2 十万行虚拟化、排序、过滤、行内编辑与底部汇总

```csharp
using System.Globalization;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;
using MacUI.Sharp.Primitives;

// 定义轻量业务模型（亦可直接使用 MacDataGridRow；使用 class 可无额外 Polyfill 兼容 net48）
public sealed class OrderRecord
{
    public int Id { get; set; }
    public string Customer { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public double Amount { get; set; }
}

var orders = new List<object>(100_000);
for (int i = 0; i < 100_000; i++)
{
    orders.Add(new OrderRecord
    {
        Id = i + 1,
        Customer = $"Customer #{i + 1}",
        Region = i % 3 == 0 ? "APAC" : (i % 3 == 1 ? "EMEA" : "Americas"),
        Amount = 100.0 + (i % 500) * 2.5
    });
}

var grid = new MacDataGrid
{
    HeaderHeight = 32f,
    RowHeight = 30f,
    ShowSummaryRow = true,
    AlternatingRows = true,
    ShowGridLines = false
};

// 配置选择模式：支持单选 / 多选（Ctrl+Click / Shift 范围选择）
grid.Selection.SelectionMode = MacSelectionMode.Multiple;

grid.AddColumn(new MacDataGridColumn("Id", "订单号", width: 100f, MacTextAlignment.End)
{
    MinWidth = 72f,
    MaxWidth = 180f,
    ValueSelector = o => ((OrderRecord)o).Id.ToString(CultureInfo.InvariantCulture),
    SummarySelector = rows => $"共 {rows.Count:N0} 条"
});

grid.AddColumn(new MacDataGridColumn("Customer", "客户名称", width: 220f)
{
    IsEditable = true, // 双击或按 Enter / BeginEdit 即可行内编辑
    ValueSelector = o => ((OrderRecord)o).Customer,
    ValueSetter = (o, text) => ((OrderRecord)o).Customer = text
});

grid.AddColumn(new MacDataGridColumn("Region", "区域", width: 120f)
{
    ValueSelector = o => ((OrderRecord)o).Region
});

grid.AddColumn(new MacDataGridColumn("Amount", "金额", width: 140f, MacTextAlignment.End)
{
    ValueSelector = o => $"${((OrderRecord)o).Amount:N2}",
    SummarySelector = rows =>
    {
        double total = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i] is OrderRecord r)
                total += r.Amount;
        }
        return $"${total:N2}";
    }
});

grid.SetItems(orders);

// 监听排序、选择、行内编辑与双击事件
grid.SortChanged += (colKey, dir) =>
    Console.WriteLine($"排序变更: {colKey} -> {dir}");
grid.CellEdited += (rowIdx, colKey, newValue) =>
    Console.WriteLine($"第 {rowIdx} 行 [{colKey}] 已提交新值: {newValue}");
grid.SelectionChanged += () =>
    Console.WriteLine($"当前选中行数: {grid.Selection.SelectedCount}");

// 程序化排序（None -> Ascending -> Descending -> None 循环）、过滤与定位
grid.SortBy("Amount", MacSortDirection.Descending);
grid.SetFilter("APAC");
grid.ScrollToRow(1000);

// 程序化行内编辑：BeginEdit -> CommitEdit / CancelEdit
grid.BeginEdit(rowIndex: 0, columnKey: "Customer");
grid.EditingText = "Apple Enterprise";
grid.CommitEdit(); // 触发 CellEdited 并刷新底部汇总
```

### 2.3 V0.8 企业级列能力：冻结列、弹性列宽、多列排序、按列过滤、复选框与导出

V0.8 为 `MacDataGrid` 补全了生产级表格所需的全套交互与布局能力（全部零反射，原生兼容 NativeAOT）：
- **左右冻结列（`FreezePosition`）**：将主键或勾选列设为 `MacDataGridFreezePosition.Left`，将操作/总计列设为 `MacDataGridFreezePosition.Right`，横向滚动中间列时两侧始终固定并带柔和分隔线；
- **4 种列宽模式（`WidthMode`）**：支持 `Pixel`（固定像素）、`Star`（按 `StarWeight` 分配剩余空间）、`Auto`（按表头与单元格内容自适应）与 `Fill`（撑满剩余视口），布局后可通过只读 `ActualWidth` 读取最终宽度；
- **拖拽换列与列显隐菜单**：开启 `AllowColumnReorder = true` 后，表头支持在同冻结分组内拖拽调整顺序（同步 `DisplayIndex` 并触发 `ColumnReordered`）；**右键点击表头**会自动弹出 `BuildColumnVisibilityMenu()` 勾选菜单，实时切换列可见性（`ToggleColumnVisibility`）；
- **`Shift` 多列排序**：按住 `Shift` 点击多个表头即可追加或切换多级排序优先级，也可调用 `ApplyColumnSort(col, appendMultiSort: true)` 或 `SortByColumns(...)` 批量配置 `SortDescriptors`；
- **按列过滤与复选框列**：每列可独立配置 `FilterText`（`SetColumnFilter`）或 `FilterPredicate`，调用 `ClearColumnFilters()` 一键复位；布尔列设置 `IsCheckBoxColumn = true` 并绑定 `CheckStateSelector` / `CheckStateSetter` 即可渲染原生交互复选框；
- **TSV / CSV 复制与行右键菜单**：选中行后按 `Ctrl/⌘+C` 自动以 TSV 复制到剪贴板，也可编程调用 `CopySelectionAsTsv(includeHeaders)` 或 RFC 4180 规范的 `ExportSelectionAsCsv(includeHeaders)`；配置 `RowContextMenu` 或订阅 `RowContextMenuRequested` 即可响应行右键操作。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;
using MacUI.Sharp.Primitives;

public sealed class TaskRow
{
    public bool Approved { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Owner { get; set; } = string.Empty;
    public double Hours { get; set; }
}

var enterpriseGrid = new MacDataGrid
{
    AllowColumnReorder = true,
    AlternatingRows = true,
    ShowSummaryRow = true
};
enterpriseGrid.Selection.SelectionMode = MacSelectionMode.Multiple;

// 1. 左冻结复选框列 + 左冻结编码列
var checkCol = new MacDataGridColumn("Approved", "审批", width: 64f, MacTextAlignment.Center)
{
    FreezePosition = MacDataGridFreezePosition.Left,
    IsCheckBoxColumn = true,
    IsSortable = false,
    CheckStateSelector = o => ((TaskRow)o).Approved,
    CheckStateSetter = (o, val) => ((TaskRow)o).Approved = val
};

var codeCol = new MacDataGridColumn("Code", "编号", width: 96f)
{
    FreezePosition = MacDataGridFreezePosition.Left,
    WidthMode = MacDataGridColumnWidthMode.Auto,
    ValueSelector = o => ((TaskRow)o).Code
};

// 2. 中部弹性 Star / Fill 列 + 右冻结数值列
var titleCol = new MacDataGridColumn("Title", "任务标题")
{
    WidthMode = MacDataGridColumnWidthMode.Star,
    StarWeight = 2f,
    MinWidth = 180f,
    ValueSelector = o => ((TaskRow)o).Title
};

var ownerCol = new MacDataGridColumn("Owner", "负责人")
{
    WidthMode = MacDataGridColumnWidthMode.Fill,
    MinWidth = 120f,
    ValueSelector = o => ((TaskRow)o).Owner
};

var hoursCol = new MacDataGridColumn("Hours", "工时", width: 100f, MacTextAlignment.End)
{
    FreezePosition = MacDataGridFreezePosition.Right,
    ValueSelector = o => $"{((TaskRow)o).Hours:0.0}h",
    FilterPredicate = o => ((TaskRow)o).Hours >= 4.0 // 自定义按列数值谓词过滤
};

enterpriseGrid
    .AddColumn(checkCol)
    .AddColumn(codeCol)
    .AddColumn(titleCol)
    .AddColumn(ownerCol)
    .AddColumn(hoursCol);

enterpriseGrid.SetItems(new object[]
{
    new TaskRow { Approved = true,  Code = "UI-101", Title = "冻结列分区裁剪", Owner = "林悦", Hours = 6.5 },
    new TaskRow { Approved = false, Code = "UI-102", Title = "Shift 多列排序", Owner = "陈默", Hours = 8.0 },
    new TaskRow { Approved = true,  Code = "UI-103", Title = "CSV/TSV 剪贴板", Owner = "林悦", Hours = 3.0 }
});

// 3. 多列排序（先按负责人升序，再按工时降序）与按列文本过滤
enterpriseGrid.SortByColumns(
    new MacDataGridSortDescriptor(ownerCol, ascending: true, orderIndex: 0),
    new MacDataGridSortDescriptor(hoursCol, ascending: false, orderIndex: 1));
enterpriseGrid.SetColumnFilter(ownerCol, "林悦");
enterpriseGrid.ClearColumnFilters();

// 4. 列重排、列显隐与行右键菜单
enterpriseGrid.ColumnReordered += (col, oldIdx, newIdx) =>
    Console.WriteLine($"列 [{col.Header}] 从 #{oldIdx} 移动到 #{newIdx}");
enterpriseGrid.ToggleColumnVisibility(ownerCol, visible: true);

var rowMenu = new MacContextMenu();
rowMenu.AddItem("复制选中行 (TSV)", () => enterpriseGrid.CopySelectionAsTsv(includeHeaders: true));
rowMenu.AddItem("导出选中行 (CSV)", () =>
{
    string csv = enterpriseGrid.ExportSelectionAsCsv(includeHeaders: true);
    Console.WriteLine(csv);
});
enterpriseGrid.RowContextMenu = rowMenu;
enterpriseGrid.RowContextMenuRequested += (rowIdx, item, pos) =>
    Console.WriteLine($"右键第 {rowIdx} 行 ({((TaskRow)item).Code}) @ ({pos.X:0}, {pos.Y:0})");
```

### 2.4 `MacTableView`（Finder 风格流式构表快捷封装）

当数据为轻量动态键值行时，`MacTableView` 继承自 `MacDataGrid`，默认启用 Finder 斑马纹与 28px 紧凑行高，提供流式 `AddRow` 语法：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

var table = new MacTableView()
    .AddColumn("Name", "文件名", width: 220f, isEditable: true)
    .AddColumn("Kind", "种类", width: 130f)
    .AddColumn("Size", "大小", width: 100f, MacTextAlignment.End)
    .AddRow(("Name", "MacDataGrid.cs"), ("Kind", "C# Source"), ("Size", "96 KB"))
    .AddRow(("Name", "MacChart.cs"), ("Kind", "C# Source"), ("Size", "99 KB"))
    .AddRow(("Name", "DesignTokens.json"), ("Kind", "JSON"), ("Size", "12 KB"));
```

---

## 3. 层级树视图：`MacTreeNode` 与 `MacTreeView`

`MacTreeView` 对标 macOS Finder 与 Xcode 项目导航栏，提供：
- 基于扁平可见行投影（`VisibleRows`）的 O(1) 虚拟化渲染（`LastRenderedRowCount`）；
- RK4 弹簧驱动的平滑旋转展开箭头与垂直缩进导轨（`ShowIndentGuides`）；
- **三态级联复选框**（`ShowCheckBoxes = true` + `CascadeCheckState = true`）：勾选父节点向下级联全部后代，部分勾选子节点自动将祖先更新为 `MacCheckState.Indeterminate`；
- 完整键盘交互：`Up` / `Down` 移动选中、`Right` 展开或进入首个子节点、`Left` 折叠或返回父节点、`Space` 切换复选或展开状态、`Enter` 触发 `NodeActivated`。

```mermaid
stateDiagram-v2
    [*] --> Unchecked
    Unchecked --> Checked : 全部子节点勾选 / SetChecked(true)
    Unchecked --> Indeterminate : 部分子节点勾选
    Indeterminate --> Checked : 剩余子节点全部勾选
    Indeterminate --> Unchecked : 所有子节点取消勾选
    Checked --> Indeterminate : 取消某个子节点勾选
    Checked --> Unchecked : 父节点取消勾选 / SetChecked(false)
```

```csharp
using MacUI.Sharp.Controls;

var workspace = new MacTreeNode("ws", "MacUI.Sharp", MacIconGlyph.Folder);
var controls = workspace.AddChild("ctrl", "Controls", MacIconGlyph.Folder);
var gridNode = controls.AddChild("grid", "MacDataGrid.cs", MacIconGlyph.Layers);
var chartNode = controls.AddChild("chart", "MacChart.cs", MacIconGlyph.Sparkles);
var docsNode = workspace.AddChild("docs", "Docs", MacIconGlyph.Folder);

var treeView = new MacTreeView
{
    ShowCheckBoxes = true,
    CascadeCheckState = true,
    ShowIndentGuides = true,
    RowHeight = 28f,
    IndentWidth = 18f
};

treeView.AddRoot(workspace);
treeView.Expand(workspace);
treeView.Expand(controls);

treeView.SelectionChanged += node =>
    Console.WriteLine($"当前选中节点: {node?.GetFullPath()}");
treeView.NodeCheckChanged += (node, state) =>
    Console.WriteLine($"复选状态变化: {node.Label} -> {state}");

// 勾选单个叶子节点，父级 controls 与根级 workspace 自动变为 Indeterminate
treeView.SetChecked(gridNode, true);
Console.WriteLine($"controls 状态: {controls.CheckState}"); // Indeterminate

// 勾选全部后代并获取已勾选列表
treeView.SetChecked(workspace, true);
IReadOnlyList<MacTreeNode> checkedNodes = treeView.GetCheckedNodes();
```

### 3.1 多选、拖拽重挂（防循环）、异步懒加载、`F2` 重命名与水平滚动

V0.8 为 `MacTreeView` 与 `MacTreeNode` 补齐了大型项目导航树和文件管理器所需的完整交互：
- **多选模式**：将 `SelectionMode` 设为 `MacSelectionMode.Multiple`，支持 `Ctrl/⌘+Click` 切换、`Shift+Click` 区间选与 `Ctrl/⌘+A` 全选可见行（`SelectAllVisible()`），通过 `SelectedNodes` 与 `SelectedNodesChanged` 订阅变更；
- **拖拽重挂与循环引用保护**：开启 `AllowDragReorder = true` 后支持将节点拖至目标上方、内部或下方（通过 `MacTreeNode.CanDrag` / `CanDrop` 精细控权）；底层 `TryMoveNode(node, newParent, insertIndex)` 严格校验 `!newParent.IsDescendantOf(node)`，彻底杜绝将祖先拖入自身子孙造成的循环树结构，移动成功后触发 `NodeMoved`；
- **异步懒加载子节点**：在远程目录或数据库节点上设置 `HasUnrealizedChildren = true` 并提供 `ChildrenLoader`，展开节点时自动触发 `LoadChildrenAsync(ct)` 并绘制微转加载指示器（`IsLoadingChildren`），加载失败时保留未展开标记供重试；
- **`F2` 原地重命名与水平滚动**：默认 `AllowInlineRename = true`，选中允许重命名（`CanRename = true`）的节点后按 `F2` 或调用 `BeginRename(...)` 进入行内编辑（`Enter` 提交触发 `NodeRenamed`，`Esc` 取消）；超深缩进或超长标题自动激活底部水平悬浮滚动条（`ScrollOffsetX` / `MaxScrollOffsetX`）。

```csharp
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;

var projectTree = new MacTreeView
{
    SelectionMode = MacSelectionMode.Multiple,
    AllowDragReorder = true,
    AllowInlineRename = true,
    ShowIndentGuides = true
};

var rootFolder = new MacTreeNode("root", "Workspace", MacIconGlyph.Folder);
var srcFolder = rootFolder.AddChild("src", "src", MacIconGlyph.Folder);
var appFile = srcFolder.AddChild("app", "Program.cs", MacIconGlyph.FileCode);

// 配置异步懒加载远程分支：展开时自动拉取子节点并显示加载转环
var remoteNode = new MacTreeNode("remote", "远程资产库", MacIconGlyph.Folder)
{
    HasUnrealizedChildren = true,
    ChildrenLoader = async (MacTreeNode parent, CancellationToken ct) =>
    {
        await Task.Delay(80, ct);
        return new List<MacTreeNode>
        {
            new("asset-1", "IconSet.svg", MacIconGlyph.FileImage),
            new("asset-2", "Tokens.json", MacIconGlyph.FileCode)
        };
    }
};
rootFolder.AddChild(remoteNode);

projectTree.AddRoot(rootFolder);
projectTree.Expand(rootFolder);
projectTree.Expand(srcFolder);

projectTree.SelectedNodesChanged += nodes =>
    Console.WriteLine($"当前共选中 {nodes.Count} 个节点");
projectTree.NodeMoved += (moved, newParent, index) =>
    Console.WriteLine($"已移动 [{moved.Label}] -> {newParent?.Label ?? "(根级)"} #{index}");
projectTree.NodeRenamed += (node, oldLabel, newLabel) =>
    Console.WriteLine($"节点重命名: {oldLabel} -> {newLabel}");

// 安全重挂：将祖先拖入其后代会被循环守卫拦截并返回 false
bool blocked = projectTree.TryMoveNode(rootFolder, srcFolder, insertIndex: 0); // false
bool movedOk = projectTree.TryMoveNode(appFile, remoteNode, insertIndex: 0);   // true

// 程序化进入 / 提交 F2 原地重命名
if (projectTree.BeginRename(appFile))
{
    projectTree.RenameDraftText = "MainEntry.cs";
    projectTree.CommitRename();
}
```

---

## 4. 多列树表格：`MacTreeDataGrid`

`MacTreeDataGrid` 融合了可排序粘性 macOS 表头与层级树视图：第 0 列承载层级缩进、缩进导轨、旋转展开箭头与图标标签，其余列自动读取 `MacTreeNode.ColumnValues` 键值字典。V0.8 新增了**递归兄弟排序**（`SortByColumn` / `ClearSort`，不破坏展开和选中状态）、**祖先保留过滤**（`FilterText` 与自定义 `FilterPredicate`）、**多选**（`SelectionMode = Multiple`）、**异步懒加载**（`ExpandAsync`）、**带 IME 支持的 `F2` 原地重命名**以及**双向悬浮滚动条**（`ScrollBar` / `HorizontalScrollBar`）。

```csharp
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;
using MacUI.Sharp.Primitives;

var treeGrid = new MacTreeDataGrid
{
    HeaderHeight = 32f,
    RowHeight = 28f,
    SelectionMode = MacSelectionMode.Multiple,
    AlternatingRows = true,
    ShowIndentGuides = true,
    ShowColumnDividers = true
}
    .AddColumn(new MacTreeColumn("name", "名称", Width: 240f))
    .AddColumn(new MacTreeColumn("kind", "类型", Width: 130f))
    .AddColumn(new MacTreeColumn("size", "大小", Width: 100f, Alignment: MacTextAlignment.End)
    {
        // 支持为指定列提供自定义节点排序比较器
        SortComparer = (a, b) => string.CompareOrdinal(a.GetColumnValue("size"), b.GetColumnValue("size"))
    });

var srcFolder = new MacTreeNode(
    "src",
    "src",
    MacIconGlyph.Folder,
    columnValues: new Dictionary<string, string>
    {
        ["kind"] = "文件夹",
        ["size"] = "--"
    });

var gridFile = srcFolder.AddChild(new MacTreeNode(
    "tree",
    "MacTreeDataGrid.cs",
    MacIconGlyph.FileCode,
    columnValues: new Dictionary<string, string>
    {
        ["kind"] = "C# 源文件",
        ["size"] = "51 KB"
    }));

var lazyDocs = srcFolder.AddChild(new MacTreeNode(
    "docs-lazy",
    "Docs (懒加载)",
    MacIconGlyph.Folder,
    columnValues: new Dictionary<string, string> { ["kind"] = "远程目录", ["size"] = "--" })
{
    HasUnrealizedChildren = true,
    ChildrenLoader = async (_, ct) =>
    {
        await Task.Delay(50, ct);
        return new[]
        {
            new MacTreeNode("readme", "README.md", MacIconGlyph.FileText,
                columnValues: new Dictionary<string, string> { ["kind"] = "Markdown", ["size"] = "14 KB" })
        };
    }
});

treeGrid.AddRoot(srcFolder);
treeGrid.Expand(srcFolder);
await treeGrid.ExpandAsync(lazyDocs);

// 1. 递归按列排序（每一层级内独立排序兄弟节点，保留展开与选中状态）
treeGrid.SortChanged += (colIdx, asc) =>
    Console.WriteLine($"树表排序列 #{colIdx} ({(asc ? "升序" : "降序")})");
treeGrid.SortByColumn(columnIndex: 0, ascending: true);

// 2. 祖先保留过滤：命中子节点时自动展示完整父路径
treeGrid.FilterText = "README";
treeGrid.FilterText = null; // 恢复全部节点
treeGrid.FilterPredicate = node => node.GetColumnValue("kind").Contains("C#");
treeGrid.FilterPredicate = null;

// 3. 多选与 F2 原地重命名
treeGrid.SelectNodes(new[] { srcFolder, gridFile });
treeGrid.NodeRenamed += (node, oldName, newName) =>
    Console.WriteLine($"树表节点改名: {oldName} -> {newName}");
```

---

## 5. 毛玻璃树形下拉选择器：`MacTreeSelect`

`MacTreeSelect` 在触发胶囊中显示已选节点的完整路径（如 `亚洲 / 中国 / 上海`），点击后通过 `MacWindowRoot.PopupLayer` 弹出带实时搜索框（`MacSearchField`）与虚拟化层级树的毛玻璃浮层。搜索过滤时自动保留命中节点的祖先链且不破坏原节点展开状态。

```csharp
using MacUI.Sharp.Controls;

var root = new MacWindowRoot();

var asia = new MacTreeNode("asia", "亚洲", MacIconGlyph.Folder);
var china = asia.AddChild("cn", "中国", MacIconGlyph.Folder);
china.AddChild("sh", "上海", MacIconGlyph.Sparkles);
china.AddChild("sz", "深圳", MacIconGlyph.Sparkles);

var treeSelect = new MacTreeSelect("选择部署区域…")
{
    ShowSearch = true,
    ShowFullPath = true,
    PathSeparator = " / ",
    AllowClear = true,
    MaxDropDownHeight = 280f
};
treeSelect.AddRoot(asia);

treeSelect.SelectionChanged += node =>
    Console.WriteLine($"已选择节点: {node?.GetFullPath() ?? "(已清空)"}");

root.Content = treeSelect;

// 程序化打开 / 关闭毛玻璃下拉树浮层
treeSelect.OpenDropDown();
treeSelect.CloseDropDown();
```

---

## 6. 虚拟列表与网格画廊：`MacVirtualListView` 与 `MacCollectionView`

### 6.1 `MacVirtualListView`：定高 O(1) 与变高 O(log N) 百万级虚拟列表

`MacVirtualListView` 面向日志流、消息索引、资产目录等超大规模列表场景，自动按配置选择最优路径：
- **固定行高 O(1) 快路径**（`ItemHeightProvider == null`）：直接通过 `MacVirtualizingViewport.ComputeFixedHeightRange` 计算可见切片，零额外内存分配；
- **变高虚拟化 O(log N) 路径**（V0.8 新增）：指定 `ItemHeightProvider` 后，内部维护双精度累计前缀和数组并用二分搜索定位首尾可见行与任意坐标命中（`FindIndexAtOffset(y)`），动态行高变更时调用 `InvalidateItemHeights()` 刷新即可。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;

// 1. 固定行高百万级列表（O(1) 零分配快路径）
var virtualList = new MacVirtualListView
{
    ItemCount = 100_000,
    ItemHeight = 36f,
    AlternatingRows = true,
    TextProvider = index => $"Telemetry Event #{index:N0}",
    SubtitleProvider = index => $"Partition {index % 16} · OK"
};

virtualList.Selection.SelectionMode = MacSelectionMode.Multiple;
virtualList.ItemActivated += index =>
    Console.WriteLine($"打开第 {index} 条记录");

// 瞬跳到第 75,000 行并选中
virtualList.ScrollToIndex(75_000);
virtualList.Selection.Select(75_000);

// 2. 变高虚拟列表（前缀和 + O(log N) 二分查找，例如展开详情/多行日志）
var variableList = new MacVirtualListView
{
    ItemCount = 50_000,
    MinVariableItemHeight = 28f,
    ItemHeightProvider = index => (index % 5 == 0) ? 72f : 34f,
    TextProvider = index => (index % 5 == 0) ? $"[摘要卡片] 批次 #{index}" : $"日志条目 #{index}"
};

float totalH = variableList.GetTotalContentHeight();
int hitIdx = variableList.FindIndexAtOffset(1_200f); // O(log N) 精准命中
Console.WriteLine($"总高度: {totalH:0} DIP，y=1200 命中索引 #{hitIdx}");
// 当底层数据高度变化时通知重建前缀和
variableList.InvalidateItemHeights();
```

### 6.2 `MacCollectionView`：十万级响应式多列虚拟化卡片画廊

V0.8 新增的 **`MacCollectionView`** 专为图库、插件市场、模板画廊与文件图标视图打造：
- **响应式自适应 / 固定列数**：未指定 `FixedColumnCount` 时，根据视口宽度、`ItemWidth` 与 `ColumnSpacing` 自动计算列数（`ColumnsCount`），拉伸窗口实时重排；
- **严格 O(visible) 虚拟化与 O(1) 全选**：无论绑定对象列表（`SetItems`）还是纯计数虚拟模式（`SetItemCount(100_000)`），每帧仅绘制当前视口内卡片（可通过 `LastRenderedItemCount` 观测）；多选模式下 `SelectAll()` 使用区间视图实现 O(1) 内存占用；
- **完整 2D 键盘导航与自定义绘制**：支持上下左右方向键跨行跨列移动、`Shift+Click` 区间选、双击 / `Enter` 触发 `ItemActivated`，既可使用内置毛玻璃超椭圆默认卡片（`ItemLabelSelector` / `ItemSubtitleSelector`），也可挂载 `ItemRenderer` 完全自定义卡片视觉。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;
using MacUI.Sharp.Primitives;

public sealed class MediaAsset
{
    public string Title { get; set; } = string.Empty;
    public string Meta { get; set; } = string.Empty;
}

var assets = new List<object>(10_000);
for (int i = 0; i < 10_000; i++)
{
    assets.Add(new MediaAsset
    {
        Title = $"Wallpaper_{i + 1:0000}.heic",
        Meta = $"{3840}×{2160} · P3"
    });
}

var collectionView = new MacCollectionView
{
    ItemWidth = 180f,
    ItemHeight = 132f,
    ColumnSpacing = 12f,
    RowSpacing = 12f,
    FixedColumnCount = null, // null 表示按视口宽度自适应列数；设为正整数则固定列数
    SelectionMode = MacSelectionMode.Multiple,
    ItemLabelSelector = item => ((MediaAsset)item!).Title,
    ItemSubtitleSelector = item => ((MediaAsset)item!).Meta
};

collectionView.SetItems(assets);
collectionView.SelectedIndicesChanged += indices =>
    Console.WriteLine($"已选卡片数: {indices.Count}");
collectionView.ItemActivated += (index, item) =>
    Console.WriteLine($"打开资产 #{index}: {((MediaAsset)item!).Title}");

collectionView.ScrollToIndex(2_500);
collectionView.SelectedIndex = 2_500;
```

---

## 7. 原生数据可视化图表：`MacChart` 与 `MacChartScaleMath`

`MacChart` 灵感源自 Apple Health、Stocks 与活动监视器，零第三方图表库依赖，全部通过原生 `IMacCanvas` 矢量路径与渐变渲染。V0.8 扩展至 **11 种图表模式**，并新增**双 Y 轴**、**`NaN` / `Infinity` 断点容错**与**交互式 X 轴缩放和平移**：

| 图表类型 (`MacChartType`) | 视觉特性 | 适用场景 |
| --- | --- | --- |
| `Line` | Catmull-Rom 平滑三次贝塞尔曲线、数据点圆环、暗黑霓虹微光 | 趋势监控、股票与性能指标 |
| `Area` | 平滑曲线 + 垂直半透明渐变面积填充 | 流量走势、吞吐量与资源占用 |
| `Bar` | 分组 Squircle 顶部圆角渐变柱体 + 悬停列高亮带 | 多维度对比分析 |
| `StackedBar` | 堆叠渐变柱段 + 顶部/底部端面圆角 + Tooltip 自动合计 | 构成占比与累计对比 |
| `HorizontalBar` | 左侧分类标签 + 底部数值轴横向分组柱体（V0.8 新增） | 排行榜、长标签类目对比 |
| `Pie` | 三次贝塞尔矢量扇形 + 12 点钟起角 + 悬停弹簧弹出 | 分类份额展示 |
| `Donut` | 环形扇区 + 中心实时总计/悬停扇区百分比 KPI 读数 | 磁盘空间、预算与健康环 |
| `Scatter` | 连续数值 X/Y 散点图 + 悬停十字准星（配合 `XValues`，V0.8 新增） | 相关性分析、延迟分布 |
| `Bubble` | 毛玻璃半透明气泡图，按面积比例映射 `BubbleSizes`（V0.8 新增） | 三维指标对比（X/Y/规模） |
| `Gauge` | 240° Apple Watch 风格径向圆弧仪表盘 + 目标标记刻度（V0.8 新增） | CPU 负载、SLA 达成率、健康环 |
| `Sparkline` | 无边框极简内联趋势迷你图 + 柔和渐变底色 + 末端高亮圆点（V0.8 新增） | 嵌入表格单元格或 KPI 卡片 |

### 7.1 切换 11 种图表、交互图例与新增图表模式

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

// 1. 折线 / 面积 / 柱状 / 堆叠柱 / 横向条形一键切换
var chart = new MacChart(
    title: "季度营收与成本",
    subtitle: "单位：万元 (CNY)",
    chartType: MacChartType.Area)
{
    ShowLegend = true,         // 点击顶部/底部图例胶囊可实时隐藏/显示对应系列
    ShowGridLines = true,
    ShowTooltipOnHover = true, // 悬停绘制垂直虚线十字线与 Liquid Glass 毛玻璃浮卡
    ShowDataPoints = true,
    ValueFormat = "0.##"
};

chart
    .AddSeries("营收", new[]
    {
        new MacChartPoint("Q1", 120),
        new MacChartPoint("Q2", 185),
        new MacChartPoint("Q3", 240),
        new MacChartPoint("Q4", 310)
    }, MacSystemColors.SystemBlue.Light)
    .AddSeries("运营成本", new[]
    {
        new MacChartPoint("Q1", 70),
        new MacChartPoint("Q2", 95),
        new MacChartPoint("Q3", 115),
        new MacChartPoint("Q4", 140)
    }, MacSystemColors.SystemGreen.Light);

chart.HoverChanged += (seriesIdx, pointIdx) =>
    Console.WriteLine($"悬停数据: Series={seriesIdx}, Point={pointIdx}");
chart.PointClicked += (seriesIdx, pointIdx, point) =>
    Console.WriteLine($"点击数据点: {point.Label} = {point.Value}");

chart.ChartType = MacChartType.HorizontalBar; // 切换为横向条形图
chart.ToggleSeriesVisibility(1);

// 2. 散点图 / 气泡图（连续数值 XValues + 面积比例 BubbleSizes）
var bubbleChart = new MacChart("节点延迟 vs 吞吐", "气泡面积代表并发连接数", MacChartType.Bubble);
bubbleChart.AddSeries(new MacChartSeries(
    name: "亚太集群",
    points: new[]
    {
        new MacChartPoint("上海", 18.5),
        new MacChartPoint("东京", 24.2),
        new MacChartPoint("新加坡", 31.0)
    },
    color: MacSystemColors.SystemPurple.Light)
{
    XValues = new[] { 1200d, 2400d, 1850d },
    BubbleSizes = new[] { 320d, 780d, 510d }
});
// 将 ChartType 设为 MacChartType.Scatter 即可作为标准 X/Y 散点图展示

// 3. 240° 径向仪表盘（Gauge）
var cpuGauge = new MacChart("GPU 渲染占用", "ANGLE D3D11", MacChartType.Gauge)
{
    GaugeMin = 0,
    GaugeMax = 100,
    GaugeValue = 68.4,
    GaugeTarget = 80.0, // 在圆弧上绘制目标阈值刻度标记
    GaugeUnit = "%"
};

// 4. 无边框内联迷你趋势图（Sparkline，适合嵌入表格或 KPI 卡片）
var sparkline = new MacChart(chartType: MacChartType.Sparkline)
{
    ShowSurface = false
}.AddSeries("FPS", new[]
{
    new MacChartPoint("T1", 118),
    new MacChartPoint("T2", 120),
    new MacChartPoint("T3", 116),
    new MacChartPoint("T4", 120)
}, MacSystemColors.SystemGreen.Light);

// 5. 饼图与环形图（Donut 自动在圆心展示总计与悬停占比）
var storageDonut = new MacChart("存储空间分布", "Apple Silicon SSD", MacChartType.Donut)
{
    DonutInnerRatio = 0.58f
};
storageDonut.AddSeries("Disk", new[]
{
    new MacChartPoint("应用程序", 120, MacSystemColors.SystemBlue.Light),
    new MacChartPoint("媒体照片", 85, MacSystemColors.SystemPurple.Light),
    new MacChartPoint("开发文档", 45, MacSystemColors.SystemGreen.Light),
    new MacChartPoint("系统数据", 50, MacSystemColors.SystemOrange.Light)
});
```

### 7.2 双 Y 轴、`NaN` 断点容错与交互式缩放平移（Zoom & Pan）

- **双 Y 轴（Dual-Y Axis）**：将任意 `MacChartSeries.AxisSide` 设为 `MacChartAxisSide.Secondary` 后，`MacChart` 会自动在右侧启用独立刻度的次坐标轴（亦可显式开启 `ShowSecondaryYAxis = true` 并设置 `SecondaryYAxisTitle`），适用于将大数值指标（如订单额）与百分比指标（如转化率）同屏叠加对比；
- **`NaN` / `Infinity` 数据容错**：流式采集或离线补全常出现缺失值（`double.NaN`）；`MacChart` 在 `Line` / `Area` / `Sparkline` 中遇到 `NaN` 或无穷大时会干净断开曲线形成缺口，在 `Bar` / `Scatter` / `Bubble` 中自动跳过无效点，绝不会导致刻度异常或渲染崩溃；
- **X 轴缩放与平移**：开启 `AllowZoomAndPan = true` 后，支持鼠标滚轮以指针为锚点缩放（`ZoomX` 范围 `[1..20]`）与按住左键横向拖拽平移（`PanOffsetX` 范围 `[0..1]`），同时提供 `ZoomIn()`、`ZoomOut()`、`ResetZoom()` 与 `ZoomPanChanged(zoomX, panOffsetX)` 事件。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

var dualAxisChart = new MacChart("请求量与错误率", "支持滚轮缩放、拖拽平移与缺失值断点", MacChartType.Line)
{
    ShowSecondaryYAxis = true,
    SecondaryYAxisTitle = "错误率 (%)",
    AllowZoomAndPan = true,
    ShowTooltipOnHover = true
};

// 左轴（Primary）：请求总量（含一处 double.NaN 采集缺失点，曲线自动安全断开）
dualAxisChart.AddSeries(new MacChartSeries(
    name: "QPS",
    points: new[]
    {
        new MacChartPoint("10:00", 4200),
        new MacChartPoint("10:05", 5100),
        new MacChartPoint("10:10", double.NaN), // 缺失采样：平滑断开不连线
        new MacChartPoint("10:15", 6300),
        new MacChartPoint("10:20", 5900)
    },
    color: MacSystemColors.SystemBlue.Light)
{
    AxisSide = MacChartAxisSide.Primary
});

// 右轴（Secondary）：错误率百分比，独立 Heckbert 刻度
dualAxisChart.AddSeries(new MacChartSeries(
    name: "错误率",
    points: new[]
    {
        new MacChartPoint("10:00", 0.12),
        new MacChartPoint("10:05", 0.18),
        new MacChartPoint("10:10", 0.45),
        new MacChartPoint("10:15", 0.15),
        new MacChartPoint("10:20", 0.09)
    },
    color: MacSystemColors.SystemRed.Light)
{
    AxisSide = MacChartAxisSide.Secondary
});

dualAxisChart.ZoomPanChanged += (zoom, pan) =>
    Console.WriteLine($"缩放: {zoom:0.00}x, 平移进度: {pan:P0}");

dualAxisChart.ZoomIn(2.0f);
dualAxisChart.PanOffsetX = 0.5f;
dualAxisChart.ResetZoom();
```

### 7.3 独立调用 `MacChartScaleMath.ComputeNiceScale`

底层实现了 Paul Heckbert 经典友好刻度算法，可用于任何自定义标尺或坐标轴组件：

```csharp
using MacUI.Sharp.Controls;

MacChartScaleMath.NiceAxisScale scale = MacChartScaleMath.ComputeNiceScale(
    dataMin: 12.4,
    dataMax: 318.7,
    targetTickCount: 5,
    includeZero: true);

Console.WriteLine($"轴范围: [{scale.Min}, {scale.Max}], 步长: {scale.Step}");
Console.WriteLine("刻度序列: " + string.Join(", ", scale.Ticks));
```

---

## 8. Xcode 风格四区可停靠工作区：`MacDockWorkspace`

`MacDockWorkspace` 完整还原 Apple Xcode 四区域 IDE 工作台布局，包含可折叠左导航区（`Left`）、中部多标签编辑组（`Center`）、可折叠右检查器（`Right`）及底部控制台区（`Bottom`），各区域之间内置支持拖拽调整尺寸与最小尺寸钳制（`MinPaneSize`）的极细分隔线。

```mermaid
flowchart TB
    WS["MacDockWorkspace 容器"]
    WS --> Left["Left 区域 - 项目导航栏 (LeftWidth)"]
    WS --> Mid["中部纵向分隔"]
    WS --> Right["Right 区域 - 属性检查器 (RightWidth)"]
    Mid --> Center["Center 区域 - 多标签编辑器组 (可切换/关闭)"]
    Mid --> Bottom["Bottom 区域 - 终端与构建日志 (BottomHeight)"]
```

```csharp
using MacUI.Sharp.Controls;

var workspace = new MacDockWorkspace
{
    LeftWidth = 240f,
    RightWidth = 260f,
    BottomHeight = 180f,
    MinPaneSize = 120f
};

workspace
    .AddPane(new MacDockPane(
        id: "navigator",
        title: "项目导航",
        content: new MacTreeView(),
        zone: MacDockZone.Left,
        icon: MacIconGlyph.Folder,
        canClose: false))
    .AddPane(new MacDockPane(
        id: "editor-main",
        title: "Program.cs",
        content: new MacTextArea("Console.WriteLine(\"Hello MacUI.Sharp\");"),
        zone: MacDockZone.Center,
        icon: MacIconGlyph.Layers,
        canClose: true))
    .AddPane(new MacDockPane(
        id: "editor-chart",
        title: "Analytics.cs",
        content: new MacChart("实时帧率", chartType: MacChartType.Line),
        zone: MacDockZone.Center,
        icon: MacIconGlyph.Sparkles,
        canClose: true))
    .AddPane(new MacDockPane(
        id: "inspector",
        title: "属性检查器",
        content: new MacDescriptions("控件属性", columns: 1),
        zone: MacDockZone.Right,
        icon: MacIconGlyph.Settings,
        canClose: false))
    .AddPane(new MacDockPane(
        id: "console",
        title: "构建输出",
        content: new MacLabel("Build succeeded with 0 warnings."),
        zone: MacDockZone.Bottom,
        icon: MacIconGlyph.Check,
        canClose: true));

workspace.ActivePaneChanged += pane =>
    Console.WriteLine($"激活面板: {pane.Title} ({pane.Zone})");
workspace.PaneClosed += pane =>
    Console.WriteLine($"已关闭面板: {pane.Title}");
workspace.ZoneVisibilityChanged += (zone, visible) =>
    Console.WriteLine($"区域 {zone} 可见性: {visible}");

// 切换标签页、关闭面板、折叠/展开区域与调整尺寸
workspace.ActivatePane("editor-chart");
workspace.ClosePane("editor-main");
workspace.ToggleZone(MacDockZone.Right);
workspace.SetZoneSize(MacDockZone.Left, 280f);
```

---

## 9. Finder 风格文件对话框：`MacFileDialogView`

`MacFileDialogView` 还原 macOS 原生 Open / Save / Choose Folder 表单面板，内置毛玻璃收藏夹侧边栏、返回/上一级工具栏、`MacBreadcrumb` 路径面包屑、`MacSearchField` 实时检索、扩展名白名单过滤（`AllowedExtensions`）与文件保存栏。通过 `IMacFileSystemProvider` 抽象同时支持：
- `LocalFileSystemProvider`：跨 Windows / Linux 真实本地文件系统访问（自动安全跳过无权限目录）；
- `VirtualFileSystemProvider`：确定性内存虚拟文件系统，适合沙箱演示、远程目录浏览与无头单元测试。

```csharp
using MacUI.Sharp.Controls;

// 使用虚拟文件系统（真实磁盘场景替换为 new LocalFileSystemProvider()）
var vfs = new VirtualFileSystemProvider(populateSampleData: false)
    .AddDirectory("/Workspace/Docs")
    .AddFile("/Workspace/Docs/Architecture.md", sizeBytes: 24_576)
    .AddFile("/Workspace/Docs/Palette.json", sizeBytes: 8_192)
    .AddFile("/Workspace/Docs/Hero.png", sizeBytes: 512_000)
    .AddFavorite("Workspace", "/Workspace", MacIconGlyph.Folder)
    .AddFavorite("Docs", "/Workspace/Docs", MacIconGlyph.Layers);

var fileDialog = new MacFileDialogView(vfs, MacFileDialogMode.OpenFile)
{
    AllowedExtensions = new[] { ".md", ".json" }, // 仅显示 Markdown 与 JSON 文件（保留目录）
    AllowMultiSelect = false
};

fileDialog.Confirmed += path =>
    Console.WriteLine($"用户确认路径: {path}");
fileDialog.Cancelled += () =>
    Console.WriteLine("用户取消了文件对话框");
fileDialog.DirectoryChanged += dir =>
    Console.WriteLine($"当前目录切换至: {dir}");

// 目录导航、搜索与模式切换
fileDialog.NavigateTo("/Workspace/Docs");
fileDialog.SearchQuery = "Arch";
fileDialog.SearchQuery = string.Empty;
fileDialog.NavigateUp();

// 切换至“另存为”模式并指定文件名
fileDialog.Mode = MacFileDialogMode.SaveFile;
fileDialog.NavigateTo("/Workspace/Docs");
fileDialog.FileName = "ReleaseNotes.md";
fileDialog.Confirm(); // 触发 Confirmed("/Workspace/Docs/ReleaseNotes.md")

// 切换至“选择文件夹”模式
fileDialog.Mode = MacFileDialogMode.SelectFolder;
fileDialog.Confirm(); // 触发 Confirmed("/Workspace/Docs")
```

---

## 10. iMessage 风格聊天视图：`MacChatView`

`MacChatView` 还原 Apple Messages (iMessage) 对话体验，具备右侧强调色渐变发信气泡（带弧形小尾巴与 `Sending / Sent / Delivered / Read / Failed` 状态文案）、左侧收信气泡与 `MacAvatar` 头像、Tapback 表情反应徽章（`ReactionEmoji`）、居中时间分组条以及底部毛玻璃胶囊输入栏与圆形向上发送按钮。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

var chat = new MacChatView
{
    ShowAvatars = true,
    ShowTimestamps = true,
    ShowInputBar = true,
    InputPlaceholder = "iMessage",
    OutgoingSenderName = "我"
};

DateTime now = DateTime.Now;
chat
    .AddMessage(new MacChatMessage(
        id: "msg-1",
        senderName: "林悦",
        content: "Wave 4 的十万行虚拟化表格和六合一图表都就绪了吗？",
        timestamp: now.AddMinutes(-2),
        isOutgoing: false,
        avatarColor: MacSystemColors.SystemPurple.Light,
        reactionEmoji: "👍"))
    .AddMessage(new MacChatMessage(
        id: "msg-2",
        senderName: "我",
        content: "全部通过 net48 与 net8-11 自动化测试，渲染耗时不到 50ms！",
        timestamp: now.AddMinutes(-1),
        isOutgoing: true,
        status: MacChatMessageStatus.Read));

chat.MessageSent += text =>
    Console.WriteLine($"发送新消息: {text}");
chat.MessageClicked += msg =>
    Console.WriteLine($"点击气泡 [{msg.SenderName}]: {msg.Content}");

// 程序化输入草稿并发送（自动追加发信气泡、清空草稿并滚动到底部）
chat.DraftText = "准备发布新版演示工程！";
chat.SendDraft();

// 手动滚回最新消息
chat.ScrollToBottom();
```
