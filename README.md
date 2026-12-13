<div align="center">

<h1>MacUI.Sharp</h1>

<p>
  <strong>为 Windows 与 Linux 桌面打造的写实级 Apple macOS UI 框架（C# / .NET）</strong><br/>
  完整复刻 <strong>Classic（macOS Sequoia 经典磨砂）</strong> 与 <strong>Liquid Glass（macOS 26 Tahoe 液态玻璃）</strong> 双视觉代际<br/>
  内置 <strong>125 个原生质感控件与布局容器</strong> · <strong>13+ 核心基础设施引擎</strong> · <strong>原生 CJK IME</strong> · <strong>实验性 macOS 神奇效果（Genie Effect）</strong>
</p>

<p>
  <a href="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/ci.yml">
    <img src="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/ci.yml/badge.svg" alt="CI Build" />
  </a>
  <a href="https://xiaobai-Lethe.github.io/MacUI.Sharp/">
    <img src="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/docs.yml/badge.svg" alt="Docs / Wiki" />
  </a>
  <a href="Directory.Build.props">
    <img src="https://img.shields.io/badge/Version-1.0.0--rc.1-007AFF?style=flat-square" alt="Version 1.0.0-rc.1" />
  </a>
  <a href="#support-matrix">
    <img src="https://img.shields.io/badge/TFMs-net48%20%7C%20net8.0%20%7C%20net9.0%20%7C%20net10.0%20%7C%20net11.0-34C759?style=flat-square" alt="TFMs net48 | net8.0 | net9.0 | net10.0 | net11.0" />
  </a>
  <a href="#controls-panorama">
    <img src="https://img.shields.io/badge/Controls-125%20Controls-AF52DE?style=flat-square" alt="125 Controls" />
  </a>
  <a href="#build-and-demo">
    <img src="https://img.shields.io/badge/Tests-2%2C065%20Passed%20(5%20TFMs)-30B0C7?style=flat-square" alt="2,065 Passed (5 TFMs)" />
  </a>
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-MIT-5856D6?style=flat-square" alt="MIT License" />
  </a>
</p>

<p>
  <strong>简体中文</strong> ·
  <a href="README.en.md">English</a> ·
  <a href="https://xiaobai-Lethe.github.io/MacUI.Sharp/">在线文档 / Wiki</a> ·
  <a href="docs/usage/controls-guide.md">125 控件百科</a> ·
  <a href="docs/usage/pro-controls-and-genie.md">专业控件与神奇效果</a> ·
  <a href="CHANGELOG.md">更新日志</a> ·
  <a href="CONTRIBUTING.md">贡献指南</a>
</p>

</div>

---

## 2× Retina 实机视觉画廊

<p align="center">
  <img src="docs/public/images/studio-overview-light.png" alt="MacUI.Sharp Studio — 14-Page Panoramic Bilingual Showcase (Light Liquid Glass)" width="100%" />
  <br/>
  <sub><strong>MacUI.Sharp Studio 14 页中英双语全景演示</strong> — 100% 覆盖全部 125 个控件，支持实时浅色/深色、Classic/Liquid Glass、8 种强调色、语言热切换与实验性神奇效果</sub>
</p>

<table>
  <tr>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/genie-effect.png" alt="Experimental macOS Genie Effect (32x44 S-Curve Mesh)" width="100%" />
      <br/>
      <strong>实验性 macOS 神奇效果（Genie Effect）</strong><br/>
      <sub><code>MacGenieEffectRenderer</code> 32×44 升余弦 S 曲线网格变形 + Win32 <code>WS_EX_LAYERED</code> / Linux X11 32-bit ARGB 叠加层与任务栏停靠边自动探测</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/prostudio-dark.png" alt="Pro Studio Dark Liquid Glass — CodeEditor, PropertyGrid, ColumnView, SvgIcon" width="100%" />
      <br/>
      <strong>Pro Studio 深色液态玻璃工作台</strong><br/>
      <sub>内置 <code>MacCodeEditor</code>、<code>MacPropertyGrid</code>、Finder <code>MacColumnView</code>、<code>MacSplitView</code>、<code>MacKeyRecorder</code>、<code>MacSvgIcon</code> 与 <code>MacStatusBar</code></sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/pickers-zh.png" alt="Localized Simplified Chinese Calendar & Pickers" width="100%" />
      <br/>
      <strong>原生简体中文本地化日历与选择器套件</strong><br/>
      <sub>由 <code>MacLocalization.Current</code> 驱动实时中/英切换，全面覆盖 <code>MacCalendar</code>、<code>MacDateRangePicker</code>、<code>MacTimePicker</code> 与 OKLCH <code>MacColorPicker</code></sub>
    </td>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/charts-dark.png" alt="Apple Health Charts & Data Visualization (Dark Mode)" width="100%" />
      <br/>
      <strong>Apple Health 风格矢量图表与深色工作区</strong><br/>
      <sub>六合一原生 <code>MacChart</code>（Line / Area / Bar / StackedBar / Pie / Donut）、10 万行虚拟化网格与 Xcode 四区停靠 <code>MacDockWorkspace</code></sub>
    </td>
  </tr>
