# 企业级数据网格、层级树、原生图表与工作区指南

本文档详细介绍 **MacUI.Sharp** 企业级数据与专业工作区套件的完整用法，涵盖十万行级虚拟化数据网格（`MacDataGrid` / `MacTableView`）、层级树与百万级虚拟列表家族（`MacTreeNode` / `MacTreeView` / `MacTreeDataGrid` / `MacTreeSelect` / `MacVirtualListView`）、原生六合一图表引擎（`MacChart` / `MacChartScaleMath`）、Xcode 风格四区可停靠工作区（`MacDockWorkspace`）、Finder 原生文件对话框（`MacFileDialogView`）以及 Apple Messages (iMessage) 风格会话视图（`MacChatView`）。

所有控件均遵循 Apple macOS Sequoia & Liquid Glass 视觉语言，内置 Squircle 超椭圆圆角、顶部高光倒角、悬浮 `MacScrollBar`、严格 O(visible) 虚拟化渲染API与完整键鼠交互，并在 `.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`（Windows / Linux）下行为完全一致。

---

## 目录

1. [整体企业级架构总览](#_1-整体企业级架构总览)
2. [虚拟化数据网格与表格：`MacDataGrid` 与 `MacTableView`](#_2-虚拟化数据网格与表格-macdatagrid-与-mactableview)
3. [层级树视图：`MacTreeNode` 与 `MacTreeView`](#_3-层级树视图-mactreenode-与-mactreeview)
4. [多列树表格：`MacTreeDataGrid`](#_4-多列树表格-mactreedatagrid)
5. [毛玻璃树形下拉选择器：`MacTreeSelect`](#_5-毛玻璃树形下拉选择器-mactreeselect)
6. [十万级虚拟列表：`MacVirtualListView`](#_6-十万级虚拟列表-macvirtuallistview)
7. [原生数据可视化图表：`MacChart` 与 `MacChartScaleMath`](#_7-原生数据可视化图表-macchart-与-macchartscalemath)
8. [Xcode 风格四区可停靠工作区：`MacDockWorkspace`](#_8-xcode-风格四区可停靠工作区-macdockworkspace)
9. [Finder 风格文件对话框：`MacFileDialogView`](#_9-finder-风格文件对话框-macfiledialogview)
10. [iMessage 风格聊天视图：`MacChatView`](#_10-imessage-风格聊天视图-macchatview)

---

## 1. 整体企业级架构总览

```mermaid
flowchart LR
    Suite["MacUI.Sharp 企业级套件"]
    Suite --> Grid["虚拟化表格"]
    Suite --> Tree["层级树与虚拟列表"]
    Suite --> Charts["原生图表引擎"]
    Suite --> Workspace["工作区与专业视图"]

    Grid --> G1["MacDataGrid - 十万行 O(visible) 虚拟化"]
    Grid --> G2["MacTableView - Finder 斑马纹快捷封装"]

    Tree --> T1["MacTreeView - 三态级联复选与缩进导轨"]
    Tree --> T2["MacTreeDataGrid - 粘性多列层级表"]
    Tree --> T3["MacTreeSelect - MacPopupLayer 可搜索下拉树"]
    Tree --> T4["MacVirtualListView - 百万级虚拟列表"]

    Charts --> C1["MacChart - Line / Area / Bar / StackedBar / Pie / Donut"]
    Charts --> C2["MacChartScaleMath - Heckbert 友好刻度算法"]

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
    Raw["Items 原始数据源 - 100,000+ 行"] --> Filter["FilterText + CustomFilter 过滤"]
    Filter --> Sort["SortBy 排序 - Ascending / Descending / None"]
    Sort --> View["ViewItems 投影列表"]
    View --> VP["MacVirtualizingViewport.ComputeFixedHeightRange"]
    VP --> Paint["OnRender 仅绘制 O(visible) 可见行"]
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

### 2.3 `MacTableView`（Finder 风格流式构表快捷封装）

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

---

## 4. 多列树表格：`MacTreeDataGrid`

`MacTreeDataGrid` 融合了粘性 macOS 表头与层级树视图：第 0 列承载层级缩进、缩进导轨、旋转展开箭头与图标标签，其余列自动读取 `MacTreeNode.ColumnValues` 键值字典，同样支持表头拖拽调整列宽与虚拟化滚动。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

var treeGrid = new MacTreeDataGrid
{
    HeaderHeight = 32f,
    RowHeight = 28f,
    AlternatingRows = true,
    ShowIndentGuides = true,
    ShowColumnDividers = true
}
    .AddColumn("name", "名称", width: 240f)
    .AddColumn("kind", "类型", width: 130f)
    .AddColumn("size", "大小", width: 100f, MacTextAlignment.End);

var srcFolder = new MacTreeNode(
    "src",
    "src",
    MacIconGlyph.Folder,
    columnValues: new Dictionary<string, string>
    {
        ["kind"] = "文件夹",
        ["size"] = "--"
    });

srcFolder.AddChild(new MacTreeNode(
    "tree",
    "MacTreeDataGrid.cs",
    MacIconGlyph.Layers,
    columnValues: new Dictionary<string, string>
    {
        ["kind"] = "C# 源文件",
        ["size"] = "51 KB"
    }));

treeGrid.AddRoot(srcFolder);
treeGrid.Expand(srcFolder);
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

## 6. 十万级虚拟列表：`MacVirtualListView`

`MacVirtualListView` 面向日志流、消息索引、资产目录等百万级纯列表场景，仅需指定 `ItemCount` 与轻量文本/自定义行绘制委托，即可以常数级内存和 O(visible) 渲染耗时流畅滚动，并通过 `ScrollToIndex(int)` 精准瞬跳至任意行。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;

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
```

---

## 7. 原生数据可视化图表：`MacChart` 与 `MacChartScaleMath`

`MacChart` 灵感源自 Apple Health、Stocks 与活动监视器，零第三方图表库依赖，全部通过原生 `IMacCanvas` 矢量路径与渐变渲染，支持 **6 种图表模式**：

| 图表类型 (`MacChartType`) | 视觉特性 | 适用场景 |
| --- | --- | --- |
| `Line` | Catmull-Rom 平滑三次贝塞尔曲线、数据点圆环、暗黑霓虹微光 | 趋势监控、股票与性能指标 |
| `Area` | 平滑曲线 + 垂直半透明渐变面积填充 | 流量走势、吞吐量与资源占用 |
| `Bar` | 分组 Squircle 顶部圆角渐变柱体 + 悬停列高亮带 | 多维度对比分析 |
| `StackedBar` | 堆叠渐变柱段 + 顶部/底部端面圆角 + Tooltip 自动合计 | 构成占比与累计对比 |
| `Pie` | 三次贝塞尔矢量扇形 + 12 点钟起角 + 悬停弹簧弹出 | 分类份额展示 |
| `Donut` | 环形扇区 + 中心实时总计/悬停扇区百分比 KPI 读数 | 磁盘空间、预算与健康环 |

### 7.1 切换 6 种图表、交互图例与悬浮十字线

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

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

// 一键切换其他直角坐标系图表类型
chart.ChartType = MacChartType.Line;
chart.ChartType = MacChartType.Bar;
chart.ChartType = MacChartType.StackedBar;

// 程序化切换系列可见性
chart.ToggleSeriesVisibility(1);

// 饼图与环形图（Donut 自动在圆心展示总计与悬停占比）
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

### 7.2 独立调用 `MacChartScaleMath.ComputeNiceScale`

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
