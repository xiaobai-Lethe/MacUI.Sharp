# 专业开发控件、多语言与实验性 Genie 效果指南

本文介绍 **MacUI.Sharp** 的几项常用进阶功能：**实验性神奇最小化 / 恢复效果（Genie Effect）**、**内置多语言支持（`MacLocalization`）**、**9 个专业开发与工作台控件**（`MacCodeEditor`、`MacPropertyGrid`、`MacSvgIcon`、`MacKeyRecorder`、`MacCascader`、`MacColumnView`、`MacSplitView`、`MacStatusBar`、`MacTrayIcon`）、**`MacScrollViewer` 双向平滑滚动**，以及 **页面、标签页与浮层过渡动画**的使用示例。

文中所有代码示例均兼容 `.NET Framework 4.8` 及 `.NET 8–11`，在 Windows 和 Linux 下表现一致。

![MacUI.Sharp Pro Studio 界面（深色 Liquid Glass 风格）](/images/prostudio-dark.png)

---

## 目录

1. [实验性功能：macOS 神奇最小化 / 恢复效果（Genie Effect）](#_1-实验性功能-macos-神奇最小化-恢复效果-genie-effect)
2. [多语言国际化引擎（`MacLocalization`）](#_2-多语言国际化引擎-maclocalization)
3. [9 个专业开发与工作台控件](#_3-9-个专业开发与工作台控件)
   - [3.1 `MacCodeEditor` — Xcode 多语言代码编辑器](#_3-1-maccodeeditor-—-xcode-多语言代码编辑器)
   - [3.2 `MacPropertyGrid` — Xcode 属性检查器](#_3-2-macpropertygrid-—-xcode-属性检查器)
   - [3.3 `MacSvgIcon` — W3C SVG 路径解析与 26 套预设](#_3-3-macsvgicon-—-w3c-svg-路径解析与-26-套预设)
   - [3.4 `MacKeyRecorder` — macOS 快捷键录制器](#_3-4-mackeyrecorder-—-macos-快捷键录制器)
   - [3.5 `MacCascader` — 多级联毛玻璃选择器](#_3-5-maccascader-—-多级联毛玻璃选择器)
   - [3.6 `MacColumnView` — Finder Miller 多栏浏览器](#_3-6-maccolumnview-—-finder-miller-多栏浏览器)
   - [3.7 `MacSplitView` — 三栏弹簧折叠工作台](#_3-7-macsplitview-—-三栏弹簧折叠工作台)
   - [3.8 `MacStatusBar` — Xcode / Finder 三区状态栏](#_3-8-macstatusbar-—-xcode-finder-三区状态栏)
   - [3.9 `MacTrayIcon` — 原生系统托盘与气泡通知](#_3-9-mactrayicon-—-原生系统托盘与气泡通知)
4. [双向平滑滚动（`MacScrollViewer` + 水平 `MacScrollBar`）](#_4-双向平滑滚动-macscrollviewer-水平-macscrollbar)
5. [页面、标签页与浮层过渡动画](#_5-页面、标签页与浮层过渡动画)
   - [5.1 8 种页面过渡模式（`MacPageTransitionKind`）](#_5-1-8-种页面过渡模式-macpagetransitionkind)
   - [5.2 `MacTransitionContentControl` 页面转场容器](#_5-2-mactransitioncontentcontrol-页面转场容器)
   - [5.3 `MacTabView` 标签页方向感知过渡](#_5-3-mactabview-标签页方向感知过渡)
   - [5.4 浮层、弹窗、主题切换与 `MacConfig.ReduceMotion`](#_5-4-浮层、弹窗、主题切换与-macconfig-reducemotion)

---

## 1. 实验性功能：macOS 神奇最小化 / 恢复效果（Genie Effect）

MacUI.Sharp 在 Windows 与 Linux 上提供了可配置的 **macOS 神奇最小化 / 恢复效果（Genie Effect）** 与 **缩放效果（Scale Effect）**。该功能默认关闭（`MacWindowMinimizeEffect.None`），可通过窗口启动配置或运行时属性按需打开。

![Genie Effect 两阶段 S 曲线网格变形效果](/images/genie-effect.png)

### 1.1 数学原理与核心类型

- **`MacWindowMinimizeEffect`**（`MacUI.Sharp.Abstractions`）：
  - `None`（默认）：不接管动画，直接委托操作系统原生最小化行为；
  - `Genie`：模拟 macOS 两阶段变形——先沿 C¹ 连续升余弦 S 曲线（`0.5 - 0.5 * cos(π * u)`）将窗口左右边缘收拢成漏斗形，再平滑滑入任务栏 / Dock 位置；
  - `Scale`：平滑三次缓动等比缩放与平移进入目标槽位，并带尾段柔化淡出。
- **`MacWindowTransitionOptions`**（挂接于 `MacWindowOptions.TransitionOptions`）：
  - `MinimizeEffect`：初始效果枚举（默认 `None`）；
  - `DurationMs`：单程动画时长（默认 `360` ms，推荐范围 `200–650` ms）；
  - `MeshColumns` / `MeshRows`：三角网格细分密度（默认 `24 × 32`，越高越顺滑）。
- **纯数学求解与 Skia 光栅解耦**：核心库中的 `MacGenieMeshCalculator` 负责全部四方向（`MacDockEdge.Bottom / Top / Left / Right`）索引三角网格计算，`MacUI.Sharp.Skia.MacGenieEffectRenderer` 将窗口快照纹理通过 `SKCanvas.DrawVertices` + 同步轮廓柔和投影直接绘制到复用 BGRA32 位图缓冲。

### 1.2 启动配置与运行时动态控制

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Win32;

using IPlatformHost host = PlatformInfo.IsWindows
    ? new Win32PlatformHost()
    : new LinuxPlatformHost();

// 1. 通过 MacWindowOptions.TransitionOptions 在启动时启用实验性 Genie 效果
var windowOptions = new MacWindowOptions
{
    Title = "MacUI.Sharp Studio",
    Width = 1280,
    Height = 820,
    TransitionOptions = new MacWindowTransitionOptions
    {
        MinimizeEffect = MacWindowMinimizeEffect.Genie,
        DurationMs = 360,
        MeshColumns = 24,
        MeshRows = 32
    }
};

using IPlatformWindow window = host.CreateWindow(windowOptions, new MacPlatformOptions());

// 2. 运行时随时切换效果或调节时长（无需重建窗口）
window.MinimizeEffect = MacWindowMinimizeEffect.Scale;
window.MinimizeEffectDurationMs = 420;
window.MinimizeEffect = MacWindowMinimizeEffect.Genie;

// 3. 在桌面上播放一次“最小化 -> 短暂停留 -> 展开恢复”的预览动画
window.PlayMinimizeEffectPreview();
```

### 1.3 Demo 内置开关与命令行体验

在官方示例程序 `MacUI.Sharp.Demo` 中，可以通过以下方式直接体验：

1. **界面开关**：打开侧边栏第 2 页 **「专业开发与实验室 (Pro Studio)」** 或右上角设置抽屉，开启 **「神奇最小化 / 恢复效果」**，调节时长滑块并点击 **「立即演示神奇效果」**（或直接点击标题栏黄色最小化交通灯按钮）。
2. **命令行预开启**：
   ```bash
   # 预开启实验性 Genie 效果启动 Demo
   dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --genie --page prostudio

   # 预开启 Scale 缩放效果
   dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --scale-effect

   # 离屏导出 2x Retina 神奇效果形变演示 PNG（p = 0.45）
   dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --screenshot-genie out/genie-demo.png
   ```

### 1.4 Windows 与 Linux 平台实现说明

| 平台 | 实现类 | 原生透明叠加与无闪烁机制 |
| :--- | :--- | :--- |
| **Windows (Win32)** | `Win32GenieAnimator` | 创建 `WS_EX_LAYERED` 顶层透明分层窗口并通过 `UpdateLayeredWindow`（预乘 BGRA32 + `AC_SRC_ALPHA`）逐帧上屏；自动通过 `SHAppBarMessage` 识别任务栏所处屏幕边缘（底/顶/左/右）；动画期间临时对主窗口设置 `DWMWA_TRANSITIONS_FORCEDISABLED` 屏蔽系统原生收缩动画，并在首帧可见后调用 `SW_SHOWMINNOACTIVE`，避免切换时闪烁重影。 |
| **Linux (X11)** | `X11GenieAnimator` | 查询 32 位 ARGB TrueColor 视觉（`XMatchVisualInfo`）并创建 `override_redirect` 透明叠加窗口，以 `XCreateImage` / `XPutImage` 60 FPS 呈现网格变形帧；当运行环境缺少 32 位 ARGB 视觉或桌面合成器时安全降级为无操作，自动回退至标准 `XIconifyWindow`。 |

---

## 2. 多语言国际化引擎（`MacLocalization`）

`MacLocalization`（位于 `MacUI.Sharp.Localization`）是内置的轻量级多语言管理类，支持 `.NET Framework 4.8` 及 `.NET 8–11`，可在运行时直接切换简体中文（`zh-CN`）、英文（`en-US`）或自定义语言字典，无需重启窗口。

### 2.1 核心 API 速查

| 成员 | 说明 |
| :--- | :--- |
| `MacLocalization.Current` | 全局共享实例，供全部内置控件与应用代码读取（框架默认 `"en-US"`，可随时切换至 `"zh-CN"`） |
| `CurrentLanguage` | 当前激活的规范化 BCP-47 语言码（如 `"zh-CN"` / `"en-US"`）；变更时自动触发 `LanguageChanged` 事件 |
| `IsChinese` | 当 `CurrentLanguage` 以 `"zh"` 开头时返回 `true` |
| `ToggleChineseEnglish()` | 一键在简体中文（`zh-CN`）与英文（`en-US`）间切换并返回新语言码 |
| `RegisterDictionary(lang, dict)` | 批量注册或增量合并某语言的翻译词典（不会覆盖其他键） |
| `SetTranslation(lang, key, value)` | 动态写入或覆写单条词条 |
| `Get(key, fallback)` / `Format(key, args)` | 按固定回退链解析文案：`CurrentLanguage -> en-US -> fallback -> key` |
| `Pick(zh, en)` | 内联双语快捷选择器（中文环境返回 `zh`，否则返回 `en`） |
| `GetMonthName` / `GetShortWeekdayName` / `FormatMonthYear` | 日历月份、星期缩写及年月标题格式化辅助方法 |

### 2.2 内置控件自动联动覆盖范围

切换 `MacLocalization.Current.CurrentLanguage` 后，以下内置控件的默认按钮文案、占位提示、空态提示、月份星期及表头标签将自动适配目标语言：

- **日历与日期**：`MacCalendar`、`MacDatePicker`、`MacDateRangePicker`（月份名、星期缩写、`今天 / Today`、`清除 / Clear`、区间天数汇总）
- **对话框与引导**：`MacAlertDialog`、`MacTourOverlay`（`下一步 / Next`、`上一步 / Back`、`跳过 / Skip`、`完成 / Finish`）、`MacEmptyState`
- **表格、树与图表**：`MacDataGrid`、`MacTreeView`、`MacTreeDataGrid`、`MacTreeSelect`、`MacVirtualListView`、`MacChart`（`暂无数据 / No Data`、`总计 / Total`、默认系列名）
- **文件与上传**：`MacFileDialogView`（`名称 / 修改日期 / 大小 / 种类`、`个人收藏 / 位置`、`新建文件夹`、`打开 / 保存 / 取消`）、`MacFileUploadDragger`
- **专业控件与搜索**：`MacCodeEditor`、`MacPropertyGrid`、`MacKeyRecorder`、`MacCascader`、`MacColumnView`、`MacStatusBar`、`MacSearchField`

### 2.3 运行时切换与自定义词典实战

```csharp
using MacUI.Sharp.Localization;

MacLocalization loc = MacLocalization.Current;

// 1. 订阅语言变更事件，刷新业务界面文本
loc.LanguageChanged += lang =>
{
    Console.WriteLine($"当前界面语言已切换为: {lang}");
};

// 2. 在中文与英文之间热切换
loc.CurrentLanguage = MacLocalization.ChineseSimplified; // "zh-CN"
Console.WriteLine(loc.FormatMonthYear(2026, 6));         // "2026年6月"
Console.WriteLine(loc.Pick("保存配置", "Save Config"));   // "保存配置"

loc.ToggleChineseEnglish();                              // 切换为 "en-US"
Console.WriteLine(loc.FormatMonthYear(2026, 6));         // "June 2026"

// 3. 注册业务词典或新增第三方语种（例如日语 ja-JP，未翻译键自动回退至 en-US）
loc.RegisterDictionary("zh-CN", new Dictionary<string, string>
{
    ["app.exportReport"] = "导出分析报告",
    ["app.statusSummary"] = "已加载 {0} 条记录"
});

loc.RegisterDictionary("ja-JP", new Dictionary<string, string>
{
    ["common.ok"] = "OK",
    ["common.cancel"] = "キャンセル",
    ["app.exportReport"] = "レポートを書き出す"
});

loc.CurrentLanguage = "ja-JP";
Console.WriteLine(loc.Get("app.exportReport")); // "レポートを書き出す"
Console.WriteLine(loc.Get("common.save"));      // 未定义时自动回退至 en-US -> "Save"
```

---

## 3. 9 个专业开发与工作台控件

### 3.1 `MacCodeEditor` — Xcode 多语言代码编辑器

`MacCodeEditor`（`MacUI.Sharp.Controls`）适用于脚本编辑、配置查看与日志浏览，内置无第三方依赖的词法分析器 `MacCodeSyntaxTokenizer`，配套 Xcode 浅色 / 深色两套语法配色：

- **6 种内置语言**（`MacCodeLanguage`）：`PlainText`、`CSharp`、`Json`、`Xml`、`Markdown`、`Sql`（支持多行块注释与代码围栏跨行状态传播）；
- **常用编辑功能**：等宽行号槽（`ShowLineNumbers`）、当前行柔和底色（`HighlightCurrentLine`）、`() / {} / []` 智能括号匹配高亮（`HighlightMatchingBrackets`）、琥珀色实时搜索词高亮与命中计数（`HighlightQuery` / `HighlightMatchCount`）、百步撤销重做、剪贴板快捷键与**万行级按需虚拟化渲染**（内置 512 行词法缓存）。

```csharp
using MacUI.Sharp.Controls;

var editor = new MacCodeEditor
{
    Height = 280f,
    Language = MacCodeLanguage.CSharp,
    ShowLineNumbers = true,
    HighlightCurrentLine = true,
    HighlightMatchingBrackets = true,
    FontSize = 12.5f,
    TabSize = 4,
    Text = "public sealed class HelloMac\n{\n    public string Run() => \"Genie\";\n}"
};

// 实时搜索高亮并读取匹配总数
editor.HighlightQuery = "Genie";
Console.WriteLine($"匹配数: {editor.HighlightMatchCount}");

editor.CaretMoved += (line, col) =>
    Console.WriteLine($"光标位置: Ln {line + 1}, Col {col + 1} / 共 {editor.LineCount} 行");

// 程序化定位到指定行列（0-based）
editor.SetCaretPosition(line: 2, column: 28);
```

### 3.2 `MacPropertyGrid` — Xcode 属性检查器

`MacPropertyGrid`（`MacUI.Sharp.Controls`）参考 Xcode 右侧 Inspector 检查器设计，支持顶部实时过滤搜索框（`ShowSearchBox`）、可折叠分类标题栏（`ToggleCategory`）、底部当前属性说明区（`ShowDescriptionFooter`）以及 **7 种行内编辑器（`MacPropertyKind`）**：

| `MacPropertyKind` | 行内编辑器表现 | 典型值类型 |
| :--- | :--- | :--- |
| `Text` | 双击/点击就地编辑文本框（带光标与回车提交） | `string` |
| `Number` | 数值显示 + 内联步进微调器（受 `MinValue`/`MaxValue`/`Step` 约束） | `float` / `double` / `int` |
| `Toggle` | 迷你苹果胶囊开关 | `bool` |
| `Choice` | 选项胶囊，点击在 `Choices` 候选列表中循环切换 | `string` |
| `Color` | 苹果色板色块，点击按 `ColorPalette` 切换并触发 `ColorEditRequested` | `MacColor` |
| `Slider` | 紧凑内联滑块 + 右侧带单位（`Unit`）实时数值读数 | `float` / `double` |
| `ReadOnly` | 只读等宽/语义信息展示行 | 任意对象 |

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

var grid = new MacPropertyGrid
{
    Height = 320f,
    ShowSearchBox = true,
    ShowDescriptionFooter = true,
    LabelColumnRatio = 0.42f
};

grid
    .AddItem(new MacPropertyItem("title", "组件标题", "常规", MacPropertyKind.Text, "Liquid Glass Card",
        description: "显示在卡片顶部的标题文案"))
    .AddItem(new MacPropertyItem("radius", "圆角半径", "几何", MacPropertyKind.Slider, 14f,
        minValue: 0f, maxValue: 32f, step: 1f, unit: "pt"))
    .AddItem(new MacPropertyItem("border", "描边宽度", "几何", MacPropertyKind.Number, 1.0f,
        minValue: 0.5f, maxValue: 4f, step: 0.5f, unit: "px"))
    .AddItem(new MacPropertyItem("glass", "启用液态玻璃", "外观", MacPropertyKind.Toggle, true))
    .AddItem(new MacPropertyItem("preset", "阴影级别", "外观", MacPropertyKind.Choice, "Soft",
        choices: new[] { "None", "Soft", "Elevated", "Floating" }))
    .AddItem(new MacPropertyItem("tint", "强调着色", "外观", MacPropertyKind.Color, MacColor.FromHex("#007AFF")))
    .AddItem(new MacPropertyItem("engine", "渲染引擎", "诊断", MacPropertyKind.ReadOnly, "SkiaSharp 3.119", isReadOnly: true));

grid.PropertyValueChanged += (item, newVal) =>
    Console.WriteLine($"属性 [{item.Key}] 已更新为: {newVal}");

// 程序化更新属性值或折叠分类
grid.SetPropertyValue("radius", 18f);
grid.SetCategoryCollapsed("诊断", collapsed: true);
```

### 3.3 `MacSvgIcon` — W3C SVG 路径解析与 26 套预设

`MacSvgIcon`（`MacUI.Sharp.Controls`）内置纯 C# 零依赖 **W3C SVG `d` 路径解析器（`MacSvgPathParser`）**，完整支持 `M/m`、`L/l`、`H/h`、`V/v`、`C/c`、`S/s`、`Q/q`、`T/t`、`A/a`（椭圆弧精确转三次贝塞尔曲线）与 `Z/z` 指令，同时提供 **26 套 24×24 SF Symbols 风格内置预设（`MacSvgPresets`）**：

`Sparkles`、`Command`、`Layers`、`Cpu`、`Globe`、`Shield`、`Terminal`、`Code`、`Folder`、`FileCode`、`Palette`、`Sliders`、`Search`、`Bell`、`Heart`、`Star`、`Bolt`、`Cloud`、`Lock`、`Unlock`、`Play`、`Pause`、`Camera`、`Compass`、`Rocket`、`CheckCircle`。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

// 1. 使用内置 MacSvgPresets（默认描边模式 UseStrokeMode = true）
var rocketIcon = new MacSvgIcon(nameof(MacSvgPresets.Rocket), iconSize: 36f)
{
    UseStrokeMode = true,
    StrokeColor = MacColor.FromHex("#007AFF"),
    StrokeWidth = 1.8f,
    RotationDegrees = 15f
};

// 2. 使用原始 W3C SVG PathData + 渐变实心填充
var customBadge = new MacSvgIcon("M12 2L15 9L22 10L17 15L18 22L12 18.5L6 22L7 15L2 10L9 9Z", iconSize: 40f)
{
    ViewBoxSize = new MacSize(24f, 24f),
    UseStrokeMode = false,
    GradientBrush = MacLinearGradientBrush.Vertical(
        MacColor.FromHex("#5AC8FA"),
        MacColor.FromHex("#007AFF"))
};
```

### 3.4 `MacKeyRecorder` — macOS 快捷键录制器

`MacKeyRecorder`（`MacUI.Sharp.Controls`）类似 macOS 系统设置中的快捷键录入框：点击进入录制态时显示脉冲焦点环，按下组合键即渲染立体键帽（如 `⌘` `⇧` `K`），按 `Esc` 取消、按 `Backspace` 或点击右侧圆形 `×` 清除，并可切换 macOS 符号与 Windows/Linux 文本风格（`UseMacSymbols`）。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

var shortcutRecorder = new MacKeyRecorder(
    initialGesture: new MacKeyGesture(MacKey.K, MacKeyModifiers.Meta | MacKeyModifiers.Shift),
    controlSize: ControlSize.Regular)
{
    RequireModifier = true, // 要求至少包含一个修饰键
    UseMacSymbols = true,   // true -> "⌘⇧K"；false -> "Shift+Cmd+K"
    AllowClear = true
};

shortcutRecorder.GestureChanged += gesture =>
{
    string display = gesture.IsEmpty ? "(未绑定)" : gesture.FormatDisplay(shortcutRecorder.UseMacSymbols);
    Console.WriteLine($"快捷键更新: {display}");
};
```

### 3.5 `MacCascader` — 多级联毛玻璃选择器

`MacCascader`（`MacUI.Sharp.Controls`）在凹陷触发胶囊中展示已选层级路径（如 `中国 / 上海 / 浦东新区`），点击后通过 `MacPopupLayer` 展开 2..N 栏并排毛玻璃级联菜单，支持**实时搜索过滤（`IsSearchable`）**、**悬停即展开下级（`ExpandOnHover`）**、**选中非叶子项即变更（`ChangeOnSelect`）** 以及完整方向键导航。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Theme;

var regionCascader = new MacCascader("请选择省/市/区...", ControlSize.Regular)
{
    IsSearchable = true,
    ExpandOnHover = true,
    AllowClear = true,
    Separator = " / ",
    ColumnWidth = 168f
};

var cn = new MacCascaderNode("cn", "中国", MacIconGlyph.Overview)
    .AddChild(new MacCascaderNode("sh", "上海", MacIconGlyph.Folder)
        .AddChild("pudong", "浦东新区", MacIconGlyph.Sparkles)
        .AddChild("xuhui", "徐汇区", MacIconGlyph.Layers))
    .AddChild(new MacCascaderNode("gd", "广东", MacIconGlyph.Folder)
        .AddChild("nanshan", "深圳 · 南山区", MacIconGlyph.Sparkles));

regionCascader.AddOption(cn);
regionCascader.SelectByValues(new[] { "cn", "sh", "pudong" });

regionCascader.SelectionChanged += path =>
    Console.WriteLine($"级联路径: {regionCascader.DisplayText} (深度 {path.Count})");
```

### 3.6 `MacColumnView` — Finder Miller 多栏浏览器

`MacColumnView`（`MacUI.Sharp.Controls`）参考 macOS Finder 的 Miller Columns 多栏浏览模式（`NSBrowser`）实现：每一级目录独立垂直滚动、1px 极细竖线分隔、父路径呈柔和次级高亮而当前激活列呈系统强调色高亮；选中叶节点时最右侧自动显示 **元信息预览栏（`ShowPreviewColumn`）**，支持方向键切换与横向滚动。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

var finderColumns = new MacColumnView
{
    Height = 260f,
    ColumnWidth = 180f,
    PreviewColumnWidth = 230f,
    RowHeight = 26f,
    ShowPreviewColumn = true
};

var srcRoot = new MacColumnItem("src", "src", "源码根目录", MacIconGlyph.Folder, isFolder: true)
    .AddChild(new MacColumnItem("controls", "Controls", "控件模块", MacIconGlyph.Folder, isFolder: true)
        .AddChild(new MacColumnItem("editor", "MacCodeEditor.cs", "C# 源文件", MacIconGlyph.Sparkles,
                isFolder: false, accentTag: MacColor.FromHex("#007AFF"))
            .WithMetadata("类型", "Xcode 代码编辑器")
            .WithMetadata("大小", "94 KB")
            .WithMetadata("目标框架", "net48; net8–11")));

finderColumns.AddRootItem(srcRoot);
finderColumns.SelectByIds(new[] { "src", "controls", "editor" });

finderColumns.SelectionChanged += path =>
    Console.WriteLine($"当前选中: {finderColumns.SelectedItem?.Title}");
finderColumns.ItemActivated += item =>
    Console.WriteLine($"双击/回车打开: {item.Title}");
```

### 3.7 `MacSplitView` — 三栏弹簧折叠工作台

`MacSplitView`（位于 **`MacUI.Sharp.Layout`**）参考 Apple `NSSplitViewController` 设计，支持水平或垂直方向的 **2 栏 / 3 栏布局（`LeadingPane`、`MiddlePane`、`TrailingPane`）**，自带可拖拽细分割条、各栏独立最小/最大宽度限制以及由 `MacSprings.Smooth` 驱动的弹簧折叠/展开过渡。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;

var splitView = new MacSplitView(MacOrientation.Horizontal)
{
    Height = 320f,
    LeadingWidth = 180f,
    MinLeadingWidth = 120f,
    MaxLeadingWidth = 280f,
    MiddleWidth = 240f,
    MinMiddleWidth = 160f,
    MaxMiddleWidth = 360f,
    MinTrailingWidth = 220f,
    AnimateCollapse = true,
    LeadingPane = new MacLabel("左侧导航栏"),
    MiddlePane = new MacLabel("中间列表栏"),
    TrailingPane = new MacLabel("右侧详情工作区")
};

splitView.PaneSizesChanged += (leading, middle, trailing) =>
    Console.WriteLine($"三栏宽度: {leading:0} / {middle:0} / {trailing:0} px");

// 平滑弹簧折叠/展开左栏与中间栏
splitView.ToggleLeading();
splitView.SetMiddleCollapsed(collapsed: true, animate: true);
```

### 3.8 `MacStatusBar` — Xcode / Finder 三区状态栏

`MacStatusBar`（`MacUI.Sharp.Controls`）提供 26–28pt 高度的经典 macOS 底部状态栏，包含左/中/右三区声明式状态项（支持语义状态点 `StatusDotColor`、图标与点击交互）、三个自定义控件插槽（`LeftSlot` / `CenterSlot` / `RightSlot`）、内置紧凑**缩放滑块与百分比控制（`ShowZoomControl`）** 以及**忙碌旋转进度指示（`IsBusy` + `ActivityText`）**。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

var statusBar = new MacStatusBar
{
    ShowZoomControl = true,
    MinZoomPercent = 50,
    MaxZoomPercent = 200,
    ZoomStep = 25,
    ZoomPercent = 100,
    IsBusy = true,
    ActivityText = "正在索引项目..."
};

statusBar
    .AddLeftItem("branch", "main", MacIconGlyph.Layers,
        statusDotColor: MacColor.FromHex("#34C759"),
        onClick: () => Console.WriteLine("切换 Git 分支"))
    .AddCenterItem("summary", "MacUI.Sharp · 125 控件", MacIconGlyph.Sparkles)
    .AddRightItem("encoding", "UTF-8", onClick: () => Console.WriteLine("更改编码"));

statusBar.ZoomChanged += zoom => Console.WriteLine($"画布缩放: {zoom}%");

// 动态更新状态项文案与忙碌状态
statusBar.UpdateItemText("summary", "构建通过 · 0 警告");
statusBar.IsBusy = false;
```

### 3.9 `MacTrayIcon` — 原生系统托盘与气泡通知

`MacTrayIcon`（位于 **`MacUI.Sharp.Abstractions`**）提供跨平台原生桌面通知区域托盘图标与右键菜单控制：

- **Windows**：`Win32PlatformHost` 自动注册 `Win32TrayIcon`，基于 `Shell_NotifyIconW`、独立 `HWND_MESSAGE` 回调窗口与原生 `TrackPopupMenuEx` 右键菜单，完整支持气球通知（`NIF_INFO`）；
- **Linux**：`LinuxPlatformHost` 自动注册 `LinuxTrayIcon`，安全跟踪托盘状态并在图形桌面会话中通过 `notify-send` 发送系统通知；
- **无头 / 单元测试**：自动降级为 `HeadlessTrayIconBackend`，支持 `TriggerMenuItem(index)` 与 `NotificationSent` 断言，不会改动宿主机系统托盘状态。

```csharp
using MacUI.Sharp.Abstractions;

// 传入当前主窗口的 NativeHandle（须在程序退出前 Dispose）
using var trayIcon = new MacTrayIcon(window.NativeHandle)
{
    Tooltip = "MacUI.Sharp Studio"
};

trayIcon
    .AddMenuItem("显示主窗口", () => Console.WriteLine("恢复主窗口"))
    .AddMenuItem("启用神奇效果", () => window.MinimizeEffect = MacWindowMinimizeEffect.Genie, isChecked: true)
    .AddSeparator()
    .AddMenuItem("退出", () => host.RequestExit());

trayIcon.Clicked += () => Console.WriteLine("单击托盘图标");
trayIcon.DoubleClicked += () => Console.WriteLine("双击托盘图标");

trayIcon.Show();
trayIcon.ShowNotification("构建完成", "全部目标框架已编译通过，0 警告。");
```

---

## 4. 双向平滑滚动（`MacScrollViewer` + 水平 `MacScrollBar`）

`MacScrollViewer` 与 `MacScrollBar` 支持 **水平 + 垂直双向滚动**，并内置基于指数阻尼（`1 - exp(-14 * dt)`）的平滑滚轮动画：

- **双向滚轮与快捷键**：支持触摸板双轴滚动（`DeltaX` / `DeltaY`），在普通鼠标上按住 **`Shift + 垂直滚轮`** 即可自动映射为水平滚动；
- **交角自动避让**：当垂直与水平悬浮滚动条同时可见时，自动在右下角预留 `12 DIP` 净空避免胶囊重叠；
- **按需唤醒与独立复用**：`MacScrollBar` 通过 `Orientation = MacOrientation.Horizontal` 即可作为独立水平滑轨使用，并与 `MacScrollViewer.ScrollOffsetChanged` 双向联动。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;

// 1. 双向平滑滚动视口（容纳宽大画布或宽表格）
var blueprintScroll = new MacScrollViewer
{
    Height = 260f,
    HorizontalScrollEnabled = true,
    VerticalScrollEnabled = true,
    SmoothScrolling = true,         // 启用指数阻尼平滑滚动
    ShowScrollBar = true,
    ShowHorizontalScrollBar = true,
    Content = wideCanvasElement
};

blueprintScroll.ScrollOffsetChanged += (x, y) =>
    Console.WriteLine($"视口偏移: X={x:0}, Y={y:0}");

// 平滑滚动动画跳转，或即时定位
blueprintScroll.SmoothScrollTo(offsetX: 180f, offsetY: 120f);
// blueprintScroll.ScrollTo(0f, 0f);

// 2. 独立水平 MacScrollBar（可与自定义画布或视口同步）
var horizontalBar = new MacScrollBar
{
    Orientation = MacOrientation.Horizontal,
    AutoHide = false,
    ViewportSize = 320f,
    ExtentSize = 960f,
    Offset = 0f,
    Height = 10f
};

horizontalBar.OffsetChanged += offset =>
    blueprintScroll.ScrollTo(offset, blueprintScroll.ScrollOffsetY);
```

---

## 5. 页面、标签页与浮层过渡动画

MacUI.Sharp 基于 `IMacCanvas.SaveLayer(float opacity, MacRect? bounds)` 渲染API构建了统一的苹果风格转场动效体系，覆盖内容页切换、标签页滑动、模态浮层与弹出层入场、以及浅色/深色主题柔化过渡，并内置无障碍“减弱动态效果”开关。

### 5.1 8 种页面过渡模式（`MacPageTransitionKind`）

`MacPageTransitionKind`（位于 `MacUI.Sharp.Animation`）提供 8 种预设模式，由无状态求值器 `MacPageTransitionEvaluator` 统一计算离场/入场透明度、位移与缩放：

| 模式 | 视觉表现 | 适用场景 |
| :--- | :--- | :--- |
| `None` | 立即切换，无动画开销 | 极速刷新的工具面板或关闭动效 |
| `CrossFade` | 三次缓入缓出透明度交叉淡入淡出 | 侧边栏同级页面柔和切换 |
| `SlideHorizontal` | 方向感知水平推入与淡出（前进/后退自动反向） | 标签页、向导步骤条与水平分页 |
| `SlideVertical` | 经典 macOS 系统设置轻盈纵向滑入与淡出 | 设置分组页、详情视图切换（默认全局模式） |
| `ZoomFade` | 新页面 `0.95 -> 1.0` 放大淡入，旧页面 `1.0 -> 1.03` 轻扩淡出 | 卡片展开、概览页切入详情 |
| `SpringReveal` | 带 `EaseOutBack` 轻微过冲回弹的弹簧纵向揭示与缩放 | 现代 Liquid Glass 仪表盘与亮点内容页 |
| `ScalePush` | iOS / macOS 导航栈景深推入：旧页面微缩退后至 `0.94`，新页面侧滑覆盖 | 多级主从导航、进入子页与返回上级 |
| `FlipFade` | 水平微幅卡片翻转（`scaleX` 折叠/展开）叠合交叉淡化 | 对比视图、正反面信息面板切换 |

### 5.2 `MacTransitionContentControl` 页面转场容器

`MacTransitionContentControl`（`MacUI.Sharp.Controls`）是带转场编排的内容宿主容器。它在转场期间自动隔离离场视图的指针命中测试（`HitTest` 仅路由到新页面），并在快速连续切换时立即清理旧离场节点，避免子节点泄漏：

```csharp
using MacUI.Sharp.Animation;
using MacUI.Sharp.Controls;

var pageHost = new MacTransitionContentControl(initialPage)
{
    Transition = MacPageTransitionKind.ScalePush,
    DurationSeconds = 0.28,       // 支持范围 0.06..1.5 秒
    TransitionDistance = 42f,     // 位移距离 4..240 DIP
    FollowGlobalConfig = false    // 设为 true 时自动跟随 MacConfig.DefaultPageTransition
};

pageHost.TransitionCompleted += () =>
    Console.WriteLine("页面转场已完成");

// 按指定方向切换（也可直接赋值 pageHost.Content = detailPage）
pageHost.TransitionTo(detailPage, MacTransitionDirection.Forward);

// 返回上一页，并临时覆写本次转场样式与时长
pageHost.TransitionTo(
    overviewPage,
    MacTransitionDirection.Backward,
    overrideTransition: MacPageTransitionKind.SlideHorizontal,
    overrideDurationSeconds: 0.22);

// 若需立即定格到最终状态（例如单元测试或截图导出）
pageHost.SnapTransition();
```

### 5.3 `MacTabView` 标签页方向感知过渡

`MacTabView` 在切换标签页时，除了顶部分段器滑块的弹簧过渡外，内容区默认自动播放 `SlideHorizontal`（`0.24s`）动画，并根据索引增大或减小自动选择 `Forward` / `Backward` 方向：

```csharp
using MacUI.Sharp.Animation;
using MacUI.Sharp.Controls;

var tabs = new MacTabView
{
    ContentTransition = MacPageTransitionKind.SlideHorizontal,
    TransitionDurationSeconds = 0.24
};

tabs.AddTab("general", "通用", generalPane)
    .AddTab("appearance", "外观", appearancePane)
    .AddTab("shortcuts", "快捷键", shortcutsPane);

// 向右切换自动前进滑入，向左切换自动反向滑入
tabs.SelectTab(1);
tabs.SelectTab(0);

// 立即跳过当前标签切换与分段滑块动画
tabs.SnapAnimation();
```

### 5.4 浮层、弹窗、主题切换与 `MacConfig.ReduceMotion`

窗口级浮层、弹出菜单与外观切换均默认开启动画，并在完成后自动回落为空闲态（不额外占用按需渲染 CPU）：

- **模态浮层（`MacWindowRoot`）**：`ShowOverlay` / `DismissOverlay` 默认开启 `EnableOverlayAnimations = true`。`MacSheet` 呈顶部柔和下拉入场与上收离场，`MacAlertDialog` 及自定义浮层呈弹簧缩放（`0.93 -> 1.0`）与遮罩淡入淡出。调用 `DismissOverlay()` 后 `ActiveOverlay` 立即置为 `null`（不会阻塞交互判断），同时视觉平滑退出；可调用 `root.SnapTransitions()` 立即定格。
- **浮动弹出层（`MacPopupLayer`）**：右键菜单、下拉列表与气泡弹出时自带 `0.16s` 轻盈浮现动效（`scale 0.96 -> 1.0` + 透明淡入），调用 `popupLayer.SnapAnimations()` 可瞬间完成。
- **主题切换柔化遮罩**：运行时切换浅色 / 深色或 Classic / Liquid Glass 时，`MacWindowRoot` 默认绘制 `0.22s` 旧背景色淡出柔化层，可通过 `MacConfig.EnableThemeTransition = false` 单独关闭。
- **全局转场配置与减弱动态效果（`MacConfig`）**：将 `MacConfig.ReduceMotion = true`（或 `MacConfig.AnimationEnabled = false`）后，所有页面转场、标签页过渡、浮层入离场、弹窗浮现及主题柔化层均会立即直切，完全零动画延迟：

```csharp
using MacUI.Sharp.Animation;
using MacUI.Sharp.Facades;

// 1. 配置全局默认页面转场样式与时长（供 FollowGlobalConfig = true 的容器继承）
MacConfig.PageTransitionChanged += (kind, duration) =>
    Console.WriteLine($"全局转场更新: {kind} ({duration:0.00}s)");
MacConfig.SetPageTransition(MacPageTransitionKind.SpringReveal, durationSeconds: 0.30);

// 2. 开启/关闭主题切换柔化过渡
MacConfig.EnableThemeTransition = true;

// 3. 开启无障碍“减弱动态效果”，所有转场与浮层立即直切
MacConfig.ReduceMotionChanged += reduced =>
    Console.WriteLine($"减弱动态效果: {reduced}");
MacConfig.ReduceMotion = true;
```

---

## 延伸阅读

- [125 控件参考指南](./controls-guide.md) — 13 类控件速查表与代码示例
- [主题系统、国际化与渲染缓存](./theming-and-liquid-glass.md) — Liquid Glass、OKLCH 配色计算与 `SquirclePathCache`
- [平台后端与 GPU 降级深度解析](../development/platform-backends.md) — `Win32GenieAnimator`、`X11GenieAnimator`、Win32 `Imm32` / Linux `XIM` 与托盘底层原理
- [常见问题与排错手册](../help/faq-and-troubleshooting.md) — Genie 效果、IME 输入法、按需渲染与 `.NET 4.8` 排错
