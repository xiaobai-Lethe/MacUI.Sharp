# 框架迁移指南 (Migration Guide)

本指南面向希望从 **AntdUI（WinForms）**、**Avalonia UI**、**Flutter `macos_ui`** 或 **传统 WinForms（`.NET Framework 4.8`）** 平滑迁移至 **MacUI.Sharp** 的工程团队，提供完整的**概念映射、控件一对一对照表、迁移前后完整代码对比**以及企业级渐进重构清单。

---

## 目录

1. [为什么选择 MacUI.Sharp？四大生态差异全景](#1-为什么选择-macuisharp四大生态差异全景)
2. [从 AntdUI（WinForms）迁移到 MacUI.Sharp](#2-从-antduiwinforms迁移到-macuisharp)
3. [从 Avalonia UI 迁移到 MacUI.Sharp](#3-从-avalonia-ui-迁移到-macuisharp)
4. [从 Flutter `macos_ui` 迁移到 MacUI.Sharp](#4-从-flutter-macos_ui-迁移到-macuisharp)
5. [从传统 WinForms（`.NET 4.8`）现代化迁移到 MacUI.Sharp](#5-从传统-winformsnet-48现代化迁移到-macuisharp)
6. [企业级迁移检查清单](#6-企业级迁移检查清单)

---

## 1. 为什么选择 MacUI.Sharp？四大生态差异全景

```mermaid
flowchart LR
    Antd["AntdUI (WinForms)<br/>纯 C# 流畅体验 / 仅 Windows GDI+"] -->|保留纯 C# 流畅 API<br/>升级 Linux + GPU + Liquid Glass| MacUI
    Avalonia["Avalonia UI<br/>XAML + 跨平台 Skia"] -->|去 XAML 零编译期模板负担<br/>原生 net48 + 开箱即用 Apple HIG| MacUI
    Flutter["Flutter macos_ui<br/>Dart Apple HIG 控件"] -->|1:1 Apple HIG 语汇<br/>回归 C# / .NET 企业生态 + DataGrid/Chart| MacUI
    WinForms["WinForms (.NET 4.8)<br/>老旧 GDI+ 桌面系统"] -->|无需放弃 net48 运行时<br/>直通 HiDPI + GPU + 100+ 现代控件| MacUI

    MacUI["MacUI.Sharp 1.0<br/>Classic Sequoia &amp; macOS 26 Liquid Glass<br/>Windows (Win32) + Linux (X11)<br/>net48 / net8.0 / net9.0 / net10.0 / net11.0"]
```

| 维度 | AntdUI (WinForms) | Avalonia UI | Flutter `macos_ui` | 传统 WinForms (`net48`) | **MacUI.Sharp** |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **编程语言** | C# | C# + AXAML | Dart | C# / VB.NET | **纯 C#（流式声明式）** |
| **支持平台** | 仅 Windows | Windows / Linux / macOS | macOS / Win / Linux | 仅 Windows | **Windows (Win32) + Linux (X11)** |
| **`.NET Framework 4.8`** | ✅ 支持 | ⚠️ 需旧版或受限 | ❌ 不适用 | ✅ 原生 | **✅ 一等公民（与 net8–11 同源）** |
| **渲染管线** | GDI+ CPU | Skia GPU | Impeller / Skia | GDI / GDI+ | **Skia GPU + 黑名单自动降级 CPU** |
| **内置 Apple 双代际视觉** | ❌ Ant Design | 需第三方主题 | Classic macOS | ❌ Win32 传统外观 | **✅ Sequoia Classic + macOS 26 Liquid Glass** |
| **开箱企业级套件** | 表格/树/抽屉/提示 | 需额外安装 DataGrid/TreeDataGrid | 缺 DataGrid / Chart | 基础 `DataGridView` | **✅ 10 万行 DataGrid + TreeDataGrid + 6 合 1 Chart + Xcode 工作区** |
| **无头自动化测试** | 依赖 HWND 消息泵 | 需 Headless 驱动 | Flutter Test | 困难 | **✅ `RecordingCanvas` + `SkiaSurfaceHost` 零窗口直测** |

---

## 2. 从 AntdUI（WinForms）迁移到 MacUI.Sharp

AntdUI 深受 C# 开发者喜爱，因为它摆脱了繁琐的 XAML，直接以简洁直观的 C# 属性和事件构建现代界面。**MacUI.Sharp 完整保留了这种纯 C# 流式构建手感**（例如 `.WithWidth()`、`.WithPadding()`、`MacToastManager`、`MacDrawer`、`MacTourOverlay`、`MacTransfer`），同时带来 **Linux 跨平台支持、Skia GPU 硬件加速、OKLCH 色彩引擎、RK4 弹簧物理以及 macOS Sequoia / Liquid Glass 双代际视觉**。

### 2.1 控件一对一对照表

| AntdUI (WinForms) | MacUI.Sharp 等价组件 | 迁移要点 |
| :--- | :--- | :--- |
| `AntdUI.Window` / `BaseForm` | `MacWindowRoot` + `Win32PlatformHost` / `LinuxPlatformHost` | 无边框交通灯标题栏开箱即用，自动接管缩放与拖动 |
| `AntdUI.PageHeader` | `MacPageHeader` | 内置 `MacBackButton`、`BadgeContent` 与 `TrailingContent` |
| `AntdUI.Button` | `MacPushButton` / `MacIconButton` / `MacSplitButton` | 5 种变体（`Primary / Secondary / Destructive / Borderless / Glass`） |
| `AntdUI.FloatButton` | `MacFloatButton` | 支持图标、文字胶囊、强调色与右上角 `BadgeText` |
| `AntdUI.Switch` | `MacSwitch` | 内置 `MacSprings.Snappy` 弹簧胶囊动画 |
| `AntdUI.Checkbox` / `Radio` | `MacCheckBox` / `MacRadioButton` | `MacCheckBox` 原生支持三态 `IsIndeterminate` |
| `AntdUI.Segmented` | `MacSegmentedControl` | 滑动弹簧胶囊指示器，响应 `SelectedIndexChanged` |
| `AntdUI.Input` / `InputNumber` | `MacTextField` / `MacSearchField` / `MacTextArea` / `MacNumericUpDown` | 全系列内置剪贴板、撤销重做与 `MacValidationResult` 校验红框 |
| `AntdUI.Select` / `SelectMultiple` | `MacPopUpButton` / `MacComboBox` / `MacMultiSelect` | 自动通过 `MacPopupLayer` 弹出毛玻璃菜单并防视口溢出 |
| `AntdUI.Dropdown` | `MacDropDownButton` + `MacContextMenu` | 支持无限级联子菜单与快捷键展示 |
| `AntdUI.DatePicker` / `DatePickerRange` | `MacDatePicker` / `MacDateRangePicker` / `MacCalendar` | 支持月/年/十年钻取与左右联动双月毛玻璃浮层 |
| `AntdUI.TimePicker` / `ColorPicker` | `MacTimePicker` / `MacColorWell` / `MacColorPicker` | `MacTimePicker` 带拟物模拟表盘；`MacColorPicker` 带实时 OKLCH 读数 |
| `AntdUI.Table` | `MacDataGrid` / `MacTableView` | **100,000+ 行 O(1) 虚拟化**、排序、过滤、行内编辑与底部汇总行 |
| `AntdUI.Tree` | `MacTreeView` / `MacTreeDataGrid` / `MacTreeSelect` | 原生三态级联复选框与虚拟化扁平投影 |
| `AntdUI.Tabs` | `MacTabView` | 流式 `.AddTab(id, title, content)` |
| `AntdUI.Menu` | `MacSidebar` / `MacMenuBar` | 侧边栏分组源列表与顶部 28 DIP 应用菜单栏 |
| `AntdUI.Drawer` / `Modal` | `MacDrawer` / `MacSheet` / `MacAlertDialog` | `MacDrawer` 支持四边弹簧滑出；`MacAlertDialog` 复刻 `NSAlert` |
| `AntdUI.Message` / `Notification` | `MacToastManager` / `MacNotificationCenter` | 顶部居中毛玻璃胶囊提示 + 右上角通知卡片堆栈 |
| `AntdUI.Popover` / `Tooltip` | `MacPopover` / `MacPopup` / `MacTooltip` | `MacPopover` 碰撞边缘时箭头自动翻转朝向 |
| `AntdUI.Tour` / `Watermark` | `MacTourOverlay` / `MacWatermark` | 四矩形挖空聚光灯引导 & 点击穿透平铺水印 |
| `AntdUI.Pagination` / `Steps` / `Breadcrumb` | `MacPagination` / `MacSteps` / `MacBreadcrumb` | 完整对称省略号、多状态向导与 Finder 路径折叠 |
| `AntdUI.Collapse` / `Timeline` / `Carousel` | `MacCollapse` / `MacTimeline` / `MacCarousel` | 手风琴模式、左右交替时间轴与自动轮播视口 |
| `AntdUI.Alert` / `Badge` / `Tag` / `Avatar` | `MacAlertBanner` / `MacBadge` / `MacTag` / `MacAvatar` / `MacAvatarGroup` | 完整语义色、溢出角标与重叠头像组 |
| `AntdUI.Skeleton` / `Empty` / `Result` / `Rate` | `MacSkeleton` / `MacEmptyState` / `MacResultView` / `MacRatingIndicator` | 骨架微光扫频与半星悬停评分 |
| `AntdUI.Transfer` / `Slider` | `MacTransfer` / `MacSlider` / `MacRangeSlider` | 双栏搜索穿梭框与双头区间滑块 |
| `AntdUI.Cascader` / `Splitter` | `MacCascader` / `MacSplitView` / `MacColumnView` | 多级联毛玻璃下拉、三栏弹簧工作台与 Finder 多栏浏览 |

### 2.2 代码迁移对比（Before → After）

#### 迁移前（AntdUI WinForms）

```csharp
// AntdUI (仅 Windows GDI+ WinForms)
public partial class MainForm : AntdUI.Window
{
    public MainForm()
    {
        var btn = new AntdUI.Button { Text = "打开属性抽屉", Type = AntdUI.TTypeMini.Primary };
        btn.Click += (s, e) =>
        {
            AntdUI.Drawer.open(this, new SettingsPanel(), AntdUI.TAlignMini.Right);
            AntdUI.Message.success(this, "已展开设置抽屉");
        };
        Controls.Add(btn);
    }
}
```

#### 迁移后（MacUI.Sharp — Windows & Linux 跨平台 + Liquid Glass）

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;

using IPlatformHost host = PlatformInfo.IsWindows
    ? new Win32PlatformHost()
    : new LinuxPlatformHost();
using IPlatformWindow window = host.CreateWindow(
    new MacWindowOptions { Title = "设置中心", Width = 960, Height = 640 },
    new MacPlatformOptions { EnableDriverBlacklist = true });

var root = new MacWindowRoot(
    MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue));
root.TitleBar.Title = "设置中心";

var toasts = new MacToastManager();
var drawer = new MacDrawer("属性检查器", "实时调整参数", MacDrawerPlacement.Right)
{
    DrawerSize = 340f,
    Content = new MacStackPanel(MacOrientation.Vertical, 12f)
        .AddRange(new MacLabel("深色外观"), new MacSwitch())
};

var openBtn = new MacPushButton("打开属性抽屉", MacButtonVariant.Primary)
{
    Icon = MacIconGlyph.Sparkles
};
openBtn.Clicked += () =>
{
    drawer.Open();
    toasts.Success("已展开设置抽屉");
};

// 将页面内容与浮层叠加在同一容器内（MacToastManager 点击自动穿透）
var hostGrid = new MacGrid();
hostGrid.Columns.Add(MacGridLength.Star(1f));
hostGrid.Rows.Add(MacGridLength.Star(1f));
hostGrid
    .Add(new MacStackPanel(MacOrientation.Vertical, 16f).WithPadding(24f).Add(openBtn), 0, 0)
    .Add(drawer, 0, 0)
    .Add(toasts, 0, 0);

root.Content = hostGrid;
root.AttachPlatformWindow(window);
host.Run(window);
```

---

## 3. 从 Avalonia UI 迁移到 MacUI.Sharp

如果你在 Avalonia UI 项目中希望获得**零 XAML 反射/编译模板开销、原生 `.NET Framework 4.8` 支持、开箱即用的 Apple macOS Sequoia / Liquid Glass 高保真视觉**以及内置免额外安装的 `MacDataGrid` / `MacTreeDataGrid` / `MacChart`，MacUI.Sharp 可以让你无缝迁移现有的布局与 MVVM 思维。

### 3.1 概念与控件对照表

| Avalonia UI | MacUI.Sharp 等价物 | 说明 |
| :--- | :--- | :--- |
| AXAML 标记语言 | 纯 C# 树构建 + `MacFluentExtensions` | 编译期强类型检查、零 XAML 加载延迟、完整 IDE 重构支持 |
| `StyledProperty` / `INotifyPropertyChanged` | `MacObservableProperty<T>` | 支持 `Subscribe`、`BindTwoWay`、`Select`、`Combine` |
| `ObservableCollection<T>` / `DynamicData` | `MacObservableList<T>` | 原生支持 `AddRange`、`Move`、`Reset` 单次批量通知 |
| `ReactiveCommand` / `RelayCommand` | `MacRelayCommand` / `MacRelayCommand<T>` | 零外部依赖，实现标准 `ICommand` 并带 `NotifyCanExecuteChanged()` |
| `Window` | `MacWindowRoot` + `IPlatformWindow` | 统一无边框交通灯标题栏与主题管理 |
| `StackPanel` / `Grid` / `DockPanel` / `WrapPanel` | `MacStackPanel` / `MacGrid` / `MacDockPanel` / `MacWrapPanel` | 完全一致的布局心智模型（`MacGridLength.Auto / Pixels / Star`） |
| `UniformGrid` / `Viewbox` / `ScrollViewer` | `MacUniformGrid` / `MacViewbox` / `MacScrollViewer` | 1:1 语义映射 |
| `SplitView` / `GridSplitter` | `MacSplitView` / `MacResizablePane` / `MacDockWorkspace` | 3 栏弹簧折叠分栏、拖拽分割条与 Xcode 四区工作台 |
| `Border` / `Expander` / `GroupBox` | `MacBorder` / `MacExpander` / `MacGroupBox` / `MacCard` | 原生支持 G² Squircle 与 Liquid Glass 毛玻璃 |
| `Popup` / `Flyout` / `ContextMenu` / `Menu` | `MacPopupLayer` / `MacPopup` / `MacPopover` / `MacContextMenu` / `MacMenuBar` | 内置视口边缘自动翻转与 `LightDismiss` / `Esc` 管理 |
| `Button` / `ToggleButton` / `SplitButton` / `DropDownButton` / `RepeatButton` | `MacPushButton` / `MacToggleButton` / `MacSplitButton` / `MacDropDownButton` / `MacRepeatButton` | 同名同语义，开箱呈现 macOS 质感 |
| `ComboBox` / `AutoCompleteBox` | `MacPopUpButton` / `MacComboBox` / `MacEditableComboBox` / `MacAutoCompleteBox` | 支持分组标题与实时模糊筛选 |
| `TextBox` / `NumericUpDown` / `SelectableTextBlock` | `MacTextField` / `MacTextArea` / `MacNumericUpDown` / `MacSelectableText` | 内置撤销重做、剪贴板与 `MacValidationResult` |
| `Calendar` / `CalendarDatePicker` / `TimePicker` | `MacCalendar` / `MacDatePicker` / `MacDateRangePicker` / `MacTimePicker` | 含双月区间与模拟表盘 |
| `ColorPicker` / `ColorView` | `MacColorWell` / `MacColorPicker` / `MacColorView` | 额外内置实时 **OKLCH** 色空间读数与 Apple 11 色板 |
| `DataGrid` / `TreeView` / `TreeDataGrid` | `MacDataGrid` / `MacTreeView` / `MacTreeDataGrid` / `MacVirtualListView` | 内置于主包 `MacUI.Sharp`，无需额外 NuGet 扩展包 |
| `Dispatcher.UIThread.Post(...)` | `IPlatformHost.PostToUiThread(...)` | 线程安全的跨线程 UI 队列派发 |

### 3.2 代码迁移对比（Avalonia AXAML → MacUI.Sharp 纯 C#）

#### 迁移前（Avalonia AXAML + ViewModel）

```xml
<!-- MainWindow.axaml -->
<Grid ColumnDefinitions="220,*" RowDefinitions="Auto,*">
  <TextBox Grid.Row="0" Grid.ColumnSpan="2" Text="{Binding FilterText}" Watermark="过滤节点..." />
  <TreeDataGrid Grid.Row="1" Grid.Column="0" Source="{Binding TreeSource}" />
  <ColorView Grid.Row="1" Grid.Column="1" Color="{Binding AccentColor}" />
</Grid>
```

#### 迁移后（MacUI.Sharp 纯 C# + 响应式绑定）

```csharp
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;

var filterText = new MacObservableProperty<string>(string.Empty);
var selectedColor = new MacObservableProperty<MacColor>(MacColor.FromHex("#007AFF"));

var searchBox = new MacSearchField("过滤节点…");
searchBox.TextChanged += text => filterText.Value = text;

var treeGrid = new MacTreeDataGrid { AlternatingRows = true, ShowIndentGuides = true }
    .AddColumn("name", "名称", 160f)
    .AddColumn("size", "大小", 70f, MacTextAlignment.End);

var srcDir = new MacTreeNode("src", "src", MacIconGlyph.Folder,
    columnValues: new Dictionary<string, string> { ["size"] = "--" });
srcDir.AddChild(new MacTreeNode("app", "Program.cs", MacIconGlyph.Layers,
    columnValues: new Dictionary<string, string> { ["size"] = "4 KB" }));
treeGrid.AddRoot(srcDir);
treeGrid.Expand(srcDir);

var colorView = new MacColorView(selectedColor.Value) { ShowOklchReadout = true };
colorView.ColorChanged += c => selectedColor.Value = c;

var layout = new MacGrid { ColumnSpacing = 12f, RowSpacing = 10f };
layout.Columns.Add(MacGridLength.Pixels(240f));
layout.Columns.Add(MacGridLength.Star(1f));
layout.Rows.Add(MacGridLength.Auto);
layout.Rows.Add(MacGridLength.Star(1f));

layout
    .Add(searchBox, row: 0, col: 0, rowSpan: 1, colSpan: 2)
    .Add(treeGrid, row: 1, col: 0)
    .Add(colorView, row: 1, col: 1);
```

---

## 4. 从 Flutter `macos_ui` 迁移到 MacUI.Sharp

MacUI.Sharp 在设计语汇、控件命名与 Apple HIG 细节上与 Flutter `macos_ui` 高度同源，因此熟悉 `macos_ui` 的开发者几乎可以做到**零学习成本 1:1 迁移**，并在 C# / .NET 生态中额外获得 **Liquid Glass（macOS 26 Tahoe）**、**10 万行 `MacDataGrid`**、**六合一 `MacChart`**、**`MacDockWorkspace`** 与 **`.NET 4.8` 企业运行时兼容**。

### 4.1 Widget 与 Design Token 1:1 对照表

| Flutter `macos_ui` | MacUI.Sharp 等价组件 / Token | 差异与增强 |
| :--- | :--- | :--- |
| `MacosApp` / `MacosWindow` | `MacWindowRoot` + `IPlatformHost` | 原生 Win32 / Linux X11 交通灯标题栏，无额外引擎包体积 |
| `TitleBar` / `ToolBar` | `MacTitleBar` / `MacToolbar` | 支持 `SidebarInset` 与双代际毛玻璃 |
| `Sidebar` / `SidebarItems` / `SidebarItem` | `MacSidebar` / `MacSidebarItem` | 内置分组标题 `Section`、`Badge` 与 `Header/Footer` 插槽 |
| `ResizablePane` | `MacResizablePane` | 支持 `MinPaneWidth` / `MaxPaneWidth` 与实时 `PaneWidthChanged` |
| `PushButton` / `MacosIconButton` | `MacPushButton` / `MacIconButton` | 增加 `MacButtonVariant.Glass` 与 `MacSplitButton` / `MacRepeatButton` 等 13 种按钮 |
| `MacosSwitch` / `MacosCheckbox` / `MacosRadioButton` | `MacSwitch` / `MacCheckBox` / `MacRadioButton` | 均由 RK4 弹簧物理引擎驱动 |
| `MacosPopupButton` / `MacosPulldownButton` | `MacPopUpButton` / `MacDropDownButton` | 另提供 `MacComboBox`、`MacEditableComboBox`、`MacMultiSelect`、`MacTransfer` |
| `MacosSegmentedControl` / `MacosTabView` | `MacSegmentedControl` / `MacTabView` | 分段滑动胶囊与标签页切换 |
| `MacosTextField` / `MacosSearchField` | `MacTextField` / `MacSearchField` / `MacTextArea` | 内置剪贴板、撤销/重做与表单校验错误光晕 |
| `MacosDatePicker` / `MacosTimePicker` | `MacDatePicker` / `MacDateRangePicker` / `MacTimePicker` | 含双月区间与可拖拽 60 刻度模拟表盘 |
| `MacosSlider` / `CapacityIndicator` | `MacSlider` / `MacRangeSlider` / `MacCapacityIndicator` | 支持双滑块区间与电池反转阈值 |
| `RatingIndicator` / `RelevanceIndicator` | `MacRatingIndicator` / `MacRelevanceIndicator` | 精确复刻 `NSLevelIndicator` 评分与搜索相关度竖条 |
| `ProgressBar` / `ProgressCircle` | `MacProgressBar` / `MacProgressRing` | 12 辐条渐隐 `NSProgressIndicator` 节拍 |
| `MacosAlertDialog` / `MacosSheet` / `MacosTooltip` | `MacAlertDialog` / `MacSheet` / `MacTooltip` | 另增加 `MacDrawer`、`MacToastManager`、`MacNotificationCenter`、`MacTourOverlay` |
| `MacosThemeData` / `MacosColors` / `MacosTypography` | `MacTheme` / `MacSystemColors` / `MacTypography` | 升级为 **OKLCH 感知色彩引擎** + 8 种系统强调色 + Liquid Glass |
| *(缺失 — 需找社区第三方包)* | `MacDataGrid`, `MacTreeDataGrid`, `MacChart`, `MacMarkdownView`, `MacDockWorkspace`, `MacChatView` | 全部原生内置，风格 100% 统一 |

### 4.2 代码迁移对比（Dart `macos_ui` → C# MacUI.Sharp）

#### 迁移前（Dart `macos_ui`）

```dart
MacosWindow(
  sidebar: Sidebar(
    minWidth: 200,
    builder: (context, controller) => SidebarItems(
      currentIndex: pageIndex,
      onChanged: (i) => setState(() => pageIndex = i),
      items: const [
        SidebarItem(leading: MacosIcon(CupertinoIcons.home), label: Text('Overview')),
        SidebarItem(leading: MacosIcon(CupertinoIcons.slider_horizontal_3), label: Text('Controls')),
      ],
    ),
  ),
  child: MacosScaffold(
    toolBar: const ToolBar(title: Text('MacUI Studio')),
    children: [
      ContentArea(
        builder: (context, _) => PushButton(
          controlSize: ControlSize.large,
          onPressed: () => debugPrint('Clicked'),
          child: const Text('Apply'),
        ),
      ),
    ],
  ),
);
```

#### 迁移后（C# MacUI.Sharp）

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Theme;

var root = new MacWindowRoot(
    MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue));
root.TitleBar.Title = "MacUI Studio";

var sidebar = new MacSidebar { Width = 220f }
    .AddItem(new MacSidebarItem("overview", "Overview", MacIconGlyph.Overview))
    .AddItem(new MacSidebarItem("controls", "Controls", MacIconGlyph.Sliders));
sidebar.SelectionChanged += item => Console.WriteLine($"切换到: {item.Id}");
root.Sidebar = sidebar;

var applyButton = new MacPushButton("Apply", MacButtonVariant.Primary, ControlSize.Large);
applyButton.Clicked += () => Console.WriteLine("Clicked");

root.Content = new MacStackPanel(MacOrientation.Vertical, 16f)
    .WithPadding(24f)
    .Add(applyButton);
```

---

## 5. 从传统 WinForms（`.NET 4.8`）现代化迁移到 MacUI.Sharp

大量企业级工控、医疗、金融、ERP 客户端至今运行在 **`.NET Framework 4.8`** 上，无法一夜之间重写底层 WCF / EF6 / COM / 硬件 SDK。**MacUI.Sharp 将 `net48` 作为一等公民支持**，允许你：
1. **保持 `<TargetFramework>net48</TargetFramework>` 不变**，直接保留全部现有业务与数据访问层；
2. 将 GDI+ 老旧窗体逐步替换为 HiDPI、GPU 加速、支持深色模式与 macOS Liquid Glass 的现代化桌面外壳；
3. 未来准备升级现代 .NET 时，只需将 `.csproj` 改为 `<TargetFrameworks>net48;net8.0</TargetFrameworks>`，**零 UI 代码修改即可无缝跨向 .NET 8/9/10/11 与 Linux**！

### 5.1 传统 WinForms 控件与机制对照表

| WinForms (`.NET 4.8`) | MacUI.Sharp 等价物 | 关键改进 |
| :--- | :--- | :--- |
| `Form` | `MacWindowRoot` + `Win32PlatformHost` | Per-Monitor V2 HiDPI 清晰渲染，告别 150%/200% 模糊 |
| `FlowLayoutPanel` / `TableLayoutPanel` | `MacWrapPanel` / `MacGrid` / `MacStackPanel` | 两阶段自适应布局，不再依赖硬编码绝对像素坐标 |
| `SplitContainer` | `MacSplitView` / `MacResizablePane` / `MacDockWorkspace` | 弹簧折叠三栏分栏、细腻悬停分割线与四区 IDE 级停靠 |
| `Button` / `CheckBox` / `RadioButton` | `MacPushButton` / `MacCheckBox` / `MacRadioButton` / `MacSwitch` | 流畅弹簧动效与明暗主题自适应 |
| `TextBox` / `RichTextBox` / `NumericUpDown` | `MacTextField` / `MacTextArea` / `MacNumericUpDown` | 内置占位提示、行号、百步撤销与校验光晕 |
| `ComboBox` / `CheckedListBox` | `MacComboBox` / `MacEditableComboBox` / `MacCheckBoxList` | 现代毛玻璃下拉与三态全选 |
| `DateTimePicker` / `MonthCalendar` | `MacDatePicker` / `MacDateRangePicker` / `MacCalendar` | 现代日期范围选择与年/十年钻取 |
| `DataGridView` | `MacDataGrid` | 100,000+ 行稳定 60 FPS，无 GDI 句柄泄漏 |
| `TreeView` / `ListView` | `MacTreeView` / `MacTreeDataGrid` / `MacListView` / `MacVirtualListView` | 内置虚拟化、缩进导轨与级联三态复选 |
| `MenuStrip` / `ContextMenuStrip` / `ToolStrip` | `MacMenuBar` / `MacContextMenu` / `MacToolbar` | 原生快捷键展示与级联子菜单 |
| `TabControl` / `ProgressBar` / `TrackBar` | `MacTabView` / `MacProgressBar` / `MacSlider` | 流畅动画与现代视觉层次 |
| `MessageBox.Show(...)` | `MacAlertDialog` / `MacSheet` / `MacToastManager` | 非阻塞模态遮罩与顶部轻提示 |
| `OpenFileDialog` / `SaveFileDialog` / `ColorDialog` | `MacFileDialogView` / `MacColorWell` / `MacColorPicker` | 跨平台一致体验，支持 `LocalFileSystemProvider` 与沙箱测试 |
| `ErrorProvider` | `MacValidator<T>` + `MacTextField.Validation` | 声明式校验规则链与原生红框/提示文案 |
| `PropertyGrid` / `StatusStrip` / `NotifyIcon` | `MacPropertyGrid` / `MacStatusBar` / `MacTrayIcon` | 7 类行内属性检查器、Xcode 底部三区缩放状态栏与原生跨平台系统托盘 |
| `Control.BeginInvoke(...)` | `IPlatformHost.PostToUiThread(...)` | 跨平台线程安全 UI 调度，脱离 WinForms 消息循环耦合 |

### 5.2 代码迁移对比（`.NET 4.8` WinForms → `.NET 4.8` MacUI.Sharp）

#### 迁移前（WinForms `.NET 4.8` — `DataGridView` + `BeginInvoke`）

```csharp
// Legacy WinForms (.NET 4.8)
public class OrdersForm : Form
{
    private readonly DataGridView _grid = new DataGridView { Dock = DockStyle.Fill };

    public OrdersForm()
    {
        Controls.Add(_grid);
        Task.Run(() =>
        {
            var data = LoadOrdersFromSqlServer(); // 50,000 行
            BeginInvoke((Action)(() => _grid.DataSource = data)); // 主线程绑定易卡顿
        });
    }
}
```

#### 迁移后（MacUI.Sharp `.NET 4.8` — `MacDataGrid` + `PostToUiThread`，底层数据层 0 改动）

```csharp
using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;

public sealed class OrderDto
{
    public int Id { get; set; }
    public string Customer { get; set; } = string.Empty;
    public double Amount { get; set; }
}

// 仍在 .NET Framework 4.8 下运行，直接复用原有数据库/WCF/EF6 逻辑
using IPlatformHost host = new Win32PlatformHost();
using IPlatformWindow window = host.CreateWindow(
    new MacWindowOptions { Title = "订单管理中心 (.NET 4.8)", Width = 1120, Height = 720 },
    new MacPlatformOptions { EnablePerMonitorDpi = true, EnableDriverBlacklist = true });

var root = new MacWindowRoot(
    MacTheme.Create(MacThemeMode.Light, MacVisualStyle.Classic, MacAccentColor.Blue));
root.TitleBar.Title = "订单管理中心";
root.TitleBar.Subtitle = "运行于 .NET Framework 4.8 · Skia GPU 加速";

var grid = new MacDataGrid { AlternatingRows = true, ShowSummaryRow = true };
grid.AddColumn(new MacDataGridColumn("Id", "订单号", 100f, MacTextAlignment.End)
{
    ValueSelector = o => ((OrderDto)o).Id.ToString(CultureInfo.InvariantCulture),
    SummarySelector = rows => $"共 {rows.Count:N0} 条"
});
grid.AddColumn(new MacDataGridColumn("Customer", "客户", 240f)
{
    ValueSelector = o => ((OrderDto)o).Customer
});
grid.AddColumn(new MacDataGridColumn("Amount", "金额", 140f, MacTextAlignment.End)
{
    ValueSelector = o => $"¥{((OrderDto)o).Amount:N2}"
});

root.Content = grid.WithMargin(16f);
root.AttachPlatformWindow(window);

// 后台线程加载 50,000 行，通过 PostToUiThread 安全回写主线程（渲染仅需 O(visible) 耗时）
Task.Run(() =>
{
    var rows = new List<object>(50_000);
    for (int i = 0; i < 50_000; i++)
    {
        rows.Add(new OrderDto { Id = i + 1, Customer = $"企业客户 #{i + 1}", Amount = 1280.0 + i });
    }

    host.PostToUiThread(() => grid.SetItems(rows));
});

host.Run(window);
```

---

## 6. 企业级迁移检查清单

1. **项目格式升级**：将旧式 `.NET 4.8` `.csproj` 转换为 SDK-style `.csproj`（仍保留 `<TargetFramework>net48</TargetFramework>`），启用 `<LangVersion>latest</LangVersion>`、`<Nullable>enable</Nullable>` 与 `<Prefer32Bit>false</Prefer32Bit>`。
2. **原生资产随行核对**：确认发布目录包含对应架构（`x64` 或 `x86`）的 `libSkiaSharp.dll` 与 `av_libGLESv2.dll`（详见[常见问题与排错手册 §1](../help/faq-and-troubleshooting.md#1-net-framework-48-部署与编译检查清单)）。
3. **跨框架 API 安全规范**：若计划同时支持 `net48` 与 `net8.0–11.0`，使用 `MacUI.Sharp.Compatibility.MathHelper`（`Clamp` / `Cbrt` / `Lerp`），避免在共享业务代码中直接调用 `.NET Core+` 专有重载（如 `string.Contains(string, StringComparison)`、`str[..n]`、`Dictionary.GetValueOrDefault`）。
4. **将耗时逻辑与绘制彻底解耦**：后台任务统一通过 `IPlatformHost.PostToUiThread(...)` 回到 UI 线程更新 `MacObservableProperty<T>` / `MacObservableList<T>` / `MacDataGrid.SetItems(...)`。
5. **用无头测试守卫核心视图**：利用 `RecordingCanvas` 与 `InMemoryClipboard` 为核心表单、表格与弹窗编写纯托管 xUnit 测试，无需拉起桌面窗口即可在 CI 上验证全部 5 个 TFM。
