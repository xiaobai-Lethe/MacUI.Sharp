# 选择器、导航折叠与数据展示控件指南

本文档详细介绍 **MacUI.Sharp（V0.6-RC4）** 的完整日期/时间/色彩选择器家族、导航与分组折叠控件，以及系统信息、KPI 统计、时间轴、轮播、原生 Markdown、多样式富文本、矢量画布、异步与流式媒体图像、SVG 图标套件及离屏多格式导出组件的用法。涵盖 `MacCalendar`、`MacDatePicker`、`MacDateRangePicker`、`MacTimePicker`、`MacColorWell`、`MacColorPicker` / `MacColorView`、`MacBreadcrumb`、`MacPagination`、`MacSteps`、`MacPageHeader`、`MacCollapse`、`MacDescriptions`、`MacStatistic`、`MacTimeline`、`MacCarousel`、`MacPipsPager`、`MacMarkdownView`、`MacRichTextBlock` / `MacFormattedText`、`MacDrawingSurface` / `IMacVectorCanvas`、`MacImage`、`MacSvgIcon` / `MacIconButton` / `MacSvgDocument` 以及 `SkiaSnapshotExporter`。

所有控件均遵循 Apple macOS Sequoia & Liquid Glass 视觉语言，内置 Squircle 超椭圆圆角、OKLCH 色彩与高光层次、RK4 弹簧物理动画及完整的键盘/指针无障碍交互，并在 `.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`（Windows / Linux）下行为完全一致。

---

## 目录

