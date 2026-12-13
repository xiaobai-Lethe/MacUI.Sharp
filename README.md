<div align="center">

<img src="docs/public/logo.svg" alt="MacUI.Sharp Logo" width="76" />

# MacUI.Sharp

**一套面向 Windows 和 Linux 的 C# 仿 macOS 桌面 UI 框架**

提供经典 Sequoia 和 macOS 26 液态玻璃（Liquid Glass）两种界面风格，支持 `.NET Framework 4.8` 与 `.NET 8`–`.NET 11`。

<p>
  <a href="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/ci.yml">
    <img src="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/ci.yml/badge.svg" alt="CI" />
  </a>
  <a href="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/docs.yml">
    <img src="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/docs.yml/badge.svg" alt="Docs" />
  </a>
  <a href="https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.1-RC">
    <img src="https://img.shields.io/badge/Version-V0.1--RC-007AFF?style=flat-square" alt="Version V0.1-RC" />
  </a>
  <img src="https://img.shields.io/badge/.NET-4.8%20%7C%208%20%7C%209%20%7C%2010%20%7C%2011-34C759?style=flat-square" alt=".NET 4.8 - 11" />
  <img src="https://img.shields.io/badge/Controls-125-AF52DE?style=flat-square" alt="125 Controls" />
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-MIT-5856D6?style=flat-square" alt="MIT License" />
  </a>
</p>