</table>

<details>
<summary>查看更多 2× Retina 截图（Pro Studio 浅色液态玻璃 &amp; Xcode 四区工作区）</summary>
<br/>
<table>
  <tr>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/prostudio-light.png" alt="Pro Studio Light Liquid Glass" width="100%" />
      <br/>
      <sub><strong>Pro Studio 浅色液态玻璃</strong> — 多栏 Finder 分栏、代码编辑器与属性检查器</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/workspace-dark.png" alt="Xcode Four-Zone Dock Workspace & Finder Dialog & iMessage Chat" width="100%" />
      <br/>
      <sub><strong>Xcode 风格四区工作区</strong> — <code>MacDockWorkspace</code>、<code>MacFileDialogView</code> 与 <code>MacChatView</code></sub>
    </td>
  </tr>
</table>
</details>

---

## 核心视觉与工程亮点

- 🎨 **双代际 Apple 视觉语言实时热切换**：在 **Classic（macOS Sequoia 经典磨砂）** 与 **Liquid Glass（macOS 26 Tahoe 液态玻璃）** 以及浅色 / 深色外观之间无缝即时切换，支持真实高斯背景模糊（`DrawBackdropBlur`）、顶部镜面折射高光边（`TopSpecularHighlight`）与微粒蚀刻玻璃质感。
- 📐 **真 G² 连续曲率 Apple Squircle 与有界 LRU 资源缓存**：由 `SquirclePathBuilder` 生成无曲率折痕的苹果超椭圆路径，配合线程安全的有界 LRU `SquirclePathCache` 与全局共享 `FrostedGrainShaderCache` 消除逐帧原生对象分配。
- 🌈 **OKLCH 感知均匀色彩引擎与 120Hz RK4 弹簧物理**：内置 `OklchColorMath`（`sRGB ↔ Linear ↔ LMS ↔ OKLab ↔ OKLCH`）驱动全部 **8 种苹果强调色** 并自动 ChromaCap 平衡对比度；`SpringAnimation`（`Snappy` / `Smooth` / `Bouncy` / `Gentle`）采用子步 RK4 积分与可逆缓动，高帧率与帧抖动下均稳定不发散。
- ⚡ **保留式增量布局与按需空载休眠（P0 性能引擎）**：基于 `IsMeasureDirty` / `IsArrangeDirty` 增量脏标记跳过未变更子树的重复测量与排列，并启用 `RenderOnDemand` 空载休眠机制，静止桌面窗口近乎零 CPU/GPU 占用。
- 🈳 **真实 Skia `SKFont` 中日韩精确排版与原生双平台 IME**：`SkiaTextMeasurer` 提供基于真实字形的 CJK 逐字断行与高精度文本测量；深度集成 Windows 原生 **`Imm32`**（支持 Per-Monitor V2 DPI 感知候选框实时跟随）与 Linux 原生 **`XIM`**（`Xutf8LookupString`），并在 `MacTextField` / `MacTextArea` / `MacCodeEditor` 中提供内联预编辑（Pre-Edit）下划线渲染。
- 🌐 **内建运行时多语言引擎（`MacLocalization.Current`）**：开箱支持 `zh-CN` / `en-US` 实时热切换与自定义词典扩展，内置控件（`MacCalendar`、`MacDateRangePicker`、`MacFileDialogView`、`MacTourOverlay`、`MacChart`、`MacDataGrid` 等）零硬编码英文，自动响应语言变更。
- 🧭 **双向平滑滚动与 10 万行 O(1) 虚拟化**：`MacScrollViewer` 与横向/纵向 `MacScrollBar` 支持平滑惯性双向滚动；`MacVirtualizingViewport` 支撑 10 万行级 `MacDataGrid`、`MacTreeDataGrid` 与 `MacVirtualListView` 丝滑浏览。
- ✨ **实验性 macOS 神奇效果（Genie Effect）与原生系统托盘**：`MacGenieEffectRenderer`（`MacWindowMinimizeEffect.Genie` / `Scale`）结合 Win32 `WS_EX_LAYERED` `UpdateLayeredWindow` 与 Linux X11 32-bit ARGB 透明叠加层，自动探测任务栏 / Dock 停靠边；内置 `MacTrayIcon` 跨平台原生系统托盘（Win32 `Shell_NotifyIconW` / Linux 通知区）。
- 🛠️ **9 大专业级开发、Finder 与系统控件**：涵盖多级联选择器 `MacCascader`、Finder 分栏视图 `MacColumnView`（Miller Columns）、多窗格分割容器 `MacSplitView`、快捷键录制器 `MacKeyRecorder`、IDE 状态栏 `MacStatusBar`、语法高亮代码编辑器 `MacCodeEditor`、分组属性检查器 `MacPropertyGrid`、W3C SVG 路径解析图标 `MacSvgIcon`（内置 26 个 SF 风格预设）以及系统托盘 `MacTrayIcon`。
- 🛡️ **零第三方窗口库依赖、GPU 黑名单自动降级与 2,065 项无头测试**：直连 Win32 与 Linux X11，内置 `GpuDriverBlacklist`（自动拦截 `llvmpipe` / `SVGA3D` / `softpipe` / `Microsoft Basic Render Driver` 并安全回退 CPU 软件光栅化）；基于 `IMacCanvas` 解耦，在 5 个 TFM 上全部通过 **2,065 项自动化测试（413 × 5 TFMs，0 失败，`-p:TreatWarningsAsErrors=true` 0 警告）**。

