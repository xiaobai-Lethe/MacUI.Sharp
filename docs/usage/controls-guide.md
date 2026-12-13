# 125+ 全套组件百科指南 (Controls Encyclopedia)

本文档是 **MacUI.Sharp** 的完整组件百科全书，系统收录全部 **13 大类、125 个具体 `MacElement` UI 控件与布局容器**（外加原生跨平台系统托盘控制器 `MacTrayIcon`），以及 **15 大核心基础设施引擎** 的精确类名、命名空间、关键属性/事件与可直接复制运行的 C# 实战配方。

所有控件均原生遵循 Apple HIG 规范，支持：
- **流式链式扩展（`MacFluentExtensions`）**：`.WithWidth(...)`、`.WithSize(...)`、`.WithMargin(...)`、`.WithPadding(...)`、`.WithTheme(...)`、`.WithOpacity(...)`、`.WithCursor(...)`；
- **全套苹果尺寸、双代际外观与多语言**：`ControlSize`（`Mini` / `Small` / `Regular` / `Large`）、浅色/深色主题、Classic（macOS Sequoia）与 Liquid Glass（macOS 26 Tahoe）热切换，以及内置 `MacLocalization` 实时中/英切换；
- **严格 5-TFM 跨平台一致行为**：所有示例代码均严格兼容 `.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`（Windows & Linux）。

---

## 全量组件分类速查索引