**简体中文** · [English](README.en.md) · [在线文档](https://xiaobai-lethe.github.io/MacUI.Sharp/) · [控件文档](docs/usage/controls-guide.md) · [新控件与神奇效果](docs/usage/pro-controls-and-genie.md) · [更新日志](CHANGELOG.md) · [参与贡献](CONTRIBUTING.md)

</div>

---

## 界面预览

<div align="center">
  <img src="docs/public/images/studio-overview-light.png" alt="MacUI.Sharp Demo 总览（浅色液态玻璃）" width="100%" />
  <p><sub>内置 14 页双语 Demo（浅色液态玻璃风格，支持界面内一键切换中英文、浅色/深色与 8 种强调色）</sub></p>
</div>

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/public/images/genie-effect.png" alt="实验性神奇最小化效果" width="100%" /><br/>
      <sub><b>实验性神奇效果（Genie Effect）</b> · 窗口最小化与还原曲线变形</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/public/images/prostudio-dark.png" alt="代码编辑器、属性检查器与 SVG 图标（深色模式）" width="100%" /><br/>
      <sub><b>深色液态玻璃</b> · 代码编辑器、快捷键录制、属性面板与 SVG 图标</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/public/images/pickers-zh.png" alt="中文日历、时钟与取色器" width="100%" /><br/>
      <sub><b>日期、时间与取色</b> · 内置中英文切换，自带时钟表盘与调色板</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/public/images/charts-dark.png" alt="矢量图表展示" width="100%" /><br/>
      <sub><b>常用图表组件</b> · 折线、面积、柱状、堆叠与环形图</sub>
    </td>
  </tr>
</table>

<details>
<summary>查看更多截图（浅色专业页 / 深色多栏工作区）</summary>
<br/>
<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/public/images/prostudio-light.png" alt="专业与实验功能页（浅色模式）" width="100%" /><br/>
      <sub>专业与实验功能页（浅色模式）</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/public/images/workspace-dark.png" alt="多栏停靠、文件选择与会话视图" width="100%" /><br/>
      <sub>停靠工作区、文件对话框与会话列表</sub>
    </td>
  </tr>
</table>
</details>

---

## 简介

MacUI.Sharp 是一个用纯 C# 编写的跨平台桌面 UI 库，底层使用 SkiaSharp 绘制界面，并直接对接 Windows（Win32）和 Linux（X11）原生窗口，不依赖第三方窗口框架。

主要特点：

- **两套 macOS 风格**：支持经典的 macOS Sequoia 风格与 macOS 26 液态玻璃（Liquid Glass）风格，提供浅色/深色模式和 8 种系统强调色，可随时热切换。
- **125 个开箱即用的控件**：覆盖基础按钮输入、菜单与 `⌘K` 命令搜索、日历时钟取色、虚拟滚动表格与树视图、常用图表、代码编辑器、属性面板、Finder 多栏浏览、SVG 矢量图标与系统托盘。
- **顺手的中文支持**：内置中英文切换（`MacLocalization`），接入 Windows 原生输入法（候选框自动跟随光标）与 Linux XIM 输入法，中文字体测量和自动换行都做了专门适配。
- **低占用的渲染与回退**：界面静止时自动休眠不空转；优先尝试 GPU 加速（Windows 走 ANGLE/D3D11 或 OpenGL，Linux 走 EGL/GLX），遇到异常显卡驱动或远程桌面时自动切到软件渲染，保证正常显示。
- **实验性「神奇效果」**：可在 Demo 设置里开启仿 macOS 的窗口最小化/还原曲线动画（Genie Effect）。

---

## 支持环境

MacUI.Sharp 直接针对以下桌面平台和 .NET 版本构建与测试（不提供 `netstandard2.0` 兼容层）：

| .NET 版本 | Windows | Linux | 说明 |
| :--- | :---: | :---: | :--- |
| **`.NET Framework 4.8`** | ✅ 运行与编译 | 🔧 跨平台编译 | 适合现有旧项目直接接入，无需升级运行时 |
| **`.NET 8`** (LTS) | ✅ | ✅ | 推荐用于生产环境 |
| **`.NET 9`** | ✅ | ✅ | 完整支持 |
| **`.NET 10`** (LTS) | ✅ | ✅ | 推荐用于新项目 |
| **`.NET 11`** | ✅ | ✅ | 同步跟进最新 SDK |

> 渲染路径上，Windows 会按 `ANGLE (D3D11) → OpenGL (WGL) → CPU 软件渲染` 自动选择，Linux 按 `EGL → GLX → CPU 软件渲染` 自动选择；内置常见虚拟显卡黑名单，在虚拟机或无独显环境下也能稳定运行。

---

## 控件一览（共 125 个）

完整用法和属性说明可以查阅 [在线文档](https://xiaobai-lethe.github.io/MacUI.Sharp/usage/controls-guide) 或本地 [控件百科](docs/usage/controls-guide.md)。

| 分类 | 数量 | 包含控件 | 文档 |
| :--- | :---: | :--- | :--- |
| **窗口与容器表面** | 14 | `MacWindowRoot` `MacTitleBar` `MacTrafficLights` `MacToolbar` `MacSidebar` `MacCard` `MacGlassPanel` `MacBorder` `MacGroupBox` `MacDivider` `MacExpander` `MacImage` `MacImagePreview` `MacWatermark` | [查看](docs/usage/controls-guide.md) |
| **布局与滚动** | 10 | `MacStackPanel` `MacGrid` `MacDockPanel` `MacWrapPanel` `MacUniformGrid` `MacViewbox` `MacResizablePane` `MacSplitView` `MacScrollViewer` `MacScrollBar` | [查看](docs/usage/controls-guide.md) |
| **按钮与操作** | 13 | `MacPushButton` `MacIconButton` `MacToggleButton` `MacToggleButtonGroup` `MacSplitButton` `MacDropDownButton` `MacRepeatButton` `MacHyperlinkButton` `MacFloatButton` `MacBackButton` `MacHelpButton` `MacDisclosureButton` `MacStepper` | [查看](docs/usage/controls-guide.md) |
| **菜单与浮层** | 12 | `MacMenuBar` `MacContextMenu` `MacCommandPalette` `MacPopover` `MacPopup` `MacTooltip` `MacAlertDialog` `MacSheet` `MacDrawer` `MacToastManager` `MacNotificationCenter` `MacTourOverlay` | [查看](docs/usage/menus-and-overlays.md) |
| **选择与开关** | 13 | `MacSwitch` `MacCheckBox` `MacRadioButton` `MacSegmentedControl` `MacPopUpButton` `MacComboBox` `MacEditableComboBox` `MacAutoCompleteBox` `MacMultiSelect` `MacCascader` `MacTagInput` `MacCheckBoxList` `MacTransfer` | [查看](docs/usage/menus-and-overlays.md) |
| **文本与输入** | 11 | `MacLabel` `MacTextField` `MacSearchField` `MacTextArea` `MacNumericUpDown` `MacOtpInput` `MacKeyRecorder` `MacCodeEditor` `MacFileUploadDragger` `MacSearchHighlightText` `MacSelectableText` | [查看](docs/usage/pro-controls-and-genie.md) |
| **日期、时间与取色** | 7 | `MacCalendar` `MacDatePicker` `MacDateRangePicker` `MacTimePicker` `MacColorWell` `MacColorPicker` `MacColorView` | [查看](docs/usage/pickers-and-display.md) |
| **反馈与指示器** | 17 | `MacAlertBanner` `MacBadge` `MacTag` `MacAvatar` `MacAvatarGroup` `MacSkeleton` `MacEmptyState` `MacResultView` `MacProgressBar` `MacProgressRing` `MacCapacityIndicator` `MacSlider` `MacRangeSlider` `MacRatingIndicator` `MacRelevanceIndicator` `MacBatteryIndicator` `MacSignalIndicator` | [查看](docs/usage/controls-guide.md) |
| **导航与展示** | 14 | `MacTabView` `MacListView` `MacBreadcrumb` `MacPagination` `MacSteps` `MacPageHeader` `MacCollapse` `MacDescriptions` `MacStatistic` `MacTimeline` `MacCarousel` `MacPipsPager` `MacMarkdownView` `MacSvgIcon` | [查看](docs/usage/pickers-and-display.md) |
| **表格、树与图表** | 7 | `MacDataGrid` `MacTableView` `MacTreeView` `MacTreeDataGrid` `MacTreeSelect` `MacVirtualListView` `MacChart` | [查看](docs/usage/enterprise-data-and-charts.md) |
| **工作区与进阶** | 7 | `MacDockWorkspace` `MacColumnView` `MacPropertyGrid` `MacStatusBar` `MacFileDialogView` `MacChatView` `MacTrayIcon` *(托盘服务)* | [查看](docs/usage/pro-controls-and-genie.md) |

---

## 快速上手

### 1. 直接运行 Demo 体验

克隆仓库后运行自带的 14 页双语 Demo（任选本地已安装的 `.NET` 版本）：

```bash
git clone https://github.com/xiaobai-Lethe/MacUI.Sharp.git
cd MacUI.Sharp

# 启动 Demo（默认中文，标题栏支持一键切英文与深浅主题）
dotnet run --project samples/MacUI.Sharp.Demo -f net11.0

# 启动时直接开启实验性「神奇最小化效果」，并打开专业与实验功能页
dotnet run --project samples/MacUI.Sharp.Demo -f net11.0 -- --genie --page prostudio

# 英文界面 + 深色模式启动
dotnet run --project samples/MacUI.Sharp.Demo -f net11.0 -- --lang en --theme dark

# 离屏导出 2x 高清截图（无需打开窗口）
dotnet run --project samples/MacUI.Sharp.Demo -f net11.0 -- --screenshot-genie ./genie.png
```

### 2. 项目结构与包说明

项目按职责拆分为 4 个独立包（Release 中已附带编译好的 `.nupkg` 与 `.snupkg`，当前版本 `0.1.0-rc.1`）：

| 包名 | 作用 |
| :--- | :--- |
| `MacUI.Sharp` | 核心控件库、布局、主题、动画、数据绑定与多语言 |
| `MacUI.Sharp.Skia` | SkiaSharp 渲染器、圆角/模糊缓存、文字测量与截图导出 |
| `MacUI.Sharp.Win32` | Windows 窗口、DPI 适配、GPU/软件绘制、输入法、托盘与窗口动画 |
| `MacUI.Sharp.Linux` | Linux X11 窗口、DPI 适配、GPU/软件绘制、XIM 输入法、托盘与窗口动画 |

### 3. 最小运行代码

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;

MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;

using IPlatformHost host = PlatformInfo.IsWindows
    ? new Win32PlatformHost()
    : new LinuxPlatformHost();

var windowOptions = new MacWindowOptions
{
    Title = "Hello MacUI.Sharp",
    Width = 960,
    Height = 640,
    BorderlessCustomChrome = true,
    StartCentered = true
};

// 可选：开启实验性神奇最小化效果
windowOptions.TransitionOptions.MinimizeEffect = MacWindowMinimizeEffect.Genie;

using IPlatformWindow window = host.CreateWindow(windowOptions);

var root = new MacWindowRoot(
    MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue));
root.TitleBar.Title = "Hello MacUI.Sharp";

var darkSwitch = new MacSwitch(false, "深色模式");
darkSwitch.Toggled += isDark =>
    root.Theme = root.Theme.WithMode(isDark ? MacThemeMode.Dark : MacThemeMode.Light);

var previewBtn = new MacPushButton("预览神奇效果", MacButtonVariant.Primary);
previewBtn.Clicked += () => window.PlayMinimizeEffectPreview();

root.Content = new MacCard("你好，MacUI.Sharp", "V0.1-RC 预览版")
{
    Content = new MacStackPanel(MacOrientation.Vertical, 12f)
        .AddRange(darkSwitch, previewBtn)
}.WithMargin(24f);

root.AttachPlatformWindow(window);
host.Run(window);
```

---

## 文档导航

完整文档已托管到在线站点：**https://xiaobai-lethe.github.io/MacUI.Sharp/**

- **上手与主题**：[快速开始](docs/usage/getting-started.md) · [主题、液态玻璃与多语言](docs/usage/theming-and-liquid-glass.md) · [从 WinForms / WPF / Avalonia 迁移](docs/usage/migration-guide.md)
- **控件手册**：[125 控件百科](docs/usage/controls-guide.md) · [新增专业控件与神奇效果](docs/usage/pro-controls-and-genie.md) · [数据绑定与弹出层](docs/usage/data-binding-and-popups.md) · [菜单与浮层](docs/usage/menus-and-overlays.md) · [日期时间与取色](docs/usage/pickers-and-display.md) · [表格、树与图表](docs/usage/enterprise-data-and-charts.md)
- **原理与排错**：[框架架构](docs/development/architecture.md) · [Windows / Linux 窗口后端](docs/development/platform-backends.md) · [编写自定义控件](docs/development/custom-controls.md) · [常见问题与排错](docs/help/faq-and-troubleshooting.md)

---

## 编译、测试与参与贡献

```bash
# Release 编译（0 警告）
dotnet build MacUI.Sharp.sln -c Release -p:TreatWarningsAsErrors=true

# 运行单元测试（覆盖全部 5 个目标框架，共 2,065 次测试）
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj -c Release --no-build
```

欢迎提交 [Issue](https://github.com/xiaobai-Lethe/MacUI.Sharp/issues) 或 Pull Request！提交前请先看一眼 [贡献指南](CONTRIBUTING.md) 与 [社区准则](CODE_OF_CONDUCT.md)。如发现安全问题，请参考 [安全说明](SECURITY.md) 私密反馈。

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