---

<a id="support-matrix"></a>

## 严格 5-TFM 与双桌面平台支持矩阵

MacUI.Sharp 专注企业与现代桌面应用开发，**严格锁定以下 5 个目标框架（不包含 `netstandard2.0`）**，单一代码库全量通过编译零警告与 2,065 项跨 TFM 单元测试验证：

| 目标框架 (TFM) | Windows (Win32) | Linux (X11) | 验证状态 | 特性与工程说明 |
| :--- | :---: | :---: | :---: | :--- |
| **`net48`** (`.NET Framework 4.8`) | ✅ 原生运行 | 🔧 跨平台编译 | ✅ 413 Passed | 内置 `ReferenceAssemblies.net48`、`CompilerPolyfills` 与 `MathHelper`，助力存量企业 WinForms/WPF 应用零运行时升级直通现代 macOS 体验 |
| **`net8.0`** (LTS) | ✅ 原生运行 | ✅ 原生运行 | ✅ 413 Passed | 长期支持版本推荐选择，支持裁剪/现代 GC 优化 |
| **`net9.0`** | ✅ 原生运行 | ✅ 原生运行 | ✅ 413 Passed | 全量渲染管线、IME、Genie 网格与控件测试通过 |
| **`net10.0`** (LTS) | ✅ 原生运行 | ✅ 原生运行 | ✅ 413 Passed | 新一代长期支持版本全特性同步验证 |
| **`net11.0`** | ✅ 原生运行 | ✅ 原生运行 | ✅ 413 Passed | 前沿 .NET 运行时零警告率先适配 |

---

## 分层渲染、IME、Genie 与 GPU 降级架构

```mermaid
flowchart LR
    Core["MacUI.Sharp 核心控件树<br/>125 个 MacElement 控件与布局容器<br/>13+ 核心引擎 · MacLocalization · MacTrayIcon<br/>增量脏布局 (IsMeasureDirty / IsArrangeDirty)<br/>MacGenieMeshCalculator · IMacCanvas 解耦"]

    Skia["MacUI.Sharp.Skia<br/>SkiaMacCanvas · SquirclePathBuilder<br/>SquirclePathCache (LRU) · FrostedGrainShaderCache<br/>SkiaTextMeasurer (SKFont CJK) · BackdropBlur<br/>MacGenieEffectRenderer · SkiaImageCache"]

    subgraph Win["Windows 原生后端 (MacUI.Sharp.Win32)"]
        W1["1. ANGLE EGL → D3D11<br/>(av_libGLESv2.dll)"] --> W2["2. 原生 WGL<br/>(opengl32.dll)"]
        W2 --> W3["3. Vulkan 探测<br/>(可选 EnableVulkan)"]
        W3 --> W4["4. GDI DIBSection<br/>(CPU 软件兜底)"]
        WC["Win32Clipboard · Imm32 CJK IME (DPI 跟随)<br/>Win32GenieAnimator (WS_EX_LAYERED)<br/>Win32TrayIcon (Shell_NotifyIconW) · Per-Monitor V2 DPI"]
    end

    subgraph Lin["Linux 原生后端 (MacUI.Sharp.Linux)"]
        L1["1. EGL<br/>(libEGL.so.1)"] --> L2["2. GLX<br/>(libGL.so.1)"]
        L2 --> L3["3. Vulkan 探测<br/>(可选 EnableVulkan)"]
        L3 --> L4["4. X11 XPutImage<br/>(CPU 软件兜底)"]
        LC["X11Clipboard · XIM (Xutf8LookupString)<br/>X11GenieAnimator (32-bit ARGB)<br/>LinuxTrayIcon · X11 CSD &amp; Xft DPI"]
    end

    Guard["GpuDriverBlacklist<br/>拦截 llvmpipe / SVGA3D / softpipe / Basic Render"]

    Core --> Skia
    Skia --> Win
    Skia --> Lin
    Guard -.->|"命中黑名单安全降级"| W4
    Guard -.->|"命中黑名单安全降级"| L4
```

---