| 章节 | 分类 | 包含组件清单（共 125 个 UI 元素 + `MacTrayIcon` + 15 大核心引擎） |
| :---: | :--- | :--- |
| **第 1 章** | [窗口骨架与展示表面](#1-窗口骨架与展示表面) | `MacWindowRoot`, `MacTitleBar`, `MacTrafficLights`, `MacToolbar`, `MacSidebar`, `MacCard`, `MacGlassPanel`, `MacBorder`, `MacGroupBox`, `MacDivider`, `MacExpander`, `MacImage`, `MacImagePreview`, `MacWatermark` |
| **第 2 章** | [布局与双向滚动容器](#2-布局与双向滚动容器) | `MacStackPanel`, `MacGrid`, `MacDockPanel`, `MacWrapPanel`, `MacUniformGrid`, `MacViewbox`, `MacResizablePane`, `MacScrollViewer`（双向平滑）, `MacScrollBar`（垂直/水平） |
| **第 3 章** | [核心引擎与响应式绑定](#3-核心引擎与响应式绑定) | `MacObservableProperty<T>`, `MacObservableList<T>`, `IMacCommand` / `MacRelayCommand`, `MacValidator<T>`, `MacPopupLayer` / `PopupPositioner`, `MacVirtualizingViewport`, `MacSelectionModel`, `IMacClipboard` / `InMemoryClipboard`, `MacTextSelection` / `MacUndoRedoStack<T>`, `MacImageSource`, `SpringAnimation` / `MacSprings`, `OklchColorMath` / `MacTheme`, `MacFluentExtensions`, `MacLocalization`, `IMacTextMeasurer` / `MacGenieMeshCalculator` |
| **第 4 章** | [按钮家族](#4-按钮家族) | `MacPushButton`, `MacIconButton`, `MacToggleButton`, `MacToggleButtonGroup`, `MacSplitButton`, `MacDropDownButton`, `MacRepeatButton`, `MacHyperlinkButton`, `MacFloatButton`, `MacBackButton`, `MacHelpButton`, `MacDisclosureButton`, `MacStepper` |
| **第 5 章** | [菜单、Spotlight 与浮层](#5-菜单spotlight-与浮层) | `MacMenuBar`, `MacContextMenu`, `MacCommandPalette`, `MacPopover`, `MacPopup`, `MacTooltip`, `MacAlertDialog`, `MacSheet`, `MacDrawer`, `MacToastManager`, `MacNotificationCenter`, `MacTourOverlay` |
| **第 6 章** | [选择器、开关与穿梭框](#6-选择器开关与穿梭框) | `MacSwitch`, `MacCheckBox`, `MacRadioButton`, `MacSegmentedControl`, `MacPopUpButton`, `MacComboBox`, `MacEditableComboBox`, `MacAutoCompleteBox`, `MacMultiSelect`, `MacTagInput`, `MacCheckBoxList`, `MacTransfer` |
| **第 7 章** | [文本与富表单输入](#7-文本与富表单输入) | `MacLabel`, `MacTextField`, `MacSearchField`, `MacTextArea`, `MacNumericUpDown`, `MacOtpInput`, `MacFileUploadDragger`, `MacSearchHighlightText`, `MacSelectableText` |
| **第 8 章** | [日期、时间与色彩选择器](#8-日期时间与色彩选择器) | `MacCalendar`, `MacDatePicker`, `MacDateRangePicker`, `MacTimePicker`, `MacColorWell`, `MacColorPicker`, `MacColorView` |
| **第 9 章** | [反馈、徽章、进度与指示器](#9-反馈徽章进度与指示器) | `MacAlertBanner`, `MacBadge`, `MacTag`, `MacAvatar`, `MacAvatarGroup`, `MacSkeleton`, `MacEmptyState`, `MacResultView`, `MacProgressBar`, `MacProgressRing`, `MacCapacityIndicator`, `MacSlider`, `MacRangeSlider`, `MacRatingIndicator`, `MacRelevanceIndicator`, `MacBatteryIndicator`, `MacSignalIndicator` |
| **第 10 章** | [导航、折叠与展示/Markdown](#10-导航折叠与展示markdown) | `MacTabView`, `MacListView`, `MacBreadcrumb`, `MacPagination`, `MacSteps`, `MacPageHeader`, `MacCollapse`, `MacDescriptions`, `MacStatistic`, `MacTimeline`, `MacCarousel`, `MacPipsPager`, `MacMarkdownView` |
| **第 11 章** | [企业级表格、树与原生图表](#11-企业级表格树与原生图表) | `MacDataGrid`, `MacTableView`, `MacTreeView`, `MacTreeDataGrid`, `MacTreeSelect`, `MacVirtualListView`, `MacChart` |
| **第 12 章** | [专业工作区、Finder 与 iMessage](#12-专业工作区finder-与-imessage) | `MacDockWorkspace`, `MacFileDialogView`, `MacChatView` |
| **第 13 章** | [专业开发、多栏工作台与系统托盘](#13-专业开发多栏工作台与系统托盘) | `MacCascader`, `MacColumnView`, `MacSplitView`, `MacKeyRecorder`, `MacStatusBar`, `MacCodeEditor`, `MacPropertyGrid`, `MacSvgIcon`, `MacTrayIcon` |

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
            Content = new MacLabel("支持 Classic 与 Liquid Glass 双代际热切换。")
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

所有布局容器均位于 `MacUI.Sharp.Layout`（`MacScrollBar` 位于 `MacUI.Sharp.Controls`），严格遵循 `Measure` → `Arrange` 两阶段保留式脏标志布局协议（三栏弹簧工作台 `MacSplitView` 另见[第 13 章](#13-专业开发多栏工作台与系统托盘)）。

### 2.1 组件参考表（9 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 布局语义 |
| :--- | :--- | :--- | :--- |
| **`MacStackPanel`** | `Orientation`, `Spacing`, `HorizontalContentAlignment` | `Add(el)`, `AddRange(...)` | 垂直或水平线性堆叠容器 |
| **`MacGrid`** | `Columns` (`List<MacGridLength>`), `Rows`, `ColumnSpacing`, `RowSpacing` | `Add(el, row, col, rowSpan, colSpan)` | 支持 `Auto`、`Pixels(px)` 与 `Star(weight)` 权重分配的二维网格 |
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

---

## 3. 核心引擎与响应式绑定

本章节汇总支撑全部 125 个控件运转的 **15 大核心基础设施引擎**。完整专题教程请参阅 [数据绑定、校验、弹出层与虚拟化指南](./data-binding-and-popups.md)、[主题系统与 Liquid Glass 指南](./theming-and-liquid-glass.md) 与 [专业开发控件、多语言与实验性 Genie 效果指南](./pro-controls-and-genie.md)。

### 3.1 引擎参考表（15 模块）

| 引擎 / 核心类型 | 命名空间 | 关键 API | 核心能力 |
| :--- | :--- | :--- | :--- |
| **`MacObservableProperty<T>`** | `MacUI.Sharp.Binding` | `Value`, `ValueChanged`, `Subscribe(...)`, `BindTwoWay(...)`, `Select(...)`, `Combine(...)`, `Detach()` | 响应式属性、防死循环双向绑定与派生计算 |
| **`MacObservableList<T>`** | `MacUI.Sharp.Binding` | `AddRange(...)`, `Move(...)`, `Replace(...)`, `RemoveAll(...)`, `Reset(...)`, `CollectionChanged`, `Changed` | 支持批量通知的可观察列表（`INotifyCollectionChanged`） |
| **`IMacCommand` / `MacRelayCommand` / `MacRelayCommand<T>`** | `MacUI.Sharp.Binding` | `CanExecute(...)`, `Execute(...)`, `NotifyCanExecuteChanged()` | 扩展自 `ICommand` 的强类型 MVVM 命令 |
| **`MacValidator<T>` / `MacValidationRules`** | `MacUI.Sharp.Binding` | `AddRule(...)`, `Validate(...)`, `ValidateAll(...)`, `Required` / `Email` / `Range` / `Pattern` | 声明式分级表单校验（产出 `MacValidationResult`） |
| **`MacPopupLayer` & `PopupPositioner`** | `MacUI.Sharp.Overlay` | `Open(...)`, `Close(...)`, `CloseTop()`, `CloseAll()`, `RepositionAll()`, `CalculateBounds(...)` | 全视口 Z-Order 弹出层堆栈、边缘自动翻转与轻关闭 |
| **`MacVirtualizingViewport`** | `MacUI.Sharp.Data` | `ComputeFixedHeightRange(...)`, `ComputeVariableHeightRangeFromPrefixSums(...)`, `ComputeIndexAtOffset(...)` | 零分配 O(1) / O(log n) 十万行级虚拟化切片引擎 |
| **`MacSelectionModel`** | `MacUI.Sharp.Data` | `SelectionMode` (`Single` / `Multiple`), `Select(...)`, `Toggle(...)`, `SelectRange(...)`, `SelectedIndices` | 表格/虚拟列表通用单选、多选与 Shift 区间选择引擎 |
| **`IMacClipboard` / `InMemoryClipboard`** | `MacUI.Sharp.Abstractions` | `SetText(...)`, `GetText()`, `ContainsText()`, `Clear()` | 跨平台剪贴板抽象（桌面端直连 Win32/X11，测试端内存兜底） |
| **`MacTextSelection` & `MacUndoRedoStack<T>`** | `MacUI.Sharp.Text` | `Anchor`, `Caret`, `Start`, `End`, `Push(...)`, `Undo()`, `Redo()`, `CanUndo`, `CanRedo` | 统一文本选区运算与百步撤销/重做历史栈 |
| **`MacImageSource`** | `MacUI.Sharp.Primitives` | `FromFile(...)`, `FromBytes(...)`, `FromBgraPixels(...)`, `CreateGradientBitmap(...)`, `CacheId` | 不可变图像容器，与 `SkiaImageCache` (LRU) 协同解码 |
| **`SpringAnimation` / `MacSprings` / `EasingCurves`** | `MacUI.Sharp.Animation` | `Snappy`, `Smooth`, `Bouncy`, `Gentle`, `SetTarget(...)`, `Step(dt)`, `ReverseProgress(...)` | 120Hz RK4 子步积分弹簧物理与可中断缓动函数 |
| **`MacTheme` / `OklchColorMath` / `MacTypography`** | `MacUI.Sharp.Theme` & `Design` | `MacTheme.Create(...)`, `WithMode(...)`, `WithStyle(...)`, `WithAccent(...)`, `FromSrgb(...)`, `ToSrgb(...)` | Classic / Liquid Glass 双代际主题与 OKLCH 感知调色 |
| **`MacFluentExtensions`** | `MacUI.Sharp.Core` | `WithSize`, `WithWidth`, `WithHeight`, `WithMargin`, `WithPadding`, `WithTheme`, `WithCursor`, `WithClipToBounds` | 纯 C# 零 XAML 的链式声明式构建扩展 |
| **`MacLocalization`** | `MacUI.Sharp.Localization` | `Current`, `CurrentLanguage`, `ToggleChineseEnglish()`, `RegisterDictionary(...)`, `Get(...)`, `Format(...)`, `Pick(...)`, `LanguageChanged` | 跨 5-TFM 实时多语言国际化引擎，覆盖全部内置日历/弹窗/图表/表格/文件对话框 |
| **`IMacTextMeasurer` & `MacGenieMeshCalculator`** | `MacUI.Sharp.Abstractions` | `MeasureSingleLineWidth`, `HitTestCaretIndex`, `Measure`, `BuildTriangleMesh`, `MacWindowTransitionOptions` | 真字体 `SKFont` 精确测量（`SkiaTextMeasurer`）与 macOS 神奇最小化 S 曲线网格求解 |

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

---

## 4. 按钮家族

MacUI.Sharp 提供 **13 种精细分工的苹果原生按钮与微调控件**（全部位于 `MacUI.Sharp.Controls`），统一支持 `ControlSize`、3pt 焦点环与空格/回车键盘触发。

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

### 5.1 组件参考表（12 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 交互与视觉特征 |
| :--- | :--- | :--- | :--- |
| **`MacMenuBar`** | `Items` (`MacMenuBarItem`), `PopupLayer`, `ActiveMenuIndex` | `ItemInvoked`, `ActiveMenuChanged`, `AddMenu(...)`, `OpenMenu(idx)`, `CloseActiveMenu()` | 28 DIP 顶部菜单栏，展开后支持悬停相邻标题无缝切换 |
| **`MacContextMenu`** | `Items` (`MacMenuItem`) | `ItemInvoked`, `AddItem(...)`, `AddSeparator()`, `Show(layer, pt)`, `ShowFor(ctrl, pt)` | 毛玻璃右键菜单，支持任意深度级联子菜单、勾选、快捷键与危险红项 |
| **`MacCommandPalette`** | `Placeholder`, `EmptyStateText`, `MaxVisibleResults`, `ShowFooterHints` | `ItemExecuted`, `DismissRequested`, `Open(layer)`, `Close()` | Spotlight `⌘K` 命令面板，内置 6 级模糊匹配打分排序引擎 |
| **`MacPopover`** | `Title`, `Subtitle`, `Content`, `Placement`, `ShowArrow`, `ArrowSize`, `ResolvedPlacement` | `Opened`, `Closed`, `Open(anchor)`, `Close()` | 带方向箭头（Beak）的 `NSPopover` 毛玻璃气泡，边缘碰撞自动翻转箭头 |
| **`MacPopup`** | `Content`, `Placement`, `Offset`, `LightDismiss`, `CloseOnEscape` | `Opened`, `Closed`, `Open(anchor)`, `Close()` | 无箭头通用毛玻璃轻量浮层容器 |
| **`MacTooltip`** | `Text`, `Shortcut` | — | 毛玻璃悬停提示胶囊，右侧支持快捷键显示（如 `⌘K`） |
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

### 7.1 组件参考表（9 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 特性说明 |
| :--- | :--- | :--- | :--- |
| **`MacLabel`** | `Text`, `Role` (`MacTypographyRole`), `IsSecondary`, `IsTertiary`, `WordWrap`, `TextAlignment` | — | 遵循 11 级苹果排版规范与语义色彩的只读文本标签 |
| **`MacTextField`** | `Text`, `Placeholder`, `IsPassword`, `MaxLength`, `Validation`, `CanUndo`, `CanRedo` | `TextChanged`, `Submitted` | 单行内凹输入框，支持拖选、剪贴板、撤销重做与表单校验错误态 |
| **`MacSearchField`** | 继承自 `MacTextField` | `TextChanged`, `Submitted` | 左侧放大镜 + 非空自动显示圆形清除按钮，Liquid Glass 自动胶囊圆角 |
| **`MacTextArea`** | `Text`, `Placeholder`, `ShowLineNumbers`, `WordWrap`, `FontSize`, `IsReadOnly`, `LineCount`, `CanUndo` | `TextChanged` | 多行编辑器，支持 Xcode 风格行号槽、软换行、滚轮滚动与全套快捷键 |
| **`MacNumericUpDown`** | `Value`, `Minimum`, `Maximum`, `Step`, `DecimalPlaces`, `Prefix`, `Suffix` | `ValueChanged` | 内嵌 `MacStepper` 的数值步进输入框，支持前后缀与小数精度格式化 |
| **`MacOtpInput`** | `Length`, `Code`, `DigitsOnly`, `IsMasked` | `CodeChanged`, `Completed` | Apple ID 2FA 风格分格验证码（自动 3-3 分组、自动跳格与整码粘贴） |
| **`MacFileUploadDragger`** | `Title`, `Subtitle`, `AcceptedExtensions`, `Files` | `BrowseClicked`, `FilesChanged`, `AddFiles(...)`, `RemoveFile(...)` | 虚线毛玻璃拖拽文件上传区，下方自动呈现可关闭文件胶囊 |
| **`MacSearchHighlightText`** | `Text`, `HighlightQuery`, `MatchCount` | — | macOS 查找黄色高亮文本（Light `#FFE500` / Dark `#D4A100`） |
| **`MacSelectableText`** | `Text` | — | 支持鼠标拖选、`Ctrl/⌘+A` 与 `Ctrl/⌘+C` 拷贝的只读文本展示控件 |

### 7.2 实战代码配方

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Theme;

var title = new MacLabel("账号与安全配置", MacTypographyRole.Title2);

var emailField = new MacTextField("name@example.com")
{
    Validation = MacValidationResult.Error("请输入合法邮箱地址")
}.WithWidth(260f);

var codeEditor = new MacTextArea("在此输入多行代码或备忘录…")
{
    ShowLineNumbers = true,
    WordWrap = true,
    Text = "// 支持 Ctrl/⌘+C/X/V、Ctrl/⌘+Z/Y 与软换行\nConsole.WriteLine(\"MacUI.Sharp\");"
}.WithSize(420f, 140f);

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

---

## 8. 日期、时间与色彩选择器

深度用法与自定义禁用规则请参阅 [选择器、导航折叠与数据展示指南](pickers-and-display.md)（均位于 `MacUI.Sharp.Controls`）。

### 8.1 组件参考表（7 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 视觉与算法亮点 |
| :--- | :--- | :--- | :--- |
| **`MacCalendar`** | `SelectedDate`, `DisplayMonth`, `ViewMode` (`Month/Year/Decade`), `FirstDayOfWeek`, `MinDate`, `MaxDate`, `IsDateDisabled`, `EnableRangeSelection` | `SelectedDateChanged`, `DisplayMonthChanged`, `RangeChanged`, `GoToToday()`, `SelectDate(...)` | 三级钻取日历，闰年精确计算与双点连续强调色区间胶囊 |
| **`MacDatePicker`** | `SelectedDate`, `Style` (`TextualStepper / Graphical / Combined`), `DateFormat`, `MinDate`, `MaxDate`, `ActiveSegment` | `SelectedDateChanged`, `CalendarOpenChanged`, `IncrementActiveSegment()`, `OpenCalendar()`, `CloseCalendar()` | 对标 `NSDatePicker`，跨短月/闰年安全日期钳制 + 毛玻璃日历浮层 |
| **`MacDateRangePicker`** | `StartDate`, `EndDate`, `PlaceholderStart`, `PlaceholderEnd`, `DateFormat`, `FirstDayOfWeek` | `RangeChanged`, `SetRange(start, end)`, `OpenDropDown()`, `Clear()` | 双日期胶囊 + 左右联动双月毛玻璃浮层与天数统计底栏 |
| **`MacTimePicker`** | `SelectedTime`, `Style` (`TextualStepper / GraphicalClock / Combined`), `Use24HourFormat`, `ShowSeconds`, `ActiveSegment` | `SelectedTimeChanged`, `SetTime(h, m, s)`, `IncrementActiveSegment()`, `OpenClock()` | 分段步进 + 60 刻度可拖拽拟物模拟表盘（外圈分针跨 12 点自动进位小时） |
| **`MacColorWell`** | `Color`, `ShowAlphaCheckerboard`, `ShowHexLabel`, `ShowAlphaSlider`, `ShowOklchReadout`, `ShowApplePresets` | `ColorChanged`, `OpenPicker()` | 对标 `NSColorWell`，点击自动弹出双向同步的毛玻璃取色面板 |
| **`MacColorPicker`** | `Color`, `Hue`, `Saturation`, `Brightness`, `ShowAlphaSlider`, `ShowOklchReadout`, `ShowApplePresets` | `ColorChanged`, `SetFromHex(...)`, `SetHsv(...)` | 2D 光谱准星 + 彩虹色相 + 透明度滑块 + 实时 **OKLCH** 读数 + Apple 11 色板 |
| **`MacColorView`** | 继承自 `MacColorPicker`（SwiftUI / Avalonia 风格内嵌别名） | 与 `MacColorPicker` 完全一致（配套 `MacColorSpaceMath.RgbToHsv` / `HsvToRgb`） | 适合直接嵌入检查器与主题编辑器侧栏 |

### 8.2 实战代码配方

```csharp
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
    message: "MacUI.Sharp 1.0 支持 Liquid Glass 与 10 万行虚拟表格。",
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

### 10.1 组件参考表（13 个）

| 类名 | 关键属性 | 关键事件 / 方法 | 适用场景 |
| :--- | :--- | :--- | :--- |
| **`MacTabView`** | `SelectedIndex`, `Tabs` (`MacTabItem`) | `SelectedTabChanged`, `AddTab(id, title, content)` | 分段式苹果标签页容器 |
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
| **`MacMarkdownView`** | `Markdown`, `MaxScrollOffsetY`（配套零依赖 `MacMarkdownParser.Parse(...)`） | `LinkClicked`, `ScrollTo(y)` | 零外部依赖原生 GFM Markdown 渲染视图（标题、代码块、引用、列表与表格） |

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

var md = new MacMarkdownView("# MacUI.Sharp\n\n支持 **Liquid Glass**、`net48` 与 [GFM 表格](https://github.com/MacUI-Sharp/MacUI.Sharp)。");
md.LinkClicked += url => Console.WriteLine($"点击 Markdown 链接: {url}");
```

---

## 11. 企业级表格、树与原生图表

深度架构图、虚拟化原理与十万行完整示例请参阅 [企业级数据网格、层级树、图表与工作区指南](enterprise-data-and-charts.md)（均位于 `MacUI.Sharp.Controls`）。

### 11.1 组件参考表（7 大套件）

| 类名 | 关键属性 | 关键事件 / 方法 | 企业级核心能力 |
| :--- | :--- | :--- | :--- |
| **`MacDataGrid`** | `HeaderHeight`, `RowHeight`, `ShowSummaryRow`, `AlternatingRows`, `ShowGridLines`, `Selection` (`MacSelectionModel`), `LastRenderedRowCount`, `EditingText` | `SortChanged`, `CellEdited`, `SelectionChanged`, `AddColumn(...)`, `SetItems(...)`, `SortBy(...)`, `SetFilter(...)`, `ScrollToRow(...)`, `BeginEdit(...)`, `CommitEdit()` | **100,000+ 行 O(visible) 虚拟化数据网格**，支持列宽拖拽、三态排序、自定义过滤、行内编辑与固定汇总行 |
| **`MacTableView`** | 继承自 `MacDataGrid`（默认 Finder 斑马纹 + 28px 紧凑行高） | `AddColumn(...)`, `AddRow(params (string, string)[])` | 面向动态键值记录的流式构表快捷封装 |
| **`MacTreeView`** | `ShowCheckBoxes`, `CascadeCheckState`, `ShowIndentGuides`, `RowHeight`, `IndentWidth`, `VisibleRows` | `SelectionChanged`, `NodeCheckChanged`, `NodeActivated`, `AddRoot(...)`, `Expand(...)`, `SetChecked(...)`, `GetCheckedNodes()` | Finder/Xcode 层级树，内置扁平化虚拟渲染、旋转展开箭头与三态级联复选 |
| **`MacTreeDataGrid`** | `HeaderHeight`, `RowHeight`, `AlternatingRows`, `ShowIndentGuides`, `ShowColumnDividers` | `AddColumn(...)`, `AddRoot(...)`, `Expand(...)` | 粘性表头多列层级树表格（读取 `MacTreeNode.ColumnValues`） |
| **`MacTreeSelect`** | `ShowSearch`, `ShowFullPath`, `PathSeparator`, `AllowClear`, `MaxDropDownHeight` | `SelectionChanged`, `AddRoot(...)`, `OpenDropDown()`, `CloseDropDown()` | 毛玻璃可搜索下拉层级树选择器（搜索自动保留祖先链路） |
| **`MacVirtualListView`** | `ItemCount`, `ItemHeight`, `AlternatingRows`, `TextProvider`, `SubtitleProvider`, `Selection` | `ItemActivated`, `ScrollToIndex(idx)` | 百万级纯虚拟列表，常数内存占用 + O(visible) 零分配绘制 |
| **`MacChart`** | `Title`, `Subtitle`, `ChartType` (`Line / Area / Bar / StackedBar / Pie / Donut`), `ShowLegend`, `ShowGridLines`, `ShowTooltipOnHover`, `DonutInnerRatio` | `HoverChanged`, `PointClicked`, `AddSeries(...)`, `ToggleSeriesVisibility(idx)`（配套 `MacChartScaleMath.ComputeNiceScale`） | 零依赖六合一原生矢量图表引擎，内置 Catmull-Rom 曲线、Heckbert 友好刻度、图例开关与毛玻璃十字线 Tooltip |

### 11.2 实战代码配方

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Data;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

// 1. Finder 风格快速表（百万级自定义模型请使用 MacDataGrid）
var table = new MacTableView()
    .AddColumn("Name", "组件名称", width: 200f, isEditable: true)
    .AddColumn("Complexity", "渲染复杂度", width: 130f)
    .AddColumn("Capacity", "建议容量", width: 120f, MacTextAlignment.End)
    .AddRow(("Name", "MacDataGrid"), ("Complexity", "O(visible)"), ("Capacity", "100,000+ 行"))
    .AddRow(("Name", "MacVirtualListView"), ("Complexity", "O(visible)"), ("Capacity", "1,000,000+ 项"));

// 2. 三态级联层级树
var rootNode = new MacTreeNode("repo", "MacUI.Sharp", MacIconGlyph.Folder);
var srcNode = rootNode.AddChild("src", "src", MacIconGlyph.Folder);
srcNode.AddChild("grid", "MacDataGrid.cs", MacIconGlyph.Layers);
srcNode.AddChild("chart", "MacChart.cs", MacIconGlyph.Sparkles);

var tree = new MacTreeView { ShowCheckBoxes = true, CascadeCheckState = true, ShowIndentGuides = true };
tree.AddRoot(rootNode);
tree.Expand(rootNode);
tree.Expand(srcNode);

// 3. 原生六合一图表（Area / Line / Bar / StackedBar / Pie / Donut 一键切换）
var chart = new MacChart("渲染帧耗时 (ms)", "60 FPS 预算 = 16.6ms", MacChartType.Area)
{
    ShowLegend = true,
    ShowTooltipOnHover = true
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

完整代码与自定义文件系统适配器请参阅 [企业级数据网格、层级树、图表与工作区指南 §8–10](enterprise-data-and-charts.md#8-xcode-风格四区可停靠工作区macdockworkspace)（均位于 `MacUI.Sharp.Controls`）。

### 12.1 组件参考表（3 大专业视图）

| 类名 | 关键属性 | 关键事件 / 方法 | 还原标杆 |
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
        "m1", "产品设计师", "Liquid Glass 的顶部折射高光效果非常惊艳！",
        DateTime.Now.AddMinutes(-1), isOutgoing: false,
        avatarColor: MacSystemColors.SystemPurple.Light, reactionEmoji: "❤️"))
    .AddMessage(new MacChatMessage(
        "m2", "我", "已在 Windows 与 Linux 全部 5 个 TFM 验证通过。",
        DateTime.Now, isOutgoing: true, status: MacChatMessageStatus.Read));
chat.MessageSent += msg => Console.WriteLine($"发送消息: {msg}");
```

---

## 13. 专业开发、多栏工作台与系统托盘

本章节收录全新扩展的 **8 大高阶 `MacElement` 专业控件** 与 **原生跨平台系统托盘控制器 `MacTrayIcon`**。更详尽的专题配置、实验性 macOS 神奇最小化效果（Genie Effect）与多语言指南，请参阅 [专业开发控件、多语言与实验性 Genie 效果指南](./pro-controls-and-genie.md)。

### 13.1 组件参考表（9 大高阶新增组件）

| 类名 | 命名空间 | 关键属性 | 关键事件 / 方法 | 还原标杆与核心能力 |
| :--- | :--- | :--- | :--- | :--- |
| **`MacCascader`** | `MacUI.Sharp.Controls` | `Options` (`MacCascaderNode`), `SelectedPath`, `SelectedValuePath`, `DisplayText`, `Separator`, `AllowClear`, `IsSearchable`, `ExpandOnHover`, `ChangeOnSelect`, `ColumnWidth` | `SelectionChanged`, `PopupOpened`, `PopupClosed`, `AddOption(...)`, `SelectByValues(...)`, `ClearSelection()`, `OpenPopup()` | 2..N 栏并排毛玻璃多级联选择器，支持实时搜索过滤、悬停展开与面包屑回显 |
| **`MacColumnView`** | `MacUI.Sharp.Controls` | `RootItems` (`MacColumnItem`), `ColumnWidth`, `PreviewColumnWidth`, `RowHeight`, `ShowPreviewColumn`, `HorizontalScrollOffset`, `SelectedPath`, `SelectedItem` | `SelectionChanged`, `ItemActivated`, `AddRootItem(...)`, `SelectPath(...)`, `SelectByIds(...)` | **macOS Finder Miller 多栏浏览器（`NSBrowser`）**，含右侧叶节点元信息预览检查栏与方向键穿梭 |
| **`MacSplitView`** | `MacUI.Sharp.Layout` | `Orientation`, `LeadingPane`, `MiddlePane`, `TrailingPane`, `LeadingWidth`, `MinLeadingWidth`, `MaxLeadingWidth`, `MiddleWidth`, `IsLeadingCollapsed`, `IsMiddleCollapsed`, `AnimateCollapse` | `PaneSizesChanged`, `CollapsedStateChanged`, `ToggleLeading()`, `ToggleMiddle()`, `SetLeadingCollapsed(...)`, `SetMiddleCollapsed(...)` | **Apple `NSSplitViewController` 三栏工作台**，支持双拖拽分割线与 RK4 弹簧平滑折叠展开 |
| **`MacKeyRecorder`** | `MacUI.Sharp.Controls` | `Gesture` (`MacKeyGesture`), `UseMacSymbols`, `RequireModifier`, `IsRecording`, `AllowClear`, `ControlSize`, `Placeholder`, `RecordingPrompt` | `GestureChanged`, `RecordingChanged`, `StartRecording()`, `StopRecording()`, `ClearGesture()` | **macOS 系统设置快捷键录制胶囊**，立体苹果键帽渲染（`⌘⇧K` / `Ctrl+Shift+K`）、脉冲焦点环与一键清除 |
| **`MacStatusBar`** | `MacUI.Sharp.Controls` | `Items` (`MacStatusBarItem`), `LeftSlot`, `CenterSlot`, `RightSlot`, `ShowZoomControl`, `MinZoomPercent`, `MaxZoomPercent`, `ZoomPercent`, `IsBusy`, `ActivityText` | `ItemClicked`, `ZoomChanged`, `AddLeftItem(...)`, `AddCenterItem(...)`, `AddRightItem(...)`, `UpdateItemText(...)` | **Xcode / Finder 底部三区状态栏**，支持语义状态点、自定义控件插槽、缩放滑块与忙碌微转环 |
| **`MacCodeEditor`** | `MacUI.Sharp.Controls` | `Text`, `Language` (`PlainText / CSharp / Json / Xml / Markdown / Sql`), `ShowLineNumbers`, `HighlightCurrentLine`, `HighlightMatchingBrackets`, `IsReadOnly`, `TabSize`, `HighlightQuery`, `HighlightMatchCount`, `FontSize`, `CaretLine`, `CaretColumn`, `LineCount` | `TextChanged`, `CaretMoved`, `SetCaretPosition(line, col)`, `TryFindMatchingBracket(...)` | **Xcode 多语言代码编辑器**，内置 `MacCodeSyntaxTokenizer` 6 语言高亮、括号匹配、琥珀色搜索高亮与万行虚拟化 |
| **`MacPropertyGrid`** | `MacUI.Sharp.Controls` | `Items` (`MacPropertyItem` — 7 种 `MacPropertyKind`), `ShowSearchBox`, `ShowDescriptionFooter`, `LabelColumnRatio`, `SearchQuery`, `SelectedProperty`, `ColorPalette` | `PropertyValueChanged`, `SelectedPropertyChanged`, `ColorEditRequested`, `AddItem(...)`, `SetPropertyValue(...)`, `ToggleCategory(...)`, `SetCategoryCollapsed(...)` | **Xcode Inspector 属性检查器**，含 `Text / Number / Toggle / Choice / Color / Slider / ReadOnly` 7 种行内编辑器与分类折叠 |
| **`MacSvgIcon`** | `MacUI.Sharp.Controls` | `PathData`, `PresetName`, `ViewBoxSize`, `IconSize`, `UseStrokeMode`, `StrokeColor`, `FillColor`, `StrokeWidth`, `GradientBrush`, `RotationDegrees`, `ParsedPath` | `MacSvgPathParser.Parse(d)`, `MacSvgPresets.TryGet(...)`（26 套 24×24 SF 风格预设） | 纯 C# W3C SVG `d` 路径解析器（含椭圆弧转贝塞尔）与无损 Retina 矢量图标控件 |
| **`MacTrayIcon`** | `MacUI.Sharp.Abstractions` | `Tooltip`, `MenuItems` (`MacTrayMenuItem`), `IsVisible`, `IsNativeSupported` | `Clicked`, `DoubleClicked`, `NotificationSent`, `AddMenuItem(...)`, `AddSeparator()`, `Show()`, `Hide()`, `ShowNotification(title, msg)`, `TriggerMenuItem(idx)` | 跨平台原生系统托盘控制器（Win32 `Shell_NotifyIconW` + 气泡通知 / Linux `notify-send` / 无头测试兜底） |

### 13.2 实战代码配方

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

// 1. Xcode 多语言代码编辑器 + 快捷键录制器
var codeEditor = new MacCodeEditor
{
    Height = 220f,
    Language = MacCodeLanguage.CSharp,
    ShowLineNumbers = true,
    HighlightMatchingBrackets = true,
    HighlightQuery = "MacUI",
    Text = "using MacUI.Sharp.Controls;\nvar icon = new MacSvgIcon(nameof(MacSvgPresets.Sparkles), 32f);"
};

var keyRecorder = new MacKeyRecorder(
    new MacKeyGesture(MacKey.K, MacKeyModifiers.Meta | MacKeyModifiers.Shift))
{
    RequireModifier = true,
    UseMacSymbols = true
};

// 2. 属性检查器 + 原生 SVG 矢量图标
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

// 3. 多级联选择器 + Finder 多栏浏览器
var cascader = new MacCascader("选择区域...") { IsSearchable = true, ExpandOnHover = true }
    .AddOption(new MacCascaderNode("cn", "中国")
        .AddChild(new MacCascaderNode("sh", "上海").AddChild("pudong", "浦东新区")));

var columns = new MacColumnView { Height = 220f, ShowPreviewColumn = true }
    .AddRootItem(new MacColumnItem("src", "src", isFolder: true)
        .AddChild(new MacColumnItem("main", "Program.cs", "C# Source", MacIconGlyph.Sparkles)
            .WithMetadata("大小", "18 KB")));

// 4. 三栏弹簧工作台 + Xcode 底部三区状态栏 + 原生系统托盘
var split = new MacSplitView(MacOrientation.Horizontal)
{
    LeadingWidth = 180f,
    MiddleWidth = 220f,
    LeadingPane = columns,
    MiddlePane = propGrid,
    TrailingPane = codeEditor
};

var statusBar = new MacStatusBar { ShowZoomControl = true, ZoomPercent = 100 }
    .AddLeftItem("branch", "main", MacIconGlyph.Layers, statusDotColor: MacColor.FromHex("#34C759"))
    .AddCenterItem("count", "125 控件已加载")
    .AddRightItem("enc", "UTF-8");

using var tray = new MacTrayIcon() { Tooltip = "MacUI.Sharp Studio" }
    .AddMenuItem("显示主窗口", () => Console.WriteLine("Restore"))
    .AddSeparator()
    .AddMenuItem("退出", () => Console.WriteLine("Exit"));
tray.Show();
tray.ShowNotification("就绪", "MacUI.Sharp 工作台已启动");
```

---

## 延伸阅读

- [专业开发控件、多语言与实验性 Genie 效果指南](./pro-controls-and-genie.md) — 9 大高阶控件深度配方、Genie Effect 与 `MacLocalization`
- [主题系统与 Liquid Glass 指南](./theming-and-liquid-glass.md) — OKLCH 色彩数学、8 种系统强调色、多语言与 `SquirclePathCache`
- [框架迁移指南](./migration-guide.md) — 从 AntdUI、Avalonia UI、Flutter `macos_ui` 或传统 WinForms 迁移对照表
- [自定义控件开发指南](../development/custom-controls.md) — 继承 `MacElement` 构建专属 macOS 质感控件
- [常见问题与排错手册](../help/faq-and-troubleshooting.md) — 性能调优、弹出层排错与 `.NET 4.8` 部署清单
