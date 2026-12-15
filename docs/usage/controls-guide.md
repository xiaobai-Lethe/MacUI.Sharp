# 130+ 控件参考指南 (Controls Guide)

本文汇总了 **MacUI.Sharp（V0.8-RC4 / `0.8.0-rc.4`）** 全部 **13 类 `MacElement` 控件与布局容器**（130+ 组件，涵盖 V0.8 新增的 `MacCanvas`、`MacGridSplitter`、`MacWebView`、`MacDateTimePicker`、`MacTabStrip`、`MacCollectionView`、`MacTooltipService`、声明式表单 `MacForm` / `MacFormField`、转场容器 `MacTransitionContentControl` 与原生系统托盘 `MacTrayIcon`）、**342 套 SF Symbols 风格内置矢量图标目录 `MacIconCatalog`** 以及核心基础引擎（含 `MacTransform2D` 二维渲染变换），列出它们的类名、命名空间、常用属性/事件与 C# 使用示例。

所有控件均按 macOS 视觉规范实现，具备以下共性：
- **链式配置（`MacFluentExtensions`）**：支持 `.WithWidth(...)`、`.WithSize(...)`、`.WithMargin(...)`、`.WithPadding(...)`、`.WithTheme(...)`、`.WithOpacity(...)`、`.WithCursor(...)`；
- **统一尺寸、风格与多语言**：支持 4 档 `ControlSize`（`Mini` / `Small` / `Regular` / `Large`）、浅色/深色切换、Classic（macOS Sequoia）与 Liquid Glass（macOS 26）两种视觉风格切换，以及内置 `MacLocalization` 中英文实时切换；
- **多框架与跨平台兼容**：文中全部示例代码均兼容 `.NET Framework 4.8` 及 `.NET 8–11`（Windows 与 Linux），并在 `.NET 8–11` 上支持 NativeAOT / Trimming。

---

## 控件分类速查索引