<a id="controls-panorama"></a>

## 13 大类 125 个控件与核心引擎全景总览

MacUI.Sharp 提供 **125 个具体 `MacElement` 控件与布局容器**、**`MacTrayIcon` 原生系统托盘**、**实验性 `MacGenieEffectRenderer` 窗口过渡引擎** 以及 **13+ 核心基础设施模块**。完整 API、事件清单与可复制 C# 配方请参阅 [125 控件百科指南](docs/usage/controls-guide.md) 与 [专业控件与神奇效果指南](docs/usage/pro-controls-and-genie.md)。

| # | 分类 | 数量 | Classic &amp; Liquid Glass | 浅色 &amp; 深色 | 核心代表组件 / 模块 | 专题文档 |
| :---: | :--- | :---: | :---: | :---: | :--- | :--- |
| 1 | **窗口骨架与展示表面** | 14 | ✅ | ✅ | `MacWindowRoot`, `MacTitleBar`, `MacTrafficLights`, `MacToolbar`, `MacSidebar`, `MacCard`, `MacGlassPanel`, `MacBorder`, `MacGroupBox`, `MacDivider`, `MacExpander`, `MacImage`, `MacImagePreview`, `MacWatermark` | [组件百科 §1](docs/usage/controls-guide.md#1-窗口骨架与展示表面) |
| 2 | **布局与滚动容器** | 9 | ✅ | ✅ | `MacStackPanel`, `MacGrid`, `MacDockPanel`, `MacWrapPanel`, `MacUniformGrid`, `MacViewbox`, `MacResizablePane`, `MacScrollViewer` (双向平滑), `MacScrollBar` (横/纵) | [组件百科 §2](docs/usage/controls-guide.md#2-布局与滚动容器) |
| 3 | **按钮家族** | 13 | ✅ | ✅ | `MacPushButton`, `MacIconButton`, `MacToggleButton`, `MacToggleButtonGroup`, `MacSplitButton`, `MacDropDownButton`, `MacRepeatButton`, `MacHyperlinkButton`, `MacFloatButton`, `MacBackButton`, `MacHelpButton`, `MacDisclosureButton`, `MacStepper` | [组件百科 §4](docs/usage/controls-guide.md#4-按钮家族) |
| 4 | **菜单、Spotlight 与浮层** | 13 | ✅ | ✅ | `MacMenuBar`, `MacContextMenu`, `MacCommandPalette` (`⌘K`), `MacPopover`, `MacPopup`, `MacPopupLayer`, `MacTooltip`, `MacAlertDialog`, `MacSheet`, `MacDrawer`, `MacToastManager`, `MacNotificationCenter`, `MacTourOverlay` | [菜单与浮层指南](docs/usage/menus-and-overlays.md) |
| 5 | **选择器、开关与穿梭框** | 12 | ✅ | ✅ | `MacSwitch`, `MacCheckBox`, `MacRadioButton`, `MacSegmentedControl`, `MacPopUpButton`, `MacComboBox`, `MacEditableComboBox`, `MacAutoCompleteBox`, `MacMultiSelect`, `MacTagInput`, `MacCheckBoxList`, `MacTransfer` | [菜单与浮层指南 §5](docs/usage/menus-and-overlays.md#5-选择器家族macpopupbuttonmacmultiselectmactransfer-等) |
| 6 | **文本与富表单输入** | 9 | ✅ | ✅ | `MacLabel`, `MacTextField`, `MacSearchField`, `MacTextArea`, `MacNumericUpDown`, `MacOtpInput`, `MacFileUploadDragger`, `MacSearchHighlightText`, `MacSelectableText` | [菜单与浮层指南 §6](docs/usage/menus-and-overlays.md#6-高级文本与表单输入mactextareamactextfield-剪贴板与撤销重做) |
| 7 | **日期、时间与色彩选择器** | 7 | ✅ | ✅ | `MacCalendar`, `MacDatePicker`, `MacDateRangePicker`, `MacTimePicker`, `MacColorWell`, `MacColorPicker`, `MacColorView` | [选择器与展示指南](docs/usage/pickers-and-display.md) |
| 8 | **反馈、徽章与指示器** | 17 | ✅ | ✅ | `MacAlertBanner`, `MacBadge`, `MacTag`, `MacAvatar`, `MacAvatarGroup`, `MacSkeleton`, `MacEmptyState`, `MacResultView`, `MacProgressBar`, `MacProgressRing`, `MacCapacityIndicator`, `MacSlider`, `MacRangeSlider`, `MacRatingIndicator`, `MacRelevanceIndicator`, `MacBatteryIndicator`, `MacSignalIndicator` | [组件百科 §9](docs/usage/controls-guide.md#9-反馈徽章进度与指示器) |
| 9 | **导航、折叠与 Markdown** | 13 | ✅ | ✅ | `MacTabView`, `MacListView`, `MacBreadcrumb`, `MacPagination`, `MacSteps`, `MacPageHeader`, `MacCollapse`, `MacDescriptions`, `MacStatistic`, `MacTimeline`, `MacCarousel`, `MacPipsPager`, `MacMarkdownView` | [选择器与展示指南 §6–15](docs/usage/pickers-and-display.md#6-路径面包屑macbreadcrumb) |
| 10 | **企业级表格、树与图表** | 7 | ✅ | ✅ | `MacDataGrid` (10 万行虚拟化), `MacTableView`, `MacTreeView`, `MacTreeDataGrid`, `MacTreeSelect`, `MacVirtualListView`, `MacChart` (Line / Area / Bar / StackedBar / Pie / Donut) | [企业数据与图表指南](docs/usage/enterprise-data-and-charts.md) |
| 11 | **专业工作区与会话视图** | 3 | ✅ | ✅ | `MacDockWorkspace` (Xcode 四区停靠), `MacFileDialogView` (Finder 文件对话框), `MacChatView` (iMessage 会话视图) | [企业数据与图表指南 §8–10](docs/usage/enterprise-data-and-charts.md#8-xcode-风格四区可停靠工作区macdockworkspace) |
| 12 | **专业开发、Finder 分栏与实验性套件** | **8 控件** + 托盘 + Genie | ✅ | ✅ | `MacCascader`, `MacColumnView` (Finder Miller Columns), `MacSplitView`, `MacKeyRecorder`, `MacStatusBar`, `MacCodeEditor`, `MacPropertyGrid`, `MacSvgIcon` (W3C SVG 路径解析 + 26 SF 预设), **`MacTrayIcon`** (原生托盘), **`MacGenieEffectRenderer`** (实验性神奇/缩放效果) | [专业控件与神奇效果指南](docs/usage/pro-controls-and-genie.md) |
| 13 | **核心引擎、国际化与渲染基础设施** | **13+ 模块** | ✅ | ✅ | `MacObservableProperty<T>`, `MacObservableList<T>`, `MacRelayCommand`, `MacValidator<T>`, `PopupPositioner`, `MacVirtualizingViewport`, `MacSelectionModel`, `IMacClipboard`, `MacTextSelection`, `MacUndoRedoStack<T>`, `MacImageSource`, `SpringAnimation`, `OklchColorMath`, `MacLocalization`, `SkiaTextMeasurer`, `SquirclePathCache` | [绑定与弹出层指南](docs/usage/data-binding-and-popups.md) |

> **统计校验**：第 1–12 类共包含 **125 个具体 `MacElement` 控件与布局容器**（`14 + 9 + 13 + 13 + 12 + 9 + 7 + 17 + 13 + 7 + 3 + 8 = 125`），另附 `MacTrayIcon` 原生托盘、实验性 `MacGenieEffectRenderer` 与 13+ 核心基础设施引擎。

---

## NuGet 模块化包体系

MacUI.Sharp 按职责分层打包发布，每个包均内置 `net48;net8.0;net9.0;net10.0;net11.0` 五目标程序集、XML 注释文档与 `.snupkg` 调试符号包：

| NuGet 包 ID | 职责与核心内容 | 适用场景 |
| :--- | :--- | :--- |
| **`MacUI.Sharp`** | 纯托管核心层：全部 125 个控件与布局、主题/OKLCH、RK4 弹簧物理、增量脏布局引擎、`MacLocalization`、MVVM 绑定与校验、虚拟化引擎、`MacGenieMeshCalculator`、`MacTrayIcon`、`IMacCanvas` / `RecordingCanvas` | 跨平台业务类库、自定义控件库、纯托管无头单元测试 |
| **`MacUI.Sharp.Skia`** | SkiaSharp 2D/GPU 渲染与缓存引擎：`SkiaMacCanvas`、`SquirclePathBuilder`、`SquirclePathCache` (LRU)、`FrostedGrainShaderCache`、`SkiaTextMeasurer` (`SKFont` CJK)、Liquid Glass 背景模糊、`MacGenieEffectRenderer`、`SkiaImageCache`、`SkiaSnapshotExporter` | 跨平台硬件/软件渲染与 2× Retina PNG 离屏导出 |
| **`MacUI.Sharp.Win32`** | Windows 原生窗口与系统集成：`Win32PlatformHost`、`Win32Window`、无边框交通灯/DWM、Per-Monitor V2 DPI、ANGLE/WGL/Vulkan/GDI 呈现器、`Win32Clipboard`、原生 `Imm32` IME、`Win32GenieAnimator` (`WS_EX_LAYERED`) 与 `Win32TrayIcon` (`Shell_NotifyIconW`) | Windows 桌面应用（`net48` 与 `net8.0–11.0`） |
| **`MacUI.Sharp.Linux`** | Linux X11 原生窗口与系统集成：`LinuxPlatformHost`、`X11Window`、32-bit ARGB CSD、`_NET_WM_MOVERESIZE`、EGL/GLX/Vulkan/XPutImage 呈现器、`X11Clipboard`、原生 `XIM` (`Xutf8LookupString`)、`X11GenieAnimator` (32-bit ARGB) 与 `LinuxTrayIcon` | Linux 桌面应用（`net8.0–11.0`） |

```bash
# 安装全平台桌面开发套件（跨 Windows & Linux）
dotnet add package MacUI.Sharp --prerelease
dotnet add package MacUI.Sharp.Skia --prerelease
dotnet add package MacUI.Sharp.Win32 --prerelease
dotnet add package MacUI.Sharp.Linux --prerelease
```

---

## 快速开始（C#）

以下最小可运行示例严格兼容 **`.NET Framework 4.8` 与 `.NET 8–11`**，演示无边框交通灯标题栏、Classic / Liquid Glass 热切换、简体中文本地化、`RenderOnDemand` 空载休眠、`⌘K` Spotlight 命令面板，以及 **仅需 2 行代码即可开启实验性 macOS 神奇效果（Genie Effect）**：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;

// 1. 设置内置多语言为简体中文（可随时在运行时切换至 MacLocalization.English）
MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;

// 2. 按操作系统选择零依赖原生桌面宿主（Win32 或 Linux X11）
using IPlatformHost host = PlatformInfo.IsWindows
    ? new Win32PlatformHost()
    : new LinuxPlatformHost();

// 3. 创建无边框 macOS 风格窗口 —— 2 行开启实验性 macOS 神奇效果（Genie Effect）
var windowOptions = new MacWindowOptions
{
    Title = "Hello MacUI.Sharp",
    Width = 1080,
    Height = 700,
    BorderlessCustomChrome = true,
    StartCentered = true,
    TransitionOptions = new MacWindowTransitionOptions
    {
        MinimizeEffect = MacWindowMinimizeEffect.Genie // 可选：None / Genie / Scale
    }
};

var platformOptions = new MacPlatformOptions
{
    EnableDriverBlacklist = true,
    EnablePerMonitorDpi = true,
    RenderOnDemand = true, // 保留式按需渲染：静止时自动休眠降耗
    TargetFps = 60
};

using IPlatformWindow window = host.CreateWindow(windowOptions, platformOptions);

// 4. 构建 MacWindowRoot（支持 Classic Sequoia 与 macOS 26 Liquid Glass 热切换）
var root = new MacWindowRoot(
    MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue));

root.TitleBar.Title = "Hello MacUI.Sharp";
root.TitleBar.Subtitle = $"{host.PlatformName} · {window.ActiveBackend}";

var statusLabel = new MacLabel("当前外观：Liquid Glass 浅色 · 已开启实验性神奇效果（最小化窗口即可预览）", MacTypographyRole.Body)
{
    IsSecondary = true
};

var darkToggle = new MacSwitch(isOn: false);
darkToggle.Toggled += isDark =>
{
    root.Theme = root.Theme.WithMode(isDark ? MacThemeMode.Dark : MacThemeMode.Light);
    statusLabel.Text = isDark
        ? "当前外观：Liquid Glass 深色外观"
        : "当前外观：Liquid Glass 浅色外观";
};

var styleSegments = new MacSegmentedControl("Classic", "Liquid Glass") { SelectedIndex = 1 };
styleSegments.SelectedIndexChanged += idx =>
{
    root.Theme = root.Theme.WithStyle(idx == 1 ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);
};

var palette = new MacCommandPalette(new[]
{
    new MacCommandPaletteItem("toggle-dark", "切换深色 / 浅色模式", "外观", "⇧⌘D", MacIconGlyph.Moon,
        () => darkToggle.IsOn = !darkToggle.IsOn),
    new MacCommandPaletteItem("toggle-glass", "切换 Classic / Liquid Glass", "外观", "⇧⌘G", MacIconGlyph.Sparkles,
        () => styleSegments.SelectedIndex = styleSegments.SelectedIndex == 1 ? 0 : 1)
});

var spotlightBtn = new MacPushButton("打开命令面板 (⌘K)", MacButtonVariant.Primary)
{
    Icon = MacIconGlyph.Sparkles
};
spotlightBtn.Clicked += () => palette.Open(root.PopupLayer);

var kpiRow = new MacStackPanel(MacOrientation.Horizontal, spacing: 14f)
    .AddRange(
        new MacStatistic("内置控件", 125) { TrendText = "13 大类", TrendDirection = MacTrendDirection.Up },
        new MacStatistic("目标框架", 5, suffix: " TFMs") { TrendText = "net48–11", TrendDirection = MacTrendDirection.Up },
        new MacStatistic("单元测试", 2065) { TrendText = "0 警告", TrendDirection = MacTrendDirection.Up });

var heroCard = new MacCard("欢迎使用 MacUI.Sharp 1.0", "面向 Windows & Linux 的苹果写实级桌面 UI 框架")
{
    Content = new MacStackPanel(MacOrientation.Vertical, spacing: 14f)
        .AddRange(
            statusLabel,
            kpiRow,
            new MacStackPanel(MacOrientation.Horizontal, spacing: 12f)
                .AddRange(styleSegments, new MacLabel("深色模式"), darkToggle, spotlightBtn))
};

root.Sidebar = new MacSidebar { Width = 228f }
    .AddItem(new MacSidebarItem("overview", "概览", MacIconGlyph.Overview, Badge: "14", Section: "工作区"))
    .AddItem(new MacSidebarItem("prostudio", "Pro Studio", MacIconGlyph.Sparkles, Badge: "9 Pro", Section: "工作区"))
    .AddItem(new MacSidebarItem("controls", "125 控件百科", MacIconGlyph.Sliders, Badge: "125", Section: "工作区"))
    .AddItem(new MacSidebarItem("settings", "偏好设置", MacIconGlyph.Settings, Section: "系统"));

root.Content = new MacScrollViewer
{
    Content = new MacStackPanel(MacOrientation.Vertical, spacing: 16f)
        .WithPadding(24f)
        .Add(heroCard)
};

// 5. 绑定原生窗口（自动挂载交通灯、剪贴板、Imm32/XIM IME、Genie 过渡与按需渲染）
root.AttachPlatformWindow(window);
host.Run(window);
```

---

<a id="build-and-demo"></a>

## 构建、测试与 14 页双语 Studio Demo CLI

### 编译、2,065 项全量测试与 NuGet 打包

```bash
# 严格零警告编译全部 5 个目标框架（net48;net8.0;net9.0;net10.0;net11.0）
dotnet build MacUI.Sharp.sln -p:TreatWarningsAsErrors=true

# 运行全套 xUnit v3 无头单元测试（413 × 5 TFMs = 2,065 项测试，支持无显示器 CI 容器）
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj

# 仅运行单个目标框架测试（例如 net48 或 net11.0）
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj --framework net48
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj --framework net11.0

# 打包全部 4 个 NuGet 程序包及 .snupkg 符号包
dotnet pack MacUI.Sharp.sln -c Release -o ./artifacts/nupkg
```

### 14 页全景双语 MacUI.Sharp Studio 交互演示

`samples/MacUI.Sharp.Demo` 内置 **14 页中英双语 MacUI.Sharp Studio**（`overview` / `prostudio` / `buttons` / `inputs` / `menus` / `selectors` / `pickers` / `feedback` / `navigation` / `datagrid` / `charts` / `workspace` / `layouts` / `glass`），100% 展示全部 125 个控件、右上角中/英语言实时切换、设置抽屉与实验性神奇效果开关：

```bash
# 启动简体中文 MacUI.Sharp Studio（默认自动选择最佳 GPU 后端）
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang zh

# 以英文界面 + 预开启实验性 macOS 神奇效果（Genie Effect）启动
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang en --genie

# 直达 Pro Studio 专业控件页（深色 Liquid Glass + 紫色强调色）
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --page prostudio --theme dark --style glass --accent purple

# 预开启 macOS 缩放效果（Scale Effect）或强制 CPU 软件光栅化 / Vulkan 探测
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --scale-effect
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --software
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --vulkan

# 无头离屏导出 2× Retina macOS 神奇效果（p = 0.45）视觉演示图
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --screenshot-genie out/genie-effect.png

# 无头批量导出全部 14 页 2× Retina PNG 截图（无需 GPU 或显示器）
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang zh --screenshot-all out/gallery

# 查看完整命令行参数帮助
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --help
```

---

## 在线文档 Wiki 与完整文档地图

> 📖 **在线文档站点（VitePress · GitHub Pages）**：**[https://xiaobai-Lethe.github.io/MacUI.Sharp/](https://xiaobai-Lethe.github.io/MacUI.Sharp/)** — 支持全文检索、深浅色自适应与全部 API 实战教程。

| 文档类别 | 仓库文档路径 | 内容概览 |
| :--- | :--- | :--- |
| **使用指南** | [快速上手指南](docs/usage/getting-started.md) | 环境准备、`.NET 4.8` 与 `.NET 8–11` 接入、`MacWindowOptions` / `MacPlatformOptions` 与 Studio Demo 启动 |
| **使用指南** | [125 控件百科指南](docs/usage/controls-guide.md) | 全部 13 大类 125 个 UI 控件/容器与 13+ 核心引擎的分类索引、属性/事件表与 C# 实战配方 |
| **使用指南** | [专业控件、系统托盘与神奇效果指南](docs/usage/pro-controls-and-genie.md) | `MacCascader`、`MacColumnView`、`MacSplitView`、`MacKeyRecorder`、`MacStatusBar`、`MacCodeEditor`、`MacPropertyGrid`、`MacSvgIcon`、`MacTrayIcon` 与实验性 `MacGenieEffectRenderer` 全解 |
| **使用指南** | [主题系统与 Liquid Glass 指南](docs/usage/theming-and-liquid-glass.md) | 浅色/深色、Classic Sequoia vs macOS 26 Liquid Glass、8 种强调色、OKLCH 感知调色与 11 级苹果排版规范 |
| **使用指南** | [数据绑定、校验、弹出层与虚拟化指南](docs/usage/data-binding-and-popups.md) | `MacObservableProperty<T>`、`MacObservableList<T>`、`MacRelayCommand`、`MacValidator<T>`、`MacPopupLayer`、`MacVirtualizingViewport`、`IMacClipboard` 与 `MacImageSource` |
| **使用指南** | [菜单、选择器、高级输入与浮层通知指南](docs/usage/menus-and-overlays.md) | `MacMenuBar`、`MacContextMenu`、`MacCommandPalette` (`⌘K`)、选择器/穿梭框、`MacTextArea` 剪贴板/撤销重做、`MacToastManager`、`MacNotificationCenter`、`MacDrawer`、`MacTourOverlay` |
| **使用指南** | [选择器、导航折叠与数据展示指南](docs/usage/pickers-and-display.md) | `MacCalendar`、`MacDatePicker`、`MacDateRangePicker`、`MacTimePicker`、`MacColorWell`/`MacColorPicker`、`MacBreadcrumb`、`MacPagination`、`MacSteps`、`MacCollapse`、`MacDescriptions`、`MacStatistic`、`MacTimeline`、`MacCarousel`、`MacMarkdownView` |
| **使用指南** | [企业级数据网格、层级树、图表与工作区指南](docs/usage/enterprise-data-and-charts.md) | 十万行虚拟化 `MacDataGrid` / `MacTableView`、`MacTreeView` / `MacTreeDataGrid` / `MacTreeSelect` / `MacVirtualListView`、六合一 `MacChart`、`MacDockWorkspace`、`MacFileDialogView`、`MacChatView` |
| **使用指南** | [框架迁移指南（AntdUI / Avalonia / macos_ui / WinForms）](docs/usage/migration-guide.md) | 从 AntdUI、Avalonia UI、Flutter `macos_ui` 与传统 `.NET 4.8` WinForms 平滑迁移的对照映射表与代码实战 |
| **开发文档** | [架构设计指南](docs/development/architecture.md) | 分层架构、增量脏标记两阶段布局、`IMacCanvas` 解耦、`SquirclePathCache`、5-TFM 编译与 `net48` Polyfill 策略 |
| **开发文档** | [平台后端与 GPU 降级深度解析](docs/development/platform-backends.md) | Win32 无边框窗口 / Per-Monitor V2 DPI / `Imm32` IME / `WS_EX_LAYERED` Genie / ANGLE→WGL→DIBSection 与 Linux X11 / `XIM` / ARGB Genie / EGL→GLX→XPutImage |
| **开发文档** | [自定义控件开发指南](docs/development/custom-controls.md) | 继承 `MacElement`、绘制 Squircle 与液态玻璃、接入 RK4 弹簧动画、支持 `MacLocalization` 与编写 `RecordingCanvas` 单元测试 |
| **帮助手册** | [常见问题与排错手册](docs/help/faq-and-troubleshooting.md) | `.NET 4.8` 部署清单、NuGet 打包、十万行表格调优、原生剪贴板/IME、实验性神奇效果、GPU 黑名单、Linux X11 依赖与 HiDPI/CJK 排错 |

---

## 贡献指南、社区治理与开源许可

欢迎通过 Issue、PR 与文档改进参与 MacUI.Sharp 建设！在提交 Pull Request 前，请确保：

1. 代码严格兼容全部 5 个 TFM（`net48;net8.0;net9.0;net10.0;net11.0`，严禁使用 `.NET 4.8` 不可用 API 如 `Math.Clamp` / `Range` / `DateOnly`）。
2. 执行 `dotnet build MacUI.Sharp.sln -p:TreatWarningsAsErrors=true` 保持 **0 警告**，并通过全部 **2,065 项** 跨 TFM 单元测试。
3. 新增控件或文案统一接入 `MacLocalization.Current`，同时适配 Classic / Liquid Glass 与浅色 / 深色外观。

- **贡献指南与 PR 规范**：[CONTRIBUTING.md](CONTRIBUTING.md)
- **版本更新日志**：[CHANGELOG.md](CHANGELOG.md)
- **社区行为准则**：[CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md)
- **安全漏洞披露政策**：[SECURITY.md](SECURITY.md)
- **问题反馈与功能建议**：[GitHub Issues](https://github.com/xiaobai-Lethe/MacUI.Sharp/issues)
- **开源协议**：本项目遵循 **[MIT License](LICENSE)** 开源协议，允许在个人与商业闭源桌面软件中自由使用、修改与分发。