1. [日历控件：`MacCalendar`](#_1-日历控件-maccalendar)
2. [日期选择器：`MacDatePicker`](#_2-日期选择器-macdatepicker)
3. [双月日期区间选择器：`MacDateRangePicker`](#_3-双月日期区间选择器-macdaterangepicker)
4. [时间选择器与模拟表盘：`MacTimePicker`](#_4-时间选择器与模拟表盘-mactimepicker)
5. [色彩选择器家族：`MacColorWell`、`MacColorPicker` 与 `MacColorView`](#_5-色彩选择器家族-maccolorwell、maccolorpicker-与-maccolorview)
6. [路径面包屑：`MacBreadcrumb`](#_6-路径面包屑-macbreadcrumb)
7. [智能省略分页栏：`MacPagination`](#_7-智能省略分页栏-macpagination)
8. [多步骤进度条：`MacSteps`](#_8-多步骤进度条-macsteps)
9. [页面顶栏：`MacPageHeader`](#_9-页面顶栏-macpageheader)
10. [分组折叠面板与手风琴：`MacCollapse`](#_10-分组折叠面板与手风琴-maccollapse)
11. [分组键值明细表：`MacDescriptions`](#_11-分组键值明细表-macdescriptions)
12. [弹簧 KPI 统计卡片：`MacStatistic`](#_12-弹簧-kpi-统计卡片-macstatistic)
13. [事件时间轴：`MacTimeline`](#_13-事件时间轴-mactimeline)
14. [轮播图与胶囊页码点：`MacCarousel` 与 `MacPipsPager`](#_14-轮播图与胶囊页码点-maccarousel-与-macpipspager)
15. [原生 Markdown 渲染视图：`MacMarkdownView` 与 `MacMarkdownParser`](#_15-原生-markdown-渲染视图-macmarkdownview-与-macmarkdownparser)
16. [多样式富文本控件：`MacRichTextBlock` 与 `MacFormattedText`](#_16-多样式富文本控件-macrichtextblock-与-macformattedtext)
17. [自定义矢量画布：`MacDrawingSurface` 与 `IMacVectorCanvas`](#_17-自定义矢量画布-macdrawingsurface-与-imacvectorcanvas)
18. [异步图像加载与流式动图：`MacImage`](#_18-异步图像加载与流式动图-macimage)
19. [矢量 SVG 图标与图标按钮：`MacSvgIcon`、`MacIconButton` 与 `MacSvgDocument`](#_19-矢量-svg-图标与图标按钮-macsvgicon、maciconbutton-与-macsvgdocument)
20. [离屏多格式与矢量文档导出：`SkiaSnapshotExporter`](#_20-离屏多格式与矢量文档导出-skiasnapshotexporter)

---

## 整体组件分类总览

```mermaid
flowchart LR
    W3["MacUI.Sharp<br/>选择器、展示与媒体套件"]
    W3 --> Pickers["日期 / 时间 / 色彩选择器"]
    W3 --> Nav["导航与折叠分组"]
    W3 --> Display["数据与富文本展示"]
    W3 --> Media["矢量、媒体与文档导出"]

    Pickers --> P1["MacCalendar<br/>月 / 年 / 十年钻取 & 区间胶囊"]
    Pickers --> P2["MacDatePicker / MacDateRangePicker<br/>分段步进 & 双月毛玻璃浮层"]
    Pickers --> P3["MacTimePicker<br/>24h / 12h AM/PM & 可拖拽模拟表盘"]
    Pickers --> P4["MacColorWell / MacColorPicker / MacColorView<br/>2D 光谱 + 色相 / 透明度滑块 + OKLCH"]

    Nav --> N1["MacBreadcrumb (Finder 路径省略折叠)"]
    Nav --> N2["MacPagination (智能对称省略号 & 紧凑模式)"]
    Nav --> N3["MacSteps (水平 / 垂直多状态流程)"]
    Nav --> N4["MacPageHeader & MacCollapse (RK4 弹簧手风琴)"]

    Display --> D1["MacDescriptions & MacStatistic (KPI 弹簧读数)"]
    Display --> D2["MacTimeline (左 / 右 / 交替时间轴)"]
    Display --> D3["MacCarousel & MacPipsPager (弹簧滑动 & 自动轮播)"]
    Display --> D4["MacMarkdownView (零依赖原生 GFM 渲染)"]
    Display --> D5["MacRichTextBlock & MacFormattedText<br/>多样式 Span / BiDi / ZWJ Emoji"]

    Media --> M1["MacDrawingSurface & IMacVectorCanvas<br/>路径裁剪 / 虚线渐变描边 / 混合模式"]
    Media --> M2["MacImage<br/>异步加载 / 降采样 / GIF·WebP·APNG 流式播放"]
    Media --> M3["MacSvgIcon / MacIconButton / MacSvgDocument<br/>evenodd / clipPath / 渐变描边"]
    Media --> M4["SkiaSnapshotExporter<br/>PNG / WebP / JPEG / 矢量 SVG / 多页 PDF"]
```

---

## 1. 日历控件：`MacCalendar`

`MacCalendar` 还原 macOS Sequoia & Liquid Glass 图形化日历，具备完整的闰年公历精度（如 2024 年 2 月 29 日与 2026 年 2 月 28 日）、**月 / 年 / 十年三级视图钻取**（点击顶部标题即可切换）、`Today` 一键跳转、日期上下界与自定义禁用回调（`MinDate` / `MaxDate` / `IsDateDisabled`），以及连续半透明强调色胶囊的**双点区间选择模式（`EnableRangeSelection`）**。

```csharp
using MacUI.Sharp.Controls;

// 1. 单日选择日历（带上下界与周末禁用）
var calendar = new MacCalendar
{
    DisplayMonth = new DateTime(2025, 6, 1),
    FirstDayOfWeek = DayOfWeek.Monday,
    MinDate = new DateTime(2025, 1, 1),
    MaxDate = new DateTime(2025, 12, 31),
    IsDateDisabled = date => date.DayOfWeek == DayOfWeek.Sunday
};

calendar.SelectedDateChanged += date =>
    Console.WriteLine($"已选日期: {date:yyyy-MM-dd}");
calendar.DisplayMonthChanged += month =>
    Console.WriteLine($"当前显示月份: {month:yyyy-MM}");

// 切换视图层级与程序化翻页
calendar.ViewMode = MacCalendarViewMode.Year;   // 12 个月 3×4 视图
calendar.ViewMode = MacCalendarViewMode.Decade; // 十年 3×4 视图
calendar.GoToToday();                           // 回到今天并切回 Month 视图

// 2. 连续区间选择模式（两次点击自动规范化 Start <= End）
var rangeCalendar = new MacCalendar { EnableRangeSelection = true };
rangeCalendar.RangeChanged += (start, end) =>
    Console.WriteLine($"区间更新: {start:yyyy-MM-dd} -> {end:yyyy-MM-dd}");

rangeCalendar.SelectDate(new DateTime(2025, 8, 10));
rangeCalendar.SelectDate(new DateTime(2025, 8, 18));
```

---

## 2. 日期选择器：`MacDatePicker`

`MacDatePicker` 对标 Apple `NSDatePicker`，提供三种呈现样式（`MacDatePickerStyle`）：
- `TextualStepper`：内嵌 `MacStepper` 的分段 `YYYY-MM-DD` 输入框，支持左右键切换段（`0=年 / 1=月 / 2=日`）、直接键盘输入数字及上下键步进；
- `Graphical`：直接内联展开完整的 `MacCalendar`；
- `Combined`（默认）：分段步进输入框 + 右侧日历触发按钮，点击后在 `MacPopupLayer` 中弹出毛玻璃日历。

跨短月与闰年步进时自动钳制合法日期（例如 `2026-01-31` 月份 +1 自动变为 `2026-02-28`，`2024-01-31` 自动变为 `2024-02-29`）。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

var root = new MacWindowRoot();

var datePicker = new MacDatePicker(
    selectedDate: new DateTime(2026, 1, 31),
    style: MacDatePickerStyle.Combined,
    controlSize: ControlSize.Regular)
{
    DateFormat = "yyyy-MM-dd",
    MinDate = new DateTime(2020, 1, 1),
    MaxDate = new DateTime(2030, 12, 31)
};

datePicker.SelectedDateChanged += date =>
    Console.WriteLine($"日期已变更为: {date:yyyy-MM-dd}");
datePicker.CalendarOpenChanged += isOpen =>
    Console.WriteLine(isOpen ? "日历浮层已展开" : "日历浮层已关闭");

root.Content = datePicker;

// 分段步进：聚焦“月”段（1）并递增 -> 2026-01-31 安全钳制为 2026-02-28
datePicker.ActiveSegment = 1;
datePicker.IncrementActiveSegment();

// 程序化打开 / 关闭毛玻璃日历浮层
datePicker.OpenCalendar();
datePicker.CloseCalendar();
```

---

## 3. 双月日期区间选择器：`MacDateRangePicker`

`MacDateRangePicker` 提供凹陷式 `YYYY-MM-DD → YYYY-MM-DD` 双日期胶囊输入框，内置清除按钮与日历触发器；点击后在 `MacPopupLayer` 中展开**左右联动双月毛玻璃日历浮层**（左月与右月始终保持连续两月），底部自带已选天数汇总及 `Clear` / `Today` 快捷胶囊。

```csharp
using MacUI.Sharp.Controls;

var root = new MacWindowRoot();

var rangePicker = new MacDateRangePicker
{
    PlaceholderStart = "开始日期",
    PlaceholderEnd = "结束日期",
    DateFormat = "yyyy-MM-dd",
    FirstDayOfWeek = DayOfWeek.Monday
};

rangePicker.RangeChanged += (start, end) =>
    Console.WriteLine($"已选范围: {start:yyyy-MM-dd} ~ {end:yyyy-MM-dd}");

root.Content = rangePicker;

// 设置日期区间（即使起止顺序颠倒也会自动规范化为 StartDate <= EndDate）
rangePicker.SetRange(new DateTime(2025, 9, 10), new DateTime(2025, 9, 24));

// 打开双月毛玻璃下拉浮层
rangePicker.OpenDropDown();

// 一键清空日期范围
rangePicker.Clear();
```

---

## 4. 时间选择器与模拟表盘：`MacTimePicker`

`MacTimePicker` 同时支持**分段数字步进输入**与**可拖拽交互的拟物 macOS 模拟表盘**：
- 支持 **24 小时制**（`Use24HourFormat = true`）与 **12 小时 AM/PM 制**（`Use24HourFormat = false`，支持按 `A` / `P` 键快捷切换），以及可选的**秒段**（`ShowSeconds = true`）；
- 时、分、秒及 AM/PM 均支持无缝环绕步进（例如 `23:59:59` 递增小时环绕至 `00:59:59`）；
- 模拟表盘绘制 60 条精密刻度、12/3/6/9 字体刻度与带投影的时针/分针/强调色秒针，支持拖拽外圈调整分针（跨 12 点自动进位/退位小时）以及拖拽内圈调整时针。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

var root = new MacWindowRoot();

// 1. 组合样式（分段输入 + 步进器 + 弹出式模拟表盘）
var meetingTime = new MacTimePicker(
    initialTime: new TimeSpan(14, 30, 0),
    style: MacTimePickerStyle.Combined,
    controlSize: ControlSize.Regular)
{
    Use24HourFormat = false, // 显示为 02:30 PM
    ShowSeconds = true       // 显示秒段 02:30:00 PM
};

meetingTime.SelectedTimeChanged += time =>
    Console.WriteLine($"会议时间更新: {time:hh\\:mm\\:ss}");

root.Content = meetingTime;

// 程序化设置时间（自动按 24 小时取模归一化）与步进
meetingTime.SetTime(23, 59, 59);
meetingTime.ActiveSegment = 0; // 0=时, 1=分, 2=秒, 3=AM/PM
meetingTime.IncrementActiveSegment(); // -> 00:59:59

// 打开毛玻璃模拟表盘气泡
meetingTime.OpenClock();

// 2. 纯内联模拟表盘样式（适合设置面板与闹钟界面）
var inlineClock = new MacTimePicker(
    initialTime: new TimeSpan(9, 41, 0),
    style: MacTimePickerStyle.GraphicalClock);
```

---

## 5. 色彩选择器家族：`MacColorWell`、`MacColorPicker` 与 `MacColorView`

### 5.1 `MacColorWell`（色彩按钮 + 毛玻璃取色浮层）

`MacColorWell` 还原 macOS `NSColorWell`，在外框斜角按钮中嵌入凹陷色块与透明灰白棋盘格背景（`ShowAlphaCheckerboard`），可选显示右侧十六进制色值标签（`ShowHexLabel`）。点击后自动在 `MacPopupLayer` 弹出与当前颜色双向同步的 `MacColorPicker` 气泡面板。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

var root = new MacWindowRoot();

var accentWell = new MacColorWell(MacColor.FromArgb(204, 0, 122, 255), ControlSize.Regular)
{
    ShowAlphaCheckerboard = true,
    ShowHexLabel = true,
    ShowAlphaSlider = true,
    ShowOklchReadout = true,
    ShowApplePresets = true
};

accentWell.ColorChanged += color =>
    Console.WriteLine($"当前所选颜色: {color.ToHex(includeAlpha: true)}");

root.Content = accentWell;

// 点击按钮或程序化打开取色器浮层
accentWell.OpenPicker();
```

### 5.2 `MacColorPicker` / `MacColorView` 与 `MacColorSpaceMath`

当需要直接内嵌完整取色面板时，可使用 `MacColorPicker`（或其 SwiftUI 风格别名 `MacColorView`）。它包含 2D 饱和度×明度光谱区与双环准星、彩虹色相滑块、棋盘格透明度滑块、可编辑 Hex 芯片、**实时 OKLCH 感知色空间读数（`L / C / H`）**以及 Apple 11 色系统预设色板，并支持 `Ctrl/⌘+C` 拷贝和 `Ctrl/⌘+V` 粘贴 Hex 色值。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

// MacColorView 继承自 MacColorPicker，API 完全一致
var colorPicker = new MacColorView(MacColor.FromHex("#007AFF"))
{
    ShowAlphaSlider = true,
    ShowOklchReadout = true,
    ShowApplePresets = true
};

colorPicker.ColorChanged += c =>
    Console.WriteLine($"HEX={c.ToHex(includeAlpha: true)}, H={colorPicker.Hue:F1}°, S={colorPicker.Saturation:P0}, V={colorPicker.Brightness:P0}");

// 支持通过 MacColor、Hex 字符串（#RGB/#ARGB/#RRGGBB/#AARRGGBB）或 HSVA 直接设置
colorPicker.SetFromHex("#8034C759");
colorPicker.SetHsv(h: 211.0, s: 1.0, v: 1.0, alpha: 0.9);

// 独立使用精确 HSV <-> sRGB 颜色空间换算工具
(double h, double s, double v) = MacColorSpaceMath.RgbToHsv(MacColor.FromHex("#AF52DE"));
MacColor restored = MacColorSpaceMath.HsvToRgb(h, s, v, alpha: 255);
```

---

## 6. 路径面包屑：`MacBreadcrumb`

`MacBreadcrumb` 还原 macOS Finder 路径栏，以细腻右尖括号分隔各层级，支持根图标着色、祖先节点悬停胶囊、叶节点粗体强调，以及超出 `MaxVisibleItems` 时自动将中间路径折叠为可点击展开的 `…` 省略胶囊。

```csharp
using MacUI.Sharp.Controls;

var breadcrumb = new MacBreadcrumb
{
    MaxVisibleItems = 4,     // 超过 4 项时自动折叠中间路径为 "…"
    ShowRootIcon = true,
    ShowBackground = true,   // 开启 Finder 风格毛玻璃 / 凹陷胶囊底壳
    AutoNavigateOnClick = true
};

breadcrumb
    .AddItem("disk", "Macintosh HD", MacIconGlyph.Folder)
    .AddItem("users", "Users")
    .AddItem("dev", "developer")
    .AddItem("repo", "MacUI.Sharp")
    .AddItem("src", "Controls")
    .AddItem("pickers", "Pickers");

breadcrumb.ItemClicked += (item, index) =>
    Console.WriteLine($"导航至层级 [{index}]: {item.Title} ({item.Id})");

// 程序化展开折叠项或回退至指定层级
breadcrumb.ExpandOverflow();
breadcrumb.NavigateTo(2); // 截断后续节点，停留在 "developer"
```

---

## 7. 智能省略分页栏：`MacPagination`

`MacPagination` 提供原生 macOS 胶囊分页导航栏，支持基于 `TotalItems` / `PageSize` 自动计算 `TotalPages`、边界自动钳制、围绕当前页的**对称智能省略号（`…`）折叠与快跳**、紧凑分页模式（`CompactMode` 显示 `7 / 13`）以及右侧区间汇总文案（如 `61–70 of 128`）。

```csharp
using MacUI.Sharp.Controls;

var pagination = new MacPagination(totalItems: 128, pageSize: 10, currentPage: 1)
{
    MaxVisibleButtons = 7,
    ShowTotalText = true,
    CompactMode = false
};

pagination.PageChanged += page =>
    Console.WriteLine($"切换到第 {page} / {pagination.TotalPages} 页 ({pagination.SummaryText})");

// 支持方法跳转及 Left / Right / Home / End 键盘导航
pagination.GoToPage(7);     // 自动呈现: < 1 … 6 [7] 8 … 13 >
pagination.NextPage();      // 第 8 页
pagination.PreviousPage();  // 第 7 页

// 空间受限时切换为紧凑分页模式 (< 7 / 13 >)
pagination.CompactMode = true;
```

---

## 8. 多步骤进度条：`MacSteps`

`MacSteps` 还原 macOS 向导与安装器步骤条，支持**水平（`Horizontal`）与垂直（`Vertical`）**两种方向布局，内置四种状态徽章样式：`Waiting`（中性凹陷圆）、`Active`（外发光强调色圆环）、`Completed`（渐变强调色勾选徽章）与 `Error`（Apple System Red 红色错号徽章）。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;

var steps = new MacSteps(MacOrientation.Horizontal, clickable: true)
    .AddStep("账号信息", "配置 Apple ID 与团队标识")
    .AddStep("安全验证", "完成双重认证", MacIconGlyph.Sparkles)
    .AddStep("外观偏好", "选择 Sequoia 或 Liquid Glass")
    .AddStep("完成初始化", "开始构建跨平台应用");

steps.CurrentChanged += index =>
    Console.WriteLine($"当前步骤索引: {index}");
steps.StepClicked += index =>
    Console.WriteLine($"用户点击了步骤: {steps.Items[index].Title}");

// 顺序推进、回退及错误标记
steps.Next();        // 第 0 步 Completed，第 1 步 Active
steps.Next();        // 第 2 步 Active
steps.MarkError(2);  // 将第 2 步标记为 MacStepStatus.Error 红色告警
steps.Previous();    // 回退至第 1 步并恢复正常状态流
```

---

## 9. 页面顶栏：`MacPageHeader`

`MacPageHeader` 组合了原生 `MacBackButton`、macOS HIG `Title1` / `LargeTitle` 标题、副标题、内联状态徽章插槽（`BadgeContent`）、右侧操作区插槽（`TrailingContent`）与底部极细分割线，非常适合系统设置二级页与主从导航详情页。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;

var actions = new MacStackPanel(MacOrientation.Horizontal, spacing: 8f)
    .AddRange(
        new MacPushButton("重置", MacButtonVariant.Secondary),
        new MacPushButton("应用", MacButtonVariant.Primary));

var header = new MacPageHeader(
    title: "外观与材质",
    subtitle: "配置 Liquid Glass 背景模糊、圆角与系统强调色",
    showBackButton: true,
    backLabel: "系统设置")
{
    UseLargeTitle = false,
    ShowBottomDivider = true,
    BadgeContent = new MacLabel("Beta") { Width = 42f, Height = 20f },
    TrailingContent = actions
};

header.BackClicked += () => Console.WriteLine("返回上一级页面");
```

---

## 10. 分组折叠面板与手风琴：`MacCollapse`

`MacCollapse` 还原 macOS 系统设置分组折叠卡片，支持**多面板独立展开**与**互斥手风琴模式（`Accordion = true`）**。每个折叠项内部由独立的 RK4 弹簧物理动画（`MacCollapseItem.ExpandSpring`）驱动右侧箭头的 0°→90° 平滑旋转与内容区裁剪高度展开。

> **提示**：请在主渲染循环中驱动 `OnAnimationTick(deltaTime)`（挂入 `MacWindowRoot` 后由 `root.StepAnimations(dt)` 自动调用），以获得流畅的弹簧展开与收起动画。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

var collapse = new MacCollapse(accordion: true, bordered: true)
{
    ContentPadding = new MacThickness(14f, 10f, 14f, 14f)
}
    .AddItem(
        id: "general",
        title: "通用设置",
        content: new MacLabel("语言与地区、自动更新及启动项配置。"),
        subtitle: "系统基础偏好",
        expanded: true,
        icon: MacIconGlyph.Settings)
    .AddItem(
        id: "display",
        title: "显示器",
        content: new MacLabel("Display P3 广色域与 ProMotion 120Hz 刷新率。"),
        subtitle: "分辨率与色彩配置",
        expanded: false,
        icon: MacIconGlyph.Overview)
    .AddItem(
        id: "privacy",
        title: "隐私与安全性",
        content: new MacLabel("文件访问权限、辅助功能与加密保护。"),
        expanded: false,
        icon: MacIconGlyph.Sparkles);

collapse.ItemExpandedChanged += (id, isExpanded) =>
    Console.WriteLine($"分组 [{id}] 状态变更为: {(isExpanded ? "展开" : "收起")}");

// 手风琴模式下展开 "display" 将自动弹簧收起 "general"
collapse.Expand("display");
collapse.Toggle("privacy");
collapse.CollapseAll();
```

---

## 11. 分组键值明细表：`MacDescriptions`

`MacDescriptions` 还原 macOS“关于本机 / 系统信息”内嵌分组规格表，支持自定义列数（`Columns`）、跨列合并（`colSpan`）、语义值色彩（`valueColor`）、带外框 Squircle 卡片样式（`Bordered = true`）与无框极简样式（`Bordered = false`）；当 `Columns = 1` 时自动切换为系统设置风格的左右对齐单行键值布局。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

var hardwareSpecs = new MacDescriptions(title: "硬件概览", columns: 3, bordered: true)
    .AddItem("芯片", "Apple M4 Max")
    .AddItem("统一内存", "64 GB")
    .AddItem("健康状态", "正常", valueColor: MacSystemColors.SystemGreen.Light)
    .AddItem("序列号", "C02MACUISHARP001", colSpan: 2)
    .AddItem("架构", "arm64")
    .AddItem("备注", "已启用 GPU 加速 Skia 渲染API与 Liquid Glass 毛玻璃材质。", colSpan: 3);
```

---

## 12. 弹簧 KPI 统计卡片：`MacStatistic`

`MacStatistic` 灵感源自 Apple Health 与活动监视器指标块，采用大号粗体数字排版、千分位与小数精度格式化（`Prefix` / `Suffix` / `DecimalPlaces`）、**`SetValue(newValue, animate: true)` RK4 弹簧数字滚升动画**，以及自动适配明暗主题的 Apple 绿/红趋势胶囊（`MacTrendDirection.Up` / `Down` / `None`）。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

var revenueMetric = new MacStatistic(
    title: "月度订阅收入",
    value: 128450.50,
    prefix: "¥",
    suffix: " CNY")
{
    DecimalPlaces = 2,
    TrendText = "+18.6%",
    TrendDirection = MacTrendDirection.Up,
    Icon = MacIconGlyph.Sparkles,
    AccentColor = MacSystemColors.SystemBlue.Light
};

Console.WriteLine(revenueMetric.FormattedValue); // ¥128,450.50 CNY

// 触发平滑弹簧数值过渡（通过 OnAnimationTick 逐步滚动至目标数值）
revenueMetric.SetValue(156800.00, animate: true);

// 亦可切换下降趋势（自动呈现 Apple System Red 胶囊与向右下箭头）
revenueMetric.TrendDirection = MacTrendDirection.Down;
revenueMetric.TrendText = "-2.4%";
```

---

## 13. 事件时间轴：`MacTimeline`

`MacTimeline` 提供精致的垂直进度导轨时间轴，支持发光圆点节点与 SF 图标圆形徽章、自定义节点颜色（`DotColor`）、等宽次级时间戳（SF Mono），以及三种轨道对齐方式：`MacTimelineMode.Left`、`MacTimelineMode.Right` 与 `MacTimelineMode.Alternate`（居中轨道左右交替排布，宽屏下时间戳自动落位于对侧）。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

var releaseTimeline = new MacTimeline(MacTimelineMode.Alternate)
    .AddItem(
        title: "开始多框架构建",
        description: "并行编译 net48 与 net8.0 / net9.0 / net10.0 / net11.0 目标。",
        timestamp: "09:41:00",
        dotColor: MacSystemColors.SystemBlue.Light,
        icon: MacIconGlyph.Sparkles)
    .AddItem(
        title: "自动化测试全部通过",
        description: "RecordingCanvas 渲染栈平衡校验与交互断言 100% 绿色。",
        timestamp: "09:41:45",
        dotColor: MacSystemColors.SystemGreen.Light,
        icon: MacIconGlyph.Check)
    .AddItem(
        title: "发布正式版本",
        description: "生成跨平台原生桌面组件包。",
        timestamp: "09:42:10",
        dotColor: MacSystemColors.SystemPurple.Light);
```

---

## 14. 轮播图与胶囊页码点：`MacCarousel` 与 `MacPipsPager`

- `MacCarousel` 对标 Apple App Store / 照片画廊轮播组件，拥有 Squircle 裁剪视口、RK4 弹簧横向滑动、左右毛玻璃圆形切换箭头、**悬停自动暂停的定时自动轮播（`AutoPlay` + `AutoPlayIntervalSeconds`）**以及底部自动同步的内嵌 `MacPipsPager`。
- `MacPipsPager` 亦可单独使用（灵感源自 `UIPageControl`），支持水平/垂直方向、最大可视点数窗口（`MaxVisiblePips`）以及活跃圆点向胶囊形平滑伸长的弹簧动画。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;

// 1. 完整轮播组件
var carousel = new MacCarousel
{
    ShowArrows = true,
    ShowPips = true,
    AutoPlay = true,
    AutoPlayIntervalSeconds = 4.0
}
    .AddSlide(new MacCard("Liquid Glass 材质", new MacLabel("实时背景毛玻璃与顶部高光倒角")))
    .AddSlide(new MacCard("OKLCH 感知色彩", new MacLabel("跨明暗模式保持一致对比度与鲜明度")))
    .AddSlide(new MacCard("120Hz RK4 弹簧", new MacLabel("可随时中断的真实物理阻尼交互")));

carousel.SelectedIndexChanged += idx =>
    Console.WriteLine($"当前幻灯片: {idx + 1} / {carousel.Slides.Count}");

carousel.Next();     // 下一张（末尾自动循环回第 0 张）
carousel.Previous(); // 上一张（开头自动循环至最后一张）
carousel.GoTo(2);    // 直接平滑切换至第 2 张

// 2. 独立使用 MacPipsPager 页码指示器
var pips = new MacPipsPager(pageCount: 8, selectedIndex: 0, orientation: MacOrientation.Horizontal)
{
    MaxVisiblePips = 5,
    ShowPillBackdrop = true
};
pips.SelectedIndexChanged += page => Console.WriteLine($"PipsPager 选中页: {page}");
```

---

## 15. 原生 Markdown 渲染视图：`MacMarkdownView` 与 `MacMarkdownParser`

`MacMarkdownView` 内置零外部依赖的纯 C# `MacMarkdownParser` 解析器，直接通过 `IMacCanvas` 原生绘制 Apple 杂志级排版文档，全面支持：
- 三级标题（`#` / `##` / `###`）与正文软换行；
- 行内语法：`**粗体**`、`*斜体*`、`` `行内代码` `` 与可点击链接 `[标题](URL)`（触发 `LinkClicked` 事件）；
- 带语言标签徽章、macOS 装饰圆点与等宽字体的围栏代码块（```` ```lang ````）；
- 左侧强调色竖条引用块（`>`）、无序列表（`-` / `*`）、有序列表（`1.`）与分割线（`---`）；
- GFM 管道表格（`| Col1 | Col2 |`），自带 Squircle 边框与交替斑马纹；
- 内置滚轮滚动、`Up` / `Down` / `PageUp` / `PageDown` / `Home` / `End` 键盘滚动及悬浮 `MacScrollBar`。

````csharp
using MacUI.Sharp.Controls;

const string ReleaseNotes = """
# MacUI.Sharp 发行说明

## 核心特性

使用 **Liquid Glass** 与 *OKLCH 色彩引擎* 构建跨平台原生桌面界面，参阅 [Apple HIG](https://developer.apple.com/design/human-interface-guidelines/)。

```csharp
var calendar = new MacCalendar { EnableRangeSelection = true };
```

> 好的桌面界面应当兼具视觉层次与物理直觉。

- 完整支持 `.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`
- 零外部 Markdown 解析依赖

1. 编写声明式控件树
2. 交由 Skia / Win32 / Linux 宿主渲染

---

| 组件 | 分类 | 说明 |
| --- | --- | --- |
| `MacCalendar` | 选择器 | 支持月/年/十年视图与日期区间 |
| `MacColorPicker` | 选择器 | 2D 光谱、色相/透明度与 OKLCH |
| `MacMarkdownView` | 展示 | 原生 GFM 排版与平滑滚动 |
""";

var markdownView = new MacMarkdownView(ReleaseNotes);
markdownView.LinkClicked += url =>
    Console.WriteLine($"点击了文档链接: {url}");

// 程序化滚动到底部或回到顶部
markdownView.ScrollTo(markdownView.MaxScrollOffsetY);
markdownView.ScrollTo(0f);

// 如需仅做 AST 解析，也可直接调用 MacMarkdownParser
IReadOnlyList<MacMarkdownBlock> blocks = MacMarkdownParser.Parse(ReleaseNotes);
Console.WriteLine($"共解析出 {blocks.Count} 个 Markdown 结构块");
````

---

## 16. 多样式富文本控件：`MacRichTextBlock` 与 `MacFormattedText`

`MacRichTextBlock` 是 V0.6 系列引入的原生行内富文本排版控件，基于可组合的 `MacFormattedText` 与 `MacTextSpan` 序列在同一段落中混排多种字体、字号、字重（`MacFontWeight`）、斜体（`MacFontSlant`）、前景色、圆角背景胶囊（如行内代码）、下划线/删除线/上划线（`MacTextDecorations`）以及上下标基线偏移（`BaselineOffset`）。

核心能力亮点：
- **多样式 Span 与可点击链接**：任何带有非空 `Tag` 的 `MacTextSpan`（或通过 `AppendLink` 追加的链接）均可响应悬停底色、下划线与点击事件 `LinkClicked`；内置 3 DIP 拖拽死区，拖拽框选文本时不会误触链接跳转。
- **完整文本选择与剪贴板复制**：启用 `IsSelectable = true`（默认开启）后支持鼠标拖拽选区、双击选词、三击全选、`Shift + 方向键` 扩展选区以及 `Ctrl/⌘+A` 全选、`Ctrl/⌘+C` 复制、`Esc` 清空选区，亦可调用 `SelectAll()`、`Copy()`、`ClearSelection()` 程序化操作。
- **Unicode BiDi（UAX #9）与原子 ZWJ Emoji 簇**：结合 `MacUnicodeBiDi`、`MacGraphemeCluster` 与 `SkiaHarfBuzzTextShaper` 文本整形能力，支持 `MacFlowDirection.Auto` 自动识别中/英/阿拉伯语等混排双向顺序（保持阿拉伯文段落中的西方数字从左到右排列），并将 `👨‍👩‍👧‍👦`、`🤦‍♀️`、国旗 `🇨🇳`、肤色修饰符 `👍🏽` 等多码点序列作为不可分割的字素簇进行光标步进与选区高亮。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;

// 1. 构建多样式混排、上下标、行内代码与可点击链接段落
var formatted = new MacFormattedText()
    .Append("欢迎使用 ")
    .AppendBold("MacUI.Sharp V0.6-RC4", MacSystemColors.SystemBlue.Light)
    .Append(" — 原生 ")
    .AppendItalic("Liquid Glass")
    .Append(" 桌面渲染API，支持 ")
    .AppendCode("Skia", foreground: MacColor.FromHex("#C7254E"), background: MacColor.FromRgba(199, 37, 78, 0.10))
    .Append(" 硬件加速与水分子公式 H")
    .Append(new MacTextSpan("2", FontSize: 10f, BaselineOffset: -3f))
    .Append("O / 2")
    .Append(new MacTextSpan("10", FontSize: 10f, BaselineOffset: 5f))
    .Append("。详见 ")
    .AppendLink("Apple HIG 设计规范", "https://developer.apple.com/design/human-interface-guidelines/")
    .Append(" ")
    .AppendStrikethrough("旧版接口")
    .Append("\n多语言与复合 Emoji：你好世界 · مرحبا 123 · 👨‍👩‍👧‍👦 🤦‍♀️ 🇨🇳 👍🏽");

var richText = new MacRichTextBlock(formatted)
{
    WordWrap = true,
    IsSelectable = true,
    FlowDirection = MacFlowDirection.Auto,
    TextAlignment = MacTextAlignment.Start,
    LineSpacing = 5f,
    Padding = new MacThickness(12f),
    BaseStyle = new MacTextStyle("SF Pro Text", 14f, MacFontWeight.Regular, LineHeight: 20f)
    {
        OpenTypeFeatures = "tnum,liga"
    }
};

richText.LinkClicked += tag =>
    Console.WriteLine($"打开富文本链接: {tag}");

richText.SelectionChanged += selected =>
    Console.WriteLine($"当前选中文本: \"{selected}\"");

// 原地追加新 Span 后，主动刷新缓存排版
formatted.Append("\n状态：").AppendBold("就绪 ✅", MacSystemColors.SystemGreen.Light);
richText.InvalidateTextLayout();

// 程序化选区与复制
richText.SelectAll();
if (richText.HasSelection)
    richText.Copy();
richText.ClearSelection();

// 2. 显式右向左（RTL）BiDi 段落示例
var rtlParagraph = new MacRichTextBlock(
    new MacFormattedText()
        .Append("مرحبا بالعالم ")
        .AppendBold("2026")
        .Append(" — واجهة أصلية سريعة 🚀"))
{
    FlowDirection = MacFlowDirection.RightToLeft,
    TextAlignment = MacTextAlignment.Start
};
```

---

## 17. 自定义矢量画布：`MacDrawingSurface` 与 `IMacVectorCanvas`

`MacDrawingSurface` 是通用自绘矢量画布控件，直接向业务代码暴露渲染API的 `IMacCanvas`（在 Skia 与 `RecordingCanvas` 后端上可模式匹配为进阶矢量接口 `IMacVectorCanvas`），非常适合音频波形、示波器、CAD/平面预览、自定义仪表盘与 2D 实时可视化场景。

核心能力亮点：
- **静态与帧同步动画绘制**：通过 `OnDraw(canvas, bounds)` 实现按需重绘，或通过 `OnAnimatedDraw(canvas, bounds, elapsedSeconds)` 配合 `IsAnimating = true` 自动挂载到 `MacWindowRoot.AnimationClock` 逐帧推进（控件隐藏或脱离视觉树时自动注销时钟，零空转开销）；单元测试中可通过 `StepAnimation(dt)` / `ResetAnimation()` 确定性推进时间。
- **Squircle 超椭圆裁剪与背景填充**：默认 `ClipToBounds = true`、`UseSquircle = true`，设置 `CornerRadius` 后自动按 Apple 连续超椭圆曲线裁剪背景、自绘内容及子控件。
- **`IMacVectorCanvas` 高级矢量原语**：
  - `ClipPath(MacVectorPath)`：任意贝塞尔/多边形路径裁剪，完整遵守 `MacPathFillRule.NonZero` / `EvenOdd`；
  - `DrawPath(path, fill, MacStrokeStyle)`：支持虚线模板（`DashPattern` / `DashPhase`）、线帽（`MacStrokeCap`）、折角（`MacStrokeJoin` / `MiterLimit`）以及线性/径向渐变描边画刷；
  - `ConcatMatrix(MacMatrix2D)`：任意 2D 仿射变换矩阵（平移、缩放、旋转、错切 `CreateSkewX`/`CreateSkewY` 及 `Multiply` 级联）；
  - `SaveLayer(opacity, MacBlendMode, bounds)`：离屏混合模式合成层（`Multiply`、`Screen`、`Overlay`、`Plus`、`SrcIn`、`DstOut` 等，与 `canvas.Restore()` 配对）。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

// 预构建可复用矢量路径（MacVectorPath 内置 Version 版本追踪，Skia 后端自动缓存原生 SKPath）
var badgeClip = new MacVectorPath { FillRule = MacPathFillRule.EvenOdd }
    .MoveTo(140f, 16f)
    .LineTo(256f, 80f)
    .LineTo(212f, 184f)
    .LineTo(68f, 184f)
    .LineTo(24f, 80f)
    .Close();

var waveformPath = new MacVectorPath();

var surface = new MacDrawingSurface
{
    Width = 280f,
    Height = 200f,
    CornerRadius = new MacCornerRadius(18f),
    UseSquircle = true,
    Background = MacLinearGradientBrush.Vertical(
        MacColor.FromHex("#101828"),
        MacColor.FromHex("#1D2939")),
    IsAnimating = true,
    // 静态底图层：路径裁剪 + 2D 仿射矩阵 + 虚线渐变描边
    OnDraw = (canvas, bounds) =>
    {
        if (canvas is not IMacVectorCanvas vectorCanvas)
            return;

        canvas.Save();
        canvas.Translate(bounds.X, bounds.Y);
        vectorCanvas.ClipPath(badgeClip);

        // 在裁剪区内级联平移与轻度错切矩阵绘制装饰虚线网格
        MacMatrix2D skew = MacMatrix2D.Multiply(
            MacMatrix2D.CreateTranslation(12f, 0f),
            MacMatrix2D.CreateSkewX(-12f));
        vectorCanvas.ConcatMatrix(skew);

        var gridStroke = new MacStrokeStyle(
            Width: 2f,
            Cap: MacStrokeCap.Round,
            Join: MacStrokeJoin.Round,
            MiterLimit: 4f,
            DashPattern: new[] { 8f, 6f },
            DashPhase: 0f,
            Brush: MacLinearGradientBrush.Horizontal(
                MacColor.FromHex("#38BDF8"),
                MacColor.FromHex("#A855F7")));

        var diag = new MacVectorPath()
            .MoveTo(0f, 40f).LineTo(280f, 40f)
            .MoveTo(0f, 100f).LineTo(280f, 100f)
            .MoveTo(0f, 160f).LineTo(280f, 160f);

        vectorCanvas.DrawPath(diag, fill: null, strokeStyle: gridStroke);
        canvas.Restore();
    },
    // 帧同步动画层：渐变虚线正弦波 + Plus 混合光晕层
    OnAnimatedDraw = (canvas, bounds, elapsedSeconds) =>
    {
        if (canvas is not IMacVectorCanvas vectorCanvas)
            return;

        waveformPath.Clear();
        float midY = bounds.Y + bounds.Height * 0.5f;
        for (int i = 0; i <= 40; i++)
        {
            float t = i / 40f;
            float x = bounds.X + 20f + t * (bounds.Width - 40f);
            float y = midY + (float)Math.Sin(t * Math.PI * 3.0 + elapsedSeconds * 4.0) * 28f;
            if (i == 0) waveformPath.MoveTo(x, y);
            else waveformPath.LineTo(x, y);
        }

        var waveStroke = new MacStrokeStyle(
            Width: 3.5f,
            Cap: MacStrokeCap.Round,
            Join: MacStrokeJoin.Round,
            DashPattern: new[] { 14f, 6f },
            DashPhase: (float)(-elapsedSeconds * 36.0),
            Brush: MacLinearGradientBrush.Horizontal(
                MacColor.FromHex("#34D399"),
                MacColor.FromHex("#60A5FA")));

        vectorCanvas.DrawPath(waveformPath, fill: null, strokeStyle: waveStroke);

        // 使用 MacBlendMode.Plus 离屏层叠加柔和霓虹高光圆斑
        vectorCanvas.SaveLayer(opacity: 0.75f, blendMode: MacBlendMode.Plus, bounds: bounds);
        float glowX = bounds.X + bounds.Width * (0.5f + 0.25f * (float)Math.Cos(elapsedSeconds * 1.5));
        canvas.DrawEllipse(
            new MacRect(glowX - 36f, midY - 36f, 72f, 72f),
            new MacSolidBrush(MacColor.FromRgba(56, 189, 248, 0.45)));
        canvas.Restore();
    }
};

// 挂入窗口根后由 AnimationClock 自动驱动；也可手动暂停或重绘
var root = new MacWindowRoot { Content = surface };
surface.RequestRedraw();
```

---

## 18. 异步图像加载与流式动图：`MacImage`

V0.6 全面升级了 `MacImage` 与底层 `MacImageSource` / `SkiaImageCache` / `SkiaAnimatedImageDecoder`，提供非阻塞异步加载、防竞态自动取消、平滑淡入过渡、解码期降采样以及 O(1) 内存占用的流式多帧动图播放。

核心能力亮点：
- **非阻塞异步加载与竞态取消保护**：`LoadFromFileAsync` 与 `LoadFromStreamAsync` 在后台完成 I/O 读取后自动通过 `MacDispatcher` 回到 UI 线程更新 `Source` 并触发 `ImageLoaded` / `ImageLoadFailed`；当连续发起新加载、直接改写 `Source` 或控件脱离视觉树时，先前未完成的加载任务会自动取消并丢弃过期结果。
- **平滑淡入（`FadeInOnLoad`）**：异步加载成功后默认以约 180 ms `EaseOutCubic` 曲线淡入显示，并自动遵循无障碍设置 `MacConfig.ReduceMotion` 与 `MacConfig.AnimationEnabled`。
- **解码期降采样与字节预算缓存**：传入 `maxDecodeWidth` / `maxDecodeHeight`（或调用 `MacImageSource.WithMaxDecodeSize`）可在 Skia 解码阶段直接生成目标尺寸位图（同步自动处理 JPEG EXIF 旋转方向），避免超大原图撑爆内存；全局 LRU 缓存上限可通过 `SkiaImageCache.MaxCacheBytes` 动态调节（默认 192 MiB）。
- **GIF / 动态 WebP / APNG 流式播放**：注册 `SkiaAnimatedImageDecoder.EnsureRegistered()` 后，`MacImage` 对多帧 GIF、动态 WebP（`SKCodec`）与 APNG（纯 C# 块解析与合成）自动启用 `IMacStreamingAnimatedImage` 流式解码，仅复用**单个可写 BGRA 帧缓冲区**按帧延迟按需解码，无需将整段动图全部常驻内存；脱离视觉树或调用 `DisposeStreamingSession()` 时即时释放原生解码会话。

```csharp
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;

// 确保 Skia 流式动图解码器已注册（应用宿主启动时通常自动完成）
SkiaAnimatedImageDecoder.EnsureRegistered();
SkiaImageCache.MaxCacheBytes = 256L * 1024L * 1024L; // 可选：调整共享图像 LRU 像素预算为 256 MiB

// 1. 异步文件加载 + 降采样 + 淡入 + 协作取消
var photo = new MacImage
{
    Width = 320f,
    Height = 200f,
    Stretch = MacImageStretch.UniformToFill,
    CornerRadius = new MacCornerRadius(14f),
    UseSquircle = true,
    FadeInOnLoad = true,
    PlaceholderColor = MacColor.FromRgba(128, 128, 128, 0.12)
};

photo.ImageLoaded += src =>
    Console.WriteLine($"加载完成: {src?.SourceName}, 降采样上限={src?.MaxDecodeWidth}x{src?.MaxDecodeHeight}");
photo.ImageLoadFailed += ex =>
    Console.WriteLine($"加载失败: {ex.Message}");

using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

// 对 4K 照片直接按 640x400（2x HiDPI）上限降采样解码，显著降低内存占用
await photo.LoadFromFileAsync(
    path: "assets/wallpaper-4k.jpg",
    maxDecodeWidth: 640,
    maxDecodeHeight: 400,
    cancellationToken: cts.Token);

// 2. 从任意 Stream 异步加载（如网络响应流或嵌入式资源流）
using Stream stream = File.OpenRead("assets/loading-spinner.webp");
var sticker = new MacImage
{
    Width = 128f,
    Height = 128f,
    PlayAnimation = true,        // 自动流式播放 GIF / 动态 WebP / APNG
    IgnoreReduceMotion = false   // 开启系统“减弱动态效果”时自动定格在第 0 帧
};

await sticker.LoadFromStreamAsync(
    stream: stream,
    sourceName: "loading-spinner.webp",
    maxDecodeWidth: 256,
    maxDecodeHeight: 256,
    cancellationToken: cts.Token);

Console.WriteLine($"是否为动图: {sticker.IsAnimated}, 总帧数: {sticker.FrameCount}, 当前帧: {sticker.CurrentFrameIndex}");

// 需要重播或提前释放流式解码器缓冲时：
sticker.ResetAnimation();
sticker.DisposeStreamingSession();
```

---

## 19. 矢量 SVG 图标与图标按钮：`MacSvgIcon`、`MacIconButton` 与 `MacSvgDocument`

V0.6 将 `MacSvgDocument` 升级为完整的 W3C SVG 矢量渲染引擎，并在 `MacSvgIcon` 与 `MacIconButton` 上提供统一的声明式图标接入方式：

- **升级版 `MacSvgDocument`**：通过 `IMacVectorCanvas` 完整支持 `fill-rule="evenodd"`（镂空复合路径）、任意多形状 `<clipPath>` 与 `clip-path="url(#...)"`、`stroke-dasharray` / `stroke-dashoffset` / `stroke-linecap` / `stroke-linejoin`、线性与径向**渐变描边（`stroke="url(#...)"`）**、完整 2D 仿射 `transform`（`matrix`/`skewX`/`skewY`/`rotate`/`scale`/`translate`）以及 `mix-blend-mode` 图层混合模式。
- **`MacSvgIcon`**：新增 `SvgMarkup` 属性可直接绑定原始 SVG XML 字符串并自动解析缓存，搭配 `Stretch`（`Uniform` / `Fill` / `None` / `UniformToFill`）控制铺满策略、`TintColor` 统一覆盖 SVG 中的 `currentColor`（或作为单色预设路径着色）。
- **`MacIconButton`**：新增 `SvgIcon`（`MacSvgDocument?`）与 `ImageIcon`（`MacImageSource?`）属性，按 **`SvgIcon` > `ImageIcon` > 内置 `Icon`（`MacIconGlyph`）** 优先级渲染，且自动将按钮的正常/悬停/按下态文字色透传给 SVG 的 `currentColor`。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

// 1. 使用升级版 SVG 特性：fill-rule="evenodd" 镂空环 + <clipPath> + stroke-dasharray + 渐变描边
const string EmblemSvg = """
<svg viewBox="0 0 64 64" xmlns="http://www.w3.org/2000/svg">
  <defs>
    <linearGradient id="ringGrad" x1="0%" y1="0%" x2="100%" y2="100%">
      <stop offset="0%" stop-color="#38BDF8" />
      <stop offset="100%" stop-color="#8B5CF6" />
    </linearGradient>
    <clipPath id="badgeClip">
      <circle cx="32" cy="32" r="28" />
    </clipPath>
  </defs>
  <g clip-path="url(#badgeClip)">
    <!-- fill-rule="evenodd" 在外圆中精准镂空内圆 -->
    <path fill="currentColor" fill-rule="evenodd" opacity="0.22"
          d="M32 6 A26 26 0 1 0 32 58 A26 26 0 1 0 32 6 Z
             M32 18 A14 14 0 1 0 32 46 A14 14 0 1 0 32 18 Z" />
    <!-- 渐变虚线描边 -->
    <circle cx="32" cy="32" r="22" fill="none"
            stroke="url(#ringGrad)" stroke-width="3.5"
            stroke-linecap="round" stroke-dasharray="10 6" stroke-dashoffset="2" />
  </g>
</svg>
""";

// 2. MacSvgIcon：直接赋值 SvgMarkup，配合 Stretch 与 TintColor 控制布局与 currentColor 着色
var svgBadge = new MacSvgIcon
{
    SvgMarkup = EmblemSvg,
    IconSize = 48f,
    Stretch = MacImageStretch.Uniform,
    TintColor = MacSystemColors.SystemBlue.Light
};

// 3. MacIconButton：支持 MacSvgDocument（SvgIcon）与位图（ImageIcon）
MacSvgDocument toolbarVector = MacSvgDocument.Parse(
    """
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"
         stroke-linecap="round" stroke-linejoin="round" xmlns="http://www.w3.org/2000/svg">
      <path d="M12 3v12m0 0-4-4m4 4 4-4" />
      <path d="M4 17v2a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-2" stroke-dasharray="4 2" />
    </svg>
    """);

var svgExportBtn = new MacIconButton(
    controlSize: ControlSize.Regular,
    isCircular: false,
    showBackground: true,
    tooltipText: "导出矢量文档")
{
    SvgIcon = toolbarVector,
    IconColor = MacSystemColors.SystemBlue.Light
};
svgExportBtn.Clicked += () => Console.WriteLine("触发矢量图标按钮点击");

var avatarBtn = new MacIconButton(
    controlSize: ControlSize.Large,
    isCircular: true,
    showBackground: false,
    tooltipText: "账号头像")
{
    ImageIcon = MacImageSource.CreateGradientBitmap(
        64, 64,
        MacColor.FromHex("#38BDF8"),
        MacColor.FromHex("#6366F1"),
        sourceName: "avatar")
};

var toolbar = new MacStackPanel(MacOrientation.Horizontal, spacing: 10f)
    .AddRange(svgBadge, svgExportBtn, avatarBtn);
```

---

## 20. 离屏多格式与矢量文档导出：`SkiaSnapshotExporter`

`SkiaSnapshotExporter`（位于 `MacUI.Sharp.Skia`）面向无头视觉回归测试、报表打印、设计稿导出与缩略图生成场景，支持将任意 `IMacCanvas` 自绘逻辑或完整 `MacElement` 控件树直接渲染导出为 **高 DPI 光栅位图（PNG / WebP / JPEG）**、**纯矢量 SVG 文档** 以及 **多页矢量 PDF 文档**，导出过程自动创建缺失父目录并保持 HiDPI 锐利排版。

```csharp
using System.IO;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;

// 准备一个待导出的 MacUI 卡片控件，并复用相同的绘制回调
static void DrawReportCard(IMacCanvas canvas, MacSize size, string title, double revenue)
{
    var card = new MacStatistic(title: title, value: revenue, prefix: "¥", suffix: " CNY")
    {
        DecimalPlaces = 2,
        TrendText = "+18.6%",
        TrendDirection = MacTrendDirection.Up,
        AccentColor = MacSystemColors.SystemBlue.Light,
        Padding = new MacThickness(20f)
    };

    var cardBounds = new MacRect(0f, 0f, size.Width, size.Height);
    canvas.DrawRoundRect(
        cardBounds,
        new MacCornerRadius(14f),
        new MacSolidBrush(MacColor.White),
        stroke: MacColor.FromHex("#E5E7EB"),
        strokeWidth: 1f);

    card.Measure(size);
    card.Arrange(cardBounds);
    card.Render(canvas);
}

var cardSize = new MacSize(360f, 140f);

// 1. 导出 2x HiDPI 光栅格式：PNG（无损）、WebP（质量 90）、JPEG（质量 85）
SkiaSnapshotExporter.RenderToPngFile(
    outputPath: "exports/kpi-card@2x.png",
    logicalSize: cardSize,
    dpiScale: 2f,
    draw: (canvas, size) =>
    {
        canvas.Clear(MacColor.Transparent);
        DrawReportCard(canvas, size, "季度订阅收入", 482900.00);
    });

byte[] webpBytes = SkiaSnapshotExporter.RenderToEncodedBytes(
    logicalSize: cardSize,
    dpiScale: 2f,
    format: MacImageExportFormat.Webp,
    quality: 90,
    draw: (canvas, size) =>
    {
        canvas.Clear(MacColor.Transparent);
        DrawReportCard(canvas, size, "季度订阅收入", 482900.00);
    });

using (var jpegStream = File.Create("exports/kpi-card@2x.jpg"))
{
    SkiaSnapshotExporter.RenderToStream(
        destination: jpegStream,
        logicalSize: cardSize,
        dpiScale: 2f,
        format: MacImageExportFormat.Jpeg,
        quality: 85,
        draw: (canvas, size) =>
        {
            // JPEG 不含 Alpha 通道，先铺白底再绘制卡片
            canvas.Clear(MacColor.White);
            DrawReportCard(canvas, size, "季度订阅收入", 482900.00);
        });
}

// 2. 导出无限缩放矢量 SVG（同时提供 RenderToSvgBytes / RenderToSvgString / RenderToSvgFile）
string svgMarkup = SkiaSnapshotExporter.RenderToSvgString(
    logicalSize: cardSize,
    draw: (canvas, size) => DrawReportCard(canvas, size, "季度订阅收入", 482900.00));
SkiaSnapshotExporter.RenderToSvgFile(
    outputPath: "exports/kpi-card.svg",
    logicalSize: cardSize,
    draw: (canvas, size) => DrawReportCard(canvas, size, "季度订阅收入", 482900.00));

// 3. 导出多页矢量 PDF（页面尺寸使用 PDF 点，1 pt = 1/72 in；标准 A4 为 595 x 842 pt）
var a4Size = new MacSize(595f, 842f);
var pdfPages = new[]
{
    new MacPdfPage(a4Size, (canvas, size) =>
    {
        canvas.Clear(MacColor.White);
        canvas.DrawText(
            "MacUI.Sharp 季度经营汇总",
            new MacRect(48f, 48f, size.Width - 96f, 36f),
            new MacTextStyle("SF Pro Display", 24f, MacFontWeight.Bold, Color: MacColor.FromHex("#111827")));

        canvas.Save();
        canvas.Translate(48f, 112f);
        DrawReportCard(canvas, cardSize, "第一季度订阅收入", 482900.00);
        canvas.Restore();
    }),
    new MacPdfPage(a4Size, (canvas, size) =>
    {
        canvas.Clear(MacColor.White);
        canvas.DrawText(
            "第 2 页 · 区域明细与趋势",
            new MacRect(48f, 48f, size.Width - 96f, 32f),
            new MacTextStyle("SF Pro Display", 20f, MacFontWeight.SemiBold, Color: MacColor.FromHex("#111827")));

        canvas.Save();
        canvas.Translate(48f, 108f);
        DrawReportCard(canvas, cardSize, "亚太区新增 ARR", 219500.00);
        canvas.Restore();
    })
};

var metadata = new MacPdfMetadata
{
    Title = "2026 Q1 经营报表",
    Author = "MacUI.Sharp Studio",
    Subject = "跨平台原生矢量报表导出",
    Keywords = "MacUI.Sharp, Skia, Vector PDF",
    Creator = "MacUI.Sharp V0.6-RC4",
    RasterDpi = 144f // 仅对无法直接向量化的滤镜效果生效的栅格化 DPI
};

SkiaSnapshotExporter.RenderToPdfFile("exports/quarterly-report.pdf", pdfPages, metadata);
Console.WriteLine($"导出完成：WebP={webpBytes.Length} 字节，SVG={svgMarkup.Length} 字符，PDF={pdfPages.Count} 页");
```