| 章节 | 分类 | 包含组件（130+ UI 元素 + `MacTrayIcon` + 342 矢量图标 + 核心模块） |
| :---: | :--- | :--- |
| **第 1 章** | [窗口骨架与展示表面](#_1-窗口骨架与展示表面) | `MacWindowRoot`, `MacTitleBar`, `MacTrafficLights`, `MacToolbar`, `MacSidebar`, `MacCard`, `MacGlassPanel`, `MacBorder`, `MacGroupBox`, `MacDivider`, `MacExpander`, `MacImage`, `MacImagePreview`, `MacWatermark` |
| **第 2 章** | [布局与双向滚动容器](#_2-布局与双向滚动容器) | `MacStackPanel`, `MacGrid`, `MacGridSplitter`, `MacCanvas`, `MacDockPanel`, `MacWrapPanel`, `MacUniformGrid`, `MacViewbox`, `MacResizablePane`, `MacScrollViewer`（双向平滑）, `MacScrollBar`（垂直/水平） |
| **第 3 章** | [核心引擎与响应式绑定](#_3-核心引擎与响应式绑定) | `MacObservableProperty<T>`, `MacObservableList<T>`, `IMacCommand` / `MacRelayCommand`, `MacValidator<T>`, `MacPopupLayer` / `PopupPositioner`, `MacTooltipService`, `MacVirtualizingViewport`, `MacSelectionModel`, `IMacClipboard` / `IRichClipboard`, `MacTextSelection` / `MacUndoRedoStack<T>`, `MacImageSource`, `SpringAnimation` / `MacSprings`, `OklchColorMath` / `MacTheme`, `MacFluentExtensions`, `MacLocalization`, `IMacTextMeasurer` / `MacGenieMeshCalculator`, `MacTransform2D` (`RenderTransform`) |
| **第 4 章** | [按钮家族](#_4-按钮家族) | `MacPushButton`, `MacIconButton`, `MacToggleButton`, `MacToggleButtonGroup`, `MacSplitButton`, `MacDropDownButton`, `MacRepeatButton`, `MacHyperlinkButton`, `MacFloatButton`, `MacBackButton`, `MacHelpButton`, `MacDisclosureButton`, `MacStepper` |
| **第 5 章** | [菜单、Spotlight 与浮层](#_5-菜单、spotlight-与浮层) | `MacMenuBar`, `MacContextMenu`, `MacCommandPalette`, `MacPopover`, `MacPopup`, `MacTooltip`, `MacTooltipService` (`Element.Tooltip`), `MacAlertDialog`, `MacSheet`, `MacDrawer`, `MacToastManager`, `MacNotificationCenter`, `MacTourOverlay` |
| **第 6 章** | [选择器、开关与穿梭框](#_6-选择器、开关与穿梭框) | `MacSwitch`, `MacCheckBox`, `MacRadioButton`, `MacSegmentedControl`, `MacPopUpButton`, `MacComboBox`, `MacEditableComboBox`, `MacAutoCompleteBox`, `MacMultiSelect`, `MacTagInput`, `MacCheckBoxList`, `MacTransfer` |
| **第 7 章** | [文本与富表单输入](#_7-文本与富表单输入) | `MacLabel`, `MacTextField`（密码显隐/清除/IME 下划线）, `MacSearchField`, `MacTextArea`（水平滚动/查找替换/`Shift+Tab`）, `MacNumericUpDown`, `MacOtpInput`, `MacFileUploadDragger`, `MacSearchHighlightText`, `MacSelectableText`, `MacForm`（水平布局/回车提交/`Reset()`）, `MacFormField` |
| **第 8 章** | [日期、时间与色彩选择器](#_8-日期、时间与色彩选择器) | `MacCalendar`, `MacDatePicker`, `MacDateRangePicker`, `MacDateTimePicker`, `MacTimePicker`, `MacColorWell`, `MacColorPicker`, `MacColorView` |
| **第 9 章** | [反馈、徽章、进度与指示器](#_9-反馈、徽章、进度与指示器) | `MacAlertBanner`, `MacBadge`, `MacTag`, `MacAvatar`, `MacAvatarGroup`, `MacSkeleton`, `MacEmptyState`, `MacResultView`, `MacProgressBar`, `MacProgressRing`, `MacCapacityIndicator`, `MacSlider`, `MacRangeSlider`, `MacRatingIndicator`, `MacRelevanceIndicator`, `MacBatteryIndicator`, `MacSignalIndicator` |
| **第 10 章** | [导航、折叠与展示/Markdown](#_10-导航、折叠与展示-markdown) | `MacTabView`, `MacTabStrip`, `MacTransitionContentControl`, `MacListView`, `MacBreadcrumb`, `MacPagination`, `MacSteps`, `MacPageHeader`, `MacCollapse`, `MacDescriptions`, `MacStatistic`, `MacTimeline`, `MacCarousel`, `MacPipsPager`, `MacMarkdownView`（选区复制与代码高亮） |
| **第 11 章** | [企业级表格、树与原生图表](#_11-企业级表格、树与原生图表) | `MacDataGrid`, `MacTableView`, `MacTreeView`, `MacTreeDataGrid`, `MacTreeSelect`, `MacCollectionView`, `MacVirtualListView`, `MacChart`（11 种图表） |
| **第 12 章** | [专业工作区、Finder 与 iMessage](#_12-专业工作区、finder-与-imessage) | `MacDockWorkspace`, `MacFileDialogView`, `MacChatView` |
| **第 13 章** | [专业开发、多栏工作台与系统托盘](#_13-专业开发、多栏工作台与系统托盘) | `MacCascader`, `MacColumnView`, `MacSplitView`, `MacKeyRecorder`, `MacStatusBar`, `MacCodeEditor`（软换行/水平滚动/查找替换）, `MacPropertyGrid`, `MacWebView`, `MacSvgIcon`, `MacIconCatalog`（342 图标）, `MacTrayIcon` |

---

## 1. 窗口骨架与展示表面

本章节涵盖窗口顶层外壳、苹果无边框交通灯标题栏、毛玻璃侧边栏、材质卡片以及结构化表面容器（均位于 `MacUI.Sharp.Controls`）。

### 1.1 组件参考表（14 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 苹果原生视觉定位 |
| :--- | :--- | :--- | :--- |
| **`MacWindowRoot`** | `Theme`, `TitleBar`, `Sidebar`, `Content`, `PopupLayer`, `Clipboard`, `ActiveOverlay`, `IsWindowActive` | `ThemeChanged`, `AttachPlatformWindow(...)`, `ShowOverlay(...)`, `DismissOverlay()`, `StepAnimations(dt)`, `FindFor(el)` | 顶层窗口根宿主，统管标题栏、侧栏、弹出层堆栈、焦点与动画时钟 |
| **`MacTitleBar`** | `Title`, `Subtitle`, `ShowTrafficLights`, `SidebarInset`, `LeadingContent`, `TrailingContent`, `TrafficLights` | `TitleChanged` | 52pt 苹果统一标题栏，空白区域支持拖动与双击最大化 |
| **`MacTrafficLights`** | `IsWindowActive`, `IsHovered` | `CloseClicked`, `MinimizeClicked`, `MaximizeClicked` | 红/黄/绿 12px 交通灯圆点，组悬停显隐 `× / − / +`，失焦置灰 |
| **`MacToolbar`** | `Spacing`, `Items` | `AddItem(el)`, `AddSpacer()`, `AddDivider()` | 标题栏/顶部水平工具栏，空白区域命中测试穿透以保留窗口拖动 |
| **`MacSidebar`** | `Header`, `Footer`, `SelectedId`, `Items` (`MacSidebarItem`) | `SelectionChanged`, `AddItem(...)` | Finder / 系统设置风格毛玻璃源列表（支持分组、SF 图标与徽章） |
| **`MacCard`** | `Title`, `Subtitle`, `Content`, `Padding` | — | 随主题在 Classic 实体卡片与 Liquid Glass 毛玻璃卡片间自动切换 |
| **`MacGlassPanel`** | `Title`, `Subtitle`, `Content` | — | 始终启用背景高斯模糊与顶部镜面折射高光的液态玻璃面板 |
| **`MacBorder`** | `Content`, `Background`, `BorderColor`, `BorderThickness`, `CornerRadius`, `UseSquircle`, `Shadow` | — | 通用 Squircle 边框与投影装饰容器 |
| **`MacGroupBox`** | `Header`, `Content`, `CornerRadius` | — | macOS 系统设置式带标题分组盒容器 |
| **`MacDivider`** | `Orientation`, `Label`, `Color`, `Thickness` | — | 水平/垂直极细分割线，支持居中嵌入语义文字 |
| **`MacExpander`** | `Header`, `Subtitle`, `Content`, `IsExpanded`, `ExpandProgress` | `ExpandedChanged`, `Toggle()`, `SnapAnimation()` | 单项 RK4 弹簧展开/折叠卡片（多组手风琴请使用 `MacCollapse`） |
| **`MacImage`** | `Source` (`MacImageSource`), `Stretch`, `CornerRadius`, `UseSquircle`, `PlaceholderColor` | — | 支持 `None / Fill / Uniform / UniformToFill` 与超椭圆裁剪的位图控件 |
| **`MacImagePreview`** | `Source`, `Title`, `ZoomFactor`, `RotationDegrees` | `DismissRequested`, `ZoomIn()`, `ZoomOut()`, `RotateRight()`, `ResetTransform()` | macOS Quick Look 风格全屏灯箱预览，支持 `0.25x–5.0x` 缩放、旋转与拖拽 |
| **`MacWatermark`** | `Content`, `Text`, `AngleDegrees`, `GapX`, `GapY`, `FontSize`, `WatermarkColor` | — | 平铺防截屏水印覆盖层，点击完全穿透底层交互内容 |

### 1.2 实战代码配方

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

var root = new MacWindowRoot(
    MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue));

// 1. 标题栏、交通灯与顶部工具栏
root.TitleBar.Title = "系统设置";
root.TitleBar.Subtitle = "MacUI.Sharp · Liquid Glass";
root.TitleBar.TrailingContent = new MacToolbar { Spacing = 6f }
    .AddItem(new MacPushButton("新建", MacButtonVariant.Glass, ControlSize.Small) { Icon = MacIconGlyph.Plus })
    .AddDivider()
    .AddSpacer()
    .AddItem(new MacSearchField("搜索功能…").WithWidth(180f));

// 2. 毛玻璃源列表侧边栏
var sidebar = new MacSidebar { Width = 228f }
    .AddItem(new MacSidebarItem("overview", "概览", MacIconGlyph.Overview, Section: "通用"))
    .AddItem(new MacSidebarItem("appearance", "外观", MacIconGlyph.Palette, Badge: "26", Section: "通用"))
    .AddItem(new MacSidebarItem("privacy", "隐私", MacIconGlyph.Shield, Section: "安全"));
sidebar.SelectionChanged += item => Console.WriteLine($"导航至: {item.Title}");
root.Sidebar = sidebar;

// 3. 卡片、玻璃面板、分组盒、弹簧折叠器与图像预览
var wallpaper = MacImageSource.CreateGradientBitmap(
    320, 180, MacColor.FromHex("#007AFF"), MacColor.FromHex("#AF52DE"), "wallpaper");

var photo = new MacImage(wallpaper, MacImageStretch.UniformToFill)
{
    CornerRadius = new MacCornerRadius(14f),
    UseSquircle = true
}.WithSize(260f, 140f);

var previewBtn = new MacPushButton("Quick Look 预览", MacButtonVariant.Secondary);
previewBtn.Clicked += () =>
{
    var lightbox = new MacImagePreview(wallpaper, "macOS 26 Tahoe 壁纸");
    lightbox.DismissRequested += () => root.DismissOverlay();
    root.ShowOverlay(lightbox);
};

var groupBox = new MacGroupBox("图像与材质", new MacStackPanel(MacOrientation.Vertical, 10f)
    .AddRange(photo, previewBtn));

var expander = new MacExpander("高级图形选项", new MacCheckBox("启用背景高斯模糊", true), isExpanded: true)
{
    Subtitle = "需要 GPU 加速或软件光栅化支持"
};

var body = new MacStackPanel(MacOrientation.Vertical, 14f)
    .WithPadding(20f)
    .AddRange(
        new MacGlassPanel("Liquid Glass 面板", "始终呈现实时模糊与镜面高光边")
        {
            Content = new MacLabel("支持 Classic 与 Liquid Glass 两种风格实时切换。")
        },
        new MacDivider(MacOrientation.Horizontal, "详细配置"),
        groupBox,
        expander);

// 4. 外层包裹防截屏水印（不影响内部按钮交互）
root.Content = new MacWatermark("MacUI.Sharp CONFIDENTIAL", new MacScrollViewer { Content = body })
{
    AngleDegrees = -22f
};
```

---

## 2. 布局与双向滚动容器

所有布局容器均位于 `MacUI.Sharp.Layout`（`MacScrollBar` 位于 `MacUI.Sharp.Controls`），严格遵循 `Measure` → `Arrange` 两阶段保留式脏标志布局协议（三栏弹簧工作台 `MacSplitView` 另见[第 13 章](#_13-专业开发、多栏工作台与系统托盘)）。

### 2.1 组件参考表（11 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 布局语义 |
| :--- | :--- | :--- | :--- |
| **`MacStackPanel`** | `Orientation`, `Spacing`, `HorizontalContentAlignment` | `Add(el)`, `AddRange(...)` | 垂直或水平线性堆叠容器 |
| **`MacGrid`** | `ColumnDefinitions`, `RowDefinitions`, `Columns`, `Rows`, `ColumnSpacing`, `RowSpacing` | `AddColumn(...)`, `AddRow(...)`, `Add(el, row, col, rowSpan, colSpan)` | 支持 `Auto`、`Pixels(px)`、`Star(weight)` 与 `MinWidth/MaxWidth` 约束的二维网格 |
| **`MacGridSplitter`** | `ResizeDirection` (`Auto / Columns / Rows`), `EffectiveResizeDirection`, `KeyboardIncrement`, `DragIncrement`, `ShowGripPill`, `IsDragging` | `DragDeltaApplied` | 嵌入 `MacGrid` 调节相邻列宽/行高的分割条，支持鼠标拖拽、方向键微调、`Esc` 撤销与最小/最大尺寸约束 |
| **`MacCanvas`** | 附加坐标 `Left / Top / Right / Bottom`、`ZIndex` | `SetLeft/GetLeft`, `SetTop/GetTop`, `SetRight/GetRight`, `SetBottom/GetBottom`, `SetZIndex/GetZIndex`, `Add(el, left, top, zIndex)` | 绝对坐标自由定位画布，同时设 `Left+Right` 或 `Top+Bottom` 时自动拉伸，按 `ZIndex` 稳定排序绘制并逆序命中测试 |
| **`MacDockPanel`** | `LastChildFill` | `Add(el, MacDock)`, `SetDock(...)`, `GetDock(...)` | 按 `Left / Top / Right / Bottom` 顺序停靠并由末子项填充剩余空间 |
| **`MacWrapPanel`** | `Orientation`, `ItemSpacing`, `LineSpacing` | `Add(el)`, `AddRange(...)` | 流式自动换行/换列容器（常用于标签流、卡片墙） |
| **`MacUniformGrid`** | `Columns`, `Rows`, `Spacing` | `Add(el)`, `AddRange(...)` | 等宽等高网格（适合色板、KPI 卡片与图库） |
| **`MacViewbox`** | `Content`, `Stretch` (`MacImageStretch`), `ScaleX`, `ScaleY` | — | 按比例缩放单一子元素以自适应容器边界 |
| **`MacResizablePane`** | `PaneWidth`, `MinPaneWidth`, `MaxPaneWidth`, `SidePane`, `MainContent` | `PaneWidthChanged`, `IsPointInSplitter(pt)` | Finder / Xcode 风格左右拖拽分栏容器 |
| **`MacScrollViewer`** | `Content`, `HorizontalScrollEnabled`, `VerticalScrollEnabled`, `SmoothScrolling`, `ShowScrollBar`, `ShowHorizontalScrollBar`, `ScrollOffsetX`, `ScrollOffsetY`, `MaxScrollOffsetX`, `MaxScrollOffsetY`, `ScrollBar`, `HorizontalScrollBar` | `Scrolled`, `ScrollOffsetChanged`, `ScrollTo(x, y)`, `SmoothScrollTo(x, y)` | 双向指数阻尼平滑滚动视口，支持 `Shift + 滚轮` 横向滚动与双悬浮滚动条交角避让 |
| **`MacScrollBar`** | `Orientation` (`Vertical` / `Horizontal`), `ViewportSize`, `ExtentSize`, `Offset`, `MaxOffset`, `CanScroll`, `AutoHide` | `OffsetChanged`, `WakeOverlay()` | 苹果风格极细悬浮胶囊滚动条（支持垂直与水平方向，静止自动淡出，悬停增宽） |

### 2.2 实战代码配方

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;

// 1. MacGrid：左侧固定标签 + 右侧权重输入区 + 跨列底部操作栏
var formGrid = new MacGrid { ColumnSpacing = 12f, RowSpacing = 10f };
formGrid.Columns.Add(MacGridLength.Pixels(110f));
formGrid.Columns.Add(MacGridLength.Star(1f));
formGrid.Rows.Add(MacGridLength.Auto);
formGrid.Rows.Add(MacGridLength.Auto);
formGrid.Rows.Add(MacGridLength.Auto);

formGrid
    .Add(new MacLabel("工作区名称："), row: 0, col: 0)
    .Add(new MacTextField("MacUI Studio"), row: 0, col: 1)
    .Add(new MacLabel("输出目录："), row: 1, col: 0)
    .Add(new MacTextField("/Users/dev/builds"), row: 1, col: 1)
    .Add(new MacPushButton("保存配置", MacButtonVariant.Primary), row: 2, col: 0, rowSpan: 1, colSpan: 2);

// 2. MacWrapPanel：流式标签墙
var tagWall = new MacWrapPanel(MacOrientation.Horizontal, itemSpacing: 8f, lineSpacing: 8f)
    .AddRange(
        new MacTag("net48", MacTagColor.Blue),
        new MacTag("net8.0", MacTagColor.Green),
        new MacTag("net9.0", MacTagColor.Purple),
        new MacTag("net10.0", MacTagColor.Orange),
        new MacTag("net11.0", MacTagColor.Pink));

// 3. MacUniformGrid：3 列等宽 KPI 卡片矩阵
var kpiGrid = new MacUniformGrid(columns: 3, rows: 1, spacing: 12f)
    .AddRange(
        new MacStatistic("活跃用户", 12840),
        new MacStatistic("平均帧率", 120, suffix: " FPS"),
        new MacStatistic("错误率", 0.02, suffix: "%") { DecimalPlaces = 2 });

// 4. MacDockPanel + 双向平滑 MacScrollViewer + 独立水平 MacScrollBar
var scrollViewport = new MacScrollViewer
{
    HorizontalScrollEnabled = true,
    VerticalScrollEnabled = true,
    SmoothScrolling = true,
    ShowScrollBar = true,
    ShowHorizontalScrollBar = true,
    Content = new MacStackPanel(MacOrientation.Vertical, 16f)
        .WithPadding(20f)
        .AddRange(kpiGrid, formGrid, tagWall)
};
scrollViewport.ScrollOffsetChanged += (x, y) => Console.WriteLine($"Scroll ({x:0}, {y:0})");

var hBar = new MacScrollBar
{
    Orientation = MacOrientation.Horizontal,
    AutoHide = false,
    ViewportSize = 300f,
    ExtentSize = 900f
};
hBar.OffsetChanged += x => scrollViewport.ScrollTo(x, scrollViewport.ScrollOffsetY);

var dock = new MacDockPanel { LastChildFill = true }
    .Add(new MacPageHeader("工作区控制台", "统一管理布局与双向滚动"), MacDock.Top)
    .Add(hBar, MacDock.Bottom)
    .Add(scrollViewport, MacDock.Left);
```

### 2.3 绝对定位画布与网格分割条（`MacCanvas` & `MacGridSplitter`）

V0.8 新增的 **`MacCanvas`** 与 **`MacGridSplitter`** 补齐了自由定位画布与可拖拽多轨网格能力：
- **`MacCanvas`**：支持 `SetLeft/Top/Right/Bottom` 附加定位与 `SetZIndex` 层叠排序；同时设置 `Left` + `Right` 或 `Top` + `Bottom` 时子元素自动沿对应轴拉伸，适合流程图节点、悬浮标注与自定义图层叠放。
- **`MacGridSplitter`**：放入 `MacGrid` 窄列或窄行中即可自动识别缩放方向（`ResizeDirection = Auto`），拖拽时实时尊重相邻 `MacColumnDefinition` / `MacRowDefinition` 的 `MinWidth` / `MaxWidth` / `MinHeight` / `MaxHeight`，聚焦后支持方向键按 `KeyboardIncrement` 微调，拖拽中按 `Esc` 可还原原始尺寸。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Theme;

// 1. MacCanvas：绝对定位 + 四边拉伸 + ZIndex 层叠
var canvas = new MacCanvas().WithSize(420f, 180f).WithClipToBounds(true);

var banner = new MacCard("背景图层", "Left=12, Right=12 自动水平拉伸");
MacCanvas.SetLeft(banner, 12f);
MacCanvas.SetRight(banner, 12f);
MacCanvas.SetTop(banner, 12f);
MacCanvas.SetZIndex(banner, 1);

var floatingTag = new MacTag("置顶徽章", MacTagColor.Blue);
canvas
    .Add(banner)
    .Add(floatingTag, left: 24f, top: 24f, zIndex: 10);

// 2. MacGrid + MacGridSplitter：带最小/最大宽度约束的左右可调分栏
var splitGrid = new MacGrid()
    .AddColumn(MacGridLength.Pixels(220f), minWidth: 140f, maxWidth: 360f)
    .AddColumn(MacGridLength.Pixels(6f))
    .AddColumn(MacGridLength.Star(1f), minWidth: 240f)
    .AddRow(MacGridLength.Star(1f));

var splitter = new MacGridSplitter
{
    ResizeDirection = MacGridResizeDirection.Columns,
    KeyboardIncrement = 12f,
    ShowGripPill = true
};
splitter.DragDeltaApplied += delta => Console.WriteLine($"列宽变化: {delta:+0.#;-0.#} DIP");

splitGrid
    .Add(new MacCard("左侧导航", "拖动中间胶囊可调节宽度"), row: 0, col: 0)
    .Add(splitter, row: 0, col: 1)
    .Add(new MacCard("右侧内容区", "自动按 Star 权重伸缩"), row: 0, col: 2);
```

---

## 3. 核心引擎与响应式绑定

本节汇总支撑全部 125 个控件运行的 **15 个核心基础模块**。完整专题教程请参阅 [数据绑定、校验、弹出层与虚拟化指南](./data-binding-and-popups.md)、[主题系统与 Liquid Glass 指南](./theming-and-liquid-glass.md) 与 [专业开发控件、多语言与实验性 Genie 效果指南](./pro-controls-and-genie.md)。

### 3.1 核心模块参考表（17 项）

| 引擎 / 核心类型 | 命名空间 | 关键 API | 核心能力 |
| :--- | :--- | :--- | :--- |
| **`MacObservableProperty<T>`** | `MacUI.Sharp.Binding` | `Value`, `ValueChanged`, `Subscribe(...)`, `BindTwoWay(...)`, `Select(...)`, `Combine(...)`, `Detach()` | 响应式属性、防死循环双向绑定与派生计算 |
| **`MacObservableList<T>`** | `MacUI.Sharp.Binding` | `AddRange(...)`, `Move(...)`, `Replace(...)`, `RemoveAll(...)`, `Reset(...)`, `CollectionChanged`, `Changed` | 支持批量通知的可观察列表（`INotifyCollectionChanged`） |
| **`IMacCommand` / `MacRelayCommand` / `MacAsyncRelayCommand`** | `MacUI.Sharp.Binding` | `CanExecute(...)`, `Execute(...)`, `NotifyCanExecuteChanged()` | 扩展自 `ICommand` 的强类型 MVVM 同步与防重入异步命令 |
| **`MacValidator<T>` / `MacValidationRules`** | `MacUI.Sharp.Binding` | `AddRule(...)`, `Validate(...)`, `ValidateAll(...)`, `Required` / `Email` / `Range` / `Pattern` | 声明式分级表单校验（产出 `MacValidationResult`） |
| **`MacPopupLayer` & `PopupPositioner`** | `MacUI.Sharp.Overlay` | `Open(...)`, `Close(...)`, `CloseTop()`, `CloseAll()`, `RepositionAll()`, `CalculateBounds(...)` | 全视口 Z-Order 弹出层堆栈、边缘自动翻转、轻关闭与 OS 顶层浮层溢出提升 |
| **`MacTooltipService`** | `MacUI.Sharp.Overlay` | `ShowDelaySeconds`, `HideDelaySeconds`, `WarmWindowSeconds`, `ShowImmediate(...)`, `Hide()`, `ComputePlacement(...)` | 窗口级自动悬停提示协调器，内置延迟弹出、相邻控件热切换、视口防裁剪翻转与零空转定时唤醒 |
| **`MacVirtualizingViewport`** | `MacUI.Sharp.Data` | `ComputeFixedHeightRange(...)`, `ComputeVariableHeightRangeFromPrefixSums(...)`, `ComputeIndexAtOffset(...)` | 零分配 O(1) / O(log n) 十万行级虚拟化切片引擎 |
| **`MacSelectionModel`** | `MacUI.Sharp.Data` | `SelectionMode` (`Single` / `Multiple`), `Select(...)`, `Toggle(...)`, `SelectRange(...)`, `SelectedIndices` | 表格/虚拟列表通用单选、多选与 Shift 区间选择引擎 |
| **`IMacClipboard` / `IRichClipboard` / `InMemoryClipboard`** | `MacUI.Sharp.Abstractions` | `SetText(...)`, `GetText()`, `SetImage(...)`, `SetHtml(...)`, `SetFiles(...)`, `GetDataObject()` | 跨平台富格式剪贴板抽象（Win32/X11 原生直连，无头测试内存兜底） |
| **`MacTextSelection` & `MacUndoRedoStack<T>`** | `MacUI.Sharp.Text` | `Anchor`, `Caret`, `Start`, `End`, `Push(...)`, `Undo()`, `Redo()`, `CanUndo`, `CanRedo` | 统一文本选区运算与百步撤销/重做历史栈 |
| **`MacImageSource`** | `MacUI.Sharp.Primitives` | `FromFile(...)`, `FromBytes(...)`, `FromBgraPixels(...)`, `CreateGradientBitmap(...)`, `CacheId` | 不可变图像容器，与 `SkiaImageCache` (LRU) 协同解码 |
| **`SpringAnimation` / `MacSprings` / `EasingCurves`** | `MacUI.Sharp.Animation` | `Snappy`, `Smooth`, `Bouncy`, `Gentle`, `SetTarget(...)`, `Step(dt)`, `ReverseProgress(...)` | 120Hz RK4 子步积分弹簧物理与可中断缓动函数 |
| **`MacTheme` / `OklchColorMath` / `MacTypography`** | `MacUI.Sharp.Theme` & `Design` | `MacTheme.Create(...)`, `WithMode(...)`, `WithStyle(...)`, `WithAccent(...)`, `FromSrgb(...)`, `ToSrgb(...)` | Classic / Liquid Glass 两种风格主题与 OKLCH 配色计算 |
| **`MacFluentExtensions`** | `MacUI.Sharp.Core` | `WithSize`, `WithWidth`, `WithHeight`, `WithMargin`, `WithPadding`, `WithTheme`, `WithCursor`, `WithClipToBounds` | 纯 C# 无 XAML 的链式构建扩展 |
| **`MacLocalization`** | `MacUI.Sharp.Localization` | `Current`, `CurrentLanguage`, `ToggleChineseEnglish()`, `RegisterDictionary(...)`, `Get(...)`, `Format(...)`, `Pick(...)`, `LanguageChanged` | 支持 `.NET 4.8` 及 `.NET 8–11` 的运行时多语言管理，覆盖日历/弹窗/图表/表格/文件对话框等内置控件 |
| **`IMacTextMeasurer` & `MacGenieMeshCalculator`** | `MacUI.Sharp.Abstractions` | `MeasureSingleLineWidth`, `HitTestCaretIndex`, `Measure`, `BuildTriangleMesh`, `MacWindowTransitionOptions` | 真字体 `SKFont` 精确测量（`SkiaTextMeasurer`）与 macOS 神奇最小化 S 曲线网格求解 |
| **`MacTransform2D`（`MacElement.RenderTransform`）** | `MacUI.Sharp.Abstractions` & `Core` | `RenderTransform`, `RenderTransformOrigin`, `FromTranslation(...)`, `FromScale(...)`, `FromRotation(...)`, `TryInverseTransformPoint(...)` | 零重排 2D 仿射渲染变换（平移、缩放、旋转），自动逆变换保障指针命中测试与无障碍坐标一致 |

### 3.2 实战代码配方

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;

// 1. 响应式绑定 + 声明式校验 + RelayCommand
var emailProp = new MacObservableProperty<string>("");
var emailValidator = new MacValidator<string>()
    .AddRule(MacValidationRules.Required(), "邮箱不能为空", MacValidationSeverity.Error)
    .AddRule(MacValidationRules.Email(), "请输入合法电子邮箱", MacValidationSeverity.Error);

var submitCommand = new MacRelayCommand(
    execute: () => Console.WriteLine($"提交邮箱: {emailProp.Value}"),
    canExecute: () => emailValidator.Validate(emailProp.Value).IsValid);

var emailInput = new MacTextField("dev@apple.com");
var submitBtn = new MacPushButton("提交", MacButtonVariant.Primary) { IsEnabled = false };

emailInput.TextChanged += text =>
{
    emailProp.Value = text;
    emailInput.Validation = emailValidator.Validate(text);
    submitCommand.NotifyCanExecuteChanged();
};
submitCommand.CanExecuteChanged += (_, _) => submitBtn.IsEnabled = submitCommand.CanExecute();
submitBtn.Clicked += () => submitCommand.Execute();

// 2. 十万行 O(1) 虚拟化切片计算
MacVisibleRange slice = MacVirtualizingViewport.ComputeFixedHeightRange(
    totalCount: 100_000, itemHeight: 30f, scrollOffsetY: 900_000f, viewportHeight: 600f, overscan: 2);
Console.WriteLine($"只需渲染索引 [{slice.StartIndex} .. {slice.EndIndex}]，共 {slice.Count} 行");
```

### 3.3 二维渲染变换（`MacTransform2D` 与 `RenderTransform`）

任意 `MacElement` 均支持通过 **`RenderTransform`**（`MacTransform2D`）与 **`RenderTransformOrigin`**（归一化 `[0..1]` 锚点，默认中心 `(0.5f, 0.5f)`）施加平移、缩放与旋转变换：
- **零布局重排**：仅影响视觉渲染阶段，不触发布局 `Measure` / `Arrange`；
- **精确命中测试**：指针点击、悬停与滚轮分发会自动对嵌套变换求逆（`TryInverseTransformPoint`），旋转或缩放后的按钮依然可精准交互。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

var heroCard = new MacCard("悬停浮起卡片", "支持 2D 仿射变换与精确点击命中")
{
    RenderTransformOrigin = new MacPoint(0.5f, 0.5f),
    RenderTransform = new MacTransform2D(
        translateX: 0f,
        translateY: -4f,
        scaleX: 1.03f,
        scaleY: 1.03f,
        rotationDegrees: -1.5f)
};

// 也可使用快捷工厂创建单一变换，或随时还原为 Identity
var badge = new MacTag("NEW", MacTagColor.Blue)
{
    RenderTransform = MacTransform2D.FromRotation(6f)
};
badge.RenderTransform = MacTransform2D.Identity;
```

---

## 4. 按钮家族

MacUI.Sharp 提供 **13 种按钮与微调控件**（全部位于 `MacUI.Sharp.Controls`），统一支持 `ControlSize`、3pt 焦点环与空格/回车键盘触发。

### 4.1 组件参考表（13 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 典型用途 |
| :--- | :--- | :--- | :--- |
| **`MacPushButton`** | `Text`, `Variant` (`Primary` / `Secondary` / `Destructive` / `Borderless` / `Glass`), `Icon`, `Size` | `Clicked` | 标准推按按钮（5 种苹果变体） |
| **`MacIconButton`** | `Icon`, `ControlSize`, `IsCircular`, `ShowBackground`, `TooltipText`, `IconColor` | `Clicked`, `Click()` | 纯图标工具栏按钮与圆形浮雕按钮 |
| **`MacToggleButton`** | `Text`, `Icon`, `IsChecked`, `ControlSize` | `CheckedChanged`, `Toggle()` | 状态保持切换按钮（如加粗/斜体/静音） |
| **`MacToggleButtonGroup`** | `Items` (`MacToggleButtonOption`), `AllowMultipleSelection`, `AllowEmptySelection`, `SelectedIds`, `SelectedId` | `SelectionChanged`, `AddOption(...)`, `Select(...)`, `ToggleOption(...)` | 单选/多选联动工具按钮组 |
| **`MacSplitButton`** | `Text`, `Icon`, `Variant`, `ControlSize`, `IsDropDownOpen` | `PrimaryClicked`, `DropDownClicked`, `ClickPrimary()`, `ClickDropDown()` | 左主动作 + 右侧独立下拉箭头分区按钮 |
| **`MacDropDownButton`** | `Text`, `Icon`, `Variant`, `IsOpen`, `ShowChevron`, `ControlSize` | `Clicked`, `OpenChanged`, `Click()` | 带右向/下向折叠箭头的下拉触发按钮 |
| **`MacRepeatButton`** | `Text`, `Icon`, `InitialDelayMs`, `RepeatIntervalMs`, `Variant`, `IsRepeating` | `Clicked`, `Click()` | 按住持续按周期连发点击事件的按钮 |
| **`MacHyperlinkButton`** | `Text`, `Uri`, `ShowUnderlineOnHover`, `AlwaysShowUnderline`, `IsVisited` | `Navigated`, `Click()` | macOS 蓝色文字超链接（悬停显示下划线，点击记录访问态） |
| **`MacFloatButton`** | `Icon`, `Label`, `BadgeText`, `Diameter`, `UseAccent` | `Clicked`, `Click()` | 悬浮玻璃 FAB 圆形/胶囊快捷按钮（支持右上角徽章） |
| **`MacBackButton`** | `Label`, `ControlSize`, `ShowBackground` | `Clicked`, `Click()` | macOS 系统设置左尖括号返回按钮 |
| **`MacHelpButton`** | `ControlSize` | `Clicked`, `Click()` | 原生 macOS 圆形 `?` 帮助按钮 |
| **`MacDisclosureButton`** | `IsExpanded`, `ShowCircularBezel`, `ControlSize`, `RotationProgress` | `ExpandedChanged`, `Toggle()`, `SnapAnimation()` | RK4 弹簧 0°→90° 旋转展开三角按钮 |
| **`MacStepper`** | `Value`, `Minimum`, `Maximum`, `Step`, `WrapAround`, `ControlSize` | `ValueChanged`, `Increment()`, `Decrement()` | 苹果上下双箭头微调步进器（支持滚轮与边界环绕） |

### 4.2 实战代码配方

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Theme;

// 1. 5 种标准推按按钮与图标按钮
var saveBtn = new MacPushButton("保存更改", MacButtonVariant.Primary) { Icon = MacIconGlyph.Check };
var glassBtn = new MacPushButton("Liquid Glass", MacButtonVariant.Glass) { Icon = MacIconGlyph.Sparkles };
var deleteBtn = new MacPushButton("删除", MacButtonVariant.Destructive) { Icon = MacIconGlyph.Close };
var iconBtn = new MacIconButton(MacIconGlyph.Settings, ControlSize.Regular, isCircular: true, showBackground: true);

// 2. 切换按钮组（多选格式工具栏）
var formatGroup = new MacToggleButtonGroup(allowMultipleSelection: true)
    .AddOption("bold", "加粗")
    .AddOption("italic", "斜体")
    .AddOption("code", "代码", MacIconGlyph.Layers);
formatGroup.Select("bold");
formatGroup.SelectionChanged += ids => Console.WriteLine("当前格式: " + string.Join(", ", ids));

// 3. 分区按钮、下拉按钮、连发按钮与超链接
var splitBtn = new MacSplitButton("立即构建", MacIconGlyph.Sparkles, MacButtonVariant.Primary);
splitBtn.PrimaryClicked += () => Console.WriteLine("执行默认 Release 构建");
splitBtn.DropDownClicked += () => Console.WriteLine("展开构建目标下拉菜单");

var dropBtn = new MacDropDownButton("导出格式", MacIconGlyph.Layers);
var repeatBtn = new MacRepeatButton("长按快进", initialDelayMs: 350, repeatIntervalMs: 60);
var linkBtn = new MacHyperlinkButton("查阅 Apple HIG 文档", "https://developer.apple.com/design/");
linkBtn.Navigated += uri => Console.WriteLine($"打开链接: {uri}");

// 4. 苹果特色辅助按钮：返回、帮助、旋转披露三角、悬浮 FAB 与步进器
var backBtn = new MacBackButton("系统设置");
var helpBtn = new MacHelpButton(ControlSize.Regular);
var disclosure = new MacDisclosureButton(isExpanded: false, showCircularBezel: true);
var fab = new MacFloatButton(MacIconGlyph.Plus, label: "新建文档", useAccent: true) { BadgeText = "3" };
var stepper = new MacStepper(value: 10, minimum: 0, maximum: 100, step: 5) { WrapAround = true };
stepper.ValueChanged += v => Console.WriteLine($"Stepper 当前值: {v}");
```

---

## 5. 菜单、Spotlight 与浮层

本章节包含全部菜单栏、右键菜单、Spotlight 命令面板、气泡卡片、模态对话框与非阻塞通知浮层（均位于 `MacUI.Sharp.Controls`）。深入指南请参阅 [菜单、选择器、高级输入与浮层通知指南](menus-and-overlays.md)。

### 5.1 组件参考表（13 项）

| 类名 | 关键属性 | 关键事件 / 方法 | 交互与视觉特征 |
| :--- | :--- | :--- | :--- |
| **`MacMenuBar`** | `Items` (`MacMenuBarItem`), `PopupLayer`, `ActiveMenuIndex` | `ItemInvoked`, `ActiveMenuChanged`, `AddMenu(...)`, `OpenMenu(idx)`, `CloseActiveMenu()` | 28 DIP 顶部菜单栏，展开后支持悬停相邻标题无缝切换 |
| **`MacContextMenu`** | `Items` (`MacMenuItem`) | `ItemInvoked`, `AddItem(...)`, `AddSeparator()`, `Show(layer, pt)`, `ShowFor(ctrl, pt)` | 毛玻璃右键菜单，支持任意深度级联子菜单、勾选、快捷键与危险红项 |
| **`MacCommandPalette`** | `Placeholder`, `EmptyStateText`, `MaxVisibleResults`, `ShowFooterHints` | `ItemExecuted`, `DismissRequested`, `Open(layer)`, `Close()` | Spotlight `⌘K` 命令面板，内置 6 级模糊匹配打分排序引擎 |
| **`MacPopover`** | `Title`, `Subtitle`, `Content`, `Placement`, `ShowArrow`, `ArrowSize`, `ResolvedPlacement` | `Opened`, `Closed`, `Open(anchor)`, `Close()` | 带方向箭头（Beak）的 `NSPopover` 毛玻璃气泡，边缘碰撞自动翻转箭头 |
| **`MacPopup`** | `Content`, `Placement`, `Offset`, `LightDismiss`, `CloseOnEscape` | `Opened`, `Closed`, `Open(anchor)`, `Close()` | 无箭头通用毛玻璃轻量浮层容器 |
| **`MacTooltip`** | `Text`, `Shortcut` | — | 毛玻璃悬停提示胶囊，右侧支持快捷键显示（如 `⌘K`） |
| **`MacTooltipService`** | `ShowDelaySeconds`, `HideDelaySeconds`, `WarmWindowSeconds`, `IsTooltipVisible`, `ActiveTarget` | `ShowImmediate(...)`, `Hide()`（配合任意 `MacElement.Tooltip` / `TooltipShortcut` / `TooltipPlacement`） | 自动挂载在 `MacWindowRoot.TooltipService` 的全局悬停提示服务，支持热切换、视口边缘自动翻转与按键/点击自动收起 |
| **`MacAlertDialog`** | `Title`, `Message`, `PrimaryButtonText`, `DestructiveButtonText`, `SecondaryButtonText`, `StackedButtons` | `PrimaryClicked`, `DestructiveClicked`, `SecondaryClicked`, `Dismissed` | 复刻 `NSAlert` 居中模态警示框，含 56×56 超椭圆图标徽章 |
| **`MacSheet`** | `Title`, `Subtitle`, `Content`, `Footer` | `DismissRequested`, `RequestDismiss()` | 顶部滑入式 macOS 表单 Sheet（`Esc` 键触发关闭） |
| **`MacDrawer`** | `Title`, `Subtitle`, `Placement` (`Left/Right/Top/Bottom`), `DrawerSize`, `ShowBackdrop`, `Content`, `Footer` | `OpenChanged`, `Open()`, `Close()` | 四边 RK4 弹簧滑出毛玻璃抽屉，内置滚动区与遮罩点击关闭 |
| **`MacToastManager`** | `MaxVisible`, `TopOffset`, `Spacing` | `ToastDismissed`, `Show(...)`, `Success(...)`, `Warning(...)`, `Error(...)`, `Dismiss(id)`, `Clear()` | 顶部居中液态玻璃胶囊轻提示，悬停暂停倒计时且外部点击穿透 |
| **`MacNotificationCenter`** | `CardWidth`, `MaxVisible`, `TopOffset`, `RightOffset` | `NotificationDismissed`, `Show(...)`, `Dismiss(id)`, `Clear()` | 右上角通知卡片堆栈，带应用徽章、悬停关闭胶囊与交互操作按钮 |
| **`MacTourOverlay`** | `SpotlightPadding`, `SpotlightCornerRadius`, `PopoverWidth` | `StepChanged`, `Completed`, `Skipped`, `Start(steps)`, `Next()`, `Previous()`, `Finish()`, `Skip()` | 四矩形挖空聚光灯新手导览浮层 + 脉冲呼吸高亮环 |

### 5.2 实战代码配方

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;

var root = new MacWindowRoot();

// 1. 顶部菜单栏 + 级联右键上下文菜单
var menuBar = new MacMenuBar { PopupLayer = root.PopupLayer };
menuBar.AddMenu(new MacMenuBarItem("MacUI Studio", new[]
{
    MacMenuItem.Action("关于 MacUI Studio"),
    MacMenuItem.Separator(),
    MacMenuItem.Action("退出", shortcutText: "⌘Q")
}, isAppMenu: true));
menuBar.AddMenu("文件", new[]
{
    MacMenuItem.Action("新建窗口", shortcutText: "⌘N"),
    MacMenuItem.Submenu("导出为", new[]
    {
        MacMenuItem.Action("高分辨率 PNG"),
        MacMenuItem.Action("PDF 文档")
    }),
    MacMenuItem.Separator(),
    MacMenuItem.Action("移到废纸篓", shortcutText: "⌘⌫", isDestructive: true)
});

// 2. Spotlight ⌘K 命令面板
var palette = new MacCommandPalette(new[]
{
    new MacCommandPaletteItem("theme", "Toggle Dark Mode", "Appearance", "⇧⌘D", MacIconGlyph.Moon),
    new MacCommandPaletteItem("prefs", "Open Preferences", "System", "⌘,", MacIconGlyph.Settings)
});
palette.Open(root.PopupLayer);

// 3. 模态警告框、顶部 Sheet、抽屉、Toast 与通知中心
var alert = new MacAlertDialog("确认重置偏好设置？", "所有自定义主题配置将恢复默认值。", "取消", "重置", MacIconGlyph.Warning);
alert.Dismissed += () => root.DismissOverlay();

var drawer = new MacDrawer("属性检查器", "实时调节材质", MacDrawerPlacement.Right)
{
    DrawerSize = 340f,
    Content = new MacLabel("抽屉内容区域")
};
drawer.Open();

var toasts = new MacToastManager();
toasts.Success("项目配置已保存", durationSeconds: 3.0);

var notifications = new MacNotificationCenter();
notifications.Show("构建完成", "5 个 TFM 全部 0 警告通过。", MacAlertSeverity.Success, "查看日志", () => { });
```

### 5.3 全局悬停提示（`MacElement.Tooltip` 与 `MacTooltipService`）

从 V0.8 起，任意 `MacElement` 均自带 `Tooltip`、`TooltipShortcut` 与 `TooltipPlacement`（`Auto / Top / Bottom / Left / Right`），无需手动管理弹窗；`MacWindowRoot.TooltipService` 会自动完成延迟弹出（默认 `0.45s`）、相邻控件热切换窗口（`WarmWindowSeconds = 0.30s`）、淡入淡出与边缘自动翻转：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Overlay;

var root = new MacWindowRoot();

// 1. 直接在任意控件上声明悬停提示与快捷键胶囊
var saveBtn = new MacPushButton("保存", MacButtonVariant.Primary)
{
    Tooltip = "保存当前文档",
    TooltipShortcut = "⌘S",
    TooltipPlacement = MacTooltipPlacement.Bottom
};

var syncBtn = new MacIconButton(MacIconGlyph.Refresh, showBackground: true)
{
    Tooltip = "立即同步远端配置",
    TooltipShortcut = "⇧⌘R",
    TooltipPlacement = MacTooltipPlacement.Top
};

// 2. 按需微调窗口级延迟参数，或程序化立即弹出/隐藏提示
root.TooltipService.ShowDelaySeconds = 0.35;
root.TooltipService.WarmWindowSeconds = 0.30;
root.TooltipService.ShowImmediate(saveBtn, "已自动开启定时保存", shortcut: "⌘S");
root.TooltipService.Hide();
```

---

## 6. 选择器、开关与穿梭框

所有下拉与列表选择器统一基于 `MacSelectOption` 数据模型，并自动在 `MacPopupLayer` 中渲染带毛玻璃与边缘翻转的候选浮层（均位于 `MacUI.Sharp.Controls`）。

### 6.1 组件参考表（12 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 交互特征 |
| :--- | :--- | :--- | :--- |
| **`MacSwitch`** | `IsOn`, `Size` | `Toggled` | `MacSprings.Snappy` 弹簧胶囊开关，开启态呈强调色 |
| **`MacCheckBox`** | `Text`, `IsChecked`, `IsIndeterminate` | `CheckedChanged` | 支持三态（未选/勾选/横杠不确定态）的内凹苹果复选框 |
| **`MacRadioButton`** | `Text`, `GroupName`, `IsSelected` | `SelectedChanged` | 同 `GroupName` 或同父容器自动互斥的圆形单选按钮 |
| **`MacSegmentedControl`** | `SelectedIndex`, `Segments` | `SelectedIndexChanged` | 苹果分段控制器，内嵌可滑动弹簧胶囊指示块 |
| **`MacPopUpButton`** | `SelectedValue`, `SelectedOption`, `Placeholder` | `SelectionChanged`, `AddItem(...)` | 苹果标志性蓝色双箭头胶囊弹出选择按钮（支持分组与禁用项） |
| **`MacComboBox`** | 继承自 `MacPopUpButton` | `SelectionChanged`, `AddItem(...)` | 单向下拉箭头胶囊样式下拉选择框 |
| **`MacEditableComboBox`** | `Text`, `FilterOnType`, `Placeholder` | `TextChanged`, `Submitted`, `SelectionChanged`, `AddItem(...)` | 支持自由键入 + 键入实时过滤候选列表的可编辑组合框 |
| **`MacAutoCompleteBox`** | `Text`, `MaxSuggestions`, `MinimumPrefixLength` | `ItemSelected`, `TextChanged`, `AddItems(...)` | Spotlight 风格自动补全框（前缀匹配优先于子串匹配） |
| **`MacMultiSelect`** | `SelectedValues`, `MaxVisibleTags`, `ShowClearButton`, `TagColor` | `SelectionChanged`, `AddItem(...)`, `ToggleValue(...)`, `ClearSelection()` | 输入框内呈现可关闭标签胶囊与 `+N` 折叠袋的多选下拉框 |
| **`MacTagInput`** | `Tags`, `AllowDuplicates`, `MaxTags`, `TagColor` | `TagsChanged`, `AddTag(...)`, `RemoveTag(...)` | `NSTokenField` 风格自由标签输入（回车/逗号提交、退格删除末标签） |
| **`MacCheckBoxList`** | `ShowSelectAll`, `CheckedIds` | `CheckedChanged`, `AddItem(...)`, `SelectAll()`, `ClearSelection()` | Finder 风格斑马纹复选框列表，内置三态全选顶栏 |
| **`MacTransfer`** | `ShowSearch`, `SearchPlaceholder`, `SourceItems`, `TargetItems` | `Transferred`, `SetSourceItems(...)`, `SetTargetItems(...)`, `MoveCheckedToTarget()`, `MoveCheckedToSource()` | 双栏穿梭框，内置左右搜索过滤、三态全选计数与双向移动按钮 |

### 6.2 实战代码配方

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;

// 1. 开关、三态复选框、单选组与分段控制
var darkSwitch = new MacSwitch(isOn: true);
var partialCheck = new MacCheckBox("部分同步（三态）") { IsIndeterminate = true };
var themeRadios = new MacStackPanel(MacOrientation.Horizontal, 12f).AddRange(
    new MacRadioButton("浅色", groupName: "mode", isSelected: true),
    new MacRadioButton("深色", groupName: "mode"));
var modeSegments = new MacSegmentedControl("Classic", "Liquid Glass") { SelectedIndex = 1 };

// 2. 下拉弹出按钮、多选标签与自动补全
var regionPopUp = new MacPopUpButton("选择区域")
    .AddItem("cn", "中国大陆", group: "亚太")
    .AddItem("us", "美国", group: "北美");
regionPopUp.SelectedValue = "cn";

var tfmMulti = new MacMultiSelect("选择目标框架…") { MaxVisibleTags = 3 }
    .AddItem("net48", ".NET 4.8")
    .AddItem("net8", ".NET 8")
    .AddItem("net10", ".NET 10")
    .AddItem("net11", ".NET 11");
tfmMulti.ToggleValue("net48");
tfmMulti.ToggleValue("net8");

var cityAuto = new MacAutoCompleteBox("搜索城市…")
    .AddItems(new[] { "Shanghai", "Shenzhen", "San Francisco", "Singapore" });

var tokenInput = new MacTagInput("输入标签回车提交…") { MaxTags = 6, TagColor = MacTagColor.Blue };

// 3. 双栏穿梭框
var transfer = new MacTransfer("可用模块", "已启用模块") { ShowSearch = true };
transfer.SetSourceItems(new[]
{
    new MacSelectOption("skia", "Skia GPU 渲染"),
    new MacSelectOption("chart", "原生矢量图表")
});
transfer.SetTargetItems(new[] { new MacSelectOption("glass", "Liquid Glass 材质") });
```

---

## 7. 文本与富表单输入

所有文本输入组件内置 `MacTextSelection` 选区引擎、`MacUndoRedoStack<string>` 百步撤销重做、`IMacClipboard`（`Ctrl/⌘+A/C/X/V/Z/Y`）以及 `MacValidationResult` 错误状态红色光晕（均位于 `MacUI.Sharp.Controls`）。

### 7.1 组件参考表（11 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 特性说明 |
| :--- | :--- | :--- | :--- |
| **`MacLabel`** | `Text`, `Role` (`MacTypographyRole`), `IsSecondary`, `IsTertiary`, `WordWrap`, `TextAlignment` | — | 遵循 11 级苹果排版规范与语义色彩的只读文本标签 |
| **`MacTextField`** | `Text`, `Placeholder`, `IsPassword`, `ShowPasswordRevealButton`, `IsPasswordRevealed`, `HidePasswordOnBlur`, `ShowClearButton`, `IsReadOnly`, `MaxLength`, `Validation`, `ImeCompositionClauses`, `CanUndo`, `CanRedo` | `TextChanged`, `Submitted`, `Cleared`, `PasswordRevealedChanged` | 单行内凹输入框，支持密码明文切换小眼睛（默认失焦自动隐藏）、可选清除按钮（`×`）、CJK 多子句 IME 组合下划线、剪贴板与撤销重做；`IsReadOnly = true` 时禁止编辑但保留拖选与 `Ctrl/⌘+C` 复制 |
| **`MacSearchField`** | 继承自 `MacTextField` | `TextChanged`, `Submitted` | 左侧放大镜 + 非空自动显示圆形清除按钮，Liquid Glass 自动胶囊圆角 |
| **`MacTextArea`** | `Text`, `Placeholder`, `ShowLineNumbers`, `WordWrap`, `TabSize`, `AcceptsTab`, `ScrollOffsetX`, `HorizontalScrollBar`, `IsFindBarOpen`, `IsReplaceMode`, `FindQuery`, `ReplaceQuery`, `FindMatchCase`, `FindMatchCount`, `FontSize`, `IsReadOnly`, `LineCount`, `CanUndo` | `TextChanged`, `OpenFind(...)`, `OpenReplace(...)`, `CloseFindReplace()`, `FindNext()`, `FindPrevious()`, `ReplaceCurrent()`, `ReplaceAll()` | 多行编辑器，支持行号槽、软换行开关（`WordWrap = false` 自动启用水平滚动与 `Shift+滚轮` 横移）、悬浮 `Ctrl+F`/`Ctrl+H` 查找替换条、`Tab`/`Shift+Tab` 缩进反缩进与全套快捷键 |
| **`MacNumericUpDown`** | `Value`, `Minimum`, `Maximum`, `Step`, `DecimalPlaces`, `Prefix`, `Suffix` | `ValueChanged` | 内嵌 `MacStepper` 的数值步进输入框，支持前后缀与小数精度格式化 |
| **`MacOtpInput`** | `Length`, `Code`, `DigitsOnly`, `IsMasked` | `CodeChanged`, `Completed` | Apple ID 2FA 风格分格验证码（自动 3-3 分组、自动跳格与整码粘贴） |
| **`MacFileUploadDragger`** | `Title`, `Subtitle`, `AcceptedExtensions`, `Files` | `BrowseClicked`, `FilesChanged`, `AddFiles(...)`, `RemoveFile(...)` | 虚线毛玻璃拖拽文件上传区，下方自动呈现可关闭文件胶囊 |
| **`MacSearchHighlightText`** | `Text`, `HighlightQuery`, `MatchCount` | — | macOS 查找黄色高亮文本（Light `#FFE500` / Dark `#D4A100`） |
| **`MacSelectableText`** | `Text` | — | 支持鼠标拖选、`Ctrl/⌘+A` 与 `Ctrl/⌘+C` 拷贝的只读文本展示控件 |
| **`MacForm`** | `Fields`, `Spacing`, `LayoutMode` (`Vertical / Horizontal`), `LabelWidth`, `LabelGap`, `LabelAlignment`, `SubmitOnEnter`, `ValidateOnChange`, `DisableSubmitWhenInvalid`, `IsValid`, `IsDirty`, `Errors`, `SubmitButton` | `Submitted`, `ValidationChanged`, `DirtyChanged`, `FormReset`, `AddField(...)`, `AddAsyncField(...)`, `BindSubmitButton(...)`, `ValidateAll()`, `ValidateAllAsync(ct)`, `TrySubmit()`, `TrySubmitAsync(ct)`, `Reset()` | 声明式表单协调器，支持垂直/水平双栏表单布局、回车快捷键提交（`SubmitOnEnter`）、同步/异步批量校验、一键 `Reset()` 恢复初值并清除脏态与错态 |
| **`MacFormField`** | `Label`, `Input`, `IsRequired`, `Hint`, `LayoutMode`, `LabelWidth`, `LabelGap`, `LabelAlignment`, `InitialValue`, `OnReset`, `RequiredErrorMessage`, `Validator`, `AsyncValidator`, `ValidationState`, `IsValid`, `HasError` | `ValidationStateChanged`, `InputChanged`, `Validate()`, `ValidateAsync(ct)`, `ClearValidation()`, `Reset()` | 表单字段包装器，自动组合标题、必填红色 `*`、任意输入控件、帮助提示与行内错误消息条，支持字段级布局覆盖与初值重置 |

### 7.2 实战代码配方

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Theme;

var title = new MacLabel("账号与安全配置", MacTypographyRole.Title2);

var emailField = new MacTextField("name@example.com")
{
    ShowClearButton = true, // 非空时自动显示尾部圆形清除按钮（×）
    Validation = MacValidationResult.Error("请输入合法邮箱地址")
}.WithWidth(260f);
emailField.Cleared += () => Console.WriteLine("邮箱输入框已清空");

// 密码输入框：内置眼睛图标明文切换，失焦自动重新隐藏；支持 CJK 多子句 IME 组合下划线
var passwordField = new MacTextField("请输入访问密码")
{
    IsPassword = true,
    ShowPasswordRevealButton = true,
    HidePasswordOnBlur = true,
    ShowClearButton = true
}.WithWidth(260f);
passwordField.PasswordRevealedChanged += revealed =>
    Console.WriteLine($"密码明文状态: {(revealed ? "可见" : "已掩码")}");

// 只读单行文本框：禁止编辑与粘贴，但仍允许用户选中并 Ctrl/⌘+C 复制
var apiKeyField = new MacTextField
{
    Text = "macui_live_9f86d081884c7d65",
    IsReadOnly = true
}.WithWidth(260f);

// 多行文本框：关闭 WordWrap 自动启用水平滚动；内置 Ctrl+F/Ctrl+H 查找替换与 Tab/Shift+Tab 缩进
var textArea = new MacTextArea("在此输入多行代码或备忘录…")
{
    ShowLineNumbers = true,
    WordWrap = false,
    TabSize = 4,
    Text = "// 支持水平滚动、Ctrl+F/H 查找替换与 Shift+Tab 反向缩进\n    Console.WriteLine(\"MacUI.Sharp V0.8\");"
}.WithSize(420f, 160f);
textArea.OpenReplace("V0.8");
textArea.ReplaceQuery = "V0.8-RC4";
int replaced = textArea.ReplaceAll();
textArea.CloseFindReplace();

var amountInput = new MacNumericUpDown(value: 199.90, minimum: 0, maximum: 99999, step: 10, decimalPlaces: 2)
{
    Prefix = "¥",
    Suffix = " CNY"
};

var otp = new MacOtpInput(length: 6) { DigitsOnly = true };
otp.Completed += code => Console.WriteLine($"收到 6 位验证码: {code}");

var dragger = new MacFileUploadDragger("将资产拖放到此处，或点击浏览", "支持 .png / .svg / .json")
{
    AcceptedExtensions = new[] { ".png", ".svg", ".json" }
};

var highlight = new MacSearchHighlightText("MacUI.Sharp 原生实现 Liquid Glass 毛玻璃效果", "Liquid Glass");
var hashCopy = new MacSelectableText("SHA-256: 9F86D081884C7D659A2FEAA0C55AD015");
```

### 7.3 声明式表单：水平布局、回车提交、异步校验与一键重置（`MacForm` / `MacFormField`）

`MacForm` 与 `MacFormField` 统一了表单排版、必填星号、行内错误反馈、异步远程查重与状态重置：
- **垂直 / 水平双布局（`MacFormLayoutMode`）**：设为 `MacFormLayoutMode.Horizontal` 时，左侧按固定 `LabelWidth`（默认右对齐 `MacTextAlignment.End`）渲染标题列，右侧放置输入控件并将提示/错误信息与输入列左对齐；也可在单个 `MacFormField` 上覆盖布局参数；
- **回车快速提交（`SubmitOnEnter`）**：默认 `true`，用户在任意单行输入控件按 `Enter` 自动触发 `TrySubmit()` / `TrySubmitAsync()`，并在失败时自动聚焦并滚动至首个无效项；
- **同步 / 异步校验**：通过 `IsRequired = true`、`Validator` 或 `AddAsyncField(...)` 挂载异步校验，执行中防重入禁用 `SubmitButton`，离开视觉树时自动取消未完成任务；
- **一键重置（`Reset()`）**：为字段指定 `InitialValue` 或 `OnReset` 回调后，调用 `form.Reset()` 即可恢复全部字段初值、清除 `IsDirty` 与全部错误边框，并触发 `FormReset` 事件。

```csharp
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

var userNameInput = new MacTextField("请输入用户名（至少 3 位）");
var emailInput = new MacTextField("dev@example.com");
var submitBtn = new MacPushButton("创建账号", MacButtonVariant.Primary);
var resetBtn = new MacPushButton("重置", MacButtonVariant.Secondary);

var emailRule = new MacValidator<string>()
    .AddRule(MacValidationRules.Required(), "邮箱不能为空")
    .AddRule(MacValidationRules.Email(), "请输入合法电子邮箱");

var emailField = new MacFormField(
    label: "工作邮箱",
    input: emailInput,
    isRequired: true,
    validator: () => emailRule.Validate(emailInput.Text))
{
    InitialValue = "dev@example.com"
};

var form = new MacForm(spacing: 12f)
{
    LayoutMode = MacFormLayoutMode.Horizontal,
    LabelWidth = 100f,
    LabelGap = 12f,
    SubmitOnEnter = true,
    ValidateOnChange = true,
    DisableSubmitWhenInvalid = true
}
    .AddAsyncField(
        label: "用户名",
        input: userNameInput,
        required: true,
        validator: () => userNameInput.Text.Trim().Length >= 3
            ? MacValidationResult.Success
            : MacValidationResult.Error("用户名至少需要 3 个字符"),
        asyncValidator: async (CancellationToken ct) =>
        {
            await Task.Delay(120, ct); // 模拟远程查重请求
            return string.Equals(userNameInput.Text.Trim(), "admin", StringComparison.OrdinalIgnoreCase)
                ? MacValidationResult.Error("该用户名已被占用")
                : MacValidationResult.Success;
        },
        hint: "支持字母、数字与下划线")
    .AddField(emailField)
    .BindSubmitButton(submitBtn);

form.Fields[0].InitialValue = string.Empty; // Reset() 时清空用户名
resetBtn.Clicked += () => form.Reset();
form.FormReset += () => Console.WriteLine("表单已恢复初始状态");
form.Submitted += () => Console.WriteLine($"表单校验通过并提交：{userNameInput.Text}");
```

---

## 8. 日期、时间与色彩选择器

深度用法与自定义禁用规则请参阅 [选择器、导航折叠与数据展示指南](pickers-and-display.md)（均位于 `MacUI.Sharp.Controls`）。

### 8.1 组件参考表（8 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 视觉与算法亮点 |
| :--- | :--- | :--- | :--- |
| **`MacCalendar`** | `SelectedDate`, `DisplayMonth`, `ViewMode` (`Month/Year/Decade`), `FirstDayOfWeek`, `MinDate`, `MaxDate`, `IsDateDisabled`, `EnableRangeSelection` | `SelectedDateChanged`, `DisplayMonthChanged`, `RangeChanged`, `GoToToday()`, `SelectDate(...)` | 三级钻取日历，闰年精确计算与双点连续强调色区间胶囊 |
| **`MacDatePicker`** | `SelectedDate`, `Style` (`TextualStepper / Graphical / Combined`), `DateFormat`, `MinDate`, `MaxDate`, `ActiveSegment` | `SelectedDateChanged`, `CalendarOpenChanged`, `IncrementActiveSegment()`, `OpenCalendar()`, `CloseCalendar()` | 对标 `NSDatePicker`，跨短月/闰年安全日期钳制 + 毛玻璃日历浮层 |
| **`MacDateRangePicker`** | `StartDate`, `EndDate`, `PlaceholderStart`, `PlaceholderEnd`, `DateFormat`, `FirstDayOfWeek` | `RangeChanged`, `SetRange(start, end)`, `OpenDropDown()`, `Clear()` | 双日期胶囊 + 左右联动双月毛玻璃浮层与天数统计底栏 |
| **`MacDateTimePicker`** | `SelectedDateTime`, `MinDateTime`, `MaxDateTime`, `Format`, `Use24HourFormat`, `ShowSeconds`, `IsClearable`, `IsReadOnly`, `Placeholder`, `ControlSize`, `Validator`, `ValidationState` | `SelectedDateTimeChanged`, `OpenChanged`, `ValidationChanged`, `Open()`, `Close()`, `Clear()`, `SelectNow()` | 日期与时间一体化选择器：触发框内置清除按钮与表单校验（`IMacValidatable`），毛玻璃浮层联合日历与时/分/秒步进、`AM/PM` 及 `此刻 / 清除 / 完成` 快捷栏 |
| **`MacTimePicker`** | `SelectedTime`, `Style` (`TextualStepper / GraphicalClock / Combined`), `Use24HourFormat`, `ShowSeconds`, `ActiveSegment` | `SelectedTimeChanged`, `SetTime(h, m, s)`, `IncrementActiveSegment()`, `OpenClock()` | 分段步进 + 60 刻度可拖拽拟物模拟表盘（外圈分针跨 12 点自动进位小时） |
| **`MacColorWell`** | `Color`, `ShowAlphaCheckerboard`, `ShowHexLabel`, `ShowAlphaSlider`, `ShowOklchReadout`, `ShowApplePresets` | `ColorChanged`, `OpenPicker()` | 对标 `NSColorWell`，点击自动弹出双向同步的毛玻璃取色面板 |
| **`MacColorPicker`** | `Color`, `Hue`, `Saturation`, `Brightness`, `ShowAlphaSlider`, `ShowOklchReadout`, `ShowApplePresets` | `ColorChanged`, `SetFromHex(...)`, `SetHsv(...)` | 2D 光谱准星 + 彩虹色相 + 透明度滑块 + 实时 **OKLCH** 读数 + Apple 11 色板 |
| **`MacColorView`** | 继承自 `MacColorPicker`（SwiftUI / Avalonia 风格内嵌别名） | 与 `MacColorPicker` 完全一致（配套 `MacColorSpaceMath.RgbToHsv` / `HsvToRgb`） | 适合直接嵌入检查器与主题编辑器侧栏 |

### 8.2 实战代码配方

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

var datePicker = new MacDatePicker(new DateTime(2026, 6, 15), MacDatePickerStyle.Combined)
{
    DateFormat = "yyyy-MM-dd"
};
datePicker.SelectedDateChanged += d => Console.WriteLine($"选择日期: {d:yyyy-MM-dd}");

var rangePicker = new MacDateRangePicker { FirstDayOfWeek = DayOfWeek.Monday };
rangePicker.SetRange(new DateTime(2026, 7, 1), new DateTime(2026, 7, 14));

// 日期时间一体化选择器（含区间钳制、秒位显示、清除按钮与表单校验）
var releaseAtPicker = new MacDateTimePicker(new DateTime(2026, 12, 15, 18, 30, 0))
{
    MinDateTime = new DateTime(2026, 1, 1, 0, 0, 0),
    MaxDateTime = new DateTime(2027, 12, 31, 23, 59, 59),
    Use24HourFormat = true,
    ShowSeconds = true,
    IsClearable = true,
    Validator = dt => dt.HasValue
        ? MacValidationResult.Success
        : MacValidationResult.Error("请选择发布时间")
};
releaseAtPicker.SelectedDateTimeChanged += dt => Console.WriteLine($"计划发布时间: {dt:yyyy-MM-dd HH:mm:ss}");
releaseAtPicker.SelectNow(); // 快捷定位到当前时间

var timePicker = new MacTimePicker(new TimeSpan(9, 41, 0), MacTimePickerStyle.Combined)
{
    Use24HourFormat = false,
    ShowSeconds = true
};

var colorWell = new MacColorWell(MacColor.FromHex("#007AFF"), ControlSize.Regular)
{
    ShowHexLabel = true,
    ShowOklchReadout = true,
    ShowAlphaSlider = true
};

var inlineColor = new MacColorView(MacColor.FromHex("#AF52DE"))
{
    ShowApplePresets = true,
    ShowOklchReadout = true
};
```

---

## 9. 反馈、徽章、进度与指示器

本章节包含 **8 个状态反馈/身份徽章组件** 与 **9 个进度/滑块/系统级指示器组件**（全部位于 `MacUI.Sharp.Controls`）。

### 9.1 反馈与徽章组件表（8 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 视觉定位 |
| :--- | :--- | :--- | :--- |
| **`MacAlertBanner`** | `Title`, `Message`, `Severity` (`Info/Success/Warning/Error`), `IsClosable`, `ActionText`, `ActionButton` | `ActionClicked`, `Closed` | 页面内联语义提示横幅（支持关闭与内联动作按钮） |
| **`MacBadge`** | `Text`, `Count`, `OverflowCount`, `Variant` (`Accent/Danger/Success/Warning/Neutral/Dot`), `ShowZero`, `Content` | — | 数字角标（超过 `OverflowCount` 自动显示 `99+`）与红点装饰器 |
| **`MacTag`** | `Text`, `Icon`, `TagColor` (`Neutral/Accent/Blue/Green/Orange/Red/Purple/Pink`), `IsClosable`, `IsSelected` | `Clicked`, `Closed` | 苹果彩色语义标签胶囊 |
| **`MacAvatar`** | `DisplayName`, `Initials`, `ImageSource`, `Size`, `IsCircular`, `BackgroundColor`, `Status` (`Online/Busy/Away/Offline`) | — | 头像组件（自动提取首字母并按名字哈希分配苹果背景色，右下角在线状态圆点） |
| **`MacAvatarGroup`** | `Avatars`, `MaxVisible`, `Overlap`, `AvatarSize`, `RingBorderColor`, `OverflowCount` | `AddAvatar(...)`, `RemoveAvatar(...)`, `ClearAvatars()` | 重叠成员头像堆叠组（超限自动显示 `+N` 尾徽章） |
| **`MacSkeleton`** | `Shape` (`RoundedRect/Circle/TextLines`), `LineCount`, `CornerRadius`, `IsAnimated`, `ShimmerPhase` | — | 苹果微光扫频骨架屏加载占位符 |
| **`MacEmptyState`** | `Icon`, `Title`, `Description`, `ActionText`, `IconTint`, `ActionButton` | `ActionClicked` | 列表/搜索无数据时的居中苹果空白引导页 |
| **`MacResultView`** | `Severity`, `Title`, `Subtitle`, `PrimaryActionText`, `SecondaryActionText` | `PrimaryClicked`, `SecondaryClicked` | 任务成功/失败/警告结果反馈页（双按钮操作区） |

### 9.2 进度、滑块与系统指示器表（9 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 视觉定位 |
| :--- | :--- | :--- | :--- |
| **`MacProgressBar`** | `Value`, `Minimum`, `Maximum`, `IsIndeterminate` | — | 6px 苹果胶囊进度条（支持确定进度与流光不确定动画） |
| **`MacProgressRing`** | `Diameter`, `IsAnimating` | — | 复刻 `NSProgressIndicator` 12 辐条渐隐旋转菊花加载环 |
| **`MacCapacityIndicator`** | `Value`, `Maximum`, `IsSegmented`, `SegmentCount`, `WarningThreshold`, `CriticalThreshold`, `InvertThresholds` | — | 对标 `NSLevelIndicator`，自动按阈值切换绿 → 黄 → 红语义色 |
| **`MacSlider`** | `Minimum`, `Maximum`, `Value`, `ShowTicks`, `TickCount` | `ValueChanged` | 水平单值滑块（支持刻度线、拖拽与键盘方向键/Home/End） |
| **`MacRangeSlider`** | `Minimum`, `Maximum`, `LowerValue`, `UpperValue`, `MinimumSeparation`, `Size` | `RangeChanged`, `SetRange(lo, hi)` | 双滑块数值区间选择器（防交叉最小间隔钳制） |
| **`MacRatingIndicator`** | `Value`, `MaxRating`, `AllowHalfStars`, `IsReadOnly`, `StarSize`, `ActiveColor` | `ValueChanged` | 支持半星悬停预览与点击打分的星级评分指示器 |
| **`MacRelevanceIndicator`** | `Value` (`0.0–1.0`), `BarCount`, `BarWidth`, `BarGap`, `ActiveColor` | — | Spotlight / Mail 搜索匹配度竖条指示器 |
| **`MacBatteryIndicator`** | `Level` (`0–100`), `IsCharging`, `IsLowPowerMode`, `ShowPercentage` | `ResolveFillColor(theme)` | macOS 菜单栏风格拟物电池图标（充电闪电 + 低电量黄/红自动变色） |
| **`MacSignalIndicator`** | `Strength`, `MaxBars`, `Style` (`Bars` / `WifiArcs`), `ActiveColor` | — | 蜂窝信号阶梯柱与 Wi-Fi 同心扇弧强度指示器 |

### 9.3 实战代码配方

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;

// 1. 横幅、徽章、标签、头像组与骨架屏
var banner = new MacAlertBanner(
    title: "新版本已就绪",
    message: "MacUI.Sharp V0.8-RC4 支持 Liquid Glass、342 矢量图标与 10 万行虚拟表格。",
    severity: MacAlertSeverity.Info,
    isClosable: true,
    actionText: "立即查看");

var badgedBell = new MacBadge(12, MacBadgeVariant.Danger)
{
    OverflowCount = 99,
    Content = new MacIconButton(MacIconGlyph.Bell, showBackground: true)
};

var teamAvatars = new MacAvatarGroup(
    new MacAvatar("Alice Chen", 34f, MacAvatarStatus.Online),
    new MacAvatar("Bob Wang", 34f, MacAvatarStatus.Busy),
    new MacAvatar("Chloe Lin", 34f, MacAvatarStatus.Away),
    new MacAvatar("David Wu", 34f, MacAvatarStatus.Offline))
{
    MaxVisible = 3
};

var loadingPlaceholder = new MacSkeleton(MacSkeletonShape.TextLines, lineCount: 3) { IsAnimated = true };

// 2. 进度条、双头区间滑块、评分、电池与 Wi-Fi 信号
var progress = new MacProgressBar(value: 76, maximum: 100).WithWidth(220f);
var spinner = new MacProgressRing(diameter: 22f, isAnimating: true);
var priceRange = new MacRangeSlider(minimum: 0, maximum: 1000, lowerValue: 200, upperValue: 750)
{
    MinimumSeparation = 50
}.WithWidth(240f);
priceRange.RangeChanged += (lo, hi) => Console.WriteLine($"价格区间: ¥{lo:0} ~ ¥{hi:0}");

var stars = new MacRatingIndicator(value: 4.5, maxRating: 5, allowHalfStars: true);
var relevance = new MacRelevanceIndicator(value: 0.85, barCount: 16);
var battery = new MacBatteryIndicator(level: 84, isCharging: true, showPercentage: true);
var wifi = new MacSignalIndicator(strength: 4, maxBars: 4, style: MacSignalStyle.WifiArcs);
```

---

## 10. 导航、折叠与展示/Markdown

完整图文配方请参阅 [选择器、导航折叠与数据展示指南](pickers-and-display.md)（均位于 `MacUI.Sharp.Controls`）。

### 10.1 组件参考表（15 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 适用场景 |
| :--- | :--- | :--- | :--- |
| **`MacTabView`** | `SelectedIndex`, `Tabs` (`MacTabItem`) | `SelectedTabChanged`, `AddTab(id, title, content)` | 分段式苹果标签页容器（支持方向感知过渡动画） |
| **`MacTabStrip`** | `Items` (`MacTabStripItem`), `SelectedIndex`, `SelectedItem`, `ShowAddButton`, `AllowTabReorder`, `AllowTearOff`, `TearOffThreshold`, `MinTabWidth`, `MaxTabWidth`, `PinnedTabWidth`, `IsOverflowVisible`, `OverflowItems` | `SelectionChanged`, `SelectedItemChanged`, `TabClosing`（可取消）, `TabClosed`, `AddTabRequested`, `TabReordered`, `TabTearOffRequested`, `AddTab(...)`, `InsertTab(...)`, `RemoveTab(...)`, `MoveTab(...)` | Safari / Xcode 风格独立标签条：支持固定图标页签、未保存圆点、角标、拖拽排序、纵向撕离（Tear-off）、中键关闭、溢出菜单与 `Ctrl+T` / `Ctrl+W` |
| **`MacTransitionContentControl`** | `Content`, `Transition` (`MacPageTransitionKind`), `DurationSeconds`, `TransitionDistance`, `FollowGlobalConfig`, `CacheTransitionSnapshots`, `IsTransitioning`, `TransitionProgress` | `TransitionCompleted`, `TransitionTo(next, dir, kind?, duration?)`, `SnapTransition()` | 8 种 Apple 风格页面转场容器，内置高分屏离屏快照缓存与 `ReduceMotion` 自动降级 |
| **`MacListView`** | `SelectedIndex`, `ShowAlternatingRows`, `Items` (`MacListItem`) | `SelectionChanged`, `AddItem(...)` | Finder 风格轻量列表视图（支持斑马纹、图标、副标题与元数据列） |
| **`MacBreadcrumb`** | `MaxVisibleItems`, `ShowRootIcon`, `ShowBackground`, `AutoNavigateOnClick` | `ItemClicked`, `AddItem(...)`, `ExpandOverflow()`, `NavigateTo(idx)` | Finder 路径栏，超长路径自动折叠中间节点为 `…` 胶囊 |
| **`MacPagination`** | `TotalItems`, `PageSize`, `CurrentPage`, `MaxVisibleButtons`, `ShowTotalText`, `CompactMode` | `PageChanged`, `GoToPage(p)`, `NextPage()`, `PreviousPage()` | 对称智能省略号分页栏与紧凑模式（`7 / 13`） |
| **`MacSteps`** | `Orientation`, `Current`, `Clickable`, `Items` (`MacStepItem`) | `CurrentChanged`, `StepClicked`, `AddStep(...)`, `Next()`, `Previous()`, `MarkError(idx)` | 安装器/向导多步骤进度条（`Waiting / Active / Completed / Error`） |
| **`MacPageHeader`** | `Title`, `Subtitle`, `UseLargeTitle`, `ShowBottomDivider`, `BadgeContent`, `TrailingContent` | `BackClicked` | 系统设置二级页标准顶栏（内置返回按钮、徽章槽与右侧操作区） |
| **`MacCollapse`** | `Accordion`, `Bordered`, `ContentPadding`, `Items` (`MacCollapseItem`) | `ItemExpandedChanged`, `AddItem(...)`, `Expand(id)`, `Toggle(id)`, `CollapseAll()` | 支持手风琴互斥模式与 RK4 弹簧高度动画的分组折叠卡片 |
| **`MacDescriptions`** | `Title`, `Columns`, `Bordered` | `AddItem(label, value, colSpan, valueColor)` | “关于本机”风格分组键值规格表（支持跨列合并） |
| **`MacStatistic`** | `Title`, `Value`, `Prefix`, `Suffix`, `DecimalPlaces`, `TrendText`, `TrendDirection`, `Icon` | `SetValue(newVal, animate)` | Apple Health 风格大号 KPI 卡片（支持弹簧滚升数字与涨跌胶囊） |
| **`MacTimeline`** | `Mode` (`Left / Right / Alternate`) | `AddItem(title, desc, timestamp, dotColor, icon)` | 垂直发光导轨事件时间轴（支持居中左右交替排版） |
| **`MacCarousel`** | `ShowArrows`, `ShowPips`, `AutoPlay`, `AutoPlayIntervalSeconds`, `SelectedIndex` | `SelectedIndexChanged`, `AddSlide(el)`, `Next()`, `Previous()`, `GoTo(idx)` | App Store 风格弹簧轮播视口（悬停自动暂停轮播） |
| **`MacPipsPager`** | `PageCount`, `SelectedIndex`, `Orientation`, `MaxVisiblePips`, `ShowPillBackdrop` | `SelectedIndexChanged` | `UIPageControl` 风格动态伸长胶囊页码指示点 |
| **`MacMarkdownView`** | `Markdown`, `AllowSelection`, `PlainText`, `Selection`, `SelectedText`, `HasSelection`, `CodeBlockCount`, `StrikethroughCompletedTasks`, `MaxScrollOffsetY` | `LinkClicked`, `SelectionChanged`, `CodeBlockCopied`, `Select(...)`, `SelectAll()`, `CopySelection()`, `CopyCodeBlock(idx)`, `ScrollTo(y)` | 零外部依赖 GFM Markdown 渲染视图：支持 H1–H6、任务列表、表格、**跨块文本拖选与 `Ctrl/⌘+C` 复制**，以及集成 `MacCodeSyntaxTokenizer` 的语法高亮代码块与一键复制按钮 |

### 10.2 实战代码配方

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Theme;

// 1. 面包屑、步骤条、分页与手风琴折叠
var breadcrumb = new MacBreadcrumb { MaxVisibleItems = 4, ShowBackground = true }
    .AddItem("root", "Macintosh HD", MacIconGlyph.Folder)
    .AddItem("users", "Users")
    .AddItem("dev", "developer")
    .AddItem("repo", "MacUI.Sharp")
    .AddItem("docs", "docs");

var steps = new MacSteps(MacOrientation.Horizontal, clickable: true)
    .AddStep("环境检查", "确认目标框架")
    .AddStep("依赖安装", "还原 SkiaSharp")
    .AddStep("构建发布", "打包 NuGet");
steps.Next();

var pager = new MacPagination(totalItems: 240, pageSize: 20, currentPage: 1) { ShowTotalText = true };

var collapse = new MacCollapse(accordion: true, bordered: true)
    .AddItem("gen", "通用", new MacLabel("语言与启动项设置"), expanded: true, icon: MacIconGlyph.Settings)
    .AddItem("gfx", "图形与 GPU", new MacLabel("黑名单驱动安全降级策略"), expanded: false, icon: MacIconGlyph.Sparkles);

// 2. 规格明细、KPI 卡片、时间轴、轮播与 Markdown 视图
var specs = new MacDescriptions("运行环境", columns: 2, bordered: true)
    .AddItem("渲染引擎", "SkiaSharp + Squircle")
    .AddItem("色彩空间", "OKLCH / sRGB", valueColor: MacSystemColors.SystemBlue.Light);

var kpi = new MacStatistic("吞吐量", 48200, suffix: " req/s")
{
    TrendText = "+12.4%",
    TrendDirection = MacTrendDirection.Up
};

var timeline = new MacTimeline(MacTimelineMode.Left)
    .AddItem("初始化平台宿主", "挂载 Win32 / Linux X11", "09:41:00", MacSystemColors.SystemBlue.Light)
    .AddItem("进入主循环", "60Hz 弹簧动画就绪", "09:41:01", MacSystemColors.SystemGreen.Light);

var md = new MacMarkdownView(
    "# MacUI.Sharp V0.8\n\n" +
    "- [x] 支持跨块文本选区与 `Ctrl/⌘+C` 复制\n" +
    "- [x] 围栏代码块自动语法高亮与一键复制\n\n" +
    "```csharp\n" +
    "var app = MacDesktopApp.Create().UseTitle(\"Studio\");\n" +
    "```\n\n" +
    "查看 [GitHub 仓库](https://github.com/xiaobai-Lethe/MacUI.Sharp)。")
{
    AllowSelection = true,
    StrikethroughCompletedTasks = true
};
md.LinkClicked += url => Console.WriteLine($"点击 Markdown 链接: {url}");
md.SelectionChanged += selected => Console.WriteLine($"选中文本长度: {selected.Length}");
md.CodeBlockCopied += (code, lang) => Console.WriteLine($"已复制 {lang} 代码块（{code.Length} 字符）");

// 也可程序化选区复制或复制指定索引的代码块
md.SelectAll();
string copiedDoc = md.CopySelection();
string copiedSnippet = md.CopyCodeBlock(0);
```

### 10.3 页面转场容器（`MacTransitionContentControl`）

`MacTransitionContentControl` 用于在侧边栏路由切换、向导步骤或详情页推入/返回时提供流畅的苹果级页面过渡动画：
- **8 种内置转场（`MacPageTransitionKind`）**：`None`、`CrossFade`、`SlideHorizontal`、`SlideVertical`、`ZoomFade`、`SpringReveal`、`ScalePush`、`FlipFade`；
- **高性能离屏快照**：默认开启 `CacheTransitionSnapshots = true`，转场期间将进/出页面各捕获一次离屏纹理进行 60–240 FPS 合成（遇到内嵌 `MacNativeControlHost` 自动回退实时渲染）；
- **交互安全与无障碍**：自动屏蔽正在退场页面的点击与焦点，自动响应 `MacConfig.ReduceMotion` / `MacConfig.AnimationEnabled`，并支持 `FollowGlobalConfig = true` 跟随全局转场设置。

```csharp
using MacUI.Sharp.Animation;
using MacUI.Sharp.Controls;

var pageHost = new MacTransitionContentControl(new MacLabel("概览页面"))
{
    Transition = MacPageTransitionKind.SpringReveal,
    DurationSeconds = 0.28,
    TransitionDistance = 42f,
    CacheTransitionSnapshots = true
};
pageHost.TransitionCompleted += () => Console.WriteLine("页面切换完成");

// 前进推入详情页，或指定方向与覆盖样式返回
pageHost.TransitionTo(
    new MacLabel("设置详情页"),
    direction: MacTransitionDirection.Forward,
    overrideTransition: MacPageTransitionKind.ScalePush);
```

### 10.4 Safari / Xcode 独立标签栏（`MacTabStrip`）

`MacTabStrip` 面向多文档 IDE、浏览器或终端标签场景，独立于内容区（可配合 `MacTabStripItem.Content` 或 `MacTransitionContentControl` 驱动视图切换）：
- **固定页签与状态指示**：固定页签（`IsPinned = true`）自动聚合在最左侧呈紧凑图标胶囊；普通页签支持未保存圆点（`IsDirty`）、右侧角标（`BadgeText`）与自动悬停提示；
- **完整手势与溢出管理**：支持水平拖拽重排（`AllowTabReorder`）、纵向拖出超过 `TearOffThreshold` 触发窗口撕离事件（`TabTearOffRequested`）、中键关闭、`Ctrl+T` 新建 / `Ctrl+W` 关闭，以及空间不足时自动展开 `»` 溢出下拉菜单。

```csharp
using MacUI.Sharp.Controls;

var tabStrip = new MacTabStrip
{
    ShowAddButton = true,
    AllowTabReorder = true,
    AllowTearOff = true,
    TearOffThreshold = 42f
};

tabStrip
    .AddTab("首页", MacIconGlyph.Home, isClosable: false, isPinned: true)
    .AddTab(new MacTabStripItem("Program.cs", MacIconGlyph.FileCode) { IsDirty = true, BadgeText = "C#" })
    .AddTab(new MacTabStripItem("README.md", MacIconGlyph.FileText) { Tooltip = "项目说明文档" });

tabStrip.AddTabRequested += () => tabStrip.AddTab($"未命名 {tabStrip.Items.Count + 1}", MacIconGlyph.File);
tabStrip.TabClosing += args =>
{
    if (args.Item.IsDirty)
        args.Cancel = true; // 拦截未保存文档关闭，可先弹出确认框
};
tabStrip.TabReordered += (item, oldIdx, newIdx) =>
    Console.WriteLine($"标签 {item.Title} 从 #{oldIdx} 移动到 #{newIdx}");
tabStrip.TabTearOffRequested += (item, pos) =>
    Console.WriteLine($"将标签 {item.Title} 在 ({pos.X:0}, {pos.Y:0}) 撕离为独立窗口");
```

---

## 11. 企业级表格、树与原生图表

深度架构图、虚拟化原理与十万行完整示例请参阅 [企业级数据网格、层级树、图表与工作区指南](enterprise-data-and-charts.md)（均位于 `MacUI.Sharp.Controls`）。

### 11.1 组件参考表（8 大套件）

| 类名 | 关键属性 | 关键事件 / 方法 | 企业级核心能力 |
| :--- | :--- | :--- | :--- |
| **`MacDataGrid`** | `HeaderHeight`, `RowHeight`, `ShowSummaryRow`, `AlternatingRows`, `ShowGridLines`, `AllowColumnReorder`, `SortDescriptors`, `RowContextMenu`, `Selection`, `LastRenderedRowCount`, `EditingText` | `SortChanged`, `CellEdited`, `SelectionChanged`, `ColumnReordered`, `RowContextMenuRequested`, `AddColumn(...)`, `SetItems(...)`, `SortBy(...)`, `SortByColumns(...)`, `SetColumnFilter(...)`, `BuildColumnVisibilityMenu()`, `CopySelectionAsTsv(...)`, `ExportSelectionAsCsv(...)` | **100,000+ 行 O(visible) 虚拟化数据网格**，支持左右冻结列、`Pixel/Star/Auto/Fill` 列宽、拖拽换列、列显隐菜单、`Shift` 多列排序、按列过滤、复选框列、TSV/CSV 导出与行右键菜单 |
| **`MacTableView`** | 继承自 `MacDataGrid`（默认 Finder 斑马纹 + 28px 紧凑行高） | `AddColumn(...)`, `AddRow(params (string, string)[])` | 面向动态键值记录的流式构表快捷封装 |
| **`MacTreeView`** | `SelectionMode`, `SelectedNodes`, `AllowDragReorder`, `AllowInlineRename`, `ShowCheckBoxes`, `CascadeCheckState`, `ShowIndentGuides`, `ScrollOffsetX`, `FilterText`, `VisibleRows` | `SelectionChanged`, `SelectedNodesChanged`, `NodeCheckChanged`, `NodeActivated`, `NodeMoved`, `NodeRenamed`, `TryMoveNode(...)`, `BeginRename(...)`, `Expand(...)`（自动触发 `ChildrenLoader`） | Finder/Xcode 层级树，支持多选、防循环拖拽重挂、异步懒加载、`F2` 原地重命名、水平滚动与三态级联复选 |
| **`MacTreeDataGrid`** | `SelectionMode`, `SelectedNodes`, `SortColumnIndex`, `SortAscending`, `FilterText`, `FilterPredicate`, `HeaderHeight`, `RowHeight`, `HorizontalScrollBar`, `ShowIndentGuides` | `SelectionChanged`, `SelectedNodesChanged`, `SortChanged`, `NodeRenamed`, `AddColumn(...)`, `SortByColumn(...)`, `ExpandAsync(...)`, `BeginRename(...)` | 粘性表头多列层级树表格，支持递归排序、祖先保留过滤、多选、异步懒加载、`F2` 重命名与双向滚动 |
| **`MacTreeSelect`** | `ShowSearch`, `ShowFullPath`, `PathSeparator`, `AllowClear`, `MaxDropDownHeight` | `SelectionChanged`, `AddRoot(...)`, `OpenDropDown()`, `CloseDropDown()` | 毛玻璃可搜索下拉层级树选择器（搜索自动保留祖先链路） |
| **`MacCollectionView`** | `ItemsSource`, `ItemCount`, `ItemWidth`, `ItemHeight`, `ColumnSpacing`, `RowSpacing`, `FixedColumnCount`, `ColumnsCount`, `SelectionMode`, `SelectedIndices`, `ItemLabelSelector`, `ItemSubtitleSelector`, `ItemRenderer`, `LastRenderedItemCount` | `SelectionChanged`, `SelectedIndicesChanged`, `ItemActivated`, `SetItems(...)`, `SetItemCount(...)`, `ScrollToIndex(...)`, `SelectAll()`, `ClearSelection()` | **十万级响应式多列虚拟化卡片画廊**，自适应/固定列数、O(1) 全选区间视图、2D 键盘导航与自定义卡片绘制 |
| **`MacVirtualListView`** | `ItemCount`, `ItemHeight`, `ItemHeightProvider`, `MinVariableItemHeight`, `AlternatingRows`, `TextProvider`, `SubtitleProvider`, `Selection` | `ItemActivated`, `ScrollToIndex(idx)`, `InvalidateItemHeights()`, `FindIndexAtOffset(y)` | 百万级纯虚拟列表，固定行高 O(1) 零分配 + 变高前缀和 O(log N) 二分虚拟化 |
| **`MacChart`** | `Title`, `Subtitle`, `ChartType`（11 种类型）, `ShowLegend`, `ShowGridLines`, `ShowSecondaryYAxis`, `SecondaryYAxisTitle`, `ShowTooltipOnHover`, `AllowZoomAndPan`, `ZoomX`, `PanOffsetX`, `DonutInnerRatio`, `GaugeMin/Max/Value/Target/Unit` | `HoverChanged`, `PointClicked`, `ZoomPanChanged`, `AddSeries(...)`, `ToggleSeriesVisibility(idx)`, `ZoomIn()`, `ZoomOut()`, `ResetZoom()` | 零依赖 **11 合一**原生矢量图表引擎（新增 `Scatter` / `Bubble` / `HorizontalBar` / `Gauge` / `Sparkline`），支持双 Y 轴、`NaN` 断点容错与交互式缩放平移 |

### 11.2 `MacDataGrid` 虚拟化企业数据网格实战

`MacDataGrid` 面向十万行级 POCO 或 `MacDataGridRow` 数据集，具备 `O(visible)` 虚拟滚动、列宽拖拽缩放、三态表头排序、文本与自定义谓词过滤、双击行内编辑、固定汇总底栏（`SummarySelector`）与自定义单元格绘制（`CustomCellRenderer`）：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;
using MacUI.Sharp.Primitives;

var grid = new MacDataGrid
{
    RowHeight = 30f,
    AlternatingRows = true,
    ShowSummaryRow = true
};
grid.Selection.SelectionMode = MacSelectionMode.Multiple;

grid.AddColumn(new MacDataGridColumn("Name", "任务名称", width: 220f) { IsEditable = true })
    .AddColumn(new MacDataGridColumn("Latency", "帧耗时 (ms)", width: 130f, MacTextAlignment.End)
    {
        SummarySelector = items => $"共 {items.Count} 行"
    });

grid.SetItems(new object[]
{
    new MacDataGridRow(("Name", "Skia GPU 合成"), ("Latency", "1.8")),
    new MacDataGridRow(("Name", "10 万行虚拟切片"), ("Latency", "2.3"))
});

grid.SortBy("Latency", MacSortDirection.Ascending);
grid.SetFilter("Skia"); // 实时过滤；传 null 或空串可清空过滤
grid.CellEdited += (rowIdx, colKey, newVal) => Console.WriteLine($"已编辑 [{rowIdx}].{colKey} = {newVal}");
```

### 11.3 `MacTreeView` 虚拟层级树与三态级联实战

`MacTreeView` 将任意深度树结构扁平化为 `VisibleRows` 并按视口高度虚拟渲染，内置 RK4 弹簧展开箭头、缩进导引线、搜索过滤（`FilterText`）、三态级联复选（`CascadeCheckState`）与键盘上下/左右导航：

```csharp
using MacUI.Sharp.Controls;

var rootNode = new MacTreeNode("repo", "MacUI.Sharp", MacIconGlyph.Folder);
var srcNode = rootNode.AddChild("src", "src", MacIconGlyph.Folder);
srcNode.AddChild("grid", "MacDataGrid.cs", MacIconGlyph.Layers);
srcNode.AddChild("chart", "MacChart.cs", MacIconGlyph.Sparkles);

var tree = new MacTreeView
{
    ShowCheckBoxes = true,
    CascadeCheckState = true,
    ShowIndentGuides = true,
    RowHeight = 28f
}.AddRoot(rootNode);

tree.ExpandAll();
tree.NodeCheckChanged += (node, state) => Console.WriteLine($"{node.Label}: {state}");
tree.NodeActivated += node => Console.WriteLine($"双击打开节点: {node.Label}");
tree.FilterText = "DataGrid"; // 过滤时自动保留命中节点的祖先路径
```

### 11.4 虚拟卡片画廊、快速表与原生 11 合一图表

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

// 1. 响应式多列虚拟化卡片画廊（MacCollectionView，支持 10 万+ 卡片与 2D 方向键导航）
var gallery = new MacCollectionView
{
    ItemWidth = 172f,
    ItemHeight = 116f,
    ColumnSpacing = 12f,
    RowSpacing = 12f,
    SelectionMode = MacSelectionMode.Multiple,
    ItemLabelSelector = item => item?.ToString() ?? string.Empty
};
gallery.SetItemCount(10_000);
gallery.ItemActivated += (index, _) => Console.WriteLine($"打开资产卡片 #{index}");

// 2. Finder 风格快速表（MacTableView 继承自 MacDataGrid，适合轻量键值记录）
var table = new MacTableView()
    .AddColumn("Name", "组件名称", width: 200f, isEditable: true)
    .AddColumn("Complexity", "渲染复杂度", width: 130f)
    .AddColumn("Capacity", "建议容量", width: 120f, MacTextAlignment.End)
    .AddRow(("Name", "MacDataGrid"), ("Complexity", "O(visible)"), ("Capacity", "100,000+ 行"))
    .AddRow(("Name", "MacCollectionView"), ("Complexity", "O(visible)"), ("Capacity", "100,000+ 卡片"))
    .AddRow(("Name", "MacVirtualListView"), ("Complexity", "O(visible)"), ("Capacity", "1,000,000+ 项"));

// 3. 原生 11 合一图表（支持双 Y 轴、NaN 断点容错与 Zoom/Pan 缩放平移）
var chart = new MacChart("渲染帧耗时 (ms)", "60 FPS 预算 = 16.6ms", MacChartType.Area)
{
    ShowLegend = true,
    ShowTooltipOnHover = true,
    AllowZoomAndPan = true
};
chart.AddSeries("GPU ANGLE", new[]
{
    new MacChartPoint("1k行", 1.8),
    new MacChartPoint("10k行", 2.1),
    new MacChartPoint("100k行", 2.3)
}, MacSystemColors.SystemBlue.Light);
```

---

## 12. 专业工作区、Finder 与 iMessage

完整代码与自定义文件系统适配器请参阅 [企业级数据网格、层级树、图表与工作区指南 §8–10](enterprise-data-and-charts.md#_8-xcode-风格四区可停靠工作区-macdockworkspace)（均位于 `MacUI.Sharp.Controls`）。

### 12.1 组件参考表（3 大专业视图）

| 类名 | 关键属性 | 关键事件 / 方法 | 参考设计 |
| :--- | :--- | :--- | :--- |
| **`MacDockWorkspace`** | `LeftWidth`, `RightWidth`, `BottomHeight`, `MinPaneSize` | `ActivePaneChanged`, `PaneClosed`, `ZoneVisibilityChanged`, `AddPane(MacDockPane)`, `ActivatePane(id)`, `ClosePane(id)`, `ToggleZone(zone)`, `SetZoneSize(zone, size)` | **Apple Xcode 四区停靠 IDE 工作台**（左导航 / 中部多标签组 / 右检查器 / 底部控制台 + 极细拖拽分隔线） |
| **`MacFileDialogView`** | `Mode` (`OpenFile / SaveFile / SelectFolder`), `AllowedExtensions`, `AllowMultiSelect`, `FileName`, `SearchQuery` | `Confirmed`, `Cancelled`, `DirectoryChanged`, `NavigateTo(path)`, `NavigateUp()`, `Confirm()` | **macOS Finder 原生文件对话框**，支持 `LocalFileSystemProvider` 真实磁盘与 `VirtualFileSystemProvider` 沙箱内存树 |
| **`MacChatView`** | `ShowAvatars`, `ShowTimestamps`, `ShowInputBar`, `InputPlaceholder`, `OutgoingSenderName`, `DraftText` | `MessageSent`, `MessageClicked`, `AddMessage(MacChatMessage)`, `SendDraft()`, `ScrollToBottom()` | **Apple Messages (iMessage) 会话视图**（强调色渐变气泡尾、已读/送达状态、Tapback 反应徽章与底部毛玻璃发送栏） |

### 12.2 实战代码配方

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

// 1. Xcode 风格四区可停靠工作区
var ide = new MacDockWorkspace { LeftWidth = 220f, RightWidth = 250f, BottomHeight = 160f }
    .AddPane(new MacDockPane("nav", "项目导航", new MacTreeView(), MacDockZone.Left, MacIconGlyph.Folder, canClose: false))
    .AddPane(new MacDockPane("code", "Program.cs", new MacTextArea("// Hello MacUI.Sharp"), MacDockZone.Center, MacIconGlyph.Layers))
    .AddPane(new MacDockPane("prop", "属性检查器", new MacDescriptions("属性", 1), MacDockZone.Right, MacIconGlyph.Settings, canClose: false))
    .AddPane(new MacDockPane("log", "构建输出", new MacLabel("Build succeeded."), MacDockZone.Bottom, MacIconGlyph.Check));

// 2. Finder 文件对话框（真实磁盘请替换为 new LocalFileSystemProvider()）
var vfs = new VirtualFileSystemProvider(populateSampleData: false)
    .AddDirectory("/Projects")
    .AddFile("/Projects/MacUI.Sharp.sln", sizeBytes: 4096)
    .AddFavorite("Projects", "/Projects", MacIconGlyph.Folder);

var openDialog = new MacFileDialogView(vfs, MacFileDialogMode.OpenFile)
{
    AllowedExtensions = new[] { ".sln", ".csproj" }
};
openDialog.Confirmed += path => Console.WriteLine($"选定文件: {path}");

// 3. iMessage 风格会话视图
var chat = new MacChatView { InputPlaceholder = "iMessage", OutgoingSenderName = "我" }
    .AddMessage(new MacChatMessage(
        "m1", "产品设计师", "Liquid Glass 的顶部高光和毛玻璃效果很自然！",
        DateTime.Now.AddMinutes(-1), isOutgoing: false,
        avatarColor: MacSystemColors.SystemPurple.Light, reactionEmoji: "❤️"))
    .AddMessage(new MacChatMessage(
        "m2", "我", "已在 Windows 与 Linux 的 .NET 4.8 及 .NET 8–11 上测试通过。",
        DateTime.Now, isOutgoing: true, status: MacChatMessageStatus.Read));
chat.MessageSent += msg => Console.WriteLine($"发送消息: {msg}");
```

---

## 13. 专业开发、多栏工作台与系统托盘

本节列出 **8 个专业开发与工作台控件** 以及跨平台系统托盘组件 **`MacTrayIcon`**。更详细的专题配置、实验性 macOS 神奇最小化效果（Genie Effect）与多语言说明，请参阅 [专业开发控件、多语言与实验性 Genie 效果指南](./pro-controls-and-genie.md)。

### 13.1 组件参考表（11 项）

| 类名 | 命名空间 | 关键属性 | 关键事件 / 方法 | 主要特性 |
| :--- | :--- | :--- | :--- | :--- |
| **`MacCascader`** | `MacUI.Sharp.Controls` | `Options` (`MacCascaderNode`), `SelectedPath`, `SelectedValuePath`, `DisplayText`, `Separator`, `AllowClear`, `IsSearchable`, `ExpandOnHover`, `ChangeOnSelect`, `ColumnWidth` | `SelectionChanged`, `PopupOpened`, `PopupClosed`, `AddOption(...)`, `SelectByValues(...)`, `ClearSelection()`, `OpenPopup()` | 2..N 栏并排毛玻璃多级联选择器，支持实时搜索过滤、悬停展开与面包屑回显 |
| **`MacColumnView`** | `MacUI.Sharp.Controls` | `RootItems` (`MacColumnItem`), `ColumnWidth`, `PreviewColumnWidth`, `RowHeight`, `ShowPreviewColumn`, `HorizontalScrollOffset`, `SelectedPath`, `SelectedItem` | `SelectionChanged`, `ItemActivated`, `AddRootItem(...)`, `SelectPath(...)`, `SelectByIds(...)` | **macOS Finder Miller 多栏浏览器（`NSBrowser`）**，含右侧叶节点元信息预览检查栏与方向键穿梭 |
| **`MacSplitView`** | `MacUI.Sharp.Layout` | `Orientation`, `LeadingPane`, `MiddlePane`, `TrailingPane`, `LeadingWidth`, `MinLeadingWidth`, `MaxLeadingWidth`, `MiddleWidth`, `IsLeadingCollapsed`, `IsMiddleCollapsed`, `AnimateCollapse` | `PaneSizesChanged`, `CollapsedStateChanged`, `ToggleLeading()`, `ToggleMiddle()`, `SetLeadingCollapsed(...)`, `SetMiddleCollapsed(...)` | **Apple `NSSplitViewController` 三栏工作台**，支持双拖拽分割线与 RK4 弹簧平滑折叠展开 |
| **`MacKeyRecorder`** | `MacUI.Sharp.Controls` | `Gesture` (`MacKeyGesture`), `UseMacSymbols`, `RequireModifier`, `IsRecording`, `AllowClear`, `ControlSize`, `Placeholder`, `RecordingPrompt` | `GestureChanged`, `RecordingChanged`, `StartRecording()`, `StopRecording()`, `ClearGesture()` | **macOS 系统设置快捷键录制胶囊**，立体苹果键帽渲染（`⌘⇧K` / `Ctrl+Shift+K`）、脉冲焦点环与一键清除 |
| **`MacStatusBar`** | `MacUI.Sharp.Controls` | `Items` (`MacStatusBarItem`), `LeftSlot`, `CenterSlot`, `RightSlot`, `ShowZoomControl`, `MinZoomPercent`, `MaxZoomPercent`, `ZoomPercent`, `IsBusy`, `ActivityText` | `ItemClicked`, `ZoomChanged`, `AddLeftItem(...)`, `AddCenterItem(...)`, `AddRightItem(...)`, `UpdateItemText(...)` | **Xcode / Finder 底部三区状态栏**，支持语义状态点、自定义控件插槽、缩放滑块与忙碌微转环 |
| **`MacCodeEditor`** | `MacUI.Sharp.Controls` | `Text`, `Language` (`PlainText / CSharp / Json / Xml / Markdown / Sql`), `WordWrap`, `ScrollOffsetX`, `ShowLineNumbers`, `HighlightCurrentLine`, `HighlightMatchingBrackets`, `IsFindBarOpen`, `IsReplaceMode`, `FindQuery`, `ReplaceQuery`, `FindMatchCase`, `FindWholeWord`, `FindMatchCount`, `IsReadOnly`, `TabSize`, `HighlightQuery`, `FontSize`, `CaretLine`, `CaretColumn`, `LineCount`, `EnableDefaultContextMenu` | `TextChanged`, `CaretMoved`, `OpenFind(...)`, `OpenReplace(...)`, `CloseFindReplace()`, `FindNext()`, `FindPrevious()`, `ReplaceCurrent()`, `ReplaceAll()`, `SetCaretPosition(line, col)`, `TryFindMatchingBracket(...)` | **Xcode 多语言代码编辑器**，内置 6 语言高亮、水平滚动与 `WordWrap` 软换行切换、悬浮 `Ctrl+F`/`Ctrl+H` 查找替换（含大小写与全词匹配）、`Tab`/`Shift+Tab` 缩进、IME 组合输入与万行虚拟化 |
| **`MacPropertyGrid`** | `MacUI.Sharp.Controls` | `Items` (`MacPropertyItem` — 7 种 `MacPropertyKind`), `ShowSearchBox`, `ShowDescriptionFooter`, `LabelColumnRatio`, `SearchQuery`, `SelectedProperty`, `ColorPalette` | `PropertyValueChanged`, `SelectedPropertyChanged`, `ColorEditRequested`, `AddItem(...)`, `SetPropertyValue(...)`, `ToggleCategory(...)`, `SetCategoryCollapsed(...)` | **Xcode Inspector 属性检查器**，含 `Text / Number / Toggle / Choice / Color / Slider / ReadOnly` 7 种行内编辑器与分类折叠 |
| **`MacWebView`** | `MacUI.Sharp.Controls` | `Adapter` (`IMacWebViewAdapter`), `Source`, `HtmlContent`, `DocumentTitle`, `NavigationState`, `CanGoBack`, `CanGoForward`, `IsLoading`, `ZoomFactor`, `ShowAddressChrome` | `NavigationStarting`（可取消）, `NavigationCompleted`, `SourceChanged`, `DocumentTitleChanged`, `WebMessageReceived`, `Navigate(...)`, `NavigateToString(...)`, `GoBack()`, `GoForward()`, `Reload()`, `Stop()`, `ExecuteScriptAsync(...)`, `PostWebMessageAsString(...)` | **Safari 风格嵌入式 WebView**（继承 `MacNativeControlHost`），通过零反射 `IMacWebViewAdapter` 对接 WebView2 / WebKitGTK / CEF，内置地址栏、历史栈、双向消息与无头确定性预览 |
| **`MacSvgIcon`** | `MacUI.Sharp.Controls` | `PathData`, `PresetName`, `ViewBoxSize`, `IconSize`, `UseStrokeMode`, `StrokeColor`, `FillColor`, `StrokeWidth`, `GradientBrush`, `RotationDegrees`, `ParsedPath` | `MacSvgPathParser.Parse(d)`, `MacSvgIcon.FromSvgXml(...)`, `MacSvgIcon.FromSvgFile(...)`, `MacSvgPresets.TryGet(...)` | 纯 C# 彩色多图层 SVG (`MacSvgDocument`) 与 W3C `d` 路径解析渲染控件 |
| **`MacIconCatalog`** | `MacUI.Sharp.Controls` | `All`（342 项 `MacIconMetadata`：`Glyph`, `Name`, `Category`, `Keywords`, `IsFilled`） | `GetByCategory(MacIconCategory)`, `GetMetadata(MacIconGlyph)`, `Search(query, category?)`, `TryParse(name, out glyph)` | **342 套 SF Symbols 风格内置矢量图标目录**，零反射、NativeAOT 友好，按 11 大业务分类与关键词检索 |
| **`MacTrayIcon`** | `MacUI.Sharp.Abstractions` | `Tooltip`, `MenuItems` (`MacTrayMenuItem`), `IsVisible`, `IsNativeSupported` | `Clicked`, `DoubleClicked`, `NotificationSent`, `AddMenuItem(...)`, `AddSeparator()`, `Show()`, `Hide()`, `ShowNotification(title, msg)`, `TriggerMenuItem(idx)` | 跨平台原生系统托盘控制器（Win32 `Shell_NotifyIconW` + 气泡通知 / Linux XEmbed & SNI / 无头测试兜底） |

### 13.2 `MacIconCatalog`（342 套 SF Symbols 风格矢量图标目录）

`MacIconCatalog` 为全部 **342 个内置 `MacIconGlyph` 矢量图标** 提供零反射、NativeAOT 安全的元数据查询、分类浏览（11 个 `MacIconCategory`：`General`、`Navigation`、`Files`、`Editing`、`Media`、`Communication`、`Developer`、`Security`、`TimeAndWeather`、`DataAndLayout`、`DevicesAndCommerce`）、多词搜索与字符串解析：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

// 1. 统计总数与按分类枚举
int totalIcons = MacIconCatalog.All.Count; // 342
IReadOnlyList<MacIconMetadata> devIcons = MacIconCatalog.GetByCategory(MacIconCategory.Developer);

// 2. 多关键词模糊检索（支持限定分类）
IReadOnlyList<MacIconMetadata> searchHits = MacIconCatalog.Search("shield lock", MacIconCategory.Security);

// 3. 零反射字符串解析（适合配置文件 / JSON 驱动菜单或侧边栏）
if (MacIconCatalog.TryParse("Sparkles", out MacIconGlyph glyph))
{
    var actionBtn = new MacPushButton("智能生成", MacButtonVariant.Glass) { Icon = glyph };
}
```

### 13.3 `MacCodeEditor` 多语言代码编辑器实战

`MacCodeEditor` 针对开发者工作台场景设计，支持 `PlainText`、`CSharp`、`Json`、`Xml`、`Markdown`、`Sql` 6 种语言词法着色、行号与当前行高亮、配对括号查找、默认水平滚动（`WordWrap = false`）与按需开启软换行（`WordWrap = true`）、悬浮 `Ctrl+F` / `Ctrl+H` 查找替换条（支持大小写敏感与全词匹配）、`Tab` / `Shift+Tab` 多行缩进与反缩进、行内中文 IME 组合输入与完整剪贴板/撤销重做快捷键：

```csharp
using MacUI.Sharp.Controls;

var codeEditor = new MacCodeEditor
{
    Height = 240f,
    Language = MacCodeLanguage.CSharp,
    WordWrap = false,              // false 时自动启用水平滚动与 Shift+滚轮横移；true 切换软换行
    ShowLineNumbers = true,
    HighlightCurrentLine = true,
    HighlightMatchingBrackets = true,
    TabSize = 4,
    HighlightQuery = "MacDesktopApp",
    Text =
        "using MacUI.Sharp.Desktop;\n" +
        "MacDesktopApp.Create()\n" +
        "    .UseTitle(\"Studio\")\n" +
        "    .Run();"
};

codeEditor.CaretMoved += (line, col) => Console.WriteLine($"Ln {line}, Col {col}");
codeEditor.SetCaretPosition(line: 2, column: 1);

// 编程打开替换条（用户也可直接按 Ctrl+F / Ctrl+H，按 F3 / Shift+F3 跳转，Esc 关闭）
codeEditor.OpenReplace("Studio");
codeEditor.FindMatchCase = true;
codeEditor.FindWholeWord = true;
codeEditor.ReplaceQuery = "MacUI Studio";
int count = codeEditor.ReplaceAll();
codeEditor.CloseFindReplace();
Console.WriteLine($"替换完成 {count} 处，高亮命中：{codeEditor.HighlightMatchCount}");
```

### 13.4 其他专业工作台控件与系统托盘配方

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

// 1. 快捷键录制器 + 属性检查器 + 原生 SVG 矢量图标
var keyRecorder = new MacKeyRecorder(
    new MacKeyGesture(MacKey.K, MacKeyModifiers.Meta | MacKeyModifiers.Shift))
{
    RequireModifier = true,
    UseMacSymbols = true
};

var propGrid = new MacPropertyGrid { Height = 260f, ShowSearchBox = true }
    .AddItem(new MacPropertyItem("preset", "图标预设", "矢量", MacPropertyKind.Choice, "Sparkles",
        choices: new[] { "Sparkles", "Rocket", "Terminal", "Cpu" }))
    .AddItem(new MacPropertyItem("size", "尺寸", "几何", MacPropertyKind.Slider, 40f,
        minValue: 16f, maxValue: 72f, step: 2f, unit: "pt"))
    .AddItem(new MacPropertyItem("tint", "着色", "外观", MacPropertyKind.Color, MacColor.FromHex("#007AFF")));

var svgIcon = new MacSvgIcon(nameof(MacSvgPresets.Sparkles), 40f)
{
    StrokeColor = MacColor.FromHex("#007AFF"),
    StrokeWidth = 1.8f
};

// 2. 多级联选择器 + Finder 多栏浏览器
var cascader = new MacCascader("选择区域...") { IsSearchable = true, ExpandOnHover = true }
    .AddOption(new MacCascaderNode("cn", "中国")
        .AddChild(new MacCascaderNode("sh", "上海").AddChild("pudong", "浦东新区")));

var columns = new MacColumnView { Height = 220f, ShowPreviewColumn = true }
    .AddRootItem(new MacColumnItem("src", "src", isFolder: true)
        .AddChild(new MacColumnItem("main", "Program.cs", "C# Source", MacIconGlyph.Sparkles)
            .WithMetadata("大小", "18 KB")));

// 3. 三栏弹簧工作台 + Xcode 底部三区状态栏 + 原生系统托盘
var split = new MacSplitView(MacOrientation.Horizontal)
{
    LeadingWidth = 180f,
    MiddleWidth = 220f,
    LeadingPane = columns,
    MiddlePane = propGrid,
    TrailingPane = new MacCodeEditor { Language = MacCodeLanguage.CSharp }
};

var statusBar = new MacStatusBar { ShowZoomControl = true, ZoomPercent = 100 }
    .AddLeftItem("branch", "main", MacIconGlyph.Layers, statusDotColor: MacColor.FromHex("#34C759"))
    .AddCenterItem("count", "130+ 控件与 342 矢量图标已就绪")
    .AddRightItem("enc", "UTF-8");

using var tray = new MacTrayIcon() { Tooltip = "MacUI.Sharp Studio" }
    .AddMenuItem("显示主窗口", () => Console.WriteLine("Restore"))
    .AddSeparator()
    .AddMenuItem("退出", () => Console.WriteLine("Exit"));
tray.Show();
tray.ShowNotification("就绪", "MacUI.Sharp 工作台已启动");
```

### 13.5 嵌入式浏览器视图（`MacWebView`）

`MacWebView` 继承自 `MacNativeControlHost`，无需引入硬性第三方浏览器包依赖即可提供完整的 Safari 风格内嵌网页容器：
- **可插拔原生引擎适配器（`IMacWebViewAdapter`）**：Windows 可对接 WebView2（`HWND`），Linux 可对接 WebKitGTK / CEF（X11 `Window`），无反射、NativeAOT 友好；未绑定适配器时自动进入确定性离线/无头预览模式，便于自动化测试与文档原型预览；
- **地址栏与导航生命周期**：开启 `ShowAddressChrome = true` 呈现顶部后退/前进/刷新与网址胶囊，并自动将原生子窗口视口向下偏移避让；支持拦截导航（`NavigationStarting.Cancel`）、缩放（`ZoomFactor` 范围 `0.25..5.0`）、执行脚本（`ExecuteScriptAsync`）与宿主双向消息通信（`PostWebMessageAsString` / `WebMessageReceived`）。

```csharp
using System;
using System.Threading.Tasks;
using MacUI.Sharp.Controls;

var webView = new MacWebView
{
    ShowAddressChrome = true,
    ZoomFactor = 1.1
};

webView.NavigationStarting += args =>
{
    if (args.Uri != null && string.Equals(args.Uri.Scheme, "http", StringComparison.OrdinalIgnoreCase))
        args.Cancel = true; // 示例：仅允许 HTTPS 或内联 HTML
};
webView.NavigationCompleted += args =>
    Console.WriteLine($"页面加载完成: {webView.DocumentTitle} (HTTP {args.HttpStatusCode})");
webView.WebMessageReceived += msg =>
    Console.WriteLine($"收到网页消息: {msg.Message}");

// 加载内联 HTML 或导航至目标地址（绑定 WebView2 / WebKitGTK 适配器时直接驱动真实内核）
webView.NavigateToString("<html><head><title>发布说明</title></head><body><h1>MacUI.Sharp V0.8</h1></body></html>");
webView.Navigate("https://github.com/xiaobai-Lethe/MacUI.Sharp");
webView.GoBack();

// 异步执行脚本与双向消息通信
string? titleJson = await webView.ExecuteScriptAsync("document.title");
webView.PostWebMessageAsString("{\"action\":\"refreshTheme\"}");
```

---

## 延伸阅读

- [专业开发控件、多语言与实验性 Genie 效果指南](./pro-controls-and-genie.md) — 9 个开发与工作台控件详解、Genie Effect 与 `MacLocalization`
- [主题系统与 Liquid Glass 指南](./theming-and-liquid-glass.md) — OKLCH 配色计算、8 种系统强调色、多语言与 `SquirclePathCache`
- [统一快捷封装指南](./unified-helpers.md) — `MacApp`、`MacConfig`、`MacMessage`、`MacNotification`、`MacModal` 与 `MacDispatcher`
- [自定义控件开发指南](../development/custom-controls.md) — 继承 `MacElement` 编写自定义控件
- [常见问题与排错手册](../help/faq-and-troubleshooting.md) — 性能调优、弹出层排错与 `.NET 4.8` 部署清单
